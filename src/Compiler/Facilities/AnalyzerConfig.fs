// Licensed to the .NET Foundation under one or more agreements; MIT license (License.txt).
// Port of Roslyn AnalyzerConfig.cs / AnalyzerConfig.SectionNameMatching.cs and PathUtilities.cs,
// commit da9878a16b492563fdcefc4259f2692fc07ddb24: https://github.com/dotnet/roslyn/tree/da9878a16b492563fdcefc4259f2692fc07ddb24/src/Compilers/Core/Portable
// Merge and precedence follow Core/Portable/CommandLine/AnalyzerConfigSet.cs at the same commit.

module internal FSharp.Compiler.AnalyzerConfig

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Globalization
open System.IO
open System.Text
open System.Text.RegularExpressions
open Internal.Utilities.Library

[<RequireQualifiedAccess>]
type Report =
    | Default
    | Error
    | Warning
    | Info
    | Hidden
    | Suppress

[<RequireQualifiedAccess>]
type Diagnostic =
    | InvalidSeverity of id: string * value: string * path: string
    | InvalidGlobalSection of name: string * path: string
    | MultipleGlobalKeys of key: string * section: string * paths: string list

let private unicode =
    try
        (CultureInfo.GetCultureInfo "en").TextInfo
    with :? CultureNotFoundException ->
        CultureInfo.InvariantCulture.TextInfo

let private lowerChar c =
    if c >= 'A' && c <= 'Z' then char (int c ||| 0x20)
    elif c < '\u00c0' then c
    elif c = '\u0130' then 'i'
    else unicode.ToLower c

let private lowerKey (text: string) =
    String(Array.init text.Length (fun i -> lowerChar text[i]))

let private keyComparer =
    { new StringComparer() with
        member _.Compare(left: string | null, right: string | null) =
            match left with
            | null -> if obj.ReferenceEquals(right, null) then 0 else -1
            | left ->
                match right with
                | null -> 1
                | right ->
                    let mutable i = 0
                    let mutable result = 0

                    while result = 0 && i < left.Length && i < right.Length do
                        result <- int (lowerChar left[i]) - int (lowerChar right[i])
                        i <- i + 1

                    if result = 0 then left.Length - right.Length else result

        member this.Equals(left: string | null, right: string | null) = this.Compare(left, right) = 0

        member _.GetHashCode(text: string) =
            let mutable hash = 2166136261u

            for i in 0 .. text.Length - 1 do
                hash <- (hash ^^^ uint32 (lowerChar text[i])) * 16777619u

            int hash
    }

let private windows = Path.DirectorySeparatorChar = '\\'
let private separator c = c = '\\' || c = '/'

let private driveRooted (path: string) =
    path.Length >= 3 && path[1] = ':' && separator path[2]

let private normalizeDrive (path: string) =
    if windows && driveRooted path then
        string (Char.ToUpper path[0]) + path.Substring 1
    else
        path

let private normalizeSourcePath (path: string) =
    let b = StringBuilder(path.Length)

    let start =
        if path.Length > 1 && separator path[0] && separator path[1] then
            b.Append("//") |> ignore
            2
        else
            0

    let mutable wasSeparator = false

    for i in start .. path.Length - 1 do
        if separator path[i] then
            if not wasSeparator then
                b.Append '/' |> ignore

            wasSeparator <- true
        else
            b.Append path[i] |> ignore
            wasSeparator <- false

    let path = b.ToString()
    let drive = windows && driveRooted path

    let expanded =
        if drive || (path.Length > 1 && path[0] = '/') then
            let parts = path.Split([| ':'; '/' |]) |> Array.filter (fun part -> part <> ".")
            let resolved = ResizeArray<string>()

            for i in (if drive then 2 else 1) .. parts.Length - 1 do
                if parts[i] = ".." then
                    if resolved.Count > 0 then
                        resolved.RemoveAt(resolved.Count - 1)
                else
                    resolved.Add parts[i]

            (if drive then path.Substring(0, 2) else "") + "/" + String.Join("/", resolved)
        else
            path

    normalizeDrive expanded

