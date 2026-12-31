// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
[<Xunit.Collection(nameof FSharp.Test.NotThreadSafeResourceCollection)>]
module FSharp.Compiler.Service.Tests.ShippedAnalyzerTests

open System
open System.IO

open FSharp.Analyzers
open FSharp.Analyzers.Testing
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text
open FSharp.Test.Compiler
open Xunit

let private assemblyName name = $"FSharp.Analyzers.{name}"
let private banned = "BannedSymbols.txt", "P:System.DateTime.Now; Pass a clock"
let private apiFiles = [ "PublicAPI.Shipped.txt", ""; "PublicAPI.Unshipped.txt", "" ]

let private forAnalyzer name files project =
    (TestProject.withAnalyzer (assemblyName name) project, files)
    ||> List.fold (fun project (file, text) -> TestProject.withAdditionalFile file text project)

let private withServiceAnalyzer name (files: (string * string) list) (options: FSharpProjectOptions) =
    let directory = Path.GetDirectoryName options.ProjectFileName
    let analyzer = Path.Combine(AppContext.BaseDirectory, assemblyName name + ".dll")

    { options with
        OtherOptions =
            [|
                yield! options.OtherOptions
                yield $"--analyzer:{analyzer}"
                for file, text in files do
                    let path = Path.Combine(directory, file)
                    File.WriteAllText(path, text)
                    yield $"--additionalfile:{path}"
            |]
    }

[<Theory>]
[<InlineData(false, "BannedApi", "RS0030")>]
[<InlineData(true, "BannedApi", "RS0030")>]
[<InlineData(false, "PublicApi", "RS0016")>]
[<InlineData(true, "PublicApi", "RS0016")>]
let ``Shipped analyzers run through file and project service checks`` transparent name expected =
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent)
    let source = "module M\nlet now () = System.DateTime.Now\n"
    let options = createProjectOptions [ source ] [] |> withServiceAnalyzer name (banned :: apiFiles)
    let _, file = parseAndCheckFileWith checker options.SourceFiles[0] 0 (SourceText.ofString source) options
    let project = checker.ParseAndCheckProject options |> Async.RunSynchronously

    for diagnostics in [ file.Diagnostics; project.Diagnostics ] do
        Assert.Contains(diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = expected)

[<Fact>]
let ``Banned API reports the typed use at its source range`` () =
    TestProject.ofSource "module M\nlet now () = {|RS0030:System.DateTime.Now|}\n"
    |> forAnalyzer "BannedApi" [ banned ]
    |> Analyzer.Verify

[<Fact>]
let ``Public API fixes add all missing lines to the unshipped baseline`` () =
    let project = TestProject.ofSource "module M\nlet value = 1\n" |> forAnalyzer "PublicApi" apiFiles
    let expected = project |> TestProject.withAdditionalFile "PublicAPI.Unshipped.txt" "module M\nval M.value : int\n"
    Analyzer.VerifyFix(project, expected)

