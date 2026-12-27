// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Interactive

open System
open System.Collections.Concurrent
open System.Collections.Immutable
open System.ComponentModel.Composition
open System.Threading
open System.Threading.Tasks

open Microsoft.Internal.VisualStudio.Shell.Interop
open Microsoft.VisualStudio.Core.Imaging
open Microsoft.VisualStudio.Imaging
open Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion
open Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data
open Microsoft.VisualStudio.Language.StandardClassification
open Microsoft.VisualStudio.LanguageServer.Client
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.Adornments
open Microsoft.VisualStudio.Text.PatternMatching
open Microsoft.VisualStudio.Utilities
open Microsoft.VisualStudio.Utilities.UnifiedSettings

// The parts of the protocol that completion needs, named as in the messages. The protocol types of Visual Studio
// would tie the window to the version of System.Text.Json it was compiled with. The types are public because the
// serializer skips the fields of an internal record.

[<CLIMutable>]
type DocumentName = { uri: string }

[<CLIMutable>]
type DocumentPosition = { line: int; character: int }

[<CLIMutable>]
type CompletionRequest =
    {
        textDocument: DocumentName
        position: DocumentPosition
    }

[<CLIMutable>]
type MarkupText = { kind: string; value: string }

[<CLIMutable>]
type CompletionEntry =
    {
        label: string
        kind: int
        /// The full name. A keyword has none.
        detail: string | null
        insertText: string | null
        sortText: string | null
        documentation: MarkupText | null
        data: string | null
    }

[<CLIMutable>]
type CompletionEntries = { items: CompletionEntry[] | null }

module internal CompletionKinds =

    /// Visual Studio adds it to those of LSP.
    [<Literal>]
    let ExtensionMethod = 118122

module internal CompletionNames =

    let isPartOfName (c: char) =
        Char.IsLetterOrDigit c || c = '_' || c = '\''

    /// True for the first character of a new name, not for one added to a name.
    let startsName (snapshot: ITextSnapshot) position =
        let isLetterOrDigit index =
            index >= 0
            && index < snapshot.Length
            && (Char.IsLetterOrDigit snapshot[index] || snapshot[index] = '_')

        isLetterOrDigit position
        && not (Char.IsDigit snapshot[position])
        && not (isLetterOrDigit (position - 1))
        && not (isLetterOrDigit (position + 1))

    /// The name at the caret, which a selected item replaces: where it starts in the line, and its length.
    let nameAt (line: string) caret =
        /// Where the name in double backticks starts that is open before the caret.
        let rec openBackticks from isOpen start =
            match line.IndexOf("``", from, StringComparison.Ordinal) with
            | found when found < 0 || found >= caret -> if isOpen then ValueSome start else ValueNone
            | found -> openBackticks (found + 2) (not isOpen) found

        match openBackticks 0 false 0 with
        | ValueSome first ->
            match line.IndexOf("``", first + 2, StringComparison.Ordinal) with
            | -1 -> struct (first, line.Length - first)
            | closing -> struct (first, closing + 2 - first)
        | ValueNone ->
            let mutable first = caret
            let mutable last = caret

            while first > 0 && isPartOfName line[first - 1] do
                first <- first - 1

            if first < caret then
                while last < line.Length && isPartOfName line[last] do
                    last <- last + 1

            struct (first, last - first)

/// The IntelliSense options of F#, which the window shares with the editor.
[<Export; Sealed>]
type internal InteractiveCompletionOptions [<ImportingConstructor>] ([<Import(typeof<SVsServiceProvider>)>] services: IServiceProvider) =

    let reader =
        lazy (services.GetService typeof<SVsUnifiedSettingsManager> :?> ISettingsManager).GetReader()

    let read name =
        reader.Value.GetValueOrThrow<'T> $"languages.fsharp.intelliSense.{name}"

    member _.ShowAfterCharIsTyped: bool = read "showAfterCharIsTyped"
    member _.ShowAfterCharIsDeleted: bool = read "showAfterCharIsDeleted"

    /// True if Enter also goes to the window, which starts a new line or runs the input.
    member _.SendsEnter isFullyTyped =
        match read "enterKeySetting" with
        | "AlwaysNewline" -> true
        | "NewlineOnCompleteWord" -> isFullyTyped
        | _ -> false

/// How many times the user has inserted each name. As in the F# editor, those used most lead the list.
[<Export; Sealed>]
type internal InteractiveCompletionHistory() =

    let uses = ConcurrentDictionary<string, int>(StringComparer.Ordinal)

    member _.Add(entry: CompletionEntry) =
        match entry.detail with
        | NonNull name when entry.kind <> CompletionKinds.ExtensionMethod -> uses.AddOrUpdate(name, 1, (fun _ count -> count + 1)) |> ignore
        | _ -> ()

    member _.Uses(entry: CompletionEntry) =
        match entry.detail with
        | NonNull name ->
            match uses.TryGetValue name with
            | true, count -> count
            | _ -> 0
        | _ -> 0

