// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Suggestion/UnnamedDiscriminatedUnionFieldAnalyzer.fs.
module UnnamedDiscriminatedUnionFieldAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-004" {
                severity Severity.Info

                onSyntax (fun (c: Context<ISynUnionCase>) ->
                    match c.Node.CaseType with
                    | SynUnionCaseKind.Fields kind ->
                        match kind.Fields with
                        | [ _ ] -> ()
                        | fields ->
                            for field in fields do
                                if field.IdOpt.IsNone then
                                    Diagnostic.create field.Span "Field inside union case is not named!" |> c.Emit
                    | _ -> ())
            }
        ]
