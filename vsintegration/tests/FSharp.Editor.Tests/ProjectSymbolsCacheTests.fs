// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open System
open System.Collections.Concurrent
open System.Collections.Immutable
open System.Threading
open System.Threading.Tasks

open Xunit

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor

open FSharp.Editor.Tests.Helpers

/// The test decides when a check starts, when it ends and what the workspace does in between.
module ProjectSymbolsCacheTests =

    let private projectId = ProjectId.CreateNewId()
    let private document = RoslynTestHelpers.CreateDocumentInfo projectId "File.fs" "1"

    /// The project references this one.
    let private libraryId = ProjectId.CreateNewId()

    let private libraryDocument =
        RoslynTestHelpers.CreateDocumentInfo libraryId "Library.fs" "1"

    let private take (queue: BlockingCollection<'T>) =
        let mutable item = Unchecked.defaultof<'T>
        Assert.True(queue.TryTake(&item, TimeSpan.FromSeconds 30.), "nothing was started")
        item

    let private eventually (condition: unit -> bool) =
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds 30.))

    let private newSymbols () =
        {
            Types = ImmutableArray.Empty
            ReferencedAssemblies = ImmutableArray.Empty
            IsListed = fun _ -> true
        }

    [<Sealed>]
    type private RunningCheck(project: Project, completion: TaskCompletionSource<ProjectSymbols>) =
        member _.Project = project

        member _.Text =
            project.GetDocument(document.Id).GetTextAsync().GetAwaiter().GetResult().ToString()

        member _.End symbols = completion.SetResult symbols
        member _.Fail() = completion.SetCanceled()

    [<Sealed>]
    type private Scenario() =
        let mutable solution =
            RoslynTestHelpers.CreateSolution
                [
                    RoslynTestHelpers.CreateProjectInfo libraryId "Library.fsproj" [ libraryDocument ]
                    (RoslynTestHelpers.CreateProjectInfo projectId "App.fsproj" [ document ])
                        .WithProjectReferences([ ProjectReference libraryId ])
                ]

        let checks = new BlockingCollection<RunningCheck>()
        let waits = new BlockingCollection<TaskCompletionSource<unit>>()

        let check project =
            let completion = TaskCompletionSource<ProjectSymbols>()
            checks.Add(RunningCheck(project, completion))
            completion.Task

        let waitBeforeRecheck () =
            let completion = TaskCompletionSource<unit>()
            waits.Add completion
            completion.Task :> Task

        let cache = new ProjectSymbolsCache((fun () -> solution), check, waitBeforeRecheck)

        member _.Cache = cache

        member _.Counters =
            cache.UpdateCounter ObjectListKind.Projects, cache.UpdateCounter ObjectListKind.Types

        member _.NextCheck() = take checks
        member _.EndWait() = (take waits).SetResult()

        member private _.Change(kind, edit: Solution -> Solution, changedProject, changedDocument) =
            let previous = solution
            solution <- edit previous

            cache.OnWorkspaceChanged(
                if kind < WorkspaceChangeKind.ProjectAdded then
                    WorkspaceChangeEventArgs(kind, previous, solution)
                else
                    WorkspaceChangeEventArgs(kind, previous, solution, changedProject, changedDocument)
            )

        member this.Change(kind, edit) =
            this.Change(kind, edit, projectId, document.Id)

        member this.ChangeLibrary(kind, edit) =
            this.Change(kind, edit, libraryId, libraryDocument.Id)

        member this.EditLibrary(text: string) =
            this.ChangeLibrary(WorkspaceChangeKind.DocumentChanged, _.WithDocumentText(libraryDocument.Id, SourceText.From text))

        member this.Edit(text: string) =
            this.Change(WorkspaceChangeKind.DocumentChanged, _.WithDocumentText(document.Id, SourceText.From text))

        /// Runs the first check to its end.
        member this.Check() =
            let symbols = newSymbols ()
            Assert.True((cache.TryGet projectId).IsNone)
            this.NextCheck().End symbols
            eventually (fun () -> cache.Contains projectId)
            symbols

    let private assertHolds (expected: ProjectSymbols) (cache: ProjectSymbolsCache) =
        match cache.TryGet projectId with
        | ValueSome symbols -> Assert.Same(expected, symbols)
        | ValueNone -> failwith "the project has no symbols"

    let private addReference (solution: Solution) =
        solution.AddMetadataReference(projectId, MetadataReference.CreateFromFile typeof<obj>.Assembly.Location)

    let private renameAssembly (solution: Solution) =
        solution.WithProjectAssemblyName(projectId, "Renamed")

    let private renameProject (solution: Solution) =
        solution.WithProjectName(projectId, "Renamed")

    let private replaceProject changesRootRows edit =
        let scenario = Scenario()
        scenario.Check() |> ignore

        let package, content = scenario.Counters
        let references = scenario.Cache.ReferencesVersion projectId
        scenario.Change(WorkspaceChangeKind.ProjectChanged, edit)

        Assert.False(scenario.Cache.Contains projectId)
        Assert.Equal(((if changesRootRows then package + 1u else package), content + 1u), scenario.Counters)
        Assert.NotEqual(references, scenario.Cache.ReferencesVersion projectId)

    [<Fact>]
    let ``A replaced project loses its symbols, but the root rows are not read again`` () = replaceProject false renameAssembly

    [<Fact>]
    let ``The root rows are read again when the references of a project change`` () = replaceProject true addReference

    [<Fact>]
    let ``The root rows are read again when a project is renamed`` () = replaceProject true renameProject

    [<Theory>]
    [<InlineData(WorkspaceChangeKind.ProjectChanged)>]
    [<InlineData(WorkspaceChangeKind.SolutionChanged)>]
    let ``A check is thrown away and run again when its project is replaced under it`` (kind: WorkspaceChangeKind) =
        let scenario = Scenario()
        Assert.True((scenario.Cache.TryGet projectId).IsNone)

        let first = scenario.NextCheck()
        scenario.Change(kind, renameAssembly)
        first.End(newSymbols ())

        let second = scenario.NextCheck()
        Assert.Equal("Renamed", second.Project.AssemblyName)
        Assert.False(scenario.Cache.Contains projectId)

        let symbols = newSymbols ()
        second.End symbols
        eventually (fun () -> scenario.Cache.Contains projectId)
        assertHolds symbols scenario.Cache

    [<Fact>]
    let ``Only the projects a change of the solution names lose their symbols`` () =
        let scenario = Scenario()
        let symbols = scenario.Check()

        scenario.Change(WorkspaceChangeKind.SolutionChanged, _.AddProject("Other", "Other", LanguageNames.CSharp).Solution)
        assertHolds symbols scenario.Cache

        scenario.Change(WorkspaceChangeKind.SolutionChanged, renameAssembly)
        Assert.False(scenario.Cache.Contains projectId)

    [<Fact>]
    let ``A check in flight brings nothing back after the solution is closed`` () =
        let scenario = Scenario()
        Assert.True((scenario.Cache.TryGet projectId).IsNone)

        let check = scenario.NextCheck()
        scenario.Change(WorkspaceChangeKind.SolutionCleared, _.RemoveProject(projectId))
        check.End(newSymbols ())

        Assert.False(SpinWait.SpinUntil((fun () -> scenario.Cache.Contains projectId), TimeSpan.FromMilliseconds 200.))

    [<Fact>]
    let ``A queued check reads the text of the last edit before it starts`` () =
        let scenario = Scenario()
        let first = scenario.Check()

        scenario.Edit "2"
        assertHolds first scenario.Cache
        scenario.Edit "3"
        scenario.EndWait()

        Assert.Equal("3", scenario.NextCheck().Text)

    [<Fact>]
    let ``What a check found is checked again when an edit came under it`` () =
        let scenario = Scenario()
        Assert.True((scenario.Cache.TryGet projectId).IsNone)

        let check = scenario.NextCheck()
        scenario.Edit "2"
        let symbols = newSymbols ()
        check.End symbols
        eventually (fun () -> scenario.Cache.Contains projectId)

        assertHolds symbols scenario.Cache
        scenario.EndWait()
        Assert.Equal("2", scenario.NextCheck().Text)

    [<Fact>]
    let ``Symbols do not outlive a failed check of a later edit`` () =
        let scenario = Scenario()
        let first = scenario.Check()

        scenario.Edit "2"
        assertHolds first scenario.Cache
        scenario.EndWait()

        let counters = scenario.Counters
        scenario.NextCheck().Fail()
        eventually (fun () -> not (scenario.Cache.Contains projectId))
        Assert.Equal(counters, scenario.Counters)

        Assert.True((scenario.Cache.TryGet projectId).IsNone)
        Assert.Equal("2", scenario.NextCheck().Text)

    /// Ends the check that the first look at stale symbols has queued.
    let private recheck (scenario: Scenario) previous =
        assertHolds previous scenario.Cache
        scenario.EndWait()
        let symbols = newSymbols ()
        scenario.NextCheck().End symbols

        let isCurrent () =
            match scenario.Cache.TryGet projectId with
            | ValueSome found -> obj.ReferenceEquals(found, symbols)
            | ValueNone -> false

        eventually isCurrent
        symbols

    let private libraryChanges: (string * (Scenario -> unit)) list =
        [
            "document", _.EditLibrary("2")
            "project", _.ChangeLibrary(WorkspaceChangeKind.ProjectChanged, _.WithProjectAssemblyName(libraryId, "Renamed"))
            "solution", _.ChangeLibrary(WorkspaceChangeKind.SolutionChanged, _.WithProjectAssemblyName(libraryId, "Renamed"))
            "removed project", _.ChangeLibrary(WorkspaceChangeKind.ProjectRemoved, _.RemoveProject(libraryId))
            "solution without the project", _.ChangeLibrary(WorkspaceChangeKind.SolutionChanged, _.RemoveProject(libraryId))
        ]

    [<Theory>]
    [<InlineData("document")>]
    [<InlineData("project")>]
    [<InlineData("solution")>]
    [<InlineData("removed project")>]
    let ``What a project declares is checked again in the projects that see it`` (change: string) =
        let scenario = Scenario()
        let first = scenario.Check()
        let _, content = scenario.Counters
        let references = scenario.Cache.ReferencesVersion projectId

        (libraryChanges |> List.find (fst >> (=) change) |> snd) scenario

        Assert.NotEqual(content, scenario.Counters |> snd)
        let invalidated = scenario.Cache.ReferencesVersion projectId
        Assert.NotEqual(references, invalidated)

        recheck scenario first |> ignore
        Assert.NotEqual(invalidated, scenario.Cache.ReferencesVersion projectId)

    [<Fact>]
    let ``Every later edit of a project nobody looks at reaches the projects that see it`` () =
        let scenario = Scenario()
        let first = scenario.Check()

        scenario.EditLibrary "2"
        let second = recheck scenario first

        let _, content = scenario.Counters
        scenario.EditLibrary "3"
        Assert.NotEqual(content, scenario.Counters |> snd)
        recheck scenario second |> ignore

    [<Fact>]
    let ``An edit of a referenced project is seen although the project itself was edited before`` () =
        let scenario = Scenario()
        let first = scenario.Check()
        scenario.Edit "2"

        let _, content = scenario.Counters
        let references = scenario.Cache.ReferencesVersion projectId
        scenario.EditLibrary "2"

        Assert.NotEqual(content, scenario.Counters |> snd)
        Assert.NotEqual(references, scenario.Cache.ReferencesVersion projectId)
        recheck scenario first |> ignore

    [<Fact>]
    let ``An edit in a project does not ask to read its references again`` () =
        let scenario = Scenario()
        let first = scenario.Check()
        let references = scenario.Cache.ReferencesVersion projectId

        scenario.Edit "2"
        recheck scenario first |> ignore
        Assert.Equal(references, scenario.Cache.ReferencesVersion projectId)

    [<Fact>]
    let ``An edit of a referenced project under a check is read by the next one`` () =
        let scenario = Scenario()
        Assert.True((scenario.Cache.TryGet projectId).IsNone)

        let check = scenario.NextCheck()
        scenario.EditLibrary "2"
        let symbols = newSymbols ()
        check.End symbols
        eventually (fun () -> scenario.Cache.Contains projectId)

        let references = scenario.Cache.ReferencesVersion projectId
        recheck scenario symbols |> ignore
        Assert.NotEqual(references, scenario.Cache.ReferencesVersion projectId)

    [<Theory>]
    [<InlineData(WorkspaceChangeKind.ProjectRemoved)>]
    [<InlineData(WorkspaceChangeKind.SolutionChanged)>]
    let ``Nothing is kept of a removed project, not even by a check in flight`` (kind: WorkspaceChangeKind) =
        let scenario = Scenario()
        scenario.Check() |> ignore
        scenario.Change(kind, _.RemoveProject(projectId))
        Assert.False(scenario.Cache.Contains projectId)

        let scenario = Scenario()
        Assert.True((scenario.Cache.TryGet projectId).IsNone)
        let check = scenario.NextCheck()
        scenario.Change(kind, _.RemoveProject(projectId))
        check.End(newSymbols ())
        Assert.False(SpinWait.SpinUntil((fun () -> scenario.Cache.Contains projectId), TimeSpan.FromMilliseconds 200.))

    [<Fact>]
    let ``An edit after a failed check is announced although one came under the check too`` () =
        let scenario = Scenario()
        let first = scenario.Check()

        scenario.Edit "2"
        assertHolds first scenario.Cache
        scenario.EndWait()

        let check = scenario.NextCheck()
        scenario.Edit "3"
        check.Fail()
        eventually (fun () -> not (scenario.Cache.Contains projectId))

        let _, content = scenario.Counters
        scenario.Edit "4"
        Assert.NotEqual(content, scenario.Counters |> snd)
