#nowarn "57" // experimental FCS hot reload session API

namespace FSharp.Compiler.ComponentTests.HotReload

open System
open System.IO
open System.Diagnostics
open System.Reflection
open System.Reflection.PortableExecutable
open System.Reflection.Metadata
open System.Reflection.Metadata.Ecma335
open System.Collections.Immutable
open Microsoft.FSharp.Reflection
open Xunit

open FSharp.Compiler
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.HotReload
open FSharp.Compiler.HotReloadBaseline
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeDiff
open FSharp.Compiler.Text
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.AbstractIL.ILBinaryReader
open FSharp.Compiler.AbstractIL.ILBinaryWriter
open FSharp.Compiler.AbstractIL.ILPdbWriter
open Internal.Utilities
open FSharp.Test
open FSharp.Test.Utilities
open FSharp.Compiler.Diagnostics
open FSharp.Test
open FSharp.Compiler.ComponentTests.HotReload.TestHelpers
open FSharp.Compiler.IlxDeltaEmitter
open System.Runtime.Loader
open FSharp.Compiler.ComponentTests.HotReload.TestHelpers

[<Collection(nameof NotThreadSafeResourceCollection)>]
module RuntimeIntegrationTests =

    /// Snapshot of the project's CURRENT on-disk state (snapshots are immutable and
    /// content-versioned, so each edit needs a fresh one).
    let private snapshotOf (projectOptions: FSharpProjectOptions) =
        FSharpProjectSnapshot.FromOptions(projectOptions, DocumentSource.FileSystem)
        |> Async.RunSynchronouslyImmediate

    let private getTypedAssembly (projectResults: FSharpCheckProjectResults) =
        let implementation = projectResults.TypedImplementationFiles
        let tcGlobals = implementation.TcGlobals
        let implFiles = implementation.ImplementationFiles

        tcGlobals,
        implFiles
        |> List.map (fun implFile ->
            { ImplFile = implFile
              OptimizeDuringCodeGen = fun _ expr -> expr })
        |> CheckedAssemblyAfterOptimization

    let private createTempProject () =
        let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-tests", System.Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(projectDir) |> ignore
        let fsPath = Path.Combine(projectDir, "Library.fs")
        let dllPath = Path.Combine(projectDir, "Library.dll")
        projectDir, fsPath, dllPath

    let private baselineSource =
        """
namespace Sample

type Type =
    static member GetValue() = 1
"""

    let private updatedSource =
        """
namespace Sample

type Type =
    static member GetValue() = 2
"""

    let private insertedMethodSource =
        """
namespace Sample

type Type =
    static member GetValue() = 1
    static member GetExtra() = 99
"""

    let private compileProject (checker: FSharpChecker) (fsPath: string) (dllPath: string) (source: string) =
        File.WriteAllText(fsPath, source)

        let projectOptions, _ =
            checker.GetProjectOptionsFromScript(
                fsPath,
                SourceText.ofString source,
                assumeDotNetFramework = false,
                useSdkRefs = true,
                useFsiAuxLib = false
            )
            |> Async.RunSynchronouslyImmediate

        let projectOptions =
            { projectOptions with
                SourceFiles = [| fsPath |]
                OtherOptions =
                    projectOptions.OtherOptions
                    |> Array.append
                        [| "--target:library"
                           "--langversion:preview"
                           "--optimize-"
                           "--debug:portable"
                           $"--out:{dllPath}" |] }

        let projectResults =
            checker.ParseAndCheckProject(projectOptions)
            |> Async.RunSynchronouslyImmediate

        if projectResults.Diagnostics |> Array.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error) then
            failwithf "Compilation failed: %A" projectResults.Diagnostics

        let compileDiagnostics, compileException =
            checker.Compile(Array.append [| "fsc.exe" |] (Array.append projectOptions.OtherOptions [| fsPath |]))
            |> Async.RunSynchronouslyImmediate

        let compileErrors =
            compileDiagnostics
            |> Array.filter (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error)

        match compileErrors, compileException with
        | [||], None -> projectResults
        | errs, _ -> failwithf "Compilation produced errors: %A" (errs |> Array.map (fun d -> d.Message))

    let private createBaseline (tcGlobals: FSharp.Compiler.TcGlobals.TcGlobals) (dllPath: string) =
        let pdbPath = Path.ChangeExtension(dllPath, ".pdb")

        let ilModule =
            let options : ILReaderOptions =
                { pdbDirPath = None
                  reduceMemoryUsage = ReduceMemoryFlag.Yes
                  metadataOnly = MetadataOnlyFlag.No
                  tryGetMetadataSnapshot = fun _ -> None }

            use reader = OpenILModuleReader dllPath options
            reader.ILModuleDef

        let writerOptions: FSharp.Compiler.AbstractIL.ILBinaryWriter.options =
            { ilg = tcGlobals.ilg
              outfile = dllPath
              pdbfile = Some pdbPath
              emitTailcalls = false
              deterministic = true
              portablePDB = true
              embeddedPDB = false
              embedAllSource = false
              embedSourceList = []
              allGivenSources = []
              sourceLink = ""
              checksumAlgorithm = FSharp.Compiler.AbstractIL.ILPdbWriter.HashAlgorithm.Sha256
              signer = None
              dumpDebugInfo = false
              referenceAssemblyOnly = false
              referenceAssemblyAttribOpt = None
              referenceAssemblySignatureHash = None
              pathMap = PathMap.empty
              moduleCustomDebugInfoRows = []
              methodCustomDebugInfoRows = Map.empty }

        let assemblyBytes, pdbBytesOpt, tokenMappings, _ =
            FSharp.Compiler.AbstractIL.ILBinaryWriter.WriteILBinaryInMemoryWithArtifacts(writerOptions, ilModule, id)

        // Extract module ID from the PE metadata
        use peReader = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(assemblyBytes, false))
        let metadataReader = peReader.GetMetadataReader()
        let moduleDef = metadataReader.GetModuleDefinition()
        let moduleId = if moduleDef.Mvid.IsNil then System.Guid.NewGuid() else metadataReader.GetGuid(moduleDef.Mvid)

        // Use the SRM-free byte-based APIs
        let metadataSnapshot =
            match HotReloadBaseline.metadataSnapshotFromBytes assemblyBytes with
            | Some snapshot -> snapshot
            | None -> failwith "Failed to parse metadata snapshot from assembly bytes"

        let portablePdbSnapshot = pdbBytesOpt |> Option.map HotReloadPdb.createSnapshot

        let coreBaseline = HotReloadBaseline.create ilModule tokenMappings metadataSnapshot moduleId portablePdbSnapshot
        HotReloadBaseline.attachMetadataHandlesFromBytes assemblyBytes coreBaseline

    [<Fact>]
    let ``EmitDeltaForCompilation produces IL/metadata deltas`` () =
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir, fsPath, dllPath = createTempProject ()

        try
            // Baseline compilation
            let baselineResults = compileProject checker fsPath dllPath baselineSource
            let tcGlobals, baselineImplementation = getTypedAssembly baselineResults
            let baseline = createBaseline tcGlobals dllPath

            let service = FSharpEditAndContinueLanguageService.Instance
            service.EndSession()
            service.StartSession(baseline, baselineImplementation) |> ignore

            // Updated compilation
            let updatedResults = compileProject checker fsPath dllPath updatedSource
            let updatedTcGlobals, updatedImplementation = getTypedAssembly updatedResults
            let updatedModule =
                let options : ILReaderOptions =
                    { pdbDirPath = None
                      reduceMemoryUsage = ReduceMemoryFlag.Yes
                      metadataOnly = MetadataOnlyFlag.No
                      tryGetMetadataSnapshot = fun _ -> None }

                use reader = OpenILModuleReader dllPath options
                reader.ILModuleDef

            // The build pipeline clears the active session once the new binary is written; rehydrate it
            // with the previously captured baseline before emitting the delta.
            service.StartSession(baseline, baselineImplementation) |> ignore
            Assert.True(service.IsSessionActive)

            match service.EmitDeltaForCompilation(updatedTcGlobals, updatedImplementation, updatedModule) with
            | Error error -> failwithf "EmitDeltaForCompilation failed: %A" error
            | Ok result ->
                Assert.NotEmpty(result.Delta.Metadata)
                Assert.NotEmpty(result.Delta.IL)
                Assert.NotEmpty(result.Delta.UpdatedMethodTokens)
                let session =
                    match service.TryGetSession() with
                    | ValueSome session -> session
                    | ValueNone -> failwith "Session not found after delta emission."

                Assert.Equal(2, session.CurrentGeneration)
                Assert.True(session.PreviousGenerationId.IsSome)
        finally
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``EmitDeltaForCompilation allows supported method insertion edits`` () =
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir, fsPath, dllPath = createTempProject ()

        try
            let baselineResults = compileProject checker fsPath dllPath baselineSource
            let tcGlobals, baselineImplementation = getTypedAssembly baselineResults
            let baseline = createBaseline tcGlobals dllPath

            let service = FSharpEditAndContinueLanguageService.Instance
            service.EndSession()

            // Method insertion requires the runtime to advertise AddMethodToExistingType.
            let insertionCapabilities = EditAndContinueCapabilities.Parse [ "Baseline"; "AddMethodToExistingType" ]
            service.StartSession(baseline, baselineImplementation, insertionCapabilities) |> ignore

            let updatedResults = compileProject checker fsPath dllPath insertedMethodSource
            let updatedTcGlobals, updatedImplementation = getTypedAssembly updatedResults
            let updatedModule =
                let options : ILReaderOptions =
                    { pdbDirPath = None
                      reduceMemoryUsage = ReduceMemoryFlag.Yes
                      metadataOnly = MetadataOnlyFlag.No
                      tryGetMetadataSnapshot = fun _ -> None }

                use reader = OpenILModuleReader dllPath options
                reader.ILModuleDef

            // The build pipeline may clear session state during writes; restore the baseline snapshot before emit.
            service.StartSession(baseline, baselineImplementation, insertionCapabilities) |> ignore

            match service.EmitDeltaForCompilation(updatedTcGlobals, updatedImplementation, updatedModule) with
            | Error error -> failwithf "EmitDeltaForCompilation failed for method insertion: %A" error
            | Ok result ->
                // Roslyn/CLR shape: the AddMethod operation tags the PARENT TypeDef row and
                // is immediately followed by the new Method row with the Default operation.
                let hasMethodAdd =
                    result.Delta.EncLog
                    |> Array.exists (fun (table, _, op) ->
                        table = FSharp.Compiler.AbstractIL.BinaryConstants.TableNames.TypeDef
                        && op = FSharp.Compiler.AbstractIL.ILDeltaHandles.EditAndContinueOperation.AddMethod)

                Assert.True(hasMethodAdd, "Expected (TypeDef, AddMethod) parent operation for inserted method.")

                match result.Delta.UpdatedBaseline with
                | Some updatedBaseline ->
                    let containsInsertedMethod =
                        updatedBaseline.MethodTokens
                        |> Map.exists (fun key _ -> key.DeclaringType = "Sample.Type" && key.Name = "GetExtra")
                    Assert.True(containsInsertedMethod, "Updated baseline missing inserted method token.")
                | None ->
                    Assert.True(false, "Updated baseline missing after method insertion delta.")
        finally
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``EmitDeltaForCompilation rejects method insertion without runtime capability`` () =
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir, fsPath, dllPath = createTempProject ()

        try
            let baselineResults = compileProject checker fsPath dllPath baselineSource
            let tcGlobals, baselineImplementation = getTypedAssembly baselineResults
            let baseline = createBaseline tcGlobals dllPath

            let service = FSharpEditAndContinueLanguageService.Instance
            service.EndSession()
            // No capabilities negotiated: the session defaults to baseline-only, so the
            // otherwise-valid method insertion must surface as an unsupported (rude) edit.
            service.StartSession(baseline, baselineImplementation) |> ignore

            let updatedResults = compileProject checker fsPath dllPath insertedMethodSource
            let updatedTcGlobals, updatedImplementation = getTypedAssembly updatedResults
            let updatedModule =
                let options : ILReaderOptions =
                    { pdbDirPath = None
                      reduceMemoryUsage = ReduceMemoryFlag.Yes
                      metadataOnly = MetadataOnlyFlag.No
                      tryGetMetadataSnapshot = fun _ -> None }

                use reader = OpenILModuleReader dllPath options
                reader.ILModuleDef

            service.StartSession(baseline, baselineImplementation) |> ignore

            match service.EmitDeltaForCompilation(updatedTcGlobals, updatedImplementation, updatedModule) with
            | Ok _ ->
                Assert.True(false, "Expected method insertion to be rejected when AddMethodToExistingType is not advertised.")
            | Error (HotReloadError.UnsupportedEdit _) -> ()
            | Error error -> failwithf "Expected UnsupportedEdit, got: %A" error
        finally
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    // Two lambda occurrences in 'transform' (matching the occurrence extraction pinned by
    // PdbCdiEmissionTests): the outer List.map argument (occurrence key [0]) and the
    // lambda nested inside it (occurrence key [0; 1]).
    let private lambdaBaselineSource =
        """
module CdiChain

let transform (values: int list) =
    let offset = 1
    values |> List.map (fun v -> List.map (fun u -> u + offset + v) [ v ] |> List.sum)
"""

    // Body-only edit: the lambda set is unchanged, so the delta is a plain MethodBody
    // update and the refreshed occurrence data must show the same two keys.
    let private lambdaUpdatedSource =
        """
module CdiChain

let transform (values: int list) =
    let offset = 2
    values |> List.map (fun v -> List.map (fun u -> u + offset + v) [ v ] |> List.sum)
"""

    [<Fact>]
    let ``EmitDeltaForCompilation chains refreshed EnC method debug information into the next baseline`` () =
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir, fsPath, dllPath = createTempProject ()
        let service = FSharpEditAndContinueLanguageService.Instance

        try
            let baselineResults = compileProject checker fsPath dllPath lambdaBaselineSource
            let tcGlobals, baselineImplementation = getTypedAssembly baselineResults
            let baseline = createBaseline tcGlobals dllPath

            // Back-compat: this baseline's in-memory PDB rewrite carries no EnC CDI side
            // channel (and older PDBs carry no EnC rows at all), so the session must start
            // fine with an empty per-method map.
            Assert.True(
                Map.isEmpty baseline.EncMethodDebugInfos,
                "expected the CDI-less baseline to expose an empty EnC method debug information map"
            )

            service.EndSession()
            service.StartSession(baseline, baselineImplementation) |> ignore
            Assert.True(service.IsSessionActive)

            let updatedResults = compileProject checker fsPath dllPath lambdaUpdatedSource
            let updatedTcGlobals, updatedImplementation = getTypedAssembly updatedResults

            let updatedModule =
                let options : ILReaderOptions =
                    { pdbDirPath = None
                      reduceMemoryUsage = ReduceMemoryFlag.Yes
                      metadataOnly = MetadataOnlyFlag.No
                      tryGetMetadataSnapshot = fun _ -> None }

                use reader = OpenILModuleReader dllPath options
                reader.ILModuleDef

            // The build pipeline clears the active session once the new binary is written;
            // rehydrate it with the previously captured baseline before emitting the delta.
            service.StartSession(baseline, baselineImplementation) |> ignore

            let transformToken =
                baseline.MethodTokens
                |> Map.toList
                |> List.pick (fun (key, token) -> if key.Name = "transform" then Some token else None)

            match service.EmitDeltaForCompilation(updatedTcGlobals, updatedImplementation, updatedModule) with
            | Error error -> failwithf "EmitDeltaForCompilation failed: %A" error
            | Ok result ->
                let updatedTokens =
                    result.Delta.AddedOrChangedMethods |> List.map (fun info -> info.MethodToken)

                Assert.Contains(transformToken, updatedTokens)

                let chainedBaseline =
                    match service.TryGetBaseline() with
                    | ValueSome chained -> chained
                    | ValueNone -> failwith "Expected an active session baseline after delta emission."

                let info =
                    match Map.tryFind transformToken chainedBaseline.EncMethodDebugInfos with
                    | Some info -> info
                    | None ->
                        failwithf
                            "expected chained EnC method debug information for token 0x%08X, found tokens %A"
                            transformToken
                            (chainedBaseline.EncMethodDebugInfos |> Map.toList |> List.map fst)

                // The chained entry reflects the fresh compile's occurrence data: the body
                // edit adds no lambda, so the same two occurrence keys come back.
                Assert.Equal(2, info.Lambdas.Length)
                Assert.Equal(2, info.Closures.Length)
                Assert.Equal<int list>([ 0 ], EncMethodDebugInformation.decodeOccurrenceKey info.Lambdas[0].SyntaxOffset)
                Assert.Equal<int list>([ 0; 1 ], EncMethodDebugInformation.decodeOccurrenceKey info.Lambdas[1].SyntaxOffset)
        finally
            try service.EndSession() with _ -> ()
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``ApplyUpdate succeeds for method body edit`` () =
        // This test requires DOTNET_MODIFIABLE_ASSEMBLIES=debug to be set
        // To run: DOTNET_MODIFIABLE_ASSEMBLIES=debug dotnet test --filter "ApplyUpdate succeeds"
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            // Use the FSharpChecker hot reload API (same as HotReloadDemoApp)
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-applyupdate", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "Library.dll")
            // Separate runtime copy (matches HotReloadDemoApp pattern)
            let runtimeDllPath = Path.Combine(projectDir, "Library.runtime.dll")

            try
                File.WriteAllText(fsPath, baselineSource)

                // Get project options with hot reload enabled
                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                // Compile baseline
                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // Start hot reload session
                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                // Copy baseline to runtime location and load it (same as HotReloadDemoApp)
                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)

                // Verify baseline method value
                let methodType = assembly.GetType("Sample.Type", throwOnError = true)
                let method = methodType.GetMethod("GetValue", BindingFlags.Public ||| BindingFlags.Static)
                let beforeValue = method.Invoke(null, [||]) :?> int
                Assert.Equal(1, beforeValue)

                // Update source
                File.WriteAllText(fsPath, updatedSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                // Recompile without hot reload capture (same as HotReloadDemoApp pattern)
                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let compileDiagnostics2, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors2 = compileDiagnostics2 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors2.Length > 0 then failwithf "Update compilation failed: %A" (errors2 |> Array.map (fun d -> d.Message))

                // Emit delta
                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "EmitDelta failed: %A" error
                | Ok delta ->
                    // The runtime is about to apply this update; commit immediately, matching
                    // the retired checker surface's auto-commit semantics.
                    session.Commit()
                    Assert.NotEmpty(delta.Metadata)
                    Assert.NotEmpty(delta.IL)

                    let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty

                    printfn "[applyupdate-test] Applying delta: metadata=%d IL=%d PDB=%d" delta.Metadata.Length delta.IL.Length pdbBytes.Length

                    // Apply the delta
                    try
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        printfn "[applyupdate-test] ApplyUpdate succeeded!"
                    with
                    | :? InvalidOperationException as ex when ex.Message.Contains("not editable") ->
                        failwithf "Assembly is NOT EnC-capable: %s" ex.Message
                    | :? InvalidOperationException as ex ->
                        failwithf "ApplyUpdate failed (delta rejected): %s" ex.Message

                    // Verify updated method value
                    let afterValue = method.Invoke(null, [||]) :?> int
                    Assert.Equal(2, afterValue)
                    printfn "[applyupdate-test] SUCCESS: value changed from %d to %d" beforeValue afterValue

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    let private moduleValueBaselineSource =
        """
module Sample.Library

let existing () = 1
"""

    let private moduleValueUpdatedSource =
        """
module Sample.Library

let existing () = 1
let mutable newCounter = 41
"""

    let private moduleValueSecondUpdateSource =
        """
module Sample.Library

let existing () = 1
let mutable newCounter = 41
let mutable secondCounter = 7
"""

    let private moduleFunctionUpdatedSource =
        """
module Sample.Library

let existing () = 1
let extra () = 99
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for added module function`` () =
        // Added module functions lower to plain static methods on the module type; this
        // exercises the (TypeDef, AddMethod) + (Method, Default) EncLog pairing at runtime.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-methodadd", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "MethodAddLibrary.dll")
            let runtimeDllPath = Path.Combine(projectDir, "MethodAddLibrary.runtime.dll")

            try
                File.WriteAllText(fsPath, moduleValueBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString moduleValueBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // The unit-argument function classifies through the module-value path, so the
                // static-field capability is required alongside the method capability.
                let capabilities =
                    [ "Baseline"; "AddMethodToExistingType"; "AddStaticFieldToExistingType" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let moduleType = assembly.GetType("Sample.Library", throwOnError = true)
                let existingMethod = moduleType.GetMethod("existing", BindingFlags.Public ||| BindingFlags.Static)
                Assert.Equal(1, existingMethod.Invoke(null, [||]) :?> int)

                File.WriteAllText(fsPath, moduleFunctionUpdatedSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let compileDiagnostics2, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors2 = compileDiagnostics2 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors2.Length > 0 then failwithf "Update compilation failed: %A" (errors2 |> Array.map (fun d -> d.Message))

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "EmitDelta failed: %A" error
                | Ok delta ->
                    // The runtime is about to apply this update; commit immediately, matching
                    // the retired checker surface's auto-commit semantics.
                    session.Commit()
                    let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty

                    try
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        printfn "[methodadd-test] ApplyUpdate succeeded!"
                    with :? InvalidOperationException as ex ->
                        failwithf "ApplyUpdate failed (delta rejected): %s" ex.Message

                    Assert.Equal(1, existingMethod.Invoke(null, [||]) :?> int)

                    let extraMethod = moduleType.GetMethod("extra", BindingFlags.Public ||| BindingFlags.Static)
                    Assert.True(not (isNull extraMethod), "extra method not found after ApplyUpdate.")
                    Assert.Equal(99, extraMethod.Invoke(null, [||]) :?> int)
                    printfn "[methodadd-test] SUCCESS: added module function invocable after ApplyUpdate"
            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``ApplyUpdate succeeds for added module value`` () =
        // `let mutable newCounter = 41` lowers to static backing fields on the
        // startup-code class plus get_/set_ accessors on the module type. After ApplyUpdate
        // the accessors must be invocable; the observed initialization semantics are
        // asserted below and documented in docs/hot-reload-member-additions.md.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-fieldadd", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            // Unique assembly simple name: other ApplyUpdate tests load a 'Library' assembly
            // into the default load context and LoadFrom refuses same-name/different-path loads.
            let dllPath = Path.Combine(projectDir, "FieldAddLibrary.dll")
            let runtimeDllPath = Path.Combine(projectDir, "FieldAddLibrary.runtime.dll")

            try
                File.WriteAllText(fsPath, moduleValueBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString moduleValueBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // Adding a module value needs both the static-field and method capabilities.
                let capabilities =
                    [ "Baseline"; "AddMethodToExistingType"; "AddStaticFieldToExistingType" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)

                let moduleType = assembly.GetType("Sample.Library", throwOnError = true)
                let existingMethod = moduleType.GetMethod("existing", BindingFlags.Public ||| BindingFlags.Static)
                Assert.Equal(1, existingMethod.Invoke(null, [||]) :?> int)

                File.WriteAllText(fsPath, moduleValueUpdatedSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let compileDiagnostics2, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors2 = compileDiagnostics2 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors2.Length > 0 then failwithf "Update compilation failed: %A" (errors2 |> Array.map (fun d -> d.Message))

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "EmitDelta failed: %A" error
                | Ok delta ->
                    // The runtime is about to apply this update; commit immediately, matching
                    // the retired checker surface's auto-commit semantics.
                    session.Commit()
                    Assert.NotEmpty(delta.Metadata)
                    Assert.NotEmpty(delta.IL)

                    let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty

                    printfn
                        "[fieldadd-test] Applying delta: metadata=%d IL=%d PDB=%d"
                        delta.Metadata.Length
                        delta.IL.Length
                        pdbBytes.Length

                    try
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        printfn "[fieldadd-test] ApplyUpdate succeeded!"
                    with :? InvalidOperationException as ex ->
                        failwithf "ApplyUpdate failed (delta rejected): %s" ex.Message

                    // Existing method must still work after the update.
                    Assert.Equal(1, existingMethod.Invoke(null, [||]) :?> int)

                    // The added accessors must be visible and invocable via reflection.
                    let getter = moduleType.GetMethod("get_newCounter", BindingFlags.Public ||| BindingFlags.Static)
                    Assert.True(not (isNull getter), "get_newCounter accessor not found after ApplyUpdate.")
                    let setter = moduleType.GetMethod("set_newCounter", BindingFlags.Public ||| BindingFlags.Static)
                    Assert.True(not (isNull setter), "set_newCounter accessor not found after ApplyUpdate.")

                    // Initialization semantics (matches C# EnC, verified against a Roslyn
                    // delta): the initializer lives in the startup-code class constructor.
                    // If that type has NOT been initialized yet — here the baseline startup
                    // class had no static state, so nothing ever triggered it — the added
                    // constructor runs lazily on first field access and the value reads its
                    // initializer (41). Had the type already been initialized, the added
                    // field would read default(T) instead.
                    let initialValue = getter.Invoke(null, [||]) :?> int
                    printfn "[fieldadd-test] initial newCounter value = %d" initialValue
                    Assert.Equal(41, initialValue)

                    // The accessors are wired to the same backing field.
                    setter.Invoke(null, [| box 7 |]) |> ignore
                    Assert.Equal(7, getter.Invoke(null, [||]) :?> int)
                    printfn "[fieldadd-test] SUCCESS: added module value readable/writable after ApplyUpdate"

                    // ---------------------------------------------------------------
                    // Generation 2: add a SECOND module value. This exercises baseline
                    // chaining: gen-1 field/method/property tokens must resolve so only
                    // the new value is appended, and the startup constructor (added in
                    // gen 1, now part of the chained baseline) is re-emitted as an
                    // UPDATED method body that also initializes the second value.
                    // ---------------------------------------------------------------
                    File.WriteAllText(fsPath, moduleValueSecondUpdateSource)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let compileDiagnostics3, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors3 = compileDiagnostics3 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors3.Length > 0 then failwithf "Second update compilation failed: %A" (errors3 |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "EmitDelta (generation 2) failed: %A" error
                    | Ok delta2 ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes2 = delta2.Pdb |> Option.defaultValue Array.empty

                        try
                            MetadataUpdater.ApplyUpdate(assembly, delta2.Metadata.AsSpan(), delta2.IL.AsSpan(), pdbBytes2.AsSpan())
                            printfn "[fieldadd-test] generation 2 ApplyUpdate succeeded!"
                        with :? InvalidOperationException as ex ->
                            failwithf "Generation 2 ApplyUpdate failed (delta rejected): %s" ex.Message

                        // Generation-1 members keep working and keep their state.
                        Assert.Equal(1, existingMethod.Invoke(null, [||]) :?> int)
                        Assert.Equal(7, getter.Invoke(null, [||]) :?> int)

                        let getter2 = moduleType.GetMethod("get_secondCounter", BindingFlags.Public ||| BindingFlags.Static)
                        Assert.True(not (isNull getter2), "get_secondCounter accessor not found after generation 2.")
                        let setter2 = moduleType.GetMethod("set_secondCounter", BindingFlags.Public ||| BindingFlags.Static)
                        Assert.True(not (isNull setter2), "set_secondCounter accessor not found after generation 2.")

                        // The startup class was already type-initialized in generation 1,
                        // so the UPDATED constructor does not re-run: the second value
                        // reads default(int), not its initializer (7) — C# EnC semantics.
                        let initialValue2 = getter2.Invoke(null, [||]) :?> int
                        printfn "[fieldadd-test] initial secondCounter value = %d" initialValue2
                        Assert.Equal(Unchecked.defaultof<int>, initialValue2)

                        setter2.Invoke(null, [| box 13 |]) |> ignore
                        Assert.Equal(13, getter2.Invoke(null, [||]) :?> int)
                        Assert.Equal(7, getter.Invoke(null, [||]) :?> int)
                        printfn "[fieldadd-test] SUCCESS: second module value readable/writable after generation 2"
            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    let private stringLiteralBaselineSource =
        """
namespace Sample

type Type =
    static member GetMessage() = "Hello from generation 0"
"""

    let private stringLiteralUpdatedSource (gen: int) : string =
        $"""
namespace Sample

type Type =
    static member GetMessage() = "Hello from generation {gen}"
"""

    let private applySingleStringUpdateWithCapabilitiesAndAssertRuntimeResult
        (capabilities: string list option)
        (extraOtherOptions: string list)
        (testLabel: string)
        (baselineSource: string)
        (updatedSource: string)
        (baselineExpected: string)
        (updatedExpected: string)
        =
        // These runtime assertions require EnC-capable runtime loading.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for '%s'" testLabel
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-runtime-string-update", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "Library.dll")
            let runtimeDllPath = Path.Combine(projectDir, "Library.runtime.dll")
            let loadContext = new AssemblyLoadContext($"fsharp-hotreload-runtime-{System.Guid.NewGuid():N}", isCollectible = true)

            try
                File.WriteAllText(fsPath, baselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   yield! extraOtherOptions
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()

                let baselineCompileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let baselineErrors =
                    baselineCompileDiagnostics
                    |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                if baselineErrors.Length > 0 then
                    failwithf "[%s] baseline compilation failed: %A" testLabel (baselineErrors |> Array.map (fun d -> d.Message))

                use session =
                    match capabilities with
                    | Some capabilities -> checker.CreateHotReloadSession(capabilities = capabilities)
                    | None -> checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "[%s] failed to start hot reload session: %A" testLabel error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = loadContext.LoadFromAssemblyPath(runtimeDllPath)
                let methodType = assembly.GetType("Sample.Type", throwOnError = true)
                let method = methodType.GetMethod("GetMessage", BindingFlags.Public ||| BindingFlags.Static)

                printfn "[hotreload-runtime] %s baseline invocation: %s" testLabel runtimeDllPath
                let baselineMessage = method.Invoke(null, [||]) :?> string
                Assert.Equal(baselineExpected, baselineMessage)

                File.WriteAllText(fsPath, updatedSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let updateCompileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let updateErrors =
                    updateCompileDiagnostics
                    |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                if updateErrors.Length > 0 then
                    failwithf "[%s] updated compilation failed: %A" testLabel (updateErrors |> Array.map (fun d -> d.Message))

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "[%s] EmitDelta failed: %A" testLabel error
                | Ok delta ->
                    // The runtime is about to apply this update; commit immediately, matching
                    // the retired checker surface's auto-commit semantics.
                    session.Commit()
                    Assert.NotEmpty(delta.Metadata)
                    Assert.NotEmpty(delta.IL)

                    let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                    // Retain the exact applied streams when metadata diagnosis is requested.
                    if Environment.GetEnvironmentVariable("FSHARP_HOTRELOAD_KEEP_TEST_OUTPUT") = "1" then
                        File.WriteAllBytes(Path.Combine(projectDir, "delta.meta"), delta.Metadata)
                        File.WriteAllBytes(Path.Combine(projectDir, "delta.il"), delta.IL)
                    MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                    printfn "[hotreload-runtime] %s updated invocation" testLabel
                    let updatedMessage = method.Invoke(null, [||]) :?> string
                    Assert.Equal(updatedExpected, updatedMessage)

            finally
                try loadContext.Unload() with _ -> ()
                try checker.InvalidateAll() with _ -> ()
                if Environment.GetEnvironmentVariable("FSHARP_HOTRELOAD_KEEP_TEST_OUTPUT") <> "1" then
                    try Directory.Delete(projectDir, true) with _ -> ()

    /// Single string update against a default (baseline-only capability) session.
    let private applySingleStringUpdateAndAssertRuntimeResult testLabel baselineSource updatedSource baselineExpected updatedExpected =
        applySingleStringUpdateWithCapabilitiesAndAssertRuntimeResult
            None
            []
            testLabel
            baselineSource
            updatedSource
            baselineExpected
            updatedExpected

    /// Runs an apply-update assertion with class-form resumable state machines enabled via the
    /// --test:HotReloadClassStateMachines compile flag (threaded through TcGlobals so the
    /// baseline and delta compiles agree on the state machine shape), so that adding a let!/do! to a
    /// task that cannot suspend yet is an AddInstanceFieldToExistingType + method update rather than a
    /// struct re-layout.
    let private applyClassStateMachineUpdateAndAssertRuntimeResult testLabel baselineSource updatedSource baselineExpected updatedExpected =
        // The exact capabilities the class-state-machine shape edit requires (TypedTreeDiff's
        // requiredCapabilities for that path): an added hoisted field, plus the new/updated
        // methods. Kept in step with the classifier rather than padded to the full runtime set.
        applySingleStringUpdateWithCapabilitiesAndAssertRuntimeResult
            (Some
                [ "Baseline"
                  "AddInstanceFieldToExistingType"
                  "NewTypeDefinition"
                  "AddMethodToExistingType" ])
            [ "--test:HotReloadClassStateMachines" ]
            testLabel
            baselineSource
            updatedSource
            baselineExpected
            updatedExpected

    let private taskClassSmBaselineSource =
        """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        (task { return "Hello, watch" }).GetAwaiter().GetResult()
"""

    let private taskClassSmAddBindSource =
        """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        (task {
            let! extra = Task.FromResult "!"
            return "Hello, watch" + extra
        }).GetAwaiter().GetResult()
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for task let-bang addition under class state machines`` () =
        // Roslyn parity: adding an await/let! to an existing state machine away from an
        // active statement is an allowed Update (AddInstanceFieldToExistingType). With F#
        // class-form resumable state machines this becomes feasible (struct SMs cannot
        // re-layout). Requires DOTNET_MODIFIABLE_ASSEMBLIES=debug COMPlus_ForceEnc=1.
        applyClassStateMachineUpdateAndAssertRuntimeResult
            "task let-bang addition under class state machines"
            taskClassSmBaselineSource
            taskClassSmAddBindSource
            "Hello, watch"
            "Hello, watch!"

    let private taskClassSmLoopBaselineSource =
        """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        (task {
            let mutable acc = ""
            for _ in 1 .. 2 do
                acc <- acc + "x"
            return "Hello, watch:" + acc
        }).GetAwaiter().GetResult()
"""

    let private taskClassSmLoopAddBindSource =
        """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        (task {
            let mutable acc = ""
            for _ in 1 .. 2 do
                let! piece = Task.FromResult "y"
                acc <- acc + piece
            return "Hello, watch:" + acc
        }).GetAwaiter().GetResult()
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for task let-bang addition inside a loop under class state machines`` () =
        // Roslyn parity: inserting an await inside control flow (a loop body) adds hoisted
        // state plus a resume point; allowed for class state machines.
        applyClassStateMachineUpdateAndAssertRuntimeResult
            "task let-bang addition inside a loop under class state machines"
            taskClassSmLoopBaselineSource
            taskClassSmLoopAddBindSource
            "Hello, watch:xx"
            "Hello, watch:yy"

    let private backgroundTaskClassSmBaselineSource =
        """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        (backgroundTask { return "Hello, watch" }).GetAwaiter().GetResult()
"""

    let private backgroundTaskClassSmAddBindSource =
        """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        (backgroundTask {
            let! extra = Task.FromResult "!"
            return "Hello, watch" + extra
        }).GetAwaiter().GetResult()
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for backgroundTask let-bang addition under class state machines`` () =
        // Generality: backgroundTask is a second resumable computation expression that lowers
        // through the same GenStructStateMachine path as task, so the class-state-machine
        // codegen + classifier + emitter apply uniformly. taskSeq and user-defined resumable
        // CEs inherit the same behavior via the same lowering (the gate lives in the shared
        // GenStructStateMachine / TcGlobals flag, not in any per-builder code).
        applyClassStateMachineUpdateAndAssertRuntimeResult
            "backgroundTask let-bang addition under class state machines"
            backgroundTaskClassSmBaselineSource
            backgroundTaskClassSmAddBindSource
            "Hello, watch"
            "Hello, watch!"

    let private suspendedTaskSource (steps: string) =
        $"""
namespace Sample

open System.Threading.Tasks

type Gate() =
    static member val Signal = TaskCompletionSource<string>() with get
    static member val Runs = 0 with get, set

type Type =
    static member Start() : Task<string> =
        task {{
            Gate.Runs <- Gate.Runs + 1
{steps}
        }}

    static member Release(value: string) = Gate.Signal.SetResult value
    static member Runs() = Gate.Runs
"""

    /// A task suspends at its let! across two updates. Its body counts the runs, so a resume that
    /// restarts the body shows as a second run. An edit that moves the resume point of the let! fails
    /// before emission; the compatible update after it applies to the same generation.
    [<Theory>]
    [<InlineData("            return \"removed\"")>]
    [<InlineData("            let! pre = Task.FromResult 41\n            let! extra = Gate.Signal.Task\n            return string pre + extra")>]
    let ``A class state machine update that moves the resume point of a suspended task is rejected`` (refusedSteps: string) =
        Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")

        let baselineSource =
            suspendedTaskSource "            let! extra = Gate.Signal.Task\n            return \"baseline:\" + extra"

        let checker = FSharpChecker.Create(keepAssemblyContents = true)
        let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-suspended-task", Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(projectDir) |> ignore
        let fsPath = Path.Combine(projectDir, "Library.fs")
        let dllPath = Path.Combine(projectDir, "Library.dll")
        let runtimeDllPath = Path.Combine(projectDir, "Library.runtime.dll")
        let loadContext = new AssemblyLoadContext($"fsharp-hotreload-suspended-{Guid.NewGuid():N}", isCollectible = true)

        let compile (options: string[]) (sourceFiles: string[]) =
            let diagnostics, _ =
                checker.Compile(Array.concat [ [| "fsc.exe" |]; options; sourceFiles ]) |> Async.RunSynchronouslyImmediate

            let errors = diagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
            if errors.Length > 0 then failwithf "compilation failed: %A" (errors |> Array.map _.Message)

        try
            File.WriteAllText(fsPath, baselineSource)

            let projectOptions, _ =
                checker.GetProjectOptionsFromScript(fsPath, SourceText.ofString baselineSource, assumeDotNetFramework = false, useSdkRefs = true, useFsiAuxLib = false)
                |> Async.RunSynchronouslyImmediate

            let projectOptions =
                { projectOptions with
                    SourceFiles = [| fsPath |]
                    OtherOptions =
                        Array.append
                            [| "--target:library"; "--langversion:preview"; "--optimize-"; "--debug:portable"; "--deterministic"
                               "--test:HotReloadDeltas"; "--test:HotReloadClassStateMachines"; $"--out:{dllPath}" |]
                            projectOptions.OtherOptions }

            checker.InvalidateAll()
            compile projectOptions.OtherOptions projectOptions.SourceFiles

            use session =
                checker.CreateHotReloadSession(
                    capabilities = [ "Baseline"; "AddInstanceFieldToExistingType"; "NewTypeDefinition"; "AddMethodToExistingType" ])

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "failed to start hot reload session: %A" error
            | Ok () -> ()

            File.Copy(dllPath, runtimeDllPath, true)
            File.Copy(Path.ChangeExtension(dllPath, ".pdb"), Path.ChangeExtension(runtimeDllPath, ".pdb"), true)
            let assembly = loadContext.LoadFromAssemblyPath(runtimeDllPath)
            let sampleType = assembly.GetType("Sample.Type", throwOnError = true)
            let invoke name (args: obj[]) = sampleType.GetMethod(name, BindingFlags.Public ||| BindingFlags.Static).Invoke(null, args)

            let running = invoke "Start" [||] :?> System.Threading.Tasks.Task<string>
            Assert.False(running.IsCompleted, "The task must wait at its let! across the update.")
            Assert.Equal(1, invoke "Runs" [||] :?> int)

            let emitDelta (steps: string) =
                File.WriteAllText(fsPath, suspendedTaskSource steps)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
                compile projectOptions.OtherOptions projectOptions.SourceFiles
                session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate

            let generation () =
                match session.TryGetProjectView(snapshotOf projectOptions) with
                | ValueSome view -> view.CurrentGeneration, view.PreviousGenerationId, view.PendingUpdate.IsNone
                | ValueNone -> failwith "Expected the session to hold the project."

            let baselineGeneration = generation ()

            match emitDelta refusedSteps with
            | Error(FSharpHotReloadError.UnsupportedEdit edits) -> Assert.Contains(edits, fun edit -> edit.Id = "FSHRDL013")
            | other -> failwithf "Expected FSHRDL013, got %A" other

            Assert.Equal(baselineGeneration, generation ())

            match emitDelta "            let! extra = Gate.Signal.Task\n            return \"edited:\" + extra" with
            | Error error -> failwithf "EmitDelta failed: %A" error
            | Ok delta ->
                let pdb = delta.Pdb |> Option.defaultValue Array.empty
                MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdb.AsSpan())
                session.Commit()

            invoke "Release" [| box "x" |] |> ignore
            Assert.True(running.Wait(TimeSpan.FromSeconds 10.0), "The task did not finish after the release.")
            Assert.Equal("edited:x", running.Result)
            Assert.Equal(1, invoke "Runs" [||] :?> int)
        finally
            try loadContext.Unload() with _ -> ()
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``ApplyUpdate succeeds for a method-body edit around an unchanged task state machine`` () =
        applySingleStringUpdateAndAssertRuntimeResult
            "method-edit-around-task"
            """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        let mutable n = 0
        n <- n + 5
        let r = (task { do! Task.Yield()
                        return "x" }).GetAwaiter().GetResult()
        sprintf "%s:%d" r n
"""
            """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        let mutable n = 0
        let r = (task { do! Task.Yield()
                        return "x" }).GetAwaiter().GetResult()
        sprintf "%s:%d" r n
"""
            "x:5"
            "x:0"

    [<Fact>]
    let ``Computation-expression output shape is preserved across desugaring variants`` () =
        let simpleBuilderBaseline =
            """
namespace Sample

type HtmlBuilder() =
    member _.Yield(text: string) = text
    member _.Combine(a: string, b: string) = a + b
    member _.Delay(f: unit -> string) = f()
    member _.Run(text: string) = text
    member _.Zero() = ""

type Type =
    static member GetMessage() =
        let html = HtmlBuilder()
        html {
            yield "Hello, "
            yield "watch"
        }
"""

        let simpleBuilderUpdated = simpleBuilderBaseline.Replace("Hello, ", "Welcome, ")

        let localLambdaBaseline =
            """
namespace Sample

type HtmlBuilder() =
    member _.Yield(text: string) = text
    member _.Combine(a: string, b: string) = a + b
    member _.Delay(f: unit -> string) = f()
    member _.Run(text: string) = text
    member _.Zero() = ""

type Type =
    static member GetMessage() =
        let html = HtmlBuilder()
        let prefixFactory = fun () -> "Hello, "
        html {
            yield prefixFactory()
            yield "watch"
        }
"""

        let localLambdaUpdated = localLambdaBaseline.Replace("Hello, ", "Welcome, ")

        let asyncBaseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        async {
            do! Async.Sleep 1
            let prefix = "Hello"
            return prefix + ", watch"
        }
        |> Async.RunSynchronously
