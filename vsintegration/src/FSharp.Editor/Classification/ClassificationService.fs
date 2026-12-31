// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Composition
open System.Collections.Concurrent
open System.Collections.Generic
open System.Collections.Immutable
open System.Threading
open System.Threading.Tasks
open System.Runtime.Caching
open System.Diagnostics
open System.Runtime.ExceptionServices
open System.Runtime.CompilerServices

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Classification
open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Classification
open Microsoft.Internal.VisualStudio.Shell.Interop
open Microsoft.VisualStudio.Settings
open Microsoft.VisualStudio.Shell

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Tokenization
open CancellableTasks
open Microsoft.VisualStudio.FSharp.Editor.Telemetry

// IEditorClassificationService is marked as Obsolete, but is still supported. The replacement (IClassificationService)
// is internal to Microsoft.CodeAnalysis.Workspaces which we don't have internals visible to. Rather than add yet another
// IVT, we'll maintain the status quo.
#nowarn "44"

#nowarn "57"

type SemanticClassificationData = SemanticClassificationView
type SemanticClassificationLookup = IReadOnlyDictionary<int, ResizeArray<SemanticClassificationItem>>

type internal OpenDocumentClassification =
    {
        Version: DocumentVersion
        Text: SourceText
        Lookup: SemanticClassificationLookup
    }

type internal ClassifyWholeFile = CancellationToken -> Task<OpenDocumentClassification voption>

/// One classification shared by every request for its version, cancelled only when the last one leaves.
[<Sealed>]
type internal InFlightClassification(compute: ClassifyWholeFile) =
    let cts = new CancellationTokenSource()
    let job = lazy (compute cts.Token)
    let gate = obj ()
    let mutable waiters = 0
    let mutable closed = false

    member _.IsCancelled = lock gate (fun () -> closed)

    member _.IsCompleted = job.IsValueCreated && job.Value.IsCompleted

    /// ValueNone once the work is being cancelled: start a new one.
    member _.TryJoin(cancellationToken: CancellationToken) : Task<OpenDocumentClassification voption> voption =
        let joined =
            lock gate (fun () ->
                if not closed then
                    waiters <- waiters + 1

                not closed)

        if not joined then
            ValueNone
        else
            let job = job.Value
            let left = ref 0

            let leave () =
                if Interlocked.Exchange(left, 1) = 0 then
                    let cancel =
                        lock gate (fun () ->
                            waiters <- waiters - 1
                            closed <- waiters = 0 && not job.IsCompleted
                            closed)

                    // Outside the lock: cancellation callbacks run synchronously.
                    if cancel then
                        cts.Cancel()

            ValueSome(
                task {
                    use _ = cancellationToken.Register(fun () -> leave ())

                    try
                        let! _ = Task.WhenAny(job, Task.Delay(Timeout.Infinite, cancellationToken))
                        cancellationToken.ThrowIfCancellationRequested()
                        return! job
                    finally
                        leave ()
                }
            )

