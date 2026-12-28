namespace FSharp.Compiler.LanguageServer.Common

open System
open System.Collections.Generic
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

module internal ScriptText =

    let private directive =
        Regex(@"^\s*#(r|reference|load|I|i)\b", RegexOptions.Compiled ||| RegexOptions.CultureInvariant)

    let lines (text: string) = text.Split('\n')

    /// The caret line, if it holds a directive.
    let heldLine (lines: string[]) caretLine =
        if caretLine < lines.Length && directive.IsMatch lines[caretLine] then
            ValueSome caretLine
        else
            ValueNone

    /// The directives a build resolves: all but the held one.
    let directives (lines: string[]) heldLine =
        lines
        |> Seq.indexed
        |> Seq.filter (fun (index, line) -> ValueSome index <> heldLine && directive.IsMatch line)
        |> Seq.map (fun (_, line) -> line.Trim())
        |> String.concat "\n"

    /// The text a script project is built from: the held directive is blanked out.
    let effective (text: string) heldLine =
        match heldLine with
        | ValueNone -> text
        | ValueSome held ->
            let lines = lines text
            lines[held] <- ""
            String.Join("\n", lines)

    /// The line the caret is on after a full-text change: the end of the changed region. An inserted or deleted
    /// line break is ambiguous, so the change is taken at its leftmost position: Enter at the end of a line then
    /// leaves the caret on the new line rather than on the untouched line below it.
    let caretLineAfter (oldText: string) (newText: string) =
        let prefix = MemoryExtensions.CommonPrefixLength(oldText.AsSpan(), newText.AsSpan())
        let maxSuffix = min oldText.Length newText.Length - prefix
        let mutable suffix = 0

        while suffix < maxSuffix
              && oldText[oldText.Length - 1 - suffix] = newText[newText.Length - 1 - suffix] do
            suffix <- suffix + 1

        let mutable start = prefix
        let mutable oldEnd = oldText.Length - suffix
        let mutable newEnd = newText.Length - suffix

        while start > 0
              && (oldEnd > start || newEnd > start)
              && (oldEnd = start || oldText[oldEnd - 1] = oldText[start - 1])
              && (newEnd = start || newText[newEnd - 1] = newText[start - 1]) do
            start <- start - 1
            oldEnd <- oldEnd - 1
            newEnd <- newEnd - 1

        MemoryExtensions.Count(newText.AsSpan(0, newEnd), '\n')

