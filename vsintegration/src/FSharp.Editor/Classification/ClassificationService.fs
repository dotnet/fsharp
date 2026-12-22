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

/// What a classification answers for: the text it colours and the semantics it was checked against.
/// An edit elsewhere in the project reclassifies this document without touching its text, and so does
/// renaming another file, which moves neither version.
[<Struct>]
type internal ClassificationVersion =
    {
        TextVersion: VersionStamp
        SemanticVersion: VersionStamp
        FilePathsStamp: int
    }

/// The whole-file semantic classification of one version of an open document.
type internal OpenDocumentClassification =
    {
        Version: ClassificationVersion
        Text: SourceText
        Lookup: SemanticClassificationLookup
    }

type internal ClassifyWholeFile = CancellationToken -> Task<OpenDocumentClassification voption>

/// The classification kept for a document, and where the computation that produced it stands in the
/// order the document's computations started.
type internal KeptClassification =
    {
        Generation: int64
        Classification: OpenDocumentClassification
    }

/// One classification of a document version, shared by every request that arrives while it runs.
/// The computation starts with the first waiter and is cancelled only when the last one leaves; once
/// it is, nobody can join it any more.
[<Sealed>]
type internal InFlightClassification(version: ClassificationVersion, compute: ClassifyWholeFile) =
    let cts = new CancellationTokenSource()
    let job = lazy (compute cts.Token)
    let gate = obj ()
    let mutable waiters = 0
    let mutable closed = false

    member _.Version = version

    member _.IsCancelled = lock gate (fun () -> closed)

    member _.IsCompleted = job.IsValueCreated && job.Value.IsCompleted

    /// ValueNone once the last waiter has left and the work is being cancelled: start a new one.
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

    // The classification of an open document's latest checked version. Roslyn asks for it span by span
    // for as long as that version is on screen, and replaces a span's semantic tags with whatever comes
    // back - so it is kept for the life of the document rather than expiring, and when the checker
    // cannot answer (project loading or reloading, a superseded check) it is re-emitted rather than
    // answering "nothing", which would strip the colours the user already sees.
    static let openDocumentClassifications =
        ConditionalWeakTable<DocumentId, KeptClassification>()

    static let inFlightClassifications =
        ConcurrentDictionary<DocumentId, InFlightClassification>()

    static let classificationGenerations = ref 0L

    static let workspacesWatchedForClose = ConditionalWeakTable<Workspace, obj>()

    // A DocumentId outlives the closing of its document, so the entry has to be dropped then.
    static let forgetOnClose (workspace: Workspace) =
        workspacesWatchedForClose.GetValue(
            workspace,
            ConditionalWeakTable<_, _>.CreateValueCallback(fun workspace ->
                workspace.DocumentClosed.Add(fun args ->
                    lock openDocumentClassifications (fun () -> openDocumentClassifications.Remove args.Document.Id |> ignore))

                box workspace.Kind)
        )
        |> ignore

    // A request for another version replaces the classification in flight without cancelling it, so
    // the replaced one can still finish, and finish last. What a later-started one has kept stays.
    static let remember (documentId: DocumentId) (generation: int64) (classification: OpenDocumentClassification) =
        // net472 has no ConditionalWeakTable.AddOrUpdate.
        lock openDocumentClassifications (fun () ->
            match openDocumentClassifications.TryGetValue documentId with
            | true, kept when kept.Generation > generation -> ()
            | _ ->
                openDocumentClassifications.Remove documentId |> ignore

                openDocumentClassifications.Add(
                    documentId,
                    {
                        Generation = generation
                        Classification = classification
                    }
                ))

    static let tryGetRemembered (documentId: DocumentId) =
        // Under the writer's lock: between its Remove and Add the entry is briefly missing.
        lock openDocumentClassifications (fun () ->
            match openDocumentClassifications.TryGetValue documentId with
            | true, kept -> ValueSome kept.Classification
            | _ -> ValueNone)

    // Only for the text it was computed from: the lookup names positions, so against edited text it
    // would colour the wrong characters.
    static let addLastGood (documentId: DocumentId) (sourceText: SourceText) (targetSpan: TextSpan) (result: List<ClassifiedSpan>) =
        match tryGetRemembered documentId with
        | ValueSome classification when classification.Text.ContentEquals sourceText ->
            addSemanticClassificationByLookup sourceText targetSpan classification.Lookup result
        | _ -> ()

    static let addLastGoodForCurrentText (document: Document) (targetSpan: TextSpan) (result: List<ClassifiedSpan>) =
        match document.TryGetText() with
        | true, sourceText -> addLastGood document.Id sourceText targetSpan result
        | _ -> ()

    static let classifyWholeFile (document: Document) (version: ClassificationVersion) (sourceText: SourceText) =
        cancellableTask {
            match! document.TryGetFSharpParseAndCheckResultsAsync(nameof (IFSharpClassificationService)) with
            // Results without type information come from an aborted check and classify to nothing;
            // remembering that would pin the version to no colours.
            | ValueSome(struct (_, checkResults)) when checkResults.HasFullTypeCheckInfo ->
                let classificationData =
                    checkResults.GetSemanticClassification(None, RelatedSymbolUseKind.AllInCode)

                // A checked file can have nothing to classify - `namespace global` over declarations
                // an inactive #if hides - and that is the answer for this version.
                return
                    ValueSome
                        {
                            Version = version
                            Text = sourceText
                            Lookup = itemToSemanticClassificationLookup classificationData
                        }
            | _ -> return ValueNone
        }

    static let classifyAndRemember (documentId: DocumentId) (generation: int64) (classifyWholeFile: ClassifyWholeFile) : ClassifyWholeFile =
        fun cancellationToken ->
            task {
                let! classification = classifyWholeFile cancellationToken
                classification |> ValueOption.iter (remember documentId generation)
                return classification
            }

    // An instance its last waiter has just abandoned refuses to be joined; the next pass replaces it.
    static let rec joinClassification (documentId: DocumentId) (version: ClassificationVersion) start cancellationToken =
        let inFlight =
            inFlightClassifications.AddOrUpdate(
                documentId,
                (fun _ -> start ()),
                fun _ (running: InFlightClassification) ->
                    if running.Version = version && not running.IsCancelled then
                        running
                    else
                        start ()
            )

        match inFlight.TryJoin cancellationToken with
        | ValueSome work -> struct (inFlight, work)
        | ValueNone -> joinClassification documentId version start cancellationToken

    // Requests for the same version that overlap - split views, the taggers above and below the
    // viewport - share one classification instead of each walking the whole file.
    static let classifyOpenDocument (documentId: DocumentId) (version: ClassificationVersion) (classifyWholeFile: ClassifyWholeFile) =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()

            let start () =
                let generation = Interlocked.Increment classificationGenerations
                InFlightClassification(version, classifyAndRemember documentId generation classifyWholeFile)

            let struct (inFlight, work) =
                joinClassification documentId version start cancellationToken

            try
                return! work
            finally
                // A waiter that leaves early keeps the entry for those still waiting.
                if inFlight.IsCompleted || inFlight.IsCancelled then
                    (inFlightClassifications :> ICollection<KeyValuePair<_, _>>).Remove(KeyValuePair(documentId, inFlight))
                    |> ignore
        }

    // Which store a document lands in is not observable from its classifications - a miss only costs
    // a recheck - so tests reach them directly to tell the branches apart.
    static member internal OpenDocumentClassifications = openDocumentClassifications

    /// Classifies through the given computation instead of the checker, so a test decides when each
    /// version's classification finishes.
    static member internal ClassifyOpenDocument(documentId, version, classifyWholeFile, cancellationToken) =
        classifyOpenDocument documentId version classifyWholeFile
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
                                    | ValueNone -> ()
                                    | ValueSome classificationData ->
                                        let classificationDataLookup = toSemanticClassificationLookup classificationData
                                        do! unopenedDocumentsSemanticClassificationCache.SetAsync(document, classificationDataLookup)
                                        addSemanticClassificationByLookup sourceText textSpan classificationDataLookup result
                            else
                                forgetOnClose workspace
                                let! textVersion = document.GetTextVersionAsync(cancellationToken)
                                let! semanticVersion = document.Project.GetDependentSemanticVersionAsync(cancellationToken)

                                let version =
                                    {
                                        TextVersion = textVersion
                                        SemanticVersion = semanticVersion
                                        FilePathsStamp = ProjectFiles.pathsStamp document.Project
                                    }

                                branchStopwatch.Start()

                                match tryGetRemembered document.Id with
                                | ValueSome classification when classification.Version = version ->
                                    cacheHit <- true
                                    addSemanticClassificationByLookup sourceText textSpan classification.Lookup result
                                | _ ->
                                    match! classifyOpenDocument document.Id version (classifyWholeFile document version sourceText) with
                                    | ValueSome classification ->
                                        addSemanticClassificationByLookup sourceText textSpan classification.Lookup result
                                    | ValueNone -> addLastGood document.Id sourceText textSpan result

                            outcome <- "completed"
                        with :? OperationCanceledException as error ->
                            outcome <- "cancelled"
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
                // A cancellation that is not Roslyn's own (a superseded or aborted check surfaces as one)
                // must not turn into an empty answer, which Roslyn would paint as "no colours".
                |> CancellableTask.ifCanceledThen (fun () -> addLastGoodForCurrentText document textSpan result)
                |> CancellableTask.startAsTask cancellationToken

        // Do not perform classification if we don't have project options (#defines matter)
        member _.AdjustStaleClassification(_: SourceText, classifiedSpan: ClassifiedSpan) : ClassifiedSpan = classifiedSpan