[<Sealed>]
type private Matcher(regex: Regex, ranges: (int * int) array) =
    member _.IsMatch(path: string) =
        if ranges.Length = 0 then
            regex.IsMatch path
        else
            let m = regex.Match path

            let mutable matched = m.Success
            let mutable i = 0

            while matched && i < ranges.Length do
                let low, high = ranges[i]

                matched <-
                    match Int32.TryParse m.Groups[i + 1].Value with
                    | true, number -> number >= low && number <= high
                    | _ -> false

                i <- i + 1

            matched

let private numericRange = Regex(@"\G\{(-?\d+)\.\.(-?\d+)\}", RegexOptions.Compiled)

let private compileGlob (pattern: string) =
    let b = StringBuilder("^")

    if pattern.IndexOf("/", StringComparison.Ordinal) < 0 then
        b.Append(".*/") |> ignore
    elif pattern[0] <> '/' then
        b.Append '/' |> ignore

    let ranges = ResizeArray<int * int>()
    let mutable position = 0

    let rec pathList inChoice =
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack()
        let mutable valid = true
        let mutable stopped = false

        while valid && not stopped && position < pattern.Length do
            let c = pattern[position]
            position <- position + 1

            match c with
            | '\\' ->
                if position = pattern.Length then
                    valid <- false
                else
                    b.Append(Regex.Escape(string pattern[position])) |> ignore
                    position <- position + 1
            | '?' -> b.Append '.' |> ignore
            | '*' ->
                if position < pattern.Length && pattern[position] = '*' then
                    position <- position + 1
                    b.Append(".*") |> ignore
                else
                    b.Append("[^/]*") |> ignore
            | ','
            | '}' ->
                stopped <- true
                valid <- inChoice
            | '{' ->
                let range = numericRange.Match(pattern, position - 1)

                if range.Success then
                    position <- range.Index + range.Length

                    match Int32.TryParse range.Groups[1].Value, Int32.TryParse range.Groups[2].Value with
                    | (true, first), (true, last) ->
                        ranges.Add(min first last, max first last)
                        b.Append("(-?[0-9]+)") |> ignore
                    | _ -> valid <- false
                else
                    b.Append("(?:") |> ignore
                    let mutable closed = false

                    while valid && not closed do
                        valid <- pathList true

                        if valid then
                            if pattern[position - 1] = ',' then
                                b.Append '|' |> ignore
                            else
                                b.Append ')' |> ignore
                                closed <- true
            | '[' ->
                b.Append '[' |> ignore

                if position < pattern.Length && pattern[position] = '!' then
                    b.Append '^' |> ignore
                    position <- position + 1

                let mutable closed = false

                while not closed && valid && position < pattern.Length do
                    let c = pattern[position]
                    position <- position + 1

                    match c with
                    | ']' ->
                        b.Append ']' |> ignore
                        closed <- true
                    | '-' -> b.Append '-' |> ignore
                    | '\\' ->
                        if position = pattern.Length then
                            valid <- false
                        else
                            b.Append('\\').Append(pattern[position]) |> ignore
                            position <- position + 1
                    | c -> b.Append(Regex.Escape(string c)) |> ignore

                valid <- valid && closed
            | c -> b.Append(Regex.Escape(string c)) |> ignore

        valid && (stopped || not inChoice)

    try
        if pathList false then
            b.Append '$' |> ignore
            ValueSome(Matcher(Regex(b.ToString(), RegexOptions.Compiled), ranges.ToArray()))
        else
            ValueNone
    with :? InsufficientExecutionStackException ->
        ValueNone

