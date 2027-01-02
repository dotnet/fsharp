/// The F# Interactive window's side of the protocol, against the server in a process of its own, as the window runs it.
module LanguageServer.InteractiveWindowProtocolTests

open System
open System.Collections.Immutable
open System.Diagnostics
open System.IO
open System.IO.Pipes
open Xunit

open FSharp.Compiler.LanguageServer
open LanguageServer.ProtocolHelpers
open Microsoft.VisualStudio.FSharp.Interactive
open Microsoft.VisualStudio.LanguageServer.Protocol
open StreamJsonRpc

/// The server as it ships, from its own output. The copy beside the tests has the packages for the framework of the
/// tests, and does not start on the older one that its runtimeconfig.json allows.
let private server =
    let output =
        DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))

    let configuration = nonNull output.Parent
    let bin = nonNull (nonNull configuration.Parent).Parent
    Path.Combine(bin.FullName, "FSharp.Compiler.LanguageServer", configuration.Name, "net8.0", "FSharp.Compiler.LanguageServer.dll")

let private dotnet =
    match Environment.GetEnvironmentVariable "DOTNET_HOST_PATH" with
    | null -> "dotnet"
    | path -> path

let private withServer (test: JsonRpc -> Threading.Tasks.Task<unit>) =
    task {
        // Short: on macOS the pipe is a socket whose whole path must fit in 104 characters.
        let pipeName = $"fsls{Guid.NewGuid():N}".Substring(0, 16)
        let pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous)
        use timeout = new Threading.CancellationTokenSource(TimeSpan.FromSeconds 60.)

        use serverProcess =
            nonNull (Process.Start(ProcessStartInfo(dotnet, $"exec --roll-forward Major \"{server}\" --pipe={pipeName}", UseShellExecute = false, CreateNoWindow = true)))

        try
            do! pipe.WaitForConnectionAsync timeout.Token
            let rpc = new JsonRpc(new HeaderDelimitedMessageHandler(pipe, pipe, createConfiguredFormatter ()))
            rpc.StartListening()
            let! _ = rpc.InvokeWithParameterObjectAsync<InitializeResult>("initialize", InitializeParams(Capabilities = ClientCapabilities()))
            do! rpc.NotifyWithParameterObjectAsync("initialized", InitializedParams())
            do! test rpc

            // The window only closes the pipe.
            pipe.Dispose()
            do! serverProcess.WaitForExitAsync timeout.Token
        finally
            if not serverProcess.HasExited then
                serverProcess.Kill()
    }

let private errors (rpc: JsonRpc) (uri: Uri) =
    task {
        let! report =
            rpc.InvokeWithParameterObjectAsync<RelatedFullDocumentDiagnosticReport>(
                Methods.TextDocumentDiagnosticName,
                DocumentDiagnosticParams(TextDocument = TextDocumentIdentifier(Uri = uri))
            )

        return [| for item in report.Items -> item.Code.Value.Second |]
    }

let private waitForErrors rpc uri expected =
    task {
        let clock = Stopwatch.StartNew()
        let! first = errors rpc uri
        let mutable actual = first

        while actual <> expected && clock.Elapsed < TimeSpan.FromSeconds 30. do
            do! Threading.Tasks.Task.Delay 100
            let! next = errors rpc uri
            actual <- next

        Assert.Equal<string>(expected, actual)
    }

[<Fact>]
let ``A server that starts after the session hears all of it, and follows it from then on`` () =
    withServer (fun rpc ->
        task {
            let directory = TestFramework.createTemporaryDirectory().FullName
            let library = Path.Combine(directory, "Lib.fsx")
            File.WriteAllText(library, "let helper x = x + 1")
            let uri = Uri(Path.Combine(directory, "Submission1.fsx"))

            let session = LanguageServerSession()
            session.AddInput uri
            session.Start(directory, [| "--define:FROM_OPTIONS" |])
            session.AddSubmission("#load \"Lib.fsx\"\n;;", ImmutableArray.Empty, ImmutableArray.Create library)
            session.AddSubmission("#if FROM_OPTIONS\nlet width = Lib.helper 1\n#endif\n;;", ImmutableArray.Empty, ImmutableArray.Empty)
            session.Connect(fun rpcMethod parameters -> rpc.NotifyWithParameterObjectAsync(rpcMethod, parameters).Wait())

            let item = TextDocumentItem(Uri = uri, LanguageId = "F#", Version = 1, Text = "let r: string = width")
            do! rpc.NotifyWithParameterObjectAsync(Methods.TextDocumentDidOpenName, DidOpenTextDocumentParams(TextDocument = item))
            do! waitForErrors rpc uri [| "FS0001" |]

            // What an fsi that does not report the lists leaves.
            session.AddSubmission("let width = \"\";;", Unchecked.defaultof<_>, Unchecked.defaultof<_>)
            do! waitForErrors rpc uri [||]

            session.Start(directory, [||])
            do! waitForErrors rpc uri [| "FS0039" |]
        })
