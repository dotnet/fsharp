// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler.CodeAnalysis

open System
open System.Collections.Generic
open System.IO
open System.Threading

open Internal.Utilities.Library
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerGeneratedNameMapState
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.GeneratedNames
open FSharp.Compiler.HotReload
open FSharp.Compiler.HotReloadBaseline
open FSharp.Compiler.HotReload.DeltaBuilder
open FSharp.Compiler.IlxDeltaEmitter
open FSharp.Compiler.SynthesizedTypeMaps
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree
open FSharp.Compiler.EnvironmentHelpers

/// Carries compiler errors from in-process emission to the session that requested the update.
exception internal HotReloadCompilationFailed of FSharpDiagnostic[]

/// A single structured rude-edit diagnostic surfaced when an edit cannot be applied.
/// Carried (rather than flattened to a string) so the host can report the reason and act on
/// severity. The Id is the F#-owned FSHRDL* code from RudeEditDiagnostics.diagnosticId.
[<Experimental("This FCS API is experimental and subject to change.")>]
type FSharpHotReloadRudeEdit =
    {
        Id: string
        Severity: FSharpDiagnosticSeverity
        Message: string
        SymbolName: string option
    }

[<RequireQualifiedAccess>]
[<Experimental("This FCS API is experimental and subject to change.")>]
type FSharpHotReloadError =
    | NoActiveSession
    | NoChanges
    | MissingOutputPath
    | UnsupportedEdit of FSharpHotReloadRudeEdit list
    | CompilationFailed of FSharpDiagnostic[]
    | DeltaEmissionFailed of string

/// Projects the internal structured rude-edit diagnostics onto the public surface.
module internal FSharpHotReloadRudeEditMapping =
    let ofDiagnostic (d: RudeEditDiagnostic) : FSharpHotReloadRudeEdit =
        {
            Id = d.Id
            Severity = d.Severity
            Message = d.Message
            SymbolName = d.SymbolName
        }

    let ofDiagnostics (diagnostics: RudeEditDiagnostic list) = diagnostics |> List.map ofDiagnostic

/// Enforces the generation-zero closure-name reconstruction invariant when a project is recaptured.
module internal FSharpHotReloadClosureNameRecapture =

    /// Rejects a non-empty on-disk reconstruction that conflicts with the matching in-process capture.
    let validate
        (traceSessionTransitions: bool)
        (outputPath: string)
        (currentGeneration: int)
        (existing: FSharpEmitBaseline)
        (reconstructed: FSharpEmitBaseline)
        =
        if
            existing.ModuleId = reconstructed.ModuleId
            // CurrentGeneration is the generation the NEXT delta will produce; 1 means
            // the session still holds the unmodified generation-zero capture.
            && currentGeneration = 1
            && not (Map.isEmpty existing.EncClosureNames)
            // An empty reconstruction is a designed fail-closed outcome for a recaptured
            // mid-session DLL. Only conflicting non-empty rows are inconsistent.
            && not (Map.isEmpty reconstructed.EncClosureNames)
            && existing.EncClosureNames <> reconstructed.EncClosureNames
        then
            if traceSessionTransitions then
                printfn
                    "[fsharp-hotreload][session] WARNING: CDI-reconstructed closure-name tables (%d methods) disagree with the in-process capture session's tables (%d methods) for %s"
                    (Map.count reconstructed.EncClosureNames)
                    (Map.count existing.EncClosureNames)
                    outputPath

            // A conflicting reconstruction would install names that do not describe the
            // running generation, so this must fail closed in both Debug and Release.
            raise (
                InvalidOperationException(
                    "Hot reload closure-name reconstruction from disk disagrees with the in-process capture session being replaced."
                )
            )

/// File-system operations whose failure behavior is part of the hot reload session contract.
module internal FSharpHotReloadFileSystem =

    [<Literal>]
    let private StableFileMaxTotalWaitMs = 5000

    [<Literal>]
    let private StableFileInitialDelayMs = 25

    [<Literal>]
    let private StableFileMaxBackoffMs = 200

    [<Literal>]
    let private StableFileRequiredStableReads = 2

    /// Waits until an output file has the same timestamp and size on consecutive reads.
    let waitForStableFile path =
        async {
            // Use exponential backoff: 25ms, 50ms, 100ms, 200ms, 200ms, ...
            // Total max wait ~5 seconds for slow I/O scenarios.
            let mutable totalWaited = 0
            let mutable sleepMillis = StableFileInitialDelayMs
            let mutable stableCount = 0
            let mutable lastWrite = DateTime.MinValue
            let mutable lastSize = -1L

            while totalWaited < StableFileMaxTotalWaitMs
                  && stableCount < StableFileRequiredStableReads do
                let exists = File.Exists path

                let currentWrite =
                    if exists then
                        File.GetLastWriteTimeUtc path
                    else
                        DateTime.MinValue

                let currentSize = if exists then FileInfo(path).Length else -1L

                // A missing path uses the sentinel timestamp/size too, so existence must be
                // part of the invariant or a file that has not materialized looks stable.
                if exists && currentWrite = lastWrite && currentSize = lastSize then
                    stableCount <- stableCount + 1
                else
                    stableCount <- 0
                    lastWrite <- currentWrite
                    lastSize <- currentSize

                if stableCount < StableFileRequiredStableReads then
                    do! Async.Sleep sleepMillis
                    totalWaited <- totalWaited + sleepMillis
                    sleepMillis <- min StableFileMaxBackoffMs (sleepMillis * 2)
        }

    /// Reads optional debug data, returning None for an ordinary unreadable-file failure.
    let tryReadAllBytes (readAllBytes: string -> byte[]) path =
        try
            Some(readAllBytes path)
        with
        | :? IOException
        | :? UnauthorizedAccessException
        | :? System.Security.SecurityException
        | :? NotSupportedException -> None

    /// Record the content that supplied this baseline or delta, even if a build replaces the disk file.
    let fingerprintAssembly (path: string) (image: byte[]) =
        use sha = System.Security.Cryptography.SHA256.Create()
        Some(File.GetLastWriteTimeUtc path, Some(sha.ComputeHash image))

    /// A rebuild can replace the DLL before the sibling PDB. Use debug data only from the matching build.
    let tryReadMatchingPdb assemblyBytes (outputPath: string) =
        let pdbPath = Path.ChangeExtension(outputPath, ".pdb")

        tryReadAllBytes File.ReadAllBytes pdbPath
        |> Option.filter (FSharp.Compiler.HotReloadPdb.matchesAssembly assemblyBytes)

