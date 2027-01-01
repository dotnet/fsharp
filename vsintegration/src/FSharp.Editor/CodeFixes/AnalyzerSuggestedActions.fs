// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.ComponentModel.Composition
open System.Diagnostics
open System.IO
open System.Runtime.CompilerServices
open System.Threading
open System.Threading.Tasks
open System.Windows.Controls

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeFixes
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.Imaging.Interop
open Microsoft.VisualStudio.Language.Intellisense
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.Differencing
open Microsoft.VisualStudio.Text.Editor
open Microsoft.VisualStudio.Text.Operations
open Microsoft.VisualStudio.Threading
open Microsoft.VisualStudio.Utilities

open CancellableTasks

type private AnalyzerSuggestedAction
    (
        title,
        plan: CancellationToken -> Task<AnalyzerFixPlan.Plan option>,
        apply: AnalyzerFixPlan.Plan -> unit,
        createViewer: (string -> SourceText -> SourceText -> IWpfDifferenceViewer) option,
        getFlavors: (unit -> SuggestedActionSet) option,
        jtf: JoinableTaskFactory
    ) =

    let mutable cached: AnalyzerFixPlan.Plan option option = None
    let mutable viewer: IWpfDifferenceViewer = null

    [<VolatileField>]
    let mutable disposed = false

    let getPlan (ct: CancellationToken) =
        task {
            ct.ThrowIfCancellationRequested()

            match Volatile.Read(&cached) with
            | Some result -> return result
            | None ->
                let! result = plan ct
                ct.ThrowIfCancellationRequested()
                // Preview and apply use the first completed plan, even if they overlap.
                return defaultArg (Interlocked.CompareExchange(&cached, Some result, None)) result
        }

    let closeViewer () =
        match Interlocked.Exchange(&viewer, null) with
        | null -> ()
        | old -> old.Close()

    let preview createViewer (plan: AnalyzerFixPlan.Plan) =
        let show i =
            closeViewer ()
            let path, before, after = plan.Preview[i]
            let current = createViewer path before after
            Volatile.Write(&viewer, current)

            if disposed then
                closeViewer ()
                null
            else
                current.VisualElement

        if plan.Preview.Length = 1 then
            box (show 0)
        else
            // PreviewChanges is modal; the light bulb needs a non-modal preview of the same delta.
            let tabs = TabControl()

            tabs.SelectionChanged.Add(fun args ->
                if
                    not disposed
                    && Object.ReferenceEquals(args.Source, tabs)
                    && tabs.SelectedIndex >= 0
                then
                    (tabs.SelectedItem :?> TabItem).Content <- show tabs.SelectedIndex)

            for path, _, _ in plan.Preview do
                tabs.Items.Add(TabItem(Header = Path.GetFileName path, ToolTip = path))
                |> ignore

            tabs.SelectedIndex <- 0
            box tabs

    interface ISuggestedActionWithFlavors

    interface ISuggestedAction with
        member _.DisplayText = title
        member _.IconMoniker = Unchecked.defaultof<ImageMoniker>
        member _.IconAutomationText = null
        member _.InputGestureText = null
        member _.HasPreview = createViewer.IsSome
        member _.HasActionSets = getFlavors.IsSome

        member _.TryGetTelemetryId(id: byref<Guid>) =
            id <- Guid.Empty
            false

        member _.GetActionSetsAsync(ct) =
            ct.ThrowIfCancellationRequested()

            Task.FromResult<IEnumerable<SuggestedActionSet>>(
                match getFlavors with
                | Some flavors -> [| flavors () |]
                | None -> Array.empty
            )

        member _.GetPreviewAsync(ct) =
            task {
                try
                    let! result = getPlan ct
                    do! jtf.SwitchToMainThreadAsync ct

                    return
                        match result, createViewer with
                        | Some plan, Some createViewer when not disposed -> preview createViewer plan
                        | _ -> null
                with ex when not (ct.IsCancellationRequested || ex :? OperationCanceledException) ->
                    Trace.TraceError("F# analyzer fix preview: {0}", ex)
                    return null
            }

        member _.Invoke(ct) =
            jtf.Run(fun () ->
                task {
                    try
                        match! getPlan ct with
                        | Some plan ->
                            do! jtf.SwitchToMainThreadAsync ct
                            apply plan
                        | None -> ()
                    with ex when not (ct.IsCancellationRequested || ex :? OperationCanceledException) ->
                        Trace.TraceError("F# analyzer fix: {0}", ex)
                }
                :> Task)

        member _.Dispose() =
            disposed <- true

            match Interlocked.Exchange(&viewer, null) with
            | null -> ()
            | old ->
                jtf.Run(fun () ->
                    task {
                        do! jtf.SwitchToMainThreadAsync()
                        old.Close()
                    }
                    :> Task)

