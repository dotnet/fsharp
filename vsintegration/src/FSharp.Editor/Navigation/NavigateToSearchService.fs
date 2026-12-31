// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.IO
open System.Composition
open System.Collections.Immutable
open System.Collections.Concurrent
open System.Linq
open System.Threading
open System.Threading.Tasks
open System.Globalization
open System.Runtime.InteropServices

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Navigation
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.NavigateTo
open Microsoft.VisualStudio.LanguageServices
open Microsoft.VisualStudio.Text.PatternMatching

open FSharp.Compiler
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Syntax
open CancellableTasks

/// What a parse of a file depends on besides its text. A tree without conditional directives reads the same under any
/// defines, so every target-framework instance of the file shares it.
[<Struct>]
type private ParseKey =
    | AnyDefines of filePath: string * langVersion: string
    | DefinedAs of filePath: string * langVersion: string * defines: string list

/// The navigable items of a document, and the text version they were taken from.
type private NavigableItemsEntry =
    {
        Version: VersionStamp
        /// Parsed without the project's compilation options, while the solution was still loading.
        Approximate: bool
        Items: NavigableItem array
    }

/// Parse-tree navigable items per document, cached on the document's text version, and kept in persistent storage
/// on the text's checksum so that the next session reads them back instead of parsing.
/// Shared by NavigateTo and by the Copilot chat mention provider.
[<Export; Shared>]
type internal FSharpNavigableItemsCache
    [<ImportingConstructor>]
    (
        patternMatcherFactory: IPatternMatcherFactory,
        storageService: IFSharpChecksummedPersistentStorageService,
        [<Import(AllowDefault = true)>] workspace: VisualStudioWorkspace
    ) =

    // Both dictionaries hold the same entry, so a search served from the cache allocates none.
    let cache = ConcurrentDictionary<ParseKey, NavigableItemsEntry>()

    /// For the reader that cannot await the parsing options, and the only place that keeps a parse made while the
    /// solution loads.
    let ofDocument = ConcurrentDictionary<DocumentId, NavigableItemsEntry>()

    do
        if workspace <> null then
            workspace.WorkspaceChanged.Add
            <| fun e ->
                if e.NewSolution.Id <> e.OldSolution.Id then
                    cache.Clear()
                    ofDocument.Clear()

    // The cached parsing options hold while the F# project is unchanged. Awaiting the options instead would also
    // recompute them after an edit to a C# project it references, which they do not depend on.
    let parsingOptionsOf (document: Document) =
        let optionsManager =
            document.Project.Solution.GetFSharpWorkspaceService().FSharpProjectOptionsManager

        match optionsManager.TryGetCachedOptionsByProjectId document.Project.Id with
        | Some(cached, parsingOptions, _) when cached.Version = document.Project.Version -> CancellableTask.singleton parsingOptions
        | _ ->
            document.GetFSharpCompilationOptionsAsync(nameof (FSharpNavigableItemsCache))
            |> CancellableTask.map (fun (_, _, parsingOptions, _) -> parsingOptions)

    let storedUnder anyDefinesKey definedAsKey =
        function
        | ParsedInput.ImplFile(ParsedImplFileInput(trivia = trivia))
        | ParsedInput.SigFile(ParsedSigFileInput(trivia = trivia)) when trivia.ConditionalDirectives.IsEmpty -> anyDefinesKey
        | _ -> definedAsKey

    member _.GetNavigableItems(document: Document) =
        cancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            let! currentVersion = document.GetTextVersionAsync(ct)
            let! parsingOptions = parsingOptionsOf document
            let anyDefinesKey = AnyDefines(document.FilePath, parsingOptions.LangVersionText)

            let definedAsKey =
                DefinedAs(
                    document.FilePath,
                    parsingOptions.LangVersionText,
                    CompilerEnvironment.GetConditionalDefinesForEditing parsingOptions
                )

            let cached key =
                match cache.TryGetValue key with
                | true, entry when entry.Version = currentVersion -> ValueSome entry
                | _ -> ValueNone

            match cached anyDefinesKey |> ValueOption.orElseWith (fun () -> cached definedAsKey) with
            | ValueSome entry ->
                ofDocument[document.Id] <- entry
                return entry.Items
            | ValueNone ->
                let! text = document.GetTextAsync(ct)

                // Storage keeps one entry per document, under one of these, as `storedUnder` keys the one in memory.
                let textChecksum =
                    NavigableItemsIndex.textChecksum parsingOptions.LangVersionText text

                let definesChecksum =
                    CompilerEnvironment.GetConditionalDefinesForEditing parsingOptions
                    |> NavigableItemsIndex.textAndDefinesChecksum textChecksum

                let keep key items =
                    let entry =
                        {
                            Version = currentVersion
                            Approximate = false
                            Items = items
                        }

                    cache[key] <- entry
                    ofDocument[document.Id] <- entry

                match! NavigableItemsIndex.tryLoad storageService document textChecksum with
                | ValueSome items ->
                    keep anyDefinesKey items
                    return items
                | ValueNone ->
                    match! NavigableItemsIndex.tryLoad storageService document definesChecksum with
                    | ValueSome items ->
                        keep definedAsKey items
                        return items
                    | ValueNone ->
                        let! parseResults = document.GetFSharpParseResultsAsync(nameof (FSharpNavigableItemsCache))
                        let parseTree = parseResults.ParseTree
                        let items = NavigateTo.GetNavigableItems parseTree
                        keep (storedUnder anyDefinesKey definedAsKey parseTree) items
                        let checksum = storedUnder textChecksum definesChecksum parseTree
                        do! NavigableItemsIndex.save storageService document checksum items
                        return items
        }

    /// The items of a parse that does not wait for the project's compilation options, for the search that runs while
    /// the solution is still loading. A file behind `#if` can be read under the wrong defines, so what it leaves
    /// behind never answers `GetNavigableItems`.
    member _.GetNavigableItemsWhileLoading(document: Document) =
        cancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            let! currentVersion = document.GetTextVersionAsync(ct)

            match ofDocument.TryGetValue document.Id with
            | true, entry when entry.Version = currentVersion -> return entry.Items
            | _ ->
                let! text = document.GetTextAsync(ct)
                let defines, langVersion = document.GetFsharpParsingOptions()
                let textChecksum = NavigableItemsIndex.textChecksum langVersion text

                let keep items =
                    ofDocument[document.Id] <-
                        {
                            Version = currentVersion
                            Approximate = true
                            Items = items
                        }

                let! stored =
                    cancellableTask {
                        match! NavigableItemsIndex.tryLoad storageService document textChecksum with
                        | ValueSome items -> return ValueSome items
                        | ValueNone ->
                            let checksum = NavigableItemsIndex.textAndDefinesChecksum textChecksum defines
                            return! NavigableItemsIndex.tryLoad storageService document checksum
                    }

                match stored with
                | ValueSome items ->
                    keep items
                    return items
                | ValueNone ->
                    let! parseResults = document.GetFSharpQuickParseResultsAsync(nameof (FSharpNavigableItemsCache))
                    let items = NavigateTo.GetNavigableItems parseResults.ParseTree
                    keep items
                    return items
        }

    /// Uses the version the document already knows: asking for it could read a closed file from disk.
    member _.TryGetCachedNavigableItems(document: Document) =
        match ofDocument.TryGetValue document.Id, document.TryGetTextVersion() with
        | (true, entry), (true, currentVersion) when entry.Version = currentVersion && not entry.Approximate -> ValueSome entry.Items
        | _ -> ValueNone

    member _.CreateMatcherFor(searchPattern: string) =
        let patternMatcher =
            patternMatcherFactory.CreatePatternMatcher(
                searchPattern,
                PatternMatcherCreationOptions(
                    cultureInfo = CultureInfo.CurrentUICulture,
                    flags = PatternMatcherCreationFlags.AllowFuzzyMatching,
                    containerSplitCharacters = [ '.' ]
                )
            )

        fun (item: NavigableItem) ->
            // PatternMatcher will not match operators and some backtick escaped identifiers.
            // To handle them, we fall back to simple substring match.
            let name = item.Name

            if item.NeedsBackticks then
                match name.IndexOf(searchPattern, StringComparison.CurrentCultureIgnoreCase) with
                | i when i > 0 -> ValueSome(PatternMatch(PatternMatchKind.Substring, false, false))
                | 0 when name.Length = searchPattern.Length -> ValueSome(PatternMatch(PatternMatchKind.Exact, false, false))
                | 0 -> ValueSome(PatternMatch(PatternMatchKind.Prefix, false, false))
                | _ -> ValueNone
            else
                // full name with dots allows for path matching, e.g.
                // "f.c.so.elseif" will match "Fantomas.Core.SyntaxOak.ElseIfNode"
                patternMatcher.TryMatch $"{item.Container.FullName}.{name}"
                |> ValueOption.ofNullable

