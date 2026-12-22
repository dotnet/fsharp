// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open System
open System.Collections.Generic
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Classification
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Classification
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open Microsoft.VisualStudio.Telemetry

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Text
open FSharp.Editor.Tests.Helpers
open FSharp.Test
open FSharp.Test.ProjectGeneration

open Xunit

type SemanticClassificationPolicyTests() =
    [<Theory>]
    [<InlineData("lsp", WorkspaceKind.Host, true, false, false)>]
    [<InlineData("lsp", WorkspaceKind.Host, true, true, true)>]
    [<InlineData("lsp", WorkspaceKind.Host, false, false, true)>]
    [<InlineData("lsp", WorkspaceKind.Preview, true, false, true)>]
    [<InlineData("lsp", WorkspaceKind.Preview, false, false, true)>]
    [<InlineData("lsp", WorkspaceKind.MiscellaneousFiles, true, false, false)>]
    [<InlineData("lsp", WorkspaceKind.MiscellaneousFiles, false, false, true)>]
    [<InlineData("lsp", "Custom", true, false, true)>]
    [<InlineData("old", WorkspaceKind.Host, true, false, true)>]
    [<InlineData("old", WorkspaceKind.Host, false, false, true)>]
    member _.``Legacy classification skips only LSP rendered documents``(provider, workspaceKind, isOpen, isMetadata, expected) =
        Assert.Equal(expected, FSharpClassificationService.ShouldClassify(provider, workspaceKind, isOpen, isMetadata))

    [<Theory>]
    [<InlineData("lsp", WorkspaceKind.Host, "C:\\test.fsproj", true, false)>]
    [<InlineData("lsp", WorkspaceKind.Host, "C:\\test.fsproj", false, true)>]
    [<InlineData("lsp", WorkspaceKind.Host, FSharpConstants.FSharpMiscellaneousFilesName, true, false)>]
    [<InlineData("lsp", WorkspaceKind.Host, FSharpConstants.FSharpMetadataName + " - FSharp.Core", true, true)>]
    [<InlineData("lsp", WorkspaceKind.Preview, "C:\\test.fsproj", true, true)>]
    [<InlineData("lsp", WorkspaceKind.Preview, "C:\\test.fsproj", false, true)>]
    [<InlineData("lsp", WorkspaceKind.MiscellaneousFiles, "C:\\test.fsproj", true, false)>]
    [<InlineData("old", WorkspaceKind.Host, "C:\\test.fsproj", true, true)>]
    member _.``Legacy provider classifies documents LSP cannot classify``(provider, workspaceKind, project: string, isOpen, expected) =
        task {
            use workspace = new AdhocWorkspace(TestHostServices(), workspaceKind)
            let projectId = ProjectId.CreateNewId()
            let source = "module Test\ntype Widget() = class end\nlet create () = Widget()"

            let documentInfo =
                RoslynTestHelpers.CreateDocumentInfo projectId "C:\\test.fs" source

            let projectInfo =
                RoslynTestHelpers.CreateProjectInfo projectId project [ documentInfo ]

            let project = workspace.AddProject projectInfo
            RoslynTestHelpers.SetProjectOptions projectId project.Solution RoslynTestHelpers.DefaultProjectOptions

            if isOpen then
                workspace.OpenDocument documentInfo.Id

            let document = workspace.CurrentSolution.GetDocument documentInfo.Id
            Assert.Equal(isOpen, workspace.IsDocumentOpen document.Id)
            use options = new EditorOptions()
            let events = List<TelemetryEvent>()

            let telemetry =
                SemanticHighlightingTelemetry(events.Add, isMicrosoftInternal = (fun () -> true))

            let service =
                FSharpClassificationService(provider, options, telemetry) :> IFSharpClassificationService

            let result = List<ClassifiedSpan>()
            do! service.AddSemanticClassificationsAsync(document, TextSpan(0, source.Length), result, CancellationToken.None)

            if expected then
                Assert.Contains(
                    result,
                    fun span ->
                        span.ClassificationType = ClassificationTypeNames.ClassName
                        && source.Substring(span.TextSpan.Start, span.TextSpan.Length) = "Widget"
                )

                Assert.Contains(result, fun span -> span.ClassificationType = FSharpClassificationTypes.Function)

                let details =
                    Assert.Single(
                        events
                        |> Seq.filter (fun event -> event.Name.EndsWith("/addsemanticclassifications", StringComparison.Ordinal))
                    )

                Assert.Equal(box "old", details.Properties["dotnet.fsharp.provider"])
            else
                Assert.Empty(result)
                Assert.Single(events) |> ignore
        }

