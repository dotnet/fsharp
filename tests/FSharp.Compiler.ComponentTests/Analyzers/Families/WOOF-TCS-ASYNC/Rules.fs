// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/{TaskCompletionSourceAnalyzer,BoolFormula}.fs.
module TaskCompletionSourceAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

type private Formula =
    | Constant of bool
    | Atom of int
    | Not of Formula
    | Branch of Formula * Formula * Formula

type private Bits =
    | Leaf of bool option
    | Conditional of Formula * Bits * Bits
    | Operation of string * Bits * Bits

let private operatorName (node: IFSharpExprCall) =
    node.Member.DeclaringEntity
    |> Option.bind _.TryFullName
    |> Option.filter (fun name ->
        name = "Microsoft.FSharp.Core.Operators"
        || name = "Microsoft.FSharp.Core.Operators.Unchecked")
    |> Option.map (fun _ -> node.Member.CompiledName)

let private hasBadPath (environment: (IFSharpMemberOrFunctionOrValue * IFSharpExpr) list) constrained conditions argument =
    let valueAtoms = Dictionary<IFSharpMemberOrFunctionOrValue, int>()
    let valueFormulas = Dictionary<IFSharpMemberOrFunctionOrValue, Formula>()

    let freeAtoms, freeValues, opaqueValues =
        HashSet<int>(), HashSet<IFSharpMemberOrFunctionOrValue>(), HashSet<IFSharpMemberOrFunctionOrValue>()

    let mutable count = 0

    let fresh free =
        let index = count
        count <- count + 1

        if free then
            freeAtoms.Add index |> ignore

        index

    let reads (node: IFSharpExpr) =
        seq {
            yield node :> IExprNode
            yield! Typed.descendants node
        }
        |> Seq.choose (function
            | :? IFSharpExprValue as value -> Some value.Value
            | _ -> None)

    let rec formula environment (node: IFSharpExpr) =
        match node with
        | :? IFSharpExprConst as literal ->
            match literal.Value.TryBoolean with
            | Some b -> Constant b
            | _ -> Atom(fresh false)
        | :? IFSharpExprValue as value ->
            let symbol = value.Value

            match
                environment
                |> List.tryPick (fun (value, rhs) -> if value = symbol then Some rhs else None)
            with
            | Some rhs ->
                match valueFormulas.TryGetValue symbol with
                | true, result -> result
                | _ ->
                    let result =
                        formula (environment |> List.filter (fun (value, _) -> value <> symbol)) rhs

                    valueFormulas[symbol] <- result
                    result
            | None when symbol.IsMutable -> Atom(fresh false)
            | None ->
                freeValues.Add symbol |> ignore

                match valueAtoms.TryGetValue symbol with
                | true, index -> Atom index
                | _ ->
                    let index = fresh true
                    valueAtoms.Add(symbol, index)
                    Atom index
        | :? IFSharpExprIfThenElse as conditional ->
            Branch(formula environment conditional.Condition, formula environment conditional.Then, formula environment conditional.Else)
        | :? IFSharpExprCall as call when operatorName call = Some "Not" && call.Object.IsNone ->
            match call.Args with
            | [ arg ] -> Not(formula environment arg)
            | _ -> opaque node
        | _ -> opaque node

    and opaque node =
        for symbol in reads node do
            opaqueValues.Add symbol |> ignore

        Atom(fresh false)

    let rec bits (node: IFSharpExpr) =
        match node with
        | :? IFSharpExprConst as constant ->
            let value =
                constant.Value.TryInt64
                |> Option.orElseWith (fun () -> constant.Value.TryInt32 |> Option.map int64)
                |> Option.orElseWith (fun () -> constant.Value.TryUInt32 |> Option.map int64)
                |> Option.map (fun value -> value &&& 64L <> 0L)

            Leaf value
        | :? IFSharpExprIfThenElse as conditional ->
            Conditional(formula environment conditional.Condition, bits conditional.Then, bits conditional.Else)
        | :? IFSharpExprDefaultValue -> Leaf(Some false)
        | :? IFSharpExprCall as call when call.Object.IsNone ->
            match operatorName call, call.Args with
            | Some("op_BitwiseOr" | "op_BitwiseAnd" | "op_ExclusiveOr" as op), [ a; b ] -> Operation(op, bits a, bits b)
            | Some "DefaultOf", _ -> Leaf(Some false)
            | _ -> Leaf None
        | _ -> Leaf None

    let conditions =
        conditions
        |> List.map (fun (node, expected) -> formula environment node, expected)

    let tree = bits argument

    if opaqueValues.Overlaps freeValues || freeValues.Overlaps constrained then
        false
    else
        let atoms formula =
            let seen = HashSet<Formula>(HashIdentity.Reference)
            let found = HashSet<int>()

            let rec walk formula =
                if seen.Add formula then
                    match formula with
                    | Atom index -> found.Add index |> ignore
                    | Not inner -> walk inner
                    | Branch(a, b, c) ->
                        walk a
                        walk b
                        walk c
                    | _ -> ()

            walk formula
            Set.ofSeq found

        let rec bitAtoms tree =
            match tree with
            | Leaf _ -> Set.empty
            | Conditional(f, a, b) -> Set.unionMany [ atoms f; bitAtoms a; bitAtoms b ]
            | Operation(_, a, b) -> Set.union (bitAtoms a) (bitAtoms b)

        let conditionAtoms = conditions |> List.map (fst >> atoms)

        let rec grow current =
            let next =
                conditionAtoms
                |> List.fold
                    (fun current candidate ->
                        if Set.isEmpty (Set.intersect current candidate) then
                            current
                        else
                            Set.union current candidate)
                    current

            if next = current then current else grow next

        let relevant = grow (bitAtoms tree)

        if relevant.Count > 10 then
            false
        else
            let conditions =
                List.zip conditions conditionAtoms
                |> List.choose (fun (condition, atoms) ->
                    if Set.isEmpty (Set.intersect relevant atoms) then
                        None
                    else
                        Some condition)

            let free, opaque = relevant |> Set.toArray |> Array.partition freeAtoms.Contains

            let evaluate freeMask opaqueMask =
                let valuation index =
                    let freeIndex = Array.IndexOf(free, index)

                    if freeIndex >= 0 then
                        freeMask &&& (1 <<< freeIndex) <> 0
                    else
                        let opaqueIndex = Array.IndexOf(opaque, index)
                        opaqueIndex >= 0 && opaqueMask &&& (1 <<< opaqueIndex) <> 0

                let memo = Dictionary<Formula, bool>(HashIdentity.Reference)

                let rec eval formula =
                    match memo.TryGetValue formula with
                    | true, value -> value
                    | _ ->
                        let value =
                            match formula with
                            | Constant value -> value
                            | Atom index -> valuation index
                            | Not inner -> not (eval inner)
                            | Branch(a, b, c) -> if eval a then eval b else eval c

                        memo[formula] <- value
                        value

                let rec evalBits tree =
                    match tree with
                    | Leaf value -> value
                    | Conditional(condition, a, b) -> if eval condition then evalBits a else evalBits b
                    | Operation(op, a, b) ->
                        match op, evalBits a, evalBits b with
                        | "op_BitwiseOr", Some true, _
                        | "op_BitwiseOr", _, Some true -> Some true
                        | "op_BitwiseAnd", Some false, _
                        | "op_BitwiseAnd", _, Some false -> Some false
                        | "op_BitwiseOr", Some a, Some b -> Some(a || b)
                        | "op_BitwiseAnd", Some a, Some b -> Some(a && b)
                        | "op_ExclusiveOr", Some a, Some b -> Some(a <> b)
                        | _ -> None

                conditions |> List.forall (fun (formula, expected) -> eval formula = expected)
                && evalBits tree = Some false

            seq { 0 .. (1 <<< opaque.Length) - 1 }
            |> Seq.forall (fun opaqueMask ->
                seq { 0 .. (1 <<< free.Length) - 1 }
                |> Seq.exists (fun freeMask -> evaluate freeMask opaqueMask))