[<Export(typeof<IFSharpNavigateToSearchService>); Shared>]
type internal FSharpNavigateToSearchService [<ImportingConstructor>] (itemsCache: FSharpNavigableItemsCache) =

    /// The parses of the search that runs while the solution loads take turns across all its projects, and leave a
    /// core to the load itself.
    let loadingThrottle = new SemaphoreSlim(max 1 (Environment.ProcessorCount - 1))

    let kindsProvided =
        ImmutableHashSet.Create(
            FSharpNavigateToItemKind.Module,
            FSharpNavigateToItemKind.Class,
            FSharpNavigateToItemKind.Field,
            FSharpNavigateToItemKind.Property,
            FSharpNavigateToItemKind.Method,
            FSharpNavigateToItemKind.Enum,
            FSharpNavigateToItemKind.EnumItem
        )

    let navigateToItemKindToRoslynKind =
        function
        | NavigableItemKind.Module -> FSharpNavigateToItemKind.Module
        | NavigableItemKind.ModuleAbbreviation -> FSharpNavigateToItemKind.Module
        | NavigableItemKind.Exception -> FSharpNavigateToItemKind.Class
        | NavigableItemKind.Type -> FSharpNavigateToItemKind.Class
        | NavigableItemKind.ModuleValue -> FSharpNavigateToItemKind.Field
        | NavigableItemKind.Field -> FSharpNavigateToItemKind.Field
        | NavigableItemKind.Property -> FSharpNavigateToItemKind.Property
        | NavigableItemKind.Constructor -> FSharpNavigateToItemKind.Method
        | NavigableItemKind.Member -> FSharpNavigateToItemKind.Method
        | NavigableItemKind.EnumCase -> FSharpNavigateToItemKind.EnumItem
        | NavigableItemKind.UnionCase -> FSharpNavigateToItemKind.EnumItem

    let navigateToItemKindToGlyph =
        function
        | NavigableItemKind.Module -> Glyph.ModulePublic
        | NavigableItemKind.ModuleAbbreviation -> Glyph.ModulePublic
        | NavigableItemKind.Exception -> Glyph.ClassPublic
        | NavigableItemKind.Type -> Glyph.ClassPublic
        | NavigableItemKind.ModuleValue -> Glyph.FieldPublic
        | NavigableItemKind.Field -> Glyph.FieldPublic
        | NavigableItemKind.Property -> Glyph.PropertyPublic
        | NavigableItemKind.Constructor -> Glyph.MethodPublic
        | NavigableItemKind.Member -> Glyph.MethodPublic
        | NavigableItemKind.EnumCase -> Glyph.EnumPublic
        | NavigableItemKind.UnionCase -> Glyph.EnumPublic

    let formatInfo (container: NavigableContainer) (document: Document) =
        let projectName = document.Project.Name

        let description =
            match container.Type with
            | NavigableContainerType.File -> $"{Path.GetFileName container.Name} - project {projectName}"
            | NavigableContainerType.Exception
            | NavigableContainerType.Type -> $"in {container.Name} - project {projectName}"
            | NavigableContainerType.Module -> $"module {container.Name} - project {projectName}"
            | NavigableContainerType.Namespace -> $"{container.FullName} - project {projectName}" // or maybe show only project name?

        if document.IsFSharpSignatureFile then
            $"signature, {description}"
        else
            description

    let patternMatchKindToNavigateToMatchKind =
        function
        | PatternMatchKind.Exact -> FSharpNavigateToMatchKind.Exact
        | PatternMatchKind.Prefix -> FSharpNavigateToMatchKind.Prefix
        | PatternMatchKind.Substring -> FSharpNavigateToMatchKind.Substring
        | PatternMatchKind.CamelCaseExact -> FSharpNavigateToMatchKind.CamelCaseExact
        | PatternMatchKind.CamelCasePrefix -> FSharpNavigateToMatchKind.CamelCasePrefix
        | PatternMatchKind.CamelCaseNonContiguousPrefix -> FSharpNavigateToMatchKind.CamelCaseNonContiguousPrefix
        | PatternMatchKind.CamelCaseSubstring -> FSharpNavigateToMatchKind.CamelCaseSubstring
        | PatternMatchKind.CamelCaseNonContiguousSubstring -> FSharpNavigateToMatchKind.CamelCaseNonContiguousSubstring
        | PatternMatchKind.Fuzzy -> FSharpNavigateToMatchKind.Fuzzy
        | _ -> FSharpNavigateToMatchKind.None

    let createMatcherFor (searchPattern: string) =
        itemsCache.CreateMatcherFor searchPattern

    let processDocument
        (getItems: Document -> CancellableTask<NavigableItem array>)
        (tryMatch: NavigableItem -> PatternMatch voption)
        (kinds: IImmutableSet<string>)
        (document: Document)
        =
        cancellableTask {
            let! items = getItems document

            let matches =
                [|
                    for item in items do
                        if kinds.Contains(navigateToItemKindToRoslynKind item.Kind) then
                            match tryMatch item with
                            | ValueSome m -> yield struct (item, m)
                            | ValueNone -> ()
                |]

            // The text, read from disk for a closed document, is only needed to place the matches.
            if matches.Length = 0 then
                return [||]
            else
                let! ct = CancellableTask.getCancellationToken ()
                let! sourceText = document.GetTextAsync ct

                return
                    [|
                        for struct (item, m) in matches do
                            match RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, item.Range) with
                            | ValueNone -> ()
                            | ValueSome sourceSpan ->
                                yield
                                    FSharpNavigateToSearchResult(
                                        formatInfo item.Container document,
                                        navigateToItemKindToRoslynKind item.Kind,
                                        patternMatchKindToNavigateToMatchKind m.Kind,
                                        item.Name,
                                        FSharpNavigableItem(
                                            navigateToItemKindToGlyph item.Kind,
                                            ImmutableArray.Create(TaggedText(TextTags.Text, item.Name)),
                                            document,
                                            sourceSpan
                                        )
                                    )
                    |]
        }

    /// Priority items first, each half in its original order, as NavigateTo's own service orders its work.
    let prioritize isPriority items =
        let priority, rest = items |> Seq.toArray |> Array.partition isPriority
        [| yield! priority; yield! rest |]

    let throttled (work: CancellableTask<'a>) =
        cancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            do! loadingThrottle.WaitAsync ct

            try
                return! work
            finally
                loadingThrottle.Release() |> ignore
        }

    interface IFSharpNavigateToSearchService with
        member _.SearchProjectAsync
            (project, _priorityDocuments, searchPattern, kinds, cancellationToken)
            : Task<ImmutableArray<FSharpNavigateToSearchResult>> =
            cancellableTask {
                let tryMatch = createMatcherFor searchPattern

                let! results =
                    project.Documents
                    |> Seq.map (processDocument itemsCache.GetNavigableItems tryMatch kinds)
                    // Throttle to avoid launching a parse per document in the project all at once.
                    |> CancellableTask.whenAllThrottled (max 1 Environment.ProcessorCount)

                // The joined array has no other owner, so it is wrapped, not copied.
                return results |> Array.concat |> ImmutableCollectionsMarshal.AsImmutableArray
            }
            |> CancellableTask.start cancellationToken

        member _.SearchDocumentAsync(document: Document, searchPattern, kinds, cancellationToken) =
            cancellableTask {
                let! result = processDocument itemsCache.GetNavigableItems (createMatcherFor searchPattern) kinds document
                return ImmutableCollectionsMarshal.AsImmutableArray result
            }
            |> CancellableTask.start cancellationToken

        member _.KindsProvided = kindsProvided

        member _.CanFilter = true

    interface IFSharpAdvancedNavigateToSearchService with
        member _.SearchCachedDocumentsAsync
            (
                _solution,
                projects,
                priorityDocuments,
                searchPattern,
                kinds,
                _activeDocument,
                onResultsFound,
                onProjectCompleted,
                cancellationToken
            ) : Task =
            let tryMatch = createMatcherFor searchPattern
            let priorityIds = ImmutableHashSet.CreateRange(priorityDocuments |> Seq.map _.Id)
            let isPriority (document: Document) = priorityIds.Contains document.Id

            let searchDocumentWhileLoading document =
                cancellableTask {
                    let! results = throttled (processDocument itemsCache.GetNavigableItemsWhileLoading tryMatch kinds document)

                    if results.Length > 0 then
                        do! onResultsFound.Invoke(ImmutableCollectionsMarshal.AsImmutableArray results)
                }

            // Every document waits on the throttle in the order it is started, so priority documents, and the
            // projects that hold them, are parsed first.
            let searchProjectWhileLoading (project: Project) =
                cancellableTask {
                    let! _ =
                        project.Documents
                        |> prioritize isPriority
                        |> Seq.map searchDocumentWhileLoading
                        |> CancellableTask.whenAll

                    do! onProjectCompleted.Invoke()
                }

            projects
            |> prioritize (fun project -> project.Documents |> Seq.exists isPriority)
            |> Seq.map searchProjectWhileLoading
            |> CancellableTask.whenAll
            |> CancellableTask.startAsTask cancellationToken
