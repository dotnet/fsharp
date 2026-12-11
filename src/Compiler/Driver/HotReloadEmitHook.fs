module internal FSharp.Compiler.HotReloadEmitHook

open FSharp.Compiler.EnvironmentHelpers
open System
open System.Collections.Generic
open System.IO
open FSharp.Compiler
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.AbstractIL.ILBinaryWriter
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerGlobalState
open FSharp.Compiler.CompilerGeneratedNameMapState
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.GeneratedNames
open FSharp.Compiler.HotReload
open FSharp.Compiler.HotReloadBaseline
open FSharp.Compiler.HotReloadPdb
open FSharp.Compiler.SynthesizedTypeMaps
open FSharp.Compiler.Text.Range

/// Rejects an emitted closure-name recording that disagrees with CDI reconstruction.
let internal validateClosureNameRows (derivedRows: Map<int, Map<int list, string>>) (recordedRows: Map<int, Map<int list, string>>) =
    let mismatches =
        derivedRows
        |> Map.toList
        |> List.choose (fun (methodToken, derivedTable) ->
            match Map.tryFind methodToken recordedRows with
            | Some recordedTable when recordedTable <> derivedTable -> Some(methodToken, derivedTable, recordedTable)
            | _ -> None)

    if not mismatches.IsEmpty then
        if isEnvVarSetToOne EnvironmentVariableNames.HotReloadTraceClosureNames then
            printfn
                "[fsharp-hotreload][closure-names] capture validation FAILED: derived tables disagree with the emit-time recording: %A"
                mismatches

        let methodTokens =
            mismatches |> List.map (fun (methodToken, _, _) -> $"0x{methodToken:X8}")

        let tokenList = String.concat ", " methodTokens

        raise (
            InvalidOperationException(
                $"Hot reload closure-name reconstruction disagrees with the emit-time recording for MethodDef tokens {tokenList}."
            )
        )

/// The qualified IL names of the types that the source declares, with the classes of union cases.
let private declaredTypeNames (FSharp.Compiler.TypedTree.CheckedAssemblyAfterOptimization implFiles) =
    let names = HashSet<string>(StringComparer.Ordinal)

    for implFile in implFiles do
        for entity in FSharp.Compiler.TypedTreeOps.ExprRemapping.allEntitiesOfModDef implFile.ImplFile.Contents do
            // A namespace, an abbreviation or an erased type emits no class. An erased provided type
            // or a provided namespace has no compiled representation to read.
            if not (entity.IsNamespace || entity.IsTypeAbbrev || entity.IsErased) then
                match entity.CompiledRepresentation with
                | FSharp.Compiler.TypedTree.CompiledTypeRepr.ILAsmNamed(typeRef, _, _) ->
                    names.Add typeRef.BasicQualifiedName |> ignore

                    if entity.IsUnionTycon then
                        // The class of a case without fields has a "_" before the name of the case.
                        for unionCase in entity.UnionCasesArray do
                            for caseClassName in [ unionCase.CompiledName; "_" + unionCase.CompiledName ] do
                                names.Add (mkILTyRefInTyRef (typeRef, caseClassName)).BasicQualifiedName
                                |> ignore
                | FSharp.Compiler.TypedTree.CompiledTypeRepr.ILAsmOpen _ -> ()

    names

/// Gives the closure name state the types that the source declares when the replay map is
/// installed. A replay name skips the types that the source declares where the closure nests.
let internal installDeclaredTypeNames (compilerGlobalState: CompilerGlobalState) optimizedImpls =
    ClosureNameAllocationState.setDeclaredTypeNames
        (compilerGlobalState :> obj)
        (match tryGetCompilerGeneratedNameMap (compilerGlobalState :> obj) with
         | Some _ -> declaredTypeNames optimizedImpls
         | None -> HashSet<string>(StringComparer.Ordinal))

