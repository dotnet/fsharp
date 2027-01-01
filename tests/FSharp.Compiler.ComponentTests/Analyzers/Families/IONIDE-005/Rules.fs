// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Suggestion/EmptyStringAnalyzer.fs.
module EmptyStringAnalyzer

open FSharp.Analyzers

let private isEmptyString (expression: IFSharpExpr) =
    match expression with
    | :? IFSharpExprConst as literal ->
        literal.Value.TryString = Some ""
        && Types.fullName literal.Type.ErasedType = Some "System.String"
    | _ -> false

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-005" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let callee = c.Node.Member
                    let args = c.Node.Args

                    if
                        callee.Assembly.SimpleName = "FSharp.Core"
                        && callee.TryFullName = Some "Microsoft.FSharp.Core.Operators.(=)"
                        && args.Length = 2
                        && List.exists isEmptyString args
                    then
                        c.Report "Test for empty strings should use the String.Length property or the String.IsNullOrEmpty method.")
            }
        ]
