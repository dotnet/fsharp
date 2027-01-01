// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Style/MixedFlowDirectionAnalyzer.fs.
module MixedFlowDirectionAnalyzer

open FSharp.Analyzers

let private forward = set [ "|>"; "||>"; "|||>"; ">>" ]
let private backward = set [ "<|"; "<||"; "<|||"; "<<" ]

let private infixFlow (node: ISyntaxNode) =
    match node with
    | :? ISynExprApp as infix when infix.IsInfix ->
        match infix.FuncExpr with
        | :? ISynExprLongIdent as op when forward.Contains op.SourceText || backward.Contains op.SourceText ->
            Some(forward.Contains op.SourceText, op.Span, infix.ArgExpr)
        | _ -> None
    | _ -> None

let private flowLink (node: ISyntaxNode) =
    match node with
    | :? ISynExprApp as application -> infixFlow application.FuncExpr
    | _ -> None

let rec private chain (e: ISyntaxNode) operators =
    match flowLink e with
    | Some(isForward, span, lhs) -> chain lhs ((isForward, span) :: operators)
    | None -> operators

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-013" {
                severity Severity.Info

                onSyntax (fun (c: Context<ISynExprApp>) ->
                    let isRoot = c.Node.Parent |> Option.bind infixFlow |> Option.isNone

                    if isRoot && (flowLink c.Node).IsSome then
                        let operators = chain c.Node []

                        if List.exists fst operators && List.exists (fst >> not) operators then
                            let first, last = snd (List.head operators), snd (List.last operators)

                            Diagnostic.create
                                { first with
                                    EndLine = last.EndLine
                                    EndColumn = last.EndColumn
                                }
                                "This expression mixes forward flow operators (|>, ||>, |||>, >>) with backward flow operators (<|, <||, <|||, <<). Use a single direction, or bind an intermediate value with let."
                            |> c.Emit)
            }
        ]