"""

        let asyncUpdated = asyncBaseline.Replace("Hello", "Welcome")

        let scenarios =
            [ ("ce-simple", simpleBuilderBaseline, simpleBuilderUpdated)
              ("ce-local-lambda", localLambdaBaseline, localLambdaUpdated)
              ("ce-async", asyncBaseline, asyncUpdated) ]

        for (label, baseline, updated) in scenarios do
            applySingleStringUpdateAndAssertRuntimeResult label baseline updated "Hello, watch" "Welcome, watch"

    [<Fact>]
    let ``Tier1 construct matrix preserves runtime apply for method-body edits`` () =
        let seqBaseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        seq {
            yield "Hello"
            yield ", "
            yield "watch"
        }
        |> String.concat ""
"""

        let recordBaseline =
            """
namespace Sample

type Greeting = { Prefix: string; Name: string }

type Type =
    static member GetMessage() =
        let greeting = { Prefix = "Hello"; Name = "watch" }
        $"{greeting.Prefix}, {greeting.Name}"
"""

        let unionBaseline =
            """
namespace Sample

type Greeting =
    | Message of string * string

type Type =
    static member GetMessage() =
        let value = Message("Hello", "watch")
        match value with
        | Message(prefix, name) -> $"{prefix}, {name}"
"""

        let structBaseline =
            """
namespace Sample

[<Struct>]
type Greeting =
    { Prefix: string
      Name: string }

type Type =
    static member GetMessage() =
        let greeting = { Prefix = "Hello"; Name = "watch" }
        greeting.Prefix + ", " + greeting.Name
"""

        let recursiveBaseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        let rec prefix i =
            if i = 0 then "Hello" else prefix (i - 1)

        let rec suffix i =
            if i = 0 then "watch" else suffix (i - 1)

        prefix 1 + ", " + suffix 1
"""

        let scenarios =
            [ ("tier1-seq", seqBaseline)
              ("tier1-record", recordBaseline)
              ("tier1-union", unionBaseline)
              ("tier1-struct", structBaseline)
              ("tier1-recursive", recursiveBaseline) ]

        for (label, baseline) in scenarios do
            let updated = baseline.Replace("Hello", "Welcome")
            applySingleStringUpdateAndAssertRuntimeResult label baseline updated "Hello, watch" "Welcome, watch"

    [<Fact>]
    let ``Tier2 construct matrix preserves runtime apply for method-body edits`` () =
        let anonymousRecordBaseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        let greeting = {| Prefix = "Hello"; Name = "watch" |}
        greeting.Prefix + ", " + greeting.Name
"""

        let activePatternBaseline =
            """
namespace Sample

module Internal =
    let (|SplitGreeting|) (text: string) = text.Split(',')

type Type =
    static member GetMessage() =
        match "Hello,watch" with
        | Internal.SplitGreeting parts -> parts.[0] + ", " + parts.[1]
"""

        let objectExpressionBaseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        let provider =
            { new obj() with
                override _.ToString() = "Hello" }

        provider.ToString() + ", watch"
