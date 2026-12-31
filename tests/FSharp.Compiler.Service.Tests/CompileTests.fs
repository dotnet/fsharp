// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.CompileTests

open System
open System.Diagnostics
open System.IO
open System.Threading
open System.Threading.Tasks
#if DEBUG
open Internal.Utilities.Library
#endif
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Service.Tests.Common
open Xunit

#if DEBUG
// The Release service does not export the internal builder's inline bodies.
[<Fact>]
let ``Cancellable runs cleanup on cancellation`` () =
    use cancellation = new CancellationTokenSource()
    let mutable disposed = false
    let mutable finalized = false

    let computation =
        cancellable {
            try
                use _ =
                    { new IDisposable with
                        member _.Dispose() = disposed <- true
                    }

                cancellation.Cancel()
                let! _ = Cancellable.token ()
                return ()
            finally
                finalized <- true
        }

    match Cancellable.run cancellation.Token computation with
    | ValueOrCancelled.Cancelled _ -> ()
    | ValueOrCancelled.Value _ -> Assert.Fail("The computation did not observe cancellation.")

    Assert.True(disposed)
    Assert.True(finalized)
#endif

[<Theory>]
[<InlineData("--parallelcompilation-")>]
[<InlineData("--parallelcompilation+")>]
let ``Compile stops when cancelled during type checking`` mode =
    let dir = Directory.CreateTempSubdirectory("fcs-compile-")
    let source = Path.Combine(dir.FullName, "Input.fs")
    let output = Path.Combine(dir.FullName, "Project.dll")

    try
        File.WriteAllText(source, "module Input\nlet value = 42")

        let args =
            [|
                yield "fsc.exe"
                yield mode
                yield! mkProjectCommandLineArgsSilent (output, [| source |])
            |]

        let timeout = TimeSpan.FromSeconds 30.0
        use cancellation = new CancellationTokenSource()
        use started = new ManualResetEventSlim()
        use resume = new ManualResetEventSlim()
        use stopped = new ManualResetEventSlim()
        use listener = new ActivityListener()

        let isInputCheck (activity: Activity) =
            activity.OperationName = "CheckDeclarations.CheckOneImplFile"
            && String.Equals(activity.GetTagItem("fileName") :?> string, source, StringComparison.Ordinal)

        listener.ShouldListenTo <- Func<_, _>(fun activitySource -> activitySource.Name = "fsc")
        listener.Sample <- SampleActivity<ActivityContext>(fun _ -> ActivitySamplingResult.AllData)

        listener.ActivityStarted <-
            Action<_>(fun activity ->
                if isInputCheck activity then
                    started.Set()
                    resume.Wait timeout |> ignore)

        listener.ActivityStopped <- Action<_>(fun activity -> if isInputCheck activity then stopped.Set())
        ActivitySource.AddActivityListener listener

        let compile = Async.StartAsTask(FSharpChecker.Create().Compile args, cancellationToken = cancellation.Token)

        let completedWhileChecking =
            try
                Assert.True(started.Wait timeout, "Compilation did not reach type checking.")
                cancellation.Cancel()
                let completed = Task.WhenAny(compile :> Task, Task.Delay(500)).GetAwaiter().GetResult()
                obj.ReferenceEquals(completed, compile)
            finally
                resume.Set()

        let completed = Task.WhenAny(compile :> Task, Task.Delay(timeout)).GetAwaiter().GetResult()
        Assert.Same(compile, completed)
        Assert.True(stopped.Wait timeout, "Type checking did not stop.")
        Assert.False(completedWhileChecking, "The compile call completed while type checking was still running.")
        Assert.Equal(TaskStatus.Canceled, compile.Status)
        Assert.False(File.Exists output)
    finally
        dir.Delete(true)
