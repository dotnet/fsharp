// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Editor.Tests.MultiTargetNavigateToSearchTests

open System.IO
open Xunit
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open FSharp.Editor.Tests.Helpers
open FSharp.Test.ProjectGeneration

let private exactNamesIn = NavigateToSearchServiceTests.exactNamesIn

let private syntheticProject =
    SyntheticProject.Create(
        { sourceFile "Plain" [] with
            ExtraSource = "let plainUse = 1"
        },
        { sourceFile "Conditional" [] with
            ExtraSource = "#if FOO\nlet fooUse = 1\n#endif"
        }
    )

let private linkedText path (text: string) (solution: Solution) =
    let linked = TextAndVersion.Create(SourceText.From text, VersionStamp.Create())

    (solution, solution.GetDocumentIdsWithFilePath path)
    ||> Seq.fold (fun (solution: Solution) id -> solution.WithDocumentText(id, linked))

[<AutoOpen>]
module private Fixture =
    let struct (unlinked, instances) =
        RoslynTestHelpers.CreateMultiTargetSolution(
            syntheticProject,
            [ for defs in [ []; [ "FOO" ] ] -> { Defines = defs; ExcludedFileIds = [] } ]
        )

    let solution =
        (unlinked, syntheticProject.SourceFilePaths)
        ||> List.fold (fun solution path -> linkedText path (File.ReadAllText path) solution)

    let withoutFoo, withFoo = instances[0], instances[1]

[<Theory>]
[<InlineData(0)>]
[<InlineData(1)>]
let ``an instance reports a shared declaration on its own, and again once the parse is cached`` (instance: int) =
    let project = solution.GetProject instances[instance]

    Assert.Equal<string>([ "plainUse" ], exactNamesIn project "plainUse")
    Assert.Equal<string>([ "plainUse" ], exactNamesIn project "plainUse")

[<Fact>]
let ``an instance reuses the parse another instance made of the same text`` () =
    let path = syntheticProject.GetFilePath "Plain"
    let linked = linkedText path "module ModulePlain\nlet reusedUse = 1\n" solution

    let searchEveryInstance () =
        for instance in instances do
            Assert.Equal<string>([ "reusedUse" ], exactNamesIn (linked.GetProject instance) "reusedUse")

    Assert.Equal(1, NavigateToSearchServiceTests.countParseRequests path searchEveryInstance)

[<Fact>]
let ``a declaration behind a directive is reported only by the instance that defines it`` () =
    Assert.Equal<string>([ "fooUse" ], exactNamesIn (solution.GetProject withFoo) "fooUse")
    Assert.Empty(exactNamesIn (solution.GetProject withoutFoo) "fooUse")

[<Fact>]
let ``a change of the project's defines is seen by the next search`` () =
    let struct (changing, instances) =
        RoslynTestHelpers.CreateMultiTargetSolution(syntheticProject, [ { Defines = []; ExcludedFileIds = [] } ])

    let id = List.exactlyOne instances
    Assert.Empty(exactNamesIn (changing.GetProject id) "fooUse")

    let options =
        syntheticProject.GetProjectOptions(changing.GetFSharpWorkspaceService().Checker)

    RoslynTestHelpers.SetProjectOptions
        id
        changing
        { options with
            OtherOptions = Array.append options.OtherOptions [| "--define:FOO" |]
        }

    // The options manager reads the workspace's current solution, and recomputes once its project has a new version.
    let workspace = changing.Workspace
    let project = workspace.CurrentSolution.GetProject id

    let added =
        MetadataReference.CreateFromFile(typeof<FactAttribute>.Assembly.Location)

    Assert.True(workspace.TryApplyChanges(project.AddMetadataReference(added).Solution))

    Assert.Equal<string>([ "fooUse" ], exactNamesIn (workspace.CurrentSolution.GetProject id) "fooUse")

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``a declaration an edit puts behind a directive is reported by the instance that defines it`` (fooFirst: bool) =
    Assert.Equal<string>([ "plainUse" ], exactNamesIn (solution.GetProject withoutFoo) "plainUse")

    let edited =
        solution.WithDocumentText(
            solution.GetDocumentIdsWithFilePath(syntheticProject.GetFilePath "Plain"),
            SourceText.From "module ModulePlain\n#if FOO\nlet addedFoo = 1\n#endif\n"
        )

    let searches = [ withoutFoo, []; withFoo, [ "addedFoo" ] ]

    for instance, expected in (if fooFirst then List.rev searches else searches) do
        Assert.Equal<string>(expected, exactNamesIn (edited.GetProject instance) "addedFoo")
