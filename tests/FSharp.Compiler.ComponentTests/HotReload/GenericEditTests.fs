#nowarn "57" // experimental FCS hot reload session API

namespace FSharp.Compiler.ComponentTests.HotReload

// Generic method and generic-type-member edits.
//
// C# reference templates (csharp_enc_reference `generics` scenarios, Roslyn
// EmitDifference; mdv recordings in hot_reload_poc/src/csharp_enc_reference):
//   - generic method body update: MethodDef update only; GenericParam rows are
//     BASELINE rows and are NOT re-emitted; locals signature uses MVAR (!!0).
//   - generic class member body update: MethodDef update; own-field access goes
//     through a MemberRef parented by the TypeSpec self-instantiation
//     (Container`1<!0>); no GenericParam rows.
//   - adding a method to a generic class: ordinary (TypeDef, AddMethod) pair;
//     no GenericParam rows (the added method's signature simply uses VAR).
//   - adding a GENERIC method: AddMethod pair + a GenericParam row logged as a
//     plain Default EncLog entry, present in EncMap as an add.

open System
open System.Collections.Immutable
open System.IO
open System.Reflection
open System.Reflection.Metadata
open System.Reflection.Metadata.Ecma335
open System.Runtime.Loader
open Xunit

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.HotReload
open FSharp.Compiler.Text
open Internal.Utilities
open FSharp.Test
open FSharp.Test.Utilities

