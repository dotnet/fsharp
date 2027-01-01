// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Compiler.AnalyzerTypedPruning

open System
open System.Collections.Generic
open System.Threading
open FSharp.Analyzers
open FSharp.Compiler.Symbols
open FSharp.Compiler.TypedTree

[<Struct; NoEquality; NoComparison>]
type internal Interest = { Mask: uint64; Exclusive: bool }

let private bit (kind: ExprKind) = 1UL <<< int kind

let private kinds values =
    List.fold (fun mask kind -> mask ||| bit kind) 0UL values

let private objectKinds =
    kinds
        [
            ExprKind.FSharpExprObjectExpr
            ExprKind.FSharpExprNewDelegate
            ExprKind.FSharpObjectExprOverride
        ]

let private ilAssemblyKinds =
    kinds
        [
            ExprKind.FSharpExprILAsm
            ExprKind.FSharpExprILFieldGet
            ExprKind.FSharpExprILFieldSet
            ExprKind.FSharpExprNewArray
            ExprKind.FSharpExprTypeTest
            ExprKind.FSharpExprDefaultValue
        ]

let private recoveredCallKinds =
    kinds
        [
            ExprKind.FSharpExprValueSet
            ExprKind.FSharpExprNewRecord
            ExprKind.FSharpExprNewUnionCase
            ExprKind.FSharpExprUnionCaseTest
            ExprKind.FSharpExprUnionCaseTag
            ExprKind.FSharpExprUnionCaseGet
            ExprKind.FSharpExprFSharpFieldGet
            ExprKind.FSharpExprFSharpFieldSet
        ]

let private valueKinds (value: ValRef) =
    match value.TryDeref with
    | ValueSome value ->
        (if value.IsCtorThisVal then
             bit ExprKind.FSharpExprThisValue
         else
             0UL)
        ||| (if value.IsBaseVal then
                 bit ExprKind.FSharpExprBaseValue
             else
                 0UL)
        ||| (if value.IsConstructor then
                 bit ExprKind.FSharpExprNewObject
             else
                 0UL)
    | ValueNone -> UInt64.MaxValue

let private constantKinds constant =
    match constant with
    | Const.Zero -> bit ExprKind.FSharpExprDefaultValue
    | Const.Decimal _ -> bit ExprKind.FSharpExprNewObject
    | Const.Bool _
    | Const.SByte _
    | Const.Byte _
    | Const.Int16 _
    | Const.UInt16 _
    | Const.Int32 _
    | Const.UInt32 _
    | Const.Int64 _
    | Const.UInt64 _
    | Const.IntPtr _
    | Const.UIntPtr _
    | Const.Double _
    | Const.Single _
    | Const.String _
    | Const.Char _
    | Const.Unit -> 0UL

let private operationKinds operation =
    match operation with
    | TOp.TryWith _ -> bit ExprKind.FSharpExprTryWith
    | TOp.TryFinally _ -> bit ExprKind.FSharpExprTryFinally
    | TOp.Return
    | TOp.Goto _
    | TOp.Label _
    | TOp.DebugLocalScope _ -> UInt64.MaxValue
    | TOp.UnionCase _ -> bit ExprKind.FSharpExprNewUnionCase
    | TOp.ExnConstr _
    | TOp.Recd _ -> bit ExprKind.FSharpExprNewRecord
    | TOp.Tuple _
    | TOp.TupleFieldGet _ -> 0UL
    | TOp.AnonRecd _ -> bit ExprKind.FSharpExprNewAnonRecord
    | TOp.AnonRecdGet _ -> bit ExprKind.FSharpExprAnonRecordGet
    | TOp.Array -> bit ExprKind.FSharpExprNewArray
    | TOp.Bytes _
    | TOp.UInt16s _ -> 0UL
    | TOp.While _ -> bit ExprKind.FSharpExprWhileLoop ||| bit ExprKind.FSharpExprFastIntegerForLoop
    | TOp.IntegerForLoop _ -> bit ExprKind.FSharpExprFastIntegerForLoop
    | TOp.ValFieldSet _ -> bit ExprKind.FSharpExprFSharpFieldSet
    | TOp.ValFieldGet _ -> bit ExprKind.FSharpExprFSharpFieldGet
    | TOp.ValFieldGetAddr _
    | TOp.RefAddrGet _ -> bit ExprKind.FSharpExprAddressOf ||| bit ExprKind.FSharpExprFSharpFieldGet
    | TOp.UnionCaseTagGet _ -> bit ExprKind.FSharpExprUnionCaseTag
    | TOp.UnionCaseProof _ -> 0UL
    | TOp.UnionCaseFieldGet _ -> bit ExprKind.FSharpExprUnionCaseGet
    | TOp.UnionCaseFieldGetAddr _ -> bit ExprKind.FSharpExprAddressOf ||| bit ExprKind.FSharpExprUnionCaseGet
    | TOp.UnionCaseFieldSet _ -> bit ExprKind.FSharpExprUnionCaseSet
    | TOp.ExnFieldGet _ -> bit ExprKind.FSharpExprFSharpFieldGet ||| bit ExprKind.FSharpExprCoerce
    | TOp.ExnFieldSet _ -> bit ExprKind.FSharpExprFSharpFieldSet ||| bit ExprKind.FSharpExprCoerce
    | TOp.ILAsm _ -> ilAssemblyKinds
    | TOp.Coerce -> bit ExprKind.FSharpExprCoerce
    | TOp.Reraise -> 0UL
    | TOp.TraitCall _ -> bit ExprKind.FSharpExprTraitCall
    | TOp.LValueOp(operation, value) ->
        match operation with
        | LAddrOf _ -> bit ExprKind.FSharpExprAddressOf ||| valueKinds value
        | LByrefSet -> bit ExprKind.FSharpExprAddressSet
        | LSet -> bit ExprKind.FSharpExprValueSet
        | LByrefGet -> valueKinds value
    | TOp.ILCall(_, _, _, constructor, flags, _, _, _, _, _, _) ->
        recoveredCallKinds
        ||| (match constructor, flags with
             | true, _
             | _, CtorValUsedAsSuperInit
             | _, CtorValUsedAsSelfInit -> bit ExprKind.FSharpExprNewObject
             | _ -> 0UL)

