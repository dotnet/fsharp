module LanguageServer.TelemetryProtocolTests

open System
open System.Collections.Concurrent
open System.IO
open System.Threading.Tasks

open Microsoft.Extensions.DependencyInjection
open Microsoft.VisualStudio.LanguageServer.Protocol

open FSharp.Compiler.CodeAnalysis.Workspace
open FSharp.Compiler.LanguageServer
open FSharp.Compiler.LanguageServer.Handlers
open StreamJsonRpc
open Xunit

open LanguageServer.ProtocolHelpers

#nowarn "57"

type private RecordingTelemetry(?throwOnSemanticEvent: bool) =
    let events = ConcurrentQueue<string * (string * obj) array>()
    let faults = ConcurrentQueue<string>()
    member _.Events = events.ToArray()
    member _.Faults = faults.ToArray()

    interface ILspTelemetry with
        member _.ReportEvent(name, props) =
            if name = TelemetryEvents.GetSemanticTokens && defaultArg throwOnSemanticEvent false then
                failwith "Telemetry publisher failed"

            events.Enqueue(name, props)

        member _.ReportEventWithDuration(name, props) =
            NullTelemetry.Instance.ReportEventWithDuration(name, props)

        member _.ReportFault(name, _, _) = faults.Enqueue name

let private createClient (telemetry: RecordingTelemetry) =
    createLanguageServerWithServices (FSharpWorkspace()) None ignore (fun services ->
        services.AddSingleton<ILspTelemetry>(telemetry) |> ignore)

let private measurements (telemetry: RecordingTelemetry) =
    telemetry.Events
    |> Array.choose (fun (name, props) ->
        if name = TelemetryEvents.GetSemanticTokens then Some(Map.ofArray props) else None)

[<Theory>]
[<InlineData(false, false)>]
[<InlineData(false, true)>]
[<InlineData(true, false)>]
[<InlineData(true, true)>]
let ``Semantic request telemetry distinguishes registered and synthetic projects`` rangeRequest inProject =
    task {
        let telemetry = RecordingTelemetry()
        let! client = createClient telemetry
        let content = "module M\nlet value = 1"
        let uri =
            if inProject then
                setupSingleFileProject client content
            else
                Uri(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".fs"))

        do! openDocument client uri content 1
        do! waitUntil (fun () -> client.Workspace.Query.GetProjectSnapshotsForFile(uri).Length > 0)
        let! response =
            if rangeRequest then
                pullSemanticTokensRange client uri (Range(Start = Position(Line = 0), End = Position(Line = 1, Character = 13)))
            else
                pullSemanticTokensFull client uri

        Assert.NotEmpty(response.Data)
        let props = Assert.Single(measurements telemetry)
        Assert.Equal(box "completed", props["outcome"])
        Assert.Equal(box true, props["semantic_data_available"])
        Assert.Equal(box (not inProject), props["synthetic_project"])
        Assert.Equal(box true, props["isOpenDocument"])
        Assert.Equal(box content.Length, props["document_length"])
        Assert.Equal(box (response.Data.Length / 5), props["token_count"])
        Assert.Equal(box (if rangeRequest then "range" else "full"), props["request_kind"])
        Assert.True(unbox<int64> props["provider_duration_ms"] >= unbox<int64> props["duration_ms"])
        Assert.False(props.ContainsKey "cacheHit")
    }

[<Fact>]
let ``No source and empty responses have distinct outcomes`` () =
    task {
        let telemetry = RecordingTelemetry()
        let! client = createClient telemetry
        let missing = Uri(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".fs"))
        let! noSource = pullSemanticTokensFull client missing
        Assert.Empty(noSource.Data)
        let empty = setupSingleFileProject client ""
        do! openDocument client empty "" 1
        let! emptyResponse = pullSemanticTokensFull client empty
        Assert.Empty(emptyResponse.Data)
        let events = measurements telemetry
        Assert.Equal(box "no_source", events[0]["outcome"])
        Assert.Equal(box "completed", events[1]["outcome"])
    }

