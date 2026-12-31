// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module Analyzers.AnalyzerHostTests

#nowarn "57" // FSharpDiagnostic.ExtendedData is experimental

open System
open System.IO
open Xunit
open FSharp.Test
open FSharp.Test.Compiler

let private analyzer =
    lazy
        (compileAnalyzerModule
            "TestAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "APP0001" { onSyntax (fun (c: Context<ISynConstString>) -> if Some c.Node.Text = Some "" then c.Report "Use String.Empty") }
          rule "APP 2" { onSyntax (fun (c: Context<ISynExpr>) -> if c.Span.StartLine = 3 then failwith "kaboom") }
          rule "APP0003" { onSyntax (fun (c: Context<ISynExpr>) -> if c.Span.StartLine = 3 then c.Report "Line 3") } ]
""")

let private checkedDiagnostics (source: string) options =
    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(Compilation.Create(source, Library, List.toArray options), true)

    diagnostics

let private renderDiagnostics (diagnostics: FSharp.Compiler.Diagnostics.FSharpDiagnostic[]) =
    diagnostics
    |> Array.map (fun d -> $"{d.Severity} {d.ErrorNumberText} ({d.StartLine},{d.StartColumn}-{d.EndLine},{d.EndColumn}) {d.Message}")
    |> String.concat "\n"

let private diagnostics source options = checkedDiagnostics source options |> renderDiagnostics

let private flags (options: string) =
    options.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries) |> List.ofArray

[<Theory>]
[<InlineData("",
             "Warning APP0001 (2,8-2,10) Use String.Empty\nWarning AD0001 (3,8-3,9) Analyzer rule 'APP 2' failed: kaboom\nWarning APP0003 (3,8-3,9) Line 3")>]
[<InlineData("--nowarn:APP0001", "Warning AD0001 (3,8-3,9) Analyzer rule 'APP 2' failed: kaboom\nWarning APP0003 (3,8-3,9) Line 3")>]
[<InlineData("--warnaserror+:APP0003",
             "Warning APP0001 (2,8-2,10) Use String.Empty\nWarning AD0001 (3,8-3,9) Analyzer rule 'APP 2' failed: kaboom\nError APP0003 (3,8-3,9) Line 3")>]
[<InlineData("--warnaserror+ --warnaserror-:AD0001",
             "Error APP0001 (2,8-2,10) Use String.Empty\nWarning AD0001 (3,8-3,9) Analyzer rule 'APP 2' failed: kaboom\nError APP0003 (3,8-3,9) Line 3")>]
[<InlineData("--warn:0 --warnon:APP0003", "Warning APP0003 (3,8-3,9) Line 3")>]
let ``Syntax analyzers report through compiler diagnostics`` (options: string, expected: string) =
    Assert.Equal(expected, diagnostics "module Consumer\nlet a = \"\"\nlet b = 1" ("--analyzer:" + analyzer.Value :: flags options))

[<Fact>]
let ``Hand-written rule registrations report like DSL rules`` () =
    let analyzer =
        compileAnalyzerModule
            "CustomAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ [ { new IRuleRegistration with
                member _.DiagnosticId = "CUS0001"
                member _.Descriptor = RuleDescriptor("CUS0001", "FSharp.Analyzers", "", "")
                member _.Severity = Severity.Warning
                member _.EnabledByDefault = true
                member _.View = AnalysisView.Syntax
                member _.SyntaxKinds = [ SyntaxKind.SynConstInt32 ]
                member _.TypedKinds = []
                member _.Invoke c = c.Report "Custom" } ] ]
"""

    Assert.Equal("Warning CUS0001 (2,8-2,9) Custom", diagnostics "module M\nlet a = 1" [ "--analyzer:" + analyzer ])