[<NoComparison; NoEquality>]
type private FixContext =
    {
        Snapshot: ITextSnapshot
        Document: Document
        Index: AnalyzerFixIndex
    }

[<Export(typeof<ISuggestedActionsSourceProvider>)>]
[<Name("F# analyzer fixes"); ContentType(FSharpConstants.FSharpContentTypeName)>]
[<SuggestedActionPriority(DefaultOrderings.Highest); SuggestedActionPriority(DefaultOrderings.Default)>]
type internal AnalyzerSuggestedActionsSourceProvider
    [<ImportingConstructor>]
    (
        categories: ISuggestedActionCategoryRegistryService,
        buffers: ITextBufferFactoryService,
        [<Import(AllowDefault = true)>] differences: IDifferenceBufferFactoryService,
        [<Import(AllowDefault = true)>] viewers: IWpfDifferenceViewerFactoryService,
        undoHistory: ITextUndoHistoryRegistry,
        [<Import(AllowDefault = true)>] threading: JoinableTaskContext,
        [<Import(typeof<SVsServiceProvider>, AllowDefault = true)>] services: IServiceProvider
    ) =

    static let errorFix = PredefinedSuggestedActionCategoryNames.ErrorFix
    static let codeFix = PredefinedSuggestedActionCategoryNames.CodeFix
    static let yes = Task.FromResult true
    static let no = Task.FromResult false
    static let noContext = Task.FromResult<FixContext option>(None)

    static let requestedCategories =
        ConditionalWeakTable<ISuggestedActionCategorySet, StrongBox<int>>()

    static let categoryMask =
        ConditionalWeakTable<_, _>.CreateValueCallback(fun (categories: ISuggestedActionCategorySet) ->
            let any = categories.Contains PredefinedSuggestedActionCategoryNames.Any
            let errors = if any || categories.Contains errorFix then 1 else 0
            let other = if any || categories.Contains codeFix then 2 else 0
            StrongBox(errors ||| other))

    let categoryTasks =
        [|
            Task.FromResult<ISuggestedActionCategorySet>(null)
            Task.FromResult(categories.CreateSuggestedActionCategorySet [| errorFix |])
            Task.FromResult(categories.CreateSuggestedActionCategorySet [| codeFix |])
            Task.FromResult(categories.CreateSuggestedActionCategorySet [| errorFix; codeFix |])
        |]

    let jtf =
        if not (isNull services) then
            ThreadHelper.JoinableTaskFactory
        elif isNull threading then
            (new JoinableTaskContext()).Factory
        else
            threading.Factory

    let createViewer (buffer: ITextBuffer) path (before: SourceText) (after: SourceText) =
        let contentType =
            match Path.GetExtension path with
            | ".fs"
            | ".fsi"
            | ".fsx" -> buffer.ContentType
            | _ -> buffers.TextContentType

        let left = buffers.CreateTextBuffer(before.ToString(), contentType)
        let right = buffers.CreateTextBuffer(after.ToString(), contentType)

        let viewer =
            viewers.CreateDifferenceView(differences.CreateDifferenceBuffer(left, right))

        viewer.ViewMode <- DifferenceViewMode.Inline
        viewer

    // The title is the authored variant name; merge mode separates line insertions from text replacements.
    let variant id (title, edits: FSharp.Compiler.Diagnostics.ExtendedData.AnalyzerTextEdit list) =
        struct (id, title, edits |> List.exists _.MergeLines)

    let scopeDocuments (document: Document) =
        function
        | FixAllScope.Document -> Seq.singleton document
        | FixAllScope.Project -> document.Project.Documents
        | _ ->
            document.Project.Solution.Projects
            |> Seq.filter (fun project ->
                project.Language = LanguageNames.FSharp
                && not project.IsFSharpMiscellaneousOrMetadata)
            |> Seq.collect _.Documents

    let makeAction (buffer: ITextBuffer) (context: FixContext) isCurrent (finding: AnalyzerFixFinding) fix =
        let document = context.Document
        let solution = document.Project.Solution
        let title, edits = fix
        let key = variant finding.Diagnostic.Id fix

        let applicable finding =
            match
                finding.Fixes
                |> List.filter (fun fix -> variant finding.Diagnostic.Id fix = key)
            with
            | [ _, edits ] -> Some edits
            | _ -> None

        let make title scope flavors =
            let plan ct =
                backgroundTask {
                    if not (isCurrent ()) then
                        return None
                    else
                        match scope with
                        | None -> return! AnalyzerFixPlan.prepare solution [ document.Project.Id, edits ] ct
                        | Some scope ->
                            let candidates = ResizeArray<_>()

                            for document in scopeDocuments document scope do
                                let! index =
                                    FSharpDocumentDiagnosticAnalyzer.GetAnalyzerFixes document
                                    |> CancellableTask.start ct

                                for finding in index.Findings do
                                    applicable finding
                                    |> Option.iter (fun edits -> candidates.Add(document.Project.Id, edits))

                            return! AnalyzerFixPlan.prepare solution (List.ofSeq candidates) ct
                }

            let apply plan =
                if isCurrent () && AnalyzerFixPlan.commit services undoHistory buffer title plan then
                    CodeFixHelpers.reportCodeFixTelemetry
                        (ImmutableArray.Create finding.Diagnostic)
                        document
                        "AnalyzerFix"
                        [| "scope", box (scope |> Option.map string |> Option.defaultValue "Single") |]

            let viewer =
                if isNull viewers || isNull differences then
                    None
                else
                    Some(createViewer buffer)

            new AnalyzerSuggestedAction(title, plan, apply, viewer, flavors, jtf) :> ISuggestedAction

        let flavors =
            if (applicable finding).IsNone then
                None
            else
                Some(fun () ->
                    SuggestedActionSet(
                        [| FixAllScope.Document; FixAllScope.Project; FixAllScope.Solution |]
                        |> Array.map (fun scope -> make (string scope) (Some scope) None),
                        "Fix all occurrences in",
                        SuggestedActionSetPriority.None,
                        Nullable()
                    ))

        make title None flavors

    interface ISuggestedActionsSourceProvider with
        member _.CreateSuggestedActionsSource(_, buffer) =
            let container = buffer.AsTextContainer()
            let registration = Workspace.GetWorkspaceRegistration container
            let changed = Event<EventHandler<EventArgs>, EventArgs>()
            let cts = new CancellationTokenSource()
            let token = cts.Token
            let mutable refreshId = 0
            let mutable ready: FixContext option = None
            let mutable observed: Workspace = null

            let matchesSnapshot (doc: Document) (snapshot: ITextSnapshot) =
                let workspace = registration.Workspace

                not (isNull workspace)
                && Object.ReferenceEquals(snapshot, buffer.CurrentSnapshot)
                && Object.ReferenceEquals(workspace.CurrentSolution, doc.Project.Solution)

            let isCurrent (doc: Document) snapshot =
                matchesSnapshot doc snapshot
                && doc.Project.Solution.Workspace.GetDocumentIdInCurrentContext(container) = doc.Id

            let resolve (snapshot: ITextSnapshot) ct =
                let workspace = registration.Workspace

                if
                    isNull workspace
                    || not (Object.ReferenceEquals(snapshot, buffer.CurrentSnapshot))
                then
                    ValueNone
                else
                    let id = workspace.GetDocumentIdInCurrentContext container

                    match
                        if isNull id then
                            ValueNone
                        else
                            FSharpDocumentDiagnosticAnalyzer.TryGetAnalyzerFixes id
                    with
                    | ValueNone -> ValueNone
                    | ValueSome entry ->
                        let doc = workspace.CurrentSolution.GetDocument id

                        if
                            isNull doc
                            || not (String.Equals(doc.FilePath, entry.FilePath, StringComparison.Ordinal))
                        then
                            ValueNone
                        else
                            backgroundTask {
                                let! textVersion = doc.GetTextVersionAsync ct
                                let! projectVersion = doc.Project.GetDependentVersionAsync ct
                                let mutable text = null

                                return
                                    if
                                        textVersion = entry.TextVersion
                                        && projectVersion = entry.ProjectVersion
                                        && doc.TryGetText(&text)
                                        && Object.ReferenceEquals(snapshot, text.FindCorrespondingEditorTextSnapshot())
                                        && isCurrent doc snapshot
                                    then
                                        Some
                                            {
                                                Snapshot = snapshot
                                                Document = doc
                                                Index = entry.AnalyzerFixes
                                            }
                                    else
                                        None
                            }
                            |> ValueSome

            let tryReady (snapshot: ITextSnapshot) =
                match Volatile.Read(&ready) with
                | Some entry as result when
                    Object.ReferenceEquals(entry.Snapshot, snapshot)
                    && matchesSnapshot entry.Document snapshot
                    ->
                    result
                | _ -> None

            // The light bulb re-queries every source on this event, so raise it only when the fixes change.
            let publish entry =
                match Interlocked.Exchange(&ready, entry), entry with
                | Some before, Some after when Object.ReferenceEquals(before.Index, after.Index) -> ()
                | None, None -> ()
                | _ -> changed.Trigger(buffer, EventArgs.Empty)

            let refresh invalidate =
                let request = Interlocked.Increment(&refreshId)

                if invalidate then
                    publish None

                match resolve buffer.CurrentSnapshot token with
                | ValueNone -> publish None
                | ValueSome pending ->
                    backgroundTask {
                        try
                            let! entry = pending

                            if not token.IsCancellationRequested && Volatile.Read(&refreshId) = request then
                                publish entry
                        with
                        | :? OperationCanceledException -> ()
                        | ex -> Trace.TraceError("F# analyzer fix index: {0}", ex)
                    }
                    |> ignore

            let workspaceChanged =
                EventHandler<WorkspaceChangeEventArgs>(fun _ _ -> refresh false)

            let activeContextChanged =
                EventHandler<DocumentActiveContextChangedEventArgs>(fun _ args ->
                    if Object.ReferenceEquals(args.SourceTextContainer, container) then
                        refresh true)

            let updateWorkspace workspace =
                if not (isNull observed) then
                    observed.WorkspaceChanged.RemoveHandler workspaceChanged
                    observed.DocumentActiveContextChanged.RemoveHandler activeContextChanged

                observed <- workspace

                if not (isNull observed) then
                    observed.WorkspaceChanged.AddHandler workspaceChanged
                    observed.DocumentActiveContextChanged.AddHandler activeContextChanged

            let registrationChanged =
                EventHandler(fun _ _ ->
                    lock changed (fun () ->
                        if not token.IsCancellationRequested then
                            updateWorkspace registration.Workspace
                            refresh true))

            let published =
                FSharpDocumentDiagnosticAnalyzer.AnalyzerFixesChanged.Subscribe(fun id ->
                    let workspace = registration.Workspace

                    if
                        not token.IsCancellationRequested
                        && not (isNull workspace)
                        && workspace.GetDocumentIdInCurrentContext(container) = id
                    then
                        refresh false)

            let requested categories =
                requestedCategories.GetValue(categories, categoryMask).Value

            let available categories (range: SnapshotSpan) =
                match tryReady range.Snapshot with
                | None -> 0
                | Some context -> context.Index.Categories(TextSpan(range.Start.Position, range.Length), requested categories)

            registration.WorkspaceChanged.AddHandler registrationChanged
            registrationChanged.Invoke(null, EventArgs.Empty)

            { new ISuggestedActionsSource with
                [<CLIEvent>]
                member _.SuggestedActionsChanged = changed.Publish

                member _.GetSuggestedActions(_, _, _) = null

                member _.HasSuggestedActionsAsync(categories, range, ct) =
                    ct.ThrowIfCancellationRequested()
                    if available categories range = 0 then no else yes

                member _.TryGetTelemetryId(id: byref<Guid>) =
                    id <- Guid.Empty
                    false

                member _.Dispose() =
                    lock changed (fun () ->
                        if not token.IsCancellationRequested then
                            cts.Cancel()
                            registration.WorkspaceChanged.RemoveHandler registrationChanged
                            updateWorkspace null
                            published.Dispose()
                            Volatile.Write(&ready, None)
                            cts.Dispose())

              interface ISuggestedActionsSource2 with
                  member _.GetSuggestedActionCategoriesAsync(categories, range, ct) =
                      ct.ThrowIfCancellationRequested()
                      categoryTasks[available categories range]

              interface IAsyncSuggestedActionsSource with
                  member _.GetSuggestedActionsAsync(categories, range, collectors, ct) =
                      backgroundTask {
                          try
                              let! context =
                                  match tryReady range.Snapshot with
                                  | Some context as result when isCurrent context.Document range.Snapshot -> Task.FromResult result
                                  | _ -> resolve range.Snapshot ct |> ValueOption.defaultValue noContext

                              match context with
                              | Some context when not token.IsCancellationRequested ->
                                  let collect category priority (items: ResizeArray<ISuggestedAction>) =
                                      if items.Count > 0 && not collectors.IsEmpty then
                                          let collector =
                                              collectors
                                              |> Seq.tryFind (fun collector -> collector.Priority = priority)
                                              |> Option.defaultValue collectors[0]

                                          collector.Add(
                                              SuggestedActionSet(
                                                  category,
                                                  items,
                                                  null,
                                                  SuggestedActionSetPriority.Medium,
                                                  Nullable range.Span
                                              )
                                          )

                                  let errors = ResizeArray()
                                  let other = ResizeArray()
                                  let span = TextSpan(range.Start.Position, range.Length)
                                  let mutable i = context.Index.FirstCandidate span.Start
                                  let mask = requested categories
                                  let errorsRequested = mask &&& 1 <> 0
                                  let othersRequested = mask &&& 2 <> 0

                                  while context.Index.TryNextOverlap(span, &i) do
                                      ct.ThrowIfCancellationRequested()
                                      let finding = context.Index.Findings[i]
                                      let isError = finding.Diagnostic.Severity = DiagnosticSeverity.Error

                                      if (if isError then errorsRequested else othersRequested) then
                                          let actions = if isError then errors else other

                                          for fix in finding.Fixes do
                                              actions.Add(
                                                  makeAction
                                                      buffer
                                                      context
                                                      (fun () -> isCurrent context.Document context.Snapshot)
                                                      finding
                                                      fix
                                              )

                                      i <- i + 1

                                  collect errorFix DefaultOrderings.Highest errors
                                  collect codeFix DefaultOrderings.Default other
                              | _ -> ()
                          finally
                              for collector in collectors do
                                  collector.Complete()
                      }
                      :> Task
            }
