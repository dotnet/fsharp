// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.Composition
open System.Linq
open System.Text
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Editor

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Symbols
open FSharp.Compiler.Text
open FSharp.Compiler.Tokenization
open CancellableTasks

type internal InlineRenameReplacementInfo(newSolution: Solution, replacementTextValid: bool, documentIds: IEnumerable<DocumentId>) =
    inherit FSharpInlineRenameReplacementInfo()

    override _.NewSolution = newSolution
    override _.ReplacementTextValid = replacementTextValid
    override _.DocumentIds = documentIds
    override _.GetReplacements _ = Seq.empty

type internal InlineRenameLocationSet
    (locations: FSharpInlineRenameLocation[], originalSolution: Solution, symbolKind: LexerSymbolKind, symbol: FSharpSymbol) =

    inherit FSharpInlineRenameLocationSet()

    static let docTagName (replacementText: string) =
        if
            replacementText.StartsWith("'", StringComparison.Ordinal)
            || replacementText.StartsWith("^", StringComparison.Ordinal)
        then
            replacementText.Substring(1)
        elif Tokenizer.isDoubleBacktickIdent replacementText then
            replacementText.Substring(2, replacementText.Length - 4)
        else
            replacementText

    // An XML attribute value cannot hold "&", "<" or the quote around it.
    static let escapeAttributeValue (quote: char) (value: string) =
        if value.AsSpan().IndexOfAny('&', '<', quote) < 0 then
            value
        else
            let quoteEntity = if quote = '\'' then "&apos;" else "&quot;"

            StringBuilder(value).Replace("&", "&amp;").Replace("<", "&lt;").Replace(string quote, quoteEntity).ToString()

    static let rec applyChanges
        (replacementText: string)
        (solution: Solution)
        (locationsByDocument: (Document * FSharpInlineRenameLocation list) list)
        =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()

            match locationsByDocument with
            | [] -> return solution
            | (document, locations) :: rest ->
                let! oldSource = document.GetTextAsync(cancellationToken)
                let docName = docTagName replacementText

                let newSource =
                    oldSource.WithChanges(
                        locations
                        |> List.map (fun l ->
                            let text =
                                if Tokenizer.isXmlDocLine oldSource l.TextSpan then
                                    // The span is the whole attribute value, so its quote is right before it.
                                    escapeAttributeValue oldSource[l.TextSpan.Start - 1] docName
                                else
                                    replacementText

                            TextChange(l.TextSpan, text))
                    )

                return! applyChanges replacementText (solution.WithDocumentText(document.Id, newSource)) rest
        }

    override _.Locations = upcast locations.ToList()

    override _.GetReplacementsAsync(replacementText, cancellationToken) : Task<FSharpInlineRenameReplacementInfo> =

        cancellableTask {
            let! newSolution =
                applyChanges replacementText originalSolution (locations |> Array.toList |> List.groupBy (fun x -> x.Document))

            let isUnescapedWildcardRenameOfUsedSymbol =
                replacementText = "_" && locations.Length > 1

            let replacementText =
                match symbolKind with
                | LexerSymbolKind.GenericTypeParameter
                | LexerSymbolKind.StaticallyResolvedTypeParameter
                | LexerSymbolKind.Operator -> replacementText
                | _ -> FSharpKeywords.NormalizeIdentifierBackticks replacementText

            let replacementTextValid =
                Tokenizer.isValidNameForSymbol (symbolKind, symbol, replacementText)
                && not isUnescapedWildcardRenameOfUsedSymbol

            let documentIds = locations |> Seq.map (fun doc -> doc.Document.Id) |> Seq.distinct
            return new InlineRenameReplacementInfo(newSolution, replacementTextValid, documentIds) :> FSharpInlineRenameReplacementInfo
        }
        |> CancellableTask.start cancellationToken