[<Collection(nameof NotThreadSafeResourceCollection)>]
module GenericEditTests =

    /// Snapshot of the project's CURRENT on-disk state (snapshots are immutable and
    /// content-versioned, so each edit needs a fresh one).
    let private snapshotOf (projectOptions: FSharpProjectOptions) =
        FSharpProjectSnapshot.FromOptions(projectOptions, DocumentSource.FileSystem)
        |> Async.RunSynchronouslyImmediate

    /// The full capability set advertised by current CoreCLR runtimes, including the
    /// generic-edit capabilities (MetadataUpdater.GetCapabilities()). Sourced from the
    /// compiler's single source of truth so it can never drift from the enum.
    let private fullCapabilities = EditAndContinueCapabilities.AllNames

    /// Minimal set for a method-body edit of a generic function or a member of a generic
    /// type (no member added): updating in a generic context needs GenericUpdateMethod.
    let private genericBodyUpdateCapabilities = [ "Baseline"; "GenericUpdateMethod" ]

    /// Minimal set for ADDING a generic method/function (or a method to a generic class):
    /// the addition needs AddMethodToExistingType for the method itself plus
    /// GenericAddMethodToExistingType for the generic context.
    let private genericAddMethodCapabilities =
        [ "Baseline"; "AddMethodToExistingType"; "GenericAddMethodToExistingType" ]

    /// Compiles `baselineSource`, starts a hot reload session with the given
    /// capabilities, loads the baseline assembly, asserts via `verify` (generation 0),
    /// then for each (updatedSource, verify) generation: recompiles, emits the delta,
    /// applies it with MetadataUpdater.ApplyUpdate and asserts `verify` again.
    /// `diskStartedSession` simulates the dotnet-watch topology: ALL in-process session
    /// state left by the baseline capture compile is dropped before the session starts,
    /// so the on-disk dll + pdb are the only baseline inputs.
    let private applyGenerationsAndVerifyCore
        (diskStartedSession: bool)
        (capabilities: string list)
        (testLabel: string)
        (baselineSource: string)
        (verifyBaseline: Assembly -> unit)
        (generations: (string * (Assembly -> unit)) list)
        =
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

            use session = checker.CreateHotReloadSession(capabilities = capabilities)

            let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-generic-edits", Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(projectDir) |> ignore
            let fsPath = Path.Combine(projectDir, "Library.fs")
            let dllPath = Path.Combine(projectDir, "Library.dll")
            let runtimeDllPath = Path.Combine(projectDir, "Library.runtime.dll")
            let loadContext = new AssemblyLoadContext($"fsharp-hotreload-generic-{Guid.NewGuid():N}", isCollectible = true)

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

                let compileOnce (label: string) (options: FSharpProjectOptions) =
                    let diagnostics, _ =
                        checker.Compile(Array.concat [ [| "fsc.exe" |]; options.OtherOptions; options.SourceFiles ])
                        |> Async.RunSynchronouslyImmediate

                    let errors =
                        diagnostics
                        |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                    if errors.Length > 0 then
                        failwithf "[%s] %s compilation failed: %A" testLabel label (errors |> Array.map (fun d -> d.Message))

                compileOnce "baseline" projectOptions

                if diskStartedSession then
                    // Simulate the process boundary (dotnet-watch topology): drop ALL
                    // in-process session state the capture compile created so the session
                    // is reconstructed from the on-disk dll + pdb only.
                    FSharpEditAndContinueLanguageService.Instance.ResetSessionState()

                    match FSharpEditAndContinueLanguageService.Instance.TryGetSession() with
                    | ValueSome _ -> failwithf "[%s] expected no in-process session after the reset." testLabel
                    | ValueNone -> ()

                match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "[%s] failed to start hot reload session: %A" testLabel error
                | Ok () -> ()

                File.Copy(dllPath, runtimeDllPath, true)
                let pdbPath = Path.ChangeExtension(dllPath, ".pdb")
                if File.Exists(pdbPath) then
                    File.Copy(pdbPath, Path.ChangeExtension(runtimeDllPath, ".pdb"), true)

                let assembly = loadContext.LoadFromAssemblyPath(runtimeDllPath)
                verifyBaseline assembly

                let updatedOptions =
                    { projectOptions with
                        OtherOptions =
                            projectOptions.OtherOptions
                            |> Array.filter (fun opt ->
                                not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase))) }

                for updatedSource, verifyUpdated in generations do
                    File.WriteAllText(fsPath, updatedSource)
                    checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
                    compileOnce "updated" updatedOptions

                    match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                    | Error error -> failwithf "[%s] EmitDelta failed: %A" testLabel error
                    | Ok delta ->
                        Assert.NotEmpty(delta.Metadata)
                        let pdbBytes = delta.Pdb |> Option.defaultValue Array.empty
                        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata.AsSpan(), delta.IL.AsSpan(), pdbBytes.AsSpan())
                        // The runtime applied the update; commit so the next generation
                        // diffs against this one (the session entity defers commits).
                        session.Commit()
                        verifyUpdated assembly
            finally
                try loadContext.Unload() with _ -> ()
                try checker.InvalidateAll() with _ -> ()
                try Directory.Delete(projectDir, true) with _ -> ()

    let private applyGenerationsAndVerify capabilities testLabel baselineSource verifyBaseline generations =
        applyGenerationsAndVerifyCore false capabilities testLabel baselineSource verifyBaseline generations

    /// Compiles `baselineSource`, starts a session with the given capabilities, applies
    /// `updatedSource` and hands the EmitDelta result to `handleResult`.
    let private emitDeltaAndHandleResult
        (capabilities: string list)
        (testLabel: string)
        (baselineSource: string)
        (updatedSource: string)
        (handleResult: Result<FSharpHotReloadDelta, FSharpHotReloadError> -> unit)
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

        use session = checker.CreateHotReloadSession(capabilities = capabilities)

        let projectDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-generic-edits", Guid.NewGuid().ToString("N"))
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

            let compileOnce (label: string) (options: FSharpProjectOptions) =
                let diagnostics, _ =
                    checker.Compile(Array.concat [ [| "fsc.exe" |]; options.OtherOptions; options.SourceFiles ])
                    |> Async.RunSynchronouslyImmediate

                let errors =
                    diagnostics
                    |> Array.filter (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

                if errors.Length > 0 then
                    failwithf "[%s] %s compilation failed: %A" testLabel label (errors |> Array.map (fun d -> d.Message))

            compileOnce "baseline" projectOptions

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

            compileOnce "updated" updatedOptions

            session.EmitDelta(snapshotOf projectOptions)
            |> Async.RunSynchronouslyImmediate
            |> handleResult
        finally
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

    /// Asserts EmitDelta fails with a message containing every fragment of
    /// `expectedMessageParts`.
    let private emitDeltaAndExpectUnsupported
        (capabilities: string list)
        (testLabel: string)
        (baselineSource: string)
        (updatedSource: string)
        (expectedMessageParts: string list)
        =
        emitDeltaAndHandleResult capabilities testLabel baselineSource updatedSource (fun result ->
            match result with
            | Ok _ -> failwithf "[%s] expected EmitDelta to fail, but it succeeded." testLabel
            | Error error ->
                let message = string error

                for part in expectedMessageParts do
                    Assert.Contains(part, message))

    /// Asserts EmitDelta succeeds and hands the delta to `inspect`.
    let private emitDeltaAndInspect
        (capabilities: string list)
        (testLabel: string)
        (baselineSource: string)
        (updatedSource: string)
        (inspect: FSharpHotReloadDelta -> unit)
        =
        emitDeltaAndHandleResult capabilities testLabel baselineSource updatedSource (fun result ->
            match result with
            | Error error -> failwithf "[%s] EmitDelta failed: %A" testLabel error
            | Ok delta -> inspect delta)

    // -----------------------------------------------------------------------------
    // Sources
    // -----------------------------------------------------------------------------

    let private genericFunctionBaseline =
        """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) = "Hello " + value.ToString()
"""

    let private genericClassBaseline =
        """
namespace Sample

type Container<'T>(value: 'T) =
    member _.Describe() = "Hello " + value.ToString()
"""

    let private invokeDescribe (assembly: Assembly) (expected: string) =
        let libType = assembly.GetType("Sample.Lib", throwOnError = true)
        let methodDef = libType.GetMethod("describe", BindingFlags.Public ||| BindingFlags.Static)

        let forInt = methodDef.MakeGenericMethod(typeof<int>)
        Assert.Equal(expected + "42", forInt.Invoke(null, [| box 42 |]) :?> string)

        let forString = methodDef.MakeGenericMethod(typeof<string>)
        Assert.Equal(expected + "watch", forString.Invoke(null, [| box "watch" |]) :?> string)

    let private invokeContainerDescribe (assembly: Assembly) (expected: string) =
        let containerDef = assembly.GetType("Sample.Container`1", throwOnError = true)

        let intContainer = Activator.CreateInstance(containerDef.MakeGenericType(typeof<int>), box 42)
        let describeInt = intContainer.GetType().GetMethod("Describe")
        Assert.Equal(expected + "42", describeInt.Invoke(intContainer, [||]) :?> string)

        let stringContainer = Activator.CreateInstance(containerDef.MakeGenericType(typeof<string>), box "watch")
        let describeString = stringContainer.GetType().GetMethod("Describe")
        Assert.Equal(expected + "watch", describeString.Invoke(stringContainer, [||]) :?> string)

    // -----------------------------------------------------------------------------
    // Probes / runtime tests
    // -----------------------------------------------------------------------------

    [<Fact>]
    let ``ApplyUpdate succeeds for generic module function body edit`` () =
        let updated = genericFunctionBaseline.Replace("Hello ", "Welcome ")

        applyGenerationsAndVerify
            genericBodyUpdateCapabilities
            "generic-function-body-edit"
            genericFunctionBaseline
            (fun assembly -> invokeDescribe assembly "Hello ")
            [ updated, (fun assembly -> invokeDescribe assembly "Welcome ") ]

    [<Fact>]
    let ``ApplyUpdate succeeds for generic class member body edit`` () =
        let updated = genericClassBaseline.Replace("Hello ", "Welcome ")

        applyGenerationsAndVerify
            genericBodyUpdateCapabilities
            "generic-class-member-body-edit"
            genericClassBaseline
            (fun assembly -> invokeContainerDescribe assembly "Hello ")
            [ updated, (fun assembly -> invokeContainerDescribe assembly "Welcome ") ]

    [<Fact>]
    let ``ApplyUpdate succeeds for generic body edits across generations with new instantiations`` () =
        // Generation 1 body-edits the prefix; generation 2 additionally calls a generic
        // instantiation (List.replicate<'T>, a MethodSpec with an MVAR instantiation blob)
        // that the baseline body never referenced, exercising generic-context signature
        // remapping in the delta (the content-validated MethodSpec/TypeSpec machinery).
        let generation1 = genericFunctionBaseline.Replace("Hello ", "Welcome ")

        let generation2 =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) =
        let count = List.replicate 2 value |> List.length
        "Welcome x" + count.ToString() + " " + value.ToString()
