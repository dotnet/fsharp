// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System.Collections.Generic
open System.Collections.Immutable
open System.Composition
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.ExternalAccess.FSharp
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.FindUsages
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Editor.FindUsages
open Microsoft.CodeAnalysis.FindSymbols
open Microsoft.CodeAnalysis.Text

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Text
open CancellableTasks

module FSharpFindUsagesService =

    let onSymbolFound
        allReferences
        declarationRange
        externalDefinitionItem
        definitionItems
        isExternal
        symbolName
        (onReferenceFoundAsync: FSharpSourceReferenceItem -> Task)
        (doc: Document)
        (symbolUse: range)
        =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()
            let! sourceText = doc.GetTextAsync(cancellationToken)

            match declarationRange, RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, symbolUse) with
            | Some declRange, _ when Range.equals declRange symbolUse -> ()
            | _, ValueNone -> ()
            | _, ValueSome _ when not allReferences -> ()
            | _, ValueSome textSpan ->
                match textSpan with
                | Tokenizer.FixedSpan sourceText symbolName fixedSpan ->
                    let definitionItem =
                        if isExternal then
                            externalDefinitionItem
                        else
                            definitionItems
                            |> Array.tryFindV (fun struct (_, project: Project) -> project.FilePath = doc.Project.FilePath)
                            |> ValueOption.map (fun struct (definitionItem, _) -> definitionItem)
                            |> ValueOption.defaultValue externalDefinitionItem

                    let referenceItem =
                        FSharpSourceReferenceItem(definitionItem, FSharpDocumentSpan(doc, fixedSpan))
                    // REVIEW: OnReferenceFoundAsync is throwing inside Roslyn, putting a try/with so find-all refs doesn't fail.
                    try
                        do! onReferenceFoundAsync referenceItem
                    with _ ->
                        ()
                | _ -> ()
        }

    // File can be included in more than one project, hence single `range` may results with multiple `Document`s.
    let rangeToDocumentSpans (solution: Solution, range: range, symbolName: string) =
        if range.Start = range.End then
            CancellableTask.singleton [||]
        else
            cancellableTask {
                let documentIds = solution.GetDocumentIdsWithFilePath(range.FileName)

                let! spans =
                    seq {
                        for documentId in documentIds do
                            cancellableTask {
                                let doc = solution.GetDocument(documentId)
                                let! cancellationToken = CancellableTask.getCancellationToken ()
                                let! sourceText = doc.GetTextAsync(cancellationToken)

                                match Tokenizer.TryFSharpRangeToTextSpanForEditor(sourceText, range, symbolName) with
                                | ValueSome fixedSpan -> return Some(FSharpDocumentSpan(doc, fixedSpan))
                                | ValueNone -> return None
                            }
                    }
                    |> CancellableTask.whenAll

                return spans |> Array.choose id
            }

    let private referencingCompilationProjects (declaringProject: Project) =
        match declaringProject.OutputFilePath with
        | null -> []
        | outputFilePath ->
            ProjectFiltering.getProjectsReferencingAssembly outputFilePath declaringProject.Solution
            |> List.filter (fun project -> not project.IsFSharp && project.SupportsCompilation)

    /// A compilation's global namespace, where `DocumentationCommentId` looks, holds only the assemblies it
    /// references without an alias, so the id is resolved from the namespace of the assembly itself.
    let private symbolOfId (docId: string) (assembly: IAssemblySymbol) =
        let names = docId.Substring(2).Split('(').[0].Split('.')

        (Seq.singleton (assembly.GlobalNamespace :> INamespaceOrTypeSymbol), Array.take (names.Length - 1) names)
        ||> Seq.fold (fun containers name ->
            containers
            |> Seq.collect _.GetMembers()
            |> Seq.chooseV (function
                | :? INamespaceOrTypeSymbol as container when container.MetadataName = name -> ValueSome container
                | _ -> ValueNone))
        |> Seq.collect _.GetMembers()
        |> Seq.tryFindV (fun candidate -> DocumentationCommentId.CreateDeclarationId(candidate).Split('~').[0] = docId)

    /// Locations in a C# or VB project of the symbol with the given documentation comment id.
    let private findRoslynReferences (docId: string) (declaringAssembly: string) (project: Project) =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()

            match! project.GetCompilationAsync cancellationToken with
            | null -> return Seq.empty
            | compilation ->
                let ofDeclaringAssembly =
                    compilation.SourceModule.ReferencedAssemblySymbols
                    |> Seq.tryFindV (fun assembly ->
                        System.String.Equals(assembly.Name, declaringAssembly, System.StringComparison.OrdinalIgnoreCase))
                    |> ValueOption.bind (symbolOfId docId)

                match ofDeclaringAssembly with
                | ValueNone -> return Seq.empty
                | ValueSome symbol ->
                    let! referencedSymbols =
                        SymbolFinder.FindReferencesAsync(
                            symbol,
                            project.Solution,
                            ImmutableHashSet.CreateRange project.Documents,
                            cancellationToken
                        )

                    return referencedSymbols |> Seq.collect _.Locations
        }

    // Every search may build a compilation, and those cost memory, not just a core.
    [<Literal>]
    let private ConcurrentCompilations = 4

    /// The uses in the C# and VB projects that reference the assembly of a project declaring the symbol,
    /// each with the definition item to report them under.
    let private findCrossLanguageReferences (docId: string) (definitionItems: struct (FSharpDefinitionItem * Project)[]) =
        seq {
            for struct (definitionItem, declaringProject) in definitionItems do
                for project in referencingCompilationProjects declaringProject ->
                    struct (definitionItem, declaringProject.AssemblyName, project)
        }
        |> Seq.distinctBy (fun struct (_, _, project) -> project.Id)
        |> Seq.map (fun struct (definitionItem, declaringAssembly, project) ->
            findRoslynReferences docId declaringAssembly project
            |> CancellableTask.map (Seq.map (fun location -> struct (definitionItem, location))))
        |> CancellableTask.whenAllThrottled ConcurrentCompilations
        |> CancellableTask.map Seq.concat

    /// Reports each file span once: the target-framework instances of a consumer share their files.
    let private reportCrossLanguageReferences
        (found: struct (FSharpDefinitionItem * ReferenceLocation) seq)
        (onReferenceFoundAsync: FSharpSourceReferenceItem -> Task)
        =
        cancellableTask {
            let reported = HashSet<struct (string * TextSpan)>()

            for struct (definitionItem, location) in found do
                let span = location.Location.SourceSpan

                if reported.Add(struct (location.Document.FilePath, span)) then
                    // Same as the F# path above: the window throws inside Roslyn on an item it will not take,
                    // and one such item must not end the search that found the rest.
                    try
                        do! onReferenceFoundAsync (FSharpSourceReferenceItem(definitionItem, FSharpDocumentSpan(location.Document, span)))
                    with _ ->
                        ()
        }

    let findReferencedSymbolsAsync
        (document: Document, position: int, context: IFSharpFindUsagesContext, allReferences: bool, userOp: string)
        : CancellableTask<unit> =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()
            let! sourceText = document.GetTextAsync(cancellationToken)
            let textLine = sourceText.Lines.GetLineFromPosition(position).ToString()
            let lineNumber = sourceText.Lines.GetLinePosition(position).Line + 1

            match! document.TryFindFSharpLexerSymbolAsync(position, SymbolLookupKind.Greedy, false, false, userOp) with
            | None -> ()
            | Some symbol ->

                let! _, checkFileResults = document.GetFSharpParseAndCheckResultsAsync(userOp)

                let symbolUse =
                    checkFileResults.GetSymbolUseAtLocation(lineNumber, symbol.Ident.idRange.EndColumn, textLine, symbol.FullIsland)

                let declaration =
                    checkFileResults.GetDeclarationLocation(lineNumber, symbol.Ident.idRange.EndColumn, textLine, symbol.FullIsland, false)

                match symbolUse with
                | None -> ()
                | Some symbolUse ->

                    let tags =
                        FSharpGlyphTags.GetTags(Tokenizer.GetGlyphForSymbol(symbolUse.Symbol, symbol.Kind))

                    let declarationRange =
                        match declaration with
                        | FindDeclResult.DeclFound range -> Some range
                        | _ -> None

                    let! declarationSpans =
                        match declarationRange with
                        | Some range -> rangeToDocumentSpans (document.Project.Solution, range, symbol.Ident.idText)
                        | None -> CancellableTask.singleton [||]

                    let declarationSpans =
                        declarationSpans
                        |> Array.distinctBy (fun x -> x.Document.FilePath, x.Document.Project.FilePath)

                    let isExternal = Array.isEmpty declarationSpans

                    let displayParts =
                        ImmutableArray.Create(Microsoft.CodeAnalysis.TaggedText(TextTags.Text, symbol.Ident.idText))

                    let originationParts =
                        ImmutableArray.Create(Microsoft.CodeAnalysis.TaggedText(TextTags.Assembly, symbolUse.Symbol.Assembly.SimpleName))

                    let externalDefinitionItem =
                        FSharpDefinitionItem.CreateNonNavigableItem(tags, displayParts, originationParts)

                    let definitionItems =
                        declarationSpans
                        |> Array.map (fun span -> struct (FSharpDefinitionItem.Create(tags, displayParts, span), span.Document.Project))

                    do!
                        definitionItems
                        |> Seq.map (fun struct (definitionItem, _) -> context.OnDefinitionFoundAsync definitionItem)
                        |> Task.WhenAll

                    if isExternal then
                        do! context.OnDefinitionFoundAsync(externalDefinitionItem)

                    let onFound =
                        onSymbolFound
                            allReferences
                            declarationRange
                            externalDefinitionItem
                            definitionItems
                            isExternal
                            symbol.Ident.idText
                            context.OnReferenceFoundAsync

                    // Searched alongside the F# projects, reported after them.
                    let crossLanguageSearch =
                        match symbolUse.Symbol.DocumentationCommentId with
                        | ValueSome docId when allReferences && not isExternal && not symbolUse.Symbol.IsInternalToProject ->
                            findCrossLanguageReferences docId definitionItems cancellationToken
                        | _ -> Task.FromResult Seq.empty

                    do! SymbolHelpers.findSymbolUses symbolUse document checkFileResults RelatedSymbolUseKind.AllInCode onFound
                    let! found = crossLanguageSearch
                    do! reportCrossLanguageReferences found context.OnReferenceFoundAsync
        }

open FSharpFindUsagesService

[<Export(typeof<IFSharpFindUsagesService>)>]
type internal FSharpFindUsagesService [<ImportingConstructor>] () =
    interface IFSharpFindUsagesService with
        member _.FindReferencesAsync(document, position, context) =
            findReferencedSymbolsAsync (document, position, context, true, nameof (FSharpFindUsagesService))
            |> CancellableTask.startAsTask context.CancellationToken

        member _.FindImplementationsAsync(document, position, context) =
            findReferencedSymbolsAsync (document, position, context, false, nameof (FSharpFindUsagesService))
            |> CancellableTask.startAsTask context.CancellationToken
