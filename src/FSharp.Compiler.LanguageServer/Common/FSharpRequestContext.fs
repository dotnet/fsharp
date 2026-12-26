namespace FSharp.Compiler.LanguageServer.Common

open Microsoft.CommonLanguageServerProtocol.Framework
open Microsoft.VisualStudio.LanguageServer.Protocol
open System
open System.Collections.Concurrent
open System.Threading
open System.Threading.Tasks

open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.LanguageServer

#nowarn "57"

/// Document state captured in request queue order, before later notifications can change the workspace.
type internal RequestDocument =
    {
        Uri: Uri
        ExplicitContext: FSharpProjectIdentifier option
        ActiveContext: FSharpProjectIdentifier option
        Snapshot: FSharpProjectSnapshot option
        /// What precedes the client's text in the snapshot. Empty unless the document is an F# Interactive input.
        Header: string
    }

    /// The document in the snapshot.
    member this.SourceFile =
        this.Snapshot
        |> Option.bind (fun snapshot ->
            snapshot.SourceFiles
            |> Array.tryFind (fun file -> String.Equals(file.FileName, this.Uri.LocalPath, StringComparison.Ordinal)))

type FSharpRequestContext
    private
    (
        lspServices: ILspServices,
        logger: ILspLogger,
        workspace: FSharpWorkspace,
        activeProjectContexts: ConcurrentDictionary<string, FSharpProjectIdentifier>,
        openDocuments: ConcurrentDictionary<string, byte>,
        document: Task<RequestDocument> option
    ) =
    new(lspServices, logger, workspace) =
        FSharpRequestContext(lspServices, logger, workspace, ConcurrentDictionary(pathComparer), ConcurrentDictionary(pathComparer), None)

    /// The document state captured when the request was dequeued, if its handler identifies a text document.
    member internal _.Document = document

    /// The state captured when the request was dequeued, or the current one for a handler that did not ask for it.
    member internal this.GetDocument(textDocument: TextDocumentIdentifier) =
        match document with
        | Some document -> document
        | None -> Task.FromResult(this.CaptureDocument textDocument)

    member internal _.GetParsingOptions(document: RequestDocument) =
        document.Snapshot
        |> Option.map (fun snapshot ->
            let options, _ =
                // Should these be cached somewhere?
                workspace.Checker.GetParsingOptionsFromCommandLineArgs(
                    [ document.Uri.LocalPath ],
                    snapshot.ProjectConfig.CommandLineOptions,
                    isInteractive = snapshot.UseScriptResolutionRules,
                    isEditing = true
                )

            options)

    member internal this.CaptureDocument(textDocument: TextDocumentIdentifier) =
        let explicitContext = tryGetProjectContext textDocument
        let activeContext = this.TryGetActiveProjectContext textDocument.Uri

        let candidates = this.SyntheticProjects.ProjectsFor textDocument.Uri

        let snapshot =
            Option.orElse activeContext explicitContext
            |> Option.bind (fun context -> candidates |> Array.tryFind (fun snapshot -> snapshot.Identifier = context))
            |> Option.orElse (Array.tryHead candidates)

        {
            Uri = textDocument.Uri
            ExplicitContext = explicitContext
            ActiveContext = activeContext
            Snapshot = snapshot
            Header = this.InteractiveSessions.HeaderOf textDocument.Uri
        }

    member internal this.WithDocument(textDocument: TextDocumentIdentifier) =
        let document =
            // Capture failures fault this request; exceptions thrown while the queue creates contexts stop the server.
            try
                Task.FromResult(this.CaptureDocument textDocument)
            with error ->
                Task.FromException<RequestDocument> error

        FSharpRequestContext(lspServices, logger, workspace, activeProjectContexts, openDocuments, Some document)

    member internal _.IsDocumentOpen(uri: Uri) = openDocuments.ContainsKey uri.LocalPath
    member internal _.OpenDocument(uri: Uri) = openDocuments[uri.LocalPath] <- 0uy

    member internal _.CloseDocument(uri: Uri) =
        openDocuments.TryRemove uri.LocalPath |> ignore

    member _.LspServices = lspServices
    member _.Logger = logger
    member _.Workspace = workspace

    member _.SyntheticProjects: SyntheticProjects =
        lspServices.GetRequiredService<SyntheticProjects>()

    member _.InteractiveSessions: InteractiveSessions =
        lspServices.GetRequiredService<InteractiveSessions>()

    member _.TryGetActiveProjectContext(uri: Uri) =
        match activeProjectContexts.TryGetValue uri.LocalPath with
        | true, identifier -> Some identifier
        | _ -> None

    member _.SetActiveProjectContext(uri: Uri, identifier) =
        activeProjectContexts[uri.LocalPath] <- identifier

    member _.ClearActiveProjectContext(uri: Uri) =
        activeProjectContexts.TryRemove uri.LocalPath |> ignore

type ContextHolder(workspace, lspServices: ILspServices) =

    let logger = lspServices.GetRequiredService<ILspLogger>()

    let context = FSharpRequestContext(lspServices, logger, workspace)

    member _.GetContext() = context

    member _.UpdateWorkspace(f) = f context.Workspace

type FShapRequestContextFactory(lspServices: ILspServices) =

    inherit AbstractRequestContextFactory<FSharpRequestContext>()

    override _.CreateRequestContextAsync<'TRequestParam>
        (
            _queueItem: QueueItem<FSharpRequestContext>,
            methodHandler: IMethodHandler,
            requestParam: 'TRequestParam,
            _cancellationToken: CancellationToken
        ) =
        let context = lspServices.GetRequiredService<ContextHolder>().GetContext()

        let context =
            match methodHandler with
            | :? ITextDocumentIdentifierHandler<'TRequestParam, TextDocumentIdentifier> as handler ->
                context.WithDocument(handler.GetTextDocumentIdentifier requestParam)
            | _ -> context

        Task.FromResult context
