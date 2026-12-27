namespace FSharp.Compiler.LanguageServer.Common

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.IO
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks

open Microsoft.CommonLanguageServerProtocol.Framework
open Microsoft.VisualStudio.LanguageServer.Protocol

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open FSharp.Compiler.Tokenization

open StreamJsonRpc

#nowarn "57"

/// The interactions an F# Interactive session has run, as source code the checker can read.
///
/// F# Interactive checks every interaction as a module FSI_nnnn and keeps its `open`s in effect. One file of nested
/// modules reproduces that: each interaction is followed by the `open`s it leaves in effect. An `open` ends with its
/// file, so the next input repeats them in its header, in the same order, which keeps shadowing right.
type internal InteractiveHistory =
    {
        /// The number of modules in the source.
        Count: int
        Source: string
        /// Latest first.
        Opens: string list
        References: string list
        /// The files the interactions loaded with #load.
        SourceFiles: string list
    }

    static member Empty =
        {
            Count = 0
            Source = "namespace global\n"
            Opens = []
            References = []
            SourceFiles = []
        }

module internal InteractiveHistory =

    let private moduleName number = $"FSI_%04d{number}"

    let private moduleNameAtStart =
        Regex(@"^FSI_\d{4,}(\.|$)", RegexOptions.CultureInvariant)

    /// A name without the module of its interaction, which the user did not write. The module itself has no other name.
    let visibleName (name: string) = moduleNameAtStart.Replace(name, "")

    /// What precedes the text of the next input in the document that is checked. It ends with a line break.
    let header history =
        let lines =
            seq {
                $"module {moduleName (history.Count + 1)}"
                yield! List.rev history.Opens
            }

        String.Join("\n", lines) + "\n"

    /// The interactions of one input, which `;;` separates. Each keeps the columns it had.
    let interactions (options: FSharpParsingOptions) (text: string) =
        let source = SourceText.ofString text
        let ends = ResizeArray<pos>()

        FSharpLexer.Tokenize(
            source
            , fun token ->
                if token.Kind = FSharpTokenKind.SemicolonSemicolon then
                    ends.Add token.Range.Start
            , conditionalDefines = options.ConditionalDefines
        )

        let lines = text.Split '\n'

        let between (startLine, startColumn) (endLine, endColumn) =
            lines[startLine..endLine]
            |> Array.mapi (fun index line ->
                let line =
                    if startLine + index = endLine then
                        line.Substring(0, endColumn)
                    else
                        line

                if index = 0 then
                    String(' ', startColumn) + line.Substring startColumn
                else
                    line)

        [
            let mutable start = (0, 0)

            for separator in ends do
                between start (separator.Line - 1, separator.Column)
                start <- (separator.Line - 1, separator.Column + 2)

            between start (lines.Length - 1, lines[lines.Length - 1].Length)
        ]

    let private addInteraction (checker: FSharpChecker) (options: FSharpParsingOptions) history (lines: string[]) =
        async {
            let source = SourceText.ofString (String.Join("\n", lines))
            let! parsed = checker.ParseFile(options.SourceFiles[0], source, options, cache = false)

            let declarations =
                match parsed.ParseTree with
                | ParsedInput.ImplFile(ParsedImplFileInput(contents = contents)) ->
                    contents
                    |> List.collect (fun (SynModuleOrNamespace(decls = declarations)) -> declarations)
                | ParsedInput.SigFile _ -> []

            let opens = ResizeArray<string>()
            let mutable isEmpty = true

            for declaration in declarations do
                match declaration with
                // F# Interactive has carried the directive out. Its effect is in the references and the source files.
                | SynModuleDecl.HashDirective(_, range) ->
                    for line in range.StartLine - 1 .. range.EndLine - 1 do
                        lines[line] <- ""
                | SynModuleDecl.Open(_, range) ->
                    isEmpty <- false
                    opens.Add((source.GetSubTextFromRange range).Replace('\n', ' '))
                | _ -> isEmpty <- false

            if isEmpty then
                return history
            else
                let count = history.Count + 1

                let itLine =
                    match List.tryLast declarations with
                    | Some(SynModuleDecl.Expr(_, range)) when lines[range.StartLine - 1].AsSpan(0, range.StartColumn).IsWhiteSpace() ->
                        range.StartLine - 1
                    | _ -> lines.Length

                // The indentation also lands in multi-line strings. Only their types matter here.
                let body =
                    seq {
                        $"module {moduleName count} ="

                        for index, line in Seq.indexed lines do
                            if index = itLine then
                                "    let it ="

                            if index < itLine then "    " + line else "        " + line

                        $"open {moduleName count}"
                        yield! opens
                    }

                return
                    { history with
                        Count = count
                        Source = history.Source + String.Join("\n", body) + "\n"
                        Opens = [ yield! Seq.rev opens; $"open {moduleName count}"; yield! history.Opens ]
                    }
        }

    /// Adds an input that ran to completion.
    let add checker options code references sourceFiles history =
        async {
            let mutable history = history

            for interaction in interactions options code do
                let! next = addInteraction checker options history interaction
                history <- next

            return
                { history with
                    References = [ yield! history.References; yield! references ]
                    SourceFiles = [ yield! history.SourceFiles; yield! sourceFiles ]
                }
        }