/// Hot reload emit hook implementation used when --test:HotReloadDeltas is active.
type internal DefaultHotReloadEmitHook(editAndContinueService: FSharpEditAndContinueLanguageService) =

    // Scoped emission context: when the host compiles a session-tracked project in-process
    // (FSharpChecker.Compile sets the context around the compile), the hook serves THAT
    // session's chained closure-name/synthesized-name state. Without a context the hook
    // falls back to the service it was constructed with (the ambient store).
    let capturedOutputKey outputPath =
        let fullPath = Path.GetFullPath outputPath

        let identity =
            if Path.DirectorySeparatorChar = '\\' then
                fullPath.ToUpperInvariant()
            else
                fullPath

        HotReloadState.HotReloadProjectKey.CapturedOutput identity

    let resolveSessionAccess outputPath =
        match HotReloadState.tryGetCurrentEmissionContext () with
        | Some context -> FSharpEditAndContinueLanguageService(context.Store), Some context.ProjectKey
        // Method names can match across unrelated projects. Only the same output can replay a capture.
        | None -> editAndContinueService, Some(capturedOutputKey outputPath)

    let hasScopedEmissionContext () =
        (HotReloadState.tryGetCurrentEmissionContext ()).IsSome

    // Build a baseline snapshot from the exact emitted artifacts and publish it to the
    // process-local capture slot (HotReloadState's module store, via the service this hook
    // was constructed with), then activate synthesized-name replay for subsequent deltas in
    // the same process. The capture slot is not any session's store, and sessions never read
    // it: they reconstruct baselines from the on-disk dll + pdb. A capture compile of an
    // output that a live session tracks names its closures from that session's committed
    // state. Otherwise the slot serves capture-to-capture name chaining for the same output,
    // standalone fsc validation, and tests. A different output starts a fresh capture
    // without name replay.
    let captureArtifacts (compilerGlobalState: CompilerGlobalState) (artifacts: CompilerEmitArtifacts) =
        let portablePdbSnapshot =
            artifacts.PortablePdbBytes |> Option.map HotReloadPdb.createSnapshot

        let ilxGenEnvironment = artifacts.IlxGenEnvSnapshot

        let baseline =
            HotReloadBaseline.createFromEmittedArtifacts
                artifacts.IlxMainModule
                artifacts.TokenMappings
                artifacts.AssemblyBytes
                portablePdbSnapshot
                ilxGenEnvironment

        // Closure mapping: the per-method occurrence-chain -> closure-name
        // tables. Baseline creation reconstructed them from the emitted CDI occurrence
        // keys (names are a pure function of occurrence identity under the
        // occurrence-derived naming), which is the same computation a disk-started session performs in
        // another process. The emit-time stamp -> name recording (re-keyed by MethodDef
        // token, fail closed on non-unique names) serves two purposes here:
        //  - a RECAPTURE compile emitted under an active session names added closures
        //    with their first-allocation generation (#g{N>=1}); those names are not
        //    derivable from generation-0 identity, so the recording is the table source
        //    (the CDI reconstruction failed closed on the mid-session marker);
        //  - otherwise it validates the reconstruction: wherever both computed a table
        //    for the same method, they must agree (derived == recorded).
        let recordedRows =
            HotReloadBaseline.resolveClosureNameRowsByToken baseline artifacts.ClosureNameRows

        let namedFromSession =
            hasScopedEmissionContext ()
            || match editAndContinueService.TryGetSession(projectKey = capturedOutputKey artifacts.OutputPath) with
               | ValueSome session -> not (Map.isEmpty session.Baseline.EncClosureNames)
               | ValueNone -> false

        let baseline =
            if namedFromSession then
                { baseline with
                    EncClosureNames = recordedRows
                }
            else
                validateClosureNameRows baseline.EncClosureNames recordedRows
                baseline

        editAndContinueService.StartSession(baseline, artifacts.OptimizedImpls, projectKey = capturedOutputKey artifacts.OutputPath)
        |> ignore

        match tryGetCompilerGeneratedNameMap (compilerGlobalState :> obj) with
        | Some map -> map.BeginSession()
        | None -> ()

    interface ICompilerEmitHook with
        member _.GetModuleCustomDebugInfo(compilerGlobalState) =
            if isEnvVarSetToOne EnvironmentVariableNames.HotReloadDisableSynthesizedNameSnapshotCdi then
                []
            else
                match tryGetCompilerGeneratedNameMap (compilerGlobalState :> obj) with
                | Some map ->
                    collectRecordedSynthesizedNameSnapshot (compilerGlobalState :> obj) map
                    |> EncMethodDebugInformation.computeSynthesizedNameSnapshotCustomDebugInfoRows
                | None -> []

        member _.ValidateConfiguration(emitCaptureArtifacts, debugInfo, embeddedPdb, localOptimizationsEnabled) =
            if emitCaptureArtifacts then
                if not debugInfo then
                    error (Error(FSComp.SR.fscHotReloadRequiresDebugInfo (), rangeStartup))

                if embeddedPdb then
                    error (Error(FSComp.SR.fscHotReloadRequiresPortableDebugInfo (), rangeStartup))

                if localOptimizationsEnabled then
                    error (Error(FSComp.SR.fscHotReloadIncompatibleWithOptimization (), rangeStartup))

        member _.PrepareForCodeGeneration(emitCaptureArtifacts, outputPath, tcGlobals, optimizedImpls) =
            let compilerGlobalState = tcGlobals.CompilerGlobalState.Value

            // Resolve the session this compile serves: the scoped emission context when the
            // host set one (a session entity's tracked project), the ambient service otherwise.
            let sessionService, scopedProjectKey = resolveSessionAccess outputPath

            let tryGetActiveSession () =
                sessionService.TryGetSession(?projectKey = scopedProjectKey)

            // Closure mapping, the codegen-time hook step: when a session with
            // baseline closure-name tables is active, run the occurrence-keyed allocator
            // over (previous-generation impl files, the impl files about to be lowered)
            // and install the stamp -> assigned-name table for the IlxGen closure call
            // site. Fail closed: no session, or a baseline without tables (flag-off
            // capture, checker read-from-disk baselines), installs nothing and lowering
            // keeps pure sequence-replay naming.
            (match tryGetActiveSession () with
             | ValueSome session when not (Map.isEmpty session.Baseline.EncClosureNames) ->
                 let assignedNames, _refreshedRows =
                     HotReloadBaseline.computeOccurrenceKeyedClosureNames
                         tcGlobals
                         session.Baseline
                         session.ImplementationFiles.Lowered
                         optimizedImpls
                         session.CurrentGeneration

                 if isEnvVarSetToOne EnvironmentVariableNames.HotReloadTraceClosureNames then
                     printfn
                         "[fsharp-hotreload][closure-names] hook install: tables=%d gen=%d assigned=%d names=%A"
                         (Map.count session.Baseline.EncClosureNames)
                         session.CurrentGeneration
                         (Map.count assignedNames)
                         (assignedNames |> Map.toList)

                 if emitCaptureArtifacts && Map.isEmpty assignedNames then
                     // A CAPTURE compile the active session does not cover (its occurrence
                     // keys match nothing being lowered — e.g. a stale capture session for
                     // an unrelated project in the process-local store): this is a fresh
                     // baseline capture, so install the occurrence-derived names below
                     // instead of an empty table that would strip the baseline of its
                     // reconstructible closure names.
                     let derivedNames =
                         HotReloadBaseline.computeBaselineOccurrenceKeyedClosureNames tcGlobals optimizedImpls

                     if isEnvVarSetToOne EnvironmentVariableNames.HotReloadTraceClosureNames then
                         printfn
                             "[fsharp-hotreload][closure-names] capture not covered by active session; baseline install: derived=%d"
                             (Map.count derivedNames)

                     ClosureNameAllocationState.setAssignedClosureNames (compilerGlobalState :> obj) derivedNames
                 else
                     ClosureNameAllocationState.setAssignedClosureNames (compilerGlobalState :> obj) assignedNames
             | _ when emitCaptureArtifacts ->
                 // Closure mapping: a BASELINE capture compile (no session tables to
                 // chain from) derives every closure class name from occurrence identity:
                 // {memberName}@hotreload#g0_o{chain}, installed stamp-keyed exactly like
                 // the delta-compile allocator output. Names are then a pure function of
                 // the occurrence keys the baseline CDI emission persists in the portable PDB,
                 // so a session started from the on-disk baseline in ANOTHER process can
                 // reconstruct the chain -> name tables without any in-memory carry-over.
                 // Members the derivation fails closed on (no unique compiled name,
                 // unencodable chains) keep pure sequence-replay naming.
                 let derivedNames =
                     HotReloadBaseline.computeBaselineOccurrenceKeyedClosureNames tcGlobals optimizedImpls

                 if isEnvVarSetToOne EnvironmentVariableNames.HotReloadTraceClosureNames then
                     printfn
                         "[fsharp-hotreload][closure-names] baseline install: derived=%d names=%A"
                         (Map.count derivedNames)
                         (derivedNames |> Map.toList)

                 ClosureNameAllocationState.setAssignedClosureNames (compilerGlobalState :> obj) derivedNames
             | _ ->
                 // Explicitly drop any previously installed table in case the
                 // CompilerGlobalState instance is reused across compiles.
                 ClosureNameAllocationState.setAssignedClosureNames (compilerGlobalState :> obj) Map.empty)

            if emitCaptureArtifacts then
                // Closure mapping: capture stamp -> emitted-closure-name pairs during
                // IlxGen so the emit path can join them with the same tree's lambda
                // occurrence extraction (only capture compiles record; everything else
                // sees a strict no-op at the closure call site).
                ClosureNameAllocationState.beginClosureStampNameRecording (compilerGlobalState :> obj)

                match tryGetCompilerGeneratedNameMap (compilerGlobalState :> obj) with
                | Some map -> map.BeginSession()
                | None ->
                    let map = FSharpSynthesizedTypeMaps()
                    map.BeginSession()
                    setCompilerGeneratedNameMap (compilerGlobalState :> obj) (map :> ICompilerGeneratedNameMap)
            elif (tryGetActiveSession ()).IsSome then
                // Preserve synthesized-name replay while a hot reload session is active,
                // even when the output build itself is emitted without capture flags.
                // A baseline compiled without hot reload names does not show the order of its
                // names, and replay could give a closure the name of another closure. Such a
                // compile keeps its own line names, as the in-process compile does.
                let activeMap =
                    match tryGetCompilerGeneratedNameMap (compilerGlobalState :> obj) with
                    | Some existing -> Some existing
                    | None ->
                        match tryGetActiveSession () with
                        | ValueSome session when HotReloadBaseline.provesSynthesizedNameOrder session.Baseline ->
                            let restored = FSharpSynthesizedTypeMaps()

                            let snapshot =
                                session.Baseline.SynthesizedNameSnapshot
                                |> Map.toSeq
                                |> Seq.map (fun (k, v) -> struct (k, v))

                            match session.Baseline.SynthesizedNameSnapshotSource with
                            | SynthesizedNameSnapshotSource.Recorded -> restored.LoadRecordedSnapshot snapshot
                            | SynthesizedNameSnapshotSource.Reconstructed -> restored.LoadSnapshot snapshot

                            Some(restored :> ICompilerGeneratedNameMap)
                        | _ -> None

                match activeMap with
                | Some map ->
                    map.BeginSession()
                    setCompilerGeneratedNameMap (compilerGlobalState :> obj) map
                | None -> clearCompilerGeneratedNameMap (compilerGlobalState :> obj)
            else
                clearCompilerGeneratedNameMap (compilerGlobalState :> obj)

            installDeclaredTypeNames compilerGlobalState optimizedImpls

        member _.BeforeFileEmit(emitCaptureArtifacts, compilerGlobalState) =
            // Only clear the hot reload session when NOT in capture mode.
            // In IDE scenarios, MSBuild may run in the background and we don't want
            // to clear an active hot reload session being used for live editing.
            if not emitCaptureArtifacts then
                // A scoped compile serves a live session entity that owns its own lifecycle;
                // the compile must not end it (the legacy ambient cleanup stays for
                // context-less compiles).
                if not (hasScopedEmissionContext ()) then
                    editAndContinueService.EndSession()

                clearCompilerGeneratedNameMap (compilerGlobalState :> obj)
                ClosureNameAllocationState.clearClosureNameState (compilerGlobalState :> obj)

        // Emit through the in-memory writer first so disk bytes and baseline capture share
        // identical inputs; this avoids subtle drift from a second writer invocation.
        member _.TryEmitWithArtifacts
            (
                emitCaptureArtifacts,
                compilerGlobalState,
                ilWriteOptions,
                ilxMainModule,
                normalizeAssemblyRefs,
                optimizedImpls,
                ilxGenEnvSnapshot,
                methodClosureNameRows,
                outputFile,
                pdbfile
            ) =
            if not emitCaptureArtifacts then
                false
            else
                let assemblyBytes, pdbBytesOpt, tokenMappings, _ =
                    WriteILBinaryInMemoryWithArtifacts(ilWriteOptions, ilxMainModule, normalizeAssemblyRefs)

                // Emit once in-memory and persist those exact artifacts to disk to avoid
                // a second write pass diverging from the captured baseline input.
                File.WriteAllBytes(outputFile, assemblyBytes)

                match pdbfile, pdbBytesOpt with
                | Some pdbPath, Some pdbBytes -> File.WriteAllBytes(pdbPath, pdbBytes)
                | _ -> ()

                captureArtifacts
                    compilerGlobalState
                    {
                        OutputPath = outputFile
                        IlxMainModule = ilxMainModule
                        TokenMappings = tokenMappings
                        AssemblyBytes = assemblyBytes
                        PortablePdbBytes = pdbBytesOpt
                        IlxGenEnvSnapshot = ilxGenEnvSnapshot
                        OptimizedImpls = optimizedImpls
                        ClosureNameRows = methodClosureNameRows
                    }

                true

        member _.CaptureArtifacts(compilerGlobalState, artifacts) =
            captureArtifacts compilerGlobalState artifacts

        member _.FallbackEmit(compilerGlobalState) =
            // Same ownership rule as BeforeFileEmit: never end a session entity's session
            // from a compile it merely scoped.
            if not (hasScopedEmissionContext ()) then
                editAndContinueService.EndSession()

            clearCompilerGeneratedNameMap (compilerGlobalState :> obj)
            ClosureNameAllocationState.clearClosureNameState (compilerGlobalState :> obj)

let createHotReloadCompilerEmitHook (editAndContinueService: FSharpEditAndContinueLanguageService) : ICompilerEmitHook =
    DefaultHotReloadEmitHook(editAndContinueService) :> ICompilerEmitHook

let hotReloadCompilerEmitHook: ICompilerEmitHook =
    createHotReloadCompilerEmitHook FSharpEditAndContinueLanguageService.Instance
