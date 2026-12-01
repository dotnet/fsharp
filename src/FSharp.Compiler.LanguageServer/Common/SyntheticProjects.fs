namespace FSharp.Compiler.LanguageServer.Common

open System
open System.Collections.Generic
open System.IO
open System.Threading
open System.Threading.Tasks

open Microsoft.CommonLanguageServerProtocol.Framework

open FSharp.Compiler
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.Text

#nowarn "57"

type private SyntheticProject =
    {
        Identifier: FSharpProjectIdentifier
        /// The #r, #load and #I lines a script project is built from; None for loose files.
        Directives: string option
        Generation: int64
    }

/// Projects for open documents that no registered project contains: a script gets its load closure,
/// a loose .fs/.fsi file a single-file project, like the options the in-proc editor synthesizes.
/// A registered project that starts to contain the document supersedes its synthetic project.
type SyntheticProjects
    (workspace: FSharpWorkspace, config: FSharpLanguageServerConfig, refreshQueue: SemanticTokensRefreshQueue, logger: ILspLogger) =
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

    let scriptDirectives (text: string) =
        text.Split('\n')
        |> Seq.map _.Trim()
        |> Seq.filter (fun line ->
            line.StartsWith("#r", StringComparison.Ordinal)
            || line.StartsWith("#load", StringComparison.Ordinal)
            || line.StartsWith("#I", StringComparison.Ordinal))
        |> String.concat "\n"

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

    let buildScript (uri: Uri) (text: string) projectGeneration =
        Task.Run(fun () ->
            task {
                try
                    let path = uri.LocalPath

                    let! snapshot, _ =
                        Async.StartAsTask(
                            workspace.Checker.GetProjectSnapshotFromScript(
                                path,
                                SourceTextNew.ofString text,
                                userOpName = "LSP synthetic script project"
                            ),
                            cancellationToken = shutdown.Token
                        )

                    let registered =
                        lock gate (fun () ->
                            match projects.TryGetValue path with
                            | true, project when project.Generation = projectGeneration && not (hasRegisteredProjectLocked uri) ->
                                register
                                    project.Identifier
                                    (snapshot.ReferencesOnDisk |> List.map _.Path)
                                    snapshot.OtherOptions
                                    true
                                    (snapshot.SourceFiles |> Seq.map _.FileName)

                                true
                            | _ -> false)

                    // Pulls answered before the project existed were lexical only.
                    if registered then
                        refreshQueue.Enqueue()
                with
                | :? OperationCanceledException -> ()
                | error -> logger.LogException(error, "Unable to create a project for the script.", [||])
            }
            :> Task)
        |> ignore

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
                        let directives = if script then Some(scriptDirectives text) else None

                        match projects.TryGetValue path with
                        | true, project when project.Directives = directives -> ()
                        | _ ->
                            generation <- generation + 1L

                            let project =
                                {
                                    Identifier = identifierFor path
                                    Directives = directives
                                    Generation = generation
                                }

                            projects[path] <- project

                            if script then
                                buildScript uri text project.Generation
                            else
                                register project.Identifier [] [] false [ path ])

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
