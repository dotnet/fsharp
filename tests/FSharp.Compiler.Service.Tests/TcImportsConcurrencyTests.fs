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
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.IO
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text.Range
open FSharp.Compiler.TypedTree
open FSharp.Compiler.Xml
open TestDoubles

let private unloadedNames =
    [ "System.Xml.XDocument"; "System.IO.Pipes"; "System.Transactions"; "System.Security"; "System.Resources.Writer" ]

/// Every read of a watched assembly waits until `parties` reads of it arrive (or 3 s pass), so concurrent loads overlap
type private ReadRun(names: string list, parties: int) =
    let barriers = names |> List.map (fun n -> n, new Barrier(parties)) |> dict
    let started = names |> List.map (fun n -> n, new ManualResetEventSlim()) |> dict

    member val Reads = ConcurrentDictionary<string, int>()

    member run.OnRead name =
        match barriers.TryGetValue name with
        | true, barrier ->
            run.Reads.AddOrUpdate(name, 1, (fun _ n -> n + 1)) |> ignore
            started[name].Set()
            barrier.SignalAndWait(TimeSpan.FromSeconds 3.) |> ignore
        | _ -> ()

    member _.WaitUntilRead name =
        Assert.True(started[name].Wait(TimeSpan.FromSeconds 30.), $"{name} was not read")

/// Set on a run's workers only, so a worker outliving a timed-out run cannot count reads in a later one
let private currentRun = AsyncLocal<ReadRun option>()

type private ReadCountingFileSystem() =
    inherit DefaultFileSystem()

    // A binary is opened memory-mapped once per read of its metadata
    override _.OpenFileForReadShim(filePath, ?useMemoryMappedFile: bool, ?shouldShadowCopy: bool) =
        match currentRun.Value, useMemoryMappedFile with
        | Some run, Some true -> run.OnRead(Path.GetFileNameWithoutExtension filePath)
        | _ -> ()

        base.OpenFileForReadShim(filePath, ?useMemoryMappedFile = useMemoryMappedFile, ?shouldShadowCopy = shouldShadowCopy)

let private buildTcImportsWith implicitlyResolveAssemblies (configure: TcConfigBuilder -> unit) =
    let builder = getArbitraryTcConfigBuilder ()
    builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver ()
    builder.implicitlyResolveAssemblies <- implicitlyResolveAssemblies
    configure builder
    let tcConfigP = TcConfigProvider.Constant(TcConfig.Create(builder, validate = false))
    TcImports.BuildTcImports(tcConfigP, new DependencyProvider()) |> Async.RunSynchronously |> snd

let private buildTcImports implicitlyResolveAssemblies =
    buildTcImportsWith implicitlyResolveAssemblies ignore

/// Another project's imports over the same framework base
let private buildSiblingTcImportsWith (tcImports: TcImports) (configure: TcConfigBuilder -> unit) =
    let builder = getArbitraryTcConfigBuilder ()
    builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver ()
    builder.implicitlyResolveAssemblies <- true
    configure builder
    let tcConfigP = TcConfigProvider.Constant(TcConfig.Create(builder, validate = false))

    TcImports.BuildNonFrameworkTcImports(tcConfigP, tcImports.Base.Value, [], [], new DependencyProvider())
    |> Async.RunSynchronously

/// Holds the first import of `name` for 3 s after its binary is registered and before its ccu is
let private holdingImportOf name (held: ManualResetEventSlim) =
    let holds = ref 1

    { new IXmlDocumentationInfoLoader with
        member _.TryLoad assemblyFileName =
            if
                Path.GetFileNameWithoutExtension assemblyFileName = name
                && Interlocked.Exchange(&holds.contents, 0) = 1
            then
                held.Set()
                Thread.Sleep(TimeSpan.FromSeconds 3.)

            None }

let private importCount (tcImports: TcImports) name =
    tcImports.GetImportedAssemblies()
    |> List.filter (fun a -> a.FSharpViewOfMetadata.AssemblyName = name)
    |> List.length

