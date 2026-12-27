// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open System.Threading
open Xunit
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Structure
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open FSharp.Editor.Tests.Helpers

type BlockStructureServiceTests() =

    let regionsOf (document: Document) =
        (FSharpBlockStructureService() :> IFSharpBlockStructureService)
            .GetBlockStructureAsync(document, CancellationToken.None)
            .GetAwaiter()
            .GetResult()
            .Spans
        |> Seq.map _.TextSpan

    [<Fact>]
    member _.``Block structure falls back to quick parsing options when project options are unavailable``() =
        let document =
            RoslynTestHelpers.OpenDocumentWithoutProjectOptions "module M\n\nlet f x =\n    let y = x + 1\n    y * 2\n"

        Assert.NotEmpty(regionsOf document)

    [<Fact>]
    member _.``Block structure keeps the regions of the project's defines while its options are unavailable``() =
        let source =
            "module M\n\n#if FOO\nlet value =\n    new System.Tuple<int, int>(1, 2)\n#endif\n"

        let withFoo =
            { RoslynTestHelpers.DefaultProjectOptions with
                OtherOptions = [| "--define:FOO" |]
            }

        let documentWith options =
            RoslynTestHelpers.CreateSolution(source, options)
            |> RoslynTestHelpers.GetSingleDocument

        let argumentsWithoutOptions = { withFoo with SourceFiles = [||] }

        let expected = regionsOf (documentWith withFoo)
        Assert.NotEmpty expected
        Assert.Equal<TextSpan>(expected, regionsOf (documentWith argumentsWithoutOptions))
