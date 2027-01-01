// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module Analyzers.AnalyzerConfigTests

open System
open System.IO
open FSharp.Compiler.Diagnostics
open FSharp.Test
open FSharp.Test.Compiler
open Xunit

let private analyzer =
    lazy
        (compileAnalyzerModule
            "ConfigAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "CFG0001" { onSyntax (fun (c: Context<ISynConstString>) -> c.Report "Configured") }
          rule "CFG0002" { enabledByDefault false; onSyntax (fun (c: Context<ISynConstInt32>) -> c.Report "Opt-in") } ]
""")

let private checkWith analyzerPath source options (configs: (string * string) list) =
    let directory = TestFramework.createTemporaryDirectory()

    let configs =
        [ for name, text in configs do
              let path = Path.Combine(directory.FullName, name)
              Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore
              File.WriteAllText(path, text)
              yield "--analyzerconfig:" + path ]

    let sourceFile = Path.Combine(directory.FullName, "nested", "Code.fs")
    Directory.CreateDirectory(Path.GetDirectoryName sourceFile) |> ignore

    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(
            Compilation.Create(
                sourceFile,
                source,
                Library,
                options =
                    [| if analyzerPath <> "" then yield "--analyzer:" + analyzerPath
                       yield! options
                       yield! configs |],
                outputDirectory = DirectoryInfo(Path.GetDirectoryName sourceFile)
            ),
            true
        )

    [ for d in diagnostics ->
          if d.ErrorNumberText = "AD0001" then $"{d.Severity} {d.ErrorNumberText}: {d.Message}"
          else $"{d.Severity} {d.ErrorNumberText}" ]

let private check source options configs = checkWith analyzer.Value source options configs

let private suppressionAnalyzer =
    lazy
        (compileAnalyzer "SuppressionAnalyzer" """
module SuppressionAnalyzer
open System.IO
open FSharp.Analyzers
[<AnalyzerExport>]
let register () =
    configured [ "SUP0001" ] (fun project ->
        let invoked view file =
            File.AppendAllText(project.AdditionalFiles.Head.Path, Path.GetFileName(file: string) + ":" + view + "\n")
            failwith "Invoked"
        [ rule "SUP0001" {
              onSyntax (fun (c: Context<ISynConstInt32>) -> invoked "syntax" c.File.Path)
              onTyped (fun (c: Context<IFSharpExprConst>) -> invoked "typed" c.File.Path)
          } ])