type SemanticClassificationServiceTests() =
    let getRanges (source: string) : SemanticClassificationItem list =
        asyncMaybe {
            let! ct = Async.CancellationToken |> liftAsync

            let document =
                RoslynTestHelpers.CreateSolution(source) |> RoslynTestHelpers.GetSingleDocument

            let! _, checkFileResults =
                document.GetFSharpParseAndCheckResultsAsync("SemanticClassificationServiceTests")
                |> CancellableTask.start ct

            return checkFileResults.GetSemanticClassification(None, RelatedSymbolUseKind.AllInCode)
        }
        |> Async.RunSynchronously
        |> Option.toList
        |> List.collect Array.toList

    let openDocument (source: string) =
        let solution = RoslynTestHelpers.CreateSolution source
        let workspace = solution.Workspace
        let documentId = (RoslynTestHelpers.GetSingleDocument solution).Id
        workspace.OpenDocument documentId
        let document = workspace.CurrentSolution.GetDocument documentId
        Assert.True(workspace.IsDocumentOpen documentId, "The document under test has to be open.")
        document

    // The service takes the provider, the options and the telemetry since the LSP semantic highlighting rollout.
    let createClassificationService () =
        let telemetry =
            SemanticHighlightingTelemetry(ignore, isMicrosoftInternal = (fun () -> false))

        FSharpClassificationService("old", new EditorOptions(), telemetry) :> IFSharpClassificationService

    let sourceTextOf (document: Document) =
        document.GetTextAsync(CancellationToken.None).GetAwaiter().GetResult()

    let classifyWith (ct: CancellationToken) (document: Document) (span: TextSpan) =
        let result = ResizeArray<ClassifiedSpan>()

        createClassificationService().AddSemanticClassificationsAsync(document, span, result, ct).GetAwaiter().GetResult()

        List.ofSeq result

    let classify document span =
        classifyWith CancellationToken.None document span

    let isCached (cache: DocumentCache<SemanticClassificationLookup>) (document: Document) =
        (cache.TryGetValueAsync document CancellationToken.None).GetAwaiter().GetResult().IsSome

    let versionOf (document: Document) =
        {
            TextVersion = document.GetTextVersionAsync(CancellationToken.None).GetAwaiter().GetResult()
            SemanticVersion = document.Project.GetDependentSemanticVersionAsync(CancellationToken.None).GetAwaiter().GetResult()
            FilePathsStamp = ProjectFiles.pathsStamp document.Project
        }

    let isRemembered (document: Document) =
        match FSharpClassificationService.OpenDocumentClassifications.TryGetValue document.Id with
        | true, kept -> kept.Classification.Version = versionOf document
        | _ -> false

    let someVersion () =
        {
            TextVersion = VersionStamp.Create()
            SemanticVersion = VersionStamp.Create()
            FilePathsStamp = 0
        }

    let joinNow (inFlight: InFlightClassification) cancellationToken =
        match inFlight.TryJoin cancellationToken with
        | ValueSome work -> work
        | ValueNone -> failwith "The classification refused a waiter."

    let lineSpan (text: SourceText) firstLine lastLine =
        TextSpan.FromBounds(text.Lines[firstLine].Start, text.Lines[lastLine].End)

    let clearProjectOptions (document: Document) =
        document.Project.Solution.Workspace.Services.GetService<IFSharpWorkspaceService>().FSharpProjectOptionsManager.ClearAllCaches()

    // Two files of one project on disk, the second using what the first declares, with the second one open.
    let openDependentDocument (declarations: string) (usage: string) =
        let project =
            { SyntheticProject.Create(
                  { sourceFile "Declarations" [] with
                      Source = declarations
                  },
                  { sourceFile "Usage" [ "Declarations" ] with
                      Source = usage
                  }
              ) with
                AutoAddModules = false
            }

        let solution, _ = RoslynTestHelpers.CreateSolution project

        let documentIdOf fileId =
            solution.GetDocumentIdsWithFilePath(project.GetFilePath fileId)
            |> Seq.exactlyOne

        let usageId = documentIdOf "Usage"
        solution.Workspace.OpenDocument usageId
        documentIdOf "Declarations", usageId, solution.Workspace

    // A project whose options were never supplied, i.e. one Visual Studio is still loading.
    let openDocumentWithoutProjectOptions (source: string) =
        let projectId = ProjectId.CreateNewId()
        let documentInfo = RoslynTestHelpers.CreateDocumentInfo projectId "test.fs" source

        let projectInfo =
            RoslynTestHelpers.CreateProjectInfo projectId "test.fsproj" [ documentInfo ]

        let solution = RoslynTestHelpers.CreateSolution [ projectInfo ]
        let documentId = (RoslynTestHelpers.GetSingleDocument solution).Id
        solution.Workspace.OpenDocument documentId
        solution.Workspace.CurrentSolution.GetDocument documentId

    let verifyClassificationAtEndOfMarker (fileContents: string, marker: string, classificationType: string) =
        let text = SourceText.From(fileContents)
        let ranges = getRanges fileContents

        let line =
            text.Lines.GetLinePosition(fileContents.IndexOf(marker) + marker.Length - 1)

        let markerPos =
            Position.mkPos (Line.fromZ line.Line) (line.Character + marker.Length - 1)

        match ranges |> List.tryFind (fun item -> Range.rangeContainsPos item.Range markerPos) with
        | None -> failwith "Cannot find colorization data for end of marker"
        | Some item ->
            let actual = FSharpClassificationTypes.getClassificationTypeName item.Type

            actual
            |> Assert.shouldBeEqualWith
                classificationType
                $"Classification data doesn't match for end of marker: {classificationType} ≠ {actual} ({item.Type})"

    let verifyNoClassificationDataAtEndOfMarker (fileContents: string, marker: string, classificationType: string) =
        let text = SourceText.From(fileContents)
        let ranges = getRanges fileContents

        let line =
            text.Lines.GetLinePosition(fileContents.IndexOf(marker) + marker.Length - 1)

        let markerPos =
            Position.mkPos (Line.fromZ line.Line) (line.Character + marker.Length - 1)

        let anyData =
            ranges
            |> List.exists (fun item ->
                Range.rangeContainsPos item.Range markerPos
                && ((FSharpClassificationTypes.getClassificationTypeName item.Type) = classificationType))

        Assert.False(anyData, "Classification data was found when it wasn't expected.")

    [<Theory>]
    [<InlineData("(*1*)", ClassificationTypeNames.StructName)>]
    [<InlineData("(*2*)", ClassificationTypeNames.ClassName)>]
    [<InlineData("(*3*)", ClassificationTypeNames.StructName)>]
    [<InlineData("(*4*)", ClassificationTypeNames.ClassName)>]
    [<InlineData("(*5*)", ClassificationTypeNames.StructName)>]
    [<InlineData("(*6*)", ClassificationTypeNames.StructName)>]
    [<InlineData("(*7*)", ClassificationTypeNames.ClassName)>]
    member _.Measured_Types(marker: string, classificationType: string) =
        verifyClassificationAtEndOfMarker (
            """
                open System
                
                [<MeasureAnnotatedAbbreviation>] type (*1*)Guid<[<Measure>] 'm> = Guid
                [<MeasureAnnotatedAbbreviation>] type (*2*)string<[<Measure>] 'm> = string
                
                let inline cast<'a, 'b> (a : 'a) : 'b = (# "" a : 'b #)
                
                type Uom =
                    static member inline tag<[<Measure>]'m> (x : Guid) : (*3*)Guid<'m> = cast x
                    static member inline tag<[<Measure>]'m> (x : string) : (*4*)string<'m> = cast x
                
                type [<Measure>] Ms
                
                let i: (*5*)int<Ms> = 1<Ms>
                let g: (*6*)Guid<Ms> = Uom.tag Guid.Empty
                let s: (*7*)string<Ms> = Uom.tag "foo" """,
            marker,
            classificationType
        )

    [<Theory>]
    [<InlineData("(*1*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*2*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*3*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*4*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*5*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*6*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*7*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*8*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*9*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*10*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*11*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*12*)", FSharpClassificationTypes.MutableVar)>]
    member _.MutableValues(marker: string, classificationType: string) =
        let sourceText =
            """
type R1 = { mutable (*1*)Doop: int}
let r1 = { (*2*)Doop = 12 }
r1.Doop

let mutable (*3*)first = 12

printfn "%d" (*4*)first

let g ((*5*)xRef: outref<int>) = (*6*)xRef <- 12

let f() =
    let (*7*)second = &first
    let (*8*)third: outref<int> = &first
    printfn "%d%d" (*9*)second (*10*)third

type R = { (*11*)MutableField: int ref }
let r = { (*12*)MutableField = ref 12 }
r.MutableField
r.MutableField := 3
"""

        verifyClassificationAtEndOfMarker (sourceText, marker, classificationType)

    [<Theory>]
    [<InlineData("(*1*)", FSharpClassificationTypes.DisposableType)>]
    [<InlineData("(*2*)", FSharpClassificationTypes.DisposableTopLevelValue)>]
    [<InlineData("(*3*)", FSharpClassificationTypes.DisposableType)>]
    [<InlineData("(*4*)", FSharpClassificationTypes.DisposableTopLevelValue)>]
    [<InlineData("(*5*)", FSharpClassificationTypes.DisposableLocalValue)>]
    [<InlineData("(*6*)", FSharpClassificationTypes.DisposableType)>]
    [<InlineData("(*7*)", FSharpClassificationTypes.DisposableLocalValue)>]
    member _.Disposables(marker: string, classificationType: string) =
        let sourceText =
            """
open System

type (*1*)Disposable() =
  interface IDisposable with
    member _.Dispose() = ()

let (*2*)topLevel1 = new (*3*)Disposable()
let (*4*)topLevel2 = { new IDisposable with member _.Dispose() = () }

let f() =
  let (*5*)local1 = new (*6*)Disposable()
  let (*7*)local2 = { new IDisposable with member _.Dispose() = () }
  ()
"""

        verifyClassificationAtEndOfMarker (sourceText, marker, classificationType)

    [<Theory>]
    [<InlineData("(*1*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*2*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*3*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*4*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*5*)", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("(*6*)", FSharpClassificationTypes.MutableVar)>]
    member _.NoInrefsExpected(marker: string, classificationType: string) =
        let sourceText =
            """
let f (item: (*1*)inref<int>) = printfn "%d" (*2*)item
let g() =
    let x = 1
    let y = 2
    let (*3*)xRef = &x
    let (*4*)yRef: inref<int> = &y
    f (*5*)&xRef
    f (*6*)&yRef
"""

        verifyNoClassificationDataAtEndOfMarker (sourceText, marker, classificationType)

    [<Theory>]
    [<InlineData("(*1*)", ClassificationTypeNames.Keyword)>]
    [<InlineData("(*2*)", ClassificationTypeNames.Keyword)>]
    [<InlineData("(*3*)", ClassificationTypeNames.Keyword)>]
    [<InlineData("(*4*)", ClassificationTypeNames.LocalName)>]
    [<InlineData("(*5*)", ClassificationTypeNames.LocalName)>]
    [<InlineData("(*6*)", ClassificationTypeNames.LocalName)>]
    [<InlineData("(*7*)", ClassificationTypeNames.Identifier)>]
    [<InlineData("(*8*)", ClassificationTypeNames.Identifier)>]
    [<InlineData("(*9*)", ClassificationTypeNames.ClassName)>]
    [<InlineData("(*10*)", ClassificationTypeNames.ClassName)>]
    [<InlineData("(*11*)", ClassificationTypeNames.ClassName)>]
    [<InlineData("(*12*)", ClassificationTypeNames.ClassName)>]
    [<InlineData("(*13*)", ClassificationTypeNames.ClassName)>]
    [<InlineData("(*14*)", ClassificationTypeNames.TypeParameterName)>]
    [<InlineData("(*15*)", ClassificationTypeNames.TypeParameterName)>]
    [<InlineData("(*16*)", ClassificationTypeNames.Keyword)>]
    [<InlineData("(*17*)", ClassificationTypeNames.Keyword)>]
    [<InlineData("(*18*)", ClassificationTypeNames.Keyword)>]
    member _.``nameof ident, nameof<'T>, match … with nameof ident``(marker: string, classificationType: string) =
        let sourceText =
            """
module ``Normal usage of nameof should show up as a keyword`` =
    let f x = (*1*)nameof x
    let g (x : 'T) = (*2*)nameof<'T>
    let h x y = match x with (*3*)nameof y -> () | _ -> ()

module ``Redefined nameof should shadow the intrinsic one`` =
    let a x = match x with (*4*)nameof -> ()
    let b (*5*)nameof = (*6*)nameof
    let (*7*)nameof = "redefined"
    let _ = (*8*)nameof

    type (*9*)nameof () = class end
    let _ = (*10*)nameof ()
    let _ = new (*11*)nameof ()

    module (*12*)nameof =
        let f x = x

    let _ = (*13*)nameof.f 3

    let c (x : '(*14*)nameof) = x
    let d (x : (*15*)'nameof) = x

module ``It should still show up as a keyword even if the type parameter is invalid`` =
    let _ = (*16*)nameof<>
    let a (x : 'a) (y : 'b) = (*17*)nameof<'c> // FS0039: The type parameter 'c is not defined.
    let _ = (*18*)nameof<int> // FS3250: Expression does not have a name.
"""

        verifyClassificationAtEndOfMarker (sourceText, marker, classificationType)

    [<Fact>]
    member _.``Optional parameters should be classified correctly``() =
        let sourceText =
            """
type TestType() =
    member _.memb(?optional:string) = optional
"""

        let ranges = getRanges sourceText

        // The issue was that QuickParse returning None for '?' caused misclassification
        // This test verifies that we get semantic classification data and nothing is
        // incorrectly classified as a type or namespace due to the ? prefix

        // Look for any identifier "optional" in the classifications
        let text = SourceText.From(sourceText)

        let optionalRanges =
            ranges
            |> List.filter (fun item ->
                try
                    // Get the actual text from the source using SourceText
                    let span = RoslynHelpers.TryFSharpRangeToTextSpan(text, item.Range)

                    match span with
                    | ValueSome textSpan ->
                        let actualText = text.GetSubText(textSpan).ToString()
                        actualText = "optional"
                    | ValueNone -> false
                with _ ->
                    false)

        // Provide detailed diagnostics if test fails
        let allClassifications =
            ranges
            |> List.map (fun item ->
                try
                    let span = RoslynHelpers.TryFSharpRangeToTextSpan(text, item.Range)

                    let textStr =
                        match span with
                        | ValueSome ts -> text.GetSubText(ts).ToString()
                        | ValueNone -> "[no span]"

                    sprintf "Range %A: '%s' (%A)" item.Range textStr item.Type
                with ex ->
                    sprintf "Range %A: [error: %s] (%A)" item.Range ex.Message item.Type)
            |> String.concat "\n"

        let errorMessage =
            sprintf
                "Should have classification data for 'optional' identifier.\nFound %d ranges total.\nAll classifications:\n%s"
                ranges.Length
                allClassifications

        Assert.True(optionalRanges.Length > 0, errorMessage)

        // Verify that none of the "optional" occurrences are classified as type/namespace
        // (which would indicate the bug is present)
        for optionalRange in optionalRanges do
            let classificationType =
                FSharpClassificationTypes.getClassificationTypeName optionalRange.Type

            Assert.NotEqual<string>(ClassificationTypeNames.ClassName, classificationType)
            Assert.NotEqual<string>(ClassificationTypeNames.NamespaceName, classificationType)

    [<Fact>]
    member _.``Copy-and-update field should not be classified as type name``() =
        let sourceText =
            """
type MyRecord = { ValidationErrors: string list; Name: string }
let x = { ValidationErrors = []; Name = "" }
let updated = { x with (*1*)ValidationErrors = [] }

[<Struct>]
type StructRecord = { Count: int; Label: string }
let sr = { Count = 0; Label = "" }
let sr2 = { sr with (*2*)Count = 1 }
"""

        let text = SourceText.From(sourceText)
        let ranges = getRanges sourceText

        // DEBUG: Print all classifications around (*1*)
        let line1 = text.Lines.GetLinePosition(sourceText.IndexOf("(*1*)") + 5)
        let markerPos1 = Position.mkPos (Line.fromZ line1.Line) (line1.Character + 1)

        let overlappingRanges1 =
            ranges |> List.filter (fun item -> Range.rangeContainsPos item.Range markerPos1)

        printfn "=== Classifications overlapping with (*1*) at position %A ===" markerPos1

        for item in overlappingRanges1 do
            let classificationType =
                FSharpClassificationTypes.getClassificationTypeName item.Type

            printfn "  Range: %A, Type: %s (%A)" item.Range classificationType item.Type

        if List.isEmpty overlappingRanges1 then
            printfn "  (No classifications found)"

        // The field should be classified as PropertyName (RecordField), not as a type name.
        // Before the fix, Item.Types was registered with mWholeExpr and ItemOccurrence.Use,
        // causing the entire copy-and-update range to get a type classification that
        // overshadowed the correct RecordField classification at the field position.
        verifyClassificationAtEndOfMarker (sourceText, "(*1*)", ClassificationTypeNames.PropertyName)
        verifyNoClassificationDataAtEndOfMarker (sourceText, "(*1*)", ClassificationTypeNames.ClassName)
        // Also verify struct record copy-and-update
        verifyClassificationAtEndOfMarker (sourceText, "(*2*)", ClassificationTypeNames.PropertyName)
        verifyNoClassificationDataAtEndOfMarker (sourceText, "(*2*)", ClassificationTypeNames.StructName)

    [<Fact>]
    member _.``Union case tester property range should not include dot``() =
        let sourceText =
            """
type Shape = Circle | Square | HyperbolicCaseWithLongName
let s = Circle
let result = s.(*1*)IsCircle
let result2 = s.(*2*)IsHyperbolicCaseWithLongName
"""

        let ranges = getRanges sourceText
        let text = SourceText.From(sourceText)

        // Find the dot position in "s.IsCircle"
        let dotIdx = sourceText.IndexOf("s.(*1*)IsCircle") + 1
        let dotLine = text.Lines.GetLinePosition(dotIdx)
        let dotPos = Position.mkPos (Line.fromZ dotLine.Line) dotLine.Character

        // There should be a UnionCase (EnumName) classification covering IsCircle
        let isCirclePos =
            let idx = sourceText.IndexOf("(*1*)IsCircle") + "(*1*)".Length
            let linePos = text.Lines.GetLinePosition(idx)
            Position.mkPos (Line.fromZ linePos.Line) linePos.Character

        let unionCaseAtIdentifier =
            ranges
            |> List.filter (fun item ->
                FSharpClassificationTypes.getClassificationTypeName item.Type = ClassificationTypeNames.EnumName
                && Range.rangeContainsPos item.Range isCirclePos)

        Assert.True(unionCaseAtIdentifier.Length > 0, "Expected a UnionCase classification covering 'IsCircle'")

        // No UnionCase classification should include the dot position.
        // Before the fix, the identifier range was computed by shifting m.Start by +1,
        // producing ".IsCircle" — the dot at index 0 survived fixupSpan and got UnionCase color.
        let unionCaseAtDot =
            ranges
            |> List.filter (fun item ->
                FSharpClassificationTypes.getClassificationTypeName item.Type = ClassificationTypeNames.EnumName
                && Range.rangeContainsPos item.Range dotPos)

        Assert.True(
            unionCaseAtDot.IsEmpty,
            sprintf
                "UnionCase classification should not include the dot, but found items with ranges: %A"
                (unionCaseAtDot |> List.map (fun i -> i.Range))
        )

        // Also verify the long case name has a UnionCase (EnumName) classification.
        // Use explicit filter instead of verifyClassificationAtEndOfMarker, because both
        // Property and UnionCase classifications overlap at the same position.
        let longCasePos =
            let idx = sourceText.IndexOf("(*2*)IsHyperbolicCaseWithLongName") + "(*2*)".Length
            let linePos = text.Lines.GetLinePosition(idx)
            Position.mkPos (Line.fromZ linePos.Line) linePos.Character

        let longCaseUnionItems =
            ranges
            |> List.filter (fun item ->
                FSharpClassificationTypes.getClassificationTypeName item.Type = ClassificationTypeNames.EnumName
                && Range.rangeContainsPos item.Range longCasePos)

        Assert.True(longCaseUnionItems.Length > 0, "Expected a UnionCase classification covering 'IsHyperbolicCaseWithLongName'")

    // Which cache a document lands in is invisible in its classifications - a miss only costs a
    // recheck - so these reach the caches directly. Splitting one cache in two (#15954) left the
    // open-document branch reading the opened cache and writing the unopened one, so the opened
    // cache was never populated and every request for an open file re-ran the checker.
    [<Fact>]
    member _.``Semantic classification of an open document is cached for opened documents``() =
        let document = openDocument "let x = 1"
        let text = sourceTextOf document

        Assert.NotEmpty(classify document (TextSpan(0, text.Length)))

        Assert.True(isRemembered document, "Classifying an open document must remember its classification.")

        Assert.False(
            isCached FSharpClassificationService.UnopenedDocumentsSemanticClassificationCache document,
            "An open document must not be cached as an unopened one."
        )

    // The cache is keyed by version, not by span, so what it holds has to cover the whole file:
    // Roslyn asks for the visible span, then for other spans of the same version as the user scrolls.
    [<Fact>]
    member _.``Semantic classification computed for one span of an open document serves another span at the same version``() =
        let source =
            [
                "type R = { Doop: int }"
                "let r = { Doop = 12 }"
                ""
                "let mutable first = 12"
                "let g () = first"
            ]
            |> String.concat "\n"

        let document = openDocument source
        let text = sourceTextOf document
        let spanA = lineSpan text 0 1
        let spanB = lineSpan text 3 4
        Assert.False(spanA.IntersectsWith spanB)

        let first = classify document spanA
        Assert.NotEmpty first

        let second = classify document spanB
        Assert.NotEmpty second
        Assert.All(second, fun span -> Assert.True(spanB.Contains span.TextSpan))

        // A freshly opened copy has a new DocumentId and therefore cold caches: a direct computation for B.
        Assert.Equal<ClassifiedSpan list>(classify (openDocument source) spanB, second)
        Assert.Equal<ClassifiedSpan list>(first, classify document spanA)

    // What a document's symbols mean is decided by the whole project, so an edit in another file
    // reclassifies this one while its own text version stays put. Whether the checker then sees the
    // new declaration is its own business; the service's part is not to answer from what it kept.
    [<Fact>]
    member _.``Semantic classification of an open document follows a change to another file of its project``() =
        let declarationsId, usageId, workspace =
            openDependentDocument "module Declarations\nlet counter = 1" "module Usage\nopen Declarations\nlet read () = counter"

        let usage () =
            workspace.CurrentSolution.GetDocument usageId

        let classifyUsage () =
            classify (usage ()) (TextSpan(0, (sourceTextOf (usage ())).Length))

        Assert.NotEmpty(classifyUsage ())
        Assert.True(isRemembered (usage ()), "The first classification must be remembered.")

        Assert.True(
            workspace.TryApplyChanges(
                workspace.CurrentSolution.WithDocumentText(declarationsId, SourceText.From "module Declarations\nlet mutable counter = 1")
            ),
            "The workspace has to accept the change to the other file."
        )

        Assert.False(isRemembered (usage ()), "An edit in another file must leave the kept classification behind.")
        Assert.NotEmpty(classifyUsage ())
        Assert.True(isRemembered (usage ()), "The document must be classified again for the new semantics.")

    // Roslyn replaces a span's tags with whatever comes back, so "no result" must re-emit the last
    // good one rather than strip the colours the user already sees.
    [<Fact>]
    member _.``Semantic classification serves the last good lookup when project options become unavailable``() =
        let source = "let x = 1\nlet y = 2"
        let document = openDocument source
        let text = sourceTextOf document
        Assert.NotEmpty(classify document (TextSpan(0, text.Length)))

        clearProjectOptions document
        // A new text version misses the versioned cache; the text itself is unchanged, so the last
        // good lookup still describes it.
        let reopened = document.WithText(SourceText.From source)
        let reopenedText = sourceTextOf reopened

        Assert.NotEmpty(classify reopened (TextSpan(0, reopenedText.Length)))

        Assert.False(isRemembered reopened, "A miss must not be remembered as a result.")

    // The lookup names positions in the text it was computed from, so against edited text it would
    // colour the wrong characters.
    [<Fact>]
    member _.``Semantic classification does not serve the last good lookup for edited text``() =
        let document = openDocument "let x = 1\nlet y = 2"
        let text = sourceTextOf document
        Assert.NotEmpty(classify document (TextSpan(0, text.Length)))

        clearProjectOptions document
        let edited = document.WithText(SourceText.From "// a comment\nlet x = 1\nlet y = 2")
        let editedText = sourceTextOf edited

        Assert.Empty(classify edited (TextSpan(0, editedText.Length)))

    [<Fact>]
    member _.``Semantic classification forgets the last good lookup when the document closes``() =
        let source = "let x = 1\nlet y = 2"
        let document = openDocument source
        let text = sourceTextOf document
        Assert.NotEmpty(classify document (TextSpan(0, text.Length)))
        Assert.True(isRemembered document, "Classifying an open document must remember its classification.")

        clearProjectOptions document
        (document.Project.Solution.Workspace :?> AdhocWorkspace).CloseDocument document.Id
        let reopened = document.WithText(SourceText.From source)

        // The workspace raises DocumentClosed on its own queue.
        let isForgotten () =
            not (fst (FSharpClassificationService.OpenDocumentClassifications.TryGetValue document.Id))

        Assert.True(SpinWait.SpinUntil(isForgotten, TimeSpan.FromSeconds 60.), "The closed document still has a kept classification.")
        Assert.Empty(classify reopened (TextSpan(0, text.Length)))

    [<Fact>]
    member _.``Semantic classification without project options and without an earlier result returns nothing and caches nothing``() =
        let document = openDocumentWithoutProjectOptions "let x = 1"
        let text = sourceTextOf document

        Assert.Empty(classify document (TextSpan(0, text.Length)))
        Assert.False(isRemembered document)
        Assert.False(isCached FSharpClassificationService.UnopenedDocumentsSemanticClassificationCache document)

    // Roslyn keeps the previous tags only for a cancellation carrying its own token; nothing may catch it.
    [<Fact>]
    member _.``Semantic classification propagates cancellation as a canceled task``() =
        let document = openDocument "let x = 1"
        let text = sourceTextOf document

        let task =
            createClassificationService()
                .AddSemanticClassificationsAsync(document, TextSpan(0, text.Length), ResizeArray(), CancellationToken(true))

        Assert.ThrowsAny<OperationCanceledException>(fun () -> task.GetAwaiter().GetResult())
        |> ignore

        Assert.True task.IsCanceled

    // Roslyn's viewport taggers ask for the same version at once; the file must be walked once for all of them.
    [<Fact>]
    member _.``Overlapping requests for one version share a single classification``() =
        let gate = TaskCompletionSource<OpenDocumentClassification voption>()
        let computed = ref 0

        let inFlight =
            InFlightClassification(
                someVersion (),
                fun _ ->
                    Interlocked.Increment computed |> ignore
                    gate.Task
            )

        let first = joinNow inFlight CancellationToken.None
        let second = joinNow inFlight CancellationToken.None
        Assert.False(first.IsCompleted || second.IsCompleted)

        let classification =
            {
                Version = someVersion ()
                Text = SourceText.From ""
                Lookup = Dictionary()
            }

        gate.SetResult(ValueSome classification)

        Assert.Same(classification.Lookup, first.Result.Value.Lookup)
        Assert.Same(classification.Lookup, second.Result.Value.Lookup)
        Assert.Equal(1, computed.Value)

    [<Fact>]
    member _.``A shared classification is cancelled only when its last waiter leaves``() =
        let gate = TaskCompletionSource<OpenDocumentClassification voption>()
        let sharedToken = ref CancellationToken.None

        let inFlight =
            InFlightClassification(
                someVersion (),
                fun ct ->
                    sharedToken.Value <- ct
                    gate.Task
            )

        use first = new CancellationTokenSource()
        use second = new CancellationTokenSource()
        let firstJoin = joinNow inFlight first.Token
        let secondJoin = joinNow inFlight second.Token

        first.Cancel()

        Assert.ThrowsAny<OperationCanceledException>(fun () -> firstJoin.GetAwaiter().GetResult() |> ignore)
        |> ignore

        Assert.False(sharedToken.Value.IsCancellationRequested, "One waiter leaving must not cancel the others.")
        Assert.False(secondJoin.IsCompleted)

        second.Cancel()

        Assert.ThrowsAny<OperationCanceledException>(fun () -> secondJoin.GetAwaiter().GetResult() |> ignore)
        |> ignore

        Assert.True(sharedToken.Value.IsCancellationRequested, "The last waiter leaving must cancel the work.")
        Assert.True inFlight.IsCancelled

    // A caller that found the instance just before its last waiter left must not wait on the work
    // that waiter cancelled; it is turned away and starts a classification of its own.
    [<Fact>]
    member _.``A shared classification its last waiter abandoned cannot be joined``() =
        let inFlight =
            InFlightClassification(someVersion (), fun _ -> TaskCompletionSource<OpenDocumentClassification voption>().Task)

        use only = new CancellationTokenSource()
        let onlyJoin = joinNow inFlight only.Token
        only.Cancel()

        Assert.ThrowsAny<OperationCanceledException>(fun () -> onlyJoin.GetAwaiter().GetResult() |> ignore)
        |> ignore

        Assert.True((inFlight.TryJoin CancellationToken.None).IsNone)

    // A request for a newer version replaces the classification in flight for an older one without
    // cancelling it, so the older one can finish last. What it found must not replace what the newer
    // one kept, or the next request for the newer version walks the whole file again.
    [<Fact>]
    member _.``A classification finishing after the one that replaced it leaves the newer result kept``() =
        let document = openDocument "let x = 1"
        let text = sourceTextOf document
        let newerVersion = versionOf document
        let olderVersion = someVersion ()

        let start version (gate: TaskCompletionSource<OpenDocumentClassification voption>) =
            FSharpClassificationService.ClassifyOpenDocument(document.Id, version, (fun _ -> gate.Task), CancellationToken.None)

        let finish
            version
            (gate: TaskCompletionSource<OpenDocumentClassification voption>)
            (work: Task<OpenDocumentClassification voption>)
            =
            gate.SetResult(
                ValueSome
                    {
                        Version = version
                        Text = text
                        Lookup = Dictionary()
                    }
            )

            work.GetAwaiter().GetResult() |> ignore

        let olderGate = TaskCompletionSource<OpenDocumentClassification voption>()
        let newerGate = TaskCompletionSource<OpenDocumentClassification voption>()
        let older = start olderVersion olderGate
        let newer = start newerVersion newerGate

        finish newerVersion newerGate newer
        finish olderVersion olderGate older

        Assert.True(isRemembered document, "The newer version's classification must still be the one kept.")
        // The kept lookup is empty; a third computation would go to the checker and classify `x`.
        Assert.Empty(classify document (TextSpan(0, text.Length)))

    // Defines can disable every declaration of a file whose text stays the same; the lookup computed
    // before no longer describes it. An implicit module is still classified, while under
    // `namespace global` nothing is: an empty result of a successful check is the new answer too.
    [<Theory>]
    [<InlineData("#if FOO\nlet mutable x = 1\nx <- 2\n#endif", FSharpClassificationTypes.MutableVar)>]
    [<InlineData("namespace global\n#if FOO\ntype T = class end\n#endif", ClassificationTypeNames.ClassName)>]
    member _.``Semantic classification of a file whose every declaration went inactive drops their colours``
        (source: string, inactiveClassification: string)
        =
        let withFoo =
            { RoslynTestHelpers.DefaultProjectOptions with
                OtherOptions = [| "--define:FOO" |]
            }

        let solution = RoslynTestHelpers.CreateSolution(source, withFoo)
        let documentId = (RoslynTestHelpers.GetSingleDocument solution).Id
        solution.Workspace.OpenDocument documentId
        let document = solution.Workspace.CurrentSolution.GetDocument documentId
        let text = sourceTextOf document

        Assert.Contains(inactiveClassification, classify document (TextSpan(0, text.Length)) |> List.map _.ClassificationType)

        clearProjectOptions document
        RoslynTestHelpers.SetProjectOptions document.Project.Id document.Project.Solution RoslynTestHelpers.DefaultProjectOptions
        let reopened = document.WithText(SourceText.From source)

        let afterwards =
            classify reopened (TextSpan(0, (sourceTextOf reopened).Length))
            |> List.map _.ClassificationType

        Assert.DoesNotContain(inactiveClassification, afterwards)

        Assert.True(isRemembered reopened, "The answer of a successful check must be remembered, whatever it holds.")

    // The service re-emits the last good lookup through this: a cancellation raised inside the
    // classification while the caller's token is still live is a superseded check, not the caller leaving.
    [<Fact>]
    member _.``A cancellation the caller did not ask for runs the fallback instead``() =
        let fellBack = ref false

        let cancelledInside: CancellableTask<unit> =
            fun _ -> Task.FromCanceled<unit>(CancellationToken(true))

        (cancelledInside
         |> CancellableTask.ifCanceledThen (fun () -> fellBack.Value <- true)
         |> CancellableTask.startAsTask CancellationToken.None)
            .GetAwaiter()
            .GetResult()

        Assert.True(fellBack.Value, "An inner cancellation must fall back.")

    [<Fact>]
    member _.``A cancellation the caller asked for propagates without the fallback``() =
        let fellBack = ref false
        use caller = new CancellationTokenSource()

        let cancelledByCaller: CancellableTask<unit> =
            fun ct ->
                caller.Cancel()
                Task.FromCanceled<unit>(ct)

        let task =
            cancelledByCaller
            |> CancellableTask.ifCanceledThen (fun () -> fellBack.Value <- true)
            |> CancellableTask.startAsTask caller.Token

        Assert.ThrowsAny<OperationCanceledException>(fun () -> task.GetAwaiter().GetResult())
        |> ignore

        Assert.False(fellBack.Value, "The caller's own cancellation must not fall back.")