let private absoluteSectionPath (name: string) =
    let b = StringBuilder()
    let mutable i = 0
    let mutable valid = true

    while valid && i < name.Length do
        let c = name[i]
        i <- i + 1

        match c with
        | '\\' ->
            if i = name.Length then
                valid <- false
            else
                b.Append name[i] |> ignore
                i <- i + 1
        | '*'
        | '?'
        | '{'
        | '}'
        | ','
        | '[' -> valid <- false
        | c -> b.Append c |> ignore

    let path = b.ToString()

    if
        valid
        && (path.StartsWith("/", StringComparison.Ordinal)
            || (windows && driveRooted path && path[2] = '/'))
    then
        ValueSome path
    else
        ValueNone

type private Section =
    {
        Name: string
        Properties: IReadOnlyDictionary<string, string>
    }

type private Config =
    {
        Path: string
        Directory: string
        Global: Section
        Sections: (Section * Matcher voption) array
        IsGlobal: bool
        IsRoot: bool
        Level: int
    }

let private sectionPattern =
    Regex(@"^\s*\[(([^#;]|\\#|\\;)+)\]\s*([#;].*)?$", RegexOptions.Compiled)

let private propertyPattern =
    Regex(@"^\s*([\w\.\-_]+)\s*[=:]\s*(.*?)\s*([#;].*)?$", RegexOptions.Compiled)

let private reserved =
    HashSet<string>(
        [|
            "root"
            "indent_style"
            "indent_size"
            "tab_width"
            "end_of_line"
            "charset"
            "trim_trailing_whitespace"
            "insert_final_newline"
        |],
        keyComparer
    )

let private parse (path: string) (text: string) =
    if not (Path.IsPathRooted path) || String.IsNullOrEmpty(Path.GetFileName path) then
        invalidArg (nameof path) "Must be an absolute path to an editorconfig file"

    let sections = ResizeArray<Section>()
    let mutable name = ""
    let mutable properties = Dictionary<string, string>(keyComparer)

    let finish () =
        sections.Add
            {
                Name = normalizeDrive name
                Properties = properties
            }
    // SourceText.Lines also recognizes NEL and Unicode line/paragraph separators.
    for line in Regex.Split(text, "\r\n|[\r\n\u0085\u2028\u2029]") do
        let trimmed = line.TrimStart()

        if trimmed.Length > 0 && trimmed[0] <> '#' && trimmed[0] <> ';' then
            let section = sectionPattern.Match line

            if section.Success then
                finish ()
                name <- section.Groups[1].Value
                properties <- Dictionary<string, string>(keyComparer)
            else
                let property = propertyPattern.Match line

                if property.Success then
                    let key = lowerKey property.Groups[1].Value
                    let value = property.Groups[2].Value

                    properties[key] <-
                        if reserved.Contains key || keyComparer.Equals(value, "unset") then
                            lowerKey value
                        else
                            value

    finish ()
    let globalSection = sections[0]

    let userGlobal =
        String.Equals(Path.GetFileName path, ".globalconfig", StringComparison.OrdinalIgnoreCase)

    let isGlobal = userGlobal || globalSection.Properties.ContainsKey "is_global"

    let level =
        match globalSection.Properties.TryGetValue "global_level" with
        | true, value ->
            match Int32.TryParse value with
            | true, level -> level
            | _ -> if userGlobal then 100 else 0
        | _ -> if userGlobal then 100 else 0

    let path = normalizeDrive path

    let directory =
        Path.GetDirectoryName path |> Option.ofObj |> Option.defaultValue path

    {
        Path = path
        Directory = if windows then directory.Replace('\\', '/') else directory
        Global = globalSection
        Sections =
            [|
                for i in 1 .. sections.Count - 1 -> sections[i], (if isGlobal then ValueNone else compileGlob sections[i].Name)
            |]
        IsGlobal = isGlobal
        IsRoot =
            match globalSection.Properties.TryGetValue "root" with
            | true, "true" -> true
            | _ -> false
        Level = level
    }

type private EffectiveOptions =
    {
        AnalyzerOptions: IReadOnlyDictionary<string, string>
        DiagnosticOptions: IReadOnlyDictionary<string, Report>
        Diagnostics: Diagnostic list
    }

