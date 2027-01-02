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

/// Projects whose sources live in memory and reach a private checker through DocumentSource.Custom, so that a change is
/// seen only after NotifyFileChanged. Counts the builders created for these projects and for no others.
type private Workspace(?useTransparentCompiler: bool, ?projectCacheSize: int) =
    // Unique, so the project names are too: tests running in parallel share the process and the activity source
    let directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    let sources = ConcurrentDictionary<string, string>(StringComparer.Ordinal)
    let created = ConcurrentQueue<string>()

    let listener =
        new ActivityListener(
            ShouldListenTo = (fun source -> source.Name = ActivityNames.FscSourceName),
            Sample = (fun _ -> ActivitySamplingResult.AllData),
            ActivityStarted =
                (fun activity ->
                    if activity.OperationName = "BackgroundCompiler.CreateOneIncrementalBuilder" then
                        match activity.GetTagItem Activity.Tags.project with
                        | :? string as project when project.StartsWith(directory, StringComparison.Ordinal) -> created.Enqueue project
                        | _ -> ())
        )

    let mutable beforeRead: string -> Async<unit> = fun _ -> async.Return()

    let checker =
        FSharpChecker.Create(
            ?useTransparentCompiler = useTransparentCompiler,
            ?projectCacheSize = projectCacheSize,
            documentSource =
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

    member _.Path(name: string) = Path.Combine(directory, name)

    member this.Write(name: string, text: string) = sources[this.Path name] <- text

    /// A project of one file, Name.fs, referencing other projects and assemblies
    member this.Project(name: string, text: string, ?references: FSharpProjectOptions array, ?assemblies: string array) =
        let references = defaultArg references [||]
        let assemblies = defaultArg assemblies [||]
        let fileName = this.Path $"{name}.fs"
        sources[fileName] <- text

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

[<Fact>]
let ``The next check sees the text of a notified file`` () =
    async {
        use workspace = new Workspace()
        let options = workspace.Project("A", "module A\nlet before = 1\n")
        let! values, _ = check workspace.Checker options
        values |> shouldEqual [| "before" |]

        workspace.Write("A.fs", "module A\nlet after = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "A.fs", options)

        let! values, _ = check workspace.Checker options
        values |> shouldEqual [| "after" |]
    }

[<Fact>]
let ``The background parse sees the text of a notified file`` () =
    async {
        use workspace = new Workspace()
        let options = workspace.Project("A", "module A\nlet x = 1\n")
        let! _ = check workspace.Checker options

        workspace.Write("A.fs", "module A\nlet x = (\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "A.fs", options)

        let! results = workspace.Checker.GetBackgroundParseResultsForFileInProject(workspace.Path "A.fs", options)
        errorsOf results.Diagnostics |> shouldNotBeEmpty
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

            let notifying =
                workspace.Checker.NotifyFileChanged(workspace.Path "A.fs", a) |> Async.StartAsTask

            let! first = Task.WhenAny(notifying, Task.Delay(TimeSpan.FromSeconds 30.))
            Assert.True(obj.ReferenceEquals(notifying, first), "the notification waited for the builder")
            do! notifying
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
        let originalFileSystem = FileSystem

        FileSystem <-
            { new DefaultFileSystem() with
                override _.GetFullPathShim path =
                    if path = notified then
                        check workspace.Checker a |> Async.RunSynchronously |> ignore
                        checks.Value <- checks.Value + 1

                    Path.GetFullPath path
            }

        try
            workspace.Write("B.fs", "module B\nlet renamed = 1\n")
            do! workspace.Checker.NotifyFileChanged(notified, b)
        finally
            FileSystem <- originalFileSystem

        Assert.NotEqual(0, checks.Value)
        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

[<Fact>]
let ``A change reaches the project referencing one whose sources are only in its arguments`` () =
    async {
        use workspace = new Workspace()
        let _, b = pair workspace

        // As GetProjectOptionsFromCommandLineArgs leaves them
        let b =
            { b with
                SourceFiles = [||]
                OtherOptions = [| yield! b.OtherOptions; yield! b.SourceFiles |]
            }

        let a = workspace.Project("A", "module A\nlet fromA = B.fromB\n", [| b |])
        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty

        workspace.Checker.ClearCache [| b |]
        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)

        let! _ = check workspace.Checker b
        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
    }

[<Fact>]
let ``A change reaches a project that took the contents of a build dropped in the meantime`` () =
    async {
        use workspace = new Workspace()
        let a, b = pair workspace

        // B is dropped while A imports it, so A finds no build to take the time from
        workspace.BeforeRead <-
            fun path ->
                async {
                    if path = workspace.Path "B.fs" then
                        workspace.Checker.ClearCache [| b |]
                }

        let! _, errors = check workspace.Checker a
        errors |> shouldBeEmpty
        workspace.BeforeRead <- fun _ -> async.Return()

        workspace.Write("B.fs", "module B\nlet renamed = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "B.fs", b)

        let! _, errors = check workspace.Checker a
        errors |> shouldBeOnlyAbout "fromB"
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

[<Fact>]
let ``A change of an earlier file reaches the check of a later one after the build was dropped`` () =
    async {
        // One build at a time: checking another project drops the build, but not the checks of its files
        use workspace = new Workspace(projectCacheSize = 1)
        let first =
            workspace.Project("First", "module First\nlet before = 1\n", assemblies = anAssembly)

        let second = workspace.Path "Second.fs"
        let text = "module Second\nlet y = First.before\n"
        workspace.Write("Second.fs", text)

        let options =
            { first with
                SourceFiles = [| yield! first.SourceFiles; second |]
            }

        let checkSecond () =
            async {
                match! workspace.Checker.ParseAndCheckFileInProject(second, 0, SourceText.ofString text, options) with
                | _, FSharpCheckFileAnswer.Succeeded results -> return errorsOf results.Diagnostics
                | _, FSharpCheckFileAnswer.Aborted -> return failwith "the check was aborted"
            }

        let! errors = checkSecond ()
        errors |> shouldBeEmpty
        let! _ = check workspace.Checker (workspace.Project("Other", "module Other\nlet x = 1\n"))

        workspace.Write("First.fs", "module First\nlet after = 1\n")
        do! workspace.Checker.NotifyFileChanged(workspace.Path "First.fs", options)

        let! _ = check workspace.Checker options
        let! errors = checkSecond ()
        errors |> shouldBeOnlyAbout "before"
    }
