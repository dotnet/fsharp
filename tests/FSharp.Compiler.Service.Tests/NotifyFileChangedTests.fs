// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

// One of the tests replaces the FileSystem, which is a global shared resource.
[<Xunit.Collection(nameof FSharp.Test.NotThreadSafeResourceCollection)>]
module FSharp.Compiler.Service.Tests.NotifyFileChangedTests

open System
open System.Collections.Concurrent
open System.Diagnostics
open System.IO
open System.Threading.Tasks
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.IO
open FSharp.Compiler.Text
open FSharp.Compiler.Service.Tests.Common
open FSharp.Test.Assert
open Xunit

#nowarn "57"

/// Projects whose changes a private checker sees only after NotifyFileChanged: the sources live in memory and reach it
/// through DocumentSource.Custom, or are files that always have the same time. Counts the builders created for these
/// projects and for no others.
type private Workspace([<Struct>] ?useTransparentCompiler: bool, [<Struct>] ?projectCacheSize: int, [<Struct>] ?onDisk: bool) =
    // Unique, so the project names are too: tests running in parallel share the process and the activity source
    let directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    let sources = ConcurrentDictionary<string, string>(StringComparer.Ordinal)
    let onDisk = defaultValueArg onDisk false
    let created = ConcurrentQueue<string>()
    let mutable onCreating: string -> unit = ignore

    let listener =
        new ActivityListener(
            ShouldListenTo = (fun source -> source.Name = ActivityNames.FscSourceName),
            Sample = (fun _ -> ActivitySamplingResult.AllData),
            ActivityStarted =
                (fun activity ->
                    if activity.OperationName = "BackgroundCompiler.CreateOneIncrementalBuilder" then
                        match activity.GetTagItem Activity.Tags.project with
                        | :? string as project when project.StartsWith(directory, StringComparison.Ordinal) ->
                            created.Enqueue project
                            onCreating project
                        | _ -> ())
        )

    let mutable beforeRead: string -> Async<unit> = fun _ -> async.Return()

    let checker =
        FSharpChecker.Create(
            ?useTransparentCompiler = ValueOption.toOption useTransparentCompiler,
            ?projectCacheSize = ValueOption.toOption projectCacheSize,
            documentSource =
                if onDisk then
                    DocumentSource.FileSystem
                else
                    DocumentSource.Custom(fun path ->
                        async {
                            do! beforeRead path

                            match sources.TryGetValue path with
                            | true, text -> return Some(SourceText.ofString text)
                            | _ -> return None
                        })
        )

    do
        Directory.CreateDirectory directory |> ignore
        ActivitySource.AddActivityListener listener

    member _.Checker = checker

    member _.BuildersCreated = created.Count

    member _.BeforeRead
        with set value = beforeRead <- value

    member _.OnCreating
        with set value = onCreating <- value

    member _.Path(name: string) = Path.Combine(directory, name)

    member this.Write(name: string, text: string, [<Struct>] ?fileTime: DateTime) =
        let path = this.Path name

        if onDisk then
            File.WriteAllText(path, text)
            File.SetLastWriteTimeUtc(path, defaultValueArg fileTime (DateTime(2020, 1, 1)))
        else
            sources[path] <- text

    /// A project of one file, Name.fs, referencing other projects and assemblies
    member this.Project(name: string, text: string, [<Struct>] ?references: FSharpProjectOptions array, [<Struct>] ?assemblies: string array) =
        let references = defaultValueArg references [||]
        let assemblies = defaultValueArg assemblies [||]
        let fileName = this.Path $"{name}.fs"
        this.Write($"{name}.fs", text)

        let outputOf (options: FSharpProjectOptions) =
            Path.ChangeExtension(options.ProjectFileName, ".dll")

        let args =
            [|
                yield! mkProjectCommandLineArgsSilent (this.Path $"{name}.dll", [||])
                for reference in references -> $"-r:{outputOf reference}"
                for assembly in assemblies -> $"-r:{assembly}"
            |]

        { checker.GetProjectOptionsFromCommandLineArgs(this.Path $"{name}.fsproj", args) with
            SourceFiles = [| fileName |]
            ReferencedProjects =
                [|
                    for reference in references -> FSharpReferencedProject.FSharpReference(outputOf reference, reference)
                |]
        }

    interface IDisposable with
        member _.Dispose() =
            listener.Dispose()

            try
                Directory.Delete(directory, true)
            with _ ->
                ()

