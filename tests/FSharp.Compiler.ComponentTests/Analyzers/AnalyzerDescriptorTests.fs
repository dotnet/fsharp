// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module Analyzers.AnalyzerDescriptorTests

open System
open System.IO
open Xunit
open FSharp.Compiler.Text
open FSharp.Test
open FSharp.Test.Compiler

let private analyzer =
    lazy
        (compileAnalyzerModule
            "DescriptorAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer [ rule "META0001" {
        title "Metadata title"
        category "Naming"
        description "Long rule description"
        helpLink "https://example.test/META0001"
        onSyntax (fun (c: Context<ISynConstInt32>) -> c.Report "Message")
    } ]
""")

let private check settings flags =
    let directory = TestFramework.createTemporaryDirectory()
    let config = Path.Combine(directory.FullName, ".editorconfig")
    File.WriteAllText(config, "[*.fs]\n" + settings)
    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(
            Compilation.Create("module M\nlet a = 1", Library,
                               options = [| yield "--analyzer:" + analyzer.Value; yield "--analyzerconfig:" + config; yield! flags |],
                               outputDirectory = directory), true)
    diagnostics

[<Fact>]
let ``Rule metadata reaches FCS diagnostics`` () =
    let diagnostic = Assert.Single(check "" [])
    let descriptor = diagnostic.AnalyzerDescriptor |> Option.defaultWith (fun () -> failwith "Missing descriptor")
    Assert.Equal("Metadata title", descriptor.Title)
    Assert.Equal("Naming", descriptor.Category)
    Assert.Equal("Long rule description", descriptor.Description)
    Assert.Equal("https://example.test/META0001", descriptor.HelpLink)

[<Theory>]
[<InlineData("dotnet_analyzer_diagnostic.severity = error", "", "Error")>]
[<InlineData("dotnet_analyzer_diagnostic.severity = error\ndotnet_analyzer_diagnostic.category-nAmInG.severity = suggestion", "", "Info")>]
[<InlineData("dotnet_analyzer_diagnostic.category-Naming.severity = none\ndotnet_diagnostic.META0001.severity = error", "", "Error")>]
[<InlineData("dotnet_analyzer_diagnostic.category-Naming.severity = error", "--warnaserror-:META0001", "Warning")>]
[<InlineData("dotnet_analyzer_diagnostic.category-Naming.severity = warning", "--warnaserror+", "Error")>]
[<InlineData("dotnet_analyzer_diagnostic.category-Naming.severity = none", "", "")>]
[<InlineData("dotnet_analyzer_diagnostic.category-Naming.severity = default", "", "Warning")>]
[<InlineData("dotnet_analyzer_diagnostic.severity = error\ndotnet_analyzer_diagnostic.category-Naming.severity = invalid", "", "Error")>]
let ``Category severity has Roslyn bulk precedence`` settings (flag: string) expected =
    let actual = check settings (if flag = "" then [] else [flag]) |> Array.map (fun d -> string d.Severity) |> String.concat ","
    Assert.Equal(expected, actual)
