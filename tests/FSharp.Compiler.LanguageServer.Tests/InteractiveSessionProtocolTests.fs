module LanguageServer.InteractiveSessionProtocolTests

open System
open System.Collections.Immutable
open System.IO
open System.Text.Json
open Xunit

open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.LanguageServer.Handlers
open LanguageServer.ProtocolHelpers
open LanguageServer.SemanticTokensHelpers
open Microsoft.VisualStudio.LanguageServer.Protocol

#nowarn "57"

[<Literal>]
let private session = "session"

let private directory = lazy (TestFramework.createTemporaryDirectory().FullName)

/// The path of an input, where no file exists.
let private inputUri () =
    Uri(Path.Combine(directory.Value, $"Submission{Guid.NewGuid():N}.fsx"))

let private notify (client: TestRpcClient) (rpcMethod: string) (parameters: obj) =
    client.JsonRpc.NotifyWithParameterObjectAsync(rpcMethod, parameters)

/// The array of a message.
let private items (values: string[]) = ValueSome(ImmutableArray.Create<string> values)

let private start client options =
    notify client InteractiveMethods.StartSession { sessionId = session; workingDirectory = directory.Value; options = options }

let private addInput client uri =
    notify client InteractiveMethods.AddInput ({ sessionId = session; uri = uri }: AddInteractiveInputParams)

let private submit client code references sourceFiles =
    notify
        client
        InteractiveMethods.AddSubmission
        { sessionId = session
          code = code
          references = references
          sourceFiles = sourceFiles }

/// The errors of the input, as "code (line,column)", once its project exists.
let private errors (client: TestRpcClient) uri =
    task {
        do! waitUntil (fun () -> client.Workspace.Query.GetProjectSnapshotsForFile(uri).Length = 1)
        let! report = pullDiagnostics client uri

        return
            [| for item in report.Items do
                  if item.Severity = Nullable DiagnosticSeverity.Error then
                      $"{item.Code.Value.Second} ({item.Range.Start.Line},{item.Range.Start.Character})" |]
    }

/// A session that ran the submissions, and the uri of its next input.
let sessionWith submissions =
    task {
        let! client = initializeLanguageServer None
        do! start client ValueNone

        for submission in submissions do
            do! submit client submission ValueNone ValueNone

        let uri = inputUri ()
        do! addInput client uri
        return client, uri
    }

/// The input is checked against what the earlier ones left in the session.
[<Theory>]
[<InlineData("let x = 41", "let x = string x", "let r: string = x")>]
[<InlineData("open System.IO", "let a = 1", "let r = Path.Combine(\"a\", string a)")>]
[<InlineData("module M =\n    let inM = 1", "open M", "let r: int = inM")>]
[<InlineData("module M =\n    let v = 1\nopen M", "let v = \"s\"", "let r: string = v")>]
[<InlineData("let v = \"s\"\nmodule M =\n    let v = 1", "open M", "let r: int = v")>]
[<InlineData("type R = { Side: int }", "type R = { Name: string }", "let r: string = { Name = \"\" }.Name")>]
[<InlineData("1 + 1", "[ 1\n  2 ]\n|> List.map string", "let r: string list = it")>]
[<InlineData("let y = 1;; let y =\n                [ 1 ];;", "y", "let r: int list = it")>]
[<InlineData("let mutable m = 1", "let e = []", "m <- 2\nlet r: int list = e")>]
[<InlineData("open type System.Math", "type System.String with\n    member s.Twice = s + s", "let r = \"a\".Twice.Length + Max(1, 2)")>]
[<InlineData("#nowarn \"40\"", "#time \"on\"\nlet timed = 1", "let r: int = timed")>]
[<InlineData("let it = \"\"", "(* c *) 1 + 1", "let r: int = it")>]
[<InlineData("let it = \"\"", "(* a\nb *) [ 1\n       2 ] // c", "let r: int list = it")>]
[<InlineData("let it = \"\"", "let a = 1;; let b = a\n            (* c *)\n            b + 1", "let r: int = it")>]
[<InlineData("let it = \"\"", "\"\"; 2", "let r: int = it")>]
[<InlineData("let it = \"\"", "1 + 1\n#time \"on\"", "let r: int = it")>]
[<InlineData("let it = \"\"", "let a = 1\na + 1\n#time \"on\"", "let r: string = it")>]
[<InlineData("let it = \"\"", "[ 1\n  2 ]\n#time \"on\"\nlet a = it", "let r: int list = a")>]
let ``An input sees the earlier interactions`` (first: string) (second: string) (input: string) =
    task {
        let! client, uri = sessionWith [ first; second ]
        do! openDocument client uri input 1
        let! errors = errors client uri
        Assert.Empty errors
    }

