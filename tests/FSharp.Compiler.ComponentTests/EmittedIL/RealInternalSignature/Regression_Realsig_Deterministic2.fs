// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL.RealInternalSignature

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

/// Regression coverage for the `.opencode\realsig-deterministic2` bug report:
/// compiling f1.fs .. f80.fs (80 independent files, each shaped like
/// Deterministic2.fs) with `--deterministic --realsig+ --optimize+` produced IL
/// that differed on each of 4 builds, with 15-39 ILVerify errors per build
/// (main: identical and clean). The hypothesis for the flakiness is a
/// thread-safety issue in the compiler.
///
/// The race requires several files in a single fsc invocation (parallel file
/// type-checking): single-file builds never reproduce it, while even a two-file
/// build reproduces it on every build. The test below assembles the bug-report
/// shape as 80 files (f1.fs = Deterministic2.fs on disk, f2.fs..f80.fs generated
/// below), builds 4 times with the bug-report flags, and ILVerifies every build,
/// so the bad IL fails the test on the spot instead of being waved through.
module Regression_Realsig_Deterministic2 =

    /// The bug-report file shape, parameterized per file (module Fi / type Ci).
    /// Plain concatenation on purpose - the multi-line sprintf template version
    /// mis-parses (offside rule interacts badly with triple-quoted format strings).
    let private fileText (i: int) =
        let n = string i
        "module F" + n + "\n"
        + "type C" + n + "<'T, 'U>(x: 'T, u: 'U) =\n"
        + "    member private _.X = x\n"
        + "    member this.M() =\n"
        + "        let pair (k: int) = (k, this.X, u)\n"
        + "        let rec loop n acc = if n = 0 then acc else loop (n - 1) (pair n :: acc)\n"
        + "        [1;2] |> List.map pair |> List.length |> fun l -> l + List.length (loop 3 [])\n"

    /// What: the bug-report repro (f1.fs..f80.fs), built 4 times with
    /// `--deterministic --realsig+ --optimize+`; every build must compile cleanly
    /// and ILVerify cleanly.
    /// Why: the bug report says the IL differed on each of 4 builds, with 15-39
    /// ILVerify errors per build (hypothesis: thread safety). Verifying all 4
    /// builds catches the bad IL; --deterministic makes the builds identical by
    /// construction once the bug is fixed.
    /// Breaks if: the non-determinism is back - some build emits IL that fails
    /// verification.
    [<Theory; FileInlineData("Deterministic2.fs")>]
    let ``Deterministic2_fs`` compilation =
        let file1 = compilation |> getCompilation
        let generated =
            [ 2 .. 80 ]
            |> List.map (fun i -> SourceCodeFileKind.Fs({ FileName = "f" + string i + ".fs"; SourceText = Some (fileText i) }))
        [ 1 .. 4 ]
        |> List.map (fun _ ->
            file1
            |> withAdditionalSourceFiles generated
            |> withOptions [ "--deterministic" ]
            |> withRealInternalSignature true
            |> withOptimization true
            |> asExe
            |> ignoreWarnings
            |> compile)
        |> List.iter (fun result ->
            result
            |> shouldSucceed
            |> verifyPEFileWithSystemDlls
            |> shouldSucceed
            |> ignore)