let private trySeverity (value: string) =
    let inline equals text =
        StringComparer.OrdinalIgnoreCase.Equals(value, text)

    if equals "default" then
        ValueSome Report.Default
    elif equals "error" then
        ValueSome Report.Error
    elif equals "warning" then
        ValueSome Report.Warning
    elif equals "suggestion" then
        ValueSome Report.Info
    elif equals "silent" || equals "refactoring" then
        ValueSome Report.Hidden
    elif equals "none" then
        ValueSome Report.Suppress
    else
        ValueNone

let private diagnosticId (key: string) =
    let prefix, suffix = "dotnet_diagnostic.", ".severity"

    if
        key.StartsWith(prefix, StringComparison.Ordinal)
        && key.EndsWith(suffix, StringComparison.Ordinal)
        && key.Length >= prefix.Length + suffix.Length
    then
        ValueSome(key.Substring(prefix.Length, key.Length - prefix.Length - suffix.Length))
    else
        ValueNone

let private parseOptions (initial: IReadOnlyDictionary<string, string>) (sections: (Section * string) seq) =
    let analyzer = Dictionary<string, string>(keyComparer)
    let diagnostic = Dictionary<string, Report>(keyComparer)
    let issues = ResizeArray<Diagnostic>()

    for KeyValue(key, value) in initial do
        analyzer[key] <- value

    for section, path in sections do
        for KeyValue(key, value) in section.Properties do
            match diagnosticId key with
            | ValueSome id ->
                match trySeverity value with
                | ValueSome severity -> diagnostic[id] <- severity
                | ValueNone -> issues.Add(Diagnostic.InvalidSeverity(id, value, path))
            | ValueNone -> analyzer[key] <- value

    {
        AnalyzerOptions = analyzer
        DiagnosticOptions = diagnostic
        Diagnostics = List.ofSeq issues
    }

type private GlobalValue =
    {
        Level: int
        Value: string voption
        Paths: string list
    }

