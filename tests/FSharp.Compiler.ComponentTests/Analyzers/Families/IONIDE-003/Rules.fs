// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Suggestion/IgnoreFunctionAnalyzer.fs.
module IgnoreFunctionAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-003" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let isIgnore =
                        c.Node.Member.TryFullName = Some "Microsoft.FSharp.Core.Operators.ignore"

                    match c.Node.Args with
                    | [ argument ] when isIgnore && argument.Type.IsFunctionType ->
                        c.Report "A function is being ignored. Did you mean to execute this?"
                    | _ -> ())
            }
        ]
