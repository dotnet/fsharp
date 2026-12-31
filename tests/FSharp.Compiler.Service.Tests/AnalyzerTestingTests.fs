// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
[<Xunit.Collection(nameof FSharp.Test.NotThreadSafeResourceCollection)>]
module FSharp.Compiler.Service.Tests.AnalyzerTestingTests

open System
open System.IO

open FSharp.Analyzers.Testing
open FSharp.Test.Compiler
open Xunit

let private fixture =
    lazy
        compileAnalyzerModule "TestingProbe" """
type Marker = class end

let origin file =
    { FileName = file; StartLine = 1; StartColumn = 0; EndLine = 1; EndColumn = 0 }

let replace (c: Context<ISynConstInt32>) value =
    [ { Span = c.Span; NewText = value } ]

[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "Test.mark-1" {
              onTyped (fun (c: Context<IFSharpExprConst>) ->
                  if c.Node.Value.TryString.IsSome then c.Report typeof<Marker>.Assembly.Location)
          }
          rule "PRJ0001" {
              enabledByDefault false
              onProject (fun (c: Context<IFSharpProject>) ->
                  c.Emit(Diagnostic.create (origin c.Node.Files.Head.Span.FileName) "project"))
          }
          rule "SIG0001" {
              enabledByDefault false
              onSignature (fun c ->
                  c.Emit(Diagnostic.create (origin c.Node.SourceFiles.Head) "signature"))
          }
          rule "ZFX0001" {
              onSyntax (fun (c: Context<ISynConstInt32>) ->
                  if c.Node.Item = 1 || c.Node.Item = 2 then
                      Diagnostic.create c.Span "second rule"
                      |> Diagnostic.withFix "Use four" (replace c "4")
                      |> c.Emit)
          }
          rule "AFX0001" {
              severity Severity.Hidden
              onSyntax (fun (c: Context<ISynConstInt32>) ->
                  if c.Node.Item = 1 then
                      Diagnostic.create c.Span "first rule"
                      |> Diagnostic.withFix "Use two" (replace c "2")
                      |> Diagnostic.withFix "Use three" (replace c "3")
                      |> Diagnostic.withFix "Use undefined name" (replace c "undefined")
                      |> c.Emit

                      if List.contains "CONFLICT" c.Project.Defines then
                          Diagnostic.create c.Span "conflict"
                          |> Diagnostic.withFix "Overlapping fix" (replace c "0")
                          |> c.Emit)
          }
          rule "BAD0001" {
              enabledByDefault false
              onSyntax (fun (c: Context<ISynConstInt32>) ->
                  if c.Node.Item <> 1 then invalidOp "broken analyzer rule")
          } ]
"""

let private project source =
    TestProject.ofSource source |> TestProject.withAnalyzer fixture.Value

[<Fact>]
let ``Discovery selects an explicit analyzer path and loads it in place`` () =
    let finding = Assert.Single(Analyzer.Check(project "module M\nlet value = \"text\""))
    Assert.Equal("Test.mark-1", finding.Id)
    Assert.Equal(fixture.Value, finding.Message)

[<Fact>]
let ``Discovery reports the candidate names and paths`` () =
    let source = "module M"
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.Check source |> ignore)
    for name in [ "BannedApi"; "PublicApi" ] do
        Assert.Contains($"FSharp.Analyzers.{name}", error.Message)
        Assert.Contains(Path.Combine(AppContext.BaseDirectory, $"FSharp.Analyzers.{name}.dll"), error.Message)

    let missing =
        TestProject.ofSource source
        |> TestProject.withAnalyzer "Not.An.Analyzer"
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.Check missing |> ignore)
    Assert.Contains("Not.An.Analyzer", error.Message)
    Assert.Contains("FSharp.Analyzers.BannedApi", error.Message)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Discovery rejects missing DLLs and DLLs without exports`` exists =
    let path =
        if exists then
            compileAnalyzerModule "NoExports" "let severity = Severity.Warning"
        else
            "Missing.TestingAnalyzer.dll"

    let input = TestProject.ofSource "module M" |> TestProject.withAnalyzer path
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.Check input |> ignore)
    Assert.Contains(Path.GetFullPath path, error.Message)
    Assert.Contains("ProjectReference", error.Message)

[<Fact>]
let ``Anonymous record types without spaces are not markup`` () =
    TestProject.ofSource "module M\nlet name (value: {|Name:string|}) = value.Name"
    |> TestProject.withAnalyzer "FSharp.Analyzers.BannedApi"
    |> Analyzer.Verify

