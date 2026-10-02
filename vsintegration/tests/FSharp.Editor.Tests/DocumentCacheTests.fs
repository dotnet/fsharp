// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open System.Threading
open Xunit
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open FSharp.Editor.Tests.Helpers

type DocumentCacheTests() =
    // `Other` compiles ahead of `Target`.
    let openTwoFileProject () =
        let projectId = ProjectId.CreateNewId()
        let otherPath = @"C:\Other.fs"
        let targetPath = @"C:\Target.fs"

        let otherInfo =
            RoslynTestHelpers.CreateDocumentInfo projectId otherPath "let value = 1"

        let targetInfo =
            RoslynTestHelpers.CreateDocumentInfo projectId targetPath "let read () = 1"

        let projectInfo =
            RoslynTestHelpers.CreateProjectInfo projectId @"C:\test.fsproj" [ otherInfo; targetInfo ]

        let solution = RoslynTestHelpers.CreateSolution [ projectInfo ]

        { RoslynTestHelpers.DefaultProjectOptions with
            SourceFiles = [| otherPath; targetPath |]
        }
        |> RoslynTestHelpers.SetProjectOptions projectId solution

        otherInfo.Id, targetInfo.Id, solution.Workspace

    let tryGetValue (cache: DocumentCache<string>) document =
        (cache.TryGetValueAsync document CancellationToken.None).GetAwaiter().GetResult()

    let setValue (cache: DocumentCache<string>) document value =
        (cache.SetAsync (document, value) CancellationToken.None).GetAwaiter().GetResult()

    [<Theory>]
    [<InlineData("nothing", true)>]
    [<InlineData("text of the other file", false)>]
    [<InlineData("name of the other file", false)>]
    member _.``A cached value survives only while nothing about the project changes``(changed: string, survives: bool) =
        use cache = new DocumentCache<string>("DocumentCacheTests")
        let otherId, targetId, workspace = openTwoFileProject ()
        let solution = workspace.CurrentSolution
        setValue cache (solution.GetDocument targetId) "cached"

        let changedSolution =
            match changed with
            // The project's dependent semantic version moves; `Target`'s own text does not.
            | "text of the other file" -> solution.WithDocumentText(otherId, SourceText.From "let value = 2")
            // Its module name follows its file name, yet no version of the project moves.
            | "name of the other file" -> solution.WithDocumentFilePath(otherId, @"C:\Renamed.fs")
            | _ -> solution

        let expected = if survives then ValueSome "cached" else ValueNone
        Assert.Equal(expected, tryGetValue cache (changedSolution.GetDocument targetId))
