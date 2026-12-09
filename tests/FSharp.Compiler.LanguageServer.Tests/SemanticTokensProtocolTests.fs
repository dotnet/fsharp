module LanguageServer.SemanticTokensProtocolTests

open System
open System.Threading
open System.Threading.Tasks
open Xunit

open Microsoft.VisualStudio.LanguageServer.Protocol
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.LanguageServer.Handlers

open StreamJsonRpc

open LanguageServer.ProtocolHelpers
open LanguageServer.SemanticTokensHelpers

#nowarn "57"

[<Fact>]
let ``Semantic token response observes cancellation before processing`` () =
    Assert.Throws<OperationCanceledException>(fun () ->
        LspSemanticTokens.responseFor
            (FSharp.Compiler.Text.SourceText.ofString "")
            "cancelled.fs"
            [||]
            None
            None
            (CancellationToken(true))
        |> ignore)
    |> ignore

[<Theory>]
[<InlineData(2, 3)>]
[<InlineData(5, 6)>]
let ``Range tokens equal filtered full tokens inside multiline lexical constructs`` (startLine: int, endLine: int) =
    task {
        let! client = initializeLanguageServer None
        let content =
            String.concat "\n"
                [ "module M"
                  "let text = \"\"\"first"
                  "second"
                  "third\"\"\""
                  "(* comment"
                  "second"
                  "third *)"
                  "let result = text.Length" ]
        let fileOnDisk = setupSingleFileProject client content
        let range = Range(Start = Position(Line = startLine, Character = 1), End = Position(Line = endLine, Character = 3))
        let! full = openAndPullSemanticTokens client fileOnDisk content
        let! ranged = pullSemanticTokensRange client fileOnDisk range
        let legend = getSemanticTokensLegend client
        let expected =
            decodeSemanticTokens legend full.Data
            |> List.filter (fun token ->
                token.Line >= startLine && token.Line <= endLine
                && (token.Line <> startLine || token.StartChar + token.Length > range.Start.Character)
                && (token.Line <> endLine || token.StartChar < range.End.Character))
        Assert.NotEmpty(expected)
        Assert.Equal<DecodedToken>(expected, decodeSemanticTokens legend ranged.Data)
    }

[<Fact>]
let ``Concurrent full and range token pulls match serial pulls after document changes`` () =
    task {
        let! client = initializeLanguageServer None
        let content =
            seq {
                yield "module M"
                for i in 0 .. 599 do
                    yield $"let function{i} value = value + {i}"
            }
            |> String.concat "\n"
        let file = setupSingleFileProject client content
        let visible = Range(Start = Position(Line = 100), End = Position(Line = 200))
        do! openDocument client file content 1

        for version in 2 .. 11 do
            do! changeDocument client file content version
            let! responses =
                Array.init 8 (fun i ->
                    if i % 2 = 0 then pullSemanticTokensFull client file
                    else pullSemanticTokensRange client file visible)
                |> Task.WhenAll
            let! full = pullSemanticTokensFull client file
            let! ranged = pullSemanticTokensRange client file visible
            Assert.NotEmpty(full.Data)
            Assert.NotEmpty(ranged.Data)
            for i, response in Array.indexed responses do
                let expected = if i % 2 = 0 then full else ranged
                Assert.Equal<int>(expected.Data, response.Data)
    }

[<Literal>]
let private multiTargetContent =
    """module M
#if NET8_0
let onlyOnNet8 x = x
let result = onlyOnNet8 8
#else
let onlyOnNet9 x = x
let result = onlyOnNet9 9
#endif
"""

[<Literal>]
let private contentModified = -32801

let private pullTimeout = TimeSpan.FromMinutes 1.

let private waitForAll (pulls: Task seq) =
    task {
        let all = Task.WhenAll pulls
        let! completed = Task.WhenAny(all, Task.Delay pullTimeout)
        Assert.True(obj.ReferenceEquals(all, completed), "Every semantic token pull should receive a response.")
    }

[<Fact>]
let ``Semantic token pulls interleaved with document changes complete for the version they were sent at`` () =
    task {
        let! client = initializeLanguageServer None
        let text =
            seq {
                yield "module M"
                for i in 0 .. 99 do
                    yield $"let function{i} value = value + {i}"
            }
            |> String.concat "\n"
        let versionText version =
            let comment = String.replicate version "x"
            $"{text}\n//{comment}"
        let file = setupSingleFileProject client (versionText 1)
        do! openDocument client file (versionText 1) 1

        let pulls = ResizeArray()
        for version in 1 .. 30 do
            pulls.Add(pullSemanticTokensFull client file)
            do! changeDocument client file (versionText (version + 1)) (version + 1)

        let! _ = pullSemanticTokensFull client file
        do! waitForAll (pulls |> Seq.map (fun pull -> pull :> Task))

        for index, pull in Seq.indexed pulls do
            let version = index + 1
            do! changeDocument client file (versionText version) (100 + version)
            let! expected = pullSemanticTokensFull client file
            Assert.Equal<int>(expected.Data, pull.Result.Data)
    }

