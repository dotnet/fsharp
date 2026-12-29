module FSharp.Editor.Tests.CancellableTasksTests

open System
open System.Threading
open System.Threading.Tasks

open Xunit

open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks

/// Run takes the dynamic path, as in a build where the compiler does not compile the state machine
type DynamicCancellableTaskBuilder() =
    inherit CancellableTaskBuilderBase()

    member _.Run(code) =
        CancellableTaskBuilder.RunDynamic(code, false)

let dynamicCancellableTask = DynamicCancellableTaskBuilder()

type Builder =
    | Foreground = 0
    | Default = 1
    | Dynamic = 2

/// The same computation for each builder, as a computation expression takes its builder statically
let private computation builder (enter: unit -> int) (suspend: CancellationToken -> Task) : CancellableTask<int> =
    match builder with
    | Builder.Foreground ->
        foregroundCancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            let run = enter ()
            do! suspend ct
            return run
        }
    | Builder.Default ->
        cancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            let run = enter ()
            do! suspend ct
            return run
        }
    | _ ->
        dynamicCancellableTask {
            let! ct = CancellableTask.getCancellationToken ()
            let run = enter ()
            do! suspend ct
            return run
        }

[<Theory>]
[<InlineData(Builder.Foreground)>]
[<InlineData(Builder.Default)>]
[<InlineData(Builder.Dynamic)>]
let ``Each start of a cancellableTask runs its body again`` (builder: Builder) : Task =
    task {
        let mutable runs = 0

        let work =
            computation builder (fun () -> Interlocked.Increment &runs) (fun ct -> Task.Delay(10, ct))

        let! first = work CancellationToken.None
        let! second = work CancellationToken.None

        Assert.Equal<int>([| 1; 2 |], [| first; second |])
    }

[<Theory>]
[<InlineData(Builder.Foreground)>]
[<InlineData(Builder.Default)>]
[<InlineData(Builder.Dynamic)>]
let ``A cancellableTask starts again while an earlier start is suspended`` (builder: Builder) : Task =
    task {
        let mutable runs = 0

        let gate =
            TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

        let work =
            computation builder (fun () -> Interlocked.Increment &runs) (fun _ -> gate.Task)

        // A second start that waits for the first one would block, so open the gate after a while
        use watchdog = new CancellationTokenSource(TimeSpan.FromSeconds 5.0)
        use _ = watchdog.Token.Register(fun () -> gate.TrySetResult() |> ignore)

        let first = work CancellationToken.None
        let second = work CancellationToken.None

        Assert.False(gate.Task.IsCompleted, "The second start waited for the first one")
        gate.TrySetResult() |> ignore

        let! results = Task.WhenAll(first, second)

        Assert.Equal<int>([| 1; 2 |], results)
    }

[<Theory>]
[<InlineData(Builder.Foreground)>]
[<InlineData(Builder.Default)>]
[<InlineData(Builder.Dynamic)>]
let ``A canceled start of a cancellableTask does not cancel the next one`` (builder: Builder) : Task =
    task {
        let work = computation builder (fun () -> 1) (fun ct -> Task.Delay(200, ct))

        use preview = new CancellationTokenSource()
        let canceled = work preview.Token
        preview.Cancel()

        let! _ = Assert.ThrowsAnyAsync<OperationCanceledException>(fun () -> canceled :> Task)
        let! applied = work CancellationToken.None

        Assert.Equal(1, applied)
    }