let private decisionKinds test =
    match test with
    | DecisionTreeTest.UnionCase _ -> bit ExprKind.FSharpExprUnionCaseTest
    | DecisionTreeTest.Const constant -> constantKinds constant
    | DecisionTreeTest.IsNull -> bit ExprKind.FSharpExprTypeTest ||| bit ExprKind.FSharpExprDefaultValue
    | DecisionTreeTest.IsInst _ -> bit ExprKind.FSharpExprTypeTest
    | DecisionTreeTest.ActivePatternCase _
    | DecisionTreeTest.ArrayLength _
    | DecisionTreeTest.Error _ -> UInt64.MaxValue

let interest (wanted: bool[]) =
    let mutable mask = 0UL
    let mutable exclusive = true
    let mutable supported = true

    for kind in 0 .. wanted.Length - 1 do
        if wanted[kind] then
            match enum<ExprKind> kind with
            | ExprKind.FSharpExprQuote
            | ExprKind.FSharpExprObjectExpr
            | ExprKind.FSharpExprTryWith
            | ExprKind.FSharpExprTryFinally
            | ExprKind.FSharpExprWhileLoop
            | ExprKind.FSharpExprFastIntegerForLoop
            | ExprKind.FSharpExprAddressOf
            | ExprKind.FSharpExprAddressSet
            | ExprKind.FSharpExprTypeTest
            | ExprKind.FSharpExprDefaultValue
            | ExprKind.FSharpExprNewArray
            | ExprKind.FSharpExprILAsm
            | ExprKind.FSharpExprTraitCall
            | ExprKind.FSharpExprValueSet
            | ExprKind.FSharpExprNewRecord
            | ExprKind.FSharpExprNewAnonRecord
            | ExprKind.FSharpExprAnonRecordGet
            | ExprKind.FSharpExprNewUnionCase
            | ExprKind.FSharpExprUnionCaseGet
            | ExprKind.FSharpExprUnionCaseSet
            | ExprKind.FSharpExprUnionCaseTag
            | ExprKind.FSharpExprUnionCaseTest
            | ExprKind.FSharpExprFSharpFieldGet
            | ExprKind.FSharpExprFSharpFieldSet
            | ExprKind.FSharpExprILFieldGet
            | ExprKind.FSharpExprILFieldSet
            | ExprKind.FSharpExprNewDelegate
            | ExprKind.FSharpExprCoerce
            | ExprKind.FSharpExprThisValue
            | ExprKind.FSharpExprBaseValue
            | ExprKind.FSharpExprNewObject
            | ExprKind.FSharpObjectExprOverride as kind -> mask <- mask ||| bit kind
            | ExprKind.FSharpImplementationFileContents
            | ExprKind.FSharpImplementationFileDeclarationEntity
            | ExprKind.FSharpImplementationFileDeclarationMemberOrFunctionOrValue
            | ExprKind.FSharpImplementationFileDeclarationInitAction
            | ExprKind.FSharpImplementationFile
            | ExprKind.FSharpSignatureFile
            | ExprKind.FSharpProject
            | ExprKind.FSharpSymbolUse -> exclusive <- false
            | ExprKind.FSharpDeclaredSymbol -> exclusive <- false
            | _ ->
                exclusive <- false
                supported <- false

    {
        Mask = if supported then mask else 0UL
        Exclusive = exclusive && mask <> 0UL
    }

