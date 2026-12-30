// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Composition

open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor.Telemetry

open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTreeOps
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text

open CancellableTasks

[<RequireQualifiedAccess>]
module private DotLambdaConversion =

    [<NoComparison; NoEquality>]
    type Conversion =
        {
            Title: string
            Direction: string
            Change: TextChange
        }

    let hasName (name: string) (ident: Ident) =
        String.Equals(ident.idText, name, StringComparison.Ordinal)

    let rec identifiersIn (body: SynExpr) =
        ([], [ SyntaxNode.SynExpr body ])
        ||> SyntaxNodes.fold (fun identifiers _ node ->
            match node with
            // The walker does not visit the operands of `?`. A bare name after it is a member name, not a use.
            | SyntaxNode.SynExpr(SynExpr.Dynamic(funcExpr = func; argExpr = SynExpr.Ident _)) -> identifiersIn func @ identifiers
            | SyntaxNode.SynExpr(SynExpr.Dynamic(funcExpr = func; argExpr = arg)) -> identifiersIn func @ identifiersIn arg @ identifiers
            | SyntaxNode.SynExpr(SynExpr.Ident ident)
            | SyntaxNode.SynExpr(SynExpr.LongIdent(longDotId = SynLongIdent(id = ident :: _)))
            | SyntaxNode.SynExpr(SynExpr.LongIdentSet(longDotId = SynLongIdent(id = ident :: _)))
            | SyntaxNode.SynExpr(SynExpr.NamedIndexedPropertySet(longDotId = SynLongIdent(id = ident :: _)))
            | SyntaxNode.SynPat(SynPat.Named(ident = SynIdent(ident, _))) -> ident :: identifiers
            | _ -> identifiers)

    let parameterNameFor (body: SynExpr) =
        let used = identifiersIn body

        Seq.initInfinite (fun i -> if i = 0 then "x" else $"x{i}")
        |> Seq.find (fun name -> not (List.exists (hasName name) used))

    let canBeCapturedByGeneratedArgument (ident: Ident) =
        let prefix = "_arg"
        let name = ident.idText

        let rec isDigitsFrom i =
            i = name.Length || (Char.IsDigit name[i] && isDigitsFrom (i + 1))

        name.Length > prefix.Length
        && name.StartsWith(prefix, StringComparison.Ordinal)
        && isDigitsFrom prefix.Length

    let hasCommentIn (comments: CommentTrivia list) (m: range) =
        comments
        |> List.exists (fun (CommentTrivia.LineComment comment | CommentTrivia.BlockComment comment) -> Range.rangeContainsRange m comment)

    // A name in an inactive branch is bound again by the parameter this conversion introduces or removes.
    let hasConditionalDirectiveIn (directives: ConditionalDirectiveTrivia list) (m: range) =
        directives
        |> List.exists (function
            | ConditionalDirectiveTrivia.If(range = directive)
            | ConditionalDirectiveTrivia.Elif(range = directive)
            | ConditionalDirectiveTrivia.Else(range = directive)
            | ConditionalDirectiveTrivia.EndIf(range = directive) -> Range.rangeContainsRange m directive)

    let rec lastOffsideSensitiveLine (expr: SynExpr) =
        match expr with
        | SynExpr.App(flag = ExprAtomicFlag.Atomic; funcExpr = func) -> lastOffsideSensitiveLine func
        | SynExpr.DotGet(longDotId = longDotId) -> longDotId.Range.EndLine
        | SynExpr.DotIndexedGet(dotRange = dot) -> dot.EndLine
        | _ -> expr.Range.EndLine

    let isInQuotation (path: SyntaxVisitorPath) =
        path
        |> List.exists (function
            | SyntaxNode.SynExpr(SynExpr.Quote _) -> true
            | _ -> false)

    let rec isAppliedDirectly (expr: SynExpr) (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynExpr(SynExpr.Paren _ as paren) :: outer -> isAppliedDirectly paren outer
        | SyntaxNode.SynExpr(SynExpr.App(funcExpr = func)) :: _ -> obj.ReferenceEquals(func, expr)
        | _ -> false

    let isBlankBetween (sourceText: SourceText) start finish =
        start <= finish
        && String.IsNullOrWhiteSpace(sourceText.ToString(TextSpan.FromBounds(start, finish)))

    [<return: Struct>]
    let (|SoleParenthesizedLambdaArgument|_|) (sourceText: SourceText) (lambda: SynExpr) (lambdaSpan: TextSpan) (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynExpr(SynExpr.Paren(expr = inner; leftParenRange = leftParen; rightParenRange = Some rightParen; range = parenRange) as paren) :: SyntaxNode.SynExpr(SynExpr.App(
            flag = ExprAtomicFlag.NonAtomic; isInfix = false; argExpr = arg)) :: _ when
            obj.ReferenceEquals(inner, lambda)
            && obj.ReferenceEquals(arg, paren)
            && isBlankBetween sourceText (RoslynHelpers.FSharpRangeToTextSpan(sourceText, leftParen)).End lambdaSpan.Start
            && isBlankBetween sourceText lambdaSpan.End (RoslynHelpers.FSharpRangeToTextSpan(sourceText, rightParen)).Start
            ->
            ValueSome(RoslynHelpers.FSharpRangeToTextSpan(sourceText, parenRange))
        | _ -> ValueNone

    let toShorthand (sourceText: SourceText) (path: SyntaxVisitorPath) (lambda: SynExpr) (root: Ident) =
        let lambdaSpan = RoslynHelpers.FSharpRangeToTextSpan(sourceText, lambda.Range)
        let rootEnd = RoslynHelpers.FSharpRangeToTextSpan(sourceText, root.idRange).End

        match path with
        | SoleParenthesizedLambdaArgument sourceText lambda lambdaSpan parenSpan ->
            let chain = sourceText.ToString(TextSpan.FromBounds(rootEnd, lambdaSpan.End))
            TextChange(parenSpan, $"_{chain}")
        | _ -> TextChange(TextSpan.FromBounds(lambdaSpan.Start, rootEnd), "_")

    let toLambda (sourceText: SourceText) (path: SyntaxVisitorPath) (body: SynExpr) (range: range) (trivia: SynExprDotLambdaTrivia) =
        let name = parameterNameFor body
        let lambda = $"fun {name} -> {name}"

        let underscore =
            RoslynHelpers.FSharpRangeToTextSpan(sourceText, trivia.UnderscoreRange)

        match path with
        | SyntaxNode.SynExpr(SynExpr.Paren _) :: _
        | SyntaxNode.SynBinding _ :: _ -> TextChange(underscore, lambda)
        | _ ->
            let span = RoslynHelpers.FSharpRangeToTextSpan(sourceText, range)
            let chain = sourceText.ToString(TextSpan.FromBounds(underscore.End, span.End))
            TextChange(span, $"({lambda}{chain})")

    let tryFind (sourceText: SourceText) (position: pos) (parseTree: ParsedInput) =
        let struct (comments, directives) =
            match parseTree with
            | ParsedInput.ImplFile file -> struct (file.Trivia.CodeComments, file.Trivia.ConditionalDirectives)
            | ParsedInput.SigFile file -> struct (file.Trivia.CodeComments, file.Trivia.ConditionalDirectives)

        (position, parseTree)
        ||> ParsedInput.tryPickLast (fun path node ->
            match node with
            | SyntaxNode.SynExpr(SynExpr.Lambda(
                fromMethod = false
                parsedData = Some([ SynPat.Named(ident = SynIdent(parameter, _); isThisVal = false; accessibility = None) ], body)) as lambda) when
                not (isInQuotation path)
                && not (isAppliedDirectly lambda path)
                && not (hasConditionalDirectiveIn directives lambda.Range)
                ->
                let identifiers = identifiersIn body

                match tryPopUnaryArg body with
                | ValueSome(struct (root, _)) when
                    hasName parameter.idText root
                    && (identifiers |> List.filter (hasName parameter.idText) |> List.length) = 1
                    && not (List.exists canBeCapturedByGeneratedArgument identifiers)
                    && not (hasCommentIn comments (Range.withEnd root.idRange.End lambda.Range))
                    && lastOffsideSensitiveLine body = root.idRange.StartLine
                    ->
                    Some
                        {
                            Title = SR.ConvertToShorthandLambda()
                            Direction = "shorthand"
                            Change = toShorthand sourceText path lambda root
                        }
                | _ -> None

            | SyntaxNode.SynExpr(SynExpr.DotLambda(expr = body; range = range; trivia = trivia)) when
                not body.IsArbExprAndThusAlreadyReportedError
                && not (isInQuotation path)
                && lastOffsideSensitiveLine body = range.StartLine
                && not (hasConditionalDirectiveIn directives range)
                ->
                Some
                    {
                        Title = SR.ConvertToFunLambda()
                        Direction = "lambda"
                        Change = toLambda sourceText path body range trivia
                    }

            | _ -> None)

[<ExportCodeRefactoringProvider(FSharpConstants.FSharpLanguageName, Name = "ConvertDotLambda"); Shared>]
type internal FSharpConvertDotLambdaRefactoring [<ImportingConstructor>] () =
    inherit CodeRefactoringProvider()

    override _.ComputeRefactoringsAsync context =
        cancellableTask {
            let document = context.Document

            if not document.IsFSharpSignatureFile then
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let! sourceText = document.GetTextAsync cancellationToken

                let! parseResults = document.GetFSharpParseResultsAsync(nameof FSharpConvertDotLambdaRefactoring)

                let caret = sourceText.Lines.GetLinePosition context.Span.Start
                let position = Position.fromZ caret.Line caret.Character

                match DotLambdaConversion.tryFind sourceText position parseResults.ParseTree with
                | Some conversion ->
                    let changedDocument =
                        cancellableTask {
                            TelemetryReporter.ReportSingleEvent(
                                TelemetryEvents.RefactoringActivated,
                                [|
                                    "name", box (nameof FSharpConvertDotLambdaRefactoring)
                                    "direction", box conversion.Direction
                                |]
                            )

                            return document.WithText(sourceText.WithChanges conversion.Change)
                        }

                    context.RegisterRefactoring(CodeAction.Create(conversion.Title, changedDocument, conversion.Title))
                | None -> ()
        }
        |> CancellableTask.startAsTask context.CancellationToken
