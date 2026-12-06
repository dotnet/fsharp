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

module private ScriptText =

    let private directive =
        Regex(@"^\s*#(r|reference|load|I|i)\b", RegexOptions.Compiled ||| RegexOptions.CultureInvariant)

    let lines (text: string) = text.Split('\n')

    /// The caret line, if it holds a directive.
    let heldLine (lines: string[]) caretLine =
        if caretLine < lines.Length && directive.IsMatch lines[caretLine] then
            Some caretLine
        else
            None

    /// The directives a build resolves: all but the held one.
    let directives (lines: string[]) heldLine =
        lines
        |> Seq.indexed
        |> Seq.filter (fun (index, line) -> Some index <> heldLine && directive.IsMatch line)
        |> Seq.map (fun (_, line) -> line.Trim())
        |> String.concat "\n"

    /// The text a script project is built from: the held directive is blanked out.
    let effective (text: string) heldLine =
        match heldLine with
        | None -> text
        | Some held ->
            let lines = lines text
            lines[held] <- ""
            String.Join("\n", lines)

    /// The line the caret is on after a full-text change: the end of the changed region.
    let caretLineAfter (oldText: string) (newText: string) =
        let prefix = MemoryExtensions.CommonPrefixLength(oldText.AsSpan(), newText.AsSpan())
        let maxSuffix = min oldText.Length newText.Length - prefix
        let mutable suffix = 0

        while suffix < maxSuffix
              && oldText[oldText.Length - 1 - suffix] = newText[newText.Length - 1 - suffix] do
            suffix <- suffix + 1

        MemoryExtensions.Count(newText.AsSpan(0, newText.Length - suffix), '\n')

type private ScriptState =
    {
        Text: string
        /// The line being edited, approximated from the last change, when it holds a directive. That directive
        /// isn't resolved until the user edits another line, so half-typed package names are never restored.
        HeldLine: int option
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
            HeldLine = None
            Directives = ScriptText.directives (ScriptText.lines text) None
            Building = false
            Pending = false
            NeedsRetry = false
            LastBuild = DateTime.MinValue
            Generation = 0L
        }

type private SyntheticProject =
    | Loose of FSharpProjectIdentifier
    | Script of FSharpProjectIdentifier * ScriptState

    member this.Identifier =
        match this with
        | Loose identifier
        | Script(identifier, _) -> identifier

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

    let registerScript (identifier: FSharpProjectIdentifier) (snapshot: FSharpProjectSnapshot) =
        let projectConfig =
            ProjectConfig(
                identifier.ProjectFileName,
                Some identifier.OutputFileName,
                snapshot.ReferencesOnDisk |> List.map _.Path,
                snapshot.OtherOptions,
                useScriptResolutionRules = true
            )

        workspace.Projects.AddOrUpdate(projectConfig, snapshot.SourceFiles |> Seq.map _.FileName)
        |> ignore

    let updateScriptLocked path update =
        match projects.TryGetValue path with
        | true, Script(identifier, script) -> projects[path] <- Script(identifier, update script)
        | _ -> ()

    let forEachScriptLocked action =
        for KeyValue(path, project) in Seq.toArray projects do
            match project with
            | Script(_, script) -> action path script
            | Loose _ -> ()

    let tryCreateSnapshot path text (settings: FSharpScriptSettings) =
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

    /// Builds run one at a time per script: a package restore can't be cancelled once it starts.
    let rec startBuildLocked path (script: ScriptState) =
        generation <- generation + 1L
        let buildGeneration = generation

        updateScriptLocked path (fun script ->
            { script with
                Building = true
                Pending = false
                LastBuild = DateTime.UtcNow
                Generation = buildGeneration
            })

        let text = ScriptText.effective script.Text script.HeldLine
        let settings = scriptSettings.Current

        // Off the caller's thread, so a build that completes inline can't re-enter the lock mid-update.
        Task.Run(fun () ->
            task {
                let! result = tryCreateSnapshot path text settings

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
        | true, Script(identifier, script) when script.Generation = buildGeneration ->
            let failed =
                match result with
                | Some(_, diagnostics) ->
                    diagnostics
                    |> List.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                | None -> true

            let script =
                { script with
                    Building = false
                    NeedsRetry = failed
                }

            projects[path] <- Script(identifier, script)

            match result with
            | _ when script.Pending ->
                startBuildLocked path script
                false
            | Some(snapshot, _) when not (hasRegisteredProjectLocked (Uri path)) ->
                registerScript identifier snapshot
                true
            | _ -> false
        | _ -> false

    let requestBuildLocked path (script: ScriptState) =
        if script.Building then
            updateScriptLocked path (fun script -> { script with Pending = true })
        else
            startBuildLocked path script

    /// Rebuilds a script whose last build failed or left something unresolved, unless its directive is being edited.
    let retryLocked ignoreInterval path (script: ScriptState) =
        if
            script.NeedsRetry
            && not script.Building
            && script.HeldLine.IsNone
            && (ignoreInterval || DateTime.UtcNow - script.LastBuild >= options.RetryInterval)
        then
            startBuildLocked path script

    let editScriptLocked path identifier (script: ScriptState) text =
        let heldLine =
            if script.Text = text then
                script.HeldLine
            else
                ScriptText.heldLine (ScriptText.lines text) (ScriptText.caretLineAfter script.Text text)

        let edited =
            { script with
                Text = text
                HeldLine = heldLine
                Directives = ScriptText.directives (ScriptText.lines text) heldLine
            }

        projects[path] <- Script(identifier, edited)

        if edited.Directives <> script.Directives then
            requestBuildLocked path edited
        else
            retryLocked false path edited

    let addLocked path text =
        if CompilerEnvironment.MustBeSingleFileProject path then
            let script = ScriptState.New text
            projects[path] <- Script(FSharpProjectIdentifier(path + ".fsproj", path + ".dll"), script)
            startBuildLocked path script
        else
            projects[path] <- Loose(workspace.Projects.AddOrUpdate(path + ".fsproj", path + ".dll", [ path ], [], []))

    do
        if enabled then
            scriptSettings.Changed.Add(fun () -> lock gate (fun () -> forEachScriptLocked requestBuildLocked))

    /// Creates, rebuilds or drops the synthetic project of an opened or changed document.
    member _.Update(uri: Uri, text: string) =
        let path = uri.LocalPath

        if enabled && uri.IsFile && CompilerEnvironment.IsCompilable path then
            lock gate (fun () ->
                if hasRegisteredProjectLocked uri then
                    removeLocked path
                else
                    match projects.TryGetValue path with
                    | true, Script(identifier, script) -> editScriptLocked path identifier script text
                    | true, Loose _ -> ()
                    | _ -> addLocked path text)

    /// Retries the builds of scripts that failed or left something unresolved, after any document was saved,
    /// since that may have created a missing #load target or referenced assembly.
    member _.DocumentSaved() =
        if enabled then
            lock gate (fun () -> forEachScriptLocked (retryLocked true))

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
