// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL.RealInternalSignature

open System
open System.IO
open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module RealInternalSignatureFsiRegistryLeak =

    // Regression test for the --realsig+ re-hosting registry leaking across FSI compilation units.
    //
    // Mechanism: type checking records, in a registry attached to TcGlobals, the typars of the class
    // that owns a re-hosted closure (so TLR can subtract them from the closure's required typars).
    // The registry is matched by (Name, Range) and is session-scoped: it accumulates across
    // submissions in a single FSI session. If a later submission declares a typar with the same
    // (name, source-range) as a typar registered by an earlier submission, the TLR reqdTypars filter
    // (InnerLambdasToTopLevelFuncs packEnv) wrongly strips the later typar from the re-hosted
    // closure's generic parameters, emitting an out-of-range generic-parameter token and producing
    // an InvalidProgramException at first call.
    //
    // The repro uses #load of the same file name "a.fsx" twice (with different contents), so the
    // (Name, Range) of the typars collide. With --realsig- the registry is never written, so the
    // call succeeds; with --realsig+ and the leak present, the call to A.D("d").M(2.0) fails.

    let scriptDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))

    let reproScriptPath = System.IO.Path.Combine(scriptDir, "realsig_repro.fsx")
    let reproAPath = System.IO.Path.Combine(scriptDir, "a.fsx")

    let writeReproScript () =
        let sb = System.Text.StringBuilder()
        sb.AppendLine("open System.IO") |> ignore
        sb.AppendLine("") |> ignore
        sb.AppendLine("let writeScriptFile (script: string) =") |> ignore
        sb.AppendLine($"    File.WriteAllText(@\"{reproAPath}\", script)") |> ignore
        sb.AppendLine("") |> ignore
        sb.AppendLine("let a1 = \"\"\"// a.fsx, version 1") |> ignore
        sb.AppendLine("[<Sealed>]") |> ignore
        sb.AppendLine("type Container<'V>(x: 'V) =") |> ignore
        sb.AppendLine("    member _.M() =") |> ignore
        sb.AppendLine("        let rec go n = if n = 0 then [] else (n, x) :: go (n - 1)") |> ignore
        sb.AppendLine("        go 2") |> ignore
        sb.AppendLine("\"\"\"") |> ignore
        sb.AppendLine("") |> ignore
        sb.AppendLine("let a2 = \"\"\"// a.fsx, version 2 (method 'V at the same line/column)") |> ignore
        sb.AppendLine("type D<'T>(x: 'T) =") |> ignore
        sb.AppendLine("    member _.M<'V>(v: 'V) =") |> ignore
        sb.AppendLine("        let rec go n = if n = 0 then [] else (n, x, v) :: go (n - 1)") |> ignore
        sb.AppendLine("        go 2") |> ignore
        sb.AppendLine("\"\"\"") |> ignore
        sb.AppendLine(";;") |> ignore
        sb.AppendLine("") |> ignore
        sb.AppendLine("// Load a.fsx V1") |> ignore
        sb.AppendLine("writeScriptFile a1;;") |> ignore
        sb.AppendLine($"#load  @\"{reproAPath}\";;") |> ignore
        sb.AppendLine("") |> ignore
        sb.AppendLine("// Load a.fsx V2") |> ignore
        sb.AppendLine("writeScriptFile a2;;") |> ignore
        sb.AppendLine($"#load  @\"{reproAPath}\";;") |> ignore
        sb.AppendLine("A.D(\"d\").M(2.0);;") |> ignore
        sb.AppendLine("printfn \"Finished\"") |> ignore
        System.IO.File.WriteAllText(reproScriptPath, sb.ToString())
        reproScriptPath

    [<Fact>]
    let ``realsig+ re-hosting registry does not leak across FSI submissions`` () =
        Directory.CreateDirectory(scriptDir) |> ignore
        let path = writeReproScript ()
        FsxFromPath path
        |> withOptions ["--realsig+"; "--optimize+"]
        |> runFsi
        |> shouldSucceed
