// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module FSharp.Analyzers.Cli.Program

// The tool ships with this repository's FCS, so it may use its experimental ExtendedData and NotifyFileChanged.
#nowarn "57"

open System
open System.IO
open System.Reflection
open System.Text.Json
open System.Threading
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Diagnostics.ExtendedData
open FSharp.Analyzers.Cli.Fixes

let private usage =
    """Usage: fsharp-analyze [<project.fsproj>] [options]

Reports the diagnostics of an F# project, including those of its analyzers.

Options:
  --framework <tfm>        The target framework of a multi-targeting project.
  --configuration <name>   The build configuration; Debug by default.
  -p:<name>=<value>        An MSBuild property; repeatable.
  --format text|json       The output format; text by default.
  --fix[:<id>,...]         Apply the fixes of all fixable diagnostics, or of the given IDs. As dotnet format does, the IDs
                           found by the first check are fixed one at a time in ordinal order, each after a new check,
                           with the first fix of each of the ID's diagnostics.
  --severity <severity>    The lowest severity of the diagnostics to fix: info, warning (default) or error.
  --version                Show the tool and compiler versions.

Exit codes: 0 no errors, 1 error diagnostics, 2 invalid arguments or failure, 130 cancelled."""

type private Options =
    {
        Project: string option
        Framework: string option
        Properties: string list
        Json: bool
        FixIds: Set<string> option
        FixSeverity: FSharpDiagnosticSeverity
    }

let rec private parse options args =
    match args with
    | [] -> Ok options
    | "--framework" :: framework :: rest ->
        parse
            { options with
                Framework = Some framework
            }
            rest
    | "--configuration" :: configuration :: rest ->
        parse
            { options with
                Properties = options.Properties @ [ $"-p:Configuration={configuration}" ]
            }
            rest
    | "--format" :: ("text" | "json" as format) :: rest ->
        parse
            { options with
                Json = (format = "json")
            }
            rest
    | "--fix" :: rest -> parse { options with FixIds = Some Set.empty } rest
    | "--severity" :: severity :: rest when List.contains severity [ "info"; "warning"; "error" ] ->
        parse
            { options with
                FixSeverity =
                    match severity with
                    | "info" -> FSharpDiagnosticSeverity.Info
                    | "warning" -> FSharpDiagnosticSeverity.Warning
                    | _ -> FSharpDiagnosticSeverity.Error
            }
            rest
    | (fix: string) :: rest when fix.StartsWith "--fix:" ->
        parse
            { options with
                FixIds = Some(set (fix.Substring(6).Split(',', StringSplitOptions.RemoveEmptyEntries)))
            }
            rest
    | (property: string) :: rest when property.StartsWith("-p:", StringComparison.Ordinal) ->
        parse
            { options with
                Properties = options.Properties @ [ "-p:" + property.Substring(property.IndexOf ':' + 1) ]
            }
            rest
    | (project: string) :: rest when options.Project.IsNone && not (project.StartsWith "-") ->
        parse { options with Project = Some project } rest
    | argument :: _ -> Error $"Unexpected argument '{argument}'."

let private projectFile (project: string option) =
    match project with
    | Some project -> Path.GetFullPath project
    | None ->
        match Directory.GetFiles(Environment.CurrentDirectory, "*.fsproj") with
        | [| project |] -> project
        | _ -> invalidArg "project" "Specify the project file; the current directory does not contain exactly one .fsproj file."

let private fixOf (d: FSharpDiagnostic) =
    match d.ExtendedData with
    | Some(:? AnalyzerFixesExtendedData as data) ->
        data.Fixes
        |> List.tryHead
        |> Option.map (fun (title, edits) ->
            d.Range.FileName,
            {
                DiagnosticId = d.ErrorNumberText
                Title = title
                Edits = edits
            })
    | _ -> None

let private severity (d: FSharpDiagnostic) =
    d.Severity.ToString().ToLowerInvariant()

let private writeText (out: TextWriter) diagnostics applied refused (failure: string option) =
    for d: FSharpDiagnostic in diagnostics do
        let m = d.Range

        out.WriteLine
            $"{m.FileName}({m.StartLine},{m.StartColumn + 1},{m.EndLine},{m.EndColumn + 1}): {severity d} {d.ErrorNumberText}: {d.Message}"

    for file, fix in applied do
        out.WriteLine $"{file}: applied fix '{fix.Title}' of {fix.DiagnosticId}"

    for file, refusal in refused do
        out.WriteLine $"{file}: refused fix '{refusal.Fix.Title}' of {refusal.Fix.DiagnosticId}: {refusal.Reason}"

    failure |> Option.iter (fun failure -> out.WriteLine $"error: {failure}")

