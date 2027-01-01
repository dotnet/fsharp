// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/BranchOrderAnalyzer.fs.
module BranchOrderAnalyzer

open FSharp.Analyzers

let rec private joinsBoolean (node: ISyntaxNode) =
    match node with
    | :? ISynExprApp -> node.Children |> List.exists joinsBoolean
    | :? ISynExprLongIdent as identifier ->
        let name = Array.last (identifier.LongDotId.Text.Split '.')
        name = "op_BooleanAnd" || name = "op_BooleanOr"
    | _ -> false

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-BRANCHORDER-001" {
                onSyntax (fun (c: Context<IParsedInputImplFile>) ->
                    let directives = c.Node.Item.ConditionalDirectives

                    for node in Syntax.descendantsOfType<ISynExprIfThenElse> c.Node do
                        if not node.IsElif then
                            let condition, first = node.IfExpr, node.ThenExpr

                            match node.ElseExpr with
                            | Some second when
                                not (second :? ISynExprIfThenElse)
                                && first.Span.EndLine > first.Span.StartLine
                                && second.Span.EndLine = second.Span.StartLine
                                && not (joinsBoolean condition)
                                && not (
                                    directives
                                    |> List.exists (fun directive ->
                                        (node.Span.StartLine, node.Span.StartColumn)
                                        <= (directive.Span.StartLine, directive.Span.StartColumn)
                                        && (node.Span.EndLine, node.Span.EndColumn)
                                           >= (directive.Span.EndLine, directive.Span.EndColumn))
                                )
                                ->
                                Diagnostic.create
                                    second.Span
                                    "Put the shorter branch first. This `else` is a one liner and the `then` above it is not, so negating the condition and swapping the two changes nothing but the reading, and leaves the branch that carries on last where `FANTOMAS-KEEPINDENT-001` can reach it."
                                |> c.Emit
                            | _ -> ())
            }
        ]
