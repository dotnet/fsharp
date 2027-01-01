// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Suggestion/HandleOptionGracefullyAnalyzer.fs.
module HandleOptionGracefullyAnalyzer

open FSharp.Analyzers

let private unsafeCalls =
    set
        [
            "Microsoft.FSharp.Core.Option.get"
            "Microsoft.FSharp.Core.ValueOption.get"
            "Microsoft.FSharp.Core.FSharpOption`1.Value"
            "Microsoft.FSharp.Core.FSharpValueOption`1.Value"
        ]

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-006" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let callee = c.Node.Member
                    let entity = callee.DeclaringEntity |> Option.bind _.TryFullName
                    let qualified = $"""{defaultArg entity ""}.{callee.DisplayName}"""

                    if
                        (callee.TryFullName |> Option.exists unsafeCalls.Contains
                         || unsafeCalls.Contains qualified)
                        && c.Node.Args.Length = 1
                    then
                        c.Report "Replace unsafe option unwrapping with graceful handling of each case.")
            }
        ]
