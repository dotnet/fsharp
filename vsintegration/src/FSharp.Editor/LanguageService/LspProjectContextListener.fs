namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Concurrent
open System.ComponentModel.Composition
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.LanguageServer.Client
open Microsoft.VisualStudio.LanguageServices
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Text.Editor
open Microsoft.VisualStudio.Threading
open Microsoft.VisualStudio.Utilities

#nowarn "44"

[<Export(typeof<IWpfTextViewCreationListener>)>]
[<ContentType(Constants.FSharpContentType)>]
[<TextViewRole(PredefinedTextViewRoles.Document)>]
[<PartCreationPolicy(CreationPolicy.Shared)>]
type internal LspProjectContextListener [<ImportingConstructor>] (broker: ILanguageServiceBroker2, workspace: VisualStudioWorkspace) =
    let options = workspace.Services.GetService<EditorOptions>()

    let telemetry =
        new LspTelemetryConsentForwarder(
            HighlightingTelemetry.instance,
            options,
            ThreadHelper.JoinableTaskContext,
            (fun parameters cancellationToken ->
                let request =
                    GeneralRequest<_, HighlightingTelemetryConfigurationResult>(
                        Method = "fsharp/telemetry/configure",
                        LanguageServerName = "FSharp Analyzer LSP server",
                        Request = parameters
                    )

                broker.RequestAsync(request, cancellationToken))
        )

    let views = ConcurrentDictionary<IWpfTextView, unit -> unit>()

    // Covers the language client's startup, which the first context change usually precedes.
    let contextRetryDelays = [ 500; 1000; 2000; 4000; 8000; 15000; 30000 ]

    let loaded =
        EventHandler<LanguageClientLoadedEventArgs>(fun _ args ->
            if args.ClientInstance.Client.Name = "FSharp Analyzer LSP server" then
                telemetry.Configure true
                // A restarted server has lost the contexts it was sent.
                for KeyValue(_, updateContext) in views do
                    updateContext ())

    do broker.LanguageClientLoaded.AddHandler loaded

    interface IDisposable with
        member _.Dispose() =
            broker.LanguageClientLoaded.RemoveHandler loaded
            (telemetry :> IDisposable).Dispose()

    interface IWpfTextViewCreationListener with
        member _.TextViewCreated(view) =
            let struct (settingValue, provider) =
                HighlightingTelemetry.readProvider ServiceProvider.GlobalProvider

            telemetry.RegisterView(settingValue, provider, view.Closed)

            if provider = "lsp" then
                let cancellation = new CancellationTokenSource()
                let cancellationToken = cancellation.Token
                let requests = ThreadHelper.JoinableTaskContext.CreateCollection()
                let factory = ThreadHelper.JoinableTaskContext.CreateFactory requests

                let focused = EventHandler(fun _ _ -> telemetry.Configure(retry = true))

                view.GotAggregateFocus.AddHandler focused

                // ValueNone when the document has no project context to send; ValueSome false while the
                // language client or the server cannot accept it yet.
                let trySendContext () =
                    task {
                        let document = view.TextSnapshot.GetOpenDocumentInCurrentContextWithChanges()

                        match document with
                        | null -> return ValueSome false
                        | document when isNull document.Project.OutputFilePath -> return ValueNone
                        | document ->
                            // The Roslyn navbar does not populate the LSP client's navbar context.
                            let parameters =
                                {|
                                    Uri = Uri(document.FilePath)
                                    ProjectFileName = document.Project.FilePath
                                    OutputFileName = document.Project.OutputFilePath
                                |}

                            let request =
                                DocumentRequest<_, bool>(
                                    TextBuffer = view.TextBuffer,
                                    Method = "textDocument/fsharp/setActiveProjectContext",
                                    LanguageServerName = "FSharp Analyzer LSP server",
                                    ParameterFactory = (fun _ -> parameters)
                                )

                            let! accepted = broker.RequestAsync(request, cancellationToken)
                            return ValueSome accepted
                    }

                // Each update supersedes the retries of an earlier one.
                let generation = ref 0

                let updateContext () =
                    let current = Interlocked.Increment(&generation.contents)

                    factory
                        .RunAsync(fun () ->
                            task {
                                let mutable delays = contextRetryDelays
                                let mutable sending = true

                                while sending && Volatile.Read(&generation.contents) = current do
                                    match! trySendContext () with
                                    | ValueSome false ->
                                        match delays with
                                        | delay :: rest ->
                                            delays <- rest
                                            do! Task.Delay(delay, cancellationToken)
                                        | [] ->
                                            sending <- false
                                            System.Diagnostics.Trace.TraceWarning("F# LSP active project context was not accepted.")
                                    | _ -> sending <- false
                            }
                            :> Task)
                        .FileAndForget(
                            "vs/fsharp/lsp/projectContext",
                            fileOnlyIf = Func<Exception, bool>(fun _ -> HighlightingTelemetry.instance.IsEnabled options)
                        )

                let handler =
                    EventHandler<DocumentActiveContextChangedEventArgs>(fun _ args ->
                        if args.SourceTextContainer = view.TextBuffer.AsTextContainer() then
                            telemetry.Configure false
                            updateContext ())

                workspace.DocumentActiveContextChanged.AddHandler handler
                views[view] <- updateContext

                view.Closed.Add(fun _ ->
                    views.TryRemove view |> ignore
                    workspace.DocumentActiveContextChanged.RemoveHandler handler
                    cancellation.Cancel()
                    view.GotAggregateFocus.RemoveHandler focused

                    ThreadHelper.JoinableTaskFactory
                        .RunAsync(fun () ->
                            task {
                                try
                                    do! requests.JoinTillEmptyAsync()
                                finally
                                    cancellation.Dispose()
                            }
                            :> Task)
                        .FileAndForget(
                            "vs/fsharp/lsp/projectContext/close",
                            fileOnlyIf = Func<Exception, bool>(fun _ -> HighlightingTelemetry.instance.IsEnabled options)
                        ))

                updateContext ()
