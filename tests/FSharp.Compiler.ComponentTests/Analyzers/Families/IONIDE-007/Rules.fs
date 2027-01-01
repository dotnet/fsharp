// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Suggestion/HeadConsEmptyListPatternAnalyzer.fs.
module HeadConsEmptyListPatternAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-007" {
                severity Severity.Info

                onSyntax (fun (c: Context<ISynPatListCons>) ->
                    let lhs = c.Node.LhsPat

                    match c.Node.RhsPat with
                    | :? ISynPatArrayOrList as rhs when not rhs.IsArray && rhs.ElementPats.IsEmpty ->
                        let diagnostic = Diagnostic.create c.Span "Replace `x :: _` with `[ x ]`"

                        (if lhs.Span.StartLine = lhs.Span.EndLine then
                             diagnostic
                             |> Diagnostic.withFix
                                 "Use a singleton list pattern"
                                 [
                                     {
                                         Span = c.Span
                                         NewText = $"[ {lhs.SourceText} ]"
                                     }
                                 ]
                         else
                             diagnostic)
                        |> Diagnostic.withSeverity Severity.Info
                        |> c.Emit
                    | _ -> ())
            }
        ]