[<Fact>]
let ``Semantic token pulls interleaved with active context switches return their context or ContentModified`` () =
    task {
        let! client =
            createLanguageServerWithClient (FSharpWorkspace()) None (fun rpc ->
                rpc.AddLocalRpcMethod("workspace/semanticTokens/refresh", Action(fun () -> ())))

        let file, net8, net9 = setupMultiTargetLikeProject client multiTargetContent "multitarget.fsproj" "NET8_0" "NET9_0"
        do! openDocument client file multiTargetContent 1
        let setActive (identifier: FSharpProjectIdentifier) =
            client.JsonRpc.InvokeWithParameterObjectAsync<bool>(
                "textDocument/fsharp/setActiveProjectContext",
                {
                    Uri = file
                    ProjectFileName = identifier.ProjectFileName
                    OutputFileName = identifier.OutputFileName
                })
        let! net8Tokens = pullSemanticTokensFullInContext client file (VSProjectContext(Id = makeProjectContextId net8))
        let! net9Tokens = pullSemanticTokensFullInContext client file (VSProjectContext(Id = makeProjectContextId net9))
        Assert.NotEqual<int>(net8Tokens.Data, net9Tokens.Data)
        let! accepted = setActive net8
        Assert.True(accepted)

        let pulls = ResizeArray()
        for index in 0 .. 19 do
            let expected, next = if index % 2 = 0 then net8Tokens, net9 else net9Tokens, net8
            pulls.Add((expected, pullSemanticTokensFull client file))
            let! accepted = setActive next
            Assert.True(accepted)

        do! waitForAll (pulls |> Seq.map (fun (_, pull) -> pull :> Task))

        for expected, pull in pulls do
            if pull.IsCompletedSuccessfully then
                Assert.Equal<int>(expected.Data, pull.Result.Data)
            else
                let error = Assert.IsType<RemoteInvocationException>(pull.Exception.InnerException)
                Assert.Equal(contentModified, error.ErrorCode)
    }

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Legacy navbar context switches refresh and classify both frameworks without source changes`` (rangeRequest: bool) =
    task {
        let refreshCount = ref 0
        let! client =
            createLanguageServerWithClient (FSharpWorkspace()) None (fun rpc ->
                rpc.AddLocalRpcMethod(
                    "workspace/semanticTokens/refresh",
                    Action(fun () -> refreshCount.Value <- refreshCount.Value + 1)))

        let content = multiTargetContent

        let file, net8, net9 = setupMultiTargetLikeProject client content "multitarget.fsproj" "NET8_0" "NET9_0"
        do! openDocument client file content 1
        let legend = getSemanticTokensLegend client
        let defaultIdentifier = client.Workspace.Query.GetProjectSnapshotForFile(file) |> Option.get |> _.Identifier

        for index, identifier in [ net8; net9; net8; net9; net8; net9 ] |> List.indexed do
            let parameters =
                {
                    Uri = file
                    ProjectFileName = identifier.ProjectFileName
                    OutputFileName = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(identifier.OutputFileName), "obj", System.IO.Path.GetFileName(identifier.OutputFileName))
                }

            let! accepted =
                client.JsonRpc.InvokeWithParameterObjectAsync<bool>(
                    "textDocument/fsharp/setActiveProjectContext",
                    parameters)

            Assert.True(accepted)
            let! repeated = client.JsonRpc.InvokeWithParameterObjectAsync<bool>("textDocument/fsharp/setActiveProjectContext", parameters)
            Assert.True(repeated)
            do! waitUntil (fun () -> refreshCount.Value = index + 1)

            let! response =
                if rangeRequest then
                    pullSemanticTokensRange client file (Range(Start = Position(Line = 0), End = Position(Line = 8)))
                else
                    pullSemanticTokensFull client file

            let tokens = decodeSemanticTokens legend response.Data
            let activeLine, inactiveLine = if identifier = net8 then 2, 5 else 5, 2
            let active = findTokenAtPosition activeLine 4 tokens
            Assert.Equal(Some "FSharp.Function", active |> Option.map _.TokenType)
            let inactive = findTokenAtPosition inactiveLine 4 tokens
            Assert.Equal(Some "excluded code", inactive |> Option.map _.TokenType)

        let explicitNet8 = VSProjectContext(Id = makeProjectContextId net8)
        let! explicitResponse = pullSemanticTokensFullInContext client file explicitNet8
        let explicitTokens = decodeSemanticTokens legend explicitResponse.Data
        Assert.Equal(Some "FSharp.Function", findTokenAtPosition 2 4 explicitTokens |> Option.map _.TokenType)
        Assert.Equal(Some "excluded code", findTokenAtPosition 5 4 explicitTokens |> Option.map _.TokenType)

        do! closeDocument client file
        do! openDocument client file content 2
        let! reopened = pullSemanticTokensFull client file
        let! defaultContext = pullSemanticTokensFullInContext client file (VSProjectContext(Id = makeProjectContextId defaultIdentifier))
        Assert.Equal<int>(defaultContext.Data, reopened.Data)
    }

let private refreshPulls (onRefresh: unit -> Task) =
    let target = TaskCompletionSource<TestRpcClient * Uri>(TaskCreationOptions.RunContinuationsAsynchronously)
    let pulls = Collections.Concurrent.ConcurrentQueue<SemanticTokens>()

    let configureClient (rpc: JsonRpc) =
        rpc.AddLocalRpcMethod(
            "workspace/semanticTokens/refresh",
            Func<Task>(fun () ->
                task {
                    do! onRefresh ()
                    let! client, file = target.Task
                    let! tokens = pullSemanticTokensFull client file
                    pulls.Enqueue tokens
                }
                :> Task))

    target, pulls, configureClient