[<Theory>]
[<InlineData("IFSharpFile", "c.Node")>]
[<InlineData("IFSharpExprConst", "Typed.ancestors c.Node |> Seq.pick (function :? IFSharpFile as file -> Some file | _ -> None)")>]
let ``Typed navigation retains captured file metadata`` nodeType fileExpression =
    let analyzer =
        compileCapturedMetadataAnalyzer nodeType fileExpression
    let actual = checkedDiagnostics "module M\nopen System\nlet value = 42" [ "--analyzer:" + analyzer ]
    Assert.Equal<string array>([| "CAP0001" |], actual |> Array.map _.ErrorNumberText)

[<Fact>]
let ``Rule contexts are opaque structs with shared file and project state`` () =
    let analyzer =
        compileAnalyzer
            "ContextAnalyzer"
            """
module ContextAnalyzer

open System
open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    if not typeof<Context<ISyntaxNode>>.IsValueType then failwith "Context must be a struct"
    let mutable firstFile = None
    analyzer
        [ rule "CTX0001" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  let mutable cancellationToken = c.CancellationToken
                  cancellationToken.ThrowIfCancellationRequested()
                  if c.File.Path <> c.Span.FileName then failwith "Wrong file"
                  if not (c.File.SourceText.Contains "let a") then failwith "Missing source"
                  if String.IsNullOrEmpty c.Project.Directory then failwith "Missing project"
                  match firstFile with
                  | Some file when not (obj.ReferenceEquals(file, c.File)) -> failwith "File state was not shared"
                  | _ -> firstFile <- Some c.File
                  c.Report "Reported"
                  c.Emit(Diagnostic.create c.Span "Emitted"))
          } ]
"""

    Assert.Equal(
        "Warning CTX0001 (2,8-2,10) Reported\nWarning CTX0001 (2,8-2,10) Emitted\nWarning CTX0001 (3,8-3,10) Reported\nWarning CTX0001 (3,8-3,10) Emitted",
        diagnostics "module M\nlet a = \"\"\nlet b = \"\"" [ "--analyzer:" + analyzer ]
    )

[<Theory>]
[<InlineData("", "")>]
[<InlineData("--nowarn:OPT0001", "")>]
[<InlineData("--warnaserror+", "")>]
[<InlineData("--warnaserror:OPT0001",
             "Error OPT0001 (2,8-2,10) Syntax\nError OPT0001 (2,8-2,10) Typed\nError OPT0001 (0,0-0,0) Project")>]
[<InlineData("--warnon:OPT0001", "Warning OPT0001 (2,8-2,10) Syntax\nWarning OPT0001 (2,8-2,10) Typed\nWarning OPT0001 (0,0-0,0) Project")>]
[<InlineData("--warnon:OPT0001 --warnaserror:OPT0001",
             "Error OPT0001 (2,8-2,10) Syntax\nError OPT0001 (2,8-2,10) Typed\nError OPT0001 (0,0-0,0) Project")>]
let ``Disabled rules run only when explicitly enabled`` (options: string, expected: string) =
    let analyzer =
        compileAnalyzerModule
            "OptInAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "OPT0001" {
              onSyntax (fun (c: Context<ISynConstString>) -> c.Report "Syntax")
              onTyped (fun (c: Context<IFSharpExprConst>) -> c.Report "Typed")
              onProject (fun (c: Context<IFSharpProject>) -> c.Report "Project")
              enabledByDefault false
          } ]