"""

        applyGenerationsAndVerify
            genericBodyUpdateCapabilities
            "generic-function-multi-generation"
            genericFunctionBaseline
            (fun assembly -> invokeDescribe assembly "Hello ")
            [ generation1, (fun assembly -> invokeDescribe assembly "Welcome ")
              generation2, (fun assembly -> invokeDescribe assembly "Welcome x2 ") ]

    [<Fact>]
    let ``ApplyUpdate succeeds for added generic module function`` () =
        // The added method is generic: the delta must carry a GenericParam row for 'T
        // (and one per typar) parented to the NEW MethodDef row — the C# reference
        // template ('generic_method_add') shape. Without those rows the added method's
        // metadata is corrupt (MakeGenericMethod throws).
        let updated =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) = "Hello " + value.ToString()
    let pair (x: 'a) (y: 'b) = (x, y)
"""

        applyGenerationsAndVerify
            genericAddMethodCapabilities
            "added-generic-function"
            genericFunctionBaseline
            (fun assembly -> invokeDescribe assembly "Hello ")
            [ updated,
              (fun assembly ->
                  // Baseline members still work after the update.
                  invokeDescribe assembly "Hello "
                  let libType = assembly.GetType("Sample.Lib", throwOnError = true)
                  let pairDef = libType.GetMethod("pair", BindingFlags.Public ||| BindingFlags.Static)
                  Assert.True(pairDef.IsGenericMethodDefinition)

                  let genericArgs = pairDef.GetGenericArguments()
                  Assert.Equal(2, genericArgs.Length)
                  Assert.Equal("a", genericArgs.[0].Name)
                  Assert.Equal("b", genericArgs.[1].Name)

                  let forIntString = pairDef.MakeGenericMethod(typeof<int>, typeof<string>)
                  let result = forIntString.Invoke(null, [| box 1; box "a" |]) :?> int * string
                  Assert.Equal((1, "a"), result)

                  let forStringInt = pairDef.MakeGenericMethod(typeof<string>, typeof<int>)
                  let result2 = forStringInt.Invoke(null, [| box "b"; box 2 |]) :?> string * int
                  Assert.Equal(("b", 2), result2)) ]

    [<Fact>]
    let ``ApplyUpdate succeeds for method added to generic class`` () =
        // The added method itself is NOT generic; its signature references the declaring
        // type's VAR (!0) and its body reaches the field through the TypeSpec
        // self-instantiation MemberRef. The C# reference template ('generic_class_add')
        // shows an ordinary AddMethod pair with NO GenericParam rows.
        let updated =
            """
namespace Sample

type Container<'T>(value: 'T) =
    member _.Describe() = "Hello " + value.ToString()
    member _.DescribeAgain() = "Again " + value.ToString()
"""

        applyGenerationsAndVerify
            genericAddMethodCapabilities
            "added-method-on-generic-class"
            genericClassBaseline
            (fun assembly -> invokeContainerDescribe assembly "Hello ")
            [ updated,
              (fun assembly ->
                  invokeContainerDescribe assembly "Hello "
                  let containerDef = assembly.GetType("Sample.Container`1", throwOnError = true)

                  let intContainer = Activator.CreateInstance(containerDef.MakeGenericType(typeof<int>), box 42)
                  let describeAgain = intContainer.GetType().GetMethod("DescribeAgain")
                  Assert.Equal("Again 42", describeAgain.Invoke(intContainer, [||]) :?> string)

                  let stringContainer = Activator.CreateInstance(containerDef.MakeGenericType(typeof<string>), box "watch")
                  let describeAgainString = stringContainer.GetType().GetMethod("DescribeAgain")
                  Assert.Equal("Again watch", describeAgainString.Invoke(stringContainer, [||]) :?> string)) ]

    [<Fact>]
    let ``ApplyUpdate succeeds for added lambda creating a generic closure class`` () =
        // The added lambda lives inside a generic member and mentions 'T, so its closure
        // class is generic over 'T: the delta's new TypeDef row carries a GenericParam
        // row (TypeOrMethodDef owner, TypeDef tag).
        // The baseline member already contains one lambda (the occurrence mapping needs a
        // baseline chain table for the member; first-lambda members stay fail-closed).
        let baseline =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) =
        let format = fun (x: 'T) -> "Hello " + x.ToString()
        format value
"""

        let updated =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) =
        let format = fun (x: 'T) -> "Hello " + x.ToString()
        let again = fun (x: 'T) -> " and again " + x.ToString()
        format value + again value
"""

        applyGenerationsAndVerify
            [ "Baseline"; "AddMethodToExistingType"; "GenericUpdateMethod"; "NewTypeDefinition" ]
            "added-generic-closure-class"
            baseline
            (fun assembly -> invokeDescribe assembly "Hello ")
            [ updated,
              (fun assembly ->
                  let libType = assembly.GetType("Sample.Lib", throwOnError = true)
                  let methodDef = libType.GetMethod("describe", BindingFlags.Public ||| BindingFlags.Static)

                  let forInt = methodDef.MakeGenericMethod(typeof<int>)
                  Assert.Equal("Hello 42 and again 42", forInt.Invoke(null, [| box 42 |]) :?> string)

                  let forString = methodDef.MakeGenericMethod(typeof<string>)
                  Assert.Equal("Hello watch and again watch", forString.Invoke(null, [| box "watch" |]) :?> string)) ]

    [<Fact>]
    let ``Added generic function delta matches the C# GenericParam template shape`` () =
        // Recorded C# reference (csharp_enc_reference 'generic_method_add', Roslyn
        // EmitDifference): EncLog carries (TypeDef, AddMethod) + (MethodDef, Default)
        // followed later by a plain (GenericParam, Default) entry; EncMap lists the
        // GenericParam row as an add. A generic body UPDATE must carry NO GenericParam
        // rows (they are baseline rows).
        let updated =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) = "Hello " + value.ToString()
    let pair (x: 'a) (y: 'b) = (x, y)
