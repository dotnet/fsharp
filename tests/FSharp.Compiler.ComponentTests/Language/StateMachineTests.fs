// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Language

open Xunit
open FSharp.Test.Assert
open FSharp.Test.Compiler

module StateMachineTests =

    [<FSharp.Test.TheoryForNETCOREAPP; InlineData(false); InlineData(true)>]
    let ``SRTP await helpers preserve generic state machine captures`` optimize =
        FSharp """
open System.Runtime.CompilerServices
open System.Threading.Tasks
open Microsoft.FSharp.Control
open Microsoft.FSharp.Core.CompilerServices

#nowarn "3513"
#nowarn "1204"

type Helper =
    static member inline Await(builder: byref< ^Builder>, awaiter: byref< ^Awaiter>, sm: byref< ^StateMachine>) =
        (^Builder: (member AwaitUnsafeOnCompleted: byref< ^Awaiter> * byref< ^StateMachine> -> unit)
            (builder, &awaiter, &sm))

[<NoComparison; NoEquality>]
type CustomAwaitable = CustomAwaitable of YieldAwaitable

type TaskBuilderBase with
    member inline _.Bind(CustomAwaitable value, continuation: unit -> TaskCode<'T, 'U>) =
        TaskCode<'T, 'U>(fun sm ->
            if __useResumableCode then
                let mutable awaiter = value.GetAwaiter()
                let mutable __stack_fin = true
                if not awaiter.IsCompleted then
                    let __stack_yield_fin = ResumableCode.Yield().Invoke(&sm)
                    __stack_fin <- __stack_yield_fin
                if __stack_fin then
                    awaiter.GetResult()
                    (continuation ()).Invoke(&sm)
                else
                    Helper.Await(&sm.Data.MethodBuilder, &awaiter, &sm)
                    false
            else
                failwith "unexpected dynamic fallback")

let fakeWork value (items: ResizeArray<_>) =
    task {
        items.Add value
        do! CustomAwaitable(Task.Yield())
        items.Add value
    }

[<EntryPoint>]
let main _ =
    let items = ResizeArray<int>()
    fakeWork 1 items |> fun work -> work.GetAwaiter().GetResult()
    if Seq.toList items <> [1; 1] then failwithf "Unexpected captures: %A" items
    0
"""
        |> withDebug
        |> withOptimization optimize
        |> withFSharpCoreShippedNet
        |> compileExeAndRun
        |> shouldSucceed

    [<Theory>]
    [<InlineData(false, false)>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    [<InlineData(true, true)>]
    let ``Resumable builders and combinators inline across assemblies`` (optimizeLibrary, optimizeConsumer) =
        let library =
            FSharp """
module ResumableLibrary

open System.Runtime.CompilerServices
open Microsoft.FSharp.Core.CompilerServices
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers

#nowarn "3513"

let inline finish (sm: byref<'SM> when 'SM :> IAsyncStateMachine and 'SM :> IResumableStateMachine<int>) =
    sm.MoveNext()
    sm.Data

let inline step () =
    ResumableCode<int, unit>(fun sm ->
        if __useResumableCode then
            sm.Data <- sm.Data + 21
            true
        else
            failwith "unexpected combinator fallback")

type Builder() =
    member inline _.Run(code: ResumableCode<int, unit>) =
        if __useResumableCode then
            __stateMachine<int, int>
                (MoveNextMethodImpl<_>(fun sm ->
                    code.Invoke(&sm) |> ignore))
                (SetStateMachineMethodImpl<_>(fun _ _ -> ()))
                (AfterCode<_, _>(fun sm -> finish &sm))
        else
            failwith "unexpected dynamic fallback"

let builder = Builder()

let inline run () =
    if __useResumableCode then
        builder.Run(ResumableCode.Combine(step(), step()))
    else
        failwith "unexpected wrapper fallback"
"""
            |> withName "ResumableLibrary"
            |> withDebug
            |> withOptimization optimizeLibrary
            |> asLibrary

        FSharp """
[<EntryPoint>]
let main _ =
    if ResumableLibrary.run() = 42 then 0 else 1
"""
        |> withReferences [library]
        |> withDebug
        |> withOptimization optimizeConsumer
        |> compileExeAndRun
        |> shouldSucceed
        |> withExitCode 0

    let verifyOptimizedAndRun code =
        Fsx code
        |> withOptimize
        |> compileExeAndRun

    // Inlined helper containing a "if __useResumableCode ..." construct failed to expand correctly,
    // executing the dynmamic branch at runtime even when the state machine was compiled statically.
    // see https://github.com/dotnet/fsharp/issues/19296
    [<Fact>]
    let ``Nested __useResumableCode is expanded correctly`` () =
        Fsx """
open FSharp.Core.CompilerServices
open FSharp.Core.CompilerServices.StateMachineHelpers
open System.Runtime.CompilerServices

module FailingInlinedHelper =
    let inline MoveOnce(x: byref<'T> when 'T :> IAsyncStateMachine and 'T :> IResumableStateMachine<'Data>) =
        x.MoveNext()
        x.Data

    let inline helper x =
        ResumableCode<int, int>(fun sm ->
            if __useResumableCode then
                sm.Data <- x
                true
            else
                failwith "unexpected dynamic branch at runtime")

    #nowarn 3513
    let inline repro x =
        if __useResumableCode then
            __stateMachine<int, int>
                (MoveNextMethodImpl<_>(fun sm -> (helper x).Invoke(&sm) |> ignore))
                (SetStateMachineMethodImpl<_>(fun _ _ -> ()))
                (AfterCode<_, _>(fun sm -> MoveOnce(&sm)))
        else
            failwith "dynamic state machine"
    #warnon 3513

if FailingInlinedHelper.repro 42 <> 42 then failwith "unexpected result"
"""
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>] // https://github.com/dotnet/fsharp/issues/13067
    let ``Local function with a flexible type``() =
        """
task {
    let m1 f s = Seq.map f s
    do! Async.Sleep 1
    do! System.Threading.Tasks.Task.Delay 1

    let m2 f (s: #seq<_>) = Seq.map f s
    do! Async.Sleep 1
    do! System.Threading.Tasks.Task.Delay 1

    return 1
}
|> fun f -> f.Wait()
"""
        |> verifyOptimizedAndRun
        |> shouldSucceed

    [<Fact>] // https://github.com/dotnet/fsharp/issues/14806
    let ``Explicit returns types + constraints on generics``() =
        """
module Foo

open System.Threading.Tasks

let run2(): Task =
    task {
        return ()
    }

let run() =
    task {
        let a = null
        do! run2()
    }

run()
|> fun f -> f.Wait()
"""
        |> verifyOptimizedAndRun
        |> shouldSucceed


    [<Fact>] // https://github.com/dotnet/fsharp/issues/14807
    let ``let _ = null``() =
        """
module TestProject1

let bar() = task {
    let! _ = async { return [| 1 |] } |> Async.StartAsTask
    ()
}

let foo() = task {
    let _ = null
    do! bar()
}

foo()
|> fun f -> f.Wait()
"""
        |> verifyOptimizedAndRun
        |> shouldSucceed

    [<FSharp.Test.FactForNETCOREAPP>] // https://github.com/dotnet/fsharp/issues/13386
    let ``SkipLocalsInit does not cause an exception``() =
        FSharp """
module TestProject1

[<System.Runtime.CompilerServices.SkipLocalsInit>]
let compute () =
    task {
        try
            do! System.Threading.Tasks.Task.Delay 10
        with e ->
            printfn "%s" (e.ToString())
    }

// multiple invocations to trigger tiered compilation
for i in 1 .. 100 do
    compute().Wait ()
"""
        |> withOptimize
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>] // https://github.com/dotnet/fsharp/issues/16068
    let ``Decision tree with 32+ binds with nested expression is not getting splitted and state machine is successfully statically compiles``() =
        FSharp """
module Testing

let test () =
    task {
        if true then
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            let c = failwith ""
            ()
    }

[<EntryPoint>]
let main _ =
    test () |> ignore
    printfn "Hello, World!"
    0
"""
        |> ignoreWarnings
        |> withOptimize
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``State machine defined as top level value is statically compiled`` () =
        Fsx """
let test = task { return 42 }
if test.Result <> 42 then failwith "expected 42"

task { printfn "Hello, World!"; return 42 }
"""
        |> runFsi
        |> shouldSucceed

    [<Fact>]
    let ``State machine defined as top level has a generated MoveNext method`` () =
        FSharp """
module TestStateMachine
let test = task { return 42 }
"""
        |> compile
        |> verifyIL [ ".override [runtime]System.Runtime.CompilerServices.IAsyncStateMachine::MoveNext" ]

    // The original repro from https://github.com/dotnet/fsharp/pull/14930
    [<Fact>]
    let ``Task with for loop over tuples compiles statically`` () =
        FSharp """
module TestStateMachine
let what (f: seq<string * string>) = task {
    for name, _whatever in f do
        System.Console.Write name
}
    """
        |> compile
        |> verifyIL [ ".override [runtime]System.Runtime.CompilerServices.IAsyncStateMachine::MoveNext" ]

    // The original repro from https://github.com/dotnet/fsharp/issues/12839#issuecomment-2562121004
    [<Fact>]
    let ``Task with for loop over tuples compiles statically 2`` () =
        FSharp """
module TestStateMachine
let test = task {
    for _ in [ "a", "b" ] do
        ()
}
    """
        |> withOptions [ "--nowarn:3886" ]
        |> compile
        |> verifyIL [ ".override [runtime]System.Runtime.CompilerServices.IAsyncStateMachine::MoveNext" ]

    // see https://github.com/dotnet/fsharp/pull/14930#issuecomment-1528981395
    [<Fact>]
    let ``Task with some anonymous records`` () =
        FSharp """
module TestStateMachine
let bad () = task {
    let res = {| ResultSet2 = [| {| im = Some 1; lc = 3 |} |] |}

    match [| |] with
    | [| |] ->
        let c = res.ResultSet2 |> Array.map (fun x -> {| Name = x.lc |})
        let c = res.ResultSet2 |> Array.map (fun x -> {| Name = x.lc |})
        let c = res.ResultSet2 |> Array.map (fun x -> {| Name = x.lc |})
        return Some c
    | _ ->
        return None
}
"""
        |> compile
        |> verifyIL [ ".override [runtime]System.Runtime.CompilerServices.IAsyncStateMachine::MoveNext" ]



    // repro of https://github.com/dotnet/fsharp/issues/12839
    [<Fact>]
    let ``Big record`` () =
        FSharp """
module TestStateMachine
type Foo = { X: int option }

type BigRecord =
    {
        a1: string
        a2: string
        a3: string
        a4: string
        a5: string
        a6: string
        a7: string
        a8: string
        a9: string
        a10: string
        a11: string
        a12: string
        a13: string
        a14: string
        a15: string
        a16: string
        a17: string
        a18: string
        a19: string
        a20: string
        a21: string
        a22: string
        a23: string
        a24: string
        a25: string
        a26: string
        a27: string
        a28: string
        a29: string
        a30: string
        a31: string
        a32: string
        a33: string
        a34: string
        a35: string
        a36: string // no warning if at least one field removed

        a37Optional: string option
    }

let testStateMachine (bigRecord: BigRecord) =
    task {
        match Some 5 with // no warn if this match removed and only inner one kept
        | Some _ ->
            match Unchecked.defaultof<Foo>.X with // no warning if replaced with `match Some 5 with`
            | Some _ ->
                let d = { bigRecord with a37Optional = None } // no warning if d renamed as _ or ignore function used
                ()
            | None -> ()
        | _ -> ()
    }
"""
        |> compile
        |> verifyIL [ ".override [runtime]System.Runtime.CompilerServices.IAsyncStateMachine::MoveNext" ]


    [<Fact>] // https://github.com/dotnet/fsharp/issues/12839#issuecomment-1292310944
    let ``Tasks with a for loop over tuples are statically compilable``() =
        FSharp """
module TestProject1

let ret i = task { return i }

let one (f: seq<string * string * int>) = task {
    let mutable sum = 0

    let! x = ret 1
    sum <- sum + x

    for name, _whatever, i in f do
        let! x = ret i
        sum <- sum + x

        System.Console.Write name

        let! x = ret i
        sum <- sum + x

    let! x = ret 1
    sum <- sum + x

    return sum
}

let two (f: seq<string * string * int>) = task {
    let mutable sum = 0

    let! x = ret 1
    sum <- sum + x

    for name, _whatever, i in f do
        let! x = ret i
        sum <- sum + x

        System.Console.Write name

    let! x = ret 1
    sum <- sum + x

    return sum
}

let three (f: seq<string * string * int>) = task {
    let mutable sum = 0

    let! x = ret 1
    sum <- sum + x

    for name, _whatever, i in f do
        let! x = ret i
        sum <- sum + x

        System.Console.Write name

    return sum
}

let four (f: seq<string * int>) = task {
    let mutable sum = 0

    let! x = ret 5
    sum <- sum + x

    for name, _i in f do
        System.Console.Write name

    let! x = ret 1
    sum <- sum + x

    return sum
}

if (one [ ("", "", 1); ("", "", 2) ]).Result <> 8 then
    failwith "unexpected result one"
if (one []).Result <> 2 then
    failwith "unexpected result one"
if (two [ ("", "", 2) ]).Result <> 4 then
    failwith "unexpected result two"
if (three [ ("", "", 5) ]).Result <> 6 then
    failwith "unexpected result three"
if (four [ ("", 10) ]).Result <> 6 then
    failwith "unexpected result four"
"""
        |> withOptimize
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/16154
    // VerificationException still occurs on .NET Framework due to stricter IL verification;
    // fixed on .NET Core where the upcast-to-obj in the task state machine is handled correctly.
    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Issue 16154 - task CE with IQueryable filter functions should compile and run without VerificationException`` () =
        FSharp """
open System.Linq

type Shape = {x: int; y: int}

let returnFilter condition =
    task {
        if condition = "a" then
            let filter1 : IQueryable<Shape> -> IQueryable<Shape> =
                fun data -> data.Where(fun a -> a.x = 1)
            return Some filter1
        elif condition = "b" then
            let filter2 : IQueryable<Shape> -> IQueryable<Shape> =
                fun data -> data.Where(fun a -> a.y <> 2)
            return Some filter2
        else
            return None
    }

let data = [{x = 1; y = 1}; {x = 2; y = 2}].AsQueryable()
let result =
    task {
        let! f1 = returnFilter "a"
        let! f2 = returnFilter "b"
        match f1, f2 with
        | Some filter1, Some filter2 ->
            return data |> filter2 |> filter1 |> Seq.toList
        | _ -> return []
    } |> (fun t -> t.GetAwaiter().GetResult())

if result.Length <> 1 then failwith $"unexpected result length {result.Length}"
if result[0].x <> 1 then failwith $"unexpected result {result[0]}"
        """
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Debug-mode: mixing resumable and standard computation expressions compiles``() =
        FSharp """
module ReproMixedBuilders
open System.Threading.Tasks

type TaskMaybeBuilder() =

    member inline _.Zero() = Task.FromResult None

    member inline _.Delay([<InlineIfLambda>] f) = task { return! f () }

    member inline _.Bind(value, [<InlineIfLambda>] f) =
        task {
            match value with
            | None -> return None
            | Some result -> return! f result
        }

let taskMaybe = TaskMaybeBuilder()

let trigger() =
    taskMaybe {
        do! None
    }
"""
        |> withDebug
        |> withNoOptimize
        |> compile
        |> shouldSucceed

    [<Theory; InlineData(false); InlineData(true)>]
    let ``ResumableStateMachine values of other instantiations are not replaced by the task state machine`` optimize =
        FSharp """
module ResumableStateMachineInstantiations

#nowarn "57"

open System.Threading.Tasks
open Microsoft.FSharp.Core.CompilerServices

type Holder<'T>() =
    [<DefaultValue(false)>]
    val mutable Machine: ResumableStateMachine<'T>

type Data<'T>() =
    [<DefaultValue(false)>]
    val mutable items: ResizeArray<'T>

type Runner<'T>() =
    [<DefaultValue(false)>]
    val mutable _machine: ResumableStateMachine<Data<'T>>

    member this.Init(xs: 'T list) =
        let d = Data<'T>()
        d.items <- ResizeArray xs
        this._machine.Data <- d

    member this.CountAsync() =
        task {
            do! Task.Yield()
            return this._machine.Data.items.Count
        }

let read (h: Holder<string>) =
    task {
        do! Task.Yield()
        return h.Machine.Data
    }

let readInLoop (h: Holder<ResizeArray<string>>) =
    task {
        let results = ResizeArray()
        for item in h.Machine.Data do
            do! Task.Yield()
            results.Add item
        return List.ofSeq results
    }

let readWrite (h: Holder<int>) =
    task {
        h.Machine.Data <- 1
        do! Task.Yield()
        h.Machine.Data <- h.Machine.Data + 1
        h.Machine.ResumptionPoint <- 7
        return h.Machine.Data, h.Machine.ResumptionPoint
    }

let readWriteGeneric (h: Holder<'T>) (value: 'T) =
    task {
        do! Task.Yield()
        h.Machine.Data <- value
        return h.Machine.Data
    }

let localAcrossAwait () =
    task {
        let mutable local = ResumableStateMachine<int list>()
        local.Data <- [ 1; 2 ]
        do! Task.Yield()
        return local.Data
    }

let check name expected actual =
    if expected <> actual then failwith $"%s{name}: expected %A{expected}, got %A{actual}"

let runner = Runner<int>()
runner.Init [ 1; 2; 3 ]
check "member read through this" 3 (runner.CountAsync()).Result

let hl = Holder<ResizeArray<string>>()
hl.Machine.Data <- ResizeArray [ "a"; "b" ]
check "readInLoop" [ "a"; "b" ] (readInLoop hl).Result

let hs = Holder<string>()
hs.Machine.Data <- "hello"
check "read" "hello" (read hs).Result

let hi = Holder<int>()
check "readWrite" (2, 7) (readWrite hi).Result
check "readWrite field" 2 hi.Machine.Data

let hg = Holder<int option>()
check "readWriteGeneric" (Some 3) (readWriteGeneric hg (Some 3)).Result
check "readWriteGeneric field" (Some 3) hg.Machine.Data

check "localAcrossAwait" [ 1; 2 ] (localAcrossAwait ()).Result
"""
        |> withOptimization optimize
        |> withOptions [ "--warnaserror+:3511" ]
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/15449
    [<Theory; InlineData(false); InlineData(true)>]
    let ``Issue 15449 - state machine started inside another state machine of the same builder`` optimize =
        FSharp """
module Issue15449

#nowarn "57"

open System.Runtime.CompilerServices
open System.Threading
open System.Threading.Tasks
open Microsoft.FSharp.Core.CompilerServices
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers

type CancellableTask<'T> = CancellationToken -> Task<'T>

[<Struct; NoComparison; NoEquality>]
type Data<'T> =
    [<DefaultValue(false)>]
    val mutable Result: 'T

    [<DefaultValue(false)>]
    val mutable MethodBuilder: AsyncTaskMethodBuilder<'T>

type Code<'TOverall, 'T> = ResumableCode<Data<'TOverall>, 'T>

type CancellableTaskBuilder() =
    // Keep: touching ResumptionDynamicInfo on a local machine is what surfaced #15449 (FS0073) in Release.
    static member inline RunDynamic(code: Code<'T, 'T>) : CancellableTask<'T> =
        let mutable sm = ResumableStateMachine<Data<'T>>()

        fun _ct ->
            sm.ResumptionDynamicInfo <- null
            failwith "dynamic"

    member inline _.Delay([<InlineIfLambda>] f: unit -> Code<'TOverall, 'T>) : Code<'TOverall, 'T> = ResumableCode.Delay f

    member inline _.Zero() : Code<'TOverall, unit> = ResumableCode.Zero()

    member inline _.Return(value: 'T) : Code<'T, 'T> =
        Code<'T, _>(fun sm ->
            sm.Data.Result <- value
            true)

    member inline _.Source(task: Task<'T>) = fun () -> task.GetAwaiter()

    member inline _.Source(awaitable: YieldAwaitable) = fun () -> awaitable.GetAwaiter()

    member inline _.Bind<'T1, 'T2, 'TOverall, 'Awaiter
        when 'Awaiter :> ICriticalNotifyCompletion
        and 'Awaiter: (member IsCompleted: bool)
        and 'Awaiter: (member GetResult: unit -> 'T1)>
        ([<InlineIfLambda>] getAwaiter: unit -> 'Awaiter, [<InlineIfLambda>] continuation: 'T1 -> Code<'TOverall, 'T2>)
        : Code<'TOverall, 'T2> =
        Code<'TOverall, _>(fun sm ->
            if __useResumableCode then
                let mutable awaiter = getAwaiter ()
                let mutable __stack_fin = true

                if not awaiter.IsCompleted then
                    let __stack_yield_fin = ResumableCode.Yield().Invoke(&sm)
                    __stack_fin <- __stack_yield_fin

                if __stack_fin then
                    (continuation (awaiter.GetResult())).Invoke(&sm)
                else
                    sm.Data.MethodBuilder.AwaitUnsafeOnCompleted(&awaiter, &sm)
                    false
            else
                failwith "dynamic")

    member inline _.Run(code: Code<'T, 'T>) : CancellableTask<'T> =
        if __useResumableCode then
            __stateMachine<Data<'T>, CancellableTask<'T>>
                (MoveNextMethodImpl<_>(fun sm ->
                    __resumeAt sm.ResumptionPoint
                    let __stack_code_fin = code.Invoke(&sm)

                    if __stack_code_fin then
                        sm.Data.MethodBuilder.SetResult sm.Data.Result))
                (SetStateMachineMethodImpl<_>(fun sm state -> sm.Data.MethodBuilder.SetStateMachine state))
                (AfterCode<_, _>(fun sm ->
                    let mutable sm = sm

                    fun _ct ->
                        sm.Data.MethodBuilder <- AsyncTaskMethodBuilder<'T>.Create()
                        sm.Data.MethodBuilder.Start(&sm)
                        sm.Data.MethodBuilder.Task))
        else
            CancellableTaskBuilder.RunDynamic code

let cancellableTask = CancellableTaskBuilder()

let inline start ct ([<InlineIfLambda>] ctask: CancellableTask<'T>) = ctask ct

let ct = CancellationToken.None

let returnsStartedTask () =
    cancellableTask { return cancellableTask { () } |> start ct }

let bindsStartedTask () =
    cancellableTask {
        let! _ = cancellableTask { () } |> start ct
        return ()
    }

let returnsStartedTaskNoPipe () =
    cancellableTask { return start ct (cancellableTask { return 42 }) }

let yieldsThenBindsStartedTask () =
    cancellableTask {
        do! Task.Yield()
        let! x = cancellableTask { return 41 } |> start ct
        return x + 1
    }

let check name expected actual =
    if expected <> actual then failwith $"%s{name}: expected %A{expected}, got %A{actual}"

check "returnsStartedTask" () (returnsStartedTask () ct).Result.Result
check "bindsStartedTask" () (bindsStartedTask () ct).Result
check "returnsStartedTaskNoPipe" 42 (returnsStartedTaskNoPipe () ct).Result.Result
check "yieldsThenBindsStartedTask" 42 (yieldsThenBindsStartedTask () ct).Result
"""
        |> withOptimization optimize
        |> withOptions [ "--warnaserror+:3511" ]
        |> compileExeAndRun
        |> shouldSucceed

    [<Theory>]
    [<InlineData(false, false)>]
    [<InlineData(true, false)>]
    [<InlineData(true, true)>]
    let ``A task suspends and resumes in a class state machine under the hot reload option`` (classMachines: bool, optimize: bool) =
        FSharp $"""
module Program

open System.Reflection
open System.Runtime.CompilerServices
open System.Threading.Tasks

let gate = TaskCompletionSource<int>()

let run start =
    task {{
        let mutable total = start
        for i in 1 .. 3 do
            total <- total + i
        let! extra = gate.Task
        try
            do! Task.Yield()
            total <- total + extra
        finally
            total <- total + 100
        return total
    }}

[<EntryPoint>]
let main _ =
    let pending = run 1
    if pending.IsCompleted then failwith "The task must wait at its let!."
    gate.SetResult 10
    if pending.Result <> 117 then failwithf "Unexpected result %%d" pending.Result

    let machine =
        Assembly.GetExecutingAssembly().GetTypes()
        |> Array.filter typeof<IAsyncStateMachine>.IsAssignableFrom
        |> Array.exactlyOne

    if machine.IsClass <> %b{classMachines} then failwithf "%%s: IsClass = %%b" machine.Name machine.IsClass
    0
"""
        |> withDebug
        |> withOptimization optimize
        |> withOptions [ if classMachines then "--test:HotReloadClassStateMachines" ]
        |> compileExeAndRun
        |> shouldSucceed

    [<Theory>]
    [<InlineData(false, false)>]
    [<InlineData(true, false)>]
    [<InlineData(true, true)>]
    let ``A custom SetStateMachine runs under the hot reload class state machine option`` (classMachines: bool, optimize: bool) =
        FSharp """
module Program

#nowarn "57"

open FSharp.Core.CompilerServices
open FSharp.Core.CompilerServices.StateMachineHelpers
open System.Runtime.CompilerServices

let mutable calls = 0

let inline notify (machine: byref<'T> when 'T :> IAsyncStateMachine) = machine.SetStateMachine(null)

let run () =
    __stateMachine<int, unit>
        (MoveNextMethodImpl<_>(fun machine -> if __useResumableCode then machine.Data <- 1))
        (SetStateMachineMethodImpl<_>(fun _ _ -> calls <- calls + 1))
        (AfterCode<_, _>(fun machine -> notify &machine))

[<EntryPoint>]
let main _ =
    run ()
    if calls <> 1 then failwithf "SetStateMachine ran %d times" calls
    0
"""
        |> withOptimization optimize
        |> withOptions [ "--warnaserror+:3511"; if classMachines then "--test:HotReloadClassStateMachines" ]
        |> compileExeAndRun
        |> shouldSucceed
