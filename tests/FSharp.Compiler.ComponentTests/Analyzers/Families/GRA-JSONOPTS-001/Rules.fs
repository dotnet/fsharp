// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/JsonSerializerOptionsAnalyzer.fs.
module JsonSerializerOptionsAnalyzer

open FSharp.Analyzers

let private names =
    set
        [
            "Deserialize"
            "DeserializeAsync"
            "DeserializeAsyncEnumerable"
            "Serialize"
            "SerializeAsync"
            "SerializeToDocument"
            "SerializeToElement"
            "SerializeToNode"
            "SerializeToUtf8Bytes"
        ]

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-JSONOPTS-001" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let memberSymbol = c.Node.Member

                    if
                        memberSymbol.Assembly.SimpleName = "System.Text.Json"
                        && names.Contains memberSymbol.DisplayName
                        && (memberSymbol.DeclaringEntity |> Option.bind _.TryFullName) = Some "System.Text.Json.JsonSerializer"
                    then
                        if
                            c.Node.Args
                            |> List.exists (function
                                | :? IFSharpExprNewObject as creation ->
                                    creation.Constructor.Assembly.SimpleName = "System.Text.Json"
                                    && creation.Constructor.TryFullName = Some "System.Text.Json.JsonSerializerOptions"
                                | _ -> false)
                        then
                            c.Report "JsonSerializerOptions instances should be cached.")
            }
        ]
