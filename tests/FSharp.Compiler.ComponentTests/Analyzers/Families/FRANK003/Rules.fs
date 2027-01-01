// Copyright (c) 2025 Ryan Riley. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from frank-fs/frank f7ac4beefd5883922139e952bcf5990d48e1e86b, src/Frank.Analyzers/HrefVarAnalyzer.fs and src/Frank.JsonHome/{HrefVarValidation,UriTemplate}.fs.
module HrefVarAnalyzer

open System.Text.RegularExpressions
open FSharp.Analyzers

let private named name (node: ISynExpr) =
    match node with
    | :? ISynExprIdent as identifier -> identifier.Ident.Text = name
    | _ -> false

let private stringLiteral (node: ISynExpr) =
    match node with
    | :? ISynExprConst as literal ->
        match literal.Constant with
        | :? ISynConstString as text -> Some text.Text
        | _ -> None
    | _ -> None

let rec private declarations (node: ISynExpr) =
    match node with
    | :? ISynExprApp as application ->
        match application.FuncExpr with
        | :? ISynExprApp as func when named "hrefVar" func.FuncExpr ->
            stringLiteral func.ArgExpr
            |> Option.map (fun name -> [ (name, node.Span) ])
            |> Option.defaultValue []
        | _ -> []
    | :? ISynExprSequential as sequential -> [ yield! declarations sequential.Expr1; yield! declarations sequential.Expr2 ]
    | :? ISynExprParen as parenthesized -> declarations parenthesized.Expr
    | :? ISynExprLetOrUse as binding ->
        let group = binding.Item

        [
            for binding in group.Bindings do
                yield! declarations binding.Expr
            yield! declarations group.Body
        ]
    | _ -> []

let private variables (template: string) =
    Regex.Matches(template, @"\{(?<body>[^{}]*)\}")
    |> Seq.map (fun m ->
        let body = m.Groups["body"].Value.TrimStart '*'
        let beforeDefault = (body.Split '=')[0]
        let beforeConstraint = (beforeDefault.Split ':')[0]
        beforeConstraint.TrimEnd '?')
    |> Set.ofSeq

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FRANK003" {
                severity Severity.Error

                onSyntax (fun (c: Context<ISynExpr>) ->
                    Syntax.visit
                        (fun node ->
                            let resource =
                                match node with
                                | :? ISynExprApp as application ->
                                    match application.FuncExpr, application.ArgExpr with
                                    | (:? ISynExprApp as func), (:? ISynExprComputationExpr as computation) when
                                        named "resource" func.FuncExpr
                                        ->
                                        Some(func.ArgExpr, computation.Expr)
                                    | _ -> None
                                | _ -> None

                            match resource with
                            | Some(template, body) ->
                                match stringLiteral template with
                                | Some route ->
                                    let declared = declarations body
                                    let expected, actual = variables route, declared |> List.map fst |> Set.ofList

                                    for name in Set.difference expected actual do
                                        Diagnostic.create
                                            template.Span
                                            $"Route template variable '{{{name}}}' has no matching hrefVar declaration in this resource."
                                        |> Diagnostic.withSeverity Severity.Error
                                        |> c.Emit

                                    for name in Set.difference actual expected do
                                        let span = declared |> List.find (fst >> (=) name) |> snd

                                        Diagnostic.create
                                            span
                                            $"hrefVar '{name}' does not match any variable in this resource's route template."
                                        |> Diagnostic.withSeverity Severity.Error
                                        |> c.Emit

                                    false
                                | None -> true
                            | _ ->
                                List.contains
                                    node.Kind
                                    [
                                        SyntaxKind.SynExprApp
                                        SyntaxKind.SynExprComputationExpr
                                        SyntaxKind.SynExprSequential
                                        SyntaxKind.SynExprParen
                                        SyntaxKind.SynExprLambda
                                        SyntaxKind.SynExprLetOrUse
                                        SyntaxKind.SynExprIfThenElse
                                        SyntaxKind.SynLetOrUse
                                        SyntaxKind.SynBinding
                                    ])
                        ignore
                        c.Node)
            }
        ]