#if NETCOREAPP
[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Public API file declarations preserve signature abbreviation and getter diagnostics`` paired =
    let signature =
        "module Library\ntype Alias = string\ntype C =\n    new: unit -> C\n    member Value: int with get, set\nval value: Alias\n"

    let implementation =
        "module Library\ntype Alias = string\ntype C() =\n    member _.Value with get() = 42 and set(value: int) = ()\nlet value: Alias = \"a\"\nlet private hidden = 42\n"

    let files =
        [
            if paired then
                yield "Library.fsi", signature
            yield "Library.fs", implementation
        ]

    let findings = TestProject.ofFiles files |> forAnalyzer "PublicApi" apiFiles |> Analyzer.Check

    Assert.DoesNotContain(findings, fun finding -> finding.Severity = Severity.Error || finding.Id = "AD0001" || finding.Id = "FS3932")
    let missing = findings |> List.filter (fun finding -> finding.Id = "RS0016")

    for count, text in [ 1, "type Library.Alias"; 1, "type Library.C "; 1, "Library.C.Value"; 1, "val Library.value"; 0, "get_Value"; 0, "set_Value"; 0, "Library.hidden" ] do
        Assert.Equal(count, missing |> List.filter (fun finding -> finding.Message.Contains(text, StringComparison.Ordinal)) |> List.length)

    Assert.All(missing, fun finding -> Assert.Equal((if paired then "Library.fsi" else "Library.fs"), finding.File))

    let expected = missing |> List.map (fun finding -> finding.File, finding.Message) |> Set.ofList

    for transparent in [ false; true ] do
        let checker = FSharpChecker.Create(useTransparentCompiler = transparent)
        let options = createProjectOptionsFromNamedSources files [] |> withServiceAnalyzer "PublicApi" apiFiles
        let result = checker.ParseAndCheckProject options |> Async.RunSynchronously
        Assert.DoesNotContain(result.Diagnostics, fun d -> d.Severity = FSharpDiagnosticSeverity.Error || d.ErrorNumberText = "AD0001")

        let actual =
            [ for d in result.Diagnostics do if d.ErrorNumberText = "RS0016" then Path.GetFileName d.FileName, d.Message ]
            |> Set.ofList

        Assert.Equal<Set<string * string>>(expected, actual)

[<Theory>]
[<InlineData("module Extensions\nopen Lib\ntype C with member _.Extra = 2\n", "Extra")>]
[<InlineData("module Current\nlet ``odd name`` = 2\n", "odd name")>]
let ``Public API file filtering retains extensions and escaped names`` current (expected: string) =
    let checker = FSharpChecker.Create()
    let options =
        createProjectOptions [ "namespace Lib\ntype C() = member _.Value = 1\n"; current ] []
        |> withServiceAnalyzer "PublicApi" apiFiles

    let _, result = parseAndCheckFileWith checker options.SourceFiles[1] 0 (SourceText.ofString current) options
    Assert.Contains(result.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "RS0016" && diagnostic.Message.Contains(expected, StringComparison.Ordinal))
    Assert.DoesNotContain(result.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "RS0016" && diagnostic.FileName <> options.SourceFiles[1])

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Public API visibility cache follows each edited declaration tree`` transparent =
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent)
    let source access = $"module M\ntype {access}C() = member _.Value = 42\n"
    let options = createProjectOptions [ source "private " ] [] |> withServiceAnalyzer "PublicApi" apiFiles

    for version, access, expected in [ 0, "private ", false; 1, "", true; 2, "private ", false ] do
        let _, result =
            parseAndCheckFileWith checker options.SourceFiles[0] version (SourceText.ofString (source access)) options
        Assert.DoesNotContain(result.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "AD0001")
        let reported =
            result.Diagnostics
            |> Array.exists (fun diagnostic -> diagnostic.ErrorNumberText = "RS0016" && diagnostic.Message.Contains("M.C.Value", StringComparison.Ordinal))
        Assert.Equal(expected, reported)

[<Fact>]
let ``Public API file checks do not format unrelated signatures`` () =
    let measure count withAnalyzer =
        let checker = FSharpChecker.Create()
        let previous =
            "module Previous\n"
            + ([ for index in 1 .. count -> $"let value{index} (x: int) (s: string) = if x > {index} then s else string x\n" ]
               |> String.concat "")
        let current version = $"module Current\nlet value = {version}\n"
        let options = createProjectOptions [ previous; current 0 ] []
        let options = if withAnalyzer then withServiceAnalyzer "PublicApi" apiFiles options else options
        let initial = checker.ParseAndCheckProject options |> Async.RunSynchronously
        Assert.DoesNotContain(initial.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "AD0001")

        [ for version in 1 .. 3 do
              let before = GC.GetTotalAllocatedBytes true
              let _, result =
                  parseAndCheckFileWith checker options.SourceFiles[1] version (SourceText.ofString (current version)) options
              let allocated = GC.GetTotalAllocatedBytes true - before
              Assert.DoesNotContain(result.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "AD0001")
              if withAnalyzer then
                  Assert.Contains(result.Diagnostics, fun diagnostic -> diagnostic.ErrorNumberText = "RS0016")
              yield allocated ]
        |> List.min

    let small = measure 50 true - measure 50 false
    let large = measure 4000 true - measure 4000 false
    Assert.True(large <= small + 2_000_000L, $"Public API overhead: 50 preceding bindings {small} B; 4000 preceding bindings {large} B")
#endif
