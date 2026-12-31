// Derived from dotnet/roslyn AnalyzerConfigTests.cs at da9878a16b492563fdcefc4259f2692fc07ddb24.
// Licensed to the .NET Foundation under one or more agreements; MIT license (License.txt).

module Analyzers.AnalyzerConfigConformanceTests

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.Globalization
open System.IO
open Xunit
open FSharp.Compiler.AnalyzerConfig

let private root = Path.Combine(Path.GetPathRoot __SOURCE_DIRECTORY__, "analyzer-config-conformance")
let private config name = Path.Combine(root, name)
let private source name = root.Replace('\\', '/') + "/" + name
let private options values = values |> Seq.map (fun (KeyValue(k, v)) -> k, v) |> Map.ofSeq
let private create (files: (string * string) list) = Configuration(files, fun _ -> ())

let globCases =
    [ "test.fs", "test.fs", "Test.fs;test.fsx"
      "*", "test.fs;dir/test.fs", ""
      "*.fs", "test.fs;dir/test.fs;.fs", "test.fsx"
      "a*b", "ab;acb;a.b", "a/b"
      "**.fs", "test.fs;dir/test.fs", "test.fsx"
      "a/**/b", "a/x/b;a/x/y/b", "a/b"
      "a?b", "a/b;acb", "ab;accb"
      @"a\.b", "a.b", "axb"
      @"a\*b", "a*b", "ab;acb"
      @"a\?b", "a?b", "acb"
      @"a\{b\}", "a{b}", "ab"
      @"a\,b", "a,b", "ab"
      "{cs,fs,vb}", "cs;fs;vb", "c;vs"
      "{a/b,c}", "a/b", "x/a/b;x/c"
      "{,a}", "a;", "b"
      "{abc}", "abc", "ab"
      "{a,{b,c}}d", "ad;bd;cd", "abcd"
      "{0..10}", "0;5;10;000005;-0", "-1;11;2147483648"
      "{10..0}", "0;5;10", "-1;11"
      "{-10..0}", "-10;-5;0;-000005", "1;-11;--0"
      "{-10..10}", "-10;-5;0;5;10", "-11;11"
      "a{-10..0}b{0..10}", "a0b0;a-5b10;a-0b-0", "a-11b0;a0b11"
      "{0..}", "0..", "0;0."
      "{0..A}", "0..A", "0"
      "*.[cf]s", "a.cs;a.fs", "a.vs"
      "*.[!cf]s", "a.vs;a.xs", "a.cs;a.fs"
      "*.[^cf]s", "a.^s;a.cs;a.fs", "a.xs"
      "[0-9]x", "0x;1x;9x", "yx;00x"
      "[!0-9]x", "yx", "0x;00x"
      "[ab0-9]x", "ax;bx;0x", "yx;0ax"
      "[[a]bc", "abc;[bc", "ab;bc"
      "[-ac]bd", "abd;cbd;-bd", "bbd"
      "[ac-]bd", "abd;cbd;-bd", "bbd"
      "[ab]]cd", "a]cd;b]cd", "acd;bcd"
      @"ab\[cd", "ab[cd", "abc;ab[[cd"
      @"[\]", "", "a"
      "{0..4294967295}", "", "0"
      "{abc", "", "abc"
      "a,b", "", "a,b"
      @"abc\", "", "abc" ]
    |> Seq.collect (fun (pattern, yes, no) ->
        seq {
            for path in yes.Split(';') do
                if yes <> "" then yield [| box pattern; box path; box true |]
            for path in no.Split(';') do
                if no <> "" then yield [| box pattern; box path; box false |]
        })

[<Theory; MemberData(nameof globCases)>]
let ``Roslyn section glob conformance`` (pattern: string) path expected =
    let set = create [ config ".editorconfig", $"[{pattern}]\nanswer = yes" ]
    Assert.Equal(expected, (set.OptionsForFile(source path)).ContainsKey "answer")

[<Theory>]
[<InlineData("  ; comment\n# comment\n[*.fs] # suffix\n a = value ; comment", "a", "value")>]
[<InlineData("[*.fs]\n A : one\n a = two", "A", "two")>]
[<InlineData("[*.fs]\nempty =", "empty", "")>]
[<InlineData("[*.fs]\nkey : ValUE", "key", "ValUE")>]
[<InlineData("[*.fs]\nkey : value # comment", "key", "value")>]
[<InlineData("[*.fs]\nkey : value;comment", "key", "value")>]
[<InlineData("[*.fs]\nno value\n= missing key\nok=yes", "ok", "yes")>]
[<InlineData("[*.fs]\n_k-e.y = valid", "_k-e.y", "valid")>]
[<InlineData("[*.fs]\na=b=c:d", "a", "b=c:d")>]
[<InlineData("[*.fs]\u0085key=value", "key", "value")>]
[<InlineData("[*.fs]\u2028key=value", "key", "value")>]
[<InlineData("[*.fs]\u2029key=value", "key", "value")>]
[<InlineData("[*.fs]\nkey = UnSeT", "key", "unset")>]
[<InlineData("[*.fs]\nindent_style = TaB", "indent_style", "tab")>]
[<InlineData("[*.fs]\nroot = TRUE", "root", "true")>]
[<InlineData("[*.fs]\nİTEM = value", "item", "value")>]
[<InlineData("[*.fs]\nſ = long-s", "s", null)>]
[<InlineData("[*.fs]\ninvalid key = ignored\nok = yes", "invalid key", null)>]
[<InlineData("global = ignored\n[]\na = ignored\n[*.fs]\nok = yes", "global", null)>]
let ``Roslyn property parsing conformance`` text key expected =
    let set = create [ config ".editorconfig", text ]
    let found, value = (set.OptionsForFile(source "test.fs")).TryGetValue key
    Assert.Equal((expected <> null), found)
    if found then Assert.Equal(expected, value)

let private roslynReport = function
    | Microsoft.CodeAnalysis.ReportDiagnostic.Default -> Report.Default
    | Microsoft.CodeAnalysis.ReportDiagnostic.Error -> Report.Error
    | Microsoft.CodeAnalysis.ReportDiagnostic.Warn -> Report.Warning
    | Microsoft.CodeAnalysis.ReportDiagnostic.Info -> Report.Info
    | Microsoft.CodeAnalysis.ReportDiagnostic.Hidden -> Report.Hidden
    | Microsoft.CodeAnalysis.ReportDiagnostic.Suppress -> Report.Suppress
    | value -> failwith $"Unexpected severity {value}"

let private diagnosticText = function
    | Diagnostic.InvalidSeverity(id, value, path) -> snd (FSComp.SR.analyzerConfigInvalidSeverity(id, value, path)) |> _.Text
    | Diagnostic.InvalidGlobalSection(name, path) -> snd (FSComp.SR.analyzerConfigInvalidGlobalSection(name, path)) |> _.Text
    | Diagnostic.MultipleGlobalKeys(key, section, paths) -> snd (FSComp.SR.analyzerConfigMultipleGlobalKeys(key, section, String.concat ", " paths)) |> _.Text

let private compareWithRoslyn (files: (string * string) list) paths =
    let actualDiagnostics = ResizeArray<string>()
    let expectedDiagnostics = ResizeArray<string>()
    let actual = Configuration(files, diagnosticText >> actualDiagnostics.Add)
    let configs = [| for path, text in files -> Microsoft.CodeAnalysis.AnalyzerConfig.Parse(text, path) |]
    let mutable creationDiagnostics = ImmutableArray<Microsoft.CodeAnalysis.Diagnostic>.Empty
    let expected = Microsoft.CodeAnalysis.AnalyzerConfigSet.Create(configs, &creationDiagnostics)
    let collect diagnostics =
        for diagnostic: Microsoft.CodeAnalysis.Diagnostic in diagnostics do
            expectedDiagnostics.Add(diagnostic.GetMessage CultureInfo.InvariantCulture)
    collect creationDiagnostics
    collect expected.GlobalConfigOptions.Diagnostics
    actual.ReportDiagnostics()
    Assert.Equal<Map<string, string>>(options expected.GlobalConfigOptions.AnalyzerOptions, options actual.GlobalOptions)
    for path in paths do
        let result = expected.GetOptionsForSourcePath path
        collect result.Diagnostics
        Assert.Equal<Map<string, string>>(options result.AnalyzerOptions, options (actual.OptionsForFile path))
        for id in [ "T0001"; "T0002"; "T0003"; "missing" ] do
            let severity =
                match result.TreeOptions.TryGetValue id with
                | true, severity -> ValueSome(roslynReport severity)
                | _ ->
                    match expected.GlobalConfigOptions.TreeOptions.TryGetValue id with
                    | true, severity -> ValueSome(roslynReport severity)
                    | _ -> ValueNone
            Assert.True((severity = actual.Severity(path, id, false, "")), $"Severity mismatch for {id} at {path}, files={files}")
    Assert.Equal<string list>(expectedDiagnostics |> Seq.sort |> Seq.toList, actualDiagnostics |> Seq.sort |> Seq.toList)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Generated config sets agree with pinned Roslyn on native and Unix-style paths`` unixPaths =
    let directory = if unixPaths then "/analyzer-config-conformance" else root
    let path name = directory.Replace('\\', '/') + "/" + name
    let patterns =
        [| "*.fs"; "*.{fs,fsx}"; "/src/**"; "**/a?.fs"; "[!A-Z]*.fs"; "{a,{b,c}}.fs"
           "src/file{-2..3}.fs"; "src/{a,b}/**"; @"a\#b.fs"; @"a\;b.fs"; @"file\[1\].fs"
           "src/./*.fs"; "src/**/x.fs"; "{bad"; "a,b"; "empty{}"; "{-2147483648..2147483647}" |]
    let values = [| "none"; "silent"; "suggestion"; "warning"; "error"; "default"; "refactoring"; "invalid"; "unset" |]
    let paths =
        [| for name in [ "a.fs"; "ab.fs"; "A.fs"; "x.fsx"; "src/a.fs"; "src/file-2.fs"; "src/file3.fs"
                         "src/a/x.fs"; "src/deep/x.fs"; "a#b.fs"; "a;b.fs"; "file[1].fs"; "src/../b.fs"
                         "src//a.fs"; "src\\a.fs"; "./c.fs"; "src/../../a.fs"; "src/a:b.fs"; "src///a.fs" ] -> path name |]
    let random = Random 17392
    for iteration in 0..249 do
        let isRoot = if iteration % 3 = 0 then "true" else "false"
        let namedPath = path "a.fs"
        let section () =
            $"[{patterns[random.Next patterns.Length]}]\nitem = VaLue{random.Next 5}\nindent_style = TaB\ndotnet_diagnostic.T0001.severity = {values[random.Next values.Length]}\n"
        let files =
            [ path ".editorconfig", ("root = TRUE\n" + section() + section())
              path "src/.editorconfig", ($"root = {isRoot}\n" + section())
              path ".globalconfig", $"global_level = {iteration % 4}\nproject = Global\ndotnet_diagnostic.T0002.severity = {values[random.Next values.Length]}\n"
              path "other.globalconfig", $"is_global = false\nglobal_level = {iteration % 3}\nproject = Other\n[{namedPath}]\nitem = Named\ndotnet_diagnostic.T0003.severity = warning\n" ]
        compareWithRoslyn files paths

[<Theory>]
[<InlineData("*.fs")>]
[<InlineData("/a?b.fs")>]
[<InlineData("relative.fs")>]
[<InlineData("/a{b,c}.fs")>]
[<InlineData(@"/a\*b.fs")>]
[<InlineData(@"/a\[b\].fs")>]
[<InlineData("/a/b/../c.fs")>]
[<InlineData("c:/a.fs")>]
[<InlineData(@"c\:/a.fs")>]
[<InlineData("//server/share/a.fs")>]
let ``Global section validity and escaping agree with Roslyn`` section =
    compareWithRoslyn
        [ config "global.editorconfig", $"is_global = false\n[{section}]\nitem = yes\ndotnet_diagnostic.T0001.severity = invalid" ]
        [ "/a*b.fs"; "/a[b].fs"; "/a/b/../c.fs"; "C:/a.fs"; "//server/share/a.fs" ]

[<Theory>]
[<InlineData(0, 0, 1)>]
[<InlineData(2, 1, 1)>]
[<InlineData(0, 1, 1)>]
[<InlineData(0, 1, 0)>]
[<InlineData(1, 1, 1)>]
let ``Only conflicts at the highest global level survive`` a b c =
    compareWithRoslyn
        [ for index, level in List.indexed [ a; b; c ] ->
              config $"global{index}.editorconfig",
              $"is_global = true\nglobal_level = {level}\nproject = value{index}\ndotnet_diagnostic.T0001.severity = error" ]
        [ source "a.fs" ]

[<Fact>]
let ``Unset preserves analyzer values and invalid severity leaves earlier severity`` () =
    let files =
        [ config ".editorconfig",
          "[*.fs]\nitem = value\ndotnet_diagnostic.T0001.severity = warning\n[a.fs]\nitem = UNSET\ndotnet_diagnostic.T0001.severity = unset" ]
    let set = create files
    Assert.Equal("unset", (set.OptionsForFile(source "a.fs"))["item"])
    Assert.Equal(ValueSome Report.Warning, set.Severity(source "a.fs", "T0001", false, ""))
    compareWithRoslyn files [ source "a.fs"; source "b.fs" ]

[<Fact>]
let ``Excessively nested choices are ignored without overflowing the compiler stack`` () =
    let text = "[" + String('{', 50000) + "a" + String('}', 50000) + "]\nitem=yes"
    Assert.Empty((create [config ".editorconfig", text]).OptionsForFile(source "a"))

[<Fact>]
let ``FCS does not reference any Roslyn assembly`` () =
    Assert.DoesNotContain(
        typeof<FSharp.Compiler.CodeAnalysis.FSharpChecker>.Assembly.GetReferencedAssemblies(),
        fun assembly -> assembly.Name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal)
    )