let private findCcu (tcImports: TcImports) name =
    tcImports.FindCcuFromAssemblyRef(CompilationThreadToken(), range0, ILAssemblyRef.Create(name, None, None, false, None, None))

let private resolvedCcu =
    function
    | ResolvedCcu ccu -> ccu
    | UnresolvedCcu n -> failwith $"{n} was not resolved"

let private distinctCount (ccus: CcuThunk seq) =
    HashSet<CcuThunk>(ccus, HashIdentity.Reference).Count

/// Runs each action on its own thread under `run`, with the reader caches cleared so every read reaches the disk
let private runWithReadBarrier (run: ReadRun) (actions: (unit -> unit) list) =
    let original = FileSystem
    FileSystem <- ReadCountingFileSystem()
    ClearAllILModuleReaderCache()

    try
        let start = new Barrier(actions.Length)

        let tasks =
            [| for action in actions ->
                   Task.Factory.StartNew(
                       (fun () ->
                           currentRun.Value <- Some run
                           start.SignalAndWait()
                           action ()),
                       TaskCreationOptions.LongRunning
                   ) |]

        Assert.True(Task.WaitAll(tasks, TimeSpan.FromSeconds 60.), "concurrent loads did not finish")
        run.Reads
    finally
        FileSystem <- original

[<Theory>]
[<InlineData(1, 16)>]
[<InlineData(2, 16)>]
[<InlineData(5, 10)>]
let ``Concurrent implicit load registers one assembly`` (nameCount: int) (threadsPerName: int) =
    let names = List.take nameCount unloadedNames
    let tcImports = buildTcImports true
    let results = ConcurrentDictionary<string, ConcurrentBag<CcuThunk>>()

    let actions =
        [ for name in names do
              for _ in 1..threadsPerName ->
                  fun () -> results.GetOrAdd(name, fun _ -> ConcurrentBag()).Add(resolvedCcu (findCcu tcImports name)) ]

    let reads = runWithReadBarrier (ReadRun(names, threadsPerName)) actions

    for name in names do
        Assert.Equal(1, importCount tcImports name)
        Assert.Equal(1, reads[name])
        Assert.Equal(1, distinctCount results[name])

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
    let reads = runWithReadBarrier (ReadRun([ name ], 16)) [ for _ in 1..16 -> fun () -> resolved.Add(resolve ()) ]

    Assert.DoesNotContain(true, resolved)
    Assert.False(reads.ContainsKey name)
    Assert.Equal(0, importCount tcImports name)

[<Fact>]
let ``Concurrent implicit loads through a project and its framework base import one assembly`` () =
    let name = unloadedNames.Head
    let tcImports = buildTcImports true
    let ccus = ConcurrentBag<CcuThunk>()

    let actions =
        [ for layer in [ tcImports; tcImports.Base.Value ] do
              for _ in 1..8 -> fun () -> ccus.Add(resolvedCcu (findCcu layer name)) ]

    let reads = runWithReadBarrier (ReadRun([ name ], 2)) actions

    Assert.Equal(1, importCount tcImports name)
    Assert.Equal(1, reads[name])
    Assert.Equal(1, distinctCount ccus)

[<Fact>]
let ``A sibling project looking up an assembly the framework base is importing waits for its ccu`` () =
    let name = unloadedNames.Head
    let held = new ManualResetEventSlim()
    let tcImports = buildTcImportsWith true (fun builder -> builder.xmlDocInfoLoader <- Some(holdingImportOf name held))
    let sibling = buildSiblingTcImportsWith tcImports ignore
    let ccus = ConcurrentBag<CcuThunk>()

    runWithReadBarrier
        (ReadRun([], 1))
        [
            fun () -> ccus.Add(resolvedCcu (findCcu tcImports name))
            fun () ->
                Assert.True(held.Wait(TimeSpan.FromSeconds 30.), $"{name} was not imported")
                ccus.Add(resolvedCcu (findCcu sibling name))
        ]
    |> ignore

    Assert.Equal(1, distinctCount ccus)

