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
open TestFramework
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

[<Fact>]
let ``Cancellable disposes a resource whose acquisition cancels`` () =
    let disposed = Collections.Generic.List<string>()

    let resource name =
        { new IDisposable with
            member _.Dispose() = disposed.Add name
        }

    let check (cancellation: CancellationTokenSource) computation =
        disposed.Clear()

        match Cancellable.run cancellation.Token computation with
        | ValueOrCancelled.Cancelled _ -> ()
        | ValueOrCancelled.Value _ -> Assert.Fail("The computation did not observe cancellation.")

        Assert.Equal<string>([ "inner"; "outer" ], disposed)

    use afterUse = new CancellationTokenSource()

    check
        afterUse
        (cancellable {
            use _ = resource "outer"

            use _ =
                afterUse.Cancel()
                resource "inner"

            return ()
        })

    use afterBind = new CancellationTokenSource()

    check
        afterBind
        (cancellable {
            use _ = resource "outer"
            let! _ = Cancellable.token ()

            use _ =
                afterBind.Cancel()
                resource "inner"

            return ()
        })
#endif

[<Theory>]
[<InlineData("--parallelcompilation-")>]
[<InlineData("--parallelcompilation+")>]
let ``Compile stops when cancelled during type checking`` mode =
    let dir = createTemporaryDirectory ()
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

[<Theory>]
[<InlineData("--parallelcompilation-", true)>]
[<InlineData("--parallelcompilation+", true)>]
[<InlineData("--parallelcompilation-", false)>]
[<InlineData("--parallelcompilation+", false)>]
let ``Compile stops when cancelled after type checking`` mode atEndOfTypeChecking =
    let dir = createTemporaryDirectory ()
    let moduleName = $"Input{Guid.NewGuid():N}"
    let source = Path.Combine(dir.FullName, $"{moduleName}.fs")
    let output = Path.Combine(dir.FullName, "Project.dll")
    let xmlDoc = Path.ChangeExtension(output, ".xml")

    try
        File.WriteAllText(source, $"module {moduleName}\nlet value = 42")

        let args =
            [|
                yield "fsc.exe"
                yield mode
                yield!
                    mkProjectCommandLineArgsSilent (output, [| source |])
                    |> Array.filter (fun arg -> not (arg.StartsWith("--doc:", StringComparison.Ordinal)))
                yield $"--doc:{xmlDoc}"
            |]

        use cancellation = new CancellationTokenSource()
        use listener = new ActivityListener()

        let tagIs name value (activity: Activity) =
            String.Equals(activity.GetTagItem(name) :?> string, value, StringComparison.Ordinal)

        let cancelOn (isTarget: Activity -> bool) =
            Action<Activity>(fun activity -> if isTarget activity then cancellation.Cancel())

        listener.ShouldListenTo <- Func<_, _>(fun activitySource -> activitySource.Name = "fsc")
        listener.Sample <- SampleActivity<ActivityContext>(fun _ -> ActivitySamplingResult.AllData)

        if atEndOfTypeChecking then
            listener.ActivityStopped <-
                cancelOn (fun activity ->
                    activity.OperationName = "fsc.TypeCheck" && tagIs "project" output activity)
        else
            listener.ActivityStarted <- cancelOn (tagIs "QualifiedNameOfFile" moduleName)

        ActivitySource.AddActivityListener listener

        let compile = Async.StartAsTask(FSharpChecker.Create().Compile args, cancellationToken = cancellation.Token)

        let completed =
            Task.WhenAny(compile :> Task, Task.Delay(TimeSpan.FromSeconds 30.0)).GetAwaiter().GetResult()

        Assert.Same(compile, completed)
        Assert.True(cancellation.IsCancellationRequested, "The compilation did not reach the cancellation point.")
        Assert.Equal(TaskStatus.Canceled, compile.Status)

        if atEndOfTypeChecking then
            Assert.False(File.Exists output)

        Assert.Equal(not atEndOfTypeChecking, File.Exists xmlDoc)
    finally
        dir.Delete(true)
