// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Editor.Tests.ProjectSnapshotCacheTests

open System
open System.Threading
open System.Threading.Tasks
open Xunit
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open FSharp.Editor.Tests.Helpers

type private GatedTextLoader(text: string, release: Task) =
    inherit TextLoader()

    let asked =
        TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

    member _.Asked = asked.Task

    override _.LoadTextAndVersionAsync(_options: LoadTextOptions, _cancellationToken: CancellationToken) : Task<TextAndVersion> =
        task {
            asked.TrySetResult() |> ignore
            do! release
            return TextAndVersion.Create(SourceText.From text, VersionStamp.Create())
        }

let private createProject () =
    RoslynTestHelpers.CreateSolution("module Test").Projects |> Seq.exactlyOne

let private createProjectWithGatedText (release: Task) =
    let projectId = ProjectId.CreateNewId()
    let loader = GatedTextLoader("module Test", release)

    let document =
        DocumentInfo.Create(DocumentId.CreateNewId projectId, "test.fs", loader = loader, filePath = "C:\\test.fs")

    let projectInfo =
        RoslynTestHelpers.CreateProjectInfo projectId "C:\\test.fsproj" [ document ]

    let solution = RoslynTestHelpers.CreateSolution [ projectInfo ]
    RoslynTestHelpers.SetProjectOptions projectId solution RoslynTestHelpers.DefaultProjectOptions
    loader, projectInfo, solution.GetProject projectId

let private snapshotOf (project: Project) =
    project.GetFSharpProjectSnapshot()
    |> CancellableTask.start CancellationToken.None

#nowarn "44" // `RegisterWorkspaceChangedHandler` gives no order between handlers

/// The handler registered here runs after the one that drops the snapshots.
let private waitForRemovalIn (workspace: Workspace) (change: unit -> unit) =
    use removed = new ManualResetEventSlim()

    use _ =
        workspace.WorkspaceChanged.Subscribe(fun args ->
            match args.Kind with
            | WorkspaceChangeKind.ProjectRemoved
            | WorkspaceChangeKind.SolutionRemoved
            | WorkspaceChangeKind.SolutionCleared -> removed.Set()
            | _ -> ())

    change ()
    Assert.True(removed.Wait(TimeSpan.FromSeconds 60.))

#warnon "44"

let private removeFromWorkspace (project: Project) =
    let workspace = project.Solution.Workspace

    waitForRemovalIn workspace (fun () -> Assert.True(workspace.TryApplyChanges(workspace.CurrentSolution.RemoveProject project.Id)))

let private reloadWorkspace (project: Project) (projectInfo: ProjectInfo) =
    let workspace = project.Solution.Workspace :?> AdhocWorkspace

    waitForRemovalIn workspace (fun () ->
        workspace.ClearSolution()

        workspace.AddSolution(SolutionInfo.Create(SolutionId.CreateNewId(), VersionStamp.Create(), "test.sln", [ projectInfo ]))
        |> ignore)

    workspace.CurrentSolution.GetProject project.Id

/// Runs `disturb` while the project's first snapshot request waits for the text of its document.
let private snapshotBuiltWhile (disturb: Project -> ProjectInfo -> unit) =
    task {
        let release =
            TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

        let loader, projectInfo, project = createProjectWithGatedText release.Task
        let pending = Task.Run(Func<Task<_>>(fun () -> snapshotOf project))
        do! loader.Asked

        disturb project projectInfo
        release.SetResult()

        let! built = pending
        return project, box built
    }

let private assertForgotten (project: Project) (previous: obj) =
    task {
        Assert.False(ProjectSnapshotCache.latest.ContainsKey project.Id)

        let! rebuilt = snapshotOf project
        Assert.NotSame(previous, rebuilt)
    }

[<Fact>]
let ``A project's snapshots are forgotten when it leaves the workspace, and a later request keeps none`` () : Task =
    task {
        let project = createProject ()

        let! first = snapshotOf project
        let! again = snapshotOf project
        Assert.Same(first, again)

        removeFromWorkspace project
        do! assertForgotten project first
        Assert.False(ProjectSnapshotCache.latest.ContainsKey project.Id)
    }

[<Fact>]
let ``A snapshot being built when its project leaves the workspace is not kept`` () : Task =
    task {
        let! project, built = snapshotBuiltWhile (fun project _ -> removeFromWorkspace project)
        do! assertForgotten project built
    }

[<Fact>]
let ``A snapshot being built when the solution is reloaded under the same project ids is not kept`` () : Task =
    task {
        let! project, built = snapshotBuiltWhile (fun project projectInfo -> reloadWorkspace project projectInfo |> ignore)

        Assert.True(project.Solution.Workspace.CurrentSolution.ContainsProject project.Id)
        do! assertForgotten project built
    }

[<Fact>]
let ``A project from before a reload keeps no snapshot and leaves the reloaded project's one alone`` () : Task =
    task {
        let _, projectInfo, outdated = createProjectWithGatedText Task.CompletedTask
        let! _ = snapshotOf outdated
        let reloaded = reloadWorkspace outdated projectInfo

        let! _ = snapshotOf outdated
        Assert.False(ProjectSnapshotCache.latest.ContainsKey outdated.Id)

        let! first = snapshotOf reloaded
        let! _ = snapshotOf outdated
        let kept, _, _, _, _ = ProjectSnapshotCache.latest[outdated.Id]
        Assert.Same(reloaded, kept)

        let! again = snapshotOf reloaded
        Assert.Same(first, again)
    }
