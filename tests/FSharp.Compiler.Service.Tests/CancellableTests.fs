// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.CancellableTests

open System
open System.Threading
open System.Threading.Tasks

open Internal.Utilities.Library
open Xunit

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

[<Fact>]
let ``Cancellable toAsync reports cancellation instead of a completed value`` () =
    use cancellation = new CancellationTokenSource()

    let computation =
        cancellable {
            let! _ = Cancellable.token ()
            return! (cancellation.Cancel(); cancellable.Return 42)
        }

    let task = Async.StartAsTask(Cancellable.toAsync computation, cancellationToken = cancellation.Token)
    Assert.Same(task, Task.WhenAny(task :> Task, Task.Delay(TimeSpan.FromSeconds 10.0)).GetAwaiter().GetResult())
    Assert.Equal(TaskStatus.Canceled, task.Status)
