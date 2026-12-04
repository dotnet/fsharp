module LanguageServer.SyntheticProjectsProtocolTests

open System
open System.IO
open System.Threading.Tasks
open Xunit

open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.LanguageServer
open FSharp.Test.ProjectGeneration.WorkspaceHelpers
open LanguageServer.ProtocolHelpers
open LanguageServer.SemanticTokensHelpers
open Microsoft.Extensions.DependencyInjection

#nowarn "57"

let private looseFile (extension: string) (content: string) =
    let directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())
    Directory.CreateDirectory directory |> ignore
    let path = Path.Combine(directory, "Loose" + extension)
    File.WriteAllText(path, content)
    Uri path

let private tokenTypeAt (client: TestRpcClient) file line character =
    task {
        let! tokens = pullSemanticTokensFull client file
        return decodeSemanticTokens (getSemanticTokensLegend client) tokens.Data |> findTokenAtPosition line character |> Option.map _.TokenType
    }

let private waitForTokenType (client: TestRpcClient) file line character expected =
    task {
        let deadline = DateTime.UtcNow.AddSeconds 60.
        let mutable actual = None

        while actual <> Some expected && DateTime.UtcNow < deadline do
            let! tokenType = tokenTypeAt client file line character
            actual <- tokenType
            if actual <> Some expected then do! Task.Delay 50

        Assert.Equal(Some expected, actual)
    }

