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

    /// Called on every read in the run, before its barrier
    member val BeforeRead: string -> unit = ignore with get, set

    member run.OnRead name =
        run.BeforeRead name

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

/// Another project's imports over the same framework base, importing its own non-framework references
let private buildSiblingTcImportsWith (tcImports: TcImports) (configure: TcConfigBuilder -> unit) =
    let builder = getArbitraryTcConfigBuilder ()
    builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver ()
    builder.implicitlyResolveAssemblies <- true
    configure builder
    let tcConfig = TcConfig.Create(builder, validate = false)
    let _, nonFrameworkReferences, knownUnresolved = TcAssemblyResolutions.SplitNonFoundationalResolutions tcConfig

    TcImports.BuildNonFrameworkTcImports(
        TcConfigProvider.Constant tcConfig,
        tcImports.Base.Value,
        nonFrameworkReferences,
        knownUnresolved,
        new DependencyProvider()
    )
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

/// The ccu the type of field `typeName.fieldName` in `moduleName` refers to, as LibA's `T.Z` refers to LibZ
let private fieldTypeCcu (ccu: CcuThunk) moduleName typeName fieldName =
    let modul = ccu.Contents.ModuleOrNamespaceType.AllEntitiesByLogicalMangledName[moduleName]
    let tycon = modul.ModuleOrNamespaceType.AllEntitiesByLogicalMangledName[typeName]

    match (tycon.GetFieldByName fieldName).Value.FormalType with
    | TType_app(tcref, _, _) -> tcref.nlr.Ccu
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

        // Holds LibA's import after its read and before its ccu is registered, until LibC's load blocks waiting for
        // LibA's. LibA's load imports LibZ after fixing up orphans, still within that load.
        let loader =
            { new IXmlDocumentationInfoLoader with
                member _.TryLoad assemblyFileName =
                    match Path.GetFileNameWithoutExtension assemblyFileName with
                    | "LibA" when Interlocked.Exchange(&holds.contents, 0) = 1 ->
                        held.Set()
                        release.Wait(TimeSpan.FromSeconds 30.) |> ignore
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
                        Task.Run(Action releaseOnceBlocked) |> ignore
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
[<InlineData("loadedOverBaseCopy")>]
[<InlineData("promotedBySibling")>]
[<InlineData("promotedThroughAnotherSystemAssemblyBySibling")>]
[<InlineData("transitivelyResolvable")>]
[<InlineData("typeProvider")>]
let ``A system assembly is imported in the project unless the framework base binds what it refers to as the project does``
    (case: string)
    =
    withTempDir (fun dir ->
        // A reference pack directory makes any assembly in it a system assembly
        let sysDir = Path.Combine(dir, "Microsoft.NETCore.App.Ref")
        let depDir = Path.Combine(dir, "deps")
        let ownDir = Path.Combine(dir, "own")
        let leafDir = Path.Combine(dir, "leaf")

        for d in [ sysDir; depDir; ownDir; leafDir ] do
            Directory.CreateDirectory d |> ignore

        // Only the project resolves LibLeaf, which LibDep refers to in the transitive case
        let libLeaf = compileLibrary leafDir "LibLeaf" "module LibLeaf\ntype U = { Y: int }\n" []

        let depSource, depReferences =
            if case = "transitivelyResolvable" then
                "module LibDep\ntype T = { X: int; L: LibLeaf.U }\n", [ libLeaf ]
            else
                "module LibDep\ntype T = { X: int }\n", []

        let libDep = compileLibrary depDir "LibDep" depSource depReferences
        let ownLibDep = compileLibrary ownDir "LibDep" depSource depReferences

        let providerAttribute =
            if case = "typeProvider" then
                "[<assembly: FSharp.Core.CompilerServices.TypeProviderAssembly>]\ndo ()\n"
            else
                ""

        let libSys =
            compileLibrary sysDir "LibSys" $"module LibSys\n{providerAttribute}let f (t: LibDep.T) = t.X\ntype S = {{ V: int }}\n" [ libDep ]

        // LibSys2 refers to LibSys only, which refers to LibDep
        compileLibrary sysDir "LibSys2" "module LibSys2\nlet g (s: LibSys.S) = s.V\n" [ libSys ] |> ignore

        let configure references includes (builder: TcConfigBuilder) =
            for r in references do
                builder.AddReferencedAssemblyByPath(range0, r)

            for d in includes do
                builder.AddIncludePath(range0, d, d)

        let framework includes = buildTcImportsWith true (configure [] includes)

        let tcImports =
            match case with
            | "loaded" -> buildTcImportsWith true (configure [ libDep ] [ sysDir ])
            | "resolvable" -> buildSiblingTcImportsWith (framework [ sysDir ]) (configure [] [ sysDir; depDir ])
            | "loadedOverBaseCopy" ->
                let framework = framework [ sysDir; depDir ]
                findCcu framework.Base.Value "LibDep" |> resolvedCcu |> ignore
                buildSiblingTcImportsWith framework (configure [ ownLibDep ] [ sysDir ])
            | "promotedBySibling"
            | "promotedThroughAnotherSystemAssemblyBySibling" ->
                let framework = framework [ sysDir; depDir ]
                let promoted = if case = "promotedBySibling" then "LibSys" else "LibSys2"

                findCcu (buildSiblingTcImportsWith framework (configure [] [ sysDir; depDir ])) promoted
                |> resolvedCcu
                |> ignore

                Assert.Equal(1, importCount framework.Base.Value promoted)
                let tcImports = buildSiblingTcImportsWith framework (configure [ ownLibDep ] [ sysDir ])

                if promoted = "LibSys2" then
                    let baseLibSys2 = resolvedCcu (findCcu framework.Base.Value promoted)
                    Assert.NotSame(baseLibSys2.Contents, (resolvedCcu (findCcu tcImports promoted)).Contents)

                tcImports
            | "transitivelyResolvable" ->
                buildSiblingTcImportsWith (framework [ sysDir; depDir ]) (configure [] [ sysDir; depDir; leafDir ])
            | _ -> buildSiblingTcImportsWith (framework [ sysDir; depDir ]) (configure [] [ sysDir; depDir ])

        let libSys = resolvedCcu (findCcu tcImports "LibSys")

        let promotedBySibling = case.StartsWith("promoted", StringComparison.Ordinal)

        if not promotedBySibling then
            Assert.Equal(0, importCount tcImports.Base.Value "LibSys")

        let projectLibDep = (resolvedCcu (findCcu tcImports "LibDep")).FileName

        if case = "loadedOverBaseCopy" || promotedBySibling then
            Assert.Equal(Some ownLibDep, projectLibDep)

        Assert.Equal(projectLibDep, (argumentTypeCcu libSys "LibSys" "f").FileName))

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

let private subDir dir (name: string) =
    Directory.CreateDirectory(Path.Combine(dir, name)).FullName

let private copyAs (file: string) dir name =
    let path = Path.Combine(dir, name)
    File.Copy(file, path)
    path

[<Fact>]
let ``Concurrent loads of a file holding an assembly under another name and of that assembly resolve it`` () =
    withTempDir (fun dir ->
        let src, lib = subDir dir "src", subDir dir "lib"
        let bar = compileLibrary src "Bar" "module Bar\nlet x = 1\n" []
        copyAs bar lib "Bar.dll" |> ignore
        copyAs bar lib "Foo.dll" |> ignore
        let held = new ManualResetEventSlim()
        let readingBar = new ManualResetEventSlim()

        let tcImports =
            buildTcImportsWith true (fun builder ->
                builder.AddIncludePath(range0, lib, lib)
                builder.xmlDocInfoLoader <- Some(holdingImportOf "Foo" held))

        // The project's load of Bar.dll reads it until the base's load of Foo.dll has registered assembly Bar
        let run = ReadRun([], 1)

        run.BeforeRead <-
            fun name ->
                if name = "Bar" then
                    readingBar.Set()
                    held.Wait(TimeSpan.FromSeconds 5.) |> ignore

        let resolved = ConcurrentBag<bool>()

        runWithReadBarrier
            run
            [
                fun () -> resolved.Add (findCcu tcImports "Bar").IsResolvedCcu
                fun () ->
                    Assert.True(readingBar.Wait(TimeSpan.FromSeconds 30.), "Bar.dll was not read")
                    findCcu tcImports.Base.Value "Foo" |> ignore
            ]
        |> ignore

        Assert.Equal<bool>([ true ], resolved))

[<Fact>]
let ``A project's import referring to an assembly the framework base is still fixing up sees it fixed up`` () =
    withTempDir (fun dir ->
        compileLibs dir |> ignore
        let tcImports = buildTcImportsWith true (fun builder -> builder.AddIncludePath(range0, dir, dir))
        let baseReadingLibZ = new ManualResetEventSlim()
        let projectDone = new ManualResetEventSlim()

        // The base's import of LibA reads LibZ to fix up LibA's reference to it, after LibA's ccu is registered
        let run = ReadRun([], 1)

        run.BeforeRead <-
            fun name ->
                if name = "LibZ" && not baseReadingLibZ.IsSet then
                    baseReadingLibZ.Set()
                    projectDone.Wait(TimeSpan.FromSeconds 5.) |> ignore

        let libZResolved = ConcurrentBag<bool>()

        runWithReadBarrier
            run
            [
                fun () -> findCcu tcImports.Base.Value "LibA" |> ignore
                fun () ->
                    Assert.True(baseReadingLibZ.Wait(TimeSpan.FromSeconds 30.), "LibZ was not read")
                    let libA = argumentTypeCcu (resolvedCcu (findCcu tcImports "LibB")) "LibB" "f"
                    libZResolved.Add(not (fieldTypeCcu libA "LibA" "T" "Z").IsUnresolvedReference)
                    projectDone.Set()
            ]
        |> ignore

        Assert.Equal<bool>([ true ], libZResolved))

[<Fact>]
let ``Concurrent loads of two files whose assemblies refer to each other's file names return`` () =
    withTempDir (fun dir ->
        let src, lib = subDir dir "src", subDir dir "lib"
        let foo = compileLibrary src "Foo" "module Foo\ntype T = { X: int }\n" []
        let baz = compileLibrary src "Baz" "module Baz\ntype T = { X: int }\n" []
        // Foo.dll holds Bar, which refers to Baz; Baz.dll holds Qux, which refers to Foo
        copyAs (compileLibrary src "Bar" "module Bar\nlet f (t: Baz.T) = t.X\n" [ baz ]) lib "Foo.dll" |> ignore
        copyAs (compileLibrary src "Qux" "module Qux\nlet f (t: Foo.T) = t.X\n" [ foo ]) lib "Baz.dll" |> ignore
        let registered = new Barrier(2)
        let imported = ConcurrentDictionary<string, unit>()

        // Each file's first import waits, once registered, until the other's is registered too
        let loader =
            { new IXmlDocumentationInfoLoader with
                member _.TryLoad assemblyFileName =
                    let file = Path.GetFileName assemblyFileName

                    if (file = "Foo.dll" || file = "Baz.dll") && imported.TryAdd(file, ()) then
                        registered.SignalAndWait(TimeSpan.FromSeconds 5.) |> ignore

                    None }

        let tcImports =
            buildTcImportsWith true (fun builder ->
                builder.AddIncludePath(range0, lib, lib)
                builder.xmlDocInfoLoader <- Some loader)

        runWithReadBarrier (ReadRun([], 1)) [ for name in [ "Foo"; "Baz" ] -> fun () -> findCcu tcImports name |> ignore ]
        |> ignore

        Assert.Equal(1, importCount tcImports "Bar")
        Assert.Equal(1, importCount tcImports "Qux"))

type private UnstampedFileSystem() =
    inherit DefaultFileSystem()

    override _.GetLastWriteTimeShim _ = raise (NotSupportedException "no write times")

/// A host's reader, supplying assemblies without the file system
let private bytesReader =
    { new Shim.IAssemblyReader with
        member _.GetILModuleReader(fileName, options) =
            OpenILModuleReaderFromBytes fileName (File.ReadAllBytes fileName) options }

[<Fact>]
let ``An implicit load imports an assembly whose write time the file system cannot supply`` () =
    let tcImports = buildTcImports true
    let originalFileSystem, originalReader = FileSystem, Shim.AssemblyReader
    FileSystem <- UnstampedFileSystem()
    Shim.AssemblyReader <- bytesReader

    try
        Assert.True((findCcu tcImports unloadedNames.Head).IsResolvedCcu)
    finally
        FileSystem <- originalFileSystem
        Shim.AssemblyReader <- originalReader

[<Theory>]
[<InlineData("registeredUnderAnotherName")>]
[<InlineData("renamedOwnCopy")>]
[<InlineData("unrelatedFileOfThatName")>]
[<InlineData("ownCopyNotYetResolved")>]
[<InlineData("ownSystemCopyNotYetResolved")>]
let ``A sibling's own copy of an assembly the framework base loaded implicitly takes precedence`` (case: string) =
    withTempDir (fun dir ->
        let src, baseDir, ownDir = subDir dir "src", subDir dir "base", subDir dir "own"
        let foo = compileLibrary src "Foo" "module Foo\nlet x = 1\n" []
        let bar = compileLibrary src "Bar" "module Bar\nlet x = 1\n" []
        let other = compileLibrary src "Other" "module Other\nlet x = 1\n" []
        let reference path (builder: TcConfigBuilder) = builder.AddReferencedAssemblyByPath(range0, path)

        // The base loads Foo.dll, which holds Bar in the first case and Foo otherwise
        let baseFile =
            copyAs (if case = "registeredUnderAnotherName" then bar else foo) baseDir "Foo.dll"

        let tcImports = buildTcImportsWith true (fun builder -> builder.AddIncludePath(range0, baseDir, baseDir))
        findCcu tcImports.Base.Value "Foo" |> ignore

        let name, configure, expected =
            match case with
            | "registeredUnderAnotherName" ->
                let own = copyAs bar ownDir "Bar.dll"
                "Bar", reference own, own
            | "renamedOwnCopy" ->
                let own = copyAs foo ownDir "Renamed.dll"
                "Foo", reference own, own
            | "unrelatedFileOfThatName" -> "Foo", reference (copyAs other ownDir "Foo.dll"), baseFile
            | "ownSystemCopyNotYetResolved" ->
                // A reference pack directory other than the base's makes the sibling's copy a system assembly too
                let packDir = subDir ownDir "Microsoft.NETCore.App.Ref"
                let own = copyAs foo packDir "Foo.dll"
                "Foo", (fun builder -> builder.AddIncludePath(range0, packDir, packDir)), own
            | _ ->
                let own = copyAs foo ownDir "Foo.dll"
                "Foo", (fun builder -> builder.AddIncludePath(range0, ownDir, ownDir)), own

        let sibling = buildSiblingTcImportsWith tcImports configure
        Assert.Equal(Some expected, (resolvedCcu (findCcu sibling name)).FileName))

[<Fact>]
let ``A project's reference left unresolved is fixed up when a sibling loads its assembly into their framework base`` () =
    withTempDir (fun dir ->
        let sysDir = Path.Combine(dir, "Microsoft.NETCore.App.Ref")
        Directory.CreateDirectory sysDir |> ignore
        let libA = compileLibrary sysDir "LibA" "module LibA\ntype T = { X: int }\n" []
        let libB = compileLibrary dir "LibB" "module LibB\nlet f (t: LibA.T) = t.X\n" [ libA ]
        let includeSysDir (builder: TcConfigBuilder) = builder.AddIncludePath(range0, sysDir, sysDir)

        // LibB's reference to LibA stays an orphan fixup while LibA cannot be resolved
        let hiddenLibA = libA + ".hidden"
        File.Move(libA, hiddenLibA)

        let tcImports =
            buildTcImportsWith true (fun builder ->
                builder.AddReferencedAssemblyByPath(range0, libB)
                includeSysDir builder)

        File.Move(hiddenLibA, libA)
        let libBCcu = resolvedCcu (findCcu tcImports "LibB")
        Assert.False(refersToLoadedLibA libBCcu)

        findCcu (buildSiblingTcImportsWith tcImports includeSysDir) "LibA" |> resolvedCcu |> ignore

        Assert.Equal(1, importCount tcImports.Base.Value "LibA")
        Assert.True(refersToLoadedLibA libBCcu))

[<Fact>]
let ``A sibling referencing its own version of an assembly the framework base loaded implicitly sees only that version`` () =
    withTempDir (fun dir ->
        let baseDir, ownDir = subDir dir "base", subDir dir "own"
        compileLibrary baseDir "Foo" "module Foo\nlet onlyInBase = 1\n" [] |> ignore
        let own = compileLibrary ownDir "Foo" "module Foo\nlet onlyInOwn = 1\n" []
        let tcImports = buildTcImportsWith true (fun builder -> builder.AddIncludePath(range0, baseDir, baseDir))
        findCcu tcImports.Base.Value "Foo" |> resolvedCcu |> ignore

        let sibling =
            buildSiblingTcImportsWith tcImports (fun builder -> builder.AddReferencedAssemblyByPath(range0, own))

        let visible =
            sibling.GetImportedAssemblies()
            |> List.filter (fun a -> a.FSharpViewOfMetadata.AssemblyName = "Foo")
            |> List.map _.FSharpViewOfMetadata.FileName

        Assert.Equal<string option>([ Some own ], visible))

[<Fact>]
let ``A sibling with its own copy of an assembly the framework base loaded implicitly does not read the base's copy`` () =
    withTempDir (fun dir ->
        let baseDir, ownDir = subDir dir "base", subDir dir "own"
        let baseFile = compileLibrary baseDir "Foo" "module Foo\nlet x = 1\n" []
        let own = compileLibrary ownDir "Foo" "module Foo\nlet x = 1\n" []
        // Read into memory, so the base's file can be replaced
        let builder = { getArbitraryTcConfigBuilder () with reduceMemoryUsage = ReduceMemoryFlag.No }

        let tcImports =
            buildTcImportsFrom builder true (fun builder -> builder.AddIncludePath(range0, baseDir, baseDir))

        findCcu tcImports.Base.Value "Foo" |> resolvedCcu |> ignore
        File.WriteAllText(baseFile, "not an assembly")
        File.SetLastWriteTimeUtc(baseFile, DateTime.UtcNow.AddMinutes 1.)

        let sibling =
            buildSiblingTcImportsWith tcImports (fun builder -> builder.AddReferencedAssemblyByPath(range0, own))

        Assert.Equal(Some own, (resolvedCcu (findCcu sibling "Foo")).FileName))

type private OnDiskProjectReference(fileName: string) =
    interface IProjectReference with
        member _.FileName = fileName
        member _.EvaluateRawContents() = async { return ProjectAssemblyDataResult.Unavailable true }
        member _.TryGetLogicalTimeStamp _ = Some DateTime.UtcNow

[<Fact>]
let ``A sibling with an in-memory project reference looks up an assembly the framework base loaded implicitly`` () =
    withTempDir (fun dir ->
        let baseDir, projDir = subDir dir "base", subDir dir "proj"
        let baseFile = compileLibrary baseDir "Foo" "module Foo\nlet x = 1\n" []
        let proj = compileLibrary projDir "Proj" "module Proj\nlet y = 1\n" []
        let tcImports = buildTcImportsWith true (fun builder -> builder.AddIncludePath(range0, baseDir, baseDir))
        findCcu tcImports.Base.Value "Foo" |> resolvedCcu |> ignore

        let sibling =
            buildSiblingTcImportsWith tcImports (fun builder ->
                builder.projectReferences <- [ OnDiskProjectReference proj ]
                builder.AddReferencedAssemblyByPath(range0, proj))

        Assert.Equal(Some baseFile, (resolvedCcu (findCcu sibling "Foo")).FileName))

[<Fact>]
let ``A multi-module system assembly is imported in the project rather than the framework base`` () =
    withTempDir (fun dir ->
        let sysDir = subDir dir "Microsoft.NETCore.App.Ref"
        let corlib = Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof<obj>.Assembly.Location)

        let emit (compilation: Microsoft.CodeAnalysis.Compilation) path =
            use stream = File.Create path
            let result = compilation.Emit(stream: Stream)
            Assert.True(result.Success, $"%A{result.Diagnostics}")

        let modulePath = Path.Combine(sysDir, "LibModule.netmodule")

        emit
            (Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
                "LibModule",
                [ Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText "public class InModule {}" ],
                [ corlib ],
                Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.NetModule)
            ))
            modulePath

        let moduleRef = Microsoft.CodeAnalysis.ModuleMetadata.CreateFromFile(modulePath).GetReference()

        emit
            (Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
                "LibMM",
                [ Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText "public class InManifest {}" ],
                [ corlib; moduleRef ],
                Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary)
            ))
            (Path.Combine(sysDir, "LibMM.dll"))

        let includeSysDir (builder: TcConfigBuilder) = builder.AddIncludePath(range0, sysDir, sysDir)
        let tcImports = buildSiblingTcImportsWith (buildTcImportsWith true includeSysDir) includeSysDir

        findCcu tcImports "LibMM" |> resolvedCcu |> ignore
        Assert.Equal(0, importCount tcImports.Base.Value "LibMM")
        Assert.Equal(1, importCount tcImports "LibMM"))