/// Assembly and module attributes, which a hot reload delta cannot update.
/// Roslyn reports a rude edit when one is added, removed or changed.
module internal FSharpHotReloadModuleLevelAttributes =

    open FSharp.Compiler.AbstractIL.ILBinaryReader

    /// Reads the module attributes and the assembly attributes in metadata order. Read the baseline
    /// and the fresh image with this function, so that the comparison does not depend on how each
    /// image was produced. A struct tuple, because an anonymous record would be a public type.
    let read (image: byte[]) : struct (ILAttribute list * ILAttribute list) =
        let options: ILReaderOptions =
            {
                pdbDirPath = None
                reduceMemoryUsage = ReduceMemoryFlag.Yes
                metadataOnly = MetadataOnlyFlag.Yes
                tryGetMetadataSnapshot = fun _ -> None
            }

        use reader = OpenILModuleReaderFromBytes "hot-reload-image" image options
        let ilModule = reader.ILModuleDef

        let assemblyAttributes =
            match ilModule.Manifest with
            | Some manifest -> manifest.CustomAttrs.AsList()
            | None -> []

        struct (ilModule.CustomAttrs.AsList(), assemblyAttributes)

    let changed =
        RudeEditDiagnostics.unsupported "Adding, removing or changing an assembly or module attribute requires a rebuild."
        |> FSharpHotReloadRudeEditMapping.ofDiagnostic

[<System.Flags>]
[<Experimental("This FCS API is experimental and subject to change.")>]
type FSharpHotReloadCapability =
    | None = 0
    | Il = 1
    | Metadata = 2
    | PortablePdb = 4
    | MultipleGenerations = 8
    | RuntimeApply = 16

[<Experimental("This FCS API is experimental and subject to change.")>]
type FSharpHotReloadCapabilities internal (flags: FSharpHotReloadCapability) =
    member _.Flags = flags
    member _.SupportsIl = flags.HasFlag(FSharpHotReloadCapability.Il)
    member _.SupportsMetadata = flags.HasFlag(FSharpHotReloadCapability.Metadata)
    member _.SupportsPortablePdb = flags.HasFlag(FSharpHotReloadCapability.PortablePdb)

    member _.SupportsMultipleGenerations =
        flags.HasFlag(FSharpHotReloadCapability.MultipleGenerations)

    member _.SupportsRuntimeApply = flags.HasFlag(FSharpHotReloadCapability.RuntimeApply)

    static member internal FromInternalFlags(flags: HotReloadCapabilityFlags) =
        let casted = enum<FSharpHotReloadCapability> (int flags)
        FSharpHotReloadCapabilities(casted)

[<Experimental("This FCS API is experimental and subject to change.")>]
type FSharpAddedOrChangedMethodInfo =
    {
        MethodToken: int
        LocalSignatureToken: int
        CodeOffset: int
        CodeLength: int
    }

[<Experimental("This FCS API is experimental and subject to change.")>]
type FSharpHotReloadDelta =
    {
        Metadata: byte[]
        IL: byte[]
        Pdb: byte[] option
        UpdatedTypes: int list
        UpdatedMethods: int list
        /// Runtime capabilities the host must verify before applying this delta.
        RequiredCapabilities: string list
        AddedOrChangedMethods: FSharpAddedOrChangedMethodInfo list
        UserStringUpdates: struct (int * int * string) list
        GenerationId: Guid
        BaseGenerationId: Guid
        SequencePointUpdates: FSharpSequencePointUpdates list
        ActiveStatementUpdates: FSharpActiveStatementRemapResult list
    }