[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``Loose files are classified semantically only with synthetic projects enabled`` (enabled: bool) =
    task {
        let config = if enabled then None else withoutSyntheticProjects
        let! client = createLanguageServer (FSharpWorkspace()) config
        let content = "module M\nlet helper x = x\nlet result = helper 1"
        let file = looseFile ".fs" content
        do! openDocument client file content 1

        let! tokenType = tokenTypeAt client file 2 13
        let! contexts = getProjectContexts client file

        if enabled then
            Assert.Equal(Some "FSharp.Function", tokenType)
            Assert.Equal("Loose.fs", (Assert.Single contexts.ProjectContexts).Label)
        else
            Assert.NotEqual(Some "FSharp.Function", tokenType)
            Assert.Empty(contexts.ProjectContexts)
            Assert.Empty(client.Workspace.Query.GetProjectSnapshotsForFile file)
    }

[<Fact>]
let ``Script projects are rebuilt when their load directives change`` () =
    task {
        let! client = initializeLanguageServer None
        let before = "let result = Lib.helper 1"
        let script = looseFile ".fsx" before
        File.WriteAllText(Path.Combine(Path.GetDirectoryName script.LocalPath, "Lib.fsx"), "let helper x = x + 1")
        do! openDocument client script before 1
        let deadline = DateTime.UtcNow.AddSeconds 60.
        let mutable contexts = 0

        while contexts = 0 && DateTime.UtcNow < deadline do
            let! result = getProjectContexts client script
            contexts <- result.ProjectContexts.Length
            if contexts = 0 then do! Task.Delay 50

        Assert.Equal(1, contexts)
        let! unresolved = tokenTypeAt client script 0 17
        Assert.NotEqual(Some "FSharp.Function", unresolved)

        do! changeDocument client script ("#load \"Lib.fsx\"\n" + before) 2
        do! waitForTokenType client script 1 17 "FSharp.Function"
    }

[<Fact>]
let ``Synthetic projects are dropped on close and superseded by registered projects`` () =
    task {
        let! client = initializeLanguageServer None
        let file = looseFile ".fs" cleanCode
        do! openDocument client file cleanCode 1
        let! _ = getProjectContexts client file
        Assert.Single(client.Workspace.Query.GetProjectSnapshotsForFile file) |> ignore

        client.Workspace.Projects.AddOrUpdate(ProjectConfig.Empty(name = "Registered"), [ file.LocalPath ]) |> ignore
        let! contexts = getProjectContexts client file
        Assert.Equal("Registered", (Assert.Single contexts.ProjectContexts).Label)
        Assert.Single(client.Workspace.Query.GetProjectSnapshotsForFile file) |> ignore

        let other = looseFile ".fs" cleanCode
        do! openDocument client other cleanCode 1
        let! _ = getProjectContexts client other
        Assert.Single(client.Workspace.Query.GetProjectSnapshotsForFile other) |> ignore
        do! closeDocument client other
        let! _ = getProjectContexts client other
        Assert.Empty(client.Workspace.Query.GetProjectSnapshotsForFile other)
    }

[<Fact>]
let ``Script projects follow the script settings`` () =
    task {
        let settings = FSharpScriptSettingsSource({ PreviewEnabled = true; AssumeDotNetFramework = false })
        let! client =
            createLanguageServerWithServices (FSharpWorkspace()) None ignore (fun services ->
                services.AddSingleton(settings) |> ignore)
        let script = looseFile ".fsx" cleanCode
        do! openDocument client script cleanCode 1

        let hasOptions expected =
            match client.Workspace.Query.GetProjectSnapshotsForFile script with
            | [| snapshot |] ->
                let options = snapshot.OtherOptions
                expected = (List.contains "--langversion:preview" options, List.contains "--targetprofile:mscorlib" options)
            | _ -> false

        do! waitUntil (fun () -> hasOptions (true, false))
        settings.Update { PreviewEnabled = false; AssumeDotNetFramework = true }
        do! waitUntil (fun () -> hasOptions (false, true))
    }

let private scriptSnapshot (client: TestRpcClient) script =
    match client.Workspace.Query.GetProjectSnapshotsForFile script with
    | [| snapshot |] -> Some snapshot
    | _ -> None

[<Fact>]
let ``A directive on the line being edited is resolved once another line is edited`` () =
    task {
        let! client = initializeLanguageServer None
        let rest = "\nlet x = 1"
        let script = looseFile ".fsx" rest
        do! openDocument client script rest 1
        do! waitUntil (fun () -> (scriptSnapshot client script).IsSome)

        let assembly = typeof<FactAttribute>.Assembly.Location
        let directive = $"#r @\"{assembly}\""
        let referenced () =
            scriptSnapshot client script
            |> Option.exists (fun snapshot -> snapshot.ReferencesOnDisk |> List.exists (fun r -> r.Path = assembly))

        for length in 1 .. directive.Length do
            do! changeDocument client script (directive.Substring(0, length) + rest) (length + 1)

        let! _ = getProjectContexts client script
        do! Task.Delay 500
        Assert.False(referenced (), "A directive is not resolved while its line is being edited.")

        do! changeDocument client script (directive + "\nlet x = 2") (directive.Length + 2)
        do! waitUntil referenced
    }

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Script projects retry a missing load target after an edit or a save`` (save: bool) =
    task {
        let retryInterval = if save then TimeSpan.FromHours 1. else TimeSpan.Zero
        let! client =
            createLanguageServerWithServices (FSharpWorkspace()) None ignore (fun services ->
                services.AddSingleton({ Common.SyntheticProjectsOptions.RetryInterval = retryInterval }) |> ignore)
        let text = "#load \"Lib.fsx\"\nlet result = Lib.helper 1"
        let script = looseFile ".fsx" text
        let lib = Path.Combine(Path.GetDirectoryName script.LocalPath, "Lib.fsx")
        do! openDocument client script text 1
        do! waitUntil (fun () -> (scriptSnapshot client script).IsSome)

        File.WriteAllText(lib, "let helper x = x + 1")

        if save then
            do! saveDocument client (Uri lib)
        else
            do! changeDocument client script (text + " ") 2

        do! waitUntil (fun () ->
            scriptSnapshot client script
            |> Option.exists (fun snapshot -> snapshot.SourceFiles |> Seq.exists (fun f -> f.FileName = lib)))
    }