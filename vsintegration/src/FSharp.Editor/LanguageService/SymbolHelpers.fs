// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Collections.Immutable
open System.IO
open System.Text.RegularExpressions
open System.Threading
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

    let getSymbolUsesInProjects (symbol: FSharpSymbol, projects: Project list, onFound: Document -> range -> CancellableTask<unit>) =
        match projects with
        | [] -> CancellableTask.singleton ()
        | firstProject :: _ ->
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

    let private findXmlDocUsesInDeclaringFiles
        (symbol: FSharpSymbol)
        (currentDocument: Document)
        (onFound: Document -> range -> CancellableTask<unit>)
        =
        cancellableTask {
            let declaringFiles =
                [| symbol.DeclarationLocation; symbol.SignatureLocation |]
                |> Seq.choose (Option.map _.FileName)
                |> Seq.distinct

            for file in declaringFiles do
                match currentDocument.Project.Solution.TryGetDocumentFromPath file with
                | ValueSome doc ->
                    let! _, checkFileResults = doc.GetFSharpParseAndCheckResultsAsync("findXmlDocUsesInDeclaringFiles")
                    let codeRanges = checkFileResults.GetUsesOfSymbolInFile(symbol) |> Seq.map _.Range

                    let docRanges =
                        checkFileResults.GetUsesOfSymbolInFile(symbol, relatedSymbolKinds = RelatedSymbolUseKind.XmlDocParameter)
                        |> Seq.map _.Range
                        |> Seq.except codeRanges

                    for docRange in docRanges do
                        do! onFound doc docRange
                | ValueNone -> ()
        }

    /// The projects that can see the symbols of a project: the ones that reference it, directly or through other references.
    let private transitiveDependentsOf (project: Project) =
        let solution = project.Solution

        solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject project.Id
        |> Seq.map solution.GetProject

    /// Whether a project of another language can use the symbol, where the search of its uses does not reach.
    let hasDependentsInOtherLanguages (symbolUse: FSharpSymbolUse) (currentDocument: Document) =
        match symbolUse.GetSymbolScope currentDocument with
        | Some(SymbolScope.Projects(scopeProjects, false)) ->
            scopeProjects
            |> Seq.collect transitiveDependentsOf
            |> Seq.exists (fun project -> not project.IsFSharp)
        | _ -> false

    let private constrainsMember (memberName: string) (mfv: FSharpMemberOrFunctionOrValue) =
        mfv.GenericParameters
        |> Seq.exists (fun parameter ->
            parameter.Constraints
            |> Seq.exists (fun requirement ->
                requirement.IsMemberConstraint
                && String.Equals(requirement.MemberConstraintData.MemberName, memberName, StringComparison.Ordinal)))

    let rec private declaresMemberConstraint (memberName: string) (cancellationToken: CancellationToken) (entity: FSharpEntity) =
        cancellationToken.ThrowIfCancellationRequested()

        Seq.exists (constrainsMember memberName) (entity.TryGetMembersFunctionsAndValues())
        || Seq.exists (declaresMemberConstraint memberName cancellationToken) entity.NestedEntities

    /// Whether a member constraint in the solution, or in a referenced F# assembly such as the one of `List.average`, names
    /// the member. A caller such as `(^T: (static member M: int -> int) 2)` states the signature of the member, and no use
    /// of the member leads to it.
    let isNamedByMemberConstraint (memberName: string) (checkResults: FSharpCheckFileResults) (declaring: Project) =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()

            // A member constraint is written in parentheses, which a member definition never is.
            let memberConstraint =
                Regex($@"\(\s*(static\s+)?member\s+(``)?{Regex.Escape memberName}(``)?\s*:")

            let isNamedByReference (checkResults: FSharpCheckFileResults) =
                checkResults.ProjectContext.GetReferencedAssemblies()
                |> Seq.exists (fun assembly ->
                    assembly.IsFSharp
                    && Seq.exists (declaresMemberConstraint memberName cancellationToken) assembly.Contents.Entities)

            let solution = declaring.Solution
            let mutable isNamed = isNamedByReference checkResults

            // A project that sees the member can reference a constraining library the declaring one does not.
            for projectId in solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject declaring.Id do
                let project = solution.GetProject projectId

                if not isNamed && project.IsFSharp then
                    match Seq.tryLast project.Documents with
                    | Some document ->
                        let! _, dependentResults = document.GetFSharpParseAndCheckResultsAsync(nameof isNamedByReference)
                        isNamed <- isNamedByReference dependentResults
                    | None -> ()

            for project in solution.Projects |> Seq.filter _.IsFSharp do
                for document in project.Documents do
                    if not isNamed then
                        let! text = document.GetTextAsync cancellationToken
                        isNamed <- memberConstraint.IsMatch(text.ToString())

            return isNamed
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
                let projectsToCheck =
                    match scope with
                    | Some(SymbolScope.CurrentDocument)
                    | Some(SymbolScope.SignatureAndImplementation) ->
                        // For current document or signature/implementation, just search current project
                        [ currentDocument.Project ]
                    | Some(SymbolScope.Projects(scopeProjects, false)) ->
                        [
                            for scopeProject in scopeProjects do
                                yield scopeProject
                                // The search builds F# snapshots, which a project of another language has none of.
                                yield! transitiveDependentsOf scopeProject |> Seq.filter _.IsFSharp
                        ]
                        |> List.distinct
                    | Some(SymbolScope.Projects(scopeProjects, true)) -> scopeProjects
                    // The symbol is declared in .NET framework, an external assembly or in a C# project within the solution.
                    // Optimization: Only search projects that reference the specific assembly
                    | None ->
                        match symbolUse.Symbol.Assembly.FileName with
                        | Some assemblyPath ->
                            let referencingProjects =
                                ProjectFiltering.getProjectsReferencingAssembly assemblyPath currentDocument.Project.Solution

                            if List.isEmpty referencingProjects then
                                Seq.toList currentDocument.Project.Solution.Projects
                            else
                                referencingProjects
                        | None -> Seq.toList currentDocument.Project.Solution.Projects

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