let private inspect (c: Context<IExprNode>) =
    let construction =
        match c.Node with
        | :? IFSharpExprCall as call -> Some(call.Member, call.Args)
        | :? IFSharpExprNewObject as creation -> Some(creation.Constructor, creation.Args)
        | _ -> None

    match construction with
    | Some(constructor, args) when
        constructor.IsConstructor
        && (constructor.DeclaringEntity |> Option.bind _.TryFullName) = Some "System.Threading.Tasks.TaskCompletionSource`1"
        && (Typed.tryParent<IFSharpExprQuote> c.Node).IsNone
        ->
        let mutable child = c.Node

        let environment, conditions, constrained =
            ResizeArray(), ResizeArray(), ResizeArray<IFSharpMemberOrFunctionOrValue>()

        for parent in Typed.ancestors c.Node do
            match parent with
            | :? IFSharpExprLet as binding when System.Object.Equals(binding.Body, child) ->
                let symbol, rhs = binding.Binding

                if not symbol.IsMutable then
                    environment.Add(symbol, rhs)
            | :? IFSharpExprIfThenElse as conditional ->
                if System.Object.Equals(conditional.Then, child) then
                    conditions.Add(conditional.Condition, true)
                elif System.Object.Equals(conditional.Else, child) then
                    conditions.Add(conditional.Condition, false)
            | :? IFSharpExprWhileLoop as loop when System.Object.Equals(loop.Body, child) -> conditions.Add(loop.Condition, true)
            | :? IFSharpExprDecisionTree as decision ->
                for variables, body in decision.Targets do
                    if System.Object.Equals(body, child) then
                        for variable in variables do
                            constrained.Add variable
            | _ -> ()

            child <- parent

        let options =
            args
            |> List.filter (fun arg ->
                Types.fullName arg.Type.ErasedType = Some "System.Threading.Tasks.TaskCreationOptions")

        if
            options.IsEmpty
            || options
               |> List.exists (hasBadPath (List.ofSeq environment) constrained (List.ofSeq conditions))
        then
            c.Report(
                "TaskCompletionSource<T> created without TaskCreationOptions.RunContinuationsAsynchronously. "
                + "This can cause continuations to run inline on the calling thread, leading to deadlocks, "
                + "thread-pool starvation, and corruption of state. "
                + "Always use: new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously)."
            )
    | _ -> ()

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-TCS-ASYNC" {
                onTypedKinds [ ExprKind.FSharpExprNewObject ] inspect
                onTypedKinds [ ExprKind.FSharpExprCall ] inspect
            }
        ]
