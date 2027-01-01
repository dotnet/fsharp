// Copyright (c) 2014-2026 FSharpLint contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/FSharpLint d2607f5c68fe0e8c0366e815692cb8d314e254a3, src/FSharpLint.Core/Rules/Conventions/DisallowShadowing.fs.
module DisallowShadowing

open FSharp.Analyzers

let private contains (outer: SourceSpan) (inner: SourceSpan) =
    (outer.StartLine, outer.StartColumn) <= (inner.StartLine, inner.StartColumn)
    && (outer.EndLine, outer.EndColumn) >= (inner.EndLine, inner.EndColumn)

let private scope (pattern: ISyntaxNode) =
    Syntax.ancestors pattern
    |> Seq.tryPick (fun node ->
        match node with
        | :? ISynExprLambda
        | :? ISynExprLetOrUse
        | :? ISynModuleDeclNestedModule
        | :? ISynModuleOrNamespace
        | :? ISynTypeDefn -> Some node.Span
        | :? ISynMatchClause as clause when contains clause.Pat.Span pattern.Span -> Some node.Span
        | :? ISynBinding as binding when
            (binding.HeadPat :? ISynPatLongIdent)
            && contains binding.HeadPat.Span pattern.Span
            ->
            Some
                { node.Span with
                    EndLine = binding.Expr.Span.EndLine
                    EndColumn = binding.Expr.Span.EndColumn
                }
        | _ -> None)

let private alternativePattern (first: ISyntaxNode) (second: ISyntaxNode) =
    Syntax.ancestors first
    |> Seq.exists (function
        | :? ISynPatOr as alternatives ->
            contains alternatives.LhsPat.Span first.Span
            && contains alternatives.RhsPat.Span second.Span
        | _ -> false)

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FL0092" {
                onTyped (fun (c: Context<IFSharpFile>) ->
                    let usages = c.Node.SymbolUses

                    let definitions =
                        Syntax.descendants c.Node.Syntax
                        |> Seq.choose (fun node ->
                            (match node with
                             | :? ISynPatNamed as pattern -> Some pattern.Ident
                             | :? ISynSimplePatId as pattern -> Some pattern.Ident
                             | _ -> None)
                            |> Option.filter (fun token -> not (token.Text.StartsWith '_'))
                            |> Option.filter (fun token ->
                                usages
                                |> List.exists (fun usage ->
                                    usage.Span = token.Span
                                    && usage.IsFromDefinition
                                    && usage.Symbol.DisplayName = token.Text))
                            |> Option.map (fun token -> token, node))
                        |> Seq.distinctBy (fun (token, _) -> token.Span)
                        |> Seq.sortBy (fun (token, _) -> token.Span.StartLine, token.Span.StartColumn)
                        |> Seq.toList

                    for current, node in definitions do
                        let shadowed =
                            definitions
                            |> List.exists (fun (previous, previousNode) ->
                                previous.Text = current.Text
                                && (previous.Span.StartLine, previous.Span.StartColumn) < (current.Span.StartLine,
                                                                                           current.Span.StartColumn)
                                && scope previousNode |> Option.exists (fun span -> contains span current.Span)
                                && not (alternativePattern previousNode node))

                        if shadowed then
                            Diagnostic.create
                                current.Span
                                "Rename variable or parameter so that it doesn't shadow another one with the same name."
                            |> c.Emit)
            }
        ]
