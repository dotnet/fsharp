// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Analyzers.PublicApi.Analyzer

open System
open System.Collections.Generic
open System.IO
open System.Runtime.CompilerServices
open FSharp.Analyzers

type private ApiFile =
    { Input: AdditionalText; Shipped: bool }

type private Entry =
    {
        Line: string
        Removed: bool
        Span: SourceSpan
        File: ApiFile
    }

[<NoEquality; NoComparison>]
type private CheckedSignature =
    {
        EntryOf: IFSharpSymbol -> Signature.Entry option
        Entries: Lazy<Signature.Entry list>
        VisibleParents: IExprNode option -> bool
    }

let private files (input: AdditionalText) =
    let name = Path.GetFileName input.Path

    if not (name.EndsWith(".txt", StringComparison.Ordinal)) then
        None
    elif name.StartsWith("PublicAPI.Shipped", StringComparison.Ordinal) then
        Some { Input = input; Shipped = true }
    elif name.StartsWith("PublicAPI.Unshipped", StringComparison.Ordinal) then
        Some { Input = input; Shipped = false }
    else
        None

let private span path line length =
    {
        FileName = path
        StartLine = line
        StartColumn = 0
        EndLine = line
        EndColumn = length
    }

let private compareLines a b =
    let result = StringComparer.OrdinalIgnoreCase.Compare(a, b)

    if result = 0 then
        StringComparer.Ordinal.Compare(a, b)
    else
        result

let private config name (project: ProjectContext) =
    project.AdditionalFiles
    |> List.filter (fun file -> List.contains (Path.GetExtension file.Path) [ ".editorconfig"; ".globalconfig" ])
    |> List.collect (fun file -> file.Text.Split '\n' |> Array.toList)
    |> List.choose (fun line ->
        let equals = line.IndexOf '='

        if
            equals >= 0
            && String.Equals(line.Substring(0, equals).Trim(), name, StringComparison.Ordinal)
        then
            Some(line.Substring(equals + 1).Trim())
        else
            None)
    |> List.tryLast

let private parse (inputs: ApiFile list) =
    let errors = ResizeArray<SourceSpan * string>()

    let entries =
        [
            for file in inputs do
                for index, original in file.Input.Text.Split '\n' |> Array.indexed do
                    let line = original.TrimEnd '\r'
                    let location = span file.Input.Path (index + 1) line.Length

                    if line = "#nullable enable" then
                        if index <> 0 then
                            errors.Add(location, "'#nullable enable' must be the first line")
                    elif not (String.IsNullOrWhiteSpace line) then
                        let removed = line.StartsWith("*REMOVED*", StringComparison.Ordinal)

                        if removed && file.Shipped then
                            errors.Add(location, "'*REMOVED*' entries are allowed only in unshipped files")
                        elif line.StartsWith("#nullable", StringComparison.Ordinal) then
                            errors.Add(location, "invalid nullable directive")
                        else
                            yield
                                {
                                    Line = if removed then line.Substring(9) else line
                                    Removed = removed
                                    Span = location
                                    File = file
                                }
        ]

    entries, List.ofSeq errors

let private insert (file: AdditionalText) line =
    let newline =
        if file.Text.IndexOf("\r\n", StringComparison.Ordinal) >= 0 then
            "\r\n"
        else
            "\n"

    if file.Text = "" then
        {
            Span = span file.Path 1 0
            NewText = (if file.Exists then "" else "#nullable enable" + newline) + line + newline
        }
    else
        let lines = file.Text.Split '\n'

        let before =
            lines
            |> Array.tryFindIndex (fun existing ->
                let existing = existing.TrimEnd '\r'

                existing <> ""
                && existing <> "#nullable enable"
                && compareLines line existing < 0)

        match before with
        | Some index ->
            {
                Span = span file.Path (index + 1) 0
                NewText = line + newline
            }
        | None ->
            let last = lines.Length - 1
            let column = lines[last].TrimEnd('\r').Length

            {
                Span =
                    { span file.Path (last + 1) 0 with
                        StartColumn = column
                        EndColumn = column
                    }
                NewText = (if column = 0 then "" else newline) + line + newline
            }

