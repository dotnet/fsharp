namespace FSharp.Compiler.LanguageServer.Handlers

open Microsoft.CommonLanguageServerProtocol.Framework
open Microsoft.VisualStudio.LanguageServer.Protocol
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.LanguageServer.Common

open System.Threading
open System.Threading.Tasks

#nowarn "57"

type DocumentStateHandler() =
    interface IMethodHandler with
        member _.MutatesSolutionState = true

    interface IRequestHandler<DidOpenTextDocumentParams, SemanticTokensDeltaPartialResult, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentDidOpenName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleRequestAsync
            (request: DidOpenTextDocumentParams, context: FSharpRequestContext, _cancellationToken: CancellationToken)
            =
            let telemetry = context.LspServices.GetRequiredService<ILspTelemetry>()
            let contextHolder = context.LspServices.GetRequiredService<ContextHolder>()

            if not (context.InteractiveSessions.Update(request.TextDocument.Uri, request.TextDocument.Text)) then
                contextHolder.UpdateWorkspace _.Files.Open(request.TextDocument.Uri, request.TextDocument.Text)
                context.SyntheticProjects.Update(request.TextDocument.Uri, request.TextDocument.Text)

            context.OpenDocument(request.TextDocument.Uri)

            telemetry.ReportEvent(TelemetryEvents.DocumentOpened, [| "uri_hash", hash request.TextDocument.Uri :> obj |])

            Task.FromResult(SemanticTokensDeltaPartialResult())

    interface IRequestHandler<DidChangeTextDocumentParams, SemanticTokensDeltaPartialResult, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentDidChangeName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleRequestAsync
            (request: DidChangeTextDocumentParams, context: FSharpRequestContext, _cancellationToken: CancellationToken)
            =
            let contextHolder = context.LspServices.GetRequiredService<ContextHolder>()

            let text = request.ContentChanges[0].Text

            if not (context.InteractiveSessions.Update(request.TextDocument.Uri, text)) then
                contextHolder.UpdateWorkspace _.Files.Edit(request.TextDocument.Uri, text)
                context.SyntheticProjects.Update(request.TextDocument.Uri, text)

            context.OpenDocument(request.TextDocument.Uri)

            Task.FromResult(SemanticTokensDeltaPartialResult())

    interface INotificationHandler<DidSaveTextDocumentParams, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentDidSaveName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleNotificationAsync
            (_request: DidSaveTextDocumentParams, context: FSharpRequestContext, _cancellationToken: CancellationToken)
            =
            context.SyntheticProjects.DocumentSaved()
            Task.CompletedTask

    interface INotificationHandler<DidCloseTextDocumentParams, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentDidCloseName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleNotificationAsync
            (request: DidCloseTextDocumentParams, context: FSharpRequestContext, _cancellationToken: CancellationToken)
            =
            let telemetry = context.LspServices.GetRequiredService<ILspTelemetry>()
            let contextHolder = context.LspServices.GetRequiredService<ContextHolder>()

            contextHolder.UpdateWorkspace _.Files.Close(request.TextDocument.Uri)
            context.SyntheticProjects.Remove(request.TextDocument.Uri)
            context.InteractiveSessions.Remove(request.TextDocument.Uri)
            context.CloseDocument(request.TextDocument.Uri)
            context.ClearActiveProjectContext(request.TextDocument.Uri)
            context.LspServices.GetRequiredService<SemanticTokensResultCache>().Remove(request.TextDocument.Uri)

            telemetry.ReportEvent(TelemetryEvents.DocumentClosed, [| "uri_hash", hash request.TextDocument.Uri :> obj |])

            Task.CompletedTask