[<Fact>]
let ``A project's own copy of a system assembly is not replaced by the framework base's`` () =
    let name = unloadedNames.Head
    let tcImports = buildTcImports true
    let frameworkCopy = (resolvedCcu (findCcu tcImports name)).FileName.Value
    let dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    Directory.CreateDirectory dir |> ignore

    try
        let ownCopy = Path.Combine(dir, Path.GetFileName frameworkCopy)
        File.Copy(frameworkCopy, ownCopy)

        let sibling = buildSiblingTcImportsWith (buildTcImports true) ignore

        // Resolved but not yet loaded, as a lookup by simple name finds it
        sibling.TryResolveAssemblyReference(CompilationThreadToken(), AssemblyReference(range0, ownCopy, None), ResolveAssemblyReferenceMode.Speculative)
        |> ignore

        Assert.Equal(Some ownCopy, (resolvedCcu (findCcu sibling name)).FileName)
    finally
        try
            Directory.Delete(dir, true)
        with _ ->
            ()

[<Fact>]
let ``Looking up an assembly while another is read for an implicit load reads that one once`` () =
    let loading, lookedUp = unloadedNames[0], unloadedNames[1]
    let tcImports = buildTcImports true
    let run = ReadRun([ loading ], 2)

    let reads =
        runWithReadBarrier
            run
            [
                fun () -> findCcu tcImports loading |> ignore
                fun () ->
                    run.WaitUntilRead loading
                    findCcu tcImports lookedUp |> ignore
            ]

    Assert.Equal(1, reads[loading])
    Assert.Equal(1, importCount tcImports loading)
    Assert.Equal(1, importCount tcImports lookedUp)

let private compileLibrary dir name (source: string) references =
    let fs = Path.Combine(dir, name + ".fs")
    File.WriteAllText(fs, source)
    let dll = Path.Combine(dir, name + ".dll")

    let args =
        [|
            yield "fsc.exe"
            yield!
                mkProjectCommandLineArgsSilent (dll, [| fs |])
                |> Array.filter (fun arg -> not (arg.StartsWith("--doc:", StringComparison.Ordinal)))
            for r in references -> "-r:" + r
        |]

    let diagnostics, exn = checker.Compile args |> Async.RunSynchronously
    Assert.True(exn.IsNone, $"compiling {name} threw: %A{exn}")
    Assert.Empty(diagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error))
    dll

[<Fact>]
let ``An orphan fixup and a lookup loading the same assembly read it once`` () =
    let dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    Directory.CreateDirectory dir |> ignore

    try
        let libA = compileLibrary dir "LibA" "module LibA\ntype T = { X: int }\n" []
        let libB = compileLibrary dir "LibB" "module LibB\nlet f (t: LibA.T) = t.X\n" [ libA ]
        compileLibrary dir "LibC" "module LibC\nlet x = 1\n" [] |> ignore

        // LibB's reference to LibA stays an orphan fixup while LibA cannot be resolved
        let hiddenLibA = libA + ".hidden"
        File.Move(libA, hiddenLibA)

        let tcImports =
            buildTcImportsWith true (fun builder ->
                builder.AddReferencedAssemblyByPath(range0, libB)
                builder.AddIncludePath(range0, dir, dir))

        File.Move(hiddenLibA, libA)
        let run = ReadRun([ "LibA" ], 2)

        let reads =
            runWithReadBarrier
                run
                [
                    fun () -> findCcu tcImports "LibA" |> ignore
                    fun () ->
                        run.WaitUntilRead "LibA"
                        // Loading LibC retries the orphan fixups
                        findCcu tcImports "LibC" |> ignore
                ]

        Assert.Equal(1, reads["LibA"])
        Assert.Equal(1, importCount tcImports "LibA")
    finally
        try
            Directory.Delete(dir, true)
        with _ ->
            ()