"""

        emitDeltaAndInspect
            genericAddMethodCapabilities
            "added-generic-function-template"
            genericFunctionBaseline
            updated
            (fun delta ->
                use provider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.ToImmutableArray(delta.Metadata: byte[]))
                let reader = provider.GetMetadataReader()

                let encLog =
                    reader.GetEditAndContinueLogEntries()
                    |> Seq.map (fun entry ->
                        let typ, row = MetadataTokens.GetToken entry.Handle >>> 24, MetadataTokens.GetRowNumber entry.Handle
                        typ, row, entry.Operation)
                    |> Seq.toList

                // AddMethod parent pair for the added generic method.
                Assert.Contains(
                    encLog,
                    fun (table, _, op) -> table = 0x02 && op = System.Reflection.Metadata.Ecma335.EditAndContinueOperation.AddMethod
                )

                // Plain Default GenericParam entries, one per typar of 'pair'.
                let genericParamEntries =
                    encLog
                    |> List.filter (fun (table, _, op) ->
                        table = 0x2A && op = System.Reflection.Metadata.Ecma335.EditAndContinueOperation.Default)

                Assert.Equal(2, genericParamEntries.Length)

                // EncMap lists the same GenericParam rows (token-sorted adds).
                let encMapGenericParams =
                    reader.GetEditAndContinueMapEntries()
                    |> Seq.map MetadataTokens.GetToken
                    |> Seq.filter (fun token -> token >>> 24 = 0x2A)
                    |> Seq.toList

                Assert.Equal(2, encMapGenericParams.Length)

                // The GenericParam rows are physically present in the delta tables.
                Assert.Equal(2, reader.GetTableRowCount(TableIndex.GenericParam)))

    [<Fact>]
    let ``Generic body update delta carries no GenericParam rows`` () =
        let updated = genericFunctionBaseline.Replace("Hello ", "Welcome ")

        emitDeltaAndInspect
            genericBodyUpdateCapabilities
            "generic-body-update-template"
            genericFunctionBaseline
            updated
            (fun delta ->
                use provider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.ToImmutableArray(delta.Metadata: byte[]))
                let reader = provider.GetMetadataReader()
                // C# template parity: GenericParam rows of UPDATED methods are baseline
                // rows and are never re-emitted.
                Assert.Equal(0, reader.GetTableRowCount(TableIndex.GenericParam)))

    [<Fact>]
    let ``EmitDelta rejects added generic function without GenericAddMethodToExistingType`` () =
        let updated =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) = "Hello " + value.ToString()
    let pair (x: 'a) (y: 'b) = (x, y)
"""

        emitDeltaAndExpectUnsupported
            [ "Baseline"; "AddMethodToExistingType"; "GenericUpdateMethod" ]
            "added-generic-function-no-capability"
            genericFunctionBaseline
            updated
            [ "GenericAddMethodToExistingType" ]

    [<Fact>]
    let ``ApplyUpdate succeeds for added generic function with constrained typar`` () =
        // The writer emits GenericParamConstraint rows (C# reference template
        // 'generic_constraint_add': a plain Default entry trailing the GenericParam
        // entry, EncMap add, Owner = the new GenericParam row, Constraint = the
        // interface TypeRef). Previously this failed closed.
        let updated =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) = "Hello " + value.ToString()
    let dispose<'T when 'T :> System.IDisposable> (x: 'T) =
        x.Dispose()
        "disposed"
"""

        applyGenerationsAndVerify
            genericAddMethodCapabilities
            "added-constrained-generic-function"
            genericFunctionBaseline
            (fun assembly -> invokeDescribe assembly "Hello ")
            [ updated,
              (fun assembly ->
                  let libType = assembly.GetType("Sample.Lib", throwOnError = true)
                  let disposeDef = libType.GetMethod("dispose", BindingFlags.Public ||| BindingFlags.Static)
                  Assert.True(disposeDef.IsGenericMethodDefinition)

                  // The constraint row is live metadata: reflection reports the
                  // IDisposable constraint on the added method's type parameter.
                  let typar = Assert.Single(disposeDef.GetGenericArguments())
                  let constraints = typar.GetGenericParameterConstraints()
                  Assert.Contains(typeof<System.IDisposable>, constraints)

                  // And the constrained method executes.
                  let stream = new System.IO.MemoryStream()
                  let forStream = disposeDef.MakeGenericMethod(typeof<System.IO.MemoryStream>)
                  Assert.Equal("disposed", forStream.Invoke(null, [| box stream |]) :?> string)) ]

    [<Fact>]
    let ``EmitDelta rejects generic body edit without GenericUpdateMethod capability`` () =
        // Roslyn parity: updating a generic method requires the GenericUpdateMethod
        // runtime capability; a baseline-only session reports the rude edit naming it.
        let updated = genericFunctionBaseline.Replace("Hello ", "Welcome ")

        emitDeltaAndExpectUnsupported
            [ "Baseline" ]
            "generic-function-body-edit-no-capability"
            genericFunctionBaseline
            updated
            [ "GenericUpdateMethod" ]

    [<Fact>]
    let ``Disk-started session applies a generic method body edit`` () =
        // dotnet-watch topology: the session is reconstructed from the on-disk dll + pdb
        // only (no in-process baseline state) and a generic method body edit applies.
        let updated = genericFunctionBaseline.Replace("Hello ", "Welcome ")

        applyGenerationsAndVerifyCore
            true
            genericBodyUpdateCapabilities
            "disk-started-generic-body-edit"
            genericFunctionBaseline
            (fun assembly -> invokeDescribe assembly "Hello ")
            [ updated, (fun assembly -> invokeDescribe assembly "Welcome ") ]

    [<Fact>]
    let ``Disk-started session applies an added generic module function`` () =
        let updated =
            """
namespace Sample

module Lib =
    let describe<'T> (value: 'T) = "Hello " + value.ToString()
    let pair (x: 'a) (y: 'b) = (x, y)
