// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Interactive

open System
open System.Collections.Generic
open System.ComponentModel.Composition
open System.IO
open System.Threading
open System.Threading.Tasks

open Microsoft.VisualStudio.LanguageServer.Client
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Threading
open Microsoft.VisualStudio.Utilities

open Newtonsoft.Json.Linq
open StreamJsonRpc

/// The input has a content type of its own. The features that Visual Studio has for F# source need a project.
module internal InteractiveInputContentType =
    [<Literal>]
    let Name = "F# Interactive Input"

    /// An input that has run keeps its lexical colours. The language server does not know it any more.
    [<Literal>]
    let SubmittedName = "F# Interactive Submission"

type internal InteractiveInputContentTypeDefinition() =
    [<Export; Name(InteractiveInputContentType.Name); BaseDefinition(CodeRemoteContentDefinition.CodeRemoteBaseTypeName)>]
    member val Input: ContentTypeDefinition | null = null with get, set

    [<Export; Name(InteractiveInputContentType.SubmittedName); BaseDefinition("code")>]
    member val Submitted: ContentTypeDefinition | null = null with get, set

/// Gives the input buffers of the window to the language server.
[<Export; Sealed>]
type internal InteractiveInputDocuments
    [<ImportingConstructor>]
    (documents: ITextDocumentFactoryService, contentTypes: IContentTypeRegistryService) =

    let session = LanguageServerSession()

    let mutable directory =
        Environment.GetFolderPath Environment.SpecialFolder.UserProfile

    let mutable count = 0
    let mutable current: ITextBuffer | null = null

    member _.Session = session

    /// Where the session runs, or will run once it has started.
    member _.Directory
        with get () = directory
        and set value = directory <- value

    member _.SessionStarted(remote: RemoteSession) =
        directory <- remote.Initialization.workingDirectory
        session.Start(directory, remote.Options.CompilerOptions)

    /// Visual Studio opens a document on the server when a buffer that has a path gets its content type.
    /// The window sets the content type first, so it is set again here.
    member _.Add(buffer: ITextBuffer) =
        match current with
        | NonNull submitted when not (obj.ReferenceEquals(submitted, buffer)) ->
            submitted.ChangeContentType(contentTypes.GetContentType InteractiveInputContentType.SubmittedName, null)
        | _ -> ()

        current <- buffer

        match documents.TryGetTextDocument buffer with
        | true, NonNull document ->
            count <- count + 1
            let path = Path.Combine(directory, $"Submission{count}.fsx")
            session.AddInput(Uri path)
            document.Rename path
            let contentType = buffer.ContentType
            buffer.ChangeContentType(contentTypes.GetContentType "inert", null)
            buffer.ChangeContentType(contentType, null)
        | _ -> ()

/// An event whose handlers return tasks, which the F# event types do not support.
type private AsyncEvent() =
    let handlers = List<AsyncEventHandler<EventArgs>>()

    member _.InvokeAsync(sender: obj) : Task =
        task {
            for handler in lock handlers handlers.ToArray do
                do! handler.Invoke(sender, EventArgs.Empty)
        }

    interface IDelegateEvent<AsyncEventHandler<EventArgs>> with
        member _.AddHandler handler =
            lock handlers (fun () -> handlers.Add handler)

        member _.RemoveHandler handler =
            lock handlers (fun () -> handlers.Remove handler |> ignore)

/// Tells when a server is ready. Visual Studio starts a crashed server again without calling OnServerInitializedAsync.
type private ReadyListener(onReady: unit -> unit) =

    interface ILanguageClientMiddleLayer2<JToken> with
        member _.CanHandle rpcMethod =
            String.Equals(rpcMethod, "initialized", StringComparison.Ordinal)

        member _.HandleRequestAsync(_, parameters, send) = send.Invoke parameters

        member _.HandleNotificationAsync(_, parameters, send) =
            task {
                do! send.Invoke parameters
                onReady ()
            }

/// Connects the input of the window to the F# language server. Without a server the window works as before.
[<Export(typeof<ILanguageClient>)>]
[<ContentType(InteractiveInputContentType.Name)>]
type internal InteractiveLanguageClient [<ImportingConstructor>] (inputs: InteractiveInputDocuments) =

    let start = AsyncEvent()
    let stop = AsyncEvent()
    let mutable rpc: JsonRpc | null = null

    let ready =
        ReadyListener(fun () ->
            match rpc with
            | null -> ()
            | server ->
                inputs.Session.Connect(fun rpcMethod parameters ->
                    // A failure means that the connection is lost. The next server hears everything again.
                    server.NotifyWithParameterObjectAsync(rpcMethod, parameters).Forget()))

    static member Name = "F# Interactive"

    interface ILanguageClient with
        member _.Name = InteractiveLanguageClient.Name
        member _.ConfigurationSections = null
        member _.InitializationOptions = null
        member _.FilesToWatch = null
        member _.ShowNotificationOnInitializeFailed = true

        [<CLIEvent>]
        member _.StartAsync = start :> IDelegateEvent<AsyncEventHandler<EventArgs>>

        [<CLIEvent>]
        member _.StopAsync = stop :> IDelegateEvent<AsyncEventHandler<EventArgs>>

        member this.OnLoadedAsync() : Task =
            task {
                let! installed = LanguageServerProcess.findAsync inputs.Directory CancellationToken.None

                if not installed.IsEmpty then
                    do! start.InvokeAsync this
            }

        member _.ActivateAsync cancellationToken =
            task {
                let! pipe = LanguageServerProcess.startAsync inputs.Directory cancellationToken
                return new Connection(pipe, pipe)
            }

        member _.OnServerInitializedAsync() = Task.CompletedTask

        member _.OnServerInitializeFailedAsync _ =
            Task.FromResult<InitializationFailureContext | null> null

    interface ILanguageClientCustomMessage2 with
        member _.MiddleLayer = ready
        member _.CustomMessageTarget = null

        member _.AttachForCustomMessageAsync server =
            rpc <- server

            server.Disconnected.Add(fun _ ->
                if obj.ReferenceEquals(rpc, server) then
                    inputs.Session.Disconnect())

            Task.CompletedTask