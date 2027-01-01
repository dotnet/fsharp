// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/KeepIndentAnalyzer.fs.
module KeepIndentAnalyzer

open FSharp.Analyzers

let rec private bodyHead (node: ISynExpr) =
    match node with
    | :? ISynExprApp as application ->
        match application.FuncExpr with
        | :? ISynExprApp as infix when infix.IsInfix -> bodyHead infix.ArgExpr
        | _ -> node
    | _ -> node

let private blockBody node =
    List.contains
        (bodyHead node).Kind
        [
            SyntaxKind.SynExprSequential
            SyntaxKind.SynExprLetOrUse
            SyntaxKind.SynExprMatch
            SyntaxKind.SynExprMatchBang
            SyntaxKind.SynExprMatchLambda
            SyntaxKind.SynExprIfThenElse
            SyntaxKind.SynExprArrayOrList
            SyntaxKind.SynExprArrayOrListComputed
            SyntaxKind.SynExprRecord
            SyntaxKind.SynExprAnonRecd
            SyntaxKind.SynExprComputationExpr
            SyntaxKind.SynExprObjExpr
        ]

let rec private ifChain (node: ISynExprIfThenElse) =
    let first = node.ThenExpr

    match node.ElseExpr with
    | Some(:? ISynExprIfThenElse as second) when second.IsElif ->
        let branches, final = ifChain second
        first :: branches, final
    | Some second -> [ first ], node.ElseKeyword |> Option.map (fun keyword -> second, keyword)
    | None -> [ first ], None

let private lastArmCandidate (clauses: ISynMatchClause list) =
    match List.tryLast clauses with
    | Some clause when clause.WhenExpr.IsNone ->
        let body = clause.ResultExpr

        match clause.ArrowRange with
        | Some arrow when
            body.Span.StartLine > arrow.EndLine
            && (clauses
                |> List.take (clauses.Length - 1)
                |> List.forall (fun clause -> clause.Span.StartLine = clause.Span.EndLine))
            ->
            let column =
                clause.BarRange
                |> Option.map _.StartColumn
                |> Option.defaultValue clause.Pat.Span.StartColumn

            Some(column, body)
        | _ -> None
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-KEEPINDENT-001" {
                onSyntax (fun (c: Context<IParsedInputImplFile>) ->
                    let nodes = Syntax.descendants c.Node |> Seq.toList

                    let directives = c.Node.Item.ConditionalDirectives

                    let lines = c.Node.SourceText.Split '\n'

                    let bindingBodies =
                        nodes
                        |> Seq.choose (function
                            | :? ISynBinding as binding ->
                                match binding.Expr with
                                | :? ISynExprTyped as annotated -> Some annotated.Expr
                                | body -> Some body
                            | _ -> None)
                        |> Seq.map _.Span
                        |> Set.ofSeq

                    for node in nodes do
                        let candidate =
                            match node with
                            | :? ISynExprMatch as matching -> lastArmCandidate matching.Clauses
                            | :? ISynExprMatchBang as matching -> lastArmCandidate matching.Clauses
                            | :? ISynExprMatchLambda as matching -> lastArmCandidate matching.MatchClauses
                            | :? ISynExprIfThenElse as conditional when not conditional.IsElif ->
                                match ifChain conditional with
                                | branches, Some(body, keyword) when
                                    (branches
                                     |> List.forall (fun branch -> branch.Span.StartLine = branch.Span.EndLine))
                                    && body.Span.StartLine > keyword.EndLine
                                    ->
                                    Some(keyword.StartColumn, body)
                                | _ -> None
                            | _ -> None

                        match candidate with
                        | Some(column, body) when
                            body.Span.EndLine > body.Span.StartLine
                            && body.Span.StartColumn > column
                            && (bindingBodies.Contains node.Span || blockBody body)
                            && not (
                                directives
                                |> List.exists (fun directive ->
                                    (node.Span.StartLine, node.Span.StartColumn)
                                    <= (directive.Span.StartLine, directive.Span.StartColumn)
                                    && (node.Span.EndLine, node.Span.EndColumn)
                                       >= (directive.Span.EndLine, directive.Span.EndColumn))
                            )
                            ->
                            let followed =
                                lines
                                |> Seq.skip (min lines.Length (node.Span.EndLine - c.Span.StartLine + 1))
                                |> Seq.tryFind (fun line -> line.TrimStart() <> "")
                                |> Option.exists (fun line -> line.Length - line.TrimStart().Length >= column)

                            if not followed then
                                Diagnostic.create
                                    body.Span
                                    "Keep the indentation of this expression in its last branch. Every branch above it is a one liner, its own body is a block or the expression is all its binding is made of, and nothing follows the expression in this block, so the body can start in the column of the `|` or the `else` rather than a level in. `fsharp_experimental_keep_indent_in_branch` keeps it there, but only once it is written that way."
                                |> c.Emit
                        | _ -> ())
            }
        ]
