namespace FSharp.Compiler.Service.Tests.HotReload

open System.Collections.Generic

open Xunit

open FSharp.Compiler.ClosureNameAllocator
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTreeDiff

/// Unit tests for the occurrence-keyed closure name allocator: matched
/// occurrences must reuse baseline closure class names verbatim, unmatched (new)
/// occurrences must get generation-suffixed fresh names, and removed occurrences
/// must leave their baseline names unused forever.
module ClosureNameAllocatorTests =

    let private intTy = RuntimeTypeIdentity.NamedType("System.Int32", [])
    let private stringTy = RuntimeTypeIdentity.NamedType("System.String", [])

    let private memberSymbol: SymbolId =
        { Path = [ "Test" ]
          LogicalName = "f"
          Stamp = 1L
          Kind = SymbolKind.Value
          MemberKind = None
          IsSynthesized = false
          CompiledName = Some "f"
          TotalArgCount = Some 1
          GenericArity = Some 0
          ParameterTypeIdentities = None
          ReturnTypeIdentity = None }

    /// Builds an occurrence whose structural identity is determined by its parent
    /// chain and captures (the alignment never keys on the occurrence's own ordinal,
    /// matching the diff). ParentChain is nearest-enclosing-first, as extracted.
    let private mkOccurrence ordinal parentChain (captures: (string * RuntimeTypeIdentity) list) bodyHash : LambdaOccurrence =
        { Id =
            { MemberSymbol = memberSymbol
              Ordinal = ordinal
              ParentChain = parentChain }
          CurriedArity = 1
          ParameterTypes = [ [ intTy ] ]
          Captures =
            captures
            |> List.map (fun (name, ty) -> { LogicalName = name; Type = ty })
          ReturnTypeIdentity = intTy
          BindingName = ValueNone
          BindingPath = []
          UsePaths = []
          SharesBindingPath = false
          BodyHash = bodyHash
          // The stamp bridge to IlxGen is extraction bookkeeping; synthetic
          // occurrences carry a dummy stamp (never part of identity or alignment).
          RootExprStamp = 0L
          Range = Range.range0 }

    let private refreshedNames (allocation: MemberClosureNameAllocation) =
        allocation.RefreshedNamesByOccurrenceChain
        |> Seq.map (fun (KeyValue(chain, name)) -> chain, name)
        |> Map.ofSeq

    let private assignmentNames (allocation: MemberClosureNameAllocation) =
        allocation.Assignments |> Seq.map (fun struct (_, assignment) -> assignment) |> Seq.toList

    [<Fact>]
    let ``generation-suffixed name format is baseName at hotreload hash g underscore o`` () =
        Assert.Equal("f@hotreload#g2_o3", formatGenerationSuffixedClosureName "f" 2 [ 3 ])
        Assert.Equal("makeAdder@hotreload#g10_o0", formatGenerationSuffixedClosureName "makeAdder" 10 [ 0 ])
        // Nested chains render root-first with underscore separators; generation 0 is
        // the baseline derivation.
        Assert.Equal("f@hotreload#g0_o0_3", formatGenerationSuffixedClosureName "f" 0 [ 0; 3 ])

    [<Fact>]
    let ``generation-suffixed names are recognized and parse their generation`` () =
        Assert.True(isGenerationSuffixedClosureName "f@hotreload#g0_o2")
        Assert.True(isGenerationSuffixedClosureName "f@hotreload#g3_o0_1")
        Assert.False(isGenerationSuffixedClosureName "f@hotreload")
        Assert.False(isGenerationSuffixedClosureName "f@hotreload-1")

        Assert.Equal(Some 0, FSharp.Compiler.GeneratedNames.TryGetHotReloadNameGeneration "f@hotreload#g0_o2")
        Assert.Equal(Some 12, FSharp.Compiler.GeneratedNames.TryGetHotReloadNameGeneration "f@hotreload#g12_o0_1")
        Assert.Equal(None, FSharp.Compiler.GeneratedNames.TryGetHotReloadNameGeneration "f@hotreload-1")

    [<Fact>]
    let ``occurrence ordinal chain is root-first ending with own ordinal`` () =
        // ParentChain is nearest-enclosing-first: an occurrence with ordinal 2 nested
        // inside occurrence 1, itself nested inside occurrence 0, carries [1; 0].
        let inner = mkOccurrence 2 [ 1; 0 ] [] 0
        Assert.Equal<int list>([ 0; 1; 2 ], occurrenceOrdinalChain inner)

    [<Fact>]
    let ``matched occurrences reuse baseline names verbatim for pure body edits`` () =
        let baseline =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [] [ "y", intTy ] 200 ]

        let baselineNames = Map.ofList [ [ 0 ], "f@hotreload"; [ 1 ], "f@hotreload-1" ]

        // Same lambda set, both bodies edited.
        let fresh =
            [ mkOccurrence 0 [] [ "x", intTy ] 101
              mkOccurrence 1 [] [ "y", intTy ] 201 ]

        let allocation = allocateMemberClosureNames baseline baselineNames fresh "f" 1

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Reused "f@hotreload"
              ClosureNameAssignment.Reused "f@hotreload-1" ],
            assignmentNames allocation
        )

        // The chain-forward table is unchanged: same occurrences, same names.
        Assert.Equal<Map<int list, string>>(baselineNames, refreshedNames allocation)

    [<Fact>]
    let ``added occurrence gets generation-suffixed name while survivors keep theirs`` () =
        let baseline =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [] [ "y", intTy ] 200 ]

        let baselineNames = Map.ofList [ [ 0 ], "f@hotreload"; [ 1 ], "f@hotreload-1" ]

        // A new lambda (capturing z) is inserted between the two surviving ones, so the
        // second survivor's ordinal shifts from 1 to 2 — the alignment must still match
        // it (occurrence identity is structural, not ordinal-positional).
        let fresh =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [] [ "z", stringTy ] 999
              mkOccurrence 2 [] [ "y", intTy ] 200 ]

        let allocation = allocateMemberClosureNames baseline baselineNames fresh "f" 2

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Reused "f@hotreload"
              ClosureNameAssignment.Fresh "f@hotreload#g2_o1"
              ClosureNameAssignment.Reused "f@hotreload-1" ],
            assignmentNames allocation
        )

        // The refreshed table re-keys the shifted survivor under its NEW chain.
        Assert.Equal<Map<int list, string>>(
            Map.ofList
                [ [ 0 ], "f@hotreload"
                  [ 1 ], "f@hotreload#g2_o1"
                  [ 2 ], "f@hotreload-1" ],
            refreshedNames allocation
        )

    [<Fact>]
    let ``removed occurrence leaves its baseline name unused and never chained`` () =
        let baseline =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [] [ "y", intTy ] 200 ]

        let baselineNames = Map.ofList [ [ 0 ], "f@hotreload"; [ 1 ], "f@hotreload-1" ]

        // The first lambda is deleted; the survivor shifts to ordinal 0.
        let fresh = [ mkOccurrence 0 [] [ "y", intTy ] 200 ]

        let allocation = allocateMemberClosureNames baseline baselineNames fresh "f" 2

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Reused "f@hotreload-1" ],
            assignmentNames allocation
        )

        // The removed occurrence's name must not survive into the chained table.
        let chainedNames =
            allocation.RefreshedNamesByOccurrenceChain.Values |> Seq.toList

        Assert.Equal<Map<int list, string>>(
            Map.ofList [ [ 0 ], "f@hotreload-1" ],
            refreshedNames allocation
        )

        Assert.DoesNotContain("f@hotreload", chainedNames)

    [<Fact>]
    let ``nested occurrences are keyed by their full ordinal chain`` () =
        let baseline =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [ 0 ] [ "y", intTy ] 200 ]

        let baselineNames = Map.ofList [ [ 0 ], "f@hotreload"; [ 0; 1 ], "f@hotreload-1" ]

        let fresh =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [ 0 ] [ "y", intTy ] 201 ]

        let allocation = allocateMemberClosureNames baseline baselineNames fresh "f" 1

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Reused "f@hotreload"
              ClosureNameAssignment.Reused "f@hotreload-1" ],
            assignmentNames allocation
        )

    [<Fact>]
    let ``capture-incompatible matched occurrence allocates a fresh name`` () =
        // Same shape, but the captured value changed type: pass 2 pairs them and the
        // pair is capture-incompatible, so per Roslyn semantics the baseline closure is
        // not reusable — the allocator must synthesize a fresh identity.
        let baseline = [ mkOccurrence 0 [] [ "x", intTy ] 100 ]
        let baselineNames = Map.ofList [ [ 0 ], "f@hotreload" ]
        let fresh = [ mkOccurrence 0 [] [ "x", stringTy ] 100 ]

        let allocation = allocateMemberClosureNames baseline baselineNames fresh "f" 3

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Fresh "f@hotreload#g3_o0" ],
            assignmentNames allocation
        )

        Assert.DoesNotContain(
            "f@hotreload",
            allocation.RefreshedNamesByOccurrenceChain.Values |> Seq.toList
        )

    [<Fact>]
    let ``matched occurrence without a baseline name allocates fresh (fail closed)`` () =
        // The occurrence aligns, but the previous generation recorded no name for it
        // (unmappable method, dropped chain entry). A name is never guessed.
        let baseline = [ mkOccurrence 0 [] [ "x", intTy ] 100 ]
        let fresh = [ mkOccurrence 0 [] [ "x", intTy ] 100 ]

        let allocation = allocateMemberClosureNames baseline Map.empty fresh "f" 2

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Fresh "f@hotreload#g2_o0" ],
            assignmentNames allocation
        )

    [<Fact>]
    let ``allocation is stable across three simulated generations`` () =
        // Generation 1 (baseline): two lambdas with baseline-replay names.
        let gen1Occurrences =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [] [ "y", intTy ] 200 ]

        let gen1Names = Map.ofList [ [ 0 ], "f@hotreload"; [ 1 ], "f@hotreload-1" ]

        // Generation 2: a new lambda (capturing z) is appended.
        let gen2Occurrences =
            [ mkOccurrence 0 [] [ "x", intTy ] 100
              mkOccurrence 1 [] [ "y", intTy ] 200
              mkOccurrence 2 [] [ "z", stringTy ] 300 ]

        let gen2Allocation = allocateMemberClosureNames gen1Occurrences gen1Names gen2Occurrences "f" 2

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Reused "f@hotreload"
              ClosureNameAssignment.Reused "f@hotreload-1"
              ClosureNameAssignment.Fresh "f@hotreload#g2_o2" ],
            assignmentNames gen2Allocation
        )

        // Generation 3: pure body edits — every name, including the generation-2
        // fresh one, must be reused verbatim from the chained table.
        let gen3Occurrences =
            [ mkOccurrence 0 [] [ "x", intTy ] 101
              mkOccurrence 1 [] [ "y", intTy ] 201
              mkOccurrence 2 [] [ "z", stringTy ] 301 ]

        let gen3Allocation =
            allocateMemberClosureNames
                gen2Occurrences
                gen2Allocation.RefreshedNamesByOccurrenceChain
                gen3Occurrences
                "f"
                3

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Reused "f@hotreload"
              ClosureNameAssignment.Reused "f@hotreload-1"
              ClosureNameAssignment.Reused "f@hotreload#g2_o2" ],
            assignmentNames gen3Allocation
        )

        // Generation 4: another addition — survivors (baseline-named AND g2-named)
        // keep their names; only the new occurrence gets a g4-suffixed name.
        let gen4Occurrences =
            [ mkOccurrence 0 [] [ "x", intTy ] 101
              mkOccurrence 1 [] [ "w", stringTy ] 400
              mkOccurrence 2 [] [ "y", intTy ] 201
              mkOccurrence 3 [] [ "z", stringTy ] 301 ]

        let gen4Allocation =
            allocateMemberClosureNames
                gen3Occurrences
                gen3Allocation.RefreshedNamesByOccurrenceChain
                gen4Occurrences
                "f"
                4

        Assert.Equal<ClosureNameAssignment list>(
            [ ClosureNameAssignment.Reused "f@hotreload"
              ClosureNameAssignment.Fresh "f@hotreload#g4_o1"
              ClosureNameAssignment.Reused "f@hotreload-1"
              ClosureNameAssignment.Reused "f@hotreload#g2_o2" ],
            assignmentNames gen4Allocation
        )

    // -----------------------------------------------------------------------
    // Allocator over REAL occurrence extraction: the occurrences below come from actual
    // checker compiles (DiffTestHarness), so ordinals, parent chains, parameter/
    // return identities and capture sets are produced by the real extraction the
    // delta path uses — not hand-built fixtures.
    // -----------------------------------------------------------------------

    let private boolTy = RuntimeTypeIdentity.NamedType("System.Boolean", [])

    let private extractOccurrences (compiled: FSharp.Compiler.TcGlobals.TcGlobals * FSharp.Compiler.TypedTree.CheckedImplFile) memberName =
        let tcGlobals, implFile = compiled

        match
            collectMemberLambdaOccurrences tcGlobals implFile
            |> List.tryFind (fun (symbol: SymbolId, _) -> symbol.LogicalName = memberName)
        with
        | Some(_, occurrences) -> occurrences
        | None -> failwith $"Member '{memberName}' not found in extraction output."

    let private oneLambdaSource =
        """module Library
let transform (input: int list) =
    input |> List.map (fun x -> x * 2)
"""

    let private twoLambdaSource =
        """module Library
let transform (input: int list) =
    input |> List.filter (fun x -> x > 0) |> List.map (fun x -> x * 2)
"""

    let private twoLambdaEditedSource =
        """module Library
let transform (input: int list) =
    input |> List.filter (fun x -> x > 0) |> List.map (fun x -> x * 3)
"""

    [<Fact>]
    let ``real extraction: added lambda gets generation name while survivor keeps baseline name and gen3 chains`` () =
        use harness = new DiffTestHarness()

        harness.Rewrite oneLambdaSource
        let gen1Occurrences = extractOccurrences (harness.Compile()) "transform"
        Assert.Equal(1, List.length gen1Occurrences)

        // The baseline compile assigned the single occurrence its replay name.
        let gen1Names =
            Map.ofList [ occurrenceOrdinalChain gen1Occurrences.Head, "transform@hotreload" ]

        // Generation 2: a filter lambda is added in front of the surviving map lambda.
        harness.Rewrite twoLambdaSource
        let gen2Occurrences = extractOccurrences (harness.Compile()) "transform"
        Assert.Equal(2, List.length gen2Occurrences)

        let gen2Allocation =
            allocateMemberClosureNames gen1Occurrences gen1Names gen2Occurrences "transform" 2

        let assignmentFor returnTy =
            gen2Allocation.Assignments
            |> Seq.pick (fun struct (occ, assignment) ->
                if occ.ReturnTypeIdentity = returnTy then Some assignment else None)

        // The surviving map lambda (int return) reuses the baseline name verbatim;
        // the added filter lambda (bool return) gets a generation-2 fresh name.
        Assert.Equal(ClosureNameAssignment.Reused "transform@hotreload", assignmentFor intTy)

        match assignmentFor boolTy with
        | ClosureNameAssignment.Fresh name ->
            Assert.StartsWith("transform@hotreload#g2_o", name)
        | ClosureNameAssignment.Reused name ->
            failwith $"Added lambda must not reuse a baseline name, got '{name}'."

        // Generation 3: pure body edit of the surviving map lambda. Every name —
        // including the generation-2 fresh one — must be reused from the chain.
        harness.Rewrite twoLambdaEditedSource
        let gen3Occurrences = extractOccurrences (harness.Compile()) "transform"
        Assert.Equal(2, List.length gen3Occurrences)

        let gen3Allocation =
            allocateMemberClosureNames
                gen2Occurrences
                gen2Allocation.RefreshedNamesByOccurrenceChain
                gen3Occurrences
                "transform"
                3

        let reusedNames =
            gen3Allocation.Assignments
            |> Seq.map (fun struct (_, assignment) ->
                match assignment with
                | ClosureNameAssignment.Reused name -> name
                | ClosureNameAssignment.Fresh name ->
                    failwith $"Generation 3 must reuse every generation-2 name, but '{name}' was freshly allocated.")
            |> Set.ofSeq

        let gen2Names =
            gen2Allocation.Assignments
            |> Seq.map (fun struct (_, assignment) -> assignment.Name)
            |> Set.ofSeq

        Assert.Equal<Set<string>>(gen2Names, reusedNames)

    [<Fact>]
    let ``refreshed closure names use structural chains and keep the last duplicate`` () =
        let baseline = [ mkOccurrence 0 [] [] 10; mkOccurrence 1 [] [] 20 ]
        let baselineNames = Map.ofList [ [ 0 ], "first"; [ 1 ], "second" ]
        let fresh = [ mkOccurrence 2 [] [] 10; mkOccurrence 2 [] [] 20 ]
        let allocation = allocateMemberClosureNames baseline baselineNames fresh "f" 1
        let separateChain = [ 1 + 1 ]

        Assert.Equal(2, allocation.Assignments.Length)
        Assert.Equal("second", allocation.RefreshedNamesByOccurrenceChain[separateChain])
        Assert.Single(allocation.RefreshedNamesByOccurrenceChain) |> ignore

    [<Fact>]
    let ``closure capture snapshots remain independent after later writes and resets`` () =
        let holder = FSharp.Compiler.ClosureNameAllocationState.ClosureNameStateHolder()
        holder.BeginRecording()
        holder.Record(1L, "first")
        holder.RecordResumePoints("State", [ 1 ])
        holder.RecordSynthesizedNameOverride("replay", "first")
        let names = holder.RecordedNames()
        let points = holder.RecordedResumePoints()
        let overrides = holder.SynthesizedNameOverrides()

        holder.Record(1L, "second")
        holder.RecordResumePoints("State", [ 2 ])
        holder.RecordSynthesizedNameOverride("replay", "second")
        holder.Clear()
        holder.BeginRecording()

        Assert.Equal("first", names[1L])
        Assert.Equal<int list>([ 1 ], points["State"])
        Assert.Equal("first", overrides["replay"])
        Assert.Empty(holder.RecordedNames())
        Assert.Empty(holder.RecordedResumePoints())
        Assert.Empty(holder.SynthesizedNameOverrides())

    [<Fact>]
    let ``lambda alignment is ambiguous when a lambda of the same shape is inserted or removed beside another`` () =
        let symbol =
            { Path = [ "Sample" ]
              LogicalName = "member"
              Stamp = 0L
              Kind = SymbolKind.Value
              MemberKind = Some SymbolMemberKind.Method
              IsSynthesized = false
              CompiledName = Some "member"
              TotalArgCount = None
              GenericArity = None
              ParameterTypeIdentities = None
              ReturnTypeIdentity = None }

        // The arity stands for the shape, the binding name for the rest of the structural digest.
        let occurrence (arity, name, path, uses, shares, body) =
            { Id = { MemberSymbol = symbol; Ordinal = 0; ParentChain = [] }
              CurriedArity = arity
              ParameterTypes = []
              Captures = []
              ReturnTypeIdentity = RuntimeTypeIdentity.VoidType
              BindingName = name
              BindingPath = path
              UsePaths = uses
              SharesBindingPath = shares
              BodyHash = body
              RootExprStamp = 0L
              Range = FSharp.Compiler.Text.Range.range0 }

        // The binding names of a member are those on the binding paths of its lambdas, and the names of
        // other bindings that hold no lambda. The closure name allocator takes the first-fit pairs
        // without the check.
        let alignBeside (otherBaselineNames: string list) (otherUpdatedNames: string list) baseline updated =
            let olds = Array.map occurrence baseline
            let news = Array.map occurrence updated

            let bindingNames (others: string list) (occurrences: LambdaOccurrence[]) =
                set [ yield! others; for occ in occurrences do yield! occ.BindingPath ]

            let alignment =
                alignLambdaOccurrenceIndexPairs (bindingNames otherBaselineNames olds) (bindingNames otherUpdatedNames news) olds news

            Assert.Equal<(int * int) list>(alignment.Pairs, firstFitLambdaOccurrenceIndexPairs olds news)
            alignment

        let align baseline updated = alignBeside [] [] baseline updated

        let anonymous body = 1, ValueNone, [], [], false, body
        let curried body = 2, ValueNone, [], [], false, body
        let named name body = 1, ValueSome name, [ name ], [], false, body
        let inside (path: string list) body = 1, ValueNone, path, [], false, body
        let usedAt name (uses: string list list) body = 1, ValueSome name, [ name ], uses, false, body
        // A lambda of one of two bindings of one name in one scope.
        let shadowed (uses: string list list) body = 1, ValueNone, [ "slot" ], uses, true, body

        let unique baseline updated (expected: (int * int) list) =
            match align baseline updated with
            | LambdaOccurrenceAlignment.Unique pairs -> Assert.Equal<(int * int) list>(expected, List.sort pairs)
            | other -> failwithf "Expected a unique alignment of %A with %A, got %A" baseline updated other

        let ambiguousBeside otherBaselineNames otherUpdatedNames baseline updated =
            Assert.True(
                (alignBeside otherBaselineNames otherUpdatedNames baseline updated).IsAmbiguous,
                $"Expected an ambiguous alignment of %A{baseline} with %A{updated}"
            )

        let ambiguous baseline updated = ambiguousBeside [] [] baseline updated

        unique [| anonymous 1; anonymous 2 |] [| anonymous 3; anonymous 4 |] [ 0, 0; 1, 1 ]
        unique [| anonymous 1; anonymous 2 |] [| anonymous 1; anonymous 3 |] [ 0, 0; 1, 1 ]
        unique [| anonymous 1; anonymous 2 |] [| anonymous 1; anonymous 1 |] [ 0, 0; 1, 1 ]
        unique [| anonymous 1 |] [| anonymous 2; curried 3 |] [ 0, 0 ]
        unique [| anonymous 1; curried 2 |] [| curried 2; anonymous 1 |] [ 0, 1; 1, 0 ]
        unique [| named "kept" 1 |] [| named "inserted" 2; named "kept" 3 |] [ 0, 1 ]
        unique [| named "a" 1; named "b" 2 |] [| named "b" 3; named "a" 4 |] [ 0, 1; 1, 0 ]
        // The lambda that keeps its body tells which lambda was added.
        unique [| anonymous 1 |] [| anonymous 1; anonymous 2 |] [ 0, 0 ]
        ambiguous [| anonymous 1 |] [| anonymous 2; anonymous 3 |]
        ambiguous [| anonymous 1; anonymous 2 |] [| anonymous 3 |]
        ambiguous [| anonymous 1 |] [| anonymous 1; anonymous 1 |]
        ambiguous [| named "kept" 1 |] [| anonymous 2; anonymous 3 |]
        // A lambda of another binding at the same place does not show that it holds the closures of g.
        ambiguous [| named "g" 1 |] [| named "t" 2 |]
        // A lambda that keeps code no other lambda has keeps its closures when the edit only wraps it in
        // new bindings, or only unwraps it from bindings that are gone.
        unique [| anonymous 1; anonymous 2 |] [| inside [ "made" ] 1; inside [ "made" ] 2 |] [ 0, 0; 1, 1 ]
        unique [| inside [ "g" ] 1 |] [| inside [ "g"; "wrapper" ] 1 |] [ 0, 0 ]
        unique [| inside [ "made" ] 1 |] [| anonymous 1 |] [ 0, 0 ]
        // The same holds when the edit only renames the binding of the lambda, and its uses stay.
        unique [| usedAt "h0" [ [] ] 1 |] [| usedAt "h" [ [] ] 1 |] [ 0, 0 ]
        // The same code does not show which lambda holds the closures when the lambda moves into, out of
        // or between bindings that the member keeps, when its binding is renamed and its uses move, when
        // another binding on its path is renamed, or when another lambda has the same code.
        ambiguousBeside [ "t" ] [ "g" ] [| inside [ "g"; "item" ] 1 |] [| inside [ "t"; "item" ] 1 |]
        ambiguousBeside [ "t" ] [] [| anonymous 1 |] [| inside [ "t" ] 1 |]
        ambiguousBeside [] [ "made" ] [| inside [ "made" ] 1 |] [| anonymous 1 |]
        ambiguous [| inside [ "g"; "item" ] 1 |] [| inside [ "t"; "item" ] 1 |]
        ambiguous [| inside [ "g"; "item" ] 1 |] [| inside [ "g"; "entry" ] 1 |]
        ambiguous [| usedAt "gFn" [ [ "g" ] ] 1 |] [| usedAt "tFn" [ [ "t" ] ] 1 |]
        ambiguousBeside [] [ "h0" ] [| usedAt "h0" [ [] ] 1 |] [| usedAt "h" [ [] ] 1 |]
        ambiguous [| inside [ "g"; "item" ] 1; inside [ "t"; "entry" ] 1 |] [| inside [ "t"; "item" ] 1; inside [ "g"; "entry" ] 1 |]
        // When two bindings of one name hold lambdas at one binding path, the uses of each binding tell its
        // lambda apart. A pair must keep them, and lambdas that the uses do not tell apart either must keep
        // one code between them.
        unique [| shadowed [ [ "g" ] ] 1; shadowed [ [ "t" ] ] 1 |] [| shadowed [ [ "g" ] ] 2; shadowed [ [ "t" ] ] 3 |] [ 0, 0; 1, 1 ]
        unique [| shadowed [ [] ] 1; shadowed [ [] ] 1 |] [| shadowed [ [] ] 2; shadowed [ [] ] 2 |] [ 0, 0; 1, 1 ]
        ambiguous [| shadowed [ [ "g" ] ] 1; shadowed [ [ "t" ] ] 1 |] [| shadowed [ [ "t" ] ] 1; shadowed [ [ "g" ] ] 1 |]
        ambiguous [| shadowed [ [] ] 1; shadowed [ [] ] 1 |] [| shadowed [ [] ] 2; shadowed [ [] ] 3 |]
        // The curried baseline lambda can pair with either curried updated lambda.
        ambiguous [| named "a" 1; named "b" 2; curried 3 |] [| curried 4; named "a" 5; curried 6; named "b" 7 |]
        // The first fit gives the closure of a lambda that keeps its body to another lambda.
        ambiguous [| anonymous 1 |] [| anonymous 2; anonymous 1 |]
        ambiguous [| anonymous 1; anonymous 2 |] [| anonymous 2 |]
        ambiguous [| anonymous 1; anonymous 2 |] [| anonymous 2; anonymous 1 |]