"""

        let loopBaseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        let parts = ResizeArray<string>()
        for value in [ "Hello"; "watch" ] do
            parts.Add(value)
        parts.[0] + ", " + parts.[1]
"""

        let quotationBaseline =
            """
namespace Sample

open Microsoft.FSharp.Quotations
open Microsoft.FSharp.Quotations.Patterns

type Type =
    static member GetMessage() =
        let prefix = "Hello"
        let quotation = <@ "watch" @>

        let suffix =
            match quotation with
            | Value(value, _) -> value :?> string
            | _ -> "watch"

        prefix + ", " + suffix
"""

        let scenarios =
            [ ("tier2-anon-record", anonymousRecordBaseline)
              ("tier2-active-pattern", activePatternBaseline)
              ("tier2-object-expression", objectExpressionBaseline)
              ("tier2-loop", loopBaseline)
              ("tier2-quotation", quotationBaseline) ]

        for (label, baseline) in scenarios do
            let updated = baseline.Replace("Hello", "Welcome")
            applySingleStringUpdateAndAssertRuntimeResult label baseline updated "Hello, watch" "Welcome, watch"

    [<Fact>]
    let ``Multi-generation user string literals resolve correctly`` () =
        // This test verifies that user string literals are correctly resolved across
        // multiple delta generations. The bug manifests as CJK character corruption
        // at generation 2+ when stream header sizes don't match padded byte arrays.
        // Requires DOTNET_MODIFIABLE_ASSEMBLIES=debug
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-multigen-userstring", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "StringLiteralMultiGen.fs")
            let dllPath = Path.Combine(projectDir, "StringLiteralMultiGen.dll")
            let runtimeDllPath = Path.Combine(projectDir, "StringLiteralMultiGen.runtime.dll")

            try
                File.WriteAllText(fsPath, stringLiteralBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString stringLiteralBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                // Compile baseline
                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // Start hot reload session
                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                // Copy baseline to runtime location and load it
                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let methodType = assembly.GetType("Sample.Type", throwOnError = true)
                let method = methodType.GetMethod("GetMessage", BindingFlags.Public ||| BindingFlags.Static)

                // Verify baseline string
                let baselineMessage = method.Invoke(null, [||]) :?> string
                Assert.Equal("Hello from generation 0", baselineMessage)
                printfn "[multigen-userstring] Baseline: %s" baselineMessage

                // Helper to apply a generation delta
                let applyGeneration gen =
                    let newSource = stringLiteralUpdatedSource gen
                    File.WriteAllText(fsPath, newSource)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    // Recompile without hot reload capture
                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    // Emit delta
                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        printfn "[multigen-userstring] Gen %d: metadata=%d IL=%d PDB=%d" gen delta.Metadata.Length delta.IL.Length pdbBytes.Length

                        // Apply the delta
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                        // Verify the string is correct
                        let message = method.Invoke(null, [||]) :?> string
                        let expectedMessage = sprintf "Hello from generation %d" gen
                        printfn "[multigen-userstring] Gen %d result: %s (expected: %s)" gen message expectedMessage

                        // This assertion will fail at gen 2 if stream header sizes are not aligned
                        Assert.Equal(expectedMessage, message)

                // Apply generations 1, 2, 3 - the bug manifests at generation 2
                applyGeneration 1
                applyGeneration 2
                applyGeneration 3

                printfn "[multigen-userstring] SUCCESS: All 3 generations applied correctly"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    // Regression test for delta signature-blob remapping against SDK-shaped baselines.
    //
    // Baselines produced by a real fsc disk build carry TypeRef rows that the in-memory rewrite
    // performed during delta emission does not regenerate (debug import scopes referencing the
    // F# auto-open types produce duplicate names under different scopes/namespaces - e.g.
    // 'LowPriority' twice - plus nested TypeRefs such as 'LanguagePrimitives'/'IntrinsicOperators').
    // A generic call like 'sprintf' adds a MethodSpec whose instantiation blob embeds
    // TypeDefOrRefOrSpec coded indexes; before the fix those indexes were copied raw from the fresh
    // compile and resolved against the differently-shaped baseline table, producing
    // "The generic type 'IntrinsicOperators' was used with the wrong number of generic arguments"
    // at runtime.
    // The leading GetValue member mirrors the SDK build shape: emitting its (TypeRef-free) body
    // forces the document's debug import scopes to allocate the F# auto-open TypeRefs
    // (LanguagePrimitives/IntrinsicOperators, the TaskBuilderExtensions priority types, ...)
    // BEFORE GetMessage's body TypeRefs, shifting every later row relative to the in-memory
    // rewrite performed at delta-emission time (which carries no debug import scopes).
    // Array.singleton/Array.length instantiated at System.DateTime put a body-allocated
    // (and therefore shifted) TypeRef coded index inside the MethodSpec instantiation blobs.
    let private sprintfMethodSpecBaselineSource =
        """
namespace Sample

type Type =
    static member GetValue() = 1

    static member GetMessage() =
        let mutable count = 0
        count <- count + 1
        let stamp = Array.singleton System.DateTime.MinValue |> Array.length
        sprintf "Hello, %s (gen %d/%d)" "watch" count stamp
"""

    let private sprintfMethodSpecUpdatedSource =
        sprintfMethodSpecBaselineSource.Replace("Hello", "Welcome")

    /// Collects every TypeDefOrRefOrSpec coded index embedded in a MethodSpec instantiation blob.
    let private collectMethodSpecSignatureCodedIndexes (blob: byte[]) : int list =
        let mutable pos = 0

        let readByte () =
            let value = int blob[pos]
            pos <- pos + 1
            value

        let readCompressed () =
            let first = readByte ()

            if first &&& 0x80 = 0 then first
            elif first &&& 0xC0 = 0x80 then ((first &&& 0x3F) <<< 8) ||| readByte ()
            else
                let b2 = readByte ()
                let b3 = readByte ()
                let b4 = readByte ()
                ((first &&& 0x1F) <<< 24) ||| (b2 <<< 16) ||| (b3 <<< 8) ||| b4

        let collected = ResizeArray<int>()

        let rec walkType () =
            match readByte () with
            // CLASS / VALUETYPE carry a coded index
            | 0x11
            | 0x12 -> collected.Add(readCompressed ())
            // GENERICINST: kind byte, coded index, argument count, arguments
            | 0x15 ->
                match readByte () with
                | 0x11
                | 0x12 -> ()
                | kind -> failwithf "unexpected GENERICINST kind 0x%02X in MethodSpec blob" kind

                collected.Add(readCompressed ())
                let argCount = readCompressed ()

                for _ in 1..argCount do
                    walkType ()
            // PTR / BYREF / SZARRAY wrap a single type
            | 0x0F
            | 0x10
            | 0x1D -> walkType ()
            // VAR / MVAR carry an ordinal
            | 0x13
            | 0x1E -> readCompressed () |> ignore
            // primitives and other simple element types
            | 0x01 | 0x02 | 0x03 | 0x04 | 0x05 | 0x06 | 0x07 | 0x08 | 0x09 | 0x0A | 0x0B | 0x0C | 0x0D | 0x0E
            | 0x16 | 0x18 | 0x19 | 0x1C -> ()
            | code -> failwithf "unexpected element type 0x%02X in MethodSpec blob" code

        let prolog = readByte ()

        if prolog <> 0x0A then
            failwithf "expected MethodSpec GENERICINST prolog 0x0A, got 0x%02X" prolog

        let argCount = readCompressed ()

        for _ in 1..argCount do
            walkType ()

        List.ofSeq collected

    [<Fact>]
    let ``Delta MethodSpec signature blob remaps TypeRefs against SDK-shaped baseline tables`` () =
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                keepAllBackgroundResolutions = false,
                keepAllBackgroundSymbolUses = false,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                enablePartialTypeChecking = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir =
            Path.Combine(Path.GetTempPath(), "fsharp-hotreload-methodspec-remap", System.Guid.NewGuid().ToString("N"))

        Directory.CreateDirectory(projectDir) |> ignore
        let fsPath = Path.Combine(projectDir, "Library.fs")
        let dllPath = Path.Combine(projectDir, "Library.dll")
        let runtimeDllPath = Path.Combine(projectDir, "Library.runtime.dll")

        let loadContext =
            new AssemblyLoadContext($"fsharp-hotreload-methodspec-remap-{System.Guid.NewGuid():N}", isCollectible = true)

        try
            File.WriteAllText(fsPath, sprintfMethodSpecBaselineSource)

            let projectOptions, _ =
                checker.GetProjectOptionsFromScript(
                    fsPath,
                    SourceText.ofString sprintfMethodSpecBaselineSource,
                    assumeDotNetFramework = false,
                    useSdkRefs = true,
                    useFsiAuxLib = false
                )
                |> Async.RunSynchronouslyImmediate

            let projectOptions =
                { projectOptions with
                    SourceFiles = [| fsPath |]
                    OtherOptions =
                        projectOptions.OtherOptions
                        |> Array.append
                            [| "--target:library"
                               "--langversion:preview"
                               "--optimize-"
                               "--debug:portable"
                               "--deterministic"
                               "--test:HotReloadDeltas"
                               $"--out:{dllPath}" |] }

            checker.InvalidateAll()

            let baselineCompileDiagnostics, _ =
                checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                |> Async.RunSynchronouslyImmediate

            let baselineErrors =
                baselineCompileDiagnostics
                |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

            if baselineErrors.Length > 0 then
                failwithf "baseline compilation failed: %A" (baselineErrors |> Array.map (fun d -> d.Message))

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "failed to start hot reload session: %A" error
            | Ok () -> ()

            File.Copy(dllPath, runtimeDllPath, true)
            let pdbPath = Path.ChangeExtension(dllPath, ".pdb")

            if File.Exists(pdbPath) then
                File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

            // Capture the baseline TypeRef table shape from the on-disk fsc output.
            let baselineTypeRefNames, baselineNestedTypeRefNames, baselineBlobHeapSize =
                use peReader = new PEReader(File.OpenRead runtimeDllPath)
                let reader = peReader.GetMetadataReader()

                let names =
                    reader.TypeReferences
                    |> Seq.map (fun handle ->
                        let typeRef = reader.GetTypeReference handle
                        let rowId = MetadataTokens.GetRowNumber(TypeReferenceHandle.op_Implicit handle : EntityHandle)
                        rowId, reader.GetString typeRef.Name)
                    |> Map.ofSeq

                let nestedNames =
                    reader.TypeReferences
                    |> Seq.choose (fun handle ->
                        let typeRef = reader.GetTypeReference handle

                        if typeRef.ResolutionScope.Kind = HandleKind.TypeReference then
                            Some(reader.GetString typeRef.Name)
                        else
                            None)
                    |> Set.ofSeq

                names, nestedNames, reader.GetHeapSize(HeapIndex.Blob)

            // Precondition guards: this regression only has power when the baseline table has the
            // SDK-build shape (nested TypeRefs and duplicate names across scopes from debug import
            // scopes). If these fire, the baseline compilation no longer produces that shape and the
            // test needs a new misalignment source.
            Assert.True(
                baselineNestedTypeRefNames.Contains "IntrinsicOperators",
                "Expected the fsc-built baseline to contain a nested 'IntrinsicOperators' TypeRef (debug import scopes)."
            )

            // The import-scope rows must precede the body rows for the table shapes to diverge;
            // otherwise a raw (unremapped) blob copy would still resolve correctly by accident.
            let rowIdOfName name =
                baselineTypeRefNames
                |> Map.toList
                |> List.tryPick (fun (rowId, rowName) -> if rowName = name then Some rowId else None)

            match rowIdOfName "IntrinsicOperators", rowIdOfName "DateTime" with
            | Some intrinsicRow, Some dateTimeRow ->
                let tableDump =
                    baselineTypeRefNames
                    |> Map.toList
                    |> List.map (fun (rowId, name) -> sprintf "%d:%s" rowId name)
                    |> String.concat ", "

                Assert.True(
                    intrinsicRow < dateTimeRow,
                    $"Expected import-scope TypeRefs (IntrinsicOperators row {intrinsicRow}) to precede body TypeRefs (DateTime row {dateTimeRow}); the baseline no longer has the SDK-build shape. Table: {tableDump}"
                )
            | intrinsic, dateTime ->
                failwithf "Baseline TypeRef table missing expected rows (IntrinsicOperators=%A, DateTime=%A)." intrinsic dateTime

            let duplicateNames =
                baselineTypeRefNames
                |> Map.toList
                |> List.countBy snd
                |> List.filter (fun (_, count) -> count > 1)

            Assert.True(
                not duplicateNames.IsEmpty,
                "Expected the fsc-built baseline TypeRef table to contain duplicate type names under different scopes."
            )

            // Apply the method-body edit and rebuild on disk, like dotnet-watch does.
            File.WriteAllText(fsPath, sprintfMethodSpecUpdatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

            let updatedOptions =
                { projectOptions with
                    OtherOptions =
                        projectOptions.OtherOptions
                        |> Array.filter (fun opt ->
                            not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

            let updateCompileDiagnostics, _ =
                checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                |> Async.RunSynchronouslyImmediate

            let updateErrors =
                updateCompileDiagnostics
                |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

            if updateErrors.Length > 0 then
                failwithf "updated compilation failed: %A" (updateErrors |> Array.map (fun d -> d.Message))

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "EmitDelta failed: %A" error
            | Ok delta ->
                // The runtime is about to apply this update; commit immediately, matching
                // the retired checker surface's auto-commit semantics.
                session.Commit()
                Assert.NotEmpty(delta.Metadata)
                Assert.NotEmpty(delta.IL)

                use deltaProvider =
                    MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)

                let deltaReader = deltaProvider.GetMetadataReader()
                let methodSpecCount = deltaReader.GetTableRowCount(TableIndex.MethodSpec)
                Assert.True(methodSpecCount > 0, "Expected the sprintf edit to add a MethodSpec row to the delta.")

                let baselineTypeRefCount = baselineTypeRefNames.Count

                let deltaTypeRefNames =
                    deltaReader.TypeReferences
                    |> Seq.map (fun handle -> deltaReader.GetString (deltaReader.GetTypeReference handle).Name)
                    |> Seq.toArray

                let resolveTypeRefName (rowId: int) =
                    if rowId >= 1 && rowId <= baselineTypeRefCount then
                        baselineTypeRefNames[rowId]
                    elif rowId > baselineTypeRefCount && rowId <= baselineTypeRefCount + deltaTypeRefNames.Length then
                        deltaTypeRefNames[rowId - baselineTypeRefCount - 1]
                    else
                        failwithf "MethodSpec blob references TypeRef row %d outside baseline+delta tables" rowId

                let codedIndexes =
                    [ for rowNumber in 1..methodSpecCount do
                          let methodSpec =
                              deltaReader.GetMethodSpecification(MetadataTokens.MethodSpecificationHandle rowNumber)

                          // Delta heap offsets are absolute (baseline heap length + delta-local offset).
                          let absoluteOffset = MetadataTokens.GetHeapOffset(methodSpec.Signature)
                          let localOffset = absoluteOffset - baselineBlobHeapSize

                          Assert.True(
                              localOffset > 0,
                              $"Expected the MethodSpec signature blob to live in the delta heap (absolute={absoluteOffset}, baselineBlobHeap={baselineBlobHeapSize})."
                          )

                          let blob = deltaReader.GetBlobBytes(MetadataTokens.BlobHandle localOffset)
                          yield! collectMethodSpecSignatureCodedIndexes blob ]

                // The generic instantiations in the edited body are Array.singleton<DateTime>,
                // Array.length<DateTime>, and sprintf at 'T = string -> int -> int -> string, so
                // the type references embedded in the delta MethodSpec instantiation blobs must
                // resolve - against the BASELINE TypeRef table, not the fresh compile's - to
                // exactly DateTime and FSharpFunc`2.
                Assert.NotEmpty codedIndexes

                let resolvedNames =
                    [ for coded in codedIndexes do
                          Assert.Equal(1, coded &&& 0x3) // TypeRef tag
                          resolveTypeRefName (coded >>> 2) ]

                let unexpectedNames =
                    resolvedNames
                    |> List.filter (fun name -> name <> "DateTime" && name <> "FSharpFunc`2")

                Assert.True(
                    unexpectedNames.IsEmpty,
                    $"""MethodSpec instantiation blob coded indexes resolve to baseline TypeRefs [{String.concat "; " unexpectedNames}] instead of DateTime/FSharpFunc`2."""
                )

                Assert.Contains("DateTime", resolvedNames)

                // Runtime verification mirrors the production failure (TypeLoadException naming
                // 'IntrinsicOperators') and requires an EnC-capable runtime configuration.
                let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")

                if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
                    printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for the runtime apply check"
                else
                    let assembly = loadContext.LoadFromAssemblyPath(runtimeDllPath)
                    let methodType = assembly.GetType("Sample.Type", throwOnError = true)
                    let method = methodType.GetMethod("GetMessage", BindingFlags.Public ||| BindingFlags.Static)

                    let baselineMessage = method.Invoke(null, [||]) :?> string
                    Assert.Equal("Hello, watch (gen 1/1)", baselineMessage)

                    let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                    MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                    // Before the signature-blob remap fix this invoke crashed with
                    // "System.TypeLoadException: The generic type 'IntrinsicOperators' was used
                    // with the wrong number of generic arguments".
                    let updatedMessage = method.Invoke(null, [||]) :?> string
                    Assert.Equal("Welcome, watch (gen 1/1)", updatedMessage)

        finally
            try loadContext.Unload() with _ -> ()
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    // -----------------------------------------------------------------------------
    // Added lambdas emit new closure classes in deltas
    // -----------------------------------------------------------------------------

    // Direct nested applications (no |> chains, no let-bound stages): pipeline
    // desugaring introduces "Pipe #N stage #M" continuation closures and let-bound
    // stages change the closure base names; both have separate identity concerns.
    // This shape keeps every lambda a plain source occurrence of 'transform'.
    let private closureAdditionBaselineSource =
        """
module Sample.Closures

let transform (input: int list) =
    List.map (fun x -> x * 2 + List.length input) (List.filter (fun x -> x > 0) input)

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

    // Generation 1: a capture-free lambda is ADDED as the innermost stage, in front of
    // the surviving filter and map lambdas in occurrence order (the case pure sequence
    // replay cannot handle; the closure name allocator names the new occurrence
    // {base}@hotreload#g1_o{i}).
    let private closureAdditionUpdatedSource =
        """
module Sample.Closures

let transform (input: int list) =
    List.map (fun x -> x * 2 + List.length input) (List.filter (fun x -> x > 0) (List.map (fun x -> x + 1) input))

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

    // Generation 2: body-edit of the lambda ADDED in generation 1 (its closure class
    // is now part of the chained baseline, so this must be an in-place method update).
    let private closureAdditionSecondUpdateSource =
        """
module Sample.Closures

let transform (input: int list) =
    List.map (fun x -> x * 2 + List.length input) (List.filter (fun x -> x > 0) (List.map (fun x -> x + 5) input))

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for added lambda creating a new closure class`` () =
        // Added-lambda payoff: a member with two lambdas gains a third one. The delta must
        // carry a NEW TypeDef row for the generation-suffixed closure class (plus its
        // .ctor/Invoke methods and NestedClass row), the updated parent method body,
        // and apply cleanly via MetadataUpdater. A further generation then body-edits
        // the ADDED lambda, proving its closure class chained into the baseline.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-added-lambda", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "ClosureAddition.fs")
            let dllPath = Path.Combine(projectDir, "ClosureAddition.dll")
            let runtimeDllPath = Path.Combine(projectDir, "ClosureAddition.runtime.dll")

            try
                File.WriteAllText(fsPath, closureAdditionBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString closureAdditionBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                // Compile baseline
                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // Added lambdas need the new-type and method capabilities (the closure
                // class plus its .ctor/Invoke methods).
                let capabilities =
                    [ "Baseline"; "AddMethodToExistingType"; "NewTypeDefinition" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let moduleType = assembly.GetType("Sample.Closures", throwOnError = true)
                let probe = moduleType.GetMethod("probe", BindingFlags.Public ||| BindingFlags.Static)

                // Baseline: filter [1;2;3] -> map (*2+3) = [5;7;9], sum 21.
                Assert.Equal(21, probe.Invoke(null, [||]) :?> int)

                let baselineClosureCount =
                    moduleType.GetNestedTypes(BindingFlags.Public ||| BindingFlags.NonPublic)
                    |> Array.filter (fun t -> t.Name.Contains("@hotreload"))
                    |> Array.length

                let applyGeneration gen (source: string) expectedValue =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        printfn "[added-lambda] Gen %d: metadata=%d IL=%d PDB=%d" gen delta.Metadata.Length delta.IL.Length pdbBytes.Length

                        match Environment.GetEnvironmentVariable("FSHARP_HOTRELOAD_DUMP_DIR") with
                        | null | "" -> ()
                        | dumpDir ->
                            Directory.CreateDirectory(dumpDir) |> ignore
                            File.Copy(runtimeDllPath, Path.Combine(dumpDir, "baseline.dll"), true)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dmeta"), delta.Metadata)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dil"), delta.IL)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dpdb"), pdbBytes)

                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                        let value = probe.Invoke(null, [||]) :?> int
                        printfn "[added-lambda] Gen %d result: %d (expected %d)" gen value expectedValue
                        Assert.Equal(expectedValue, value)
                        delta

                // Generation 1: added lambda runs — map(+1) [1;2;3] = [2;3;4],
                // filter (>0) keeps all, map (*2+3) = [7;9;11], sum 27.
                let delta1 = applyGeneration 1 closureAdditionUpdatedSource 27

                // The delta must carry a NEW TypeDef row for the generation-suffixed
                // closure class.
                let baselineTypeDefCount =
                    use peReader = new PEReader(File.OpenRead runtimeDllPath)
                    peReader.GetMetadataReader().GetTableRowCount(TableIndex.TypeDef)

                // Read the delta metadata's EncLog with SRM: the new closure class appears
                // as a TypeDef row PAST the baseline table with the plain Default (= 0)
                // operation (row content applied via ApplyTableDelta).
                let readEncLog (metadata: byte[]) =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> metadata)

                    provider.GetMetadataReader().GetEditAndContinueLogEntries()
                    |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
                    |> Seq.toArray

                let gen1EncLog = readEncLog delta1.Metadata

                let newTypeDefEntries =
                    gen1EncLog
                    |> Array.filter (fun (token, op) ->
                        token >>> 24 = 0x02
                        && (token &&& 0x00FFFFFF) > baselineTypeDefCount
                        && op = 0)

                Assert.True(
                    newTypeDefEntries.Length >= 1,
                    sprintf "Expected a new TypeDef row in the generation-1 EncLog; got %A" gen1EncLog)

                // Pattern parity with the recorded C# reference template
                // (docs/hot-reload-member-additions.md): the new TypeDef row's plain
                // Default entry precedes every Add* entry that names it as the parent;
                // each AddField/AddMethod entry is immediately followed by the member row
                // with the Default operation; a NestedClass row trails (F# closure classes
                // are nested in their module type); the Add* parent entries never appear
                // in EncMap.
                let newTypeToken = fst newTypeDefEntries.[0]
                let newTypeRowIndex = gen1EncLog |> Array.findIndex (fun entry -> entry = (newTypeToken, 0))

                let addMemberIndices =
                    gen1EncLog
                    |> Array.indexed
                    |> Array.choose (fun (index, (token, op)) ->
                        // AddMethod = 1, AddField = 2 (EditAndContinueOperation)
                        if token = newTypeToken && (op = 1 || op = 2) then Some(index, op) else None)

                Assert.True(addMemberIndices.Length >= 3, "Expected AddField/AddMethod pairs for the closure members.")

                for index, op in addMemberIndices do
                    Assert.True(newTypeRowIndex < index, "New TypeDef row must precede its Add* entries.")
                    let memberToken, memberOp = gen1EncLog.[index + 1]
                    Assert.Equal(0, memberOp)
                    let expectedTable = if op = 2 then 0x04 else 0x06
                    Assert.Equal(expectedTable, memberToken >>> 24)

                Assert.Contains(gen1EncLog, fun (token, op) -> token >>> 24 = 0x29 && op = 0)

                let gen1EncMap =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> delta1.Metadata)

                    provider.GetMetadataReader().GetEditAndContinueMapEntries()
                    |> Seq.map MetadataTokens.GetToken
                    |> Seq.toArray

                Assert.Contains(newTypeToken, gen1EncMap)
                Assert.Contains(gen1EncMap, fun token -> token >>> 24 = 0x29)

                // NOTE: reflection does not reliably enumerate EnC-added nested types
                // (GetNestedTypes on the live type still reports the baseline set), so the
                // structural evidence is the EncLog above and the behavioral evidence is the
                // probe result; the baseline closure count is only pinned for context.
                let closuresAfterGen1 =
                    moduleType.GetNestedTypes(BindingFlags.Public ||| BindingFlags.NonPublic)
                    |> Array.filter (fun t -> t.Name.Contains("@hotreload"))

                Assert.True(
                    closuresAfterGen1.Length >= baselineClosureCount,
                    "Baseline closure classes must remain visible after the update.")

                // Generation 2: body edit of the ADDED lambda — map(+5) [1;2;3] = [6;7;8],
                // filter keeps all, map (*2+3) = [15;17;19], sum 51. Its closure class is
                // now part of the chained baseline, so NO new TypeDef row may appear.
                let delta2 = applyGeneration 2 closureAdditionSecondUpdateSource 51

                let gen2EncLog = readEncLog delta2.Metadata

                let gen2TypeDefAdds =
                    gen2EncLog
                    |> Array.filter (fun (token, _) ->
                        token >>> 24 = 0x02 && (token &&& 0x00FFFFFF) > baselineTypeDefCount + 1)

                Assert.True(
                    Array.isEmpty gen2TypeDefAdds,
                    sprintf "Generation 2 must update the added closure in place; got %A" gen2EncLog)

                printfn "[added-lambda] SUCCESS: closure addition + in-place follow-up edit applied"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``EmitDelta rejects added lambda without NewTypeDefinition capability`` () =
        // Negative gate for added lambdas: a capability-less session (BaselineOnly) must report
        // the addition as NotSupportedByRuntime naming the missing capability, never emit.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-added-lambda-nocap", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "ClosureAdditionNoCap.fs")
            let dllPath = Path.Combine(projectDir, "ClosureAdditionNoCap.dll")

            try
                File.WriteAllText(fsPath, closureAdditionBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString closureAdditionBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // No capabilities negotiated: the session defaults to baseline-only.
                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.WriteAllText(fsPath, closureAdditionUpdatedSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let compileDiagnostics2, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors2 = compileDiagnostics2 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors2.Length > 0 then failwithf "Update compilation failed: %A" (errors2 |> Array.map (fun d -> d.Message))

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Ok _ -> failwith "Expected the added lambda to be rejected without the NewTypeDefinition capability."
                | Error (FSharpHotReloadError.UnsupportedEdit edits) ->
                    let message = edits |> List.map (fun e -> $"{e.Id}: {e.Message}") |> String.concat System.Environment.NewLine
                    Assert.Contains("NewTypeDefinition", message)
                    // FSHRDL016 = RudeEditKind.NotSupportedByRuntime
                    Assert.Contains("FSHRDL016", message)
                | Error other -> failwithf "Expected UnsupportedEdit, got %A" other

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    // -----------------------------------------------------------------------------
    // TypeSpec row emission: added lambdas whose closure classes extend a generic
    // instantiation with NO matching baseline TypeSpec row (the common case for any
    // brand-new FSharpFunc<A,B> shape).
    // -----------------------------------------------------------------------------

    // Baseline carries only int -> int closures (FSharpFunc<int32,int32> TypeSpec rows).
    let private newInstantiationBaselineSource =
        """
module Sample.NewInstantiation

let transform (input: int list) =
    List.map (fun x -> x + 1) input

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

    // Generation 1: the added List.filter lambda's closure class extends
    // FSharpFunc<int32,bool> - an instantiation absent from the baseline TypeSpec
    // table, so the delta must APPEND a TypeSpec row (Default op, C# template parity).
    let private newInstantiationGen1Source =
        """
module Sample.NewInstantiation

let transform (input: int list) =
    List.map (fun x -> x + 1) (List.filter (fun x -> x % 2 = 0) input)

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

    // Generation 2: ANOTHER added lambda with another brand-new instantiation
    // (FSharpFunc<int32, FSharpList<int32>> for List.collect); its TypeSpec row id
    // must continue past the row appended in generation 1 (baseline chaining). The
    // new stage is added INNERMOST so the surviving lambdas keep their source
    // occurrence order (the closure-identity constraint, same shape as the
    // added-lambda test).
    let private newInstantiationGen2Source =
        """
module Sample.NewInstantiation

let transform (input: int list) =
    List.map (fun x -> x + 1) (List.filter (fun x -> x % 2 = 0) (List.collect (fun x -> [ x; x * 10 ]) input))

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for added lambdas with new generic instantiations across generations`` () =
        // TypeSpec emission payoff: each generation adds a lambda whose closure class
        // extends a generic instantiation that no baseline TypeSpec row matches. The
        // delta must carry an appended TypeSpec row with the plain Default operation
        // (mirroring the recorded C# reference template's "TypeSpec 0x1b000001 Default"
        // entry), apply cleanly via MetadataUpdater, and chain the row forward so the
        // next generation reuses it instead of failing or duplicating.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-new-instantiation", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "NewInstantiation.fs")
            let dllPath = Path.Combine(projectDir, "NewInstantiation.dll")
            let runtimeDllPath = Path.Combine(projectDir, "NewInstantiation.runtime.dll")

            try
                File.WriteAllText(fsPath, newInstantiationBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString newInstantiationBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                let capabilities =
                    [ "Baseline"; "AddMethodToExistingType"; "NewTypeDefinition" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let moduleType = assembly.GetType("Sample.NewInstantiation", throwOnError = true)
                let probe = moduleType.GetMethod("probe", BindingFlags.Public ||| BindingFlags.Static)

                // Baseline: map(+1) [1;2;3] = [2;3;4], sum 9.
                Assert.Equal(9, probe.Invoke(null, [||]) :?> int)

                let baselineTypeSpecCount =
                    use peReader = new PEReader(File.OpenRead runtimeDllPath)
                    peReader.GetMetadataReader().GetTableRowCount(TableIndex.TypeSpec)

                let applyGeneration gen (source: string) expectedValue =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        printfn "[typespec-add] Gen %d: metadata=%d IL=%d PDB=%d" gen delta.Metadata.Length delta.IL.Length pdbBytes.Length

                        match Environment.GetEnvironmentVariable("FSHARP_HOTRELOAD_DUMP_DIR") with
                        | null | "" -> ()
                        | dumpDir ->
                            Directory.CreateDirectory(dumpDir) |> ignore
                            File.Copy(runtimeDllPath, Path.Combine(dumpDir, "baseline.dll"), true)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dmeta"), delta.Metadata)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dil"), delta.IL)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dpdb"), pdbBytes)

                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                        let value = probe.Invoke(null, [||]) :?> int
                        printfn "[typespec-add] Gen %d result: %d (expected %d)" gen value expectedValue
                        Assert.Equal(expectedValue, value)
                        delta

                // mdv-style structural validation on the raw delta metadata: the appended
                // TypeSpec row appears in the EncLog with the plain Default (= 0) operation
                // and a row id PAST the chained TypeSpec table, the same token is present in
                // the (token-sorted) EncMap, and the EncMap is complete - every appended
                // TypeSpec row in the delta's physical table has exactly one EncMap entry.
                let assertTypeSpecAdd (metadata: byte[]) (minRowIdExclusive: int) =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> metadata)

                    let reader = provider.GetMetadataReader()

                    let typeSpecEncLog =
                        reader.GetEditAndContinueLogEntries()
                        |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
                        |> Seq.filter (fun (token, _) -> token >>> 24 = 0x1B)
                        |> Seq.toArray

                    let added =
                        typeSpecEncLog
                        |> Array.filter (fun (token, op) -> (token &&& 0x00FFFFFF) > minRowIdExclusive && op = 0)

                    Assert.True(
                        added.Length >= 1,
                        sprintf "Expected an appended TypeSpec row (Default op, rowId > %d); got %A" minRowIdExclusive typeSpecEncLog)

                    let encMapTokens =
                        reader.GetEditAndContinueMapEntries()
                        |> Seq.map MetadataTokens.GetToken
                        |> Seq.toArray

                    let encMapTypeSpecs = encMapTokens |> Array.filter (fun token -> token >>> 24 = 0x1B)

                    for token, _ in typeSpecEncLog do
                        Assert.Contains(token, encMapTypeSpecs)

                    // EncMap completeness for the TypeSpec table: one entry per physical row.
                    Assert.Equal(reader.GetTableRowCount TableIndex.TypeSpec, encMapTypeSpecs.Length)

                    // EncMap must be token-sorted (readers reject unsorted maps).
                    Assert.Equal<int[]>(encMapTokens |> Array.sort, encMapTokens)

                    added |> Array.map fst

                // Generation 1: filter [1;2;3] = [2], map(+1) = [3], sum 3.
                let delta1 = applyGeneration 1 newInstantiationGen1Source 3
                let gen1Added = assertTypeSpecAdd delta1.Metadata baselineTypeSpecCount
                let gen1MaxRowId = gen1Added |> Array.map (fun token -> token &&& 0x00FFFFFF) |> Array.max

                // Generation 2: collect [1;2;3] = [1;10;2;20;3;30], filter (%2=0) =
                // [10;2;20;30], map(+1) = [11;3;21;31], sum 66. The new TypeSpec row
                // chains PAST generation 1's appended rows; the FSharpFunc<int32,bool>
                // row added in generation 1 is reused, never re-appended.
                let delta2 = applyGeneration 2 newInstantiationGen2Source 66
                let gen2Added = assertTypeSpecAdd delta2.Metadata gen1MaxRowId

                Assert.True(
                    gen2Added |> Array.forall (fun token -> (token &&& 0x00FFFFFF) > gen1MaxRowId),
                    "Generation 2 TypeSpec rows must chain past generation 1's appended rows.")

                printfn "[typespec-add] SUCCESS: new generic instantiations applied across two generations"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``Disk-started session reconstructs closure names and applies an added lambda`` () =
        // Cross-process payoff (the dotnet-watch topology): the baseline is built by the
        // command-line fsc path and the session starts from the ON-DISK dll+pdb only -
        // the in-process capture session is explicitly cleared first, so no in-memory
        // stamp -> name state can leak across (this is exactly the cross-process case
        // where the FCS session lives in a different process than the fsc build).
        // The chain -> closure-name tables must be reconstructed from the persisted
        // EnC CDI occurrence keys alone, an added lambda must emit its new closure
        // TypeDef through the added-TypeDef machinery, ApplyUpdate must succeed, and a follow-up
        // generation must body-edit the ADDED closure in place.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-disk-start", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "ClosureDiskStart.fs")
            let dllPath = Path.Combine(projectDir, "ClosureDiskStart.dll")
            let runtimeDllPath = Path.Combine(projectDir, "ClosureDiskStart.runtime.dll")

            try
                File.WriteAllText(fsPath, closureAdditionBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString closureAdditionBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                // Build the baseline through the command-line fsc path (flag-on, on-disk
                // dll + pdb).
                // This baseline represents a fresh compiler process. Previous fixtures can leave a capture session.
                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()
                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                Assert.True(File.Exists(Path.ChangeExtension(dllPath, ".pdb")), "Baseline PDB must exist on disk.")

                // Simulate the process boundary: drop ALL in-process session state the
                // capture compile created. From here on, the dll + pdb on disk are the
                // only baseline inputs (no MVID-matched carry-over is possible).
                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

                match FSharpEditAndContinueLanguageService.Instance.TryGetSession() with
                | ValueSome _ -> failwith "Expected no in-process session after the reset."
                | ValueNone -> ()

                let capabilities =
                    [ "Baseline"; "AddMethodToExistingType"; "NewTypeDefinition" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session from disk: %A" error
                | Ok () -> ()

                // Direct reconstruction evidence: the disk-started session carries the
                // chain -> name tables re-derived from the CDI occurrence keys, naming
                // both baseline occurrences with the generation-0 derived names.
                let sessionView =
                    match session.TryGetProjectView(snapshotOf projectOptions) with
                    | ValueSome view -> view
                    | ValueNone -> failwith "Expected the disk-started session to be active."

                let reconstructedNames =
                    sessionView.Baseline.EncClosureNames
                    |> Map.toList
                    |> List.collect (fun (_, table) -> table |> Map.toList |> List.map snd)
                    |> Set.ofList

                Assert.False(
                    Map.isEmpty sessionView.Baseline.EncClosureNames,
                    "Disk-started session must reconstruct closure-name tables from the baseline CDI."
                )

                Assert.Contains("transform@hotreload#g0_o0", reconstructedNames)
                Assert.Contains("transform@hotreload#g0_o1", reconstructedNames)

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let moduleType = assembly.GetType("Sample.Closures", throwOnError = true)
                let probe = moduleType.GetMethod("probe", BindingFlags.Public ||| BindingFlags.Static)

                // Baseline: filter [1;2;3] -> map (*2+3) = [5;7;9], sum 21.
                Assert.Equal(21, probe.Invoke(null, [||]) :?> int)

                // The baseline closure classes carry the occurrence-derived names the
                // reconstruction claimed.
                let baselineClosureNames =
                    moduleType.GetNestedTypes(BindingFlags.Public ||| BindingFlags.NonPublic)
                    |> Array.filter (fun t -> t.Name.Contains("@hotreload"))
                    |> Array.map (fun t -> t.Name)
                    |> Set.ofArray

                Assert.Contains("transform@hotreload#g0_o0", baselineClosureNames)
                Assert.Contains("transform@hotreload#g0_o1", baselineClosureNames)

                let applyGeneration gen (source: string) expectedValue =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        Assert.Equal(expectedValue, probe.Invoke(null, [||]) :?> int)
                        delta

                // Generation 1 (the cross-process add): map(+1) [1;2;3] = [2;3;4],
                // filter (>0) keeps all, map (*2+3) = [7;9;11], sum 27.
                let delta1 = applyGeneration 1 closureAdditionUpdatedSource 27

                let baselineTypeDefCount =
                    use peReader = new PEReader(File.OpenRead runtimeDllPath)
                    peReader.GetMetadataReader().GetTableRowCount(TableIndex.TypeDef)

                let readEncLog (metadata: byte[]) =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> metadata)

                    provider.GetMetadataReader().GetEditAndContinueLogEntries()
                    |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
                    |> Seq.toArray

                // The delta must carry a NEW TypeDef row (the generation-suffixed
                // closure class) past the baseline table, with AddField/AddMethod pairs.
                let gen1EncLog = readEncLog delta1.Metadata

                let newTypeDefEntries =
                    gen1EncLog
                    |> Array.filter (fun (token, op) ->
                        token >>> 24 = 0x02
                        && (token &&& 0x00FFFFFF) > baselineTypeDefCount
                        && op = 0)

                Assert.True(
                    newTypeDefEntries.Length >= 1,
                    sprintf "Expected a new TypeDef row in the cross-process generation-1 EncLog; got %A" gen1EncLog)

                // Generation 2: body edit of the lambda ADDED via the disk-started chain
                // - map(+5) [1;2;3] = [6;7;8], filter keeps all, map (*2+3) = [15;17;19],
                // sum 51. Its closure class chained into the baseline, so the edit must
                // be an in-place method update (no further TypeDef rows).
                let delta2 = applyGeneration 2 closureAdditionSecondUpdateSource 51

                let gen2TypeDefAdds =
                    readEncLog delta2.Metadata
                    |> Array.filter (fun (token, _) ->
                        token >>> 24 = 0x02 && (token &&& 0x00FFFFFF) > baselineTypeDefCount + 1)

                Assert.True(
                    Array.isEmpty gen2TypeDefAdds,
                    "Generation 2 of the disk-started chain must update the added closure in place.")

                printfn "[disk-start] SUCCESS: CDI-reconstructed names + cross-process closure addition applied"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``Disk-started session applies a removed lambda and keeps editing survivors`` () =
        // Removal counterpart of the cross-process addition test: the baseline (three
        // lambdas, built by the command-line fsc path) is session-started from disk only;
        // a generation removes the innermost lambda (no new metadata - the baseline
        // closure class just goes unused) and a follow-up generation body-edits a
        // SURVIVING lambda, proving the reconstructed tables re-keyed the shifted
        // survivors correctly across the removal.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-disk-removal", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "ClosureDiskRemoval.fs")
            let dllPath = Path.Combine(projectDir, "ClosureDiskRemoval.dll")
            let runtimeDllPath = Path.Combine(projectDir, "ClosureDiskRemoval.runtime.dll")

            // Baseline: three lambda occurrences - probe = sum (map (*2+3) (filter (>0)
            // (map (+1) [1;2;3]))) = sum [7;9;11] = 27.
            let baselineSource = closureAdditionUpdatedSource

            // Generation 1: the innermost map(+1) lambda is REMOVED -
            // sum (map (*2+3) (filter (>0) [1;2;3])) = sum [5;7;9] = 21.
            let removalSource = closureAdditionBaselineSource

            // Generation 2: body edit of the surviving map lambda (*4 instead of *2) -
            // sum (map (*4+3) [1;2;3]) = sum [7;11;15] = 33.
            let survivorEditSource =
                """
module Sample.Closures

let transform (input: int list) =
    List.map (fun x -> x * 4 + List.length input) (List.filter (fun x -> x > 0) input)

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

            try
                File.WriteAllText(fsPath, baselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                // This baseline represents a fresh compiler process. Previous fixtures can leave a capture session.
                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()
                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // Process boundary: disk artifacts only from here on.
                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session from disk: %A" error
                | Ok () -> ()

                // The disk-started session reconstructed tables for all THREE baseline
                // occurrences.
                let sessionView =
                    match session.TryGetProjectView(snapshotOf projectOptions) with
                    | ValueSome view -> view
                    | ValueNone -> failwith "Expected the disk-started session to be active."

                let reconstructedNames =
                    sessionView.Baseline.EncClosureNames
                    |> Map.toList
                    |> List.collect (fun (_, table) -> table |> Map.toList |> List.map snd)
                    |> List.filter (fun name -> name.StartsWith("transform@", StringComparison.Ordinal))

                Assert.Equal(3, reconstructedNames.Length)

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let moduleType = assembly.GetType("Sample.Closures", throwOnError = true)
                let probe = moduleType.GetMethod("probe", BindingFlags.Public ||| BindingFlags.Static)

                Assert.Equal(27, probe.Invoke(null, [||]) :?> int)

                let applyGeneration gen (source: string) expectedValue =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        Assert.Equal(expectedValue, probe.Invoke(null, [||]) :?> int)
                        delta

                // Generation 1: removal - no new TypeDef rows may appear (the removed
                // lambda's baseline closure class simply goes unused).
                let delta1 = applyGeneration 1 removalSource 21

                let baselineTypeDefCount =
                    use peReader = new PEReader(File.OpenRead runtimeDllPath)
                    peReader.GetMetadataReader().GetTableRowCount(TableIndex.TypeDef)

                let typeDefAdds (metadata: byte[]) =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> metadata)

                    provider.GetMetadataReader().GetEditAndContinueLogEntries()
                    |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle)
                    |> Seq.filter (fun token -> token >>> 24 = 0x02 && (token &&& 0x00FFFFFF) > baselineTypeDefCount)
                    |> Seq.toArray

                Assert.Empty(typeDefAdds delta1.Metadata)

                // Generation 2: the surviving map lambda's body edit stays an in-place
                // update across the removal-induced occurrence re-keying.
                let delta2 = applyGeneration 2 survivorEditSource 33
                Assert.Empty(typeDefAdds delta2.Metadata)

                printfn "[disk-removal] SUCCESS: cross-process lambda removal + survivor edit applied"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``In-process and disk-started sessions reconstruct identical closure-name tables`` () =
        // The determinism property: closure names are a pure function of occurrence
        // identity, so the tables an in-process capture session carries (derived during
        // the emitting compile, validated against the stamp -> name recording) and the
        // tables a DISK-started session reconstructs from the CDI occurrence keys must
        // be identical, token for token and chain for chain - including nested
        // occurrence chains (depth 2). No runtime apply is needed; the equality of the
        // session tables IS the property.
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                keepAllBackgroundResolutions = false,
                keepAllBackgroundSymbolUses = false,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                enablePartialTypeChecking = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-name-determinism", System.Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(projectDir) |> ignore
        let fsPath = Path.Combine(projectDir, "ClosureNameDeterminism.fs")
        let dllPath = Path.Combine(projectDir, "ClosureNameDeterminism.dll")

        // Two top-level occurrences plus a NESTED one (a closure formed inside the map
        // lambda's body, capturing its parameter), so the pin covers the chain-rendered
        // name format ({base}@hotreload#g0_o{c0}_{c1}).
        let source =
            """
module Sample.Determinism

let transform (input: int list) =
    List.concat (List.map (fun x -> List.map (fun y -> y + x) input) (List.filter (fun x -> x > 0) input))

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

        try
            File.WriteAllText(fsPath, source)

            let projectOptions, _ =
                checker.GetProjectOptionsFromScript(
                    fsPath,
                    SourceText.ofString source,
                    assumeDotNetFramework = false,
                    useSdkRefs = true,
                    useFsiAuxLib = false
                )
                |> Async.RunSynchronouslyImmediate

            let projectOptions =
                { projectOptions with
                    SourceFiles = [| fsPath |]
                    OtherOptions =
                        projectOptions.OtherOptions
                        |> Array.append
                            [| "--target:library"
                               "--langversion:preview"
                               "--optimize-"
                               "--debug:portable"
                               "--deterministic"
                               "--test:HotReloadDeltas"
                               $"--out:{dllPath}" |] }

            // An unrelated capture with the same method name must not seed this output's closure names.
            let unrelatedPath = Path.Combine(projectDir, "Unrelated.fs")
            let unrelatedOutputPath = Path.Combine(projectDir, "Unrelated.dll")
            File.WriteAllText(unrelatedPath, "module Unrelated\nlet transform (input: int list) = List.map (fun x -> x + 1) input\n")
            let unrelatedOptions =
                projectOptions.OtherOptions
                |> Array.map (fun option ->
                    if option.StartsWith("--out:", StringComparison.Ordinal) then
                        $"--out:{unrelatedOutputPath}"
                    else
                        option)
            let unrelatedDiagnostics, _ =
                checker.Compile(Array.concat [ [| "fsc.exe" |]; unrelatedOptions; [| unrelatedPath |] ])
                |> Async.RunSynchronouslyImmediate
            Assert.DoesNotContain(unrelatedDiagnostics, fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error)

            checker.InvalidateAll()
            let compileDiagnostics, _ =
                checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                |> Async.RunSynchronouslyImmediate

            let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
            if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

            // Tables of the IN-PROCESS capture session created by the flag-on compile.
            let inProcessTables =
                match FSharpEditAndContinueLanguageService.Instance.TryGetSession() with
                | ValueSome session -> session.Baseline.EncClosureNames
                | ValueNone -> failwith "Expected the flag-on compile to start an in-process capture session."

            Assert.False(Map.isEmpty inProcessTables, "In-process capture must carry closure-name tables.")

            // Process boundary, then tables of the DISK-started session for the same
            // output assembly.
            FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start hot reload session from disk: %A" error
            | Ok () -> ()

            let diskStartedTables =
                match session.TryGetProjectView(snapshotOf projectOptions) with
                | ValueSome view -> view.Baseline.EncClosureNames
                | ValueNone -> failwith "Expected the disk-started session to be active."

            Assert.Equal<Map<int, Map<int list, string>>>(inProcessTables, diskStartedTables)

            // The pin must actually cover nested chains: at least one table entry is
            // keyed by a depth-2 occurrence chain and renders both ordinals.
            let nestedEntries =
                diskStartedTables
                |> Map.toList
                |> List.collect (fun (_, table) -> table |> Map.toList)
                |> List.filter (fun (chain, _) -> List.length chain = 2)

            Assert.False(List.isEmpty nestedEntries, "Expected a depth-2 occurrence chain in the reconstructed tables.")

            for chain, name in nestedEntries do
                Assert.Contains($"""@hotreload#g0_o{chain |> List.map string |> String.concat "_"}""", name)
        finally
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``ApplyUpdate succeeds for removed lambda leaving baseline closure unused`` () =
        // Removed-only lambda sets need no new metadata (C# parity: the deleted lambda's
        // closure class just becomes unreachable). The delta is a plain set of method
        // updates - no TypeDef/Field rows - and applies cleanly.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-removed-lambda", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "ClosureRemoval.fs")
            let dllPath = Path.Combine(projectDir, "ClosureRemoval.dll")
            let runtimeDllPath = Path.Combine(projectDir, "ClosureRemoval.runtime.dll")

            try
                // Baseline: the THREE-lambda shape; the update removes the innermost map.
                File.WriteAllText(fsPath, closureAdditionUpdatedSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString closureAdditionUpdatedSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // Removed-only edits need no capabilities beyond baseline.
                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let moduleType = assembly.GetType("Sample.Closures", throwOnError = true)
                let probe = moduleType.GetMethod("probe", BindingFlags.Public ||| BindingFlags.Static)

                // Baseline (3 lambdas): map(+1) -> filter -> map(*2+3) over [1;2;3] = 27.
                Assert.Equal(27, probe.Invoke(null, [||]) :?> int)

                File.WriteAllText(fsPath, closureAdditionBaselineSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let compileDiagnostics2, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors2 = compileDiagnostics2 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors2.Length > 0 then failwithf "Update compilation failed: %A" (errors2 |> Array.map (fun d -> d.Message))

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "EmitDelta failed: %A" error
                | Ok delta ->
                    // The runtime is about to apply this update; commit immediately, matching
                    // the retired checker surface's auto-commit semantics.
                    session.Commit()
                    // No new types: the removed lambda's baseline closure class stays, unused.
                    let encLog =
                        use provider =
                            MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> delta.Metadata)

                        provider.GetMetadataReader().GetEditAndContinueLogEntries()
                        |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
                        |> Seq.toArray

                    let typeDefEntries = encLog |> Array.filter (fun (token, _) -> token >>> 24 = 0x02)

                    Assert.True(
                        Array.isEmpty typeDefEntries,
                        sprintf "Removed-lambda delta must not touch the TypeDef table; got %A" encLog)

                    let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                    MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                    // 2 lambdas: filter -> map(*2+3) over [1;2;3] = 21.
                    Assert.Equal(21, probe.Invoke(null, [||]) :?> int)
                    printfn "[removed-lambda] SUCCESS: lambda removal applied as plain body update"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    // -----------------------------------------------------------------------------
    // Added instance fields on existing classes
    // -----------------------------------------------------------------------------

    let private instanceFieldBaselineSource =
        """
module Sample.Fields

type Counter() =
    member _.Snapshot() = -1
"""

    // Generation 1: `let mutable` field — initializer folds into the primary ctor,
    // and Snapshot's body update reads the new field.
    let private instanceFieldUpdatedSource =
        """
module Sample.Fields

type Counter() =
    let mutable total = 41
    member _.Snapshot() = total
"""

    // Generation 2: a SECOND field; gen-1's field token must resolve from the chained
    // baseline so only the new field row is appended.
    let private instanceFieldSecondUpdateSource =
        """
module Sample.Fields

type Counter() =
    let mutable total = 41
    let mutable extra = 7
    member _.Snapshot() = total + extra * 1000
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for added instance field`` () =
        // Adding `let mutable total = 41` to a class appends an instance Field
        // row ((TypeDef, AddField) + (Field, Default), the recorded C# field_add template)
        // paired with the primary-constructor body update that runs the initializer.
        // Runtime semantics match C# EnC: EXISTING instances read default(T) for the new
        // field; newly constructed instances run the updated ctor and see the initializer.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-instancefield", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "InstanceFieldLibrary.dll")
            let runtimeDllPath = Path.Combine(projectDir, "InstanceFieldLibrary.runtime.dll")

            try
                File.WriteAllText(fsPath, instanceFieldBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString instanceFieldBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                let capabilities =
                    [ "Baseline"; "AddMethodToExistingType"; "AddInstanceFieldToExistingType" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let counterType = assembly.GetType("Sample.Fields+Counter", throwOnError = true)
                let snapshot (instance: obj) =
                    counterType.GetMethod("Snapshot", BindingFlags.Public ||| BindingFlags.Instance).Invoke(instance, [||]) :?> int

                // Instance constructed BEFORE the update: must keep working afterwards
                // with the new field zeroed.
                let preUpdateInstance = Activator.CreateInstance(counterType)
                Assert.Equal(-1, snapshot preUpdateInstance)

                let baselineFieldRowCount, baselineTypeDefRowCount =
                    use peReader = new PEReader(File.OpenRead runtimeDllPath)
                    let reader = peReader.GetMetadataReader()
                    reader.GetTableRowCount(TableIndex.Field), reader.GetTableRowCount(TableIndex.TypeDef)

                let applyGeneration gen (source: string) =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        printfn "[instancefield] Gen %d: metadata=%d IL=%d PDB=%d" gen delta.Metadata.Length delta.IL.Length pdbBytes.Length

                        try
                            MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        with :? InvalidOperationException as ex ->
                            failwithf "Gen %d ApplyUpdate failed (delta rejected): %s" gen ex.Message

                        delta

                // ---------------- Generation 1 ----------------
                let delta1 = applyGeneration 1 instanceFieldUpdatedSource

                // EncLog pattern parity with the recorded C# field_add template:
                // (TypeDef, AddField=2) immediately followed by the new Field row.
                let encLog1 =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> delta1.Metadata)

                    provider.GetMetadataReader().GetEditAndContinueLogEntries()
                    |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
                    |> Seq.toArray

                let addFieldIndex =
                    encLog1
                    |> Array.tryFindIndex (fun (token, op) -> token >>> 24 = 0x02 && op = 2)

                match addFieldIndex with
                | None -> failwithf "Expected (TypeDef, AddField) pair in gen-1 EncLog; got %A" encLog1
                | Some index ->
                    let fieldToken, fieldOp = encLog1.[index + 1]
                    Assert.Equal(0x04, fieldToken >>> 24)
                    Assert.Equal(baselineFieldRowCount + 1, fieldToken &&& 0x00FFFFFF)
                    Assert.Equal(0, fieldOp)

                // No new TypeDef rows: the field lands on the existing class.
                let newTypeDefRows =
                    encLog1
                    |> Array.filter (fun (token, _) ->
                        token >>> 24 = 0x02 && (token &&& 0x00FFFFFF) > baselineTypeDefRowCount)

                Assert.True(Array.isEmpty newTypeDefRows, sprintf "Expected no new TypeDef rows; got %A" encLog1)

                // The pre-update instance never ran the new initializer: zeroed field (C#
                // EnC semantics), updated body reads 0.
                Assert.Equal(0, snapshot preUpdateInstance)

                // A new instance runs the UPDATED constructor and sees the initializer.
                let postUpdateInstance = Activator.CreateInstance(counterType)
                Assert.Equal(41, snapshot postUpdateInstance)

                // The added field is real instance state: writable via reflection.
                let totalField = counterType.GetField("total", BindingFlags.NonPublic ||| BindingFlags.Instance)
                Assert.True(not (isNull totalField), "Added field 'total' not found via reflection after ApplyUpdate.")
                totalField.SetValue(postUpdateInstance, 5)
                Assert.Equal(5, snapshot postUpdateInstance)
                printfn "[instancefield] SUCCESS gen 1: zeroed existing instance, initialized new instance"

                // ---------------- Generation 2 ----------------
                let _delta2 = applyGeneration 2 instanceFieldSecondUpdateSource

                // Gen-1 instance state survives; the gen-2 field reads default(int).
                Assert.Equal(5, snapshot postUpdateInstance)

                // A fresh instance runs the gen-2 constructor: 41 + 7 * 1000.
                let gen2Instance = Activator.CreateInstance(counterType)
                Assert.Equal(7041, snapshot gen2Instance)
                printfn "[instancefield] SUCCESS gen 2: chained second instance field"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    let private defaultValueFieldBaselineSource =
        """
module Sample.Slots

type Holder() =
    member this.Read() = -1
"""

    // Generation 1: [<DefaultValue>] val mutable — no constructor pairing needed and no
    // method-body change at all: the delta is just the appended Field row.
    let private defaultValueFieldUpdatedSource =
        """
module Sample.Slots

type Holder() =
    [<DefaultValue>] val mutable Slot: int
    member this.Read() = -1
"""

    // Generation 2: a body update reads the field added in generation 1.
    let private defaultValueFieldSecondUpdateSource =
        """
module Sample.Slots

type Holder() =
    [<DefaultValue>] val mutable Slot: int
    member this.Read() = this.Slot
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for added DefaultValue field without method updates`` () =
        // A [<DefaultValue>] val mutable field needs no initializer pairing —
        // the generation-1 delta carries ONLY the appended Field row (no method updates),
        // exercising the TypeDefinition-edit-only path through the delta builder.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-defaultvaluefield", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "DefaultValueFieldLibrary.dll")
            let runtimeDllPath = Path.Combine(projectDir, "DefaultValueFieldLibrary.runtime.dll")

            try
                File.WriteAllText(fsPath, defaultValueFieldBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString defaultValueFieldBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                let capabilities = [ "Baseline"; "AddInstanceFieldToExistingType" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let holderType = assembly.GetType("Sample.Slots+Holder", throwOnError = true)
                let read (instance: obj) =
                    holderType.GetMethod("Read", BindingFlags.Public ||| BindingFlags.Instance).Invoke(instance, [||]) :?> int

                let instance = Activator.CreateInstance(holderType)
                Assert.Equal(-1, read instance)

                let applyGeneration gen (source: string) =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty

                        match Environment.GetEnvironmentVariable("FSHARP_HOTRELOAD_DUMP_DIR") with
                        | null | "" -> ()
                        | dumpDir ->
                            Directory.CreateDirectory(dumpDir) |> ignore
                            File.Copy(runtimeDllPath, Path.Combine(dumpDir, "baseline.dll"), true)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dmeta"), delta.Metadata)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dil"), delta.IL)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dpdb"), pdbBytes)

                        try
                            MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        with :? InvalidOperationException as ex ->
                            failwithf "Gen %d ApplyUpdate failed (delta rejected): %s" gen ex.Message

                        delta

                // Generation 1: field-only delta.
                let delta1 = applyGeneration 1 defaultValueFieldUpdatedSource

                let encLog1 =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> delta1.Metadata)

                    provider.GetMetadataReader().GetEditAndContinueLogEntries()
                    |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
                    |> Seq.toArray

                Assert.Contains(encLog1, fun (token, op) -> token >>> 24 = 0x02 && op = 2)
                Assert.Contains(encLog1, fun (token, op) -> token >>> 24 = 0x04 && op = 0)

                let methodUpdates = encLog1 |> Array.filter (fun (token, _) -> token >>> 24 = 0x06)
                Assert.True(Array.isEmpty methodUpdates, sprintf "Expected a field-only delta; got %A" encLog1)

                // The live instance gained the field (zeroed), readable and writable via
                // reflection.
                let slotField = holderType.GetField("Slot", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull slotField), "Added field 'Slot' not found via reflection after ApplyUpdate.")
                Assert.Equal(0, slotField.GetValue(instance) :?> int)
                slotField.SetValue(instance, 9)
                Assert.Equal(9, slotField.GetValue(instance) :?> int)

                // Generation 2: a body update reads the gen-1 field on the SAME instance.
                applyGeneration 2 defaultValueFieldSecondUpdateSource |> ignore
                Assert.Equal(9, read instance)
                printfn "[defaultvaluefield] SUCCESS: field-only delta applied, state visible to gen-2 body"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    // -----------------------------------------------------------------------------
    // Added properties and events on existing classes
    // -----------------------------------------------------------------------------

    /// Shared scaffold for the member-addition runtime tests: compiles the baseline with
    /// --test:HotReloadDeltas, starts a session with the given runtime capabilities,
    /// loads the runtime copy, and hands the test an applyGeneration function that
    /// compiles updated source, emits the delta, applies it, and returns the delta.
    let private runMemberAdditionScenario
        (projectPrefix: string)
        (assemblyName: string)
        (capabilities: string list)
        (baselineSource: string)
        (action: Assembly -> (int -> string -> CodeAnalysis.FSharpHotReloadDelta) -> unit)
        =
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), projectPrefix, System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, assemblyName + ".dll")
            let runtimeDllPath = Path.Combine(projectDir, assemblyName + ".runtime.dll")

            try
                File.WriteAllText(fsPath, baselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()
                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)

                let applyGeneration gen (source: string) =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let updatedOptions =
                        { projectOptions with
                            OtherOptions =
                                projectOptions.OtherOptions
                                |> Array.filter (fun opt ->
                                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        printfn "[%s] Gen %d: metadata=%d IL=%d PDB=%d" projectPrefix gen delta.Metadata.Length delta.IL.Length pdbBytes.Length

                        match Environment.GetEnvironmentVariable("FSHARP_HOTRELOAD_DUMP_DIR") with
                        | null | "" -> ()
                        | dumpDir ->
                            Directory.CreateDirectory(dumpDir) |> ignore
                            File.Copy(runtimeDllPath, Path.Combine(dumpDir, "baseline.dll"), true)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dmeta"), delta.Metadata)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dil"), delta.IL)
                            File.WriteAllBytes(Path.Combine(dumpDir, $"gen{gen}.dpdb"), pdbBytes)

                        try
                            MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        with :? InvalidOperationException as ex ->
                            failwithf "Gen %d ApplyUpdate failed (delta rejected): %s" gen ex.Message

                        delta

                action assembly applyGeneration
            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    let private readDeltaEncLog (metadata: byte[]) =
        use provider =
            MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> metadata)

        provider.GetMetadataReader().GetEditAndContinueLogEntries()
        |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
        |> Seq.toArray

    /// Asserts the EncLog contains an (Add* parent, op) entry immediately followed by a
    /// Default entry for the added member row in the given table.
    let private assertAddPair (encLog: (int * int)[]) (parentTable: int) (operation: int) (memberTable: int) =
        let index =
            encLog
            |> Array.tryFindIndex (fun (token, op) -> token >>> 24 = parentTable && op = operation)

        match index with
        | None -> failwithf "Expected (table 0x%02X, op %d) EncLog entry; got %A" parentTable operation encLog
        | Some i ->
            let token, op = encLog.[i + 1]
            Assert.Equal(memberTable, token >>> 24)
            Assert.Equal(0, op)

    [<Fact>]
    let ``ApplyUpdate succeeds for added properties`` () =
        // Generation 1 adds a getter-only property; generation 2 adds a
        // getter+setter property over the same state. Mirrors the recorded C# prop_add
        // EncLog template: (TypeDef, AddMethod)+(MethodDef, Default) per accessor,
        // (PropertyMap, AddProperty)+(Property, Default), MethodSemantics rows binding
        // the accessors. The PropertyMap row is NEW in generation 1 (the baseline class
        // has no properties) and reused from the chained baseline in generation 2.
        let baselineSource =
            """
module Sample.Props

type Widget() =
    let mutable state = 1
    member _.State() = state
"""

        let gen1Source =
            """
module Sample.Props

type Widget() =
    let mutable state = 1
    member _.State() = state
    member _.Doubled = state * 2
"""

        let gen2Source =
            """
module Sample.Props

type Widget() =
    let mutable state = 1
    member _.State() = state
    member _.Doubled = state * 2
    member _.Current
        with get () = state
        and set value = state <- value
"""

        runMemberAdditionScenario
            "fsharp-hotreload-propadd"
            "PropertyAddLibrary"
            [ "Baseline"; "AddMethodToExistingType" ]
            baselineSource
            (fun assembly applyGeneration ->
                let widgetType = assembly.GetType("Sample.Props+Widget", throwOnError = true)
                let instance = Activator.CreateInstance(widgetType)
                let state () =
                    widgetType.GetMethod("State", BindingFlags.Public ||| BindingFlags.Instance).Invoke(instance, [||]) :?> int

                Assert.Equal(1, state ())

                // ---------------- Generation 1: getter-only property ----------------
                let delta1 = applyGeneration 1 gen1Source
                let encLog1 = readDeltaEncLog delta1.Metadata

                // AddMethod pair for the getter, AddProperty pair for the Property row,
                // and MethodSemantics binding (recorded C# template shape).
                assertAddPair encLog1 0x02 1 0x06 // (TypeDef, AddMethod) + MethodDef
                assertAddPair encLog1 0x15 4 0x17 // (PropertyMap, AddProperty) + Property
                Assert.Contains(encLog1, fun (token, op) -> token >>> 24 = 0x18 && op = 0) // MethodSemantics

                // The baseline class had no properties: the NEW PropertyMap row is logged
                // as a plain Default entry BEFORE the AddProperty entry referencing it.
                let mapRowIndex = encLog1 |> Array.findIndex (fun (token, op) -> token >>> 24 = 0x15 && op = 0)
                let addPropertyIndex = encLog1 |> Array.findIndex (fun (token, op) -> token >>> 24 = 0x15 && op = 4)
                Assert.True(mapRowIndex < addPropertyIndex, sprintf "PropertyMap row must precede AddProperty; got %A" encLog1)

                // The added property is reachable through ordinary reflection on the LIVE
                // instance: MethodSemantics rows wired the getter.
                let doubled = widgetType.GetProperty("Doubled", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull doubled), "Added property 'Doubled' not found after ApplyUpdate.")
                Assert.True(doubled.CanRead && not doubled.CanWrite, "Expected a getter-only property.")
                Assert.Equal(2, doubled.GetValue(instance) :?> int)
                printfn "[propadd] SUCCESS gen 1: getter-only property readable via reflection"

                // ---------------- Generation 2: getter+setter property ----------------
                let delta2 = applyGeneration 2 gen2Source
                let encLog2 = readDeltaEncLog delta2.Metadata

                // The PropertyMap row added in generation 1 chained into the baseline: the
                // AddProperty parent reuses it, no NEW PropertyMap row may be emitted.
                assertAddPair encLog2 0x15 4 0x17
                Assert.DoesNotContain(encLog2, fun (token, op) -> token >>> 24 = 0x15 && op = 0)

                let current = widgetType.GetProperty("Current", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull current), "Added property 'Current' not found after generation 2.")
                Assert.True(current.CanRead && current.CanWrite, "Expected a readable+writable property.")
                Assert.Equal(1, current.GetValue(instance) :?> int)
                current.SetValue(instance, 21)
                Assert.Equal(21, state ())
                Assert.Equal(42, doubled.GetValue(instance) :?> int)
                printfn "[propadd] SUCCESS gen 2: getter+setter property writable via reflection")

    [<Fact>]
    let ``ApplyUpdate succeeds for added auto-property`` () =
        // Property additions composing with the field machinery: `member val` lowers to a
        // backing instance field (initialized in the primary ctor) plus get_/set_
        // accessors plus the Property row - the full recorded C# prop_add template
        // (AddField pair + two AddMethod pairs + AddProperty pair + MethodSemantics).
        // C# EnC semantics: existing instances read default(T) through the added
        // property; new instances run the updated ctor and see the initializer.
        let baselineSource =
            """
module Sample.AutoProps

type Gadget() =
    member _.Probe() = 0
"""

        let gen1Source =
            """
module Sample.AutoProps

type Gadget() =
    member _.Probe() = 0
    member val Slot = 41 with get, set
"""

        runMemberAdditionScenario
            "fsharp-hotreload-autoprop"
            "AutoPropertyAddLibrary"
            [ "Baseline"; "AddMethodToExistingType"; "AddInstanceFieldToExistingType" ]
            baselineSource
            (fun assembly applyGeneration ->
                let gadgetType = assembly.GetType("Sample.AutoProps+Gadget", throwOnError = true)
                let preUpdateInstance = Activator.CreateInstance(gadgetType)

                let delta1 = applyGeneration 1 gen1Source
                let encLog1 = readDeltaEncLog delta1.Metadata

                // Full template: backing field + both accessors + property + semantics.
                assertAddPair encLog1 0x02 2 0x04 // (TypeDef, AddField) + Field
                assertAddPair encLog1 0x02 1 0x06 // (TypeDef, AddMethod) + MethodDef
                assertAddPair encLog1 0x15 4 0x17 // (PropertyMap, AddProperty) + Property

                let addMethodPairs = encLog1 |> Array.filter (fun (token, op) -> token >>> 24 = 0x02 && op = 1)
                Assert.Equal(2, addMethodPairs.Length)

                let semanticsRows = encLog1 |> Array.filter (fun (token, op) -> token >>> 24 = 0x18 && op = 0)
                Assert.Equal(2, semanticsRows.Length)

                let slot = gadgetType.GetProperty("Slot", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull slot), "Added auto-property 'Slot' not found after ApplyUpdate.")

                // Existing instance: zeroed backing field (its ctor never ran the
                // initializer) - C# EnC semantics.
                Assert.Equal(0, slot.GetValue(preUpdateInstance) :?> int)

                // New instance: the updated ctor runs the initializer.
                let postUpdateInstance = Activator.CreateInstance(gadgetType)
                Assert.Equal(41, slot.GetValue(postUpdateInstance) :?> int)

                // The property is real instance state, writable through the setter.
                slot.SetValue(preUpdateInstance, 9)
                Assert.Equal(9, slot.GetValue(preUpdateInstance) :?> int)
                Assert.Equal(41, slot.GetValue(postUpdateInstance) :?> int)
                printfn "[autoprop] SUCCESS: zeroed existing instance, initialized new instance, writable property")

    [<Fact>]
    let ``ApplyUpdate succeeds for added CLIEvent`` () =
        // A [<CLIEvent>] member lowers to a backing Event<_,_> instance field
        // (initialized in the primary ctor) plus add_/remove_ accessors plus the Event
        // row; MethodSemantics rows bind the adder/remover and the EventMap row parents
        // the AddEvent entry.
        let baselineSource =
            """
module Sample.Events

open System

type Notifier() =
    let existing = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member _.Existing = existing.Publish
    member _.TriggerExisting() = existing.Trigger(null, EventArgs.Empty)
"""

        let gen1Source =
            """
module Sample.Events

open System

type Notifier() =
    let existing = Event<EventHandler, EventArgs>()
    let added = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member _.Existing = existing.Publish
    member _.TriggerExisting() = existing.Trigger(null, EventArgs.Empty)
    [<CLIEvent>]
    member _.Added = added.Publish
    member _.TriggerAdded() = added.Trigger(null, EventArgs.Empty)
"""

        runMemberAdditionScenario
            "fsharp-hotreload-clievent"
            "CliEventAddLibrary"
            [ "Baseline"; "AddMethodToExistingType"; "AddInstanceFieldToExistingType" ]
            baselineSource
            (fun assembly applyGeneration ->
                let notifierType = assembly.GetType("Sample.Events+Notifier", throwOnError = true)

                let delta1 = applyGeneration 1 gen1Source
                let encLog1 = readDeltaEncLog delta1.Metadata

                // Backing field + accessor methods + Event row + semantics.
                assertAddPair encLog1 0x02 2 0x04 // (TypeDef, AddField) + Field
                assertAddPair encLog1 0x02 1 0x06 // (TypeDef, AddMethod) + MethodDef
                assertAddPair encLog1 0x12 5 0x14 // (EventMap, AddEvent) + Event

                let semanticsRows = encLog1 |> Array.filter (fun (token, op) -> token >>> 24 = 0x18 && op = 0)
                Assert.Equal(2, semanticsRows.Length)

                // New instance: ctor initializes the added backing field; the event is
                // subscribable through ordinary reflection and the trigger fires it.
                let instance = Activator.CreateInstance(notifierType)
                let addedEvent = notifierType.GetEvent("Added", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull addedEvent), "Added event 'Added' not found after ApplyUpdate.")

                let mutable fired = 0
                let handler = EventHandler(fun _ _ -> fired <- fired + 1)
                addedEvent.AddEventHandler(instance, handler)

                notifierType.GetMethod("TriggerAdded", BindingFlags.Public ||| BindingFlags.Instance).Invoke(instance, [||])
                |> ignore

                Assert.Equal(1, fired)

                addedEvent.RemoveEventHandler(instance, handler)
                notifierType.GetMethod("TriggerAdded", BindingFlags.Public ||| BindingFlags.Instance).Invoke(instance, [||])
                |> ignore

                Assert.Equal(1, fired)
                printfn "[clievent] SUCCESS: added CLIEvent subscribable and firing via reflection")

    [<Fact>]
    let ``ApplyUpdate succeeds for mixed member additions across generations`` () =
        // Coverage consolidation: a three-generation chain mixing the member-addition
        // machineries. Gen 1 adds a method, gen 2 adds an instance field plus a method
        // reading it, gen 3 adds an auto-property (field + accessors + property row).
        // Every generation must chain through the updated baseline (earlier added rows
        // resolve in place) and live instance state must survive each apply.
        let baselineSource =
            """
module Sample.Mixed

type Hub() =
    member _.Version() = 0
"""

        let gen1Source =
            """
module Sample.Mixed

type Hub() =
    member _.Version() = 1
    member _.Extra() = 10
"""

        let gen2Source =
            """
module Sample.Mixed

type Hub() =
    let mutable tally = 5
    member _.Version() = 2
    member _.Extra() = 10
    member _.Tally() = tally
    member _.Bump() = tally <- tally + 1
"""

        let gen3Source =
            """
module Sample.Mixed

type Hub() =
    let mutable tally = 5
    member _.Version() = 3
    member _.Extra() = 10
    member _.Tally() = tally
    member _.Bump() = tally <- tally + 1
    member val Slot = 7 with get, set
"""

        runMemberAdditionScenario
            "fsharp-hotreload-mixedadd"
            "MixedAdditionLibrary"
            [ "Baseline"; "AddMethodToExistingType"; "AddInstanceFieldToExistingType" ]
            baselineSource
            (fun assembly applyGeneration ->
                let hubType = assembly.GetType("Sample.Mixed+Hub", throwOnError = true)
                let invoke (instance: obj) name =
                    hubType.GetMethod(name, BindingFlags.Public ||| BindingFlags.Instance).Invoke(instance, [||])

                let instance = Activator.CreateInstance(hubType)
                Assert.Equal(0, invoke instance "Version" :?> int)

                // ---------------- Generation 1: method addition ----------------
                let delta1 = applyGeneration 1 gen1Source
                let encLog1 = readDeltaEncLog delta1.Metadata
                assertAddPair encLog1 0x02 1 0x06 // (TypeDef, AddMethod) + MethodDef

                Assert.Equal(1, invoke instance "Version" :?> int)
                Assert.Equal(10, invoke instance "Extra" :?> int)

                // ---------------- Generation 2: field + methods ----------------
                let delta2 = applyGeneration 2 gen2Source
                let encLog2 = readDeltaEncLog delta2.Metadata
                assertAddPair encLog2 0x02 2 0x04 // (TypeDef, AddField) + Field
                assertAddPair encLog2 0x02 1 0x06 // (TypeDef, AddMethod) + MethodDef

                Assert.Equal(2, invoke instance "Version" :?> int)
                Assert.Equal(10, invoke instance "Extra" :?> int)

                // The pre-gen2 instance reads the zeroed field; bumps mutate real state.
                Assert.Equal(0, invoke instance "Tally" :?> int)
                invoke instance "Bump" |> ignore
                invoke instance "Bump" |> ignore
                Assert.Equal(2, invoke instance "Tally" :?> int)

                // A fresh instance runs the gen-2 ctor.
                let gen2Instance = Activator.CreateInstance(hubType)
                Assert.Equal(5, invoke gen2Instance "Tally" :?> int)

                // ---------------- Generation 3: auto-property ----------------
                let delta3 = applyGeneration 3 gen3Source
                let encLog3 = readDeltaEncLog delta3.Metadata
                assertAddPair encLog3 0x02 2 0x04 // backing field
                assertAddPair encLog3 0x02 1 0x06 // accessors
                assertAddPair encLog3 0x15 4 0x17 // (PropertyMap, AddProperty) + Property
                Assert.Contains(encLog3, fun (token, op) -> token >>> 24 = 0x18 && op = 0)

                Assert.Equal(3, invoke instance "Version" :?> int)

                // State added in gen 2 survives the gen-3 apply on both instances.
                Assert.Equal(2, invoke instance "Tally" :?> int)
                Assert.Equal(5, invoke gen2Instance "Tally" :?> int)

                let slot = hubType.GetProperty("Slot", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull slot), "Added auto-property 'Slot' not found after generation 3.")
                Assert.Equal(0, slot.GetValue(instance) :?> int)

                let gen3Instance = Activator.CreateInstance(hubType)
                Assert.Equal(5, invoke gen3Instance "Tally" :?> int)
                Assert.Equal(7, slot.GetValue(gen3Instance) :?> int)
                slot.SetValue(gen3Instance, 11)
                Assert.Equal(11, slot.GetValue(gen3Instance) :?> int)
                printfn "[mixedadd] SUCCESS: method/field/property additions chained across three generations")

    // ------------------------------------------------------------------------------
    // Fresh-vs-baseline Property/Event row coordinates (sibling of the MethodDef
    // coordinate fix): a property ADDED by an earlier generation chains PAST the
    // baseline Property table, while every later fresh compile lays its row out at
    // the natural source position - BEFORE the rows of types declared later in the
    // file. The generation-2 accessor edit re-registers the chained Property row, and
    // its snapshot must read the FRESH compile's row, not index the fresh reader with
    // the chained baseline row id (which lands on the displaced neighbour). The
    // corrupt read was LATENT - both delta writers emit Property/Event rows only for
    // added members, so an accessor body edit produces a MethodDef-only update
    // (Roslyn parity) - this test pins both the coordinate rule and the row-drop.
    [<Fact>]
    let ``Added property survives an accessor edit when a later type displaces its fresh row`` () =
        let baselineSource =
            """
module Sample.DisplacedProps

type Widget() =
    let mutable state = 1
    member _.State() = state

type Anchor() =
    member _.Tag = "anchor"
"""

        // Generation 1 adds a getter-only property to Widget (declared FIRST): the
        // fresh Property table reads [Widget.Doubled; Anchor.Tag] while the chained
        // delta row for Doubled is row 2 (past the baseline's single Anchor.Tag row).
        let gen1Source =
            """
module Sample.DisplacedProps

type Widget() =
    let mutable state = 1
    member _.State() = state
    member _.Doubled = state * 2

type Anchor() =
    member _.Tag = "anchor"
"""

        // Generation 2 edits the added property's getter body only.
        let gen2Source =
            """
module Sample.DisplacedProps

type Widget() =
    let mutable state = 1
    member _.State() = state
    member _.Doubled = state * 3

type Anchor() =
    member _.Tag = "anchor"
"""

        runMemberAdditionScenario
            "fsharp-hotreload-propdisplaced"
            "PropertyDisplacedLibrary"
            [ "Baseline"; "AddMethodToExistingType" ]
            baselineSource
            (fun assembly applyGeneration ->
                let widgetType = assembly.GetType("Sample.DisplacedProps+Widget", throwOnError = true)
                let anchorType = assembly.GetType("Sample.DisplacedProps+Anchor", throwOnError = true)
                let instance = Activator.CreateInstance(widgetType)

                // ---------------- Generation 1: property addition ----------------
                let delta1 = applyGeneration 1 gen1Source
                let encLog1 = readDeltaEncLog delta1.Metadata
                assertAddPair encLog1 0x15 4 0x17 // (PropertyMap, AddProperty) + Property

                let doubled = widgetType.GetProperty("Doubled", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull doubled), "Added property 'Doubled' not found after generation 1.")
                Assert.Equal(2, doubled.GetValue(instance) :?> int)

                // ---------------- Generation 2: accessor body edit ----------------
                // The edit updates the chained getter's MethodDef row only: the
                // re-registered Property row is non-added, and non-added Property rows
                // are dropped by the writers (an accessor body edit does not change the
                // Property row - Roslyn parity). In particular the displaced-row read
                // must not surface: no Property/PropertyMap entries, no re-add.
                let delta2 = applyGeneration 2 gen2Source
                let encLog2 = readDeltaEncLog delta2.Metadata

                Assert.Contains(encLog2, fun (token, op) -> token >>> 24 = 0x06 && op = 0)
                Assert.DoesNotContain(encLog2, fun (token, _) -> token >>> 24 = 0x17)
                Assert.DoesNotContain(encLog2, fun (token, _) -> token >>> 24 = 0x15)

                Assert.Equal(3, doubled.GetValue(instance) :?> int)

                // The property stays resolvable by name with its int signature...
                let refreshed = widgetType.GetProperty("Doubled", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull refreshed), "Property 'Doubled' lost after the generation-2 accessor edit.")
                Assert.Equal(typeof<int>, refreshed.PropertyType)
                Assert.Equal(3, refreshed.GetValue(instance) :?> int)

                // ...and the displaced neighbour row (Anchor.Tag) is untouched.
                let anchorInstance = Activator.CreateInstance(anchorType)
                let tag = anchorType.GetProperty("Tag", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull tag), "Baseline property 'Tag' lost after the generation-2 edit.")
                Assert.Equal("anchor", tag.GetValue(anchorInstance) :?> string)
                printfn "[propdisplaced] SUCCESS: gen-2 accessor edit kept the chained Property row intact")

    [<Fact>]
    let ``Added CLIEvent chains past a baseline event and a later body edit fails closed`` () =
        // Event-table twin of the displaced-property pin. Generation 1 adds a
        // [<CLIEvent>] whose chained Event row is row 2 while the fresh compile lays it
        // out at row 1 (Front is declared before the baseline-evented Rear) - the added
        // row must be emitted from FRESH coordinates with a NEW EventMap row for Front.
        // Generation 2 then edits the event member's body: that fails closed at symbol
        // mapping (the typed-tree get_<Name> PropertyGet symbol has no IL counterpart),
        // so the event accessor re-registration path is unreachable for body edits and
        // the displaced-row coordinates can never surface for events today.
        let baselineSource =
            """
module Sample.DisplacedEvents

open System

type Front() =
    let primary = Event<EventHandler, EventArgs>()
    let secondary = Event<EventHandler, EventArgs>()
    member _.TriggerPrimary() = primary.Trigger(null, EventArgs.Empty)
    member _.TriggerSecondary() = secondary.Trigger(null, EventArgs.Empty)

type Rear() =
    let anchored = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member _.Anchored = anchored.Publish
"""

        let gen1Source =
            """
module Sample.DisplacedEvents

open System

type Front() =
    let primary = Event<EventHandler, EventArgs>()
    let secondary = Event<EventHandler, EventArgs>()
    member _.TriggerPrimary() = primary.Trigger(null, EventArgs.Empty)
    member _.TriggerSecondary() = secondary.Trigger(null, EventArgs.Empty)
    [<CLIEvent>]
    member _.Added = primary.Publish

type Rear() =
    let anchored = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member _.Anchored = anchored.Publish
"""

        // Generation 2 rebinds the added event member's body to the other baseline
        // field - a CLIEvent body edit, which the symbol mapper rejects today.
        let gen2Source =
            """
module Sample.DisplacedEvents

open System

type Front() =
    let primary = Event<EventHandler, EventArgs>()
    let secondary = Event<EventHandler, EventArgs>()
    member _.TriggerPrimary() = primary.Trigger(null, EventArgs.Empty)
    member _.TriggerSecondary() = secondary.Trigger(null, EventArgs.Empty)
    [<CLIEvent>]
    member _.Added = secondary.Publish

type Rear() =
    let anchored = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member _.Anchored = anchored.Publish
"""

        runMemberAdditionScenario
            "fsharp-hotreload-eventdisplaced"
            "EventDisplacedLibrary"
            [ "Baseline"; "AddMethodToExistingType" ]
            baselineSource
            (fun assembly applyGeneration ->
                let frontType = assembly.GetType("Sample.DisplacedEvents+Front", throwOnError = true)
                let instance = Activator.CreateInstance(frontType)
                let trigger name =
                    frontType.GetMethod(name, BindingFlags.Public ||| BindingFlags.Instance).Invoke(instance, [||])
                    |> ignore

                // ---------------- Generation 1: event addition ----------------
                let delta1 = applyGeneration 1 gen1Source
                let encLog1 = readDeltaEncLog delta1.Metadata
                assertAddPair encLog1 0x12 5 0x14 // (EventMap, AddEvent) + Event

                let added = frontType.GetEvent("Added", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull added), "Added event 'Added' not found after generation 1.")

                let mutable fired = 0
                let handler = EventHandler(fun _ _ -> fired <- fired + 1)
                added.AddEventHandler(instance, handler)
                trigger "TriggerPrimary"
                Assert.Equal(1, fired)
                added.RemoveEventHandler(instance, handler)

                // ---------------- Generation 2: event member body edit ----------------
                // Fails closed (UnsupportedEdit) at accessor symbol mapping; the session
                // and the generation-1 event must stay intact afterwards.
                let mutable gen2Error = None

                try
                    applyGeneration 2 gen2Source |> ignore
                with ex ->
                    gen2Error <- Some ex.Message

                match gen2Error with
                | None -> failwith "Expected the CLIEvent body edit to fail closed (UnsupportedEdit)."
                | Some message ->
                    Assert.Contains("full rebuild required", message)
                    Assert.Contains("get_Added", message)

                let survivor = frontType.GetEvent("Added", BindingFlags.Public ||| BindingFlags.Instance)
                Assert.True(not (isNull survivor), "Event 'Added' lost after the rejected generation-2 edit.")
                Assert.Equal(typeof<EventHandler>, survivor.EventHandlerType)

                let mutable stillFiring = 0
                let stillFiringHandler = EventHandler(fun _ _ -> stillFiring <- stillFiring + 1)
                survivor.AddEventHandler(instance, stillFiringHandler)
                trigger "TriggerPrimary"
                Assert.Equal(1, stillFiring)
                printfn "[eventdisplaced] SUCCESS: displaced CLIEvent addition applied; body edit failed closed")

    // ------------------------------------------------------------------------------
    // The dotnet-watch force-rebuild topology: the baseline contains NO lambdas, and
    // every generation's on-disk output is produced by a SEPARATE flag-on fsc build
    // (no session state in that process), so the closure added in generation 1 carries
    // the gen-0 occurrence-derived name {member}@hotreload#g0_o{chain} - NOT an
    // allocator #g1 name. The module-level value places startup-init methods AFTER the
    // closure's rows in the fresh compile's MethodDef table, so the closure rows added
    // by the generation-1 delta (which chain PAST the baseline tables) do NOT coincide
    // with the closure's rows in later fresh compiles.
    let private forceRebuildBaselineSource =
        """
module Program

type Greeter =
    static member Message() =
        "hello message"

let greetingPrefix = System.String.Concat("fs", "harp")

let probe () = greetingPrefix + "|" + Greeter.Message()
"""

    // Generation 1: a lambda is ADDED to the lambda-free Message (its closure class is
    // new metadata; the separate flag-on rebuild names it Message@hotreload#g0_o0).
    let private forceRebuildGen1Source =
        """
module Program

type Greeter =
    static member Message() =
        let parts = [ "lambda"; "message" ] |> List.map (fun s -> s.ToUpper())
        String.concat " " parts

let greetingPrefix = System.String.Concat("fs", "harp")

let probe () = greetingPrefix + "|" + Greeter.Message()
"""

    // Generation 2: body edit of the generation-1-added lambda (ToUpper -> ToLower).
    // The closure class chained into the session baseline, so this is an in-place
    // update of its methods - including the re-emitted .cctor/.ctor rows, whose bodies
    // must be read from the FRESH compile's row coordinates, not the chained baseline
    // row ids (the fresh compile lays the closure out at its natural position, before
    // the startup-init methods).
    let private forceRebuildGen2Source =
        """
module Program

type Greeter =
    static member Message() =
        let parts = [ "lambda"; "message" ] |> List.map (fun s -> s.ToLower())
        String.concat " " parts

let greetingPrefix = System.String.Concat("fs", "harp")

let probe () = greetingPrefix + "|" + Greeter.Message()
"""

    [<Fact>]
    let ``Added closure survives a second edit when the on-disk output is force-rebuilt between generations`` () =
        // Repro of the dotnet-watch gen-2 crash: baseline without lambdas is built and
        // session-started from disk; between edits the host force-rebuilds the on-disk
        // dll with a separate flag-on fsc (simulated here by pre-building each
        // generation's output through the command-line fsc path with ALL in-process
        // session state reset, then restoring those exact bytes at edit time).
        // Generation 1 adds a List.map lambda (new closure TypeDef, named #g0_o0 by the
        // session-less rebuild's baseline derivation); generation 2 edits the lambda
        // body. Before the fresh-vs-baseline row coordinate fix, generation 2 re-emitted
        // the added closure's .cctor/.ctor/Invoke rows with bodies read from the WRONG
        // fresh rows (the chained baseline row ids), and invoking the method after
        // ApplyUpdate crashed with InvalidProgramException in the closure's .cctor.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-force-rebuild", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "ForceRebuild.fs")
            let dllPath = Path.Combine(projectDir, "ForceRebuild.dll")
            let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
            let runtimeDllPath = Path.Combine(projectDir, "ForceRebuild.runtime.dll")

            try
                File.WriteAllText(fsPath, forceRebuildBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString forceRebuildBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                // Pre-build each generation's on-disk output exactly the way the watch
                // host's force rebuild does: a flag-on fsc compile with NO session state
                // (process boundary simulated by resetting all in-process state after
                // each build). --deterministic makes these byte-identical to what a
                // separate fsc process would produce at edit time.
                let buildOnDisk (source: string) =
                    File.WriteAllText(fsPath, source)
                    checker.InvalidateAll()

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "On-disk build failed: %A" (errors |> Array.map (fun d -> d.Message))

                    FSharpEditAndContinueLanguageService.Instance.ResetSessionState()
                    File.ReadAllBytes(dllPath), File.ReadAllBytes(pdbPath)

                let gen1DllBytes, gen1PdbBytes = buildOnDisk forceRebuildGen1Source
                let gen2DllBytes, gen2PdbBytes = buildOnDisk forceRebuildGen2Source

                // The session-less rebuild names the added closure with the BASELINE
                // (generation-0) occurrence derivation - the watch topology's defining
                // property (an allocator-driven delta compile would say #g1).
                let closureTypeNames (dllBytes: byte[]) =
                    use peReader = new PEReader(ImmutableArray.CreateRange<byte> dllBytes)
                    let reader = peReader.GetMetadataReader()
                    reader.TypeDefinitions
                    |> Seq.map (fun handle -> reader.GetString((reader.GetTypeDefinition handle).Name))
                    |> Seq.filter (fun name -> name.Contains("@hotreload"))
                    |> Seq.toList

                Assert.Contains("Message@hotreload#g0_o0", closureTypeNames gen1DllBytes)
                Assert.Contains("Message@hotreload#g0_o0", closureTypeNames gen2DllBytes)

                // Restore the lambda-free baseline on disk and start the session from it
                // (the dotnet-watch topology: fsc built it in another process).
                File.WriteAllText(fsPath, forceRebuildBaselineSource)
                checker.InvalidateAll()

                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

                let capabilities =
                    [ "Baseline"; "AddMethodToExistingType"; "NewTypeDefinition" ]

                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session from disk: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let moduleType = assembly.GetType("Program", throwOnError = true)
                let probe = moduleType.GetMethod("probe", BindingFlags.Public ||| BindingFlags.Static)

                Assert.Equal("fsharp|hello message", probe.Invoke(null, [||]) :?> string)

                let applyGeneration gen (source: string) (rebuiltDll: byte[]) (rebuiltPdb: byte[]) (expected: string) =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    // The watch host's force rebuild: a separate fsc process rewrites the
                    // project output between the edit and the delta emission.
                    File.WriteAllBytes(dllPath, rebuiltDll)
                    File.WriteAllBytes(pdbPath, rebuiltPdb)

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                        // The crash mode under repro is InvalidProgramException thrown
                        // from the added closure's .cctor when the patched method first
                        // runs; surface it with the generation context.
                        let value =
                            try
                                probe.Invoke(null, [||]) :?> string
                            with :? TargetInvocationException as ex ->
                                failwithf "Gen %d invoke crashed after ApplyUpdate: %O" gen ex.InnerException

                        Assert.Equal(expected, value)
                        delta

                // Generation 1: the added lambda emits a NEW TypeDef row and applies.
                let baselineTypeDefCount =
                    use peReader = new PEReader(File.OpenRead runtimeDllPath)
                    peReader.GetMetadataReader().GetTableRowCount(TableIndex.TypeDef)

                let delta1 =
                    applyGeneration 1 forceRebuildGen1Source gen1DllBytes gen1PdbBytes "fsharp|LAMBDA MESSAGE"

                let readEncLog (metadata: byte[]) =
                    use provider =
                        MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange<byte> metadata)

                    provider.GetMetadataReader().GetEditAndContinueLogEntries()
                    |> Seq.map (fun entry -> MetadataTokens.GetToken entry.Handle, int entry.Operation)
                    |> Seq.toArray

                let gen1TypeDefAdds =
                    readEncLog delta1.Metadata
                    |> Array.filter (fun (token, op) ->
                        token >>> 24 = 0x02 && (token &&& 0x00FFFFFF) > baselineTypeDefCount && op = 0)

                Assert.True(
                    gen1TypeDefAdds.Length >= 1,
                    "Expected the generation-1 delta to add the closure's TypeDef row.")

                // Generation 2: body edit of the generation-1-added lambda. The closure's
                // re-emitted rows must carry bodies read from the FRESH compile's rows;
                // pre-fix this invoke threw InvalidProgramException in the closure's
                // .cctor. No new TypeDef rows may appear.
                let delta2 =
                    applyGeneration 2 forceRebuildGen2Source gen2DllBytes gen2PdbBytes "fsharp|lambda message"

                let gen2TypeDefAdds =
                    readEncLog delta2.Metadata
                    |> Array.filter (fun (token, _) ->
                        token >>> 24 = 0x02 && (token &&& 0x00FFFFFF) > baselineTypeDefCount + 1)

                Assert.True(
                    Array.isEmpty gen2TypeDefAdds,
                    "Generation 2 must update the added closure in place.")

                printfn "[force-rebuild] SUCCESS: gen-2 edit of a closure added over a force-rebuilt baseline applied and ran"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    // -----------------------------------------------------------------------------
    // State machine (task/async/seq CE) edit support.
    // Ground truth (see docs/hot-reload-closure-mapping.md, "State machines"):
    //   - `async` lowers to closure chains (FSharpFunc subclasses) - closure-mapping territory.
    //   - `task` lowers to ONE nested struct state machine (Data/ResumptionPoint/
    //     hoisted locals/awaiterN fields + MoveNext/SetStateMachine/accessors) whose
    //     resume-point state numbers are assigned positionally by the lowering.
    // -----------------------------------------------------------------------------

    /// Runs baseline -> session -> edit -> EmitDelta and asserts the delta is
    /// REJECTED, handing the UnsupportedEdit message to the caller for assertions.
    let private assertEmitRejectedWithMessage
        (testLabel: string)
        (baselineSource: string)
        (updatedSource: string)
        (assertMessage: string -> unit)
        =
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                keepAllBackgroundResolutions = false,
                keepAllBackgroundSymbolUses = false,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                enablePartialTypeChecking = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-emit-reject", System.Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(projectDir) |> ignore
        let fsPath = Path.Combine(projectDir, "Library.fs")
        let dllPath = Path.Combine(projectDir, "Library.dll")

        try
            File.WriteAllText(fsPath, baselineSource)

            let projectOptions, _ =
                checker.GetProjectOptionsFromScript(
                    fsPath,
                    SourceText.ofString baselineSource,
                    assumeDotNetFramework = false,
                    useSdkRefs = true,
                    useFsiAuxLib = false
                )
                |> Async.RunSynchronouslyImmediate

            let projectOptions =
                { projectOptions with
                    SourceFiles = [| fsPath |]
                    OtherOptions =
                        projectOptions.OtherOptions
                        |> Array.append
                            [| "--target:library"
                               "--langversion:preview"
                               "--optimize-"
                               "--debug:portable"
                               "--deterministic"
                               "--test:HotReloadDeltas"
                               $"--out:{dllPath}" |] }

            checker.InvalidateAll()

            let compileDiagnostics, _ =
                checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                |> Async.RunSynchronouslyImmediate

            let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
            if errors.Length > 0 then
                failwithf "[%s] baseline compilation failed: %A" testLabel (errors |> Array.map (fun d -> d.Message))

            // Grant the full member-addition capability set: the expected rejection must
            // come from edit classification, never from a missing runtime capability.
            let capabilities =
                [ "Baseline"
                  "AddMethodToExistingType"
                  "AddStaticFieldToExistingType"
                  "AddInstanceFieldToExistingType"
                  "NewTypeDefinition" ]

            use session = checker.CreateHotReloadSession(capabilities = capabilities)

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "[%s] failed to start hot reload session: %A" testLabel error
            | Ok () -> ()

            File.WriteAllText(fsPath, updatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

            let updatedOptions =
                { projectOptions with
                    OtherOptions =
                        projectOptions.OtherOptions
                        |> Array.filter (fun opt ->
                            not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

            let compileDiagnostics2, _ =
                checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                |> Async.RunSynchronouslyImmediate

            let errors2 = compileDiagnostics2 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
            if errors2.Length > 0 then
                failwithf "[%s] update compilation failed: %A" testLabel (errors2 |> Array.map (fun d -> d.Message))

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Ok _ -> failwithf "[%s] expected the edit to be rejected, but a delta was emitted." testLabel
            | Error (FSharpHotReloadError.UnsupportedEdit edits) ->
                edits |> List.map (fun e -> $"{e.Id}: {e.Message}") |> String.concat System.Environment.NewLine |> assertMessage
            | Error other -> failwithf "[%s] expected UnsupportedEdit, got %A" testLabel other

        finally
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    let private runSynthesizedAlignmentScenario
        (testLabel: string)
        (diskStartedSession: bool)
        (useHotReloadDeltas: bool)
        (baselineSource: string)
        (updatedSource: string)
        (handleResult: FSharpEmitBaseline -> Result<FSharpHotReloadDelta, FSharpHotReloadError> -> unit)
        =
        let checker =
            FSharpChecker.Create(
                keepAssemblyContents = true,
                keepAllBackgroundResolutions = false,
                keepAllBackgroundSymbolUses = false,
                enableBackgroundItemKeyStoreAndSemanticClassification = false,
                enablePartialTypeChecking = false,
                captureIdentifiersWhenParsing = false
            )

        let projectDir =
            Path.Combine(Path.GetTempPath(), "fsharp-hotreload-synth-align", System.Guid.NewGuid().ToString("N"))

        Directory.CreateDirectory(projectDir) |> ignore
        let fsPath = Path.Combine(projectDir, "Library.fs")
        let dllPath = Path.Combine(projectDir, "Library.dll")

        try
            File.WriteAllText(fsPath, baselineSource)

            let projectOptions, _ =
                checker.GetProjectOptionsFromScript(
                    fsPath,
                    SourceText.ofString baselineSource,
                    assumeDotNetFramework = false,
                    useSdkRefs = true,
                    useFsiAuxLib = false
                )
                |> Async.RunSynchronouslyImmediate

            let projectOptions =
                let hotReloadOptions =
                    if useHotReloadDeltas then
                        [| "--test:HotReloadDeltas" |]
                    else
                        [||]

                let otherOptions =
                    projectOptions.OtherOptions
                    |> Array.append
                        [| "--target:library"
                           "--langversion:preview"
                           "--optimize-"
                           "--debug:portable"
                           "--deterministic"
                           $"--out:{dllPath}" |]
                    |> Array.append hotReloadOptions

                { projectOptions with
                    SourceFiles = [| fsPath |]
                    OtherOptions = otherOptions }

            let compileOnce label options =
                let diagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; options.OtherOptions; options.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors =
                    diagnostics
                    |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                if errors.Length > 0 then
                    failwithf "[%s] %s compilation failed: %A" testLabel label (errors |> Array.map (fun d -> d.Message))

            checker.InvalidateAll()
            compileOnce "baseline" projectOptions

            if diskStartedSession then
                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

            let capabilities =
                [ "Baseline"
                  "AddMethodToExistingType"
                  "AddStaticFieldToExistingType"
                  "AddInstanceFieldToExistingType"
                  "NewTypeDefinition" ]

            use session = checker.CreateHotReloadSession(capabilities = capabilities)

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "[%s] failed to start hot reload session: %A" testLabel error
            | Ok () -> ()

            let baseline =
                match session.TryGetProjectView(snapshotOf projectOptions) with
                | ValueSome view -> view.Baseline
                | ValueNone -> failwithf "[%s] expected an active hot reload project view." testLabel

            File.WriteAllText(fsPath, updatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

            let updatedOptions =
                { projectOptions with
                    OtherOptions =
                        projectOptions.OtherOptions
                        |> Array.filter (fun opt ->
                            not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

            compileOnce "updated" updatedOptions

            session.EmitDelta(snapshotOf projectOptions)
            |> Async.RunSynchronouslyImmediate
            |> handleResult baseline
        finally
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    let private assertSingleUserMethodUpdate
        testLabel
        methodName
        (baseline: FSharpEmitBaseline)
        (result: Result<FSharpHotReloadDelta, FSharpHotReloadError>)
        =
        match result with
        | Error error -> failwithf "[%s] EmitDelta failed: %A" testLabel error
        | Ok delta ->
            let userMethodTokenByToken =
                baseline.MethodTokens
                |> Map.toSeq
                |> Seq.choose (fun (key, token) ->
                    if key.DeclaringType.IndexOf("@", StringComparison.Ordinal) < 0 then
                        Some(token, key)
                    else
                        None)
                |> Map.ofSeq

            let expectedTokens =
                baseline.MethodTokens
                |> Map.toList
                |> List.choose (fun (key, token) ->
                    if key.Name = methodName && key.DeclaringType.IndexOf("@", StringComparison.Ordinal) < 0 then
                        Some token
                    else
                        None)

            let expectedToken = Assert.Single expectedTokens
            let userUpdatedMethods =
                delta.AddedOrChangedMethods
                |> List.choose (fun methodInfo ->
                    userMethodTokenByToken
                    |> Map.tryFind methodInfo.MethodToken
                    |> Option.map (fun key -> methodInfo, key))

            let methodInfo, methodKey = Assert.Single userUpdatedMethods

            Assert.Equal(expectedToken, methodInfo.MethodToken)
            Assert.Equal(methodName, methodKey.Name)

    let private assertUnsupportedEdit testLabel (result: Result<FSharpHotReloadDelta, FSharpHotReloadError>) =
        match result with
        | Ok _ -> failwithf "[%s] expected EmitDelta to fail, but it succeeded." testLabel
        | Error (FSharpHotReloadError.UnsupportedEdit edits) ->
            let message = edits |> List.map (fun edit -> $"{edit.Id}: {edit.Message}") |> String.concat Environment.NewLine
            Assert.DoesNotContain("DeltaEmissionFailed", message)
        | Error other -> failwithf "[%s] expected UnsupportedEdit, got %A" testLabel other

    /// Triple-quoted literals inherit the source file's line endings, so a Windows
    /// checkout gives them CRLF while the update fixtures below splice with plain
    /// newline needles that then silently fail to match. Normalize so the fixture
    /// surgery is line-ending-agnostic.
    let private normalizeNewlines (source: string) = source.Replace("\r\n", "\n")

    let private positionalPipeBaselineSource =
        normalizeNewlines
            """
module Sample.PositionalPipes

let transform (input: int list) =
    let bias = 1
    input
    |> List.map (fun value -> value + bias)
    |> List.filter (fun value -> value > 1)
    |> List.map (fun value -> value * 2)

let probe () = transform [ 1; 2; 3 ] |> List.sum
"""

    let private positionalPipeLineShiftUpdate =
        positionalPipeBaselineSource.Replace(
            "let transform (input: int list) =\n    let bias = 1\n    input",
            "let transform (input: int list) =\n    // inserted line\n    let bias = 2\n    input")

    let private positionalEndpointBaselineSource =
        normalizeNewlines
            """
module Sample.PositionalEndpoints

let handler input =
    input + 1

let endpoints : (int -> int) list =
    [
        fun value -> handler value
        fun value -> handler (value + 1)
        fun value -> handler (value + 2)
    ]

let probe input = endpoints |> List.sumBy (fun endpoint -> endpoint input)
"""

    let private positionalEndpointLineShiftUpdate =
        positionalEndpointBaselineSource.Replace(
            "let handler input =\n    input + 1",
            "let handler input =\n    // inserted line\n    input + 2")

    [<Fact>]
    let ``EmitDelta aligns line-shifted pipe closures positionally in-process`` () =
        runSynthesizedAlignmentScenario
            "pipe-line-shift-in-process"
            false
            true
            positionalPipeBaselineSource
            positionalPipeLineShiftUpdate
            (assertSingleUserMethodUpdate "pipe-line-shift-in-process" "transform")

    [<Fact>]
    let ``Disk-started EmitDelta aligns line-shifted pipe closures positionally`` () =
        runSynthesizedAlignmentScenario
            "pipe-line-shift-disk-start"
            true
            true
            positionalPipeBaselineSource
            positionalPipeLineShiftUpdate
            (assertSingleUserMethodUpdate "pipe-line-shift-disk-start" "transform")

    [<Fact>]
    let ``EmitDelta requires a restart for line-shifted value-list closures without hot reload names`` () =
        // Without --test:HotReloadDeltas the closures carry source line names, and the baseline
        // does not show which closure each name denotes. The inserted line moves them.
        runSynthesizedAlignmentScenario
            "value-list-line-shift"
            false
            false
            positionalEndpointBaselineSource
            positionalEndpointLineShiftUpdate
            (fun _ result ->
                assertUnsupportedEdit "value-list-line-shift" result

                match result with
                | Error(FSharpHotReloadError.UnsupportedEdit edits) ->
                    let message = edits |> List.map _.Message |> String.concat Environment.NewLine
                    Assert.Contains("compiled without hot reload names", message)
                | _ -> ())

    [<Fact>]
    let ``EmitDelta rejects positional pipe closure count mismatch`` () =
        let updatedSource =
            positionalPipeBaselineSource.Replace(
                "input\n    |> List.map (fun value -> value + bias)",
                "input\n    |> List.map (fun value -> value - 1)\n    |> List.map (fun value -> value + bias)")

        runSynthesizedAlignmentScenario
            "pipe-count-mismatch"
            true
            false
            positionalPipeBaselineSource
            updatedSource
            (fun _ result -> assertUnsupportedEdit "pipe-count-mismatch" result)

    [<Fact>]
    let ``EmitDelta rejects positional value-list closure count mismatch`` () =
        let updatedSource =
            positionalEndpointBaselineSource.Replace(
                "        fun value -> handler (value + 2)\n    ]",
                "        fun value -> handler (value + 2)\n        fun value -> handler (value + 3)\n    ]")

        runSynthesizedAlignmentScenario
            "value-list-count-mismatch"
            false
            false
            positionalEndpointBaselineSource
            updatedSource
            (fun _ result -> assertUnsupportedEdit "value-list-count-mismatch" result)

    let private taskStableResumeBaselineSource =
        normalizeNewlines
            """
namespace Sample

open System.Threading.Tasks

type Type =
    static member GetMessage() =
        (task {
            let! prefix = Task.FromResult "Hello"
            let! name = Task.FromResult "watch"
            return prefix + ", " + name
        }).Result
"""

    [<Fact>]
    let ``ApplyUpdate succeeds for task body edit with stable resume points`` () =
        // The resumable step sequence (Delay/Bind/Bind/Return) is unchanged, so the edit
        // is a MoveNext body update on the existing state machine struct: the struct's
        // awaiter/hoisted field layout, the TypeDef, and the state numbers all survive.
        applySingleStringUpdateAndAssertRuntimeResult
            "task-body-edit"
            taskStableResumeBaselineSource
            (taskStableResumeBaselineSource.Replace("Hello", "Welcome"))
            "Hello, watch"
            "Welcome, watch"

    [<Fact>]
    let ``EmitDelta rejects task await addition as a state machine shape change`` () =
        // A new `let!` is a new resume point AND a new awaiter struct field; struct
        // layouts are immutable under hot reload (C# parity: ChangingStateMachineShape).
        // Before the resumable-code classification, this delta was emitted and the patched method
        // crashed at runtime (the silent compiler-generated-field skip in the emitter).
        let updated =
            taskStableResumeBaselineSource.Replace(
                "return prefix + \", \" + name",
                "let! extra = Task.FromResult \"!\"\n            return prefix + \", \" + name + extra")

        assertEmitRejectedWithMessage
            "task-added-await"
            taskStableResumeBaselineSource
            updated
            (fun message ->
                // FSHRDL013 = RudeEditKind.StateMachineShapeChange
                Assert.Contains("FSHRDL013", message)
                Assert.Contains("state-machine", message))

    [<Fact>]
    let ``EmitDelta rejects task await reorder as a state machine shape change`` () =
        // Same resume-point count, but state numbers are positional: an in-flight frame
        // suspended at state 1 would resume into the OTHER await's continuation.
        let updated =
            taskStableResumeBaselineSource.Replace(
                "let! prefix = Task.FromResult \"Hello\"\n            let! name = Task.FromResult \"watch\"",
                "let! name = Task.FromResult \"watch\"\n            let! prefix = Task.FromResult \"Hello\"")

        assertEmitRejectedWithMessage
            "task-reordered-awaits"
            taskStableResumeBaselineSource
            updated
            (fun message -> Assert.Contains("FSHRDL013", message))

    [<Fact>]
    let ``ApplyUpdate succeeds for plain method gaining a while loop`` () =
        // while/for/try lower to ordinary IL inside the method body; previously the
        // blanket lowered-shape digest misclassified their introduction as a
        // state-machine shape change (FSHRDL013).
        let baseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        "Hello, watch"
"""

        let updated =
            """
namespace Sample

type Type =
    static member GetMessage() =
        let mutable acc = ""
        let mutable i = 0
        while i < 2 do
            acc <- acc + (if i = 0 then "Welcome" else ", watch")
            i <- i + 1
        acc
"""

        applySingleStringUpdateAndAssertRuntimeResult "plain-gains-while" baseline updated "Hello, watch" "Welcome, watch"

    [<Fact>]
    let ``ApplyUpdate succeeds for async body edit gaining inner try-with`` () =
        // async lowers to closure chains: an expression-level try/with inside the CE is
        // a closure body edit, not state machine evidence.
        let baseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        async {
            let! prefix = async { return "Hello" }
            return prefix + ", watch"
        }
        |> Async.RunSynchronously
"""

        let updated =
            """
namespace Sample

type Type =
    static member GetMessage() =
        async {
            let! prefix = async { return "Welcome" }
            let safe = (try prefix with _ -> "x")
            return safe + ", watch"
        }
        |> Async.RunSynchronously
"""

        applySingleStringUpdateAndAssertRuntimeResult "async-gains-trywith" baseline updated "Hello, watch" "Welcome, watch"

    [<Fact>]
    let ``EmitDelta rejects async added bind with a precise closure-chain message`` () =
        // async lowers to closure CHAINS whose classes outnumber the lambda
        // occurrences (inlined AsyncPrimitives internals) and carry legacy `-N` names:
        // a structural CE change shifts the numbering, so the synthesized-type mapping
        // cannot align the chain and must fail closed with a precise message (never
        // silently pair shifted classes - the delta would patch the wrong rows).
        let baseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        async {
            let! prefix = async { return "Hello" }
            return prefix + ", watch"
        }
        |> Async.RunSynchronously
"""

        let updated =
            baseline.Replace(
                "return prefix + \", watch\"",
                "let! name = async { return \"watch\" }\n            return prefix + \", \" + name")

        assertEmitRejectedWithMessage
            "async-added-bind"
            baseline
            updated
            (fun message ->
                Assert.Contains("synthesized type", message)
                Assert.Contains("ebuild", message))

    [<Fact>]
    let ``Disk-started flag-off session rejects pipeline stage added before existing closures`` () =
        // The failure topology is a FLAG-OFF disk baseline: a plain SDK build (no
        // --test:HotReloadDeltas) names pipe-stage closures by debug pipe desugaring
        // ("Pipe #N stage #M at line L@L", see OptimizeDebugPipeRights in Optimizer.fs),
        // numbered by occurrence order within the chain, and persists no EnC CDI to
        // reconstruct occurrence keys from. A NEW `|> List.filter` stage inserted BEFORE the
        // existing stages shifts every later stage's name off its baseline row, so the
        // chain cannot be aligned. Before the compiler-generated-name predicate fix, only
        // the `@hotreload` spelling was recognized by the fail-closed guard, so this shape
        // fell through to a baseline token-map lookup known to be invalid and crashed
        // EmitDelta with an ilwrite InternalError (DeltaEmissionFailed) instead of failing
        // closed as a rude edit; that exact crash shape was reproduced and re-verified
        // fixed with a full external-build repro (multi-module app). This test pins the
        // contract for the topology: the emit must reject as UnsupportedEdit (whichever
        // closure-chain fail-closed check fires first), never surface an internal error.
        // (With a FLAG-ON baseline the same insertion is genuinely supported via
        // CDI-reconstructed occurrence keys - see the disk-started addition test above -
        // so this rejection only applies to the flag-off topology.)
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")

        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let baselineSource =
                normalizeNewlines
                    """
module Sample.PipeChain

let transform (input: int list) =
    input
    |> List.map (fun r -> r + 1)
    |> List.filter (fun r -> r > 0)
    |> List.map (fun r -> r * 2)

let probe () = List.sum (transform [ 1; 2; 3 ])
"""

            // A `List.map` stage there would have the shape of the stage after it, and the
            // lambda alignment would refuse it before the closure chain checks.
            let updatedSource =
                baselineSource.Replace(
                    "input\n    |> List.map (fun r -> r + 1)",
                    "input\n    |> List.filter (fun r -> r <> 7)\n    |> List.map (fun r -> r + 1)")

            Assert.NotEqual<string>(baselineSource, updatedSource)

            let projectDir =
                Path.Combine(Path.GetTempPath(), "fsharp-hotreload-pipe-reject", System.Guid.NewGuid().ToString("N"))

            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "PipeReject.fs")
            let dllPath = Path.Combine(projectDir, "PipeReject.dll")

            try
                File.WriteAllText(fsPath, baselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                // Deliberately NO --test:HotReloadDeltas anywhere: both compiles use the
                // plain fsc naming, matching a stock SDK project under dotnet watch.
                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()

                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors =
                    compileDiagnostics
                    |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                if errors.Length > 0 then
                    failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // Simulate the process boundary: the on-disk dll+pdb are the only baseline inputs.
                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

                let capabilities = [ "Baseline"; "AddMethodToExistingType"; "NewTypeDefinition" ]
                use session = checker.CreateHotReloadSession(capabilities = capabilities)

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session from disk: %A" error
                | Ok() -> ()

                File.WriteAllText(fsPath, updatedSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                let updatedDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let updatedErrors =
                    updatedDiagnostics
                    |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                if updatedErrors.Length > 0 then
                    failwithf "Updated compilation failed: %A" (updatedErrors |> Array.map (fun d -> d.Message))

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Ok _ ->
                    failwith
                        "Expected the flag-off pipe-stage insertion to be rejected as a rude edit, but a delta was emitted."
                | Error error ->
                    let message = sprintf "%A" error
                    // Must be the graceful rude-edit shape (dotnet-watch rebuilds), never the
                    // ilwrite InternalError surfaced as DeltaEmissionFailed.
                    Assert.Contains("UnsupportedEdit", message)
                    Assert.DoesNotContain("DeltaEmissionFailed", message)
                    // The stage also moves the line-named closure of `transform`.
                    Assert.True(
                        message.Contains("closure chain") || message.Contains("compiled without hot reload names"),
                        message
                    )
                    Assert.Contains("Please rebuild", message)
            finally
                try
                    checker.InvalidateAll()
                with _ ->
                    ()

                try
                    Directory.Delete(projectDir, true)
                with _ ->
                    ()

    [<Fact>]
    let ``Disk-started session applies a task body edit with stable resume points`` () =
        // The dotnet-watch topology for state machines: the baseline is built
        // by the command-line fsc path (persisting the EnC State Machine State Map CDI
        // rows in the portable PDB), ALL in-process session state is dropped, and the
        // session starts from the on-disk dll + pdb alone. A resume-point-stable body
        // edit must classify as a MethodBody update, emit, apply, and run.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-task-disk-start", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "TaskDiskStart.fs")
            let dllPath = Path.Combine(projectDir, "TaskDiskStart.dll")
            let runtimeDllPath = Path.Combine(projectDir, "TaskDiskStart.runtime.dll")

            try
                File.WriteAllText(fsPath, taskStableResumeBaselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString taskStableResumeBaselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()

                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                Assert.True(File.Exists pdbPath, "Baseline PDB must exist on disk.")

                // The persisted baseline must carry the state map for GetMessage (both
                // resume points, state numbers 1 and 2).
                let baselineStateInfos =
                    FSharp.Compiler.EncMethodDebugInformation.readEncMethodDebugInfoFromPortablePdb (File.ReadAllBytes pdbPath)

                let stateBearingMethods =
                    baselineStateInfos
                    |> Map.filter (fun _ info -> not info.StateMachineStates.IsEmpty)

                Assert.True(
                    Map.count stateBearingMethods = 1,
                    $"expected exactly one state-map-bearing method in the baseline PDB, found %d{Map.count stateBearingMethods}")

                let states = (Seq.head stateBearingMethods).Value.StateMachineStates
                Assert.Equal<int list>([ 1; 2 ], states |> List.map (fun s -> s.StateNumber))

                // Simulate the process boundary: the dll + pdb on disk are the only
                // baseline inputs from here on.
                FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session from disk: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let methodType = assembly.GetType("Sample.Type", throwOnError = true)
                let method = methodType.GetMethod("GetMessage", BindingFlags.Public ||| BindingFlags.Static)

                Assert.Equal("Hello, watch", method.Invoke(null, [||]) :?> string)

                let updatedSource = taskStableResumeBaselineSource.Replace("Hello", "Welcome")
                File.WriteAllText(fsPath, updatedSource)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let compileDiagnostics2, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors2 = compileDiagnostics2 |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors2.Length > 0 then failwithf "Update compilation failed: %A" (errors2 |> Array.map (fun d -> d.Message))

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "EmitDelta failed: %A" error
                | Ok delta ->
                    // The runtime is about to apply this update; commit immediately, matching
                    // the retired checker surface's auto-commit semantics.
                    session.Commit()
                    let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                    MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())

                    Assert.Equal("Welcome, watch", method.Invoke(null, [||]) :?> string)

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``ApplyUpdate succeeds for seq body edit with added yield`` () =
        // seq { } lowers to a CLASS state machine (GenSequenceExpression closure, not
        // ResumableCode): MoveNext is regenerated whole and class layouts may grow, so
        // a fresh enumeration after the update observes the new yields. NOTE the
        // documented caveat (docs/hot-reload-closure-mapping.md, "State machines"): enumerators
        // already SUSPENDED mid-sequence at apply time resume on the new MoveNext with
        // their old state number, exactly like C# Debug-mode iterator edits would - F#
        // currently allows the edit where C# reports ChangingStateMachineShape.
        let baseline =
            """
namespace Sample

type Type =
    static member GetMessage() =
        seq {
            yield "Hello"
            yield ", watch"
        }
        |> String.concat ""
"""

        let updated =
            """
namespace Sample

type Type =
    static member GetMessage() =
        seq {
            yield "Welcome"
            yield ", "
            yield "watch"
        }
        |> String.concat ""
"""

        // The added yield is an added closure occurrence at this optimization level
        // (the seq desugaring's closure chain), so the added-lambda capability set is required.
        applySingleStringUpdateWithCapabilitiesAndAssertRuntimeResult
            (Some [ "Baseline"; "AddMethodToExistingType"; "NewTypeDefinition" ])
            []
            "seq-added-yield"
            baseline
            updated
            "Hello, watch"
            "Welcome, watch"

    [<Fact>]
    let ``ApplyUpdate succeeds for async body edits across generations`` () =
        // Three generations of resume-structure-stable async body edits: the closure
        // chain keeps its deterministic names, so every generation is a set of method
        // updates over the same TypeDefs.
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")
        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let sourceFor (prefix: string) (suffix: string) =
                $"""
namespace Sample

type Type =
    static member GetMessage() =
        async {{
            let! prefix = async {{ return "{prefix}" }}
            return prefix + ", " + "{suffix}"
        }}
        |> Async.RunSynchronously
"""

            let checker =
                FSharpChecker.Create(
                    keepAssemblyContents = true,
                    keepAllBackgroundResolutions = false,
                    keepAllBackgroundSymbolUses = false,
                    enableBackgroundItemKeyStoreAndSemanticClassification = false,
                    enablePartialTypeChecking = false,
                    captureIdentifiersWhenParsing = false
                )

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-async-multigen", System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "AsyncMultiGen.fs")
            let dllPath = Path.Combine(projectDir, "AsyncMultiGen.dll")
            let runtimeDllPath = Path.Combine(projectDir, "AsyncMultiGen.runtime.dll")

            try
                let baselineSource = sourceFor "Hello" "watch"
                File.WriteAllText(fsPath, baselineSource)

                let projectOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let projectOptions =
                    { projectOptions with
                        SourceFiles = [| fsPath |]
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   "--test:HotReloadDeltas"
                                   $"--out:{dllPath}" |] }

                checker.InvalidateAll()

                let compileDiagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; projectOptions.OtherOptions; projectOptions.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                if errors.Length > 0 then failwithf "Baseline compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start hot reload session: %A" error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = Assembly.LoadFrom(runtimeDllPath)
                let methodType = assembly.GetType("Sample.Type", throwOnError = true)
                let method = methodType.GetMethod("GetMessage", BindingFlags.Public ||| BindingFlags.Static)

                Assert.Equal("Hello, watch", method.Invoke(null, [||]) :?> string)

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                let applyGeneration gen (source: string) (expected: string) =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate

                    let compileDiagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; updatedOptions.OtherOptions; updatedOptions.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = compileDiagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)
                    if errors.Length > 0 then failwithf "Gen %d compilation failed: %A" gen (errors |> Array.map (fun d -> d.Message))

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "Gen %d EmitDelta failed: %A" gen error
                    | Ok delta ->
                        // The runtime is about to apply this update; commit immediately, matching
                        // the retired checker surface's auto-commit semantics.
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        Assert.Equal(expected, method.Invoke(null, [||]) :?> string)

                applyGeneration 1 (sourceFor "Welcome" "watch") "Welcome, watch"
                applyGeneration 2 (sourceFor "Welcome" "world") "Welcome, world"
                applyGeneration 3 (sourceFor "Hi" "world") "Hi, world"

            finally
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    /// Handlers whose results show which closure body runs. A `handler2Body` with a new line
    /// moves the closures below it; `probeBody` is the body of the closure in `probe`.
    let private orderedHandlersSource (handler2Body: string) (probeBody: string) =
        $"""module Sample.Probe

type Handler = int -> string

let handler2 value =
    {handler2Body}

let endpoints : Handler list =
    let local prefix value =
        prefix + string value

    [
        fun value -> string value
        local "foo="
        fun value -> string (value + 1)
        local "bar="
    ]

let probe input =
    endpoints |> List.sumBy (fun endpoint -> {probeBody})

let run () =
    let e = endpoints
    String.concat "," [ e.[0] 5; e.[1] 5; e.[2] 5; e.[3] 5 ] + "|" + handler2 1 + "|" + string (probe 7)
"""

    [<Fact>]
    let ``A baseline without hot reload names requires a restart when closures move and then applies body edits`` () =
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")

        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker = FSharpChecker.Create(keepAssemblyContents = true)
            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-noflag-closures", Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "NoFlagClosureOrder.dll")
            let contexts = ResizeArray<AssemblyLoadContext>()
            let probeBody = "endpoint input |> String.length"
            let baselineSource = orderedHandlersSource "string (value + 1)" probeBody
            let movedSource = orderedHandlersSource "// this line moves the closures below\n    string (value + 2)" probeBody
            let handlerEditSource = orderedHandlersSource "string (value + 2)" probeBody
            let closureEditSource = orderedHandlersSource "string (value + 2)" "String.length (endpoint input) + 1"

            let run (assembly: Assembly) =
                assembly.GetType("Sample.Probe", throwOnError = true).GetMethod("run").Invoke(null, [||]) :?> string

            let load (path: string) =
                let context = new AssemblyLoadContext($"fsharp-hotreload-noflag-{Guid.NewGuid():N}", isCollectible = true)
                contexts.Add context
                context.LoadFromAssemblyPath path

            try
                File.WriteAllText(fsPath, baselineSource)

                let scriptOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                // A project without the hot reload flag: closures get names from source lines.
                let optionsFor (output: string) (source: string) =
                    { scriptOptions with
                        UseScriptResolutionRules = false
                        SourceFiles = [| source |]
                        OtherOptions =
                            Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   $"--out:{output}" |]
                                scriptOptions.OtherOptions }

                let compile (options: FSharpProjectOptions) =
                    let diagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; options.OtherOptions; options.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = diagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                    if errors.Length > 0 then
                        failwithf "Compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // A full build of each source gives the expected result of `run`.
                let fullBuild (label: string) (source: string) =
                    let dir = Path.Combine(projectDir, label)
                    Directory.CreateDirectory(dir) |> ignore
                    let path = Path.Combine(dir, "Library.fs")
                    let output = Path.Combine(dir, "NoFlagClosureOrder.dll")
                    File.WriteAllText(path, source)
                    compile (optionsFor output path)
                    run (load output)

                let expectedBaseline = fullBuild "full-baseline" baselineSource
                let expectedHandlerEdit = fullBuild "full-handler-edit" handlerEditSource
                let expectedClosureEdit = fullBuild "full-closure-edit" closureEditSource
                Assert.Equal("5,foo=5,6,bar=5|2|12", expectedBaseline)
                Assert.Equal("5,foo=5,6,bar=5|3|12", expectedHandlerEdit)
                Assert.Equal("5,foo=5,6,bar=5|3|16", expectedClosureEdit)

                let options = optionsFor dllPath fsPath
                checker.InvalidateAll()
                compile options

                use session =
                    checker.CreateHotReloadSession(
                        capabilities =
                            [ "Baseline"
                              "AddMethodToExistingType"
                              "AddStaticFieldToExistingType"
                              "AddInstanceFieldToExistingType"
                              "NewTypeDefinition"
                              "ChangeCustomAttributes"
                              "UpdateParameters" ]
                    )

                match session.AddProject(snapshotOf options) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start the hot reload session: %A" error
                | Ok() -> ()

                let runtimeDllPath = Path.Combine(projectDir, "runtime", "NoFlagClosureOrder.dll")
                Directory.CreateDirectory(Path.GetDirectoryName runtimeDllPath) |> ignore
                File.Copy(dllPath, runtimeDllPath, true)
                File.Copy(Path.ChangeExtension(dllPath, ".pdb"), Path.ChangeExtension(runtimeDllPath, ".pdb"), true)
                let assembly = load runtimeDllPath
                Assert.Equal(expectedBaseline, run assembly)

                // Each edit goes through the external build that a project runs.
                let rebuildAndEmit (source: string) =
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, options) |> Async.RunSynchronouslyImmediate
                    compile options
                    session.EmitDelta(snapshotOf options) |> Async.RunSynchronouslyImmediate

                let applyAndRun (source: string) =
                    match rebuildAndEmit source with
                    | Ok delta ->
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        run assembly
                    | Error error -> failwithf "Expected the edit to emit a delta, got %A" error

                // The new line moves the closures. Their names come from source lines, so the
                // baseline cannot show which closure is which: the session requires a restart.
                match rebuildAndEmit movedSource with
                | Error(FSharpHotReloadError.UnsupportedEdit edits) ->
                    let message = edits |> List.map _.Message |> String.concat Environment.NewLine
                    Assert.Contains("compiled without hot reload names", message)
                | other -> failwithf "Expected a restart for moved closures, got %A" other

                Assert.Equal(expectedBaseline, run assembly)

                // The session stays usable: an edit that keeps the closure lines applies.
                Assert.Equal(expectedHandlerEdit, applyAndRun handlerEditSource)

                // An edit inside the closure of `probe` keeps the closure names, so its body updates.
                Assert.Equal(expectedClosureEdit, applyAndRun closureEditSource)
            finally
                for context in contexts do
                    try context.Unload() with _ -> ()

                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    [<Fact>]
    let ``An in-process emit for script options takes the external build path and keeps compiled code`` () =
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")

        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for this test"
        else
            let checker = FSharpChecker.Create(keepAssemblyContents = true)
            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-script-rules", Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "ScriptRulesInProcess.dll")
            let contexts = ResizeArray<AssemblyLoadContext>()

            // Script rules check the file with INTERACTIVE defined. The fsc builds define COMPILED.
            let sourceFor (argument: string) =
                $"""module Sample.Probe

let describe (n: int) =
#if INTERACTIVE
    "interactive " + string {argument}
#else
    "compiled " + string {argument}
#endif

let run () = describe 1
"""

            let baselineSource = sourceFor "n"
            let editedSource = sourceFor "(n + 1)"

            let run (assembly: Assembly) =
                assembly.GetType("Sample.Probe", throwOnError = true).GetMethod("run").Invoke(null, [||]) :?> string

            let load (path: string) =
                let context = new AssemblyLoadContext($"fsharp-hotreload-script-{Guid.NewGuid():N}", isCollectible = true)
                contexts.Add context
                context.LoadFromAssemblyPath path

            try
                File.WriteAllText(fsPath, baselineSource)

                let scriptOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                Assert.True(scriptOptions.UseScriptResolutionRules)

                let optionsFor (output: string) (source: string) (captureFlag: bool) =
                    { scriptOptions with
                        SourceFiles = [| source |]
                        OtherOptions =
                            Array.append
                                [| "--target:library"
                                   "--langversion:preview"
                                   "--optimize-"
                                   "--debug:portable"
                                   "--deterministic"
                                   if captureFlag then "--test:HotReloadDeltas"
                                   $"--out:{output}" |]
                                scriptOptions.OtherOptions }

                let compile (options: FSharpProjectOptions) =
                    let diagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; options.OtherOptions; options.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = diagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                    if errors.Length > 0 then
                        failwithf "Compilation failed: %A" (errors |> Array.map (fun d -> d.Message))

                // A full build of each source gives the expected result of `run`.
                let fullBuild (label: string) (source: string) =
                    let dir = Path.Combine(projectDir, label)
                    Directory.CreateDirectory(dir) |> ignore
                    let path = Path.Combine(dir, "Library.fs")
                    let output = Path.Combine(dir, "ScriptRulesInProcess.dll")
                    File.WriteAllText(path, source)
                    compile (optionsFor output path false)
                    run (load output)

                let expectedBaseline = fullBuild "full-baseline" baselineSource
                let expectedEdited = fullBuild "full-edited" editedSource
                Assert.Equal("compiled 1", expectedBaseline)
                Assert.Equal("compiled 2", expectedEdited)

                let options = optionsFor dllPath fsPath true
                checker.InvalidateAll()
                compile options

                use session = checker.CreateHotReloadSession()

                match session.AddProject(snapshotOf options) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start the hot reload session: %A" error
                | Ok() -> ()

                let runtimeDllPath = Path.Combine(projectDir, "runtime", "ScriptRulesInProcess.dll")
                Directory.CreateDirectory(Path.GetDirectoryName runtimeDllPath) |> ignore
                File.Copy(dllPath, runtimeDllPath, true)
                File.Copy(Path.ChangeExtension(dllPath, ".pdb"), Path.ChangeExtension(runtimeDllPath, ".pdb"), true)
                let assembly = load runtimeDllPath
                Assert.Equal(expectedBaseline, run assembly)

                let previousInProcess = Environment.GetEnvironmentVariable "FSHARP_HOTRELOAD_INPROCESS_COMPILE"
                Environment.SetEnvironmentVariable("FSHARP_HOTRELOAD_INPROCESS_COMPILE", "1")

                try
                    File.WriteAllText(fsPath, editedSource)
                    checker.NotifyFileChanged(fsPath, options) |> Async.RunSynchronouslyImmediate
                    let outputBeforeEmit = File.ReadAllBytes dllPath

                    // The in-process compile would be the interactive one, so the session waits for
                    // an external build and does not write the output itself.
                    match session.EmitDelta(snapshotOf options) |> Async.RunSynchronouslyImmediate with
                    | Error(FSharpHotReloadError.DeltaEmissionFailed message) -> Assert.Contains("stale build output", message)
                    | other -> failwithf "Expected the stale output error before an external build, got %A" other

                    Assert.Equal<byte>(outputBeforeEmit, File.ReadAllBytes dllPath)

                    // After the external build, the delta applies and keeps the compiled branch.
                    compile (optionsFor dllPath fsPath false)

                    match session.EmitDelta(snapshotOf options) |> Async.RunSynchronouslyImmediate with
                    | Ok delta ->
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        Assert.Equal(expectedEdited, run assembly)
                    | Error error -> failwithf "Expected a delta after the external build, got %A" error
                finally
                    Environment.SetEnvironmentVariable("FSHARP_HOTRELOAD_INPROCESS_COMPILE", previousInProcess)
            finally
                for context in contexts do
                    try context.Unload() with _ -> ()

                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    /// What an edit must do when a session emits it.
    type private EditExpectation =
        /// The delta applies, and `run` returns what a full build of the same source returns.
        | MatchesFullBuild
        /// EmitDelta requires a restart with a message that contains the text, and the runtime keeps its state.
        | RequiresRestart of messagePart: string
        /// EmitDelta succeeds, the host discards the update, and the runtime keeps its state.
        | Discarded
        /// The delta applies, and `run` returns the text. The closures of a lambda that an edit removed
        /// keep their code, which a full build does not have.
        | Applies of run: string

    /// How the session's project compiles each edit.
    type private EditBuild =
        /// Without --test:HotReloadDeltas, as the build of a project: the compile takes its closure names from the session.
        | ProjectBuild
        /// With --test:HotReloadDeltas in the session's process: the compile takes its closure names from the session.
        | HotReloadBuild
        /// With --test:HotReloadDeltas in another fsc process, also for the baseline: the compile derives its closure
        /// names from the source alone.
        | ExternalBuild

    /// Starts a session from a baseline compiled with or without --test:HotReloadDeltas, sends
    /// each edit through the given build, and compares `Sample.Probe.run` with a full build of
    /// the same source.
    let private runEditsAgainstFullBuildsWith
        (editBuild: EditBuild)
        (withHotReloadNames: bool)
        (label: string)
        (baselineSource: string)
        (edits: (string * EditExpectation) list)
        =
        let modifiable = Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")

        if not (String.Equals(modifiable, "debug", StringComparison.OrdinalIgnoreCase)) then
            printfn "[skip] DOTNET_MODIFIABLE_ASSEMBLIES must be 'debug' for '%s'" label
        else
            let checker = FSharpChecker.Create(keepAssemblyContents = true)
            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-full-build", Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "FullBuildCompare.dll")
            let contexts = ResizeArray<AssemblyLoadContext>()

            let run (assembly: Assembly) =
                assembly.GetType("Sample.Probe", throwOnError = true).GetMethod("run").Invoke(null, [||]) :?> string

            let load (path: string) =
                let context = new AssemblyLoadContext($"fsharp-hotreload-full-build-{Guid.NewGuid():N}", isCollectible = true)
                contexts.Add context
                context.LoadFromAssemblyPath path

            try
                File.WriteAllText(fsPath, baselineSource)

                let scriptOptions, _ =
                    checker.GetProjectOptionsFromScript(
                        fsPath,
                        SourceText.ofString baselineSource,
                        assumeDotNetFramework = false,
                        useSdkRefs = true,
                        useFsiAuxLib = false
                    )
                    |> Async.RunSynchronouslyImmediate

                let optionsFor (output: string) (source: string) (hotReloadNames: bool) =
                    { scriptOptions with
                        UseScriptResolutionRules = false
                        SourceFiles = [| source |]
                        OtherOptions =
                            Array.concat
                                [ [| "--target:library"
                                     "--langversion:preview"
                                     "--optimize-"
                                     "--debug:portable"
                                     "--deterministic" |]
                                  (if hotReloadNames then [| "--test:HotReloadDeltas" |] else [||])
                                  [| $"--out:{output}" |]
                                  scriptOptions.OtherOptions ] }

                let compileInAnotherProcess (options: FSharpProjectOptions) =
                    let startInfo =
                        ProcessStartInfo(
                            TestFramework.initialConfig.DotNetExe,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true
                        )

                    startInfo.ArgumentList.Add TestFramework.initialConfig.DOTNETFSCCOMPILERPATH

                    for argument in Array.append options.OtherOptions options.SourceFiles do
                        startInfo.ArgumentList.Add argument

                    use fsc = Process.Start startInfo
                    let output = fsc.StandardOutput.ReadToEndAsync()
                    let errors = fsc.StandardError.ReadToEnd()
                    fsc.WaitForExit()

                    if fsc.ExitCode <> 0 then
                        failwithf "[%s] fsc failed: %s%s" label output.Result errors

                let compile (options: FSharpProjectOptions) =
                    let diagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; options.OtherOptions; options.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors = diagnostics |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                    if errors.Length > 0 then
                        failwithf "[%s] compilation failed: %A" label (errors |> Array.map (fun d -> d.Message))

                // A full build of each source gives the expected result of `run`.
                let fullBuild (index: int) (source: string) =
                    let dir = Path.Combine(projectDir, $"full{index}")
                    Directory.CreateDirectory(dir) |> ignore
                    let path = Path.Combine(dir, "Library.fs")
                    let output = Path.Combine(dir, "FullBuildCompare.dll")
                    File.WriteAllText(path, source)
                    compile (optionsFor output path false)
                    run (load output)

                let expectedBaseline = fullBuild 0 baselineSource
                let expectedEdits = edits |> List.mapi (fun index (source, _) -> fullBuild (index + 1) source)

                let compileEdit =
                    if editBuild.IsExternalBuild then compileInAnotherProcess else compile

                let baselineOptions = optionsFor dllPath fsPath withHotReloadNames
                let updatedOptions = optionsFor dllPath fsPath (not editBuild.IsProjectBuild)
                checker.InvalidateAll()
                compileEdit baselineOptions

                use session =
                    checker.CreateHotReloadSession(
                        capabilities =
                            [ "Baseline"
                              "AddMethodToExistingType"
                              "AddStaticFieldToExistingType"
                              "AddInstanceFieldToExistingType"
                              "NewTypeDefinition"
                              "ChangeCustomAttributes"
                              "UpdateParameters"
                              "GenericUpdateMethod"
                              "GenericAddMethodToExistingType"
                              "GenericAddFieldToExistingType" ]
                    )

                match session.AddProject(snapshotOf baselineOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "[%s] failed to start the hot reload session: %A" label error
                | Ok() -> ()

                let runtimeDllPath = Path.Combine(projectDir, "runtime", "FullBuildCompare.dll")
                Directory.CreateDirectory(Path.GetDirectoryName runtimeDllPath) |> ignore
                File.Copy(dllPath, runtimeDllPath, true)
                File.Copy(Path.ChangeExtension(dllPath, ".pdb"), Path.ChangeExtension(runtimeDllPath, ".pdb"), true)
                let assembly = load runtimeDllPath
                Assert.Equal(expectedBaseline, run assembly)

                let mutable current = expectedBaseline

                for index, ((source, expectation), expected) in List.indexed (List.zip edits expectedEdits) do
                    File.WriteAllText(fsPath, source)
                    checker.NotifyFileChanged(fsPath, baselineOptions) |> Async.RunSynchronouslyImmediate
                    compileEdit updatedOptions
                    let result = session.EmitDelta(snapshotOf baselineOptions) |> Async.RunSynchronouslyImmediate

                    match expectation, result with
                    | MatchesFullBuild, Ok delta ->
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        Assert.Equal(expected, run assembly)
                        current <- expected
                    | Applies text, Ok delta ->
                        session.Commit()
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        Assert.Equal(text, run assembly)
                        current <- text
                    | Discarded, Ok _ ->
                        session.Discard()
                        Assert.Equal(current, run assembly)
                    | RequiresRestart messagePart, Error(FSharpHotReloadError.UnsupportedEdit unsupported) ->
                        let message = unsupported |> List.map _.Message |> String.concat Environment.NewLine
                        Assert.Contains(messagePart, message)
                        Assert.Equal(current, run assembly)
                    | _ -> failwithf "[%s] edit %d: expected %A, got %A" label (index + 1) expectation result
            finally
                for context in contexts do
                    try context.Unload() with _ -> ()

                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    /// Each edit is rebuilt without the flag, as the build of a project does.
    let private runEditsAgainstFullBuilds = runEditsAgainstFullBuildsWith ProjectBuild

    let private staticDataSource (bytes: string) (array: string) (quotation: string) (lineAbove: string) (suffix: string) =
        $"""module Sample.Probe
let quotation () = <@ {quotation} @>
{lineAbove}let bytes () = "{bytes}"B
let numbers () = [| {array} |]

let run () =
    System.Text.Encoding.ASCII.GetString(bytes ()) + ":" + string (Array.sum (numbers ())) + ":" + sprintf "%%A" (quotation ()) + "{suffix}"
"""

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``Static data edits require a restart and unchanged data keeps its rows across a line shift`` (withHotReloadNames: bool) =
        // A byte literal, a constant array and a quotation keep their data in FieldRVA fields that
        // IlxGen names after a source line. Before the session paired these fields by data, changed
        // data kept the baseline row, so the runtime returned the old bytes.
        // The quotation stays above the inserted line: its data holds its source range.
        let moved = "// a line that moves the byte literal and the array\n"
        let source = staticDataSource "hello" "1; 2; 3; 4; 5; 6; 7"
        let baseline = source "1 + 1" "" "|1"

        runEditsAgainstFullBuilds
            withHotReloadNames
            "static-data"
            baseline
            [ source "1 + 1" moved "|2", MatchesFullBuild
              staticDataSource "HELLO" "1; 2; 3; 4; 5; 6; 7" "1 + 1" moved "|2", RequiresRestart "FieldRVA"
              source "1 + 1" moved "|3", MatchesFullBuild
              staticDataSource "hello" "1; 2; 3; 4; 5; 6; 70" "1 + 1" moved "|3", RequiresRestart "FieldRVA"
              staticDataSource "hello" "1; 2; 3; 4; 5; 6; 7; 8" "1 + 1" moved "|3", RequiresRestart "constant data of a new size"
              source "1 + 2" moved "|3", RequiresRestart "FieldRVA"
              source "1 + 1" "" "|4", MatchesFullBuild ]

    let private generatedClassSource (objectBody: string) (lambda: string) =
        $"""module Sample.Probe

let make (n: int) = {{ new System.Object() with member _.ToString() = {objectBody} }}

let numbers (xs: int list) = xs |> List.map ({lambda}) |> List.map string |> String.concat ","

let run () = (make 5).ToString() + "|" + numbers [ 1; 2; 3 ]
"""

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``Edits that change a closure or object expression class require a restart`` (withHotReloadNames: bool) =
        // An object expression that gained a capture called a constructor that the baseline class
        // does not have, and a lambda that changed its return type kept the baseline closure base type.
        runEditsAgainstFullBuilds
            withHotReloadNames
            "generated-classes"
            (generatedClassSource "\"a\"" "fun x -> x + 1")
            [ generatedClassSource "\"a\" + string n" "fun x -> x + 1", RequiresRestart "has no baseline counterpart"
              generatedClassSource "\"b\"" "fun x -> x + 1", MatchesFullBuild
              generatedClassSource "\"b\"" "fun x -> float x + 0.5", RequiresRestart "type identity"
              generatedClassSource "\"c\"" "fun x -> x + 2", MatchesFullBuild ]

    /// `run` keeps the closures that `handlers 0` returns on its first call, so after an edit it
    /// calls closures made by the baseline code. A full build of the edited source makes them anew.
    /// With `fresh`, `run` also shows, after a bar, the closures that `handlers 0` makes on this call.
    let private keptHandlersSourceWith (fresh: bool) (handlerLines: string list) =
        let handlers = handlerLines |> List.map (fun line -> "    " + line) |> String.concat "\n"

        let show (closures: string) =
            closures + " |> List.map (fun handler -> string (handler 40)) |> String.concat \",\""

        let shown =
            if fresh then
                "(" + show "kept" + ") + \"|\" + (" + show "handlers 0" + ")"
            else
                show "kept"

        $"""module Sample.Probe

let handlers (k: int) : (int -> int) list =
{handlers}

let mutable kept: (int -> int) list = []

let run () =
    if kept.IsEmpty then
        kept <- handlers 0

    {shown}
"""

    let private keptHandlersSource (handlerLines: string list) = keptHandlersSourceWith false handlerLines

    let private editBuildOf (projectBuild: bool) = if projectBuild then ProjectBuild else HotReloadBuild

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``Kept closures run their own lambda when named lambdas of the same shape are inserted, removed or moved beside them`` (projectBuild: bool) =
        // Every lambda has the same parameter, return and captured value types: only the binding
        // names tell the closure of `first` from the inserted lambda before it.
        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "named-lambda-insertion"
            (keptHandlersSource [ "let first = fun v -> v + k + 1"; "let last = fun v -> v + k + 100"; "[ first; last ]" ])
            [ keptHandlersSource
                  [ "let before = fun v -> v * k + 1"
                    "let first = fun v -> v + k + 2"
                    "let between = fun v -> v * k + 2"
                    "let last = fun v -> v + k + 200"
                    "ignore (before, between)"
                    "[ first; last ]" ],
              MatchesFullBuild
              keptHandlersSource [ "let first = fun v -> v + k + 3"; "let last = fun v -> v + k + 300"; "[ first; last ]" ],
              MatchesFullBuild
              keptHandlersSource [ "let last = fun v -> v + k + 400"; "let first = fun v -> v + k + 4"; "[ first; last ]" ],
              MatchesFullBuild ]

    /// The handler lines of g and then t, each held by an outer binding under an inner name, or none for
    /// an empty inner name. The inner name binds the lambda, or the head of a list that holds it.
    let private outerBindingLines (form: string) (bindings: (string * string * int) list) =
        [ for outer, inner, constant in bindings do
              let lambda = $"(fun v -> v + k + {constant})"

              if inner = "" then
                  yield $"let {outer} : (int -> int) list = []"
              else
                  yield $"let {outer} ="

                  if form = "direct" then
                      yield $"    let {inner} = {lambda}"
                  else
                      yield $"    let {inner} = List.head [ {lambda} ]"

                  yield $"    [ {inner} ]"
          yield "g @ t" ]

    let private outerBindingHandlers (form: string) (bindings: (string * string * int) list) =
        keptHandlersSource (outerBindingLines form bindings)

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``Kept closures stay with their outer binding when outer bindings trade places`` (projectBuild: bool) =
        // Every lambda has the same shape. Its binding name pairs each lambda with the lambda of its own
        // outer binding at the other place. When g and t also trade inner names, a place or a local name
        // does not show which lambda an old closure holds, and the edit asks for a restart.
        let handlers = outerBindingHandlers "direct"

        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "outer-binding-swap"
            (handlers [ "g", "item", 1; "t", "entry", 101 ])
            [ handlers [ "t", "entry", 102; "g", "item", 2 ], MatchesFullBuild
              handlers [ "t", "item", 103; "g", "entry", 3 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "g", "item", 4; "t", "entry", 104 ], MatchesFullBuild ]

    [<Theory>]
    [<InlineData(true, "head")>]
    [<InlineData(false, "head")>]
    [<InlineData(true, "direct")>]
    [<InlineData(false, "direct")>]
    let ``Kept closures of a lambda whose local name moves to another outer binding ask for a restart`` (projectBuild: bool, form: string) =
        let handlers = outerBindingHandlers form

        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "outer-binding-move"
            (handlers [ "g", "item", 1; "t", "", 0 ])
            [ handlers [ "g", "", 0; "t", "item", 102 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "t", "item", 103; "g", "entry", 3 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "g", "item", 4; "t", "", 0 ], MatchesFullBuild ]

    [<Theory>]
    [<InlineData("project")>]
    [<InlineData("hotreload")>]
    [<InlineData("external")>]
    let ``A lambda that a member gets after an edit removed all its lambdas takes a new closure class`` (build: string) =
        // The member keeps the closure that `run` holds, and its class keeps the code of g. The lambda
        // that t gets later takes a new class, so a fresh closure runs the code of t. A build in another
        // process gives it the name of the kept class, and the session refuses that build.
        let editBuild =
            match build with
            | "project" -> ProjectBuild
            | "hotreload" -> HotReloadBuild
            | _ -> ExternalBuild

        let handlers bindings =
            keptHandlersSourceWith true (outerBindingLines "head" bindings)

        runEditsAgainstFullBuildsWith
            editBuild
            true
            "lambda-after-removal"
            (handlers [ "g", "item", 1; "t", "", 0 ])
            [ handlers [ "g", "", 0; "t", "", 0 ], Applies "41|"
              handlers [ "g", "", 0; "t", "item", 103 ],
              (if editBuild.IsExternalBuild then
                   RequiresRestart "which no lambda of the running code or of this edit has"
               else
                   Applies "41|143") ]

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``Kept closures of lambdas with the same code ask for a restart when their outer bindings trade places`` (projectBuild: bool) =
        // g and t trade places and inner names, and their lambdas keep the same code. Nothing shows which
        // lambda an old closure holds. The pairing by place would give the class of g to the lambda of t,
        // and a later edit of t would change the closures of g. `run` shows the kept closures and, after a
        // bar, the closures that the running code makes now. A refused edit keeps the committed bodies.
        let handlers bindings =
            keptHandlersSourceWith true (outerBindingLines "head" bindings)

        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "same-code-swap"
            (handlers [ "g", "item", 1; "t", "entry", 1 ])
            [ handlers [ "g", "item", 2; "t", "entry", 2 ], MatchesFullBuild
              handlers [ "t", "item", 2; "g", "entry", 2 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "t", "item", 103; "g", "entry", 3 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "g", "item", 4; "t", "entry", 104 ], MatchesFullBuild ]

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``A kept closure follows its lambda when the edit renames the binding and keeps its uses`` (projectBuild: bool) =
        // The new name is new to the member, the lambda keeps its code, and the binding is used where it
        // was. So the closure of first belongs to the lambda of renamed, and a later edit changes it.
        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "renamed-binding"
            (keptHandlersSourceWith true [ "let first = fun v -> v + k + 1"; "[ first ]" ])
            [ keptHandlersSourceWith true [ "let renamed = fun v -> v + k + 1"; "[ renamed ]" ], MatchesFullBuild
              keptHandlersSourceWith true [ "let renamed = fun v -> v + k + 2"; "[ renamed ]" ], MatchesFullBuild ]

    /// The handler lines of two bindings named slot in one scope, in the given order. Each holds a lambda,
    /// directly or as the head of a list, and its own receiver g or t uses it.
    let private shadowedSlotLines (form: string) (blocks: (string * int) list) =
        [ for owner, constant in blocks do
              let lambda = $"(fun v -> v + k + {constant})"

              if form = "direct" then
                  yield $"let slot = {lambda}"
              else
                  yield $"let slot = List.head [ {lambda} ]"

              yield $"let {owner} = [ slot ]"
          yield "g @ t" ]

    [<Theory>]
    [<InlineData("head", true)>]
    [<InlineData("head", false)>]
    [<InlineData("direct", true)>]
    [<InlineData("direct", false)>]
    let ``Kept closures of a name bound twice in one scope stay with the receiver that uses each binding`` (form: string, projectBuild: bool) =
        // Both bindings hold their lambda at the same binding path, so the path does not tell the lambdas
        // apart, but the uses by g and t do. While each binding keeps its receiver, the bodies can change
        // apart. When the bindings trade places, the pairing by place would give the closure of g to the
        // lambda that t uses, and a later edit of that lambda would change the closure of g.
        let handlers blocks =
            keptHandlersSourceWith true (shadowedSlotLines form blocks)

        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "shadowed-slot"
            (handlers [ "g", 1; "t", 1 ])
            [ handlers [ "g", 2; "t", 2 ], MatchesFullBuild
              handlers [ "t", 2; "g", 2 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "t", 103; "g", 3 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "g", 4; "t", 104 ], MatchesFullBuild ]

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``A kept closure asks for a restart when its unchanged lambda moves to another outer binding`` (projectBuild: bool) =
        // The lambda of g moves to t with the same code, and g stays. No other lambda has that code, but
        // the code does not show that the closure of g belongs to the lambda of t. A later edit of t would
        // change the closure of g.
        let handlers bindings =
            keptHandlersSourceWith true (outerBindingLines "head" bindings)

        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "same-code-move"
            (handlers [ "g", "item", 1; "t", "", 0 ])
            [ handlers [ "g", "item", 2; "t", "", 0 ], MatchesFullBuild
              handlers [ "g", "", 0; "t", "item", 2 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "g", "", 0; "t", "item", 103 ], RequiresRestart "Changing lowered lambda shape"
              handlers [ "g", "item", 4; "t", "", 0 ], MatchesFullBuild ]

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``Anonymous lambdas of the same shape keep their closures only when the edit tells them apart`` (projectBuild: bool) =
        // After a refused or discarded edit, the next compile must name the closures as the running code does.
        let list (lambdas: string list) = "[ " + String.concat "; " lambdas + " ]"
        let first body = $"(fun v -> v + k + {body})"
        let last body = $"(fun v -> v + k + {body}00)"
        let other = "(fun v -> v * k + 7)"

        runEditsAgainstFullBuildsWith
            (editBuildOf projectBuild)
            true
            "anonymous-lambda-insertion"
            (keptHandlersSource [ list [ first 1; last 1 ] ])
            [ keptHandlersSource [ list [ first 2; other; last 2 ] ], RequiresRestart "Changing lowered lambda shape"
              keptHandlersSource [ list [ first 3; last 3 ] ], MatchesFullBuild
              keptHandlersSource [ list [ first 4 ] ], RequiresRestart "Changing lowered lambda shape"
              keptHandlersSource [ list [ first 5; last 5 ] ], MatchesFullBuild
              // The lambdas that keep their bodies tell which lambda was added or removed.
              keptHandlersSource [ $"let made = {list [ first 5; last 5 ]}"; $"ignore {other}"; "made" ], Discarded
              keptHandlersSource [ list [ first 6; last 6 ] ], MatchesFullBuild
              keptHandlersSource [ $"let made = {list [ first 6; last 6 ]}"; $"ignore {other}"; "made" ], MatchesFullBuild
              keptHandlersSource [ $"ignore {other}"; list [ first 6; last 6 ] ], RequiresRestart "Changing lowered lambda shape"
              keptHandlersSource [ list [ first 6; last 6 ] ], MatchesFullBuild ]

    [<Fact>]
    let ``A build in another process updates kept closures only when its closure classes hold their lambdas`` () =
        // Such a build names the closure classes by their place in the source, not as the running code does.
        let handlers (lines: string list) =
            keptHandlersSource [ yield! lines; "[ first; last ]" ]

        let first body = $"let first = fun v -> v + k + {body}"
        let last body = $"let last = fun v -> v + k + {body}00"

        runEditsAgainstFullBuildsWith
            ExternalBuild
            true
            "external-lambda-insertion"
            (handlers [ first 1; last 1 ])
            [ handlers [ first 2; last 2 ], MatchesFullBuild
              handlers [ "let before = fun v -> v * k + 1"; "ignore before"; first 3; last 3 ],
              RequiresRestart "holds the lambda at"
              handlers [ first 4; last 4; "let after = fun v -> v * k + 2"; "ignore after" ], MatchesFullBuild
              handlers [ first 5; last 5; "let after = fun v -> v * k + 3"; "ignore after" ], MatchesFullBuild ]
