---
title: F# LSP
category: Language Service Internals
categoryindex: 300
index: 500
---
# F# LSP

F# LSP support design proposal. To be expanded as we learn more / settle on things.

## Table of contents

- [F# LSP](#f-lsp)
  - [Table of contents](#table-of-contents)
  - [Goals / Requirements](#goals--requirements)
  - [Overview](#overview)
  - [Components](#components)
    - [FsLSP](#fslsp)
      - [FsLSPServer](#fslspserver)
      - [Workspace State Management](#workspace-state-management)
        - [Things to keep track of:](#things-to-keep-track-of)
      - [Project model](#project-model)
      - [Example sequence diagram](#example-sequence-diagram)
      - [Concurrency and cancellation](#concurrency-and-cancellation)
      - [Request tracking](#request-tracking)
      - [Configuration updates](#configuration-updates)
      - [Extensibility](#extensibility)
      - [Release process](#release-process)
    - [NewVsix](#newvsix)
    - [FCS](#fcs)
  - [LSP library](#lsp-library)
    - [Candidates](#candidates)
  - [LSP client (?)](#lsp-client-)
  - [Diagnostic mode](#diagnostic-mode)
  - [LSIF](#lsif)
  - [Performance](#performance)
  - [Analyzers \& Refactoring support](#analyzers--refactoring-support)
  - [Mixed F# / C# solutions](#mixed-f--c-solutions)
  - [Multiple workspace support](#multiple-workspace-support)
  - [Action plan](#action-plan)
    - [Phase 0](#phase-0)
    - [Phase 1](#phase-1)
    - [Phase 2 - 5](#phase-2---5)
  - [LSP Endpoints](#lsp-endpoints)


## Goals / Requirements

- Fully featured F# LSP server implementation that can be used by any editor
  - Can be used as a library (with optional customization) or executable
  - Independent of any particular project system - this needs to be handled by the client
  - Target LSP protocol version 3.17 (at least initially, we can upgrade as we go)
  - Support all useful LSP APIs
  - Support for analyzers
  - Support for code fixes and refactoring
  - Support for mixed F# / C# solutions (being able to delegate to C# LSP server)
  - Good performance
  - Support for multiple workspaces
  - Support for LSIF
- Visual Studio extension that will use the LSP server

## Overview

```mermaid

graph TD

VS(VS) -->|VS LSP client| NewVsix("NewVsix (Out-of-process)")

VsCode(VS Code) --> Ionide(Ionide/FSAC)

Vim(Vim) --> Ionide(Ionide/FSAC)

FsLSPServer(FsLSP Server)

NewVsix --> ProjectQuery(Project Query API)
NewVsix --> FsLSP

FsLSPServer --> FsLSP



subgraph FsLSP
ProjectModel(Project Model)
WorkspaceStateManagement(Workspace State Management)
LSPLibrary(LSP Library)
end

FsLSP --> FCS

Ionide --> FsLSPServer
Ionide --> ProjInfo(ProjInfo)

style VS stroke-dasharray: 2 4
style Vim stroke-dasharray: 2 4
style VsCode stroke-dasharray: 2 4
style Ionide stroke-dasharray: 2 4
style ProjInfo stroke-dasharray: 2 4
style LSPLibrary stroke-dasharray: 2 4
style ProjectQuery stroke-dasharray: 2 4

```



| Component | Description | Release Process |
| --- | --- | --- |
| FCS | F# Compiler Service | Nuget |
| **FsLSP** | The F# LSP library. This can be used to create an LSP server.  | Nuget |
| - **FsLSPServer** | The F# LSP server. An executable that can be started and will process LSP calls. Thin wrapper around FsLSP. | with **FsLSP** |
|  - **Workspace State Management** | A system for keeping a "current snapshot" of projects the user is working with |  |
|  - **Project Model** | A model for a project system we will use since we can't be tied to any particular one | |
|  - LSP Library | A ready made library we will hopefully find to simplify LSP server development |  |
| **NewVsix** | The new VS Extension which will be powered by LSP | with VS |


## Components

### FsLSP

The library containing the LSP functionality. Can be used to create an LSP server by adding the transport layer.

#### FsLSPServer

The LSP server executable using STD IN/OUT for transport.

Will be packaged with FsLSP and available as a dotnet tool (?)

It should always target the latest .NET runtime.

#### Visual Studio provider selection

`fsharp.semanticClassificationProvider` selects `old` (the in-process classifier)
or `lsp`. The default, `unset`, resolves to `old` at read time without writing
that fallback to user settings, preserving the distinction between an explicit
choice and the default for telemetry and controlled rollouts.

Restart Visual Studio after changing the provider. Unless the effective provider
is `lsp`, the language server stays disabled: no LSP workspace, project
subscriptions, document synchronization, or active-project-context forwarding is
started. Exposure telemetry still records both providers, including `unset`.

With `lsp`, legacy classification remains enabled for closed documents, documents
in workspaces other than Host and Miscellaneous Files (including code-fix and
rename previews), and documents of the F# Miscellaneous Files and metadata
projects (scripts and loose files outside any `.fsproj`, and metadata-as-source),
which the server cannot classify semantically yet (dotnet/fsharp#20972). Find All
References result lines for other documents that are open in Host or Miscellaneous
Files remain without semantic coloring; LSP startup failure or a server crash does
not enable legacy classification for those documents.

#### Transport and serialization

The standalone server uses header-delimited JSON-RPC on standard input/output; logs
are written to standard error. The Visual Studio host uses the same protocol over
an in-memory duplex stream. Both use `SystemTextJsonFormatter`, and CLaSP receives
the formatter's `JsonSerializerOptions` so request deserialization uses the same
converters as the transport.

The protocol packages supply System.Text.Json attributes and converters for URIs,
sum types, and other LSP values. Local converters preserve the five Visual Studio
extension mappings (diagnostics, locations, server capabilities, symbol information,
and text-document identifiers), including diagnostic project information and
`_vs_projectContext`. LSP requests and notifications carry a single parameter object,
not a positional argument array.

Visual Studio's existing F# navigation bar changes Roslyn's active document
context rather than the LSP client's navigation-bar context. The in-process
editor forwards those changes to `textDocument/fsharp/setActiveProjectContext`,
with the document URI, project file and output file. Unaccepted sends are retried
for about a minute, since the first context change usually precedes the language
client's startup, and every open document's context is sent again when the
language client loads, since a restarted server has lost them. Semantic-token requests
without `_vs_projectContext` use that per-document selection; explicit request
contexts still take precedence. A changed selection is recorded before the
handler returns, and `workspace/semanticTokens/refresh`, when supported by the
client, is then sent from a separate queue rather than awaited inside the
request, so a client may re-pull tokens before replying. Switches made within
100 ms, or while a refresh is in flight, coalesce into one more refresh. Each
attempt times out after 10 seconds; failed or timed-out attempts are retried
after 0.5 and 2 seconds, a client without the method is not asked again, and
shutdown cancels pending refreshes. Closing the
document clears the selection. Inactive conditional-compilation regions are
returned as `excluded code` tokens.
Semantic-token requests capture the document's project snapshot and active
context when the request queue dequeues them, so later edits cannot change the
text or classifications a response is computed from. Mutating requests do not
cancel in-flight reads. A request without `_vs_projectContext` whose active
context changes before it responds fails with `ContentModified` (-32801), so a
completed request cannot reapply classifications from the previous context.

Semantic-token overlap resolution checks accepted tokens on the same line only.
Range requests normalize semantic classifications only on requested lines and
scan the lexer from the start to preserve multiline string/comment state, stopping
at the range's last line. Token processing observes request cancellation per line.

Full semantic-token responses include a monotonically increasing `resultId` and
the server advertises `full.delta = true` whenever semantic tokens are enabled.
`SemanticTokensResultCache` retains the last two full token payloads per document
(keyed by path, independent of project context, and cleared on `textDocument/didClose`)
so `textDocument/semanticTokens/full/delta` can diff against either the latest
result or the one before it. Results are cached only after the active-context
check succeeds, so a `ContentModified` failure never evicts the client's base
result. Deltas are computed as a single token-aligned edit by trimming the common
prefix and suffix; when `previousResultId` is unknown or the edit's replacement
data is not smaller than the full payload, the handler falls back to a full
`SemanticTokens` response.

CLaSP is centrally managed through `eng/Packages.props` and tracked as a Roslyn
dependency in `eng/Version.Details.xml` and `eng/Version.Details.props`, with the same
version and source commit as the other Roslyn packages.

#### Highlighting telemetry

The F# editor posts `dotnet/fsharp/semantichighlighting/exposure` once per
eligible devenv lifetime when an F# document view opens, or telemetry is enabled
while one is open. This includes scripts,
legacy/default selections, and LSP selections whose server fails to initialize.
It does not wait for or activate the LSP server.

Properties use the `dotnet.fsharp.` prefix:

| Property | Meaning |
|---|---|
| `schema_version` | `1` for this contract |
| `rollout_session_id` | Random, process-lifetime correlation ID; never persisted |
| `setting_value` | `old`, `lsp`, `unset`, `unrecognized`, or `unavailable` |
| `resolved_provider` | Selection after applying the existing fallback: `old` or `lsp` |

`dotnet/fsharp/semantichighlighting/providerstate` separately records actual
legacy `enabled`/`fallback_only` decisions and LSP `ready`/`disabled`/`unavailable`
states, with the same correlation ID. These state records are deduplicated
per provider/state, not counted as new sessions. Selection is not evidence
that a server started, returned semantic data, or applied colors in the editor.
Construction-time settings can disagree after a setting changes; these
records do not implement live provider switching.
`fallback_only` means legacy classification is restricted to the documents listed
above under the `lsp` selection;
legacy detail events are emitted only for requests that enter that classifier.

All telemetry added by this implementation, including exposure, provider state,
lifecycle summaries, measurements, and faults, requires the F# additional-telemetry
checkbox to be checked **or** the VS telemetry session to identify a
Microsoft-internal user. Transparent Compiler use alone does not enable it.
VS-wide consent, sampling, and deduplication still apply. Other legacy features
and client-owned telemetry retain their existing policy. Suppressed exposure and
state records do not consume their one-time guards; opting in with an open F#
view can produce the session's exposure.

The in-process host sends `fsharp/telemetry/configure` through the existing
general broker to already-initialized servers, without activating a server.
Parameters are `RolloutSessionId`,
`Generation`, and `Enabled`; the reply contains the accepted `Generation`
and actual `SemanticTokensEnabled` capability. `Enabled` carries the combined
checkbox/Microsoft-internal policy. Policy generations reject stale updates.
Non-internal LSP users require a known enabled policy; internal users bypass
that wait. The latest policy is checked at publication, including scopes already
in flight. LSP-selected views
use a bounded, cancellable startup retry because client loading can precede
initialization. Consent updates are forwarded independently of the current
provider selection; same-host reconnects retain the accepted policy, while
new clients and view focus reapply it. Standalone servers retain the no-op
sink. This request is independent of project-context selection and does not
require an output path.

Consent forwarding and client-load observation belong to a shared editor service,
not a document view. Closing the last F# view removes only view-owned exposure,
focus, and project-context handlers; checkbox updates still reach an already
running server. Disposing the service unsubscribes its settings observer and
cancels/drains forwarding work without retaining closed views.

Existing detail event names are retained:

| Event | Property prefix | Existing duration |
|---|---|---|
| `dotnet/fsharp/addsemanticclassifications` | `dotnet.fsharp.` | `vs_event_duration_ms`: work after the editor-cache lookup |
| `vs/fsharp/lsp/getsemantictokens` | `vs.fsharp.` | `duration_ms`: semantic-token handler work |

Both add `schema_version`, `rollout_session_id`, `provider`,
`provider_duration_ms`, `request_kind`, `outcome`, `isOpenDocument`, and
`document_length` when source is available. The new provider duration includes
source/cache retrieval through result production. Neither duration includes
upstream scheduling/transport or downstream tag application/rendering.
Outcomes distinguish `completed`, `cancelled`, and `faulted`; LSP also reports
`no_source` and `content_modified`.

Legacy retains document/project IDs, `textSpanLength`, and its real editor
`cacheHit`. LSP records `context_source` (`explicit`, `active`, `default`),
`semantic_data_available`, and `token_count`, with `request_kind` set to `full`,
`range`, or `delta`. Delta requests also record `delta_result` (`edits`,
`unknown_previous`, or `full_fallback`) and, when returning edits, `edit_data_length`.
A completed lexical-only response
is not semantic-data success; an empty file is not a failure. Full requests and
single-line ranges have `textSpanLength`; multi-line ranges instead carry their
zero-based UTF-16 start/end line/character positions, avoiding extra source
scans or allocations merely for telemetry. Do not equate an LSP compiler-cache
hit with the legacy editor-cache property.

Server document events (`lsp/documentopened`, `lsp/documentclosed`,
`lsp/getdiagnostics` and `lsp/getsemantictokens`) carry `uri_hash`, the
document URI's `GetHashCode()`. It correlates events for the same document within
one server session only: string hashing is randomized per process, so it is
never a path and cannot be matched across sessions.

Detail samples are bounded to one per five seconds per provider/request-kind
stream. Use the VS client's `VS/LanguageServerClient/Request/AggregateStatistics`
for method-level succeeded/failed/cancelled totals and successful-request
average/max durations. Its measurements cover RPC invocation/response, not
earlier client queueing or later tag application. Aggregates flush on lifecycle
and feedback paths, so they are not a population signal. Weight averages by
successful request counts across flushes.

Client tag-application/transport faults already use
`VS/LanguageServerClient/Fault`, with `VS.LanguageServerClient.Operation`
identifying the operation such as `SemanticTokensFailed`. The VS client records
LSP `content_modified` responses there as well and does not retry them; the
refresh after the context change re-pulls tokens. F# additionally
records active-context outcomes on `lsp/setactiveprojectcontext`: the request
reports `selected`, `unchanged`, `invalid`, or `not_found`, and the refresh queue
later reports `refreshed`, `refresh_failed` (after the last attempt, with a
gated, bounded/deduplicated server-side fault), or `refresh_unsupported` with
an `attempts` count. One queue outcome can cover several coalesced
selections. Cancellation is not a fault.

The VS host's basic initialization summaries are `vs/fsharp/lsp/initialized`
and `vs/fsharp/lsp/initializationfailed`; detailed initialization exceptions
remain in the client-owned fault stream rather than a duplicate F# fault.
For non-internal users, initialization summaries wait for the first policy
decision and are discarded if telemetry is disabled. A failure that prevents
policy negotiation cannot be sent by this adapter; eligible in-process
exposure/unavailable records and the existing client fault stream retain that
coverage. Internal-user summaries can precede configuration and therefore lack
the rollout-session ID. Do not invent a server-side ID or infer legacy fallback
from an absent initialization/ready record. Generic client wrapper types are
not unique F# identifiers.

For rollout analysis, first project the actual telemetry backend into
`EventName`, `EventTime`, `SchemaVersion`, `RolloutSessionId`, `Provider`, `State`,
and existing SDK session/user metadata. `Provider` comes from `resolved_provider`
on exposure events and `provider` on state/detail events; the other custom
fields use the event's `dotnet.fsharp.` or `vs.fsharp.` prefix.
The following query assumes that explicit projection
as `HighlightingEvents`; it is not a claim about a production table name:

```kusto
let exposures = HighlightingEvents
    | where EventName == "dotnet/fsharp/semantichighlighting/exposure"
    | where SchemaVersion == 1
    | summarize arg_min(EventTime, *) by RolloutSessionId;
exposures
| summarize Sessions = count(), LspSelected = countif(Provider == "lsp")
| extend LspSelectionPercent = 100.0 * LspSelected / Sessions
```

Keep default/unavailable-setting categories and selected-but-not-ready sessions
visible. Report readiness and observed semantic-data availability separately.
User-level counts require the existing SDK identity and must classify users
seen in both cohorts as mixed. Never substitute a new persistent identifier.
The denominator includes only telemetry-eligible sessions: opted-in sessions and
Microsoft-internal users, subject to VS-wide consent. Opted-out external sessions
and users cannot be inferred from these records. Use existing SDK internal-user
metadata when reporting internal and external rollout rates separately.

Validate backend field mapping, F# content types, SDK cross-process session
association, and deployed VS/client versions using actual captured events
before deploying queries. The process correlation ID joins configured F#
host events without assuming that out-of-process SDK session IDs match.
The existing in-process telemetry test channel alone does not establish
extension-host upload or backend ingestion.

#### Workspace State Management

This part of the library is responsible for keeping track of the current workspace state. The internal workspace model is used to create requests for FCS. It needs to make sure the internal state doesn't get out of sync with what's in the editor and on disk.

##### Things to keep track of:
- Incoming document changes
- Documents' open/closed status
- Source files on-disk changes for documents that aren't open
- Any on-disk references that could have been rebuilt/updated

#### Project model

We need some internal model for a workspace/solution with projects. We don't want to use any project system library because we don't need most of the functionality which will be instead handled by the client.

The model needs to be able to quickly absorb incoming changes and easily convert to (or already contain) inputs for FCS. We could consider a reactive/adaptive approach for this.

We should keep track of versions of each project and source file including all dependencies with regards to parsing and type checking.

#### Example sequence diagram

```mermaid

sequenceDiagram

participant Client
participant FsLSP
participant WorkspaceStateManagement
participant FCS

Client->>FsLSP: textDocument/didChange
FsLSP->>WorkspaceStateManagement: Update workspace state
Client->>+FsLSP: textDocument/diagnostic
FsLSP->>+WorkspaceStateManagement: Get current workspace snapshot
WorkspaceStateManagement-->>-FsLSP: Current workspace snapshot
FsLSP->>+FCS: ParseAndCheckFileInProject
FCS-->>-FsLSP: FSharpCheckFileResults
FsLSP-->>-Client: DocumentDiagnosticReport

```


#### Concurrency and cancellation

We need to make sure when a project snapshot is needed to process a request, it will always contain all change notifications that were received before. There shouldn't be need for a global request queue, possibly only for change notifications inside WorkspaceStateManagement. And any language requests will wait until WorkspaceStateManagement has absorbed all previous changes.

For cancellation we should decide, potentially on a case-by-case basis what to do when an incoming change notification invalidates an ongoing request.

1. Do nothing and let the request run either until it completes or is cancelled by the client. This is the easiest so we will probably start with this.
2. Cancel the request and return "cancelled" result to the client. The client then needs to deal with it.
3. Internally restart the work updated inputs and complete the original request until cancelled. This mode might save a bunch of back-and-forth with the client when user is typing. But it requires the client to expect it and not send cancellations a re-requests for the same thing.

<details>
<summary>Request update example</summary>

```mermaid

sequenceDiagram

participant Client
participant FsLSP
participant WorkspaceStateManagement
participant FCS

Client->>+FsLSP: textDocument/diagnostic
FsLSP->>+WorkspaceStateManagement: Get current workspace snapshot
WorkspaceStateManagement-->>-FsLSP: Current workspace snapshot
FsLSP->>FCS: ParseAndCheckFileInProject
activate FCS
Client->>FsLSP: textDocument/didChange
FsLSP->>FCS: Cancel ParseAndCheckFileInProject
deactivate FCS
FsLSP->>WorkspaceStateManagement: Update workspace state
FsLSP->>+WorkspaceStateManagement: Get current workspace snapshot
WorkspaceStateManagement-->>-FsLSP: Current workspace snapshot

FsLSP->>+FCS: ParseAndCheckFileInProject
FCS-->>-FsLSP: FSharpCheckFileResults
FsLSP-->>-Client: DocumentDiagnosticReport

```

</details>


#### Request tracking

This will hopefully be handled by the LSP library. Although we might need to be able to keep track of requests in progress for the purpose of cancellation.


#### Configuration updates

We should be able to apply configuration changes that require re-creating the FCS checker. We should be able to keep the caches since the results shouldn't depend on checker settings (rather only the input Project Snapshots).


#### Extensibility

Code actions are disabled by default, both in Visual Studio and in the standalone
server. Hosts can opt in by setting `EnabledFeatures.CodeActions = true` in
`FSharpLanguageServerConfig`. The experimental fixes use FCS only; failures are
logged and reported as `lsp/fault` events with the fix name and exception type,
while cancellation propagates to the caller.

The FsLSP library should be extensible by adding custom endpoints or overriding existing ones.

It should also allow to hook into background processes or events to customize behavior.

The code for extending the behavior should look the same as the code for implementing the core functionality. That way it's easy to test out and then potentially contribute it directly to the library.

#### Release process

We should use a similar release process as we have now for FCS. Potentially also provide a pre-release package with the latest version from `main`.

### NewVsix

New VS extension that will be backed by the LSP server. It should mostly contain plumbing to connect LSP to the editor and CPS.

We should build on new [VisualStudio.Extensibility](https://github.com/microsoft/VSExtensibility/) model to run the extension out-of-process. It can also directly connect native VS LSP directly to our server which we can host directly in the extension.

We might need a wrapper C# project because the new extensibility model relies on source generation.

We should be able to load project information via [ProjectQuery API](https://github.com/microsoft/VSExtensibility/tree/main/New_Extensibility_Model/Samples/VSProjectQueryAPISample) to which we can also subscribe for changes.

The new extension should be able to run side by side with the current and extension gradually take over the functionality we will add to LSP.

If there is any missing functionality in any of these, we might need to supplement it from our current MEF extension and connect from it to the new one.

### FCS

The only strict requirement on FCS is to be able to process open files from memory and non-open files from filesystem. But probably best to abstract that within FsLSP and just provide `ISourceText` objects for both cases.

At the moment this is possible via the experimental `DocumentSource.Custom` parameter. But hopefully we will be able to use a new `FSharpProjectSnapshot` model (from [#15179](https://github.com/dotnet/fsharp/pull/15179)) which combines all the necessary inputs into a single object.


## LSP library

The library needs to support all the features we want to implement including the ability to add custom F# ones. It also shouldn't incur an unnecessary performance overhead.

### Candidates

| Library  | Pros | Cons |
| ---  | --- | --- |
| We write our own | + Complete control over everything | - A lot of extra work |
| [Ionide LanguageServerProtocol](https://github.com/ionide/LanguageServerProtocol) | + Battle tested with Ionide and FSAC + Natural F# API | - Might not be able to fully customize it to our need |
| [Roslyn CLaSP](https://github.com/dotnet/roslyn/blob/main/src/Features/LanguageServer/Microsoft.CommonLanguageServerProtocol.Framework/README.md) | + Should be performant + Future support | - Not stable API - Unnatural C# API |
| [OmniSharp C# LSP](https://github.com/OmniSharp/csharp-language-server-protocol)  |  | - Unnatural C# API |

It probably makes sense to start with an existing library which should be able to get us to a working product and only then consider writing our own in case it's the only way to enable more functionality or performance.

## LSP client (?)

- Is there any code that can be shared by various clients?
- Most likely not, since each client will be specific to its platform and project system


## Diagnostic mode

Initially we will be offering the **Pull Diagnostics** mode where the client will request diagnostics for a particular document. It will be up to the client to ask for diagnostics for documents at appropriate times and cancel requests that are no longer needed. The client can also use this to implement background checking of all documents in the workspace.

Later we can also add an option to have the server control diagnostics and publish them via **Publish Diagnostics**. Then it will be pushing diagnostics as they are discovered either for active document, open documents or all documents.

## LSIF

We should eventually add support for LSIF. At the moment it looks like we would have to construct it manually (as in, no helpful libraries are available).

This is probably lower priority than anything else.

It might also be a good opportunity to re-think how we store symbols for purposes of finding references, go to definition, or code search (go to symbol in workspace by name/query).


## Performance

Areas to pay attention to with regards to performance

- Serialization. Hopefully this will be handled reasonably by a library.
- Spamming too many requests. Though this will be mainly up to the client, we could think about throttling or debouncing.
- Caching. This will be mostly up to FCS but we can send hints about what can be cleaned up.


## Analyzers & Refactoring support

These will hopefully not require any special treatment and can just use existing LSP APIs.

## Mixed F# / C# solutions

We need to figure out how to talk to C# LSP server for:

- Go to definition
- Find references / rename
- (Make sure these work both ways)


## Multiple workspace support

We should be able to use a single instance of LSP server even for multiple workspaces. We can keep a separate instance of `WorkspaceStateManagement` for each workspace but send language requests to a single instance of FCS checker. This way it's possible to reuse some results if the workspaces share the same projects (with the same options).

## Action plan

A rough draft of how to plan the work and which items can be done in parallel.

### Phase 0

We need to investigate which system we'll use for the New Vsix. Ideally we're able to go with new VisualStudio.Extensibility but if that has any blockers we might need to stick to in-process MEF.

We can prototype the New Vsix with some sample LSP server or maybe with an existing one like FSAC. Just to figure out how to connect it to F# projects in VS.

For FsLSP we need to choose a library and implement a dummy LSP server with it that we can connect to the New Vsix and get some sort of basic setup that can then be improved upon.

<!-- Note: these charts don't contain actual time estimates -->

```mermaid

gantt
    axisFormat .
    section FsLSP
        Choose LSP library :fs1, 1900-01-01, 1d
        Add projects for FsLSP and FsLSPServer :fs2, after fs1, 1d
        Implement dummy LSP server using the library :fs3, after fs2, 1d
        Connect to NewVsix :after vsix2 fs3, 1d
    section Vsix
        Investigate options for NewVsix :vsix1, 1900-01-01, 1d
        Implement NewVsix prototype with dummy or some existing LSP server :vsix2, after vsix1, 2d
```

### Phase 1

Get some sort of working prototype that can do semantic highlighting and show diagnostics.

Figure out how to run side-by-side and gradually take over functionality from the current Vsix, if possible.

```mermaid

gantt
    axisFormat .
    section FsLSP
        Implement WorkspaceStateManagement :fs1, 1900-01-01, 3d
        Implement Phase 1 endpoints :fs2, after fs1, 2d
    section Vsix
        Investigate running side-by-side with old Vsix :vsix1, 1900-01-01, 1d
        Implement configuration of which features are handled by which Vsix :vsix2, after vsix1, 2d
```

### Phase 2 - 5

Implement endpoints based on their assigned priority. See next section.

Independently we can start on setting up the build & release process for FsLSP and insertions of NewVsix into VS.

Another potentially parallel track can be figuring out interop with C# LSP server for mixed solutions.

```mermaid

gantt
    axisFormat .
    section FsLSP
        Implement Phase 2 endpoints :fs1, 1900-01-01, 1d
        Implement Phase 3 endpoints :fs2, after fs1, 1d
        Implement Phase 4 endpoints :fs3, after fs2, 1d
        Implement Phase 5 endpoints :fs4, after fs3, 1d
    section Distribution
        Settle on release process :d1, 1900-01-01, 1d
        Add / update build pipelines :d2, after d1, 1d
        Set up VS insertions :d3, after d2, 1d

    section Cs interop
        Figure out how to talk to CSharp LSP server :c1, 1900-01-01, 4d
```



## LSP Endpoints

This is a preliminary list of LSP APIs we want (or don't want) to implement, roughly ordered by priority. We will probably re-classify some of them as we go.


| Name                                     | Type         | Direction | Category                          | Priority / Dev phase | Supported by FSAC | Note                                              |
| ---------------------------------------- | ------------ | --------- | --------------------------------- | -------------------- | ----------------- | ------------------------------------------------- |
| `initialize`                             | Request      | ↩️         | Lifecycle                         | 0                    | ✅                 |                                                   |
| `initialized`                            | Notification | ➡️         | Lifecycle                         | 0                    |                   |                                                   |
| `textDocument/didChange`                 | Notification | ➡️         | Document synchronization          | 1                    | ✅                 |                                                   |
| `textDocument/didClose`                  | Notification | ➡️         | Document synchronization          | 1                    |                   |                                                   |
| `textDocument/didOpen`                   | Notification | ➡️         | Document synchronization          | 1                    | ✅                 |                                                   |
| `textDocument/diagnostic`                | Request      | ↩️         | Language features                 | 1                    |                   |                                                   |
| `textDocument/semanticTokens/full`       | Request      | ↩️         | Language features                 | 1                    |                   |                                                   |
| `$/logTrace`                             | Notification | ⬅️         | Lifecycle                         | 1                    |                   |                                                   |
| `$/setTrace`                             | Notification | ➡️         | Lifecycle                         | 1                    |                   |                                                   |
| `exit`                                   | Notification | ➡️         | Lifecycle                         | 1                    |                   |                                                   |
| `shutdown`                               | Request      | ↩️         | Lifecycle                         | 1                    |                   |                                                   |
| `completionItem/resolve`                 | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `textDocument/completion`                | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `textDocument/declaration`               | Request      | ↩️         | Language features                 | 2                    |                   |                                                   |
| `textDocument/definition`                | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `textDocument/hover`                     | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `textDocument/implementation`            | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `textDocument/references`                | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `textDocument/semanticTokens/full/delta` | Request      | ↩️         | Language features                 | 2                    |                   |                                                   |
| `textDocument/semanticTokens/range`      | Request      | ↩️         | Language features                 | 2                    |                   |                                                   |
| `textDocument/typeDefinition`            | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `workspace/semanticTokens/refresh`       | Request      | ↩️         | Language features                 | 2                    | ✅                 |                                                   |
| `fsharp/compilerLocation`                | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/documentAnalyzed`                | Notification | ⬅️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/documentation`                   | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/documentationGenerator`          | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/documentationSymbol`             | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/dotnetaddproject`                | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/dotnetaddsln`                    | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/dotnetnewlist`                   | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/dotnetnewrun`                    | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/dotnetremoveproject`             | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/fileParsed`                      | Notification | ⬅️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/lineLens`                        | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/notifyCancel`                    | Notification | ⬅️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/notifyWorkspace`                 | Notification | ⬅️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/notifyWorkspacePeek`             | Notification | ⬅️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/pipelineHint`                    | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/project`                         | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/signature`                       | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/signatureData`                   | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/testDetected`                    | Notification | ⬅️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/workspaceLoad`                   | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsharp/workspacePeek`                   | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsproj/addExistingFile`                 | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsproj/addFile`                         | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsproj/addFileAbove`                    | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsproj/addFileBelow`                    | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsproj/moveFileDown`                    | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsproj/moveFileUp`                      | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `fsproj/removeFile`                      | Request      | ↩️         | F# Custom                         | 3                    | ✅                 |                                                   |
| `textDocument/documentHighlight`         | Request      | ↩️         | Language features                 | 3                    | ✅                 |                                                   |
| `textDocument/documentSymbol`            | Request      | ↩️         | Language features                 | 3                    | ✅                 |                                                   |
| `textDocument/formatting`                | Request      | ↩️         | Language features                 | 3                    | ✅                 |                                                   |
| `textDocument/rename`                    | Request      | ↩️         | Language features                 | 3                    | ✅                 |                                                   |
| `textDocument/signatureHelp`             | Request      | ↩️         | Language features                 | 3                    | ✅                 |                                                   |
| `$/progress`                             | Notification | ⬅️         | Window Features                   | 3                    | ✅                | Would be nice to have for long running operations |
| `workspace/didChangeWatchedFiles`        | Notification | ➡️         | Workspace Features                | 3                    | ✅                 |                                                   |
| `textDocument/willSave`                  | Notification | ➡️         | Document synchronization          | 4                    |                   |                                                   |
| `textDocument/willSaveWaitUntil`         | Request      | ↩️         | Document synchronization          | 4                    |                   |                                                   |
| `codeAction/resolve`                     | Request      | ↩️         | Language features                 | 4                    |                   |                                                   |
| `codeLens/resolve`                       | Request      | ↩️         | Language features                 | 4                    | ✅                 |                                                   |
| `inlayHint/resolve`                      | Request      | ↩️         | Language features                 | 4                    |                   |                                                   |
| `textDocument/codeAction`                | Request      | ↩️         | Language features                 | 4                    | ✅                 |                                                   |
| `textDocument/codeLens`                  | Request      | ↩️         | Language features                 | 4                    | ✅                 |                                                   |
| `textDocument/prepareRename`             | Request      | ↩️         | Language features                 | 4                    |                   |                                                   |
| `textDocument/publishDiagnostics`        | Notification | ⬅️         | Language features                 | 4                    | ✅                 |                                                   |
| `workspace/codeLens/refresh`             | Request      | ↪️         | Language Features                 | 4                    | ✅                 |                                                   |
| `window/showMessage`                     | Notification | ⬅️         | Window Features                   | 4                    | ✅                 |                                                   |
| `workspace/configuration`                | Request      | ↪️         | Workspace Features                | 4                    |                   |                                                   |
| `workspace/diagnostic`                   | Request      | ↩️         | Workspace Features                | 4                    |                   |                                                   |
| `workspace/didChangeConfiguration`       | Notification | ➡️         | Workspace Features                | 4                    | ✅                 |                                                   |
| `workspace/symbol`                       | Request      | ↩️         | Workspace Features                | 4                    | ✅                 |                                                   |
| `workspaceSymbol/resolve`                | Request      | ↩️         | Workspace Features                | 4                    |                   |                                                   |
| `notebookDocument/didChange`             | Notification | ➡️         | Notebook Document synchronization | 5                    |                   |                                                   |
| `notebookDocument/didClose`              | Notification | ➡️         | Notebook Document synchronization | 5                    |                   |                                                   |
| `notebookDocument/didOpen`               | Notification | ➡️         | Notebook Document synchronization | 5                    |                   |                                                   |
| `notebookDocument/didSave`               | Notification | ➡️         | Notebook Document synchronization | 5                    |                   |                                                   |
| `fsharp/f1Help`                          | Request      | ↩️         | F# Custom                         | ❔                    | ✅                 |                                                   |
| `fsharp/fsdn`                            | Request      | ↩️         | F# Custom                         | ❔                    | ✅                 |                                                   |
| `fsharp/loadAnalyzers`                   | Request      | ↩️         | F# Custom                         | ❔                    | ✅                 |                                                   |
| `callHierarchy/incomingCalls`            | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `callHierarchy/outgoingCalls`            | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `documentLink/resolve`                   | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `textDocument/documentLink`              | Request      | ↩️         | Language features                 | ❔                    |                   | Is this useful for us?                            |
| `textDocument/inlayHint`                 | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `textDocument/inlineValue`               | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `textDocument/moniker`                   | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `textDocument/prepareCallHierarchy`      | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `textDocument/prepareTypeHierarchy`      | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `textDocument/rangeFormatting`           | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `textDocument/selectionRange`            | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `typeHierarchy/subtypes`                 | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `typeHierarchy/supertypes`               | Request      | ↩️         | Language features                 | ❔                    |                   |                                                   |
| `client/registerCapability`              | Request      | ↩️         | Lifecycle                         | ❔                    |                   |                                                   |
| `client/unregisterCapability`            | Request      | ↩️         | Lifecycle                         | ❔                    |                   |                                                   |
| `telemetry/event`                        | Notification | ⬅️         | Window Features                   | ❔                    | ✅                 |                                                   |
| `window/logMessage`                      | Notification | ⬅️         | Window Features                   | ❔                    | ✅                 |                                                   |
| `window/workDoneProgress/cancel`         | Notification | ⬅️         | Window Features                   | ❔                    |                   |                                                   |
| `window/workDoneProgress/create`         | Request      | ↩️         | Window Features                   | ❔                    |                   |                                                   |
| `workDoneProgress/cancel`                | Notification | ➡️         | Window Features                   | ❔                    |                   |                                                   |
| `workDoneProgress/create`                | Request      | ⬅️         | Window Features                   | ❔                    |                   |                                                   |
| `workspace/applyEdit`                    | Request      | ↪️         | Workspace Features                | ❔                    | ✅               | Could be used for refactoring?                   |
| `workspace/diagnostic/refresh`           | Request      | ↪️         | Workspace Features                | ❔                    |                   |                                                   |
| `workspace/executeCommand`               | Request      | ↩️         | Workspace Features                | ❔                    |                   | Could be used for refactoring?                   |
| `textDocument/didSave`                   | Notification | ➡️         | Document synchronization          | ❌                    | ✅                 | Probably don't need this?                         |
| `textDocument/colorPresentation`         | Request      | ↩️         | Language features                 | ❌                    |                   |                                                   |
| `textDocument/documentColor`             | Request      | ↩️         | Language features                 | ❌                    |                   |                                                   |
| `textDocument/linkedEditingRange`        | Request      | ↩️         | Language features                 | ❌                    |                   |                                                   |
| `textDocument/onTypeFormatting`          | Request      | ↩️         | Language features                 | ❌                    |                   |                                                   |
| `window/showDocument`                    | Request      | ↪️         | Window Features                   | ❌                    |                   |                                                   |
| `window/showMessageRequest`              | Request      | ↪️         | Window Features                   | ❌                    |                   |                                                   |
| `workspace/didChangeWorkspaceFolders`    | Notification | ➡️         | Workspace Features                | ❌                    |                   |                                                   |
| `workspace/didCreateFiles`               | Notification | ➡️         | Workspace Features                | ❌                    |                   |                                                   |
| `workspace/didDeleteFiles`               | Notification | ➡️         | Workspace Features                | ❌                    |                   |                                                   |
| `workspace/didRenameFiles`               | Notification | ➡️         | Workspace Features                | ❌                    |                   |                                                   |
| `workspace/willCreateFiles`              | Notification | ➡️         | Workspace Features                | ❌                    |                   |                                                   |
| `workspace/willDeleteFiles`              | Notification | ➡️         | Workspace Features                | ❌                    |                   |                                                   |
| `workspace/willRenameFiles`              | Notification | ➡️         | Workspace Features                | ❌                    |                   |                                                   |
| `workspace/workspaceFolders`             | Request      | ⬅️         | Workspace Features                | ❌                    |                   |                                                   |
|                                          |              |           |                                   |                      |                   |                                                   |
