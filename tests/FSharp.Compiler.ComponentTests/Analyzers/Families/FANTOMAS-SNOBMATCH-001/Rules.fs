// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/SnobMatchAnalyzer.fs.
module SnobMatchAnalyzer

open FSharp.Analyzers

let private boolean (pattern: ISynPat) =
    match pattern with
    | :? ISynPatConst as literal ->
        match literal.Constant with
        | :? ISynConstBool as constant -> Some constant.Item
        | _ -> None
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-SNOBMATCH-001" {
                onSyntax (fun (c: Context<IParsedInputImplFile>) ->
                    let directives = c.Node.Item.ConditionalDirectives

                    for node in Syntax.descendantsOfType<ISynExprMatch> c.Node do
                        match node.Clauses with
                        | [ first; second ] when first.WhenExpr.IsNone && second.WhenExpr.IsNone ->
                            let first, second = first.Pat, second.Pat

                            if
                                (match boolean first, boolean second with
                                 | Some _, None when (second :? ISynPatWild) -> true
                                 | Some a, Some b -> a <> b
                                 | _ -> false)
                                && not (
                                    directives
                                    |> List.exists (fun directive ->
                                        (node.Span.StartLine, node.Span.StartColumn)
                                        <= (directive.Span.StartLine, directive.Span.StartColumn)
                                        && (node.Span.EndLine, node.Span.EndColumn)
                                           >= (directive.Span.EndLine, directive.Span.EndColumn))
                                )
                            then
                                Diagnostic.create
                                    node.Span
                                    "Write this as an `if`. A `match` is for taking a value apart, and this one only asks whether a boolean is true, which `if ... then ... else ...` says with no pattern in sight and the scrutinee still written once."
                                |> c.Emit
                        | _ -> ())
            }
        ]
