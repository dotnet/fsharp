// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Interactive

open System
open System.Collections.Immutable
open System.ComponentModel.Composition
open System.Threading
open System.Threading.Tasks

open Microsoft.VisualStudio.Core.Imaging
open Microsoft.VisualStudio.Imaging
open Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion
open Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data
open Microsoft.VisualStudio.Language.StandardClassification
open Microsoft.VisualStudio.LanguageServer.Client
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.Adornments
open Microsoft.VisualStudio.Utilities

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
        insertText: string | null
        sortText: string | null
        documentation: MarkupText | null
        data: string | null
    }

[<CLIMutable>]
type CompletionEntries = { items: CompletionEntry[] | null }

module internal CompletionNames =

    let isPartOfName (c: char) =
        Char.IsLetterOrDigit c || c = '_' || c = '\''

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
        | 118122 -> KnownImageIds.ExtensionMethod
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
    (broker: ILanguageServiceBroker2, documents: ITextDocumentFactoryService, scanners: ILexicalScannerFactory) =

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
            let isTyped = trigger.Reason = CompletionTriggerReason.Insertion

            if isTyped && trigger.Character <> '.' && not (CompletionNames.isPartOfName trigger.Character) then
                CompletionStartData.DoesNotParticipateInCompletion
            else
                let snapshot = location.Snapshot
                let mutable first = location.Position
                let mutable last = location.Position

                while first > 0 && CompletionNames.isPartOfName snapshot[first - 1] do
                    first <- first - 1

                while last < snapshot.Length && CompletionNames.isPartOfName snapshot[last] do
                    last <- last + 1

                CompletionStartData(CompletionParticipation.ProvidesItems, SnapshotSpan(snapshot, first, last - first))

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

/// Enter and Tab insert the selected name without help from here. Any other character that cannot be part of a name
/// closes the list and inserts nothing, as in the F# editor.
[<Sealed>]
type internal InteractiveCompletionCommitManager() =

    static let closing =
        [
            for character in ' ' .. '~' do
                if not (CompletionNames.isPartOfName character) then
                    character
        ]

    interface IAsyncCompletionCommitManager with

        member _.PotentialCommitCharacters = closing

        member _.ShouldCommitCompletion(session, _location, _typed, _cancellationToken) =
            session.Dismiss()
            false

        member _.TryCommit(_session, _buffer, _item, _typed, _cancellationToken) = CommitResult.Unhandled

[<Export(typeof<IAsyncCompletionCommitManagerProvider>)>]
[<Name("F# Interactive completion")>]
[<ContentType(InteractiveInputContentType.Name)>]
type internal InteractiveCompletionCommitManagerProvider() =

    let manager = InteractiveCompletionCommitManager()

    interface IAsyncCompletionCommitManagerProvider with
        member _.GetOrCreate _view = manager

[<Export(typeof<IAsyncCompletionSourceProvider>)>]
[<Name("F# Interactive completion")>]
[<ContentType(InteractiveInputContentType.Name)>]
type internal InteractiveCompletionSourceProvider
    [<ImportingConstructor>]
    (broker: ILanguageServiceBroker2, documents: ITextDocumentFactoryService, scanners: ILexicalScannerFactory) =

    let source = InteractiveCompletionSource(broker, documents, scanners)

    interface IAsyncCompletionSourceProvider with
        member _.GetOrCreate _view = source