[<Struct; NoEquality; NoComparison>]
type private Work =
    | Expression of expression: Expr
    | Expressions of expressions: Expr list
    | Decision of decision: DecisionTree
    | Cases of cases: DecisionTreeCase list
    | Targets of targets: DecisionTreeTarget array * targetIndex: int
    | Bindings of bindings: Binding list
    | Methods of methods: ObjExprMethod list
    | Interfaces of implementations: (TType * ObjExprMethod list) list

type Summary(mask: uint64, cancellationToken: CancellationToken) =
    let pending = Stack<Work>(64)

    member _.MayProduce(expression: Expr) =
        pending.Clear()
        pending.Push(Expression expression)
        let mutable found = mask = 0UL

        while not found && pending.Count <> 0 do
            cancellationToken.ThrowIfCancellationRequested()

            match pending.Pop() with
            | Expression expression ->
                match expression with
                | Expr.Const(constant, _, _) -> found <- mask &&& constantKinds constant <> 0UL
                | Expr.Val(value, _, _) -> found <- mask &&& valueKinds value <> 0UL
                | Expr.Op(operation, _, arguments, _) ->
                    found <- mask &&& operationKinds operation <> 0UL
                    pending.Push(Expressions arguments)
                | Expr.Sequential(first, second, _, _)
                | Expr.StaticOptimization(_, first, second, _) ->
                    pending.Push(Expression second)
                    pending.Push(Expression first)
                | Expr.Lambda(_, constructorThis, baseValue, _, body, _, _) ->
                    found <-
                        constructorThis.IsSome && mask &&& bit ExprKind.FSharpExprThisValue <> 0UL
                        || baseValue.IsSome && mask &&& bit ExprKind.FSharpExprBaseValue <> 0UL

                    pending.Push(Expression body)
                | Expr.TyLambda(_, _, body, _, _)
                | Expr.TyChoose(_, body, _)
                | Expr.DebugPoint(_, body) -> pending.Push(Expression body)
                | Expr.App(functionExpression, _, _, arguments, _) ->
                    pending.Push(Expressions arguments)
                    pending.Push(Expression functionExpression)
                | Expr.Let(binding, body, _, _) ->
                    pending.Push(Expression body)
                    pending.Push(Expression binding.Expr)
                | Expr.LetRec(bindings, body, _, _) ->
                    pending.Push(Expression body)
                    pending.Push(Bindings bindings)
                | Expr.Link expression -> pending.Push(Expression expression.Value)
                | Expr.Match(_, _, tree, targets, _, _) ->
                    pending.Push(Targets(targets, 0))
                    pending.Push(Decision tree)
                | Expr.Quote(body, _, _, _, _) ->
                    found <- mask &&& bit ExprKind.FSharpExprQuote <> 0UL
                    pending.Push(Expression body)
                | Expr.Obj(_, _, _, baseCall, methods, implementations, _) ->
                    found <- mask &&& objectKinds <> 0UL
                    pending.Push(Interfaces implementations)
                    pending.Push(Methods methods)
                    pending.Push(Expression baseCall)
                | Expr.WitnessArg _ -> found <- true
            | Expressions []
            | Bindings []
            | Cases []
            | Methods []
            | Interfaces [] -> ()
            | Expressions(head :: tail) ->
                if not tail.IsEmpty then
                    pending.Push(Expressions tail)

                pending.Push(Expression head)
            | Bindings(head :: tail) ->
                if not tail.IsEmpty then
                    pending.Push(Bindings tail)

                pending.Push(Expression head.Expr)
            | Decision tree ->
                match tree with
                | TDBind(binding, rest) ->
                    pending.Push(Decision rest)
                    pending.Push(Expression binding.Expr)
                | TDSuccess(arguments, _) -> pending.Push(Expressions arguments)
                | TDSwitch(test, cases, fallback, _) ->
                    match fallback with
                    | Some tree -> pending.Push(Decision tree)
                    | None -> ()

                    pending.Push(Cases cases)
                    pending.Push(Expression test)
            | Cases(TCase(test, tree) :: tail) ->
                found <- mask &&& decisionKinds test <> 0UL

                if not tail.IsEmpty then
                    pending.Push(Cases tail)

                pending.Push(Decision tree)
            | Targets(targets, index) ->
                if index < targets.Length then
                    let (TTarget(_, body, _)) = targets[index]

                    if index + 1 < targets.Length then
                        pending.Push(Targets(targets, index + 1))

                    pending.Push(Expression body)
            | Methods(TObjExprMethod(_, _, _, _, body, _) :: tail) ->
                if not tail.IsEmpty then
                    pending.Push(Methods tail)

                pending.Push(Expression body)
            | Interfaces((_, methods) :: tail) ->
                if not tail.IsEmpty then
                    pending.Push(Interfaces tail)

                pending.Push(Methods methods)

        pending.Clear()
        found

