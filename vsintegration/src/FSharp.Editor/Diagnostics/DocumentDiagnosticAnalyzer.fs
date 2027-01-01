// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

#nowarn "57" // FSharpDiagnostic.ExtendedData is experimental

open System
open System.ComponentModel.Composition
open System.Collections.Immutable
open System.Collections.Generic
open System.Runtime.CompilerServices
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Diagnostics

open FSharp.Compiler.Diagnostics
open CancellableTasks
open Microsoft.VisualStudio.FSharp.Editor.Telemetry

[<Struct; NoComparison; NoEquality; RequireQualifiedAccess>]
type internal DiagnosticsType =
    | Syntax
    | Semantic

[<NoComparison; NoEquality>]
type internal CachedDiagnostics =
    {
        /// Diagnostic locations embed it, so a rename that keeps the DocumentId must still invalidate.
        FilePath: string
        TextVersion: VersionStamp
        ProjectVersion: VersionStamp
        IsRemoveParensEnabled: bool
        Diagnostics: ImmutableArray<Diagnostic>
        AnalyzerFixes: AnalyzerFixIndex
    }

[<Export(typeof<IFSharpDocumentDiagnosticAnalyzer>); PartCreationPolicy(CreationPolicy.Shared)>]
type internal FSharpDocumentDiagnosticAnalyzer [<ImportingConstructor>] () =

    // The in-proc (devenv) analyzer always produces diagnostics. The LSP
    // diagnostics endpoint is intentionally not advertised, so there is no
    // setting to consult here.
    let shouldProduceDiagnostics (_document: Document) = true

    // DocumentId keys survive solution snapshots, and holding them weakly means a document dropped from the
    // solution takes its cached diagnostics with it, so no eviction pass is needed on the request path.
    static let syntaxCache = ConditionalWeakTable<DocumentId, CachedDiagnostics>()
    static let semanticCache = ConditionalWeakTable<DocumentId, CachedDiagnostics>()
    static let analyzerFixesChanged = Event<DocumentId>()

    static let diagnosticEqualityComparer =
        { new IEqualityComparer<FSharpDiagnostic> with

            member _.Equals(x, y) =
                x.FileName = y.FileName
                && x.StartLine = y.StartLine
                && x.EndLine = y.EndLine
                && x.StartColumn = y.StartColumn
                && x.EndColumn = y.EndColumn
                && x.Severity = y.Severity
                && x.Message = y.Message
                && x.Subcategory = y.Subcategory
                && x.ErrorNumber = y.ErrorNumber
                && x.ErrorNumberPrefix = y.ErrorNumberPrefix

            member _.GetHashCode x =
                let mutable hash = 17
                hash <- hash * 23 + x.StartLine.GetHashCode()
                hash <- hash * 23 + x.EndLine.GetHashCode()
                hash <- hash * 23 + x.StartColumn.GetHashCode()
                hash <- hash * 23 + x.EndColumn.GetHashCode()
                hash <- hash * 23 + x.Severity.GetHashCode()
                hash <- hash * 23 + x.Message.GetHashCode()
                hash <- hash * 23 + x.Subcategory.GetHashCode()
                hash <- hash * 23 + x.ErrorNumber.GetHashCode()
                hash <- hash * 23 + x.ErrorNumberPrefix.GetHashCode()
                hash
        }

    static member AnalyzerFixesChanged = analyzerFixesChanged.Publish

    static member TryGetAnalyzerFixes(documentId: DocumentId) =
        match semanticCache.TryGetValue documentId with
        | true, entry when not entry.AnalyzerFixes.IsEmpty -> ValueSome entry
        | _ -> ValueNone

    static member private GetCachedDiagnostics(document: Document, diagnosticType: DiagnosticsType) =
        cancellableTask {

            let eventProps: (string * obj) array =
                [|
                    "context.document.project.id", document.Project.Id.Id.ToString()
                    "context.document.id", document.Id.Id.ToString()
                    "context.diagnostics.type",
                    match diagnosticType with
                    | DiagnosticsType.Syntax -> "syntax"
                    | DiagnosticsType.Semantic -> "semantic"
                |]

            use _eventDuration =
                TelemetryReporter.ReportSingleEventWithDuration(TelemetryEvents.GetDiagnosticsForDocument, eventProps)

            let! ct = CancellableTask.getCancellationToken ()

            let! projectVersion =
                match diagnosticType with
                // Syntax diagnostics depend on the parsing options (defines, langversion), which the project version covers.
                | DiagnosticsType.Syntax -> CancellableTask.singleton document.Project.Version
                | DiagnosticsType.Semantic -> (fun ct -> document.Project.GetDependentVersionAsync(ct))

            let! textVersion = document.GetTextVersionAsync(ct)

            let filePath = document.FilePath

            let isRemoveParensEnabled =
                match diagnosticType with
                | DiagnosticsType.Syntax -> document.Project.IsFsharpRemoveParensEnabled
                | DiagnosticsType.Semantic -> false

            let cache =
                match diagnosticType with
                | DiagnosticsType.Syntax -> syntaxCache
                | DiagnosticsType.Semantic -> semanticCache

            let cached =
                match cache.TryGetValue document.Id with
                | true, cachedEntry when
                    String.Equals(cachedEntry.FilePath, filePath, StringComparison.Ordinal)
                    && cachedEntry.TextVersion = textVersion
                    && cachedEntry.ProjectVersion = projectVersion
                    && cachedEntry.IsRemoveParensEnabled = isRemoveParensEnabled
                    ->
                    ValueSome cachedEntry
                | _ -> ValueNone

            match cached with
            | ValueSome cachedDiagnostics -> return cachedDiagnostics
            | ValueNone ->

                let! sourceText = document.GetTextAsync(ct)

                let errors = HashSet<FSharpDiagnostic>(diagnosticEqualityComparer)

                match diagnosticType with
                | DiagnosticsType.Syntax ->
                    let! parseResults = document.GetFSharpParseResultsAsync("GetDiagnostics")

                    for diagnostic in parseResults.Diagnostics do
                        errors.Add(diagnostic) |> ignore

                | DiagnosticsType.Semantic ->
                    let! parseResults, checkResults = document.GetFSharpParseAndCheckResultsAsync("GetDiagnostics")

                    for diagnostic in checkResults.Diagnostics do
                        errors.Add(diagnostic) |> ignore

                    errors.ExceptWith(parseResults.Diagnostics)

                let! unnecessaryParentheses =
                    match diagnosticType with
                    | DiagnosticsType.Syntax when isRemoveParensEnabled -> UnnecessaryParenthesesDiagnosticAnalyzer.GetDiagnostics document
                    | _ -> CancellableTask.singleton ImmutableArray.Empty

                let mutable findings: ResizeArray<AnalyzerFixFinding> = null

                let result =
                    if errors.Count = 0 && unnecessaryParentheses.IsEmpty then
                        ImmutableArray.Empty
                    else
                        let iab = ImmutableArray.CreateBuilder(errors.Count + unnecessaryParentheses.Length)

                        for diagnostic in errors do
                            if diagnostic.StartLine <> 0 && diagnostic.EndLine <> 0 then
                                let location =
                                    let location = RoslynHelpers.RangeToLocation(diagnostic.Range, sourceText, filePath)
                                    let span = location.SourceSpan

                                    // Parser EOF diagnostics can extend past the source text.
                                    if span.End <= sourceText.Length then
                                        location
                                    else
                                        let start = min span.Start (sourceText.Length - 1) |> max 0

                                        Location.Create(
                                            filePath,
                                            TextSpan.FromBounds(start, sourceText.Length),
                                            location.GetLineSpan().Span
                                        )

                                let converted = RoslynHelpers.ConvertError(diagnostic, location)
                                iab.Add converted

                                match diagnostic.ExtendedData with
                                | Some(:? ExtendedData.AnalyzerFixesExtendedData as data) ->
                                    match data.Fixes |> List.filter (snd >> List.isEmpty >> not) with
                                    | [] -> ()
                                    | fixes ->
                                        if isNull findings then
                                            findings <- ResizeArray()

                                        findings.Add
                                            {
                                                Diagnostic = converted
                                                Fixes = fixes
                                            }
                                | _ -> ()

                        iab.AddRange unnecessaryParentheses
                        iab.ToImmutable()

                let entry =
                    {
                        FilePath = filePath
                        TextVersion = textVersion
                        ProjectVersion = projectVersion
                        IsRemoveParensEnabled = isRemoveParensEnabled
                        Diagnostics = result
                        AnalyzerFixes =
                            if isNull findings then
                                AnalyzerFixIndex.Empty
                            else
                                AnalyzerFixIndex(findings.ToArray())
                    }

                // net472 has no ConditionalWeakTable.AddOrUpdate, and Remove + Add races with a concurrent pass.
                let notify =
                    lock cache (fun () ->
                        let hadFixes =
                            match cache.TryGetValue document.Id with
                            | true, previous -> not previous.AnalyzerFixes.IsEmpty
                            | _ -> false

                        cache.Remove document.Id |> ignore
                        cache.Add(document.Id, entry)
                        hadFixes || not entry.AnalyzerFixes.IsEmpty)

                match diagnosticType with
                | DiagnosticsType.Semantic when notify -> analyzerFixesChanged.Trigger document.Id
                | _ -> ()

                return entry
        }

    static member GetDiagnostics(document: Document, diagnosticType: DiagnosticsType) =
        cancellableTask {
            let! entry = FSharpDocumentDiagnosticAnalyzer.GetCachedDiagnostics(document, diagnosticType)
            return entry.Diagnostics
        }

    static member GetAnalyzerFixes(document: Document) =
        cancellableTask {
            let! entry = FSharpDocumentDiagnosticAnalyzer.GetCachedDiagnostics(document, DiagnosticsType.Semantic)
            return entry.AnalyzerFixes
        }

    interface IFSharpDocumentDiagnosticAnalyzer with

        member _.AnalyzeSyntaxAsync(document: Document, cancellationToken: CancellationToken) : Task<ImmutableArray<Diagnostic>> =
            if
                document.Project.IsFSharpMetadata
                || (not (document |> shouldProduceDiagnostics))
            then
                Task.FromResult ImmutableArray.Empty
            else
                FSharpDocumentDiagnosticAnalyzer.GetDiagnostics(document, DiagnosticsType.Syntax)
                |> CancellableTask.start cancellationToken

        member _.AnalyzeSemanticsAsync(document: Document, cancellationToken: CancellationToken) : Task<ImmutableArray<Diagnostic>> =
            if
                document.Project.IsFSharpMiscellaneousOrMetadata && not document.IsFSharpScript
                || (not (document |> shouldProduceDiagnostics))
            then
                Task.FromResult ImmutableArray.Empty
            else
                FSharpDocumentDiagnosticAnalyzer.GetDiagnostics(document, DiagnosticsType.Semantic)
                |> CancellableTask.start cancellationToken
