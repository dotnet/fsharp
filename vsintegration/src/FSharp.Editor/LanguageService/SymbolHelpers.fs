// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Collections.Immutable
open System.IO
open System.Threading.Tasks

open Microsoft.CodeAnalysis

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.NameResolution
open FSharp.Compiler.Symbols
open FSharp.Compiler.Text
open Microsoft.VisualStudio.FSharp.Editor.Telemetry
open CancellableTasks

module internal SymbolHelpers =

    /// Used for local code fixes in a document, e.g. to rename local parameters
    let getSymbolUsesOfSymbolAtLocationInDocument (document: Document, position: int) =
        asyncMaybe {
            let userOpName = "getSymbolUsesOfSymbolAtLocationInDocument"
            let! ct = Async.CancellationToken |> liftAsync

            let! _, checkFileResults =
                document.GetFSharpParseAndCheckResultsAsync(userOpName)
                |> CancellableTask.start ct
                |> Async.AwaitTask
                |> liftAsync

            let! defines, langVersion = document.GetFsharpParsingOptionsAsync(userOpName) |> liftAsync

            let! cancellationToken = Async.CancellationToken |> liftAsync
            let! sourceText = document.GetTextAsync(cancellationToken)
            let textLine = sourceText.Lines.GetLineFromPosition(position)
            let textLinePos = sourceText.Lines.GetLinePosition(position)
            let fcsTextLineNumber = Line.fromZ textLinePos.Line

            let! symbol =
                Tokenizer.getSymbolAtPosition (
                    document.Id,
                    sourceText,
                    position,
                    document.FilePath,
                    defines,
                    SymbolLookupKind.Greedy,
                    false,
                    false,
                    Some langVersion,
                    cancellationToken
                )

            let! symbolUse =
                checkFileResults.GetSymbolUseAtLocation(
                    fcsTextLineNumber,
                    symbol.Ident.idRange.EndColumn,
                    textLine.ToString(),
                    symbol.FullIsland
                )

            let! ct = Async.CancellationToken |> liftAsync

            let symbolUses =
                checkFileResults.GetUsesOfSymbolInFile(symbolUse.Symbol, cancellationToken = ct)

            return symbolUses
        }

    let getSymbolUsesInProjects (symbol: FSharpSymbol, projects: Project seq, onFound: Document -> range -> CancellableTask<unit>) =
        // A C# project that reads the same binary has no F# snapshot to search.
        let projects = projects |> Seq.filter _.IsFSharp |> Seq.toArray

        match Array.tryHeadV projects with
        | ValueNone -> CancellableTask.singleton ()
        | ValueSome firstProject ->
            let isFastFindReferencesEnabled = firstProject.IsFastFindReferencesEnabled

            // TODO: this needs to use already boxed boolean instead of boxing it every time.
            let props =
                [| nameof isFastFindReferencesEnabled, isFastFindReferencesEnabled :> obj |]

            cancellableTask {
                // TODO: this needs to be a single event with a duration
                TelemetryReporter.ReportSingleEvent(TelemetryEvents.GetSymbolUsesInProjectsStarted, props)

                let snapshotAccumulator = Dictionary()

                let! projects =
                    projects
                    |> Seq.map (fun project ->
                        project.GetFSharpProjectSnapshot(snapshotAccumulator)
                        |> CancellableTask.map (fun s -> project, s))
                    |> CancellableTask.sequential

                do!
                    projects
                    |> Seq.map (fun (project, snapshot) ->
                        project.FindFSharpReferencesAsync(symbol, snapshot, onFound, "getSymbolUsesInProjects"))
                    |> CancellableTask.whenAll

                TelemetryReporter.ReportSingleEvent(TelemetryEvents.GetSymbolUsesInProjectsFinished, props)
            }

    /// The symbol `declaring` itself declares at `location`. An imported symbol matches its source by range, which a
    /// path map leaves relative, so it finds nothing there.
    let private sourceSymbolAt (declaring: Document) (location: range) (symbol: FSharpSymbol) =
        cancellableTask {
            match location.FileName with
            | RootedFileName -> return symbol
            | MappedFileName ->
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let! sourceText = declaring.GetTextAsync cancellationToken
                let! _, checkFileResults = declaring.GetFSharpParseAndCheckResultsAsync("findXmlDocUsesInDeclaringFiles")
                let line = sourceText.Lines[location.StartLine - 1].ToString()

                return
                    checkFileResults.GetSymbolUseAtLocation(location.StartLine, location.EndColumn, line, [ symbol.DisplayName ])
                    |> Option.map _.Symbol
                    |> Option.defaultValue symbol
        }

    let private findXmlDocUsesInDeclaringFiles
        (symbol: FSharpSymbol)
        (currentDocument: Document)
        (onFound: Document -> range -> CancellableTask<unit>)
        =
        cancellableTask {
            let solution = currentDocument.Project.Solution

            let declarations =
                [| symbol.DeclarationLocation; symbol.SignatureLocation |]
                |> Array.chooseV (function
                    | Some location ->
                        solution.GetDocumentIdsWithFSharpFileName(location.FileName, symbol.Assembly.SimpleName)
                        |> ImmutableArray.tryHeadV
                        |> ValueOption.map solution.GetDocument
                        |> ValueOption.filter _.CanDeclare(location, symbol.DisplayName)
                        |> ValueOption.map (fun document -> struct (location, document))
                    | None -> ValueNone)

            match Array.tryHeadV declarations with
            | ValueNone -> ()
            | ValueSome(struct (location, declaring)) ->
                let! declared = sourceSymbolAt declaring location symbol

                let documents =
                    seq {
                        for struct (_, document) in declarations do
                            document

                            // An imported field keeps only its signature's range: search the implementation beside it.
                            if isSignatureFile document.FilePath then
                                match
                                    solution.GetDocumentIdsWithFilePath(getOtherFile document.FilePath)
                                    |> Seq.tryFindV (fun id -> id.ProjectId = document.Project.Id)
                                with
                                | ValueSome id -> solution.GetDocument id
                                | ValueNone -> ()
                    }
                    |> Seq.distinctBy _.Id

                for document in documents do
                    let! _, checkFileResults = document.GetFSharpParseAndCheckResultsAsync("findXmlDocUsesInDeclaringFiles")
                    let codeRanges = checkFileResults.GetUsesOfSymbolInFile(declared) |> Seq.map _.Range

                    let docRanges =
                        checkFileResults.GetUsesOfSymbolInFile(declared, relatedSymbolKinds = RelatedSymbolUseKind.XmlDocParameter)
                        |> Seq.map _.Range
                        |> Seq.except codeRanges

                    for docRange in docRanges do
                        do! onFound document docRange
        }

    let findSymbolUses
        (symbolUse: FSharpSymbolUse)
        (currentDocument: Document)
        (checkFileResults: FSharpCheckFileResults)
        (relatedSymbolKinds: RelatedSymbolUseKind)
        (onFound: Document -> range -> CancellableTask<unit>)
        =
        cancellableTask {
            match symbolUse.GetSymbolScope currentDocument with

            | Some SymbolScope.CurrentDocument ->
                let symbolUses =
                    checkFileResults.GetUsesOfSymbolInFile(symbolUse.Symbol, relatedSymbolKinds = relatedSymbolKinds)

                do!
                    symbolUses
                    |> Seq.map (fun symbolUse -> onFound currentDocument symbolUse.Range)
                    |> CancellableTask.whenAll

            | Some SymbolScope.SignatureAndImplementation ->
                let otherFile = getOtherFile currentDocument.FilePath

                let! otherFileCheckResults =
                    match currentDocument.Project.Solution.TryGetDocumentFromPath otherFile with
                    | ValueSome doc ->
                        cancellableTask {
                            let! _, checkFileResults = doc.GetFSharpParseAndCheckResultsAsync("findReferencedSymbolsAsync")
                            return [ checkFileResults, doc ]
                        }
                    | ValueNone -> CancellableTask.singleton []

                let symbolUses =
                    (checkFileResults, currentDocument) :: otherFileCheckResults
                    |> Seq.collect (fun (checkFileResults, doc) ->
                        checkFileResults.GetUsesOfSymbolInFile(symbolUse.Symbol, relatedSymbolKinds = relatedSymbolKinds)
                        |> Seq.map (fun symbolUse -> (doc, symbolUse.Range)))

                do! symbolUses |> Seq.map ((<||) onFound) |> CancellableTask.whenAll

            | scope ->
                let projectsHoldingTheAssembly () =
                    match symbolUse.Symbol.Assembly.FileName with
                    | Some assemblyPath -> ProjectFiltering.getProjectsReferencingAssembly assemblyPath currentDocument.Project.Solution
                    | None -> []

                let projectsToCheck: Project seq =
                    match scope with
                    | Some(SymbolScope.CurrentDocument)
                    | Some(SymbolScope.SignatureAndImplementation) ->
                        // For current document or signature/implementation, just search current project
                        [ currentDocument.Project ]
                    | Some(SymbolScope.Projects(scopeProjects, false)) ->
                        seq {
                            for scopeProject in scopeProjects do
                                yield scopeProject
                                yield! scopeProject.GetDependentProjects()

                            yield! projectsHoldingTheAssembly ()
                        }
                        |> Seq.distinct
                    | Some(SymbolScope.Projects(scopeProjects, true)) -> scopeProjects
                    // The symbol is declared in .NET framework, an external assembly or in a C# project within the solution.
                    // Optimization: Only search projects that reference the specific assembly
                    | None ->
                        match projectsHoldingTheAssembly () with
                        | [] -> currentDocument.Project.Solution.Projects
                        | referencingProjects -> referencingProjects

                do! getSymbolUsesInProjects (symbolUse.Symbol, projectsToCheck, onFound)

                if relatedSymbolKinds.HasFlag RelatedSymbolUseKind.XmlDocParameter then
                    do! findXmlDocUsesInDeclaringFiles symbolUse.Symbol currentDocument onFound
        }

    let getSymbolUses
        (symbolUse: FSharpSymbolUse)
        (currentDocument: Document)
        (checkFileResults: FSharpCheckFileResults)
        (relatedSymbolKinds: RelatedSymbolUseKind)
        =
        cancellableTask {
            let symbolUses = ConcurrentBag()

            let onFound =
                fun document range -> cancellableTask { symbolUses.Add(document, range) }

            do! findSymbolUses symbolUse currentDocument checkFileResults relatedSymbolKinds onFound

            return symbolUses |> seq
        }

    let getSymbolUsesInSolution
        (symbolUse: FSharpSymbolUse, checkFileResults: FSharpCheckFileResults, document: Document, relatedSymbolKinds: RelatedSymbolUseKind)
        =
        cancellableTask {
            let! symbolUses = getSymbolUses symbolUse document checkFileResults relatedSymbolKinds

            let symbolUsesWithDocumentId =
                symbolUses |> Seq.map (fun (doc, range) -> doc.Id, range)

            let usesByDocumentId = symbolUsesWithDocumentId |> Seq.groupBy fst
            return usesByDocumentId.ToImmutableDictionary(fst, snd >> Seq.map snd >> Seq.toArray)
        }