[<Sealed>]
type Configuration(files: (string * string) list, report: Diagnostic -> unit) =
    let configs = [| for path, text in files -> parse path text |]
    do Array.Sort(configs, Comparer<Config>.Create(fun a b -> compare a.Directory.Length b.Directory.Length))

    let globals =
        Dictionary<string, Dictionary<string, GlobalValue>>(StringComparer.Ordinal)

    let issues = ResizeArray<Diagnostic>()

    let empty =
        Dictionary<string, string>(keyComparer) :> IReadOnlyDictionary<string, string>

    let possibleIds = HashSet<string>(keyComparer)

    let merge (config: Config) (section: Section) =
        let properties =
            match globals.TryGetValue section.Name with
            | true, properties -> properties
            | _ ->
                let properties = Dictionary<string, GlobalValue>(keyComparer)
                globals.Add(section.Name, properties)
                properties

        for KeyValue(key, value) in section.Properties do
            if not (section.Name = "" && (key = "is_global" || key = "global_level")) then
                match properties.TryGetValue key with
                | true, current when current.Level > config.Level -> ()
                | true, current when current.Level = config.Level ->
                    properties[key] <-
                        { current with
                            Value = ValueNone
                            Paths = [ yield! current.Paths; config.Path ]
                        }
                | _ ->
                    properties[key] <-
                        {
                            Level = config.Level
                            Value = ValueSome value
                            Paths = [ config.Path ]
                        }

    do
        for config in configs do
            for section in
                seq {
                    yield config.Global
                    for section, _ in config.Sections -> section
                } do
                for key in section.Properties.Keys do
                    match diagnosticId key with
                    | ValueSome id -> possibleIds.Add id |> ignore
                    | ValueNone -> ()

            if config.IsGlobal then
                merge config config.Global

                for section, _ in config.Sections do
                    match absoluteSectionPath section.Name with
                    | ValueSome path -> merge config { section with Name = path }
                    | ValueNone -> issues.Add(Diagnostic.InvalidGlobalSection(section.Name, config.Path))

    let globalSections = Dictionary<string, Section>(StringComparer.Ordinal)

    do
        for KeyValue(name, entries) in globals do
            let properties = Dictionary<string, string>(keyComparer)

            for KeyValue(key, entry) in entries do
                match entry.Value with
                | ValueSome value -> properties[key] <- value
                | ValueNone ->
                    issues.Add(
                        Diagnostic.MultipleGlobalKeys(
                            key,
                            (if String.IsNullOrWhiteSpace name then
                                 "Global Section"
                             else
                                 name),
                            entry.Paths
                        )
                    )

            globalSections[name] <- { Name = name; Properties = properties }

    let globalOptions =
        let section =
            match globalSections.TryGetValue "" with
            | true, section -> section
            | _ -> { Name = ""; Properties = empty }

        let result = parseOptions empty [ section, "<Global Config>" ]

        { result with
            Diagnostics = [ yield! issues; yield! result.Diagnostics ]
        }

    let globalDiagnostics = lazy (globalOptions.Diagnostics |> List.iter report)
    let ordinary = configs |> Array.filter (fun config -> not config.IsGlobal)

    let options =
        ConcurrentDictionary<string, Lazy<EffectiveOptions>>(StringComparer.Ordinal)

    let resolve path =
        let normalized = normalizeSourcePath path
        let selected = ResizeArray<Section * string>()

        match globalSections.TryGetValue normalized with
        | true, section -> selected.Add(section, "<Global Config>")
        | _ -> ()

        let globalCount = selected.Count

        for config in ordinary do
            let directory = config.Directory

            let parent =
                if directory.EndsWith("/", StringComparison.Ordinal) then
                    directory.Substring(0, directory.Length - 1)
                else
                    directory

            if
                normalized.Equals(parent, StringComparison.Ordinal)
                || normalized.StartsWith(parent + "/", StringComparison.Ordinal)
            then
                if config.IsRoot then
                    selected.RemoveRange(globalCount, selected.Count - globalCount)

                let relative = normalized.Substring parent.Length

                for section, matcher in config.Sections do
                    match matcher with
                    | ValueSome matcher when matcher.IsMatch relative -> selected.Add(section, config.Path)
                    | _ -> ()

        parseOptions globalOptions.AnalyzerOptions selected

    let forFile path =
        if String.IsNullOrEmpty path then
            globalOptions
        else
            options.GetOrAddLazy(
                path,
                fun path ->
                    let result = resolve path
                    result.Diagnostics |> List.iter report
                    result
            )

    let explicitSeverity path id =
        match (forFile path).DiagnosticOptions.TryGetValue id with
        | true, severity -> ValueSome severity
        | _ ->
            match globalOptions.DiagnosticOptions.TryGetValue id with
            | true, severity -> ValueSome severity
            | _ -> ValueNone

    member _.ReportDiagnostics() = globalDiagnostics.Force()
    member _.MayConfigureDiagnostic id = possibleIds.Contains id
    member _.GlobalOptions = globalOptions.AnalyzerOptions
    member _.OptionsForFile path = (forFile path).AnalyzerOptions

    member _.ExplicitlyEnabled(path, id) =
        match explicitSeverity path id with
        | ValueSome Report.Suppress
        | ValueNone -> false
        | ValueSome _ -> true

    member _.Severity(path, id, allowBulkSeverity, category: string) =
        match explicitSeverity path id with
        | ValueSome _ as severity -> severity
        | ValueNone when allowBulkSeverity && not (String.IsNullOrEmpty path) ->
            let options = (forFile path).AnalyzerOptions

            let categorySeverity =
                match options.TryGetValue($"dotnet_analyzer_diagnostic.category-{category}.severity") with
                | true, value -> trySeverity value
                | _ -> ValueNone

            match categorySeverity with
            | ValueSome _ -> categorySeverity
            | ValueNone ->
                match options.TryGetValue "dotnet_analyzer_diagnostic.severity" with
                | true, value -> trySeverity value
                | _ -> ValueNone
        | ValueNone -> ValueNone
