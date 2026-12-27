module LanguageServer.IntelliSenseProtocolTests

open System
open Xunit

open FSharp.Compiler.CodeAnalysis.Workspace
open LanguageServer.ProtocolHelpers
open Microsoft.VisualStudio.LanguageServer.Protocol

#nowarn "57"

/// The text without its `$$` marker, and the position the marker had.
let private atMarker (text: string) =
    let offset = text.IndexOf("$$", StringComparison.Ordinal)
    let before = text.Substring(0, offset).Split '\n'
    text.Remove(offset, 2), Position(before.Length - 1, before[before.Length - 1].Length)

/// Opens the text in a project of its own.
let private openAtMarkerIn client text =
    task {
        let content, position = atMarker text
        let uri = setupSingleFileProject client content
        do! openDocument client uri content 1
        return uri, position
    }

let private openAtMarker text =
    task {
        let! client = initializeLanguageServer None
        let! uri, position = openAtMarkerIn client text
        return client, uri, position
    }

let private request<'Result> (client: TestRpcClient) (rpcMethod: string) (uri: Uri) position =
    client.JsonRpc.InvokeWithParameterObjectAsync<'Result>(
        rpcMethod,
        TextDocumentPositionParams(TextDocument = TextDocumentIdentifier(Uri = uri), Position = position))

let private complete client uri position =
    task {
        let! list = request<CompletionList> client Methods.TextDocumentCompletionName uri position
        return list.Items
    }

let private markup (documentation: Nullable<SumType<string, MarkupContent>>) = documentation.Value.Second.Value

let private describe (client: TestRpcClient) (name: string) (items: CompletionItem[]) =
    task {
        let item = items |> Array.find (fun item -> item.Label = name)
        let! item = client.JsonRpc.InvokeWithParameterObjectAsync<CompletionItem>(Methods.TextDocumentCompletionResolveName, item)
        return markup item.Documentation
    }

let private labels (items: CompletionItem[]) = items |> Array.map _.Label

let private hoverText (hover: Hover) = hover.Contents.Value.Fourth.Value

[<Fact>]
let ``Completion lists the members after a dot and describes one on request`` () =
    task {
        let! client, uri, position = openAtMarker "module M\nlet text = \"\"\nlet r = text.$$"
        let! items = complete client uri position
        Assert.Contains("Substring", labels items)
        Assert.DoesNotContain("let", labels items)
        Assert.Equal("System.String.Substring", (items |> Array.find (fun item -> item.Label = "Substring")).Detail)

        let! description = describe client "Substring" items
        Assert.StartsWith("```fsharp\nSystem.String.Substring", description, StringComparison.Ordinal)
    }

[<Fact>]
let ``Completion of a new word offers names in scope and keywords`` () =
    task {
        let! client, uri, position =
            openAtMarker "module M\n/// <summary>Says <c>hello</c> to <paramref name=\"name\" />.</summary>\nlet ``say hello`` name = \"hello \" + name\nlet r = s$$"

        let! items = complete client uri position
        let own = items |> Array.find (fun item -> item.Label = "say hello")
        Assert.Equal("``say hello``", own.InsertText)
        Assert.Contains(items, (fun item -> item.Label = "match" && item.Kind = CompletionItemKind.Keyword))

        let! description = describe client "say hello" items
        Assert.EndsWith("Says `hello` to `name`.", description, StringComparison.Ordinal)
    }

[<Theory>]
[<InlineData(true, CompletionItemKind.Namespace, CompletionItemKind.Delegate, CompletionItemKind.ExtensionMethod)>]
[<InlineData(false, CompletionItemKind.Module, CompletionItemKind.Function, CompletionItemKind.Method)>]
let ``Completion uses the kinds of Visual Studio only for a client that names them`` namesThem ``namespace`` ``delegate`` extension =
    task {
        let capabilities = ClientCapabilities()

        if namesThem then
            capabilities.TextDocument <-
                TextDocumentClientCapabilities(
                    Completion =
                        CompletionSetting(CompletionItemKind = CompletionItemKindSetting(ValueSet = Enum.GetValues<CompletionItemKind>())))

        let kindIn text name =
            task {
                let! client = createLanguageServerWithCapabilities capabilities (FSharpWorkspace()) None ignore ignore
                let! uri, position = openAtMarkerIn client text
                let! items = complete client uri position
                return (items |> Array.find (fun item -> item.Label = name)).Kind
            }

        let! kind = kindIn "module M\nlet r = System.$$" "IO"
        Assert.Equal(``namespace``, kind)

        let! kind = kindIn "module M\nlet r = System.$$" "Action"
        Assert.Equal(``delegate``, kind)

        let! kind = kindIn "module M\nopen System.Linq\nlet r = [ 1 ].$$" "Select"
        Assert.Equal(extension, kind)
    }

[<Theory>]
[<InlineData("// some$$")>]
[<InlineData("(* some$$ *)")>]
[<InlineData("let s = \"some$$\"")>]
[<InlineData("let s = 12$$")>]
[<InlineData("#if NOT_DEFINED\nsome$$\n#endif")>]
let ``Completion stays closed where there is no code`` text =
    task {
        let! client, uri, position = openAtMarker $"module M\n{text}\nlet last = 1"
        let! items = complete client uri position
        Assert.Empty items
    }

