// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open Xunit
open System.Threading
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open FSharp.Compiler.Text
open FSharp.Editor.Tests.Helpers
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.NavigateTo
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks

module NavigateToSearchServiceTests =

    let fileContents =
        """
module HeyHo =
    let inline (+>) f c = f c

    let Żółwik żwawy = ()

    let ``a few words`` = 0

    let one' = 1
    let two'' = 2

    type CamelCaseLongName = class end

    module Alpha =
        module Beta =
            type Gamma() =
                member val Delta = 3
"""

    let sourceText = SourceText.From(fileContents)

    let solution = RoslynTestHelpers.CreateSolution(fileContents)
    let project = solution.Projects |> Seq.exactlyOne
    let provider = MefHelpers.createExportProvider ()

    let navigateToSearch pattern =
        let service: IFSharpNavigateToSearchService = provider.GetExportedValue()

        service.SearchProjectAsync(project, [] |> Seq.toImmutableArray, pattern, service.KindsProvided, CancellationToken.None).Result

    let assertResultsContain pattern expected =
        navigateToSearch pattern
        |> Seq.exists (fun i -> i.Name = expected)
        |> Assert.True

    [<Fact>]
    let ``unicode symbols`` () = assertResultsContain "Żó" "Żółwik"

    [<Fact>]
    let ``capitalized camel case`` () =
        assertResultsContain "CLN" "CamelCaseLongName"

    [<Fact>]
    let ``lower camel case`` () =
        assertResultsContain "cln" "CamelCaseLongName"

    [<Fact>]
    let ``substring`` () = assertResultsContain "ne'" "one'"

    [<Fact>]
    let ``backticked identifier`` () =
        assertResultsContain "a few words" "a few words"

    [<Fact>]
    let ``operator`` () = assertResultsContain "+>" "+>"

    [<Fact>]
    let ``nested containers`` () =
        assertResultsContain "hh.a.b.g.d" "Delta"

    [<Fact>]
    let ``results carry the counts Navigate To sorts equal matches by`` () =
        let result = navigateToSearch "+>" |> Seq.find (fun i -> i.Name = "+>")
        Assert.Equal((2, 0), (result.ParameterCount, result.TypeParameterCount))

    /// The text the results window highlights in a result's name.
    let matchedTextOf pattern expected =
        let result = navigateToSearch pattern |> Seq.find (fun i -> i.Name = expected)

        result.NameMatchSpans
        |> Seq.map (fun span -> result.Name.Substring(span.Start, span.Length))

    [<Fact>]
    let ``the highlighted spans are the camel case humps that matched`` () =
        Assert.Equal<string>([ "C"; "L"; "N" ], matchedTextOf "CLN" "CamelCaseLongName")

    [<Fact>]
    let ``the highlighted spans are offsets in the name, not in the candidate the matcher saw`` () =
        Assert.Equal<string>([ "Delta" ], matchedTextOf "Delta" "Delta")

    [<Fact>]
    let ``a backticked identifier highlights the matched substring`` () =
        Assert.Equal<string>([ "few" ], matchedTextOf "few" "a few words")

    /// The text of the declaration's name that the results window highlights for the pattern, at the offsets the matcher reports.
    let highlightedTextIn (source: string) (name: string) (pattern: string) =
        let document =
            RoslynTestHelpers.GetLastDocument(RoslynTestHelpers.CreateSolution(source))

        let cache: FSharpNavigableItemsCache = provider.GetExportedValue()

        let item =
            cache.GetNavigableItems document
            |> CancellableTask.runSynchronouslyWithoutCancellation
            |> Array.find (fun item -> item.Name = name)

        match cache.CreateMatcherFor pattern item with
        | ValueSome patternMatch ->
            [
                for span in patternMatch.MatchedSpans -> name.Substring(span.Start, span.Length)
            ]
        | ValueNone -> failwith $"%s{pattern} does not match %s{name}"

    [<Theory>]
    [<InlineData("Alpha.Beta", "Alpha,Beta")>]
    [<InlineData("Beta", "Beta")>]
    [<InlineData("A.B", "A,B")>]
    let ``a top-level module with a dotted name highlights the parts of the name that matched`` (pattern: string, expected: string) =
        Assert.Equal<string>(expected.Split ',', highlightedTextIn "module Alpha.Beta\nlet value = 1" "Alpha.Beta" pattern)

    [<Fact>]
    let ``a backticked identifier highlights no more than its name when the pattern spells it in more characters`` () =
        // "o" with a combining diaeresis is canonically equivalent to "\u00f6", but one character longer.
        Assert.Equal<string>([ "\u00f6!" ], highlightedTextIn "module M\nlet ``\u00f6!`` = 1" "\u00f6!" "o\u0308!")

    [<Theory>]
    [<InlineData("\u00f6!tail", "o\u0308!", "\u00f6!")>]
    [<InlineData("\u00f6tail", "o\u0308t", "\u00f6t")>]
    [<InlineData("o\u0308!tail", "\u00f6!", "o\u0308!")>]
    let ``a highlight covers just what matched when the pattern spells the characters the other way``
        (name: string, pattern: string, expected: string)
        =
        Assert.Equal<string>([ expected ], highlightedTextIn $"module M\nlet ``{name}`` = 1" name pattern)
