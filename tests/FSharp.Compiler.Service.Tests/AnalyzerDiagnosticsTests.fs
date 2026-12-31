// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerDiagnosticsTests

open System.IO
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Text
open FSharp.Compiler.Service.Tests.Common
open FSharp.Test
open FSharp.Test.Assert
open FSharp.Test.Compiler
open Xunit

let private analyzer (message: string) =
    compileAnalyzerModule
        "FcsTestAnalyzer"
        $"""
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "APP0001" {{ onSyntax (fun (c: Context<ISynConstString>) -> if Some c.Node.Text = Some "" then c.Report "{message}") }}
          rule "APP0002" {{ onTyped (fun (c: Context<IFSharpExprConst>) -> if c.Node.Value.TryString = Some "" then c.Report "{message}") }}
          rule "APP0003" {{
              onTyped (fun (c: Context<IFSharpSymbolUse>) ->
                  if c.Node.IsFromDefinition && (c.Node.Symbol :? IFSharpMemberOrFunctionOrValue) then
                      c.Report "{message}")
          }} ]
"""

let private syntaxAndTyped message =
    [ $"APP0001 (2,8) {message}"; $"APP0002 (2,8) {message}"; $"APP0003 (2,4) {message}" ]

let private findings (diagnostics: FSharpDiagnostic[]) =
    [ for d in diagnostics do
          if d.ErrorNumberPrefix <> "FS" then
              $"{d.ErrorNumberText} ({d.StartLine},{d.StartColumn}) {d.Message}" ]

let private projectDiagnostics (checker: FSharpChecker) (options: FSharpProjectOptions) : FSharpDiagnostic[] =
    (checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate).Diagnostics

let private fileDiagnostics checker options file =
    let _, result = parseAndCheckFileWith checker file 0 (SourceText.ofString (File.ReadAllText file)) options
    result.Diagnostics

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Analyzer findings are checker diagnostics and analyzers stay replaceable`` useTransparentCompiler =
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let installed = Path.Combine(TestFramework.createTemporaryDirectory().FullName, "FcsTestAnalyzer.dll")
    File.Copy(analyzer "First", installed)
    let newestSibling = Path.ChangeExtension(installed, ".Helper.dll")
    File.WriteAllText(newestSibling, "")
    File.SetLastWriteTimeUtc(newestSibling, System.DateTime.UtcNow.AddHours 1.0)
    let options = createProjectOptions [ "module M\nlet a = \"\"" ] [ "--analyzer:" + installed ]
    let file = options.SourceFiles[0]

    let checkFile (source: string) =
        File.WriteAllText(file, source)

        let _, result = parseAndCheckFileWith checker file 0 (SourceText.ofString source) options
        findings result.Diagnostics

    checkFile "module M\nlet a = \"\"" |> shouldEqual (syntaxAndTyped "First")

    projectDiagnostics checker options
    |> findings
    |> shouldEqual (syntaxAndTyped "First")

    let firstStamp = File.GetLastWriteTimeUtc installed
    File.Copy(analyzer "Second", installed, true)
    File.SetLastWriteTimeUtc(installed, firstStamp.AddMinutes -1.0)

    projectDiagnostics checker options
    |> findings
    |> shouldEqual (syntaxAndTyped "Second")

    checkFile "module M\nlet b = \"\"" |> shouldEqual (syntaxAndTyped "Second")

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``An analyzer installed after a check is loaded by the next check`` useTransparentCompiler =
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let installed = Path.Combine(TestFramework.createTemporaryDirectory().FullName, "FcsTestAnalyzer.dll")
    let options = createProjectOptions [ "module M\nlet a = \"\"" ] [ "--analyzer:" + installed ]
    let check () = projectDiagnostics checker options |> findings

    projectDiagnostics checker options |> Array.exists (fun d -> d.ErrorNumberText = "FS3932") |> shouldEqual true
    File.Copy(analyzer "First", installed)
    check () |> shouldEqual (syntaxAndTyped "First")

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Analyzer load failures are reported once per check`` useTransparentCompiler =
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let missing = Path.Combine(TestFramework.createTemporaryDirectory().FullName, "Missing.dll")
    let options = createProjectOptions [ "module M\nlet a = 1"; "module N\nlet b = 2" ] [ "--analyzer:" + missing ]

    let loadFailures (diagnostics: FSharpDiagnostic[]) =
        diagnostics
        |> Array.filter (fun d -> d.ErrorNumberText = "FS3932" && d.Message.StartsWith $"Unable to load analyzer '{missing}':")
        |> Array.length

    fileDiagnostics checker options options.SourceFiles[0] |> loadFailures |> shouldEqual 1
    projectDiagnostics checker options |> loadFailures |> shouldEqual 1


