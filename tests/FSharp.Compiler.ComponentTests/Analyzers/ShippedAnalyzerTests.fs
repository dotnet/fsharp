// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module Analyzers.ShippedAnalyzerTests

#nowarn "57"

open System
open System.IO
open Xunit
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Diagnostics.ExtendedData
open FSharp.Test
open FSharp.Test.Compiler

let private assembly name =
    Path.Combine(AppContext.BaseDirectory, $"FSharp.Analyzers.{name}.dll")

let private check name (sources: (string * string) list) (inputs: (string * string option) list) options =
    let directory = TestFramework.createTemporaryDirectory().FullName

    let files =
        [
            for path, text in sources do
                let path = Path.Combine(directory, path)
                yield SourceCodeFileKind.Create(path, text)
        ]

    let additional =
        [
            for path, text in inputs do
                let path = Path.Combine(directory, path)

                match text with
                | Some text -> File.WriteAllText(path, text)
                | None -> ()

                if Path.GetExtension path = ".editorconfig" || Path.GetExtension path = ".globalconfig" then
                    yield "--analyzerconfig:" + path
                yield "--additionalfile:" + path
        ]

    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(
            Compilation.CreateFromSources(files, Library, Array.ofList ("--analyzer:" + assembly name :: additional @ options),
                                          outputDirectory = DirectoryInfo directory),
            true
        )

    Assert.Empty(
        diagnostics
        |> Array.filter (fun diagnostic ->
            diagnostic.ErrorNumberPrefix = "FS"
            && diagnostic.Severity = FSharpDiagnosticSeverity.Error)
    )

    diagnostics
    |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberPrefix <> "FS")

[<Theory>]
[<InlineData("T:System.Random; Use the project RNG", "let value () = System.Random()", "Use the project RNG")>]
[<InlineData("N:System.Collections; Use an immutable list", "let value () = System.Collections.Generic.List<int>()", "Use an immutable list")>]
[<InlineData("T:System.Collections.Generic.List`1; Use an immutable list",
             "let value () = System.Collections.Generic.List<int>()",
             "Use an immutable list")>]
[<InlineData("T:System.Random; Use an abstraction", "let value = typeof<System.Random>", "Use an abstraction")>]
[<InlineData("F:System.String.Empty; Use a literal", "let value = System.String.Empty", "Use a literal")>]
[<InlineData("M:System.Activator.CreateInstance``1; Use a factory", "let value () = System.Activator.CreateInstance<int>()", "Use a factory")>]
[<InlineData("T:System.ObsoleteAttribute; Use project guidance", "[<System.Obsolete>]\nlet value = 1", "Use project guidance")>]
[<InlineData("P:System.DateTime.Now; Pass a clock", "let value () = System.DateTime.Now", "Pass a clock")>]
[<InlineData("M:System.Object.ToString; Do not stringify",
             "type C() = override _.ToString() = \"C\"\nlet value (c:C) = c.ToString()",
             "Do not stringify")>]
[<InlineData("M:M.Mid.Run; Use the base contract",
             "[<AbstractClass>]\ntype Base() = abstract Run: unit -> unit\ntype Mid() = inherit Base(); override _.Run() = ()\ntype Leaf() = inherit Mid(); override _.Run() = ()\nlet value (c:Leaf) = c.Run()",
             "Use the base contract")>]
[<InlineData("M:M.|Even|Odd|(System.Int32); Use a predicate",
             "let (|Even|Odd|) value = if value % 2 = 0 then Even else Odd\nlet value = match 1 with Even -> 0 | Odd -> 1",
             "Use a predicate")>]
let ``Banned API package checks constructors properties and overrides`` banned code message =
    let diagnostics =
        check "BannedApi" [ "M.fs", "module M\n" + code ] [ "BannedSymbols.txt", Some banned ] []

    let findings =
        diagnostics
        |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "RS0030")

    Assert.True(findings.Length > 0, diagnostics |> Array.map _.Message |> String.concat "\n")
    Assert.All(findings, fun diagnostic -> Assert.EndsWith(": " + message, diagnostic.Message))

