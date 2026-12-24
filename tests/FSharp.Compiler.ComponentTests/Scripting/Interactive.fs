// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Scripting

open Xunit

open System
open System.IO
open FSharp.Test.Compiler
open FSharp.Test.ScriptHelpers
open FSharp.Compiler.Interactive.Shell
open FSharp.Compiler.Diagnostics
open FSharp.Test.CompilerAssertHelpers

module ``Interactive tests`` =

    [<Fact>]
    let ``Eval object value``() =
        Fsx "1+1"
        |> eval
        |> shouldSucceed
        |> withEvalTypeEquals typeof<int>
        |> withEvalValueEquals 2

    [<Fact>]
    let ``Pretty print void pointer``() =
        Fsx "System.IntPtr.Zero.ToPointer()"
        |> runFsi
        |> shouldSucceed
        |> withStdOutContains "val it: voidptr = 0n"

    [<Fact>]
    let ``EntryPoint attribute in FSI should produce a compiler warning`` () =
        Fsx "[<EntryPoint>] let myFunc _ = 0"
        |> eval
        |> shouldFail
        |> withDiagnostics [
            (Warning 2304, Line 1, Col 3, Line 1, Col 13, "Functions with [<EntryPoint>] are not invoked in FSI. 'myFunc' was not invoked. Execute 'myFunc <args>' in order to invoke 'myFunc' with the appropriate string array of command line arguments.")
        ]

    let private entryPointScript = "printfn \"Hello world\"\n\n[<EntryPoint>]\nlet main _ =\n    printfn \"main ran\"\n    0\n"

    let private scenarioFiles =
        [ "test_args.fsx", "printfn \"%s\" (String.concat \",\" fsi.CommandLineArgs)\n"
          "test_args_d.fsx", "#if X\nprintfn \"X defined\"\n#endif\nprintfn \"%s\" (String.concat \",\" fsi.CommandLineArgs)\n"
          "hello", "#!/usr/bin/env -S dotnet fsi\nprintfn \"Hello, World!\"\n"
          "hello_args", "#!/usr/bin/env -S dotnet fsi\nprintfn \"%s\" (String.concat \",\" fsi.CommandLineArgs)\n"
          "hello.txt", "printfn \"Hello, World!\"\n"
          "s13350.fsx", entryPointScript
          "s13350lib.fsx", entryPointScript
          "s13350main.fsx", "#load \"s13350lib.fsx\"\nprintfn \"after\"\n"
          "nowarn.fsx", "#nowarn \"1104\"\nlet ``@nowarn`` = 1\n"
          "nowarn_off.fsx", "let ``@nowarn`` = 1\n"
          "t13516.fs", "namespace rec FakeNamespaceName\n\nmodule AType =\n\n    type InnerType =\n        member x.AMethod: FakeNamespaceName.AType2 = { AField = \"test\" }\n\ntype AType2 = { AField: string }\n"
          "l13516.fsx", "#load \"t13516.fs\"\nprintfn \"loaded\"\n"
          "--quiet", "printfn \"WRONG\"\n"
          "prelude.fsx", "printfn \"prelude\"\n"
          "options.fsx", "" ]

    let private countOccurrences (text: string) (part: string) =
        (text.Length - text.Replace(part, "").Length) / part.Length

    // FSI runs in the scenario directory, `{d}` in args; a null stdin leaves standard input inherited.
    // stdoutOnce entries are '|'-separated and must each occur exactly once.
    [<Theory>]
    [<InlineData("{d}/test_args.fsx -r -f", null, 0, "test_args.fsx,-r,-f", null, null, null)>]
    [<InlineData("{d}/test_args.fsx -d x -I y", null, 0, "test_args.fsx,-d,x,-I,y", null, null, null)>]
    [<InlineData("-d:X {d}/test_args_d.fsx -r -f", null, 0, "X defined|test_args_d.fsx,-r,-f", null, null, null)>]
    [<InlineData("-d X {d}/test_args_d.fsx -r -f", null, 0, "X defined|test_args_d.fsx,-r,-f", null, null, null)>]
    [<InlineData("--exec {d}/hello", null, 0, "Hello, World!", null, null, null)>]
    [<InlineData("{d}/hello", null, 0, "Hello, World!", null, null, null)>]
    [<InlineData("{d}/hello_args a b", null, 0, "hello_args,a,b", null, null, null)>]
    [<InlineData("--exec {d}/hello.txt", null, 1, null, "Hello, World!", "FS0226", null)>]
    [<InlineData("--quiet test_args.fsx a", null, 0, "test_args.fsx,a", "WRONG", null, null)>]
    [<InlineData("./--quiet", null, 0, "WRONG", null, null, null)>]
    [<InlineData("/load:prelude.fsx -d X test_args_d.fsx -r", null, 0, "prelude|X defined|test_args_d.fsx,-r", null, null, null)>]
    [<InlineData("/use:prelude.fsx -d X test_args_d.fsx -r", "#quit;;\n", 0, "prelude|X defined|test_args_d.fsx,-r", null, null, null)>]
    [<InlineData("@options.fsx -d X test_args_d.fsx -r", null, 0, "X defined|test_args_d.fsx,-r", null, null, null)>]
    [<InlineData("--exec {d}/s13350.fsx", null, 0, "Hello world", "main ran", "FS2304", null)>]
    [<InlineData("--exec {d}/s13350main.fsx", null, 0, "Hello world|after", "main ran", "FS2304", null)>]
    [<InlineData("--exec {d}/nowarn.fsx", null, 0, null, null, null, "FS1104")>]
    [<InlineData("--use:{d}/nowarn.fsx", "#quit;;\n", 0, null, null, null, "FS1104")>]
    [<InlineData("", "#nowarn \"1104\";;\nlet ``@nowarn`` = 1;;\n#quit;;\n", 0, null, null, null, "FS1104")>]
    [<InlineData("--exec {d}/nowarn_off.fsx", null, 0, null, null, "FS1104", null)>]
    [<InlineData("--use:{d}/nowarn_off.fsx", "#quit;;\n", 0, null, null, "FS1104", null)>]
    [<InlineData("", "let ``@nowarn`` = 1;;\n#quit;;\n", 0, null, null, "FS1104", null)>]
    [<InlineData("--warnaserror+", "let ``@x`` = ) 1 2;;\n#quit;;\n", 0, null, null, "FS1104", "FS0003")>]
    [<InlineData("--exec {d}/l13516.fsx", null, 0, "loaded", null, null, "FS0039")>]
    let ``FSI script run scenarios``
        (args: string, stdin: string, exitCode: int, stdoutOnce: string, stdoutNever: string, stderrHas: string, stderrLacks: string) =
        let dir = Path.Combine(Path.GetTempPath(), $"fsi_scenarios_{Guid.NewGuid():N}")
        Directory.CreateDirectory dir |> ignore
        try
            for name, text in scenarioFiles do
                File.WriteAllText(Path.Combine(dir, name), text)

            let args =
                args.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries)
                |> Array.map _.Replace("{d}", dir)
                |> Array.toList

            let result = runFsiProcessIn dir (Option.ofObj stdin) ("--quiet" :: args)

            let output = $"exit={result.ExitCode}\nstdout={result.StdOut}\nstderr={result.StdErr}"
            Assert.True((result.ExitCode = exitCode), output)

            match stdoutOnce with
            | null -> ()
            | parts ->
                for part in parts.Split('|') do
                    Assert.True((countOccurrences result.StdOut part = 1), $"expected '{part}' once in {output}")

            match stdoutNever with
            | null -> ()
            | part -> Assert.False(result.StdOut.Contains(part), output)

            match stderrHas with
            | null -> ()
            | part -> Assert.True(result.StdErr.Contains(part), output)

            match stderrLacks with
            | null -> ()
            | part -> Assert.False((result.StdOut + result.StdErr).Contains(part), output)
        finally
            try Directory.Delete(dir, true) with _ -> ()

    [<Fact>]
    let ``FSI runs an existing root-level script named like an abbreviated option`` () =
        let root = Path.GetPathRoot(Path.GetTempPath())
        let script = Path.Combine(root, "r")

        if File.Exists script then Assert.Skip $"{script} already exists"

        try
            File.WriteAllText(script, "printfn \"%s\" (String.concat \",\" fsi.CommandLineArgs)\n")
        with :? UnauthorizedAccessException | :? IOException ->
            Assert.Skip $"cannot create {script}"

        try
            let result = runFsiProcessIn root None [ "--quiet"; "/r"; "one"; "two" ]
            let output = $"exit={result.ExitCode}\nstdout={result.StdOut}\nstderr={result.StdErr}"
            Assert.True((result.ExitCode = 0), output)
            Assert.Contains("/r,one,two", result.StdOut)
        finally
            File.Delete script

    [<Fact>]
    let ``RunScript preserves quit directives inside multiline strings`` () =
        let _, output, _ =
            global.FSharp.Test.CompilerAssert.RunScriptWithOptionsAndReturnResult
                [||]
                "let text = \"\"\"\n#quit\n\"\"\"\nprintf \"%s\" text"

        Assert.Contains("#quit", output)

    [<Theory>]
    [<InlineData(true, true)>]
    [<InlineData(false, false)>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    let ``Evaluation of multiple sessions should succeed`` (useMultiEmit1, useMultiEmit2) =

    // This test is to check that we can have multiple sessions and that they can access each other

        let AssertCanWeAccessTheOtherSession (session: FSharpScript) (script: string) (moduleName: string) (errorChoice: string) =

            let result: Result<FsiValue option, exn> * FSharpDiagnostic[] =  session.Eval(script)
            let expected =
                [ (Error 39, Line 1, Col 1, Line 1, Col 6, $"The value, namespace, type or module '{moduleName}' is not defined. Maybe you want one of the following:{errorChoice}") ]

            match result with
            | Result.Error _, diagnostics -> Assert.WithDiagnostics(0, diagnostics, expected)
            | _ -> ()

        // Initialize
        let args useMultiEmit : string array = [| if useMultiEmit then "--multiemit+" else "--multiemit-"|]
        use sessionOne = new FSharpScript(additionalArgs = args useMultiEmit1)
        use sessionTwo = new FSharpScript(additionalArgs = args useMultiEmit2)
        use sessionThree = new FSharpScript(additionalArgs = args useMultiEmit2)

        // First session
        sessionOne.Eval("""module Test1 = let test1 obj = sprintf "Execute - Test1.test1 - %A" obj""") |> ignore
        let result1 = sessionOne.Eval("Test1.test1 18") |> getValue
        let value1 = result1.Value
        Assert.Equal(typeof<string>, value1.ReflectionType)
        Assert.Equal("Execute - Test1.test1 - 18", value1.ReflectionValue :?> string)

        // Second session
        sessionTwo.Eval("""module Test2 = let test2 obj = sprintf "Execute - Test2.test2 - %A" obj""") |> ignore
        let result2 = sessionTwo.Eval("""Test2.test2 27""") |> getValue
        let value2 = result2.Value
        Assert.Equal(typeof<string>, value2.ReflectionType)
        Assert.Equal("Execute - Test2.test2 - 27", value2.ReflectionValue :?> string)

        // Can I access the other session
        AssertCanWeAccessTheOtherSession sessionOne "Test2.test2 19" "Test2" "\nTest1\nText"            // Session 1 can't access values from session 2
        AssertCanWeAccessTheOtherSession sessionTwo "Test1.test1 13" "Test1" "\nTest2\nText"            // Session 2 can't access values from session 1

module ``External FSI tests`` =
    [<Fact>]
    let ``Eval object value``() =
        Fsx "1+1"
        |> runFsi
        |> shouldSucceed

    [<Fact>]
    let ``Invalid expression should fail``() =
        Fsx "1+a"
        |> runFsi
        |> shouldFail

    // https://github.com/dotnet/fsharp/issues/12023
    [<FSharp.Test.FactSkipOnSignedBuild>]
    let ``Issue 12023 - FSI can load System.Drawing.Common via nuget reference``() =
        Fsx """
#r "nuget: System.Drawing.Common"
open System.Drawing
printfn "Assembly loaded: %s" (typeof<Color>.Assembly.GetName().Name)
        """
        |> runFsi
        |> shouldSucceed


    [<Fact>]
    let ``Internals visible over a large number of submissions``() =
        let submission =
            let lines = [|
                yield """let internal original_submission = "From the first submission";;""" + Environment.NewLine
                for _ in 1 .. 200 do yield """if original_submission <> "From the first submission" then failwith $"Failed to read an internal at line: {__LINE__}";;""" + Environment.NewLine
                |]
            lines |> Array.fold(fun acc line -> acc + line) ""
        Fsx submission
        |> runFsi
        |> shouldSucceed


module MultiEmit =

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``FSharp record in script`` (useMultiEmit) =

        let args : string array = [| if useMultiEmit then "--multiemit+" else "--multiemit-"|]
        use session = new FSharpScript(additionalArgs=args)

        let scriptIt submission =

            let result, errors = session.Eval(submission)
            Assert.Empty(errors)
            match result with
            | Ok _ -> ()
            | _ -> Assert.True(false, $"Failed in line: {submission}")

        [|
            """type R = { x: int }"""
            """let a = { x = 7 } """
            """if a.x <> 7 then failwith $"1: Failed {a.x} <> 7" """
            """if a.x <> 7 then failwith $"2: Failed {a.x} <> 7" """
            """if a.x <> 7 then failwith $"3: Failed {a.x} <> 7" """
            """if a.x <> 7 then failwith $"4: Failed {a.x} <> 7" """
            """let b = { x = 9 }"""
            """if a.x <> 7 then failwith $"5: Failed {a.x} <> 7" """
            """if b.x <> 9 then failwith $"6: Failed {b.x} <> 9" """
            """let A = {| v = 7.2 |}"""
            """if A.v <> 7.2 then failwith $"7: Failed {A.v} <> 7.2" """
            """let B = {| v = 9.3 |}"""
            """if A.v <> 7.2 then failwith $"8: Failed {A.v} <> 7.2" """
            """if B.v <> 9.3 then failwith $"9: Failed {A.v} <> 9.3" """
        |] |> Seq.iter(fun item -> item |> scriptIt)

    // https://github.com/dotnet/fsharp/issues/12386
    // The bug manifests when the SRTP-constrained inline function is defined in one FSI submission
    // and called in a separate submission. Single-unit compilation works fine.
    // When a type has 2+ specific overloads plus a generic catch-all for operator ($), the SRTP
    // constraint stays unresolved across submissions, causing value restriction (FS0030) or wrong
    // runtime dispatch (NullReferenceException). Works fine within a single submission and in
    // multi-file compiled projects.
    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``Issue 12386 - SRTP trait call resolves correct overload across FSI submissions`` (useMultiEmit) =
        let args: string array = [| if useMultiEmit then "--multiemit+" else "--multiemit-" |]
        use session = new FSharpScript(additionalArgs = args)

        // Submission 1: Define type with overloaded ($) and an inline function using SRTP
        session.Eval(
            """
type A = A with
    static member ($) (A, a: float  ) = 0.0
    static member ($) (A, a: decimal) = 0M
    static member ($) (A, a: 't     ) = 0

let inline call x = ($) A x
"""
        )
        |> ignoreValue

        // Submission 2: Call with float - should resolve to the float overload, not the generic one
        let result = session.Eval("call 42.") |> getValue
        let fsiVal = result.Value
        Assert.Equal(typeof<float>, fsiVal.ReflectionType)
        Assert.Equal(0.0, fsiVal.ReflectionValue :?> float)

        // Submission 3: Call with decimal - should resolve to the decimal overload
        let result2 = session.Eval("call 42M") |> getValue
        let fsiVal2 = result2.Value
        Assert.Equal(typeof<decimal>, fsiVal2.ReflectionType)
        Assert.Equal(0M, fsiVal2.ReflectionValue :?> decimal)

    // Same scenario as Issue 12386 but via compiled cross-project reference (not FSI).
    // This verifies whether the bug is FSI-specific or also affects project references.
    [<Fact>]
    let ``Issue 12386 - SRTP trait call resolves correct overload across project references`` () =
        let lib =
            FSharp
                """
namespace Lib
type A = A with
    static member ($) (A, a: float  ) = 0.0
    static member ($) (A, a: decimal) = 0M
    static member ($) (A, a: 't     ) = 0

module Calls =
    let inline call x = ($) A x
"""
            |> asLibrary

        FSharp
            """
module App
open Lib.Calls

let result = call 42.
if result <> 0.0 then failwithf "Expected 0.0 but got %A" result
"""
        |> withReferences [ lib ]
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Version directive displays version and environment info``() =
        Fsx """
#version;;
()
"""
        |> withOptions ["--nologo"]
        |> runFsi
        |> shouldSucceed
        |> withStdOutContains "F#"
        |> withStdOutContains "Language Version:"
        |> withStdOutContains "FSharp.Core:"
        |> withStdOutContains ".NET:"
        |> withStdOutContains "OS:"
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14216
    [<Fact>]
    let ``Issue 14216 - No multiemit warning FS2303 when using DU in FSI`` () =
        Fsx
            """
type T = U of unit
let x = U()

match x with
| U v -> v
"""
        |> eval
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/14572
    // Verify that the per-submission dynamic assembly emitted by FSI in --multiemit+ mode
    // carries a manifest-level DebuggableAttribute when local optimizations are disabled
    // (i.e. --optimize-), matching the single-emit path in ilreflect.fs, so that the CLR's
    // JIT does not optimize away locals (which would empty Locals/Autos/Watch in VS).
    module DebuggableAttributeManifest =

        let private reflectionHelperScript =
            """
let asm = System.Reflection.Assembly.GetExecutingAssembly()
asm.GetCustomAttributes(typeof<System.Diagnostics.DebuggableAttribute>, false)
|> Array.map (fun a -> int (a :?> System.Diagnostics.DebuggableAttribute).DebuggingFlags)
"""

        let private evalDebuggableFlags (session: FSharpScript) : int[] =
            let result, errors = session.Eval(reflectionHelperScript)
            Assert.Empty(errors)

            match result with
            | Result.Ok(Some v) -> v.ReflectionValue :?> int[]
            | Result.Ok None -> failwith "Expected a value from reflection helper script"
            | Result.Error ex -> raise ex

        let private disableOptimizationsBit =
            int System.Diagnostics.DebuggableAttribute.DebuggingModes.DisableOptimizations

        [<Fact>]
        let ``multi-emit submission with --optimize- has DebuggableAttribute with DisableOptimizations`` () =
            let args: string array = [| "--multiemit+"; "--optimize-" |]
            use session = new FSharpScript(additionalArgs = args)
            let flags = evalDebuggableFlags session

            Assert.NotEmpty(flags)

            Assert.True(
                flags |> Array.exists (fun f -> f &&& disableOptimizationsBit <> 0),
                $"Expected at least one DebuggableAttribute with DisableOptimizations bit set on the FSI submission's manifest, but got DebuggingFlags = %A{flags}"
            )

        [<Fact>]
        let ``multi-emit submission with --optimize+ has no DebuggableAttribute`` () =
            let args: string array = [| "--multiemit+"; "--optimize+" |]
            use session = new FSharpScript(additionalArgs = args)
            let flags = evalDebuggableFlags session

            Assert.Empty(flags)

        [<Fact>]
        let ``multi-emit submission gating follows optimization, not --debug`` () =
            // The gate matches single-emit (ilreflect.fs): it keys off local optimizations being
            // disabled, not off --debug. With optimizations on (the FSI default) --debug+ alone
            // must not attach a DebuggableAttribute, otherwise the semantics would diverge from
            // both the single-emit and batch-compiler reference paths.
            let args: string array = [| "--multiemit+"; "--debug+" |]
            use session = new FSharpScript(additionalArgs = args)
            let flags = evalDebuggableFlags session

            Assert.Empty(flags)

        [<Fact>]
        let ``single-emit submission with --optimize- keeps DebuggableAttribute (regression)`` () =
            // ilreflect.fs's mkDynamicAssemblyAndModule attaches DebuggableAttribute only when
            // local optimizations are disabled. --optimize- gates that codepath, so include it
            // here to make this a faithful regression test of the existing single-emit behavior.
            let args: string array = [| "--multiemit-"; "--optimize-" |]
            use session = new FSharpScript(additionalArgs = args)
            let flags = evalDebuggableFlags session

            Assert.NotEmpty(flags)

            Assert.True(
                flags |> Array.exists (fun f -> f &&& disableOptimizationsBit <> 0),
                $"Expected at least one DebuggableAttribute with DisableOptimizations bit set on the single-emit FSI submission's manifest, but got DebuggingFlags = %A{flags}"
            )

        [<Fact>]
        let ``multi-emit + --optimize- does not duplicate user-declared DebuggableAttribute`` () =
            let args: string array = [| "--multiemit+"; "--optimize-" |]
            use session = new FSharpScript(additionalArgs = args)

            // In --multiemit+ every submission is its own assembly, so the user-declared attribute
            // and the GetExecutingAssembly() inspection must run in the *same* submission to exercise
            // the per-manifest dedup guard. With optimizations disabled the auto-attach would fire,
            // so the guard must keep exactly one DebuggableAttribute when the user already declared one.
            let result, errors =
                session.Eval(
                    """
[<assembly: System.Diagnostics.DebuggableAttribute(System.Diagnostics.DebuggableAttribute.DebuggingModes.Default)>]
do ()

let asm = System.Reflection.Assembly.GetExecutingAssembly()
asm.GetCustomAttributes(typeof<System.Diagnostics.DebuggableAttribute>, false)
|> Array.map (fun a -> int (a :?> System.Diagnostics.DebuggableAttribute).DebuggingFlags)
"""
                )

            Assert.Empty(errors)

            let flags =
                match result with
                | Result.Ok(Some v) -> v.ReflectionValue :?> int[]
                | Result.Ok None -> failwith "Expected a value from reflection helper script"
                | Result.Error ex -> raise ex

            Assert.Equal(1, flags.Length)

    module PortablePdb =

        let private getPrivateField (instance: obj) fieldName ownerName =
            let flags = System.Reflection.BindingFlags.Instance ||| System.Reflection.BindingFlags.NonPublic
            let field = instance.GetType().GetField(fieldName, flags)
            Assert.True(not (isNull field), $"Could not find private field '{fieldName}' on {ownerName}")
            field.GetValue(instance)

        let private assertPdbArtifact debugOption expectPdb =
            let args: string array = [| "--multiemit+"; debugOption |]
            use session = new FSharpScript(additionalArgs = args)

            let dynamicCompiler = getPrivateField session.Fsi "fsiDynamicCompiler" "FsiEvaluationSession"
            let symbolsPath = getPrivateField dynamicCompiler "scriptingSymbolsPath" "FsiDynamicCompiler" :?> string
            let _, errors = session.Eval("let submittedValue = 1")

            Assert.Empty(errors)
            Assert.True(System.IO.Directory.Exists(symbolsPath), $"FSI symbol directory does not exist: {symbolsPath}")

            let pdbFiles = System.IO.Directory.GetFiles(symbolsPath, "*.pdb")

            if expectPdb then
                Assert.NotEmpty(pdbFiles)
            else
                Assert.Empty(pdbFiles)

        [<Fact>]
        let ``multi-emit PDB artifact is absent with --debug-`` () =
            assertPdbArtifact "--debug-" false

        [<Fact>]
        let ``multi-emit PDB artifact is present with --debug+`` () =
            assertPdbArtifact "--debug+" true

    // https://github.com/dotnet/fsharp/issues/14454
    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Issue 14454 - IAsyncDisposable use in task CE`` () =
        Fsx
            """
open System
open System.Threading.Tasks

let asyncDisposable =
    { new IAsyncDisposable with
        member _.DisposeAsync() = ValueTask() }

let t =
    task {
        use d = asyncDisposable
        return ()
    }

t.Wait()
            """
        |> eval
        |> shouldSucceed