""")

[<Theory>]
[<InlineData("--nowarn:SUP0001", "", "", false, "")>]
[<InlineData("--nowarn:SUP0001", "#warnon \"SUP0001\"", "", false, "Code.fs")>]
[<InlineData("--nowarn:SUP0001", "#warnon \"OTHER0001\"", "", false, "")>]
[<InlineData("--nowarn:SUP0001", "#warnon \"SUP0001\"", "none", false, "")>]
[<InlineData("", "", "none", false, "")>]
[<InlineData("", "", "none", true, "Code.fs")>]
[<InlineData("--nowarn:SUP0001", "", "none", true, "")>]
[<InlineData("--warnaserror:SUP0001", "", "none", false, "A.fs,Code.fs")>]
[<InlineData("--warnaserror-:SUP0001", "", "none", false, "")>]
[<InlineData("", "", "silent", false, "A.fs,Code.fs")>]
[<InlineData("", "", "warning", false, "A.fs,Code.fs")>]
let ``Suppressed rules do not invoke callbacks unless a file enables them`` option directive severity nearer expected =
    for globalConfig in (if severity = "" then [ false ] else [ false; true ]) do
        let directory = TestFramework.createTemporaryDirectory()
        Directory.CreateDirectory(Path.Combine(directory.FullName, "nested")) |> ignore
        let marker = Path.Combine(directory.FullName, "callbacks.txt")
        let configs =
            [ if severity <> "" then
                  yield (if globalConfig then ".globalconfig" else ".editorconfig"),
                        (if globalConfig then "is_global = true\n" else "[*.fs]\n")
                        + $"dotnet_diagnostic.SUP0001.severity = {severity}"
              if nearer then
                  yield Path.Combine("nested", ".editorconfig"), "[Code.fs]\ndotnet_diagnostic.SUP0001.severity = warning" ]
        let sources =
            [ for name, source in [ "A.fs", "module A\nlet a = 1"; Path.Combine("nested", "Code.fs"), $"module Code\n{directive}\nlet b = 2" ] do
                  let path = Path.Combine(directory.FullName, name)
                  File.WriteAllText(path, source)
                  yield SourceCodeFileKind.Create path ]
        let options =
            [ yield "--analyzer:" + suppressionAnalyzer.Value
              yield "--additionalfile:" + marker
              if option <> "" then yield option
              for name, text in configs do
                  let path = Path.Combine(directory.FullName, name)
                  File.WriteAllText(path, text)
                  yield "--analyzerconfig:" + path ]
        let diagnostics, _, _ =
            CompilerAssertHelpers.rawCompile (Path.Combine(directory.FullName, "Consumer.dll")) false
                (Array.ofList options) Utilities.TargetFramework.Current sources
        let expected =
            [ if expected <> "" then
                  for file in expected.Split ',' do
                      for view in [ "syntax"; "typed" ] -> file + ":" + view ]
            |> List.sort
        let actual = if File.Exists marker then File.ReadAllLines marker |> Array.toList |> List.sort else []
        Assert.Equal<string list>(expected, actual)
        Assert.Equal(expected.Length, diagnostics |> Array.filter (fun d -> d.ErrorNumberText = "AD0001") |> Array.length)
        Assert.DoesNotContain(diagnostics, fun d -> d.ErrorNumberPrefix = "FS" && d.Severity = FSharpDiagnosticSeverity.Error)

[<Theory>]
[<InlineData("none", "")>]
[<InlineData("silent", "Hidden CFG0001")>]
[<InlineData("suggestion", "Info CFG0001")>]
[<InlineData("warning", "Warning CFG0001")>]
[<InlineData("error", "Error CFG0001")>]
[<InlineData("default", "Warning CFG0001")>]
[<InlineData("WaRnInG", "Warning CFG0001")>]
let ``Editorconfig sets diagnostic severity`` severity expected =
    let actual =
        check "module M\nlet a = \"\"" [] [ ".editorconfig", $"[*.{{fs,fsx}}]\ndotnet_diagnostic.CFG0001.severity = {severity}" ]

    Assert.Equal(expected, String.concat "\n" actual)

[<Theory>]
[<InlineData("warning", "--warnaserror+", "", "Error CFG0001")>]
[<InlineData("suggestion", "--warnaserror+", "", "Info CFG0001")>]
[<InlineData("none", "--warnaserror:CFG0001", "", "Error CFG0001")>]
[<InlineData("error", "--nowarn:CFG0001", "", "")>]
[<InlineData("error", "--warnaserror-:CFG0001", "", "Warning CFG0001")>]
[<InlineData("default", "--warnaserror+", "", "Error CFG0001")>]
[<InlineData("error", "", "#nowarn \"CFG0001\"", "")>]
[<InlineData("none", "", "#warnon \"CFG0001\"", "")>]
let ``Explicit switches and source suppression take precedence over editorconfig`` severity option directive expected =
    let actual =
        check
            $"module M\n{directive}\nlet a = \"\""
            (if option = "" then [] else [ option ])
            [ ".editorconfig", $"[*.fs]\ndotnet_diagnostic.CFG0001.severity = {severity}" ]

    Assert.Equal(expected, String.concat "\n" actual)

[<Theory>]
[<InlineData("[*.fs]", "Error CFG0001")>]
[<InlineData("[nested/Code.fs]", "Error CFG0001")>]
[<InlineData("[nested/{Code,Other}.fs]", "Error CFG0001")>]
[<InlineData("[**/C?de.[f]s]", "Error CFG0001")>]
[<InlineData("[*.FS]", "Warning CFG0001")>]
[<InlineData("[Other.fs]", "Warning CFG0001")>]
let ``Roslyn section patterns are case sensitive`` section expected =
    Assert.Equal(
        [ expected ],
        check "module M\nlet a = \"\"" [] [ ".editorconfig", $"{section}\ndotnet_diagnostic.cfg0001.severity = error" ]
    )

[<Theory>]
[<InlineData(false, "Error CFG0001")>]
[<InlineData(true, "Warning CFG0001")>]
let ``Nested root editorconfigs discard parent sections`` root expected =
    Assert.Equal(
        [ expected ],
        check
            "module M\nlet a = \"\""
            []
            [ ".editorconfig", "[*.fs]\ndotnet_diagnostic.CFG0001.severity = error"
              "nested/.editorconfig", $"root = {string root |> _.ToLowerInvariant()}\n[Other.fs]\ndotnet_diagnostic.CFG0001.severity = none" ]
    )

[<Theory>]
[<InlineData("dotnet_analyzer_diagnostic.severity = error", "Error CFG0001")>]
[<InlineData("dotnet_analyzer_diagnostic.severity = none", "")>]
[<InlineData("dotnet_analyzer_diagnostic.severity = error\ndotnet_diagnostic.CFG0001.severity = suggestion", "Info CFG0001")>]
let ``Bulk configuration does not enable opt-in rules`` settings expected =
    let actual = check "module M\nlet a = \"\"\nlet b = 1" [] [ ".editorconfig", "[*.fs]\n" + settings ]
    Assert.Equal(expected, String.concat "\n" actual)

[<Theory>]
[<InlineData("none", "")>]
[<InlineData("suggestion", "Info FS0020")>]
[<InlineData("error", "Error FS0020")>]
let ``Compiler warnings accept the same per ID configuration`` severity expected =
    let actual =
        check "module M\nlet f () =\n    1\n    ()" [] [ ".editorconfig", $"[*.fs]\ndotnet_diagnostic.FS0020.severity = {severity}" ]

    Assert.Equal(expected, String.concat "\n" actual)

[<Theory>]
[<InlineData("absent", "--nowarn:20", "#warnon 20", "Warning FS0020")>]
[<InlineData("default", "--nowarn:20", "#warnon 20", "Warning FS0020")>]
[<InlineData("warning", "--nowarn:20", "#warnon 20", "Warning FS0020")>]
[<InlineData("error", "--nowarn:20", "#warnon 20", "Error FS0020")>]
[<InlineData("suggestion", "--nowarn:20", "#warnon 20", "Info FS0020")>]
[<InlineData("silent", "--nowarn:20", "#warnon 20", "Hidden FS0020")>]
[<InlineData("none", "--nowarn:20", "#warnon 20", "")>]
[<InlineData("error", "--nowarn:20", "", "")>]
[<InlineData("error", "--nowarn:20", "#nowarn 20", "")>]
[<InlineData("default", "--warnaserror:20", "#warnon 20", "Error FS0020")>]
[<InlineData("warning", "--warnaserror+", "#warnon 20", "Error FS0020")>]
[<InlineData("error", "--warnaserror:20", "#nowarn 20", "")>]
[<InlineData("none", "--warnaserror:20", "#nowarn 20", "")>]
[<InlineData("none", "--warnaserror:20", "#warnon 20", "Error FS0020")>]
[<InlineData("suggestion", "--warnaserror:20", "#warnon 20", "Error FS0020")>]
[<InlineData("error", "--warnaserror-:20", "#warnon 20", "Warning FS0020")>]
[<InlineData("warning", "--warnaserror-:20", "#warnon 20", "Warning FS0020")>]
[<InlineData("warning", "--warn:0", "#warnon 20", "Warning FS0020")>]
[<InlineData("error", "--warn:0", "#warnon 20", "Error FS0020")>]
[<InlineData("none", "--warn:0", "#warnon 20", "")>]
[<InlineData("error", "", "#nowarn 20", "")>]
[<InlineData("warning", "--nowarn:20", "#warnon 20\n#nowarn 20", "")>]
let ``Scoped compiler warning overrides retain configured severity precedence`` severity (flags: string) directive expected =
    let configs =
        if severity = "absent" then []
        else [ ".editorconfig", $"[*.fs]\ndotnet_diagnostic.FS0020.severity = {severity}" ]
    let options = flags.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries) |> Array.toList
    let actual = checkWith "" $"module M\n{directive}\nlet f () =\n    1\n    ()" options configs
    Assert.Equal(expected, String.concat "\n" actual)

[<Theory>]
[<InlineData(0, 1, "Error CFG0001")>]
[<InlineData(2, 1, "Info CFG0001")>]
[<InlineData(1, 1, "Warning CFG0001\nWarning FS3929")>]
let ``Global levels override lower levels and discard equal level conflicts`` firstLevel secondLevel expected =
    let actual =
        check
            "module M\nlet a = \"\""
            []
            [ "first.globalconfig", $"is_global = true\nglobal_level = {firstLevel}\ndotnet_diagnostic.CFG0001.severity = suggestion"
              "second.globalconfig", $"is_global = true\nglobal_level = {secondLevel}\ndotnet_diagnostic.CFG0001.severity = error" ]

    Assert.Equal(expected, actual |> List.sort |> String.concat "\n")

[<Theory>]
[<InlineData("warning", "Warning CFG0001")>]
[<InlineData("default", "Warning CFG0001")>]
[<InlineData("none", "")>]
let ``Per file configuration overrides global ID severity`` severity expected =
    let actual =
        check
            "module M\nlet a = \"\""
            []
            [ "global.editorconfig", "is_global = true\ndotnet_diagnostic.CFG0001.severity = error"
              ".editorconfig", $"[*.fs]\ndotnet_diagnostic.CFG0001.severity = {severity}" ]

    Assert.Equal(expected, String.concat "\n" actual)

[<Theory>]
[<InlineData("ID stays off", "dotnet_diagnostic.CFG0002.severity = none", "", "")>]
[<InlineData("ID opts in", "dotnet_diagnostic.CFG0002.severity = error", "", "Error CFG0002")>]
[<InlineData("warnon excludes bulk", "dotnet_analyzer_diagnostic.severity = error", "--warnon:CFG0002", "Warning CFG0002")>]
[<InlineData("promotion bypasses none", "dotnet_diagnostic.CFG0002.severity = none", "--warnaserror:CFG0002", "Error CFG0002")>]
let ``Explicit controls determine opt-in severity`` (_scenario: string) setting flag expected =
    let actual =
        check "module M\nlet a = 1" (if flag = "" then [] else [ flag ]) [ ".editorconfig", "[*.fs]\n" + setting ]

    Assert.Equal(expected, String.concat "\n" actual)

[<Fact>]
let ``Contexts expose typed file and global options without changing their values`` () =
    let allocationCheck =
#if NETCOREAPP
        """
                  let allocated = System.GC.GetAllocatedBytesForCurrentThread()
                  lookup ()
                  if System.GC.GetAllocatedBytesForCurrentThread() <> allocated then
                      failwith "Option lookup allocated"
