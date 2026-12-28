// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Interactive

open System
open System.Collections.Immutable

/// Tells the language server what the F# Interactive session ran and which document is its input.
[<Sealed>]
type internal LanguageServerSession() =

    /// An fsi from an older SDK does not report the lists, and a serializer cannot write an array without a value.
    static let orEmpty (items: ImmutableArray<string>) =
        if items.IsDefault then ImmutableArray.Empty else items

    let sessionId = Guid.NewGuid().ToString "N"
    let gate = obj ()
    let submissions = ResizeArray<obj>()
    let mutable start: obj voption = ValueNone
    let mutable input: Uri voption = ValueNone
    let mutable server: (string -> obj -> unit) voption = ValueNone

    let send rpcMethod parameters =
        server |> ValueOption.iter (fun notify -> notify rpcMethod parameters)

    let sendStart parameters =
        send "fsharp/interactive/startSession" parameters

    let sendSubmission parameters =
        send "fsharp/interactive/addSubmission" parameters

    let sendInput () =
        input
        |> ValueOption.iter (fun uri ->
            send
                "fsharp/interactive/addInput"
                {|
                    sessionId = sessionId
                    uri = uri.AbsoluteUri
                |})

    /// A server that starts after the session, or starts again, hears all of it.
    member _.Connect(notify: string -> obj -> unit) =
        lock gate (fun () ->
            server <- ValueSome notify

            start
            |> ValueOption.iter (fun parameters ->
                sendStart parameters
                submissions |> Seq.iter sendSubmission
                sendInput ()))

    member _.Disconnect() =
        lock gate (fun () -> server <- ValueNone)

    /// Starts the session, or starts it over. A reset keeps the text that is not submitted yet, so the input stays.
    member _.Start(workingDirectory: string, options: string[]) =
        lock gate (fun () ->
            let parameters =
                {|
                    sessionId = sessionId
                    workingDirectory = workingDirectory
                    options = options
                |}
                :> obj

            start <- ValueSome parameters
            submissions.Clear()
            sendStart parameters
            sendInput ())

    member _.AddInput(uri: Uri) =
        lock gate (fun () ->
            input <- ValueSome uri

            if start.IsSome then
                sendInput ())

    /// The code is what stays in the session. The references and files stay even if the code that follows them failed.
    member _.AddSubmission(code: string, references: ImmutableArray<string>, sourceFiles: ImmutableArray<string>) =
        lock gate (fun () ->
            let parameters =
                {|
                    sessionId = sessionId
                    code = code
                    references = orEmpty references
                    sourceFiles = orEmpty sourceFiles
                |}
                :> obj

            submissions.Add parameters
            sendSubmission parameters)

    member _.End() =
        lock gate (fun () ->
            start <- ValueNone
            input <- ValueNone
            submissions.Clear()
            send "fsharp/interactive/endSession" {| sessionId = sessionId |})