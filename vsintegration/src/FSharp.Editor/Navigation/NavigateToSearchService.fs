// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.IO
open System.Composition
open System.Collections.Immutable
open System.Collections.Concurrent
open System.Threading.Tasks
open System.Globalization
open System.Text

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Navigation
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.NavigateTo
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.LanguageServices
open Microsoft.VisualStudio.Text.PatternMatching

open FSharp.Compiler.EditorServices
open CancellableTasks

[<Export; Shared>]
type internal FSharpNavigableItemsCache
    [<ImportingConstructor>]
    (patternMatcherFactory: IPatternMatcherFactory, [<Import(AllowDefault = true)>] workspace: VisualStudioWorkspace) =

    let cache = ConcurrentDictionary<DocumentId, VersionStamp * NavigableItem array>()

    do
        if workspace <> null then
            workspace.WorkspaceChanged.Add
            <| fun e ->
                if e.NewSolution.Id <> e.OldSolution.Id then
                    cache.Clear()

    member _.GetNavigableItems(document: Document) =
        cancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            let! currentVersion = document.GetTextVersionAsync(ct)

            match cache.TryGetValue document.Id with
            | true, (version, items) when version = currentVersion -> return items
            | _ ->
                let! parseResults = document.GetFSharpParseResultsAsync(nameof (FSharpNavigableItemsCache))
                let items = NavigateTo.GetNavigableItems parseResults.ParseTree
                cache[document.Id] <- currentVersion, items
                return items
        }

    /// Uses the version the document already knows: asking for it could read a closed file from disk.
    member _.TryGetCachedNavigableItems(document: Document) =
        match cache.TryGetValue document.Id, document.TryGetTextVersion() with
        | (true, (version, items)), (true, currentVersion) when version = currentVersion -> ValueSome items
        | _ -> ValueNone

    member _.CreateMatcherFor(searchPattern: string) =
        let createPatternMatcher (pattern: string) =
            patternMatcherFactory.CreatePatternMatcher(
                pattern,
                PatternMatcherCreationOptions(
                    cultureInfo = CultureInfo.CurrentUICulture,
                    flags =
                        (PatternMatcherCreationFlags.AllowFuzzyMatching
                         ||| PatternMatcherCreationFlags.IncludeMatchedSpans),
                    containerSplitCharacters = [ '.' ]
                )
            )

        // The results window highlights spans of the name, but the matcher reports them in the candidate it was
        // given, which carries the container before the name: keep the ones inside the name, at its own offsets.
        // A name that mixes composed and decomposed characters can be shorter than a span: it is cut to the name.
        let spansOfName (name: string) (offset: int) (m: PatternMatch) =
            [|
                for span in m.MatchedSpans do
                    let start = span.Start - offset
                    let length = min span.Length (name.Length - start)

                    if start >= 0 && length > 0 then
                        Microsoft.VisualStudio.Text.Span(start, length)
            |]
            |> ImmutableArray.CreateRange
            |> m.WithMatchedSpans

        // Canonically equivalent text matches, but a match is as long as the pattern: the pattern is spelled as the
        // name is, composed or decomposed, so that the highlight covers just what matched.
        let composed = searchPattern.Normalize NormalizationForm.FormC
        let decomposed = searchPattern.Normalize NormalizationForm.FormD
        let composedMatcher = createPatternMatcher composed
        let decomposedMatcher = lazy (createPatternMatcher decomposed)

        fun (item: NavigableItem) ->
            // PatternMatcher will not match operators and some backtick escaped identifiers.
            // To handle them, we fall back to simple substring match.
            let name = item.Name

            let struct (searchPattern, patternMatcher) =
                if composed = decomposed || name.IsNormalized NormalizationForm.FormC then
                    struct (composed, composedMatcher)
                else
                    struct (decomposed, decomposedMatcher.Value)

            if item.NeedsBackticks then
                let matchedSpan start =
                    ImmutableArray.Create(Microsoft.VisualStudio.Text.Span(start, min searchPattern.Length (name.Length - start)))

                match name.IndexOf(searchPattern, StringComparison.CurrentCultureIgnoreCase) with
                | i when i > 0 -> ValueSome(PatternMatch(PatternMatchKind.Substring, false, false, matchedSpan i))
                | 0 when name.Length = searchPattern.Length -> ValueSome(PatternMatch(PatternMatchKind.Exact, false, false, matchedSpan 0))
                | 0 -> ValueSome(PatternMatch(PatternMatchKind.Prefix, false, false, matchedSpan 0))
                | _ -> ValueNone
            else
                // full name with dots allows for path matching, e.g.
                // "f.c.so.elseif" will match "Fantomas.Core.SyntaxOak.ElseIfNode"
                let container = item.Container.FullName
                // A top-level module has no container, and its dotted name is the whole candidate: a leading dot
                // would shift the spans the matcher reports for it.
                let offset = if container.Length = 0 then 0 else container.Length + 1
                let candidate = if offset = 0 then name else $"{container}.{name}"

                patternMatcher.TryMatch candidate
                |> ValueOption.ofNullable
                |> ValueOption.map (spansOfName name offset)