"""

        applyGenerationsAndVerifyCore
            true
            genericAddMethodCapabilities
            "disk-started-added-generic-function"
            genericFunctionBaseline
            (fun assembly -> invokeDescribe assembly "Hello ")
            [ updated,
              (fun assembly ->
                  let libType = assembly.GetType("Sample.Lib", throwOnError = true)
                  let pairDef = libType.GetMethod("pair", BindingFlags.Public ||| BindingFlags.Static)
                  Assert.True(pairDef.IsGenericMethodDefinition)
                  let forIntString = pairDef.MakeGenericMethod(typeof<int>, typeof<string>)
                  let result = forIntString.Invoke(null, [| box 1; box "a" |]) :?> int * string
                  Assert.Equal((1, "a"), result)) ]

    let private typeFunctionBaseline =
        """
namespace Sample

module Lib =
    let typeName<'T> = typeof<'T>.Name
"""

    let private invokeTypeName (assembly: Assembly) (expected: string) =
        let libType = assembly.GetType("Sample.Lib", throwOnError = true)
        let typeNameDef = libType.GetMethod("typeName", BindingFlags.Public ||| BindingFlags.Static)
        Assert.True(typeNameDef.IsGenericMethodDefinition)
        Assert.Equal(expected, typeNameDef.MakeGenericMethod(typeof<int>).Invoke(null, [||]) :?> string)

    [<Fact>]
    let ``ApplyUpdate succeeds for a type function body edit`` () =
        // A type function is a generic method that runs on every call, not a one-time initializer.
        applyGenerationsAndVerify
            genericBodyUpdateCapabilities
            "type-function-body-edit"
            typeFunctionBaseline
            (fun assembly -> invokeTypeName assembly "Int32")
            [ typeFunctionBaseline.Replace(".Name", ".FullName"), (fun assembly -> invokeTypeName assembly "System.Int32") ]

    let private functionValueBaseline =
        """