"""
#else
        ""
#endif

    let optionsAnalyzer =
        compileAnalyzerModule
            "OptionsAnalyzer"
            $$"""
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "CFG0003" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  let lookup () =
                      for _ in 1..100 do
                          match c.Options.TryGetValue "dotnet_code_quality.CFG0003.methods" with
                          | ValueSome "MiXeD" -> ()
                          | _ -> failwith "Incorrect file option"
                  lookup ()
{{allocationCheck}}
                  match c.Options.TryGetValue "DOTNET_CODE_QUALITY.CFG0003.METHODS", c.GlobalOptions.TryGetValue "build_property.Name", c.Options.TryGetValue "missing" with
                  | ValueSome "MiXeD", ValueSome "ProjectName", ValueNone -> c.Report "Typed options"
                  | _ -> failwith "Incorrect options")
          } ]
"""

    Assert.Equal(
        [ "Warning CFG0003" ],
        checkWith
            optionsAnalyzer
            "module M\nlet a = \"\""
            []
            [ "global.editorconfig", "is_global = true\nbuild_property.Name = ProjectName\ndotnet_code_quality.CFG0003.methods = Global"
              ".editorconfig", "[*.fs]\ndotnet_code_quality.CFG0003.methods = MiXeD" ]
    )

[<Theory>]
[<InlineData("none", "")>]
[<InlineData("error", "Error FS3390")>]
let ``Configuration enables compiler diagnostics whose analysis is opt-in`` severity expected =
    let actual =
        check "module M\n/// <summary>\nlet f x = x" [] [ ".editorconfig", $"[*.fs]\ndotnet_diagnostic.FS3390.severity = {severity}" ]

    Assert.Equal(expected, String.concat "\n" actual)

[<Theory>]
[<InlineData("dotnet_analyzer_diagnostic.severity = error", "Warning CFG0004")>]
[<InlineData("dotnet_diagnostic.CFG0004.severity = error", "Error CFG0004")>]
let ``Bulk options do not configure diagnostics without a source location`` settings expected =
    let projectAnalyzer =
        compileAnalyzer
            "ProjectConfigAnalyzer"
            """module ProjectConfigAnalyzer
