// Copyright (c) 2014-2026 FSharpLint contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/FSharpLint d2607f5c68fe0e8c0366e815692cb8d314e254a3, src/FSharpLint.Core/Rules/Smells/UsedUnderscorePrefixedElements.fs.
module UsedUnderscorePrefixedElements

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FL0082" {
                onTyped (fun (c: Context<IFSharpSymbolUse>) ->
                    match c.Node.Symbol with
                    | :? IFSharpMemberOrFunctionOrValue as symbol when not c.Node.IsFromDefinition ->
                        match symbol.TryFullName with
                        | Some name when
                            name.StartsWith("_", System.StringComparison.Ordinal)
                            && name <> "_"
                            && not symbol.IsCompilerGenerated
                            ->
                            c.Report "Avoid using underscore-prefixed elements for the elements that are being used in the code."
                        | _ -> ()
                    | _ -> ())
            }
        ]
