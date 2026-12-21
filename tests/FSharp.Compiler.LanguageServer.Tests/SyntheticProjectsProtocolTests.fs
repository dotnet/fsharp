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

let private looseFile extension (content: string) =
    let path = Path.Combine(TestFramework.createTemporaryDirectory().FullName, "Loose" + extension)
    File.WriteAllText(path, content)
    Uri path

let private scriptSnapshot (client: TestRpcClient) file =
    match client.Workspace.Query.GetProjectSnapshotsForFile file with
    | [| snapshot |] -> Some snapshot
    | _ -> None

/// The number of projects containing the file, once the server has processed earlier notifications.
let private projectCount (client: TestRpcClient) file =
    task {
        let! _ = getProjectContexts client file
        return client.Workspace.Query.GetProjectSnapshotsForFile(file).Length
    }

let private tokenTypeAt (client: TestRpcClient) file line character =
    task {
        let! tokens = pullSemanticTokensFull client file
        return decodeSemanticTokens (getSemanticTokensLegend client) tokens.Data |> findTokenAtPosition line character |> Option.map _.TokenType
    }

let private waitForTokenType client file line character expected =
    waitUntilAsync (fun () ->
        task {
            let! tokenType = tokenTypeAt client file line character
            return tokenType = Some expected
        })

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

        if enabled then
            do! waitUntil (fun () -> (scriptSnapshot client file).IsSome)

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
        do! waitUntil (fun () -> (scriptSnapshot client script).IsSome)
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
        do! waitUntil (fun () -> (scriptSnapshot client file).IsSome)

        client.Workspace.Projects.AddOrUpdate(ProjectConfig.Empty(name = "Registered"), [ file.LocalPath ]) |> ignore
        let! contexts = getProjectContexts client file
        Assert.Equal("Registered", (Assert.Single contexts.ProjectContexts).Label)
        Assert.Single(client.Workspace.Query.GetProjectSnapshotsForFile file) |> ignore

        let other = looseFile ".fs" cleanCode
        do! openDocument client other cleanCode 1
        do! waitUntil (fun () -> (scriptSnapshot client other).IsSome)
        do! closeDocument client other
        let! count = projectCount client other
        Assert.Equal(0, count)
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
            scriptSnapshot client script
            |> Option.exists (fun snapshot ->
                let options = snapshot.OtherOptions
                expected = (List.contains "--langversion:preview" options, List.contains "--targetprofile:mscorlib" options))

        do! waitUntil (fun () -> hasOptions (true, false))
        settings.Update(fun _ -> { PreviewEnabled = false; AssumeDotNetFramework = true })
        do! waitUntil (fun () -> hasOptions (false, true))
    }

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

[<Fact>]
let ``Pressing Enter at the end of a line doesn't hold the directive below it`` () =
    task {
        let! client = initializeLanguageServer None
        let text = "let a = 1\n#load \"Lib.fsx\"\nlet r = Lib.helper 1"
        let script = looseFile ".fsx" text
        let lib = Path.Combine(Path.GetDirectoryName script.LocalPath, "Lib.fsx")
        File.WriteAllText(lib, "let helper x = x + 1")
        do! openDocument client script "let a = 1\nlet r = Lib.helper 1" 1
        do! waitUntil (fun () -> (scriptSnapshot client script).IsSome)

        // Type the directive on its own line, then press Enter at the end of the line above it.
        do! changeDocument client script text 2
        do! changeDocument client script "let a = 1\n\n#load \"Lib.fsx\"\nlet r = Lib.helper 1" 3

        do! waitUntil (fun () ->
            scriptSnapshot client script
            |> Option.exists (fun snapshot -> snapshot.SourceFiles |> Seq.exists (fun f -> f.FileName = lib)))
    }

[<Fact>]
let ``Loose files are checked against .NET`` () =
    task {
        let! client = initializeLanguageServer None
        let content = "module M\nlet d = System.DateOnly.MinValue"
        let file = looseFile ".fs" content
        do! openDocument client file content 1
        do! waitUntil (fun () -> (scriptSnapshot client file).IsSome)
        let! report = pullDiagnostics client file
        Assert.Empty(report.Items)
    }