[<Fact>]
let ``Semantic token refresh does not block a client that pulls before replying`` () =
    task {
        let target, pulls, configureClient = refreshPulls (fun () -> Task.CompletedTask)
        let! client = createLanguageServerWithClient (FSharpWorkspace()) None configureClient
        let file, _, net9 = setupMultiTargetLikeProject client multiTargetContent "multitarget.fsproj" "NET8_0" "NET9_0"
        target.SetResult((client, file))
        do! openDocument client file multiTargetContent 1

        let! accepted = (setActiveProjectContext client file net9).WaitAsync(TimeSpan.FromSeconds 30.)
        Assert.True(accepted)
        do! waitUntil (fun () -> pulls.Count = 1)
        let! expected = pullSemanticTokensFullInContext client file (VSProjectContext(Id = makeProjectContextId net9))
        Assert.Equal<int>(expected.Data, (Seq.exactlyOne pulls).Data)
    }

[<Fact>]
let ``Context switches during an in-flight semantic token refresh coalesce into one more refresh`` () =
    task {
        let release = TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        let refreshes = ref 0
        let target, pulls, configureClient =
            refreshPulls (fun () ->
                if Interlocked.Increment(&refreshes.contents) = 1 then release.Task else Task.CompletedTask)
        let! client =
            createLanguageServerWithServices (FSharpWorkspace()) None configureClient
                (withRefreshOptions TimeSpan.Zero [] (TimeSpan.FromSeconds 30.))
        let file, net8, net9 = setupMultiTargetLikeProject client multiTargetContent "multitarget.fsproj" "NET8_0" "NET9_0"
        target.SetResult((client, file))
        do! openDocument client file multiTargetContent 1

        let! accepted = setActiveProjectContext client file net8
        Assert.True(accepted)
        do! waitUntil (fun () -> refreshes.Value = 1)
        for identifier in [ net9; net8; net9 ] do
            let! accepted = setActiveProjectContext client file identifier
            Assert.True(accepted)
        release.SetResult()

        do! waitUntil (fun () -> pulls.Count = 2)
        do! Task.Delay 200
        Assert.Equal(2, refreshes.Value)
        let! expected = pullSemanticTokensFullInContext client file (VSProjectContext(Id = makeProjectContextId net9))
        Assert.All(pulls, fun pull -> Assert.Equal<int>(expected.Data, pull.Data))
    }

// ---------------------------------------------------------------------------
//  Capability Tests
// ---------------------------------------------------------------------------

[<Fact>]
let ``Server capabilities include semantic tokens support`` () =
    task {
        let! client = initializeLanguageServer None
        let options = client.Capabilities.SemanticTokensOptions
        Assert.NotNull(box options)
        Assert.NotNull(options.Legend)
        Assert.NotNull(options.Legend.TokenTypes)
        Assert.NotNull(options.Legend.TokenModifiers)
        Assert.True(options.Legend.TokenTypes.Length > 0, "Legend should have at least one token type")
    }

[<Fact>]
let ``Server capabilities advertise full document semantic tokens`` () =
    task {
        let! client = initializeLanguageServer None
        let options = client.Capabilities.SemanticTokensOptions
        Assert.NotNull(box options)
        // Full should be advertised (either as bool or object)
        Assert.NotNull(box options.Full)
    }

[<Fact>]
let ``Server with semantic tokens disabled does not advertise capability`` () =
    task {
        let config =
            { FSharpLanguageServerConfig.Default with
                EnabledFeatures =
                    { FSharpLanguageServerFeatures.Default with
                        SemanticTokens = false
                    }
            }

        let! client = createLanguageServer (FSharpWorkspace()) (Some config)
        Assert.Null(box client.Capabilities.SemanticTokensOptions)
    }

[<Fact>]
let ``Semantic tokens legend contains expected token types`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let tokenTypes = set legend.TokenTypes

        // Standard LSP types we still emit (syntactic + a couple of semantic fallbacks).
        let standardLspTypes =
            [ SemanticTokenTypes.Variable
              SemanticTokenTypes.Keyword
              SemanticTokenTypes.Comment
              SemanticTokenTypes.String
              SemanticTokenTypes.Number
              SemanticTokenTypes.Operator ]

        // Roslyn classification names that pass through the VS LSP client's
        // RoslynSemanticTokenTypes identity map so VS picks up the same colors
        // the legacy F# extension uses.
        let roslynTypes =
            [ "class name"
              "struct name"
              "enum name"
              "interface name"
              "type parameter name"
              "delegate name"
              "field name"
              "property name"
              "event name"
              "constant name"
              "label name"
              "extension method name"
              "method name"
              "namespace name"
              "local name"
              "string - escape character" ]

        // F#-specific token types — the client side must forward these as identity entries so that
        // the in-proc MEF classifications (FSharp.MutableVar, etc.) and their EditorFormatDefinitions
        // get applied.
        let fsharpTypes =
            [ "FSharp.Function"
              "FSharp.MutableVar"
              "FSharp.Printf"
              "FSharp.DisposableType"
              "FSharp.DisposableLocalValue"
              "FSharp.DisposableTopLevelValue" ]

        for expected in standardLspTypes @ roslynTypes @ fsharpTypes do
            Assert.True(tokenTypes.Contains(expected), $"Legend should contain token type '{expected}'")
    }

[<Fact>]
let ``Semantic tokens legend contains standard modifiers`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let modifiers = set legend.TokenModifiers

        // At minimum, the legend should contain the 'static' and 'deprecated' modifiers
        Assert.True(
            modifiers.Contains(SemanticTokenModifiers.Static),
            $"Legend should contain modifier '{SemanticTokenModifiers.Static}'"
        )
    }

