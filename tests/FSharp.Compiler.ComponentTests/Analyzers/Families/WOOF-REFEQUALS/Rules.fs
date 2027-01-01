// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/ReferenceEqualsAnalyzer.fs.
module ReferenceEqualsAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-REFEQUALS" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    if c.Node.Member.TryFullName = Some "System.Object.ReferenceEquals" then
                        c.Report(
                            "Object.ReferenceEquals should be avoided. "
                            + "It silently does the wrong thing on value types, and lacks type safety - "
                            + "it's too easy to accidentally compare objects of different types. "
                            + "Use a type-safe wrapper like 'let referenceEquals<'a when 'a : not struct> (x : 'a) (y : 'a) : bool = ...' instead."
                        ))
            }
        ]
