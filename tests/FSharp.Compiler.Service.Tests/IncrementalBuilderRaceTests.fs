// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.IncrementalBuilderRaceTests

open System
open System.IO
open System.Collections.Concurrent
open System.Threading
open System.Threading.Tasks
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text
open FSharp.Compiler.Service.Tests.Common
open FSharp.Test.Assert
open Xunit

// A private checker on a temp project of five files: the incremental builder is what is under test.
let private withTempProject (test: FSharpChecker -> FSharpProjectOptions -> string[] -> unit) =
    let checker = FSharpChecker.Create(useTransparentCompiler = false)

    let dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    Directory.CreateDirectory dir |> ignore

    try
        let fileNames = [| for i in 1 .. 5 -> Path.Combine(dir, $"File{i}.fs") |]
        fileNames |> Array.iteri (fun i fileName -> File.WriteAllText(fileName, $"module File{i + 1}\nlet x = 1\n"))

        let dllName = Path.Combine(dir, "Project.dll")
        let projFileName = Path.Combine(dir, "Project.fsproj")
        let args = mkProjectCommandLineArgs (dllName, fileNames)
        let options = { checker.GetProjectOptionsFromCommandLineArgs(projFileName, args) with SourceFiles = fileNames }
        test checker options fileNames
    finally
        try Directory.Delete(dir, true) with _ -> ()

[<Fact>]
let ``Concurrent requests after a file change type check each file once`` () =
    withTempProject <| fun checker options fileNames ->
        let checkCounts = ConcurrentDictionary<string, int>()
        checker.FileChecked.Add(fun (fileName, _) -> checkCounts.AddOrUpdate(fileName, 1, (fun _ n -> n + 1)) |> ignore)

        let checkedFiles () =
            checkCounts |> Seq.map (fun kv -> Path.GetFileName kv.Key, kv.Value) |> Seq.sortBy fst |> List.ofSeq

        checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate |> ignore
        checkedFiles () |> shouldEqual [ for i in 1 .. 5 -> $"File{i}.fs", 1 ]

        // Invalidate the whole chain by touching the first file, then hit the builder with many concurrent requests.
        // Each of them used to re-stamp the files from the same stale snapshot and build its own chain of bound models.
        checkCounts.Clear()
        File.SetLastWriteTimeUtc(fileNames[0], DateTime.UtcNow.AddSeconds 2.0)

        Seq.init 50 (fun _ -> checker.ParseAndCheckProject options |> Async.Ignore)
        |> Async.Parallel
        |> Async.RunSynchronouslyImmediate
        |> ignore

        checkedFiles () |> shouldEqual [ for i in 1 .. 5 -> $"File{i}.fs", 1 ]

[<Fact>]
let ``Parse results the caller retains are served from the cache after a collection`` () =
    let checker = FSharpChecker.Create(useTransparentCompiler = false)

    // One file more than the cache holds strongly, so the oldest entry is only reachable through its result.
    let fileNames =
        [| for i in 1 .. EnvMisc.parseFileCacheSize + 1 -> Path.GetFullPath $"CacheProbe{i}.fs" |]

    let options = { FSharpParsingOptions.Default with SourceFiles = fileNames }
    let sourceText = SourceText.ofString "module CacheProbe\nlet value = 1\n"

    let parse fileName =
        checker.ParseFile(fileName, sourceText, options, cache = true) |> Async.RunSynchronouslyImmediate

    let retained = fileNames |> Array.map parse

    GC.Collect()
    GC.WaitForPendingFinalizers()
    GC.Collect()

    Object.ReferenceEquals(retained[0], parse fileNames[0]) |> shouldBeTrue
    GC.KeepAlive retained

#nowarn "57" // NotifyFileChanged is experimental
let private builderOperation (checker: FSharpChecker) options (fileName: string) operation =
    match operation with
    | "NotifyFileChanged" -> checker.NotifyFileChanged(fileName, options)
    | "ParseAndCheckFileInProject" ->
        async {
            let! _, answer = checker.ParseAndCheckFileInProject(fileName, 0, SourceText.ofString $"{File.ReadAllText fileName}// {Guid.NewGuid()}", options)
            answer.IsSucceeded |> shouldBeTrue
        }
    | _ -> checker.ParseAndCheckProject options |> Async.Ignore
#warnon "57"

let private timeout = TimeSpan.FromSeconds 30.0

let private shouldCompleteWithin30s (computation: Async<unit>) =
    (Async.StartAsTask computation).Wait timeout |> shouldBeTrue

let private startCancelled (computation: Async<unit>) (cts: CancellationTokenSource) =
    Async.StartAsTask(computation, cancellationToken = cts.Token).ContinueWith(fun (t: Task) ->
        if t.IsFaulted then
            for e in t.Exception.Flatten().InnerExceptions do
                Assert.IsAssignableFrom<OperationCanceledException> e |> ignore)