[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Analyzer inputs resolve against the project and are analyzed again when changed`` useTransparentCompiler =
    let analyzer =
        compileAnalyzerModule
            "FcsInputAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    configured [ "INP0001" ] (fun project ->
        let text = project.AdditionalFiles |> List.map _.Text |> String.concat ","
        [ rule "INP0001" { onTyped (fun (c: Context<IFSharpImplementationFileContents>) -> c.Report text) } ])
"""

    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let options = createProjectOptions [ "module M\nlet a = 1" ] []
    let directory = Path.GetDirectoryName options.ProjectFileName
    let input = Path.Combine(directory, "input.txt")
    File.Copy(analyzer, Path.Combine(directory, "FcsInputAnalyzer.dll"))

    let options =
        { options with OtherOptions = Array.append options.OtherOptions [| "--analyzer:FcsInputAnalyzer.dll"; "--additionalfile:\"input.txt\"" |] }

    let check (text: string) =
        File.WriteAllText(input, text)
        File.SetLastWriteTimeUtc(input, System.DateTime.UtcNow.AddSeconds(float text.Length))
        projectDiagnostics checker options |> findings

    check "first" |> shouldEqual [ "INP0001 (1,0) first" ]
    check "second" |> shouldEqual [ "INP0001 (1,0) second" ]

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``An additional file uses the source buffer when checked as source`` useTransparentCompiler =
    let analyzer =
        compileAnalyzerModule
            "SourceInputAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    configured [ "INP0001" ] (fun project ->
        let configuredText = project.AdditionalFiles.Head.Text
        [ rule "INP0001" {
              onSyntax (fun (c: Context<ISynConstInt32>) ->
                  let fromConfiguration = configuredText = c.File.SourceText
                  let fromContext = c.Project.AdditionalFiles.Head.Text = c.File.SourceText
                  Diagnostic.create c.Span $"{fromConfiguration}:{fromContext}"
                  |> Diagnostic.withFix "Use zero" [ { Span = c.Span; NewText = "0" } ]
                  |> c.Emit)
          } ])
"""

    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let options = createProjectOptions [ "module M\nlet value = 111" ] [ "--analyzer:" + analyzer ]
    let file = options.SourceFiles[0]
    let options = { options with OtherOptions = Array.append options.OtherOptions [| "--additionalfile:" + file |] }
    let buffer = "module M\nlet value = 222"
    let _, result = parseAndCheckFileWith checker file 0 (SourceText.ofString buffer) options
    let diagnostic = Assert.Single(result.Diagnostics)

#nowarn "57"
    let data = diagnostic.ExtendedData.Value :?> ExtendedData.AnalyzerFixesExtendedData
