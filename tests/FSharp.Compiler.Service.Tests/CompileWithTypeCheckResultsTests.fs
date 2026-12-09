module FSharp.Compiler.Service.Tests.CompileWithTypeCheckResultsTests

open System
open System.IO
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Symbols
open FSharp.Test.Assert
open Xunit

let private withProject (sources: (string * string) list) (extraArgs: string list) (run: string[] -> string -> unit) =
    let dir = Path.Combine(Path.GetTempPath(), "cwtc-" + Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory dir |> ignore

    try
        let files =
            [ for name, text in sources do
                  let path = Path.Combine(dir, name)
                  File.WriteAllText(path, text)
                  path ]

        let dll = Path.Combine(dir, "out.dll")

        let args =
            [| yield "fsc.exe"
               yield! mkProjectCommandLineArgsSilent (dll, files) |> Array.filter (fun a -> not (a.StartsWith "--doc:"))
               yield! extraArgs |]

        run args dll
    finally
        try Directory.Delete(dir, true) with _ -> ()


let private twoFiles =
    [ "A.fs", "module A\n\nlet inc (x: int) = x + 1\n"
      "B.fs", "module B\n\nlet twice (x: int) = A.inc (A.inc x)\n" ]

[<Theory>]
[<InlineData("--parallelcompilation+")>]
[<InlineData("--parallelcompilation-")>]
let ``CompileWithTypeCheckResults passes the type check results of the compile to the hook`` (parallelFlag: string) =
    withProject twoFiles [ parallelFlag ] (fun args dll ->
        let mutable calls = 0
        let mutable diagnosticsInResults = None
        let mutable implementationFiles = 0
        let mutable moduleNames = []
        let usedSymbols = ResizeArray<string>()
        let checker = FSharpChecker.Create()

        let diagnostics, exn =
            checker.CompileWithTypeCheckResults(args, (fun results ->
                calls <- calls + 1
                diagnosticsInResults <- Some results.Diagnostics
                implementationFiles <- results.AssemblyContents.ImplementationFiles.Length

                moduleNames <-
                    results.AssemblySignature.Entities |> Seq.map (fun e -> e.DisplayName) |> Seq.sort |> List.ofSeq

                for symbolUse in results.GetAllUsesOfAllSymbols() do
                    usedSymbols.Add symbolUse.Symbol.FullName))
            |> Async.RunSynchronouslyImmediate

        exn |> shouldEqual None
        diagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error) |> shouldEqual [||]
        File.Exists dll |> shouldEqual true
        calls |> shouldEqual 1
        diagnosticsInResults |> shouldEqual (Some [||])
        implementationFiles |> shouldEqual 2
        moduleNames |> shouldEqual [ "A"; "B" ]
        usedSymbols |> Seq.filter ((=) "A.inc") |> Seq.length |> shouldEqual 3)

[<Fact>]
let ``CompileWithTypeCheckResults does not call the hook when the type check has errors`` () =
    withProject [ "A.fs", "module A\n\nlet x: int = \"text\"\n" ] [] (fun args dll ->
        let mutable calls = 0
        let checker = FSharpChecker.Create()

        let diagnostics, _ =
            checker.CompileWithTypeCheckResults(args, (fun _ -> calls <- calls + 1))
            |> Async.RunSynchronouslyImmediate

        calls |> shouldEqual 0
        diagnostics |> Array.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error) |> shouldEqual true
        File.Exists dll |> shouldEqual false)

[<Fact>]
let ``CompileWithTypeCheckResults does not leave its hook set for a later Compile`` () =
    withProject twoFiles [] (fun args _ ->
        let mutable calls = 0
        let checker = FSharpChecker.Create()

        checker.CompileWithTypeCheckResults(args, (fun _ -> calls <- calls + 1))
        |> Async.RunSynchronouslyImmediate
        |> ignore

        checker.Compile args |> Async.RunSynchronouslyImmediate |> ignore

        calls |> shouldEqual 1)