"""

    Assert.Equal(expected, diagnostics "module M\nlet a = \"\"" ("--analyzer:" + analyzer :: flags options))

[<Fact>]
let ``Loaded analyzers leave in-memory script assemblies resolvable`` () =
    diagnostics "module M" [ "--analyzer:" + analyzer.Value ] |> ignore

    Fsx
        "type B() =\n    member _.Bind(x, f) = Option.bind f x\n    member _.Return x = Some x\nlet b = B()\nif b { let! x = Some 1 in return x } <> Some 1 then exit 1"
    |> runFsi
    |> shouldSucceed
    |> ignore

[<Theory>]
[<InlineData("", "Line 1\nLine 2")>]
[<InlineData("--flaterrors", "Line 1\u001DLine 2")>]
let ``Multi-line messages follow --flaterrors`` (options: string, expected: string) =
    let analyzer =
        compileAnalyzer
            "MultiLineAnalyzer"
            "module MultiLineAnalyzer\nopen FSharp.Analyzers\n[<AnalyzerExport>]\nlet register () = analyzer [ rule \"ML0001\" { onSyntax (fun (c: Context<IParsedInputImplFile>) -> c.Report \"Line 1\\nLine 2\") } ]"

    let messages =
        checkedDiagnostics "module M" ("--analyzer:" + analyzer :: flags options)
        |> Array.map _.Message

    Assert.Equal<string[]>([| expected |], messages)

[<Fact>]
let ``Hosted compilations leave analyzers replaceable, as Roslyn hosts do`` () =
    let path = compileAnalyzer "HostedAnalyzer" "module HostedAnalyzer"
    diagnostics "module M" [ "--analyzer:" + path ] |> ignore

    File.Delete path
    Assert.False(File.Exists path)

[<Fact>]
let ``Analyzer assemblies of other languages are skipped without loading, as csc skips them`` () =
    let missing =
        compileLibrary "Missing" [] "module Missing\ntype Base() = class end"
    let foreignName = "Foreign" + Guid.NewGuid().ToString("N")
    let foreign =
        compileLibrary foreignName [ "-r:" + missing ] "module Foreign\ntype Analyzer() = inherit Missing.Base()"

    let path =
        Path.Combine(TestFramework.createTemporaryDirectory().FullName, "Foreign.dll")

    File.Copy(foreign, path)
    let mutable loaded = false
    let onLoad =
        AssemblyLoadEventHandler(fun _ args ->
            if args.LoadedAssembly.GetName().Name = foreignName then loaded <- true)
    AppDomain.CurrentDomain.AssemblyLoad.AddHandler onLoad
    try
        Assert.Equal("", diagnostics "module M" [ "--analyzer:" + path ])
        Assert.False(loaded, "The host loaded a foreign analyzer assembly")
    finally
        AppDomain.CurrentDomain.AssemblyLoad.RemoveHandler onLoad

[<Fact>]
let ``Typed analyzers see resolved calls`` () =
    let analyzer =
        compileAnalyzerModule
            "TypedAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "TYP0001" {
              onTyped (fun (c: Context<IFSharpExprCall>) ->
                  let target = c.Node.Member.TryFullName
                  if target = Some "System.String.IsNullOrEmpty" then c.Report "Use String.IsNullOrWhiteSpace")
          } ]
"""

    Assert.Equal(
        "Warning TYP0001 (2,20-2,49) Use String.IsNullOrWhiteSpace",
        diagnostics "module M\nlet f (s: string) = System.String.IsNullOrEmpty s\nlet g (s: string) = s.Length" [ "--analyzer:" + analyzer ]
    )

[<Fact>]
let ``Typed analyzers see symbol uses`` () =
    let analyzer =
        compileAnalyzerModule
            "SymbolUseAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "USE0001" {
              onTyped (fun (c: Context<IFSharpSymbolUse>) ->
                  let name = c.Node.Symbol.TryFullName
                  if name = Some "Microsoft.FSharp.Collections.List.head" && c.Node.IsFromUse then
                      c.Report "Handle the empty list")
          } ]
"""

    Assert.Equal(
        "Warning USE0001 (2,8-2,17) Handle the empty list\nWarning USE0001 (3,8-3,17) Handle the empty list",
        diagnostics "module M\nlet f = List.head\nlet x = List.head [ 1 ]" [ "--analyzer:" + analyzer ]
    )

[<Fact>]
let ``Analyzer load failure is reported and compilation continues`` () =
    let missing = Path.Combine(Path.GetTempPath(), "missing-analyzer.dll")

    Assert.StartsWith(
        $"Warning FS3932 (0,0-0,0) Unable to load analyzer '{missing}'",
        diagnostics "module M\nlet x = 1" [ "--analyzer:" + missing ]
    )

[<Fact>]
let ``Analyzer dependencies load from the analyzer directory`` () =
    let helper =
        compileLibrary "AnalyzerHelper" [] "module AnalyzerHelper\nlet message = \"From helper\""

    let analyzer =
        compileAnalyzerWithOptions "DependentAnalyzer" [ "-r:" + helper ]
            """
module DependentAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer [ rule "DEP0001" { onSyntax (fun (c: Context<ISynConstString>) -> c.Report AnalyzerHelper.message) } ]
"""

    File.Copy(helper, Path.Combine(Path.GetDirectoryName analyzer, Path.GetFileName helper))

    Assert.Equal("Warning DEP0001 (2,8-2,10) From helper", diagnostics "module M\nlet a = \"\"" [ "--analyzer:" + analyzer ])

    // As the SDK passes every assembly of a package's analyzer folder, a dependency passed as an analyzer adds no rules,
    // even if it references the contracts.
    let contractsHelper =
        compileAnalyzerModule "ContractsHelper" "let severity = Severity.Warning"

    Assert.Equal(
        "Warning DEP0001 (2,8-2,10) From helper",
        diagnostics "module M\nlet a = \"\"" [ "--analyzer:" + analyzer; "--analyzer:" + helper; "--analyzer:" + contractsHelper ]
    )

[<Theory>]
[<InlineData("",
             "Info INF0001 (2,8-2,10) Info\nInfo EMT0001 (2,8-2,10) Emitted\nError FIX0001 (2,8-2,10) Fixable\nWarning AD0001 (2,8-2,10) Analyzer rule 'BAD0001' failed: The fix 'Overlap' has edits outside the analyzed source or declared additional files, invalid ranges, or overlapping edits.")>]
[<InlineData("--nowarn:INF0001 --warnaserror-:FIX0001",
             "Info EMT0001 (2,8-2,10) Emitted\nError FIX0001 (2,8-2,10) Fixable\nWarning AD0001 (2,8-2,10) Analyzer rule 'BAD0001' failed: The fix 'Overlap' has edits outside the analyzed source or declared additional files, invalid ranges, or overlapping edits.")>]
[<InlineData("--nowarn:FIX0001,AD0001", "Info INF0001 (2,8-2,10) Info\nInfo EMT0001 (2,8-2,10) Emitted")>]
let ``Rules choose severities and offer fixes`` (options: string, expected: string) =
    let analyzer =
        compileAnalyzerModule
            "FixAnalyzer"
            """
let private edit span text = { Span = span; NewText = text }
let private before (span: SourceSpan) = { span with EndLine = span.StartLine; EndColumn = span.StartColumn }

[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "INF0001" { severity Severity.Info; onSyntax (fun (c: Context<ISynConstString>) -> c.Report "Info") }
          rule "EMT0001" { severity Severity.Info; onSyntax (fun (c: Context<ISynConstString>) -> Diagnostic.create c.Span "Emitted" |> c.Emit) }
          rule "FIX0001" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  Diagnostic.create c.Span "Fixable"
                  |> Diagnostic.withSeverity Severity.Error
                  |> Diagnostic.withFix "Use String.Empty" [ edit c.Span "System.String.Empty"; edit (before c.Span) "id " ]
                  |> c.Emit)
          }
          rule "BAD0001" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  Diagnostic.create c.Span "Bad" |> Diagnostic.withFix "Overlap" [ edit c.Span "a"; edit c.Span "b" ] |> c.Emit)
          } ]