#warnon "57"
    let _, edits = Assert.Single(data.Fixes)
    let edit = Assert.Single(edits)
    Assert.Equal("222", edit.OldText)
    Assert.Equal("True:True", diagnostic.Message)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Generated declaration and file policy follows the current semantic snapshot`` useTransparentCompiler =
    let analyzer =
        compileAnalyzerModule "GeneratedSnapshotAnalyzer" """
[<AnalyzerExport>]
let register () =
    analyzer [ rule "GENS0001" { onSyntax (fun (c: Context<ISynConstInt32>) -> c.Report "Visible") } ]
    |> withGeneratedCodeAnalysis GeneratedCodeAnalysisFlags.None
"""
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let target = "module M\n[<Attrs.G(\"tool\",\"1\")>]\nlet value = 1"
    let options = createProjectOptions [ "namespace Attrs\ntype G = System.CodeDom.Compiler.GeneratedCodeAttribute"; target ] [ "--analyzer:" + analyzer ]
    let check () =
        projectDiagnostics checker options
        |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "GENS0001")
        |> Array.length
    check () |> shouldEqual 0
    File.WriteAllText(options.SourceFiles[0], "namespace Attrs\ntype GAttribute(a:string,b:string) = inherit System.Attribute()")
    File.SetLastWriteTimeUtc(options.SourceFiles[0], System.DateTime.UtcNow.AddSeconds 2.)
    check () |> shouldEqual 1
    File.WriteAllText(options.SourceFiles[1], "// <auto-generated>\n" + target)
    File.SetLastWriteTimeUtc(options.SourceFiles[1], System.DateTime.UtcNow.AddSeconds 3.)
    check () |> shouldEqual 0
    File.WriteAllText(options.SourceFiles[1], target)
    File.SetLastWriteTimeUtc(options.SourceFiles[1], System.DateTime.UtcNow.AddSeconds 4.)
    check () |> shouldEqual 1

[<Theory>]
[<InlineData(false, false)>]
[<InlineData(false, true)>]
[<InlineData(true, false)>]
[<InlineData(true, true)>]
let ``Generated reporting policy follows the diagnostic location rather than its callback`` useTransparentCompiler targetGenerated =
    let options = createProjectOptions [ "module M\nlet a = 1"; "module N\nlet b = 2" ] []
    let generatedIndex = if targetGenerated then 0 else 1
    let generatedPath = Path.ChangeExtension(options.SourceFiles[generatedIndex], ".g.fs")
    File.Move(options.SourceFiles[generatedIndex], generatedPath)
    let files = Array.copy options.SourceFiles
    files[generatedIndex] <- generatedPath
    let analyzer = compileAnalyzerModule "CrossFileGeneratedAnalyzer" $"""
[<AnalyzerExport>]
let register () =
    analyzer [ rule "GENX0001" {{
        onSyntax (fun (c: Context<ISynConstInt32>) ->
            if c.Node.SourceText = "2" then
                Diagnostic.create {{ c.Span with FileName = @"{files[0]}" }} "Located" |> c.Emit)
    }} ] |> withGeneratedCodeAnalysis GeneratedCodeAnalysisFlags.Analyze
"""
    let options = { options with SourceFiles = files; OtherOptions = Array.append options.OtherOptions [| "--analyzer:" + analyzer |] }
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let count =
        projectDiagnostics checker options
        |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "GENX0001")
        |> Array.length
    count |> shouldEqual (if targetGenerated then 0 else 1)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Configured project facts and metadata misses follow the current project input`` useTransparentCompiler =
    let analyzer = compileAnalyzerModule "ProjectSnapshotAnalyzer" """
[<AnalyzerExport>]
let register () = configured [ "PRJF0001" ] (fun project ->
    let configuredKind = project.OutputKind
    [ rule "PRJF0001" {
        onProject (fun (c: Context<IFSharpProject>) ->
            let found = c.Node.GetTypeByMetadataName "Referenced.After" |> Option.isSome
            c.Report $"{configuredKind}/{c.Node.OutputKind}/{found}")
    } ])
"""
    let reference typeName =
        compileLibrary "SnapshotReference" [] $"namespace Referenced\ntype {typeName}() = class end"
    let installed = Path.Combine(TestFramework.createTemporaryDirectory().FullName, "SnapshotReference.dll")
    File.Copy(reference "Before", installed)
    let options = createProjectOptions [ "module M\nlet value = 1" ] [ "--analyzer:" + analyzer; "-r:" + installed ]
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let check target =
        let options = { options with OtherOptions = Array.append options.OtherOptions [| "--target:" + target |] }
        projectDiagnostics checker options
        |> Array.find (fun diagnostic -> diagnostic.ErrorNumberText = "PRJF0001")
        |> _.Message
    check "library" |> shouldEqual "Library/Library/False"
    check "exe" |> shouldEqual "Exe/Exe/False"
    File.Copy(reference "After", installed, true)
    File.SetLastWriteTimeUtc(installed, System.DateTime.UtcNow.AddSeconds 2.)
    check "exe" |> shouldEqual "Exe/Exe/True"
    check "library" |> shouldEqual "Library/Library/True"

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``A changed analyzer dependency is analyzed again`` useTransparentCompiler =
    let directory = TestFramework.createTemporaryDirectory().FullName

    let helper (message: string) =
        // Not inlinable, so the analyzer reads the helper at run time.
        compileLibrary "AnalyzerHelper" []
            $"module AnalyzerHelper\n[<System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)>]\nlet message () = \"{message}\""

    let first = helper "First"
    let analyzer =
        compileAnalyzerWithOptions "HelperAnalyzer" [ "-r:" + first ]
            "module HelperAnalyzer\nopen FSharp.Analyzers\n[<AnalyzerExport>]\nlet register () = analyzer [ rule \"HLP0001\" { onSyntax (fun (c: Context<ISynConstString>) -> c.Report(AnalyzerHelper.message ())) } ]"

    File.Copy(analyzer, Path.Combine(directory, "HelperAnalyzer.dll"))
    let installedHelper = Path.Combine(directory, "AnalyzerHelper.dll")
    File.Copy(first, installedHelper)

    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let options = createProjectOptions [ "module M\nlet a = \"\"" ] [ "--analyzer:" + Path.Combine(directory, "HelperAnalyzer.dll") ]
    let check () = projectDiagnostics checker options |> findings

    check () |> shouldEqual [ "HLP0001 (2,8) First" ]
    File.Copy(helper "Second", installedHelper, true)
    File.SetLastWriteTimeUtc(installedHelper, System.DateTime.UtcNow.AddMinutes 1.0)
    check () |> shouldEqual [ "HLP0001 (2,8) Second" ]

