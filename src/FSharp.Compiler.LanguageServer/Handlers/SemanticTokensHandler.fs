namespace FSharp.Compiler.LanguageServer.Handlers

open System
open System.Diagnostics
open System.Runtime.ExceptionServices
open System.Threading
open System.Threading.Tasks

open Microsoft.CommonLanguageServerProtocol.Framework
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open Microsoft.VisualStudio.LanguageServer.Protocol
open StreamJsonRpc

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.LanguageServer.Common

#nowarn "57"

type SemanticTokensHandler() =
    interface IMethodHandler with
        member _.MutatesSolutionState = false

    member private _.GetParsingOptions
        (uri: System.Uri, context: FSharpRequestContext, snapshot: ProjectSnapshot.FSharpProjectSnapshot option)
        =
        snapshot
        |> Option.map (fun snapshot ->
            let checker = context.Workspace.Checker

            let opts, _ =
                // Should these be cached somewhere?
                checker.GetParsingOptionsFromCommandLineArgs(
                    [ uri.LocalPath ],
                    snapshot.ProjectConfig.CommandLineOptions,
                    isInteractive = snapshot.UseScriptResolutionRules,
                    isEditing = true
                )

            opts)

    member private this.GetSemanticTokens<'TResponse>
        (
            textDocument: TextDocumentIdentifier,
            context: FSharpRequestContext,
            requestKind: string,
            range: Range option,
            buildResponse: int array -> 'TResponse * struct (string voption * int voption),
            cancellationToken: CancellationToken
        ) =
        cancellableTask {
            let providerStart = Stopwatch.GetTimestamp()
            let uri = textDocument.Uri
            let telemetry = context.LspServices.GetRequiredService<ILspTelemetry>()
            let handlerStart = Stopwatch.GetTimestamp()
            let mutable outcome = "faulted"
            let mutable contextSource = "default"
            let mutable semanticData = false
            let mutable syntheticProject = false
            let mutable documentLength = -1
            let mutable spanLength = -1
            let mutable tokenCount = 0
            let mutable deltaResult = ValueNone
            let mutable editDataLength = ValueNone

            try
                try
                    let! document =
                        match context.Document with
                        | Some document -> document
                        | None -> Task.FromResult(context.CaptureDocument textDocument)

                    contextSource <-
                        if document.ExplicitContext.IsSome then "explicit"
                        elif document.ActiveContext.IsSome then "active"
                        else "default"

                    // Results for a superseded active context must not be applied after the client re-pulls for the new one.
                    let ensureActiveContextUnchanged () =
                        if
                            document.ExplicitContext.IsNone
                            && context.TryGetActiveProjectContext uri <> document.ActiveContext
                        then
                            raise (
                                LocalRpcException(
                                    "The active project context changed while computing semantic tokens.",
                                    ErrorCode = LspErrorCodes.ContentModified
                                )
                            )

                    ensureActiveContextUnchanged ()

                    syntheticProject <-
                        document.Snapshot
                        |> Option.exists (fun snapshot -> context.SyntheticProjects.IsSynthetic snapshot.Identifier)

                    let sourceFile =
                        document.Snapshot
                        |> Option.bind (fun snapshot ->
                            snapshot.SourceFiles
                            |> Array.tryFind (fun file -> String.Equals(file.FileName, uri.LocalPath, StringComparison.Ordinal)))

                    let! source =
                        match sourceFile with
                        | Some file ->
                            task {
                                let! text = file.GetSource()
                                return Some text
                            }
                        | None -> context.Workspace.Query.GetSource uri

                    match source with
                    | None ->
                        ensureActiveContextUnchanged ()
                        let response, struct (deltaOutcome, editLen) = buildResponse [||]
                        deltaResult <- deltaOutcome
                        editDataLength <- editLen
                        outcome <- "no_source"
                        return response
                    | Some source ->
                        let source = InteractiveInput.source document.Header source
                        documentLength <- source.Length

                        spanLength <-
                            match range with
                            | None -> source.Length
                            | Some r when r.Start.Line = r.End.Line -> max 0 (r.End.Character - r.Start.Character)
                            | Some _ -> -1

                        let! semanticClassification =
                            match document.Snapshot with
                            | Some snapshot ->
                                context.Workspace.Checker.GetBackgroundSemanticClassificationForFile(
                                    uri.LocalPath,
                                    snapshot,
                                    "LSP Get semantic classification"
                                )
                            | None -> async.Return None

                        semanticData <- semanticClassification.IsSome

                        let semanticItems =
                            match semanticClassification with
                            | None -> [||]
                            | Some view ->
                                let items = ResizeArray<SemanticClassificationItem>()

                                view.ForEach(fun item ->
                                    match InteractiveInput.tryRange document.Header item.Range with
                                    | ValueSome range -> items.Add(SemanticClassificationItem((range, item.Type)))
                                    | ValueNone -> ())

                                items.ToArray()

                        let parsingOptions = this.GetParsingOptions(uri, context, document.Snapshot)

                        let data =
                            LspSemanticTokens.encodeFor source uri.LocalPath semanticItems range parsingOptions cancellationToken

                        ensureActiveContextUnchanged ()
                        let response, struct (deltaOutcome, editLen) = buildResponse data
                        deltaResult <- deltaOutcome
                        editDataLength <- editLen
                        tokenCount <- data.Length / 5
                        outcome <- "completed"
                        return response
                with
                | :? OperationCanceledException as error ->
                    outcome <- "cancelled"
                    ExceptionDispatchInfo.Capture(error).Throw()
                    return Unchecked.defaultof<_>
                | :? LocalRpcException as error when error.ErrorCode = LspErrorCodes.ContentModified ->
                    outcome <- "content_modified"
                    ExceptionDispatchInfo.Capture(error).Throw()
                    return Unchecked.defaultof<_>
            finally
                // One end timestamp keeps provider_duration_ms >= duration_ms.
                let endTimestamp = Stopwatch.GetTimestamp()

                let elapsedMs start =
                    (endTimestamp - start) * 1000L / Stopwatch.Frequency

                Telemetry.reportEvent
                    telemetry
                    TelemetryEvents.GetSemanticTokens
                    [|
                        "uri_hash", hash uri :> obj
                        "request_kind", requestKind :> obj
                        "context_source", contextSource :> obj
                        "isOpenDocument", context.IsDocumentOpen uri :> obj
                        "outcome", outcome :> obj
                        "semantic_data_available", semanticData :> obj
                        "synthetic_project", syntheticProject :> obj
                        "token_count", tokenCount :> obj
                        "provider_duration_ms", elapsedMs providerStart :> obj
                        "duration_ms", elapsedMs handlerStart :> obj
                        if documentLength >= 0 then
                            "document_length", documentLength :> obj
                        if spanLength >= 0 then
                            "textSpanLength", spanLength :> obj
                        match deltaResult with
                        | ValueSome result -> "delta_result", result :> obj
                        | ValueNone -> ()
                        match editDataLength with
                        | ValueSome length -> "edit_data_length", length :> obj
                        | ValueNone -> ()
                        match range with
                        | Some r when r.Start.Line <> r.End.Line ->
                            "range_start_line", r.Start.Line :> obj
                            "range_start_character", r.Start.Character :> obj
                            "range_end_line", r.End.Line :> obj
                            "range_end_character", r.End.Character :> obj
                        | _ -> ()
                    |]
        }
        |> CancellableTask.start cancellationToken

    member private this.GetFullSemanticTokens
        (textDocument: TextDocumentIdentifier, context: FSharpRequestContext, cancellationToken: CancellationToken)
        =
        let resultCache =
            context.LspServices.GetRequiredService<SemanticTokensResultCache>()

        this.GetSemanticTokens(
            textDocument,
            context,
            "full",
            None,
            (fun data ->
                let resultId = resultCache.Store(textDocument.Uri, data)
                SemanticTokens(ResultId = resultId, Data = data), struct (ValueNone, ValueNone)),
            cancellationToken
        )

    member private this.GetRangeSemanticTokens
        (textDocument: TextDocumentIdentifier, range: Range, context: FSharpRequestContext, cancellationToken: CancellationToken)
        =
        this.GetSemanticTokens(
            textDocument,
            context,
            "range",
            Some range,
            (fun data -> SemanticTokens(Data = data), struct (ValueNone, ValueNone)),
            cancellationToken
        )

    member private this.GetDeltaSemanticTokens
        (
            textDocument: TextDocumentIdentifier,
            previousResultId: string | null,
            context: FSharpRequestContext,
            cancellationToken: CancellationToken
        ) =
        let resultCache =
            context.LspServices.GetRequiredService<SemanticTokensResultCache>()

        this.GetSemanticTokens(
            textDocument,
            context,
            "delta",
            None,
            (fun data ->
                let previous = resultCache.TryGet(textDocument.Uri, previousResultId)
                let resultId = resultCache.Store(textDocument.Uri, data)

                match previous with
                | ValueNone ->
                    SumType<SemanticTokens, SemanticTokensDelta>(SemanticTokens(ResultId = resultId, Data = data)),
                    struct (ValueSome "unknown_previous", ValueNone)
                | ValueSome previousData ->
                    let edits = LspSemanticTokens.computeEdits previousData data

                    match edits with
                    | [||] ->
                        SumType<SemanticTokens, SemanticTokensDelta>(SemanticTokensDelta(ResultId = resultId, Edits = [||])),
                        struct (ValueSome "edits", ValueSome 0)
                    | [| edit |] ->
                        let editLen =
                            match edit.Data with
                            | null -> 0
                            | editData -> editData.Length

                        if editLen < data.Length then
                            SumType<SemanticTokens, SemanticTokensDelta>(SemanticTokensDelta(ResultId = resultId, Edits = edits)),
                            struct (ValueSome "edits", ValueSome editLen)
                        else
                            SumType<SemanticTokens, SemanticTokensDelta>(SemanticTokens(ResultId = resultId, Data = data)),
                            struct (ValueSome "full_fallback", ValueNone)
                    | _ ->
                        SumType<SemanticTokens, SemanticTokensDelta>(SemanticTokens(ResultId = resultId, Data = data)),
                        struct (ValueSome "full_fallback", ValueNone)),
            cancellationToken
        )

    interface ITextDocumentIdentifierHandler<SemanticTokensParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: SemanticTokensParams) = request.TextDocument

    interface ITextDocumentIdentifierHandler<SemanticTokensRangeParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: SemanticTokensRangeParams) = request.TextDocument

    interface ITextDocumentIdentifierHandler<SemanticTokensDeltaParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: SemanticTokensDeltaParams) = request.TextDocument

    interface IRequestHandler<SemanticTokensParams, SemanticTokens, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentSemanticTokensFullName, LanguageServerConstants.DefaultLanguageName)>]
        member this.HandleRequestAsync(request: SemanticTokensParams, context: FSharpRequestContext, cancellationToken: CancellationToken) =
            this.GetFullSemanticTokens(request.TextDocument, context, cancellationToken)

    interface IRequestHandler<SemanticTokensRangeParams, SemanticTokens, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentSemanticTokensRangeName, LanguageServerConstants.DefaultLanguageName)>]
        member this.HandleRequestAsync
            (request: SemanticTokensRangeParams, context: FSharpRequestContext, cancellationToken: CancellationToken)
            =
            this.GetRangeSemanticTokens(request.TextDocument, request.Range, context, cancellationToken)

    interface IRequestHandler<SemanticTokensDeltaParams, SumType<SemanticTokens, SemanticTokensDelta>, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentSemanticTokensFullDeltaName, LanguageServerConstants.DefaultLanguageName)>]
        member this.HandleRequestAsync
            (request: SemanticTokensDeltaParams, context: FSharpRequestContext, cancellationToken: CancellationToken)
            =
            this.GetDeltaSemanticTokens(request.TextDocument, request.PreviousResultId, context, cancellationToken)