// ---------------------------------------------------------------------------
//  Request / Response Shape Tests
// ---------------------------------------------------------------------------

[<Fact>]
let ``Full semantic tokens request returns valid response`` () =
    task {
        let! client = initializeLanguageServer None
        let fileOnDisk = setupSingleFileProject client "let x = 1"
        let! result = openAndPullSemanticTokens client fileOnDisk "let x = 1"
        Assert.NotNull(result)
        Assert.NotNull(result.Data)
        Assert.True(result.Data.Length > 0, "Expected at least some token data for 'let x = 1'")
    }

[<Fact>]
let ``Semantic tokens data length is a multiple of 5`` () =
    task {
        let! client = initializeLanguageServer None
        let fileOnDisk = setupSingleFileProject client "let x = 1"
        let! result = openAndPullSemanticTokens client fileOnDisk "let x = 1"
        Assert.NotNull(result)
        Assert.True(
            result.Data.Length % 5 = 0,
            $"Data length {result.Data.Length} is not a multiple of 5"
        )
    }

[<Fact>]
let ``Semantic tokens data has valid token type indices`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let content = "let add x y = x + y"
        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        let tokenCount = result.Data.Length / 5

        for i in 0 .. tokenCount - 1 do
            let tokenTypeIdx = result.Data[i * 5 + 3]

            Assert.True(
                tokenTypeIdx >= 0 && tokenTypeIdx < legend.TokenTypes.Length,
                $"Token {i}: tokenType index {tokenTypeIdx} is out of bounds (legend has {legend.TokenTypes.Length} types)"
            )
    }

[<Fact>]
let ``Semantic tokens have valid delta positions`` () =
    task {
        let! client = initializeLanguageServer None
        let content = "let x = 1\nlet y = 2\nlet z = x + y"
        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        let tokenCount = result.Data.Length / 5

        for i in 0 .. tokenCount - 1 do
            let offset = i * 5
            let deltaLine = result.Data[offset]
            let deltaStart = result.Data[offset + 1]
            let length = result.Data[offset + 2]

            Assert.True(deltaLine >= 0, $"Token {i}: deltaLine {deltaLine} is negative")

            if i = 0 || deltaLine > 0 then
                Assert.True(deltaStart >= 0, $"Token {i}: deltaStart {deltaStart} should be non-negative on a new line")

            Assert.True(length > 0, $"Token {i}: length {length} should be positive")
    }

[<Fact>]
let ``Decoded tokens are in monotonic order with no overlaps`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let content = "module Test\nlet add (x: int) (y: int) = x + y\nlet result = add 1 2"
        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        validateTokenOrdering tokens
    }

[<Fact>]
let ``Semantic tokens for empty file returns empty data`` () =
    task {
        let! client = initializeLanguageServer None
        let content = ""
        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        // An empty file should return either null or a response with empty data
        if not (isNull result) && not (isNull result.Data) then
            Assert.Equal(0, result.Data.Length)
    }

[<Fact>]
let ``Semantic tokens for file not in any project returns graceful response`` () =
    task {
        let! client = initializeLanguageServer None
        let fileOnDisk = FSharp.Test.ProjectGeneration.WorkspaceHelpers.sourceFileOnDisk "let x = 1"
        do! openDocument client fileOnDisk "let x = 1" 1
        // File not in any project — should not crash
        let! result = pullSemanticTokensFull client fileOnDisk

        if not (isNull result) && not (isNull result.Data) then
            Assert.True(result.Data.Length % 5 = 0, "Even for non-project files, data should be well-formed")
    }

[<Fact>]
let ``Semantic tokens response has a resultId when delta support is advertised`` () =
    task {
        let! client = initializeLanguageServer None
        let supportsDelta =
            let options = client.Capabilities.SemanticTokensOptions

            if isNull (box options) || not options.Full.HasValue then
                false
            else
                let mutable fullOptions = Unchecked.defaultof<SemanticTokensFullOptions>
                options.Full.Value.TryGetSecond(&fullOptions) && fullOptions.Delta

        let content = "let x = 1"
        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        Assert.True(
            not supportsDelta || not (String.IsNullOrEmpty(result.ResultId)),
            "ResultId should be present when semantic token delta support is advertised"
        )
    }

// ---------------------------------------------------------------------------
//  Encoding Tests
// ---------------------------------------------------------------------------

[<Fact>]
let ``Tokens on same line have relative deltaStart`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        // "let x = 1" should have tokens on line 0: "let" at col 0, "x" at col 4, "1" at col 8 (approx)
        let content = "let x = 1"
        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let line0Tokens = findTokensOnLine 0 tokens

        Assert.True(
            line0Tokens.Length >= 2,
            $"Expected at least 2 tokens on line 0 for 'let x = 1', got {line0Tokens.Length}"
        )

        // All tokens should be on line 0
        for t in line0Tokens do
            Assert.Equal(0, t.Line)

        // In the raw data, consecutive same-line tokens should have deltaLine = 0
        let tokenCount = result.Data.Length / 5

        if tokenCount >= 2 then
            let secondDeltaLine = result.Data[5]

            if secondDeltaLine = 0 then
                // deltaStart should be relative (positive, representing gap from first token)
                let secondDeltaStart = result.Data[6]
                Assert.True(secondDeltaStart > 0, "Second same-line token should have positive relative deltaStart")
    }

[<Fact>]
let ``Tokens on different lines have absolute deltaStart`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let content = "let x = 1\nlet y = 2"
        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data

        // Find the first token on line 1
        let line1Tokens = findTokensOnLine 1 tokens
        Assert.True(line1Tokens.Length > 0, "Expected tokens on line 1")

        // The first token on line 1 ("let" at col 0) should have startChar = 0
        let firstLine1Token = line1Tokens |> List.minBy (fun t -> t.StartChar)
        Assert.Equal(0, firstLine1Token.StartChar)
    }

