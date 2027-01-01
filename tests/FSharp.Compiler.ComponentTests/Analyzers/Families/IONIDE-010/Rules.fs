// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Performance/CombinePipedModuleFunctionsAnalyzer.fs.
module CombinePipedModuleFunctionsAnalyzer

open System.Collections.Generic
open FSharp.Analyzers

let rec private chain (node: ISyntaxNode) =
    match node with
    | :? ISynExprApp as application ->
        match application.FuncExpr with
        | :? ISynExprApp as infix when infix.IsInfix && infix.FuncExpr.SourceText = "|>" ->
            [ yield! chain infix.ArgExpr; yield application.ArgExpr :> ISyntaxNode ]
        | _ -> [ node ]
    | _ -> [ node ]

let private moduleFunction (node: ISyntaxNode) =
    match node with
    | :? ISynExprApp as application ->
        match application.FuncExpr with
        | :? ISynExprLongIdent as identifier ->
            let name = identifier.LongDotId

            match name.Text.Split '.' with
            | [| collection; functionName |] when
                List.contains collection [ "List"; "Array"; "Seq"; "Set" ]
                && List.contains functionName [ "map"; "filter" ]
                ->
                Some(
                    collection,
                    functionName,
                    { name.Span with
                        EndColumn = name.Span.StartColumn + collection.Length
                    }
                )
            | _ -> None
        | _ -> None
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-010" {
                severity Severity.Info

                onSyntax (fun (c: Context<IParsedInputImplFile>) ->
                    let seen = HashSet<SourceSpan>()

                    for node in Syntax.descendants c.Node do
                        let rec pairs nodes =
                            match nodes with
                            | first :: second :: rest ->
                                match moduleFunction first, moduleFunction second with
                                | Some(collection, f, a), Some(other, g, b) when collection = other ->
                                    let span =
                                        { a with
                                            EndLine = b.EndLine
                                            EndColumn = b.EndColumn
                                        }

                                    if seen.Add span then
                                        let text =
                                            if f = g then
                                                $"{collection}.{f} is being piped into {collection}.{f}, these can be combined into a single {collection}.{f}"
                                            else
                                                $"{collection}.{f} |> {collection}.{g} can be combined into {collection}.choose"

                                        Diagnostic.create span text |> Diagnostic.withSeverity Severity.Info |> c.Emit

                                    pairs rest
                                | _ -> pairs (second :: rest)
                            | _ -> ()

                        pairs (chain node))
            }
        ]
