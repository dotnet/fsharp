// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Diagnostics
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis

/// What the checker found in every project the tree asked about, and the counters that bring the shell back
/// for more. The shell, the workspace and finished checks come on different threads, so the state is read and
/// changed only under `gate`.
[<Sealed>]
type internal ProjectSymbolsCache
    (currentSolution: unit -> Solution, check: Project -> Task<ProjectSymbols>, waitBeforeRecheck: unit -> Task) =

    let gate = obj ()
    let symbols = Dictionary<ProjectId, ProjectSymbols>()

    /// Projects edited since a check read them.
    let stale = HashSet<ProjectId>()

    let checking = HashSet<ProjectId>()

    /// Projects replaced since the check in flight read them.
    let outdated = HashSet<ProjectId>()

    /// Projects whose referenced assemblies may hold something else than the last check found in them.
    let staleReferences = HashSet<ProjectId>()

    /// Those of them that the check in flight reads anew.
    let readingReferences = HashSet<ProjectId>()

    /// Every value is used once, so a version never comes back to one that a list has already seen.
    let referencesVersions = Dictionary<ProjectId, uint32>()

    let mutable lastReferencesVersion = 0u
    let mutable packageVersion = 0u
    let mutable contentVersion = 0u

    /// A whole-project check is heavy, and expanding a few nodes in a row queues several; keep the
    /// checker from being flooded while still making progress on the ones the user is looking at.
    let checkThrottle = new SemaphoreSlim(2)

    let bumpContent () = contentVersion <- contentVersion + 1u

    let bumpEverything () =
        packageVersion <- packageVersion + 1u
        bumpContent ()

    let bumpReferences projectId =
        lastReferencesVersion <- lastReferencesVersion + 1u
        referencesVersions[projectId] <- lastReferencesVersion

    /// Tells whether the version moved. The content counter, the one that the shell sees, has to move with it.
    let invalidateReferences projectId =
        let isNew = staleReferences.Add projectId

        if isNew then
            bumpReferences projectId

        isNew

    let drop projectId =
        symbols.Remove projectId |> ignore
        invalidateReferences projectId |> ignore

        if checking.Contains projectId then
            outdated.Add projectId |> ignore

    /// The marks of a project that is gone or starts anew go with its symbols.
    let remove projectId =
        drop projectId
        stale.Remove projectId |> ignore
        staleReferences.Remove projectId |> ignore

    /// The projects that see what this one declares, as `solution` has them.
    let dependentsOf (solution: Solution) projectId : seq<ProjectId> =
        if solution.ContainsProject projectId then
            solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject projectId
        else
            Seq.empty

    /// What a check found stays on show until the next one, as after an edit of the project itself.
    /// Tells whether any of the projects got a new mark.
    let markStale projectIds =
        let mutable isNew = false

        for projectId in projectIds do
            if symbols.ContainsKey projectId || checking.Contains projectId then
                let isNewEdit = stale.Add projectId

                if invalidateReferences projectId || isNewEdit then
                    isNew <- true

        isNew

    /// The marks go before the project is read: a change that comes later has to leave a new one.
    let readForCheck projectId =
        lock gate (fun () ->
            stale.Remove projectId |> ignore
            outdated.Remove projectId |> ignore

            if staleReferences.Remove projectId then
                readingReferences.Add projectId |> ignore)

        match currentSolution().GetProject(projectId: ProjectId) with
        | null -> ValueNone
        | project -> ValueSome project

    /// Tells whether the check has to run again because the project was replaced under it.
    let finishCheck projectId result =
        lock gate (fun () ->
            checking.Remove projectId |> ignore

            if outdated.Remove projectId then
                true
            else
                match result with
                | ValueSome projectSymbols ->
                    if readingReferences.Remove projectId || not (symbols.ContainsKey projectId) then
                        bumpReferences projectId

                    symbols[projectId] <- projectSymbols
                    bumpContent ()
                // The mark of the edit that asked for this check is gone, so the old symbols would pass for
                // current ones. The counters stay: the next edit or expansion tries again, not a refresh loop.
                // An edit moves them only when it leaves a new mark, so none is kept.
                | ValueNone ->
                    symbols.Remove projectId |> ignore
                    stale.Remove projectId |> ignore
                    staleReferences.Remove projectId |> ignore
                    readingReferences.Remove projectId |> ignore

                false)

    let rec startCheck projectId =
        let struct (starts, isRecheck) =
            lock gate (fun () -> struct (checking.Add projectId, symbols.ContainsKey projectId))

        if starts then
            backgroundTask {
                let mutable result = ValueNone

                try
                    // A typing burst coalesces into one check instead of one per keystroke.
                    if isRecheck then
                        do! waitBeforeRecheck ()

                    do! checkThrottle.WaitAsync()

                    try
                        match readForCheck projectId with
                        | ValueNone -> ()
                        | ValueSome project ->
                            let! projectSymbols = check project
                            result <- ValueSome projectSymbols
                    finally
                        checkThrottle.Release() |> ignore
                with
                // A project whose options are not ready raises this: a "not yet", not a failure.
                | :? OperationCanceledException -> ()
                | ex -> Trace.TraceError($"F# Object Browser: checking '{projectId}' failed: {ex}")

                if finishCheck projectId result then
                    startCheck projectId
            }
            |> ignore

    /// A project's name and its references are what the root rows show.
    let haveRootRowsChanged (args: WorkspaceChangeEventArgs) =
        match args.OldSolution.GetProject args.ProjectId, args.NewSolution.GetProject args.ProjectId with
        | null, _
        | _, null -> true
        | oldProject, newProject ->
            not (String.Equals(oldProject.Name, newProject.Name, StringComparison.Ordinal))
            || ObjectBrowserItems.haveReferencesChanged oldProject newProject

    /// ValueNone until the first check of the project is done; the content counter moves when it is.
    member _.TryGet projectId =
        let struct (found, isCurrent) =
            lock gate (fun () ->
                match symbols.TryGetValue projectId with
                | true, projectSymbols -> struct (ValueSome projectSymbols, not (stale.Contains projectId))
                | _ -> struct (ValueNone, false))

        if not isCurrent then
            startCheck projectId

        found

    /// Unlike `TryGet`, never starts a check.
    member _.Contains projectId =
        lock gate (fun () -> symbols.ContainsKey projectId)

    member _.UpdateCounter listKind =
        lock gate (fun () ->
            match listKind with
            | ObjectListKind.Projects
            | ObjectListKind.References -> packageVersion
            | _ -> contentVersion)

    /// Moves when the assemblies the project references may hold something else, and again when a check has read
    /// them. An edit in the project itself does not move it.
    member _.ReferencesVersion projectId =
        lock gate (fun () ->
            match referencesVersions.TryGetValue projectId with
            | true, version -> version
            | _ -> 0u)

    /// The root list rides the package counter and the shell throws the whole tree away whenever it moves, so
    /// only a change of the root nodes may touch it, and references are root nodes too.
    member _.OnWorkspaceChanged(args: WorkspaceChangeEventArgs) =
        lock gate (fun () ->
            match args.Kind, args.ProjectId with
            | WorkspaceChangeKind.SolutionCleared, _
            | WorkspaceChangeKind.SolutionReloaded, _
            | WorkspaceChangeKind.SolutionRemoved, _ ->
                outdated.UnionWith checking
                symbols.Clear()
                stale.Clear()
                staleReferences.Clear()
                readingReferences.Clear()
                referencesVersions.Clear()
                bumpEverything ()

            // Changes to several projects at once arrive as one change of the solution. It fires repeatedly
            // while a solution loads, so the projects it does not name keep their symbols and checks.
            | WorkspaceChangeKind.SolutionAdded, _
            | WorkspaceChangeKind.SolutionChanged, _ ->
                let changes = args.NewSolution.GetChanges args.OldSolution

                for projectChanges in changes.GetProjectChanges() do
                    drop projectChanges.ProjectId
                    markStale (dependentsOf args.NewSolution projectChanges.ProjectId) |> ignore

                for project in changes.GetAddedProjects() do
                    markStale (dependentsOf args.NewSolution project.Id) |> ignore

                for project in changes.GetRemovedProjects() do
                    remove project.Id
                    markStale (dependentsOf args.OldSolution project.Id) |> ignore

                bumpEverything ()

            | _, null -> ()

            // Only the first edit of a burst moves the counters; the rest ride the check already queued.
            | WorkspaceChangeKind.DocumentChanged, projectId
            | WorkspaceChangeKind.DocumentAdded, projectId
            | WorkspaceChangeKind.DocumentRemoved, projectId ->
                let isNewEdit = stale.Add projectId

                // The project may have been stale for long, with nobody asking for its symbols, while its
                // dependents were checked again.
                if markStale (dependentsOf args.NewSolution projectId) || isNewEdit then
                    bumpContent ()

            | WorkspaceChangeKind.ProjectChanged, projectId ->
                drop projectId
                markStale (dependentsOf args.NewSolution projectId) |> ignore

                if haveRootRowsChanged args then
                    bumpEverything ()
                else
                    bumpContent ()

            | WorkspaceChangeKind.ProjectAdded, projectId
            | WorkspaceChangeKind.ProjectReloaded, projectId ->
                remove projectId
                markStale (dependentsOf args.NewSolution projectId) |> ignore
                bumpEverything ()

            | WorkspaceChangeKind.ProjectRemoved, projectId ->
                remove projectId
                markStale (dependentsOf args.OldSolution projectId) |> ignore
                bumpEverything ()

            | _ -> ())

    interface IDisposable with
        member _.Dispose() = checkThrottle.Dispose()
