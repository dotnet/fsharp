module TypeChecks.CompilationTests

open System
open System.IO
open FSharp.Test
open FSharp.Test.Compiler
open Xunit;
open Scenarios

[<Struct>]
type Method =
    | Sequential
    | Graph

let methodOptions (method: Method) =
    match method with
    | Method.Sequential -> ["--parallelcompilation-"]
    | Method.Graph -> ["--test:DumpCheckingGraph"]

let withMethod (method: Method) (cu: CompilationUnit) : CompilationUnit =
    match cu with
    | CompilationUnit.FS cs ->
        FS
            { cs with
                Options = cs.Options @ (methodOptions method)
            }
    | cu -> cu

let compileScenario (scenario: Scenario) (method: Method) =
    let cUnit =
        let files =
            scenario.Files
            |> List.map (fun (f: FileInScenario) -> SourceCodeFileKind.Create(f.FileName, f.Content))

        match files with
        | [] -> failwith "empty files"
        | first :: rest ->
            let f = fsFromString first |> FS
            f |> withAdditionalSourceFiles rest

    let dir = TestFramework.createTemporaryDirectory()

    printfn "Compiling scenario '%s' \nin directory %s" scenario.Name dir.FullName

    cUnit
    |> withName scenario.Name
    |> withOutputDirectory (Some dir)
    |> ignoreWarnings
    |> withOutputType CompileOutput.Library
    |> withOptions scenario.CompilerOptions
    |> withMethod method
    |> compile

let compileAValidScenario (scenario: Scenario) (method: Method) =
    compileScenario scenario method
    |> shouldSucceed
    |> ignore

let scenarios = compilingScenarios |> List.map (fun c -> [| box c |])

/// The dependencies in the graph the compiler writes for `--test:DumpCheckingGraph`.
let dumpedDependencies (result: CompilationResult) =
    Path.ChangeExtension(result.OutputPath.Value, ".graph.md")
    |> File.ReadAllLines
    |> Array.choose (fun line ->
        match line.Trim().Split([| " --> " |], StringSplitOptions.None) with
        | [| file; dependency |] -> Some(int file, int dependency)
        | _ -> None)

[<Theory>]
[<MemberData(nameof scenarios)>]
let ``Compile a valid scenario using graph-based type-checking`` (scenario) =
    let dependencies =
        compileScenario scenario Method.Graph |> shouldSucceed |> dumpedDependencies

    for file in scenario.Files do
        let actualDependencies =
            dependencies
            |> Array.filter (fun (idx, _) -> idx = file.Index)
            |> Array.map snd
            |> set

        Assert.True(
            (file.ExpectedDependencies = actualDependencies),
            $"Dependencies don't match for {Path.GetFileName file.FileName}: {actualDependencies}"
        )

[<Theory>]
[<MemberData(nameof scenarios)>]
let ``Compile a valid scenario using sequential type-checking`` (scenario) =
    compileAValidScenario scenario Method.Sequential

[<Fact>]
let ``Compile misordered scenario using graph-based type-checking fails`` () =
    compileScenario misorderedScenario Method.Graph
    |> shouldFail
    |> withErrorCodes [238; 248]
    |> ignore

[<Fact>]
let ``Compile misordered scenario using sequential type-checking fails`` () =
    compileScenario misorderedScenario Method.Sequential
    |> shouldFail
    |> withErrorCodes [238; 248]
    |> ignore

let private duplicateModuleFiles scenario =
    let dup2 = "Dup2.fs", "module Repro.Dup\nlet b = 2"

    match scenario with
    | "signature" -> [ "Dup.fsi", "module Repro.Dup\nval a: int"; "Dup.fs", "module Repro.Dup\nlet a = 1"; dup2 ]
    | "namespace" -> [ "Ns1.fs", "namespace N\nmodule M =\n    let a = 1"; "Ns2.fs", "namespace N\nmodule M =\n    let b = 2" ]
    | _ -> [ "Dup1.fs", "module Repro.Dup\nlet a = 1"; dup2 ]

let private leafFile scenario i =
    let body =
        match scenario, i with
        | "namespace", _ -> "let v = N.M.a + 1"
        | "leaf type error", 2 -> "let v: string = Repro.Dup.a"
        | "leaf nowarn", 1 -> "#nowarn \"25\"\nlet v = match 1 with 1 -> Repro.Dup.a"
        | _ -> "let v = Repro.Dup.a + 1"

    $"Leaf{i}.fs", $"module Repro.Leaf{i}\n{body}"

let private compileDiagnostics scenario leafCount method =
    let files =
        [ yield! duplicateModuleFiles scenario; for i in 1..leafCount -> leafFile scenario i ]
        |> List.map (fun (name, source) -> SourceCodeFileKind.Create(name, source))

    let result =
        fsFromString files.Head
        |> FS
        |> withAdditionalSourceFiles files.Tail
        |> withOutputType CompileOutput.Library
        |> withOptions [ "--nowarn:75" ]
        |> withMethod method
        |> compile

    result.Output.Diagnostics
    |> List.map (fun d -> d.Error, Path.GetFileName d.NativeRange.FileName, d.Range, d.Message)

[<Theory>]
[<InlineData("duplicate module", 12, "239 248")>]
[<InlineData("duplicate module", 0, "239")>]
[<InlineData("duplicate module", 1, "239 248")>]
[<InlineData("duplicate module", 3, "239 248")>]
[<InlineData("signature", 3, "239 248")>]
[<InlineData("namespace", 3, "248")>]
[<InlineData("leaf type error", 3, "1 239 248")>]
[<InlineData("leaf nowarn", 3, "239 248")>]
let ``Issue 20516 - Finisher diagnostics are reported once in graph-based type-checking`` (scenario: string, leafCount: int, expectedCodes: string) =
    let graph = compileDiagnostics scenario leafCount Method.Graph
    let sequential = compileDiagnostics scenario leafCount Method.Sequential

    Assert.Equal<_ list>(sequential, graph)

    let codes =
        graph
        |> List.map (fun (error, _, _, _) ->
            match error with
            | Error n
            | Warning n
            | Information n
            | Hidden n -> n)
        |> List.sort
        |> List.map string

    Assert.Equal(expectedCodes, String.Join(" ", codes))