module internal CompletionPresentation =

    /// The images of LSP's CompletionItemKind, the same as in the F# editor.
    let private imageId kind =
        match kind with
        | 2
        | 3 -> KnownImageIds.MethodPublic
        | 5 -> KnownImageIds.FieldPublic
        | 6 -> KnownImageIds.LocalVariable
        | 7 -> KnownImageIds.ClassPublic
        | 8 -> KnownImageIds.InterfacePublic
        | 9 -> KnownImageIds.ModulePublic
        | 10 -> KnownImageIds.PropertyPublic
        | 13 -> KnownImageIds.EnumerationPublic
        | 14 -> KnownImageIds.IntellisenseKeyword
        | 20 -> KnownImageIds.EnumerationItemPublic
        | 21 -> KnownImageIds.ConstantPublic
        | 22 -> KnownImageIds.StructurePublic
        | 23 -> KnownImageIds.EventPublic
        | 25 -> KnownImageIds.Type
        // The kinds that Visual Studio adds.
        | 118116 -> KnownImageIds.Namespace
        | 118120 -> KnownImageIds.DelegatePublic
        | CompletionKinds.ExtensionMethod -> KnownImageIds.ExtensionMethod
        | _ -> KnownImageIds.TextElement

    let icon kind =
        ImageElement(ImageId(KnownImageIds.ImageCatalogGuid, imageId kind))

    let private codeLine (scanner: ILexicalScanner) (line: string) =
        let tokens = ResizeArray()
        scanner.ScanLine(line, tokens)

        ClassifiedTextElement(
            seq {
                let mutable position = 0

                for token in tokens do
                    if token.Start >= position && token.IsWithin line then
                        if token.Start > position then
                            ClassifiedTextRun(PredefinedClassificationTypeNames.Text, line.Substring(position, token.Start - position))

                        ClassifiedTextRun(
                            LexicalClassification.nameOf token.Kind
                            |> ValueOption.defaultValue PredefinedClassificationTypeNames.Text,
                            line.Substring(token.Start, token.Length)
                        )

                        position <- token.Start + token.Length

                if position < line.Length then
                    ClassifiedTextRun(PredefinedClassificationTypeNames.Text, line.Substring position)
            }
        )

    /// Shows the Markdown that the server writes: paragraphs, inline code and fenced F# code.
    let description (scanners: ILexicalScannerFactory) (markdown: string) =
        let blocks = markdown.Replace("\r\n", "\n").Split([| "```" |], StringSplitOptions.None)

        let elements =
            seq {
                for index, block in Seq.indexed blocks do
                    if index % 2 = 1 then
                        let scanner = scanners.CreateScanner()

                        // The first line names the language.
                        for line in block.TrimEnd('\n').Split('\n') |> Seq.skip 1 do
                            codeLine scanner line :> obj
                    else
                        for paragraph in block.Split([| "\n\n" |], StringSplitOptions.RemoveEmptyEntries) do
                            if not (String.IsNullOrWhiteSpace paragraph) then
                                ClassifiedTextElement(
                                    ClassifiedTextRun(PredefinedClassificationTypeNames.NaturalLanguage, paragraph.Trim().Replace("`", ""))
                                )
            }

        ContainerElement(ContainerElementStyle.Stacked, elements |> Seq.toArray)

