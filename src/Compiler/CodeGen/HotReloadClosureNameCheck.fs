// Copyright (c) Microsoft Corporation. All Rights Reserved.

/// Checks that the closure classes of a compile hold the lambdas that the session gives their names.
/// The delta updates a running closure class with the body of the class that has its name, so a
/// compile that named its closures from other state than the committed one would give running
/// closures the code of another lambda, or leave them with old code.
module internal FSharp.Compiler.HotReloadClosureNameCheck

open System
open System.IO

open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.ClosureNameAllocator
open FSharp.Compiler.HotReload
open FSharp.Compiler.HotReloadBaseline
open FSharp.Compiler.TypedTreeDiff

/// The methods of the occurrence-named closure classes of a module, by class name. A name that
/// more than one class has maps to more than one method list. A type of the source can have such a
/// name, but it is not a closure.
let private occurrenceNamedClassMethods (ilModule: ILModuleDef) =
    let rec visit (enclosing: ILTypeDef list) (acc: Map<string, int list list>) (typeDef: ILTypeDef) =
        let acc =
            if
                isGenerationSuffixedClosureName typeDef.Name
                && isSynthesizedTypeDef enclosing typeDef
            then
                let methodTokens =
                    typeDef.Methods.AsList()
                    |> List.map (fun methodDef -> 0x06000000 ||| methodDef.MetadataIndex)

                let classes = Map.tryFind typeDef.Name acc |> Option.defaultValue []
                Map.add typeDef.Name (methodTokens :: classes) acc
            else
                acc

        (acc, typeDef.NestedTypes.AsList())
        ||> List.fold (visit (enclosing @ [ typeDef ]))

    (Map.empty, ilModule.TypeDefs.AsList()) ||> List.fold (visit [])

let private sameFile (left: string) (right: string) =
    String.Equals(Path.GetFullPath left, Path.GetFullPath right, StringComparison.Ordinal)

/// The innermost occurrence whose lambda contains every visible sequence point of the methods.
let private tryFindLambdaOfMethods
    (sequencePoints: Map<int, ActiveStatementAnalysis.MethodSequencePoints>)
    (occurrences: LambdaOccurrence list)
    (methodTokens: int list)
    =
    let methodPoints =
        methodTokens |> List.choose (fun token -> Map.tryFind token sequencePoints)

    let points = methodPoints |> List.collect _.VisiblePoints

    match methodPoints |> List.map _.Document |> List.distinct, points with
    | [ Some document ], _ :: _ ->
        // Sequence point columns count from one, range columns from zero.
        let contains (occurrence: LambdaOccurrence) =
            let m = occurrence.Range

            sameFile m.FileName document
            && points
               |> List.forall (fun point ->
                   (point.StartLine, point.StartColumn - 1) >= (m.StartLine, m.StartColumn)
                   && (point.EndLine, point.EndColumn - 1) <= (m.EndLine, m.EndColumn))

        occurrences
        |> List.filter contains
        |> List.sortBy (fun occurrence ->
            let m = occurrence.Range
            -m.StartLine, -m.StartColumn, m.EndLine, m.EndColumn)
        |> List.tryHead
    | _ -> None

let private describe (occurrence: LambdaOccurrence) =
    let m = occurrence.Range
    $"the lambda at ({m.StartLine},{m.StartColumn + 1})"