[<Sealed>]
type internal FSharpHotReloadService
    (
        // Session store owned by the entity holding this service: the checker's default
        // compatibility session, or one FSharpHotReloadSession instance. The owner decides
        // whether the store is also registered as the process-wide store the module-level
        // helpers and the fsc emit hook route to.
        sessionStore: FSharp.Compiler.HotReloadState.HotReloadSessionStore,
        readAssembly: string -> ILModuleDef * byte[],
        createBaseline: string -> FSharpEmitBaseline * byte[],
        getHotReloadDiffInputs: FSharpCheckProjectResults -> TcGlobals * FSharp.Compiler.HotReloadState.HotReloadImplementationFiles,
        getErrorDiagnostics: FSharpDiagnostic[] -> FSharpDiagnostic[],
        waitForStableFile: string -> Async<unit>,
        tryGetOutputFingerprint: string -> (DateTime * byte[] option) option,
        hasOutputFingerprintChanged: string -> (DateTime * byte[] option) option -> (DateTime * byte[] option) option -> bool,
        toPublicDelta: IlxDelta -> FSharpHotReloadDelta,
        mapHotReloadError: HotReloadError -> FSharpHotReloadError
    ) =

    let hotReloadGate = obj ()

    // Per-project synthesized-name replay maps (keyed like the session store slots).
    let synthesizedTypeMaps =
        Dictionary<FSharp.Compiler.HotReloadState.HotReloadProjectKey, FSharpSynthesizedTypeMaps>()

    let editAndContinueService = FSharpEditAndContinueLanguageService(sessionStore)

    // Per-project snapshot of the last committed output assembly. If semantic edits are detected
    // while this fingerprint remains unchanged, we refuse to emit deltas from stale binaries.
    let committedOutputFingerprints =
        Dictionary<FSharp.Compiler.HotReloadState.HotReloadProjectKey, (DateTime * byte[] option) option>()

    // Fingerprints staged by deferred-commit emits; promoted to committed on session commit.
    let pendingOutputFingerprints =
        Dictionary<FSharp.Compiler.HotReloadState.HotReloadProjectKey, (DateTime * byte[] option) option>()

    // Assembly and module attributes of each project's baseline image. Every edit that changes
    // them is rejected, so they stay the attributes of the running assembly until a recapture.
    let baselineModuleLevelAttributes =
        Dictionary<FSharp.Compiler.HotReloadState.HotReloadProjectKey, _>()

    let traceTiming =
        lazy (isEnvVarTruthy EnvironmentVariableNames.HotReloadTraceTiming)

    let traceSessionTransitions =
        isEnvVarTruthy EnvironmentVariableNames.HotReloadTraceSessions

    let finishTiming stage (stopwatch: System.Diagnostics.Stopwatch) =
        stopwatch.Stop()
        printfn "[fsharp-hotreload][timing] %s=%dms" stage stopwatch.ElapsedMilliseconds

    let describeSessionStartTransition transition =
        match transition with
        | FSharp.Compiler.HotReloadState.HotReloadSessionStart.StartedFresh -> "started-fresh"
        | FSharp.Compiler.HotReloadState.HotReloadSessionStart.ReplacedExisting -> "replaced-existing"

    // Must be called under hotReloadGate.
    let getOrCreateSynthesizedTypeMap (projectKey: FSharp.Compiler.HotReloadState.HotReloadProjectKey) =
        match synthesizedTypeMaps.TryGetValue projectKey with
        | true, existing -> existing
        | false, _ ->
            let created = FSharpSynthesizedTypeMaps()
            synthesizedTypeMaps[projectKey] <- created
            created

    let clearInProcessCompileNamingState (compileTcGlobals: TcGlobals) =
        let compilerState = compileTcGlobals.CompilerGlobalState.Value
        clearCompilerGeneratedNameMap (compilerState :> obj)
        FSharp.Compiler.ClosureNameAllocationState.clearClosureNameState (compilerState :> obj)

    let synthesizedSnapshotHasOccurrenceNames (snapshot: Map<string, string[]>) =
        snapshot
        |> Map.exists (fun _ names ->
            names
            |> Array.exists FSharp.Compiler.ClosureNameAllocator.isGenerationSuffixedClosureName)

    let loadSynthesizedNameSnapshot (baseline: FSharpEmitBaseline) (map: FSharpSynthesizedTypeMaps) =
        let snapshot =
            baseline.SynthesizedNameSnapshot
            |> Map.toSeq
            |> Seq.map (fun (k, v) -> struct (k, v))

        match baseline.SynthesizedNameSnapshotSource with
        | SynthesizedNameSnapshotSource.Recorded -> map.LoadRecordedSnapshot snapshot
        | SynthesizedNameSnapshotSource.Reconstructed -> map.LoadSnapshot snapshot

    let installInProcessCompileNamingState (projectKey: FSharp.Compiler.HotReloadState.HotReloadProjectKey) (compileTcGlobals: TcGlobals) =
        lock hotReloadGate (fun () ->
            match editAndContinueService.TryGetSession(projectKey) with
            | ValueSome session when
                not (Map.isEmpty session.Baseline.EncClosureNames)
                || synthesizedSnapshotHasOccurrenceNames session.Baseline.SynthesizedNameSnapshot
                || session.Baseline.SynthesizedNameSnapshotSource = SynthesizedNameSnapshotSource.Recorded
                ->
                let compilerState = compileTcGlobals.CompilerGlobalState.Value

                let map = getOrCreateSynthesizedTypeMap projectKey

                loadSynthesizedNameSnapshot session.Baseline map

                map.BeginSession()
                setCompilerGeneratedNameMap (compilerState :> obj) (map :> ICompilerGeneratedNameMap)

                HotReloadEmitNaming.PreserveInstalledState
                    {
                        Baseline = session.Baseline
                        BaselineImplementation = session.ImplementationFiles.Lowered
                        CurrentGeneration = session.CurrentGeneration
                    }
            | _ -> HotReloadEmitNaming.ClearForLineBasedBaseline)

    /// Captures one more project baseline inside the session (Roslyn analog: capturing an
    /// <c>EmitBaseline</c> for one more module of the debugged process). Re-adding a project
    /// the session already tracks recaptures its baseline; other projects and the
    /// session-wide capability/active-statement state stay untouched.
    member _.AddHotReloadProject
        (projectKey: FSharp.Compiler.HotReloadState.HotReloadProjectKey)
        (parseAndCheckProject: unit -> Async<FSharpCheckProjectResults>)
        (outputPath: string option)
        =
        async {
            match outputPath with
            | None -> return Result.Error FSharpHotReloadError.MissingOutputPath
            | Some outputPath ->
                let! projectResults = parseAndCheckProject ()
                let errors = getErrorDiagnostics projectResults.Diagnostics

                if projectResults.HasCriticalErrors || errors.Length > 0 then
                    return Result.Error(FSharpHotReloadError.CompilationFailed errors)
                elif not (File.Exists(outputPath)) then
                    return
                        Result.Error(
                            FSharpHotReloadError.DeltaEmissionFailed(
                                $"Output assembly '{outputPath}' was not found. Build the project before starting a hot reload session."
                            )
                        )
                else
                    let tcGlobals, implementationFiles = getHotReloadDiffInputs projectResults
                    do! waitForStableFile outputPath

                    let baselineResult: Result<_, FSharpHotReloadError> =
                        try
                            let baseline, assemblyBytes = createBaseline outputPath

                            let fingerprint =
                                FSharpHotReloadFileSystem.fingerprintAssembly outputPath assemblyBytes

                            let moduleLevelAttributes = FSharpHotReloadModuleLevelAttributes.read assemblyBytes
                            Ok(baseline, implementationFiles, fingerprint, moduleLevelAttributes)
                        with RecoverableException ex ->
                            Result.Error(FSharpHotReloadError.DeltaEmissionFailed($"Failed to create hot reload baseline: {ex.Message}"))

                    match baselineResult with
                    | Result.Error error -> return Result.Error error
                    | Ok(baseline, implementationFiles, fingerprint, moduleLevelAttributes) ->
                        lock hotReloadGate (fun () ->
                            // Closure mapping: the per-method occurrence-chain -> closure-name
                            // tables were reconstructed from the on-disk CDI occurrence keys by
                            // createBaseline (baseline closure names are occurrence-derived under the
                            // flag), so no in-process carry-over is needed — this is exactly what a
                            // session started in a fresh process computes. The previous MVID-matched
                            // carry-over is demoted to a consistency check: when the session being
                            // replaced was captured in-process for the SAME output assembly at
                            // generation 0, its tables must match the reconstruction. (A mid-chain
                            // session legitimately differs — its tables carry later-generation names
                            // for closures added by deltas, while a restart from the gen-0 disk
                            // baseline correctly resets to the generation-0 tables.)
                            (match editAndContinueService.TryGetSession() with
                             | ValueSome existing ->
                                 FSharpHotReloadClosureNameRecapture.validate
                                     traceSessionTransitions
                                     outputPath
                                     existing.CurrentGeneration
                                     existing.Baseline
                                     baseline
                             | _ -> ())

                            let compilerState = tcGlobals.CompilerGlobalState.Value

                            let map =
                                let targetMap = getOrCreateSynthesizedTypeMap projectKey

                                loadSynthesizedNameSnapshot baseline targetMap

                                targetMap.BeginSession()
                                targetMap

                            setCompilerGeneratedNameMap (compilerState :> obj) (map :> ICompilerGeneratedNameMap)

                            let startTransition =
                                // Session-entity AddProject: other projects and the
                                // session-wide capability set stay untouched.
                                editAndContinueService.AddProject(projectKey, baseline, implementationFiles)

                            if traceSessionTransitions then
                                printfn
                                    "[fsharp-hotreload][session] start transition=%s moduleId=%O output=%s"
                                    (describeSessionStartTransition startTransition)
                                    baseline.ModuleId
                                    outputPath

                            committedOutputFingerprints[projectKey] <- fingerprint
                            pendingOutputFingerprints.Remove projectKey |> ignore
                            baselineModuleLevelAttributes[projectKey] <- moduleLevelAttributes)

                        return Result.Ok()
        }

    /// <summary>
    /// Emits a delta for the project by diffing the fresh snapshot against the COMMITTED
    /// baseline. The emitted update is always STAGED as pending (Roslyn's
    /// EmitSolutionUpdate/CommitSolutionUpdate split); the session advances it via
    /// <c>CommitSession</c> after the runtime applied it, or drops it via <c>DiscardSession</c>.
    /// </summary>
    member _.EmitHotReloadDelta
        (projectKey: FSharp.Compiler.HotReloadState.HotReloadProjectKey)
        (parseAndCheckProject: unit -> Async<FSharpCheckProjectResults>)
        (outputPath: string option)
        // True when the session observed a change to a tracked non-source on-disk input
        // (embedded resource, key file, ...) since the committed baseline. Such a change does
        // not surface as a symbol edit, but it still requires a rebuilt output assembly before
        // a delta can be emitted.
        (trackedInputsChanged: bool)
        // Experimental (dotnet/fsharp#19941 dev-loop track): when
        // FSHARP_HOTRELOAD_INPROCESS_COMPILE is truthy, this recompiles the output assembly
        // in-process from the just-produced check results instead of requiring an external
        // `dotnet build` before the delta can be emitted. Consumer-facing contract is
        // unchanged (deltas are still diffed against the same on-disk obj DLL); the external
        // build remains the default and is unaffected when the flag is unset. Parity caveats
        // for the in-process emit path are tracked alongside #19941.
        (inProcessCompile: (FSharpCheckProjectResults * string * HotReloadEmitNaming -> Async<HotReloadInProcessCompileResult>) option)
        =
        let shouldTraceTiming = traceTiming.Value

        let timeAsync stage work =
            if shouldTraceTiming then
                async {
                    let stopwatch = System.Diagnostics.Stopwatch.StartNew()

                    try
                        return! work ()
                    finally
                        finishTiming stage stopwatch
                }
            else
                work ()

        let timeSync stage work =
            if shouldTraceTiming then
                let stopwatch = System.Diagnostics.Stopwatch.StartNew()

                try
                    work ()
                finally
                    finishTiming stage stopwatch
            else
                work ()

        async {
            let totalStopwatch =
                if shouldTraceTiming then
                    ValueSome(System.Diagnostics.Stopwatch.StartNew())
                else
                    ValueNone

            try
                match outputPath with
                | None -> return Result.Error FSharpHotReloadError.MissingOutputPath
                | Some outputPath ->
                    let! projectResults = timeAsync "parseAndCheck" parseAndCheckProject

                    let errors = getErrorDiagnostics projectResults.Diagnostics

                    if projectResults.HasCriticalErrors || errors.Length > 0 then
                        return Result.Error(FSharpHotReloadError.CompilationFailed errors)
                    else
                        let tcGlobals, implementationFiles = getHotReloadDiffInputs projectResults
                        let compileTcGlobals = projectResults.CompilationData.TcGlobals

                        // Session-active validation must precede the experimental in-process compile
                        // below: an untracked project must surface NoActiveSession (the documented
                        // contract) without touching outputPath at all.
                        let sessionActive =
                            lock hotReloadGate (fun () ->
                                match editAndContinueService.TryGetSession(projectKey) with
                                | ValueSome _ -> true
                                | ValueNone ->
                                    // Restore from the last committed snapshot if an overlapping
                                    // compile cleared the currently active session.
                                    match editAndContinueService.TryRestoreSession(projectKey) with
                                    | ValueSome restoredSession ->
                                        let compilerState = tcGlobals.CompilerGlobalState.Value
                                        let map = getOrCreateSynthesizedTypeMap projectKey

                                        loadSynthesizedNameSnapshot restoredSession.Baseline map

                                        map.BeginSession()
                                        setCompilerGeneratedNameMap (compilerState :> obj) (map :> ICompilerGeneratedNameMap)
                                        true
                                    | ValueNone -> false)

                        if not sessionActive then
                            return Result.Error FSharpHotReloadError.NoActiveSession
                        else

                            // Experimental (dotnet/fsharp#19941 dev-loop track): recompile the output
                            // assembly in-process for this session-tracked project. Runs after session
                            // validation (untracked projects never reach here) and before the
                            // File.Exists/stable-file/fingerprint pipeline, which must observe the
                            // freshly written output. Flag off: no code path change beyond the env read.
                            let! inProcessCompileResult =
                                if not (isEnvVarTruthy EnvironmentVariableNames.HotReloadInProcessCompile) then
                                    async.Return(Result.Ok None)
                                else
                                    async {
                                        match inProcessCompile with
                                        | None -> return Result.Ok None
                                        | Some compile ->
                                            let outputFingerprintBeforeCompile = tryGetOutputFingerprint outputPath

                                            try
                                                // The compile returns the emitted module (refs normalized as
                                                // written) so the delta path can consume it directly instead of
                                                // re-parsing the file it just wrote.
                                                let! freshModule =
                                                    timeAsync "inProcessCompile" (fun () ->
                                                        async {
                                                            try
                                                                let namingMode =
                                                                    installInProcessCompileNamingState projectKey compileTcGlobals

                                                                return! compile (projectResults, outputPath, namingMode)
                                                            finally
                                                                clearInProcessCompileNamingState compileTcGlobals
                                                        })

                                                return Result.Ok(Some freshModule)
                                            with
                                            | HotReloadCompilationFailed errors ->
                                                return Result.Error(FSharpHotReloadError.CompilationFailed errors)
                                            | RecoverableException ex when
                                                not (
                                                    ex :? OutOfMemoryException
                                                    || ex :? StackOverflowException
                                                    || ex :? AccessViolationException
                                                )
                                                ->
                                                let outputFingerprintAfterCompile = tryGetOutputFingerprint outputPath

                                                if
                                                    hasOutputFingerprintChanged
                                                        outputPath
                                                        outputFingerprintBeforeCompile
                                                        outputFingerprintAfterCompile
                                                then
                                                    // The fast path may have modified the output before failing. Do
                                                    // not trust a potentially partial artifact as an external-build
                                                    // fallback input.
                                                    return
                                                        Result.Error(
                                                            FSharpHotReloadError.DeltaEmissionFailed(
                                                                $"In-process compile modified the output before failing: {ex.Message}"
                                                            )
                                                        )
                                                else
                                                    // Generation failed before the implementation output changed.
                                                    // Continue through the external-artifact path: its existing
                                                    // content fingerprint guard will accept a fresh external build
                                                    // and reject a stale one.
                                                    return Result.Ok None
                                    }

                            match inProcessCompileResult with
                            | Result.Error error -> return Result.Error error
                            | Result.Ok inProcessCompileResult ->

                                if not (File.Exists(outputPath)) then
                                    return
                                        Result.Error(
                                            FSharpHotReloadError.DeltaEmissionFailed(
                                                $"Output assembly '{outputPath}' was not found. Build the project before emitting a hot reload delta."
                                            )
                                        )
                                else
                                    // The same process wrote and closed the output when the in-process
                                    // compile ran; only poll for stability when an external writer produced it.
                                    if inProcessCompileResult.IsNone then
                                        do! waitForStableFile outputPath

                                    let validateOutputFingerprint outputFingerprint =
                                        timeSync "staleCheck" (fun () ->
                                            lock hotReloadGate (fun () ->
                                                match editAndContinueService.TryGetSession(projectKey) with
                                                | ValueNone -> None
                                                | ValueSome session ->
                                                    let symbolChanges =
                                                        computeSymbolChanges
                                                            tcGlobals
                                                            session.Capabilities
                                                            session.ImplementationFiles.Checked
                                                            implementationFiles.Checked

                                                    match mapSymbolChangesToDelta session.Baseline symbolChanges with
                                                    | Error mappingErrors ->
                                                        Some(
                                                            FSharpHotReloadError.UnsupportedEdit(
                                                                mappingErrors
                                                                |> List.map (
                                                                    RudeEditDiagnostics.unsupported
                                                                    >> FSharpHotReloadRudeEditMapping.ofDiagnostic
                                                                )
                                                            )
                                                        )
                                                    | Ok(updatedTypes, updatedMethods, accessorUpdates) ->
                                                        let hasUpdates =
                                                            not (List.isEmpty updatedTypes)
                                                            || not (List.isEmpty updatedMethods)
                                                            || not (List.isEmpty accessorUpdates)
                                                            || not (List.isEmpty symbolChanges.Added)

                                                        let committedFingerprint =
                                                            match committedOutputFingerprints.TryGetValue projectKey with
                                                            | true, fingerprint -> fingerprint
                                                            | false, _ -> None

                                                        if
                                                            (hasUpdates || trackedInputsChanged)
                                                            && not (
                                                                hasOutputFingerprintChanged
                                                                    outputPath
                                                                    committedFingerprint
                                                                    outputFingerprint
                                                            )
                                                        then
                                                            Some(
                                                                FSharpHotReloadError.DeltaEmissionFailed(
                                                                    $"Output assembly '{outputPath}' did not change after compilation; refusing to emit a delta from stale build output."
                                                                )
                                                            )
                                                        else
                                                            None))

                                    let ilModuleResult: Result<_, FSharpHotReloadError> =
                                        match inProcessCompileResult with
                                        | Some result ->
                                            // In-process compile already holds the emitted module; skip the
                                            // on-disk re-parse of the file this process just wrote.
                                            Ok(result.IlModule, result.EmittedArtifacts.AssemblyBytes)
                                        | None ->
                                            try
                                                timeSync "readAssembly" (fun () -> Ok(readAssembly outputPath))
                                            with RecoverableException ex ->
                                                Result.Error(
                                                    FSharpHotReloadError.DeltaEmissionFailed(
                                                        $"Failed to read updated assembly '{outputPath}': {ex.Message}"
                                                    )
                                                )

                                    // The typed tree diff does not see assembly and module attributes, and
                                    // the delta cannot carry them. Compare the images instead.
                                    let validateModuleLevelAttributes assemblyBytes =
                                        let fresh = FSharpHotReloadModuleLevelAttributes.read assemblyBytes

                                        lock hotReloadGate (fun () ->
                                            match baselineModuleLevelAttributes.TryGetValue projectKey with
                                            | true, baseline when baseline <> fresh ->
                                                Some(FSharpHotReloadError.UnsupportedEdit [ FSharpHotReloadModuleLevelAttributes.changed ])
                                            | _ -> None)

                                    match ilModuleResult with
                                    | Result.Error error -> return Result.Error error
                                    | Ok(ilModule, assemblyBytes) ->
                                        let outputFingerprint =
                                            FSharpHotReloadFileSystem.fingerprintAssembly outputPath assemblyBytes

                                        match
                                            validateOutputFingerprint outputFingerprint
                                            |> Option.orElseWith (fun () -> validateModuleLevelAttributes assemblyBytes)
                                        with
                                        | Some staleError -> return Result.Error staleError
                                        | None ->
                                            lock hotReloadGate (fun () ->
                                                match synthesizedTypeMaps.TryGetValue projectKey with
                                                | true, map ->
                                                    map.BeginSession()

                                                    setCompilerGeneratedNameMap
                                                        (tcGlobals.CompilerGlobalState.Value :> obj)
                                                        (map :> ICompilerGeneratedNameMap)
                                                | false, _ -> ())

                                            // Sequence-point tracking: the fresh compile's on-disk PDB carries the sequence
                                            // points the IL module read loses (readAssembly attaches no debug
                                            // points). It feeds line-shift detection, active-statement
                                            // remapping and the emitted PDB delta. Missing/unreadable PDBs
                                            // degrade gracefully (analysis stays inert, fail closed).
                                            let freshDebugPdb =
                                                match
                                                    inProcessCompileResult
                                                    |> Option.bind (fun result -> result.EmittedArtifacts.PdbBytes)
                                                with
                                                | Some _ -> None
                                                | None -> FSharpHotReloadFileSystem.tryReadMatchingPdb assemblyBytes outputPath

                                            // Both paths retain original output bytes and matching reader tokens.
                                            // A second write changes row order and tail calls in unchanged methods.
                                            let emittedArtifacts =
                                                match inProcessCompileResult with
                                                | Some result -> result.EmittedArtifacts
                                                | None ->
                                                    {
                                                        AssemblyBytes = assemblyBytes
                                                        PdbBytes = freshDebugPdb
                                                        TokenMappings = FSharp.Compiler.HotReloadBaseline.createReadModuleTokenMappings ()
                                                    }

                                            let emitDeltaResult =
                                                timeSync "emitDelta" (fun () ->
                                                    editAndContinueService.EmitDeltaForCompilation(
                                                        tcGlobals,
                                                        implementationFiles.Checked,
                                                        ilModule,
                                                        ?freshDebugPdb = freshDebugPdb,
                                                        emittedArtifacts = emittedArtifacts,
                                                        projectKey = projectKey,
                                                        deferCommit = true,
                                                        updatedLoweredImplementation = implementationFiles.Lowered
                                                    ))

                                            match emitDeltaResult with
                                            | Ok result ->
                                                if
                                                    result.Delta.UpdatedBaseline.IsSome
                                                    || not (List.isEmpty result.Delta.SequencePointUpdates)
                                                then
                                                    lock hotReloadGate (fun () ->
                                                        pendingOutputFingerprints[projectKey] <- outputFingerprint)

                                                let publicDelta = toPublicDelta result.Delta

                                                // Diagnostic side channel: FSHARP_HOTRELOAD_DUMP_DELTAS=<dir> persists
                                                // each emitted delta's blobs so a live session's output can be decoded
                                                // offline (metadata/IL/PDB plus the updated tokens). Best-effort only.
                                                match Environment.GetEnvironmentVariable EnvironmentVariableNames.HotReloadDumpDeltas with
                                                | null
                                                | "" -> ()
                                                | dumpDir ->
                                                    try
                                                        Directory.CreateDirectory dumpDir |> ignore

                                                        let timestamp = DateTime.UtcNow.ToString "yyyyMMdd-HHmmss-fff"

                                                        let stem = Path.Combine(dumpDir, $"delta-{timestamp}")

                                                        File.WriteAllBytes(stem + ".dmeta", publicDelta.Metadata)
                                                        File.WriteAllBytes(stem + ".dil", publicDelta.IL)

                                                        publicDelta.Pdb
                                                        |> Option.iter (fun pdb -> File.WriteAllBytes(stem + ".dpdb", pdb))

                                                        let tokens =
                                                            [
                                                                yield! publicDelta.UpdatedTypes |> List.map (sprintf "type 0x%08X")
                                                                yield! publicDelta.UpdatedMethods |> List.map (sprintf "method 0x%08X")
                                                            ]

                                                        File.WriteAllLines(stem + ".tokens.txt", tokens)
                                                    with
                                                    | :? IOException
                                                    | :? UnauthorizedAccessException
                                                    | :? System.Security.SecurityException
                                                    | :? ArgumentException
                                                    | :? NotSupportedException -> ()

                                                return Result.Ok publicDelta
                                            | Error HotReloadError.NoChanges ->
                                                // This output is equivalent to the committed generation, so a later
                                                // semantic edit needs a build newer than this one.
                                                lock hotReloadGate (fun () -> committedOutputFingerprints[projectKey] <- outputFingerprint)
                                                return Result.Error FSharpHotReloadError.NoChanges
                                            | Error error -> return Result.Error(mapHotReloadError error)
            finally
                match totalStopwatch with
                | ValueNone -> ()
                | ValueSome stopwatch -> finishTiming "total" stopwatch
        }

    /// <summary>
    /// Commits ALL pending project updates atomically (Roslyn's <c>CommitSolutionUpdate</c>):
    /// pending baselines, staged implementation files and staged output fingerprints advance
    /// together across every project in the session.
    /// </summary>
    member _.CommitSession() =
        lock hotReloadGate (fun () ->
            editAndContinueService.CommitAllPendingUpdates() |> ignore

            // Only the separate committed dictionary changes during enumeration.
            for KeyValue(projectKey, value) in pendingOutputFingerprints do
                committedOutputFingerprints[projectKey] <- value

            pendingOutputFingerprints.Clear())

    /// <summary>Discards ALL pending project updates (Roslyn's <c>DiscardSolutionUpdate</c>).</summary>
    member _.DiscardSession() =
        lock hotReloadGate (fun () ->
            editAndContinueService.DiscardPendingUpdate()
            pendingOutputFingerprints.Clear())

    member _.EndSession() =
        lock hotReloadGate (fun () ->
            synthesizedTypeMaps.Clear()
            committedOutputFingerprints.Clear()
            pendingOutputFingerprints.Clear()
            baselineModuleLevelAttributes.Clear()
            editAndContinueService.ResetSessionState())

    /// Session-wide capability set (Roslyn parity: a DebuggingSession-level property).
    member _.SetSessionCapabilities(capabilities: EditAndContinueCapabilities) =
        editAndContinueService.SetCapabilities(capabilities)

    /// Session-wide active statements (the break state describes the host process).
    member _.SetSessionActiveStatements(activeStatements: FSharpManagedActiveStatementDebugInfo seq) =
        editAndContinueService.SetActiveStatements(List.ofSeq activeStatements)

    member _.ProjectKeys = editAndContinueService.ProjectKeys

    member _.TryGetProjectSession(projectKey: FSharp.Compiler.HotReloadState.HotReloadProjectKey) =
        editAndContinueService.TryGetSession(projectKey)

