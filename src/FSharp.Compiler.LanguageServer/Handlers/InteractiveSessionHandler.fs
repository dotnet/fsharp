namespace FSharp.Compiler.LanguageServer.Handlers

open System
open System.Collections.Immutable
open System.IO
open System.Text.Json.Serialization
open System.Threading
open System.Threading.Tasks

open Microsoft.CommonLanguageServerProtocol.Framework

open FSharp.Compiler.LanguageServer.Common

/// The notifications a host of F# Interactive sends, so that the input it shows is checked against the session.
module InteractiveMethods =
    [<Literal>]
    let StartSession = "fsharp/interactive/startSession"

    [<Literal>]
    let EndSession = "fsharp/interactive/endSession"

    [<Literal>]
    let AddInput = "fsharp/interactive/addInput"

    [<Literal>]
    let AddSubmission = "fsharp/interactive/addSubmission"

// The fields are named as they appear in the messages.

/// Starts a session. The same id starts it over, after a reset.
[<CLIMutable>]
type StartInteractiveSessionParams =
    {
        sessionId: string
        /// Selects the SDK, through its global.json.
        workingDirectory: string
        /// The options F# Interactive was started with, such as --define and --langversion.
        options: ImmutableArray<string> voption
    }

[<CLIMutable>]
type EndInteractiveSessionParams = { sessionId: string }

/// Makes a document an input of the session, before or after the document is opened.
[<CLIMutable>]
type AddInteractiveInputParams =
    {
        sessionId: string
        /// The file need not exist. Its folder is where relative paths in directives start.
        [<JsonConverter(typeof<AbsoluteUriConverter>)>]
        uri: Uri
    }

/// Reports code that ran to completion. Code that failed is not reported: it leaves nothing in the session.
[<CLIMutable>]
type AddInteractiveSubmissionParams =
    {
        sessionId: string
        code: string
        /// The assemblies the directives in the code resolved to.
        references: ImmutableArray<string> voption
        /// The files the directives in the code loaded, in compilation order.
        sourceFiles: ImmutableArray<string> voption
    }

type InteractiveSessionHandler(sessions: InteractiveSessions, syntheticProjects: SyntheticProjects, logger: ILspLogger) =
    let orEmpty items =
        items |> ValueOption.defaultValue ImmutableArray<string>.Empty

    /// Fails for a null or an empty path. Once in the session, it would stop the server when a document is opened.
    let validPaths items =
        let paths = orEmpty items

        for path in paths do
            Path.GetFullPath path |> ignore

        paths

    /// A notification cannot return an error, and an exception from one that changes state stops the server. So one
    /// that is not valid is only logged.
    let handle (change: unit -> Task) : Task =
        task {
            try
                do! change ()
            with error ->
                logger.LogException(error, "Ignored a notification about an F# Interactive session.", [||])
        }

    interface IMethodHandler with
        member _.MutatesSolutionState = true

    interface INotificationHandler<StartInteractiveSessionParams, FSharpRequestContext> with
        [<LanguageServerEndpoint(InteractiveMethods.StartSession, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleNotificationAsync(request: StartInteractiveSessionParams, _context, _cancellationToken: CancellationToken) =
            handle (fun () ->
                sessions.Start(request.sessionId, request.workingDirectory, orEmpty request.options)
                Task.CompletedTask)

    interface INotificationHandler<EndInteractiveSessionParams, FSharpRequestContext> with
        [<LanguageServerEndpoint(InteractiveMethods.EndSession, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleNotificationAsync(request: EndInteractiveSessionParams, _context, _cancellationToken: CancellationToken) =
            handle (fun () ->
                sessions.End request.sessionId
                Task.CompletedTask)

    interface INotificationHandler<AddInteractiveInputParams, FSharpRequestContext> with
        [<LanguageServerEndpoint(InteractiveMethods.AddInput, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleNotificationAsync(request: AddInteractiveInputParams, _context, _cancellationToken: CancellationToken) =
            handle (fun () ->
                if sessions.AddInput(request.sessionId, request.uri) then
                    // A document opened before this notification was taken for a loose script.
                    syntheticProjects.Remove request.uri

                Task.CompletedTask)

    interface INotificationHandler<AddInteractiveSubmissionParams, FSharpRequestContext> with
        [<LanguageServerEndpoint(InteractiveMethods.AddSubmission, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleNotificationAsync(request: AddInteractiveSubmissionParams, _context, _cancellationToken: CancellationToken) =
            handle (fun () ->
                sessions.AddSubmission(request.sessionId, request.code, validPaths request.references, validPaths request.sourceFiles))
