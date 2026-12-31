// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.RuntimeAsyncOperandRewrite

open FSharp.Compiler
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.RuntimeAsync
open FSharp.Compiler.RuntimeAsyncAnalysis
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeOps

let rec private canEvaluateLater g expr =
    match stripDebugPoints expr with
    | Expr.Const _
    | Expr.Lambda _
    | Expr.TyLambda _
    | Expr.Op(TOp.LValueOp(LAddrOf _, _), _, [], _) -> true
    | Expr.Val(vref, _, _) ->
        IsRuntimeAsyncNonPreservableVal g vref.Deref
        || (not vref.IsMutable && not vref.IsTypeFunction)
    | Expr.App(funcExpr, _, _, [], _) -> canEvaluateLater g funcExpr
    | _ -> false

let private bindOperand g (bind: Expr -> Expr) (operand: Expr) =
    let m = operand.Range

    let operandVal, operandExpr =
        mkCompGenLocal m "runtimeAsyncOperand" (tyOfExpr g operand)

    operandExpr, (fun rest -> bind (mkCompGenLet m operandVal operand rest))

let rec private evaluateOperand g bind operand =
    match stripDebugPoints operand with
    | _ when canEvaluateLater g operand -> operand, bind
    | Expr.Op((TOp.ValFieldGetAddr _ | TOp.UnionCaseFieldGetAddr _ | TOp.ILAsm([ I_ldflda _ | I_ldsflda _ | I_ldelema _ ], _)) as op,
              tyargs,
              args,
              m) ->
        let args, bind = (bind, args) ||> List.mapFold (evaluateOperand g)
        let address = Expr.Op(op, tyargs, args, m)

        match args with
        | objOrArray :: _ when not (isByrefTy g (tyOfExpr g objOrArray)) ->
            // The null and bounds checks stay before the suspension.
            address, (fun rest -> bind (mkCompGenSequential m address rest))
        | _ -> address, bind
    | _ -> bindOperand g bind operand

let private tryRewriteOperands g operands rebuild =
    if not (List.exists (IsRuntimeAsyncNonPreservableExpr g) operands) then
        None
    else
        match List.tryFindIndexBack (ContainsSuspensionOutsideMarkers g) operands with
        | None -> None
        | Some lastSuspending ->
            let earlier, rest = List.splitAt lastSuspending operands

            if List.exists (IsRuntimeAsyncNonPreservableExpr g) earlier then
                let earlier, bind = (id, earlier) ||> List.mapFold (evaluateOperand g)
                let suspending, bind = bindOperand g bind rest.Head
                Some(bind (rebuild (earlier @ suspending :: rest.Tail)))
            else
                None

let private replaceTupledArgs args operands =
    let replaceArg operands arg =
        match arg with
        | Expr.Op(TOp.Tuple tupInfo as op, tyargs, elems, m) when not (evalTupInfoIsStruct tupInfo) ->
            let elems, operands = List.splitAt elems.Length operands
            Expr.Op(op, tyargs, elems, m), operands
        | _ -> List.head operands, List.tail operands

    (operands, args) ||> List.mapFold replaceArg |> fst

let RewriteRuntimeAsyncByrefOperands (g: TcGlobals) expr =
    let rewriteOperands expr =
        match expr with
        | Expr.App(funcExpr, funcTy, tyargs, args, m) ->
            tryRewriteOperands g (funcExpr :: List.collect tryDestRefTupleExpr args) (fun operands ->
                Expr.App(operands.Head, funcTy, tyargs, replaceTupledArgs args operands.Tail, m))
        // Only the arguments of a call can be a tuple with a byref element. The call rewrites them.
        | Expr.Op(TOp.Tuple _, _, _, _) -> None
        | Expr.Op(TOp.LValueOp(LByrefSet, vref) as op, tyargs, [ value ], m) ->
            tryRewriteOperands g [ exprForValRef m vref; value ] (fun operands -> Expr.Op(op, tyargs, operands.Tail, m))
        | Expr.Op(op, tyargs, args, m) -> tryRewriteOperands g args (fun args -> Expr.Op(op, tyargs, args, m))
        | _ -> None

    RewriteExpr
        {
            PreIntercept = None
            PreInterceptBinding = None
            PostTransform = rewriteOperands
            RewriteQuotations = false
            StackGuard = StackGuard("RewriteRuntimeAsyncByrefOperands")
        }
        expr