/// The chain -> closure name table of one member as the compile emitted it, or why the compile
/// gave a lambda the closure class of another one.
let private checkMember
    (classMethods: Map<string, int list list>)
    (baselineClassNames: Set<string>)
    (freshSequencePoints: Map<int, ActiveStatementAnalysis.MethodSequencePoints>)
    (closureNames: MemberClosureNames)
    =
    let methodName = closureNames.MethodName
    let namePrefix = closureNames.NameBase + "@hotreload#"

    let expected =
        closureNames.Named
        |> List.map (fun (occurrence, assignment) -> assignment.Name, occurrence)
        |> Map.ofList

    let assignmentByChain =
        closureNames.Named
        |> List.map (fun (occurrence, assignment) -> occurrenceOrdinalChain occurrence, assignment)
        |> Map.ofList

    let emitted =
        classMethods
        |> Map.filter (fun name _ -> name.StartsWith(namePrefix, StringComparison.Ordinal))

    let lambdaOf methodTokens =
        tryFindLambdaOfMethods freshSequencePoints closureNames.FreshOccurrences methodTokens

    let derivedNameOf occurrence =
        formatGenerationSuffixedClosureName closureNames.NameBase 0 (occurrenceOrdinalChain occurrence)

    // A compile in another process derives other names for added lambdas than the session.
    // Such a name is kept when it shows a new class with the added lambda.
    let tryRenamedAddedLambda name methodTokens =
        match lambdaOf methodTokens with
        | Some lambda when not (baselineClassNames.Contains name || closureNames.BaselineNames.Contains name) ->
            match Map.tryFind (occurrenceOrdinalChain lambda) assignmentByChain with
            | Some(ClosureNameAssignment.Fresh freshName) when not (emitted.ContainsKey freshName) ->
                Some(occurrenceOrdinalChain lambda, name)
            | _ -> None
        | _ -> None

    let errors =
        [
            if expected.Count <> closureNames.Named.Length then
                yield $"The closures of '{methodName}' do not have one name each."

            for occurrence, assignment in closureNames.Named do
                match assignment with
                | ClosureNameAssignment.Reused name when baselineClassNames.Contains name && not (emitted.ContainsKey name) ->
                    yield
                        $"The build has no closure class '{name}' for {describe occurrence} in '{methodName}', so the running closure would keep its old code."
                | _ -> ()

            for KeyValue(name, classes) in emitted do
                match Map.tryFind name expected, classes with
                | _, _ :: _ :: _ -> yield $"The build has more than one closure class '{name}' in '{methodName}'."
                | None, [ methodTokens ] when (tryRenamedAddedLambda name methodTokens).IsSome -> ()
                | None, _ ->
                    yield
                        $"The build gives a closure of '{methodName}' the name '{name}', which no lambda of the running code or of this edit has."
                | Some occurrence, [ methodTokens ] ->
                    match lambdaOf methodTokens with
                    | Some lambda when occurrenceOrdinalChain lambda <> occurrenceOrdinalChain occurrence ->
                        yield
                            $"The closure class '{name}' of '{methodName}' holds {describe lambda}, but the running code gives this name to {describe occurrence}."
                    | Some _ -> ()
                    | None ->
                        match
                            closureNames.FreshOccurrences
                            |> List.tryFind (fun other ->
                                derivedNameOf other = name
                                && occurrenceOrdinalChain other <> occurrenceOrdinalChain occurrence)
                        with
                        | Some other ->
                            yield
                                $"The closure class '{name}' of '{methodName}' has no sequence points, and a build in another process gives its name to {describe other} rather than to {describe occurrence}."
                        | None -> ()
                | Some _, [] -> ()
        ]

    if List.isEmpty errors then
        let renamed =
            emitted
            |> Map.toList
            |> List.choose (fun (name, classes) ->
                match classes with
                | [ methodTokens ] when not (expected.ContainsKey name) -> tryRenamedAddedLambda name methodTokens
                | _ -> None)
            |> Map.ofList

        Ok(
            closureNames.Named
            |> List.map (fun (occurrence, assignment) ->
                let chain = occurrenceOrdinalChain occurrence
                chain, Map.tryFind chain renamed |> Option.defaultValue assignment.Name)
            |> Map.ofList
        )
    else
        Error errors

/// <summary>
/// The per-method chain -> closure name tables of the occurrence-named closure classes that a
/// compile emitted, or why they do not hold the lambdas that the session gives their names.
/// </summary>
/// <remarks>
/// The sequence points of a class show its lambda. A class without them, such as the closure of a
/// function value, is accepted unless its name is also the generation-zero name of another lambda:
/// a compile in another process derives the names of the fresh tree, and one in this process names
/// the closures from the committed state, as the session does.
/// </remarks>
let checkEmittedClosureNames
    (members: MemberClosureNames list)
    (baselineTypeNames: seq<string>)
    (freshModule: ILModuleDef)
    (freshSequencePoints: Map<int, ActiveStatementAnalysis.MethodSequencePoints>)
    : Result<Map<int, Map<int list, string>>, string list> =
    let classMethods = occurrenceNamedClassMethods freshModule

    let baselineClassNames =
        baselineTypeNames
        |> Seq.map (fun fullName -> fullName.Substring(fullName.LastIndexOfAny [| '.'; '/'; '+' |] + 1))
        |> Set.ofSeq

    let results =
        members
        |> List.map (fun closureNames ->
            closureNames.MethodToken, checkMember classMethods baselineClassNames freshSequencePoints closureNames)

    let errors =
        results
        |> List.collect (fun (_, result) ->
            match result with
            | Error errors -> errors
            | Ok _ -> [])

    if List.isEmpty errors then
        results
        |> List.choose (fun (methodToken, result) ->
            match result with
            | Ok rows -> Some(methodToken, rows)
            | Error _ -> None)
        |> Map.ofList
        |> Ok
    else
        Error errors