[<Fact>]
let ``An assembly one sibling loads into their framework base is listed only in siblings that take it`` () =
    withTempDir (fun dir ->
        let sysDir = subDir dir "Microsoft.NETCore.App.Ref"
        // LibSys2 refers to LibSys, which the base loads along with it
        let libSys = compileLibrary sysDir "LibSys" "module LibSys\ntype S = { V: int }\n" []
        compileLibrary sysDir "LibSys2" "module LibSys2\nlet g (s: LibSys.S) = s.V\n" [ libSys ] |> ignore
        let includeSysDir (builder: TcConfigBuilder) = builder.AddIncludePath(range0, sysDir, sysDir)
        let loading = buildTcImportsWith true includeSysDir
        let other = buildSiblingTcImportsWith loading includeSysDir

        findCcu loading "LibSys2" |> resolvedCcu |> ignore

        for name in [ "LibSys"; "LibSys2" ] do
            Assert.Equal(1, importCount loading.Base.Value name)
            Assert.Equal(1, importCount loading name)
            Assert.Equal(0, importCount other name)

        findCcu other "LibSys2" |> resolvedCcu |> ignore

        for name in [ "LibSys"; "LibSys2" ] do
            Assert.Equal(1, importCount other name))

[<Fact>]
let ``An implicit load imports a system assembly whose closure has a file the reader cannot open`` () =
    withTempDir (fun dir ->
        let sysDir, depDir = subDir dir "Microsoft.NETCore.App.Ref", subDir dir "deps"
        // LibSys refers to LibDep only in a body, so importing LibSys never reads LibDep
        let libDep = compileLibrary depDir "LibDep" "module LibDep\nlet x = 1\n" []

        compileLibrary
            sysDir
            "LibSys"
            "module LibSys\n[<System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)>]\nlet f () = LibDep.x + 1\n"
            [ libDep ]
        |> ignore

        let includes (builder: TcConfigBuilder) =
            for d in [ sysDir; depDir ] do
                builder.AddIncludePath(range0, d, d)

        let tcImports = buildSiblingTcImportsWith (buildTcImportsWith true includes) includes
        let originalReader = Shim.AssemblyReader

        Shim.AssemblyReader <-
            { new Shim.IAssemblyReader with
                member _.GetILModuleReader(fileName, options) =
                    if Path.GetFileName fileName = "LibDep.dll" then
                        raise (BadImageFormatException "unreadable")

                    originalReader.GetILModuleReader(fileName, options) }

        try
            Assert.True((findCcu tcImports "LibSys").IsResolvedCcu)
            Assert.Equal(0, importCount tcImports.Base.Value "LibSys")
        finally
            Shim.AssemblyReader <- originalReader)