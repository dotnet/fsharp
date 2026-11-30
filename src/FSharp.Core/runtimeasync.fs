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
    member inline _.Bind(source: Task<'T>, [<InlineIfLambda>] continuation: 'T -> 'U) =
        continuation (AsyncHelpers.Await source)

    member inline _.MergeSources(left: Task<'T>, right: Task<'U>) =
        Started(fun () -> struct (AsyncHelpers.Await left, AsyncHelpers.Await right))

/// <summary>Builds tasks whose suspension and resumption are managed by .NET.</summary>
/// <remarks>Requires .NET 11 or later.</remarks>
type TaskBuilder() =
    inherit AwaitableBuilderBase()

    member inline _.ReturnFrom(source: Task<'T>) =
        AsyncHelpers.Await source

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

    [<NoDynamicInvocation>]
    member inline this.YieldFrom(source: IAsyncEnumerable<'T>) =
        this.For(source, fun value -> this.Yield value)

module AwaitableSources =
    // The marker makes exact awaitable overloads outrank the SRTP fallback.
    type AwaitableFallback = class end

    type AwaitableSource =
        inherit AwaitableFallback

        static member inline Start(source: Task<'T>, _, _: AwaitableSource) =
            source.GetAwaiter()

        static member inline Start
            (source: Async<'T>, [<InlineIfLambda>] token: unit -> Threading.CancellationToken, _: AwaitableSource)
            =
            Async.StartImmediateAsTask(source, token ()).GetAwaiter()

        [<NoEagerConstraintApplication>]
        static member inline Start(source: ^Awaitable, _, _: AwaitableFallback) =
            (^Awaitable: (member GetAwaiter: unit -> ^Awaiter) source)

    let inline startWith
        (source: ^Source)
        ([<InlineIfLambda>] token: unit -> Threading.CancellationToken)
        (marker: ^Marker)
        : ^Awaiter =
        ((^Marker or ^Source): (static member Start:
            ^Source * (unit -> Threading.CancellationToken) * ^Marker -> ^Awaiter) (source, token, marker))

    type SequenceSource =
        inherit AwaitableSource

        [<NoEagerConstraintApplication>]
        static member inline Start
            (
                [<InlineIfLambda>] factory: Threading.CancellationToken -> ^Awaitable,
                [<InlineIfLambda>] token: unit -> Threading.CancellationToken,
                _: SequenceSource
            ) =
            startWith (factory (token ())) token Unchecked.defaultof<AwaitableSource>

    let inline taskAwaiter source =
        startWith source (fun () -> Async.DefaultCancellationToken) Unchecked.defaultof<AwaitableSource>

    [<NoDynamicInvocation>]
    let inline sequenceAwaiter source =
        startWith source (fun () -> __runtimeAsyncSequenceCancellationToken ()) Unchecked.defaultof<SequenceSource>

    // Keep suspension outside SRTP dispatch so non-optimizing builds can lower it.
    let inline await (value: ^Awaiter) =
        let mutable awaiter = value

        if not (^Awaiter: (member get_IsCompleted: unit -> bool) awaiter) then
            AsyncHelpers.UnsafeAwaitAwaiter awaiter

        (^Awaiter: (member GetResult: unit -> 'T) awaiter)

    let inline defer awaiter =
        Started(fun () -> await awaiter)

    let inline merge ([<InlineIfLambda>] left: Started<'T>) ([<InlineIfLambda>] right: Started<'U>) =
        Started(fun () -> struct (left.Invoke(), right.Invoke()))

module BuilderExtensions =
    open AwaitableSources

    type AwaitableBuilderBase with
        [<NoEagerConstraintApplication>]
        member inline _.Bind(source: ^Source, [<InlineIfLambda>] continuation: 'T -> 'U) =
            continuation (await (taskAwaiter source))

    type TaskBuilder with
        member inline _.Using(resource: 'R :> IDisposable | null, [<InlineIfLambda>] body: 'R -> 'T) =
            try
                body resource
            finally
                if not (isNull (box resource)) then
                    resource.Dispose()

        [<NoDynamicInvocation>]
        member inline this.For(source: IAsyncEnumerable<'T>, [<InlineIfLambda>] body: 'T -> unit) =
            this.Using(
                source.GetAsyncEnumerator(),
                fun iterator ->
                    while AsyncHelpers.Await(iterator.MoveNextAsync()) do
                        body iterator.Current
            )

        [<NoEagerConstraintApplication>]
        member inline _.ReturnFrom(source: ^Source) =
            await (taskAwaiter source)

        [<NoEagerConstraintApplication>]
        member inline _.MergeSources(left: ^Left, right: ^Right) =
            merge (defer (taskAwaiter left)) (defer (taskAwaiter right))

    type TaskSeqBuilder with
        member inline _.Using(resource: 'R :> IDisposable | null, [<InlineIfLambda>] body: 'R -> seq<'T>) =
            RuntimeHelpers.EnumerateUsing resource body

        member inline _.For(source: seq<'T>, [<InlineIfLambda>] body: 'T -> seq<'U>) =
            Seq.collect body source

        member inline this.YieldFrom(source: seq<'T>) =
            this.For(source, fun value -> this.Yield value)

        [<NoDynamicInvocation; NoEagerConstraintApplication>]
        member inline _.MergeSources(left: ^Left, right: ^Right) =
            merge (defer (sequenceAwaiter left)) (defer (sequenceAwaiter right))

    // Built-in awaits and merged delegates must outrank the SRTP fallback.
    [<AutoOpen>]
    module PreferredBuilderExtensions =
        type AwaitableBuilderBase with
            member inline _.Bind(source: ValueTask<'T>, [<InlineIfLambda>] continuation: 'T -> 'U) =
                continuation (AsyncHelpers.Await source)

            member inline _.Bind(source: ValueTask, [<InlineIfLambda>] continuation: unit -> 'T) =
                continuation (AsyncHelpers.Await source)

            // A plain Task overload also matches Task<'T>, hiding the continuation's input type.
            [<NoEagerConstraintApplication>]
            member inline _.Bind< ^Task, ^Awaiter, 'T
                when ^Task :> Task
                and ^Task: (member GetAwaiter: unit -> ^Awaiter)
                and ^Awaiter: (member GetResult: unit -> unit)>
                (source: ^Task, [<InlineIfLambda>] continuation: unit -> 'T)
                =
                continuation (AsyncHelpers.Await(source :> Task))

        type TaskBuilder with
            member inline _.ReturnFrom(source: ValueTask<'T>) =
                AsyncHelpers.Await source

            member inline _.ReturnFrom(source: ValueTask) =
                AsyncHelpers.Await source

            member inline _.ReturnFrom(source: Task) =
                AsyncHelpers.Await source

            member inline _.Bind([<InlineIfLambda>] source: Started<'T>, [<InlineIfLambda>] continuation: 'T -> 'U) =
                continuation (source.Invoke())

            [<NoEagerConstraintApplication>]
            member inline _.MergeSources([<InlineIfLambda>] left: Started<'T>, right: ^Right) =
                merge left (defer (taskAwaiter right))

            [<NoEagerConstraintApplication>]
            member inline _.MergeSources(left: ^Left, [<InlineIfLambda>] right: Started<'U>) =
                merge (defer (taskAwaiter left)) right

            member inline _.MergeSources([<InlineIfLambda>] left: Started<'T>, [<InlineIfLambda>] right: Started<'U>) =
                merge left right

            member inline _.MergeSources(left: ValueTask<'T>, right: Task<'U>) =
                Started(fun () -> struct (AsyncHelpers.Await left, AsyncHelpers.Await right))

            member inline _.MergeSources(left: Task<'T>, right: ValueTask<'U>) =
                Started(fun () -> struct (AsyncHelpers.Await left, AsyncHelpers.Await right))

            member inline _.MergeSources(left: ValueTask, right: Task<'U>) =
                Started(fun () -> struct (AsyncHelpers.Await left, AsyncHelpers.Await right))

            member inline _.MergeSources(left: Task<'T>, right: ValueTask) =
                Started(fun () -> struct (AsyncHelpers.Await left, AsyncHelpers.Await right))

        type TaskSeqBuilder with
            [<NoDynamicInvocation>]
            member inline _.Bind(source: Async<'T>, [<InlineIfLambda>] continuation: 'T -> 'U) =
                let started =
                    Async.StartImmediateAsTask(source, __runtimeAsyncSequenceCancellationToken ())

                continuation (AsyncHelpers.Await started)

            member inline _.Bind([<InlineIfLambda>] source: Started<'T>, [<InlineIfLambda>] continuation: 'T -> 'U) =
                continuation (source.Invoke())

            [<NoDynamicInvocation; NoEagerConstraintApplication>]
            member inline _.Bind
                (
                    [<InlineIfLambda>] factory: Threading.CancellationToken -> ^Awaitable,
                    [<InlineIfLambda>] continuation: 'T -> 'U
                ) =
                continuation (await (sequenceAwaiter factory))

            [<NoDynamicInvocation; NoEagerConstraintApplication>]
            member inline _.MergeSources([<InlineIfLambda>] left: Started<'T>, right: ^Right) =
                merge left (defer (sequenceAwaiter right))

            [<NoDynamicInvocation; NoEagerConstraintApplication>]
            member inline _.MergeSources(left: ^Left, [<InlineIfLambda>] right: Started<'U>) =
                merge (defer (sequenceAwaiter left)) right

            member inline _.MergeSources([<InlineIfLambda>] left: Started<'T>, [<InlineIfLambda>] right: Started<'U>) =
                merge left right

/// <summary>Runtime-managed builders selected by --features:runtime-async=on in preview language mode.
/// The builders can also be selected by qualified name.</summary>
module TaskExpressions =
    let task = TaskBuilder()
    let backgroundTask = BackgroundTaskBuilder()
    let taskSeq = TaskSeqBuilder()
#endif
