// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open System.Threading
open System.Threading.Tasks
open Xunit
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open FSharp.Editor.Tests.Helpers

type DocumentCacheTests() =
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

    [<Theory>]
    [<InlineData("nothing", true)>]
    [<InlineData("text of the other file", false)>]
    [<InlineData("name of the other file", false)>]
    [<InlineData("case of the other file's name", false)>]
    member _.``A cached value survives only while nothing about the project changes``(changed: string, survives: bool) : Task =
        task {
            use cache = new DocumentCache<string>("DocumentCacheTests")
            let otherId, targetId, workspace = openTwoFileProject ()
            let solution = workspace.CurrentSolution
            do! cache.SetAsync (solution.GetDocument targetId, "cached") CancellationToken.None

            let changedSolution =
                match changed with
                | "text of the other file" -> solution.WithDocumentText(otherId, SourceText.From "let value = 2")
                | "name of the other file" -> solution.WithDocumentFilePath(otherId, @"C:\Renamed.fs")
                | "case of the other file's name" -> solution.WithDocumentFilePath(otherId, @"C:\other.fs")
                | _ -> solution

            let expected = if survives then ValueSome "cached" else ValueNone
            let! actual = cache.TryGetValueAsync (changedSolution.GetDocument targetId) CancellationToken.None
            Assert.Equal(expected, actual)
        }

    [<Fact>]
    member _.``A cached value does not survive a rename in a referenced project``() : Task =
        task {
            use cache = new DocumentCache<string>("DocumentCacheTests")
            let _, targetId, workspace = openTwoFileProject ()
            let libraryId = ProjectId.CreateNewId()

            let libraryFile =
                RoslynTestHelpers.CreateDocumentInfo libraryId @"C:\Library.fs" "let value = 1"

            let solution =
                workspace.CurrentSolution
                    .AddProject(RoslynTestHelpers.CreateProjectInfo libraryId @"C:\library.fsproj" [ libraryFile ])
                    .AddProjectReference(targetId.ProjectId, ProjectReference libraryId)

            do! cache.SetAsync (solution.GetDocument targetId, "cached") CancellationToken.None
            let renamed = solution.WithDocumentFilePath(libraryFile.Id, @"C:\Renamed.fs")
            let! actual = cache.TryGetValueAsync (renamed.GetDocument targetId) CancellationToken.None
            Assert.Equal(ValueNone, actual)
        }
