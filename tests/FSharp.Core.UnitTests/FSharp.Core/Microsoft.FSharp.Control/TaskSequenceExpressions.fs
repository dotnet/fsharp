module FSharp.Core.UnitTests.Control.TaskSequenceExpressions

#if NET11_0_OR_GREATER && BUILDING_WITH_REPO_COMPILER

open System
open System.Collections.Generic
open System.Runtime.CompilerServices
open System.Threading
open System.Threading.Tasks

open Microsoft.FSharp.Control
open Xunit

let private runtimeTask = Microsoft.FSharp.Control.RuntimeAsync.TaskExpressions.task
let private asyncSeq2 = Microsoft.FSharp.Control.RuntimeAsync.TaskExpressions.taskSeq

let private assertEqual name expected actual =
    if expected <> actual then
        failwithf "%s failed. Expected %A, got %A." name expected actual

let private assertTrue name condition =
    if not condition then
        failwithf "%s failed." name

let private collect (source: IAsyncEnumerable<'T>) =
    runtimeTask {
        use enumerator = source.GetAsyncEnumerator(CancellationToken.None)
        let values = ResizeArray<'T>()

        while! enumerator.MoveNextAsync() do
            values.Add enumerator.Current

        return Seq.toArray values
    }

type CustomAwaitable(value: int) =
    member _.GetAwaiter() = Task.FromResult(value).GetAwaiter()

type private TrackingDisposable(onDispose: unit -> unit) =
    interface IDisposable with
        member _.Dispose() = onDispose ()

type private TestAsyncSource(values: int[]) =
    interface IAsyncEnumerable<int> with
        member _.GetAsyncEnumerator(_cancellationToken: CancellationToken) =
            let mutable index = -1

            { new IAsyncEnumerator<int> with
                member _.Current =
                    if index < 0 || index >= values.Length then
                        invalidOp "Current is not available."

                    values[index]

                member _.MoveNextAsync() =
                    index <- index + 1
                    ValueTask<bool>(index < values.Length)

                member _.DisposeAsync() = ValueTask() }

let private basicSequence () =
    asyncSeq2 {
        do! Task.Delay(5)
        yield "1"
        do! Task.Delay(5)
        yield "x"
        do! Task.Delay(5)
        yield "2"
    }

let private testBasicSequence () =
    runtimeTask {
        let! values = collect (basicSequence ())
        assertEqual "basic sequence" [| "1"; "x"; "2" |] values
    }

let private testAwaitableKinds () =
    runtimeTask {
        let source =
            asyncSeq2 {
                let! taskValue = Task.FromResult 1
                let! valueTaskValue = ValueTask<int>(2)
                let! asyncValue = async { return 3 }
                let! customValue = CustomAwaitable 4
                let! runtimeTaskValue = runtimeTask { return 5 }
                yield taskValue + valueTaskValue + asyncValue + customValue + runtimeTaskValue
            }

        let! values = collect source
        assertEqual "awaitable kinds" [| 15 |] values
    }

let private rejectsWith<'Error when 'Error :> exn> (move: ValueTask<bool>) =
    try
        move.AsTask().GetAwaiter().GetResult() |> ignore
        false
    with :? 'Error ->
        true

let private testCancellation () =
    runtimeTask {
        use cts = new CancellationTokenSource()
        let mutable resumed = false

        let source =
            asyncSeq2 {
                let! token = Async.CancellationToken
                let! taskToken = fun (token: CancellationToken) -> Task.FromResult token
                let! valueTaskToken = fun (token: CancellationToken) -> ValueTask<CancellationToken> token

                let! leftToken = fun token -> Task.FromResult token
                and! rightToken = fun (token: CancellationToken) -> Task.FromResult token
                let tokens: CancellationToken * CancellationToken = leftToken, rightToken

                yield
                    token = cts.Token
                    && taskToken = cts.Token
                    && valueTaskToken = cts.Token
                    && tokens = (cts.Token, cts.Token)
                do! Async.Sleep 10_000
                resumed <- true
                yield false
            }

        use enumerator = source.GetAsyncEnumerator(cts.Token)
        let! moved = enumerator.MoveNextAsync()
        assertTrue "Async and token factories receive the enumeration token" (moved && enumerator.Current)
        let pending = enumerator.MoveNextAsync()
        cts.Cancel()
        let cancelled = rejectsWith<OperationCanceledException> pending
        assertTrue "pending Async observes enumeration cancellation" (cancelled && not resumed)

        use innerSource = new CancellationTokenSource()

        let makeInner getToken =
            asyncSeq2 {
                let! token = fun (ct: CancellationToken) -> getToken ct
                yield token
            }

        let outer =
            asyncSeq2 {
                let inner = makeInner Task.FromResult
                use iterator = inner.GetAsyncEnumerator(innerSource.Token)
                let! _ = iterator.MoveNextAsync()
                yield iterator.Current = innerSource.Token
            }

        let! nested = collect outer
        assertEqual "nested sequence uses its own enumeration token" [| true |] nested

        use cancelledSource = new CancellationTokenSource()
        cancelledSource.Cancel()
        let mutable started = false

        let lazySource =
            asyncSeq2 {
                started <- true
                yield 1
            }

        use cancelledEnumerator = lazySource.GetAsyncEnumerator(cancelledSource.Token)
        let rejected = rejectsWith<OperationCanceledException> (cancelledEnumerator.MoveNextAsync())
        assertTrue "cancelled enumeration does not start" (rejected && not started)
    }

let private testUnmatchedException () =
    runtimeTask {
        let mutable handled = false

        let source =
            asyncSeq2 {
                try
                    yield 1
                    do! async { raise (InvalidOperationException "unmatched") }
                    yield 2
                with :? ArgumentException ->
                    handled <- true
                    yield 0
            }

        use enumerator = source.GetAsyncEnumerator()
        let! moved = enumerator.MoveNextAsync()
        assertTrue "value before unmatched error" (moved && enumerator.Current = 1)
        let escaped = rejectsWith<InvalidOperationException> (enumerator.MoveNextAsync())
        assertTrue "unmatched error escapes unwrapped" (escaped && not handled)
    }

let private testMergedAwaitables () =
    runtimeTask {
        let source =
            asyncSeq2 {
                do! Task.Delay(25)
                let! taskValue = Task.FromResult 1
                let! valueTaskValue = ValueTask<int>(2)
                let! asyncValue = async { return 3 }
                do! Task.Delay(25)
                yield taskValue + valueTaskValue + asyncValue
            }

        let! values = collect source
        assertEqual "merged awaitables" [| 6 |] values

        let mixed y =
            asyncSeq2 {
                let! a = ValueTask<int>(1)
                and! b = y
                yield a + b
            }

        let three x y z =
            asyncSeq2 {
                let! a = x
                and! b = y
                and! c = z
                yield a + b + c
            }

        let! mixedValues = collect (mixed (Task.FromResult 2))
        let! threeValues = collect (three (Task.FromResult 1) (Task.FromResult 2) (Task.FromResult 3))
        assertEqual "and! infers a Task beside ValueTask" [| 3 |] mixedValues
        assertEqual "and! infers all three Task operands" [| 6 |] threeValues
    }

let private testTryWith () =
    runtimeTask {
        let source =
            asyncSeq2 {
                try
                    yield 1
                    do! Task.Delay 10
                    failwith "expected"
                with _ ->
                    do! Task.Delay 10
                    yield 2
            }

        let! values = collect source
        assertEqual "try/with" [| 1; 2 |] values
    }

let private testTryFinally () =
    runtimeTask {
        let mutable cleanedUp = false

        let source =
            asyncSeq2 {
                try
                    yield 3
                finally
                    cleanedUp <- true
            }

        let! values = collect source
        assertEqual "try/finally values" [| 3 |] values
        assertTrue "try/finally cleanup" cleanedUp
    }

let private testUsing () =
    runtimeTask {
        let mutable disposed = false

        let source =
            asyncSeq2 {
                use resource = new TrackingDisposable(fun () -> disposed <- true)
                yield 4
            }

        let! values = collect source
        assertEqual "using values" [| 4 |] values
        assertTrue "using disposal" disposed
    }

let private testWhile () =
    runtimeTask {
        let source =
            asyncSeq2 {
                let mutable value = 0

                while value < 3 do
                    do! Task.Delay(10)
                    yield value
                    value <- value + 1
            }

        let! values = collect source
        assertEqual "while loop" [| 0; 1; 2 |] values
    }

let private testYieldFrom () =
    runtimeTask {
        let source =
            asyncSeq2 {
                yield! [ 5; 6 ]
                yield! (TestAsyncSource [| 7; 8 |] :> IAsyncEnumerable<int>)
            }

        let! values = collect source
        assertEqual "yield!" [| 5; 6; 7; 8 |] values

        let recovered =
            asyncSeq2 {
                try
                    yield!
                        asyncSeq2 {
                            do! Task.FromException(InvalidOperationException("nested"))
                            yield 1
                        }
                with :? InvalidOperationException ->
                    yield 42
            }

        let! values = collect recovered
        assertEqual "yield! inside try/with" [| 42 |] values

        let mutable closed = 0

        let nested =
            asyncSeq2 {
                try
                    yield 1
                    yield 2
                finally
                    closed <- closed + 1
            }

        let outer =
            asyncSeq2 {
                try
                    yield! nested
                finally
                    closed <- closed + 10
            }

        let iterator = outer.GetAsyncEnumerator()
        let! moved = iterator.MoveNextAsync()
        assertTrue "nested first value" (moved && iterator.Current = 1)
        do! iterator.DisposeAsync()
        assertEqual "nested early disposal" 11 closed

        let mutable disposalCount = 0

        let failingChild =
            { new IAsyncEnumerable<int> with
                member _.GetAsyncEnumerator(_) =
                    { new IAsyncEnumerator<int> with
                        member _.Current = 0
                        member _.MoveNextAsync() = ValueTask<bool>(false)

                        member _.DisposeAsync() =
                            disposalCount <- disposalCount + 1
                            ValueTask(Task.FromException(InvalidOperationException("child disposal"))) } }

        let recoveredCleanup =
            asyncSeq2 {
                try
                    yield! failingChild
                with :? InvalidOperationException ->
                    yield 43
            }

        let! values = collect recoveredCleanup
        assertEqual "forwarded disposal failure" [| 43 |] values
        assertEqual "child disposed once" 1 disposalCount

    }

let private testTailHandoff () =
    runtimeTask {
        let child = asyncSeq2 { yield 7 }
        let continuing =
            asyncSeq2 {
                yield! child
                yield 8
            }

        let mutable earlyClosed = 0

        let early =
            asyncSeq2 {
                yield!
                    asyncSeq2 {
                        try
                            yield 11
                            yield 12
                        finally
                            earlyClosed <- earlyClosed + 1
                    }
            }

        let earlyIterator = early.GetAsyncEnumerator()
        let! earlyFirst = earlyIterator.MoveNextAsync()
        assertTrue "tail early first element" (earlyFirst && earlyIterator.Current = 11)
        do! earlyIterator.DisposeAsync()
        do! earlyIterator.DisposeAsync()
        assertEqual "tail early disposal runs once" 1 earlyClosed

        let! listValues = collect (asyncSeq2 { yield! [ 11; 12 ] })
        assertEqual "final synchronous yield!" [| 11; 12 |] listValues

        let! continuedValues = collect continuing
        assertEqual "non-final continuation" [| 7; 8 |] continuedValues

        let nested =
            asyncSeq2 {
                try
                    yield! (asyncSeq2 { yield! (TestAsyncSource [| 13 |] :> IAsyncEnumerable<int>) })
                with :? InvalidOperationException ->
                    yield -1

                yield 14
            }

        let! nestedValues = collect nested
        assertEqual "tail child resumes its non-tail parent" [| 13; 14 |] nestedValues

        for failOnDispose in [ false; true ] do
            let mutable childDisposals = 0

            let failing =
                { new IAsyncEnumerable<int> with
                    member _.GetAsyncEnumerator(_) =
                        { new IAsyncEnumerator<int> with
                            member _.Current = 0

                            member _.MoveNextAsync() =
                                if failOnDispose then
                                    ValueTask<bool>(false)
                                else
                                    ValueTask<bool>(Task.FromException<bool>(InvalidOperationException("tail")))

                            member _.DisposeAsync() =
                                childDisposals <- childDisposals + 1

                                if failOnDispose then
                                    ValueTask(Task.FromException(InvalidOperationException("tail disposal")))
                                else
                                    ValueTask() } }

            let handled =
                asyncSeq2 {
                    try
                        yield! (asyncSeq2 { yield! failing })
                    with :? InvalidOperationException ->
                        yield 15

                    yield 16
                }

            let! handledValues = collect handled
            assertEqual "tail fault reaches non-tail handler" [| 15; 16 |] handledValues
            assertEqual "tail fault disposes child once" 1 childDisposals

            let terminal = asyncSeq2 { yield! failing }
            use failedIterator = terminal.GetAsyncEnumerator()

            let faulted =
                try
                    failedIterator.MoveNextAsync().GetAwaiter().GetResult() |> ignore
                    false
                with :? InvalidOperationException ->
                    true

            assertTrue "root tail fault propagates" faulted
            let! finished = failedIterator.MoveNextAsync()
            assertTrue "root tail fault is terminal" (not finished)
            assertEqual "root tail fault disposes child once" 2 childDisposals

        let nullTail =
            asyncSeq2 {
                yield 1
                yield! (null: IAsyncEnumerable<int>)
            }

        let nullFaulted =
            try
                (collect nullTail).GetAwaiter().GetResult() |> ignore
                false
            with :? NullReferenceException ->
                true

        assertTrue "null tail source faults" nullFaulted
    }

let private testForAsyncEnumerable () =
    runtimeTask {
        let source =
            asyncSeq2 {
                for value in (TestAsyncSource [| 9; 10 |] :> IAsyncEnumerable<int>) do
                    yield value + 1
            }

        let! values = collect source
        assertEqual "async for loop" [| 10; 11 |] values
    }

let private testPullDrivenEnumeration () =
    runtimeTask {
        let mutable sideEffects = 0

        let source =
            asyncSeq2 {
                sideEffects <- sideEffects + 1
                yield 1
                sideEffects <- sideEffects + 1
                yield 2
            }

        use enumerator = source.GetAsyncEnumerator(CancellationToken.None)
        assertEqual "pull before first move" 0 sideEffects
        let! firstMove = enumerator.MoveNextAsync()
        assertTrue "pull first move" firstMove
        assertEqual "pull first side effect" 1 sideEffects
        assertEqual "pull first value" 1 enumerator.Current
        let! secondMove = enumerator.MoveNextAsync()
        assertTrue "pull second move" secondMove
        assertEqual "pull second side effect" 2 sideEffects
        assertEqual "pull second value" 2 enumerator.Current
        let! completed = enumerator.MoveNextAsync()
        assertTrue "pull completion" (not completed)
    }

let private testConcurrentMoveNext () =
    runtimeTask {
        let gate =
            TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

        let source =
            asyncSeq2 {
                do! gate.Task
                yield 1
            }

        use enumerator = source.GetAsyncEnumerator(CancellationToken.None)
        let firstMove = enumerator.MoveNextAsync()

        let rejected =
            try
                enumerator.MoveNextAsync() |> ignore
                false
            with :? InvalidOperationException ->
                true

        gate.SetResult(())
        assertTrue "concurrent MoveNext rejection" rejected
        let! firstMoveResult = firstMove
        assertTrue "concurrent MoveNext result" firstMoveResult
        let! finished = enumerator.MoveNextAsync()
        assertTrue "MoveNext after pending completion" (not finished)

        let failedGate =
            TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

        let failingSource =
            asyncSeq2 {
                do! failedGate.Task
                yield 1
            }

        use failedEnumerator = failingSource.GetAsyncEnumerator()
        let failedMove = failedEnumerator.MoveNextAsync()
        failedGate.SetException(InvalidOperationException("failed"))

        let faulted =
            try
                failedMove.AsTask().GetAwaiter().GetResult() |> ignore
                false
            with :? InvalidOperationException ->
                true

        assertTrue "pending MoveNext fault" faulted
        let! completedAfterFault = failedEnumerator.MoveNextAsync()
        assertTrue "MoveNext after pending fault" (not completedAfterFault)
    }

[<MethodImpl(MethodImplOptions.NoInlining)>]
let private failDeep () : unit = invalidOp "deep"

let private testYieldFromFaults () =
    runtimeTask {
        let throwingOpen =
            { new IAsyncEnumerable<int> with
                member _.GetAsyncEnumerator(_) = invalidOp "open" }

        let mutable parentClosed = 0

        let source =
            asyncSeq2 {
                try
                    try
                        yield! throwingOpen
                    with :? InvalidOperationException ->
                        yield 1

                    yield 2
                finally
                    parentClosed <- parentClosed + 1
            }

        let! values = collect source
        assertEqual "child open fault reaches parent handler" [| 1; 2 |] values
        assertEqual "child open fault keeps parent alive" 1 parentClosed

        let tailOpenFault =
            asyncSeq2 {
                try
                    yield!
                        asyncSeq2 {
                            yield 3
                            yield! throwingOpen
                        }
                with :? InvalidOperationException ->
                    yield 4
            }

        let! tailValues = collect tailOpenFault
        assertEqual "tail open fault reaches the frame below" [| 3; 4 |] tailValues

        let throwingChild () =
            asyncSeq2 {
                do! Task.Yield()
                failDeep ()
                yield 0
            }

        let mutable trace = ""

        let observed =
            asyncSeq2 {
                try
                    yield! throwingChild ()
                with error ->
                    trace <- error.StackTrace
            }

        let! _ = collect observed
        assertTrue "child fault keeps its origin stack" (trace.Contains "failDeep")

        let gate = TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)

        let pending =
            asyncSeq2 {
                do! gate.Task
                yield 1
            }

        let enumerator = pending.GetAsyncEnumerator()
        let move = enumerator.MoveNextAsync()

        let rejected =
            try
                enumerator.DisposeAsync() |> ignore
                false
            with :? InvalidOperationException ->
                true

        gate.SetResult()
        let! moved = move
        do! enumerator.DisposeAsync()
        assertTrue "dispose during pending move is rejected" (rejected && moved)
    }

[<Fact>]
let runTests () =
    let tests: (string * Task<unit>) list =
        [ "basic sequence", testBasicSequence ()
          "awaitable kinds", testAwaitableKinds ()
          "cancellation", testCancellation ()
          "merged awaitables", testMergedAwaitables ()
          "try/with", testTryWith ()
          "try/finally", testTryFinally ()
          "using", testUsing ()
          "while", testWhile ()
          "yield!", testYieldFrom ()
          "tail handoff", testTailHandoff ()
          "yield! faults", testYieldFromFaults ()
          "unmatched exception", testUnmatchedException ()
          "async for loop", testForAsyncEnumerable ()
          "pull-driven enumeration", testPullDrivenEnumeration ()
          "concurrent MoveNext", testConcurrentMoveNext () ]

    runtimeTask {
        for name, test in tests do
            do! test
            printfn "PASS: %s" name
    }
#endif
