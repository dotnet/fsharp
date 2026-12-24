// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace CompilerOptions.Fsc

open Xunit
open FSharp.Test
open FSharp.Test.Compiler
open System
open System.Diagnostics
open System.IO

open Internal.Utilities

open FSharp.Compiler.AbstractIL.ILPdbWriter
open FSharp.Compiler.Diagnostics

// --times reports through process-wide listeners.
[<Collection(nameof NotThreadSafeResourceCollection)>]
module Times =

    // This test was automatically generated (moved from FSharpQA suite - CompilerOptions/fsc/times)

    [<Theory; FileInlineData("error_01.fs")>]
    let ``times - error_01_fs - --Times`` compilation =
        compilation
        |> getCompilation
        |> asFsx
        |> withOptions ["--Times"]
        |> typecheck
        |> shouldFail
        |> withErrorCode 0243
        |> withDiagnosticMessageMatches "Unrecognized option: '--Times'"
        |> ignore

    // This test was automatically generated (moved from FSharpQA suite - CompilerOptions/fsc/times)

    [<Theory; FileInlineData("error_02.fs")>]
    let ``times - error_02_fs - --times-`` compilation =
        compilation
        |> getCompilation
        |> asFsx
        |> withOptions ["--times-"]
        |> typecheck
        |> shouldFail
        |> withErrorCode 0243
        |> withDiagnosticMessageMatches "Unrecognized option: '--times-'"
        |> ignore

    // This test was automatically generated (moved from FSharpQA suite - CompilerOptions/fsc/times)

    [<Theory; FileInlineData("error_03.fs")>]
    let ``times - error_03_fs - --times+`` compilation =
        compilation
        |> getCompilation
        |> asFsx
        |> withOptions ["--times+"]
        |> typecheck
        |> shouldFail
        |> withErrorCode 0243
        |> withDiagnosticMessageMatches "Unrecognized option: '--times\+'"
        |> ignore

    [<Theory; FileInlineData("error_01.fs")>]
    let ``times - to console`` compilation =
        compilation
        |> getCompilation
        |> asFsx
        |> withBufferWidth 120
        |> withOptions ["--times"]
        |> ignoreWarnings
        |> compile
        |> verifyOutputContains [|
            "Parse inputs"
            "Typecheck"
            "GC0"
            "Duration"|]

    // https://github.com/dotnet/fsharp/issues/16598
    [<Fact>]
    let ``PDB: Sort row covers the sort`` () =
        let meth tok =
            { MethToken = 0x06000000 + tok; MethName = $"m{tok}"; LocalSignatureToken = 0
              Params = [||]; RootScope = None; DebugRange = None; DebugPoints = [||] }
        let methods = [| meth 3; meth 1; meth 2 |]
        let isSorted () = methods |> Array.pairwise |> Array.forall (fun (a, b) -> a.MethToken < b.MethToken)
        let thread = Environment.CurrentManagedThreadId
        let events = ResizeArray()
        let record kind (a: Activity) =
            if Environment.CurrentManagedThreadId = thread then events.Add($"{kind} {a.DisplayName}", isSorted ())
        use listener =
            new ActivityListener(
                ShouldListenTo = (fun s -> s.Name = ActivityNames.ProfiledSourceName),
                Sample = (fun _ -> ActivitySamplingResult.AllData),
                ActivityStarted = record "start",
                ActivityStopped = record "stop")
        ActivitySource.AddActivityListener listener
        let info =
            { EntryPoint = None; Timestamp = 0; ModuleID = Array.zeroCreate 16
              Documents = [||]; Methods = methods; TableRowCounts = Array.zeroCreate 64 }
        using (new Activity.Profiling.PhaseTimer()) (fun timer ->
            generatePortablePdb timer false [] "" HashAlgorithm.Sha256 info PathMap.empty [] Map.empty |> ignore)
        Assert.Equal<string * bool>(
            [ "start PDB: Define 0 documents", false; "stop PDB: Define 0 documents", false
              "start PDB: Sort 3 methods", false; "stop PDB: Sort 3 methods", true
              "start PDB: Create", true; "stop PDB: Create", true ],
            events)

    // https://github.com/dotnet/fsharp/issues/16598
    [<Theory; FileInlineData("error_01.fs")>]
    let ``times - rows name the work they measure`` compilation =
        let result =
            compilation
            |> getCompilation
            |> asFsx
            |> withPortablePdb
            |> withBufferWidth 120
            |> withOptions ["--times"]
            |> ignoreWarnings
            |> compile
            |> withOutputContainsAllInOrderWithRegexPatterns [
                @"\|>*Typecheck\s"; @"\|>*Check assembly attributes\s"; @"\|>*Write Interface File\s"
                @"\|>*Optimizations\s"; @"\|>*Check optimization errors\s"; @"\|>*Encoding OptData\s"
                @"\|>*PDB: Define \d+ documents"; @"\|>*PDB: Sort \d+ methods"; @"\|>*PDB: Create\s" ]
        for oldName in [ "PDB: Sorted"; "PDB: Created"; "Typechecked"; "Ending Optimizations" ] do
            verifyNotInOutput oldName result |> ignore


    [<Theory(Skip="Flaky in CI due to file being locked, disabling for now until file closure is resolved.");>]
    [<FileInlineData("error_01.fs")>]
    let ``times - to csv file`` compilation =
        let tempPath = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString() + ".csv")
        use _ = {new IDisposable with
                     member this.Dispose() = File.Delete(tempPath) }

        compilation
        |> getCompilation
        |> asFsx
        |> withOptions ["--times:"+tempPath]
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> ignore<CompilationResult>

        let csvContents = File.ReadAllLines(tempPath)

        Assert.Contains("Name,StartTime,EndTime,Duration(s),Id,ParentId,RootId",csvContents[0])
        Assert.Contains(csvContents, fun row -> row.Contains("Typecheck"))
        Assert.Contains(csvContents, fun row -> row.Contains("Parse inputs"))
