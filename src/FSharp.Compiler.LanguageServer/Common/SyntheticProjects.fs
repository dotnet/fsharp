namespace FSharp.Compiler.LanguageServer.Common

open System
open System.Collections.Generic
open System.IO
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks

open Microsoft.CommonLanguageServerProtocol.Framework

open FSharp.Compiler
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.Text

#nowarn "57"

type SyntheticProjectsOptions =
    {
        /// Minimum time between rebuilds of a script whose last build failed or left something unresolved.
        RetryInterval: TimeSpan
    }

    static member Default =
        {
            RetryInterval = TimeSpan.FromSeconds 5.
        }

type private ScriptState =
    {
        Text: string
        /// The line the user is editing, approximated from the last change. Directives on it are not
        /// resolved until the user edits another line, so half-typed package names are never restored.
        CaretLine: int option
        /// The directives the latest build was requested for.
        Directives: string
        Building: bool
        /// The directives or settings changed while a build was running.
        Pending: bool
        /// The latest build failed or reported errors, such as a #load target that doesn't exist yet.
        NeedsRetry: bool
        LastBuild: DateTime
        Generation: int64
    }

type private SyntheticProject =
    {
        Identifier: FSharpProjectIdentifier
        /// None for loose files.
        Script: ScriptState option
    }

module private ScriptText =

    let private directive =
        Regex(@"^\s*#(r|reference|load|I|i)\b", RegexOptions.Compiled ||| RegexOptions.CultureInvariant)

    let isDirective (line: string) = directive.IsMatch line

    /// The text a script project is built from: the directive on the caret line is blanked out.
    let effective (text: string) (caretLine: int option) =
        let lines = text.Split('\n')

        match caretLine with
        | Some line when line < lines.Length && isDirective lines[line] ->
            lines[line] <- ""
            String.Join("\n", lines)
        | _ -> text

    let directives (text: string) =
        text.Split('\n')
        |> Seq.filter isDirective
        |> Seq.map _.Trim()
        |> String.concat "\n"

    /// The line the caret is on after a full-text change: the end of the changed region.
    let caretLineAfter (oldText: string) (newText: string) =
        let maxCommon = min oldText.Length newText.Length
        let mutable prefix = 0

        while prefix < maxCommon && oldText[prefix] = newText[prefix] do
            prefix <- prefix + 1

        let mutable suffix = 0

        while suffix < maxCommon - prefix
              && oldText[oldText.Length - 1 - suffix] = newText[newText.Length - 1 - suffix] do
            suffix <- suffix + 1

        let caret = newText.Length - suffix
        let mutable line = 0

        for i in 0 .. caret - 1 do
            if newText[i] = '\n' then
                line <- line + 1

        line

    let lineAt (text: string) (line: int) =
        let lines = text.Split('\n')
        if line < lines.Length then lines[line] else ""

