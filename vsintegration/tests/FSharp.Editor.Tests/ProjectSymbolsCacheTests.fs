// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open System
open System.Collections.Concurrent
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

    let private take (queue: BlockingCollection<'T>) =
        let mutable item = Unchecked.defaultof<'T>
        Assert.True(queue.TryTake(&item, TimeSpan.FromSeconds 30.), "nothing was started")
        item

    let private eventually (condition: unit -> bool) =
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds 30.))

    let private newSymbols () =
        {
            Types = [||]
            ReferencedAssemblies = [||]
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
            RoslynTestHelpers.CreateSolution [ RoslynTestHelpers.CreateProjectInfo projectId "App.fsproj" [ document ] ]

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

        member _.Change(kind, edit: Solution -> Solution) =
            let previous = solution
            solution <- edit previous

            cache.OnWorkspaceChanged(
                if kind < WorkspaceChangeKind.ProjectAdded then
                    WorkspaceChangeEventArgs(kind, previous, solution)
                else
                    WorkspaceChangeEventArgs(kind, previous, solution, projectId, document.Id)
            )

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
        scenario.Change(WorkspaceChangeKind.ProjectChanged, edit)

        Assert.False(scenario.Cache.Contains projectId)
        Assert.Equal(((if changesRootRows then package + 1u else package), content + 1u), scenario.Counters)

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
