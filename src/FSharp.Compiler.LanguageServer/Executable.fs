module FSharp.Compiler.LanguageServer.Executable

open System
open System.IO
open System.IO.Pipes

open Internal.Utilities.Library

open StreamJsonRpc

[<Literal>]
let private PipeOption = "--pipe="

/// Standard input and output, or the pipe that the client listens on. Editors name it with --pipe, some of them with
/// the prefix that Windows gives to pipes.
let private connect (argv: string[]) : struct (Stream * Stream) =
    match
        argv
        |> Array.tryFindV (fun argument -> argument.StartsWith(PipeOption, StringComparison.Ordinal))
    with
    | ValueSome option ->
        let name = option.Substring(PipeOption.Length).Replace(@"\\.\pipe\", "")

        let pipe =
            new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous)

        pipe.Connect(TimeSpan.FromSeconds 30.)
        struct (pipe, pipe)
    | ValueNone -> struct (Console.OpenStandardOutput(), Console.OpenStandardInput())

[<EntryPoint>]
let main argv =

    let formatter = createConfiguredFormatter ()
    let struct (output, input) = connect argv

    let messageHandler = new HeaderDelimitedMessageHandler(output, input, formatter)

    let jsonRpc = new JsonRpc(messageHandler)

    let server =
        new FSharpLanguageServer(jsonRpc, formatter.JsonSerializerOptions, (LspLogger Console.Error.Write))

    jsonRpc.StartListening()

    server.WaitForExitAsync().GetAwaiter().GetResult()

    0
