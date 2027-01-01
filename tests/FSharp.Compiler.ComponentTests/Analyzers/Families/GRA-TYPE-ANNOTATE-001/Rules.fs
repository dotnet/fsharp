// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/TypeAnnotateStringFunctionAnalyzer.fs.
module TypeAnnotateStringFunctionAnalyzer

open FSharp.Analyzers

let private isStringFunction (node: ISyntaxNode) =
    match node with
    | :? ISynExprIdent as identifier -> Array.last (identifier.Ident.Text.Split '.') = "string"
    | :? ISynExprLongIdent as identifier -> Array.last (identifier.LongDotId.Text.Split '.') = "string"
    | _ -> false

let private hasTypeArgument (node: ISyntaxNode) =
    match node with
    | node when isStringFunction node -> Some(node.Parent |> Option.exists (fun parent -> parent :? ISynExprTypeApp))
    | :? ISynExprApp as application ->
        match application.FuncExpr with
        | functionName when isStringFunction functionName -> Some false
        | :? ISynExprTypeApp as typeApplication when isStringFunction typeApplication.Expr -> Some true
        | _ -> None
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-TYPE-ANNOTATE-001" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    if
                        c.Node.Member.TryFullName = Some "Microsoft.FSharp.Core.Operators.string"
                        && c.Node.Args.Length = 1
                    then
                        let syntax = Typed.tryParent<IFSharpFile> c.Node |> Option.map _.Syntax

                        match
                            syntax
                            |> Option.bind (Syntax.descendants >> Seq.tryFind (fun e -> e.Span = c.Span))
                            |> Option.bind hasTypeArgument
                        with
                        | Some false -> c.Report "Please annotate your type when using the `string` function."
                        | _ -> ())
            }
        ]