open FSharp.Analyzers
[<AnalyzerExport>]
let register () = analyzer [ rule "CFG0004" { onProject (fun (c: Context<IFSharpProject>) -> c.Report "Project") } ]
"""

    Assert.Equal(
        [ expected ],
        checkWith projectAnalyzer "module M" [] [ "global.editorconfig", "is_global = true\n" + settings ]
    )

[<Theory>]
[<InlineData("")>]
[<InlineData("#line 100 \"Elsewhere.fs\"")>]
let ``Line directives preserve physical file configuration`` directive =
    let actual =
        check
            $"module M\n{directive}\nlet f () =\n    \"\"\n    ()"
            []
            [ ".editorconfig", "[Code.fs]\ndotnet_diagnostic.CFG0001.severity = error\ndotnet_diagnostic.FS0020.severity = error" ]

    Assert.Equal<string list>([ "Error CFG0001"; "Error FS0020" ], List.sort actual)

[<Fact>]
let ``Invalid severities are reported without analyzers or source diagnostics`` () =
    Assert.Equal(
        [ "Warning FS3927" ],
        checkWith "" "module M" [] [ ".editorconfig", "[*.fs]\ndotnet_diagnostic.FS0020.severity = invalid" ]
    )

[<Theory>]
[<InlineData("none")>]
[<InlineData("suggestion")>]
[<InlineData("error")>]
let ``Explicit per ID warning options exclude bulk severity`` severity =
    Assert.Equal(
        [ "Warning CFG0001" ],
        check
            "module M\nlet a = \"\""
            [ "--warnaserror-:CFG0001" ]
            [ ".editorconfig", $"[*.fs]\ndotnet_analyzer_diagnostic.severity = {severity}" ]
    )

[<Theory>]
[<InlineData("Info", "")>]
[<InlineData("Hidden", "")>]
[<InlineData("Info", "error")>]
[<InlineData("Hidden", "error")>]
let ``Warning level zero filters informational and hidden diagnostics`` defaultSeverity configured =
    let levelAnalyzer =
        compileAnalyzer
            ("ConfigLevel" + defaultSeverity)
            $"""module ConfigLevelAnalyzer