[<AnalyzerExport>]
let register () =
    configured [ "RS0016"; "RS0017"; "RS0024"; "RS0025"; "RS0048"; "RS0050" ] (fun project ->
        let inputs =
            project.AdditionalFiles
            |> List.choose files
            |> List.sortWith (fun a b -> StringComparer.Ordinal.Compare(a.Input.Path, b.Input.Path))

        let entries, errors = parse inputs
        let removalEntries, baselineEntries = List.partition _.Removed entries

        let declared =
            HashSet<string>(baselineEntries |> Seq.map _.Line, StringComparer.Ordinal)

        let markedRemoved =
            HashSet<string>(removalEntries |> Seq.map _.Line, StringComparer.Ordinal)

        let skipped =
            config "dotnet_public_api_analyzer.skip_namespaces" project
            |> Option.map (fun value ->
                value.Split([| ','; ';' |], StringSplitOptions.RemoveEmptyEntries)
                |> Array.map _.Trim()
                |> Array.toList)
            |> Option.defaultValue []

        let skip (entry: Signature.Entry) =
            if skipped.IsEmpty then
                false
            else
                let name = defaultArg entry.Symbol.TryFullName entry.Symbol.DisplayName

                skipped
                |> List.exists (fun prefix -> name.StartsWith(prefix, StringComparison.Ordinal))

        let projectEntries =
            ConditionalWeakTable<IFSharpProjectSignature, CheckedSignature>()

        let signatureFor compilation cancellationToken =
            match projectEntries.TryGetValue compilation with
            | true, cached -> cached
            | _ ->
                projectEntries.GetValue(
                    compilation,
                    fun node ->
                        let rendered = Dictionary<struct (IFSharpSymbol * bool * bool), Signature.Entry>()
                        let visibility = Dictionary<IExprNode, bool>()

                        let key (symbol: IFSharpSymbol) =
                            match symbol with
                            | :? IFSharpMemberOrFunctionOrValue as value -> struct (symbol, value.IsProperty, value.IsPropertyAccessor)
                            | _ -> struct (symbol, false, false)

                        let rec visibleParents (parent: IExprNode option) =
                            match parent with
                            | None -> true
                            | Some parent ->
                                match visibility.TryGetValue parent with
                                | true, visible -> visible
                                | _ ->
                                    let visible =
                                        match parent with
                                        | :? IFSharpDeclaredSymbol as declaration ->
                                            let accessible =
                                                match declaration.Symbol with
                                                | :? IFSharpEntity as entity ->
                                                    let access = entity.Accessibility
                                                    access.IsPublic || access.IsProtected
                                                | _ -> true

                                            accessible && visibleParents parent.Parent
                                        | _ -> visibleParents parent.Parent

                                    visibility.Add(parent, visible)
                                    visible

                        let entryOf symbol =
                            match rendered.TryGetValue(key symbol) with
                            | true, entry -> Some entry
                            | _ ->
                                let entry = Signature.declaredEntry symbol

                                match entry with
                                | Some entry -> rendered[key symbol] <- entry
                                | None -> ()

                                entry

                        {
                            EntryOf = entryOf
                            Entries = lazy (Signature.entries cancellationToken node.Assembly entryOf)
                            VisibleParents = visibleParents
                        }
                )

        let reportedEntries = ConditionalWeakTable<SourceFile, HashSet<string>>()

        let skipLine (line: string) =
            let modifiers =
                set
                    [
                        "module"
                        "type"
                        "val"
                        "member"
                        "new"
                        "static"
                        "abstract"
                        "protected"
                        "inline"
                        "mutable"
                    ]

            line.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries)
            |> Array.tryFind (fun word ->
                not (modifiers.Contains word)
                && not (word.StartsWith("[<", StringComparison.Ordinal)))
            |> Option.exists (fun name ->
                skipped
                |> List.exists (fun prefix -> name.StartsWith(prefix, StringComparison.Ordinal)))

        let actualEntries (context: Context<IFSharpProjectSignature>) =
            (signatureFor context.Compilation context.CancellationToken).Entries.Value

        let enabled =
            not inputs.IsEmpty
            && (inputs |> List.exists _.Input.Exists
                || config "dotnet_public_api_analyzer.require_api_files" project <> Some "false")

        let mismatch id removed message =
            rule id {
                onProject (fun (context: Context<IFSharpProjectSignature>) ->
                    let actual =
                        HashSet<string>(actualEntries context |> List.map _.Line, StringComparer.Ordinal)

                    for entry in (if removed then removalEntries else baselineEntries) do
                        if
                            (removed || not (markedRemoved.Contains entry.Line))
                            && not (skipLine entry.Line)
                            && actual.Contains entry.Line = removed
                        then
                            Diagnostic.create entry.Span (message entry.Line) |> context.Emit)
            }

        if not enabled then
            []
        else
            [
                rule "RS0016" {
                    onTyped (fun (context: Context<IFSharpDeclaredSymbol>) ->
                        let entries =
                            reportedEntries.GetValue(context.File, fun _ -> HashSet<string>(StringComparer.Ordinal))

                        let signature = signatureFor context.Compilation context.CancellationToken

                        if signature.VisibleParents context.Node.Parent then
                            match signature.EntryOf context.Node.Symbol with
                            | Some entry ->
                                match entry.Span with
                                | Some location when not (skip entry) && not (declared.Contains entry.Line) && entries.Add entry.Line ->
                                    let mutable diagnostic =
                                        Diagnostic.create location $"Symbol '{entry.Line}' is not part of the declared public API"

                                    let unshipped = inputs |> List.filter (fun file -> not file.Shipped)

                                    for target in unshipped do
                                        let edits =
                                            [
                                                yield insert target.Input entry.Line
                                                if not target.Input.Exists then
                                                    for shipped in inputs do
                                                        if shipped.Shipped && not shipped.Input.Exists then
                                                            yield
                                                                {
                                                                    Span = span shipped.Input.Path 1 0
                                                                    NewText = ""
                                                                }
                                            ]

                                        diagnostic <-
                                            Diagnostic.withLineInsertionFix
                                                ("Add API to " + Path.GetFileName target.Input.Path)
                                                edits
                                                diagnostic

                                    context.Emit diagnostic
                                | _ -> ()
                            | None -> ())
                }
                mismatch "RS0017" false (fun line ->
                    $"Symbol '{line}' is part of the declared API, but is either not public or could not be found")
                rule "RS0024" {
                    onProject (fun (context: Context<IFSharpProjectSignature>) ->
                        for span, reason in errors do
                            Diagnostic.create span $"The contents of the public API files are invalid: {reason}"
                            |> context.Emit)
                }
                rule "RS0025" {
                    onProject (fun (context: Context<IFSharpProjectSignature>) ->
                        for line, copies in baselineEntries |> List.groupBy _.Line do
                            for copy in List.tail copies do
                                Diagnostic.create copy.Span $"The symbol '{line}' appears more than once in the public API files"
                                |> context.Emit)
                }
                rule "RS0048" {
                    onProject (fun (context: Context<IFSharpProjectSignature>) ->
                        let shipped = inputs |> List.exists (fun file -> file.Shipped && file.Input.Exists)

                        let unshipped =
                            inputs |> List.exists (fun file -> not file.Shipped && file.Input.Exists)

                        if shipped <> unshipped then
                            let path =
                                inputs
                                |> List.tryFind (fun file -> file.Shipped <> shipped && not file.Input.Exists)
                                |> Option.map _.Input.Path
                                |> Option.defaultWith (fun () ->
                                    Path.Combine(
                                        project.Directory,
                                        if shipped then
                                            "PublicAPI.Unshipped.txt"
                                        else
                                            "PublicAPI.Shipped.txt"
                                    ))

                            let name = Path.GetFileName path

                            Diagnostic.create
                                (span path 1 0)
                                $"Public API file '{name}' is missing or not marked as an additional analyzer file"
                            |> context.Emit)
                }
                mismatch "RS0050" true (fun line -> $"Symbol '{line}' is marked as removed but it isn't deleted in source code")
            ])
