// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.IncrementalBuilderRaceTests

open System
open System.IO
open System.Collections.Concurrent
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open FSharp.Compiler.Service.Tests.Common
open FSharp.Test.Assert
open Xunit

[<Fact>]
let ``Concurrent requests after a file change type check each file once`` () =
    // A private checker because we subscribe to FileChecked. The incremental builder is what is under test.
    let checker = FSharpChecker.Create(useTransparentCompiler = false)

    let dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    Directory.CreateDirectory dir |> ignore

    try
        let fileNames = [| for i in 1 .. 5 -> Path.Combine(dir, $"File{i}.fs") |]
        fileNames |> Array.iteri (fun i fileName -> File.WriteAllText(fileName, $"module File{i + 1}\nlet x = 1\n"))

        let dllName = Path.Combine(dir, "Project.dll")
        let projFileName = Path.Combine(dir, "Project.fsproj")
        let args = mkProjectCommandLineArgs (dllName, fileNames)
        let options = { checker.GetProjectOptionsFromCommandLineArgs(projFileName, args) with SourceFiles = fileNames }

        let checkCounts = ConcurrentDictionary<string, int>()
        checker.FileChecked.Add(fun (fileName, _) -> checkCounts.AddOrUpdate(fileName, 1, (fun _ n -> n + 1)) |> ignore)

        let checkedFiles () =
            checkCounts |> Seq.map (fun kv -> Path.GetFileName kv.Key, kv.Value) |> Seq.sortBy fst |> List.ofSeq

        checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate |> ignore
        checkedFiles () |> shouldEqual [ for i in 1 .. 5 -> $"File{i}.fs", 1 ]

        // Invalidate the whole chain by touching the first file, then hit the builder with many concurrent requests.
        // Each of them used to re-stamp the files from the same stale snapshot and build its own chain of bound models.
        checkCounts.Clear()
        File.SetLastWriteTimeUtc(fileNames[0], DateTime.UtcNow.AddSeconds 2.0)

        Seq.init 50 (fun _ -> checker.ParseAndCheckProject options |> Async.Ignore)
        |> Async.Parallel
        |> Async.RunSynchronouslyImmediate
        |> ignore

        checkedFiles () |> shouldEqual [ for i in 1 .. 5 -> $"File{i}.fs", 1 ]
    finally
        try Directory.Delete(dir, true) with _ -> ()

[<Fact>]
let ``Parse results the caller retains are served from the cache after a collection`` () =
    let checker = FSharpChecker.Create(useTransparentCompiler = false)

    // One file more than the cache holds strongly, so the oldest entry is only reachable through its result.
    let fileNames =
        [| for i in 1 .. EnvMisc.parseFileCacheSize + 1 -> Path.GetFullPath $"CacheProbe{i}.fs" |]

    let options = { FSharpParsingOptions.Default with SourceFiles = fileNames }
    let sourceText = SourceText.ofString "module CacheProbe\nlet value = 1\n"

    let parse fileName =
        checker.ParseFile(fileName, sourceText, options, cache = true) |> Async.RunSynchronouslyImmediate

    let retained = fileNames |> Array.map parse

    GC.Collect()
    GC.WaitForPendingFinalizers()
    GC.Collect()

    Object.ReferenceEquals(retained[0], parse fileNames[0]) |> shouldBeTrue
    GC.KeepAlive retained

#nowarn "57" // NotifyFileChanged is experimental

[<Fact>]
let ``Background check results pair the parse tree and the check of the same file version`` () =
    let checker = FSharpChecker.Create(useTransparentCompiler = false)
    let options = createProjectOptions [ "module M\nlet a = 1" ] []
    let file = options.SourceFiles[0]

    let names () =
        let parseResults, checkResults =
            checker.GetBackgroundCheckResultsForFileInProject(file, options) |> Async.RunSynchronouslyImmediate

        let parsed =
            match parseResults.ParseTree with
            | ParsedInput.ImplFile(ParsedImplFileInput(contents = [ SynModuleOrNamespace(decls = [ SynModuleDecl.Let(bindings = [ SynBinding(headPat = SynPat.Named(ident = SynIdent(id, _))) ]) ]) ])) ->
                id.idText
            | _ -> "?"

        parsed, checkResults.PartialAssemblySignature.Entities[0].MembersFunctionsAndValues[0].DisplayName

    // The file changes while the request is checking it; the request must not pair the new parse tree with the old check.
    let mutable edited = false

    checker.FileChecked.Add(fun _ ->
        if not edited then
            edited <- true
            File.WriteAllText(file, "module M\nlet b = 1")
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds 2.0)
            checker.NotifyFileChanged(file, options) |> Async.RunSynchronouslyImmediate)

    names () |> shouldEqual ("a", "a")
    edited |> shouldBeTrue
    names () |> shouldEqual ("b", "b")

    // The file changes on disk without a notification; the next request must not pair the old parse tree with the new check.
    File.WriteAllText(file, "module M\nlet c = 1")
    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds 4.0)
    names () |> shouldEqual ("c", "c")