type internal InlineRenameInfo
    (
        document: Document,
        triggerSpan: TextSpan,
        sourceText: SourceText,
        lexerSymbol: LexerSymbol,
        symbolUse: FSharpSymbolUse,
        checkFileResults: FSharpCheckFileResults,
        ct: CancellationToken
    ) =

    inherit FSharpInlineRenameInfo()

    let getDocumentText (document: Document) =
        match document.TryGetText() with
        | true, text -> CancellableTask.singleton text
        | _ ->
            cancellableTask {
                let! cancellationToken = CancellableTask.getCancellationToken ()
                return! document.GetTextAsync(cancellationToken)
            }

    let symbolUses =
        SymbolHelpers.getSymbolUsesInSolution (symbolUse, checkFileResults, document, RelatedSymbolUseKind.AllInCodeAndDocs) ct

    let symbolDisplayName = symbolUse.Symbol.DisplayName

    let recordTypeName =
        match symbolUse.Symbol with
        | :? FSharpEntity as entity when entity.IsFSharpRecord || entity.IsOpaque ->
            ValueSome(FSharpKeywords.NormalizeIdentifierBackticks symbolDisplayName)
        | _ -> ValueNone

    /// The search reads the text the workspace holds for a document, so the ranges it finds are ranges of that
    /// text. Where the rename's solution holds another text, the uses are found in the text the rename edits.
    let usesInTextOf (document: Document) (text: SourceText) (found: range[]) =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()

            let! searchedThisText =
                match document.Project.Solution.Workspace.CurrentSolution.GetDocument document.Id with
                | null -> CancellableTask.singleton false
                | searched ->
                    cancellableTask {
                        let! searchedText = searched.GetTextAsync cancellationToken
                        return text.ContentEquals searchedText
                    }

            if searchedThisText then
                return found
            else
                let! _, checkFileResults = document.GetFSharpParseAndCheckResultsAsync(nameof (InlineRenameInfo))

                return
                    checkFileResults.GetUsesOfSymbolInFile(
                        symbolUse.Symbol,
                        relatedSymbolKinds = RelatedSymbolUseKind.AllInCodeAndDocs,
                        cancellationToken = cancellationToken
                    )
                    |> Array.map _.Range
        }

    override _.CanRename = true
    override _.LocalizedErrorMessage = null
    override _.TriggerSpan = triggerSpan
    override _.HasOverloads = false
    override _.ForceRenameOverloads = false
    override _.DisplayName = symbolUse.Symbol.DisplayName

    override _.FullDisplayName =
        try
            symbolUse.Symbol.FullName
        with _ ->
            symbolUse.Symbol.DisplayName

    override _.Glyph = Glyph.MethodPublic
    override _.GetFinalSymbolName replacementText = replacementText

    override _.DefinitionLocations =
        ImmutableArray.Create(new FSharpInlineRenameLocation(document, triggerSpan))

    override _.GetReferenceEditSpan(location, cancellationToken) =
        let text =
            if location.Document = document then
                sourceText
            else
                let textTask = getDocumentText location.Document
                CancellableTask.runSynchronously cancellationToken textTask

        Tokenizer.fixupSpan (text, location.TextSpan)

    override _.GetConflictEditSpan(location, replacementText, cancellationToken) =
        let text =
            if location.Document = document then
                sourceText
            else
                let textTask = getDocumentText location.Document
                CancellableTask.runSynchronously cancellationToken textTask

        let spanText = text.ToString(location.TextSpan)
        let position = spanText.LastIndexOf(replacementText, StringComparison.Ordinal)

        if position < 0 then
            Nullable()
        else
            Nullable(TextSpan(location.TextSpan.Start + position, replacementText.Length))

    override _.FindRenameLocationsAsync(_, _, cancellationToken) =
        cancellableTask {
            let! symbolUsesByDocumentId = symbolUses

            // Roslyn's rename session commits only documents of the solution it started from, and the search can
            // find a document through the workspace's newer solution: such a use cannot be part of this rename.
            let solution = document.Project.Solution

            let! results =
                seq {
                    for (KeyValue(documentId, symbolUses)) in symbolUsesByDocumentId do
                        match solution.GetDocument documentId with
                        | null -> ()
                        | document ->
                            yield
                                cancellableTask {
                                    let! cancellationToken = CancellableTask.getCancellationToken ()
                                    let! sourceText = document.GetTextAsync(cancellationToken)
                                    let! symbolUses = usesInTextOf document sourceText symbolUses

                                    let! recordOptions =
                                        match recordTypeName with
                                        | ValueSome name ->
                                            cancellableTask {
                                                let! defines, langVersion = document.GetFsharpParsingOptionsAsync(nameof (InlineRenameInfo))
                                                return ValueSome(defines, langVersion, name)
                                            }
                                        | ValueNone -> CancellableTask.singleton ValueNone

                                    let tryGetEditSpan (textSpan: TextSpan) =
                                        match recordOptions with
                                        | ValueSome(defines, langVersion, name) when not textSpan.IsEmpty ->
                                            // Record construction/update references can describe expressions, not type-name tokens.
                                            match
                                                Tokenizer.getSymbolAtPosition (
                                                    document.Id,
                                                    sourceText,
                                                    textSpan.End - 1,
                                                    document.FilePath,
                                                    defines,
                                                    SymbolLookupKind.Greedy,
                                                    false,
                                                    false,
                                                    Some langVersion,
                                                    cancellationToken
                                                )
                                            with
                                            | Some token when FSharpKeywords.NormalizeIdentifierBackticks token.Ident.idText = name ->
                                                match RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, token.Range) with
                                                | ValueSome tokenSpan when tokenSpan.End = textSpan.End && tokenSpan.Start >= textSpan.Start ->
                                                    ValueSome tokenSpan
                                                | _ -> ValueNone
                                            | _ -> ValueNone
                                        | ValueSome _ -> ValueNone
                                        | ValueNone -> ValueSome textSpan

                                    return
                                        [|
                                            for symbolUse in symbolUses do
                                                match
                                                    Tokenizer.TryFSharpRangeToTextSpanForEditor(sourceText, symbolUse, symbolDisplayName)
                                                    |> ValueOption.bind tryGetEditSpan
                                                with
                                                | ValueSome textSpan -> yield FSharpInlineRenameLocation(document, textSpan)
                                                | ValueNone -> ()
                                        |]
                                }
                }
                |> CancellableTask.whenAll

            let locations = Array.concat results

            return
                InlineRenameLocationSet(locations, document.Project.Solution, lexerSymbol.Kind, symbolUse.Symbol)
                :> FSharpInlineRenameLocationSet
        }
        |> CancellableTask.start cancellationToken

