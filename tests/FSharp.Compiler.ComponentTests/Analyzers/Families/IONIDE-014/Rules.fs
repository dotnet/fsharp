// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Performance/NoArgFormatStringAnalyzer.fs.
module NoArgFormatStringAnalyzer

open FSharp.Analyzers

let private replacements =
    Map
        [
            "sprintf", ("", "")
            "failwithf", ("failwith", "")
            "printf", ("stdout.Write", "")
            "printfn", ("stdout.WriteLine", "")
            "eprintf", ("stderr.Write", "")
            "eprintfn", ("stderr.WriteLine", "")
            "fprintf", ("Write", "")
            "fprintfn", ("WriteLine", "")
            "bprintf", ("Append", " |> ignore")
        ]

let rec private literal (node: ISynExpr) =
    match node with
    | :? ISynExprParen as parenthesized -> literal parenthesized.Expr
    | :? ISynExprConst as expression ->
        match expression.Constant with
        | :? ISynConstString as constant -> Some(constant.Text, node.SourceText)
        | _ -> None
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-014" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpFile>) ->
                    let functions =
                        c.Node.SymbolUses
                        |> List.choose (fun usage ->
                            match usage.Symbol with
                            | :? IFSharpMemberOrFunctionOrValue as symbol when
                                symbol.IsFunction && symbol.Assembly.SimpleName = "FSharp.Core"
                                ->
                                Some(usage.Span.EndLine, usage.Span.EndColumn)
                            | _ -> None)
                        |> Set.ofList

                    for node in Syntax.descendantsOfType<ISynExprApp> c.Node.Syntax do
                        if not node.IsInfix then
                            match literal node.ArgExpr with
                            | Some(text, source) when not ((text.Replace("%%", "")).Contains '%') ->
                                let functionNode, receiver =
                                    match node.FuncExpr with
                                    | :? ISynExprApp as application -> application.FuncExpr, Some application.ArgExpr
                                    | functionNode -> functionNode, None

                                if functions.Contains(functionNode.Span.EndLine, functionNode.Span.EndColumn) then
                                    let name =
                                        match functionNode with
                                        | :? ISynExprIdent as identifier -> Some identifier.Ident.Text
                                        | :? ISynExprLongIdent as identifier -> Some identifier.LongDotId.Text
                                        | _ -> None

                                    match name |> Option.map (fun name -> Array.last (name.Split '.')) with
                                    | Some name when replacements.ContainsKey name ->
                                        let replacement, suffix = replacements[name]
                                        let isMethod = name = "fprintf" || name = "fprintfn" || name = "bprintf"

                                        if isMethod = receiver.IsSome then
                                            let source = source.Replace("%%", "%")

                                            let newText =
                                                match receiver with
                                                | Some receiver ->
                                                    let text =
                                                        match receiver with
                                                        | :? ISynExprIdent
                                                        | :? ISynExprLongIdent
                                                        | :? ISynExprParen -> receiver.SourceText
                                                        | _ -> $"({receiver.SourceText})"

                                                    $"{text}.{replacement} {source}{suffix}"
                                                | None when replacement = "" -> source
                                                | None -> $"{replacement} {source}"

                                            Diagnostic.create
                                                node.Span
                                                "Format string has no format specifiers, the printf-style function adds parsing overhead for nothing."
                                            |> Diagnostic.withSeverity Severity.Info
                                            |> Diagnostic.withFix "Remove formatting overhead" [ { Span = node.Span; NewText = newText } ]
                                            |> c.Emit
                                    | _ -> ()
                            | _ -> ())
            }
        ]