[<Export(typeof<IFSharpNavigateToSearchService>); Shared>]
type internal FSharpNavigateToSearchService [<ImportingConstructor>] (itemsCache: FSharpNavigableItemsCache) =

    let getNavigableItems (document: Document) = itemsCache.GetNavigableItems document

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

    /// Where in the name the search pattern matched, for the results window to highlight.
    let nameMatchSpans (m: PatternMatch) =
        ImmutableArray.CreateRange [| for span in m.MatchedSpans -> TextSpan(span.Start, span.Length) |]

    let createMatcherFor (searchPattern: string) =
        itemsCache.CreateMatcherFor searchPattern

    let processDocument (tryMatch: NavigableItem -> PatternMatch voption) (kinds: IImmutableSet<string>) (document: Document) =
        cancellableTask {
            let! ct = CancellableTask.getCancellationToken ()

            let! sourceText = document.GetTextAsync ct

            let! items = getNavigableItems document

            let processed =
                [|
                    for item in items do
                        let contains = kinds.Contains(navigateToItemKindToRoslynKind item.Kind)
                        let patternMatch = tryMatch item

                        match contains, patternMatch with
                        | true, ValueSome m ->
                            let sourceSpan = RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, item.Range)

                            match sourceSpan with
                            | ValueNone -> ()
                            | ValueSome sourceSpan ->
                                let glyph = navigateToItemKindToGlyph item.Kind
                                let kind = navigateToItemKindToRoslynKind item.Kind
                                let additionalInfo = formatInfo item.Container document

                                yield
                                    FSharpNavigateToSearchResult(
                                        additionalInfo,
                                        kind,
                                        patternMatchKindToNavigateToMatchKind m.Kind,
                                        m.IsCaseSensitive,
                                        item.Name,
                                        nameMatchSpans m,
                                        FSharpNavigableItem(
                                            glyph,
                                            ImmutableArray.Create(TaggedText(TextTags.Text, item.Name)),
                                            document,
                                            sourceSpan
                                        ),
                                        item.ParameterCount,
                                        item.TypeParameterCount
                                    )
                        | _ -> ()
                |]

            return processed
        }

    interface IFSharpNavigateToSearchService with
        member _.SearchProjectAsync
            (project, _priorityDocuments, searchPattern, kinds, cancellationToken)
            : Task<ImmutableArray<FSharpNavigateToSearchResult>> =
            cancellableTask {
                let tryMatch = createMatcherFor searchPattern

                let tasks =
                    [|
                        for doc in project.Documents do
                            yield processDocument tryMatch kinds doc
                    |]

                let! results = CancellableTask.whenAll tasks

                let results' = ImmutableArray.CreateBuilder()

                for navResults in results do
                    for navResult in navResults do
                        results'.Add navResult

                return results'.ToImmutable()

            }
            |> CancellableTask.start cancellationToken

        member _.SearchDocumentAsync(document: Document, searchPattern, kinds, cancellationToken) =
            cancellableTask {
                let! result = processDocument (createMatcherFor searchPattern) kinds document
                return Array.toImmutableArray result
            }
            |> CancellableTask.start cancellationToken

        member _.KindsProvided = kindsProvided

        member _.CanFilter = true