[<Fact>]
let ``Banned union cases are reported at construction and patterns`` () =
    let diagnostics =
        check
            "BannedApi"
            [ "M.fs", "module M\ntype Choice = Blocked of int | Allowed\nlet make () = Blocked 1\nlet read = function Blocked n -> n | Allowed -> 0\n" ]
            [ "BannedSymbols.txt", Some "T:M.Choice.Blocked; Use Allowed" ]
            []

    Assert.Equal<int array>([| 3; 4 |], diagnostics |> Array.map _.StartLine |> Array.sort)
    Assert.All(diagnostics, fun diagnostic ->
        Assert.Equal("RS0030", diagnostic.ErrorNumberText)
        Assert.EndsWith(": Use Allowed", diagnostic.Message))

[<Fact>]
let ``A banned enclosing type takes precedence over a banned namespace`` () =
    let diagnostics =
        check
            "BannedApi"
            [ "M.fs", "namespace N\nmodule Outer =\n    type Inner() = class end\nmodule Use =\n    let value () = Outer.Inner()\n" ]
            [ "BannedSymbols.txt", Some "T:N.Outer; Use Outer\nN:N; Use N" ]
            []

    Assert.NotEmpty diagnostics
    Assert.All(diagnostics, fun diagnostic -> Assert.EndsWith(": Use Outer", diagnostic.Message))

[<Theory>]
[<InlineData("M.fs", "*.fs", "true", "", 1)>]
[<InlineData("M.g.fs", "*.fs", "true", "", 0)>]
[<InlineData("M.generated.fs", "*.fs", "True", "", 0)>]
[<InlineData("M.g.fs", "*.fs", "false", "", 1)>]
[<InlineData("M.g.fs", "*.fs", "true", "generated_code = false", 1)>]
[<InlineData("M.fs", "*.fs", "true", "generated_code = true", 0)>]
[<InlineData("M.g.fs", "Other.fs", "true", "", 1)>]
let ``Banned generated-file exclusion uses scoped host options`` (file: string) (section: string) (enabled: string) (generated: string) (expected: int) =
    let diagnostics =
        check "BannedApi" [ file, "module M\nlet value () = System.DateTime.Now" ]
            [ "BannedSymbols.txt", Some "P:System.DateTime.Now"
              ".editorconfig", Some $"root = true\n[{section}]\ndotnet_banned_api_analyzer.exclude_generated_code = {enabled}\n{generated}" ] []
    Assert.Equal(expected, diagnostics |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "RS0030") |> Array.length)

[<Theory>]
[<InlineData("T:M.Hidden", "type Hidden() = class end\nlet value () = let _ = Hidden() in 1")>]
[<InlineData("M:M.hidden", "let hidden () = 42\nlet value () = hidden()")>]
[<InlineData("P:M.Hidden.Field", "type Hidden = { Field:int }\nlet value () = ({ Field = 42 }:Hidden).Field")>]
[<InlineData("T:M.Hidden.Blocked", "type Hidden = Blocked of int\nlet value () = let _ = Blocked 1 in 1")>]
let ``Banned symbol identities include declarations hidden by signatures`` id implementation =
    let diagnostics =
        check "BannedApi"
            [ "M.fsi", "module M\nval value: unit -> int"
              "M.fs", "module M\n" + implementation ]
            [ "BannedSymbols.txt", Some id ] []
    Assert.NotEmpty diagnostics
    Assert.All(diagnostics, fun diagnostic -> Assert.Equal("RS0030", diagnostic.ErrorNumberText))

