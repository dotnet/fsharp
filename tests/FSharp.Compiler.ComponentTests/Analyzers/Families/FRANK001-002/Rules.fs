// Copyright (c) 2025 Ryan Riley. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from frank-fs/frank f7ac4beefd5883922139e952bcf5990d48e1e86b, src/Frank.Analyzers/DuplicateHandlerAnalyzer.fs.
module DuplicateHandlerAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

let private methods =
    set
        [
            "GET"
            "POST"
            "PUT"
            "DELETE"
            "PATCH"
            "HEAD"
            "OPTIONS"
            "CONNECT"
            "TRACE"
        ]

let private ident (node: ISynExpr) =
    match node with
    | :? ISynExprIdent as identifier -> Some identifier.Ident.Text
    | _ -> None

let private datastarMethod (node: ISynExpr) =
    match node with
    | :? ISynExprLongIdent as identifier ->
        let parts = identifier.LongDotId.Text.Split '.'

        if parts.Length >= 2 && parts[parts.Length - 2] = "HttpMethods" then
            Some(parts[parts.Length - 1].ToUpperInvariant())
        else
            None
    | :? ISynExprIdent -> ident node |> Option.map _.ToUpperInvariant() |> Option.filter methods.Contains
    | _ -> None

let private inspect id (c: Context<ISynExpr>) =
    let contexts =
        Stack<Dictionary<string, SourceSpan> * Dictionary<string, SourceSpan>>()

    let skipped = HashSet<ISyntaxNode>()
    let entered = HashSet<ISyntaxNode>()

    let register media name span =
        if contexts.Count > 0 then
            let methods, mediaTypes = contexts.Peek()
            let entries = if media then mediaTypes else methods

            match entries.TryGetValue name with
            | true, first when id = (if media then "FRANK002" else "FRANK001") ->
                let message =
                    if media then
                        $"Media type '{name}' is already registered in this negotiate block at line {first.StartLine}. The earlier registration always wins, making this one dead code."
                    else
                        $"HTTP method '{name}' handler is already defined for this resource at line {first.StartLine}. Only one handler per HTTP method is allowed."

                Diagnostic.create span message |> c.Emit
            | true, _ -> ()
            | _ -> entries.Add(name, span)

    Syntax.visit
        (fun node ->
            if skipped.Contains node then
                false
            elif node :? ISynExprComputationExpr then
                contexts.Push(Dictionary(StringComparer.Ordinal), Dictionary(StringComparer.Ordinal))
                entered.Add node |> ignore
                true
            elif node :? ISynExprApp then
                let application = node :?> ISynExprApp

                if contexts.Count > 0 then
                    let func, arg = application.FuncExpr, application.ArgExpr

                    match ident func |> Option.map _.ToLowerInvariant() with
                    | Some name when methods.Contains(name.ToUpperInvariant()) -> register false (name.ToUpperInvariant()) node.Span
                    | Some "datastar" -> register false (datastarMethod arg |> Option.defaultValue "GET") node.Span
                    | _ when (func :? ISynExprApp) ->
                        let curried = func :?> ISynExprApp

                        match ident curried.FuncExpr with
                        | Some name when name.ToLowerInvariant() = "accepts" ->
                            match curried.ArgExpr with
                            | :? ISynExprConst as expression ->
                                match expression.Constant with
                                | :? ISynConstString as constant -> register true constant.Text node.Span
                                | _ -> ()
                            | _ -> ()
                        | Some name when name.ToLowerInvariant() = "datastar" ->
                            register false (datastarMethod curried.ArgExpr |> Option.defaultValue "GET") node.Span
                            skipped.Add func |> ignore
                        | _ -> ()
                    | _ -> ()

                true
            elif node :? ISynExpr then
                List.contains
                    node.Kind
                    [
                        SyntaxKind.SynExprSequential
                        SyntaxKind.SynExprParen
                        SyntaxKind.SynExprLambda
                        SyntaxKind.SynExprIfThenElse
                        SyntaxKind.SynExprMatch
                        SyntaxKind.SynExprLetOrUse
                        SyntaxKind.SynExprTuple
                        SyntaxKind.SynExprArrayOrList
                        SyntaxKind.SynExprRecord
                        SyntaxKind.SynExprObjExpr
                        SyntaxKind.SynExprDo
                        SyntaxKind.SynExprDoBang
                        SyntaxKind.SynExprYieldOrReturn
                        SyntaxKind.SynExprYieldOrReturnFrom
                        SyntaxKind.SynExprTryWith
                        SyntaxKind.SynExprTryFinally
                        SyntaxKind.SynExprFor
                        SyntaxKind.SynExprForEach
                        SyntaxKind.SynExprWhile
                    ]
            else
                not (node :? ISynPat))
        (fun node ->
            if entered.Contains node then
                contexts.Pop() |> ignore)
        c.Node

[<AnalyzerExport>]
let register () =
    analyzer
        [
            for id in [ "FRANK001"; "FRANK002" ] do
                rule id { onSyntax (inspect id) }
        ]
