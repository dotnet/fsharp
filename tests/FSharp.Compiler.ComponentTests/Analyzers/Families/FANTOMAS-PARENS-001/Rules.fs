// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/UnnecessaryParensAnalyzer.fs.
module UnnecessaryParensAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-PARENS-001" {
                onSyntax (fun (c: Context<IParsedInput>) ->
                    let lines = c.Node.SourceText.Split '\n'
                    let found = Dictionary<SourceSpan, string>()

                    for node in Syntax.descendants c.Node do
                        let unnecessary =
                            match node with
                            | :? ISynPatParen as pattern -> not pattern.NeedsParentheses
                            | :? ISynExprParen as expression -> expression.RightParenRange.IsSome && not expression.NeedsParentheses
                            | _ -> false

                        if unnecessary then
                            let index = node.Span.StartLine - c.Span.StartLine
                            let column = node.Span.StartColumn

                            let application =
                                index >= 0
                                && index < lines.Length
                                && column > 0
                                && column <= lines[index].Length
                                && (let preceding = lines[index][column - 1]
                                    Char.IsLetterOrDigit preceding || "_'`>)]".Contains preceding)

                            if not application then
                                found[node.Span] <-
                                    if node :? ISynExprParen then
                                        "Remove these parentheses. The expression parses the same without them. Re-indent the body if it spans more than one line."
                                    else
                                        "Remove these parentheses. The pattern parses the same without them, so `let f (x) = x` becomes `let f x = x`."

                    for KeyValue(span, message) in found |> Seq.sortBy (fun pair -> pair.Key.StartLine, pair.Key.StartColumn) do
                        Diagnostic.create span message |> c.Emit)
            }
        ]
