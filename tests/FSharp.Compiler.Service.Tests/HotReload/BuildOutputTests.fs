namespace FSharp.Compiler.Service.Tests.HotReload

open System
open System.IO
open System.Threading
open System.Threading.Tasks
open Xunit

open FSharp.Compiler.Diagnostics
open FSharp.Compiler.HotReload
open FSharp.Compiler.HotReloadBaseline
open FSharp.Compiler.Service.Tests.Common

/// Reads of real build output on disk, as a hot reload session reads it after each build.
module BuildOutputTests =

    let private withDirectory test =
        let directory =
            Path.Combine(Path.GetTempPath(), "fcs-hotreload-build-output", Guid.NewGuid().ToString("N"))

        Directory.CreateDirectory directory |> ignore

        try
            test directory
        finally
            Directory.Delete(directory, true)

    /// Compiles a library with a portable PDB, and returns the path of the assembly.
    let private build directory (answer: int) =
        Directory.CreateDirectory directory |> ignore
        let sourcePath = Path.Combine(directory, "Library.fs")
        File.WriteAllText(sourcePath, $"module Library\nlet answer = %d{answer}\n")
        let outputPath = Path.Combine(directory, "Library.dll")

        let args =
            [|
                "fsc.exe"
                yield!
                    mkProjectCommandLineArgsSilent (outputPath, [| sourcePath |])
                    |> Array.filter (fun arg -> not (arg.StartsWith("--doc:", StringComparison.Ordinal)))
                "--debug:portable"
            |]

        let diagnostics, exn = checker.Compile args |> Async.RunSynchronouslyImmediate
        Assert.True(exn.IsNone, $"The compiler threw: %A{exn}")
        Assert.Empty(diagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error))
        outputPath

    let private read outputPath =
        BuildOutput.read outputPath |> Async.RunSynchronouslyImmediate

    let private readContents outputPath =
        match read outputPath with
        | Ok contents -> contents
        | Error error -> failwith $"The read of '{outputPath}' failed: %A{error}"

    /// Holds a file open the way a build that is writing it does.
    let private holdOpen path =
        new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)

    [<Fact>]
    let ``A path that has no assembly while the read waits is missing`` () =
        withDirectory (fun directory ->
            Assert.Equal(Error BuildOutput.ReadError.Missing, read (Path.Combine(directory, "Library.dll"))))

    [<Fact>]
    let ``An assembly that a build writes while the read waits is read once it is stable`` () =
        withDirectory (fun directory ->
            let outputPath = Path.Combine(directory, "Library.dll")
            let pending = BuildOutput.read outputPath |> Async.StartAsTask

            Thread.Sleep 150
            Assert.False(pending.IsCompleted, "The read did not wait for the assembly.")

            File.WriteAllBytes(outputPath, [| 1uy; 2uy; 3uy |])
            Assert.True(pending.Wait(TimeSpan.FromSeconds 3.0), "The read did not see the written assembly.")

            match pending.Result with
            | Ok contents ->
                Assert.Equal<byte>([| 1uy; 2uy; 3uy |], contents.Image)
                Assert.True(contents.Pdb.IsNone)
            | Error error -> failwith $"The read failed: %A{error}")

    [<Fact>]
    let ``An assembly that a clean and rebuild keep replacing is unstable`` () =
        withDirectory (fun directory ->
            let outputPath = Path.Combine(directory, "Library.dll")
            File.WriteAllBytes(outputPath, [| 0uy |])
            use stop = new ManualResetEventSlim false

            // Each pass deletes the assembly, or writes a longer one, so no two looks see the same file.
            let rebuild =
                Thread(fun () ->
                    let mutable length = 1

                    while not (stop.Wait 5) do
                        length <- length + 1

                        if length % 2 = 0 then
                            File.Delete outputPath
                        else
                            File.WriteAllBytes(outputPath, Array.zeroCreate length))

            rebuild.Start()

            let result =
                try
                    read outputPath
                finally
                    stop.Set()
                    rebuild.Join()

            match result with
            | Error BuildOutput.ReadError.Unstable -> ()
            | other -> failwith $"Expected an unstable output, got %A{other}")

    [<Fact>]
    let ``The assembly and the PDB of one build are read together`` () =
        withDirectory (fun directory ->
            let outputPath = build directory 42
            let contents = readContents outputPath

            Assert.Equal<byte>(File.ReadAllBytes outputPath, contents.Image)
            Assert.Equal<byte>(File.ReadAllBytes(Path.ChangeExtension(outputPath, ".pdb")), contents.Pdb.Value)
            Assert.True((readFromAssemblyAndPdbBytes contents.Image contents.Pdb).PortablePdb.IsSome))

    [<Fact>]
    let ``The PDB of an earlier build is left out`` () =
        withDirectory (fun directory ->
            let earlier = build (Path.Combine(directory, "earlier")) 41
            let outputPath = build (Path.Combine(directory, "current")) 42
            File.Copy(Path.ChangeExtension(earlier, ".pdb"), Path.ChangeExtension(outputPath, ".pdb"), true)

            let contents = readContents outputPath

            Assert.Equal<byte>(File.ReadAllBytes outputPath, contents.Image)
            Assert.True(contents.Pdb.IsNone)
            Assert.True((readFromAssemblyAndPdbBytes contents.Image contents.Pdb).PortablePdb.IsNone))

    [<Theory>]
    [<InlineData "missing">]
    [<InlineData "held open by a writer">]
    [<InlineData "a directory">]
    let ``The assembly is read without debug data when its PDB cannot be read`` (pdbState: string) =
        withDirectory (fun directory ->
            let outputPath = build directory 42
            let pdbPath = Path.ChangeExtension(outputPath, ".pdb")
            let pdb = File.ReadAllBytes pdbPath
            File.Delete pdbPath

            use _ =
                match pdbState with
                | "missing" -> { new IDisposable with member _.Dispose() = () }
                | "held open by a writer" ->
                    File.WriteAllBytes(pdbPath, pdb)
                    holdOpen pdbPath :> IDisposable
                | _ ->
                    Directory.CreateDirectory pdbPath |> ignore
                    { new IDisposable with member _.Dispose() = () }

            let contents = readContents outputPath

            Assert.Equal<byte>(File.ReadAllBytes outputPath, contents.Image)
            Assert.True(contents.Pdb.IsNone))

    [<Fact>]
    let ``No PDB that a build has not finished writing is used`` () =
        withDirectory (fun directory ->
            let outputPath = build directory 42
            let pdbPath = Path.ChangeExtension(outputPath, ".pdb")
            let pdb = File.ReadAllBytes pdbPath
            File.WriteAllBytes(pdbPath, pdb[.. pdb.Length / 2])

            Assert.True((readContents outputPath).Pdb.IsNone))

    [<Fact>]
    let ``An assembly that a writer holds open is unreadable`` () =
        withDirectory (fun directory ->
            let outputPath = Path.Combine(directory, "Library.dll")
            File.WriteAllBytes(outputPath, [| 1uy; 2uy; 3uy |])
            use _ = holdOpen outputPath

            Assert.Equal(Error BuildOutput.ReadError.Unreadable, read outputPath))

    [<Fact>]
    let ``A read that waits for the assembly stops when the request is cancelled`` () =
        withDirectory (fun directory ->
            use cancellation = new CancellationTokenSource()

            let pending =
                Async.StartImmediateAsTask(
                    BuildOutput.read (Path.Combine(directory, "Library.dll")),
                    cancellationToken = cancellation.Token
                )

            cancellation.Cancel()

            let completed =
                Task.WhenAny(pending :> Task, Task.Delay(TimeSpan.FromSeconds 1.0)).GetAwaiter().GetResult()

            Assert.Same(pending, completed)
            Assert.ThrowsAny<OperationCanceledException>(fun () -> pending.GetAwaiter().GetResult() |> ignore) |> ignore)