let private writeJson (out: TextWriter) diagnostics applied refused (failure: string option) =
    use stream = new MemoryStream()
    use json = new Utf8JsonWriter(stream, JsonWriterOptions(Indented = true))

    let span (m: FSharp.Compiler.Text.range) =
        json.WriteNumber("startLine", m.StartLine)
        json.WriteNumber("startColumn", m.StartColumn)
        json.WriteNumber("endLine", m.EndLine)
        json.WriteNumber("endColumn", m.EndColumn)

    let fixes (name: string) entries =
        json.WriteStartArray name

        for file: string, fix, reason: string option in entries do
            json.WriteStartObject()
            json.WriteString("file", file)
            json.WriteString("id", fix.DiagnosticId)
            json.WriteString("title", fix.Title)
            reason |> Option.iter (fun reason -> json.WriteString("reason", reason))
            json.WriteEndObject()

        json.WriteEndArray()

    json.WriteStartObject()
    failure |> Option.iter (fun failure -> json.WriteString("error", failure))
    json.WriteStartArray "diagnostics"

    for d: FSharpDiagnostic in diagnostics do
        json.WriteStartObject()
        json.WriteString("id", d.ErrorNumberText)
        json.WriteString("severity", severity d)
        json.WriteString("message", d.Message)

        match d.AnalyzerDescriptor with
        | Some descriptor ->
            json.WriteString("title", descriptor.Title)
            json.WriteString("category", descriptor.Category)
            json.WriteString("description", descriptor.Description)
            json.WriteString("helpLink", descriptor.HelpLink)
        | None -> ()

        json.WriteString("file", d.Range.FileName)
        span d.Range
        json.WriteStartArray "fixes"

        match d.ExtendedData with
        | Some(:? AnalyzerFixesExtendedData as data) ->
            for title, edits in data.Fixes do
                json.WriteStartObject()
                json.WriteString("title", title)
                json.WriteStartArray "edits"

                for edit in edits do
                    json.WriteStartObject()
                    json.WriteString("file", edit.Range.FileName)
                    span edit.Range
                    json.WriteString("oldText", edit.OldText)
                    json.WriteString("newText", edit.NewText)
                    json.WriteString("contentHash", edit.ContentHash)
                    json.WriteBoolean("isNewFile", edit.IsNewFile)
                    json.WriteEndObject()

                json.WriteEndArray()
                json.WriteEndObject()
        | _ -> ()

        json.WriteEndArray()
        json.WriteEndObject()

    json.WriteEndArray()
    fixes "applied" [ for file, fix in applied -> file, fix, None ]
    fixes "refused" [ for file, refusal in refused -> file, refusal.Fix, Some refusal.Reason ]
    json.WriteEndObject()
    json.Flush()
    out.WriteLine(Text.Encoding.UTF8.GetString(stream.ToArray()))

