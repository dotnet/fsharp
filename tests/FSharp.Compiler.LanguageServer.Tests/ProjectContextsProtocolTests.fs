module LanguageServer.ProjectContextsProtocolTests

open System
open Xunit

open Microsoft.VisualStudio.LanguageServer.Protocol
open FSharp.Test.ProjectGeneration.WorkspaceHelpers
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.LanguageServer.Handlers

open LanguageServer.ProtocolHelpers

#nowarn "57"

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Invalid active project context paths do not disconnect the server`` (rootPath: bool) =
    task {
        let! client = initializeLanguageServer None
        let file = setupSingleFileProject client cleanCode
        do! openDocument client file cleanCode 1
        let projectFileName =
            if rootPath then System.IO.Path.GetPathRoot(Environment.CurrentDirectory)
            else "a\u0000b"
        let! accepted =
            client.JsonRpc.InvokeWithParameterObjectAsync<bool>(
                "textDocument/fsharp/setActiveProjectContext",
                { Uri = file; ProjectFileName = projectFileName; OutputFileName = "p.dll" })
        Assert.False(accepted)
        let! tokens = pullSemanticTokensFull client file
        Assert.NotEmpty(tokens.Data)
    }

[<Fact>]
let ``Missing semantic token refresh method does not disconnect the server`` () =
    task {
        let! client = initializeLanguageServer None
        let file, identifier, _ = setupMultiTargetLikeProject client cleanCode "multitarget.fsproj" "NET8_0" "NET9_0"
        do! openDocument client file cleanCode 1
        let! accepted =
            client.JsonRpc.InvokeWithParameterObjectAsync<bool>(
                "textDocument/fsharp/setActiveProjectContext",
                { Uri = file; ProjectFileName = identifier.ProjectFileName; OutputFileName = identifier.OutputFileName })
        Assert.False(accepted)
        let! tokens = pullSemanticTokensFull client file
        Assert.NotEmpty(tokens.Data)
    }

[<Fact>]
let ``GetProjectContexts default follows the active selection and falls back when removed`` () =
    task {
        let! client =
            createLanguageServerWithClient (FSharpWorkspace()) None (fun rpc ->
                rpc.AddLocalRpcMethod("workspace/semanticTokens/refresh", Action(ignore)))
        let file, _, _ = setupMultiTargetLikeProject client cleanCode "multitarget.fsproj" "NET8_0" "NET9_0"
        do! openDocument client file cleanCode 1
        let! initial = getProjectContexts client file
        Assert.Equal(0, initial.DefaultIndex)
        let selected = Utils.tryParseProjectContextId initial.ProjectContexts[1].Id |> Option.get
        let! accepted =
            client.JsonRpc.InvokeWithParameterObjectAsync<bool>(
                "textDocument/fsharp/setActiveProjectContext",
                { Uri = file; ProjectFileName = selected.ProjectFileName; OutputFileName = selected.OutputFileName })
        Assert.True(accepted)
        let! active = getProjectContexts client file
        Assert.Equal(1, active.DefaultIndex)
        client.Workspace.Projects.Update(selected, Seq.empty<string>)
        let! remaining = getProjectContexts client file
        Assert.Single(remaining.ProjectContexts) |> ignore
        Assert.Equal(0, remaining.DefaultIndex)
    }

[<Fact>]
let ``GetProjectContexts response format matches VS expectations`` () =
    task {
        let! client = initializeLanguageServer None
        let projectName = "TestProject"
        let fileOnDisk = setupMultiProjectFile client cleanCode [ projectName ]
        do! openDocument client fileOnDisk cleanCode 1

        let! result = getProjectContexts client fileOnDisk
        Assert.NotNull(result)
        Assert.Equal(1, result.ProjectContexts.Length)
        Assert.Equal(0, result.DefaultIndex)

        let ctx = result.ProjectContexts[0]
        Assert.Equal(projectName, ctx.Label)
        Assert.Equal(VSProjectKind.FSharp, ctx.Kind)
        Assert.False(String.IsNullOrWhiteSpace(ctx.Id), "Project context Id should not be empty")
        Assert.Contains("|", ctx.Id)
        let parts = ctx.Id.Split('|', 2)
        Assert.True(Guid.TryParse(parts[0]) |> fst, $"First part of Id should be a valid GUID, got: '{parts[0]}'")
        Assert.False(String.IsNullOrWhiteSpace(parts[1]), "Second part of Id (debug name) should not be empty")
    }

[<Fact>]
let ``GetProjectContexts returns empty list for file not in any project`` () =
    task {
        let! client = initializeLanguageServer None
        let fileOnDisk = sourceFileOnDisk cleanCode
        do! openDocument client fileOnDisk cleanCode 1

        let! result = getProjectContexts client fileOnDisk
        Assert.NotNull(result)
        Assert.NotNull(result.ProjectContexts)
        Assert.Equal(0, result.ProjectContexts.Length)
        Assert.Equal(0, result.DefaultIndex)
    }

[<Fact>]
let ``GetProjectContexts returns multiple FSharp contexts with distinct labels and ids for file in multiple projects`` () =
    task {
        let! client = initializeLanguageServer None
        let fileOnDisk = setupMultiProjectFile client sharedModuleContent [ "ProjectA"; "ProjectB" ]

        do! openDocument client fileOnDisk sharedModuleContent 1

        let! result = getProjectContexts client fileOnDisk
        Assert.NotNull(result)
        Assert.True(result.ProjectContexts.Length >= 2, $"Expected at least 2 project contexts but got {result.ProjectContexts.Length}")
        Assert.Equal(0, result.DefaultIndex)
        Assert.All(result.ProjectContexts, fun c -> Assert.Equal(VSProjectKind.FSharp, c.Kind))
        let labels = result.ProjectContexts |> Array.map (fun c -> c.Label) |> Array.distinct
        Assert.Equal(result.ProjectContexts.Length, labels.Length)
        let ids = result.ProjectContexts |> Array.map (fun c -> c.Id) |> Array.distinct
        Assert.Equal(result.ProjectContexts.Length, ids.Length)
    }

[<Fact>]
let ``GetProjectContexts returns results for file not opened via didOpen`` () =
    task {
        let! client = initializeLanguageServer None
        let fileOnDisk = setupSingleFileProject client cleanCode

        let! result = getProjectContexts client fileOnDisk
        Assert.NotNull(result)
        Assert.NotNull(result.ProjectContexts)
        Assert.Equal(1, result.ProjectContexts.Length)
        Assert.Equal(VSProjectKind.FSharp, result.ProjectContexts[0].Kind)
    }