/// Visual Studio's own completion for language servers asks for the document of the view. The view of this window
/// shows a projection of many buffers, which no server knows.
[<Sealed>]
type internal InteractiveCompletionSource
    (
        broker: ILanguageServiceBroker2,
        documents: ITextDocumentFactoryService,
        scanners: ILexicalScannerFactory,
        options: InteractiveCompletionOptions
    ) =

    let requestAsync rpcMethod (buffer: ITextBuffer) (parameters: ITextSnapshot -> 'Request) (cancellationToken: CancellationToken) =
        task {
            try
                let! (response: 'Response) =
                    broker.RequestAsync(
                        DocumentRequest<'Request, 'Response>(
                            Method = rpcMethod,
                            LanguageServerName = InteractiveLanguageClient.Name,
                            TextBuffer = buffer,
                            ParameterFactory = parameters
                        ),
                        cancellationToken
                    )

                return
                    match box response with
                    | null -> ValueNone
                    | _ -> ValueSome response
            with e when not (e :? OperationCanceledException) ->
                // The server is not running or has stopped.
                return ValueNone
        }

    let toItem source (entry: CompletionEntry) =
        let orLabel (text: string | null) =
            match text with
            | null -> entry.label
            | text -> text

        let item =
            CompletionItem(
                entry.label,
                source,
                CompletionPresentation.icon entry.kind,
                ImmutableArray.Empty,
                "",
                orLabel entry.insertText,
                orLabel entry.sortText,
                entry.label,
                ImmutableArray.Empty
            )

        item.Properties.AddProperty(typeof<CompletionEntry>, entry)
        item

    interface IAsyncCompletionSource with

        member _.InitializeCompletion(trigger, location, _cancellationToken) =
            let snapshot = location.Snapshot
            let last = location.Position - 1

            let isWanted =
                match trigger.Reason with
                | CompletionTriggerReason.Insertion ->
                    last >= 0
                    && (snapshot[last] = '.'
                        || (options.ShowAfterCharIsTyped && CompletionNames.startsName snapshot last))
                | CompletionTriggerReason.Backspace
                | CompletionTriggerReason.Deletion ->
                    last >= 0
                    && options.ShowAfterCharIsDeleted
                    && (Char.IsLetterOrDigit snapshot[last] || snapshot[last] = '.')
                | _ -> true

            if isWanted then
                let line = location.GetContainingLine()

                let struct (first, length) =
                    CompletionNames.nameAt (line.GetText()) (location - line.Start)

                CompletionStartData(CompletionParticipation.ProvidesItems, SnapshotSpan(line.Start + first, length))
            else
                CompletionStartData.DoesNotParticipateInCompletion

        member this.GetCompletionContextAsync(session, _trigger, location, _applicableToSpan, cancellationToken) =
            task {
                let buffer = location.Snapshot.TextBuffer

                match documents.TryGetTextDocument buffer with
                | true, NonNull document ->
                    session.Properties[typeof<InteractiveCompletionSource>] <- buffer

                    let! (response: CompletionEntries voption) =
                        requestAsync
                            "textDocument/completion"
                            buffer
                            (fun snapshot ->
                                let position = location.TranslateTo(snapshot, PointTrackingMode.Positive)
                                let line = position.GetContainingLine()

                                {
                                    textDocument =
                                        {
                                            uri = Uri(document.FilePath).AbsoluteUri
                                        }
                                    position =
                                        {
                                            line = line.LineNumber
                                            character = position.Position - line.Start.Position
                                        }
                                })
                            cancellationToken

                    return
                        match response with
                        | ValueSome { items = NonNull items } ->
                            CompletionContext(ImmutableArray.CreateRange(items |> Seq.map (toItem this)))
                        | _ -> CompletionContext.Empty
                | _ -> return CompletionContext.Empty
            }

        member _.GetDescriptionAsync(session, item, cancellationToken) =
            task {
                let entry = item.Properties.GetProperty<CompletionEntry> typeof<CompletionEntry>

                match entry.documentation, session.Properties.TryGetProperty<ITextBuffer> typeof<InteractiveCompletionSource> with
                | NonNull documentation, _ -> return CompletionPresentation.description scanners documentation.value :> obj
                | _, (true, NonNull buffer) ->
                    let! (resolved: CompletionEntry voption) =
                        requestAsync "completionItem/resolve" buffer (fun _ -> entry) cancellationToken

                    return
                        match resolved with
                        | ValueSome { documentation = NonNull documentation } ->
                            CompletionPresentation.description scanners documentation.value :> obj
                        | _ -> ""
                | _ -> return ""
            }

/// Decides which names the list shows, in what order, and which one it selects.
[<Sealed>]
type internal InteractiveCompletionItemManager(matchers: IPatternMatcherFactory, history: InteractiveCompletionHistory) =

    let entryOf (item: CompletionItem) =
        item.Properties.GetProperty<CompletionEntry> typeof<CompletionEntry>

    /// Names used equally often are in alphabetical order, the others in that of the server.
    let sortKey (item: CompletionItem) =
        let uses = history.Uses(entryOf item)
        struct (-uses, (if uses > 0 then "" else item.SortText), item.DisplayText.ToUpperInvariant())

    interface IAsyncCompletionItemManager2 with

        member _.SortCompletionItemListAsync(session, data, _cancellationToken) =
            Task.FromResult(session.CreateCompletionList(data.InitialItemList |> Seq.sortBy sortKey))

        member _.SortCompletionListAsync(_session, data, _cancellationToken) =
            Task.FromResult(ImmutableArray.CreateRange(data.InitialItemList |> Seq.sortBy sortKey))

        member _.UpdateCompletionListAsync(session, data, cancellationToken) =
            let items = data.InitialSortedItemList
            let span = session.ApplicableToSpan.GetSpan data.Snapshot

            let isAfterDot =
                span.Start.Position > 0 && data.Snapshot[span.Start.Position - 1] = '.'

            let ranked =
                CompletionRanking.tryRank
                    matchers
                    (span.GetText())
                    isAfterDot
                    data.InitialTrigger.Reason
                    data.Trigger.Reason
                    data.Trigger.Character
                    (items |> Seq.map _.FilterText)
                    cancellationToken

            let model: FilteredCompletionModel | null =
                match ranked with
                | ValueNone -> null
                | ValueSome ranked ->
                    let itemAt index = items[ranked.Names[index].Index]

                    let highlighted =
                        ranked.Names
                        |> Seq.map (fun name ->
                            match name.Pattern with
                            | ValueSome pattern -> CompletionItemWithHighlight(items[name.Index], pattern.MatchedSpans)
                            | ValueNone -> CompletionItemWithHighlight items[name.Index])

                    FilteredCompletionModel(
                        session.CreateCompletionList highlighted,
                        ranked.Selected,
                        data.SelectedFilters,
                        (if ranked.IsHardSelection then
                             UpdateSelectionHint.Selected
                         else
                             UpdateSelectionHint.SoftSelected),
                        true,
                        (match ranked.Unique with
                         | ValueSome index -> itemAt index
                         | ValueNone -> null)
                    )

            Task.FromResult model

[<Export(typeof<IAsyncCompletionItemManagerProvider>)>]
[<Name("F# Interactive completion")>]
[<ContentType(InteractiveInputContentType.Name)>]
type internal InteractiveCompletionItemManagerProvider
    [<ImportingConstructor>]
    (matchers: IPatternMatcherFactory, history: InteractiveCompletionHistory) =

    let manager = InteractiveCompletionItemManager(matchers, history)

    interface IAsyncCompletionItemManagerProvider with
        member _.GetOrCreate _view = manager

/// Enter, Tab and some characters insert the selected name, the same characters as in the F# editor. Any other
/// character that cannot be part of a name closes the list and inserts nothing.
[<Sealed>]
type internal InteractiveCompletionCommitManager(options: InteractiveCompletionOptions, history: InteractiveCompletionHistory) =

    static let committing = """{};+-*/%&^~?@#"\"""

    static let closing =
        [
            for character in ' ' .. '~' do
                if not (CompletionNames.isPartOfName character) then
                    character
        ]

    interface IAsyncCompletionCommitManager with

        member _.PotentialCommitCharacters = closing

        member _.ShouldCommitCompletion(session, _location, typed, _cancellationToken) =
            let commits = committing.IndexOf typed >= 0

            if not commits then
                session.Dismiss()

            commits

        member _.TryCommit(session, _buffer, item, typed, _cancellationToken) =
            history.Add(item.Properties.GetProperty<CompletionEntry> typeof<CompletionEntry>)

            // The span is in the buffer of the view, not in the input that the list is for.
            let span = session.ApplicableToSpan
            let isFullyTyped () = span.GetText span.TextBuffer.CurrentSnapshot = item.DisplayText

            if typed = '\n' && options.SendsEnter(isFullyTyped ()) then
                CommitResult(false, CommitBehavior.RaiseFurtherReturnKeyAndTabKeyCommandHandlers)
            else
                CommitResult.Unhandled

[<Export(typeof<IAsyncCompletionCommitManagerProvider>)>]
[<Name("F# Interactive completion")>]
[<ContentType(InteractiveInputContentType.Name)>]
type internal InteractiveCompletionCommitManagerProvider
    [<ImportingConstructor>]
    (options: InteractiveCompletionOptions, history: InteractiveCompletionHistory) =

    let manager = InteractiveCompletionCommitManager(options, history)

    interface IAsyncCompletionCommitManagerProvider with
        member _.GetOrCreate _view = manager

[<Export(typeof<IAsyncCompletionSourceProvider>)>]
[<Name("F# Interactive completion")>]
[<ContentType(InteractiveInputContentType.Name)>]
type internal InteractiveCompletionSourceProvider
    [<ImportingConstructor>]
    (
        broker: ILanguageServiceBroker2,
        documents: ITextDocumentFactoryService,
        scanners: ILexicalScannerFactory,
        options: InteractiveCompletionOptions
    ) =

    let source = InteractiveCompletionSource(broker, documents, scanners, options)

    interface IAsyncCompletionSourceProvider with
        member _.GetOrCreate _view = source