// https://github.com/dotnet/fsharp/issues/21111
[<Theory>]
[<InlineData "NotifyFileChanged">]
[<InlineData "ParseAndCheckFileInProject">]
[<InlineData "ParseAndCheckProject">]
let ``Cancelled requests do not leave the incremental builder locked`` (operation: string) =
    withTempProject <| fun checker options fileNames ->
        let run = builderOperation checker options fileNames[0] operation
        let warmUp = checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate
        warmUp.HasCriticalErrors |> shouldBeFalse
        let rnd = Random 21111

        // Overlapping requests make the semaphore grant a waiter on another thread while its cancellation lands.
        for _ in 1 .. 500 do
            let tokenSources = Array.init 8 (fun _ -> new CancellationTokenSource())
            let requests = tokenSources |> Array.map (startCancelled run)

            for cts in tokenSources do
                Thread.SpinWait(rnd.Next 5000)
                cts.Cancel()

            Task.WaitAll(requests, timeout) |> shouldBeTrue
            tokenSources |> Array.iter _.Dispose()

        [ for i in 1 .. 50 -> async {
              use cts = new CancellationTokenSource(i % 10)
              do! startCancelled run cts |> Async.AwaitTask
          } ]
        |> Async.Parallel
        |> Async.Ignore
        |> shouldCompleteWithin30s

        shouldCompleteWithin30s run

// https://github.com/dotnet/fsharp/issues/21111
[<Fact>]
let ``The builder lock is released when cancellation lands right after it is taken`` () =
    use semaphore = new SemaphoreSlim(1, 1)
    use cts = new CancellationTokenSource()
    let release () = semaphore.Release() |> ignore

    let enterThenCancel (ct: CancellationToken) =
        let entered = semaphore.WaitAsync ct
        cts.Cancel()
        entered

    let cancelled = IncrementalBuild.withLock enterThenCancel release (async { failwith "Ran under a cancelled token" })
    Assert.ThrowsAny<OperationCanceledException>(fun () -> Async.RunSynchronously(cancelled, cancellationToken = cts.Token)) |> ignore

    IncrementalBuild.withLock semaphore.WaitAsync release (async { return () }) |> shouldCompleteWithin30s

// https://github.com/dotnet/fsharp/issues/21111
[<Fact>]
let ``A cancelled queued waiter leaves the lock with its holder`` () =
    use semaphore = new SemaphoreSlim(0, 1)
    use cts = new CancellationTokenSource()

    // The semaphore starts held, so the acquisition queues before it is cancelled.
    // Settling it here makes withLock decide whether to release before the count is checked.
    let queueThenCancel (ct: CancellationToken) =
        let entered = semaphore.WaitAsync ct
        cts.Cancel()
        entered.ContinueWith(ignore).Wait timeout |> shouldBeTrue
        entered

    let waiting = IncrementalBuild.withLock queueThenCancel (fun () -> semaphore.Release() |> ignore) (async { failwith "Ran without the lock" })
    let task = Async.StartAsTask(waiting, cancellationToken = cts.Token)

    (task :> Task).ContinueWith(ignore).Wait timeout |> shouldBeTrue
    task.IsCanceled |> shouldBeTrue
    semaphore.CurrentCount |> shouldEqual 0

// https://github.com/dotnet/fsharp/issues/21111
[<Fact>]
let ``Cancellation does not block on an acquisition that is still pending`` () =
    use semaphore = new SemaphoreSlim(0, 1)
    use cts = new CancellationTokenSource()
    use released = new SemaphoreSlim(0)

    // The acquisition ignores the token, so it stays queued after cancellation lands.
    let enterThenCancel (_: CancellationToken) =
        let entered = semaphore.WaitAsync()
        cts.Cancel()
        entered

    let cancelled = IncrementalBuild.withLock enterThenCancel (fun () -> released.Release() |> ignore) (async { failwith "Ran under a cancelled token" })

    // The caller's scheduler stays busy until the lock is freed, so the release must not be queued to it.
    let started = TaskCompletionSource<Task<unit>>()

    let freedWhileCallerBusy () =
        started.SetResult(Async.StartImmediateAsTask(cancelled, cts.Token))
        released.Wait timeout

    let exclusive = ConcurrentExclusiveSchedulerPair().ExclusiveScheduler
    let worker = Task.Factory.StartNew(freedWhileCallerBusy, CancellationToken.None, TaskCreationOptions.None, exclusive)

    try
        started.Task.Wait timeout |> shouldBeTrue
        let task = started.Task.Result
        (task :> Task).ContinueWith(ignore, TaskScheduler.Default).Wait timeout |> shouldBeTrue
        task.IsCanceled |> shouldBeTrue
    finally
        semaphore.Release() |> ignore
        worker.Wait timeout |> ignore

    worker.IsCompleted |> shouldBeTrue
    worker.Result |> shouldBeTrue