[<Fact>]
let ``Shadow copies of ended processes are deleted, as Roslyn does`` () =
    let shadow () =
        let id = System.Guid.NewGuid().ToString "N"
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "FSharp.Analyzers", id)).FullName, id

    let ended, _ = shadow ()
    let running, runningId = shadow ()
    use _owner = new System.Threading.Mutex(false, "FSharp.Analyzers-" + runningId)
    let options = createProjectOptions [ "module M" ] [ "--analyzer:" + analyzer "Pruning" ]

    FSharpChecker.Create().ParseAndCheckProject options |> Async.RunSynchronouslyImmediate |> ignore

    (Directory.Exists ended, Directory.Exists running) |> shouldEqual (false, true)

[<Fact>]
let ``Suppressed typed rules do not request captured metadata`` () =
    let analyzer = compileAnalyzerModule "SuppressedCaptureAnalyzer" """
[<AnalyzerExport>]
let register () = analyzer [ rule "SUPC0001" { onTyped (fun (c: Context<IFSharpFile>) -> c.Report "Called") } ]
"""
    let directory = TestFramework.createTemporaryDirectory().FullName
    for nowarn, severity, expected in
        [ false, "none", false; true, "warning", false; false, "silent", true; false, "warning", true ] do
        let builder = TestDoubles.getArbitraryTcConfigBuilder()
        builder.legacyReferenceResolver <- SimulatedMSBuildReferenceResolver.getResolver()
        builder.analyzerPaths <- [ analyzer ]
        let config =
            global.FSharp.Compiler.AnalyzerConfig.Configuration(
                [ Path.Combine(directory, ".editorconfig"), $"[*.fs]\ndotnet_diagnostic.SUPC0001.severity = {severity}" ], ignore)
        builder.diagnosticsOptions <- builder.diagnosticsOptions.WithAnalyzerConfig config
        if nowarn then
            builder.diagnosticsOptions <- builder.diagnosticsOptions.WithCustomWarning("SUPC0001", Some false, None)
        let config = global.FSharp.Compiler.CompilerConfig.TcConfig.Create(builder, false)
        let file = Path.Combine(directory, "Code.fs")
        Assert.Equal(expected, global.FSharp.Compiler.AnalyzerHost.needsTypedFiles config file)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Suppression plans follow config and warnon edits without losing Hidden diagnostics`` transparent =
    let analyzer = compileAnalyzer "SuppressionSnapshotAnalyzer" """
module SuppressionSnapshotAnalyzer
open System.IO
open FSharp.Analyzers
[<AnalyzerExport>]
let register () =
    let invoked (c: Context<'T>) =
        File.AppendAllText(Path.Combine(c.Project.Directory, "callbacks.txt"), "x")
        c.Report "Called"
    analyzer [ rule "SUPF0001" {
        severity Severity.Hidden
        onSyntax (fun (c: Context<ISynConstInt32>) -> invoked c)
        onTyped (fun (c: Context<IFSharpExprConst>) ->
            let file = Typed.ancestors c.Node |> Seq.pick (function :? IFSharpFile as file -> Some file | _ -> None)
            if file.SymbolUses.IsEmpty then failwith "Missing captured metadata"
            invoked c)
    } ]
"""
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent, keepAllBackgroundSymbolUses = false)
    let options = createProjectOptions [ "module M\nlet a = 1" ] []
    let file = options.SourceFiles[0]
    let directory = Path.GetDirectoryName file
    let config, marker = Path.Combine(directory, ".editorconfig"), Path.Combine(directory, "callbacks.txt")
    let options =
        { options with
            OtherOptions =
                Array.append options.OtherOptions
                    [| "--analyzer:" + analyzer; "--analyzerconfig:" + config; "--nowarn:SUPF0001" |] }
    let mutable previousSeverity = ""
    for version, (severity, directive, expected) in
        [ "warning", "", None
          "warning", "#warnon \"SUPF0001\"", Some FSharpDiagnosticSeverity.Warning
          "silent", "#warnon \"SUPF0001\"", Some FSharpDiagnosticSeverity.Hidden
          "none", "#warnon \"SUPF0001\"", None
          "error", "#warnon \"SUPF0001\"", Some FSharpDiagnosticSeverity.Error
          "warning", "", None
          "warning", "#warnon \"SUPF0001\"", Some FSharpDiagnosticSeverity.Warning
          "warning", "", None ] |> List.indexed do
        let source = $"module M\n{directive}\nlet a = 1"
        File.WriteAllText(file, source)
        File.SetLastWriteTimeUtc(file, System.DateTime.UtcNow.AddSeconds(float version))
        if severity <> previousSeverity then
            File.WriteAllText(config, $"[*.fs]\ndotnet_diagnostic.SUPF0001.severity = {severity}")
            File.SetLastWriteTimeUtc(config, System.DateTime.UtcNow.AddSeconds(float version))
            previousSeverity <- severity
        let assertCalls (diagnostics: FSharpDiagnostic[]) =
            let actual = diagnostics |> Array.filter (fun d -> d.ErrorNumberPrefix <> "FS")
            let count = if expected.IsSome then 2 else 0
            Assert.Equal(count, (if File.Exists marker then File.ReadAllText(marker).Length else 0))
            Assert.Equal(count, actual.Length)
            for diagnostic in actual do
                Assert.Equal("SUPF0001", diagnostic.ErrorNumberText)
                Assert.Equal(expected.Value, diagnostic.Severity)
        File.Delete marker
        let _, result = parseAndCheckFileWith checker file version (SourceText.ofString source) options
        assertCalls result.Diagnostics
        File.Delete marker
        projectDiagnostics checker options |> assertCalls

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Editorconfig edits invalidate file and project analyzer diagnostics`` useTransparentCompiler =
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let options = createProjectOptions [ "module M\nlet a = \"\"" ] [ "--analyzer:" + analyzer "Configured" ]
    let config = Path.Combine(Path.GetDirectoryName options.ProjectFileName, ".editorconfig")
    let options = { options with OtherOptions = Array.append options.OtherOptions [| "--analyzerconfig:\".editorconfig\"" |] }

    let check (severity: string) =
        File.WriteAllText(config, $"[*.fs]\ndotnet_diagnostic.APP0001.severity = {severity}")
        File.SetLastWriteTimeUtc(config, System.DateTime.UtcNow.AddSeconds(float severity.Length))

        let expected = if severity = "none" then [] else [ severity ]

        let configured diagnostics =
            [ for d: FSharpDiagnostic in diagnostics do
                  if d.ErrorNumberText = "APP0001" then
                      d.Severity.ToString().ToLowerInvariant() ]

        projectDiagnostics checker options
        |> configured
        |> shouldEqual expected

        let file = options.SourceFiles[0]
        fileDiagnostics checker options file |> configured |> shouldEqual expected

    check "warning"
    check "error"
    check "none"
    File.Delete config

    projectDiagnostics checker options
    |> Array.exists (fun d -> d.ErrorNumberText = "FS3926" && d.Severity = FSharpDiagnosticSeverity.Error)
    |> shouldEqual true

