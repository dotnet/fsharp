// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace Microsoft.FSharp.Control.RuntimeAsync

#if NET && BUILDING_WITH_REPO_COMPILER
open System
open System.Collections.Generic
open System.Runtime.CompilerServices
open System.Threading.Tasks
open Microsoft.FSharp.Core
open Microsoft.FSharp.Core.CompilerServices
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers
open Microsoft.FSharp.Core.LanguagePrimitives.IntrinsicOperators
open Microsoft.FSharp.Collections
open Microsoft.FSharp.Control

/// <summary>A started asynchronous operation. Invoking it awaits the result.</summary>
type Started<'T> = delegate of unit -> 'T

type AwaitableBuilderBase() =
    member inline _.Source(source: Task<'T>) =
        source

    member inline _.Source(source: Task) =
        Started(fun () -> AsyncHelpers.Await source)

    member inline _.Source(source: ValueTask<'T>) =
        Started(fun () -> AsyncHelpers.Await source)

    member inline _.Source(source: ValueTask) =
        Started(fun () -> AsyncHelpers.Await source)

    member inline _.Source(source: Async<'T>) =
        Async.StartImmediateAsTask source

    member inline _.Source(source: seq<'T>) =
        source

    member inline _.Source(source: IAsyncEnumerable<'T>) =
        source

    member inline _.Bind(source: Task<'T>, [<InlineIfLambda>] continuation: 'T -> 'U) =
        continuation (AsyncHelpers.Await source)

    member inline _.Bind([<InlineIfLambda>] source: Started<'T>, [<InlineIfLambda>] continuation: 'T -> 'U) =
        continuation (source.Invoke())

    member inline _.MergeSources(left: Task<'T>, right: Task<'U>) =
        Started(fun () -> struct (AsyncHelpers.Await left, AsyncHelpers.Await right))

    member inline _.MergeSources(left: Task<'T>, [<InlineIfLambda>] right: Started<'U>) =
        Started(fun () -> struct (AsyncHelpers.Await left, right.Invoke()))

    member inline _.MergeSources([<InlineIfLambda>] left: Started<'T>, right: Task<'U>) =
        Started(fun () -> struct (left.Invoke(), AsyncHelpers.Await right))

    member inline _.MergeSources([<InlineIfLambda>] left: Started<'T>, [<InlineIfLambda>] right: Started<'U>) =
        Started(fun () -> struct (left.Invoke(), right.Invoke()))

/// <summary>Builds tasks whose suspension and resumption are managed by .NET.</summary>
/// <remarks>Requires .NET 11 or later.</remarks>
type TaskBuilder() =
    inherit AwaitableBuilderBase()

    member inline _.ReturnFrom(source: Task<'T>) =
        AsyncHelpers.Await source

    member inline _.ReturnFrom([<InlineIfLambda>] source: Started<'T>) =
        source.Invoke()

    member inline _.Delay([<InlineIfLambda>] body: unit -> 'T) =
        body

    [<NoDynamicInvocation>]
    member inline _.Run([<InlineIfLambda>] body: unit -> 'T) =
        __runtimeAsyncReturn (body ())

    member inline _.Zero() =
        ()

    member inline _.Return(value: 'T) =
        value

    member inline _.Combine(_: unit, [<InlineIfLambda>] rest: unit -> 'T) =
        rest ()

    member inline _.While([<InlineIfLambda>] guard: unit -> bool, [<InlineIfLambda>] body: unit -> unit) =
        while guard () do
            body ()

    member inline _.For(source: seq<'T>, [<InlineIfLambda>] body: 'T -> unit) =
        for value in source do
            body value

    member inline _.TryWith([<InlineIfLambda>] body: unit -> 'T, [<InlineIfLambda>] handler: exn -> 'T) =
        try
            body ()
        with error ->
            handler error

    member inline _.TryFinally([<InlineIfLambda>] body: unit -> 'T, [<InlineIfLambda>] compensation: unit -> unit) =
        try
            body ()
        finally
            compensation ()

    [<NoDynamicInvocation>]
    member inline _.Using(resource: 'R :> IAsyncDisposable | null, [<InlineIfLambda>] body: 'R -> 'T) =
        try
            body resource
        finally
            if not (isNull (box resource)) then
                AsyncHelpers.Await(resource.DisposeAsync())

    [<NoDynamicInvocation>]
    member inline this.For(source: IAsyncEnumerable<'T>, [<InlineIfLambda>] body: 'T -> unit) =
        this.Using(
            source.GetAsyncEnumerator(),
            fun iterator ->
                while AsyncHelpers.Await(iterator.MoveNextAsync()) do
                    body iterator.Current
        )

/// <summary>Builds tasks like <c>task</c>, but starts them on the thread pool unless already running on it.</summary>
/// <remarks>Requires .NET 11 or later.</remarks>
type BackgroundTaskBuilder() =
    inherit TaskBuilder()

    [<NoDynamicInvocation>]
    member inline _.Run([<InlineIfLambda>] body: unit -> 'T) =
        let start = Func<Task<'T>>(fun () -> __runtimeAsyncReturn (body ()))

        if
            isNull Threading.SynchronizationContext.Current
            && obj.ReferenceEquals(TaskScheduler.Current, TaskScheduler.Default)
        then
            start.Invoke()
        else
            Task.Run start

/// <summary>Builds cold, pull-driven asynchronous sequences using the .NET runtime.</summary>
/// <remarks>Requires .NET 11 or later.</remarks>
type TaskSeqBuilder() =
    inherit AwaitableBuilderBase()

    /// <summary>Starts an asynchronous computation with the enumeration cancellation token.</summary>
    [<NoDynamicInvocation>]
    member inline _.Source(source: Async<'T>) =
        Async.StartImmediateAsTask(source, __runtimeAsyncSequenceCancellationToken ())

    /// <summary>Starts a task with the enumeration cancellation token.</summary>
    [<NoDynamicInvocation>]
    member inline _.Source([<InlineIfLambda>] factory: Threading.CancellationToken -> Task<'T>) =
        factory (__runtimeAsyncSequenceCancellationToken ())

    member inline _.Zero() : seq<'T> =
        Seq.empty

    member inline _.Yield(value: 'T) =
        Seq.singleton value

    member inline _.Delay([<InlineIfLambda>] body: unit -> seq<'T>) =
        body

    [<NoDynamicInvocation>]
    member inline _.Run([<InlineIfLambda>] recipe: unit -> seq<'T>) =
        __runtimeAsyncSequence recipe

    member inline _.Combine(first: seq<'T>, [<InlineIfLambda>] rest: unit -> seq<'T>) =
        Seq.append first (Seq.delay rest)

    member inline _.For(source: seq<'T>, [<InlineIfLambda>] body: 'T -> seq<'U>) =
        Seq.collect body source

    member inline _.While([<InlineIfLambda>] guard: unit -> bool, [<InlineIfLambda>] body: unit -> seq<'T>) =
        RuntimeHelpers.EnumerateWhile guard (Seq.delay body)

    member inline _.TryWith([<InlineIfLambda>] body: unit -> seq<'T>, [<InlineIfLambda>] handler: exn -> seq<'T>) =
        RuntimeHelpers.EnumerateTryWith (Seq.delay body) (fun _ -> 1) handler

    member inline _.TryFinally
        ([<InlineIfLambda>] body: unit -> seq<'T>, [<InlineIfLambda>] compensation: unit -> unit)
        =
        RuntimeHelpers.EnumerateThenFinally (Seq.delay body) compensation

    [<NoDynamicInvocation>]
    member inline _.Using(resource: 'R :> IAsyncDisposable | null, [<InlineIfLambda>] body: 'R -> seq<'T>) =
        RuntimeHelpers.EnumerateThenFinally (Seq.delay (fun () -> body resource)) (fun () ->
            if not (isNull (box resource)) then
                AsyncHelpers.Await(resource.DisposeAsync()))

    [<NoDynamicInvocation>]
    member inline this.For(source: IAsyncEnumerable<'T>, [<InlineIfLambda>] body: 'T -> seq<'U>) =
        Seq.delay (fun () ->
            let iterator = source.GetAsyncEnumerator(__runtimeAsyncSequenceCancellationToken ())

            this.Using(
                iterator,
                fun iterator ->
                    this.While(
                        (fun () -> AsyncHelpers.Await(iterator.MoveNextAsync())),
                        (fun () -> body iterator.Current)
                    )
            ))

    member inline this.YieldFrom(source: seq<'T>) =
        this.For(source, fun value -> this.Yield value)

    [<NoDynamicInvocation>]
    member inline this.YieldFrom(source: IAsyncEnumerable<'T>) =
        this.For(source, fun value -> this.Yield value)

module BuilderExtensions =
    let inline private start (awaiter: ^Awaiter) =
        Started(fun () ->
            let mutable awaiter = awaiter

            if not (^Awaiter: (member get_IsCompleted: unit -> bool) awaiter) then
                AsyncHelpers.UnsafeAwaitAwaiter awaiter

            (^Awaiter: (member GetResult: unit -> 'T) awaiter))

    type AwaitableBuilderBase with
        [<NoEagerConstraintApplication>]
        member inline _.Source(source: ^Awaitable) : Started<'T> =
            start (^Awaitable: (member GetAwaiter: unit -> ^Awaiter) source)

    type TaskBuilder with
        member inline _.Using(resource: 'R :> IDisposable | null, [<InlineIfLambda>] body: 'R -> 'T) =
            try
                body resource
            finally
                if not (isNull (box resource)) then
                    resource.Dispose()

    type TaskSeqBuilder with
        member inline _.Using(resource: 'R :> IDisposable | null, [<InlineIfLambda>] body: 'R -> seq<'T>) =
            RuntimeHelpers.EnumerateUsing resource body

        [<NoDynamicInvocation; NoEagerConstraintApplication>]
        member inline _.Source([<InlineIfLambda>] factory: Threading.CancellationToken -> ^Awaitable) : Started<'T> =
            start (
                ^Awaitable: (member GetAwaiter: unit -> ^Awaiter) (factory (__runtimeAsyncSequenceCancellationToken ()))
            )

/// <summary>Runtime-managed builders selected by --features:runtime-async=on in preview language mode.
/// The builders can also be selected by qualified name.</summary>
module TaskExpressions =
    let task = TaskBuilder()
    let backgroundTask = BackgroundTaskBuilder()
    let taskSeq = TaskSeqBuilder()
#endif