/// <summary>
/// A hot reload (Edit and Continue) session — the F# analogue of Roslyn's
/// <c>DebuggingSession</c>. One instance per host session (a <c>dotnet watch</c> run, a debug
/// session), created via <c>FSharpChecker.CreateHotReloadSession</c>. The session owns
/// per-project committed state (snapshot view, emit baseline, generation chain) keyed by
/// <c>FSharpProjectIdentifier</c>, plus session-wide runtime capabilities and active
/// statements. Sessions are fully independent instances: creating a second session does not
/// disturb the first, and disposing one ends only that session.
/// </summary>
[<Experimental("This FCS API is experimental and subject to change.")>]
[<Sealed; AutoSerializable(false)>]
type FSharpHotReloadSession
    internal
    (
        hotReloadService: FSharpHotReloadService,
        parseAndCheckSnapshot: FSharpProjectSnapshot -> string -> Async<FSharpCheckProjectResults>,
        tryGetOutputPath: FSharpProjectSnapshot -> string option,
        // Registers a successfully baselined project (resolved output path + project key) in
        // the owning checker's live-session registry, which FSharpChecker.Compile consults to
        // scope in-process compiles of session-tracked projects to this session.
        onProjectBaselined: string -> FSharp.Compiler.HotReloadState.HotReloadProjectKey -> unit,
        // Removes this session's entries from that registry when the session ends.
        onDispose: unit -> unit,
        // Experimental (dotnet/fsharp#19941 dev-loop track): recompiles the output assembly
        // in-process from cached check results, bypassing an external `dotnet build`. Only
        // consulted by EmitDelta when FSHARP_HOTRELOAD_INPROCESS_COMPILE is truthy; None (or
        // the flag being unset) leaves the existing external-build contract untouched.
        inProcessCompile: (FSharpCheckProjectResults * string * HotReloadEmitNaming -> Async<HotReloadInProcessCompileResult>) option
    ) =

    let mutable disposed = 0
    let lifecycleGate = obj ()
    let operationGate = new SemaphoreSlim(1, 1)

    // Output paths explicitly supplied to AddProject, consulted before deriving the path from
    // the snapshot's command-line options (hosts whose snapshots carry no -o option).
    let outputPathOverrides =
        Dictionary<FSharp.Compiler.HotReloadState.HotReloadProjectKey, string>()

    let outputPathGate = obj ()

    // Tracked non-source on-disk inputs (embedded resources, key files, ...) observed when each
    // project's baseline was committed. EmitDelta compares the current on-disk state against
    // this snapshot: a tracked input change is not visible as a symbol edit, so it must force
    // the stale-build-output check even when the typed trees are unchanged. Staged/committed in
    // lockstep with the emit pipeline's pending/committed split (Commit promotes, Discard drops).
    let committedTrackedInputs =
        Dictionary<FSharp.Compiler.HotReloadState.HotReloadProjectKey, FSharp.Compiler.HotReload.TrackedInputs.TrackedInput list>()

    let pendingTrackedInputs =
        Dictionary<FSharp.Compiler.HotReloadState.HotReloadProjectKey, FSharp.Compiler.HotReload.TrackedInputs.TrackedInput list>()

    let trackedInputsGate = obj ()

    let computeTrackedInputs (projectSnapshot: FSharpProjectSnapshot) =
        FSharp.Compiler.HotReload.TrackedInputs.compute projectSnapshot.ProjectFileName projectSnapshot.ProjectConfig.OtherOptions

    let projectKeyOfSnapshot (projectSnapshot: FSharpProjectSnapshot) =
        let identifier = projectSnapshot.Identifier

        // Snapshot identifiers omit long output options. Keep distinct outputs in separate session baselines.
        let outputFileName =
            if String.IsNullOrEmpty identifier.OutputFileName then
                tryGetOutputPath projectSnapshot
                |> Option.defaultValue identifier.OutputFileName
            else
                identifier.OutputFileName

        FSharp.Compiler.HotReloadState.HotReloadProjectKey.Project(identifier.ProjectFileName, outputFileName)

    let resolveOutputPath (projectKey: FSharp.Compiler.HotReloadState.HotReloadProjectKey) (projectSnapshot: FSharpProjectSnapshot) =
        let overridePath =
            lock outputPathGate (fun () ->
                match outputPathOverrides.TryGetValue projectKey with
                | true, path -> Some path
                | false, _ -> None)

        match overridePath with
        | Some path -> Some path
        | None -> tryGetOutputPath projectSnapshot

    let ensureNotDisposed () =
        if Volatile.Read(&disposed) = 1 then
            raise (ObjectDisposedException(nameof FSharpHotReloadSession))

    // A session owns replay naming state and output files that cannot be updated concurrently.
    // Serialize lifecycle and update operations so overlapping emits cannot interleave compiler-
    // global state or race the DLL/PDB write pair.
    let runSerializedAsync (operation: unit -> Async<'T>) : Async<'T> =
        async {
            ensureNotDisposed ()
            let! cancellationToken = Async.CancellationToken
            do! operationGate.WaitAsync(cancellationToken) |> Async.AwaitTask

            try
                ensureNotDisposed ()
                let! result = operation ()
                ensureNotDisposed ()
                return result
            finally
                operationGate.Release() |> ignore
        }

    let runSerialized (operation: unit -> 'T) : 'T =
        ensureNotDisposed ()
        operationGate.Wait()

        try
            ensureNotDisposed ()
            operation ()
        finally
            operationGate.Release() |> ignore

    /// <summary>
    /// Captures the baseline of one more project into the session (Roslyn analog: capturing the
    /// per-module <c>EmitBaseline</c> when a module of the debugged process loads). The project's
    /// built output must exist on disk; build it before adding. Adding a project the session
    /// already tracks recaptures its baseline; other projects and the session-wide
    /// capability/active-statement state are untouched.
    /// The operation observes cancellation from its async computation, including waits for another operation or a stable output file.
    /// </summary>
    /// <param name="projectSnapshot">The snapshot describing the project to track.</param>
    /// <param name="outputPath">Overrides the output-assembly path derived from the snapshot's
    /// command-line options; required when the snapshot carries no output option.</param>
    /// <param name="userOpName">An optional string used for tracing compiler operations associated with this request.</param>
    member _.AddProject(projectSnapshot: FSharpProjectSnapshot, ?outputPath: string, ?userOpName: string) =
        let operation () =
            async {
                let opName = defaultArg userOpName "Unknown"

                use _ =
                    Activity.start
                        "FSharpHotReloadSession.AddProject"
                        [|
                            Activity.Tags.userOpName, opName
                            Activity.Tags.project, projectSnapshot.ProjectFileName
                        |]

                let projectKey = projectKeyOfSnapshot projectSnapshot

                let resolvedOutputPath =
                    outputPath
                    |> Option.orElseWith (fun () -> resolveOutputPath projectKey projectSnapshot)

                // Observe tracked inputs before the baseline capture so an input edited while the
                // capture runs is seen as changed by the next emit rather than silently absorbed.
                let trackedInputs = computeTrackedInputs projectSnapshot

                let! result =
                    hotReloadService.AddHotReloadProject
                        projectKey
                        (fun () -> parseAndCheckSnapshot projectSnapshot opName)
                        resolvedOutputPath

                match result, resolvedOutputPath with
                | Ok(), Some path ->
                    // AddProject completes asynchronously. Serialize its final registration with
                    // Dispose so an in-flight capture cannot resurrect a disposed session.
                    lock lifecycleGate (fun () ->
                        ensureNotDisposed ()

                        // A failed capture keeps the earlier baseline, so it must also keep that baseline's path.
                        if outputPath.IsSome then
                            lock outputPathGate (fun () -> outputPathOverrides[projectKey] <- path)

                        lock trackedInputsGate (fun () ->
                            committedTrackedInputs[projectKey] <- trackedInputs
                            pendingTrackedInputs.Remove projectKey |> ignore)

                        onProjectBaselined path projectKey)
                | _ -> ()

                return result
            }

        runSerializedAsync operation

    /// <summary>
    /// Emits a metadata/IL/PDB delta for the given project by diffing the snapshot's typed trees
    /// and rebuilt output against the project's COMMITTED baseline. The emitted update is staged
    /// as pending: after the host applies it (<c>MetadataUpdater.ApplyUpdate</c>), call
    /// <see cref="M:FSharp.Compiler.CodeAnalysis.FSharpHotReloadSession.Commit"/> to advance the
    /// committed view, or <see cref="M:FSharp.Compiler.CodeAnalysis.FSharpHotReloadSession.Discard"/>
    /// to drop it (Roslyn's EmitSolutionUpdate/CommitSolutionUpdate/DiscardSolutionUpdate split).
    /// Returns <c>NoActiveSession</c> for projects the session does not track.
    /// A cancelled call can leave its update staged, so call
    /// <see cref="M:FSharp.Compiler.CodeAnalysis.FSharpHotReloadSession.Discard"/> before the next emit.
    /// The operation observes cancellation from its async computation, including waits for another operation or a stable output file.
    /// </summary>
    /// <param name="projectSnapshot">The snapshot describing the edited project.</param>
    /// <param name="userOpName">An optional string used for tracing compiler operations associated with this request.</param>
    member _.EmitDelta(projectSnapshot: FSharpProjectSnapshot, ?userOpName: string) =
        let operation () =
            async {
                let opName = defaultArg userOpName "Unknown"

                use _ =
                    Activity.start
                        "FSharpHotReloadSession.EmitDelta"
                        [|
                            Activity.Tags.userOpName, opName
                            Activity.Tags.project, projectSnapshot.ProjectFileName
                        |]

                let projectKey = projectKeyOfSnapshot projectSnapshot

                let currentTrackedInputs = computeTrackedInputs projectSnapshot

                let trackedInputsChanged =
                    lock trackedInputsGate (fun () ->
                        match committedTrackedInputs.TryGetValue projectKey with
                        | true, committed -> committed <> currentTrackedInputs
                        | false, _ -> false)

                // Script rules check the project as an interactive compile (INTERACTIVE instead of
                // COMPILED, interactive code generation), which is not the compile that wrote the
                // baseline. An in-process emit from it can differ from the baseline in ways that a
                // delta cannot express, so the external build path handles such snapshots.
                let inProcessCompile =
                    if projectSnapshot.UseScriptResolutionRules then
                        None
                    else
                        inProcessCompile

                let! result =
                    hotReloadService.EmitHotReloadDelta
                        projectKey
                        (fun () -> parseAndCheckSnapshot projectSnapshot opName)
                        (resolveOutputPath projectKey projectSnapshot)
                        trackedInputsChanged
                        inProcessCompile

                match result with
                | Ok _ ->
                    // Stage the observed tracked-input state with the emitted update; Commit
                    // promotes it alongside the pending baseline, Discard drops it so the next
                    // emit re-compares against the unchanged committed view.
                    lock trackedInputsGate (fun () -> pendingTrackedInputs[projectKey] <- currentTrackedInputs)
                | Error FSharpHotReloadError.NoChanges ->
                    // The rebuilt output absorbed these inputs and left nothing to commit.
                    lock trackedInputsGate (fun () -> committedTrackedInputs[projectKey] <- currentTrackedInputs)
                | Error _ -> ()

                return result
            }

        runSerializedAsync operation

    /// <summary>
    /// Commits ALL pending project updates atomically — the runtime applied them, so the
    /// committed per-project baselines, diff inputs and generation counters advance together
    /// (Roslyn's <c>CommitSolutionUpdate</c>). No-op when nothing is pending.
    /// </summary>
    member _.Commit() =
        runSerialized (fun () ->
            lock trackedInputsGate (fun () ->
                // Only the separate committed dictionary changes during enumeration.
                for KeyValue(projectKey, value) in pendingTrackedInputs do
                    committedTrackedInputs[projectKey] <- value

                pendingTrackedInputs.Clear())

            hotReloadService.CommitSession())

    /// <summary>
    /// Discards ALL pending project updates — the host did not apply them, so the next emit
    /// diffs against the unchanged committed view (Roslyn's <c>DiscardSolutionUpdate</c>).
    /// </summary>
    member _.Discard() =
        runSerialized (fun () ->
            lock trackedInputsGate (fun () -> pendingTrackedInputs.Clear())
            hotReloadService.DiscardSession())

    /// <summary>
    /// Replaces the session-wide runtime capability set consulted by edit classification (for
    /// example after the target process reported its Edit and Continue capabilities). Applies to
    /// every project in the session; already-emitted deltas are unaffected.
    /// </summary>
    /// <param name="capabilities">Runtime capability names (for example <c>AddMethodToExistingType</c>); unknown names are ignored.</param>
    member _.UpdateCapabilities(capabilities: string seq) =
        runSerialized (fun () -> hotReloadService.SetSessionCapabilities(EditAndContinueCapabilities.Parse capabilities))

    /// <summary>
    /// Replaces the session-wide debugger-supplied active statements consulted by the next emit
    /// (the break state describes the host process, not one project). Pass an empty sequence to
    /// clear the set. Mirrors Roslyn's per-edit-session active-statement fetch, inverted to a
    /// push: the host reports the break state before emitting.
    /// </summary>
    member _.SetActiveStatements(activeStatements: FSharpManagedActiveStatementDebugInfo seq) =
        runSerialized (fun () -> hotReloadService.SetSessionActiveStatements(activeStatements))

    /// <summary>Identifiers of the projects the session currently tracks.</summary>
    member _.ProjectIdentifiers =
        ensureNotDisposed ()

        hotReloadService.ProjectKeys
        |> List.choose (function
            | FSharp.Compiler.HotReloadState.HotReloadProjectKey.Project(projectFileName, outputFileName) ->
                Some(ProjectSnapshot.FSharpProjectIdentifier(projectFileName, outputFileName))
            | FSharp.Compiler.HotReloadState.HotReloadProjectKey.CapturedOutput _
            | FSharp.Compiler.HotReloadState.HotReloadProjectKey.Ambient -> None)

    /// Test seam: the per-project session view (committed baseline joined with the
    /// session-wide capability/active-statement state).
    member internal _.TryGetProjectView(projectSnapshot: FSharpProjectSnapshot) =
        hotReloadService.TryGetProjectSession(projectKeyOfSnapshot projectSnapshot)

    /// <summary>Ends the session: all per-project state is dropped. Subsequent member calls
    /// raise <see cref="T:System.ObjectDisposedException"/>. Other sessions are unaffected.</summary>
    interface IDisposable with
        member _.Dispose() =
            if Interlocked.Exchange(&disposed, 1) = 0 then
                operationGate.Wait()

                try
                    lock lifecycleGate (fun () ->
                        onDispose ()
                        hotReloadService.EndSession())
                finally
                    operationGate.Release() |> ignore
                    operationGate.Dispose()