type private InteractiveSession =
    {
        /// The history has no file on disk: its content only lives in the workspace.
        HistoryPath: string
        ParsingOptions: FSharpParsingOptions
        /// The references and options of an empty script, once they are known.
        Script: FSharpProjectSnapshot voption
        History: InteractiveHistory
        /// The open inputs and their text, which is not known before the client opens the document.
        Inputs: ImmutableDictionary<string, string voption>
    }

/// Projects for the inputs of F# Interactive sessions. A host that runs F# Interactive reports what the session
/// executed, and the server checks the next input against it. Nothing here talks to F# Interactive.
type InteractiveSessions
    (
        workspace: FSharpWorkspace,
        jsonRpc: JsonRpc,
        initializeManager: IInitializeManager<InitializeParams, InitializeResult>,
        refreshQueue: SemanticTokensRefreshQueue,
        logger: ILspLogger
    ) =
    let gate = obj ()
    let sessions = Dictionary<string, InteractiveSession>(StringComparer.Ordinal)
    let shutdown = new CancellationTokenSource()

    /// Asks the client to pull the diagnostics of the open inputs again. On its own it pulls them only after an edit.
    let refreshDiagnostics () =
        let isSupported =
            match initializeManager.GetInitializeParams().Capabilities.Workspace with
            | null -> false
            | workspace ->
                match workspace.Diagnostics with
                | null -> false
                | diagnostics -> diagnostics.RefreshSupport

        if isSupported then
            // Outside the request queue: a client may pull before it answers.
            Task.Run(fun () ->
                task {
                    try
                        do! jsonRpc.InvokeWithCancellationAsync(Methods.WorkspaceDiagnosticRefreshName, cancellationToken = shutdown.Token)
                    with error ->
                        logger.LogWarning($"Unable to refresh the diagnostics of F# Interactive inputs: {error.Message}", [||])
                }
                :> Task)
            |> ignore

    let projectOf session path =
        FSharpProjectIdentifier(Path.Combine(nonNull (Path.GetDirectoryName session.HistoryPath), "F# Interactive.fsproj"), path + ".dll")

    let tryFindInputLocked (uri: Uri) =
        if uri.IsFile then
            sessions
            |> Seq.tryPick (fun (KeyValue(id, session)) ->
                match session.Inputs.TryGetValue uri.LocalPath with
                | true, text -> Some(struct (id, session, text))
                | _ -> None)
        else
            None

    let editLocked session path text =
        workspace.Files.Edit(Uri path, InteractiveHistory.header session.History + text)

    /// Registers the project of an input whose document is open.
    let registerLocked session path =
        match session.Script, session.Inputs[path] with
        | ValueSome script, ValueSome text ->
            editLocked session path text

            let references =
                [
                    for reference in script.ReferencesOnDisk do
                        reference.Path
                    yield! session.History.References
                ]
                |> List.distinct

            let sourceFiles =
                [
                    yield! List.distinct session.History.SourceFiles
                    if session.History.Count > 0 then
                        session.HistoryPath
                    path
                ]

            let identifier = projectOf session path

            workspace.Projects.AddOrUpdate(
                ProjectConfig(
                    identifier.ProjectFileName,
                    Some identifier.OutputFileName,
                    references,
                    script.OtherOptions,
                    useScriptResolutionRules = true
                ),
                sourceFiles
            )
            |> ignore
        | ValueNone, ValueSome text -> editLocked session path text
        | _, ValueNone -> ()

    let registerAllLocked session =
        if session.History.Count > 0 then
            workspace.Files.Edit(Uri session.HistoryPath, session.History.Source)

        for KeyValue(path, _) in session.Inputs do
            registerLocked session path

        refreshQueue.Enqueue()
        refreshDiagnostics ()

    let endLocked id =
        match sessions.TryGetValue id with
        | true, session ->
            sessions.Remove id |> ignore

            for KeyValue(path, text) in session.Inputs do
                workspace.Projects.Remove(projectOf session path)
                // Without the header, in case the document becomes an input again.
                text |> ValueOption.iter (fun text -> workspace.Files.Edit(Uri path, text))

            if session.History.Count > 0 then
                workspace.Files.Close(Uri session.HistoryPath)
        | _ -> ()

    let update id change =
        lock gate (fun () ->
            match sessions.TryGetValue id with
            | true, session ->
                let session = change session
                sessions[id] <- session
                registerAllLocked session
            | _ -> logger.LogWarning("Unknown F# Interactive session.", [| id :> obj |]))

    /// Finds the references of an empty script. Inputs only get lexical colours until then.
    let resolveScript id historyPath workingDirectory options =
        task {
            try
                let! script, _ =
                    Async.StartAsTask(
                        workspace.Checker.GetProjectSnapshotFromScript(
                            Path.Combine(workingDirectory, "stdin.fsx"),
                            SourceTextNew.ofString "",
                            otherFlags = options,
                            useFsiAuxLib = true,
                            assumeDotNetFramework = false,
                            userOpName = "LSP interactive session"
                        ),
                        cancellationToken = shutdown.Token
                    )

                lock gate (fun () ->
                    match sessions.TryGetValue id with
                    // A session restarted in the meantime resolves its own.
                    | true, session when session.HistoryPath = historyPath ->
                        let session =
                            { session with
                                Script = ValueSome script
                            }

                        sessions[id] <- session
                        registerAllLocked session
                    | _ -> ())
            with
            | :? OperationCanceledException -> ()
            | error -> logger.LogException(error, "Unable to resolve the references of an F# Interactive session.", [||])
        }

    /// Starts a session, or starts it over after a reset. The inputs of the earlier one are forgotten.
    member _.Start(id: string, workingDirectory: string, options: string[]) =
        let historyPath =
            Path.Combine(Path.GetTempPath(), "fsi-session-" + Guid.NewGuid().ToString("N"), "History.fsx")

        let parsingOptions, _ =
            workspace.Checker.GetParsingOptionsFromCommandLineArgs(
                [ historyPath ],
                List.ofArray options,
                isInteractive = true,
                isEditing = true
            )

        lock gate (fun () ->
            endLocked id

            sessions[id] <-
                {
                    HistoryPath = historyPath
                    ParsingOptions = parsingOptions
                    Script = ValueNone
                    History = InteractiveHistory.Empty
                    Inputs = ImmutableDictionary.Create pathComparer
                })

        Task.Run(fun () -> resolveScript id historyPath workingDirectory options :> Task)
        |> ignore

    member _.End(id: string) = lock gate (fun () -> endLocked id)

    /// Makes a document an input of the session. The client may have opened the document already.
    member _.AddInput(id: string, uri: Uri) =
        task {
            let! source = workspace.Query.GetSource uri

            let text =
                match source with
                | Some source -> ValueSome(string source)
                | None -> ValueNone

            update id (fun session ->
                { session with
                    Inputs = session.Inputs.SetItem(uri.LocalPath, text)
                })
        }

    /// Adds code the session ran to completion, with the references and files that its directives resolved to.
    member _.AddSubmission(id: string, code: string, references: string[], sourceFiles: string[]) =
        task {
            match lock gate (fun () -> sessions.TryGetValue id) with
            | true, session ->
                let! history =
                    session.History
                    |> InteractiveHistory.add
                        workspace.Checker
                        session.ParsingOptions
                        (code.Replace("\r\n", "\n"))
                        (List.ofArray references)
                        (List.ofArray sourceFiles)

                update id (fun session -> { session with History = history })
            | _ -> logger.LogWarning("Unknown F# Interactive session.", [| id :> obj |])
        }

    /// Records the new text of a document. False if the document is not an input of any session.
    member _.Update(uri: Uri, text: string) =
        lock gate (fun () ->
            match tryFindInputLocked uri with
            | Some(struct (id, session, previous)) ->
                let session =
                    { session with
                        Inputs = session.Inputs.SetItem(uri.LocalPath, ValueSome text)
                    }

                sessions[id] <- session

                if previous.IsSome then
                    editLocked session uri.LocalPath text
                else
                    registerLocked session uri.LocalPath

                true
            | None -> false)

    /// Forgets a closed document.
    member _.Remove(uri: Uri) =
        lock gate (fun () ->
            match tryFindInputLocked uri with
            | Some(struct (id, session, _)) ->
                sessions[id] <-
                    { session with
                        Inputs = session.Inputs.Remove uri.LocalPath
                    }

                workspace.Projects.Remove(projectOf session uri.LocalPath)
            | None -> ())

    /// What precedes the client's text in the document that is checked: empty unless the document is an input.
    member internal _.HeaderOf(uri: Uri) =
        lock gate (fun () ->
            match tryFindInputLocked uri with
            | Some(struct (_, session, _)) -> InteractiveHistory.header session.History
            | None -> "")

    interface IOnServerShutdown with
        member _.ShutdownAsync() =
            shutdown.Cancel()
            Task.CompletedTask

        member _.ExitAsync() = Task.CompletedTask