open FSharp.Analyzers
[<AnalyzerExport>]
let register () = analyzer [ rule "CFG0005" {{ severity Severity.{defaultSeverity}; onSyntax (fun (c: Context<ISynConstString>) -> c.Report "Level") }} ]
"""

    Assert.Empty(
        checkWith
            levelAnalyzer
            "module M\nlet a = \"\""
            [ "--warn:0" ]
            [ if configured <> "" then ".editorconfig", $"[*.fs]\ndotnet_diagnostic.CFG0005.severity = {configured}" ]
    )

[<Theory>]
[<InlineData("--nowarn:3926")>]
[<InlineData("--nowarn:AnalyzerConfigReadError")>]
let ``Unreadable analyzer configs are unsuppressible compiler errors`` option =
    let missing = Path.Combine(TestFramework.createTemporaryDirectory().FullName, "missing.editorconfig")
    Assert.Equal([ "Error FS3926" ], checkWith "" "module M" [ "--analyzerconfig:" + missing; option ] [])

[<FactForDESKTOP>]
let ``Desktop compiler reads analyzer configs at long Windows paths`` () =
    let directory = TestFramework.createTemporaryDirectory().FullName
    let outer = Path.Combine(directory, String('a', 160))
    let inner = Path.Combine(outer, String('b', 160))
    let config = Path.Combine(inner, "test.globalconfig")
    let source = Path.Combine(directory, "Test.fs")
    Directory.CreateDirectory(@"\\?\" + inner) |> ignore

    try
        File.WriteAllText(@"\\?\" + config, "is_global = true\ndotnet_diagnostic.FS0020.severity = error")
        File.WriteAllText(source, "module M\nlet f () =\n    true\n    ()")

        let result =
            runFscProcess
                [ "--typecheckonly"
                  "--nowarn:75"
                  "--preferreduilang:en-US"
                  "--analyzerconfig:" + config
                  source ]

        Assert.Contains("error FS0020:", result.StdErr)
    finally
        Directory.Delete(@"\\?\" + outer, true)
