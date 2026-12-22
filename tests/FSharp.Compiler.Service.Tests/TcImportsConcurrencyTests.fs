[<Xunit.Collection(nameof FSharp.Test.NotThreadSafeResourceCollection)>]
module FSharp.Compiler.Service.Tests.TcImportsConcurrencyTests

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.IO
open System.Threading
open System.Threading.Tasks
open Xunit
open Internal.Utilities.Library
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.AbstractIL.ILBinaryReader
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerImports
open FSharp.Compiler.DependencyManager
open FSharp.Compiler.Text.Range
open FSharp.Compiler.TypedTree
open TestDoubles

let private unloadedNames =
    [ "System.Xml.XDocument"; "System.IO.Pipes"; "System.Transactions"; "System.Security"; "System.Resources.Writer" ]

let private onTestThread = AsyncLocal<bool>()

let private buildTcImports implicitlyResolveAssemblies =
    let builder = getArbitraryTcConfigBuilder ()
    builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver ()
    builder.implicitlyResolveAssemblies <- implicitlyResolveAssemblies
    let tcConfigP = TcConfigProvider.Constant(TcConfig.Create(builder, validate = false))
    TcImports.BuildTcImports(tcConfigP, new DependencyProvider()) |> Async.RunSynchronously |> snd

let private importCount (tcImports: TcImports) name =
    tcImports.GetImportedAssemblies()
    |> List.filter (fun a -> a.FSharpViewOfMetadata.AssemblyName = name)
    |> List.length

let private findCcu (tcImports: TcImports) name =
    tcImports.FindCcuFromAssemblyRef(CompilationThreadToken(), range0, ILAssemblyRef.Create(name, None, None, false, None, None))

/// Runs each action on its own thread. Every read of a watched assembly waits until `parties` readers
/// of it arrive (or 3 s pass), so concurrent loads overlap. Returns the read count per name.
let private runWithReadBarrier (names: string list) parties (actions: (unit -> unit) list) =
    let barriers = names |> List.map (fun n -> n, new Barrier(parties)) |> dict
    let reads = ConcurrentDictionary<string, int>()
    let original = AssemblyReader

    AssemblyReader <-
        { new IAssemblyReader with
            member _.GetILModuleReader(path, opts) =
                let name = Path.GetFileNameWithoutExtension path

                if onTestThread.Value && barriers.ContainsKey name then
                    reads.AddOrUpdate(name, 1, (fun _ n -> n + 1)) |> ignore
                    barriers[name].SignalAndWait(TimeSpan.FromSeconds 3.) |> ignore

                original.GetILModuleReader(path, opts) }

    try
        let start = new Barrier(actions.Length)

        let tasks =
            [| for action in actions ->
                   Task.Factory.StartNew(
                       (fun () ->
                           onTestThread.Value <- true
                           start.SignalAndWait()
                           action ()),
                       TaskCreationOptions.LongRunning
                   ) |]

        Assert.True(Task.WaitAll(tasks, TimeSpan.FromSeconds 60.), "concurrent loads did not finish")
        reads
    finally
        AssemblyReader <- original

[<Theory>]
[<InlineData(1, 16)>]
[<InlineData(2, 16)>]
[<InlineData(5, 10)>]
let ``Concurrent implicit load registers one assembly`` (nameCount: int) (threadsPerName: int) =
    let names = List.take nameCount unloadedNames
    let tcImports = buildTcImports true
    let results = ConcurrentDictionary<string, ConcurrentBag<CcuResolutionResult>>()

    let actions =
        [ for name in names do
              for _ in 1..threadsPerName ->
                  fun () -> results.GetOrAdd(name, fun _ -> ConcurrentBag()).Add(findCcu tcImports name) ]

    let reads = runWithReadBarrier names threadsPerName actions

    for name in names do
        Assert.Equal(1, importCount tcImports name)
        Assert.Equal(1, reads[name])

        let ccus = HashSet<CcuThunk>(HashIdentity.Reference)

        for result in results[name] do
            match result with
            | ResolvedCcu ccu -> ccus.Add ccu |> ignore
            | UnresolvedCcu n -> failwith $"{n} was not resolved"

        Assert.Equal(1, ccus.Count)

[<Theory>]
[<InlineData("lookupOnly")>]
[<InlineData("noImplicitResolution")>]
[<InlineData("unresolvable")>]
let ``Concurrent implicit load of an assembly it must not load returns unresolved`` (case: string) =
    let tcImports = buildTcImports (case <> "noImplicitResolution")
    let name = if case = "unresolvable" then "Does.Not.Exist" else unloadedNames.Head

    let resolve () =
        if case = "lookupOnly" then
            (tcImports.TryFindDllInfo(CompilationThreadToken(), range0, name, lookupOnly = true)).IsSome
        else
            (findCcu tcImports name).IsResolvedCcu

    let resolved = ConcurrentBag<bool>()
    let reads = runWithReadBarrier [ name ] 16 [ for _ in 1..16 -> fun () -> resolved.Add(resolve ()) ]

    Assert.DoesNotContain(true, resolved)
    Assert.False(reads.ContainsKey name)
    Assert.Equal(0, importCount tcImports name)
