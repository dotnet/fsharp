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

    member private this.GetSemanticTokens
        (textDocument: TextDocumentIdentifier, context: FSharpRequestContext, range: Range option, cancellationToken: CancellationToken)
        =
        cancellableTask {
            let stopwatch = Stopwatch.StartNew()
            let uri = textDocument.Uri
            let telemetry = context.LspServices.GetRequiredService<ILspTelemetry>()
            let handlerStopwatch = Stopwatch.StartNew()
            let mutable outcome = "faulted"
            let mutable contextSource = "default"
            let mutable semanticData = false
            let mutable syntheticProject = false
            let mutable documentLength = -1
            let mutable spanLength = -1
            let mutable tokenCount = 0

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
                        |> Option.exists (fun snapshot ->
                            context.LspServices.GetRequiredService<SyntheticProjects>().IsSynthetic snapshot.Identifier)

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
                        outcome <- "no_source"
                        return LspSemanticTokens.emptyResponse ()
                    | Some source ->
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
                                view.ForEach items.Add
                                items.ToArray()

                        let parsingOptions = this.GetParsingOptions(uri, context, document.Snapshot)

                        let response =
                            LspSemanticTokens.responseFor source uri.LocalPath semanticItems range parsingOptions cancellationToken

                        ensureActiveContextUnchanged ()
                        tokenCount <- response.Data.Length / 5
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
                Telemetry.reportEvent
                    telemetry
                    TelemetryEvents.GetSemanticTokens
                    [|
                        "uri_hash", hash uri :> obj
                        "request_kind", (if range.IsSome then "range" else "full") :> obj
                        "context_source", contextSource :> obj
                        "isOpenDocument", context.IsDocumentOpen uri :> obj
                        "outcome", outcome :> obj
                        "semantic_data_available", semanticData :> obj
                        "synthetic_project", syntheticProject :> obj
                        "token_count", tokenCount :> obj
                        "provider_duration_ms", stopwatch.ElapsedMilliseconds :> obj
                        "duration_ms", handlerStopwatch.ElapsedMilliseconds :> obj
                        if documentLength >= 0 then
                            "document_length", documentLength :> obj
                        if spanLength >= 0 then
                            "textSpanLength", spanLength :> obj
                        match range with
                        | Some r ->
                            "range_start_line", r.Start.Line :> obj
                            "range_start_character", r.Start.Character :> obj
                            "range_end_line", r.End.Line :> obj
                            "range_end_character", r.End.Character :> obj
                        | None -> ()
                    |]
        }
        |> CancellableTask.start cancellationToken

    interface ITextDocumentIdentifierHandler<SemanticTokensParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: SemanticTokensParams) = request.TextDocument

    interface ITextDocumentIdentifierHandler<SemanticTokensRangeParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: SemanticTokensRangeParams) = request.TextDocument

    interface IRequestHandler<SemanticTokensParams, SemanticTokens, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentSemanticTokensFullName, LanguageServerConstants.DefaultLanguageName)>]
        member this.HandleRequestAsync(request: SemanticTokensParams, context: FSharpRequestContext, cancellationToken: CancellationToken) =
            this.GetSemanticTokens(request.TextDocument, context, None, cancellationToken)

    interface IRequestHandler<SemanticTokensRangeParams, SemanticTokens, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentSemanticTokensRangeName, LanguageServerConstants.DefaultLanguageName)>]
        member this.HandleRequestAsync
            (request: SemanticTokensRangeParams, context: FSharpRequestContext, cancellationToken: CancellationToken)
            =
            this.GetSemanticTokens(request.TextDocument, context, Some request.Range, cancellationToken)
