// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerCaptureTests

open FSharp.Analyzers
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text
open FSharp.Test.Compiler
open Xunit

let private source = "module Capture\nlet value = 42"
let private checker = FSharpChecker.Create()

let private checkedSource =
    let options = createProjectOptions [ source ] []
    let parse, results = parseAndCheckFileWith checker options.SourceFiles[0] 0 (SourceText.ofString source) options
    let symbol = results.GetAllUsesOfAllSymbolsInFile() |> Seq.head |> _.Symbol
    parse.ParseTree, symbol.SymbolEnv.g

[<Theory>]
[<InlineData("declared", false, 3)>]
[<InlineData("signature", false, 3)>]
[<InlineData("signature-project", false, 3)>]
[<InlineData("declared", false, 0)>]
[<InlineData("signature", false, 0)>]
[<InlineData("signature-project", false, 0)>]
[<InlineData("typed", true, 3)>]
[<InlineData("file", true, 3)>]
[<InlineData("project", true, 3)>]
let ``Compiler capture follows the reachable file API`` family expected flags =
    let parsed, globals = checkedSource
    let registration =
        match family with
        | "declared" -> "onTyped (fun (c: Context<IFSharpDeclaredSymbol>) -> c.Report c.Node.Symbol.DisplayName)"
        | "signature" -> "onSignature (fun (c: Context<IFSharpProjectSignature>) -> c.Report \"Signature\")"
        | "signature-project" -> "onProject (fun (c: Context<IFSharpProjectSignature>) -> c.Report \"Signature\")"
        | "typed" -> "onTyped (fun (c: Context<IFSharpExprConst>) -> c.Report \"Constant\")"
        | "file" -> "onTyped (fun (c: Context<IFSharpFile>) -> c.Report \"File\")"
        | "project" -> "onProject (fun (c: Context<IFSharpProject>) -> c.Report \"Project\")"
        | _ -> failwith "Unexpected capture scenario."
    let analyzer =
        compileAnalyzerModule ("Capture" + family.Replace("-", "") + string flags) $"""
[<AnalyzerExport>]
let register () =
    analyzer [ rule "CAP0001" {{ {registration} }} ]
    |> withGeneratedCodeAnalysis (enum<GeneratedCodeAnalysisFlags> {flags})
"""
    let builder = TestDoubles.getArbitraryTcConfigBuilder()
    builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver()
    builder.analyzerPaths <- [ analyzer ]
    let config = global.FSharp.Compiler.CompilerConfig.TcConfig.Create(builder, false)
    let analysis = global.FSharp.Compiler.AnalyzerHost.CompilationAnalysis(config, globals, [ parsed ])
    let captured = (analysis.SinkOf parsed).CurrentSink.IsSome
    Assert.Equal(expected, captured)

[<Theory>]
[<InlineData("declared", false)>]
[<InlineData("signature", false)>]
[<InlineData("signature-project", false)>]
[<InlineData("declared", true)>]
[<InlineData("signature", true)>]
[<InlineData("signature-project", true)>]
let ``Non-file callbacks cannot reach uncaptured file data`` family transparent =
    let target =
        match family with
        | "declared" -> "onTyped (fun (c: Context<IFSharpDeclaredSymbol>) -> inspect c.Compilation c.Node; c.Report \"Isolated\")"
        | "signature" -> "onSignature (fun (c: Context<IFSharpProjectSignature>) -> inspect c.Compilation c.Node; c.Report \"Isolated\")"
        | "signature-project" -> "onProject (fun (c: Context<IFSharpProjectSignature>) -> inspect c.Compilation c.Node; c.Report \"Isolated\")"
        | _ -> failwith "Unexpected capture scenario."
    let analyzer =
        compileAnalyzerModule ("Isolated" + family.Replace("-", "")) $"""
let inspect (compilation: IFSharpProjectSignature) (node: IExprNode) =
    match compilation with
    | :? IFSharpProject -> failwith "Compilation exposes files"
    | _ -> ()
    let rec walk (node: IExprNode) =
        match node with
        | :? IFSharpFile | :? IFSharpSymbolUse -> failwith "Node exposes captured file data"
        | _ -> ()
        for child in node.Children do walk child
    walk node
    for parent in Typed.ancestors node do walk parent
[<AnalyzerExport>]
let register () = analyzer [ rule "ISO0001" {{ {target} }} ]
"""
    let options = createProjectOptions [ source ] [ "--analyzer:" + analyzer ]
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent, keepAllBackgroundSymbolUses = false)
    let results = checker.ParseAndCheckProject options |> Async.RunSynchronously
    Assert.DoesNotContain(results.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "AD0001")
    Assert.Contains(results.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "ISO0001")

