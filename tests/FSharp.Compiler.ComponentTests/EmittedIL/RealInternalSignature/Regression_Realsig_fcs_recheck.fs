// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL.RealInternalSignature

open System
open System.Reflection
open Xunit
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text

[<Xunit.Collection(nameof FSharp.Test.NotThreadSafeResourceCollection)>]
/// Regression coverage for the T-Gro PR review comment on the --realsig+ re-hosting registry
/// (src/Compiler/TypedTree/TcGlobals.fs, private `realsigClosureParents` table):
///
///   "never cleared; each FCS re-check of a realsig+ project adds entries that keep typed
///    trees alive, and all projects in the checker share one table:
///
///    // project options: --realsig+
///    module M
///    type Gen<'T when 'T : equality>(items: 'T list) =
///        member _.A() = let f x = (x, items) in items |> List.map f
///        member _.B() = let g (x: 'T) = [x; x] in items |> List.collect g
///        member _.C() = let h y = (y, 1) in items |> List.map h
///    // FSharpChecker.ParseAndCheckFileInProject x200, text changed each time, then full GC:
///    // realsig+: 603 entries, heap +3.5 MB (grows linearly)    realsig-: 0 entries, +0.3 MB (flat)
///    // a second project in the same checker gets the same TcGlobals instance (FrameworkImportsCache)"
///
/// Mechanism: under --realsig+ the typechecker registers every re-hosted closure in
/// TcGlobals.realsigClosureParents (CheckExpressions.fs: `if g.realsig then ... AddRealsigClosureParent`).
/// FSI clears the registry at each compilation boundary (fsi.fs ProcessInputs -> TcGlobals.RealsigReset);
/// the FCS path never calls RealsigReset, so every ParseAndCheckFileInProject re-check adds entries
/// (in the repro shape, 3 per check: one closure per member) that are never removed - each entry
/// retains a typed tree. And FrameworkImportsCache.Get reuses the cached TcGlobals instance for every
/// project whose langVersion/realsig/pathMap match, so all projects in one checker share the one table.
///
/// The tests below observe the registry through reflection on the private `realsigClosureParents`
/// field of the checker's TcGlobals instance (reached via
/// FSharpCheckFileResults.TryGetCurrentTcImports() -> TcImports.GetTcGlobals()), so the leak fails
/// the test on the spot instead of being waved through.
module Regression_Realsig_fcs_recheck =

    /// The bug-report repro shape (module M / type Gen<'T when 'T : equality>), parameterized per
    /// project so the two-project test can use distinct module/type names. Plain concatenation on
    /// purpose - the multi-line sprintf template version mis-parses (offside rule interacts badly
    /// with triple-quoted format strings). `rev` is embedded as a comment so the text differs on
    /// every re-check (the fileVersion bump is what actually forces the re-check).
    let private genSource (moduleName: string) (typeName: string) (rev: int) =
        "// rev " + string rev + "\n"
        + "module " + moduleName + "\n"
        + "type " + typeName + "<'T when 'T : equality>(items: 'T list) =\n"
        + "    member _.A() = let f x = (x, items) in items |> List.map f\n"
        + "    member _.B() = let g (x: 'T) = [x; x] in items |> List.collect g\n"
        + "    member _.C() = let h y = (y, 1) in items |> List.map h\n"

    /// Single-file project options carrying --realsig+ (or not), built the same way as the other
    /// FSharpChecker tests in this repo (see FSharpChecker\ScopedNowarn.fs).
    let private projectOptions (checker: FSharpChecker) (projectFileName: string) (sourceFileName: string) (realsig: bool) =
        let baseOptions, _ =
            checker.GetProjectOptionsFromScript("file.fsx", SourceText.ofString "", assumeDotNetFramework = false)
            |> Async.RunSynchronously

        { baseOptions with
            ProjectFileName = projectFileName
            SourceFiles = [| sourceFileName |]
            OtherOptions =
                [| yield! baseOptions.OtherOptions
                   if realsig then
                       yield "--realsig+" |] }

    /// Number of entries in the checker's TcGlobals re-hosting registry: the private
    /// `realsigClosureParents` Map<Val.Stamp, RealsigClosureParentInfo> field on the TcGlobals
    /// instance the checker uses. The instance is reached through the check results' TcImports, so
    /// this observes exactly the table the bug report counted (603 entries after 200 re-checks).
    let private realsigClosureParentCount (results: FSharpCheckFileResults) =
        match results.TryGetCurrentTcImports() with
        | None -> failwith "the check file results do not carry TcImports - cannot observe the realsig registry"
        | Some tcImports ->
            // TcImports.GetTcGlobals is hidden from F# consumers by the CompilerImports.fsi
            // signature boundary (the .fsi is the authoritative surface for the type), so invoke
            // it through reflection - the test already reflects on TcGlobals' private fields.
            let getTcGlobalsMethod =
                tcImports.GetType().GetMethod("GetTcGlobals", BindingFlags.Instance ||| BindingFlags.Public ||| BindingFlags.NonPublic)

            let tcGlobals =
                match getTcGlobalsMethod with
                | null -> failwith "TcImports has no GetTcGlobals method - test needs updating"
                | m -> m.Invoke(tcImports, [||])

            let flags =
                BindingFlags.Instance
                ||| BindingFlags.Static
                ||| BindingFlags.NonPublic
                ||| BindingFlags.Public

            let tcGlobalsType = tcGlobals.GetType()

            match tcGlobalsType.GetField("realsigClosureParents", flags) with
            | null ->
                let fields =
                    tcGlobalsType.GetFields(flags) |> Array.map (fun f -> f.Name) |> String.concat ", "

                let typeName = tcGlobalsType.FullName

                failwithf
                    "private field 'realsigClosureParents' not found on %s - test needs updating; fields: %s"
                    typeName
                    fields
            | field ->
                let map = if field.IsStatic then field.GetValue(null) else field.GetValue(tcGlobals)
                let mapType = map.GetType()

                match mapType.GetProperty("Count") with
                | null -> failwithf "no Count property on %s - test needs updating" mapType.FullName
                | countProp -> unbox<int> (countProp.GetValue(map))

    /// Check the given source as file `fileName`, failing on an aborted check, and return the
    /// results. The version is bumped per re-check so the checker actually re-checks the file.
    let private checkFile (checker: FSharpChecker) (options: FSharpProjectOptions) (fileName: string) (rev: int) (text: string) =
        let _, answer =
            checker.ParseAndCheckFileInProject(fileName, rev, SourceText.ofString text, options)
            |> Async.RunSynchronously

        match answer with
        | FSharpCheckFileAnswer.Succeeded results -> results
        | FSharpCheckFileAnswer.Aborted -> failwith "the check was aborted"

    /// What: FSharpChecker.ParseAndCheckFileInProject x201 (initial check + 200 re-checks, text
    /// changed each time) of a single project; the re-hosting registry must not grow with the
    /// number of re-checks.
    /// Why: the bug report measured "realsig+: 603 entries, heap +3.5 MB (grows linearly)".
    /// TcGlobals.realsigClosureParents is never cleared on the FCS path (only FSI calls
    /// RealsigReset, fsi.fs ProcessInputs), and every entry retains a typed tree.
    /// Breaks if: the registry grows with the re-check count (today: ~3 entries per check, ~603
    /// after 200 re-checks). After the fix (TcGlobals.RealsigReset applied at the right place in
    /// FCS) the count must stay bounded by the entries of a single check.
    /// The realsig- case is the control: the registry is only written when --realsig+ is on
    /// (CheckExpressions.fs `if g.realsig then`), so it must show 0 entries before and after.
    [<Theory; InlineData(true); InlineData(false)>]
    let ``re-checking a project does not grow the re-hosting registry`` (realsig: bool) =
        let checker = FSharpChecker.Create()
        let options = projectOptions checker "RealsigRecheck.fsproj" "RealsigRecheck.fs" realsig

        let initial = checkFile checker options "RealsigRecheck.fs" 0 (genSource "M" "Gen" 0)

        let finalResults =
            [ 1 .. 200 ]
            |> List.map (fun rev -> checkFile checker options "RealsigRecheck.fs" rev (genSource "M" "Gen" rev))

        let count = realsigClosureParentCount (List.last finalResults)
        printfn "realsig=%b rechecks=200 registry entries=%d" realsig count

        if realsig then
            // Sanity: the registry is actually being written for this shape (3 closures per check),
            // so the count below is meaningful rather than vacuously 0.
            Assert.True(
                realsigClosureParentCount initial > 0,
                "the re-hosting registry was empty after the initial --realsig+ check - the repro shape no longer registers closures"
            )

            Assert.True(
                count <= 100,
                $"the re-hosting registry grew to {count} entries after 200 re-checks of a single project (bug report: 603); it must stay bounded"
            )
        else
            Assert.Equal(0, count)

    /// What: two --realsig+ projects checked by one FSharpChecker, each re-checked x100; the
    /// registry must stay bounded and both projects must still check cleanly.
    /// Why: FrameworkImportsCache.Get hands the same TcGlobals instance to every project whose
    /// langVersion/realsig/pathMap match, so all projects in one checker share the one registry
    /// table (bug report: "a second project in the same checker gets the same TcGlobals instance").
    /// Today the shared table grows without bound. This test also pins the cross-project correctness
    /// expectation for the fix: whatever RealsigReset placement is chosen, re-checking project 1
    /// must not break project 2 (both projects' final checks must stay error-free). Note the two
    /// projects deliberately use distinct module/type names, so this test does not exercise
    /// cross-project (Name, Range) collisions of the kind RealInternalSignatureFsiRegistryLeak.fs
    /// covers for FSI submissions.
    /// Breaks if: the registry grows with the combined re-check count (today: ~3 entries per check
    /// per project, ~606 after 202 checks), or a project's check results gain errors after the
    /// other project has been re-checked.
    [<Fact>]
    let ``two realsig+ projects in one checker share one registry and both stay correct`` () =
        let checker = FSharpChecker.Create()
        let optionsA = projectOptions checker "ProjectA.fsproj" "ProjectA.fs" true
        let optionsB = projectOptions checker "ProjectB.fsproj" "ProjectB.fs" true

        // Interleaved re-checks, the way two projects edited side by side in one IDE session
        // behave: A rev 0, B rev 0, A rev 1, B rev 1, ...
        let resultsA, resultsB =
            [ 0 .. 100 ]
            |> List.map (fun rev ->
                (checkFile checker optionsA "ProjectA.fs" rev (genSource "MA" "GenA" rev),
                 checkFile checker optionsB "ProjectB.fs" rev (genSource "MB" "GenB" rev)))
            |> List.unzip

        // Both projects resolve to the same cached TcGlobals instance (FrameworkImportsCache), so
        // counting through either project's results sees the one shared table - including the
        // entries registered by the other project's checks.
        let count = realsigClosureParentCount (List.last resultsB)
        printfn "rechecks per project=100 registry entries observed=%d" count

        Assert.True(
            count <= 100,
            $"the shared re-hosting registry grew to {count} entries after 202 checks across two projects; it must stay bounded"
        )

        Assert.False((List.last resultsA).HasErrors, "project A gained check errors after project B was re-checked")
        Assert.False((List.last resultsB).HasErrors, "project B gained check errors after project A was re-checked")