[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``Range telemetry sends positions only for multi-line ranges`` (singleLine: bool) =
    task {
        let telemetry = RecordingTelemetry()
        let! client = createClient telemetry
        let content = "module M\nlet value = 1"
        let uri = setupSingleFileProject client content
        do! openDocument client uri content 1

        let range =
            if singleLine then
                Range(Start = Position(Line = 1, Character = 4), End = Position(Line = 1, Character = 9))
            else
                Range(Start = Position(Line = 0), End = Position(Line = 1, Character = 13))

        let! _ = pullSemanticTokensRange client uri range
        let props = Assert.Single(measurements telemetry)
        Assert.Equal(singleLine, props.ContainsKey "textSpanLength")

        for name in [ "range_start_line"; "range_start_character"; "range_end_line"; "range_end_character" ] do
            Assert.Equal(not singleLine, props.ContainsKey name)
    }

[<Fact>]
let ``Delta semantic token telemetry records delta outcome and edit size`` () =
    task {
        let telemetry = RecordingTelemetry()
        let! client = createClient telemetry
        let initial = "module M\nlet a = 1\nlet b = a + 2"
        let uri = setupSingleFileProject client initial
        let! first = openAndPullSemanticTokens client uri initial

        let! _ = pullSemanticTokensDelta client uri first.ResultId
        let! unknownResponse = pullSemanticTokensDelta client uri "unknown-id"
        do! changeDocument client uri "type T = A | B" 2
        let! _ = pullSemanticTokensDelta client uri unknownResponse.First.ResultId

        let deltaEvents =
            measurements telemetry
            |> Array.filter (fun p -> p["request_kind"] = box "delta")

        Assert.Equal(3, deltaEvents.Length)
        Assert.Equal(box "edits", deltaEvents[0]["delta_result"])
        Assert.Equal(box 0, deltaEvents[0]["edit_data_length"])
        Assert.Equal(box "unknown_previous", deltaEvents[1]["delta_result"])
        Assert.False(deltaEvents[1].ContainsKey "edit_data_length")
        Assert.Equal(box "full_fallback", deltaEvents[2]["delta_result"])
        Assert.False(deltaEvents[2].ContainsKey "edit_data_length")
    }

[<Fact>]
let ``Open state follows document notifications and close`` () =
    task {
        let telemetry = RecordingTelemetry()
        let! client = createClient telemetry
        let uri = setupSingleFileProject client "module M\nlet x = 1"
        do! openDocument client uri "module M\nlet x = 1" 1
        let! _ = pullSemanticTokensFull client uri
        do! changeDocument client uri "module M\nlet x = 2" 2
        let! _ = pullSemanticTokensFull client uri
        do! closeDocument client uri
        let! _ = pullSemanticTokensFull client uri
        Assert.Equal<bool>([| true; true; false |], measurements telemetry |> Array.map (fun p -> unbox p["isOpenDocument"]))
    }

[<Fact>]
let ``A telemetry failure does not change semantic responses`` () =
    task {
        let! client = createClient (RecordingTelemetry(throwOnSemanticEvent = true))
        let content = "module M\nlet value = 1"
        let uri = setupSingleFileProject client content
        do! openDocument client uri content 1
        let! response = pullSemanticTokensFull client uri
        Assert.NotEmpty(response.Data)
    }

[<Fact>]
let ``Failed semantic requests still record their terminal outcome`` () =
    task {
        let telemetry = RecordingTelemetry()
        let! client = createClient telemetry
        let uri = setupSingleFileProject client "module M\nlet value = 1"
        File.Delete(uri.LocalPath)
        let! _ = Assert.ThrowsAsync<RemoteInvocationException>(fun () -> pullSemanticTokensFull client uri :> Task)
        Assert.Equal(box "faulted", (Assert.Single(measurements telemetry))["outcome"])
    }

let private refreshOutcome (telemetry: RecordingTelemetry) =
    let tryFind () =
        telemetry.Events
        |> Array.tryPick (fun (name, props) ->
            let props = Map.ofArray props
            if name = TelemetryEvents.SetActiveProjectContext && props.ContainsKey "attempts" then Some props else None)
    task {
        do! waitUntil (fun () -> (tryFind ()).IsSome)
        return (tryFind ()).Value
    }

let private createRefreshClient (telemetry: RecordingTelemetry) (refresh: Delegate) retryDelays attemptTimeout =
    createLanguageServerWithServices
        (FSharpWorkspace())
        None
        (fun rpc -> rpc.AddLocalRpcMethod("workspace/semanticTokens/refresh", refresh))
        (fun services ->
            services.AddSingleton<ILspTelemetry>(telemetry) |> ignore
            withRefreshOptions TimeSpan.Zero retryDelays attemptTimeout services)

let private switchContext (client: TestRpcClient) =
    task {
        let uri, first, second = setupMultiTargetLikeProject client "module M\nlet value = 1" "multi.fsproj" "NET8" "NET9"
        let! accepted = setActiveProjectContext client uri first
        Assert.True(accepted)
        return uri, second
    }

[<Theory>]
[<InlineData(1, "refreshed", 2)>]
[<InlineData(3, "refresh_failed", 3)>]
let ``Failed semantic token refreshes are retried after the context switch is accepted`` (failures: int, outcome: string, attempts: int) =
    task {
        let telemetry = RecordingTelemetry()
        let calls = ref 0
        let refresh = Action(fun () -> if Threading.Interlocked.Increment(&calls.contents) <= failures then failwith "Refresh failed")
        let! client = createRefreshClient telemetry refresh [ TimeSpan.Zero; TimeSpan.Zero ] (TimeSpan.FromSeconds 30.)
        let! _ = switchContext client
        let! props = refreshOutcome telemetry
        Assert.Equal(box outcome, props["outcome"])
        Assert.Equal(box attempts, props["attempts"])
        Assert.Equal(attempts, calls.Value)
        Assert.Equal((if outcome = "refresh_failed" then 1 else 0), telemetry.Faults.Length)
        Assert.Contains(telemetry.Events, fun (name, props) ->
            name = TelemetryEvents.SetActiveProjectContext && Map.ofArray props = Map [ "outcome", box "selected" ])
    }

[<Fact>]
let ``Unanswered semantic token refreshes time out without blocking later refreshes`` () =
    task {
        let telemetry = RecordingTelemetry()
        let calls = ref 0
        let cancellations = ref 0
        let refresh =
            Func<Threading.CancellationToken, Task>(fun cancellationToken ->
                Threading.Interlocked.Increment(&calls.contents) |> ignore
                cancellationToken.Register(fun () -> Threading.Interlocked.Increment(&cancellations.contents) |> ignore) |> ignore
                TaskCompletionSource().Task)
        let! client = createRefreshClient telemetry refresh [] (TimeSpan.FromMilliseconds 200.)
        let! uri, second = switchContext client
        let! props = refreshOutcome telemetry
        Assert.Equal(box "refresh_failed", props["outcome"])
        Assert.Equal(box 1, props["attempts"])
        Assert.Equal(TelemetryEvents.SetActiveProjectContext, Assert.Single(telemetry.Faults))
        do! waitUntil (fun () -> cancellations.Value = 1)
        let! accepted = setActiveProjectContext client uri second
        Assert.True(accepted)
        do! waitUntil (fun () -> calls.Value = 2)
    }

[<Fact>]
let ``Missing semantic token refresh method does not disconnect the server`` () =
    task {
        let telemetry = RecordingTelemetry()
        let! client = createClient telemetry
        let! uri, _ = switchContext client
        let! props = refreshOutcome telemetry
        Assert.Equal(box "refresh_unsupported", props["outcome"])
        Assert.Empty(telemetry.Faults)
        let! tokens = pullSemanticTokensFull client uri
        Assert.NotEmpty(tokens.Data)
    }

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Shutdown stops pending semantic token refreshes`` (inFlight: bool) =
    task {
        let telemetry = RecordingTelemetry()
        let calls = ref 0
        let refresh =
            Func<Task>(fun () ->
                Threading.Interlocked.Increment(&calls.contents) |> ignore
                TaskCompletionSource().Task)
        let! client =
            createLanguageServerWithServices
                (FSharpWorkspace())
                None
                (fun rpc -> rpc.AddLocalRpcMethod("workspace/semanticTokens/refresh", refresh))
                (fun services ->
                    services.AddSingleton<ILspTelemetry>(telemetry) |> ignore
                    let delay = if inFlight then TimeSpan.Zero else TimeSpan.FromMinutes 10.
                    withRefreshOptions delay [ TimeSpan.Zero ] (TimeSpan.FromMinutes 10.) services)
        let! _ = switchContext client
        if inFlight then
            do! waitUntil (fun () -> calls.Value = 1)

        do! client.JsonRpc.InvokeAsync("shutdown")
        do! client.JsonRpc.NotifyAsync("exit")
        do! client.JsonRpc.Completion.WaitAsync(TimeSpan.FromSeconds 30.)
        do! Task.Delay 100
        Assert.Equal((if inFlight then 1 else 0), calls.Value)
        Assert.Empty(telemetry.Faults)
        Assert.DoesNotContain(telemetry.Events, fun (_, props) -> (Map.ofArray props).ContainsKey "attempts")
    }