namespace Sample

module Lib =
    let addTo = List.map ((+) 1)
    let run () = addTo [ 1; 2 ] |> List.sum
"""

    [<Fact>]
    let ``EmitDelta rejects an edit to a function-typed module value`` () =
        // IlxGen stores 'addTo' in a static field that the module initializer sets once, so an
        // edit to its initializer cannot take effect in the running process.
        emitDeltaAndExpectUnsupported
            fullCapabilities
            "function-typed-value-edit"
            functionValueBaseline
            (functionValueBaseline.Replace("((+) 1)", "((+) 2)"))
            [ "initializer that already ran" ]

    let private genericParameterAttributeSource (attributeValue: string) (greeting: string) =
        $"""
namespace Sample

[<System.AttributeUsage(System.AttributeTargets.GenericParameter)>]
type P(value: string) =
    inherit System.Attribute()
    member _.Value = value

module Lib =
    let describe<[<P("{attributeValue}")>] 'T> (value: 'T) = "{greeting}" + value.ToString()

type Container<[<P("{attributeValue}")>] 'T>(value: 'T) =
    member _.Describe() = "{greeting}" + value.ToString()
"""

    [<Fact>]
    let ``EmitDelta rejects a generic parameter attribute edit with every runtime capability`` () =
        // ChangeCustomAttributes is granted, but the delta writer emits no GenericParam or
        // GenericParam-parented CustomAttribute rows, so the attribute edit needs a restart.
        emitDeltaAndExpectUnsupported
            fullCapabilities
            "generic-parameter-attribute-edit"
            (genericParameterAttributeSource "a" "Hello ")
            (genericParameterAttributeSource "b" "Hello ")
            [ "FSHRDL001"; "Changing the signature of"; "describe"; "FSHRDL003"; "Changing the representation of"; "Container" ]

    [<Fact>]
    let ``ApplyUpdate succeeds for body edits beside generic parameter attributes`` () =
        let verify (expected: string) (assembly: Assembly) =
            invokeDescribe assembly expected
            invokeContainerDescribe assembly expected

        applyGenerationsAndVerify
            genericBodyUpdateCapabilities
            "generic-parameter-attribute-body-edit"
            (genericParameterAttributeSource "a" "Hello ")
            (verify "Hello ")
            [ genericParameterAttributeSource "a" "Welcome ", verify "Welcome " ]

    /// 'deep' nests 300 additions to the left, which is past the nesting depth that edit
    /// classification supports.
    let private deepExpressionSource (lastTerm: int) (step: int) =
        "\nmodule Library\n\nlet deep (x: int) = x"
        + String.replicate 299 " + 1"
        + $" + {lastTerm}\nlet other () = List.map (fun z -> z + {step}) [ 1 ]\n"

    [<Fact>]
    let ``EmitDelta requires restart for edits in a file with an expression past the depth budget`` () =
        let expected = [ "FSHRDL099"; "Expression identity exceeded the supported nesting depth." ]

        emitDeltaAndExpectUnsupported
            fullCapabilities
            "deep-expression-edit"
            (deepExpressionSource 1 1)
            (deepExpressionSource 2 1)
            expected

        emitDeltaAndExpectUnsupported
            fullCapabilities
            "edit-beside-deep-expression"
            (deepExpressionSource 1 1)
            (deepExpressionSource 1 2)
            expected

    let private byrefParameterSource (kind: string) (increment: int) =
        $"""
