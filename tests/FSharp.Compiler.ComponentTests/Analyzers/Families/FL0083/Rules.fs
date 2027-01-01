// Copyright (c) 2014-2026 FSharpLint contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/FSharpLint d2607f5c68fe0e8c0366e815692cb8d314e254a3, src/FSharpLint.Core/Rules/Conventions/UnneededRecKeyword.fs.
module UnneededRecKeyword

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FL0083" {
                onTyped (fun (c: Context<IFSharpFile>) ->
                    let usages = c.Node.SymbolUses

                    for declaration in Syntax.descendantsOfType<ISynModuleDeclLet> c.Node.Syntax do
                        if declaration.IsRecursive then
                            let functions =
                                declaration.Bindings
                                |> List.choose (fun binding ->
                                    match binding.HeadPat with
                                    | :? ISynPatLongIdent as pattern when not (pattern.LongDotId.Text.Contains '.') ->
                                        Some(pattern.LongDotId, pattern.Span, binding.Expr.Span)
                                    | _ -> None)

                            for token, span, _ in functions do
                                if
                                    functions
                                    |> List.exists (fun (_, _, body) ->
                                        usages
                                        |> List.exists (fun usage ->
                                            (body.StartLine, body.StartColumn)
                                            <= (usage.Span.StartLine, usage.Span.StartColumn)
                                            && (body.EndLine, body.EndColumn) >= (usage.Span.EndLine, usage.Span.EndColumn)
                                            && usage.Symbol.DisplayName = token.Text))
                                    |> not
                                then
                                    Diagnostic.create
                                        span
                                        $"The '{token.Text}' function has a \"rec\" keyword, but it is not really recursive, consider removing it."
                                    |> c.Emit)
            }
        ]