[<Fact>]
let ``Positions are those of the client's text`` () =
    task {
        let! client, uri = sessionWith [ "open System"; "let width = \"s\"" ]
        do! openDocument client uri "let a = 1\nlet b: int = width" 1
        let! afterOpen = errors client uri
        Assert.Equal<string>([| "FS0001 (1,13)" |], afterOpen)

        let! tokens = pullSemanticTokensFull client uri
        let tokens = decodeSemanticTokens (getSemanticTokensLegend client) tokens.Data
        Assert.All(tokens, (fun token -> Assert.InRange(token.Line, 0, 1)))
        Assert.Equal(Some "keyword", tokens |> findTokenAtPosition 0 0 |> Option.map _.TokenType)

        do! changeDocument client uri "let b: string = width\nnothing" 2
        let! afterChange = errors client uri
        Assert.Equal<string>([| "FS0039 (1,0)" |], afterChange)
    }

[<Fact>]
let ``The messages about an input have no prefix`` () =
    task {
        let! client, uri = sessionWith []
        do! openDocument client uri "missing" 1
        let! _ = errors client uri
        let! report = pullDiagnostics client uri
        let message = (Assert.Single report.Items).Message
        Assert.StartsWith("The value or constructor 'missing'", message)
    }

[<Fact>]
let ``Names of earlier interactions are coloured semantically`` () =
    task {
        let! client, uri = sessionWith [ "let twice x = x + x" ]
        do! openDocument client uri "\nlet r = twice 1" 1
        let! _ = errors client uri
        let! tokens = pullSemanticTokensFull client uri

        let tokenType =
            decodeSemanticTokens (getSemanticTokensLegend client) tokens.Data
            |> findTokenAtPosition 1 8
            |> Option.map _.TokenType

        Assert.Equal(Some "FSharp.Function", tokenType)
    }

[<Fact>]
let ``An open input is checked again after an interaction, and after a reset`` () =
    task {
        let! client, uri = sessionWith []
        do! openDocument client uri "let r = width" 1
        let! before = errors client uri
        Assert.Equal<string>([| "FS0039 (0,8)" |], before)

        do! submit client "let width = 1" ValueNone ValueNone
        let! after = errors client uri
        Assert.Empty after

        do! start client ValueNone
        let next = inputUri ()
        do! addInput client next
        do! openDocument client next "let r = width" 1
        let! afterReset = errors client next
        Assert.Equal<string>([| "FS0039 (0,8)" |], afterReset)
    }

[<Fact>]
let ``An input that stays open over a reset is checked against the new session`` () =
    task {
        let! client, uri = sessionWith [ "let width = 1"; "open System" ]
        do! openDocument client uri "let r: string = width" 1
        let! before = errors client uri
        Assert.Equal<string>([| "FS0001 (0,16)" |], before)

        do! start client ValueNone
        // The project of the earlier session, which `errors` must not take for the new one.
        do! waitUntil (fun () -> client.Workspace.Query.GetProjectSnapshotsForFile(uri).Length = 0)
        do! addInput client uri
        let! afterReset = errors client uri
        Assert.Equal<string>([| "FS0039 (0,16)" |], afterReset)
    }

