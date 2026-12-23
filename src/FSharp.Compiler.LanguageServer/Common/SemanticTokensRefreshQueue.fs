namespace FSharp.Compiler.LanguageServer.Common

open System
open System.Threading
open System.Threading.Channels
open System.Threading.Tasks

open Microsoft.CommonLanguageServerProtocol.Framework
open Microsoft.VisualStudio.LanguageServer.Protocol

open FSharp.Compiler.LanguageServer
open StreamJsonRpc

#nowarn "3261"

type SemanticTokensRefreshOptions =
    {
        /// Coalesces bursts of project-context switches into one refresh.
        Delay: TimeSpan
        /// Waits before each retry of a refresh the client failed or did not answer.
        RetryDelays: TimeSpan list
        AttemptTimeout: TimeSpan
    }

    static member Default =
        {
            Delay = TimeSpan.FromMilliseconds 100.
            RetryDelays = [ TimeSpan.FromMilliseconds 500.; TimeSpan.FromSeconds 2. ]
            AttemptTimeout = TimeSpan.FromSeconds 10.
        }

/// Sends workspace/semanticTokens/refresh outside the request queue, so a client may pull tokens before replying.
type SemanticTokensRefreshQueue
    (
        jsonRpc: JsonRpc,
        config: FSharpLanguageServerConfig,
        initializeManager: IInitializeManager<InitializeParams, InitializeResult>,
        telemetry: ILspTelemetry,
        logger: ILspLogger,
        options: SemanticTokensRefreshOptions
    ) =
    let shutdown = new CancellationTokenSource()
    let shutdownToken = shutdown.Token

    // A single slot: requests made while a refresh is pending coalesce, those made while one is in flight cause one more.
    let pending =
        Channel.CreateBounded<unit>(BoundedChannelOptions(1, FullMode = BoundedChannelFullMode.DropWrite))

    [<VolatileField>]
    let mutable unsupported = false

    let report outcome (attempts: int) =
        Telemetry.reportEvent telemetry TelemetryEvents.SetActiveProjectContext [| "outcome", box outcome; "attempts", box attempts |]

    let clientSupportsRefresh () =
        let capabilities = initializeManager.GetInitializeParams().Capabilities

        not (isNull capabilities)
        && not (isNull capabilities.Workspace)
        && not (isNull capabilities.Workspace.SemanticTokens)
        && capabilities.Workspace.SemanticTokens.RefreshSupport

    let sendAsync () =
        task {
            use attempt = CancellationTokenSource.CreateLinkedTokenSource shutdownToken
            attempt.CancelAfter options.AttemptTimeout

            let request =
                jsonRpc.InvokeWithCancellationAsync(Methods.WorkspaceSemanticTokensRefreshName, null, attempt.Token)

            // StreamJsonRpc completes a cancelled request only once the client answers $/cancelRequest.
            request.ContinueWith(
                (fun (t: Task) -> t.Exception |> ignore),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            )
            |> ignore

            try
                do! request.WaitAsync(attempt.Token)
            with :? OperationCanceledException when not shutdownToken.IsCancellationRequested ->
                raise (TimeoutException("The client did not answer the semantic token refresh request."))
        }

    let refreshAsync () =
        task {
            let mutable attempts = 0
            let mutable retryDelays = options.RetryDelays
            let mutable completed = false

            while not completed do
                pending.Reader.TryRead() |> ignore
                attempts <- attempts + 1
                let mutable retryDelay = None

                try
                    do! sendAsync ()
                    report "refreshed" attempts
                    completed <- true
                with
                | :? RemoteMethodNotFoundException ->
                    unsupported <- true
                    logger.LogWarning("The client does not implement semantic token refresh.", [||])
                    report "refresh_unsupported" attempts
                    completed <- true
                | :? RemoteInvocationException
                | :? TimeoutException as error ->
                    match retryDelays with
                    | delay :: rest ->
                        logger.LogWarning($"Semantic token refresh failed, retrying: {error.Message}", [||])
                        retryDelays <- rest
                        retryDelay <- Some delay
                    | [] ->
                        logger.LogException(error, "Unable to refresh semantic tokens after a project context change.", [||])
                        Telemetry.reportFault telemetry TelemetryEvents.SetActiveProjectContext "Semantic token refresh failed." error
                        report "refresh_failed" attempts
                        completed <- true

                match retryDelay with
                | Some delay -> do! Task.Delay(delay, shutdownToken)
                | None -> ()
        }

    let runAsync () =
        task {
            let mutable running = true

            while running do
                try
                    let! available = pending.Reader.WaitToReadAsync(shutdownToken)

                    if available then
                        do! Task.Delay(options.Delay, shutdownToken)
                        do! refreshAsync ()
                    else
                        running <- false
                with
                | :? OperationCanceledException
                | :? ConnectionLostException
                | :? ObjectDisposedException -> running <- false
                | error ->
                    logger.LogException(error, "Semantic token refresh failed.", [||])
                    Telemetry.reportFault telemetry TelemetryEvents.SetActiveProjectContext "Semantic token refresh failed." error
        }

    let worker = lazy (Task.Run(fun () -> runAsync () :> Task))

    let stop () =
        shutdown.Cancel()
        pending.Writer.TryComplete() |> ignore

    /// Requests a refresh after a change already visible to requests queued from now on.
    member _.Enqueue() =
        if
            not shutdownToken.IsCancellationRequested
            && not unsupported
            && config.EnabledFeatures.SemanticTokens
            && clientSupportsRefresh ()
        then
            worker.Force() |> ignore
            pending.Writer.TryWrite(()) |> ignore

    interface IOnServerShutdown with
        member _.ShutdownAsync() =
            stop ()
            Task.CompletedTask

        member _.ExitAsync() = Task.CompletedTask

    interface IDisposable with
        member _.Dispose() = stop ()