[<Struct; NoEquality; NoComparison>]
type Selection =
    {
        Order: int list
        Key: obj
        Declaration: FSharpImplementationFileDeclaration
    }

    member this.Body =
        match this.Declaration with
        | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(_, _, body)
        | FSharpImplementationFileDeclaration.InitAction body -> body
        | FSharpImplementationFileDeclaration.Entity _ -> invalidOp "Expected an expression body."

let rec private ownerPosition owner definition index =
    match definition with
    | TMDefRec(_, _, types, bindings, _) ->
        let mutable found = -1
        let mutable next = index

        for tycon in types do
            if obj.ReferenceEquals(tycon, owner) && not tycon.IsModuleOrNamespace then
                found <- next

            next <- next + 1

        struct (found, next + bindings.Length)
    | TMDefLet _
    | TMDefDo _ -> struct (-1, index + 1)
    | TMDefOpens _ -> struct (-1, index)
    | TMDefs definitions -> ownerPositions owner definitions index

and private ownerPositions owner definitions index =
    match definitions with
    | [] -> struct (-1, index)
    | head :: tail ->
        let struct (found, next) = ownerPosition owner head index

        if found >= 0 then
            struct (found, next)
        else
            ownerPositions owner tail next

type private SelectionState =
    {
        Summary: Summary
        File: FSharpImplementationFileContents
        Path: ResizeArray<int>
        Selected: ResizeArray<Selection>
        CancellationToken: CancellationToken
    }

let private selectBinding state scope index (binding: Binding) =
    if state.Summary.MayProduce binding.Expr then
        let owner =
            match binding.Var.TryDeclaringEntity with
            | Parent entity -> ownerPosition entity.Deref scope 0 |> fun struct (found, _) -> found
            | ParentNone -> -1

        state.Selected.Add
            {
                Order =
                    [
                        yield! state.Path
                        if owner >= 0 then
                            yield owner
                        yield index
                    ]
                Key = binding
                Declaration = state.File.GetDeclaration binding
            }

let rec private collect state scope definition index =
    state.CancellationToken.ThrowIfCancellationRequested()

    match definition with
    | TMDefRec(_, _, types, bindings, _) ->
        let mutable index = index + types.Length

        for binding in bindings do
            match binding with
            | ModuleOrNamespaceBinding.Binding binding -> selectBinding state scope index binding
            | ModuleOrNamespaceBinding.Module(_, contents) ->
                state.Path.Add index
                collect state contents contents 0 |> ignore
                state.Path.RemoveAt(state.Path.Count - 1)

            index <- index + 1

        index
    | TMDefLet(binding, _) ->
        selectBinding state scope index binding
        index + 1
    | TMDefDo(expression, _) ->
        if state.Summary.MayProduce expression then
            state.Selected.Add
                {
                    Order = [ yield! state.Path; yield index ]
                    Key = expression
                    Declaration = state.File.GetDeclaration expression
                }

        index + 1
    | TMDefOpens _ -> index
    | TMDefs definitions -> collectDefinitions state scope definitions index

and private collectDefinitions state scope definitions index =
    match definitions with
    | [] -> index
    | head :: tail -> collectDefinitions state scope tail (collect state scope head index)

let select summary cancellationToken (file: FSharpImplementationFileContents) =
    let selected = ResizeArray()

    let state =
        {
            Summary = summary
            File = file
            Path = ResizeArray()
            Selected = selected
            CancellationToken = cancellationToken
        }

    collect state file.CheckedContents file.CheckedContents 0 |> ignore

    if selected.Count > 1 then
        selected.Sort(Comparison(fun left right -> compare left.Order right.Order))

    selected