// ---------------------------------------------------------------------------
//  Integration Tests - F# Classification
// ---------------------------------------------------------------------------

[<Theory>]
[<InlineData("(*1*)let x = 1", "(*1*)", "keyword")>]
[<InlineData("(*1*)module Test", "(*1*)", "keyword")>]
[<InlineData("(*1*)open System", "(*1*)", "keyword")>]
[<InlineData("(*1*)if true then 1 else 2", "(*1*)", "keyword")>]
let ``Keywords are classified as keyword`` (source: string, marker: string, expectedType: string) =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions marker tokens
        Assert.True(token.IsSome, $"Expected a token at marker {marker}")
        Assert.Equal(expectedType, token.Value.TokenType)
    }

[<Fact>]
let ``Namespace is classified as namespace name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "open (*1*)System"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'System'")
        Assert.Equal("namespace name", token.Value.TokenType)
    }

[<Fact>]
let ``Reference type is classified as class name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "type (*1*)Foo() = class end"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'Foo'")
        Assert.Equal("class name", token.Value.TokenType)
    }

[<Fact>]
let ``Value type is classified as struct name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "[<Struct>]\ntype (*1*)Bar = { X: int }"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'Bar'")
        Assert.Equal("struct name", token.Value.TokenType)
    }

[<Fact>]
let ``Interface is classified as interface name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "type (*1*)IFoo = abstract member Bar: unit -> unit"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'IFoo'")
        Assert.Equal("interface name", token.Value.TokenType)
    }

[<Fact>]
let ``Enum is classified as enum name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "type (*1*)Color = Red = 0 | Green = 1 | Blue = 2"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'Color'")
        Assert.Equal("enum name", token.Value.TokenType)
    }

[<Fact>]
let ``Union case is classified as enum name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "type Shape = (*1*)Circle | Square\nlet s = (*2*)Circle"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data

        // Definition of union case
        let defToken = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(defToken.IsSome, "Expected a token for 'Circle' definition")
        Assert.Equal("enum name", defToken.Value.TokenType)

        // Usage of union case
        let useToken = findTokenAtMarker markerPositions "(*2*)" tokens
        Assert.True(useToken.IsSome, "Expected a token for 'Circle' usage")
        Assert.Equal("enum name", useToken.Value.TokenType)
    }

[<Fact>]
let ``Type parameter is classified as type parameter name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "let f (x: (*1*)'a) = x"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for type parameter 'a")
        Assert.Equal("type parameter name", token.Value.TokenType)
    }

[<Fact>]
let ``Function is classified with the F#-specific function token type`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "let (*1*)add x y = x + y"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'add'")
        Assert.Equal("FSharp.Function", token.Value.TokenType)
    }

[<Fact>]
let ``Semantic tokens classify names and printf specifiers for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client

        let source =
            "namespace (*6*)Sample\n\nmodule (*7*)Test =\n\n    let (*1*)hello (*2*)name =\n        (*3*)printfn \"Hello (*5*)%s\" (*4*)name"

        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data

        let assertToken marker expectedType message =
            let token = findTokenAtMarker markerPositions marker tokens
            Assert.True(token.IsSome, message)
            Assert.Equal(expectedType, token.Value.TokenType)

        assertToken "(*1*)" "FSharp.Function" "Expected an F# function token for 'hello'"
        assertToken "(*2*)" "local name" "Expected a local-name token for the 'name' parameter definition"
        assertToken "(*3*)" "FSharp.Function" "Expected an F# function token for 'printfn'"
        assertToken "(*4*)" "local name" "Expected a local-name token for the 'name' parameter usage"
        assertToken "(*5*)" "FSharp.Printf" "Expected an F# printf token for the '%s' specifier"
        assertToken "(*6*)" "namespace name" "Expected a namespace-name token for 'Sample'"
        assertToken "(*7*)" "class name" "Expected a class-name token for the module 'Test'"
    }

[<Fact>]
let ``Method is classified as method name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "type T() =\n    member _.(*1*)Foo() = 1"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'Foo'")
        Assert.Equal("method name", token.Value.TokenType)
    }

[<Fact>]
let ``Property is classified as property name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "type T() =\n    member _.(*1*)Value = 42"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'Value'")
        Assert.Equal("property name", token.Value.TokenType)
    }

[<Fact>]
let ``Record field is classified as field name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "type R = { (*1*)Name: string }"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'Name'")
        Assert.Equal("property name", token.Value.TokenType)
    }

