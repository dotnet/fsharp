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

let private buildTcImportsFrom (builder: TcConfigBuilder) implicitlyResolveAssemblies (configure: TcConfigBuilder -> unit) =
    builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver ()
    builder.implicitlyResolveAssemblies <- implicitlyResolveAssemblies
    configure builder
    let tcConfigP = TcConfigProvider.Constant(TcConfig.Create(builder, validate = false))
    TcImports.BuildTcImports(tcConfigP, new DependencyProvider()) |> Async.RunSynchronously |> snd

let private buildTcImportsWith implicitlyResolveAssemblies configure =
    buildTcImportsFrom (getArbitraryTcConfigBuilder ()) implicitlyResolveAssemblies configure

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

/// The ccu the argument type of `moduleName.valName` refers to, as LibB's `f (t: LibA.T)` refers to LibA
let private argumentTypeCcu (ccu: CcuThunk) moduleName valName =
    let modul = ccu.Contents.ModuleOrNamespaceType.AllEntitiesByLogicalMangledName[moduleName]

    match modul.ModuleOrNamespaceType.AllValsByLogicalName[valName].Type with
    | TType_fun(TType_app(tcref, _, _), _, _) -> tcref.nlr.Ccu
    | ty -> failwith $"unexpected type %A{ty}"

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
let ``A project's own copy of a system assembly is not replaced by the copy the framework base loaded`` () =
    let name = unloadedNames.Head
    let tcImports = buildTcImports true
    let frameworkCopy = (resolvedCcu (findCcu tcImports name)).FileName.Value
    Assert.Equal(1, importCount tcImports.Base.Value name)

    withTempDir (fun dir ->
        let ownCopy = Path.Combine(dir, Path.GetFileName frameworkCopy)
        File.Copy(frameworkCopy, ownCopy)
        let sibling = buildSiblingTcImportsWith tcImports ignore
        let found = ConcurrentBag<string option>()

        let reads =
            runWithReadBarrier
                (ReadRun([ name ], 1))
                [
                    fun () ->
                        // Resolved but not yet loaded, as a lookup by simple name finds it
                        sibling.TryResolveAssemblyReference(
                            CompilationThreadToken(),
                            AssemblyReference(range0, ownCopy, None),
                            ResolveAssemblyReferenceMode.Speculative
                        )
                        |> ignore

                        found.Add (resolvedCcu (findCcu sibling name)).FileName
                ]

        Assert.Equal<string option>([ Some ownCopy ], found)
        // Its identity and its import share one read, held by the sibling rather than the base
        Assert.Equal(1, reads[name]))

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

/// LibB refers to LibA, which refers to LibZ; LibC refers to none
let private compileLibs dir =
    let libZ = compileLibrary dir "LibZ" "module LibZ\ntype U = { Y: int }\n" []
    let libA = compileLibrary dir "LibA" "module LibA\ntype T = { X: int; Z: LibZ.U }\n" [ libZ ]
    let libB = compileLibrary dir "LibB" "module LibB\nlet f (t: LibA.T) = t.X\n" [ libA ]
    compileLibrary dir "LibC" "module LibC\nlet x = 1\n" [] |> ignore
    libA, libB

let private refersToLoadedLibA libB =
    not (argumentTypeCcu libB "LibB" "f").IsUnresolvedReference

[<Fact>]
let ``An orphan fixup waiting for an assembly being loaded leaves it fixed up when that load returns`` () =
    withTempDir (fun dir ->
        let libA, libB = compileLibs dir
        let held = new ManualResetEventSlim()
        let release = new ManualResetEventSlim()
        let holds = ref 1
        let libBCcu = ref None
        let libCThread: Thread ref = ref null
        let fixedUpByLibALoad = ConcurrentBag<bool>()
        let blockedBeforeRelease = ConcurrentBag<bool>()

        let releaseOnceBlocked () =
            blockedBeforeRelease.Add(
                SpinWait.SpinUntil((fun () -> libCThread.Value.ThreadState.HasFlag ThreadState.WaitSleepJoin), TimeSpan.FromSeconds 30.)
            )

            release.Set()

        // Holds LibA's import after its read and before its ccu is registered, until LibC's import blocks in its
        // orphan fixup of LibB, which waits for LibA. LibA's load imports LibZ after fixing up orphans, still
        // within that load.
        let loader =
            { new IXmlDocumentationInfoLoader with
                member _.TryLoad assemblyFileName =
                    match Path.GetFileNameWithoutExtension assemblyFileName with
                    | "LibA" when Interlocked.Exchange(&holds.contents, 0) = 1 ->
                        held.Set()
                        release.Wait(TimeSpan.FromSeconds 30.) |> ignore
                    | "LibC" -> Task.Run(Action releaseOnceBlocked) |> ignore
                    | "LibZ" -> fixedUpByLibALoad.Add(refersToLoadedLibA libBCcu.Value.Value)
                    | _ -> ()

                    None }

        // LibB's reference to LibA stays an orphan fixup while LibA cannot be resolved
        let hiddenLibA = libA + ".hidden"
        File.Move(libA, hiddenLibA)

        let tcImports =
            buildTcImportsWith true (fun builder ->
                builder.AddReferencedAssemblyByPath(range0, libB)
                builder.AddIncludePath(range0, dir, dir)
                builder.xmlDocInfoLoader <- Some loader)

        File.Move(hiddenLibA, libA)
        libBCcu.Value <- Some(resolvedCcu (findCcu tcImports "LibB"))

        let reads =
            runWithReadBarrier
                (ReadRun([ "LibA" ], 1))
                [
                    fun () -> findCcu tcImports "LibA" |> ignore
                    fun () ->
                        Assert.True(held.Wait(TimeSpan.FromSeconds 30.), "LibA was not imported")
                        libCThread.Value <- Thread.CurrentThread
                        findCcu tcImports "LibC" |> ignore
                ]

        Assert.Equal<bool>([ true ], blockedBeforeRelease)
        Assert.Equal<bool>([ true ], fixedUpByLibALoad)
        Assert.Equal(1, reads["LibA"])
        Assert.Equal(1, importCount tcImports "LibA"))