"""

    let source = "module M\nlet a = \"\""
    let actual = checkedDiagnostics source ("--analyzer:" + analyzer :: flags options)
    Assert.Equal(expected, renderDiagnostics actual)
    if options = "" then
        let fixes =
            actual
            |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "FIX0001")
            |> Array.pick (fun d ->
                match d.ExtendedData with
                | Some(:? FSharp.Compiler.Diagnostics.ExtendedData.AnalyzerFixesExtendedData as data) -> Some data.Fixes
                | _ -> None)
            |> List.map (fun (title, edits) -> title, [ for e in edits -> e.OldText, e.NewText ])
        Assert.Equal<(string * (string * string) list) list>([ "Use String.Empty", [ "", "id "; "\"\"", "System.String.Empty" ] ], fixes)

[<Theory>]
[<InlineData("module M\n#nowarn \"APP0001\"\nlet a = \"\"\n#warnon \"APP0001\"\nlet b = \"\"", "", "(5,8)")>]
[<InlineData("module M\nlet a = \"\"\n#warnon APP0001\nlet b = \"\"", "--nowarn:APP0001", "(4,8)")>]
[<InlineData("#nowarn APP0001 40\nmodule M\nlet a = \"\"", "", "")>]
let ``Analyzer IDs work in #nowarn and #warnon like compiler warning numbers`` (source: string, options: string, expected: string) =
    checkedDiagnostics source ("--analyzer:" + analyzer.Value :: flags options)
    |> Array.filter (fun d -> d.ErrorNumberText = "APP0001" || d.ErrorNumberText.StartsWith "FS")
    |> Array.map (fun d ->
        if d.ErrorNumberText = "APP0001" then
            $"({d.StartLine},{d.StartColumn})"
        else
            d.ErrorNumberText)
    |> String.concat " "
    |> fun actual -> Assert.Equal(expected, actual)

[<Theory>]
[<InlineData(true, true)>]
[<InlineData(false, true)>]
[<InlineData(true, false)>]
let ``Fixes may edit only the analyzed source and declared additional files`` exists authorized =
    let path =
        Path.Combine(TestFramework.createTemporaryDirectory().FullName, "PublicAPI.Unshipped.txt")

    if exists then
        File.WriteAllText(path, "existing\n")

    let analyzer =
        compileAnalyzerModule
            "AdditionalFixAnalyzer"
            $"""
[<AnalyzerExport>]
let register () =
    analyzer [ rule "EXT0001" {{
        onSyntax (fun (c: Context<ISynConstString>) ->
            let target = {{ c.Span with FileName = @"{path}"; StartLine = 1; StartColumn = 0; EndLine = 1; EndColumn = 0 }}
            Diagnostic.create c.Span "Track"
            |> Diagnostic.withFix "Track API" [ {{ Span = target; NewText = "val M.value : string\n" }}; {{ Span = c.Span; NewText = "System.String.Empty" }} ]
            |> c.Emit)
    }} ]
"""

    let diagnostics =
        checkedDiagnostics
            "module M\nlet value = \"\""
            [
                "--analyzer:" + analyzer
                if authorized then
                    "--additionalfile:" + path
            ]

    if authorized then
        let data =
            diagnostics
            |> Array.pick (fun diagnostic ->
                match diagnostic.ExtendedData with
                | Some(:? FSharp.Compiler.Diagnostics.ExtendedData.AnalyzerFixesExtendedData as data) -> Some data
                | _ -> None)

        let _, edits = List.exactlyOne data.Fixes
        Assert.Equal(2, edits.Length)
        let edit = edits |> List.find (fun edit -> edit.Range.FileName = path)
        Assert.Equal(not exists, edit.IsNewFile)
        Assert.False(String.IsNullOrEmpty edit.ContentHash)
        Assert.Equal("", edit.OldText)
    else
        Assert.Contains(diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "AD0001")

[<Fact>]
let ``Configured analyzers read additional files`` () =
    let analyzer =
        compileAnalyzer
            "BannedApiAnalyzer"
            """
module BannedApiAnalyzer

open System
open System.IO
open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    configured [ "BAN0001" ] (fun project ->
        let banned =
            set [
                for file in project.AdditionalFiles do
                    if Path.GetFileName file.Path = "BannedSymbols.txt" then
                        for line in file.Text.Split('\n') do
                            if line.Trim() <> "" then
                                line.Trim()
            ]

        [ rule "BAN0001" {
              onTyped (fun (c: Context<IFSharpSymbolUse>) ->
                  match c.Node.Symbol.TryFullName with
                  | Some name when banned.Contains name && c.Node.IsFromUse -> c.Report $"{name} is banned"
                  | _ -> ())
          } ])
