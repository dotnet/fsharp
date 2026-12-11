#nowarn "57"

namespace FSharp.Compiler.Service.Tests.HotReload

open System
open System.IO
open System.Reflection.Metadata
open System.Reflection.Metadata.Ecma335
open System.Reflection.PortableExecutable
open Xunit

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Text
open FSharp.Test
open FSharp.Test.Utilities

open FSharp.Compiler.Service.Tests.Common

/// Coverage for sequence-point line updates for line-shift edits, and active statement
/// remapping (remap to new span / MethodUpToDate / rude edits) for emitted deltas.
[<Collection(nameof NotThreadSafeResourceCollection)>]
module ActiveStatementTests =

    let private createChecker () =
        FSharpChecker.Create(
            keepAssemblyContents = true,
            keepAllBackgroundResolutions = false,
            keepAllBackgroundSymbolUses = false,
            enableBackgroundItemKeyStoreAndSemanticClassification = false,
            enablePartialTypeChecking = false,
            captureIdentifiersWhenParsing = false,
            useTransparentCompiler = CompilerAssertHelpers.UseTransparentCompiler
        )

    /// Snapshot of the project's CURRENT on-disk state (snapshots are immutable and
    /// content-versioned, so each edit needs a fresh one).
    let private snapshotOf (projectOptions: FSharpProjectOptions) =
        FSharpProjectSnapshot.FromOptions(projectOptions, DocumentSource.FileSystem)
        |> Async.RunSynchronouslyImmediate

    let private prepareProjectOptions
        (checker: FSharpChecker)
        (fsPath: string)
        (dllPath: string)
        (source: string)
        =
        let projectOptions, _ =
            checker.GetProjectOptionsFromScript(
                fsPath,
                SourceText.ofString source,
                assumeDotNetFramework = false,
                useSdkRefs = true,
                useFsiAuxLib = false
            )
            |> Async.RunSynchronouslyImmediate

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

    let private compileProjectCore
        (checker: FSharpChecker)
        (projectOptions: FSharpProjectOptions)
        (includeHotReloadCapture: bool)
        =
        let options =
            if includeHotReloadCapture then
                projectOptions.OtherOptions
            else
                // Rebuilds of EDITS must not recapture an in-process baseline.
                projectOptions.OtherOptions
                |> Array.filter (fun opt ->
                    not (opt.StartsWith("--test:HotReloadDeltas", StringComparison.OrdinalIgnoreCase)))

        let argv =
            Array.concat [ [| "fsc.exe" |]; options; projectOptions.SourceFiles ]

        let diagnostics, exOpt = checker.Compile(argv) |> Async.RunSynchronouslyImmediate

        let errors =
            diagnostics
            |> Array.filter (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error)

        match errors, exOpt with
        | [||], None -> ()
        | errs, _ -> failwithf "Compilation failed: %A" (errs |> Array.map (fun d -> d.Message))

    let private compileBaseline (checker: FSharpChecker) (projectOptions: FSharpProjectOptions) =
        compileProjectCore checker projectOptions true

    let private compileUpdate (checker: FSharpChecker) (projectOptions: FSharpProjectOptions) =
        compileProjectCore checker projectOptions false

    let private getMethodToken (dllPath: string) (declaringType: string) (methodName: string) =
        use peReader = new PEReader(File.OpenRead(dllPath))
        let metadataReader = peReader.GetMetadataReader()

        metadataReader.MethodDefinitions
        |> Seq.tryPick (fun handle ->
            let methodDef = metadataReader.GetMethodDefinition(handle)
            let typeDef = metadataReader.GetTypeDefinition(methodDef.GetDeclaringType())

            if
                metadataReader.GetString(typeDef.Name) = declaringType
                && metadataReader.GetString(methodDef.Name) = methodName
            then
                Some(MetadataTokens.GetToken(EntityHandle.op_Implicit handle))
            else
                None)
        |> Option.defaultWith (fun () -> failwithf "Method %s::%s not found in %s" declaringType methodName dllPath)

    let private getModuleId (dllPath: string) =
        use peReader = new PEReader(File.OpenRead(dllPath))
        let metadataReader = peReader.GetMetadataReader()
        metadataReader.GetGuid(metadataReader.GetModuleDefinition().Mvid)

    /// Independent decode of a portable PDB's visible sequence points (offset plus zero-based
    /// span, Roslyn SourceSpan convention), keyed by MethodDebugInformation row id.
    let private decodeVisibleSequencePoints (pdbBytes: byte[]) =
        use provider =
            MetadataReaderProvider.FromPortablePdbImage(
                System.Collections.Immutable.ImmutableArray.CreateRange pdbBytes
            )

        let reader = provider.GetMetadataReader()

        [ for rowId in 1 .. reader.MethodDebugInformation.Count do
              let handle = MetadataTokens.MethodDebugInformationHandle rowId
              let info = reader.GetMethodDebugInformation(handle)

              if not info.SequencePointsBlob.IsNil then
                  let points =
                      info.GetSequencePoints()
                      |> Seq.filter (fun sp -> not sp.IsHidden)
                      |> Seq.map (fun sp ->
                          sp.Offset,
                          { StartLine = sp.StartLine - 1
                            StartColumn = sp.StartColumn - 1
                            EndLine = sp.EndLine - 1
                            EndColumn = sp.EndColumn - 1 })
                      |> List.ofSeq

                  if not points.IsEmpty then
                      yield rowId, points ]
        |> Map.ofList

    let private mkActiveStatement
        (moduleId: Guid)
        (methodToken: int)
        (ilOffset: int)
        (frameKind: FSharpActiveStatementFrameKind)
        =
        { ActiveInstruction =
            { Method = { ModuleId = moduleId; Token = methodToken; Version = 1 }
              ILOffset = ilOffset }
          DocumentName = None
          SourceSpan =
            { StartLine = 0
              StartColumn = 0
              EndLine = 0
              EndColumn = 0 }
          Flags =
            { FrameKind = frameKind
              IsMethodUpToDate = true
              IsPartiallyExecuted = false
              IsNonUserCode = false
              IsStale = false } }

    let private withProject (testName: string) (action: string -> string -> unit) =
        let projectDir =
            Path.Combine(Path.GetTempPath(), testName, Guid.NewGuid().ToString("N"))

        Directory.CreateDirectory(projectDir) |> ignore
        let fsPath = Path.Combine(projectDir, "Library.fs")
        let dllPath = Path.Combine(projectDir, "Library.dll")

        try
            action fsPath dllPath
        finally
            try
                Directory.Delete(projectDir, true)
            with _ ->
                ()

    // ------------------------------------------------------------------------------------------
    // Line-shift edits

    let private lineShiftBaselineSource =
        """module Sample.Lib

let helper () = 1

let target () = 41
"""

    // Two comment lines above 'target' shift it down without any semantic change.
    let private lineShiftUpdatedSource =
        """module Sample.Lib

let helper () = 1

// shifted
// shifted again
let target () = 41
"""

    [<Fact>]
    let ``Line-shift edit produces sequence point updates without method body rows`` () =
        withProject "fcs-hotreload-lineshift" (fun fsPath dllPath ->
            File.WriteAllText(fsPath, lineShiftBaselineSource)
            let checker = createChecker ()
            let projectOptions = prepareProjectOptions checker fsPath dllPath lineShiftBaselineSource

            checker.InvalidateAll()
            compileBaseline checker projectOptions

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start session: %A" error
            | Ok() -> ()

            File.WriteAllText(fsPath, lineShiftUpdatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
            compileUpdate checker projectOptions

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Expected a line-update-only delta, got error: %A" error
            | Ok delta ->
                // A pure line shift recompiles nothing: no metadata/IL rows, no generation.
                Assert.Empty(delta.Metadata)
                Assert.Empty(delta.IL)
                Assert.Empty(delta.UpdatedMethods)
                Assert.Empty(delta.AddedOrChangedMethods)
                Assert.Equal(Guid.Empty, delta.GenerationId)

                let updates = Assert.Single(delta.SequencePointUpdates)
                Assert.EndsWith("Library.fs", updates.FileName)

                // 'helper' is unshifted (zero-delta segments are never emitted); 'target' is the
                // last method of the document, so exactly one line update is expected.
                let lineUpdate = Assert.Single(updates.LineUpdates)
                Assert.Equal(2, lineUpdate.NewLine - lineUpdate.OldLine)

                // The update starts at 'target''s old (zero-based) start line: 'let target () = 41'
                // is the fifth line (index 4) of the baseline source.
                Assert.Equal(4, lineUpdate.OldLine)

                // Line-only updates are pending debugger work too. Discard must leave the old
                // sequence-point view intact so the same source edit is offered again.
                session.Discard()

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Expected discarded line update to be offered again, got: %A" error
                | Ok discardedDelta -> Assert.Single(discardedDelta.SequencePointUpdates) |> ignore

                session.Commit()

                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error FSharpHotReloadError.NoChanges -> ()
                | Error error -> failwithf "Expected NoChanges after committing line update, got: %A" error
                | Ok _ -> failwith "Committed line update was emitted a second time.")

    [<Fact>]
    let ``Line-shift edit produces sequence point updates in a disk-started session`` () =
        withProject "fcs-hotreload-lineshift-disk" (fun fsPath dllPath ->
            File.WriteAllText(fsPath, lineShiftBaselineSource)
            let checker = createChecker ()
            let projectOptions = prepareProjectOptions checker fsPath dllPath lineShiftBaselineSource

            checker.InvalidateAll()
            compileBaseline checker projectOptions

            // Start a session, then throw it away and start a fresh one: the dotnet-watch
            // topology, where the committed sequence-point view must be reconstructed from
            // the on-disk dll + pdb rather than carried over in memory (sessions are
            // independent instances, so the fresh session sees disk state only).
            do
                use discarded = checker.CreateHotReloadSession()

                match discarded.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Failed to start session: %A" error
                | Ok() -> ()

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to restart session from disk: %A" error
            | Ok() -> ()

            File.WriteAllText(fsPath, lineShiftUpdatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
            compileUpdate checker projectOptions

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Expected a line-update-only delta after restart, got error: %A" error
            | Ok delta ->
                Assert.Empty(delta.UpdatedMethods)
                let updates = Assert.Single(delta.SequencePointUpdates)
                let lineUpdate = Assert.Single(updates.LineUpdates)
                Assert.Equal(2, lineUpdate.NewLine - lineUpdate.OldLine)
                Assert.Equal(4, lineUpdate.OldLine))

    let private firstFunctionSource (added: string) =
        $"""module Sample.Lib

[<Literal>]
let Version = 1
{added}
"""

    /// A module whose only declaration is a literal has a portable PDB without sequence points. The
    /// first function an edit adds gives the session its first committed points, so a later edit
    /// that only moves the function's code recompiles it or updates its lines. Without a portable
    /// PDB, a session started from disk tracks no lines.
    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``A PDB without sequence points tracks the lines of the first function an edit adds`` (portablePdb: bool) =
        withProject "fcs-hotreload-first-points" (fun fsPath dllPath ->
            let baseline = firstFunctionSource ""
            File.WriteAllText(fsPath, baseline)
            let checker = createChecker ()

            let projectOptions =
                let options = prepareProjectOptions checker fsPath dllPath baseline
                let debug = if portablePdb then "--debug:portable" else "--debug-"

                { options with
                    OtherOptions =
                        options.OtherOptions
                        |> Array.map (fun option -> if option = "--debug:portable" then debug else option)
                }

            checker.InvalidateAll()

            // In-process capture needs debug symbols, so a baseline without them starts from disk.
            if portablePdb then
                compileBaseline checker projectOptions
            else
                compileUpdate checker projectOptions

            Assert.Equal(portablePdb, File.Exists(Path.ChangeExtension(dllPath, ".pdb")))
            use session = checker.CreateHotReloadSession([ "Baseline"; "AddMethodToExistingType" ])

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start session: %A" error
            | Ok() -> ()

            let emit (source: string) =
                File.WriteAllText(fsPath, source)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
                compileUpdate checker projectOptions
                session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate

            let deltaOf source =
                match emit source with
                | Ok delta -> delta
                | Error error -> failwithf "Expected a delta, got %A" error

            let expectNoChanges source =
                match emit source with
                | Error FSharpHotReloadError.NoChanges -> ()
                | other -> failwithf "Expected NoChanges, got %A" other

            let first = firstFunctionSource "let added (x: int) = x + 1"
            let moved = firstFunctionSource "let added (x: int) =         x + 1"
            let shifted = firstFunctionSource "// shifted\nlet added (x: int) =         x + 1"
            let changed = firstFunctionSource "// shifted\nlet added (x: int) =         x + 2"

            let addedToken = Assert.Single((deltaOf first).UpdatedMethods)
            session.Commit()
            expectNoChanges first

            if portablePdb then
                // The column move changes no IL, so only the sequence points recompile the function. A
                // discarded update keeps the committed points, so the same build emits it again.
                Assert.Equal<int list>([ addedToken ], (deltaOf moved).UpdatedMethods)
                session.Discard()
                let movedDelta = deltaOf moved
                Assert.Equal<int list>([ addedToken ], movedDelta.UpdatedMethods)

                // The PDB of the delta gives the debugger the new columns (zero-based).
                let spans =
                    decodeVisibleSequencePoints (Option.get movedDelta.Pdb)
                    |> Map.toList
                    |> List.collect (fun (_, points) ->
                        points
                        |> List.map (fun (_, span) -> span.StartLine, span.StartColumn, span.EndColumn))

                Assert.Equal<(int * int * int) list>([ 4, 29, 34 ], spans)
                session.Commit()

                // A line move updates the debugger's lines alone.
                let lineOnly = deltaOf shifted
                Assert.Empty(lineOnly.UpdatedMethods)
                let lineUpdate = Assert.Single(Assert.Single(lineOnly.SequencePointUpdates).LineUpdates)
                Assert.Equal(4, lineUpdate.OldLine)
                Assert.Equal(5, lineUpdate.NewLine)
                session.Commit()
            else
                expectNoChanges moved

            expectNoChanges shifted
            Assert.Equal<int list>([ addedToken ], (deltaOf changed).UpdatedMethods)
            session.Commit()
            expectNoChanges changed)

    // ------------------------------------------------------------------------------------------
    // Active statement remapping

    let private remapBaselineSource =
        """namespace Sample

type Type =
    static member GetValue() = 1
    static member Other() = 7
"""

    let private remapUpdatedSource =
        """namespace Sample

type Type =
    static member GetValue() = 100
    static member Other() = 7
"""

    [<Fact>]
    let ``Active statement in an edited method remaps to the new span`` () =
        withProject "fcs-hotreload-as-remap" (fun fsPath dllPath ->
            File.WriteAllText(fsPath, remapBaselineSource)
            let checker = createChecker ()
            let projectOptions = prepareProjectOptions checker fsPath dllPath remapBaselineSource

            checker.InvalidateAll()
            compileBaseline checker projectOptions

            let getValueToken = getMethodToken dllPath "Type" "GetValue"
            let otherToken = getMethodToken dllPath "Type" "Other"
            let moduleId = getModuleId dllPath

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start session: %A" error
            | Ok() -> ()

            // The debugger reports a break: a LEAF frame in GetValue at IL offset 0, and a
            // statement in the untouched Other method.
            session.SetActiveStatements(
                    [ mkActiveStatement moduleId getValueToken 0 FSharpActiveStatementFrameKind.Leaf
                      mkActiveStatement moduleId otherToken 0 FSharpActiveStatementFrameKind.Leaf ]
                )

            File.WriteAllText(fsPath, remapUpdatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
            compileUpdate checker projectOptions

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "EmitDelta failed: %A" error
            | Ok delta ->
                Assert.Contains(getValueToken, delta.UpdatedMethods)
                Assert.Equal(2, List.length delta.ActiveStatementUpdates)

                let remapped =
                    delta.ActiveStatementUpdates
                    |> List.pick (function
                        | FSharpActiveStatementRemapResult.Remapped update -> Some update
                        | _ -> None)

                Assert.Equal(getValueToken, remapped.Method.Token)
                Assert.Equal(0, remapped.ILOffset)

                // The statement in the untouched method reports MethodUpToDate.
                let upToDate =
                    delta.ActiveStatementUpdates
                    |> List.pick (function
                        | FSharpActiveStatementRemapResult.MethodUpToDate instruction -> Some instruction
                        | _ -> None)

                Assert.Equal(otherToken, upToDate.Method.Token)

                // Cross-check the remapped span against the sequence-point table of the emitted
                // delta PDB: GetValue is the only recompiled method, so the delta PDB carries a
                // single MethodDebugInformation row, whose first visible point must be the span
                // the statement was remapped to.
                let deltaPdb =
                    match delta.Pdb with
                    | Some bytes -> bytes
                    | None -> failwith "Expected the delta to carry a PDB delta"

                let deltaPoints = decodeVisibleSequencePoints deltaPdb
                let row, points = Assert.Single(Map.toSeq deltaPoints)
                Assert.Equal(1, row)
                let _, firstSpan = points.Head
                Assert.Equal(firstSpan, remapped.NewSpan))

    let private deleteBaselineSource =
        """namespace Sample

type Type =
    static member Run(flag: bool) =
        let a = if flag then 1 else 2
        let b = a + 3
        a + b
"""

    // The statement 'let b = a + 3' is deleted while a frame is suspended in it.
    let private deleteUpdatedSource =
        """namespace Sample

type Type =
    static member Run(flag: bool) =
        let a = if flag then 1 else 2
        a + a
"""

    [<Fact>]
    let ``Edit deleting the active statement is a rude edit`` () =
        withProject "fcs-hotreload-as-delete" (fun fsPath dllPath ->
            File.WriteAllText(fsPath, deleteBaselineSource)
            let checker = createChecker ()
            let projectOptions = prepareProjectOptions checker fsPath dllPath deleteBaselineSource

            checker.InvalidateAll()
            compileBaseline checker projectOptions

            let runToken = getMethodToken dllPath "Type" "Run"

            // Find a mid-body visible sequence point of Run in the baseline PDB to stand on.
            let baselinePoints =
                decodeVisibleSequencePoints (File.ReadAllBytes(Path.ChangeExtension(dllPath, ".pdb")))

            let runRow = runToken &&& 0x00FFFFFF
            let moduleId = getModuleId dllPath

            let midOffset =
                match Map.tryFind runRow baselinePoints with
                | Some(_ :: (offset, _) :: _) -> offset
                | _ -> failwith "Expected Run to carry at least two visible sequence points"

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start session: %A" error
            | Ok() -> ()

            session.SetActiveStatements(
                    [ mkActiveStatement moduleId runToken midOffset FSharpActiveStatementFrameKind.Leaf ]
                )

            File.WriteAllText(fsPath, deleteUpdatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
            compileUpdate checker projectOptions

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Ok _ -> failwith "Expected a rude edit for an edit deleting the active statement"
            | Error(FSharpHotReloadError.UnsupportedEdit edits) ->
                let message = edits |> List.map (fun e -> $"{e.Id}: {e.Message}") |> String.concat System.Environment.NewLine
                Assert.Contains("active statement", message, StringComparison.OrdinalIgnoreCase)
            | Error error -> failwithf "Expected UnsupportedEdit, got: %A" error

            // The rude edit blocked the update without corrupting the session: clearing the
            // break state lets the same edit through as a regular method-body update.
            Assert.Equal(1, session.ProjectIdentifiers.Length)
            session.SetActiveStatements([])

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Expected the edit to apply once no statements are active: %A" error
            | Ok delta -> Assert.Contains(runToken, delta.UpdatedMethods))

    [<Fact>]
    let ``Editing the statement a non-leaf frame is suspended in is a rude edit`` () =
        withProject "fcs-hotreload-as-nonleaf" (fun fsPath dllPath ->
            File.WriteAllText(fsPath, remapBaselineSource)
            let checker = createChecker ()
            let projectOptions = prepareProjectOptions checker fsPath dllPath remapBaselineSource

            checker.InvalidateAll()
            compileBaseline checker projectOptions

            let getValueToken = getMethodToken dllPath "Type" "GetValue"
            let moduleId = getModuleId dllPath

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start session: %A" error
            | Ok() -> ()

            // A NON-LEAF frame is suspended in the statement that the edit changes ('= 1' to
            // '= 100' changes the statement's span): the frame cannot be remapped.
            session.SetActiveStatements(
                    [ mkActiveStatement moduleId getValueToken 0 FSharpActiveStatementFrameKind.NonLeaf ]
                )

            File.WriteAllText(fsPath, remapUpdatedSource)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
            compileUpdate checker projectOptions

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Ok _ -> failwith "Expected a rude edit for editing a non-leaf frame's active statement"
            | Error(FSharpHotReloadError.UnsupportedEdit edits) ->
                let message = edits |> List.map (fun e -> $"{e.Id}: {e.Message}") |> String.concat System.Environment.NewLine
                Assert.Contains("non-leaf", message, StringComparison.OrdinalIgnoreCase)
            | Error error -> failwithf "Expected UnsupportedEdit, got: %A" error)

    // 'first' and 'second' sit on adjacent lines.
    let private adjacentBaselineSource =
        """module Sample.Lib


let first () = 1
let second () = 2
"""

    // 'first' moves up a line and the blank line moves between the functions, so 'second' keeps
    // its line.
    let private adjacentUpdatedSource =
        """module Sample.Lib

let first () = 1

let second () = 2
"""

    // 'second' moves up a line, next to 'first' again.
    let private adjacentRejoinedSource =
        """module Sample.Lib

let first () = 1
let second () = 2
"""

    /// The line that a document's line updates give an old zero-based line: the last entry at or
    /// before the line applies its delta.
    let private mapLine (updates: FSharpSourceLineUpdate list) (oldLine: int) =
        updates
        |> List.filter (fun update -> update.OldLine <= oldLine)
        |> List.tryLast
        |> Option.map (fun update -> oldLine + update.NewLine - update.OldLine)
        |> Option.defaultValue oldLine

    /// The zero-based start line of the first visible sequence point of each method, from the PDB.
    let private firstLines (dllPath: string) (methodNames: string list) =
        use provider =
            MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(dllPath, ".pdb")))

        let reader = provider.GetMetadataReader()

        methodNames
        |> List.map (fun name ->
            let rowId = getMethodToken dllPath "Lib" name &&& 0x00FFFFFF
            let info = reader.GetMethodDebugInformation(MetadataTokens.MethodDebugInformationHandle rowId)
            let point = info.GetSequencePoints() |> Seq.find (fun point -> not point.IsHidden)
            point.StartLine - 1)

    [<Fact>]
    let ``A line update ends its shift before an adjacent method that keeps its line`` () =
        withProject "fcs-hotreload-adjacent" (fun fsPath dllPath ->
            File.WriteAllText(fsPath, adjacentBaselineSource)
            let checker = createChecker ()
            let projectOptions = prepareProjectOptions checker fsPath dllPath adjacentBaselineSource

            checker.InvalidateAll()
            compileBaseline checker projectOptions

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start session: %A" error
            | Ok() -> ()

            let names = [ "first"; "second" ]

            // Builds the edit and returns the lines of the build before it.
            let edit (source: string) =
                let oldLines = firstLines dllPath names
                File.WriteAllText(fsPath, source)
                checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
                compileUpdate checker projectOptions
                oldLines

            // The map must be the expected one, and it must take the old PDB lines to the new ones.
            let emitAndCheck (oldLines: int list) (expected: FSharpSourceLineUpdate list) =
                match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
                | Error error -> failwithf "Expected a line update, got %A" error
                | Ok delta ->
                    Assert.Empty(delta.UpdatedMethods)
                    let updates = Assert.Single(delta.SequencePointUpdates)
                    Assert.Equal<FSharpSourceLineUpdate list>(expected, updates.LineUpdates)
                    Assert.Equal<int list>(firstLines dllPath names, oldLines |> List.map (mapLine updates.LineUpdates))

            // 'first' moves from line 3 to 2. 'second' stays on line 4, so the shift ends there.
            let oldLines = edit adjacentUpdatedSource
            let expected = [ { OldLine = 3; NewLine = 2 }; { OldLine = 4; NewLine = 4 } ]
            emitAndCheck oldLines expected

            // Discard offers the same map again. Commit keeps the new lines, so nothing is left.
            session.Discard()
            emitAndCheck oldLines expected
            session.Commit()

            match session.EmitDelta(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error FSharpHotReloadError.NoChanges -> ()
            | other -> failwithf "Expected NoChanges after the commit, got %A" other

            // The next edit maps from the committed lines: 'second' moves from line 4 to 3.
            let committedLines = edit adjacentRejoinedSource
            emitAndCheck committedLines [ { OldLine = 4; NewLine = 3 } ]
            session.Commit())

    /// The IL offset of the call to a method, where a debugger reports the frame of the caller.
    let private getCallOffset (dllPath: string) (methodName: string) (calleeName: string) =
        let calleeToken = getMethodToken dllPath "Lib" calleeName
        use peReader = new PEReader(File.OpenRead(dllPath))
        let metadataReader = peReader.GetMetadataReader()

        let methodDef =
            metadataReader.GetMethodDefinition(
                MetadataTokens.MethodDefinitionHandle(getMethodToken dllPath "Lib" methodName &&& 0x00FFFFFF)
            )

        let il = peReader.GetMethodBody(methodDef.RelativeVirtualAddress).GetILBytes()

        [ 0 .. il.Length - 5 ]
        |> List.find (fun offset -> il[offset] = 0x28uy && BitConverter.ToInt32(il, offset + 1) = calleeToken)

    let private callerSource (call: string) (tail: int) =
        $"""module Sample.Lib

let incA x = x + 1
let incB x = x + 2

let run x =
    let y = {call} x
    y + {tail}
"""

    let private emitWithActiveStatement
        (testName: string)
        (baseline: string)
        (updated: string)
        (statementOf: string -> FSharpManagedActiveStatementDebugInfo)
        (check: FSharpHotReloadSession -> FSharpProjectSnapshot -> int -> unit)
        =
        withProject testName (fun fsPath dllPath ->
            File.WriteAllText(fsPath, baseline)
            let checker = createChecker ()
            let projectOptions = prepareProjectOptions checker fsPath dllPath baseline

            checker.InvalidateAll()
            compileBaseline checker projectOptions

            use session = checker.CreateHotReloadSession()

            match session.AddProject(snapshotOf projectOptions) |> Async.RunSynchronouslyImmediate with
            | Error error -> failwithf "Failed to start session: %A" error
            | Ok() -> ()

            session.SetActiveStatements([ statementOf dllPath ])
            let runToken = getMethodToken dllPath "Lib" "run"

            File.WriteAllText(fsPath, updated)
            checker.NotifyFileChanged(fsPath, projectOptions) |> Async.RunSynchronouslyImmediate
            compileUpdate checker projectOptions
            check session (snapshotOf projectOptions) runToken)

    let private rudeMessage (session: FSharpHotReloadSession) snapshot =
        match session.EmitDelta(snapshot) |> Async.RunSynchronouslyImmediate with
        | Error(FSharpHotReloadError.UnsupportedEdit edits) ->
            edits |> List.map _.Message |> String.concat Environment.NewLine
        | other -> failwithf "Expected a rude edit, got %A" other

    [<Theory>]
    // The call changes to another function of the same width, so every span stays the same.
    [<InlineData("incB", 1)>]
    // The call stays the same, and the next statement of the method changes.
    [<InlineData("incA", 2)>]
    let ``A non-leaf frame in a recompiled method is a rude edit, also when its call keeps its span``
        (call: string, tail: int)
        =
        // The debugger reports the caller of incA, suspended at the call.
        let caller dllPath =
            mkActiveStatement
                (getModuleId dllPath)
                (getMethodToken dllPath "Lib" "run")
                (getCallOffset dllPath "run" "incA")
                FSharpActiveStatementFrameKind.NonLeaf

        emitWithActiveStatement "fcs-hotreload-as-nonleaf-call" (callerSource "incA" 1) (callerSource call tail) caller (fun session snapshot runToken ->
            Assert.Contains("non-leaf frame", rudeMessage session snapshot, StringComparison.Ordinal)

            // The refused edit staged nothing: without the frame the same edit applies.
            session.SetActiveStatements([])

            match session.EmitDelta(snapshot) |> Async.RunSynchronouslyImmediate with
            | Ok delta -> Assert.Equal<int list>([ runToken ], delta.UpdatedMethods)
            | Error error -> failwithf "Expected the edit to apply once no statements are active: %A" error)

    let private documentSource (fileName: string) =
        $"""module Sample.Lib

#line 40 "{fileName}"
let run x = x + 1
"""

    [<Fact>]
    let ``A leaf frame in a method that a line directive moves to another document is a rude edit`` () =
        let leaf dllPath =
            mkActiveStatement (getModuleId dllPath) (getMethodToken dllPath "Lib" "run") 0 FSharpActiveStatementFrameKind.Leaf

        emitWithActiveStatement "fcs-hotreload-as-document" (documentSource "Earlier.fs") (documentSource "Current.fs") leaf (fun session snapshot _ ->
            Assert.Contains("another document", rudeMessage session snapshot, StringComparison.Ordinal))
