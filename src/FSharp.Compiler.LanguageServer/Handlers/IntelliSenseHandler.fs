namespace FSharp.Compiler.LanguageServer.Handlers

open System
open System.Text.Json
open System.Threading
open System.Threading.Tasks

open Microsoft.CommonLanguageServerProtocol.Framework
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open Microsoft.VisualStudio.LanguageServer.Protocol

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.LanguageServer.Common
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open FSharp.Compiler.Tokenization

#nowarn "57"

/// A position in a document with the check results that a request about the position needs.
type private CheckedPosition =
    {
        ParseResults: FSharpParseFileResults
        CheckResults: FSharpCheckFileResults
        Source: ISourceText
        Position: pos
        /// The type of the token at a character of the line, "" if there is none.
        TokenTypeAt: int -> string
    }

    member this.LineText = this.Source.GetLineString(this.Position.Line - 1)

/// The items of a completion list, which the client asks to describe one at a time.
type private CompletionResult =
    {
        Id: int
        Items: DeclarationListItem[]
    }

/// Completion, hover and signature help.
type IntelliSenseHandler(initializeManager: IInitializeManager<InitializeParams, InitializeResult>) =

    static let markdown text =
        MarkupContent(Kind = MarkupKind.Markdown, Value = text)

    static let documentation text =
        Nullable(SumType<string, MarkupContent>(markdown text))

    static let keywords =
        FSharpKeywords.KeywordsWithDescription
        |> Seq.filter (fun (keyword, _) -> not (PrettyNaming.IsOperatorDisplayName keyword))
        |> Seq.sortBy fst
        |> Seq.mapi (fun index (keyword, description) ->
            LspCompletionItem(
                Label = keyword,
                Kind = LspCompletionItemKind.Keyword,
                Documentation = documentation description,
                // After every item of the checker.
                SortText = $"%06d{1000000 + index}"
            ))
        |> Seq.toArray

    let mutable resultId = 0

    [<VolatileField>]
    let mutable lastCompletion: CompletionResult option = None

    /// The kinds the client knows, if it names them.
    let clientKinds () =
        ValueOption.ofObj (initializeManager.GetInitializeParams().Capabilities.TextDocument)
        |> ValueOption.bind (fun textDocument -> ValueOption.ofObj textDocument.Completion)
        |> ValueOption.bind (fun completion -> ValueOption.ofObj completion.CompletionItemKind)
        |> ValueOption.bind (fun kinds -> ValueOption.ofObj kinds.ValueSet)
        |> ValueOption.defaultValue [||]

    let kindOf clientKinds glyph =
        /// Visual Studio adds kinds to those of LSP. Other clients get the nearest one of LSP.
        let orNearest nearest kind =
            if Array.contains kind clientKinds then kind else nearest

        match glyph with
        | FSharpGlyph.Class
        | FSharpGlyph.Exception
        | FSharpGlyph.Type
        | FSharpGlyph.Typedef -> LspCompletionItemKind.Class
        | FSharpGlyph.Constant -> LspCompletionItemKind.Constant
        | FSharpGlyph.Delegate -> LspCompletionItemKind.Delegate |> orNearest LspCompletionItemKind.Function
        | FSharpGlyph.Enum
        | FSharpGlyph.Union -> LspCompletionItemKind.Enum
        | FSharpGlyph.EnumMember -> LspCompletionItemKind.EnumMember
        | FSharpGlyph.Event -> LspCompletionItemKind.Event
        | FSharpGlyph.Field -> LspCompletionItemKind.Field
        | FSharpGlyph.Interface -> LspCompletionItemKind.Interface
        | FSharpGlyph.ExtensionMethod -> LspCompletionItemKind.ExtensionMethod |> orNearest LspCompletionItemKind.Method
        | FSharpGlyph.Method
        | FSharpGlyph.OverridenMethod -> LspCompletionItemKind.Method
        | FSharpGlyph.Module -> LspCompletionItemKind.Module
        | FSharpGlyph.NameSpace -> LspCompletionItemKind.Namespace |> orNearest LspCompletionItemKind.Module
        | FSharpGlyph.Property -> LspCompletionItemKind.Property
        | FSharpGlyph.Struct -> LspCompletionItemKind.Struct
        | FSharpGlyph.TypeParameter -> LspCompletionItemKind.TypeParameter
        | FSharpGlyph.Variable -> LspCompletionItemKind.Variable
        | FSharpGlyph.Error -> LspCompletionItemKind.Text

    /// The order of the list, the same as in Visual Studio.
    let sortKey (item: DeclarationListItem) =
        let priority =
            match item.Kind with
            | CompletionItemKind.SuggestedName
            | CompletionItemKind.CustomOperation -> 0
            | CompletionItemKind.Property -> 1
            | CompletionItemKind.Field -> 2
            | CompletionItemKind.Method(isExtension = false) -> 3
            | CompletionItemKind.Event -> 4
            | CompletionItemKind.Argument -> 5
            | CompletionItemKind.Other -> 6
            | CompletionItemKind.Method(isExtension = true) -> 7

        struct (not item.IsResolved, priority, not item.IsOwnMember, item.NameInList.ToUpperInvariant(), item.MinorPriority)

    /// None when the document is in no project, or when the character is in a comment, a string, a number, an operator
    /// or inactive code.
    let tryCheck (context: FSharpRequestContext) textDocument (position: LspPosition) (character: int voption) =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()
            let! document = context.GetDocument textDocument

            match document.Snapshot, document.SourceFile with
            | Some snapshot, Some file ->
                let! source = file.GetSource()
                let line = position.Line + InteractiveInput.lineCount document.Header

                let tokenTypeAt character =
                    LspSemanticTokens.fromTokenizer
                        (context.GetParsingOptions document)
                        file.FileName
                        source
                        (Some(LspRange(Start = LspPosition(line, 0), End = LspPosition(line, 0))))
                        cancellationToken
                    |> Array.tryFind (fun token -> character >= token.StartChar && character < token.StartChar + token.Length)
                    |> Option.map _.TokenType
                    |> Option.defaultValue ""

                let isCode =
                    match character |> ValueOption.map tokenTypeAt with
                    | ValueNone
                    | ValueSome("" | SemanticTokenTypes.Keyword) -> true
                    | ValueSome _ -> false

                if line < source.GetLineCount() && isCode then
                    let! parseResults, answer = context.Workspace.Checker.ParseAndCheckFileInProject(file.FileName, snapshot)

                    match answer with
                    | FSharpCheckFileAnswer.Succeeded checkResults ->
                        return
                            ValueSome
                                {
                                    ParseResults = parseResults
                                    CheckResults = checkResults
                                    Source = source
                                    Position = Position.mkPos (line + 1) position.Character
                                    TokenTypeAt = tokenTypeAt
                                }
                    | FSharpCheckFileAnswer.Aborted -> return ValueNone
                else
                    return ValueNone
            | _ -> return ValueNone
        }

    let complete (at: CheckedPosition) =
        let partialName =
            QuickParse.GetPartialLongNameEx(at.LineText, at.Position.Column - 1)

        let completionContext =
            ParsedInput.TryGetCompletionContext(at.Position, at.ParseResults.ParseTree, at.LineText)

        let declarations =
            at.CheckResults.GetDeclarationListInfo(
                Some at.ParseResults,
                at.Position.Line,
                at.LineText,
                partialName,
                completionContextAtPos = (at.Position, completionContext)
            )

        if declarations.IsError then
            [||]
        else
            let result =
                {
                    Id = Interlocked.Increment &resultId
                    Items =
                        declarations.Items
                        |> Array.filter (fun item -> InteractiveHistory.visibleName item.NameInList <> "")
                        |> Array.sortBy sortKey
                }

            lastCompletion <- Some result
            let kindOf = kindOf (clientKinds ())

            [|
                for index, item in Array.indexed result.Items do
                    LspCompletionItem(
                        Label = item.NameInList,
                        Kind = kindOf item.Glyph,
                        Detail = InteractiveHistory.visibleName item.FullName,
                        InsertText = item.NameInCode,
                        SortText = $"%06d{index}",
                        Data = $"{result.Id}/{index}"
                    )

                if
                    result.Items.Length > 0
                    && not declarations.IsForType
                    && partialName.QualifyingIdents.IsEmpty
                    && completionContext.IsNone
                then
                    yield! keywords
            |]

    let describe (item: LspCompletionItem) =
        match item.Data, lastCompletion with
        | :? JsonElement as data, Some result when data.ValueKind = JsonValueKind.String ->
            match (nonNull (data.GetString())).Split '/' with
            | [| id; index |] when id = string result.Id ->
                item.Documentation <- documentation (Descriptions.toolTip result.Items[int index].Description)
            | _ -> ()
        | _ -> ()

        item

    let hover (at: CheckedPosition) : Hover | null =
        match QuickParse.GetCompleteIdentifierIsland true at.LineText at.Position.Column with
        | Some(island, endColumn, isQuoted) ->
            let names =
                if isQuoted then
                    [ island ]
                else
                    island.Split '.' |> List.ofArray

            let text =
                at.CheckResults.GetToolTip(at.Position.Line, endColumn, at.LineText, names, FSharpTokenTag.Identifier)
                |> Descriptions.toolTip

            if text.Length = 0 then
                null
            else
                Hover(Contents = Nullable(SumType<string, MarkedString, SumType<string, MarkedString>[], MarkupContent>(markdown text)))
        | None -> null

    let signatureHelp (at: CheckedPosition) : SignatureHelp | null =
        match at.ParseResults.FindParameterLocations at.Position with
        | None -> null
        | Some locations when
            locations.IsThereACloseParen
            && Position.posGeq at.Position (Array.last locations.TupleEndLocations)
            ->
            null
        | Some locations ->
            let nameEnd = locations.LongIdEndLocation

            let group =
                at.CheckResults.GetMethods(nameEnd.Line, nameEnd.Column, at.Source.GetLineString(nameEnd.Line - 1), Some locations.LongId)

            let openParen = locations.OpenParenLocation
            let openParenLine = at.Source.GetLineString(openParen.Line - 1)

            // The static arguments of a type provider.
            let isStatic =
                openParen.Column < openParenLine.Length && openParenLine[openParen.Column] = '<'

            let parametersOf (method: MethodGroupItem) =
                if isStatic then
                    method.StaticParameters
                else
                    method.Parameters

            let methods =
                group.Methods
                |> Array.filter (fun method ->
                    if isStatic then
                        method.StaticParameters.Length > 0
                    else
                        method.HasParameters)

            if methods.Length = 0 then
                null
            else
                let activeParameter =
                    locations.TupleEndLocations
                    |> Seq.take (locations.TupleEndLocations.Length - 1)
                    |> Seq.filter (fun separatorEnd -> Position.posGeq at.Position separatorEnd)
                    |> Seq.length

                // Only if no overload has that many parameters, one that takes any number of arguments.
                let activeSignature =
                    methods
                    |> Array.tryFindIndex (fun method -> (parametersOf method).Length > activeParameter)
                    |> Option.orElseWith (fun () -> methods |> Array.tryFindIndex _.HasParamArrayArg)
                    |> Option.defaultValue 0

                let activeParameter =
                    let active = methods[activeSignature]

                    if active.HasParamArrayArg then
                        min activeParameter ((parametersOf active).Length - 1)
                    else
                        activeParameter

                let openText, closeText = if isStatic then "<", ">" else "(", ")"

                SignatureHelp(
                    ActiveSignature = Nullable activeSignature,
                    ActiveParameter = Nullable activeParameter,
                    Signatures =
                        [|
                            for method in methods do
                                let parameters = parametersOf method
                                let list = parameters |> Seq.map _.Display.Text |> String.concat ", "

                                SignatureInformation(
                                    Label = $"{group.MethodName}{openText}{list}{closeText}{method.ReturnTypeText.Text}",
                                    Documentation = documentation (Descriptions.summary method.XmlDoc),
                                    Parameters =
                                        [|
                                            for parameter in parameters do
                                                ParameterInformation(
                                                    Label = SumType<string, Tuple<int, int>>(parameter.Display.Text),
                                                    Documentation =
                                                        documentation (Descriptions.parameter parameter.ParameterName method.XmlDoc)
                                                )
                                        |]
                                )
                        |]
                )

    interface IMethodHandler with
        member _.MutatesSolutionState = false

    interface ITextDocumentIdentifierHandler<CompletionParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: CompletionParams) = request.TextDocument

    interface ITextDocumentIdentifierHandler<TextDocumentPositionParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: TextDocumentPositionParams) = request.TextDocument

    interface ITextDocumentIdentifierHandler<SignatureHelpParams, TextDocumentIdentifier> with
        member _.GetTextDocumentIdentifier(request: SignatureHelpParams) = request.TextDocument

    interface IRequestHandler<CompletionParams, CompletionList, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentCompletionName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleRequestAsync(request: CompletionParams, context: FSharpRequestContext, cancellationToken: CancellationToken) =
            cancellableTask {
                let! position = tryCheck context request.TextDocument request.Position (ValueSome(request.Position.Character - 1))

                return
                    CompletionList(
                        Items =
                            match position with
                            | ValueSome position -> complete position
                            | ValueNone -> [||]
                    )
            }
            |> CancellableTask.start cancellationToken

    interface IRequestHandler<LspCompletionItem, LspCompletionItem, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentCompletionResolveName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleRequestAsync(request: LspCompletionItem, _context: FSharpRequestContext, _cancellationToken: CancellationToken) =
            Task.FromResult(describe request)

    interface IRequestHandler<TextDocumentPositionParams, Hover | null, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentHoverName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleRequestAsync
            (request: TextDocumentPositionParams, context: FSharpRequestContext, cancellationToken: CancellationToken)
            =
            cancellableTask {
                let! position = tryCheck context request.TextDocument request.Position (ValueSome request.Position.Character)

                return
                    match position with
                    | ValueSome position -> hover position
                    | ValueNone -> null
            }
            |> CancellableTask.start cancellationToken

    interface IRequestHandler<SignatureHelpParams, SignatureHelp | null, FSharpRequestContext> with
        [<LanguageServerEndpoint(Methods.TextDocumentSignatureHelpName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleRequestAsync(request: SignatureHelpParams, context: FSharpRequestContext, cancellationToken: CancellationToken) =
            cancellableTask {
                let! position = tryCheck context request.TextDocument request.Position ValueNone

                return
                    match position with
                    | ValueSome position ->
                        match signatureHelp position, request.Context with
                        // The parser finds no call around a string that is not finished, and an empty answer closes the help.
                        | null, NonNull shown when
                            shown.IsRetrigger
                            && position.TokenTypeAt(position.Position.Column - 1) = SemanticTokenTypes.String
                            ->
                            shown.ActiveSignatureHelp
                        | help, _ -> help
                    | ValueNone -> null
            }
            |> CancellableTask.start cancellationToken