/// Converts positions in the document that is checked to positions in the client's text.
module internal InteractiveInput =

    let lineCount (header: string) =
        MemoryExtensions.Count(header.AsSpan(), '\n')

    let source (header: string) (source: ISourceText) =
        if header.Length = 0 then
            source
        else
            SourceText.ofString (source.GetSubTextString(header.Length, source.Length - header.Length))

    /// The range in the client's text, or none for a range in the header.
    let tryRange header (range: range) =
        match lineCount header with
        | 0 -> ValueSome range
        | lines when range.StartLine <= lines -> ValueNone
        | lines ->
            ValueSome(
                Range.mkRange
                    range.FileName
                    (Position.mkPos (range.StartLine - lines) range.StartColumn)
                    (Position.mkPos (range.EndLine - lines) range.EndColumn)
            )

    /// The diagnostics in the client's text. Nobody else reports any for an input, so the messages need no prefix.
    let diagnostics header (diagnostics: #Diagnostic seq) : Diagnostic[] =
        let lines = lineCount header

        let shift (position: LspPosition) =
            LspPosition(Line = position.Line - lines, Character = position.Character)

        [|
            for diagnostic in diagnostics do
                let range = diagnostic.Range

                if range.Start.Line >= lines then
                    diagnostic.Range <- LspRange(Start = shift range.Start, End = shift range.End)

                    if
                        lines > 0
                        && diagnostic.Message.StartsWith(DiagnosticMessagePrefix, StringComparison.Ordinal)
                    then
                        diagnostic.Message <- diagnostic.Message.Substring DiagnosticMessagePrefix.Length

                    diagnostic :> Diagnostic
        |]
