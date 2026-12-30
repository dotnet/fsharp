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
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text.Range
open FSharp.Compiler.TypedTree
open FSharp.Compiler.Xml
open TestDoubles

let private unloadedNames =
    [ "System.Xml.XDocument"; "System.IO.Pipes"; "System.Transactions"; "System.Security"; "System.Resources.Writer" ]

/// Set on a run's workers only, so a worker outliving a timed-out run cannot count reads in a later one
let private currentRun = AsyncLocal<obj>()

let private buildWith implicitlyResolveAssemblies (configure: TcConfigBuilder -> unit) =
    let builder = getArbitraryTcConfigBuilder ()
    builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver ()
    builder.implicitlyResolveAssemblies <- implicitlyResolveAssemblies
    configure builder
    let tcConfig = TcConfig.Create(builder, validate = false)

    let tcGlobals, tcImports =
        TcImports.BuildTcImports(TcConfigProvider.Constant tcConfig, new DependencyProvider())
        |> Async.RunSynchronously

    tcConfig, tcGlobals, tcImports

let private buildTcImportsWith implicitlyResolveAssemblies configure =
    let _, _, tcImports = buildWith implicitlyResolveAssemblies configure
    tcImports

let private importCount (tcImports: TcImports) name =
    tcImports.GetImportedAssemblies()
    |> List.filter (fun a -> a.FSharpViewOfMetadata.AssemblyName = name)
    |> List.length

let private findCcu (tcImports: TcImports) name =
    tcImports.FindCcuFromAssemblyRef(CompilationThreadToken(), range0, ILAssemblyRef.Create(name, None, None, false, None, None))

