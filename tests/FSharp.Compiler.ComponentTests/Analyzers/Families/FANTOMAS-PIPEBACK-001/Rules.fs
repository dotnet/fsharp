// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/PipeBackAnalyzer.fs.
module PipeBackAnalyzer

open FSharp.Analyzers

let private backwardPipes = set [ "op_PipeLeft"; "op_PipeLeft2"; "op_PipeLeft3" ]

let private report (c: Context<'T>) (token: SyntaxToken) =
    if backwardPipes.Contains token.Text then
        Diagnostic.create token.Span "Do not use the backward pipe operator. Parenthesise the argument instead."
        |> c.Emit

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-PIPEBACK-001" {
                severity Severity.Error
                onSyntax (fun (c: Context<ISynExprIdent>) -> report c c.Node.Ident)

                onSyntax (fun (c: Context<ISynExprLongIdent>) ->
                    report
                        c
                        {
                            Text = c.Node.LongDotId.Text
                            Span = c.Node.LongDotId.Span
                            Trivia = None
                        })
            }
        ]