[<Theory>]
[<InlineData(false, 46, "none")>]
[<InlineData(true, 46, "none")>]
[<InlineData(false, 46, "error")>]
[<InlineData(true, 46, "error")>]
[<InlineData(false, 20, "unrelated")>]
[<InlineData(true, 20, "unrelated")>]
let ``Editorconfig edits refresh cached parse diagnostics and retain warning scopes`` useTransparentCompiler number initial =
    let source =
        if number = 46 then "module M\nlet component = 1"
        else "module M\n#nowarn \"20\"\nlet f () =\n    1\n    ()"
    let options = createProjectOptions [ source ] []
    let file = options.SourceFiles[0]
    let config = Path.Combine(Path.GetDirectoryName options.ProjectFileName, ".editorconfig")
    let options = { options with OtherOptions = Array.append options.OtherOptions [| "--analyzerconfig:" + config |] }
    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let mutable firstTree = None
    let settings =
        if number = 20 then ["one"; "two"; "three"]
        elif initial = "error" then ["error"; "none"; "warning"; "error"; "none"]
        else ["none"; "warning"; "none"; "error"; "warning"]
    let stamp = System.DateTime.UtcNow
    for index, setting in List.indexed settings do
        let text =
            if number = 46 then $"dotnet_diagnostic.FS0046.severity = {setting}"
            else $"custom_property = {setting}"
        File.WriteAllText(config, "[*.fs]\n" + text)
        File.SetLastWriteTimeUtc(config, stamp.AddSeconds(float index))
        let expected = if number = 20 || setting = "none" then [] else [setting]
        let findings (diagnostics: FSharpDiagnostic[]) =
            [ for diagnostic in diagnostics do
                  if diagnostic.ErrorNumber = number then diagnostic.Severity.ToString().ToLowerInvariant() ]
        let parsed, checkResults = parseAndCheckFileWith checker file 0 (SourceText.ofString source) options
        findings parsed.Diagnostics |> shouldEqual expected
        findings checkResults.Diagnostics |> shouldEqual expected
        if useTransparentCompiler then
            match firstTree with
            | None -> firstTree <- Some parsed.ParseTree
            | Some tree -> Assert.Same(tree, parsed.ParseTree)
        projectDiagnostics checker options
        |> findings |> shouldEqual expected

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Project analyzers run on project checks`` useTransparentCompiler =
    let analyzer =
        compileAnalyzerModule
            "FcsProjectAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "PRJ0001" {
              onProject (fun (c: Context<IFSharpProject>) ->
                  c.Report (c.Node.Files |> List.map (fun node -> if node.Kind = ExprKind.FSharpSignatureFile then "SignatureFile" else "ImplementationFile") |> String.concat ",")

                  for node in Typed.descendantsOfType<IFSharpSymbolUse> c.Node do
                      if node.IsFromUse && node.Symbol.TryFullName = Some "A.M.a" then
                          Diagnostic.create node.Span "Uses A.M.a" |> c.Emit)
          }
          rule "SIG0001" { onTyped (fun (c: Context<IFSharpSignatureFile>) -> c.Report $"{c.Node.SymbolUses.Length} uses") } ]