let private errorsOf (diagnostics: FSharpDiagnostic[]) =
    diagnostics
    |> Seq.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
    |> Seq.map _.Message
    |> Seq.toArray

/// The only error is about the name that the change removed
let private shouldBeOnlyAbout (name: string) (errors: string[]) =
    Assert.Contains(name, Assert.Single errors, StringComparison.Ordinal)

let private check (checker: FSharpChecker) (options: FSharpProjectOptions) =
    async {
        let! results = checker.ParseAndCheckProject options

        let values =
            [|
                for entity in results.AssemblySignature.Entities do
                    for value in entity.MembersFunctionsAndValues -> value.DisplayName
            |]

        return values, errorsOf results.Diagnostics
    }

/// A references B, which references C
let private chain (workspace: Workspace) =
    let c = workspace.Project("C", "module C\nlet fromC = 1\n")
    let b = workspace.Project("B", "module B\nlet fromB = C.fromC\n", [| c |])
    let a = workspace.Project("A", "module A\nlet fromA = B.fromB\n", [| b |])
    a, b, c

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Concurrent notifications for versions of options without a build create no builder`` (useTransparentCompiler: bool) =
    async {
        use workspace = new Workspace(useTransparentCompiler = useTransparentCompiler)
        let a, b, c = chain workspace

        do!
            [|
                for stamp in 1L .. 10L do
                    for options in [| a; b; c |] do
                        workspace.Checker.NotifyFileChanged(options.SourceFiles[0], { options with Stamp = Some stamp })
            |]
            |> Async.Parallel
            |> Async.Ignore

        workspace.BuildersCreated |> shouldEqual 0
    }

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``The next check sees the text of a notified file`` (useTransparentCompiler: bool) =
    async {
        use workspace = new Workspace(useTransparentCompiler = useTransparentCompiler)
        let options = workspace.Project("A", "module A\nlet before = 1\n")
        let! values, _ = check workspace.Checker options
        values |> shouldEqual [| "before" |]

        workspace.Write("A.fs", "module A\nlet after = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "A.fs", options)

        let! values, _ = check workspace.Checker options
        values |> shouldEqual [| "after" |]
    }

[<Fact>]
let ``The background parse reads a notified file once`` () =
    async {
        use workspace = new Workspace()
        let options = workspace.Project("A", "module A\nlet x = 1\n")
        let! _ = check workspace.Checker options

        workspace.Write("A.fs", "module A\nlet x = (\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "A.fs", options)

        let reads = ConcurrentQueue<string>()
        workspace.BeforeRead <- fun path -> async { reads.Enqueue path }

        for _ in 1..2 do
            let! results = workspace.Checker.GetBackgroundParseResultsForFileInProject(workspace.Path "A.fs", options)
            errorsOf results.Diagnostics |> shouldNotBeEmpty

        let! _ = workspace.Checker.GetBackgroundCheckResultsForFileInProject(workspace.Path "A.fs", options)
        Assert.Single reads |> shouldEqual (workspace.Path "A.fs")
    }

[<Fact>]
let ``The next check sees the text of a notified file on disk whose time is the same`` () =
    async {
        use workspace = new Workspace(onDisk = true)
        let options = workspace.Project("A", "module A\nlet before = 1\n")
        let! values, _ = check workspace.Checker options
        values |> shouldEqual [| "before" |]

        workspace.Write("A.fs", "module A\nlet after = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "A.fs", options)

        let! values, _ = check workspace.Checker options
        values |> shouldEqual [| "after" |]
    }

[<Fact>]
let ``A notification for another version of the options reaches the builder of the project`` () =
    async {
        use workspace = new Workspace()

        let first =
            { workspace.Project("A", "module A\nlet before = 1\n") with
                Stamp = Some 1L
            }

        let second = { first with Stamp = Some 2L }
        let! _ = check workspace.Checker first

        workspace.Write("A.fs", "module A\nlet after = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "A.fs", second)
        workspace.BuildersCreated |> shouldEqual 1

        let! values, _ = check workspace.Checker first
        values |> shouldEqual [| "after" |]
        let! values, _ = check workspace.Checker second
        values |> shouldEqual [| "after" |]
    }

/// Fails instead of hanging when the notification waits for a build that the test holds back
let private notifyDuringBuild (workspace: Workspace) name (options: FSharpProjectOptions) =
    task {
        let notifying =
            workspace.Checker.NotifyFileChanged(workspace.Path name, options) |> Async.StartAsTask

        let! first = Task.WhenAny(notifying, Task.Delay(TimeSpan.FromSeconds 30.))
        Assert.True(obj.ReferenceEquals(notifying, first), "the notification waited for the build")
        do! notifying
    }

[<Fact>]
let ``A notification that arrives while the builder is being created is not lost`` () : Task =
    task {
        use workspace = new Workspace()
        let b = workspace.Project("B", "module B\nlet fromB = 1\n")
        let a = workspace.Project("A", "module A\nlet before = B.fromB\n", [| b |])

        // Creating the builder of A checks B, so holding the text of B back holds the creation
        let reading = TaskCompletionSource<unit>()
        let release = TaskCompletionSource<unit>()

        workspace.BeforeRead <-
            fun path ->
                async {
                    if path = workspace.Path "B.fs" then
                        reading.TrySetResult() |> ignore
                        do! Async.AwaitTask release.Task
                }

        let checking = check workspace.Checker a |> Async.StartAsTask

        try
            let! first = Task.WhenAny(reading.Task, checking, Task.Delay(TimeSpan.FromSeconds 30.))
            Assert.True(obj.ReferenceEquals(reading.Task, first), "the creation of the builder did not read B")
            workspace.Write("A.fs", "module A\nlet after = B.fromB\n")
            do! notifyDuringBuild workspace "A.fs" a
        finally
            release.TrySetResult() |> ignore

        let! values, _ = checking
        values |> shouldEqual [| "after" |]
    }

[<Fact>]
let ``A notification for a file outside the project of the builder is ignored`` () =
    async {
        use workspace = new Workspace()
        let options = workspace.Project("A", "module A\nlet x = 1\n")
        let! _ = check workspace.Checker options

        do! workspace.Checker.NotifyFileChanged(workspace.Path "NotThere.fs", options)
    }

/// Gives a project the same stamp every time it is built, unless a change shows in it
let private anAssembly = [| PathRelativeToTestAssembly "CSharp_Analysis.dll" |]

/// A references B and uses its only value
let private pair (workspace: Workspace) =
    let b =
        workspace.Project("B", "module B\nlet fromB = 1\n", assemblies = anAssembly)

    let a = workspace.Project("A", "module A\nlet fromA = B.fromB\n", [| b |])
    a, b

/// The build of B is dropped before or after the notification, and may be made again before A is asked
[<Theory>]
[<InlineData(true, false)>]
[<InlineData(true, true)>]
[<InlineData(false, true)>]
let ``A change in a referenced project reaches the project referencing it``
    (droppedBeforeNotification: bool, checkReferencedFirst: bool)
    =
    async {
        use workspace = new Workspace()
        let a, b = pair workspace
        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        if droppedBeforeNotification then
            workspace.Checker.ClearCache [| b |]

        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)

        if not droppedBeforeNotification then
            workspace.Checker.ClearCache [| b |]

        if checkReferencedFirst then
            let! values, _ = check workspace.Checker b
            values |> shouldEqual [| "renamed" |]

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

[<Fact>]
let ``A change notified with another form of the path reaches the project referencing it`` () =
    async {
        use workspace = new Workspace()
        let a, b = pair workspace
        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        workspace.Checker.ClearCache [| b |]
        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path(Path.Combine(".", "B.fs")), b)

        let! _ = check workspace.Checker b
        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

let private withFileSystem fileSystem action =
    async {
        let originalFileSystem = FileSystem
        FileSystem <- fileSystem

        try
            do! action
        finally
            FileSystem <- originalFileSystem
    }

[<Fact>]
let ``A check in the middle of a notification does not hide the change from the referencing project`` () =
    async {
        use workspace = new Workspace()
        let a, b = pair workspace
        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        // Not the path in SourceFiles, so every step of the notification asks the file system for the full one
        let notified = workspace.Path(Path.Combine(".", "B.fs"))
        let checks = ref 0

        let checking =
            { new DefaultFileSystem() with
                override _.GetFullPathShim path =
                    if path = notified then
                        check workspace.Checker a |> Async.RunSynchronously |> ignore
                        checks.Value <- checks.Value + 1

                    Path.GetFullPath path
            }

        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(notified, b) |> withFileSystem checking

        Assert.NotEqual(0, checks.Value)
        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

/// A references B, whose sources may be only in its arguments, as GetProjectOptionsFromCommandLineArgs leaves them
let private pairWithSourcesIn place (workspace: Workspace) =
    let a, b = pair workspace

    let withArguments arguments =
        let b =
            { b with
                SourceFiles = [||]
                OtherOptions = [| yield! b.OtherOptions; yield! arguments |]
            }

        workspace.Project("A", "module A\nlet fromA = B.fromB\n", [| b |]), b

    match place with
    | "arguments" -> withArguments b.SourceFiles
    | "response file" ->
        let responseFile = workspace.Path "B.rsp"
        File.WriteAllLines(responseFile, b.SourceFiles)
        withArguments [| $"@{responseFile}" |]
    | _ -> a, b

[<Theory>]
[<InlineData("arguments")>]
[<InlineData("response file")>]
let ``A change reaches the project referencing one whose sources are only in its arguments`` (place: string) =
    async {
        use workspace = new Workspace()
        let a, b = pairWithSourcesIn place workspace
        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        workspace.Checker.ClearCache [| b |]
        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)

        let! _ = check workspace.Checker b
        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

/// Checks a project and drops another one while its source is read, so the project that imports it finds no build to take
/// the time from
let private checkDropping (workspace: Workspace) dropped options =
    async {
        workspace.BeforeRead <-
            fun path ->
                async {
                    if path = Path.ChangeExtension(dropped.ProjectFileName, ".fs") then
                        workspace.Checker.ClearCache [| dropped |]
                }

        let! _, errors = check workspace.Checker options
        errors |> shouldBeEmpty
        workspace.BeforeRead <- fun _ -> async.Return()
    }

[<Theory>]
[<InlineData("SourceFiles")>]
[<InlineData("arguments")>]
[<InlineData("response file")>]
let ``A change reaches a project that took the contents of a build dropped in the meantime`` (place: string) =
    async {
        use workspace = new Workspace()
        let a, b = pairWithSourcesIn place workspace
        do! checkDropping workspace b a
        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

[<Fact>]
let ``A change reaches a project through one that has no build`` () =
    async {
        use workspace = new Workspace()
        let c = workspace.Project("C", "module C\nlet value = 1\n")
        let b = workspace.Project("B", "module B\nlet fromB = C.value\n", [| c |])
        let a = workspace.Project("A", "module A\nlet fromA: int = B.fromB\n", [| b |])

        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)
        do! checkDropping workspace b a

        workspace.Write("C.fs", "module C\nlet value = \"text\"\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "C.fs", c)

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "string"
    }

[<Fact>]
let ``A change reaches a project while the build of the one it references is being created`` () : Task =
    task {
        use workspace = new Workspace()
        let a, b, c = chain workspace
        do! checkDropping workspace b a

        // Creating the builder of B checks C, so holding the text of C back holds the creation
        workspace.Checker.ClearCache [| c |]
        let reading = TaskCompletionSource<unit>()
        let release = TaskCompletionSource<unit>()
        let recreatingA = TaskCompletionSource<unit>()

        workspace.OnCreating <-
            fun project ->
                if project = a.ProjectFileName then
                    recreatingA.TrySetResult() |> ignore

        workspace.BeforeRead <-
            fun path ->
                async {
                    if path = workspace.Path "C.fs" then
                        reading.TrySetResult() |> ignore
                        do! Async.AwaitTask release.Task
                }

        let checkingB = check workspace.Checker b |> Async.StartAsTask

        let checkingA =
            task {
                try
                    let! first = Task.WhenAny(reading.Task, checkingB, Task.Delay(TimeSpan.FromSeconds 30.))
                    Assert.True(obj.ReferenceEquals(reading.Task, first), "the creation of the builder did not read C")

                    workspace.Write("B.fs", "module B\nlet renamed = C.fromC\n")
                    do! notifyDuringBuild workspace "B.fs" b

                    // A either sees the change and builds again, or gives the stale answer, which needs no build of B
                    let checkingA = check workspace.Checker a |> Async.StartAsTask
                    let! first = Task.WhenAny(recreatingA.Task, checkingA, Task.Delay(TimeSpan.FromSeconds 30.))
                    Assert.True(obj.ReferenceEquals(recreatingA.Task, first), "A did not see the change of B")
                    return checkingA
                finally
                    release.TrySetResult() |> ignore
            }

        let! checkingA = checkingA
        let! _, errors = checkingA
        errors |> shouldBeOnlyAbout "fromB"
        let! _ = checkingB
        ()
    }

[<Fact>]
let ``A change of a linked file reaches every project that has it`` () =
    async {
        use workspace = new Workspace()
        let a, b = pair workspace

        let linking =
            { workspace.Project("C", "") with
                SourceFiles = b.SourceFiles
            }

        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", linking)

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

[<Theory>]
[<InlineData("SourceFiles")>]
[<InlineData("arguments")>]
[<InlineData("response file")>]
let ``A change notified for the project that links the file reaches one that took the contents from a dropped build``
    (place: string)
    =
    async {
        use workspace = new Workspace()
        let a, b = pairWithSourcesIn place workspace

        let linking =
            { workspace.Project("C", "") with
                SourceFiles = [| workspace.Path "B.fs" |]
            }

        do! checkDropping workspace b a
        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", linking)

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

[<Fact>]
let ``A change of a source that only an earlier version of a project has reaches the one that references that version`` () =
    async {
        use workspace = new Workspace()
        let a, b = pair workspace

        let linking =
            { workspace.Project("C", "") with
                SourceFiles = b.SourceFiles
            }

        do! checkDropping workspace b a
        workspace.Write("D.fs", "module D\nlet fromD = 1\n")

        let! _, errors =
            check
                workspace.Checker
                { b with
                    SourceFiles = [| workspace.Path "D.fs" |]
                }

        errors |> shouldBeEmpty
        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", linking)

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

[<Fact>]
let ``A project sees that the build it took the contents from was dropped, whatever that build references`` () =
    async {
        use workspace = new Workspace()
        let a, b, c = chain workspace

        // The stamp of B comes from C, which has no build
        do! workspace.Checker.NotifyFileChanged(workspace.Path "C.fs", c)
        do! checkDropping workspace c a

        workspace.Write("B.fs", "module B\nlet renamed = C.fromC\n")
        workspace.Checker.ClearCache [| b |]

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

/// The times of the file are later than now and than the time of the assembly that its project references
[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``A change on disk after a notification reaches the project referencing it, notified or with another time`` (notified: bool) =
    async {
        use workspace = new Workspace(onDisk = true)
        let a, b = pair workspace
        let fileTime = DateTime(2100, 1, 1)
        workspace.Write("B.fs", "module B\nlet fromB = 1\n", fileTime)
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)
        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        workspace.Write("B.fs", "module B\nlet renamed = 1\n", (if notified then fileTime else fileTime.AddDays 1.))

        if notified then
            do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

/// A project of First.fs, which has one value, and Second.fs
let private twoFiles (workspace: Workspace) second =
    let first =
        workspace.Project("First", "module First\nlet before = 1\n", assemblies = anAssembly)

    workspace.Write("Second.fs", second)

    { first with
        SourceFiles = [| yield! first.SourceFiles; workspace.Path "Second.fs" |]
    }

/// A references a project of two files and uses the value of the first
let private pairWithTwoFiles (workspace: Workspace) =
    let b = twoFiles workspace "module Second\nlet x = 1\n"
    workspace.Project("A", "module A\nlet fromA = First.before\n", [| b |]), b

[<Fact>]
let ``A later change notified in the middle of a notification does not hide the earlier one`` () =
    async {
        use workspace = new Workspace()
        let a, b = pairWithTwoFiles workspace
        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        let notified = workspace.Path(Path.Combine(".", "First.fs"))

        let notifyingSecond =
            { new DefaultFileSystem() with
                override _.GetFullPathShim path =
                    if path = notified then
                        workspace.Checker.NotifyFileChanged(workspace.Path "Second.fs", b)
                        |> Async.RunSynchronously

                        check workspace.Checker a |> Async.RunSynchronously |> ignore
                        workspace.Write("First.fs", "module First\nlet after = 1\n")

                    Path.GetFullPath path
            }

        do! workspace.Checker.NotifyFileChanged(notified, b) |> withFileSystem notifyingSecond

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "before"
    }

[<Fact>]
let ``A later change that a check sees does not hide an earlier one that it missed`` () =
    async {
        use workspace = new Workspace(onDisk = true)
        let a, b = pairWithTwoFiles workspace
        let! _ = check workspace.Checker b

        let second = workspace.Path "Second.fs"
        let notified = ref false

        // The check of B has the time of the first file when it asks for the time of the second
        let changingBoth =
            { new DefaultFileSystem() with
                override _.GetLastWriteTimeShim path =
                    if path = second && not notified.Value then
                        notified.Value <- true
                        workspace.Write("First.fs", "module First\nlet after = 1\n")

                        for changed in b.SourceFiles do
                            workspace.Checker.NotifyFileChanged(changed, b) |> Async.RunSynchronously

                    File.GetLastWriteTimeUtc path
            }

        do! check workspace.Checker a |> Async.Ignore |> withFileSystem changingBoth
        Assert.True notified.Value

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "before"
    }

let private textOfSecond = "module Second\nlet y = First.before\n"

let private errorsOfCheck answer =
    match answer with
    | FSharpCheckFileAnswer.Succeeded(results: FSharpCheckFileResults) -> errorsOf results.Diagnostics
    | FSharpCheckFileAnswer.Aborted -> failwith "the check was aborted"

let private checkSecond (workspace: Workspace) options =
    async {
        let! _, answer =
            workspace.Checker.ParseAndCheckFileInProject(workspace.Path "Second.fs", 0, SourceText.ofString textOfSecond, options)

        return errorsOfCheck answer
    }

[<Fact>]
let ``A change of an earlier file reaches the check of a later one after the build was dropped`` () =
    async {
        // One build at a time: checking another project drops the build, but not the checks of its files
        use workspace = new Workspace(projectCacheSize = 1)
        let options = twoFiles workspace textOfSecond

        let! errors = checkSecond workspace options
        errors |> shouldBeEmpty
        let! _ = check workspace.Checker (workspace.Project("Other", "module Other\nlet x = 1\n"))

        workspace.Write("First.fs", "module First\nlet after = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "First.fs", options)

        let! _ = check workspace.Checker options
        let! errors = checkSecond workspace options
        errors |> shouldBeOnlyAbout "before"
    }

[<Fact>]
let ``A change of an earlier file reaches the check of a later one after a stale check of it`` () =
    async {
        use workspace = new Workspace()
        let options = twoFiles workspace textOfSecond
        let! _ = check workspace.Checker options
        let second = workspace.Path "Second.fs"
        let! parsed = workspace.Checker.GetBackgroundParseResultsForFileInProject(second, options)

        workspace.Write("First.fs", "module First\nlet after = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "First.fs", options)

#nowarn "44"
        let! stale = workspace.Checker.CheckFileInProjectAllowingStaleCachedResults(parsed, second, 0, textOfSecond, options)
#warnon "44"
        stale |> Option.map errorsOfCheck |> shouldEqual (Some [||])

        let! _ = check workspace.Checker options
        let! errors = checkSecond workspace options
        errors |> shouldBeOnlyAbout "before"
    }