[<Fact>]
let ``A document opened before it is made an input is checked against the session`` () =
    task {
        let! client = initializeLanguageServer None
        do! start client (items [| "--define:FROM_SESSION" |])
        do! submit client "#if FROM_SESSION\nlet width = 1\n#else\nlet width = \"\";;\n#endif" ValueNone ValueNone
        let uri = inputUri ()
        do! openDocument client uri "let r: string = width" 1
        do! addInput client uri
        let! errors = errors client uri
        Assert.Equal<string>([| "FS0001 (0,16)" |], errors)
    }

[<Fact>]
let ``Options that only F# Interactive knows do not get in the way`` () =
    task {
        let! client = initializeLanguageServer None

        do! start client (items [| "--nologo"; "--quiet"; "--readline-"; "--gui-"; "--optimize"; "--debug+"; "--define:LAST" |])
        do! submit client "#if LAST\nlet width = 1\n#endif" ValueNone ValueNone
        let uri = inputUri ()
        do! addInput client uri
        do! openDocument client uri "let r: string = width" 1
        let! errors = errors client uri
        Assert.Equal<string>([| "FS0001 (0,16)" |], errors)
    }

[<Fact>]
let ``Directives take effect through what they resolved to`` () =
    task {
        let! client = initializeLanguageServer None
        do! start client ValueNone
        let library = Path.Combine(directory.Value, "Lib.fsx")
        File.WriteAllText(library, "let helper x = x + 1")
        let assembly = typeof<FactAttribute>.Assembly.Location
        do! submit client $"#load \"Lib.fsx\"\n#r \"nuget: Unknown.Package\"\nopen Xunit" (items [| assembly |]) (items [| library |])
        let uri = inputUri ()
        do! addInput client uri
        do! openDocument client uri "let r = Lib.helper 1\nlet f = FactAttribute()\nfsi.PrintWidth <- r" 1
        let! errors = errors client uri
        Assert.Empty errors
    }

[<Fact>]
let ``Closing an input and ending a session drop their projects`` () =
    task {
        let! client, first = sessionWith [ "let x = 1" ]
        let second = inputUri ()
        do! addInput client second
        do! openDocument client first "x" 1
        do! openDocument client second "x" 1
        let! _ = errors client first
        let! _ = errors client second

        do! closeDocument client first
        do! waitUntil (fun () -> client.Workspace.Query.GetProjectSnapshotsForFile(first).Length = 0)
        Assert.Single(client.Workspace.Query.GetProjectSnapshotsForFile second) |> ignore

        do! notify client InteractiveMethods.EndSession ({ sessionId = session }: EndInteractiveSessionParams)
        do! waitUntil (fun () -> client.Workspace.Query.GetProjectSnapshotsForFile(second).Length = 0)
    }

/// The errors of the input once they are the expected ones: the directives are resolved in the background.
let private waitForErrors client uri (expected: string[]) =
    task {
        let latest = ref [||]

        try
            do!
                waitUntilAsync (fun () ->
                    task {
                        let! errors = errors client uri
                        latest.Value <- errors
                        return errors = expected
                    })
        with _ ->
            Assert.Equal<string>(expected, latest.Value)
    }

[<Fact>]
let ``The directives of an input take effect before it runs`` () =
    task {
        let! client, uri = sessionWith [ "let one = 1" ]
        File.WriteAllText(Path.Combine(directory.Value, "Inner.fsx"), "let inner x = x + 1")
        File.WriteAllText(Path.Combine(directory.Value, "ProbeLib.fsx"), "#load \"Inner.fsx\"\nlet helper x = Inner.inner x")
        let assembly = typeof<FactAttribute>.Assembly.Location
        let code = "let r = ProbeLib.helper one\nlet f = Xunit.FactAttribute()"

        do! openDocument client uri $"#load \"ProbeLib.fsx\"\n#r @\"{assembly}\"\n{code}" 1
        do! waitForErrors client uri [||]

        do! changeDocument client uri $"#load \"ProbeLib.fsx\"\n\n{code}" 2
        do! waitForErrors client uri [| "FS0039 (3,8)" |]

        do! changeDocument client uri code 3
        do! waitForErrors client uri [| "FS0039 (0,8)"; "FS0039 (1,8)" |]
    }