module Library

type C() =
    member _.M(x: {kind}<int>) = x + {increment}

let call () =
    let mutable v = 41
    C().M(&v)
"""

    let private byrefReturnSource (kind: string) =
        $"""
module Library

type C() =
    static let mutable v = 41
    member _.M() : {kind}<int> = &v

let call () = C().M() + 1
"""

    [<Fact>]
    let ``EmitDelta requires restart for a byref kind change`` () =
        // Before this check, an inref to byref parameter edit applied as a body update and left the
        // [In] flag and IsReadOnlyAttribute on the parameter, and a return edit added a second M.
        let expected = [ "FSHRDL001"; "Changing the signature of"; "M" ]

        emitDeltaAndExpectUnsupported
            fullCapabilities
            "byref-parameter-kind"
            (byrefParameterSource "inref" 1)
            (byrefParameterSource "byref" 1)
            expected

        emitDeltaAndExpectUnsupported
            fullCapabilities
            "outref-parameter-kind"
            ((byrefParameterSource "outref" 1).Replace("x + 1", "x <- 1"))
            ((byrefParameterSource "byref" 1).Replace("x + 1", "x <- 1"))
            expected

        emitDeltaAndExpectUnsupported fullCapabilities "byref-return-kind" (byrefReturnSource "inref") (byrefReturnSource "byref") expected

    [<Fact>]
    let ``ApplyUpdate succeeds for a body edit of a member with an inref parameter`` () =
        let verify (expected: int) (assembly: Assembly) =
            let library = assembly.GetType("Library", throwOnError = true)
            Assert.Equal(expected, library.GetMethod("call").Invoke(null, [||]) :?> int)

            let parameter = assembly.GetType("Library+C", throwOnError = true).GetMethod("M").GetParameters()[0]
            Assert.True(parameter.IsIn)

        applyGenerationsAndVerify
            [ "Baseline" ]
            "inref-parameter-body-edit"
            (byrefParameterSource "inref" 1)
            (verify 42)
            [ byrefParameterSource "inref" 2, verify 43 ]

    [<Fact>]
    let ``ApplyUpdate succeeds for added type functions with method capabilities only`` () =
        // IlxGen emits a type function as a generic method with no field and no accessor, so the
        // insert needs no field capability. 'g' calls each one with a reference and a value type.
        let verify (expected: int) (assembly: Assembly) =
            let library = assembly.GetType("Library", throwOnError = true)
            Assert.Equal(expected, library.GetMethod("g").Invoke(null, [||]) :?> int)

        applyGenerationsAndVerify
            genericAddMethodCapabilities
            "added-type-functions"
            "\nmodule Library\n\nlet g () = 1\n"
            (verify 1)
            [
                """
module Library

let empty<'T> : 'T list = []
let typeName<'T> = typeof<'T>.Name

let g () =
    List.length empty<string> + List.length empty<System.Guid> + typeName<int>.Length + typeName<System.Guid>.Length
""",
                verify 9
            ]