[<Export(typeof<FSharpInlineRenameServiceImplementation>); Shared>]
type internal InlineRenameService [<ImportingConstructor>] () =

    inherit FSharpInlineRenameServiceImplementation()

    static let hasDeclarationAmongUses (checkFileResults: FSharpCheckFileResults) (symbolUse: FSharpSymbolUse) ct =
        match symbolUse.Symbol.DeclarationLocation with
        | Some declRange when String.Equals(declRange.FileName, symbolUse.Range.FileName, StringComparison.Ordinal) ->
            checkFileResults.GetUsesOfSymbolInFile(symbolUse.Symbol, cancellationToken = ct)
            |> Array.exists (fun su -> Range.rangeContainsRange declRange su.Range)
        | _ -> true

    override _.GetRenameInfoAsync(document: Document, position: int, cancellationToken: CancellationToken) : Task<FSharpInlineRenameInfo> =
        cancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            let! sourceText = document.GetTextAsync(ct)
            let textLine = sourceText.Lines.GetLineFromPosition(position)
            let textLinePos = sourceText.Lines.GetLinePosition(position)
            let fcsTextLineNumber = Line.fromZ textLinePos.Line

            let! symbol =
                document.TryFindFSharpLexerSymbolAsync(position, SymbolLookupKind.Greedy, false, false, nameof (InlineRenameService))

            // TODO: Rewrite to less nested variant after everything works.
            match symbol with
            | None -> return Unchecked.defaultof<_>
            | Some symbol ->
                let! _, checkFileResults = document.GetFSharpParseAndCheckResultsAsync(nameof (InlineRenameService))

                let symbolUse =
                    checkFileResults.GetSymbolUseAtLocation(
                        fcsTextLineNumber,
                        symbol.Ident.idRange.EndColumn,
                        textLine.Text.ToString(),
                        symbol.FullIsland
                    )

                match symbolUse with
                | None -> return Unchecked.defaultof<_>
                | Some symbolUse when not (hasDeclarationAmongUses checkFileResults symbolUse ct) -> return Unchecked.defaultof<_>
                | Some symbolUse ->
                    match RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, symbolUse.Range) with
                    | ValueNone -> return Unchecked.defaultof<_>
                    | ValueSome textSpan ->
                        match textSpan with
                        | Tokenizer.FixedSpan sourceText symbolUse.Symbol.DisplayName triggerSpan ->
                            let result =
                                InlineRenameInfo(document, triggerSpan, sourceText, symbol, symbolUse, checkFileResults, ct)

                            return result :> FSharpInlineRenameInfo
                        | _ ->
                            // #18270: Abort if user clicked on phantom get/set accessor keyword
                            return Unchecked.defaultof<_>
        }
        |> CancellableTask.start cancellationToken