type private BuildState =
    {
        Text: string
        /// The line being edited, approximated from the last change, when it holds a directive. That directive
        /// isn't resolved until the user edits another line, so half-typed package names are never restored.
        HeldLine: int voption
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

    static member New(text: string) =
        {
            Text = text
            HeldLine = ValueNone
            Directives = ScriptText.directives (ScriptText.lines text) ValueNone
            Building = false
            Pending = false
            NeedsRetry = false
            LastBuild = DateTime.MinValue
            Generation = 0L
        }

type private SyntheticProject =
    {
        Identifier: FSharpProjectIdentifier
        /// False for a loose .fs/.fsi file, which takes the references of an empty script without its
        /// script resolution rules, so it is checked against the same framework on every platform.
        IsScript: bool
        State: BuildState
    }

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
    let gate = obj ()
    let projects = Dictionary<string, SyntheticProject>(pathComparer)
    let mutable generation = 0L
    let shutdown = new CancellationTokenSource()

    let isSyntheticLocked identifier =
        projects.Values |> Seq.exists (fun project -> project.Identifier = identifier)

    let registeredLocked (snapshots: FSharpProjectSnapshot[]) =
        snapshots
        |> Array.filter (fun snapshot -> not (isSyntheticLocked snapshot.Identifier))

    let hasRegisteredProjectLocked (uri: Uri) =
        (registeredLocked (workspace.Query.GetProjectSnapshotsForFile uri)).Length > 0

    let removeLocked path =
        match projects.TryGetValue path with
        | true, project ->
            projects.Remove path |> ignore
            workspace.Projects.Remove project.Identifier
        | _ -> ()

    let register path (project: SyntheticProject) (snapshot: FSharpProjectSnapshot) =
        let otherOptions, sourceFiles =
            if project.IsScript then
                snapshot.OtherOptions, snapshot.SourceFiles |> Seq.map _.FileName |> Seq.toList
            // Without a load closure, the checker assumes .NET Framework unless the options name a target.
            elif
                snapshot.OtherOptions
                |> List.exists (fun o -> o.StartsWith("--targetprofile:", StringComparison.Ordinal))
            then
                snapshot.OtherOptions, [ path ]
            else
                snapshot.OtherOptions @ [ "--targetprofile:netcore" ], [ path ]

        let projectConfig =
            ProjectConfig(
                project.Identifier.ProjectFileName,
                Some project.Identifier.OutputFileName,
                snapshot.ReferencesOnDisk |> List.map _.Path,
                otherOptions,
                useScriptResolutionRules = project.IsScript
            )

        workspace.Projects.AddOrUpdate(projectConfig, sourceFiles) |> ignore

    let updateStateLocked path update =
        match projects.TryGetValue path with
        | true, project ->
            projects[path] <-
                { project with
                    State = update project.State
                }
        | _ -> ()

    let forEachLocked action =
        for KeyValue(path, project) in Seq.toArray projects do
            action path project

    let tryCreateSnapshot path isScript text (settings: FSharpScriptSettings) =
        task {
            try
                let! snapshot, diagnostics =
                    Async.StartAsTask(
                        workspace.Checker.GetProjectSnapshotFromScript(
                            (if isScript then path else path + ".fsx"),
                            SourceTextNew.ofString text,
                            previewEnabled = settings.PreviewEnabled,
                            useFsiAuxLib = isScript,
                            assumeDotNetFramework = settings.AssumeDotNetFramework,
                            userOpName = "LSP synthetic project"
                        ),
                        cancellationToken = shutdown.Token
                    )

                return Some(snapshot, diagnostics)
            with
            | :? OperationCanceledException -> return None
            | error ->
                logger.LogException(error, "Unable to create a project for the document.", [||])
                return None
        }

    /// Builds run one at a time per document: a package restore can't be cancelled once it starts.
    let rec startBuildLocked path (project: SyntheticProject) =
        generation <- generation + 1L
        let buildGeneration = generation

        updateStateLocked path (fun state ->
            { state with
                Building = true
                Pending = false
                LastBuild = DateTime.UtcNow
                Generation = buildGeneration
            })

        let text =
            if project.IsScript then
                ScriptText.effective project.State.Text project.State.HeldLine
            else
                ""

        let settings = scriptSettings.Current

        // Off the caller's thread, so a build that completes inline can't re-enter the lock mid-update.
        Task.Run(fun () ->
            task {
                let! result = tryCreateSnapshot path project.IsScript text settings

                // Pulls answered before the project existed were lexical only.
                if
                    not shutdown.IsCancellationRequested
                    && lock gate (fun () -> completeBuildLocked path buildGeneration result)
                then
                    refreshQueue.Enqueue()
            }
            :> Task)
        |> ignore

    /// Records a finished build, and registers its project unless a newer build supersedes it.
    and completeBuildLocked path buildGeneration result =
        match projects.TryGetValue path with
        | true, project when project.State.Generation = buildGeneration ->
            let failed =
                match result with
                | Some(_, diagnostics) ->
                    diagnostics
                    |> List.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                | None -> true

            let project =
                { project with
                    State =
                        { project.State with
                            Building = false
                            NeedsRetry = failed
                        }
                }

            projects[path] <- project

            match result with
            | _ when project.State.Pending ->
                startBuildLocked path project
                false
            | Some(snapshot, _) when not (hasRegisteredProjectLocked (Uri path)) ->
                register path project snapshot
                true
            | _ -> false
        | _ -> false

    let requestBuildLocked path (project: SyntheticProject) =
        if project.State.Building then
            updateStateLocked path (fun state -> { state with Pending = true })
        else
            startBuildLocked path project

    /// Rebuilds a project whose last build failed or left something unresolved, unless its directive is being edited.
    let retryLocked ignoreInterval path (project: SyntheticProject) =
        let state = project.State

        if
            state.NeedsRetry
            && not state.Building
            && state.HeldLine.IsNone
            && (ignoreInterval || DateTime.UtcNow - state.LastBuild >= options.RetryInterval)
        then
            startBuildLocked path project

    let editScriptLocked path (project: SyntheticProject) text =
        let state = project.State

        let heldLine =
            if state.Text = text then
                state.HeldLine
            else
                ScriptText.heldLine (ScriptText.lines text) (ScriptText.caretLineAfter state.Text text)

        let edited =
            { project with
                State =
                    { state with
                        Text = text
                        HeldLine = heldLine
                        Directives = ScriptText.directives (ScriptText.lines text) heldLine
                    }
            }

        projects[path] <- edited

        if edited.State.Directives <> state.Directives then
            requestBuildLocked path edited
        else
            retryLocked false path edited

    let addLocked path text =
        let isScript = CompilerEnvironment.MustBeSingleFileProject path

        let project =
            {
                Identifier = FSharpProjectIdentifier(path + ".fsproj", path + ".dll")
                IsScript = isScript
                State = BuildState.New(if isScript then text else "")
            }

        projects[path] <- project
        startBuildLocked path project

    do
        if enabled then
            scriptSettings.Changed.Add(fun () -> lock gate (fun () -> forEachLocked requestBuildLocked))

    /// Creates, rebuilds or drops the synthetic project of an opened or changed document.
    member _.Update(uri: Uri, text: string) =
        let path = uri.LocalPath

        if enabled && uri.IsFile && CompilerEnvironment.IsCompilable path then
            lock gate (fun () ->
                if hasRegisteredProjectLocked uri then
                    removeLocked path
                else
                    match projects.TryGetValue path with
                    | true, project when project.IsScript -> editScriptLocked path project text
                    | true, _ -> ()
                    | _ -> addLocked path text)

    /// Retries the builds that failed or left something unresolved, after any document was saved,
    /// since that may have created a missing #load target or referenced assembly.
    member _.DocumentSaved() =
        if enabled then
            lock gate (fun () -> forEachLocked (retryLocked true))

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
                let registered = registeredLocked candidates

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
