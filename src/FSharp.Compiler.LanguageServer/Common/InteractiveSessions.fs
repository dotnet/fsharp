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
        /// The #I and #i directives, which say where later directives search.
        SearchPaths: string list
        References: string list
        /// The files the interactions loaded with #load.
        SourceFiles: string list
    }

    static member Empty =
        {
            Count = 0
            Source = "namespace global\n"
            Opens = []
            SearchPaths = []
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
                // The checker reads the directives of the input too.
                yield! history.SearchPaths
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
            let searchPaths = ResizeArray<string>()
            // Where the declarations start.
            let mutable column = ValueNone

            for declaration in declarations do
                match declaration with
                // F# Interactive has carried the directive out. Its effect is in the references and the source files.
                | SynModuleDecl.HashDirective(ParsedHashDirective(ident = name), range) ->
                    match name with
                    | "I"
                    | "i" -> searchPaths.Add(source.GetSubTextFromRange range)
                    | _ -> ()

                    for line in range.StartLine - 1 .. range.EndLine - 1 do
                        lines[line] <- ""
                | _ ->
                    column <- column |> ValueOption.orElse (ValueSome declaration.Range.StartColumn)

                    match declaration with
                    | SynModuleDecl.Open(_, range) -> opens.Add((source.GetSubTextFromRange range).Replace('\n', ' '))
                    | _ -> ()

            let history =
                { history with
                    SearchPaths = [ yield! history.SearchPaths; yield! searchPaths ]
                }

            match column with
            | ValueNone -> return history
            | ValueSome column ->
                let count = history.Count + 1

                let itStart =
                    match List.tryLast declarations with
                    | Some(SynModuleDecl.Expr(_, range)) -> ValueSome range.Start
                    | _ -> ValueNone

                // The indentation also lands in multi-line strings. Only their types matter here.
                let body =
                    seq {
                        $"module {moduleName count} ="

                        for index, line in Seq.indexed lines do
                            match itStart with
                            | ValueSome start when index = start.Line - 1 ->
                                // A comment can precede the expression on its line.
                                "    " + line.Substring(0, start.Column)
                                String(' ', 4 + column) + "let it ="
                                String(' ', 8 + start.Column) + line.Substring start.Column
                            | ValueSome start when index >= start.Line -> "        " + line
                            | _ -> "    " + line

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

type private SessionInput =
    {
        /// Not known before the client opens the document.
        Text: string voption
        /// The line of a directive that is still being typed.
        HeldLine: int option
        /// The other directives, after the search paths of the session. Empty if there are none.
        Directives: string
        /// The script with these directives, once its references and files are known.
        Script: FSharpProjectSnapshot voption
    }

    static member Empty =
        {
            Text = ValueNone
            HeldLine = None
            Directives = ""
            Script = ValueNone
        }

type private InteractiveSession =
    {
        /// The history has no file on disk: its content only lives in the workspace.
        HistoryPath: string
        ParsingOptions: FSharpParsingOptions
        Options: string[]
        /// The references and options of an empty script, once they are known.
        EmptyScript: FSharpProjectSnapshot voption
        History: InteractiveHistory
        Inputs: ImmutableDictionary<string, SessionInput>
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
                | true, input -> Some(struct (id, session, input))
                | _ -> None)
        else
            None

    let editLocked session path text =
        workspace.Files.Edit(Uri path, InteractiveHistory.header session.History + text)

    /// Registers the project of an input whose document is open.
    let registerLocked session path =
        let input = session.Inputs[path]

        match session.EmptyScript, input.Text with
        | ValueSome emptyScript, ValueSome text ->
            editLocked session path text
            let script = input.Script |> ValueOption.defaultValue emptyScript

            let references =
                [
                    for reference in script.ReferencesOnDisk do
                        reference.Path
                    yield! session.History.References
                ]
                |> List.distinct

            let known = HashSet([ path ], pathComparer)

            let loaded =
                input.Script |> ValueOption.map _.SourceFiles |> ValueOption.defaultValue [||]

            let sourceFiles =
                [
                    yield! session.History.SourceFiles |> List.filter known.Add
                    if session.History.Count > 0 then
                        session.HistoryPath
                    for file in loaded do
                        if known.Add file.FileName then
                            file.FileName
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

            for KeyValue(path, input) in session.Inputs do
                workspace.Projects.Remove(projectOf session path)
                // Without the header, in case the document becomes an input again.
                input.Text
                |> ValueOption.iter (fun text -> workspace.Files.Edit(Uri path, text))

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

    /// Finds the references and files of a script in the background, and gives them to the session.
    let resolveScript
        id
        (session: InteractiveSession)
        path
        text
        (store: FSharpProjectSnapshot -> InteractiveSession -> InteractiveSession)
        =
        Task.Run(fun () ->
            task {
                try
                    let! script, _ =
                        Async.StartAsTask(
                            workspace.Checker.GetProjectSnapshotFromScript(
                                path,
                                SourceTextNew.ofString text,
                                otherFlags = session.Options,
                                useFsiAuxLib = true,
                                assumeDotNetFramework = false,
                                userOpName = "LSP interactive session"
                            ),
                            cancellationToken = shutdown.Token
                        )

                    lock gate (fun () ->
                        match sessions.TryGetValue id with
                        // A session restarted in the meantime resolves its own.
                        | true, current when current.HistoryPath = session.HistoryPath ->
                            let current = store script current
                            sessions[id] <- current
                            registerAllLocked current
                        | _ -> ())
                with
                | :? OperationCanceledException -> ()
                | error -> logger.LogException(error, "Unable to resolve the references of an F# Interactive session.", [||])
            }
            :> Task)
        |> ignore

    /// Sets the text of an input, and resolves its directives if they are new.
    let setText id (session: InteractiveSession) path text =
        let previous = session.Inputs[path]

        let heldLine =
            match previous.Text with
            | ValueSome previousText when not (String.Equals(previousText, text, StringComparison.Ordinal)) ->
                ScriptText.caretLineAfter previousText text
                |> ScriptText.heldLine (ScriptText.lines text)
            | _ -> previous.HeldLine

        let afterSearchPaths (text: string) =
            String.Join("\n", [ yield! session.History.SearchPaths; text ])

        let directives =
            match ScriptText.directives (ScriptText.lines text) heldLine with
            | "" -> ""
            | directives -> afterSearchPaths directives

        if directives <> "" && directives <> previous.Directives then
            resolveScript id session path (afterSearchPaths (ScriptText.effective text heldLine)) (fun script current ->
                match current.Inputs.TryGetValue path with
                | true, input when input.Directives = directives ->
                    { current with
                        Inputs = current.Inputs.SetItem(path, { input with Script = ValueSome script })
                    }
                | _ -> current)

        let input =
            {
                Text = ValueSome text
                HeldLine = heldLine
                Directives = directives
                // Until the new directives are resolved, the earlier ones are closer than none.
                Script = if directives = "" then ValueNone else previous.Script
            }

        { session with
            Inputs = session.Inputs.SetItem(path, input)
        }

    let removeInputLocked id session path =
        sessions[id] <-
            { session with
                Inputs = session.Inputs.Remove path
            }

        workspace.Projects.Remove(projectOf session path)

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

        let session =
            {
                HistoryPath = historyPath
                ParsingOptions = parsingOptions
                Options = options
                EmptyScript = ValueNone
                History = InteractiveHistory.Empty
                Inputs = ImmutableDictionary.Create pathComparer
            }

        lock gate (fun () ->
            endLocked id
            sessions[id] <- session)

        // Inputs only get lexical colours until then.
        resolveScript id session (Path.Combine(workingDirectory, "stdin.fsx")) "" (fun script current ->
            { current with
                EmptyScript = ValueSome script
            })

    member _.End(id: string) = lock gate (fun () -> endLocked id)

    /// Makes a document an input of the session. The client may have opened the document already.
    member _.AddInput(id: string, uri: Uri) =
        let path = uri.LocalPath

        update id (fun session ->
            let addWith text =
                let session =
                    { session with
                        Inputs = session.Inputs.SetItem(path, SessionInput.Empty)
                    }

                match text with
                | ValueSome text -> setText id session path text
                | ValueNone -> session

            // The text of an input is taken from its session: the workspace has it with the header.
            match tryFindInputLocked uri with
            | Some(struct (owner, _, _)) when owner = id -> session
            | Some(struct (owner, other, input)) ->
                removeInputLocked owner other path
                addWith input.Text
            | None -> workspace.Files.GetFileContentIfOpen path |> ValueOption.ofOption |> addWith)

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

                update id (fun session ->
                    // The search paths may be new.
                    ({ session with History = history }, session.Inputs)
                    ||> Seq.fold (fun session (KeyValue(path, input)) ->
                        match input.Text with
                        | ValueSome text -> setText id session path text
                        | ValueNone -> session))
            | _ -> logger.LogWarning("Unknown F# Interactive session.", [| id :> obj |])
        }

    /// Records the new text of a document. False if the document is not an input of any session.
    member _.Update(uri: Uri, text: string) =
        lock gate (fun () ->
            match tryFindInputLocked uri with
            | Some(struct (id, session, previous)) ->
                let session = setText id session uri.LocalPath text
                sessions[id] <- session

                if
                    previous.Text.IsSome
                    && previous.Script.IsSome = session.Inputs[uri.LocalPath].Script.IsSome
                then
                    editLocked session uri.LocalPath text
                else
                    registerLocked session uri.LocalPath

                true
            | None -> false)

    /// Forgets a closed document.
    member _.Remove(uri: Uri) =
        lock gate (fun () ->
            match tryFindInputLocked uri with
            | Some(struct (id, session, _)) -> removeInputLocked id session uri.LocalPath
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