[<Theory>]
[<InlineData("F:System.String.Empty")>]
[<InlineData("M:System.Object.ToString")>]
[<InlineData("T:System.Random")>]
let ``Banned duplicate resolution does not require a use site`` id =
    let diagnostics =
        check "BannedApi" [ "M.fs", "module M\nlet value = 42" ]
            [ "BannedSymbols.txt", Some(id + "\n" + id) ] []
    Assert.Equal<string array>([| "RS0031" |], diagnostics |> Array.map _.ErrorNumberText)

[<Fact>]
let ``Banned inputs use path order strip comments and report resolved duplicates`` () =
    let diagnostics =
        check
            "BannedApi"
            [ "M.fs", "module M\nlet value () = System.DateTime.Now" ]
            [
                "BannedSymbols.z.txt", Some "P:System.DateTime.Now; second\nT:Not.A.Type\nT:Not.A.Type"
                "BannedSymbols.txt", Some "// rules\nP:System.DateTime.Now; first // comment\n"
                "Ignored.txt", Some "T:System.DateTime"
            ]
            []

    Assert.Single(
        diagnostics
        |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "RS0031")
    )
    |> ignore

    Assert.Contains(
        diagnostics,
        fun diagnostic ->
            diagnostic.ErrorNumberText = "RS0030"
            && diagnostic.Message.EndsWith(": first", StringComparison.Ordinal)
    )

[<Fact>]
let ``Public API signatures preserve currying and respect explicit signature files`` () =
    let diagnostics =
        check
            "PublicApi"
            [
                "M.fsi", "module Acme.M\nval curried : x:int -> y:int -> int\nval tupled : x:int * y:string -> bool\n"
                "M.fs", "module Acme.M\nlet curried x y = x + y\nlet tupled (x:int,y:string) = x = y.Length\nlet hidden = 1\n"
            ]
            [
                "PublicAPI.Shipped.txt", Some ""
                "PublicAPI.Unshipped.txt", Some "#nullable enable\n"
            ]
            []

    let findings =
        diagnostics
        |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "RS0016")

    Assert.Contains(findings, fun diagnostic -> diagnostic.Message.Contains "val Acme.M.curried : x:int -> y:int -> int")
    Assert.Contains(findings, fun diagnostic -> diagnostic.Message.Contains "val Acme.M.tupled : x:int * y:string -> bool")
    Assert.DoesNotContain(findings, fun diagnostic -> diagnostic.Message.Contains "hidden")
    Assert.All(findings, fun diagnostic -> Assert.EndsWith(".fsi", diagnostic.FileName))

[<Theory>]
[<InlineData("val M.deleted : int\n", "", "RS0017")>]
[<InlineData("*REMOVED*val M.value : int\n", "", "RS0024")>]
[<InlineData("", "module M\nmodule M\n", "RS0025")>]
[<InlineData("", "module M\n#nullable enable\n", "RS0024")>]
[<InlineData("", "*REMOVED*val M.value : int\n", "RS0050")>]
let ``Public API package validates baseline entries`` shipped unshipped expected =
    let diagnostics =
        check
            "PublicApi"
            [ "M.fs", "module M\nlet value = 1\n" ]
            [
                "PublicAPI.Shipped.txt", Some shipped
                "PublicAPI.Unshipped.txt", Some unshipped
            ]
            [ "--nowarn:RS0016" ]

    Assert.Contains(diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = expected)

[<Fact>]
let ``Public API removal markers cancel shipped entries`` () =
    let diagnostics =
        check
            "PublicApi"
            [ "M.fs", "module M\nlet kept = 1\n" ]
            [
                "PublicAPI.Shipped.txt", Some "module M\nval M.kept : int\nval M.removed : int\nval M.unrecorded : int\n"
                "PublicAPI.Unshipped.txt", Some "*REMOVED*val M.removed : int\n"
            ]
            []

    let diagnostic = Assert.Single diagnostics
    Assert.Equal("RS0017", diagnostic.ErrorNumberText)
    Assert.Contains("M.unrecorded", diagnostic.Message)