[<Fact>]
let ``Hover shows the signature and the summary`` () =
    task {
        let! client, uri, position =
            openAtMarker "module M\n/// Doubles a number.\nlet twice x = x * 2\nlet r = twi$$ce 1"

        let! hover = request<Hover> client Methods.TextDocumentHoverName uri position
        let text = hoverText hover
        Assert.Contains("val twice: x: int -> int", text, StringComparison.Ordinal)
        Assert.EndsWith("Doubles a number.", text, StringComparison.Ordinal)
    }

[<Theory>]
[<InlineData("let r = 1 $$ + 2")>]
[<InlineData("// tw$$ice")>]
let ``Hover is empty where there is no name`` text =
    task {
        let! client, uri, position = openAtMarker $"module M\nlet twice x = x * 2\n{text}"
        let! hover = request<Hover> client Methods.TextDocumentHoverName uri position
        Assert.Null hover
    }

[<Theory>]
[<InlineData("System.Math.Max($$)", 0)>]
[<InlineData("System.Math.Max(1, $$)", 1)>]
[<InlineData("System.Math.Max(\n    1,\n    $$2)", 1)>]
[<InlineData("System.Math.Max(\"1$$\", 2)", 0)>]
let ``Signature help follows the argument at the caret`` call activeParameter =
    task {
        let! client, uri, position = openAtMarker $"module M\nlet r = {call}"
        let! help = request<SignatureHelp> client Methods.TextDocumentSignatureHelpName uri position
        Assert.Equal(Nullable activeParameter, help.ActiveParameter)
        Assert.True(help.Signatures.Length > 5)
        let signature = help.Signatures |> Array.find _.Label.Contains("int64")
        Assert.StartsWith("Max(val1: int64, val2: int64)", signature.Label, StringComparison.Ordinal)
        Assert.Equal<string[]>([| "val1: int64"; "val2: int64" |], signature.Parameters |> Array.map _.Label.First)
    }

[<Theory>]
[<InlineData("System.IO.Path.Combine(\"a\", $$)", "path2:")>]
[<InlineData("System.String.Format(\"\", 1, 2, 3, 4, 5, $$)", "args:")>]
let ``The active signature takes the argument at the caret`` call (parameter: string) =
    task {
        let! client, uri, position = openAtMarker $"module M\nlet r = {call}"
        let! help = request<SignatureHelp> client Methods.TextDocumentSignatureHelpName uri position
        let signature = help.Signatures[help.ActiveSignature.Value]
        Assert.Contains(parameter, signature.Parameters[help.ActiveParameter.Value].Label.First, StringComparison.Ordinal)
    }

[<Theory>]
[<InlineData("System.IO.Path.Combine(\"$$", true)>]
[<InlineData("System.IO.Path.Combine(\"a, b$$", true)>]
[<InlineData("System.IO.Path.Combine(\"a\")$$", false)>]
let ``Open signature help stays while a string argument is not finished`` call stays =
    task {
        let! client, uri, position = openAtMarker "module M\nlet r = System.IO.Path.Combine($$"
        let! shown = request<SignatureHelp> client Methods.TextDocumentSignatureHelpName uri position
        Assert.NotEmpty shown.Signatures

        let content, position = atMarker $"module M\nlet r = {call}"
        do! changeDocument client uri content 2

        let! help =
            client.JsonRpc.InvokeWithParameterObjectAsync<SignatureHelp>(
                Methods.TextDocumentSignatureHelpName,
                SignatureHelpParams(
                    TextDocument = TextDocumentIdentifier(Uri = uri),
                    Position = position,
                    Context =
                        SignatureHelpContext(
                            TriggerKind = SignatureHelpTriggerKind.ContentChange,
                            IsRetrigger = true,
                            ActiveSignatureHelp = shown
                        )
                )
            )

        if stays then
            Assert.Equal<string[]>(shown.Signatures |> Array.map _.Label, help.Signatures |> Array.map _.Label)
        else
            Assert.Null help
    }

[<Fact>]
let ``The input of an F# Interactive session gets all of them`` () =
    task {
        let! client, uri =
            InteractiveSessionProtocolTests.sessionWith
                [ "open System.IO"; "/// Doubles a number.\nlet twice x = x * 2"; "\"text\"" ]

        let ask (version: int) text =
            task {
                let content, position = atMarker text

                if version = 1 then
                    do! openDocument client uri content version
                    do! waitUntil (fun () -> client.Workspace.Query.GetProjectSnapshotsForFile(uri).Length = 1)
                else
                    do! changeDocument client uri content version

                return position
            }

        let! position = ask 1 "let a = 1\nlet b = it.$$"
        let! items = complete client uri position
        Assert.Contains("Substring", labels items)

        let! position = ask 2 "tw$$"
        let! items = complete client uri position
        Assert.Equal("twice", (items |> Array.find (fun item -> item.Label = "twice")).Detail)
        Assert.DoesNotContain(items, (fun item -> item.Label.StartsWith("FSI_", StringComparison.Ordinal)))

        let! description = describe client "twice" items
        Assert.EndsWith("Doubles a number.", description, StringComparison.Ordinal)

        let! position = ask 3 "\n\ntwi$$ce 1"
        let! hover = request<Hover> client Methods.TextDocumentHoverName uri position
        Assert.Contains("val twice: x: int -> int", hoverText hover, StringComparison.Ordinal)

        let! position = ask 4 "let p =\n    Path.Combine(\"a\", $$)"
        let! help = request<SignatureHelp> client Methods.TextDocumentSignatureHelpName uri position
        Assert.Equal(Nullable 1, help.ActiveParameter)
    }