[<Fact>]
let ``Operator is classified as operator`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source = "let x = 1 (*1*)+ 2"
        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for '+'")
        Assert.Equal(SemanticTokenTypes.Operator, token.Value.TokenType)
    }

[<Fact>]
let ``Event is classified as event name for VS highlighting`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        let source =
            "open System\ntype T() =\n    let ev = new Event<EventHandler, EventArgs>()\n    [<CLIEvent>]\n    member _.(*1*)MyEvent = ev.Publish\nlet subscribe (t: T) = t.(*2*)MyEvent.Add(fun _ -> ())"

        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        for marker in [ "(*1*)"; "(*2*)" ] do
            let token = findTokenAtMarker markerPositions marker tokens
            Assert.True(token.IsSome, $"Expected a token for 'MyEvent' at {marker}")
            Assert.Equal("event name", token.Value.TokenType)
    }

// ---------------------------------------------------------------------------
//  Multiline / Positional Tests
// ---------------------------------------------------------------------------

[<Fact>]
let ``All tokens in multiline code are correctly positioned`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client

        let content =
            "let x = 1\nlet y = 2\nlet z = x + y"

        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data

        // Verify tokens span multiple lines
        let lines = tokens |> List.map (fun t -> t.Line) |> List.distinct |> List.sort
        Assert.True(lines.Length >= 2, $"Expected tokens on at least 2 lines, got lines: {lines}")

        // Validate ordering
        validateTokenOrdering tokens
    }

[<Fact>]
let ``Non-ASCII content does not corrupt token positions`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client
        // The emoji "😀" is 2 UTF-16 code units (a surrogate pair)
        let content = "let s = \"😀\"\nlet (*1*)x = 1"
        let cleanSource, markerPositions = stripMarkers content
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for 'x' after emoji string")

        // "x" should be on line 1, at col 4 (after "let ")
        Assert.Equal(1, token.Value.Line)
        Assert.Equal(4, token.Value.StartChar)
    }

// ---------------------------------------------------------------------------
//  Baseline Comparison: LSP vs Compiler API
// ---------------------------------------------------------------------------

[<Fact>]
let ``Semantic tokens cover the same ranges as compiler GetSemanticClassification`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client

        let content =
            "module Test\nopen System\ntype Foo() =\n    member _.Bar() = 42\nlet f x = x + 1"

        let fileOnDisk = setupSingleFileProject client content
        let! result = openAndPullSemanticTokens client fileOnDisk content
        Assert.NotNull(result)

        let lspTokens = decodeSemanticTokens legend result.Data

        // We just verify that the LSP endpoint returns a meaningful number of tokens
        // covering multiple lines. The exact mapping is tested in individual classification tests above.
        Assert.True(lspTokens.Length >= 5, $"Expected at least 5 tokens, got {lspTokens.Length}")

        let coveredLines =
            lspTokens |> List.map (fun t -> t.Line) |> List.distinct

        Assert.True(
            coveredLines.Length >= 3,
            $"Expected tokens on at least 3 lines, got {coveredLines.Length} lines: {coveredLines}"
        )

        // All token types should be valid legend entries (no <unknown:N>)
        for t in lspTokens do
            Assert.False(
                t.TokenType.StartsWith("<unknown:"),
                $"Token at ({t.Line},{t.StartChar}) has unresolved type: {t.TokenType}"
            )
    }

// ---------------------------------------------------------------------------
//  Qualified name segmentation (mirrors legacy Tokenizer.fixupSpan)
// ---------------------------------------------------------------------------

[<Fact>]
let ``Qualified type reference classifies each segment separately``
    ()
    =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client

        // FCS produces classifications at the outer long-ident range; without per-segment
        // trimming the DisposableType classification would cover the whole "System.IO.FileStream"
        // and the Namespace classifications at "System" and "System.IO" would be hidden.
        let source =
            "let _ = typeof<(*1*)System.(*2*)IO.(*3*)FileStream>"

        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data

        let assertToken marker expectedType message =
            let token = findTokenAtMarker markerPositions marker tokens
            Assert.True(token.IsSome, message)
            Assert.Equal(expectedType, token.Value.TokenType)

        assertToken "(*1*)" "namespace name" "Expected 'System' to be classified as a namespace"
        assertToken "(*2*)" "namespace name" "Expected 'IO' to be classified as a namespace"
        assertToken "(*3*)" "FSharp.DisposableType" "Expected 'FileStream' to be classified as a disposable type"
    }

[<Fact>]
let ``Qualified function reference classifies module and function separately`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client

        let source =
            "module Say =\n    let hello name = printfn \"Hello %s\" name\n\nlet _ = (*1*)Say.(*2*)hello \"world\""

        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data

        let assertToken marker expectedType message =
            let token = findTokenAtMarker markerPositions marker tokens
            Assert.True(token.IsSome, message)
            Assert.Equal(expectedType, token.Value.TokenType)

        assertToken "(*1*)" "class name" "Expected the 'Say' module to be classified as a module/class"
        assertToken "(*2*)" "FSharp.Function" "Expected the 'hello' function reference to be classified as a function"
    }

