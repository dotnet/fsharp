module BlockingCallsCases

open System.Threading.Tasks

let calls (task: Task) (generic: Task<int>) (value: ValueTask) (genericValue: ValueTask<int>) =
    Async.RunSynchronously(async { return 1 }) |> ignore
    task.Wait()
    Task.WaitAll [| task |]
    Task.WaitAny [| task |] |> ignore
    task.GetAwaiter().GetResult()
    generic.GetAwaiter().GetResult() |> ignore
    value.GetAwaiter().GetResult()
    genericValue.GetAwaiter().GetResult() |> ignore
    task.ConfigureAwait(false).GetAwaiter().GetResult()
    generic.ConfigureAwait(false).GetAwaiter().GetResult() |> ignore
    value.ConfigureAwait(false).GetAwaiter().GetResult()
    genericValue.ConfigureAwait(false).GetAwaiter().GetResult() |> ignore
    generic.Result |> ignore
    genericValue.Result |> ignore
    (task.Wait: unit -> unit) ()
    async { return 2 } |> Async.RunSynchronously |> ignore
    Task.FromResult(generic.Result).Result |> ignore

let methodGroups (task: Task) =
    let wait: unit -> unit = task.Wait
    let getResult = task.GetAwaiter().GetResult
    wait, getResult

let names (awaiter: System.Runtime.CompilerServices.TaskAwaiter) (generic: Task<int>) =
    nameof awaiter.GetResult, nameof generic.Result, nameof Async.RunSynchronously

let safe (pending: Task<int>) =
    task {
        let! result = pending
        return result
    }

type Custom() =
    member _.Wait() = ()
    member _.GetResult() = 1
    member _.Result = 2

let unrelated (value: Custom) =
    value.Wait()
    value.GetResult(), value.Result

let suppressed (task: Task<int>) =
    #nowarn "WOOF-BLOCKING"
    task.Wait()
    #warnon "WOOF-BLOCKING"
    #nowarn "WOOF-BLOCKING"
    task.Result
    #warnon "WOOF-BLOCKING"

let overlap (task: Task<int>) =
    (task.GetAwaiter().GetResult(), task.Result)