[<Fact>]
let ``The directives of an input search where an earlier interaction said`` () =
    task {
        let! client, uri = sessionWith []
        let folder = Directory.CreateDirectory(Path.Combine(directory.Value, "searched"))
        File.WriteAllText(Path.Combine(folder.FullName, "Found.fsx"), "let found = 1")

        do! openDocument client uri "#load \"Found.fsx\"\nlet r: int = Found.found" 1
        do! waitForErrors client uri [| "FS0079 (0,0)"; "FS0039 (1,13)" |]

        do! submit client "#I \"searched\"" ValueNone ValueNone
        do! waitForErrors client uri [||]
    }

[<Theory>]
[<InlineData("#I \"libs\"", "libs")>]
[<InlineData("#cd \"sub\"", "sub")>]
[<InlineData("#cd \"sub\"\n#I \"libs\"", "sub/libs")>]
[<InlineData("#silentCd \"sub\";;\n#cd \"libs\"", "sub/libs")>]
let ``The directives of an input search in the directory of the session`` (executed: string) (folder: string) =
    task {
        let! client = initializeLanguageServer None
        let workingDirectory = Path.Combine(directory.Value, $"the session's {Guid.NewGuid():N}")
        let folder = Directory.CreateDirectory(Path.Combine(workingDirectory, folder))
        File.WriteAllText(Path.Combine(folder.FullName, "InSession.fsx"), "let found = 1")

        do! notify client InteractiveMethods.StartSession { sessionId = session; workingDirectory = workingDirectory; options = ValueNone }
        do! submit client executed ValueNone ValueNone
        let uri = inputUri ()
        do! addInput client uri
        do! openDocument client uri "#load \"InSession.fsx\"\nlet r: string = InSession.found" 1
        do! waitForErrors client uri [| "FS0001 (1,16)" |]
    }

[<Fact>]
let ``A script stays a script when the session it is added to is unknown`` () =
    task {
        let! client = initializeLanguageServer None
        let uri = inputUri ()
        do! openDocument client uri "let r: string = 1" 1
        do! waitForErrors client uri [| "FS0001 (0,16)" |]
        do! addInput client uri
        // An answer to a later request: the notification has been handled.
        let! errors = errors client uri
        Assert.Equal<string>([| "FS0001 (0,16)" |], errors)
    }

[<Fact>]
let ``An input can be added again after its document was closed`` () =
    task {
        let! client, uri = sessionWith [ "let x = 1" ]
        do! openDocument client uri "x" 1
        do! closeDocument client uri
        do! addInput client uri
        do! openDocument client uri "let r: string = x" 1
        let! errors = errors client uri
        Assert.Equal<string>([| "FS0001 (0,16)" |], errors)
    }

[<Fact>]
let ``Adding an open input again keeps its text`` () =
    task {
        let! client, uri = sessionWith [ "let x = 1" ]
        do! openDocument client uri "let r: string = x" 1
        do! addInput client uri
        let! again = errors client uri
        Assert.Equal<string>([| "FS0001 (0,16)" |], again)

        // The second session has no x.
        let second = "second"
        do! notify client InteractiveMethods.StartSession { sessionId = second; workingDirectory = directory.Value; options = ValueNone }
        do! notify client InteractiveMethods.AddInput ({ sessionId = second; uri = uri }: AddInteractiveInputParams)
        do! waitForErrors client uri [| "FS0039 (0,16)" |]
    }