[<Fact>]
let ``A lookup of an assembly being imported waits until its references are fixed up`` () =
    withTempDir (fun dir ->
        compileLibs dir |> ignore
        let tcImports = buildTcImportsWith true (fun builder -> builder.AddIncludePath(range0, dir, dir))
        let run = ReadRun([ "LibA" ], 2)
        let fixedUpWhenFound = ConcurrentBag<bool>()

        runWithReadBarrier
            run
            [
                // Importing LibB implicitly loads LibA, whose read is held
                fun () -> findCcu tcImports "LibB" |> ignore
                fun () ->
                    run.WaitUntilRead "LibA"
                    fixedUpWhenFound.Add(refersToLoadedLibA (resolvedCcu (findCcu tcImports "LibB")))
            ]
        |> ignore

        Assert.Equal<bool>([ true ], fixedUpWhenFound))

[<Fact>]
let ``Implicitly loading a file whose assembly refers to the file's name returns`` () =
    withTempDir (fun dir ->
        let fooDir = Path.Combine(dir, "foo")
        Directory.CreateDirectory fooDir |> ignore
        let foo = compileLibrary dir "Foo" "module Foo\ntype T = { X: int }\n" []
        let bar = compileLibrary dir "Bar" "module Bar\nlet f (t: Foo.T) = t.X\n" [ foo ]
        // Foo.dll holds assembly Bar, whose signature refers to Foo
        File.Copy(bar, Path.Combine(fooDir, "Foo.dll"))

        let tcImports =
            buildTcImportsWith true (fun builder ->
                builder.AddIncludePath(range0, fooDir, fooDir)
                builder.parallelReferenceResolution <- ParallelReferenceResolution.On)

        let lookup = Task.Run(fun () -> findCcu tcImports "Foo")
        Assert.True(lookup.Wait(TimeSpan.FromSeconds 30.), "loading Foo.dll did not return")
        Assert.Equal(1, importCount tcImports "Bar"))

[<Theory>]
[<InlineData("loaded")>]
[<InlineData("resolvable")>]
let ``A system assembly referring to an assembly only the project loads or resolves is imported in the project``
    (dependency: string)
    =
    withTempDir (fun dir ->
        // A reference pack directory makes any assembly in it a system assembly
        let sysDir = Path.Combine(dir, "Microsoft.NETCore.App.Ref")
        let depDir = Path.Combine(dir, "deps")
        Directory.CreateDirectory sysDir |> ignore
        Directory.CreateDirectory depDir |> ignore
        let libDep = compileLibrary depDir "LibDep" "module LibDep\ntype T = { X: int }\n" []
        compileLibrary sysDir "LibSys" "module LibSys\nlet f (t: LibDep.T) = t.X\n" [ libDep ] |> ignore

        let tcImports =
            if dependency = "loaded" then
                buildTcImportsWith true (fun builder ->
                    builder.AddReferencedAssemblyByPath(range0, libDep)
                    builder.AddIncludePath(range0, sysDir, sysDir))
            else
                // Only this project's include paths reach LibDep, which nothing has loaded yet
                let framework = buildTcImportsWith true (fun builder -> builder.AddIncludePath(range0, sysDir, sysDir))

                buildSiblingTcImportsWith framework (fun builder ->
                    builder.AddIncludePath(range0, sysDir, sysDir)
                    builder.AddIncludePath(range0, depDir, depDir))

        let libSys = resolvedCcu (findCcu tcImports "LibSys")

        Assert.Equal(0, importCount tcImports.Base.Value "LibSys")
        Assert.False((argumentTypeCcu libSys "LibSys" "f").IsUnresolvedReference))

[<Fact>]
let ``An assembly rebuilt after its identity was read is imported as rebuilt`` () =
    withTempDir (fun dir ->
        let lib = compileLibrary dir "LibR" "module LibR\nlet before = 1\n" []
        let ctok = CompilationThreadToken()
        // Read into memory, so the file can be rebuilt in place
        let builder = { getArbitraryTcConfigBuilder () with reduceMemoryUsage = ReduceMemoryFlag.No }
        let tcImports = buildTcImportsFrom builder true ignore

        tcImports.TryResolveAssemblyReference(ctok, AssemblyReference(range0, lib, None), ResolveAssemblyReferenceMode.Speculative)
        |> ignore

        Assert.Equal(Some lib, tcImports.TryFindExistingFullyQualifiedPathBySimpleAssemblyName(ctok, "LibR"))
        compileLibrary dir "LibR" "module LibR\nlet after = 1\n" [] |> ignore
        File.SetLastWriteTimeUtc(lib, DateTime.UtcNow.AddMinutes 1.)

        let libR = resolvedCcu (findCcu tcImports "LibR")
        let modul = libR.Contents.ModuleOrNamespaceType.AllEntitiesByLogicalMangledName["LibR"]
        Assert.True(modul.ModuleOrNamespaceType.AllValsByLogicalName.ContainsKey "after"))
