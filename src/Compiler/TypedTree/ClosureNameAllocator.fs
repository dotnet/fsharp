// Copyright (c) Microsoft Corporation. All Rights Reserved.

/// Assigns stable closure names from typed-tree occurrence chains.
/// Compatible surviving occurrences retain their baseline names. New occurrences receive
/// names of the form {baseName}@hotreload#g{generation}_o{rootFirstOrdinalChain}.
/// Generation zero names identify baseline closures. Later generations never reuse removed names.
/// The replay-map marker remains shared, but the generation suffix cannot collide with replay ordinals.
module internal FSharp.Compiler.ClosureNameAllocator

open System
open System.Collections.Generic
open System.Collections.Immutable

open FSharp.Compiler.Syntax.PrettyNaming
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeDiff

[<RequireQualifiedAccess>]
type ClosureNameAssignment =
    | Reused of name: string
    | Fresh of name: string

    member this.Name =
        match this with
        | Reused name
        | Fresh name -> name

type MemberClosureNameAllocation =
    {
        /// One assignment per fresh-compile occurrence, in occurrence (pre-order
        /// ordinal) order — the order in which lowering encounters the closures.
        Assignments: ImmutableArray<struct (LambdaOccurrence * ClosureNameAssignment)>

        /// The next baseline records names only for occurrences in the fresh tree.
        RefreshedNamesByOccurrenceChain: ImmutableDictionary<int list, string>
    }

// EnC debug information packs this root-first chain into a syntax offset.
let occurrenceOrdinalChain (occurrence: LambdaOccurrence) =
    List.rev (occurrence.Id.Ordinal :: occurrence.Id.ParentChain)

let formatOccurrenceChainKey (ordinalChain: int list) =
    ordinalChain |> Seq.map string |> String.concat "_"

let formatGenerationSuffixedClosureName (baseName: string) (generation: int) (ordinalChain: int list) =
    CompilerGeneratedNameSuffix baseName $"hotreload#g{generation}_o{formatOccurrenceChainKey ordinalChain}"

// Generation-zero names can occur in the original baseline. The emitter also checks the TypeDef token.
let isGenerationSuffixedClosureName (name: string) =
    GeneratedNames.IsHotReloadGenerationSuffixedName name

// An occurrence without a recorded baseline name must receive a fresh name.
let allocateMemberClosureNames
    (baselineOccurrences: LambdaOccurrence list)
    (baselineNamesByOccurrenceChain: IReadOnlyDictionary<int list, string>)
    (freshOccurrences: LambdaOccurrence list)
    (freshNameBase: string)
    (generation: int)
    : MemberClosureNameAllocation =

    let olds = Array.ofList baselineOccurrences
    let news = Array.ofList freshOccurrences

    // The pairs of the lambda-edit classification. When it finds them ambiguous it refuses
    // the edit, and the compile that undoes it names the closures from the committed state.
    let baselineIndexByFreshIndex = Dictionary<int, int>()

    for i, j in firstFitLambdaOccurrenceIndexPairs olds news do
        baselineIndexByFreshIndex[j] <- i

    let baselineOccurrenceChains =
        baselineOccurrences
        |> Seq.map occurrenceOrdinalChain
        |> ImmutableHashSet.CreateRange

    let refreshedNames = ImmutableDictionary.CreateBuilder<int list, string>()

    let assignments =
        news
        |> Seq.mapi (fun j freshOcc ->
            let freshChain = occurrenceOrdinalChain freshOcc
            let mutable baselineIndex = 0
            let mutable baselineName = Unchecked.defaultof<string>

            let reusableBaselineName =
                // Persisted CDI can describe a closure absent from the in-memory tree.
                if
                    baselineNamesByOccurrenceChain.TryGetValue(freshChain, &baselineName)
                    && not (baselineOccurrenceChains.Contains freshChain)
                then
                    ValueSome baselineName
                elif baselineIndexByFreshIndex.TryGetValue(j, &baselineIndex) then
                    let baselineOcc = olds[baselineIndex]

                    // Capture changes require a fresh closure even when occurrence shapes align.
                    if
                        baselineOcc.Captures = freshOcc.Captures
                        && baselineNamesByOccurrenceChain.TryGetValue(occurrenceOrdinalChain baselineOcc, &baselineName)
                    then
                        ValueSome baselineName
                    else
                        ValueNone
                else
                    ValueNone

            let assignment =
                match reusableBaselineName with
                | ValueSome name -> ClosureNameAssignment.Reused name
                | ValueNone -> ClosureNameAssignment.Fresh(formatGenerationSuffixedClosureName freshNameBase generation freshChain)

            refreshedNames[freshChain] <- assignment.Name
            struct (freshOcc, assignment))
        |> ImmutableArray.CreateRange

    {
        Assignments = assignments
        RefreshedNamesByOccurrenceChain = refreshedNames.ToImmutable()
    }

/// <summary>
/// Joins a baseline compile's stamp -> emitted-closure-name recording (captured at the
/// IlxGen closure call site) with the lambda occurrence extraction of the SAME typed
/// tree, producing the per-member occurrence-chain -> closure-class-name tables the
/// allocator consumes in later generations. Keying is by IL method (compiled) name with
/// the same fail-closed rules as the baseline CDI emission (the token resolution happens where
/// baseline MethodDef tokens are known):
///  - members without a compiled name, or whose compiled name is claimed by more than
///    one member binding in the assembly, are dropped (a table can never describe the
///    wrong method);
///  - occurrences without a recorded name are omitted (they did not lower to a closure
///    class, or closure formation diverged from extraction), while recorded occurrences
///    remain replayable by their exact occurrence chain.
/// Members without lambda occurrences (including extraction-unsupported members, which
/// report an empty occurrence list) carry no table.
/// </summary>
let computeBaselineClosureNameRows
    (g: TcGlobals)
    (implFiles: CheckedImplFile list)
    (closureNamesByStamp: Map<int64, string>)
    : Map<string, Map<int list, string>> =

    if Map.isEmpty closureNamesByStamp then
        Map.empty
    else
        let allMembers = implFiles |> List.collect (collectMemberLambdaOccurrences g)

        let ambiguousNames =
            allMembers
            |> Seq.choose (fun (symbol, _) -> symbol.CompiledName)
            |> Seq.countBy id
            |> Seq.filter (fun (_, count) -> count > 1)
            |> Seq.map fst
            |> fun names -> ImmutableHashSet.CreateRange(StringComparer.Ordinal, names)

        (Map.empty, allMembers)
        ||> List.fold (fun acc (symbol: SymbolId, occurrences) ->
            match symbol.CompiledName, occurrences with
            | Some methName, _ :: _ when not (ambiguousNames.Contains methName) ->
                let entries =
                    (Map.empty, occurrences)
                    ||> List.fold (fun entries occurrence ->
                        let mutable name = Unchecked.defaultof<string>

                        if closureNamesByStamp.TryGetValue(occurrence.RootExprStamp, &name) then
                            Map.add (occurrenceOrdinalChain occurrence) name entries
                        else
                            entries)

                if Map.isEmpty entries then
                    acc
                else
                    Map.add methName entries acc
            | _ -> acc)
