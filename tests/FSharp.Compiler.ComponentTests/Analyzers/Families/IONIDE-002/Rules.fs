// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Style/PostfixGenericsAnalyzer.fs.
module PostfixGenericsAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-002" {
                severity Severity.Info

                onSyntax (fun (c: Context<ISynType>) ->
                    let name =
                        match c.Node with
                        | :? ISynTypeArray -> Some "array"
                        | :? ISynTypeApp as application when not application.IsPostfix ->
                            match application.TypeName with
                            | :? ISynTypeLongIdent as identifier -> Some identifier.LongDotId.Text
                            | _ -> None
                        | _ -> None

                    match name with
                    | Some "array" -> c.Report "Prefer postfix syntax for arrays."
                    | Some "seq" -> c.Report "Prefer postfix syntax for sequences."
                    | Some "list" -> c.Report "Prefer postfix syntax for lists."
                    | Some "option" -> c.Report "Prefer postfix syntax for options."
                    | Some "voption" -> c.Report "Prefer postfix syntax for value options."
                    | Some("ref" | "Ref") -> c.Report "Prefer postfix syntax for reference cells."
                    | _ -> ())
            }
        ]
