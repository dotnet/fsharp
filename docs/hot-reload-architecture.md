# Hot reload architecture: the session entity model

The F# compiler exposes an experimental session API for Edit and Continue.

## The entity model

The host creates a `FSharpHotReloadSession` with `FSharpChecker.CreateHotReloadSession` and disposes it when the watch or debug session ends. Each session tracks its own projects.

```
FSharpHotReloadSession                        (one per watch/debug session; IDisposable)
├── CommittedProjects:  Map<FSharpProjectIdentifier, CommittedProject>
│     └── CommittedProject = { Snapshot view (typed impl files)       // committed diff inputs
│                              Baseline: FSharpEmitBaseline           // keyed to loaded Mvid
│                              Generation chain (CurrentGeneration,
│                                PreviousGenerationId, PendingUpdate)
│                              Chained CDI / closure-name /
│                                sequence-point state                 // rides on the baseline }
├── Capabilities:       EditAndContinueCapabilities                   (session-wide, updatable)
├── ActiveStatements:   per-statement debug infos                     (session-wide, host-pushed)
└── Operations:
      AddProject    : FSharpProjectSnapshot * ?outputPath -> ...      (baseline capture)
      EmitDelta     : FSharpProjectSnapshot -> Result<Delta, Error>   (diff vs committed)
      Commit/Discard: solution-wide (all pending project updates together — Roslyn semantics,
                      prevents cross-project inconsistency)
      UpdateCapabilities / SetActiveStatements : session-wide
```

Each session owns a `HotReloadSessionStore` with one slot per project and output path pair. The store also holds the session's capabilities and active statements. Each project's `FSharpEmitBaseline` holds its debug information, closure names, and committed sequence points.

### Emit / commit lifecycle

`EmitDelta` diffs the fresh snapshot (typed trees + rebuilt output assembly) against the
project's COMMITTED baseline and stages the result as the project's pending update. After the
host applies the update (`MetadataUpdater.ApplyUpdate`), `Commit()` advances every pending
project update atomically — committed baselines, diff inputs (implementation files), and
generation counters move together. `Discard()` drops all pending updates so the next emit
re-diffs against the unchanged committed view. This is Roslyn's
`EmitSolutionUpdate` / `CommitSolutionUpdate` / `DiscardSolutionUpdate` split; partial
cross-project commits are unrepresentable.

A line-only update consumes no generation. The host applies the line updates to its debugger, then calls `Commit()` to advance the session's sequence points and source snapshot. `Discard()` retains the committed view.

## Snapshot inputs

`FSharpProjectSnapshot` supplies the project inputs and references. A host can use `FSharpWorkspace` to produce snapshots from file events. MSBuild owns project discovery and evaluation.

## Roslyn mapping

| Roslyn (EnC) | F# hot reload | Notes |
|---|---|---|
| `DebuggingSession` | `FSharpHotReloadSession` | One per debug/watch session; holds committed views and baselines |
| `CommittedSolution` | per-project committed snapshot view + `Map<FSharpProjectIdentifier, CommittedProject>` | F# composes recursively per project; no solution-level snapshot type needed for EnC |
| `_projectBaselines: ProjectId → ProjectBaseline` | `CommittedProjects: HotReloadProjectKey → HotReloadProjectState` (baseline + generation chain) | Keyed by `FSharpProjectIdentifier` (projectFileName * outputFileName) |
| `EmitBaseline` | `FSharpEmitBaseline` | Carries the chained CDI/closure-name/sequence-point state per project |
| `EditAndContinueCapabilities` (session-level) | session-wide `EditAndContinueCapabilities` | Updatable mid-session (`UpdateCapabilities`) |
| `GetActiveStatementsAsync` (debugger pull) | `SetActiveStatements` (host push) | FCS has no callback seam into the host, so the host pushes the break state before emitting |
| `EmitSolutionUpdate` | `EmitDelta(snapshot)` | Per-project diff against the committed view; result staged as pending |
| `CommitSolutionUpdate` / `DiscardSolutionUpdate` | `Commit()` / `Discard()` | Solution-wide across all pending project updates |
| `ISolutionSnapshotProvider` | the `FSharpProjectSnapshot` parameter | Hosts provide snapshots; the session consumes them |

## Emit-hook ownership

- A session registers each baseline output path with its checker. For a tracked output, the checker scopes the emission context to the compile. The checker enables `--test:HotReloadHook` if the caller supplied neither hot reload flag. If multiple sessions track the path, the most recently registered live target supplies the context.
- A capture compile with `--test:HotReloadDeltas` publishes its baseline to a process-local store. An explicit session reads its baseline from the DLL and portable PDB on disk.
- The compiler keys closure allocation and generated names by `CompilerGlobalState`. The session owns the tables that persist across generations.

## Deterministic capture and replay

Replay consumes synthesized names in code generation order. Capture and replay must use the same order so a delta addresses the correct baseline tokens.

After option parsing, `applyHotReloadDeterminismPins` in `Driver/fsc.fs` sets these options for `--test:HotReloadDeltas` and `--test:HotReloadHook`.

- `deterministic <- true` for reproducible PE output.
- `parallelIlxGen <- false` for consistent generated name order.
- `optSettings.processingMode <- Sequential` for consistent input order in code generation.

Graph type checking retains its configured mode. Occurrence keys and emission order derive from the compilation file order.