[<Theory>]
[<InlineData("\n")>]
[<InlineData("\r\n")>]
let ``Markup preserves anonymous records and checks multiline and empty spans`` newline =
    let source =
        String.concat newline
            [ "{|SIG0001:|}{|PRJ0001:|}module M"
              "let record: {| Name: int |} = {| Name = 1 |}"
              "let text = {|Test.mark-1:\"\"\"first"
              "second\"\"\"|}" ]

    project source
    |> TestProject.withOptions [ "--warnon:SIG0001,PRJ0001"; "--nowarn:AFX0001,ZFX0001" ]
    |> Analyzer.Verify

[<Fact>]
let ``Verify accepts marked compiler errors but reports unmarked ones`` () =
    let source = "module M\nlet value = unknown"
    Analyzer.Verify(project "module M\nlet value = {|FS0039:unknown|}")
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.Verify(project source))
    Assert.Contains("FS0039", error.Message)
    Assert.Contains("Source.fs", error.Message)
    Assert.Contains("unknown", error.Message)

[<Theory>]
[<InlineData("unused")>]
[<InlineData("{|FS1182:unused|}")>]
let ``Verify compares compiler warnings only when marked`` binding =
    project $"module M\nlet f () = let {binding} = 0 in ()"
    |> TestProject.withOptions [ "--warnon:1182" ]
    |> Analyzer.Verify

[<Theory>]
[<InlineData(false, "AD0001", "broken analyzer rule")>]
[<InlineData(true, "FS3932", "broken analyzer export")>]
let ``Verify reports analyzer host failures`` badExport id message =
    let input =
        if badExport then
            let path =
                compileAnalyzerModule "BrokenExport" """
[<AnalyzerExport>]
let register () : IAnalyzerRegistration = failwith "broken analyzer export"
"""
            TestProject.ofSource "module M" |> TestProject.withAnalyzer path
        else
            project "module M\nlet value = 0" |> TestProject.withOptions [ "--warnon:BAD0001" ]

    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.Verify input)
    Assert.Contains(id, error.Message)
    Assert.Contains(message, error.Message)

[<Fact>]
let ``Hidden findings count and editorconfig can suppress findings`` () =
    let input = project "module M\nlet value = {|AFX0001:1|}"
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.Verify input)
    Assert.Contains("ZFX0001", error.Message)
    Assert.Contains("Use four", error.Message)
    Assert.DoesNotContain("AFX0001", error.Message)
    input
    |> TestProject.withEditorConfig "root = true\n[*.fs]\ndotnet_diagnostic.ZFX0001.severity = none\n"
    |> Analyzer.Verify

[<Theory>]
[<InlineData(null, 4)>]
[<InlineData("Use three", 3)>]
let ``VerifyFix applies fixes by ordinal ID and rechecks between rules`` title result =
    let source value = $"module M\nlet a = {value}\nlet b = {value}\nlet name (r: {{|Name:string|}}) = r.Name"
    Analyzer.VerifyFix(project (source 1), TestProject.ofSource (source result), ?title = Option.ofObj title)

[<Fact>]
let ``VerifyFix rejects a compiler error when the fixed text matches`` () =
    let before = project "module M\nlet value = 1"
    let after = TestProject.ofSource "module M\nlet value = undefined"
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.VerifyFix(before, after, title = "Use undefined name"))
    Assert.Contains("Compiler error: Source.fs(2,12-2,21) FS0039", error.Message)

[<Theory>]
[<InlineData("let trigger = 0\n", "--nowarn:ZFX0001", 2)>]
[<InlineData("", "--warnon:ZFX0001", 4)>]
[<InlineData("", "--nowarn:ZFX0001", 2)>]
let ``VerifyFix reports analyzer callback failures`` (prefix: string) ruleOption result =
    let source (value: int) = $"module M\n{prefix}let value = {value}"
    let before = project (source 1) |> TestProject.withOptions [ "--warnon:BAD0001"; ruleOption ]
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.VerifyFix(before, TestProject.ofSource (source result)))
    Assert.Contains("AD0001", error.Message)
    Assert.Contains("broken analyzer rule", error.Message)

[<Theory>]
[<InlineData(true, 1, "Overlapping fix")>]
[<InlineData(false, 0, "no fixable finding")>]
let ``VerifyFix rejects conflicting fixes or a project with no fix`` conflict value message =
    let input =
        project $"module M\nlet value = {value}"
        |> TestProject.withOptions (if conflict then [ "--define:CONFLICT" ] else [])
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.VerifyFix(input, input))
    Assert.Contains(message, error.Message)

[<Fact>]
let ``VerifyFix rejects markup in the expected files`` () =
    let before = project "module M\nlet value = 1"
    let after =
        TestProject.ofSource "module M\nlet value = 4"
        |> TestProject.withAdditionalFile "input.txt" "{|AFX0001:text|}"
    let error = Assert.Throws<InvalidOperationException>(fun () -> Analyzer.VerifyFix(before, after))
    Assert.Contains("markup", error.Message)
    Assert.Contains("input.txt", error.Message)
