// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace FSharp.Analyzers.Testing

open System
open System.Collections.Generic
open System.IO

open FSharp.Analyzers
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Text

type Finding =
    {
        Id: string
        Severity: Severity
        Message: string
        File: string
        Span: SourceSpan
        FixTitles: string list
    }

type TestProject =
    private
        {
            Sources: (string * string) list
            AdditionalFiles: Map<string, string>
            EditorConfig: string option
            Options: string list
            AnalyzerNameOrPath: string option
        }

[<RequireQualifiedAccess>]
module TestProject =
    let ofFiles files =
        {
            Sources = files
            AdditionalFiles = Map.empty
            EditorConfig = None
            Options = []
            AnalyzerNameOrPath = None
        }

    let ofSource source = ofFiles [ "Source.fs", source ]

    let withAdditionalFile name text (project: TestProject) =
        { project with
            AdditionalFiles = Map.add name text project.AdditionalFiles
        }

    let withEditorConfig text project =
        { project with
            EditorConfig = Some text
        }

    let withOptions options project =
        { project with
            Options = project.Options @ options
        }

    let withAnalyzer nameOrPath project =
        { project with
            AnalyzerNameOrPath = Some nameOrPath
        }

module private Harness =
    let private checker = lazy FSharpChecker.Create(projectCacheSize = 2)

    let private references =
        lazy
            (let options, _ =
                checker.Value.GetProjectOptionsFromScript(
                    Path.Combine(AppContext.BaseDirectory, "Source.fsx"),
                    SourceText.ofString "",
                    assumeDotNetFramework = false,
                    useSdkRefs = true,
                    useFsiAuxLib = false
                )
                |> Async.RunSynchronously

             options.OtherOptions
             |> Array.filter (fun option -> option.StartsWith("-r:", StringComparison.Ordinal)))

    let private selectAnalyzer project =
        let analyzer = Discovery.select project.AnalyzerNameOrPath
        let ids = FcsAdapter.declaredIds analyzer |> Set.ofList
        analyzer, ids.Contains

    let private files project =
        [ yield! project.Sources; yield! Map.toList project.AdditionalFiles ]

    let private mapTexts transform project =
        { project with
            Sources = [ for file, text in project.Sources -> file, transform file text ]
            AdditionalFiles = Map.map transform project.AdditionalFiles
        }

    let private strip isKnownId project =
        let expected = ResizeArray<_>()

        let strip file text =
            let text, marks = Markup.strip isKnownId file text
            expected.AddRange marks
            text

        let stripped = mapTexts strip project
        stripped, Set.ofSeq expected

    let private toFinding file (diagnostic: FSharpDiagnostic) =
        {
            Id = diagnostic.ErrorNumberText
            Severity =
                match diagnostic.Severity with
                | FSharpDiagnosticSeverity.Hidden -> Severity.Hidden
                | FSharpDiagnosticSeverity.Info -> Severity.Info
                | FSharpDiagnosticSeverity.Warning -> Severity.Warning
                | FSharpDiagnosticSeverity.Error -> Severity.Error
            Message = diagnostic.Message
            File = file
            Span =
                {
                    FileName = file
                    StartLine = diagnostic.StartLine
                    StartColumn = diagnostic.StartColumn
                    EndLine = diagnostic.EndLine
                    EndColumn = diagnostic.EndColumn
                }
            FixTitles = FcsAdapter.fixes diagnostic |> List.map fst
        }

    let private check analyzer project =
        let directory =
            Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"FSharp.Analyzers.Testing-{Guid.NewGuid():N}"))

        let root = directory.FullName + string Path.DirectorySeparatorChar

        let comparison, comparer =
            if Path.DirectorySeparatorChar = '\\' then
                StringComparison.OrdinalIgnoreCase, StringComparer.OrdinalIgnoreCase
            else
                StringComparison.Ordinal, StringComparer.Ordinal

        let paths = Dictionary<string, string>(comparer)

        let path name =
            let fullPath = Path.GetFullPath(Path.Combine(root, name))

            if
                Path.IsPathRooted name
                || not (fullPath.StartsWith(root, comparison))
                || fullPath.Length = root.Length
            then
                invalidArg (nameof project) $"File '{name}' must be inside the test project."

            fullPath

        let write name text =
            let file = path name

            if paths.ContainsKey file then
                invalidArg (nameof project) $"Duplicate test file '{name}'."

            paths.Add(file, name)
            Directory.CreateDirectory(Path.GetDirectoryName file) |> ignore
            File.WriteAllText(file, text)

        try
            let inputs = files project

            for name, text in inputs do
                write name text

            let flags =
                [|
                    yield "--targetprofile:netcore"
                    yield "--noframework"
                    yield! references.Value
                    yield $"--analyzer:{analyzer}"
                    for KeyValue(name, _) in project.AdditionalFiles do
                        yield "--additionalfile:" + path name
                    match project.EditorConfig with
                    | Some config ->
                        write ".editorconfig" config
                        yield "--analyzerconfig:" + path ".editorconfig"
                    | None -> ()
                    yield! project.Options
                    yield "--target:library"
                    yield "--out:" + path "Test.dll"
                |]

            let options =
                { checker.Value.GetProjectOptionsFromCommandLineArgs(path "Test.fsproj", flags) with
                    SourceFiles = [| for name, _ in project.Sources -> path name |]
                }

            let results = checker.Value.ParseAndCheckProject options |> Async.RunSynchronously

            let findings =
                [
                    for diagnostic in results.Diagnostics do
                        let file =
                            match paths.TryGetValue diagnostic.FileName with
                            | true, name -> name
                            | _ -> diagnostic.FileName

                        diagnostic, toFinding file diagnostic
                ]

            {|
                Findings = findings
                Inputs = Map.ofList [ for name, text in inputs -> path name, text ]
                Names = paths
            |}
        finally
            directory.Delete(true)

    let private location id (span: SourceSpan) =
        $"{span.FileName}({span.StartLine},{span.StartColumn}-{span.EndLine},{span.EndColumn}) {id}"

    let private describe finding =
        let where = location finding.Id finding.Span
        let fixes = String.concat ", " finding.FixTitles
        let suffix = if fixes = "" then "" else $" [fixes: {fixes}]"
        $"{where}: {finding.Message}{suffix}"

    let private isCompilerError (diagnostic: FSharpDiagnostic, finding) =
        diagnostic.ErrorNumberPrefix = "FS" && finding.Severity = Severity.Error

    let findings project =
        let analyzer, isKnownId = selectAnalyzer project
        let project, _ = strip isKnownId project
        (check analyzer project).Findings |> List.map snd

    let verify project =
        let analyzer, isKnownId = selectAnalyzer project
        let project, expected = strip isKnownId project
        let ids = Set.map fst expected
        let findings = (check analyzer project).Findings

        let actual =
            findings
            |> List.choose (fun (diagnostic, finding) ->
                if
                    diagnostic.ErrorNumberPrefix <> "FS"
                    || finding.Id = "FS3932"
                    || finding.Severity = Severity.Error
                    || (finding.Severity = Severity.Warning && ids.Contains finding.Id)
                then
                    Some finding
                else
                    None)

        let key finding = finding.Id, finding.Span
        let missing = Set.difference expected (actual |> List.map key |> Set.ofList)
        let unexpected = actual |> List.filter (key >> expected.Contains >> not)

        if not (Set.isEmpty missing && unexpected.IsEmpty) then
            [
                for id, span in missing do
                    yield $"Missing: {location id span}"
                for finding in unexpected do
                    yield $"Unexpected: {describe finding}"
                for finding in findings |> List.filter isCompilerError |> List.map snd do
                    yield $"Compiler error: {describe finding}"
            ]
            |> String.concat "\n"
            |> invalidOp

    let verifyFix before after title =
        let analyzer, isKnownId = selectAnalyzer before

        let checkForFix project =
            let result = check analyzer project

            let failures =
                [
                    for diagnostic, finding in result.Findings do
                        match finding.Id with
                        | "AD0001"
                        | "FS3932" -> yield $"Unexpected: {describe finding}"
                        | _ when isCompilerError (diagnostic, finding) -> yield $"Compiler error: {describe finding}"
                        | _ -> ()
                ]

            if not failures.IsEmpty then
                invalidOp (String.concat "\n" failures)

            result

        for file, text in files after do
            if not (snd (Markup.strip isKnownId file text)).IsEmpty then
                invalidOp $"The expected file '{file}' must not contain markup."

        let chooseFix (diagnostic, finding) =
            let fixes = FcsAdapter.fixes diagnostic

            (match title with
             | None -> List.tryHead fixes
             | Some title -> List.tryFind (fun (name, _) -> String.Equals(name, title, StringComparison.Ordinal)) fixes)
            |> Option.filter (fun (_, edits) -> not edits.IsEmpty)
            |> Option.map (fun fix -> finding.Id, fix)

        let before, _ = strip isKnownId before
        let first = checkForFix before
        let initialFixes = first.Findings |> List.choose chooseFix

        let ids =
            initialFixes
            |> List.map fst
            |> List.distinct
            |> List.sortWith (fun a b -> StringComparer.Ordinal.Compare(a, b))

        if ids.IsEmpty then
            let findings = first.Findings |> List.map (snd >> describe) |> String.concat "\n"
            invalidOp $"The project has no fixable finding for the selected fix.\n{findings}"

        let mutable project = before

        for index, id in List.indexed ids do
            let current = if index = 0 then first else checkForFix project

            let fixes =
                if index = 0 then
                    initialFixes
                else
                    current.Findings |> List.choose chooseFix

            let selected =
                [
                    for key, fix in fixes do
                        if key = id then
                            fix
                ]

            let changes =
                FcsAdapter.applyFixes current.Inputs id selected
                |> Map.toSeq
                |> Seq.map (fun (path, text) -> current.Names[path], text)
                |> Map.ofSeq

            project <- mapTexts (fun name text -> Map.tryFind name changes |> Option.defaultValue text) project

        checkForFix project |> ignore

        let actual = files project |> Map.ofList
        let expected = files after |> Map.ofList

        let differences =
            [
                for file in Set.union (Map.keys actual |> Set.ofSeq) (Map.keys expected |> Set.ofSeq) do
                    match Map.tryFind file expected, Map.tryFind file actual with
                    | None, Some _ -> yield $"Unexpected file '{file}'."
                    | Some _, None -> yield $"Missing file '{file}'."
                    | Some expected, Some actual when not (String.Equals(expected, actual, StringComparison.Ordinal)) ->
                        yield $"File '{file}' differs.\nExpected:\n{expected}\nActual:\n{actual}"
                    | _ -> ()
            ]

        if not differences.IsEmpty then
            invalidOp (String.concat "\n" differences)

[<AbstractClass; Sealed>]
type Analyzer private () =
    static member Check(source: string) =
        Harness.findings (TestProject.ofSource source)

    static member Check(project: TestProject) = Harness.findings project

    static member Verify(source: string) =
        Harness.verify (TestProject.ofSource source)

    static member Verify(project: TestProject) = Harness.verify project

    static member VerifyFix(before: string, after: string, ?title: string) =
        Harness.verifyFix (TestProject.ofSource before) (TestProject.ofSource after) title

    static member VerifyFix(before: TestProject, after: TestProject, ?title: string) = Harness.verifyFix before after title