/// Runs each action on its own thread. Every read of a watched assembly waits until `parties` readers
/// of it arrive (or 3 s pass), so concurrent loads overlap. Returns the read count per name.
let private runWithReadBarrier (names: string list) parties (actions: (unit -> unit) list) =
    let run = obj ()
    let barriers = names |> List.map (fun n -> n, new Barrier(parties)) |> dict
    let reads = ConcurrentDictionary<string, int>()
    let original = AssemblyReader

    AssemblyReader <-
        { new IAssemblyReader with
            member _.GetILModuleReader(path, opts) =
                let name = Path.GetFileNameWithoutExtension path

                if obj.ReferenceEquals(currentRun.Value, run) && barriers.ContainsKey name then
                    reads.AddOrUpdate(name, 1, (fun _ n -> n + 1)) |> ignore
                    barriers[name].SignalAndWait(TimeSpan.FromSeconds 3.) |> ignore

                original.GetILModuleReader(path, opts) }

    try
        let start = new Barrier(actions.Length)

        let tasks =
            [| for action in actions ->
                   Task.Factory.StartNew(
                       (fun () ->
                           currentRun.Value <- run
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
    let tcImports = buildTcImportsWith true ignore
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
    let tcImports = buildTcImportsWith (case <> "noImplicitResolution") ignore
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

let private withTempDir (test: string -> unit) =
    let dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    Directory.CreateDirectory dir |> ignore

    try
        test dir
    finally
        try
            Directory.Delete(dir, true)
        with _ ->
            ()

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

let private copyAs (file: string) dir name =
    let target = Directory.CreateDirectory(Path.Combine(dir, "lib")).FullName
    File.Copy(file, Path.Combine(target, name))
    target

let private buildOver lib (configure: TcConfigBuilder -> unit) =
    buildWith true (fun builder ->
        builder.AddIncludePath(range0, lib, lib)
        builder.parallelReferenceResolution <- ParallelReferenceResolution.On
        configure builder)

[<Fact>]
let ``Implicitly loading a file whose assembly refers to the file's name returns`` () =
    withTempDir (fun dir ->
        let foo = compileLibrary dir "Foo" "module Foo\ntype T = { X: int }\n" []
        let bar = compileLibrary dir "Bar" "module Bar\nlet f (t: Foo.T) = t.X\n" [ foo ]
        // lib/Foo.dll holds assembly Bar, whose signature refers to Foo
        let _, _, tcImports = buildOver (copyAs bar dir "Foo.dll") ignore

        let lookup = Task.Run(fun () -> findCcu tcImports "Foo")
        Assert.True(lookup.Wait(TimeSpan.FromSeconds 30.), "loading Foo.dll did not return")
        Assert.Equal(1, importCount tcImports "Bar"))

[<Fact>]
let ``Concurrent loads of two files whose assemblies refer to each other's file names return`` () =
    withTempDir (fun dir ->
        let foo = compileLibrary dir "Foo" "module Foo\ntype T = { X: int }\n" []
        let baz = compileLibrary dir "Baz" "module Baz\ntype T = { X: int }\n" []
        // lib/Foo.dll holds Bar, which refers to Baz; lib/Baz.dll holds Qux, which refers to Foo
        let lib = copyAs (compileLibrary dir "Bar" "module Bar\nlet f (t: Baz.T) = t.X\n" [ baz ]) dir "Foo.dll"
        copyAs (compileLibrary dir "Qux" "module Qux\nlet f (t: Foo.T) = t.X\n" [ foo ]) dir "Baz.dll" |> ignore
        let registered = new Barrier(2)
        let imported = ConcurrentDictionary<string, bool>()

        // Each file's first import waits, once registering, until the other's is registering too
        let loader =
            { new IXmlDocumentationInfoLoader with
                member _.TryLoad assemblyFileName =
                    let file = Path.GetFileName assemblyFileName

                    if (file = "Foo.dll" || file = "Baz.dll") && imported.TryAdd(file, false) then
                        imported[file] <- registered.SignalAndWait(TimeSpan.FromSeconds 5.)

                    None }

        let _, _, tcImports = buildOver lib (fun builder -> builder.xmlDocInfoLoader <- Some loader)

        runWithReadBarrier [] 1 [ for name in [ "Foo"; "Baz" ] -> fun () -> findCcu tcImports name |> ignore ]
        |> ignore

        Assert.True(imported.Count = 2 && Seq.forall id imported.Values, "the imports did not overlap")
        Assert.Equal(1, importCount tcImports "Bar")
        Assert.Equal(1, importCount tcImports "Qux"))

/// Imports over lib/Foo.dll that call onImport while registering Foo.dll, with its resolutions and an explicit and implicit load
let private overFoo dir (onImport: TcImports -> unit) =
    let lib = copyAs (compileLibrary dir "Foo" "module Foo\ntype T = { X: int }\n" []) dir "Foo.dll"
    let imports = ref Unchecked.defaultof<TcImports>

    let loader =
        { new IXmlDocumentationInfoLoader with
            member _.TryLoad assemblyFileName =
                if Path.GetFileName assemblyFileName = "Foo.dll" then
                    onImport imports.Value

                None }

    let tcConfig, tcGlobals, tcImports =
        buildOver lib (fun builder -> builder.xmlDocInfoLoader <- Some loader)

    imports.Value <- tcImports
    let ctok = CompilationThreadToken()
    let tcEnv, _ = FSharp.Compiler.ParseAndCheckInputs.GetInitialTcEnv("Test", range0, tcConfig, tcImports, tcGlobals)

    let resolutions () =
        tcImports.ResolveAssemblyReference(
            ctok,
            AssemblyReference(range0, Path.Combine(lib, "Foo.dll"), None),
            ResolveAssemblyReferenceMode.ReportErrors
        )

    let explicitLoad () =
        let _, asms = RequireReferences(ctok, tcImports, tcEnv, "Test", resolutions ())
        (List.exactlyOne asms).FSharpViewOfMetadata

    let implicitLoad () =
        match findCcu tcImports "Foo" with
        | ResolvedCcu ccu -> ccu
        | UnresolvedCcu n -> failwith $"{n} was not resolved"

    tcImports, resolutions, explicitLoad, implicitLoad

let private waitingForCcuRegistration (tcImports: TcImports) =
    SpinWait.SpinUntil((fun () -> tcImports.CcuRegistrationWaiters > 0), TimeSpan.FromSeconds 30.)

[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``Concurrent explicit and implicit loads of one assembly resolve to the same ccu`` (explicitFirst: bool) =
    withTempDir (fun dir ->
        let firstImporting = new ManualResetEventSlim()
        let secondWaited = ref false

        // The first load to import Foo.dll waits between registering its binary and its ccu for the second to wait for it
        let tcImports, _, explicitLoad, implicitLoad =
            overFoo dir (fun tcImports ->
                if not firstImporting.IsSet then
                    firstImporting.Set()
                    secondWaited.Value <- waitingForCcuRegistration tcImports)

        let first, second =
            if explicitFirst then
                explicitLoad, implicitLoad
            else
                implicitLoad, explicitLoad

        let firstLoad = Task.Run first
        Assert.True(firstImporting.Wait(TimeSpan.FromSeconds 30.), "the first load did not import Foo.dll")
        let secondLoad = Task.Run second

        Assert.True(Task.WaitAll([| firstLoad :> Task; secondLoad |], TimeSpan.FromSeconds 60.), "the loads did not finish")
        Assert.True(secondWaited.Value, "the second load did not wait for the first to register Foo")
        Assert.Same(firstLoad.Result, secondLoad.Result)
        Assert.Equal(1, importCount tcImports "Foo")
        Assert.True(tcImports.DllTable.ContainsKey "Foo"))

[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``A load that looks up its own assembly while registering it returns`` (isExplicit: bool) =
    withTempDir (fun dir ->
        let tcImports, _, explicitLoad, implicitLoad =
            overFoo dir (fun tcImports -> findCcu tcImports "Foo" |> ignore)

        let run = if isExplicit then explicitLoad else implicitLoad
        let load = Task.Run run

        Assert.True(load.Wait(TimeSpan.FromSeconds 30.), "the load did not return")
        Assert.Equal(1, importCount tcImports "Foo"))

[<Fact>]
let ``Cancelling an explicit load waiting for another load to register the assembly returns`` () =
    withTempDir (fun dir ->
        let firstImporting = new ManualResetEventSlim()
        let releaseFirst = new ManualResetEventSlim()

        let tcImports, resolutions, _, implicitLoad =
            overFoo dir (fun _ ->
                if not firstImporting.IsSet then
                    firstImporting.Set()
                    releaseFirst.Wait(TimeSpan.FromSeconds 60.) |> ignore)

        let firstLoad = Task.Run implicitLoad
        Assert.True(firstImporting.Wait(TimeSpan.FromSeconds 30.), "the first load did not import Foo.dll")

        use cts = new CancellationTokenSource()

        let explicitLoad =
            Async.StartAsTask(
                tcImports.RegisterAndImportReferencedAssemblies(CompilationThreadToken(), resolutions ()),
                cancellationToken = cts.Token
            )

        Assert.True(waitingForCcuRegistration tcImports, "the explicit load did not wait for the first to register Foo")
        cts.Cancel()

        let returned =
            try
                explicitLoad.Wait(TimeSpan.FromSeconds 10.)
            with :? AggregateException ->
                true

        releaseFirst.Set()
        Assert.True(returned, "the cancelled load did not return")
        Assert.True(explicitLoad.IsCanceled)
        Assert.True(firstLoad.Wait(TimeSpan.FromSeconds 30.), "the first load did not finish"))