"""

    let banned =
        Path.Combine(TestFramework.createTemporaryDirectory().FullName, "BannedSymbols.txt")

    let source =
        "module M\nlet now () = System.DateTime.Now\nlet write () = System.Console.WriteLine \"x\""

    let findings (symbols: string) =
        File.WriteAllText(banned, symbols)
        diagnostics source [ "--analyzer:" + analyzer; "--additionalfile:" + banned ]

    Assert.Equal(
        "Warning BAN0001 (2,13-2,32) System.DateTime.Now is banned\nWarning BAN0001 (3,15-3,39) System.Console.WriteLine is banned",
        findings "System.DateTime.Now\r\nSystem.Console.WriteLine\n"
    )

    Assert.Equal("Warning BAN0001 (2,13-2,32) System.DateTime.Now is banned", findings "System.DateTime.Now")

[<Fact>]
let ``Typed analyzers see signature files`` () =
    let analyzer =
        compileAnalyzerModule
            "SignatureAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "SIG0001" {
              onTyped (fun (c: Context<IFSharpSignatureFile>) ->
                  let opens = c.Node.OpenDeclarations.Length
                  let uses = c.Node.SymbolUses |> List.map (fun node -> node.Symbol.DisplayName)
                  c.Report (sprintf "%d open, uses %s" opens (String.concat "," uses)))
          } ]
"""

    let sources =
        [
            SourceCodeFileKind.Create("A.fsi", "module A\nopen System\nopen System.IO\nval f: String -> int")
            SourceCodeFileKind.Create("A.fs", "module A\nlet f (s: string) = s.Length")
        ]

    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(Compilation.CreateFromSources(sources, Library, [| "--analyzer:" + analyzer |]), true)

    Assert.Equal(
        "SIG0001 A.fsi(1,0) 2 open, uses A,System,System,IO,f,String,int",
        diagnostics
        |> Array.map (fun d -> $"{d.ErrorNumberText} {Path.GetFileName d.FileName}({d.StartLine},{d.StartColumn}) {d.Message}")
        |> String.concat "\n"
    )

[<Fact>]
let ``Project analyzers see every file and the assembly`` () =
    let analyzer =
        compileAnalyzerModule
            "ProjectAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "PRJ0001" {
              onProject (fun (c: Context<IFSharpProject>) ->
                  let references = c.Node.ReferencedAssemblies |> List.map _.SimpleName
                  let sources = c.Node.SourceFiles.Length
                  let core = List.contains "FSharp.Core" references
                  c.Report $"{c.Node.Children.Length} files, {sources} sources, FSharp.Core {core}"

                  let used =
                      set [
                          for node in Typed.descendantsOfType<IFSharpSymbolUse> c.Node do
                              if node.IsFromUse then
                                  yield! node.Symbol.TryFullName |> Option.toList
                      ]

                  for entity in c.Node.Assembly.Entities do
                      for value in entity.MembersFunctionsAndValues do
                          match value.TryFullName, value.TryDeclarationLocation with
                          | Some name, Some span when not (used.Contains name) -> Diagnostic.create span $"{name} is unused" |> c.Emit
                          | _ -> ())
          } ]
"""

    let sources =
        [
            SourceCodeFileKind.Create("A.fs", "module A\nlet used () = 1\nlet unused () = 2")
            SourceCodeFileKind.Create("B.fs", "module B\nlet run () = A.used ()")
        ]

    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(Compilation.CreateFromSources(sources, Library, [| "--analyzer:" + analyzer |]), true)

    Assert.Equal(
        "PRJ0001 commandLineArgs(0,0) 2 files, 2 sources, FSharp.Core True\nPRJ0001 B.fs(2,4) B.run is unused\nPRJ0001 A.fs(3,4) A.unused is unused",
        diagnostics
        |> Array.map (fun d -> $"{d.ErrorNumberText} {Path.GetFileName d.FileName}({d.StartLine},{d.StartColumn}) {d.Message}")
        |> String.concat "\n"
    )
