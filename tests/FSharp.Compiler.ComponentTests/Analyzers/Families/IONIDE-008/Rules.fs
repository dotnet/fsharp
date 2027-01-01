// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Performance/ListEqualsEmptyListAnalyzer.fs.
module ListEqualsEmptyListAnalyzer

open FSharp.Analyzers

let private emptyList (node: ISynExpr) =
    match node with
    | :? ISynExprArrayOrList as list -> not list.IsArray && list.Exprs.IsEmpty
    | _ -> false

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-008" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpFile>) ->
                    let functions =
                        c.Node.SymbolUses
                        |> List.choose (fun node ->
                            match node.Symbol with
                            | :? IFSharpMemberOrFunctionOrValue as symbol when symbol.IsFunction ->
                                Some(node.Span.EndLine, node.Span.EndColumn)
                            | _ -> None)
                        |> Set.ofList

                    for node in Syntax.descendantsOfType<ISynExprApp> c.Node.Syntax do
                        match node.FuncExpr with
                        | :? ISynExprApp as func when not node.IsInfix && func.IsInfix ->
                            let op, lhs, rhs = func.FuncExpr, func.ArgExpr, node.ArgExpr

                            if op.SourceText = "=" && functions.Contains(op.Span.EndLine, op.Span.EndColumn) then
                                let arg =
                                    if emptyList rhs then Some lhs
                                    elif emptyList lhs then Some rhs
                                    else None

                                arg
                                |> Option.iter (fun arg ->
                                    Diagnostic.create node.Span "list = [] is suboptimal, use List.isEmpty"
                                    |> Diagnostic.withSeverity Severity.Info
                                    |> Diagnostic.withFix
                                        "Use List.isEmpty"
                                        [
                                            {
                                                Span = node.Span
                                                NewText = $"List.isEmpty {arg.SourceText}"
                                            }
                                        ]
                                    |> c.Emit)
                        | _ -> ())
            }
        ]