[<Theory>]
[<InlineData("RS0017", "RS0050")>]
[<InlineData("RS0050", "RS0017")>]
let ``Public API mismatch rules can be disabled independently`` enabled disabled =
    let diagnostics =
        check "PublicApi" [ "M.fs", "module M\nlet value = 1\n" ]
            [ "PublicAPI.Shipped.txt", Some "val M.deleted : int\n"
              "PublicAPI.Unshipped.txt", Some "*REMOVED*val M.value : int\n" ]
            [ "--nowarn:RS0016"; "--nowarn:" + disabled ]
    Assert.Equal<string array>([| enabled |], diagnostics |> Array.map _.ErrorNumberText)

[<Fact>]
let ``Public API bootstrap fixes create declared missing input files`` () =
    let diagnostics =
        check "PublicApi" [ "M.fs", "module M\nlet value = 1\n" ] [ "PublicAPI.Shipped.txt", None; "PublicAPI.Unshipped.txt", None ] []

    let findings =
        diagnostics
        |> Array.filter (fun diagnostic -> diagnostic.ErrorNumberText = "RS0016")

    Assert.NotEmpty findings

    for diagnostic in findings do
        let data = diagnostic.ExtendedData.Value :?> AnalyzerFixesExtendedData
        let _, edits = List.exactlyOne data.Fixes
        Assert.Equal(2, edits.Length)
        Assert.All(edits, fun edit -> Assert.True(edit.IsNewFile && edit.MergeLines))

[<Fact>]
let ``A single Public API fix preserves the last baseline line`` () =
    let baseline = "module M\r\nval M.kept : int"
    let diagnostics =
        check
            "PublicApi"
            [ "M.fs", "module M\nlet kept = 1\nlet value = 2\n" ]
            [ "PublicAPI.Shipped.txt", Some ""; "PublicAPI.Unshipped.txt", Some baseline ]
            []

    let diagnostic = Assert.Single diagnostics
    let data = diagnostic.ExtendedData.Value :?> AnalyzerFixesExtendedData
    let _, edits = List.exactlyOne data.Fixes
    let path = (List.exactlyOne edits).Range.FileName
    let accepted, refused =
        AnalyzerFixPlanner.planFiles id true (Map [ path, Some baseline ]) id [ edits ] System.Threading.CancellationToken.None

    Assert.Empty refused
    let edit = (AnalyzerFixPlanner.changes accepted)[path] |> List.exactlyOne
    let updated = baseline.Remove(edit.Start, edit.Finish - edit.Start).Insert(edit.Start, edit.NewText)
    Assert.Equal(baseline + "\r\nval M.value : int\r\n", updated)

[<Fact>]
let ``Public API keeps the compiler names of inferred type parameters`` () =
    let diagnostics =
        check "PublicApi" [ "M.fs", "module M\nlet id x = x\n" ] [ "PublicAPI.Shipped.txt", Some ""; "PublicAPI.Unshipped.txt", Some "" ] []

    Assert.Contains(diagnostics, fun diagnostic -> diagnostic.Message.Contains "'val M.id<'a> : x:'a -> 'a'")

[<Theory>]
[<InlineData(false, "PublicAPI.Unshipped.txt")>]
[<InlineData(true, "PublicAPI.Unshipped.net11.txt")>]
let ``Public API reports the missing file of an incomplete shipped and unshipped pair`` declared (missing: string) =
    let inputs =
        [
            "PublicAPI.Shipped.net11.txt", Some ""
            if declared then
                "PublicAPI.Unshipped.net11.txt", None
        ]

    let diagnostics =
        check "PublicApi" [ "M.fs", "module M\nlet value = 1\n" ] inputs [ "--nowarn:RS0016" ]

    let diagnostic = diagnostics |> Array.find (fun diagnostic -> diagnostic.ErrorNumberText = "RS0048")
    Assert.Equal(missing, Path.GetFileName diagnostic.Range.FileName)
    Assert.Contains($"'{missing}'", diagnostic.Message)