[<Export(typeof<IFSharpClassificationService>)>]
type internal FSharpClassificationService(provider: string, options: EditorOptions, telemetry: SemanticHighlightingTelemetry) =

    do
        telemetry.ReportState(
            "old",
            (if provider = "lsp" then "fallback_only" else "enabled"),
            [| "resolved_provider", box provider |],
            (fun () -> options.Advanced.SendAdditionalTelemetry)
        )

    static let getLexicalClassifications (filePath: string, defines, text: SourceText, textSpan: TextSpan, ct: CancellationToken) =

        let text = text.GetSubText(textSpan)
        let result = ImmutableArray.CreateBuilder()

        let tokenCallback =
            fun (tok: FSharpToken) ->
                let spanKind =
                    if tok.IsKeyword then
                        ClassificationTypeNames.Keyword
                    elif tok.IsNumericLiteral then
                        ClassificationTypeNames.NumericLiteral
                    elif tok.IsCommentTrivia then
                        ClassificationTypeNames.Comment
                    elif tok.IsStringLiteral then
                        ClassificationTypeNames.StringLiteral
                    else
                        ClassificationTypeNames.Text

                match RoslynHelpers.TryFSharpRangeToTextSpan(text, tok.Range) with
                | ValueSome span -> result.Add(ClassifiedSpan(TextSpan(textSpan.Start + span.Start, span.Length), spanKind))
                | _ -> ()

        let flags =
            FSharpLexerFlags.Default
            &&& ~~~FSharpLexerFlags.Compiling
            &&& ~~~FSharpLexerFlags.UseLexFilter

        FSharpLexer.Tokenize(
            text.ToFSharpSourceText(),
            tokenCallback,
            filePath = filePath,
            conditionalDefines = defines,
            flags = flags,
            ct = ct
        )

        result.ToImmutable()

    static let addSemanticClassification
        sourceText
        (targetSpan: TextSpan)
        (items: seq<SemanticClassificationItem>)
        (outputResult: List<ClassifiedSpan>)
        =
        for item in items do
            match RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, item.Range) with
            | ValueNone -> ()
            | ValueSome span ->
                // Use fixupSpan (not tryFixupSpan) for syntax coloring
                let span =
                    match item.Type with
                    | SemanticClassificationType.Printf -> span
                    | _ -> Tokenizer.fixupSpan (sourceText, span)

                if targetSpan.Contains span then
                    outputResult.Add(ClassifiedSpan(span, FSharpClassificationTypes.getClassificationTypeName (item.Type)))

    static let addSemanticClassificationByLookup
        sourceText
        (targetSpan: TextSpan)
        (lookup: SemanticClassificationLookup)
        (outputResult: List<ClassifiedSpan>)
        =
        let r = RoslynHelpers.TextSpanToFSharpRange("", targetSpan, sourceText)

        for i = r.StartLine to r.EndLine do
            match lookup.TryGetValue i with
            | true, items -> addSemanticClassification sourceText targetSpan items outputResult
            | _ -> ()

    static let toSemanticClassificationLookup (d: SemanticClassificationData) =
        let lookup = Dictionary<int, ResizeArray<SemanticClassificationItem>>()

        let f (dataItem: SemanticClassificationItem) =
            let items =
                match lookup.TryGetValue dataItem.Range.StartLine with
                | true, items -> items
                | _ ->
                    let items = ResizeArray()
                    lookup[dataItem.Range.StartLine] <- items
                    items

            items.Add dataItem

        d.ForEach(f)

        lookup :> IReadOnlyDictionary<_, _>

    static let itemToSemanticClassificationLookup (d: SemanticClassificationItem array) =
        let lookup = Dictionary<int, ResizeArray<SemanticClassificationItem>>()

        for item in d do
            let items =
                let startLine = item.Range.StartLine

                match lookup.TryGetValue startLine with
                | true, items -> items
                | _ ->
                    let items = ResizeArray()
                    lookup[startLine] <- items
                    items

            items.Add item

        lookup :> IReadOnlyDictionary<_, _>

    static let unopenedDocumentsSemanticClassificationCache =
        new DocumentCache<SemanticClassificationLookup>("fsharp-unopened-documents-semantic-classification-cache", 5.)

    // Roslyn replaces a span's tags with whatever comes back, so an unavailable checker must not answer "nothing".
    static let openDocumentClassifications =
        ConditionalWeakTable<DocumentId, OpenDocumentClassification>()

    static let inFlightClassifications =
        ConcurrentDictionary<struct (DocumentId * DocumentVersion), InFlightClassification>()

    static let workspacesWatchedForClose = ConditionalWeakTable<Workspace, obj>()

    static let forgetOnClose (workspace: Workspace) =
        workspacesWatchedForClose.GetValue(
            workspace,
            ConditionalWeakTable<_, _>.CreateValueCallback(fun workspace ->
                workspace.DocumentClosed.Add(fun args ->
                    lock openDocumentClassifications (fun () -> openDocumentClassifications.Remove args.Document.Id |> ignore))

                box workspace.Kind)
        )
        |> ignore

    // Captured and forked snapshots are classified too, and can finish after the one on screen.
    static let remember (document: Document) (classification: OpenDocumentClassification) =
        task {
            let! onScreen =
                task {
                    match document.Project.Solution.Workspace.CurrentSolution.GetDocument document.Id with
                    | null -> return ValueNone
                    | current ->
                        // Not cancellable: the classification is computed, so it is kept even as its last waiter leaves.
                        let! version = DocumentVersion.OfDocument(current, CancellationToken.None)
                        return ValueSome version
                }

            let isOnScreen (candidate: OpenDocumentClassification) = onScreen = ValueSome candidate.Version

            let isPreferred (kept: OpenDocumentClassification) =
                if isOnScreen kept <> isOnScreen classification then
                    isOnScreen kept
                else
                    let semanticVersion = kept.Version.SemanticVersion

                    semanticVersion <> classification.Version.SemanticVersion
                    && semanticVersion.GetNewerVersion classification.Version.SemanticVersion = semanticVersion

            // net472 has no ConditionalWeakTable.AddOrUpdate.
            lock openDocumentClassifications (fun () ->
                match openDocumentClassifications.TryGetValue document.Id with
                | true, kept when isPreferred kept -> ()
                | _ ->
                    openDocumentClassifications.Remove document.Id |> ignore
                    openDocumentClassifications.Add(document.Id, classification))
        }

    static let tryGetRemembered (documentId: DocumentId) =
        lock openDocumentClassifications (fun () ->
            match openDocumentClassifications.TryGetValue documentId with
            | true, kept -> ValueSome kept
            | _ -> ValueNone)

    static let addLastGood (document: Document) (targetSpan: TextSpan) (result: List<ClassifiedSpan>) =
        match document.TryGetText(), tryGetRemembered document.Id with
        | (true, sourceText), ValueSome classification when classification.Text.ContentEquals sourceText ->
            addSemanticClassificationByLookup sourceText targetSpan classification.Lookup result
        | _ -> ()

    static let classifyWholeFile (document: Document) (version: DocumentVersion) (sourceText: SourceText) =
        cancellableTask {
            match! document.TryGetFSharpParseAndCheckResultsAsync(nameof (IFSharpClassificationService)) with
            // An aborted check classifies to nothing; keeping that would pin the version to no colours.
            | ValueSome(struct (_, checkResults)) when checkResults.HasFullTypeCheckInfo ->
                let classificationData =
                    checkResults.GetSemanticClassification(None, RelatedSymbolUseKind.AllInCode)

                return
                    ValueSome
                        {
                            Version = version
                            Text = sourceText
                            Lookup = itemToSemanticClassificationLookup classificationData
                        }
            | _ -> return ValueNone
        }

    static let classifyAndRemember
        (document: Document)
        (version: DocumentVersion)
        (classifyWholeFile: ClassifyWholeFile)
        : ClassifyWholeFile =
        fun cancellationToken ->
            task {
                // A request can miss the remembered classification and get here after the flight that made it is gone.
                match tryGetRemembered document.Id with
                | ValueSome kept when kept.Version = version -> return ValueSome kept
                | _ ->
                    let! classification = classifyWholeFile cancellationToken

                    match classification with
                    | ValueSome computed -> do! remember document computed
                    | ValueNone -> ()

                    return classification
            }

    static let rec joinClassification key start cancellationToken =
        let inFlight =
            inFlightClassifications.AddOrUpdate(
                key,
                (fun _ -> start ()),
                fun _ (running: InFlightClassification) -> if running.IsCancelled then start () else running
            )

        match inFlight.TryJoin cancellationToken with
        | ValueSome work -> struct (inFlight, work)
        | ValueNone -> joinClassification key start cancellationToken

    static let classifyOpenDocument (document: Document) (version: DocumentVersion) (classifyWholeFile: ClassifyWholeFile) =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()

            let key = struct (document.Id, version)

            let start () =
                InFlightClassification(classifyAndRemember document version classifyWholeFile)

            let struct (inFlight, work) = joinClassification key start cancellationToken

            try
                return! work
            finally
                // A waiter that leaves early keeps the entry for those still waiting.
                if inFlight.IsCompleted || inFlight.IsCancelled then
                    (inFlightClassifications :> ICollection<KeyValuePair<_, _>>).Remove(KeyValuePair(key, inFlight))
                    |> ignore
        }

    static member internal OpenDocumentClassifications = openDocumentClassifications

    static member internal ClassifyOpenDocument(document, version, classifyWholeFile, cancellationToken) =
        classifyOpenDocument document version classifyWholeFile
        |> CancellableTask.start cancellationToken

    static member internal UnopenedDocumentsSemanticClassificationCache =
        unopenedDocumentsSemanticClassificationCache

    [<ImportingConstructor>]
    new(serviceProvider: SVsServiceProvider, options: EditorOptions) =
        let struct (_, provider) = HighlightingTelemetry.readProvider serviceProvider
        FSharpClassificationService(provider, options, HighlightingTelemetry.instance)

    /// The LSP server synthesizes projects for scripts and loose files, but cannot see the references of
    /// metadata-as-source documents, so legacy keeps classifying F# Metadata documents (dotnet/fsharp#20972).
    static member ShouldClassify(provider, workspaceKind, isOpenDocument, isFSharpMetadata) =
        let isLspEditorWorkspace =
            workspaceKind = WorkspaceKind.Host
            || workspaceKind = WorkspaceKind.MiscellaneousFiles

        provider <> "lsp"
        || not isLspEditorWorkspace
        || not isOpenDocument
        || isFSharpMetadata

    interface IFSharpClassificationService with
        // Do not perform classification if we don't have project options (#defines matter)
        member _.AddLexicalClassifications(_: SourceText, _: TextSpan, _: List<ClassifiedSpan>, _: CancellationToken) = ()

        member _.AddSyntacticClassificationsAsync
            (document: Document, textSpan: TextSpan, result: List<ClassifiedSpan>, cancellationToken: CancellationToken)
            =

            cancellableTask {
                use _logBlock = Logger.LogBlock(LogEditorFunctionId.Classification_Syntactic)

                let! cancellationToken = CancellableTask.getCancellationToken ()

                let defines, langVersion = document.GetFsharpParsingOptions()

                let! sourceText = document.GetTextAsync(cancellationToken)

                // For closed documents, only get classification for the text within the span.
                // This may be inaccurate for multi-line tokens such as string literals, but this is ok for now
                //     as it's better than having to tokenize a big part of a file which in return will allocate a lot and hurt find all references performance.
                let isOpenDocument = document.Project.Solution.Workspace.IsDocumentOpen document.Id

                let eventProps: (string * obj) array =
                    [|
                        "context.document.project.id", document.Project.Id.Id.ToString()
                        "context.document.id", document.Id.Id.ToString()
                        "isOpenDocument", isOpenDocument
                        "textSpanLength", textSpan.Length
                    |]

                use _eventDuration =
                    TelemetryReporter.ReportSingleEventWithDuration(TelemetryEvents.AddSyntacticClassifications, eventProps)

                if not isOpenDocument then
                    let classifiedSpans =
                        getLexicalClassifications (document.FilePath, defines, sourceText, textSpan, cancellationToken)

                    result.AddRange(classifiedSpans)
                else
                    Tokenizer.classifySpans (
                        document.Id,
                        sourceText,
                        textSpan,
                        Some(document.FilePath),
                        defines,
                        Some langVersion,
                        result,
                        cancellationToken
                    )
            }
            |> CancellableTask.startAsTask cancellationToken

        member _.AddSemanticClassificationsAsync
            (document: Document, textSpan: TextSpan, result: List<ClassifiedSpan>, cancellationToken: CancellationToken)
            =

            let workspace = document.Project.Solution.Workspace
            let isOpenDocument = workspace.IsDocumentOpen document.Id

            if
                not (
                    FSharpClassificationService.ShouldClassify(provider, workspace.Kind, isOpenDocument, document.Project.IsFSharpMetadata)
                )
            then
                Task.CompletedTask
            else
                cancellableTask {
                    use _logBlock = Logger.LogBlock(LogEditorFunctionId.Classification_Semantic)
                    let stopwatch = Stopwatch.StartNew()
                    let branchStopwatch = Stopwatch()
                    let mutable outcome = "faulted"
                    let mutable cacheHit = false
                    let mutable documentLength = -1
                    let mutable unavailable = false

                    try
                        try
                            let! sourceText = document.GetTextAsync(cancellationToken)
                            documentLength <- sourceText.Length

                            if not isOpenDocument then
                                let! cached = unopenedDocumentsSemanticClassificationCache.TryGetValueAsync document
                                branchStopwatch.Start()

                                match cached with
                                | ValueSome classificationDataLookup ->
                                    cacheHit <- true
                                    addSemanticClassificationByLookup sourceText textSpan classificationDataLookup result
                                | ValueNone ->
                                    match! document.TryGetFSharpSemanticClassificationAsync(nameof (FSharpClassificationService)) with
                                    | ValueNone -> unavailable <- true
                                    | ValueSome classificationData ->
                                        let classificationDataLookup = toSemanticClassificationLookup classificationData
                                        do! unopenedDocumentsSemanticClassificationCache.SetAsync(document, classificationDataLookup)
                                        addSemanticClassificationByLookup sourceText textSpan classificationDataLookup result
                            else
                                forgetOnClose workspace
                                let! version = DocumentVersion.OfDocument(document, cancellationToken)
                                branchStopwatch.Start()

                                match tryGetRemembered document.Id with
                                | ValueSome classification when classification.Version = version ->
                                    cacheHit <- true
                                    addSemanticClassificationByLookup sourceText textSpan classification.Lookup result
                                | _ ->
                                    match! classifyOpenDocument document version (classifyWholeFile document version sourceText) with
                                    | ValueSome classification ->
                                        addSemanticClassificationByLookup sourceText textSpan classification.Lookup result
                                    | ValueNone ->
                                        unavailable <- true
                                        addLastGood document textSpan result

                            outcome <- if unavailable then "unavailable" else "completed"
                        with :? OperationCanceledException as error ->
                            outcome <- "cancelled"

                            if not cancellationToken.IsCancellationRequested then
                                addLastGood document textSpan result

                            ExceptionDispatchInfo.Capture(error).Throw()
                    finally
                        telemetry.ReportDetails(
                            (fun () ->
                                document.Project.Solution.Workspace.Services.GetService<EditorOptions>().Advanced.SendAdditionalTelemetry),
                            [|
                                "context.document.project.id", box (document.Project.Id.Id.ToString())
                                "context.document.id", box (document.Id.Id.ToString())
                                "isOpenDocument", box isOpenDocument
                                "textSpanLength", box textSpan.Length
                                "outcome", box outcome
                                "provider_duration_ms", box stopwatch.ElapsedMilliseconds
                                if documentLength >= 0 then
                                    "document_length", box documentLength
                                if branchStopwatch.IsRunning then
                                    "cacheHit", box cacheHit
                                    "vs_event_duration_ms", box branchStopwatch.ElapsedMilliseconds
                            |]
                        )
                }
                |> CancellableTask.ifCanceledReturn ()
                |> CancellableTask.startAsTask cancellationToken

        // Do not perform classification if we don't have project options (#defines matter)
        member _.AdjustStaleClassification(_: SourceText, classifiedSpan: ClassifiedSpan) : ClassifiedSpan = classifiedSpan
