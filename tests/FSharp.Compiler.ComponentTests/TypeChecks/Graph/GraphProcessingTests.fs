module TypeChecks.GraphProcessingTests

open System
open System.Threading
open System.Threading.Tasks
open FSharp.Compiler
open FSharp.Compiler.GraphChecking.GraphProcessing
open Xunit

[<Fact>]
let ``When processing a node throws an exception, an exception is raised with the original exception included`` () =
    let graph = [1, [|2|]; 2, [||]] |> readOnlyDict
    let work (_processor : int -> ProcessedNode<int, string>) (_node : NodeInfo<int>) : string = failwith "Work exception"

    let exn =
        Assert.Throws<GraphProcessingException>(
            fun () ->
                processGraph
                    graph
                    work
                    CancellationToken.None
                |> ignore
        )
    Assert.Equal(exn.Message, "Encountered exception when processing item '2'")
    Assert.NotNull(exn.InnerException)
    Assert.Equal(exn.InnerException.Message, "Work exception")

let private timeout = TimeSpan.FromSeconds 30.0
let private twoLeaves = [ 1, [||]; 2, [||] ] |> readOnlyDict

let private isPending (processing: Task<_>) =
    not (obj.ReferenceEquals(Task.WhenAny(processing, Task.Delay 200).Result, processing))

[<Fact>]
let ``Cancellation is reported after every running node finishes`` () =
    use cancellation = new CancellationTokenSource()
    use started1 = new ManualResetEventSlim()
    use started2 = new ManualResetEventSlim()
    use release1 = new ManualResetEventSlim()
    use release2 = new ManualResetEventSlim()
    let started = [| started1; started2 |]
    let release = [| release1; release2 |]

    let work _ (node: NodeInfo<int>) =
        started[node.Item - 1].Set()
        release[node.Item - 1].Wait timeout |> ignore
        string node.Item

    let processing = Task.Run(fun () -> processGraph twoLeaves work cancellation.Token)

    for s in started do
        Assert.True(s.Wait timeout)

    cancellation.Cancel()
    Assert.True(isPending processing)
    release[0].Set()
    Assert.True(isPending processing)
    release[1].Set()

    Assert.ThrowsAny<OperationCanceledException>(fun () -> processing.GetAwaiter().GetResult() |> ignore)
    |> ignore

[<Fact>]
let ``A failed node cancels running nodes and is reported after they finish`` () =
    use secondStarted = new ManualResetEventSlim()
    use secondCancelled = new ManualResetEventSlim()
    use releaseSecond = new ManualResetEventSlim()

    let work _ (node: NodeInfo<int>) =
        match node.Item with
        | 1 ->
            secondStarted.Wait timeout |> ignore
            failwith "Work exception"
        | _ ->
            secondStarted.Set()

            if Cancellable.AmbientToken.WaitHandle.WaitOne timeout then
                secondCancelled.Set()

            releaseSecond.Wait timeout |> ignore
            ""

    let processing =
        Task.Run(fun () -> processGraph twoLeaves work CancellationToken.None)

    Assert.True(secondCancelled.Wait timeout, "The running node did not observe the failure.")
    Assert.True(isPending processing)
    releaseSecond.Set()

    let exn =
        Assert.Throws<GraphProcessingException>(fun () -> processing.GetAwaiter().GetResult() |> ignore)

    Assert.Equal("Encountered exception when processing item '1'", exn.Message)
