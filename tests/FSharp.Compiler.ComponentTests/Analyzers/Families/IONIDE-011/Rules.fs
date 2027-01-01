// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Performance/EqualsNullAnalyzer.fs.
module EqualsNullAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-011" {
                onTyped (fun (c: Context<IFSharpFile>) ->
                    let functions =
                        c.Node.SymbolUses
                        |> List.choose (fun useNode ->
                            match useNode.Symbol with
                            | :? IFSharpMemberOrFunctionOrValue as symbol when symbol.IsFunction ->
                                Some(useNode.Span.EndLine, useNode.Span.EndColumn)
                            | _ -> None)
                        |> Set.ofList

                    for node in Syntax.descendantsOfType<ISynExprApp> c.Node.Syntax do
                        match node.FuncExpr with
                        | :? ISynExprApp as func when not node.IsInfix && func.IsInfix ->
                            let op, lhs, rhs = func.FuncExpr, func.ArgExpr, node.ArgExpr

                            if
                                (op.SourceText = "=" || op.SourceText = "<>")
                                && functions.Contains(op.Span.EndLine, op.Span.EndColumn)
                            then
                                let arg =
                                    if rhs :? ISynExprNull then Some lhs
                                    elif lhs :? ISynExprNull then Some rhs
                                    else None

                                arg
                                |> Option.iter (fun arg ->
                                    let text =
                                        if arg :? ISynExprConst || arg :? ISynExprIdent then
                                            arg.SourceText
                                        else
                                            $"({arg.SourceText})"

                                    let message, replacement =
                                        if op.SourceText = "<>" then
                                            "a <> null is suboptimal, use `not (isNull a)` instead.", $"not (isNull {text})"
                                        else
                                            "`a = null` is suboptimal, use `isNull a` instead.", $"isNull {text}"

                                    Diagnostic.create node.Span message
                                    |> Diagnostic.withFix
                                        "Use isNull"
                                        [
                                            {
                                                Span = node.Span
                                                NewText = replacement
                                            }
                                        ]
                                    |> c.Emit)
                        | _ -> ())
            }
        ]