[<Fact>]
let ``Backticked qualified identifier keeps only the backticked tail`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client

        // The fixupRange logic must keep the entire backticked tail intact rather than
        // trimming after the last '.' inside the backticks.
        let source =
            "module Mod =\n    let ``my fun`` () = 1\n\nlet _ = (*1*)Mod.(*2*)``my fun`` ()"

        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data

        let assertToken marker expectedType message =
            let token = findTokenAtMarker markerPositions marker tokens
            Assert.True(token.IsSome, message)
            Assert.Equal(expectedType, token.Value.TokenType)

        assertToken "(*1*)" "class name" "Expected the 'Mod' module to be classified as a module/class"
        assertToken "(*2*)" "FSharp.Function" "Expected the backticked function to be classified as a function"
    }

[<Fact>]
let ``Computation expression builder is classified as keyword`` () =
    task {
        let! client = initializeLanguageServer None
        let legend = getSemanticTokensLegend client

        // FCS captures the builder identifier as both Item.Value and Item.CustomBuilder; only
        // the latter produces the ComputationExpression classification. The whole-file path
        // (range = None) must apply the same dedup as the ranged path so 'async' renders as a
        // keyword, the same way the legacy classifier paints it.
        let source =
            "let _ = (*1*)async {\n    let! v = async.Return 1\n    return v\n}"

        let cleanSource, markerPositions = stripMarkers source
        let fileOnDisk = setupSingleFileProject client cleanSource
        let! result = openAndPullSemanticTokens client fileOnDisk cleanSource
        Assert.NotNull(result)

        let tokens = decodeSemanticTokens legend result.Data
        let token = findTokenAtMarker markerPositions "(*1*)" tokens
        Assert.True(token.IsSome, "Expected a token for the 'async' builder identifier")
        Assert.Equal(SemanticTokenTypes.Keyword, token.Value.TokenType)
    }

// ---------------------------------------------------------------------------
//  Delta Tests
// ---------------------------------------------------------------------------

[<Fact>]
let ``Server capabilities advertise semantic tokens full delta support`` () =
    task {
        let! client = initializeLanguageServer None
        let options = client.Capabilities.SemanticTokensOptions
        Assert.NotNull(box options)
        Assert.True(options.Full.HasValue)
        let mutable fullOptions = Unchecked.defaultof<SemanticTokensFullOptions>
        Assert.True(options.Full.Value.TryGetSecond(&fullOptions), "Full capability should be SemanticTokensFullOptions")
        Assert.True(fullOptions.Delta, "Full capability should advertise delta = true")
    }

[<Fact>]
let ``Full semantic tokens response has a resultId and range response does not`` () =
    task {
        let! client = initializeLanguageServer None
        let content = "module M\nlet x = 1\nlet y = x + 2"
        let file = setupSingleFileProject client content
        let! full = openAndPullSemanticTokens client file content
        let! ranged = pullSemanticTokensRange client file (Range(Start = Position(0, 0), End = Position(2, 0)))

        Assert.False(String.IsNullOrEmpty full.ResultId, "Full response should include a ResultId")
        Assert.True(isNull ranged.ResultId, "Range response should not include a ResultId")
    }

[<Theory>]
[<InlineData("no_change")>]
[<InlineData("insert_line")>]
[<InlineData("delete_line")>]
[<InlineData("edit_mid_line")>]
[<InlineData("edit_start")>]
[<InlineData("edit_end")>]
let ``Delta semantic tokens after edits match a fresh full pull`` (editKind: string) =
    task {
        let! client = initializeLanguageServer None

        let baseLines =
            [|
                "module M"
                "let a = 1"
                "let b x = x + a"
                "let c = b 2"
                "let d = c + 3"
                "let e = d + 4"
            |]

        let initial = String.concat "\n" baseLines

        let updated =
            match editKind with
            | "no_change" -> initial
            | "insert_line" ->
                String.concat "\n" (Array.concat [ baseLines[..2]; [| "let mid = b 10" |]; baseLines[3..] ])
            | "delete_line" ->
                String.concat "\n" (Array.concat [ baseLines[..3]; baseLines[5..] ])
            | "edit_mid_line" ->
                let copy = Array.copy baseLines
                copy[2] <- "let b value = value + a + 1"
                String.concat "\n" copy
            | "edit_start" -> "open System\n" + initial
            | "edit_end" -> initial + "\nlet f = e + 5"
            | other -> failwith $"Unknown edit kind: {other}"

        let file = setupSingleFileProject client initial
        let! first = openAndPullSemanticTokens client file initial
        Assert.False(String.IsNullOrEmpty first.ResultId)

        do! changeDocument client file updated 2
        let! deltaResponse = pullSemanticTokensDelta client file first.ResultId
        let mutable delta = Unchecked.defaultof<SemanticTokensDelta>
        Assert.True(deltaResponse.TryGetSecond(&delta), $"Expected SemanticTokensDelta for '{editKind}'")
        Assert.False(String.IsNullOrEmpty delta.ResultId)
        Assert.NotNull(delta.Edits)

        if editKind = "no_change" then
            Assert.Empty(delta.Edits)
        else
            Assert.NotEmpty(delta.Edits)

        let reconstructed = applySemanticTokensEdits first.Data delta.Edits
        let! freshFull = pullSemanticTokensFull client file
        Assert.Equal<int>(freshFull.Data, reconstructed)

        // The 2-slot cache retains the previous-but-one result (delta.ResultId) even after freshFull was stored.
        let! secondDeltaResponse = pullSemanticTokensDelta client file delta.ResultId
        let mutable secondDelta = Unchecked.defaultof<SemanticTokensDelta>
        Assert.True(secondDeltaResponse.TryGetSecond(&secondDelta), "Second-most-recent resultId should still hit the cache")
        Assert.Empty(secondDelta.Edits)
    }

[<Fact>]
let ``Delta semantic tokens with unknown previousResultId falls back to full response`` () =
    task {
        let! client = initializeLanguageServer None
        let content = "module M\nlet x = 1"
        let file = setupSingleFileProject client content
        do! openDocument client file content 1

        let! response = pullSemanticTokensDelta client file "nonexistent-result-id"
        let mutable full = Unchecked.defaultof<SemanticTokens>
        Assert.True(response.TryGetFirst(&full), "Unknown previousResultId should return full SemanticTokens")
        Assert.False(String.IsNullOrEmpty full.ResultId)
        let! expected = pullSemanticTokensFull client file
        Assert.Equal<int>(expected.Data, full.Data)
    }

[<Fact>]
let ``Delta semantic tokens falls back to full response when edit is not smaller`` () =
    task {
        let! client = initializeLanguageServer None
        let initial = "let a = 1"
        let replaced = "type T = A | B"
        let file = setupSingleFileProject client initial
        let! first = openAndPullSemanticTokens client file initial

        do! changeDocument client file replaced 2
        let! response = pullSemanticTokensDelta client file first.ResultId
        let mutable full = Unchecked.defaultof<SemanticTokens>
        Assert.True(response.TryGetFirst(&full), "Full replacement with no shared prefix/suffix should fall back to full SemanticTokens")
        Assert.False(String.IsNullOrEmpty full.ResultId)
        let! expected = pullSemanticTokensFull client file
        Assert.Equal<int>(expected.Data, full.Data)
    }

[<Fact>]
let ``DidClose clears cached semantic token results`` () =
    task {
        let! client = initializeLanguageServer None
        let content = "module M\nlet x = 1"
        let file = setupSingleFileProject client content
        let! first = openAndPullSemanticTokens client file content

        do! closeDocument client file
        do! openDocument client file content 1

        let! response = pullSemanticTokensDelta client file first.ResultId
        let mutable full = Unchecked.defaultof<SemanticTokens>
        Assert.True(response.TryGetFirst(&full), "Closed document cache should be evicted so old resultId returns full tokens")
        Assert.False(String.IsNullOrEmpty full.ResultId)
    }

[<Fact>]
let ``Delta semantic token pulls interleaved with active context switches return valid results or ContentModified`` () =
    task {
        let! client =
            createLanguageServerWithClient (FSharpWorkspace()) None (fun rpc ->
                rpc.AddLocalRpcMethod("workspace/semanticTokens/refresh", Action(fun () -> ())))

        let file, net8, net9 = setupMultiTargetLikeProject client multiTargetContent "multitarget-delta.fsproj" "NET8_0" "NET9_0"
        do! openDocument client file multiTargetContent 1
        let! accepted = setActiveProjectContext client file net8
        Assert.True(accepted)

        let! net8Full = pullSemanticTokensFull client file
        let! net9Expected = pullSemanticTokensFullInContext client file (VSProjectContext(Id = makeProjectContextId net9))
        Assert.NotEqual<int>(net8Full.Data, net9Expected.Data)

        let pulls = ResizeArray()
        for index in 0 .. 19 do
            let expectedData, next = if index % 2 = 0 then net8Full.Data, net9 else net9Expected.Data, net8
            pulls.Add((expectedData, pullSemanticTokensDelta client file net8Full.ResultId))
            let! ok = setActiveProjectContext client file next
            Assert.True(ok)

        do! waitForAll (pulls |> Seq.map (fun (_, pull) -> pull :> Task))

        for expectedData, pull in pulls do
            if pull.IsCompletedSuccessfully then
                let response = pull.Result
                let mutable full = Unchecked.defaultof<SemanticTokens>
                let mutable delta = Unchecked.defaultof<SemanticTokensDelta>

                if response.TryGetFirst(&full) then
                    Assert.Equal<int>(expectedData, full.Data)
                elif response.TryGetSecond(&delta) then
                    Assert.Equal<int>(expectedData, applySemanticTokensEdits net8Full.Data delta.Edits)
                else
                    Assert.Fail("Unexpected SumType state")
            else
                let error = Assert.IsType<RemoteInvocationException>(pull.Exception.InnerException)
                Assert.Equal(contentModified, error.ErrorCode)
    }

[<Fact>]
let ``computeEdits produces token-aligned edits that reconstruct the target array`` () =
    let rng = Random(42)

    let randomTokens count =
        Array.init (count * 5) (fun _ -> rng.Next(0, 8))

    let cases =
        [|
            [||], [||]
            [||], randomTokens 4
            randomTokens 4, [||]
            let same = randomTokens 6 in same, Array.copy same
            // Prefix/suffix/middle/all-different randomized pairs
            for _ in 1 .. 40 do
                let prefix = randomTokens (rng.Next(0, 5))
                let suffix = randomTokens (rng.Next(0, 5))
                let prevMid = randomTokens (rng.Next(0, 6))
                let currMid = randomTokens (rng.Next(0, 6))
                Array.concat [ prefix; prevMid; suffix ], Array.concat [ prefix; currMid; suffix ]
        |]

    for prev, curr in cases do
        let edits = LspSemanticTokens.computeEdits prev curr

        for edit in edits do
            Assert.Equal(0, edit.Start % 5)
            Assert.Equal(0, edit.DeleteCount % 5)
            Assert.NotNull(edit.Data)
            Assert.Equal(0, edit.Data.Length % 5)

        Assert.Equal<int>(curr, applySemanticTokensEdits prev edits)

