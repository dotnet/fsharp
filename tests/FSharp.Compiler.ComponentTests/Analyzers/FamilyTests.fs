// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

/// Ports of community analyzer rules. Each Families/<ID> folder holds the rules, the cases they check and the expected findings.
module Analyzers.FamilyTests

#nowarn "57" // FSharpDiagnostic.ExtendedData is experimental

open System
open System.IO
open Xunit
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Diagnostics.ExtendedData
open FSharp.Compiler.Text
open FSharp.Test
open FSharp.Test.Compiler

let private root = Path.Combine(__SOURCE_DIRECTORY__, "Families")

let families: obj[] seq =
    [
        for family in Directory.GetDirectories root do
            let name = Path.GetFileName family
            if not (name.StartsWith("_", StringComparison.Ordinal)) then
                yield [| box name |]

                for variant in Directory.GetDirectories family -> [| box $"{name}/{Path.GetFileName variant}" |]
    ]

let private position (m: range) =
    $"({m.StartLine},{m.StartColumn}-{m.EndLine},{m.EndColumn})"

let private render (d: FSharpDiagnostic) =
    [
        $"{Path.GetFileName d.FileName}{position d.Range}: {d.Severity} {d.ErrorNumberText}: {d.Message}"
        match d.ExtendedData with
        | Some(:? AnalyzerFixesExtendedData as data) ->
            for title, edits in data.Fixes do
                match edits with
                | [] -> $"  fix {title}"
                | edit :: rest ->
                    $"  fix {title}: {position edit.Range} {edit.OldText} -> {edit.NewText}"
                    for edit in rest do
                        $"    {position edit.Range} {edit.OldText} -> {edit.NewText}"
        | _ -> ()
    ]

// The corpora are written for .NET, not .NET Framework.
[<TheoryForNETCOREAPP; MemberData(nameof families)>]
let ``Analyzer families match their baselines`` (case: string) =
    let directory = Path.Combine(root, case)
    let family = Path.Combine(root, case.Split('/')[0])

    let files directory pattern =
        [|
            yield! Directory.GetFiles(directory, pattern)
            let includes = Path.Combine(directory, "Inputs.txt")
            if File.Exists includes then
                for relative in File.ReadAllLines includes do
                    let included = Path.GetFullPath(Path.Combine(directory, relative))
                    yield!
                        Directory.GetFiles(Path.GetDirectoryName included, pattern)
                        |> Array.filter ((=) included)
        |]
        |> Array.filter (fun file ->
            pattern.StartsWith("Reference", StringComparison.Ordinal)
            || not (Path.GetFileName(file).StartsWith("Reference", StringComparison.Ordinal)))
        |> Array.sortBy Path.GetFileName

    let inputs pattern =
        match files directory pattern with
        | [||] -> files family pattern
        | files -> files

    let analyzer =
        compileAnalyzer "Rules" (File.ReadAllText(inputs "Rules.fs" |> Array.exactlyOne))

    let sources =
        [
            for file in
                inputs "Cases*.fs*"
                |> Array.sortBy (fun file -> Path.ChangeExtension(Path.GetFileName file, null), file.EndsWith(".fs", StringComparison.Ordinal)) ->
                SourceCodeFileKind.Create(file, File.ReadAllText file)
        ]

    let referenceDirectory =
        if Array.isEmpty (files directory "Reference*.fs") then family else directory

    let references =
        ([], inputs "Reference*.fs")
        ||> Array.fold (fun previous file ->
            let resource = Path.Combine(referenceDirectory, Path.GetFileNameWithoutExtension file + ".pure.json")
            let name = Path.GetFileNameWithoutExtension(file).Replace("Reference.", "") + ".dll"
            let options =
                [ yield! previous
                  if File.Exists resource then $"--resource:{resource},{Path.GetFileName resource}" ]
            let library = compileLibrary name options (File.ReadAllText file)
            [ yield! previous; "-r:" + library ])

    let options =
        [|
            yield "--analyzer:" + analyzer
            yield! references
            for file in inputs "Options.txt" do
                yield! File.ReadAllLines file |> Array.filter (System.String.IsNullOrWhiteSpace >> not)
            for pattern in [ "Cases*.txt"; "*.json"; "*.pure" ] do
                for file in inputs pattern -> "--additionalfile:" + file
        |]

    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(Compilation.CreateFromSources(sources, Library, options), true)

    let errors =
        diagnostics
        |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error && d.ErrorNumberPrefix = "FS")

    Assert.Empty(errors |> Array.map (render >> String.concat "\n"))

    checkBaseline
        (diagnostics
         |> Seq.filter (fun d -> d.ErrorNumberPrefix <> "FS")
         |> Seq.collect render
         |> Seq.map (fun line -> line + "\n")
         |> String.concat "")
        (Path.Combine(directory, "Cases.bsl"))