/// Projects for open documents that no registered project contains: a script gets its load closure,
/// a loose .fs/.fsi file a single-file project, like the options the in-proc editor synthesizes.
/// A registered project that starts to contain the document supersedes its synthetic project.
type SyntheticProjects
    (
        workspace: FSharpWorkspace,
        config: FSharpLanguageServerConfig,
        scriptSettings: FSharpScriptSettingsSource,
        refreshQueue: SemanticTokensRefreshQueue,
        options: SyntheticProjectsOptions,
        logger: ILspLogger
    ) =
    let enabled = config.EnabledFeatures.SyntheticProjects

    let pathComparer =
        if OperatingSystem.IsWindows() then
            StringComparer.OrdinalIgnoreCase
        else
            StringComparer.Ordinal

    let gate = obj ()
    let projects = Dictionary<string, SyntheticProject>(pathComparer)
    let mutable generation = 0L
    let shutdown = new CancellationTokenSource()

    let isScript (path: string) =
        CompilerEnvironment.MustBeSingleFileProject path

    let isLooseSource (path: string) =
        let extension = Path.GetExtension path

        String.Equals(extension, ".fs", StringComparison.OrdinalIgnoreCase)
        || String.Equals(extension, ".fsi", StringComparison.OrdinalIgnoreCase)

    let identifierFor (path: string) =
        FSharpProjectIdentifier(path + ".fsproj", path + ".dll")

    let isSyntheticLocked identifier =
        projects.Values |> Seq.exists (fun project -> project.Identifier = identifier)

    let hasRegisteredProjectLocked (uri: Uri) =
        workspace.Query.GetProjectSnapshotsForFile uri
        |> Array.exists (fun snapshot -> not (isSyntheticLocked snapshot.Identifier))

    let removeLocked path =
        match projects.TryGetValue path with
        | true, project ->
            projects.Remove path |> ignore
            workspace.Projects.Remove project.Identifier
        | _ -> ()

    let register (identifier: FSharpProjectIdentifier) referencesOnDisk otherOptions useScriptResolutionRules sourceFiles =
        let projectConfig =
            ProjectConfig(
                identifier.ProjectFileName,
                Some identifier.OutputFileName,
                referencesOnDisk,
                otherOptions,
                useScriptResolutionRules = useScriptResolutionRules
            )

        workspace.Projects.AddOrUpdate(projectConfig, (sourceFiles: string seq))
        |> ignore

    let updateScriptLocked path (update: ScriptState -> ScriptState) =
        match projects.TryGetValue path with
        | true, ({ Script = Some script } as project) ->
            projects[path] <-
                { project with
                    Script = Some(update script)
                }
        | _ -> ()

    /// Builds run one at a time per script: a package restore can't be cancelled once it starts.
    let rec startBuildLocked path =
        match projects.TryGetValue path with
        | true, { Script = Some script } ->
            generation <- generation + 1L
            let buildGeneration = generation

            updateScriptLocked path (fun script ->
                { script with
                    Building = true
                    Pending = false
                    LastBuild = DateTime.UtcNow
                    Generation = buildGeneration
                })

            buildScript path (ScriptText.effective script.Text script.CaretLine) buildGeneration scriptSettings.Current
        | _ -> ()

    and requestBuildLocked path =
        match projects.TryGetValue path with
        | true, { Script = Some script } when script.Building -> updateScriptLocked path (fun script -> { script with Pending = true })
        | true, { Script = Some _ } -> startBuildLocked path
        | _ -> ()

    and buildScript path (text: string) buildGeneration (settings: FSharpScriptSettings) =
        Task.Run(fun () ->
            task {
                let! result =
                    task {
                        try
                            let! snapshot, diagnostics =
                                Async.StartAsTask(
                                    workspace.Checker.GetProjectSnapshotFromScript(
                                        path,
                                        SourceTextNew.ofString text,
                                        previewEnabled = settings.PreviewEnabled,
                                        assumeDotNetFramework = settings.AssumeDotNetFramework,
                                        userOpName = "LSP synthetic script project"
                                    ),
                                    cancellationToken = shutdown.Token
                                )

                            return Some(snapshot, diagnostics)
                        with
                        | :? OperationCanceledException -> return None
                        | error ->
                            logger.LogException(error, "Unable to create a project for the script.", [||])
                            return None
                    }

                if not shutdown.IsCancellationRequested then
                    let registered =
                        lock gate (fun () ->
                            match projects.TryGetValue path with
                            | true, ({ Script = Some script } as project) when script.Generation = buildGeneration ->
                                updateScriptLocked path (fun script ->
                                    { script with
                                        Building = false
                                        NeedsRetry =
                                            match result with
                                            | Some(_, diagnostics) ->
                                                diagnostics
                                                |> List.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                                            | None -> true
                                    })

                                match result with
                                | _ when script.Pending ->
                                    startBuildLocked path
                                    false
                                | Some(snapshot, _) when not (hasRegisteredProjectLocked (Uri path)) ->
                                    register
                                        project.Identifier
                                        (snapshot.ReferencesOnDisk |> List.map _.Path)
                                        snapshot.OtherOptions
                                        true
                                        (snapshot.SourceFiles |> Seq.map _.FileName)

                                    true
                                | _ -> false
                            | _ -> false)

                    // Pulls answered before the project existed were lexical only.
                    if registered then
                        refreshQueue.Enqueue()
            }
            :> Task)
        |> ignore

    let retryLocked path (script: ScriptState) =
        let caretOnDirective =
            script.CaretLine
            |> Option.exists (ScriptText.lineAt script.Text >> ScriptText.isDirective)

        if
            script.NeedsRetry
            && not script.Building
            && not caretOnDirective
            && DateTime.UtcNow - script.LastBuild >= options.RetryInterval
        then
            startBuildLocked path

    do
        if enabled then
            scriptSettings.Changed.Add(fun () ->
                lock gate (fun () ->
                    for KeyValue(path, project) in Seq.toArray projects do
                        if project.Script.IsSome then
                            requestBuildLocked path))

    /// Creates, rebuilds or drops the synthetic project of an opened or changed document.
    member _.Update(uri: Uri, text: string) =
        if enabled && uri.IsFile then
            let path = uri.LocalPath
            let script = isScript path

            if script || isLooseSource path then
                lock gate (fun () ->
                    if hasRegisteredProjectLocked uri then
                        removeLocked path
                    else
                        match projects.TryGetValue path with
                        | true, { Script = Some state } ->
                            let caretLine =
                                if state.Text = text then
                                    state.CaretLine
                                else
                                    Some(ScriptText.caretLineAfter state.Text text)

                            let previousDirectives = state.Directives
                            let directives = ScriptText.directives (ScriptText.effective text caretLine)

                            let state =
                                { state with
                                    Text = text
                                    CaretLine = caretLine
                                    Directives = directives
                                }

                            updateScriptLocked path (fun _ -> state)

                            if directives <> previousDirectives then
                                requestBuildLocked path
                            else
                                retryLocked path state

                        | true, { Script = None } -> ()
                        | _ ->
                            let identifier = identifierFor path

                            if script then
                                projects[path] <-
                                    {
                                        Identifier = identifier
                                        Script =
                                            Some
                                                {
                                                    Text = text
                                                    CaretLine = None
                                                    Directives = ScriptText.directives text
                                                    Building = false
                                                    Pending = false
                                                    NeedsRetry = false
                                                    LastBuild = DateTime.MinValue
                                                    Generation = 0L
                                                }
                                    }

                                startBuildLocked path
                            else
                                projects[path] <-
                                    {
                                        Identifier = identifier
                                        Script = None
                                    }

                                register identifier [] [] false [ path ])

    /// Retries the builds of scripts that failed or left something unresolved, after any document was saved,
    /// since that may have created a missing #load target or referenced assembly.
    member _.DocumentSaved() =
        if enabled then
            lock gate (fun () ->
                for KeyValue(path, project) in Seq.toArray projects do
                    match project.Script with
                    | Some script ->
                        retryLocked
                            path
                            { script with
                                LastBuild = DateTime.MinValue
                            }
                    | None -> ())

    /// Drops the synthetic project of a closed document.
    member _.Remove(uri: Uri) =
        if enabled && uri.IsFile then
            lock gate (fun () -> removeLocked uri.LocalPath)

    member _.IsSynthetic(identifier: FSharpProjectIdentifier) =
        enabled && lock gate (fun () -> isSyntheticLocked identifier)

    /// The projects to serve a document from: the registered projects containing it if there are any,
    /// otherwise its own synthetic project. Drops the synthetic project once a registered one supersedes it.
    member _.ProjectsFor(uri: Uri) =
        let candidates = workspace.Query.GetProjectSnapshotsForFile uri

        if not enabled || not uri.IsFile then
            candidates
        else
            lock gate (fun () ->
                let registered =
                    candidates
                    |> Array.filter (fun snapshot -> not (isSyntheticLocked snapshot.Identifier))

                if registered.Length > 0 then
                    removeLocked uri.LocalPath
                    registered
                else
                    match projects.TryGetValue uri.LocalPath with
                    | true, project ->
                        candidates
                        |> Array.filter (fun snapshot -> snapshot.Identifier = project.Identifier)
                    | _ -> candidates)

    interface IOnServerShutdown with
        member _.ShutdownAsync() =
            shutdown.Cancel()
            Task.CompletedTask

        member _.ExitAsync() = Task.CompletedTask
