// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/ArmOrderAnalyzer.fs.
module ArmOrderAnalyzer

open FSharp.Analyzers

let private caseName (pattern: ISynPat) =
    match pattern with
    | :? ISynPatLongIdent as identifier -> Some(Array.last (identifier.LongDotId.Text.Split '.'))
    | :? ISynPatListCons -> Some "::"
    | :? ISynPatArrayOrList as list when list.ElementPats.IsEmpty -> Some(if list.IsArray then "[||]" else "[]")
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-ARMORDER-001" {
                onSyntax (fun (c: Context<IParsedInputImplFile>) ->
                    let input = c.Node.Item

                    for node in Syntax.descendants c.Node do
                        let clauses =
                            match node with
                            | :? ISynExprMatch as matching -> matching.Clauses
                            | :? ISynExprMatchBang as matching -> matching.Clauses
                            | :? ISynExprMatchLambda as matching -> matching.MatchClauses
                            | _ -> []

                        match clauses with
                        | [ first; second ] when
                            first.WhenExpr.IsNone
                            && second.WhenExpr.IsNone
                            && first.Span.EndLine > first.Span.StartLine
                            && second.Span.EndLine = second.Span.StartLine
                            ->
                            match caseName first.Pat, caseName second.Pat with
                            | Some a, Some b when
                                a <> b
                                && not (
                                    input.ConditionalDirectives
                                    |> List.exists (fun token ->
                                        (node.Span.StartLine, node.Span.StartColumn)
                                        <= (token.Span.StartLine, token.Span.StartColumn)
                                        && (node.Span.EndLine, node.Span.EndColumn)
                                           >= (token.Span.EndLine, token.Span.EndColumn))
                                )
                                && not (
                                    input.CodeComments
                                    |> List.exists (fun token ->
                                        (first.Span.EndLine, first.Span.EndColumn)
                                        <= (token.Span.StartLine, token.Span.StartColumn)
                                        && (second.Span.StartLine, second.Span.StartColumn)
                                           >= (token.Span.EndLine, token.Span.EndColumn))
                                )
                                ->
                                Diagnostic.create
                                    second.Span
                                    $"Put the shorter arm first. `{b}` is a one liner and the arm above it is not, and the two cannot both match, so swapping them changes nothing but the reading."
                                |> c.Emit
                            | _ -> ()
                        | _ -> ())
            }
        ]