"""

    let checker =
        FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler, keepAllBackgroundSymbolUses = false)

    let directory = TestFramework.createTemporaryDirectory().FullName
    let sources =
        [ "A/Common.fs", "namespace A\nmodule M =\n    let a = 1"
          "B/Common.fsi", "namespace B\nmodule N =\n    val b: int"
          "B/Common.fs", "namespace B\nmodule N =\n    let b = A.M.a" ]
        |> List.map (fun (name, source) ->
            let path = Path.Combine(directory, name)
            Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore
            path, source)
    let options =
        createProjectOptionsFromNamedSources sources [ "--analyzer:" + analyzer ]
    let file = options.SourceFiles[2]
    let checkProject (source: string) =
        File.WriteAllText(file, source)
        File.SetLastWriteTimeUtc(file, System.DateTime.UtcNow.AddSeconds(float source.Length))
        projectDiagnostics checker options |> findings

    checkProject "namespace B\nmodule N =\n    let b = A.M.a"
    |> shouldEqual [ "SIG0001 (1,0) 4 uses"; "PRJ0001 (0,0) ImplementationFile,SignatureFile,ImplementationFile"; "PRJ0001 (3,12) Uses A.M.a" ]

    for file, expected in [ file, []; options.SourceFiles[1], [ "SIG0001 (1,0) 4 uses" ] ] do
        fileDiagnostics checker options file |> findings |> shouldEqual expected

    checkProject "namespace B\nmodule N =\n    let b = 2"
    |> shouldEqual [ "SIG0001 (1,0) 4 uses"; "PRJ0001 (0,0) ImplementationFile,SignatureFile,ImplementationFile" ]

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Signature callbacks share one compilation across file callbacks`` transparent =
    let analyzer =
        compileAnalyzer
            "SignatureAnalyzer"
            """
