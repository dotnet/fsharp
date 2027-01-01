// Copyright (c) Alfonso García-Caro and contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fable-compiler/Fable ff71a8c7c87a5333ca0320a083a46c2fb7302029, src/Fable.Analyzers/StdOutAnalyzer.fs.
module StdOutAnalyzer

open FSharp.Analyzers

let private namesToAvoid =
    set
        [
            "System.Console.Write"
            "System.Console.WriteLine"
            "System.Console.WriteAsync"
            "System.Console.WriteLineAsync"
            "Microsoft.FSharp.Core.ExtraTopLevelOperators.printf"
            "Microsoft.FSharp.Core.ExtraTopLevelOperators.printfn"
        ]

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FABLE_001" {
                severity Severity.Error

                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let callee = c.Node.Member

                    match callee.DeclaringEntity |> Option.bind _.TryFullName, callee.DisplayName with
                    | Some entity, name when namesToAvoid.Contains $"{entity}.{name}" ->
                        c.Report
                            $"Writing to the standard output from this location should absolutely be avoided. Replace `{name}` with an ILogger call."
                    | _ -> ())
            }
        ]
