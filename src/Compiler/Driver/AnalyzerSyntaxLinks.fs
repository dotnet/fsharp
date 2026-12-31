// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Compiler.AnalyzerSyntaxLinks

open System
open System.Collections.Generic
open FSharp.Analyzers

type LinkKind =
    | Expression
    | Binding
    | Entity
    | Other

let contains (outer: SourceSpan) (inner: SourceSpan) =
    String.Equals(outer.FileName, inner.FileName, StringComparison.Ordinal)
    && (outer.StartLine < inner.StartLine
        || outer.StartLine = inner.StartLine && outer.StartColumn <= inner.StartColumn)
    && (outer.EndLine > inner.EndLine
        || outer.EndLine = inner.EndLine && outer.EndColumn >= inner.EndColumn)

let private matches kind (node: ISyntaxNode) =
    match kind with
    | Expression -> node :? ISynExpr
    | Binding -> node :? ISynBinding || node :? ISynValSig
    | Entity ->
        node :? ISynTypeDefn
        || node :? ISynTypeDefnSig
        || node :? ISynModuleOrNamespace
        || node :? ISynModuleOrNamespaceSig
        || node :? ISynModuleDeclNestedModule
    | Other -> true

type Index(root: ISyntaxNode) =
    let nodes =
        [|
            yield struct (root.Span, root)
            for node in Syntax.descendants root do
                yield struct (node.Span, node)
        |]

    let exact = Dictionary<SourceSpan, ResizeArray<ISyntaxNode>>()
    let queries = Dictionary<struct (SourceSpan * LinkKind), ISyntaxNode option>()

    do
        for struct (span, node) in nodes do
            match exact.TryGetValue span with
            | true, entries -> entries.Add node
            | _ -> exact[span] <- ResizeArray [ node ]

    member _.NameOfOperands(operators: SourceSpan list) =
        let rec isOperator (node: ISynExpr) =
            match node with
            | :? ISynExprParen as paren -> isOperator paren.Expr
            | :? ISynExprIdent
            | :? ISynExprLongIdent ->
                operators
                |> List.exists (fun span -> contains node.Span span || contains span node.Span)
            | _ -> false

        [
            for struct (_, node) in nodes do
                match node with
                | :? ISynExprApp as app when isOperator app.FuncExpr -> yield app.ArgExpr.Span
                | :? ISynExprTypeApp as app when isOperator app.Expr ->
                    for argument in app.TypeArgs do
                        yield argument.Span
                | _ -> ()
        ]

    member _.Find(span: SourceSpan, kind: LinkKind) =
        lock queries (fun () ->
            let key = struct (span, kind)

            match queries.TryGetValue key with
            | true, found -> found
            | _ ->
                let direct =
                    match exact.TryGetValue span with
                    | true, entries -> entries |> Seq.tryFind (matches kind)
                    | _ -> None

                let found =
                    match direct with
                    | Some _ -> direct
                    | None when span.StartLine > 0 ->
                        let mutable best = None

                        for struct (candidate, node) in nodes do
                            if contains candidate span && matches kind node then
                                match best with
                                | Some(previous, _) when not (contains previous candidate) -> ()
                                | _ -> best <- Some(candidate, node)

                        best |> Option.map snd
                    | None -> None

                queries[key] <- found
                found)