module SignatureAnalyzer
open System.Collections.Generic
open FSharp.Analyzers
let seen = Dictionary<string, IFSharpProjectSignature>()
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "SIG0001" {
              onTyped (fun (c: Context<IFSharpSymbolUse>) -> seen[c.File.Path] <- c.Compilation)
              onSignature (fun c ->
                  if not (obj.ReferenceEquals(c.Node, c.Compilation)) then failwith "Different signature roots"
                  for file in c.Node.SourceFiles do
                      if not (obj.ReferenceEquals(seen[file], c.Node)) then failwith "Different file compilation"
                  seen.Clear()
                  let span =
                      { FileName = List.last c.Node.SourceFiles
                        StartLine = 1; StartColumn = 0; EndLine = 1; EndColumn = 0 }
                  Diagnostic.create span (string c.Node.SourceFiles.Length) |> c.Emit)
          } ]
"""
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent)
    let options = createProjectOptions [ "module A\nlet a = 1"; "module B\nlet b = A.a" ] [ "--analyzer:" + analyzer ]
    projectDiagnostics checker options |> findings |> shouldEqual [ "SIG0001 (1,0) 2" ]
    let file = options.SourceFiles[1]
    fileDiagnostics checker options file |> findings |> shouldEqual [ "SIG0001 (1,0) 1" ]

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``File-root callbacks keep symbol uses when background capture is disabled`` transparent =
    let analyzer =
        compileCapturedMetadataAnalyzer "IFSharpFile" "c.Node"
    let options = createProjectOptions [ "module M\nopen System\nlet value = 42" ] [ "--analyzer:" + analyzer ]
    let signature = Path.ChangeExtension(options.SourceFiles[0], ".fsi")
    File.WriteAllText(signature, "module M\nopen System\nval value: int")
    let options = { options with SourceFiles = [| yield signature; yield! options.SourceFiles |] }
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent, keepAllBackgroundSymbolUses = false)
    projectDiagnostics checker options |> findings |> shouldEqual [ "CAP0001 (1,0) Captured"; "CAP0001 (1,0) Captured" ]

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``A file check analyzes only that file`` useTransparentCompiler =
    let analyzer =
        compileAnalyzerModule
            "FcsRunAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "RUN0001" {
              onTyped (fun (c: Context<IFSharpImplementationFileContents>) ->
                  let runs = System.Environment.GetEnvironmentVariable "FCS_ANALYZER_RUNS"
                  System.Environment.SetEnvironmentVariable("FCS_ANALYZER_RUNS", runs + System.IO.Path.GetFileName c.Span.FileName + ";"))
          } ]
"""

    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let options = createProjectOptions [ "module A\nlet a = 1"; "module B\nlet b = A.a"; "module C\nlet c = B.b" ] [ "--analyzer:" + analyzer ]
    let analyzed () =
        let runs = System.Environment.GetEnvironmentVariable "FCS_ANALYZER_RUNS"
        System.Environment.SetEnvironmentVariable("FCS_ANALYZER_RUNS", null)
        (string runs).Split([| ';' |], System.StringSplitOptions.RemoveEmptyEntries) |> Array.map Path.GetFileNameWithoutExtension |> Array.sort |> List.ofArray

    let file = options.SourceFiles[2]
    analyzed () |> ignore

    fileDiagnostics checker options file |> ignore

    analyzed () |> shouldEqual [ Path.GetFileNameWithoutExtension file ]
    checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate |> ignore
    analyzed () |> shouldEqual (options.SourceFiles |> Array.map Path.GetFileNameWithoutExtension |> Array.sort |> List.ofArray)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``A cancelled check runs no further rule and leaves no partial results`` useTransparentCompiler =
    let analyzer =
        compileAnalyzerModule
            "FcsCancelAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "CAN0001" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  match System.AppDomain.CurrentDomain.GetData "FcsCancelAnalyzer" with
                  | :? System.Threading.CancellationTokenSource as cancellation -> cancellation.Cancel()
                  | _ -> ()

                  c.Report "Checked")
          }
          rule "CAN0002" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  let cancellationToken = c.CancellationToken

                  if cancellationToken.IsCancellationRequested then
                      System.AppDomain.CurrentDomain.SetData("FcsCancelAnalyzer", "ran after cancellation")

                  c.Report "Checked")
          } ]