[<Fact>]
let ``Declaration registrations form a separate kind family`` () =
    let declared = rule "DEC0001" { onTyped (fun (_: Context<IFSharpDeclaredSymbol>) -> ()) } |> List.exactlyOne
    let root = rule "DEC0002" { onTyped (fun (_: Context<IFSharpDeclarationFile>) -> ()) } |> List.exactlyOne
    let kinds =
        rule "DEC0003" {
            onTypedKinds [ ExprKind.FSharpDeclaredSymbol; ExprKind.FSharpDeclarationFile ] (fun _ -> ())
        } |> List.exactlyOne
    for registration in [ declared; root; kinds ] do
        Assert.Equal(AnalysisView.Declarations, registration.View)
    let all = rule "DEC0004" { onTyped (fun (_: Context<IExprNode>) -> ()) } |> List.exactlyOne
    Assert.Equal(AnalysisView.Typed, all.View)
    Assert.DoesNotContain(ExprKind.FSharpDeclaredSymbol, all.TypedKinds)
    Assert.DoesNotContain(ExprKind.FSharpDeclarationFile, all.TypedKinds)
    Assert.Throws<System.ArgumentException>(fun () ->
        rule "DEC0005" {
            onTypedKinds [ ExprKind.FSharpDeclaredSymbol; ExprKind.FSharpExprConst ] (fun _ -> ())
        } |> ignore) |> ignore

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Generated policy covers hidden implementation declarations without capture`` transparent =
    let analyzer =
        compileAnalyzerModule "GeneratedHiddenDeclarations" """
[<AnalyzerExport>]
let register () =
    analyzer [
        rule "DEC0001" {
            onTyped (fun (c: Context<IFSharpDeclaredSymbol>) ->
                if c.Node.Symbol.DisplayName = "visible" then c.Report "Visible")
        }
        rule "DEC0002" {
            onSignature (fun c ->
                Diagnostic.create
                    { FileName = List.last c.Node.SourceFiles; StartLine = 3; StartColumn = 21; EndLine = 3; EndColumn = 22 }
                    "Hidden generated binding" |> c.Emit)
        }
    ] |> withGeneratedCodeAnalysis GeneratedCodeAnalysisFlags.None
"""
    let implementation = """module M
[<System.CodeDom.Compiler.GeneratedCode("tool","1")>]
let private hidden = 1
let visible = 2
"""
    let options = createProjectOptions [ implementation ] [ "--analyzer:" + analyzer ]
    let signature = System.IO.Path.ChangeExtension(options.SourceFiles[0], ".fsi")
    System.IO.File.WriteAllText(signature, "module M\nval visible: int\n")
    let options = { options with SourceFiles = [| signature; options.SourceFiles[0] |] }
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent, keepAllBackgroundSymbolUses = false)
    let results = checker.ParseAndCheckProject options |> Async.RunSynchronously
    Assert.DoesNotContain(results.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "AD0001" || diagnostic.ErrorNumberText = "DEC0002")
    Assert.Single(results.Diagnostics |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "DEC0001")) |> ignore

[<Theory>]
[<InlineData(false, false)>]
[<InlineData(true, false)>]
[<InlineData(false, true)>]
[<InlineData(true, true)>]
let ``Generic parameter attributes preserve generated declaration policy`` transparent functionDeclaration =
    let analyzer = compileAnalyzerModule "GeneratedGenericDeclarations" """
[<AnalyzerExport>]
let register () =
    analyzer [
        rule "GEN0001" { onSyntax (fun (c: Context<ISynConstInt32>) -> c.Report c.Node.SourceText) }
        rule "GEN0002" {
            onTyped (fun (c: Context<IFSharpDeclaredSymbol>) ->
                if List.contains c.Node.Symbol.DisplayName ["C"; "Value"; "generated"; "visible"] then c.Report c.Node.Symbol.DisplayName)
        }
    ] |> withGeneratedCodeAnalysis GeneratedCodeAnalysisFlags.None
"""
    let declaration =
        if functionDeclaration then
            """let generated<[<System.CodeDom.Compiler.GeneratedCode("tool", "1")>] 'T> () = 1"""
        else
            """type C<[<System.CodeDom.Compiler.GeneratedCode("tool", "1")>] 'T>() =
    member _.Value = 1"""
    let source = "module M\n" + declaration + "\nlet visible = 2\n"
    let options = createProjectOptions [ source ] [ "--analyzer:" + analyzer ]
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent, keepAllBackgroundSymbolUses = false)
    let results = checker.ParseAndCheckProject options |> Async.RunSynchronously
    Assert.DoesNotContain(results.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "AD0001")
    Assert.Equal<string[]>([| "2"; "visible" |],
        results.Diagnostics
        |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "GEN0001" || diagnostic.ErrorNumberText = "GEN0002")
        |> Array.map _.Message
        |> Array.sort)