let run (args: string list) (out: TextWriter) (error: TextWriter) (ct: CancellationToken) =
    match
        parse
            {
                Project = None
                Framework = None
                Properties = []
                Json = false
                FixIds = None
                FixSeverity = FSharpDiagnosticSeverity.Warning
            }
            args
    with
    | _ when List.contains "--help" args || List.contains "-h" args ->
        out.WriteLine usage
        0
    | _ when List.contains "--version" args ->
        let version (assembly: Assembly) =
            assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion

        out.WriteLine $"fsharp-analyze {version (Assembly.GetExecutingAssembly())}"
        out.WriteLine $"FSharp.Compiler.Service {version typeof<FSharpChecker>.Assembly} {typeof<FSharpChecker>.Assembly.Location}"
        0
    | Error message ->
        error.WriteLine message
        error.WriteLine usage
        2
    | Ok options ->
        let applied = ResizeArray<string * Fix>()
        let mutable diagnostics = [||]
        let mutable refused = []

        let report failure =
            (if options.Json then writeJson else writeText) out diagnostics (List.ofSeq applied) refused failure

        try
            let properties =
                if options.Properties |> List.exists _.StartsWith("-p:Configuration=") then
                    options.Properties
                else
                    "-p:Configuration=Debug" :: options.Properties

            let checker = FSharpChecker.Create()

            let project =
                Project.load checker (projectFile options.Project) options.Framework properties ct

            // When fixing, the text of each source file that did not change while the project was checked,
            // provided the analyzer inputs did not change either.
            let mutable checkedText: string -> Result<string option, string> = fun _ -> Error ""

            let inputs =
                [
                    for option in project.OtherOptions do
                        if option.StartsWith "--additionalfile:" then
                            Path.GetFullPath(option.Substring(17).Trim '"', Path.GetDirectoryName project.ProjectFileName)
                ]

            let check () =
                let snapshot () =
                    let comparer =
                        if OperatingSystem.IsWindows() then
                            StringComparer.OrdinalIgnoreCase
                        else
                            StringComparer.Ordinal

                    let result =
                        Collections.Generic.Dictionary<string, Result<string option, string>>(comparer)

                    if options.FixIds.IsSome then
                        for file in Seq.append project.SourceFiles inputs |> Seq.distinct do
                            result[file] <-
                                try
                                    Ok(
                                        if File.Exists file then
                                            Some(fst (Fixes.read file))
                                        else
                                            None
                                    )
                                with
                                | :? IOException
                                | :? Text.DecoderFallbackException -> Error "the file could not be read as text"

                    result

                let before = snapshot ()

                diagnostics <-
                    Async.RunSynchronously(checker.ParseAndCheckProject project, cancellationToken = ct).Diagnostics
                    |> Array.filter (fun d -> d.Severity <> FSharpDiagnosticSeverity.Hidden)

                let after = snapshot ()

                let inputsChanged =
                    options.FixIds.IsSome
                    && (inputs |> List.exists (fun path -> before[path] <> after[path]))

                checkedText <-
                    fun file ->
                        match before.TryGetValue file, after.TryGetValue file with
                        | _ when inputsChanged -> Error "an analyzer input changed while the project was checked"
                        | (true, Ok text), (true, Ok unchanged) when text = unchanged -> Ok text
                        | _ -> Error "the source changed while it was checked or is not UTF-8 text"

            check ()

            let fixable () =
                diagnostics
                |> Seq.filter (fun d -> d.Severity >= options.FixSeverity)
                |> Seq.choose fixOf
                |> Seq.filter (fun (_, fix) ->
                    not fix.Edits.IsEmpty
                    && (options.FixIds.Value.IsEmpty || options.FixIds.Value.Contains fix.DiagnosticId))

            let ids =
                if options.FixIds.IsSome then
                    fixable ()
                    |> Seq.map (fun (_, fix) -> fix.DiagnosticId)
                    |> Seq.distinct
                    |> Seq.sort
                    |> List.ofSeq
                else
                    []

            let mutable changed = false

            for id in ids do
                if changed then
                    check ()
                    changed <- false

                let refuse file reason fixes =
                    refused <- refused @ [ for fix in fixes -> file, { Fix = fix; Reason = reason } ]

                let fixes =
                    fixable ()
                    |> Seq.filter (fun (_, fix) -> fix.DiagnosticId = id)
                    |> Seq.map snd
                    |> Seq.toList

                let snapshots =
                    fixes
                    |> Seq.collect _.Edits
                    |> Seq.map _.Range.FileName
                    |> Seq.distinct
                    |> Seq.map (fun file -> file, checkedText file)
                    |> Map.ofSeq

                let readable, unreadable =
                    fixes
                    |> List.partition (fun fix ->
                        fix.Edits
                        |> List.forall (fun edit -> Result.isOk snapshots[edit.Range.FileName]))

                for fix in unreadable do
                    let file = fix.Edits.Head.Range.FileName

                    let reason =
                        match snapshots[file] with
                        | Error reason -> reason
                        | Ok _ -> "a fix target changed while checked"

                    refuse file reason [ fix ]

                let texts =
                    snapshots
                    |> Map.toSeq
                    |> Seq.choose (fun (file, value) ->
                        match value with
                        | Ok text -> Some(file, text)
                        | _ -> None)
                    |> Map.ofSeq

                let accepted, refusals = Fixes.planFiles texts readable

                refused <-
                    refused
                    @ [ for refusal in refusals -> refusal.Fix.Edits.Head.Range.FileName, refusal ]

                let changes =
                    AnalyzerFixPlanner.apply texts accepted
                    |> Map.filter (fun file text -> texts[file] <> Some text)

                ct.ThrowIfCancellationRequested()

                if not changes.IsEmpty then
                    if Fixes.writeFiles texts changes then
                        applied.AddRange
                            [
                                for fix, targets in accepted do
                                    for KeyValue(file, _) in targets do
                                        if changes.ContainsKey file then
                                            file, fix
                            ]
                    else
                        for fix, _ in accepted do
                            refuse fix.Edits.Head.Range.FileName "a fix target changed or could not be written" [ fix ]

                    // A refused pass can leave a write that it could not undo, so the files are checked again either way.
                    changed <- true

                    for KeyValue(file, _) in changes do
                        if Array.contains file project.SourceFiles then
                            Async.RunSynchronously(checker.NotifyFileChanged(file, project), cancellationToken = ct)

                    if changes |> Map.exists (fun file _ -> List.contains file inputs) then
                        checker.InvalidateConfiguration project

            if changed then
                check ()

            report None

            if
                diagnostics
                |> Array.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
            then
                1
            else
                0
        with
        | :? OperationCanceledException when ct.IsCancellationRequested ->
            report (Some "cancelled")
            130
        | e ->
            error.WriteLine e.Message
            report (Some e.Message)
            2

[<EntryPoint>]
let main args =
    use cancellation = new CancellationTokenSource()

    Console.CancelKeyPress.Add(fun e ->
        e.Cancel <- true
        cancellation.Cancel())

    let out = Console.Out
    // Analyzers that write to the console must not corrupt the report.
    Console.SetOut Console.Error
    run (List.ofArray args) out Console.Error cancellation.Token