"""

    let checker = FSharpChecker.Create(useTransparentCompiler = useTransparentCompiler)
    let options = createProjectOptions [ "module M\nlet a = \"\"" ] [ "--analyzer:" + analyzer ]
    let file = options.SourceFiles[0]
    let check () = checker.ParseAndCheckFileInProject(file, 0, SourceText.ofString (File.ReadAllText file), options)
    use cancellation = new System.Threading.CancellationTokenSource()
    System.AppDomain.CurrentDomain.SetData("FcsCancelAnalyzer", cancellation)

    try
        Assert.ThrowsAny<System.OperationCanceledException>(fun () -> Async.RunSynchronously(check (), cancellationToken = cancellation.Token) |> ignore)
        |> ignore

        Assert.Same(cancellation, System.AppDomain.CurrentDomain.GetData "FcsCancelAnalyzer")
    finally
        System.AppDomain.CurrentDomain.SetData("FcsCancelAnalyzer", null)

    fileDiagnostics checker options file |> findings |> shouldEqual [ "CAN0001 (2,8) Checked"; "CAN0002 (2,8) Checked" ]

[<Fact>]
let ``Checked calls link written pipelines to the called function`` () =
    let analyzer =
        compileAnalyzerModule
            "PipelineLinkAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "LNK0001" {
              onTyped (fun (c: Context<IFSharpExprCall>) ->
                  if c.Node.Member.TryFullName = Some "Microsoft.FSharp.Collections.Seq.length" then
                      let syntax = c.Node.Syntax |> Option.map _.SourceText |> Option.defaultValue "none"
                      let argument =
                          match c.Node.Args with
                          | [ :? IFSharpExprCoerce ] -> "coerced"
                          | _ -> "other"
                      c.Report $"{syntax} | {argument}")
          } ]
"""

    let options = createProjectOptions [ "module M\nlet a = Seq.length [ 1 ]\nlet b = [ 1 ] |> Seq.length" ] [ "--analyzer:" + analyzer ]
    projectDiagnostics (FSharpChecker.Create()) options
    |> findings
    |> shouldEqual [ "LNK0001 (2,8) Seq.length [ 1 ] | coerced"; "LNK0001 (3,17) Seq.length | coerced" ]