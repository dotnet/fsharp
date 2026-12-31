// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal AnalyzerGenerator

open System
open System.IO
open System.Reflection

let private header =
    "// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.\n"
    + "// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.\n"

let filePath root (relative: string) =
    Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar))

let private normalized (text: string) =
    text.Replace("\r\n", "\n").TrimEnd() + "\n"

let generate root (assembly: Assembly) =
    let model = AnalyzerModel.load (filePath root "eng/analyzers/Policy.json") assembly

    [
        yield! AnalyzerContractsGenerator.generate model
        yield! AnalyzerHostGenerator.generate model
    ]
    |> List.map (fun (relative, text) -> relative, header + normalized text)
    |> Map.ofList

let write root (documents: Map<string, string>) =
    for KeyValue(relative, text) in documents do
        let path = filePath root relative
        Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore
        File.WriteAllText(path, text)

let verify root (documents: Map<string, string>) =
    for KeyValue(relative, actual) in documents do
        let path = filePath root relative

        if not (File.Exists path) || File.ReadAllText(path).Replace("\r\n", "\n") <> actual then
            invalidOp $"Generated output is stale: {relative}. Run AnalyzerTypedApiTests with TEST_UPDATE_BSL=1."
