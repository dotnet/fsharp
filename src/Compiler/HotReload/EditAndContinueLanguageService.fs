namespace FSharp.Compiler.HotReload

open System
open System.IO

open Internal.Utilities.Library
open FSharp.Compiler
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.HotReloadBaseline
open FSharp.Compiler.IlxDeltaEmitter
open FSharp.Compiler.HotReload.DeltaBuilder
open FSharp.Compiler.TypedTree
open FSharp.Compiler.SynthesizedTypeMaps
open FSharp.Compiler.EnvironmentHelpers

/// <summary>
/// Entry point mirroring Roslyn's <c>EditAndContinueLanguageService</c>. It centralises session lifecycle
/// management so callers do not talk to <see cref="HotReloadState"/> directly.
/// </summary>
type internal FSharpEditAndContinueLanguageService private (getSessionStore: unit -> HotReloadState.HotReloadSessionStore) =

    static let lazyInstance =
        lazy FSharpEditAndContinueLanguageService(fun () -> FSharp.Compiler.HotReloadState.getSessionStore ())

    let sessionStore () = getSessionStore ()
    static let traceMetadataFlagName = EnvironmentVariableNames.HotReloadTraceMetadata

    static let traceMethodsFlagName = EnvironmentVariableNames.HotReloadTraceMethods

    static let traceTimingFlagName = EnvironmentVariableNames.HotReloadTraceTiming

    static let traceTiming = lazy (isEnvVarTruthy traceTimingFlagName)

    // Keep hot reload activity tags local so Activity.fsi stays main-compatible.
    static let activityTagGeneration = "generation"

    static let activityTagHotReloadAction = "hotReloadAction"

    static let shouldTraceMetadata () = isEnvVarTruthy traceMetadataFlagName

    static let shouldTraceMethods () = isEnvVarTruthy traceMethodsFlagName

    static let finishTiming stage (stopwatch: System.Diagnostics.Stopwatch) =
        stopwatch.Stop()
        printfn "[fsharp-hotreload][timing] %s=%dms" stage stopwatch.ElapsedMilliseconds

    static let dedupeMethodKeys (keys: MethodDefinitionKey list) =
        let seen = Collections.Generic.HashSet<MethodDefinitionKey>(HashIdentity.Structural)

        keys
        |> List.fold (fun acc key -> if seen.Add key then key :: acc else acc) []
        |> List.rev

    /// Index of the '@' that starts the generated part of a compiler-generated type name, or -1.
    /// A baseline compiled without hot reload names (`lineNamed`) names these types after source
    /// lines, `f@12`, where hot reload names them `f@hotreload`.
    static let generatedNameMarkerIndex (lineNamed: bool) (declaringType: string) =
        let markerIndex = declaringType.IndexOf("@hotreload", StringComparison.Ordinal)

        if markerIndex > 0 || not lineNamed then
            markerIndex
        else
            let simpleName =
                declaringType.Substring(max (declaringType.LastIndexOf('.')) (declaringType.LastIndexOf('+')) + 1)

            if GeneratedNames.IsLineNumberedSynthesizedName simpleName then
                declaringType.LastIndexOf('@')
            else
                -1

    static let tryGetStartupRoot (lineNamed: bool) (declaringType: string) =
        let markerIndex = generatedNameMarkerIndex lineNamed declaringType

        if markerIndex <= 0 then
            None
        else
            let prefix = declaringType.Substring(0, markerIndex)
            let lastDot = prefix.LastIndexOf('.')

            if lastDot > 0 then
                Some(prefix.Substring(0, lastDot))
            else
                None

    /// The types that hold the compiler-generated classes that a method body of the fresh module
    /// creates, or whose cached instance it loads: a closure with no captured values keeps one
    /// instance in a static field of its class.
    /// Without realsig, the classes of a member nest in the module that holds its type, or, for a
    /// type in a namespace, in the startup class of its file.
    static let holdersOfCreatedClasses (lineNamed: bool) (ilModule: ILModuleDef) (methodKey: MethodDefinitionKey) =
        let rec tryFindTypeDef (enclosing: ILTypeDef list) (typeDefs: ILTypeDef list) =
            typeDefs
            |> List.tryPick (fun typeDef ->
                let fullName =
                    (mkRefForNestedILTypeDef ILScopeRef.Local (enclosing, typeDef)).FullName

                if fullName = methodKey.DeclaringType then
                    Some typeDef
                elif methodKey.DeclaringType.StartsWith(fullName + ".", StringComparison.Ordinal) then
                    tryFindTypeDef (enclosing @ [ typeDef ]) (typeDef.NestedTypes.AsList())
                else
                    None)

        match tryFindTypeDef [] (ilModule.TypeDefs.AsList()) with
        | None -> []
        | Some typeDef ->
            [
                for methodDef in typeDef.Methods.FindByName methodKey.Name do
                    match methodDef.Code with
                    | Some code ->
                        for instr in code.Instrs do
                            match instr with
                            | I_newobj(methodSpec, _) ->
                                yield! Option.toList (tryGetStartupRoot lineNamed methodSpec.MethodRef.DeclaringTypeRef.FullName)
                            | I_ldsfld(_, fieldSpec) when
                                fieldSpec.Name = AbstractIL.ILX.Types.ClosureInstanceFieldName
                                && fieldSpec.DeclaringTypeRef.Scope.IsLocalRef
                                ->
                                yield! Option.toList (tryGetStartupRoot lineNamed fieldSpec.DeclaringTypeRef.FullName)
                            | _ -> ()
                    | None -> ()
            ]

    // Roslyn parity intent: preserve user-authored method identity first, then include
    // compiler-generated companion methods tied to the same startup scope so transformed
    // CE/async output shapes apply in place.
    static let augmentWithCompilerGeneratedCompanions
        (baseline: FSharpEmitBaseline)
        (ilModule: ILModuleDef)
        (updatedMethods: MethodDefinitionKey list)
        =
        let baselineMethods =
            baseline.MethodTokens |> Map.toSeq |> Seq.map fst |> Seq.toArray

        // Without hot reload names, closure types carry source line names. The emitter requires a
        // restart when such a type moves, so the bodies of the types that keep their names update here.
        let lineNamed = not (provesSynthesizedNameOrder baseline)
        let tryGetStartupRoot = tryGetStartupRoot lineNamed

        let isLineNamedTypeOf (memberName: string) (declaringType: string) =
            let markerIndex = generatedNameMarkerIndex lineNamed declaringType

            lineNamed
            && markerIndex > 0
            && declaringType.Substring(0, markerIndex).EndsWith("." + memberName, StringComparison.Ordinal)

        let globalStartupRoots =
            baselineMethods
            |> Array.choose (fun candidate -> tryGetStartupRoot candidate.DeclaringType)
            |> Array.distinct

        let companions =
            updatedMethods
            |> List.collect (fun updatedMethod ->
                let marker = updatedMethod.Name + "@hotreload"

                let directMatches =
                    baselineMethods
                    |> Array.choose (fun candidate ->
                        let matchesDeclaringType =
                            candidate.DeclaringType.IndexOf(marker, StringComparison.Ordinal) >= 0
                            || isLineNamedTypeOf updatedMethod.Name candidate.DeclaringType

                        let matchesMethodName = candidate.Name.StartsWith(marker, StringComparison.Ordinal)

                        if matchesDeclaringType || matchesMethodName then
                            Some candidate
                        else
                            None)

                let directRoots =
                    directMatches
                    |> Array.choose (fun candidate -> tryGetStartupRoot candidate.DeclaringType)
                    |> Array.distinct

                let startupRoots, ownHolders =
                    if directRoots.Length > 0 then
                        // A name match can be a class of another member with the same name, or a type
                        // that the source declares, in another module. The classes of the method nest
                        // in its own type or in the types that hold the classes its body creates or loads.
                        directRoots,
                        updatedMethod.DeclaringType
                        :: holdersOfCreatedClasses lineNamed ilModule updatedMethod
                    else
                        globalStartupRoots, []

                baselineMethods
                |> Array.choose (fun candidate ->
                    let isCompilerGeneratedCompanion =
                        generatedNameMarkerIndex lineNamed candidate.DeclaringType > 0

                    let inTransitiveScope =
                        startupRoots
                        |> Array.exists (fun root -> candidate.DeclaringType.StartsWith(root + ".", StringComparison.Ordinal))
                        || (match tryGetStartupRoot candidate.DeclaringType with
                            | Some holder -> List.contains holder ownHolders
                            | None -> false)

                    if isCompilerGeneratedCompanion && inTransitiveScope then
                        Some candidate
                    else
                        None)
                |> Array.toList)

        let augmented = dedupeMethodKeys (updatedMethods @ companions)

        if shouldTraceMethods () && not (List.isEmpty companions) then
            let names =
                companions
                |> Seq.map (fun key -> $"{key.DeclaringType}::{key.Name}")
                |> String.concat ", "

            printfn "[fsharp-hotreload][service] compiler-generated companion methods selected: %s" names

        augmented

    static let createSynthesizedMapFromBaseline (baseline: FSharpEmitBaseline) =
        let map = FSharpSynthesizedTypeMaps()

        let snapshot =
            baseline.SynthesizedNameSnapshot
            |> Map.toSeq
            |> Seq.map (fun (k, v) -> struct (k, v))

        match baseline.SynthesizedNameSnapshotSource with
        | SynthesizedNameSnapshotSource.Recorded -> map.LoadRecordedSnapshot snapshot
        | SynthesizedNameSnapshotSource.Reconstructed -> map.LoadSnapshot snapshot

        map.BeginSession()
        map

    new(sessionStore: HotReloadState.HotReloadSessionStore) = FSharpEditAndContinueLanguageService(fun () -> sessionStore)

    /// <summary>Singleton instance consumed by CLI and IDE hosts.</summary>
    static member Instance = lazyInstance.Value

    /// <summary>
    /// Initialise or replace the current baseline and reset the generation counters. When the host
    /// negotiated runtime capabilities, pass them via <paramref name="capabilities"/>; otherwise the
    /// session defaults to <see cref="EditAndContinueCapabilities.BaselineOnly"/>. Replaces the
    /// WHOLE session (legacy single-session semantics); pass <paramref name="projectKey"/> to
    /// record the project identity the new session is keyed by.
    /// </summary>
    member _.StartSession
        (baseline: FSharpEmitBaseline, ?capabilities: EditAndContinueCapabilities, ?projectKey: HotReloadState.HotReloadProjectKey)
        : HotReloadState.HotReloadSessionStart =
        use _ =
            Activity.start
                "HotReload.StartSession"
                [|
                    Activity.Tags.project, baseline.ModuleId.ToString()
                    activityTagHotReloadAction, "baseline"
                |]

        sessionStore()
            .SetBaseline(
                baseline,
                HotReloadState.HotReloadImplementationFiles.OfLowered(CheckedAssemblyAfterOptimization []),
                ?capabilities = capabilities,
                ?key = projectKey
            )

    /// <summary>
    /// Initialise or replace the current baseline together with the optimized implementation files
    /// of the compile that captured it.
    /// </summary>
    member _.StartSession
        (
            baseline: FSharpEmitBaseline,
            implementationFiles: CheckedAssemblyAfterOptimization,
            ?capabilities: EditAndContinueCapabilities,
            ?projectKey: HotReloadState.HotReloadProjectKey
        ) : HotReloadState.HotReloadSessionStart =
        use _ =
            Activity.start
                "HotReload.StartSession"
                [|
                    Activity.Tags.project, baseline.ModuleId.ToString()
                    activityTagHotReloadAction, "baseline+impl"
                |]

        sessionStore()
            .SetBaseline(
                baseline,
                HotReloadState.HotReloadImplementationFiles.OfLowered implementationFiles,
                ?capabilities = capabilities,
                ?key = projectKey
            )

    /// <summary>
    /// Adds (or recaptures) the baseline of ONE project without replacing the other projects in
    /// the session or its session-wide capability/active-statement state (the session-entity
    /// semantic; Roslyn analog: one more per-module <c>EmitBaseline</c> in a DebuggingSession).
    /// </summary>
    member _.AddProject
        (
            projectKey: HotReloadState.HotReloadProjectKey,
            baseline: FSharpEmitBaseline,
            implementationFiles: HotReloadState.HotReloadImplementationFiles
        ) : HotReloadState.HotReloadSessionStart =
        use _ =
            Activity.start
                "HotReload.AddProject"
                [|
                    Activity.Tags.project, baseline.ModuleId.ToString()
                    activityTagHotReloadAction, "baseline+impl"
                |]

        sessionStore().AddProject(projectKey, baseline, implementationFiles)

    /// <summary>Attempts to fetch the current baseline.</summary>
    member _.TryGetBaseline() = sessionStore().TryGetBaseline()

    /// <summary>Attempts to fetch the current session (baseline + generation metadata).</summary>
    member _.TryGetSession(?projectKey: HotReloadState.HotReloadProjectKey) =
        sessionStore().TryGetSession(?key = projectKey)

    /// <summary>Attempts to restore the active session from the last committed snapshot.</summary>
    member _.TryRestoreSession(?projectKey: HotReloadState.HotReloadProjectKey) =
        sessionStore().TryRestoreSession(?key = projectKey)

    /// <summary>Updates the stored EncId after a successful delta application.</summary>
    member _.OnDeltaApplied(generationId: Guid) =
        sessionStore().RecordDeltaApplied(generationId)

    /// <summary>
    /// Replaces the runtime capability set consulted by edit classification for the active
    /// session. Safe at any point: capabilities are read per-emit. Returns false when no
    /// session is active.
    /// </summary>
    member _.UpdateCapabilities(capabilities: EditAndContinueCapabilities) =
        sessionStore().UpdateCapabilities(capabilities)

    /// <summary>Clears the session, typically when hot reload is disabled or the build finishes.</summary>
    member _.EndSession() = sessionStore().ClearBaseline()

    /// <summary>Clears both active and restorable session state.</summary>
    member _.ResetSessionState() = sessionStore().ClearSessionState()

    /// <summary>
    /// Emits a delta for the supplied request; callers may commit the delta by invoking <see cref="OnDeltaApplied"/>.
    /// <paramref name="freshDebugPdb"/> optionally carries the fresh compile's on-disk portable PDB:
    /// modules read back from disk have no debug points, so the sibling PDB is the real
    /// source of the fresh sequence points for line-shift detection, active-statement remapping and
    /// the emitted PDB delta.
    /// <paramref name="emittedArtifacts"/> retains original compiler bytes and matching tokens for disk-backed modules.
    /// </summary>
    member _.EmitDelta
        (
            request: DeltaEmissionRequest,
            ?freshDebugPdb: byte[],
            ?emittedArtifacts: HotReloadEmittedArtifacts,
            ?projectKey: HotReloadState.HotReloadProjectKey
        ) =
        let trace = shouldTraceMetadata ()

        if trace then
            let asm = typeof<FSharpEditAndContinueLanguageService>.Assembly

            let message =
                $"[fsharp-hotreload][service] EmitDelta invoked (assembly={asm.Location})\n"

            printf "%s" message

            try
                let path = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-service.log")
                File.AppendAllText(path, message)
            with :? IOException as ex ->
                eprintfn "[fsharp-hotreload][service] Failed to write trace log: %s" ex.Message

        match sessionStore().TryGetSession(?key = projectKey) with
        | ValueNone -> Error HotReloadError.NoActiveSession
        | ValueSome session when session.PendingUpdate.IsSome ->
            Error(
                HotReloadError.UnsupportedEdit
                    [
                        RudeEditDiagnostics.unsupported
                            "A hot reload update is already pending. Commit or discard it before emitting another update."
                    ]
            )
        | ValueSome session ->
            use _ =
                Activity.start
                    "HotReload.EmitDelta"
                    [|
                        activityTagGeneration, string session.CurrentGeneration
                        Activity.Tags.project, session.Baseline.ModuleId.ToString()
                    |]

            try
                if trace then
                    printfn
                        "[fsharp-hotreload][service] session prev=%A baselineEncId=%O"
                        session.PreviousGenerationId
                        session.Baseline.EncId

                // The session names each closure of a member with a baseline table. A closure does
                // not take a name that the source gives to a type where the closure nests, so the
                // name cannot identify the closure in this build.
                match tryFindClosureNameOfSourceType request.IlModule request.RefreshedClosureNameRows with
                | Some name -> raise (HotReloadUnsupportedEditException(closureNameOfSourceTypeMessage name))
                | None -> ()

                let synthesizedMap = createSynthesizedMapFromBaseline session.Baseline

                let deltaRequest =
                    {
                        IlxDeltaRequest.Baseline = session.Baseline
                        UpdatedTypes = request.UpdatedTypes
                        UpdatedMethods = request.UpdatedMethods
                        UpdatedAccessors = request.UpdatedAccessors
                        Module = request.IlModule
                        SymbolChanges = request.SymbolChanges
                        CurrentGeneration = session.CurrentGeneration
                        PreviousGenerationId = session.PreviousGenerationId
                        SynthesizedNames = Some synthesizedMap
                        EmittedArtifacts = emittedArtifacts
                    }

                let delta =
                    FSharp.Compiler.IlxDeltaEmitter.emitDeltaWithDebugData freshDebugPdb deltaRequest

                // A semantic emit must materialize at least one row besides the mandatory
                // Module row. Do not stage an advanced baseline for an empty generation.
                let hasMaterializedGeneration =
                    delta.EncMap
                    |> Array.exists (fun (table, _) -> table <> FSharp.Compiler.AbstractIL.BinaryConstants.TableNames.Module)

                let delta =
                    if hasMaterializedGeneration then
                        delta
                    else
                        { delta with UpdatedBaseline = None }

                if trace then
                    let line = $"[fsharp-hotreload][service] EmitDelta produced encLog={delta.EncLog}\n"
                    printf "%s" line

                    try
                        let path = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-service.log")
                        File.AppendAllText(path, line)
                    with :? IOException as ex ->
                        eprintfn "[fsharp-hotreload][service] Failed to write trace log: %s" ex.Message

                // Active statements: remap the debugger-supplied active statements against the emitted
                // delta BEFORE any session state is staged — a rude remap (an edit that destroys
                // an active statement or changes the statement a non-leaf frame is suspended in)
                // blocks the whole update, leaving the session at the previous generation.
                let activeStatementRemap =
                    let recompiledTokens =
                        delta.AddedOrChangedMethods |> List.map _.MethodToken |> Set.ofList

                    ActiveStatementAnalysis.remapActiveStatements
                        session.Baseline.SequencePointSnapshots
                        delta.ChainedSequencePoints
                        recompiledTokens
                        session.ActiveStatements

                match activeStatementRemap with
                | Error rudeMessages ->
                    let details = String.concat Environment.NewLine rudeMessages

                    Error(
                        HotReloadError.UnsupportedEdit
                            [
                                RudeEditDiagnostics.unsupported (
                                    $"Updating an active statement requires restarting the application.{Environment.NewLine}{details}"
                                )
                            ]
                    )
                | Ok activeStatementResults ->

                    let delta =
                        { delta with
                            ActiveStatementUpdates = activeStatementResults
                        }

                    let delta =
                        match delta.UpdatedBaseline with
                        | Some updatedBaseline ->
                            // Generation chaining: replace the updated methods' EnC debug
                            // information with the data recomputed from the fresh typed tree.
                            // The delta PDB does not carry EnC CDI rows, so this in-memory chain
                            // is what the closure mapping consumes.
                            let updatedMethodTokens = delta.AddedOrChangedMethods |> List.map _.MethodToken

                            let chainedBaseline =
                                chainEncMethodDebugInfos updatedBaseline request.RefreshedEncDebugInfos updatedMethodTokens

                            // Closure mapping: chain the refreshed occurrence-chain ->
                            // closure-name tables forward with the same replace-or-drop
                            // semantics, so the NEXT delta compile's allocator sees this
                            // generation's names for the updated methods.
                            let chainedBaseline =
                                chainClosureNameRows chainedBaseline request.RefreshedClosureNameRows updatedMethodTokens

                            if trace then
                                printfn
                                    "[fsharp-hotreload][service] staging pending baseline encId=%O baseId=%O newBaselineEncId=%O"
                                    delta.GenerationId
                                    delta.BaseGenerationId
                                    chainedBaseline.EncId

                            sessionStore().UpdateBaseline(chainedBaseline, ?key = projectKey)

                            { delta with
                                UpdatedBaseline = Some chainedBaseline
                            }
                        | None -> delta

                    Ok { Delta = delta }
            with
            | HotReloadUnsupportedEditException message -> Error(HotReloadError.UnsupportedEdit [ RudeEditDiagnostics.unsupported message ])
            | RecoverableException ex -> Error(HotReloadError.DeltaEmissionException ex)

    /// <summary>Returns <c>true</c> if a hot reload session is active.</summary>
    member _.IsSessionActive = sessionStore().TryGetSession().IsSome

    /// <summary>Convenience helper that both emits and commits a delta when the request succeeds.</summary>
    member this.EmitAndCommitDelta(request: DeltaEmissionRequest) =
        match this.EmitDelta(request) with
        | Ok result ->
            this.OnDeltaApplied(result.Delta.GenerationId)
            Ok result
        | Error error -> Error error

    member this.EmitDeltaForCompilation
        (
            tcGlobals: TcGlobals,
            updatedImplementation: CheckedAssemblyAfterOptimization,
            ilModule: ILModuleDef,
            ?freshDebugPdb: byte[],
            ?emittedArtifacts: HotReloadEmittedArtifacts,
            ?projectKey: HotReloadState.HotReloadProjectKey,
            ?deferCommit: bool,
            ?updatedLoweredImplementation: CheckedAssemblyAfterOptimization
        ) : Result<DeltaEmissionResult, HotReloadError> =
        // Deferred commit (the session-entity flow): stage everything as the project's pending
        // update and let the host commit/discard all projects together (Roslyn's
        // EmitSolutionUpdate/CommitSolutionUpdate split). The legacy flow commits immediately.
        let deferCommit = defaultArg deferCommit false

        // Without a lowered tree, the updated tree is the optimized tree of a capture compile.
        let updatedFiles: HotReloadState.HotReloadImplementationFiles =
            {
                Checked = updatedImplementation
                Lowered = defaultArg updatedLoweredImplementation updatedImplementation
            }

        let shouldTraceTiming = traceTiming.Value

        let timeSync stage work =
            if shouldTraceTiming then
                let stopwatch = System.Diagnostics.Stopwatch.StartNew()

                try
                    work ()
                finally
                    finishTiming stage stopwatch
            else
                work ()

        // Restore from the last committed snapshot before emitting if an overlapping
        // compile cleared the currently active session.
        let sessionOpt = sessionStore().TryRestoreSession(?key = projectKey)

        match sessionOpt with
        | ValueNone -> Error HotReloadError.NoActiveSession
        | ValueSome session ->
            use _ =
                Activity.start
                    "HotReload.EmitDeltaForCompilation"
                    [|
                        activityTagGeneration, string session.CurrentGeneration
                        Activity.Tags.project, session.Baseline.ModuleId.ToString()
                    |]

            let symbolChanges =
                timeSync "symbolChanges" (fun () ->
                    computeSymbolChanges tcGlobals session.Capabilities session.ImplementationFiles.Checked updatedImplementation)

            if not (List.isEmpty symbolChanges.RudeEdits) then
                // Carry the per-edit structured diagnostics (Id + Severity + Message, including
                // which runtime capability is missing for RudeEditKind.NotSupportedByRuntime) so
                // hosts can report an actionable reason instead of a pre-flattened string.
                Error(HotReloadError.UnsupportedEdit(RudeEditDiagnostics.ofRudeEdits symbolChanges.RudeEdits))
            elif not (List.isEmpty symbolChanges.Deleted) then
                Error(
                    HotReloadError.UnsupportedEdit
                        [
                            RudeEditDiagnostics.unsupported "Deleted symbols detected; full rebuild required."
                        ]
                )
            else
                let buildRequestResult =
                    timeSync "buildRequest" (fun () ->
                        match mapSymbolChangesToDelta session.Baseline symbolChanges with
                        | Error mappingErrors ->
                            Error(HotReloadError.UnsupportedEdit(mappingErrors |> List.map RudeEditDiagnostics.unsupported))
                        | Ok(updatedTypes, updatedMethods, accessorUpdates) ->
                            let updatedMethods =
                                augmentWithCompilerGeneratedCompanions session.Baseline ilModule updatedMethods

                            // Insert-only edits (for example, adding an allowed non-virtual method) may not produce
                            // method-body updates, but still need to flow to IlxDeltaEmitter so new MethodDef rows are emitted.
                            let hasUpdates =
                                not (List.isEmpty updatedTypes)
                                || not (List.isEmpty updatedMethods)
                                || not (List.isEmpty accessorUpdates)
                                || not (List.isEmpty symbolChanges.Added)

                            let closureNames =
                                computeMemberClosureNamesWithScope
                                    tcGlobals
                                    session.Baseline
                                    ImplementationFileScope.Full
                                    session.ImplementationFiles.Lowered
                                    updatedFiles.Lowered
                                    session.CurrentGeneration

                            let sessionClosureNames =
                                closureNames
                                |> List.map (fun memberNames ->
                                    memberNames.MethodToken,
                                    memberNames.Named
                                    |> List.map (fun (occurrence, assignment) ->
                                        FSharp.Compiler.ClosureNameAllocator.occurrenceOrdinalChain occurrence, assignment.Name)
                                    |> Map.ofList)
                                |> Map.ofList

                            // The compile named its closures before the session saw the edit: from this
                            // session's committed state in this process, from the fresh tree alone in
                            // another one, or from a compile that the session refused.
                            let emittedClosureNames =
                                // Without a member to check, the PDB decode and the scan of the module find nothing.
                                if not hasUpdates || List.isEmpty closureNames then
                                    Ok sessionClosureNames
                                else
                                    // A closure does not take a name that the source gives to a type where the closure nests.
                                    match tryFindClosureNameOfSourceType ilModule sessionClosureNames with
                                    | Some name -> Error [ closureNameOfSourceTypeMessage name ]
                                    | None ->
                                        // The sequence points of the emitter: the on-disk PDB, else the one of
                                        // the in-process compile.
                                        let freshSequencePoints =
                                            freshDebugPdb
                                            |> Option.orElse (emittedArtifacts |> Option.bind _.PdbBytes)
                                            |> Option.map ActiveStatementAnalysis.decodeMethodSequencePoints
                                            |> Option.defaultValue Map.empty

                                        HotReloadClosureNameCheck.checkEmittedClosureNames
                                            closureNames
                                            (session.Baseline.TypeTokens |> Map.keys)
                                            ilModule
                                            freshSequencePoints
                                        |> Result.mapError (
                                            List.map (fun mismatch ->
                                                $"{mismatch} The build did not compile against the closures of the running code. Rebuild and restart the application.")
                                        )

                            match emittedClosureNames with
                            | Error messages ->
                                Error(
                                    HotReloadError.UnsupportedEdit [ for message in messages -> RudeEditDiagnostics.unsupported message ]
                                )
                            | Ok emittedClosureNames ->

                                // Sequence-point tracking: even when the typed-tree diff found no semantic edits (its hashes are
                                // deliberately range-independent), the fresh compile's sequence points may have
                                // moved — a line-shift edit (blank line/comment above a method). The emitter
                                // detects those by diffing sequence points against the committed snapshot, so
                                // emission proceeds and "no changes" is decided from the emitted artifacts
                                // (Roslyn parity: line-only document changes are significant valid changes).
                                let request: DeltaEmissionRequest =
                                    {
                                        IlModule = ilModule
                                        UpdatedTypes = updatedTypes
                                        UpdatedMethods = updatedMethods
                                        UpdatedAccessors = accessorUpdates
                                        SymbolChanges = Some symbolChanges
                                        // Recomputed occurrence data from the fresh typed tree; EmitDelta
                                        // chains it into the next-generation baseline for the updated methods.
                                        RefreshedEncDebugInfos =
                                            computeRefreshedEncMethodDebugInfosWithScope
                                                tcGlobals
                                                session.Baseline
                                                ImplementationFileScope.ReferenceChanged
                                                (Some session.ImplementationFiles.Checked)
                                                updatedImplementation
                                        // The closure names of the compile, which the next compile reuses.
                                        RefreshedClosureNameRows = emittedClosureNames
                                    }

                                Ok(request, hasUpdates))

                match buildRequestResult with
                | Error error -> Error error
                | Ok(request, hasUpdates) ->
                    let emitCoreResult =
                        timeSync "emitCore" (fun () ->
                            this.EmitDelta(
                                request,
                                ?freshDebugPdb = freshDebugPdb,
                                ?emittedArtifacts = emittedArtifacts,
                                ?projectKey = projectKey
                            ))

                    match emitCoreResult with
                    | Ok result ->
                        let delta = result.Delta

                        if delta.UpdatedBaseline.IsSome then
                            if deferCommit then
                                // Stage the fresh diff inputs with the pending baseline; the
                                // host's session-wide Commit advances both together.
                                sessionStore().StagePendingImplementationFiles(updatedFiles, ?key = projectKey)
                            else
                                this.CommitPendingUpdate(delta.GenerationId)
                                sessionStore().UpdateImplementationFiles(updatedFiles, ?key = projectKey)

                            Ok result
                        elif not (List.isEmpty delta.SequencePointUpdates) then
                            // Line-shift-only update: no metadata/IL, no generation consumed.
                            // The debugger still owns the update, so deferred hosts must be able
                            // to commit or discard the rebound source view just like a metadata delta.
                            match delta.ChainedSequencePoints with
                            | Some snapshots ->
                                if deferCommit then
                                    sessionStore().StageLineOnlyUpdate(snapshots, updatedFiles, ?key = projectKey)
                                else
                                    sessionStore().UpdateCommittedSequencePoints(snapshots, ?key = projectKey)
                                    sessionStore().UpdateImplementationFiles(updatedFiles, ?key = projectKey)

                                Ok result
                            | None ->
                                Error(
                                    HotReloadError.UnsupportedEdit
                                        [
                                            RudeEditDiagnostics.unsupported
                                                "The line-only update did not produce a chained sequence-point snapshot; full rebuild required."
                                        ]
                                )
                        elif hasUpdates then
                            // Never consume fresh diff inputs for a semantic edit that the emitter
                            // failed to materialize. Treating it as success would silently lose the edit.
                            Error(
                                HotReloadError.UnsupportedEdit
                                    [
                                        RudeEditDiagnostics.unsupported
                                            "Semantic edits did not materialize into a hot reload delta; full rebuild required."
                                    ]
                            )
                        else
                            Error HotReloadError.NoChanges
                    | Error error -> Error error

    /// <summary>Explicit commit hook mirroring Roslyn's service contract.</summary>
    member this.CommitPendingUpdate(generationId: Guid) = this.OnDeltaApplied(generationId)

    /// <summary>
    /// Commits ALL pending project updates atomically without generation-id validation —
    /// the session entity's solution-wide commit (Roslyn's <c>CommitSolutionUpdate</c>).
    /// Returns the committed generation ids (empty when nothing was pending).
    /// </summary>
    member _.CommitAllPendingUpdates() = sessionStore().CommitAllPending()

    /// <summary>Explicit discard hook mirroring Roslyn's pending-update semantics (solution-wide).</summary>
    member _.DiscardPendingUpdate() = sessionStore().DiscardPendingUpdate()

    /// <summary>Keys of the projects currently active in the session.</summary>
    member _.ProjectKeys = sessionStore().ProjectKeys

    /// <summary>Unconditionally sets the session-wide capability set (session-entity creation path).</summary>
    member _.SetCapabilities(capabilities: EditAndContinueCapabilities) =
        sessionStore().SetCapabilities(capabilities)

    /// <summary>Unconditionally replaces the session-wide active statements (session-entity path).</summary>
    member _.SetActiveStatements(activeStatements: FSharp.Compiler.CodeAnalysis.FSharpManagedActiveStatementDebugInfo list) =
        sessionStore().SetActiveStatements(activeStatements)