[<Theory>]
[<InlineData(InteractiveMethods.StartSession, "{}")>]
[<InlineData(InteractiveMethods.StartSession, """{ "sessionId": "other" }""")>]
[<InlineData(InteractiveMethods.StartSession, """{ "sessionId": "session" }""")>]
[<InlineData(InteractiveMethods.EndSession, "{}")>]
[<InlineData(InteractiveMethods.AddInput, "{}")>]
[<InlineData(InteractiveMethods.AddInput, """{ "sessionId": "session" }""")>]
[<InlineData(InteractiveMethods.AddSubmission, "{}")>]
[<InlineData(InteractiveMethods.AddSubmission, """{ "sessionId": "session" }""")>]
[<InlineData(InteractiveMethods.StartSession, """{ "sessionId": "session", "workingDirectory": ".", "options": [null] }""")>]
[<InlineData(InteractiveMethods.AddSubmission, """{ "sessionId": "session", "code": "let x = \"\"", "references": [null] }""")>]
[<InlineData(InteractiveMethods.AddSubmission, """{ "sessionId": "session", "code": "let x = \"\"", "references": [""] }""")>]
[<InlineData(InteractiveMethods.AddSubmission, """{ "sessionId": "session", "code": "let x = \"\"", "sourceFiles": [null] }""")>]
[<InlineData(InteractiveMethods.AddSubmission, """{ "sessionId": "session", "code": "let x = \"\"", "sourceFiles": [""] }""")>]
let ``A notification that is not valid is ignored`` (rpcMethod: string) (parameters: string) =
    task {
        let! client, uri = sessionWith [ "let x = 1" ]
        do! notify client rpcMethod (JsonDocument.Parse(parameters).RootElement)
        do! openDocument client uri "let r: string = x" 1
        let! errors = errors client uri
        Assert.Equal<string>([| "FS0001 (0,16)" |], errors)
    }

[<Theory>]
[<InlineData("""{ "sessionId": "session", "code": "let x = \"\"" }""")>]
[<InlineData("""{ "sessionId": "session", "code": "let x = \"\"", "references": null, "sourceFiles": null }""")>]
let ``A host can leave out the references and files of a submission`` (parameters: string) =
    task {
        let! client, uri = sessionWith [ "let x = 1" ]
        do! notify client InteractiveMethods.AddSubmission (JsonDocument.Parse(parameters).RootElement)
        do! openDocument client uri "let r: int = x" 1
        let! errors = errors client uri
        Assert.Equal<string>([| "FS0001 (0,13)" |], errors)
    }

/// Visual Studio pulls diagnostics after an edit and when the server asks for it. An input can be typed before the
/// session is ready, or while an earlier one still runs.
[<Fact>]
let ``The client is asked to pull the errors again when the session changes`` () =
    task {
        let refreshes = ref 0

        let! client =
            createLanguageServerWithClient (FSharpWorkspace()) None (fun rpc ->
                rpc.AddLocalRpcMethod(
                    Methods.WorkspaceDiagnosticRefreshName,
                    Action(fun () -> Threading.Interlocked.Increment refreshes |> ignore)))

        let uri = inputUri ()
        let seen = ref 0

        let pull () =
            task {
                let! report = pullDiagnostics client uri
                return [| for item in report.Items -> item.Code.Value.Second |]
            }

        let pullOnRefreshUntil expected =
            task {
                let! first = pull ()
                let mutable actual = first

                while actual <> expected do
                    do! waitUntil (fun () -> refreshes.Value > seen.Value)
                    seen.Value <- refreshes.Value
                    let! next = pull ()
                    actual <- next
            }

        do! start client ValueNone
        do! addInput client uri
        do! openDocument client uri "let r: string = known" 1
        do! pullOnRefreshUntil [| "FS0039" |]

        do! submit client "let known = 1" ValueNone ValueNone
        do! pullOnRefreshUntil [| "FS0001" |]
    }
