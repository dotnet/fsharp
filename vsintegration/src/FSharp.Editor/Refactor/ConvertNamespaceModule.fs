// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Composition

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Formatting
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor.Telemetry

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text
open FSharp.Compiler.Tokenization

open CancellableTasks

[<RequireQualifiedAccess>]
module private NamespaceModuleConversion =

    [<NoComparison; NoEquality>]
    type Shape =
        | Nested of
            namespacePath: LongIdent *
            namespaceIsRecursive: bool *
            namespaceKeyword: range *
            opens: range list *
            moduleAttributes: SynAttributes *
            moduleIdent: Ident *
            moduleIsRecursive: bool *
            moduleKeyword: range *
            equals: range *
            bodyColumn: int
        | Root of path: LongIdent * keyword: range * moduleRange: range

    let spanOf (sourceText: SourceText) (m: range) =
        RoslynHelpers.FSharpRangeToTextSpan(sourceText, m)

    let textBetween (sourceText: SourceText) (first: Ident) (last: Ident) =
        sourceText.ToString(TextSpan.FromBounds((spanOf sourceText first.idRange).Start, (spanOf sourceText last.idRange).End))

    let isBlank (sourceText: SourceText) start finish =
        String.IsNullOrWhiteSpace(sourceText.ToString(TextSpan.FromBounds(start, finish)))

    let restOfLineIsBlank (sourceText: SourceText) (m: range) =
        let position = (spanOf sourceText m).End
        isBlank sourceText position (sourceText.Lines.GetLineFromPosition position).End

    let startOfLineIsBlank (sourceText: SourceText) (m: range) =
        let position = (spanOf sourceText m).Start
        isBlank sourceText (sourceText.Lines.GetLineFromPosition position).Start position

    let restOfLineIsBlankOrLineComment (sourceText: SourceText) (m: range) =
        let position = (spanOf sourceText m).End

        let rest =
            sourceText.ToString(TextSpan.FromBounds(position, (sourceText.Lines.GetLineFromPosition position).End)).AsSpan().TrimStart()

        rest.IsEmpty || rest.StartsWith("//".AsSpan(), StringComparison.Ordinal)

    let private hasIfDirectiveOnOrAbove (line: int) (directives: ConditionalDirectiveTrivia list) =
        directives
        |> List.exists (function
            | ConditionalDirectiveTrivia.If(range = m) -> m.StartLine <= line
            | _ -> false)

    let private tryOpensBeforeNestedModule (decls: SynModuleDecl list) =
        match List.rev decls with
        | nestedModule :: reversedOpens when
            reversedOpens
            |> List.forall (function
                | SynModuleDecl.Open _ -> true
                | _ -> false)
            ->
            match nestedModule with
            | SynModuleDecl.NestedModule _ -> Some(List.rev reversedOpens, nestedModule)
            | _ -> None
        | _ -> None

    let private openHead (decl: SynModuleDecl) =
        match decl with
        | SynModuleDecl.Open(target = SynOpenDeclTarget.ModuleOrNamespace(longId = SynLongIdent(id = head :: _)))
        | SynModuleDecl.Open(target = SynOpenDeclTarget.Type(typeName = SynType.LongIdent(SynLongIdent(id = head :: _))))
        | SynModuleDecl.Open(
            target = SynOpenDeclTarget.Type(typeName = SynType.App(typeName = SynType.LongIdent(SynLongIdent(id = head :: _))))) ->
            ValueSome head.idText
        | _ -> ValueNone

    let private isAutoOpen (SynComponentInfo(attributes = attributeLists)) =
        attributeLists
        |> List.exists (fun attributeList ->
            attributeList.Attributes
            |> List.exists (fun attribute ->
                match (List.last attribute.TypeName.LongIdent).idText with
                | "AutoOpen"
                | "AutoOpenAttribute" -> true
                | _ -> false))

    // The names of an `[<AutoOpen>]` module are in scope beside it as well.
    let rec private declaredNames (decls: SynModuleDecl list) : string seq =
        seq {
            for decl in decls do
                match decl with
                | SynModuleDecl.NestedModule(moduleInfo = info; decls = nested) ->
                    (List.last info.LongIdent).idText

                    if isAutoOpen info then
                        yield! declaredNames nested
                | SynModuleDecl.ModuleAbbrev(ident = ident) -> ident.idText
                | SynModuleDecl.Types(typeDefns = typeDefns) ->
                    for SynTypeDefn(typeInfo = info) in typeDefns do
                        (List.last info.LongIdent).idText
                | _ -> ()
        }

    // In a recursive module the opens see what the module declares, so a declaration can capture an open's path.
    let private opensStayResolved (opens: SynModuleDecl list) (declarations: SynModuleDecl list) =
        let names = HashSet<string>(declaredNames declarations, StringComparer.Ordinal)

        opens
        |> List.forall (fun decl ->
            match openHead decl with
            | ValueSome head -> not (names.Contains head)
            | ValueNone -> true)

    let tryShape (sourceText: SourceText) (parseTree: ParsedInput) =
        match parseTree with
        | ParsedInput.ImplFile(ParsedImplFileInput(
            contents = [ SynModuleOrNamespace(
                             longId = (_ :: _ as namespacePath)
                             isRecursive = namespaceIsRecursive
                             kind = SynModuleOrNamespaceKind.DeclaredNamespace
                             decls = decls
                             trivia = namespaceTrivia) ]
            trivia = fileTrivia)) ->
            match tryOpensBeforeNestedModule decls with
            | Some(opens,
                   SynModuleDecl.NestedModule(
                       moduleInfo = (SynComponentInfo(attributes = moduleAttributes) as moduleInfo)
                       isRecursive = moduleIsRecursive
                       decls = (firstDeclaration :: _ as declarations)
                       range = moduleRange
                       trivia = moduleTrivia)) ->
                match namespaceTrivia.LeadingKeyword, moduleInfo.LongIdent, moduleTrivia.ModuleKeyword, moduleTrivia.EqualsRange with
                | SynModuleOrNamespaceLeadingKeyword.Namespace namespaceKeyword, [ moduleIdent ], Some moduleKeyword, Some equals when
                    namespaceKeyword.StartColumn = 0
                    && moduleKeyword.StartColumn = 0
                    && moduleKeyword.StartLine = equals.EndLine
                    && firstDeclaration.Range.StartLine > equals.EndLine
                    && Position.posEq moduleRange.End (List.last declarations).Range.End
                    && (List.last namespacePath).idRange.EndLine = namespaceKeyword.StartLine
                    && restOfLineIsBlank sourceText (List.last namespacePath).idRange
                    && opens
                       |> List.forall (fun decl ->
                           startOfLineIsBlank sourceText decl.Range
                           && restOfLineIsBlankOrLineComment sourceText decl.Range)
                    && (not (namespaceIsRecursive || moduleIsRecursive)
                        || opensStayResolved opens declarations)
                    && not (hasIfDirectiveOnOrAbove equals.EndLine fileTrivia.ConditionalDirectives)
                    ->
                    ValueSome(
                        Nested(
                            namespacePath,
                            namespaceIsRecursive,
                            namespaceKeyword,
                            (opens |> List.map _.Range),
                            moduleAttributes,
                            moduleIdent,
                            moduleIsRecursive,
                            moduleKeyword,
                            equals,
                            firstDeclaration.Range.StartColumn
                        )
                    )
                | _ -> ValueNone
            | _ -> ValueNone

        | ParsedInput.ImplFile(ParsedImplFileInput(
            contents = [ SynModuleOrNamespace(
                             longId = (_ :: _ :: _ as path)
                             kind = SynModuleOrNamespaceKind.NamedModule
                             decls = firstDeclaration :: _
                             range = moduleRange
                             trivia = moduleTrivia) ]
            trivia = fileTrivia)) ->
            match moduleTrivia.LeadingKeyword with
            | SynModuleOrNamespaceLeadingKeyword.Module keyword when
                keyword.StartColumn = 0
                && (List.last path).idRange.EndLine = keyword.StartLine
                && firstDeclaration.Range.StartLine > keyword.StartLine
                && not (hasIfDirectiveOnOrAbove keyword.StartLine fileTrivia.ConditionalDirectives)
                ->
                ValueSome(Root(path, keyword, moduleRange))
            | _ -> ValueNone

        | _ -> ValueNone

    let private headIdentifiers (attributes: SynAttributes) =
        [
            for list in attributes do
                for attribute in list.Attributes do
                    yield! List.truncate 1 attribute.TypeName.LongIdent

                    yield!
                        ([], [ SyntaxNode.SynExpr attribute.ArgExpr ])
                        ||> SyntaxNodes.fold (fun heads _ node ->
                            match node with
                            | SyntaxNode.SynExpr(SynExpr.Ident head)
                            | SyntaxNode.SynExpr(SynExpr.LongIdent(longDotId = SynLongIdent(id = head :: _)))
                            | SyntaxNode.SynType(SynType.LongIdent(SynLongIdent(id = head :: _))) -> head :: heads
                            | _ -> heads)
        ]

    let private isNamedArgumentTarget (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpField -> true
        | :? FSharpMemberOrFunctionOrValue as value -> value.IsMember && not value.IsConstructor
        | _ -> false

    let attributesKeepMeaningAt
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (position: pos)
        (attributes: SynAttributes)
        =
        let isConstantOperator (head: Ident) =
            PrettyNaming.IsLogicalOpName head.idText

        let keepsMeaning (head: Ident) =
            let line = sourceText.Lines[Line.toZ head.idRange.EndLine].ToString()

            match checkResults.GetSymbolUseAtLocation(head.idRange.EndLine, head.idRange.EndColumn, line, [ head.idText ]) with
            | Some symbolUse ->
                isNamedArgumentTarget symbolUse.Symbol
                || checkResults.IsRelativeNameResolvableFromSymbol(position, [], symbolUse.Symbol)
            | None -> false

        headIdentifiers attributes
        |> List.forall (fun head -> isConstantOperator head || keepsMeaning head)

    let isOnHeader (caretLine: int) shape =
        match shape with
        | Nested(namespaceKeyword = namespaceKeyword; moduleKeyword = moduleKeyword) ->
            caretLine = namespaceKeyword.StartLine || caretLine = moduleKeyword.StartLine
        | Root(keyword = keyword) -> caretLine = keyword.StartLine

    let dotted (idents: LongIdent) =
        idents |> List.map _.idText |> String.concat "."

    let title shape =
        match shape with
        | Nested(namespacePath = namespacePath; moduleIdent = moduleIdent) ->
            String.Format(SR.ConvertToRootModule(), $"{dotted namespacePath}.{moduleIdent.idText}")
        | Root(path = path) ->
            String.Format(SR.ConvertToNamespaceWithNestedModule(), dotted (List.take (path.Length - 1) path), (List.last path).idText)

    let private isCodeCommentOrSkippedState (state: FSharpTokenizerColorState) =
        match state with
        | FSharpTokenizerColorState.InitialState
        | FSharpTokenizerColorState.Token
        | FSharpTokenizerColorState.IfDefSkip
        | FSharpTokenizerColorState.EndLineThenSkip
        | FSharpTokenizerColorState.EndLineThenToken
        | FSharpTokenizerColorState.Comment
        | FSharpTokenizerColorState.SingleLineComment
        | FSharpTokenizerColorState.StringInComment
        | FSharpTokenizerColorState.VerbatimStringInComment
        | FSharpTokenizerColorState.TripleQuoteStringInComment -> true
        | _ -> false

    let private startsInsideString (state: FSharpTokenizerColorState) = not (isCodeCommentOrSkippedState state)

    let private isSkipped (state: FSharpTokenizerLexState) =
        match FSharpLineTokenizer.ColorStateOfLexState state with
        | FSharpTokenizerColorState.IfDefSkip
        | FSharpTokenizerColorState.EndLineThenSkip -> true
        | _ -> false

    let private startsWithDirective (code: ReadOnlySpan<char>) (keyword: string) =
        code.StartsWith(keyword.AsSpan(), StringComparison.Ordinal)
        && (code.Length = keyword.Length
            || Char.IsWhiteSpace code[keyword.Length]
            || code[keyword.Length] = '/')

    let private isDirectiveRecognizedWhileSkipping (line: string) =
        let code = line.AsSpan().TrimStart()

        startsWithDirective code "#if"
        || startsWithDirective code "#elif"
        || startsWithDirective code "#else"
        || startsWithDirective code "#endif"

    let private scanLine (tokenizer: FSharpSourceTokenizer) (line: string) (state: FSharpTokenizerLexState) =
        let lineTokenizer = tokenizer.CreateLineTokenizer line

        let rec loop hasCode state =
            match lineTokenizer.ScanToken state with
            | Some token, next ->
                let isTrivia =
                    match token.CharClass with
                    | FSharpTokenCharKind.WhiteSpace
                    | FSharpTokenCharKind.LineComment
                    | FSharpTokenCharKind.Comment -> true
                    | _ -> false

                loop (hasCode || not isTrivia) next
            | None, next -> struct (next, hasCode)

        loop false state

    // Only the tokenizer sees every literal and every inactive branch: the syntax tree walk skips them.
    let scanLines (sourceText: SourceText) (defines: string list) (langVersion: string) =
        let tokenizerWithDefines = FSharpSourceTokenizer(defines, None, Some langVersion)
        let tokenizerAsIfBranchTaken = FSharpSourceTokenizer([], None, Some langVersion)
        let literalLines = HashSet<int>()
        let inactiveCodeLines = HashSet<int>()
        let mutable stateWithDefines = FSharpTokenizerLexState.Initial
        let mutable stateAsIfBranchTaken = FSharpTokenizerLexState.Initial

        for line in sourceText.Lines do
            let text = line.ToString()

            if startsInsideString (FSharpLineTokenizer.ColorStateOfLexState stateWithDefines) then
                literalLines.Add line.LineNumber |> ignore

            let isInInactiveString =
                startsInsideString (FSharpLineTokenizer.ColorStateOfLexState stateAsIfBranchTaken)

            if
                isSkipped stateWithDefines
                && (isInInactiveString || not (isDirectiveRecognizedWhileSkipping text))
            then
                let struct (next, hasCode) =
                    scanLine tokenizerAsIfBranchTaken text stateAsIfBranchTaken

                if isInInactiveString then
                    literalLines.Add line.LineNumber |> ignore
                elif hasCode then
                    inactiveCodeLines.Add line.LineNumber |> ignore

                stateAsIfBranchTaken <- next
            else
                stateAsIfBranchTaken <- FSharpTokenizerLexState.Initial

            let struct (next, _) = scanLine tokenizerWithDefines text stateWithDefines
            stateWithDefines <- next

        struct (literalLines, inactiveCodeLines)

    let leadingSpaces (sourceText: SourceText) (line: TextLine) =
        let mutable position = line.Start

        while position < line.End && sourceText[position] = ' ' do
            position <- position + 1

        position - line.Start

    // Inactive code left of the module body is a sibling of the module, which the root module would take in.
    let hasInactiveSiblings (sourceText: SourceText) (inactiveCodeLines: HashSet<int>) (headerLine: int) (bodyColumn: int) =
        inactiveCodeLines
        |> Seq.exists (fun i -> i > headerLine && leadingSpaces sourceText sourceText.Lines[i] < bodyColumn)

    let lineBreakOf (sourceText: SourceText) (line: TextLine) =
        match line.EndIncludingLineBreak - line.End with
        | 0 -> Environment.NewLine
        | length -> sourceText.ToString(TextSpan(line.End, length))

    let private removedLineRangesWithBlankLinesAfter (lines: TextLineCollection) (removedLines: Set<int>) (firstLine: int) (lastLine: int) =
        let deletedLines =
            ((false, []), [ firstLine..lastLine ])
            ||> List.fold (fun (afterDeleted, deleted) i ->
                if
                    removedLines.Contains i
                    || (afterDeleted && String.IsNullOrWhiteSpace(lines[i].ToString()))
                then
                    true, i :: deleted
                else
                    false, deleted)
            |> snd

        ([], deletedLines)
        ||> List.fold (fun ranges i ->
            match ranges with
            | struct (first, last) :: rest when first = i + 1 -> struct (i, last) :: rest
            | _ -> struct (i, i) :: ranges)

    let private insertOpensBelowHeader (sourceText: SourceText) (opens: range list) (headerLine: TextLine) (lineBreak: string) =
        let openText =
            opens
            |> List.map (fun m ->
                let span = spanOf sourceText m

                sourceText.ToString(TextSpan.FromBounds(span.Start, sourceText.Lines.GetLineFromPosition(span.End).End)).TrimEnd())
            |> String.concat lineBreak

        TextChange(TextSpan(headerLine.EndIncludingLineBreak, 0), $"{lineBreak}{openText}{lineBreak}{lineBreak}")

    let changes (sourceText: SourceText) (literalLines: HashSet<int>) (indentSize: int) shape =
        let lines = sourceText.Lines

        match shape with
        | Nested(
            namespacePath = namespacePath
            namespaceIsRecursive = namespaceIsRecursive
            namespaceKeyword = namespaceKeyword
            opens = opens
            moduleIdent = moduleIdent
            moduleIsRecursive = moduleIsRecursive
            equals = equals
            bodyColumn = bodyColumn) ->
            let namespaceLine = Line.toZ namespaceKeyword.StartLine
            let headerLine = Line.toZ equals.EndLine
            let lineBreak = lineBreakOf sourceText lines[headerLine]

            let openLines =
                opens
                |> List.collect (fun m -> [ Line.toZ m.StartLine .. Line.toZ m.EndLine ])
                |> Set.ofList

            let deletedRanges =
                removedLineRangesWithBlankLinesAfter lines (openLines.Add namespaceLine) namespaceLine (headerLine - 1)

            let moduleSpan = spanOf sourceText moduleIdent.idRange
            let equalsEnd = (spanOf sourceText equals).End

            let headerEnd =
                if isBlank sourceText equalsEnd lines[headerLine].End then
                    lines[headerLine].End
                else
                    equalsEnd

            let recursive =
                if namespaceIsRecursive && not moduleIsRecursive then
                    "rec "
                else
                    ""

            let rootPath =
                $"{recursive}{textBetween sourceText namespacePath.Head (List.last namespacePath)}.{sourceText.ToString moduleSpan}"

            [
                for struct (first, last) in deletedRanges do
                    TextChange(TextSpan.FromBounds(lines[first].Start, lines[last].EndIncludingLineBreak), "")

                TextChange(TextSpan.FromBounds(moduleSpan.Start, headerEnd), rootPath)

                if not (List.isEmpty opens) then
                    insertOpensBelowHeader sourceText opens lines[headerLine] lineBreak

                for i in headerLine + 1 .. lines.Count - 1 do
                    let removed = min bodyColumn (leadingSpaces sourceText lines[i])

                    if removed > 0 && not (literalLines.Contains i) then
                        TextChange(TextSpan(lines[i].Start, removed), "")
            ]

        | Root(path, keyword, moduleRange) ->
            let lastIdent = List.last path
            let namespaceIdents = List.take (path.Length - 1) path
            let lineBreak = lineBreakOf sourceText lines[Line.toZ keyword.StartLine]
            let lastSpan = spanOf sourceText lastIdent.idRange
            let padding = String(' ', indentSize)

            [
                TextChange(
                    TextSpan(lines[Line.toZ moduleRange.StartLine].Start, 0),
                    $"namespace {textBetween sourceText path.Head (List.last namespaceIdents)}{lineBreak}{lineBreak}"
                )
                TextChange(
                    TextSpan.FromBounds((spanOf sourceText path.Head.idRange).Start, lastSpan.End),
                    $"{sourceText.ToString lastSpan} ="
                )

                for i in Line.toZ keyword.StartLine + 1 .. lines.Count - 1 do
                    if not (String.IsNullOrWhiteSpace(lines[i].ToString()) || literalLines.Contains i) then
                        TextChange(TextSpan(lines[i].Start, 0), padding)
            ]

[<ExportCodeRefactoringProvider(FSharpConstants.FSharpLanguageName, Name = "ConvertNamespaceModule"); Shared>]
type internal FSharpConvertNamespaceModuleRefactoring [<ImportingConstructor>] () =
    inherit CodeRefactoringProvider()

    static let hasSignatureFile (document: Document) =
        let signaturePath = document.FilePath + "i"

        document.Project.Documents
        |> Seq.exists (fun d -> String.Equals(d.FilePath, signaturePath, StringComparison.OrdinalIgnoreCase))

    override _.ComputeRefactoringsAsync context =
        cancellableTask {
            let document = context.Document

            if not (document.IsFSharpSignatureFile || document.IsFSharpScript) then
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let! sourceText = document.GetTextAsync cancellationToken
                let! parseResults = document.GetFSharpParseResultsAsync(nameof FSharpConvertNamespaceModuleRefactoring)

                let caretLine =
                    Line.fromZ (sourceText.Lines.GetLineFromPosition context.Span.Start).LineNumber

                match NamespaceModuleConversion.tryShape sourceText parseResults.ParseTree with
                | ValueSome shape when
                    NamespaceModuleConversion.isOnHeader caretLine shape
                    && not (hasSignatureFile document)
                    ->
                    let! attributesKeepTheirMeaning =
                        match shape with
                        | NamespaceModuleConversion.Nested(
                            namespaceKeyword = namespaceKeyword; opens = _ :: _; moduleAttributes = (_ :: _ as moduleAttributes)) ->
                            cancellableTask {
                                let! _, checkResults =
                                    document.GetFSharpParseAndCheckResultsAsync(nameof FSharpConvertNamespaceModuleRefactoring)

                                return
                                    NamespaceModuleConversion.attributesKeepMeaningAt
                                        checkResults
                                        sourceText
                                        namespaceKeyword.End
                                        moduleAttributes
                            }
                        | _ -> CancellableTask.singleton true

                    let! hasInactiveSiblings =
                        match shape, parseResults.ParseTree with
                        | NamespaceModuleConversion.Nested(equals = equals; bodyColumn = bodyColumn), ParsedInput.ImplFile file when
                            not file.Trivia.ConditionalDirectives.IsEmpty
                            ->
                            cancellableTask {
                                let! defines, langVersion =
                                    document.GetFsharpParsingOptionsAsync(nameof FSharpConvertNamespaceModuleRefactoring)

                                let struct (_, inactiveCodeLines) =
                                    NamespaceModuleConversion.scanLines sourceText defines langVersion

                                return
                                    NamespaceModuleConversion.hasInactiveSiblings
                                        sourceText
                                        inactiveCodeLines
                                        (Line.toZ equals.EndLine)
                                        bodyColumn
                            }
                        | _ -> CancellableTask.singleton false

                    if attributesKeepTheirMeaning && not hasInactiveSiblings then
                        let title = NamespaceModuleConversion.title shape

                        let changedDocument () =
                            cancellableTask {
                                let! cancellationToken = CancellableTask.getCancellationToken ()
                                let! options = document.GetOptionsAsync cancellationToken

                                let indentSize =
                                    options.GetOption(FormattingOptions.IndentationSize, FSharpConstants.FSharpLanguageName)

                                TelemetryReporter.ReportSingleEvent(
                                    TelemetryEvents.RefactoringActivated,
                                    [| "name", box (nameof FSharpConvertNamespaceModuleRefactoring) |]
                                )

                                let! defines, langVersion =
                                    document.GetFsharpParsingOptionsAsync(nameof FSharpConvertNamespaceModuleRefactoring)

                                let struct (literalLines, _) =
                                    NamespaceModuleConversion.scanLines sourceText defines langVersion

                                let changes =
                                    NamespaceModuleConversion.changes sourceText literalLines indentSize shape

                                return document.WithText(sourceText.WithChanges changes)
                            }

                        // A state machine is reused by every call of one cancellable task, so preview and apply each get their own.
                        context.RegisterRefactoring(CodeAction.Create(title, (fun ct -> changedDocument () ct), title))
                | _ -> ()
        }
        |> CancellableTask.startAsTask context.CancellationToken
