// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module Analyzers.TypedContractTests

open Xunit
open FSharp.Compiler.Diagnostics
open FSharp.Test
open FSharp.Test.Compiler

let private diagnostics (analyzer: string) (source: string) options =
    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(Compilation.Create(source, Library, [| yield "--analyzer:" + analyzer; yield! options |]), true)
    diagnostics

[<Theory>]
[<InlineData("BAN0001", true)>]
[<InlineData("BAN0002", false)>]
let ``Configured analyzers may emit only their statically declared identities`` (id: string, accepted: bool) =
    let analyzer =
        compileAnalyzerModule "DeclaredIds"
            $"""
[<AnalyzerExport>]
let register () =
    configured [ "BAN0001" ] (fun _ ->
        [ rule "{id}" {{ onSyntax (fun (c: Context<ISynConstString>) -> c.Report "Checked") }} ])
"""
    let findings = diagnostics analyzer "module M\nlet value = \"\"" []
    if accepted then
        let finding = Assert.Single findings
        Assert.Equal("BAN0001", finding.ErrorNumberText)
        Assert.Equal("Checked", finding.Message)
    else
        Assert.Contains(findings, fun finding -> finding.ErrorNumberText = "FS3932" && finding.Message.Contains("undeclared diagnostic ID"))

[<Fact>]
let ``Registration rejects author-defined node interfaces`` () =
    let analyzer =
        compileAnalyzerModule "UnsupportedNode"
            """
type ICustomNode =
    inherit ISyntaxNode
[<AnalyzerExport>]
let register () =
    analyzer [ rule "BAD0001" { onSyntax (fun (c: Context<ICustomNode>) -> c.Report "Must not run") } ]
"""
    let findings = diagnostics analyzer "module M\nlet value = 1" []
    Assert.Contains(findings, fun finding -> finding.ErrorNumberText = "FS3932" && finding.Message.Contains("generated host-implemented"))

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Hidden callbacks run but an explicit severity makes a finding visible`` suppressed =
    let analyzer =
        compileAnalyzerModule "HiddenSeverity"
            """
[<AnalyzerExport>]
let register () =
    analyzer [ rule "HID0001" {
        severity Severity.Hidden
        onSyntax (fun (c: Context<ISynConstString>) ->
            c.Report "Hidden"
            Diagnostic.create c.Span "Visible" |> Diagnostic.withSeverity Severity.Info |> c.Emit) } ]
"""
    let source = "module M\nlet value = \"\""
    let findings = diagnostics analyzer source (if suppressed then [ "--nowarn:HID0001" ] else [])
    Assert.Equal<(FSharpDiagnosticSeverity * string) array>(
        (if suppressed then [||] else [| FSharpDiagnosticSeverity.Hidden, "Hidden"; FSharpDiagnosticSeverity.Info, "Visible" |]),
        findings |> Array.map (fun finding -> finding.Severity, finding.Message))
    Assert.All(findings, fun finding -> Assert.Equal("HID0001", finding.ErrorNumberText))