[<Fact>]
let ``CompileWithTypeCheckResults produces the same assembly signature as ParseAndCheckProject`` () =
    withProject twoFiles [] (fun args _ ->
        let checker = FSharpChecker.Create(keepAssemblyContents = true)
        let mutable hookValues: string list = []

        let describe (results: FSharpCheckProjectResults) =
            [ for entity in results.AssemblySignature.Entities do
                  for v in entity.MembersFunctionsAndValues -> $"{entity.DisplayName}.{v.DisplayName}: {v.FullType.Format FSharpDisplayContext.Empty}" ]
            |> List.sort

        checker.CompileWithTypeCheckResults(args, (fun results -> hookValues <- describe results))
        |> Async.RunSynchronouslyImmediate
        |> ignore

        let options = checker.GetProjectOptionsFromCommandLineArgs("out.fsproj", args[1..])
        let standalone = checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate

        hookValues.Length |> shouldEqual 2
        hookValues |> shouldEqual (describe standalone))

[<Fact>]
let ``CompileWithTypeCheckResults returns the exception of the hook and does not leave its state set`` () =
    withProject twoFiles [] (fun args _ ->
        let mutable laterCalls = 0
        let checker = FSharpChecker.Create()

        let _, exn =
            checker.CompileWithTypeCheckResults(args, (fun _ -> failwith "hook failed"))
            |> Async.RunSynchronouslyImmediate

        match exn with
        | Some e -> e.Message.Contains "hook failed" |> shouldEqual true
        | None -> failwith "The exception of the hook was not returned."

        checker.Compile args |> Async.RunSynchronouslyImmediate |> ignore
        checker.CompileWithTypeCheckResults(args, (fun _ -> laterCalls <- laterCalls + 1)) |> Async.RunSynchronouslyImmediate |> ignore

        laterCalls |> shouldEqual 1)

[<Fact>]
let ``CompileWithTypeCheckResults does not change the compiled assembly whatever the hook reads`` () =
    withProject twoFiles [ "--optimize+"; "--deterministic+"; "--debug-" ] (fun args dll ->
        let checker = FSharpChecker.Create()
        let mutable optimizedContentsThrew = false

        let _, plainExn = checker.Compile args |> Async.RunSynchronouslyImmediate
        plainExn |> shouldEqual None
        let plain = File.ReadAllBytes dll
        File.Delete dll

        let _, observedExn =
            checker.CompileWithTypeCheckResults(args, (fun results ->
            results.AssemblyContents.ImplementationFiles |> ignore
            results.GetAllUsesOfAllSymbols() |> ignore

            optimizedContentsThrew <-
                try
                    results.GetOptimizedAssemblyContents() |> ignore
                    false
                with :? InvalidOperationException ->
                    true))
            |> Async.RunSynchronouslyImmediate

        observedExn |> shouldEqual None
        optimizedContentsThrew |> shouldEqual true
        File.ReadAllBytes dll |> shouldEqual plain)

[<Fact>]
let ``CompileWithTypeCheckResults does not call the hook for a compile that the hook starts`` () =
    withProject twoFiles [] (fun args _ ->
        let mutable calls = 0
        let mutable childExn = Some(exn "child compile did not run")
        let checker = FSharpChecker.Create()

        checker.CompileWithTypeCheckResults(args, (fun _ ->
            calls <- calls + 1
            childExn <- checker.Compile args |> Async.RunSynchronouslyImmediate |> snd))
        |> Async.RunSynchronouslyImmediate
        |> ignore

        childExn |> shouldEqual None
        calls |> shouldEqual 1)

[<Fact>]
let ``CompileWithTypeCheckResults does not call the hook for a compile that starts after it returned`` () =
    withProject twoFiles [] (fun args _ ->
        let mutable calls = 0
        let started = new System.Threading.ManualResetEventSlim(false)
        let release = new System.Threading.ManualResetEventSlim(false)
        let checker = FSharpChecker.Create()
        let mutable child: System.Threading.Tasks.Task<exn option> = null

        checker.CompileWithTypeCheckResults(args, (fun _ ->
            calls <- calls + 1

            child <-
                System.Threading.Tasks.Task.Run(fun () ->
                    started.Set()
                    release.Wait(TimeSpan.FromSeconds 60.0) |> shouldEqual true
                    checker.Compile args |> Async.RunSynchronouslyImmediate |> snd)))
        |> Async.RunSynchronouslyImmediate
        |> ignore

        started.Wait(TimeSpan.FromSeconds 60.0) |> shouldEqual true
        release.Set()
        child.Wait(TimeSpan.FromSeconds 120.0) |> shouldEqual true
        child.Result |> shouldEqual None

        calls |> shouldEqual 1)