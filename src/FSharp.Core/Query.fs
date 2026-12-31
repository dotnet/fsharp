// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.FSharp.Linq

open System
open System.Linq
open System.Collections
open System.Collections.Generic

open Microsoft.FSharp
open Microsoft.FSharp.Core
open Microsoft.FSharp.Collections
open Microsoft.FSharp.Quotations
open Microsoft.FSharp.Linq.RuntimeHelpers

#nowarn "64"

[<NoComparison; NoEquality; Sealed>]
type QuerySource<'T, 'Q> (source: seq<'T>) =
     member _.Source = source

[<AutoOpen>]
module Helpers =

    // This helps the somewhat complicated type inference for AverageByNullable and SumByNullable, by making both type in a '+' the same
    let inline plus (x:'T) (y:'T) = Checked.(+) x y

    let inline checkNonNull argName arg =
        match box arg with
        | null -> nullArg argName
        | _ -> ()

    let checkThenBySource (source: seq<'T>) =
        match source with
        | :? IOrderedEnumerable<'T> as source -> source
        | _ -> invalidArg "source" (SR.GetString(SR.thenByError))

// used so we can define the implementation of QueryBuilder before the Query module (so in Query we can safely use methodhandleof)
module ForwardDeclarations =
    type IQueryMethods =
        abstract Execute: Expr<'T> -> 'U
        abstract EliminateNestedQueries: Expr -> Expr

    let mutable Query =
        {
            new IQueryMethods with
                member _.Execute _ = failwith "IQueryMethods.Execute should never be called"
                member _.EliminateNestedQueries _ = failwith "IQueryMethods.EliminateNestedQueries should never be called"
        }

type QueryBuilder() =
    member _.For (source: QuerySource<'T, 'Q>, body: 'T -> QuerySource<'Result, 'Q2>) : QuerySource<'Result, 'Q> =
        QuerySource (Seq.collect (fun x -> (body x).Source) source.Source)

    member _.Zero () =
        QuerySource Seq.empty

    member _.Yield value =
        QuerySource (Seq.singleton value)

    member _.YieldFrom (computation: QuerySource<'T, 'Q>) : QuerySource<'T, 'Q> =
        computation

    // Indicates to the F# compiler that an implicit quotation is added to use of 'query'
    member _.Quote  (quotation: Quotations.Expr<'T>) =
        quotation

    member _.Source (source: IQueryable<'T>) =
        QuerySource source

    member _.Source (source: IEnumerable<'T>) : QuerySource<'T, IEnumerable> =
        QuerySource source

    member _.Contains (source: QuerySource<'T, 'Q>, key) =
        Enumerable.Contains(source.Source, key)

    member _.Select (source: QuerySource<'T, 'Q>, projection) : QuerySource<'U, 'Q> =
        QuerySource (Seq.map projection source.Source)

    member _.Where (source: QuerySource<'T, 'Q>, predicate) : QuerySource<'T, 'Q> =
        QuerySource (Enumerable.Where (source.Source, Func<_, _>(predicate)) )

    member _.Last (source: QuerySource<'T, 'Q>) =
        Enumerable.Last source.Source

    member _.LastOrDefault (source: QuerySource<'T, 'Q>) =
        Enumerable.LastOrDefault source.Source

    member _.ExactlyOne (source: QuerySource<'T, 'Q>) =
        Enumerable.Single source.Source

    member _.ExactlyOneOrDefault (source: QuerySource<'T, 'Q>) =
        Enumerable.SingleOrDefault source.Source

    member _.Count (source: QuerySource<'T, 'Q>) =
        Enumerable.Count source.Source

    member _.Distinct (source: QuerySource<'T, 'Q> when 'T : equality) : QuerySource<'T, 'Q> =
        QuerySource (Enumerable.Distinct source.Source)

    member _.Exists(source: QuerySource<'T, 'Q>, predicate) =
        Enumerable.Any (source.Source, Func<_, _>(predicate))

    member _.All (source: QuerySource<'T, 'Q>, predicate) =
        Enumerable.All (source.Source, Func<_, _>(predicate))

    member _.Head (source: QuerySource<'T, 'Q>) =
        Enumerable.First source.Source

    member _.Nth (source: QuerySource<'T, 'Q>, index: int) =
        Enumerable.ElementAt (source.Source, index)

    member _.Skip (source: QuerySource<'T, 'Q>, count) : QuerySource<'T, 'Q> =
        QuerySource (Enumerable.Skip (source.Source, count))

    member _.SkipWhile (source: QuerySource<'T, 'Q>, predicate) : QuerySource<'T, 'Q> =
        QuerySource (Enumerable.SkipWhile (source.Source, Func<_, _>(predicate)))

    member _.Take (source: QuerySource<'T, 'Q>, count: int) : QuerySource<'T, 'Q> =
        QuerySource (Enumerable.Take (source.Source, count))

    member _.TakeWhile (source: QuerySource<'T, 'Q>, predicate) : QuerySource<'T, 'Q> =
        QuerySource (Enumerable.TakeWhile (source.Source, Func<_, _>(predicate)))

    member _.Find (source: QuerySource<'T, 'Q>, predicate) =
        Enumerable.First (source.Source, Func<_, _>(predicate))

    member _.HeadOrDefault (source: QuerySource<'T, 'Q>) =
        Enumerable.FirstOrDefault source.Source

    member _.MinBy<'T, 'Q, 'Key when 'Key: equality and 'Key: comparison> (source: QuerySource<'T, 'Q>, valueSelector: 'T -> 'Key) =
        Enumerable.Min(source.Source, Func<'T, 'Key>(valueSelector))

    member _.MaxBy<'T, 'Q, 'Key when 'Key: equality and 'Key: comparison> (source: QuerySource<'T, 'Q>, valueSelector: 'T -> 'Key) =
        Enumerable.Max(source.Source, Func<'T, 'Key>(valueSelector))

    member _.MinByNullable<'T, 'Q, 'Key when 'Key: equality and 'Key: comparison and 'Key: (new: unit -> 'Key) and 'Key: struct and 'Key:> ValueType> (source: QuerySource<'T, 'Q>, valueSelector: 'T -> Nullable<'Key>) =
        Enumerable.Min(source.Source, Func<'T, Nullable<'Key>>(valueSelector))

    member _.MaxByNullable<'T, 'Q, 'Key when 'Key: equality and 'Key: comparison and 'Key: (new: unit -> 'Key) and 'Key: struct and 'Key:> ValueType> (source: QuerySource<'T, 'Q>, valueSelector: 'T -> Nullable<'Key>) =
        Enumerable.Max(source.Source, Func<'T, Nullable<'Key>>(valueSelector))

    member inline _.SumByNullable<'T, 'Q, ^Value
                                      when ^Value :> ValueType
                                      and ^Value : struct
                                      and ^Value : (new : unit -> ^Value)
                                      and ^Value : (static member ( + ) : ^Value * ^Value -> ^Value)
                                      and  ^Value : (static member Zero : ^Value)
                                      and default ^Value : int>
                  (source: QuerySource<'T, 'Q>, valueSelector : 'T -> Nullable< ^Value >) : Nullable< ^Value > =

        let source = source.Source
        checkNonNull "source" source
        use e = source.GetEnumerator()
        let mutable acc : ^Value = LanguagePrimitives.GenericZero< ^Value >
        while e.MoveNext() do
            let v : Nullable< ^Value > = valueSelector e.Current
            if v.HasValue then
                acc <- plus acc (v.Value : ^Value)
        Nullable acc

    member inline _.AverageByNullable< 'T, 'Q, ^Value
                                          when ^Value :> ValueType
                                          and ^Value : struct
                                          and ^Value : (new : unit -> ^Value)
                                          and ^Value : (static member ( + ) : ^Value * ^Value -> ^Value)
                                          and  ^Value : (static member DivideByInt : ^Value * int -> ^Value)
                                          and  ^Value : (static member Zero : ^Value)
                                          and default ^Value : float >

             (source: QuerySource<'T, 'Q>, projection: 'T -> Nullable< ^Value >) : Nullable< ^Value > =

        let source = source.Source
        checkNonNull "source" source
        use e = source.GetEnumerator()
        let mutable acc = LanguagePrimitives.GenericZero< ^Value >
        let mutable count = 0
        while e.MoveNext() do
            let v = projection e.Current
            if v.HasValue then
                acc <- plus acc v.Value
            count <- count + 1
        if count = 0 then Nullable() else Nullable(LanguagePrimitives.DivideByInt< ^Value > acc count)

    member inline _.AverageBy< 'T, 'Q, ^Value
                                  when ^Value : (static member ( + ) : ^Value * ^Value -> ^Value)
                                  and  ^Value : (static member DivideByInt : ^Value * int -> ^Value)
                                  and  ^Value : (static member Zero : ^Value)
                                  and default ^Value : float >
             (source: QuerySource<'T, 'Q>, projection: 'T -> ^Value) : ^Value =

        let source = source.Source
        checkNonNull "source" source
        use e = source.GetEnumerator()
        let mutable acc = LanguagePrimitives.GenericZero< ^U >
        let mutable count = 0
        while e.MoveNext() do
            acc <- plus acc (projection e.Current)
            count <- count + 1
        if count = 0 then
            invalidOp "source"
        LanguagePrimitives.DivideByInt< ^U > acc count

    member inline _.SumBy< 'T, 'Q, ^Value
                                  when ^Value : (static member ( + ) : ^Value * ^Value -> ^Value)
                                  and  ^Value : (static member Zero : ^Value)
                                  and default ^Value : int >
             (source: QuerySource<'T, 'Q>, projection : 'T -> ^Value) : ^Value =

        Seq.sumBy projection source.Source

    member _.GroupBy (source: QuerySource<'T, 'Q>, keySelector: _ -> 'Key) : QuerySource<_, 'Q> when 'Key : equality =
        QuerySource (Enumerable.GroupBy(source.Source, Func<_, _>(keySelector)))

    member _.SortBy (source: QuerySource<'T, 'Q>, keySelector: 'T -> 'Key) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.OrderBy(source.Source, Func<_, _>(keySelector)))

    member _.SortByDescending (source: QuerySource<'T, 'Q>, keySelector: 'T -> 'Key) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.OrderByDescending(source.Source, Func<_, _>(keySelector)))

    member _.ThenBy (source: QuerySource<'T, 'Q>, keySelector: 'T -> 'Key) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.ThenBy(checkThenBySource source.Source, Func<_, _>(keySelector)))

    member _.ThenByDescending (source: QuerySource<'T, 'Q>, keySelector: 'T -> 'Key) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.ThenByDescending(checkThenBySource source.Source, Func<_, _>(keySelector)))

    member _.SortByNullable (source: QuerySource<'T, 'Q>, keySelector: 'T -> Nullable<'Key>) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.OrderBy(source.Source, Func<_, _>(keySelector)))

    member _.SortByNullableDescending (source: QuerySource<'T, 'Q>, keySelector: 'T -> Nullable<'Key>) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.OrderByDescending(source.Source, Func<_, _>(keySelector)))

    member _.ThenByNullable (source: QuerySource<'T, 'Q>, keySelector: 'T -> Nullable<'Key>) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.ThenBy(checkThenBySource source.Source, Func<_, _>(keySelector)))

    member _.ThenByNullableDescending (source:  QuerySource<'T, 'Q>, keySelector: 'T -> Nullable<'Key>) : QuerySource<'T, 'Q> when 'Key : equality and 'Key : comparison =
        QuerySource (Enumerable.ThenByDescending(checkThenBySource source.Source, Func<_, _>(keySelector)))

    member _.GroupValBy<'T, 'Key, 'Result, 'Q when 'Key : equality > (source: QuerySource<'T, 'Q>, resultSelector: 'T -> 'Result, keySelector: 'T -> 'Key) : QuerySource<IGrouping<'Key, 'Result>, 'Q> =
        QuerySource (Enumerable.GroupBy(source.Source, Func<'T, 'Key>(keySelector), Func<'T, 'Result>(resultSelector)))

    member _.Join  (outerSource: QuerySource<_, 'Q>, innerSource: QuerySource<_, 'Q>, outerKeySelector, innerKeySelector, resultSelector) : QuerySource<_, 'Q> =
        QuerySource (Enumerable.Join(outerSource.Source, innerSource.Source, Func<_, _>(outerKeySelector), Func<_, _>(innerKeySelector), Func<_, _, _>(resultSelector)))

    member _.GroupJoin (outerSource: QuerySource<_, 'Q>, innerSource: QuerySource<_, 'Q>, outerKeySelector, innerKeySelector, resultSelector: _ ->  seq<_> -> _) : QuerySource<_, 'Q> =
        QuerySource (Enumerable.GroupJoin(outerSource.Source, innerSource.Source, Func<_, _>(outerKeySelector), Func<_, _>(innerKeySelector), Func<_, _, _>(resultSelector)))

    member _.LeftOuterJoin (outerSource: QuerySource<_, 'Q>, innerSource: QuerySource<_, 'Q>, outerKeySelector, innerKeySelector, resultSelector: _ ->  seq<_> -> _) : QuerySource<_, 'Q> =
        QuerySource (Enumerable.GroupJoin(outerSource.Source, innerSource.Source, Func<_, _>(outerKeySelector), Func<_, _>(innerKeySelector), Func<_, _, _>(fun x (g: seq<_>) -> resultSelector x (g.DefaultIfEmpty()))))

    member _.RunQueryAsValue  (q: Quotations.Expr<'T>) : 'T =
        ForwardDeclarations.Query.Execute q

    member _.RunQueryAsEnumerable (q: Quotations.Expr<QuerySource<'T, IEnumerable>>) : IEnumerable<'T> =
        let queryAfterEliminatingNestedQueries = ForwardDeclarations.Query.EliminateNestedQueries q
        let queryAfterCleanup = Adapters.CleanupLeaf queryAfterEliminatingNestedQueries
        (LeafExpressionConverter.EvaluateQuotation queryAfterCleanup :?> QuerySource<'T, IEnumerable>).Source

    member _.RunQueryAsQueryable (q: Quotations.Expr<QuerySource<'T, IQueryable>>) : IQueryable<'T> =
        ForwardDeclarations.Query.Execute q

    member this.Run q = this.RunQueryAsQueryable q

namespace Microsoft.FSharp.Linq.QueryRunExtensions

    open Microsoft.FSharp.Core

    [<AutoOpen>]
    module LowPriority =
        type Microsoft.FSharp.Linq.QueryBuilder with
            [<CompiledName("RunQueryAsValue")>]
            member this.Run (q: Microsoft.FSharp.Quotations.Expr<'T>) = this.RunQueryAsValue q

    [<AutoOpen>]
    module HighPriority =
        type Microsoft.FSharp.Linq.QueryBuilder with
            [<CompiledName("RunQueryAsEnumerable")>]
            member this.Run (q: Microsoft.FSharp.Quotations.Expr<Microsoft.FSharp.Linq.QuerySource<'T, System.Collections.IEnumerable>>) = this.RunQueryAsEnumerable q

namespace Microsoft.FSharp.Linq

open System
open System.Linq
open System.Collections
open System.Collections.Generic
open System.Linq.Expressions
open System.Reflection
open Microsoft.FSharp.Core
open Microsoft.FSharp.Core.LanguagePrimitives.IntrinsicOperators
open Microsoft.FSharp.Collections
open Microsoft.FSharp.Linq
open Microsoft.FSharp.Linq.RuntimeHelpers.Adapters
open Microsoft.FSharp.Linq.RuntimeHelpers
open Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter
open Microsoft.FSharp.Quotations
open Microsoft.FSharp.Quotations.Patterns
open Microsoft.FSharp.Quotations.DerivedPatterns
open Microsoft.FSharp.Reflection

open Microsoft.FSharp.Linq.QueryRunExtensions

[<CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module Query =

    let ConvVar (v: Var) =
        Expression.Parameter(v.Type, v.Name)

    let asExpr x = (x :> Expression)

    let (|Getter|_|) (prop: PropertyInfo) =
        match prop.GetGetMethod true with
        | null -> None
        | v -> Some v
    let (|GenericArgs|) (minfo: MethodInfo) = minfo.GetGenericArguments() |> Array.toList

    // Match 'f x'
    let (|SpecificCall1|_|) q =
       let (|CallQ|_|) = (|SpecificCallToMethod|_|) q
       function
       | CallQ (Some builderObj, GenericArgs tyargs, [arg1]) -> Some(builderObj, tyargs, arg1)
       | _ -> None

    // Match 'f x y' or 'f (x, y)'
    let (|SpecificCall2|_|) q =
       let (|CallQ|_|) = (|SpecificCallToMethod|_|) q
       function
       | CallQ (Some builderObj, GenericArgs tyargs, [arg1; arg2]) -> Some(builderObj, tyargs, arg1, arg2)
       | _ -> None

    // Match 'f x y z' or 'f (x, y, z)'
    let (|SpecificCall3|_|) q =
       let (|CallQ|_|) = (|SpecificCallToMethod|_|) q
       function
       | CallQ (Some builderObj, GenericArgs tyargs, [arg1; arg2; arg3]) -> Some(builderObj, tyargs, arg1, arg2, arg3)
       | _ -> None

    /// (fun (x, y) -> z) is represented as 'fun p -> let x = p#0 let y = p#1' etc.
    /// This reverses this encoding, but does not de-tuple the input variable into multiple variables.
    let (|LambdaNoDetupling|_|) (lam: Expr) =
        /// Strip off the 'let' bindings for an LambdaNoDetupling
        let rec stripSuccessiveProjLets (p: Var) n expr =
            match expr with
            | Let(v1, (TupleGet(Var pA, m) as e1), rest)
                  when p = pA && m = n->
                      let restvs, b = stripSuccessiveProjLets p (n+1) rest
                      (v1, e1) :: restvs, b
            | _ -> ([], expr)
        match lam with
        | Lambda(v, body) ->
              let projs, b = stripSuccessiveProjLets v 0 body
              Some(v, projs, b)
        | _ -> None

    let restoreTupleProjections projs b = List.foldBack (fun (v, e) acc -> Expr.Let (v, e, acc)) projs b

    let (|LambdasNoDetupling|_|) (inpExpr: Expr) =
        let rec loop rvs rprojs e =
            match  e with
            | LambdaNoDetupling(v, projs, body) -> loop (v :: rvs) (projs :: rprojs) body
            | _ ->
                match rvs with
                | [] -> None
                | _ -> Some(List.rev rvs, restoreTupleProjections (List.concat (List.rev rprojs)) e)
        loop [] [] inpExpr


    let GetGenericMethodDefinition (methInfo:MethodInfo) =
        if methInfo.IsGenericMethod then methInfo.GetGenericMethodDefinition() else methInfo

    let CallGenericStaticMethod (methHandle:RuntimeMethodHandle) =
        let methInfo = methHandle |> MethodInfo.GetMethodFromHandle :?> MethodInfo
        fun (tyargs: Type list, args: objnull list) ->
            let methInfo = if methInfo.IsGenericMethod then methInfo.MakeGenericMethod(Array.ofList tyargs) else methInfo
            try
               methInfo.Invoke(null, Array.ofList args)
            with :? TargetInvocationException as exn ->
              raise exn.InnerException

    let CallGenericInstanceMethod (methHandle:RuntimeMethodHandle) =
        let methInfo = methHandle |> MethodInfo.GetMethodFromHandle :?> MethodInfo
        fun (objExpr:obj, tyargs: Type list, args: objnull list) ->
            let methInfo = if methInfo.IsGenericMethod then methInfo.MakeGenericMethod(Array.ofList tyargs) else methInfo
            try
               methInfo.Invoke(objExpr, Array.ofList args)
            with :? TargetInvocationException as exn ->
              raise exn.InnerException

    let BindGenericStaticMethod (methInfo:MethodInfo) tyargs =
        if methInfo.IsGenericMethod then
            methInfo.GetGenericMethodDefinition().MakeGenericMethod(Array.ofList tyargs)
        else
            methInfo

    let MakeGenericStaticMethod (methHandle:RuntimeMethodHandle) =
        let methInfo = methHandle |> MethodInfo.GetMethodFromHandle :?> MethodInfo
        (fun (tyargs: Type list, args: Expr list) -> Expr.Call (BindGenericStaticMethod methInfo tyargs, args))

    let MakeGenericInstanceMethod (methHandle:RuntimeMethodHandle) =
        let methInfo = methHandle |> MethodInfo.GetMethodFromHandle :?> MethodInfo
        (fun (obj: Expr, tyargs: Type list, args: Expr list) -> Expr.Call (obj, BindGenericStaticMethod methInfo tyargs, args))

    let ImplicitExpressionConversionHelperMethodInfo =
        methodhandleof ImplicitExpressionConversionHelper
        |> MethodInfo.GetMethodFromHandle
        :?> MethodInfo

    let MakeImplicitExpressionConversion (x: Expr) = Expr.Call (ImplicitExpressionConversionHelperMethodInfo.MakeGenericMethod [| x.Type |], [ x ])

    let NT = typedefof<System.Nullable<int>>

    let FT1 = typedefof<System.Func<_, _>>

    let FT2 = typedefof<System.Func<_, _, _>>

    let boolTy = typeof<bool>

    let MakeNullableTy ty = NT.MakeGenericType [| ty |]

    let MakeQueryFuncTy (dty, rty) = FT1.MakeGenericType [| dty; rty |]

    let MakeQueryFunc2Ty (dty1, dty2, rty) = FT2.MakeGenericType [| dty1; dty2; rty |]

    let IEnumerableTypeDef = typedefof<IEnumerable<_>>

    let IQueryableTypeDef = typedefof<IQueryable<_>>

    let QuerySourceTypeDef = typedefof<QuerySource<_, _>>

    let MakeIEnumerableTy dty= IEnumerableTypeDef.MakeGenericType [| dty|]

    let MakeIQueryableTy dty= IQueryableTypeDef.MakeGenericType [| dty|]

    let IsQuerySourceTy (ty: Type) = ty.IsGenericType && ty.GetGenericTypeDefinition() = QuerySourceTypeDef

    let IsIQueryableTy (ty: Type) = ty.IsGenericType && ty.GetGenericTypeDefinition() = IQueryableTypeDef

    let IsIEnumerableTy (ty: Type) = ty.IsGenericType && ty.GetGenericTypeDefinition() = IEnumerableTypeDef

    // Check a tag type on QuerySource is IQueryable
    let qTyIsIQueryable (ty : Type) = not (Type.op_Equality(ty, typeof<IEnumerable>))

    let FuncExprToDelegateExpr (srcTy, targetTy, v, body) =
        Expr.NewDelegate (Expression.GetFuncType [| srcTy; targetTy |], [v], body)

    /// Project F# function expressions to Linq LambdaExpression nodes
    let FuncExprToLinqFunc2Expression (srcTy, targetTy, v, body) =
        FuncExprToDelegateExpr(srcTy, targetTy, v, body) |> MakeImplicitExpressionConversion |> QuotationToExpression

    let FuncExprToLinqFunc2 (srcTy, targetTy, v, body) =
        FuncExprToDelegateExpr(srcTy, targetTy, v, body) |> EvaluateQuotation

    let MakersCallers F = CallGenericStaticMethod F, MakeGenericStaticMethod F

    let MakersCallersInstance F = CallGenericInstanceMethod F, MakeGenericInstanceMethod F

    let MakersCallers2 FQ FE = MakersCallers FQ, MakersCallers FE

    let MakeOrCallContainsOrElementAt FQ FE =
        let (CQ, MQ), (CE, ME) = MakersCallers2 FQ FE
        let Make (isIQ, srcItemTy: Type, src: Expr, key: Expr) =
            if isIQ then
                //let key = MakeImplicitExpressionConversion key
                MQ ([srcItemTy], [src; key])
            else
                ME ([srcItemTy], [src; key])

        let Call (isIQ, srcItemTy, src:objnull, key: Expr) =
            let key = key |> EvaluateQuotation
            let C = if isIQ then CQ else CE
            C ([srcItemTy], [src; box key])
        Make, Call

    let MakeContains, CallContains =
        let FQ = methodhandleof (fun (x, y) -> Queryable.Contains(x, y))
        let FE = methodhandleof (fun (x, y) -> Enumerable.Contains(x, y))
        MakeOrCallContainsOrElementAt FQ FE

    let MakeElementAt, CallElementAt =
        let FQ = methodhandleof (fun (x, y) -> Queryable.ElementAt(x, (y: int)))
        let FE = methodhandleof (fun (x, y) -> Enumerable.ElementAt(x, (y: int)))
        MakeOrCallContainsOrElementAt FQ FE

    let MakeOrCallMinByOrMaxBy FQ FE =
        let (CQ, MQ), (CE, ME) = MakersCallers2 FQ FE
        let Make (isIQ, src: Expr, v: Var, valSelector: Expr) =
            let srcItemTy = v.Type
            let keyElemTy = valSelector.Type
            let valSelector = FuncExprToDelegateExpr (srcItemTy, keyElemTy, v, valSelector)

            if isIQ then
                let valSelector = MakeImplicitExpressionConversion valSelector
                MQ ([srcItemTy; keyElemTy], [src; valSelector])
            else
                ME ([srcItemTy; keyElemTy], [src; valSelector])

        let Call (isIQ, srcItemTy: Type, _keyItemTy: Type, src:objnull, keyElemTy: Type, v: Var, res: Expr) =
            if isIQ then
                let selector = FuncExprToLinqFunc2Expression (srcItemTy, keyElemTy, v, res)
                CQ ([srcItemTy; keyElemTy], [src; box selector])
            else
                let selector = FuncExprToLinqFunc2 (srcItemTy, keyElemTy, v, res)
                CE ([srcItemTy; keyElemTy], [src; selector])
        Make, Call

    let (MakeMinBy: bool * Expr * Var * Expr -> Expr), (CallMinBy : bool * Type * Type * objnull * Type * Var * Expr -> obj) =
        let FQ = methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.Min(x, y))
        let FE = methodhandleof (fun (x, y: Func<_, 'Result>) -> Enumerable.Min(x, y))
        MakeOrCallMinByOrMaxBy FQ FE

    let MakeMaxBy, CallMaxBy =
        let FQ = methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.Max(x, y))
        let FE = methodhandleof (fun (x, y: Func<_, 'Result>) -> Enumerable.Max(x, y))
        MakeOrCallMinByOrMaxBy FQ FE

    let MakeMinByNullable, CallMinByNullable =
        // Note there is no separate LINQ overload for Min on nullables - the one implementation just magically skips nullable elements
        let FQ = methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.Min(x, y))
        let FE = methodhandleof (fun (x, y: Func<_, 'Result>) -> Enumerable.Min(x, y))
        MakeOrCallMinByOrMaxBy FQ FE

    let MakeMaxByNullable, CallMaxByNullable =
        // Note there is no separate LINQ overload for Max on nullables - the one implementation just magically skips nullable elements
        let FQ = methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.Max(x, y))
        let FE = methodhandleof (fun (x, y: Func<_, 'Result>) -> Enumerable.Max(x, y))
        MakeOrCallMinByOrMaxBy FQ FE

    let MakeOrCallAnyOrAllOrFirstFind FQ FE =
        let (CQ, MQ), (CE, ME) = MakersCallers2 FQ FE
        let Make (isIQ, src: Expr, v: Var, predicate: Expr) =
            let srcItemTy= v.Type
            let predicate = FuncExprToDelegateExpr (srcItemTy, boolTy, v, predicate)

            if isIQ then
                let predicate = MakeImplicitExpressionConversion predicate
                MQ ([srcItemTy], [src; predicate])
            else
                ME ([srcItemTy], [src; predicate])

        let Call (isIQ, srcItemTy: Type, src:objnull, v: Var, res: Expr) =
            if isIQ then
                let selector = FuncExprToLinqFunc2Expression (srcItemTy, boolTy, v, res)
                CQ ([srcItemTy], [src; box selector])
            else
                let selector = FuncExprToLinqFunc2 (srcItemTy, boolTy, v, res)
                CE ([srcItemTy], [src; selector])
        Make, Call

    let MakeAny, CallAny =
        let FQ = methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.Any(x, y))
        let FE = methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.Any(x, y))
        MakeOrCallAnyOrAllOrFirstFind FQ FE

    let MakeAll, CallAll =
        let FQ = methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.All(x, y))
        let FE = methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.All(x, y))
        MakeOrCallAnyOrAllOrFirstFind FQ FE

    let MakeFirstFind, CallFirstFind =
        let FQ = methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.First(x, y))
        let FE = methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.First(x, y))
        MakeOrCallAnyOrAllOrFirstFind FQ FE

    let MakeOrCallAverageByOrSumByGeneric (isNullable, fq_double, fq_single, fq_decimal, fq_int32, fq_int64, fe_double, fe_single, fe_decimal, fe_int32, fe_int64, FE) =
        let (cq_double, mq_double), (ce_double, me_double) = MakersCallers2 fq_double fe_double
        let (cq_single, mq_single), (ce_single, me_single) = MakersCallers2 fq_single fe_single
        let (cq_decimal, mq_decimal), (ce_decimal, me_decimal) = MakersCallers2 fq_decimal fe_decimal
        let (cq_int32, mq_int32), (ce_int32, me_int32) = MakersCallers2 fq_int32 fe_int32
        let (cq_int64, mq_int64), (ce_int64, me_int64) = MakersCallers2 fq_int64 fe_int64
        // The F# implementation is an instance method on QueryBuilder
        let CE, ME = MakersCallersInstance FE
        let failDueToUnsupportedInputTypeInSumByOrAverageBy() = invalidOp (SR.GetString(SR.failDueToUnsupportedInputTypeInSumByOrAverageBy))

        let Make (qb: Expr, isIQ, src: Expr, v: Var, res: Expr) =
            let srcItemTy = v.Type
            let resTy = res.Type
            let resTyNoNullable =
                if isNullable then
                    assert resTy.IsGenericType
                    assert (resTy.GetGenericTypeDefinition() = typedefof<Nullable<int>>)
                    resTy.GetGenericArguments().[0]
                else
                    resTy
            let selector = FuncExprToDelegateExpr (srcItemTy, resTy, v, res)
            if isIQ then
                let selector = MakeImplicitExpressionConversion selector
                let maker =
                    match resTyNoNullable with
                    | ty when Type.op_Equality(ty, typeof<double>)  -> mq_double
                    | ty when Type.op_Equality(ty, typeof<single>)  -> mq_single
                    | ty when Type.op_Equality(ty, typeof<decimal>) -> mq_decimal
                    | ty when Type.op_Equality(ty, typeof<int32>)   -> mq_int32
                    | ty when Type.op_Equality(ty, typeof<int64>)   -> mq_int64
                    | _ -> failDueToUnsupportedInputTypeInSumByOrAverageBy()
                maker ([srcItemTy], [src; selector])
            else
                // Try to dynamically invoke a LINQ method if one exists, since these may be optimized over arrays etc.
                match resTyNoNullable with
                | ty when Type.op_Equality(ty, typeof<double>)  -> me_double ([srcItemTy], [src; selector])
                | ty when Type.op_Equality(ty, typeof<single>)  -> me_single ([srcItemTy], [src; selector])
                | ty when Type.op_Equality(ty, typeof<decimal>) -> me_decimal ([srcItemTy], [src; selector])
                | ty when Type.op_Equality(ty, typeof<int32>)   -> me_int32 ([srcItemTy], [src; selector])
                | ty when Type.op_Equality(ty, typeof<int64>)   -> me_int64 ([srcItemTy], [src; selector])
                | _ ->
                    // The F# implementation needs a QuerySource as a parameter.
                    let qTy = typeof<IEnumerable>
                    let ctor = typedefof<QuerySource<_, _>>.MakeGenericType([|srcItemTy; qTy|]).GetConstructors().[0]
                    let src = Expr.NewObject (ctor, [src])
                    // The F# implementation needs an FSharpFunc as a parameter.
                    let selector = Expr.Lambda (v, res)
                    ME (qb, [srcItemTy; qTy; resTyNoNullable], [src; selector])

        let Call (qb:obj, isIQ, srcItemTy: Type, resTyNoNullable: Type, src:objnull, resTy: Type, v: Var, res: Expr) =
            if isIQ then
                let selector = FuncExprToLinqFunc2Expression (srcItemTy, resTy, v, res)
                let caller =
                    match resTyNoNullable with
                    | ty when Type.op_Equality(ty, typeof<double>)  -> cq_double
                    | ty when Type.op_Equality(ty, typeof<single>)  -> cq_single
                    | ty when Type.op_Equality(ty, typeof<decimal>) -> cq_decimal
                    | ty when Type.op_Equality(ty, typeof<int32>)   -> cq_int32
                    | ty when Type.op_Equality(ty, typeof<int64>)   -> cq_int64
                    | _ -> failDueToUnsupportedInputTypeInSumByOrAverageBy()
                caller ([srcItemTy], [src; box selector]) : obj
            else
                // Try to dynamically invoke a LINQ method if one exists, since these may be optimized over arrays etc.
                let linqMethOpt =
                    match resTyNoNullable with
                    | ty when Type.op_Equality(ty, typeof<double>)  -> Some ce_double
                    | ty when Type.op_Equality(ty, typeof<single>)  -> Some ce_single
                    | ty when Type.op_Equality(ty, typeof<decimal>) -> Some ce_decimal
                    | ty when Type.op_Equality(ty, typeof<int32>)   -> Some ce_int32
                    | ty when Type.op_Equality(ty, typeof<int64>)   -> Some ce_int64
                    | _ -> None
                match linqMethOpt with
                | Some ce ->
                    // A LINQ method needs a Delegate as a parameter
                    let selector = FuncExprToLinqFunc2 (srcItemTy, resTy, v, res)
                    ce ([srcItemTy], [src; selector])
                | None ->
                    // The F# implementation needs a QuerySource as a parameter.
                    let qTy = typeof<IEnumerable>
                    let ctor = typedefof<QuerySource<_, _>>.MakeGenericType([|srcItemTy; qTy|]).GetConstructors().[0]
                    let srcE =
                        try
                           ctor.Invoke [|src|]
                        with :? TargetInvocationException as exn ->
                           raise exn.InnerException

                    // The F# implementation needs an FSharpFunc as a parameter.
                    let selectorE = Expr.Lambda (v, res) |> EvaluateQuotation
                    CE (qb, [srcItemTy; qTy; resTy], [srcE; selectorE])
        Make, Call

    let MakeAverageBy, CallAverageBy =
        let FQ_double = methodhandleof (fun (x, y: Expression<Func<_, double>>) -> Queryable.Average(x, y))
        let FQ_single = methodhandleof (fun (x, y: Expression<Func<_, single>>) -> Queryable.Average(x, y))
        let FQ_decimal = methodhandleof (fun (x, y: Expression<Func<_, decimal>>) -> Queryable.Average(x, y))
        let FQ_int32 = methodhandleof (fun (x, y: Expression<Func<_, int32>>) -> Queryable.Average(x, y))
        let FQ_int64 = methodhandleof (fun (x, y: Expression<Func<_, int64>>) -> Queryable.Average(x, y))
        let FE_double = methodhandleof (fun (x, y: Func<_, double>) -> Enumerable.Average(x, y))
        let FE_single = methodhandleof (fun (x, y: Func<_, single>) -> Enumerable.Average(x, y))
        let FE_decimal = methodhandleof (fun (x, y: Func<_, decimal>) -> Enumerable.Average(x, y))
        let FE_int32 = methodhandleof (fun (x, y: Func<_, int32>) -> Enumerable.Average(x, y))
        let FE_int64 = methodhandleof (fun (x, y: Func<_, int64>) -> Enumerable.Average(x, y))
        let FE = methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<_, _>, arg2:_->double) -> query.AverageBy(arg1, arg2))
        MakeOrCallAverageByOrSumByGeneric (false, FQ_double, FQ_single, FQ_decimal, FQ_int32, FQ_int64, FE_double, FE_single, FE_decimal, FE_int32, FE_int64, FE)

    let MakeAverageByNullable, CallAverageByNullable =
        let FQ_double = methodhandleof (fun (x, y: Expression<Func<_, Nullable<double>>>) -> Queryable.Average(x, y))
        let FQ_single = methodhandleof (fun (x, y: Expression<Func<_, Nullable<single>>>) -> Queryable.Average(x, y))
        let FQ_decimal = methodhandleof (fun (x, y: Expression<Func<_, Nullable<decimal>>>) -> Queryable.Average(x, y))
        let FQ_int32 = methodhandleof (fun (x, y: Expression<Func<_, Nullable<int32>>>) -> Queryable.Average(x, y))
        let FQ_int64 = methodhandleof (fun (x, y: Expression<Func<_, Nullable<int64>>>) -> Queryable.Average(x, y))
        let FE_double = methodhandleof (fun (x, y: Func<_, Nullable<double>>) -> Enumerable.Average(x, y))
        let FE_single = methodhandleof (fun (x, y: Func<_, Nullable<single>>) -> Enumerable.Average(x, y))
        let FE_decimal = methodhandleof (fun (x, y: Func<_, Nullable<decimal>>) -> Enumerable.Average(x, y))
        let FE_int32 = methodhandleof (fun (x, y: Func<_, Nullable<int32>>) -> Enumerable.Average(x, y))
        let FE_int64 = methodhandleof (fun (x, y: Func<_, Nullable<int64>>) -> Enumerable.Average(x, y))
        let FE = methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<_, _>, arg2:_->Nullable<double>) -> query.AverageByNullable(arg1, arg2))
        MakeOrCallAverageByOrSumByGeneric (true, FQ_double, FQ_single, FQ_decimal, FQ_int32, FQ_int64, FE_double, FE_single, FE_decimal, FE_int32, FE_int64, FE)


    let MakeSumBy, CallSumBy =
        let FQ_double = methodhandleof (fun (x, y: Expression<Func<_, double>>) -> Queryable.Sum(x, y))
        let FQ_single = methodhandleof (fun (x, y: Expression<Func<_, single>>) -> Queryable.Sum(x, y))
        let FQ_decimal = methodhandleof (fun (x, y: Expression<Func<_, decimal>>) -> Queryable.Sum(x, y))
        let FQ_int32 = methodhandleof (fun (x, y: Expression<Func<_, int32>>) -> Queryable.Sum(x, y))
        let FQ_int64 = methodhandleof (fun (x, y: Expression<Func<_, int64>>) -> Queryable.Sum(x, y))
        let FE_double = methodhandleof (fun (x, y: Func<_, double>) -> Enumerable.Sum(x, y))
        let FE_single = methodhandleof (fun (x, y: Func<_, single>) -> Enumerable.Sum(x, y))
        let FE_decimal = methodhandleof (fun (x, y: Func<_, decimal>) -> Enumerable.Sum(x, y))
        let FE_int32 = methodhandleof (fun (x, y: Func<_, int32>) -> Enumerable.Sum(x, y))
        let FE_int64 = methodhandleof (fun (x, y: Func<_, int64>) -> Enumerable.Sum(x, y))
        let FE = methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<_, _>, arg2:_->double) -> query.SumBy(arg1, arg2))
        MakeOrCallAverageByOrSumByGeneric (false, FQ_double, FQ_single, FQ_decimal, FQ_int32, FQ_int64, FE_double, FE_single, FE_decimal, FE_int32, FE_int64, FE)

    let MakeSumByNullable, CallSumByNullable =
        let FQ_double = methodhandleof (fun (x, y: Expression<Func<_, Nullable<double>>>) -> Queryable.Sum(x, y))
        let FQ_single = methodhandleof (fun (x, y: Expression<Func<_, Nullable<single>>>) -> Queryable.Sum(x, y))
        let FQ_decimal = methodhandleof (fun (x, y: Expression<Func<_, Nullable<decimal>>>) -> Queryable.Sum(x, y))
        let FQ_int32 = methodhandleof (fun (x, y: Expression<Func<_, Nullable<int32>>>) -> Queryable.Sum(x, y))
        let FQ_int64 = methodhandleof (fun (x, y: Expression<Func<_, Nullable<int64>>>) -> Queryable.Sum(x, y))
        let FE_double = methodhandleof (fun (x, y: Func<_, Nullable<double>>) -> Enumerable.Sum(x, y))
        let FE_single = methodhandleof (fun (x, y: Func<_, Nullable<single>>) -> Enumerable.Sum(x, y))
        let FE_decimal = methodhandleof (fun (x, y: Func<_, Nullable<decimal>>) -> Enumerable.Sum(x, y))
        let FE_int32 = methodhandleof (fun (x, y: Func<_, Nullable<int32>>) -> Enumerable.Sum(x, y))
        let FE_int64 = methodhandleof (fun (x, y: Func<_, Nullable<int64>>) -> Enumerable.Sum(x, y))
        let FE = methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<_, _>, arg2:_->Nullable<double>) -> query.SumByNullable(arg1, arg2))
        MakeOrCallAverageByOrSumByGeneric (true, FQ_double, FQ_single, FQ_decimal, FQ_int32, FQ_int64, FE_double, FE_single, FE_decimal, FE_int32, FE_int64, FE)

    let MakeOrCallSimpleOp FQ FE =
        let (CQ, MQ), (CE, ME) = MakersCallers2 FQ FE
        let Make (isIQ, srcItemTy, src: Expr) =
            if isIQ then
                MQ ([srcItemTy], [src])
            else
                ME ([srcItemTy], [src])
        let Call (isIQ, srcItemTy, src) =
            (if isIQ then CQ else CE) ([srcItemTy], [src])
        Make, Call

    let MakeFirst, CallFirst = MakeOrCallSimpleOp (methodhandleof Queryable.First) (methodhandleof Enumerable.First)

    let MakeFirstOrDefault, CallFirstOrDefault = MakeOrCallSimpleOp (methodhandleof Queryable.FirstOrDefault) (methodhandleof
                                                                                                                   Enumerable.FirstOrDefault
                                                     )

    let MakeLast, CallLast = MakeOrCallSimpleOp (methodhandleof Queryable.Last) (methodhandleof Enumerable.Last)

    let MakeLastOrDefault, CallLastOrDefault = MakeOrCallSimpleOp (methodhandleof Queryable.LastOrDefault) (methodhandleof
                                                                                                                Enumerable.LastOrDefault
                                                   )

    let MakeSingle, CallSingle = MakeOrCallSimpleOp (methodhandleof Queryable.Single) (methodhandleof Enumerable.Single)

    let MakeSingleOrDefault, CallSingleOrDefault = MakeOrCallSimpleOp (methodhandleof Queryable.SingleOrDefault) (methodhandleof
                                                                                                                      Enumerable.SingleOrDefault
                                                       )

    let MakeCount, CallCount = MakeOrCallSimpleOp (methodhandleof Queryable.Count) (methodhandleof Enumerable.Count)

    let MakeDefaultIfEmpty = MakeGenericStaticMethod (methodhandleof Enumerable.DefaultIfEmpty)

    /// Indicates if we can eliminate redundant 'Select(x=>x)' nodes
    type CanEliminate =
        /// Inside a query construct, can eliminate redundant 'Select'
        | Yes = 0
        /// At the very outer of a query or nested query - can't eliminate redundant 'Select'
        | No = 1

    let MakeSelect =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.Select(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.Select(x, y)))
        fun (canElim, isIQ, src: Expr, v: Var, f: Expr) ->

            // Eliminate degenerate 'Select(x => x)', except for the very outer-most cases
            match f with
            |  Var v2 when v = v2 && canElim = CanEliminate.Yes -> src
            | _ ->
            let srcItemTy = v.Type
            let targetTy = f.Type
            let selector = Expr.NewDelegate (MakeQueryFuncTy(srcItemTy, targetTy), [v], f)

            if isIQ then
                let selector = MakeImplicitExpressionConversion selector
                FQ ([srcItemTy; targetTy], [src; selector])
            else
                //printfn "found FE"
                FE ([srcItemTy; targetTy], [src; selector])

    let MakeAppend =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y) -> Queryable.Concat(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y) -> Enumerable.Concat(x, y)))
        fun (isIQ, srcItemTy, src1: Expr, src2: Expr) ->
            if isIQ then
               FQ ([srcItemTy], [src1; src2])
            else
               FE ([srcItemTy], [src1; src2])

    let MakeAsQueryable =
        let F = MakeGenericStaticMethod (methodhandleof (fun (x:seq<_>) -> Queryable.AsQueryable x))
        fun (ty, src) ->
            F ([ty], [src])

    let MakeEnumerableEmpty =
        let F = MakeGenericStaticMethod (methodhandleof (fun _x -> Enumerable.Empty()))
        fun ty ->
            F ([ty], [])

    let MakeEmpty =
        fun ty ->
            MakeAsQueryable (ty, MakeEnumerableEmpty ty)

    let MakeSelectMany =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x: IQueryable<_>, y: Expression<Func<_, _>>, z: Expression<Func<_, _, _>>) -> Queryable.SelectMany(x, y, z)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x: IEnumerable<_>, y: Func<_, _>, z: Func<_, _, _>) -> Enumerable.SelectMany(x, y, z)))
        fun (isIQ, resTy: Type, src: Expr, srcItemVar: Var, interimSelectorBody: Expr, interimVar: Var, targetSelectorBody: Expr) ->
            let srcItemTy = srcItemVar.Type
            let interimTy = interimVar.Type
            let interimSelector = Expr.NewDelegate (MakeQueryFuncTy(srcItemTy, MakeIEnumerableTy interimTy), [srcItemVar], interimSelectorBody)
            let targetSelector = Expr.NewDelegate (MakeQueryFunc2Ty(srcItemTy, interimTy, resTy), [srcItemVar; interimVar], targetSelectorBody)

            if isIQ then
                let interimSelector = MakeImplicitExpressionConversion interimSelector
                let targetSelector = MakeImplicitExpressionConversion targetSelector
                FQ ([srcItemTy; interimTy; resTy], [src; interimSelector; targetSelector])
            else
                FE ([srcItemTy; interimTy; resTy], [src; interimSelector; targetSelector])

    let MakeWhere =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.Where(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.Where(x, y)))
        fun (isIQ, src: Expr, v: Var, f) ->
            let selector = Expr.NewDelegate (MakeQueryFuncTy(v.Type, typeof<bool>), [v], f)

            if isIQ then
                let selector = MakeImplicitExpressionConversion selector
                FQ ([v.Type], [src; selector])
            else
                FE ([v.Type], [src; selector])

    let MakeOrderByOrThenBy FQ FE =
        fun (isIQ, src: Expr, v: Var, keySelector: Expr) ->
            let srcItemTy = v.Type
            let keyItemTy = keySelector.Type
            let selector = Expr.NewDelegate (MakeQueryFuncTy(srcItemTy, keyItemTy), [v], keySelector)
            if isIQ then
                let selector = MakeImplicitExpressionConversion selector
                FQ ([srcItemTy; keyItemTy], [src; selector])
            else
                FE ([srcItemTy; keyItemTy], [src; selector])

    let MakeOrderBy =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.OrderBy(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.OrderBy(x, y)))
        MakeOrderByOrThenBy FQ FE

    let MakeOrderByDescending =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.OrderByDescending(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.OrderByDescending(x, y)))
        MakeOrderByOrThenBy FQ FE

    let MakeThenBy =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.ThenBy(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.ThenBy(x, y)))
        MakeOrderByOrThenBy FQ FE

    let MakeThenByDescending =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.ThenByDescending(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.ThenByDescending(x, y)))
        MakeOrderByOrThenBy FQ FE

    // The keyItemTy differentiates these
    let MakeOrderByNullable = MakeOrderBy

    let MakeOrderByNullableDescending = MakeOrderByDescending

    let MakeThenByNullable = MakeThenBy

    let MakeThenByNullableDescending = MakeThenByDescending

    let GenMakeSkipWhileOrTakeWhile FQ FE =
        let FQ = MakeGenericStaticMethod  FQ
        let FE = MakeGenericStaticMethod  FE
        fun (isIQ, src: Expr, v: Var, predicate) ->
            let srcItemTy = v.Type
            let selector = Expr.NewDelegate (MakeQueryFuncTy(srcItemTy, boolTy), [v], predicate)
            if isIQ then
                let selector = MakeImplicitExpressionConversion selector
                FQ ([srcItemTy], [src; selector])
            else
                FE ([srcItemTy], [src; selector])

    let MakeSkipOrTake FQ FE =
        let FQ = MakeGenericStaticMethod  FQ
        let FE = MakeGenericStaticMethod  FE
        fun (isIQ, srcItemTy, src: Expr, count) ->
            if isIQ then
                FQ ([srcItemTy], [src; count])
            else
                FE ([srcItemTy], [src; count])

    let MakeSkip =
        MakeSkipOrTake
            (methodhandleof (fun (x, y) -> Queryable.Skip (x, y)))
            (methodhandleof (fun (x, y) -> Enumerable.Skip (x, y)))

    let MakeTake =
        MakeSkipOrTake
            (methodhandleof (fun (x, y) -> Queryable.Take (x, (y: int))))
            (methodhandleof (fun (x, y) -> Enumerable.Take (x, (y: int))))

    let MakeSkipWhile =
        GenMakeSkipWhileOrTakeWhile
            (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.SkipWhile(x, y)))
            (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.SkipWhile(x, y)))

    let MakeTakeWhile =
        GenMakeSkipWhileOrTakeWhile
            (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.TakeWhile(x, y)))
            (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.TakeWhile(x, y)))

    let MakeDistinct =
        let FQ = MakeGenericStaticMethod (methodhandleof Queryable.Distinct)
        let FE = MakeGenericStaticMethod (methodhandleof Enumerable.Distinct)
        fun (isIQ, srcItemTy, src: Expr) ->
            if isIQ then
                FQ ([srcItemTy], [src])
            else
                FE ([srcItemTy], [src])

    let MakeGroupBy =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>) -> Queryable.GroupBy(x, y)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>) -> Enumerable.GroupBy(x, y)))
        fun (isIQ, src: Expr, v: Var, keySelector: Expr) ->
            let srcItemTy = v.Type
            let keyTy = keySelector.Type
            let keySelector = Expr.NewDelegate (MakeQueryFuncTy(srcItemTy, keyTy), [v], keySelector)

            if isIQ then
                let keySelector = MakeImplicitExpressionConversion keySelector
                FQ ([srcItemTy; keyTy], [src; keySelector])
            else
                FE ([srcItemTy; keyTy], [src; keySelector])

    let MakeGroupValBy =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (x, y: Expression<Func<_, _>>, z: Expression<Func<_, _>>) -> Queryable.GroupBy(x, y, z)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (x, y: Func<_, _>, z: Func<_, _>) -> Enumerable.GroupBy(x, y, z)))
        fun (isIQ, srcItemTy, keyTy, elementTy, src: Expr, v1, keySelector, v2, elementSelector) ->
            let keySelector = Expr.NewDelegate (MakeQueryFuncTy(srcItemTy, keyTy), [v1], keySelector)
            let elementSelector = Expr.NewDelegate (MakeQueryFuncTy(srcItemTy, elementTy), [v2], elementSelector)

            if isIQ then
                let keySelector = MakeImplicitExpressionConversion keySelector
                let elementSelector = MakeImplicitExpressionConversion elementSelector
                FQ ([srcItemTy; keyTy; elementTy], [src; keySelector; elementSelector])
            else
                FE ([srcItemTy; keyTy; elementTy], [src; keySelector; elementSelector])

    let MakeJoin =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (a1, a2, a3: Expression<Func<_, _>>, a4: Expression<Func<_, _>>, a5: Expression<Func<_, _, _>>) -> Queryable.Join(a1, a2, a3, a4, a5)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (a1, a2, a3: Func<_, _>, a4: Func<_, _>, a5: Func<_, _, _>) -> Enumerable.Join(a1, a2, a3, a4, a5)))
        fun (isIQ, outerSourceTy, innerSourceTy, keyTy, resTy, outerSource: Expr, innerSource: Expr, outerKeyVar, outerKeySelector, innerKeyVar, innerKeySelector, outerResultKeyVar, innerResultKeyVar, elementSelector) ->
            let outerKeySelector = Expr.NewDelegate (MakeQueryFuncTy(outerSourceTy, keyTy), [outerKeyVar], outerKeySelector)
            let innerKeySelector = Expr.NewDelegate (MakeQueryFuncTy(innerSourceTy, keyTy), [innerKeyVar], innerKeySelector)
            let elementSelector = Expr.NewDelegate (MakeQueryFunc2Ty(outerSourceTy, innerSourceTy, resTy), [outerResultKeyVar; innerResultKeyVar], elementSelector)

            if isIQ then
                let outerKeySelector = MakeImplicitExpressionConversion outerKeySelector
                let innerKeySelector = MakeImplicitExpressionConversion innerKeySelector
                let elementSelector = MakeImplicitExpressionConversion elementSelector
                FQ ([outerSourceTy; innerSourceTy; keyTy; resTy], [outerSource; innerSource; outerKeySelector; innerKeySelector; elementSelector])
            else
                FE ([outerSourceTy; innerSourceTy; keyTy; resTy], [outerSource; innerSource; outerKeySelector; innerKeySelector; elementSelector])

    let MakeGroupJoin =
        let FQ = MakeGenericStaticMethod (methodhandleof (fun (a1, a2, a3: Expression<Func<_, _>>, a4: Expression<Func<_, _>>, a5: Expression<Func<_, _, _>>) -> Queryable.GroupJoin(a1, a2, a3, a4, a5)))
        let FE = MakeGenericStaticMethod (methodhandleof (fun (a1, a2, a3: Func<_, _>, a4: Func<_, _>, a5: Func<_, _, _>) -> Enumerable.GroupJoin(a1, a2, a3, a4, a5)))
        fun (isIQ, outerSourceTy, innerSourceTy, keyTy, resTy, outerSource: Expr, innerSource: Expr, outerKeyVar, outerKeySelector, innerKeyVar, innerKeySelector, outerResultKeyVar, innerResultGroupVar, elementSelector) ->
            let outerKeySelector = Expr.NewDelegate (MakeQueryFuncTy(outerSourceTy, keyTy), [outerKeyVar], outerKeySelector)
            let innerKeySelector = Expr.NewDelegate (MakeQueryFuncTy(innerSourceTy, keyTy), [innerKeyVar], innerKeySelector)
            let elementSelector = Expr.NewDelegate (MakeQueryFunc2Ty(outerSourceTy, MakeIEnumerableTy innerSourceTy, resTy), [outerResultKeyVar; innerResultGroupVar], elementSelector)
            if isIQ then
                let outerKeySelector = MakeImplicitExpressionConversion outerKeySelector
                let innerKeySelector = MakeImplicitExpressionConversion innerKeySelector
                let elementSelector = MakeImplicitExpressionConversion elementSelector
                FQ ([outerSourceTy; innerSourceTy; keyTy; resTy], [outerSource; innerSource; outerKeySelector; innerKeySelector; elementSelector])
            else
                FE ([outerSourceTy; innerSourceTy; keyTy; resTy], [outerSource; innerSource; outerKeySelector; innerKeySelector; elementSelector])

    let RewriteExpr f (q: Expr) =
        let rec walk (p: Expr) =
            match f walk p with
            | Some r -> r
            | None ->
            match p with
            | ExprShape.ShapeCombination(comb, args) -> ExprShape.RebuildShapeCombination(comb, List.map walk args)
            | ExprShape.ShapeLambda(v, body) -> Expr.Lambda (v, walk body)
            | ExprShape.ShapeVar _ -> p
        walk q

    let (|LetExprReduction|_|) (p: Expr) =
        match p with
        | Let(v, e, body) ->
            let body = body.Substitute (fun v2 -> if v = v2 then Some e else None)
            Some body

        | _ -> None

    let (|MacroReduction|_|) (p: Expr) =

        match p with
        | Applications(Lambdas(vs, body), args)
            when vs.Length = args.Length
                 && (vs, args) ||> List.forall2 (fun vs args -> vs.Length = args.Length) ->
            let tab = Map.ofSeq (List.concat (List.map2 List.zip vs args))
            let body = body.Substitute tab.TryFind
            Some body

        // Macro
        | PropertyGet(None, Getter(MethodWithReflectedDefinition body), []) ->
            Some body

        // Macro
        | Call(None, MethodWithReflectedDefinition(Lambdas(vs, body)), args) ->
            let tab =
                (vs, args)
                ||> List.map2 (fun vs arg ->
                    match vs, arg with
                    | [v], arg -> [(v, arg)]
                    | vs, NewTuple args -> List.zip vs args
                    | _ -> List.zip vs [arg])
                |> List.concat |> Map.ofSeq
            let body = body.Substitute tab.TryFind
            Some body

        // Macro - eliminate 'let'.
        //
        // Always eliminate these:
        //    - function definitions
        //
        // Always eliminate these, which are representations introduced by F# quotations:
        //    - let v1 = v2
        //    - let v1 = tupledArg.Item*
        //    - let copyOfStruct = ...

        | Let(v, e, body) when (match e with
                                | Lambda _ -> true
                                | Var _ -> true
                                | TupleGet(Var tv, _) when tv.Name = "tupledArg" -> true
                                | _ when v.Name = "copyOfStruct" && v.Type.IsValueType -> true
                                | _ -> false) ->
            let body = body.Substitute (fun v2 -> if v = v2 then Some e else None)
            Some body

        | _ -> None


    /// Expand 'let' and other 'macro' definitions in leaf expressions, because LINQ can't cope with them
    let MacroExpand q =
        q |> RewriteExpr  (fun walk p ->
            match p with
            // Macro reduction - eliminate any 'let' in leaf expressions
            | MacroReduction reduced -> Some (walk reduced)
            | _ -> None)

    let (|CallQueryBuilderRunQueryable|_|) : Expr -> _ = (|SpecificCallToMethod|_|) (methodhandleof (fun (b :QueryBuilder, v) -> b.Run v))

    let (|CallQueryBuilderRunValue|_|) : Expr -> _ = (|SpecificCallToMethod|_|) (methodhandleof (fun (b : QueryBuilder, v: Expr<'a>) -> b.Run v) : 'a)

    let (|CallQueryBuilderRunEnumerable|_|) : Expr -> _ = (|SpecificCallToMethod|_|) (methodhandleof (fun (b : QueryBuilder, v: Expr<QuerySource<_, IEnumerable>> ) -> b.Run v))

    let (|CallQueryBuilderFor|_|) : Expr -> _ = (|SpecificCallToMethod|_|) (methodhandleof (fun (b:QueryBuilder, source: QuerySource<int, _>, body) -> b.For(source, body)))

    let (|CallQueryBuilderYield|_|) : Expr -> _ = (|SpecificCall1|_|) (methodhandleof (fun (b:QueryBuilder, value) -> b.Yield value))

    let (|CallQueryBuilderYieldFrom|_|) : Expr -> _ = (|SpecificCallToMethod|_|) (methodhandleof (fun (b:QueryBuilder, values) -> b.YieldFrom values))

    let (|CallQueryBuilderZero|_|) : Expr -> _ = (|SpecificCallToMethod|_|) (methodhandleof (fun (b:QueryBuilder) -> b.Zero()))

    let (|CallQueryBuilderSourceIQueryable|_|) : Expr -> _ = (|SpecificCall1|_|) (methodhandleof (fun (b:QueryBuilder, value: IQueryable<_>) -> b.Source value))

    let (|CallQueryBuilderSourceIEnumerable|_|) : Expr -> _ = (|SpecificCall1|_|) (methodhandleof (fun (b:QueryBuilder, value: IEnumerable<_>) -> b.Source value))

    let (|CallSortBy|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.SortBy(arg1, arg2)))

    let (|CallSortByDescending|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.SortByDescending(arg1, arg2)))

    let (|CallThenBy|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.ThenBy(arg1, arg2) ))

    let (|CallThenByDescending|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.ThenByDescending(arg1, arg2)))

    let (|CallSortByNullable|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.SortByNullable(arg1, arg2)))

    let (|CallSortByNullableDescending|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.SortByNullableDescending(arg1, arg2)))

    let (|CallThenByNullable|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.ThenByNullable(arg1, arg2)))

    let (|CallThenByNullableDescending|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.ThenByNullableDescending(arg1, arg2)))

    let (|CallGroupBy|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.GroupBy(arg1, arg2)))

    let (|CallGroupValBy|_|) = (|SpecificCall3|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2, arg3) -> query.GroupValBy(arg1, arg2, arg3)))

    [<return: Struct>]
    let (|CallGroupsBuiltHere|_|) (expr: Expr) =
        match expr with
        | Call(None, methodInfo, [ value ]) when
            methodInfo.IsGenericMethod && methodInfo.GetGenericMethodDefinition() = GroupsBuiltHereMeth
            -> ValueSome value
        | _ -> ValueNone

    let withoutGroupsBuiltHere (expr: Expr) =
        match expr with
        | CallGroupsBuiltHere value -> value
        | _ -> expr

    let isGroupingTy (ty: Type) =
        ty.IsGenericType && ty.GetGenericTypeDefinition() = typedefof<IGrouping<_, _>>

    /// The methods that give back the sequence they take
    let SequenceGivenBackMeths =
        [|
            methodhandleof (fun (source: IEnumerable<_>) -> Enumerable.AsEnumerable source)
            methodhandleof (fun (source: IEnumerable) -> Enumerable.Cast source)
            methodhandleof (fun (source: seq<_>) -> seq source)
        |]
        |> Array.map (fun handle -> MethodInfo.GetMethodFromHandle handle :?> MethodInfo)

    let returnsItsArgument (methodInfo: MethodInfo) =
        methodInfo.IsGenericMethod
        && Array.contains (methodInfo.GetGenericMethodDefinition()) SequenceGivenBackMeths

    /// The expression behind the casts and the calls that give back the sequence they take
    let rec behindCasts (expr: Expr) =
        match expr with
        | Coerce(inner, _) -> behindCasts inner
        | Call(None, methodInfo, [ inner ]) when returnsItsArgument methodInfo -> behindCasts inner
        | _ -> expr

    let isGroupExpr (expr: Expr) =
        isGroupingTy (behindCasts expr).Type

    /// The types of the groups that a value of the type holds: itself, or in a tuple, a record, a union or an array.
    /// Each type is given once.
    let groupTysIn (ty: Type) =
        let showAll = BindingFlags.Public ||| BindingFlags.NonPublic
        let visited = HashSet<Type>()

        let rec find (found: Type list) (ty: Type) =
            if isGroupingTy ty then
                if List.contains ty found then found else ty :: found
            elif ty.IsArray then
                find found (ty.GetElementType())
            elif FSharpType.IsTuple ty then
                FSharpType.GetTupleElements ty |> Array.fold find found
            elif not (visited.Add ty) then
                found
            else
                let isRecord = FSharpType.IsRecord(ty, showAll)

                if not isRecord && not (FSharpType.IsUnion(ty, showAll)) then
                    found
                elif ty.IsGenericType && not (visited.Add(ty.GetGenericTypeDefinition())) then
                    // The parts of the type were followed for other type arguments. A type can hold itself with ever
                    // larger ones, as in 'type Nested<'a> = Leaf of 'a | Nest of Nested<'a list>', so only the
                    // arguments are followed here.
                    ty.GetGenericArguments() |> Array.fold find found
                elif isRecord then
                    FSharpType.GetRecordFields(ty, showAll)
                    |> Array.fold (fun found field -> find found field.PropertyType) found
                else
                    FSharpType.GetUnionCases(ty, showAll)
                    |> Seq.collect _.GetFields()
                    |> Seq.fold (fun found field -> find found field.PropertyType) found

        find [] ty

    [<return: Struct>]
    let (|Construction|_|) (expr: Expr) =
        match expr with
        | NewTuple args
        | NewStructTuple args
        | NewRecord(_, args)
        | NewUnionCase(_, args)
        | NewArray(_, args) -> ValueSome args
        | _ -> ValueNone

    /// The types of the groups that the value of the expression holds, one for each place it holds a group in
    let rec groupsIn (expr: Expr) =
        match behindCasts expr with
        | Construction args -> List.collect groupsIn args
        | expr -> groupTysIn expr.Type

    let holdsGroup (expr: Expr) = not (List.isEmpty (groupsIn expr))

    /// Whether the parameter takes a sequence
    let takesSequence (ty: Type) =
        ty.IsGenericType
        && (let definition = ty.GetGenericTypeDefinition()
            definition = typedefof<IEnumerable<_>> || definition = typedefof<IQueryable<_>>)
        || Type.op_Equality (ty, typeof<IEnumerable>)

    /// Whether what the method or constructor takes as a sequence is only read by it. That is known of the sequence
    /// functions of LINQ and FSharp.Core, of 'String.Join', and of the constructors of collections. Any other method
    /// can compare the group it gets with another one.
    let onlyReadsSequences (method: MethodBase) =
        let declaringType = method.DeclaringType

        if method.IsConstructor then
            typeof<IEnumerable>.IsAssignableFrom declaringType
            && declaringType.Namespace = typeof<List<int>>.Namespace
        else
            not declaringType.IsGenericType
            && (Type.op_Equality (declaringType, typeof<Enumerable>)
                || Type.op_Equality (declaringType, typeof<Queryable>)
                || Type.op_Equality (declaringType, typeof<string>)
                || declaringType.Assembly = typeof<Unit>.Assembly)

    /// Whether the sequence is one of values that hold groups
    let isSequenceOfGroups (expr: Expr) =
        let ty = (behindCasts expr).Type

        ty.IsGenericType
        && (takesSequence ty || isGroupingTy ty)
        && not (List.isEmpty (groupTysIn (Array.last (ty.GetGenericArguments()))))

    /// Whether the function gives a group, or a value that holds one, each time it is called. One that gives the group
    /// as a sequence, as in 'groups.SelectMany(fun g -> g)', does not.
    let rec givesGroup (func: Expr) =
        match func with
        | NewDelegate(_, _, body)
        | Lambda(_, body) -> givesGroup body || (holdsGroup body && not (takesSequence body.Type))
        | _ -> false

    /// Whether the method or constructor can use a group among its arguments, or one that an argument holds, as an
    /// object of its own
    let usesGroupArgument (method: MethodBase) (args: Expr list) =
        // The query builds the groups that a function of an operator gives where the operator gives them
        (not (Type.op_Equality (method.DeclaringType, typeof<QueryBuilder>)) && List.exists givesGroup args)
        || List.exists holdsGroup args
        && (not (onlyReadsSequences method)
            // Two sequences of groups can be compared element by element
            || (args |> List.filter isSequenceOfGroups).Length > 1
            || (
                // The parameters as they are declared: the parameter of '(=)' takes any value, also in a call that
                // compares two sequences
                let parameters =
                    match method with
                    | :? MethodInfo as methodInfo when methodInfo.IsGenericMethod ->
                        methodInfo.GetGenericMethodDefinition().GetParameters()
                    | _ -> method.GetParameters()

                args
                |> List.indexed
                |> List.exists (fun (i, arg) ->
                    i < parameters.Length
                    && holdsGroup arg
                    // A list or a tuple with a group in it is not read as the group is
                    && not (isGroupExpr arg && takesSequence parameters.[i].ParameterType))))

    /// The operator of the query builder that the call is of, and its arguments
    [<return: Struct>]
    let (|QueryOperator|_|) (expr: Expr) =
        match expr with
        | Call(Some _, methodInfo, args) when Type.op_Equality (methodInfo.DeclaringType, typeof<QueryBuilder>) ->
            ValueSome(struct (methodInfo.Name, args))
        | _ -> ValueNone

    /// The functions of an operator that give a value the query goes on with. The last function of a join only puts the
    /// two elements side by side.
    let selectorsOf (name: string) (args: Expr list) =
        match name with
        | "Join"
        | "GroupJoin"
        | "LeftOuterJoin" -> List.take (args.Length - 1) args
        | _ -> args

    /// Whether the elements can hold one group more than once: a 'for' or a 'join' came after the 'groupBy' that made it
    let rec repeatsGroups (source: Expr) =
        let rec isLoop (body: Expr) =
            match body with
            | Let(_, _, body) -> isLoop body
            | IfThenElse(_, body, otherwise) -> isLoop body || isLoop otherwise
            | QueryOperator(struct (("Yield" | "Zero"), _)) -> false
            | _ -> true

        match source with
        | CallGroupBy _
        | CallGroupValBy _ -> false
        | QueryOperator(struct ("Join", _)) -> true
        | QueryOperator(struct ("For", [ source; Lambda(_, body) ])) -> repeatsGroups source || isLoop body
        | QueryOperator(struct (_, source :: _)) -> repeatsGroups source
        | _ -> false

    /// Whether the elements are, or hold, groups that the query would build again for each element with the same group
    let givesRepeatedGroups (source: Expr) =
        source.Type.IsGenericType
        && Type.op_Equality (source.Type.GetGenericTypeDefinition(), typedefof<QuerySource<_, _>>)
        && not (List.isEmpty (groupTysIn (source.Type.GetGenericArguments().[0])))
        && repeatsGroups source

    /// Whether a nested query gives a group of the query around it, which it would build again for each of its elements
    let givesOuterGroup (nestedQuery: Expr) =
        let rec gives (outer: Var list) (expr: Expr) =
            let isOuterGroup (value: Expr) =
                holdsGroup value
                && value.GetFreeVars() |> Seq.exists (fun v -> List.contains v outer)

            let rec givesOuter (func: Expr) =
                match func with
                | Lambda(_, body) -> givesOuter body
                | Let(v, value, body) when isOuterGroup value ->
                    givesOuter (body.Substitute(fun v2 -> if v = v2 then Some value else None))
                | Let(_, _, body) -> givesOuter body
                | _ -> isOuterGroup func

            match expr with
            | Let(v, value, body) when isOuterGroup value -> gives (v :: outer) body
            | CallQueryBuilderYield(_, _, value) when isOuterGroup value -> true
            | QueryOperator(struct (name, args)) when
                selectorsOf name args
                |> List.exists (function
                    | Lambda _ as func -> givesOuter func
                    | _ -> false)
                ->
                true
            | ExprShape.ShapeVar _ -> false
            | ExprShape.ShapeLambda(_, body) -> gives outer body
            | ExprShape.ShapeCombination(_, args) -> List.exists (gives outer) args

        match
            nestedQuery.GetFreeVars()
            |> Seq.filter (fun v -> not (List.isEmpty (groupTysIn v.Type)))
            |> Seq.toList
        with
        | [] -> false
        | outer -> gives outer nestedQuery

    /// Whether a query uses a group as an object of its own: gives it, or a value that holds it, to something that can
    /// compare it with another one, as in 'g.Equals g', '[ g ] = [ g ]', 'groups.Contains g' or a call of a function of
    /// the user's, or puts two groups of one type, which can be the same group, in a tuple. Reading the key of a group,
    /// passing it to a function of LINQ or FSharp.Core that takes a sequence, or putting it in a tuple once, as in
    /// '(g.Key, g.Count(), g)', does not. What a query yields is a use only where it can yield one group more than once:
    /// the query builds the groups it yields where it yields them.
    let rec UsesGroupAsObject (expr: Expr) =
        match expr with
        | CallQueryBuilderYield(_, _, value)
        | CallGroupsBuiltHere value -> UsesGroupAsObject value
        // The translation expands these too
        | MacroReduction reduced -> UsesGroupAsObject reduced
        | CallQueryBuilderRunValue _
        | CallQueryBuilderRunEnumerable _
        | CallQueryBuilderRunQueryable _ when givesOuterGroup expr -> true
        | QueryOperator(struct ("Distinct", [ source ])) when givesRepeatedGroups source -> true
        | QueryOperator(struct (name, source :: args)) when
            List.exists givesGroup (selectorsOf name args) && repeatsGroups source
            ->
            true
        | Let(v, group, body) when holdsGroup group ->
            UsesGroupAsObject group
            || UsesGroupAsObject(body.Substitute(fun v2 -> if v = v2 then Some group else None))
        | Call(receiver, methodInfo, args) ->
            let receiverHeld =
                match receiver with
                | Some receiver ->
                    holdsGroup receiver
                    && (not (isGroupExpr receiver) || Type.op_Equality (methodInfo.DeclaringType, typeof<obj>))
                | None -> false

            receiverHeld
            || usesGroupArgument methodInfo args
            || Option.exists UsesGroupAsObject receiver
            || List.exists UsesGroupAsObject args
        | NewObject(constructor, args) -> usesGroupArgument constructor args || List.exists UsesGroupAsObject args
        | Application(func, arg) -> holdsGroup arg || UsesGroupAsObject func || UsesGroupAsObject arg
        | PropertyGet(receiver, _, args) ->
            List.exists holdsGroup args
            || Option.exists UsesGroupAsObject receiver
            || List.exists UsesGroupAsObject args
        | Construction args ->
            let groups = groupsIn expr
            groups.Length <> (List.distinct groups).Length || List.exists UsesGroupAsObject args
        | ExprShape.ShapeVar _ -> false
        | ExprShape.ShapeLambda(_, body) -> UsesGroupAsObject body
        | ExprShape.ShapeCombination(_, args) -> List.exists UsesGroupAsObject args

    /// Puts 'GroupsBuiltHere' around the group that a 'yield' or 'select' gives in a query that uses a group as an
    /// object of its own, so that the groups are the same objects as in FSharp.Core 10.1: 'into g' gives one object per
    /// group, and a 'for' right after it one per row. A query that does not is left as it is.
    let MarkGroupsBuiltHere (query: Expr) =
        let rec makesGroups (expr: Expr) =
            match expr with
            | CallGroupBy _
            | CallGroupValBy _ -> true
            | ExprShape.ShapeVar _ -> false
            | ExprShape.ShapeLambda(_, body) -> makesGroups body
            | ExprShape.ShapeCombination(_, args) -> List.exists makesGroups args

        if not (makesGroups query && (givesRepeatedGroups query || UsesGroupAsObject query)) then
            query
        else
            // The groups in a tuple or a record that is given on were built where it was made
            let mark (value: Expr) =
                match value with
                | CallGroupsBuiltHere _ -> value
                | _ when isGroupingTy value.Type -> Expr.Call(GroupsBuiltHereMeth.MakeGenericMethod [| value.Type |], [ value ])
                | _ -> value

            query
            |> RewriteExpr(fun walk expr ->
                match expr with
                | Call(Some builder, methodInfo, args) ->
                    match expr, args with
                    | QueryOperator(struct ("Yield", _)), [ value ] ->
                        Some(Expr.Call(builder, methodInfo, [ mark (walk value) ]))
                    | QueryOperator(struct ("Select", _)), [ source; Lambda(v, body) ] ->
                        Some(Expr.Call(builder, methodInfo, [ walk source; Expr.Lambda(v, mark (walk body)) ]))
                    | _ -> None
                | _ -> None)

    let (|CallMinBy|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.MinBy(arg1, arg2)))

    let (|CallMaxBy|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.MaxBy(arg1, arg2)))

    let (|CallMinByNullable|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.MinByNullable(arg1, arg2)))

    let (|CallMaxByNullable|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.MaxByNullable(arg1, arg2)))

    let (|CallWhere|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Where(arg1, arg2)))

    let (|CallHeadOrDefault|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, arg1) -> query.HeadOrDefault arg1))

    let (|CallLast|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, arg1) -> query.Last arg1))

    let (|CallLastOrDefault|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, arg1) -> query.LastOrDefault arg1))

    let (|CallExactlyOne|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, arg1) -> query.ExactlyOne arg1))

    let (|CallExactlyOneOrDefault|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, source) -> query.ExactlyOneOrDefault source))

    let (|CallSelect|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Select(arg1, arg2)))

    let (|CallExists|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Exists(arg1, arg2)))

    let (|CallForAll|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.All(arg1, arg2)))

    let (|CallDistinct|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, keySelector) -> query.Distinct keySelector))

    let (|CallTake|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Take(arg1, arg2)))

    let (|CallTakeWhile|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.TakeWhile(arg1, arg2)))

    let (|CallContains|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Contains(arg1, arg2)))

    let (|CallNth|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Nth(arg1, arg2)))

    let (|CallSkip|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Skip(arg1, arg2)))

    let (|CallSkipWhile|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.SkipWhile(arg1, arg2)))

    let (|CallJoin|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2, arg3, arg4, arg5) -> query.Join(arg1, arg2, arg3, arg4, arg5)))

    let (|CallGroupJoin|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2, arg3, arg4, arg5) -> query.GroupJoin(arg1, arg2, arg3, arg4, arg5)))

    let (|CallLeftOuterJoin|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2, arg3, arg4, arg5) -> query.LeftOuterJoin(arg1, arg2, arg3, arg4, arg5)))

    let (|CallAverageBy|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<double, _>, arg2:
                                                                            double->double) -> query.AverageBy(arg1, arg2)))

    let (|CallSumBy|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<double, _>, arg2:
                                                                        double->double) -> query.SumBy(arg1, arg2)))

    let (|CallAverageByNullable|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<double, _>, arg2:
                                                                                    double->Nullable<double>) -> query.AverageByNullable(arg1, arg2)))

    let (|CallSumByNullable|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1: QuerySource<double, _>, arg2:
                                                                                double->Nullable<double>) -> query.SumByNullable(arg1, arg2)))

    let (|CallCount|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, arg1) -> query.Count arg1))

    let (|CallHead|_|) = (|SpecificCall1|_|) (methodhandleof (fun (query:QueryBuilder, arg1) -> query.Head arg1))

    let (|CallFind|_|) = (|SpecificCall2|_|) (methodhandleof (fun (query:QueryBuilder, arg1, arg2) -> query.Find(arg1, arg2)))

    let (|ZeroOnElseBranch|_|) = function
        // This is the shape for 'match e with ... -> ... | _ -> ()'
        | Sequential(Value(null, _), CallQueryBuilderZero _)
        // This is the shape for from 'if/then'
        | CallQueryBuilderZero _ ->  Some()
        | _ -> None

    /// Given an expression involving mutable tuples logically corresponding to a "yield" or "select" with the given
    /// immutable-to-mutable conversion information, convert it back to an expression involving immutable tuples or records.
    let rec ConvMutableToImmutable conv mutExpr =
        match mutExpr with
        // The conversion reads the expression once for each part it builds. The lets in front of a construction, which
        // a record with fields written out of order has, stay in front of it, so that each is evaluated once.
        | Let (v, e, rest) when (match conv with NoConv -> false | _ -> true) -> Expr.Let (v, e, ConvMutableToImmutable conv rest)
        | _ ->

        match conv with
        | TupleConv (isStruct, convs) ->
            let elements = convs |> List.mapi (fun i conv -> ConvMutableToImmutable conv (AnonymousObjectGet (mutExpr, i)))
            if isStruct then Expr.NewStructTuple elements else Expr.NewTuple elements
        | RecordConv (typ, convs) ->
            Expr.NewRecord (typ, convs |> List.mapi (fun i conv -> ConvMutableToImmutable conv (AnonymousObjectGet (mutExpr, i))))

        | SeqConv conv ->

            // At this point, we know the input is either an IQueryable or an IEnumerable.
            // If it is an IQueryable, we must return an IQueryable.
            let isIQ = IsIQueryableTy mutExpr.Type
            assert (IsIEnumerableTy mutExpr.Type || IsIQueryableTy mutExpr.Type)
            let mutElemTy = mutExpr.Type.GetGenericArguments().[0]
            // Generate "source.Select(fun v -> ...)" (remembering that Select is an extension member, i.e. static)
            let mutVar = new Var("v", mutElemTy)
            let mutToImmutConvExpr = ConvMutableToImmutable conv (Expr.Var mutVar)
            // Use Queryable.Select when source is IQueryable, Enumerable.Select otherwise
            // This preserves the IQueryable type, enabling query composition and EF Core async ops
            let immutExpr = MakeSelect (CanEliminate.Yes, isIQ, mutExpr, mutVar, mutToImmutConvExpr)
            immutExpr

        | GroupingConv (immutKeyTy, immutElemTy, conv) ->

            assert (mutExpr.Type.GetGenericTypeDefinition() = typedefof<IGrouping<_, _>>)
            let mutElemTy = mutExpr.Type.GetGenericArguments().[1]
            let immutIGroupingTy = typedefof<IGrouping<_, _>>.MakeGenericType [| immutKeyTy; immutElemTy |]
            let immutGroupingTy = typedefof<Grouping<_, _>>.MakeGenericType [| immutKeyTy; immutElemTy |]
            // Generate "source.Select(fun v -> ...)" (remembering that Select is an extension member, i.e. static)
            let var = new Var("v", mutElemTy)
            let convExpr = ConvMutableToImmutable conv (Expr.Var var)

            // Construct an IGrouping
            let args =
              [ Expr.PropertyGet (mutExpr, mutExpr.Type.GetProperty "Key")
                MakeSelect(CanEliminate.Yes, false, mutExpr, var, convExpr) ]

            Expr.Coerce (Expr.NewObject (immutGroupingTy.GetConstructors().[0], args), immutIGroupingTy)

        | NoConv ->
            mutExpr

    /// Given the expressions for a function (fun immutConsumingVar -> immutConsumingExpr) operating over immutable tuple and record
    /// types, build the expressions for an equivalent function (fun mutConsumingVar -> mutConsumingExpr) which will operate over mutable data, where the given conversion
    /// data says how immutable types have been replaced by mutable types in the type of the input variable.
    ///
    /// For example, if 'conv' is NoConv, then the input function will be returned unchanged.
    ///
    /// If 'conv' is a TupleConv, then the input function will accept immutable tuples, and the output
    /// function will accept mutable tuples. In this case, the function is implemented by replacing
    /// uses of the immutConsumingVar in the body of immutConsumingExpr with a tuple expression built
    /// from the elements of mutConsumingVar, and then simplifying the overall result.
    let ConvertImmutableConsumerToMutableConsumer conv (immutConsumingVar: Var, immutConsumingExpr: Expr) : Var * Expr =
        match conv with
        | NoConv -> (immutConsumingVar, immutConsumingExpr)
        | _ ->
        let mutConsumingVarType = ConvImmutableTypeToMutableType conv immutConsumingVar.Type
        let mutConsumingVar = Var (immutConsumingVar.Name, mutConsumingVarType)

        let immutConsumingVarReplacementExpr = ConvMutableToImmutable conv (Expr.Var mutConsumingVar)
        let mutConsumingExprBeforeSimplification = immutConsumingExpr.Substitute (fun v -> if v = immutConsumingVar then Some immutConsumingVarReplacementExpr else None)

        let mutConsumingExpr = SimplifyConsumingExpr mutConsumingExprBeforeSimplification
        mutConsumingVar, mutConsumingExpr

    /// Whether 'expr' is 'original' itself, or the elements of the tuple 'original' put back together in order.
    let rec IsSameValue (original: Expr) (expr: Expr) =
        match expr with
        | NewTuple elements when Type.op_Equality(expr.Type, original.Type) ->
            elements |> List.indexed |> List.forall (fun (i, element) -> IsSameValue (Expr.TupleGet(original, i)) element)
        | _ -> expr = original

    /// A 'yield' or 'select' of the element itself hands converted elements on as the provider produced them,
    /// rather than rebuilding each of them, and each grouping, in the middle of the query.
    let YieldsConvertedElementItself sourceConv (immutVar: Var, immutBody: Expr) =
        match sourceConv with
        | NoConv -> false
        | _ -> IsSameValue (Expr.Var immutVar) (MacroExpand immutBody)

    let (|AnyNestedQuery|_|) e =
        match e with
        | CallQueryBuilderRunValue (None, _, [_; QuoteTyped e ])
        | CallQueryBuilderRunEnumerable (None, _, [_; QuoteTyped e ])
        | CallQueryBuilderRunQueryable (Some _, _, [ QuoteTyped e ]) -> Some e
        | _ -> None

    let (|EnumerableNestedQuery|_|) e =
        match e with
        | CallQueryBuilderRunEnumerable (None, _, [_; QuoteTyped e ])
        | CallQueryBuilderRunQueryable (Some _, _, [ QuoteTyped e ]) -> Some e
        | _ -> None

    /// Represents the result of TransInner - either a normal expression, or something we're about to turn into
    /// a 'Select'. The 'Select' case can be eliminated if it is about to be the result of a SelectMany by
    /// changing
    ///     src.SelectMany(x => ix.Select(y => res))
    /// to
    ///     src.SelectMany(x => ix, (x, y) => res)
    [<NoComparison; NoEquality; RequireQualifiedAccess>]
    type TransInnerResult =
        | Select of CanEliminate * bool * TransInnerResult * Var * Expr
        | Other of Expr
        | Source of Expr

        static member MakeSelect (canElim, isQTy, mutSource, mutSelectorVar, mutSelectorBody) =
            // We can eliminate a Select if it is either selecting on a non-source or is being added in a inner position.
            let canElim =
                match mutSource with
                | TransInnerResult.Source _ -> canElim
                | _ -> CanEliminate.Yes
            // We eliminate the Select here to keep the information in 'mutSource' available, i.e. whether
            // the mutSource is a TransInnerResult.Source after elimination
            match mutSelectorBody with
            |  Var v2 when mutSelectorVar = v2 && canElim = CanEliminate.Yes -> mutSource
            | _ -> Select(canElim, isQTy, mutSource, mutSelectorVar, mutSelectorBody)


    /// Commit the result of TransInner in the case where the result was not immediately inside a 'SelectMany'
    let rec CommitTransInnerResult c =
        match c with
        | TransInnerResult.Source res -> res
        | TransInnerResult.Other res -> res
        | TransInnerResult.Select(canElim, isQTy, mutSource, mutSelectorVar, mutSelectorBody) ->
            MakeSelect(canElim, isQTy, CommitTransInnerResult mutSource, mutSelectorVar, mutSelectorBody)

    /// Given the inner of query expression in terms of query.For, query.Select, query.Yield, query.Where etc.,
    /// and including immutable tuples and immutable records, build an equivalent query expression
    /// in terms of LINQ operators, operating over mutable tuples. Return the conversion
    /// information for the immutable-to-mutable conversion performed so we can undo it where needed.
    ///
    /// Here 'inner' refers the part of the query that produces a sequence of results.
    ///
    /// The output query will use either Queryable.* or Enumerable.* operators depending on whether
    /// the inputs to the queries have type IQueryable or IEnumerable.
    let rec TransInner canElim check (immutQuery: Expr) =
        //assert (IsIQueryableTy immutQuery.Type  || IsQuerySourceTy immutQuery.Type || IsIEnumerableTy immutQuery.Type)
        // printfn "TransInner: %A" tm
        match immutQuery with

        // Look through coercions, e.g. to IEnumerable
        | Coerce (expr, _ty) ->
            TransInner canElim check expr


        // Rewrite "for" into SelectMany. If the body of a "For" is nothing but Yield/IfThenElse,
        // then it can be rewritten to Select + Where.
        //
        // If the original body of the "for" in the text of the F# query expression uses "where" or
        // any other custom operator, then the body of the "for" as presented to the quotation
        // rewrite has had the custom operator translation mechanism applied. In this case, the
        // body of the "for" will simply contain "yield".

        | CallQueryBuilderFor (_, GenericArgs [_; qTy; immutResElemTy; _], [immutSource; Lambda(immutSelectorVar, immutSelector) ]) ->

            let mutSource, sourceConv = TransInner CanEliminate.Yes check immutSource

            // If the body of a "For" is nothing but Yield/IfThenElse/Where, then it can be fully rewritten away.
            let rec TransFor mutSource immutSelector =
                match immutSelector with

                | CallQueryBuilderYield(_, _, immutSelectorBody) when YieldsConvertedElementItself sourceConv (immutSelectorVar, immutSelectorBody) ->
                    mutSource, sourceConv

                // query.For (source, (fun selectorVar -> yield res)) @>
                //    ~~> TRANS(source.Select(selectorVar -> res)
                | CallQueryBuilderYield(_, _, immutSelectorBody) ->

                    let immutSelectorBody = withoutGroupsBuiltHere immutSelectorBody
                    let mutSelectorVar, mutSelectorBody = ConvertImmutableConsumerToMutableConsumer sourceConv (immutSelectorVar, MacroExpand immutSelectorBody)
                    let mutSelectorBody, selectorConv = ProduceMoreMutables TransInnerNoCheck mutSelectorBody
                    let mutSelectorBody = CleanupLeaf mutSelectorBody

                    TransInnerResult.MakeSelect (canElim, qTyIsIQueryable qTy, mutSource, mutSelectorVar, mutSelectorBody), selectorConv

                | LetExprReduction reduced ->
                    TransFor mutSource reduced

                | MacroReduction reduced ->
                    TransFor mutSource reduced

                // query.For (source, (fun selectorVar -> if g then selectorBody else query.Zero())) @>
                //    ~~> TRANS(query.For (source.Where(fun selectorVar -> g), (fun selectorVar -> selectorBody))
                | CallWhere (_, _, immutSelectorBody, Lambda(_, immutPredicateBody))
                | IfThenElse (immutPredicateBody, immutSelectorBody, ZeroOnElseBranch) ->

                    let mutSelectorVar, mutPredicateBody = ConvertImmutableConsumerToMutableConsumer sourceConv (immutSelectorVar, MacroExpand immutPredicateBody)
                    let mutSource = MakeWhere(qTyIsIQueryable qTy, CommitTransInnerResult mutSource, mutSelectorVar, mutPredicateBody)
                    TransFor (TransInnerResult.Other mutSource) immutSelectorBody

                // query.For (source, (fun selectorVar -> immutSelectorBody)) @>
                //    ~~> source.SelectMany(fun selectorVar -> immutSelectorBody)
                | immutSelectorBody ->

                    let mutSelectorVar, immutSelectorBody = ConvertImmutableConsumerToMutableConsumer sourceConv (immutSelectorVar, MacroExpand immutSelectorBody)
                    let (mutSelectorBodyInfo:TransInnerResult), selectorConv = TransInner CanEliminate.Yes check immutSelectorBody
                    let mutElemTy = ConvImmutableTypeToMutableType selectorConv immutResElemTy

                    /// Commit the result of TransInner in the case where the result is immediately inside a 'SelectMany'
                    let (mutInterimSelectorBodyPreCoerce: Expr), mutInterimVar, mutTargetSelector =
                        match mutSelectorBodyInfo with
                        | TransInnerResult.Select(_, _, mutInterimSelectorSource, mutInterimVar, mutTargetSelector) ->
                            CommitTransInnerResult mutInterimSelectorSource, mutInterimVar, mutTargetSelector
                        | _ ->
                            let mutInterimSelectorBody = CommitTransInnerResult mutSelectorBodyInfo
                            let mutInterimVar = Var("x", mutElemTy)
                            let mutTargetSelector = Expr.Var mutInterimVar
                            mutInterimSelectorBody, mutInterimVar, mutTargetSelector

                    // IQueryable.SelectMany expects an IEnumerable return
                    let mutInterimSelectorBody =
                        let mutSelectorBodyTy = mutInterimSelectorBodyPreCoerce.Type
                        if mutSelectorBodyTy.IsGenericType && mutSelectorBodyTy.GetGenericTypeDefinition() = typedefof<IEnumerable<_>> then
                            mutInterimSelectorBodyPreCoerce
                        else
                            let mutSeqTy = MakeIEnumerableTy mutInterimVar.Type
                            Expr.Coerce (mutInterimSelectorBodyPreCoerce, mutSeqTy)
                    TransInnerResult.Other(MakeSelectMany(qTyIsIQueryable qTy, mutElemTy, CommitTransInnerResult mutSource, mutSelectorVar, mutInterimSelectorBody, mutInterimVar, mutTargetSelector)), selectorConv


            TransFor mutSource immutSelector

        // These occur in the F# quotation form of F# sequence expressions
        | CallWhere (_, [_; qTy], immutSource, Lambda(immutSelectorVar, immutPredicateBody)) ->

            let mutSource, sourceConv, mutSelectorVar, mutPredicateBody = TransInnerApplicativeAndCommit check immutSource (immutSelectorVar, immutPredicateBody)
            TransInnerResult.Other(MakeWhere(qTyIsIQueryable qTy, mutSource, mutSelectorVar, mutPredicateBody)), sourceConv

        | CallSelect (_, [_; qTy; _], mutSource, Lambda(immutSelectorVar, immutSelectorBody)) ->

            let mutSource, sourceConv, mutSelectorVar, mutSelectorBody =
                TransInnerApplicative check mutSource (immutSelectorVar, withoutGroupsBuiltHere immutSelectorBody)

            if YieldsConvertedElementItself sourceConv (immutSelectorVar, immutSelectorBody) then
                mutSource, sourceConv
            else
                let mutSelectorBody, selectorConv = ProduceMoreMutables TransInnerNoCheck mutSelectorBody
                let mutSelectorBody = CleanupLeaf mutSelectorBody

                TransInnerResult.MakeSelect(canElim, qTyIsIQueryable qTy, mutSource, mutSelectorVar, mutSelectorBody), selectorConv

        | CallQueryBuilderYieldFrom (_, _, [source]) -> TransInner canElim check source

        | CallQueryBuilderYield (_, [elemTy; qTy], immutSelectorBody) ->
            let immutSelectorBody = CleanupLeaf(withoutGroupsBuiltHere immutSelectorBody)
            let enumExpr = Expr.Coerce (Expr.NewArray (elemTy, [ immutSelectorBody ]), MakeIEnumerableTy elemTy)
            let expr =
                if qTyIsIQueryable qTy then
                    MakeAsQueryable(elemTy, enumExpr)
                else
                    enumExpr
            TransInnerResult.Other expr, NoConv

        | IfThenElse (g, t, e) ->
            match MacroExpand e with
            | ZeroOnElseBranch ->
                let (t: Expr), tConv = TransInnerAndCommit CanEliminate.Yes check t
                // Issue #3445: The result type 't.Type' is IQueryable<elemTy> or IEnumerable<elemTy>.
                // MakeEmpty expects the element type, not the collection type.
                // Extract the element type to create a properly typed empty sequence.
                let tType = t.Type
                // t.Type must be IQueryable<elemTy> or IEnumerable<elemTy> - always generic.
                // Fail fast if not, rather than silently producing wrong types.
                let elemTy = tType.GetGenericArguments().[0]
                TransInnerResult.Other(Expr.IfThenElse (g, t, MakeEmpty elemTy)), tConv
            | _ ->
                if check then raise (NotSupportedException (SR.GetString(SR.unsupportedIfThenElse)) )
                TransInnerResult.Other e, NoConv

        | CallSortBy (_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeOrderBy                  (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallSortByDescending (_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeOrderByDescending        (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallThenBy (_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeThenBy                   (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallThenByDescending (_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeThenByDescending         (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallSortByNullable (_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeOrderByNullable          (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallSortByNullableDescending(_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeOrderByNullableDescending(qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallThenByNullable (_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeThenByNullable           (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallThenByNullableDescending (_, [_; qTy; _], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeThenByNullableDescending (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallDistinct (_, [srcItemTy; qTy], source) ->
            let source, sourceConv = TransInnerAndCommit CanEliminate.Yes check source
            let srcItemTyR = ConvImmutableTypeToMutableType sourceConv srcItemTy
            TransInnerResult.Other(MakeDistinct(qTyIsIQueryable qTy, srcItemTyR, source)), sourceConv

        | CallSkip(_, [srcItemTy; qTy], source, count) ->
            let source, sourceConv = TransInnerAndCommit CanEliminate.Yes check source
            let srcItemTyR = ConvImmutableTypeToMutableType sourceConv srcItemTy
            TransInnerResult.Other(MakeSkip(qTyIsIQueryable qTy, srcItemTyR, source, MacroExpand count)), sourceConv

        | CallTake(_, [srcItemTy; qTy], source, count) ->
            let source, sourceConv = TransInnerAndCommit CanEliminate.Yes check source
            let srcItemTyR = ConvImmutableTypeToMutableType sourceConv srcItemTy
            TransInnerResult.Other(MakeTake(qTyIsIQueryable qTy, srcItemTyR, source, MacroExpand count)), sourceConv

        | CallSkipWhile(_, [_; qTy], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeSkipWhile        (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallTakeWhile(_, [_; qTy], source, Lambda(v, keySelector)) ->
            let source, sourceConv, v, keySelector = TransInnerApplicativeAndCommit check source (v, keySelector)
            TransInnerResult.Other(MakeTakeWhile (qTyIsIQueryable qTy, source, v, keySelector)), sourceConv

        | CallGroupBy(_, [_; qTy; _], immutSource, Lambda(immutVar, immutKeySelector)) ->
            let mutSource, sourceConv = TransInnerAndCommit CanEliminate.Yes check immutSource
            let mutVar, mutKeySelector = ConvertImmutableConsumerToMutableConsumer sourceConv (immutVar, MacroExpand immutKeySelector)
            let conv =
                match sourceConv with
                | NoConv -> NoConv
                | _ -> GroupingConv(immutKeySelector.Type, immutVar.Type, sourceConv)
            TransInnerResult.Other(MakeGroupBy(qTyIsIQueryable qTy, mutSource, mutVar, mutKeySelector)), conv

        | CallGroupValBy
              (_, [_; _; _; qTy],
               immutSource,
               Lambda(immutVar1, immutElementSelector),
               Lambda(immutVar2, immutKeySelector)) ->

            let mutSource, sourceConv = TransInnerAndCommit CanEliminate.Yes check immutSource
            let mutVar2, mutKeySelector = ConvertImmutableConsumerToMutableConsumer sourceConv (immutVar2, MacroExpand immutKeySelector)
            let mutVar1, mutElementSelector = ConvertImmutableConsumerToMutableConsumer sourceConv (immutVar1, MacroExpand immutElementSelector)
            let mutElementSelector, selectorConv = ProduceMoreMutables TransInnerNoCheck mutElementSelector
            let mutElementSelector = CleanupLeaf mutElementSelector
            let conv =
                match selectorConv with
                | NoConv -> NoConv
                | _ -> GroupingConv (immutKeySelector.Type, immutElementSelector.Type, selectorConv)
            TransInnerResult.Other(MakeGroupValBy(qTyIsIQueryable qTy, mutVar1.Type, mutKeySelector.Type, mutElementSelector.Type, mutSource, mutVar2, mutKeySelector, mutVar1, mutElementSelector)), conv

        | CallJoin(_, GenericArgs [_; qTy; _; _; _],
                   [ immutOuterSource
                     immutInnerSource
                     Lambda(immutOuterKeyVar, immutOuterKeySelector)
                     Lambda(immutInnerKeyVar, immutInnerKeySelector)
                     LambdasNoDetupling([immutOuterResultGroupVar; immutInnerResultKeyVar], immutElementSelector)]) ->

            let (mutOuterSource, outerSourceConv, mutInnerSource, innerSourceConv, mutOuterKeyVar: Var, mutOuterKeySelector, mutInnerKeyVar: Var, mutInnerKeySelector: Expr) =
                TransJoinInputs check (immutOuterSource, immutInnerSource, immutOuterKeyVar, immutOuterKeySelector, immutInnerKeyVar, immutInnerKeySelector)

            let mutOuterResultVar, mutElementSelector = ConvertImmutableConsumerToMutableConsumer outerSourceConv (immutOuterResultGroupVar, MacroExpand immutElementSelector)
            let mutInnerResultKeyVar, mutElementSelector = ConvertImmutableConsumerToMutableConsumer innerSourceConv (immutInnerResultKeyVar, mutElementSelector)
            let mutElementSelector, elementSelectorConv = ProduceMoreMutables TransInnerNoCheck mutElementSelector
            let mutElementSelector = CleanupLeaf mutElementSelector

            let joinExpr =
                MakeJoin
                    (qTyIsIQueryable qTy, mutOuterKeyVar.Type, mutInnerKeyVar.Type, mutInnerKeySelector.Type,
                     mutElementSelector.Type, mutOuterSource, mutInnerSource, mutOuterKeyVar, mutOuterKeySelector,
                     mutInnerKeyVar, mutInnerKeySelector, mutOuterResultVar, mutInnerResultKeyVar, mutElementSelector)

            TransInnerResult.Other joinExpr, elementSelectorConv

        | CallGroupJoin
              (_, GenericArgs [_; qTy; _; _; _],
               [ immutOuterSource
                 immutInnerSource
                 Lambda(immutOuterKeyVar, immutOuterKeySelector)
                 Lambda(immutInnerKeyVar, immutInnerKeySelector)
                 LambdasNoDetupling([immutOuterResultGroupVar; immutInnerResultGroupVar], immutElementSelector)]) ->

            let (mutOuterSource, outerSourceConv, mutInnerSource, innerSourceConv, mutOuterKeyVar: Var, mutOuterKeySelector, mutInnerKeyVar: Var, mutInnerKeySelector: Expr) =
                TransJoinInputs check (immutOuterSource, immutInnerSource, immutOuterKeyVar, immutOuterKeySelector, immutInnerKeyVar, immutInnerKeySelector)

            let mutOuterResultGroupVar, mutElementSelector = ConvertImmutableConsumerToMutableConsumer outerSourceConv (immutOuterResultGroupVar, MacroExpand immutElementSelector)
            let innerGroupConv = MakeSeqConv innerSourceConv
            let mutInnerResultKeyVar, mutElementSelector = ConvertImmutableConsumerToMutableConsumer innerGroupConv (immutInnerResultGroupVar, mutElementSelector)
            let mutElementSelector, elementSelectorConv = ProduceMoreMutables TransInnerNoCheck mutElementSelector
            let mutElementSelector = CleanupLeaf mutElementSelector

            let joinExpr =
                MakeGroupJoin
                    (qTyIsIQueryable qTy, mutOuterKeyVar.Type, mutInnerKeyVar.Type,
                     mutInnerKeySelector.Type, mutElementSelector.Type, mutOuterSource,
                     mutInnerSource, mutOuterKeyVar, mutOuterKeySelector, mutInnerKeyVar,
                     mutInnerKeySelector, mutOuterResultGroupVar, mutInnerResultKeyVar, mutElementSelector)

            TransInnerResult.Other joinExpr, elementSelectorConv

        | CallLeftOuterJoin
             (_, GenericArgs [ _; qTy; immutInnerSourceTy; _; _],
              [ immutOuterSource
                immutInnerSource
                Lambda(immutOuterKeyVar, immutOuterKeySelector)
                Lambda(immutInnerKeyVar, immutInnerKeySelector)
                LambdasNoDetupling([immutOuterResultGroupVar; immutInnerResultGroupVar], immutElementSelector)]) ->

            // Replace uses of 'innerResultGroupVar' with 'innerResultGroupVar.DefaultIfEmpty()' and call MakeGroupJoin
            let immutElementSelector = immutElementSelector.Substitute (fun v -> if v = immutInnerResultGroupVar then Some (MakeDefaultIfEmpty ([immutInnerSourceTy], [Expr.Var immutInnerResultGroupVar])) else None)

            let (mutOuterSource, outerSourceConv, mutInnerSource, innerSourceConv, mutOuterKeyVar: Var, mutOuterKeySelector, mutInnerKeyVar: Var, mutInnerKeySelector: Expr) =
                TransJoinInputs check (immutOuterSource, immutInnerSource, immutOuterKeyVar, immutOuterKeySelector, immutInnerKeyVar, immutInnerKeySelector)

            let mutOuterResultGroupVar, mutElementSelector = ConvertImmutableConsumerToMutableConsumer outerSourceConv (immutOuterResultGroupVar, MacroExpand immutElementSelector)
            let mutInnerResultKeyVar, mutElementSelector = ConvertImmutableConsumerToMutableConsumer innerSourceConv (immutInnerResultGroupVar, mutElementSelector)
            let mutElementSelector, elementSelectorConv = ProduceMoreMutables TransInnerNoCheck mutElementSelector
            let mutElementSelector = CleanupLeaf mutElementSelector

            let joinExpr =
                MakeGroupJoin
                    (qTyIsIQueryable qTy, mutOuterKeyVar.Type, mutInnerKeyVar.Type, mutInnerKeySelector.Type,
                     mutElementSelector.Type, mutOuterSource, mutInnerSource, mutOuterKeyVar, mutOuterKeySelector,
                     mutInnerKeyVar, mutInnerKeySelector, mutOuterResultGroupVar, mutInnerResultKeyVar, mutElementSelector)

            TransInnerResult.Other joinExpr, elementSelectorConv

        | LetExprReduction reduced ->
            TransInner canElim check reduced

        | MacroReduction reduced ->
            TransInner canElim check reduced

        | CallQueryBuilderSourceIQueryable(_, _, expr) ->
            TransInnerResult.Source expr, NoConv

        | CallQueryBuilderSourceIEnumerable (_, _, expr) ->
            TransInnerResult.Source expr, NoConv

        | Call (_, meth, _) when check ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryCall), meth.ToString())))

        | PropertyGet (_, pinfo, _) when check ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryProperty), pinfo.ToString())))

        | NewObject(ty, _) when check ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstructKind), "new " + ty.ToString())))

        | NewArray(ty, _) when check ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstructKind), "NewArray(" + ty.Name + ", ...)")))

        | NewTuple _  when check ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstructKind), "NewTuple(...)")))

        | FieldGet (_, field) when check ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstructKind), "FieldGet(" + field.Name + ", ...)")))

        | LetRecursive _ when check  ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstruct), "LetRecursive(...)")))

        | NewRecord _ when check  ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstruct), "NewRecord(...)")))

        | NewDelegate _  when check  ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstruct), "NewDelegate(...)")))

        | NewTuple _  when check  ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstruct), "NewTuple(...)")))

        | NewUnionCase (ucase, _) when check  ->
            raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstruct), "NewUnionCase(" + ucase.Name + "...)")))

        // Error cases
        | _ ->
            if check then
                raise (NotSupportedException (String.Format(SR.GetString(SR.unsupportedQueryConstruct), immutQuery.ToString())))
            TransInnerResult.Source immutQuery, NoConv

    and TransInnerAndCommit canElim check x =
        let info, conv = TransInner canElim check x
        CommitTransInnerResult info, conv

    and TransNone x = (x, NoConv)

    // We translate nested queries directly in order to
    // propagate a immutable-->mutable-->immutable translation if any.
    //
    /// This is used on recursive translations of yielded elements to translate nested queries
    /// in 'yield' position and still propagate information about a possible immutable->mutable->mutable
    //  translation.
    //      e.g. yield (1, query { ... })
    and TransInnerNoCheck e =
        match e with
        | EnumerableNestedQuery nestedQuery ->
            let replNestedQuery, conv = TransInnerAndCommit CanEliminate.Yes false nestedQuery
            let replNestedQuery =
                let tyArg = replNestedQuery.Type.GetGenericArguments().[0]
                let IQueryableTySpec = MakeIQueryableTy tyArg
                // if result type of nested query is derived from IQueryable but not IQueryable itself (i.e. IOrderedQueryable)
                // then add coercion to IQueryable so result type will match expected signature of QuerySource.Run
                if (IQueryableTySpec.IsAssignableFrom replNestedQuery.Type) && not (Type.op_Equality(IQueryableTySpec, replNestedQuery.Type)) then
                    Expr.Coerce (replNestedQuery, IQueryableTySpec)
                else
                    // likewise over a sequence: a nested query that ends in a sort is an IOrderedEnumerable
                    let IEnumerableTySpec = MakeIEnumerableTy tyArg
                    if not (IQueryableTySpec.IsAssignableFrom replNestedQuery.Type)
                       && IEnumerableTySpec.IsAssignableFrom replNestedQuery.Type
                       && not (Type.op_Equality(IEnumerableTySpec, replNestedQuery.Type)) then
                        Expr.Coerce (replNestedQuery, IEnumerableTySpec)
                    else
                        replNestedQuery
            replNestedQuery, MakeSeqConv conv
        | _ ->
            e, NoConv

    and TransJoinInputs check  (immutOuterSource, immutInnerSource, immutOuterKeyVar, immutOuterKeySelector, immutInnerKeyVar, immutInnerKeySelector) =

        let mutOuterSource, outerSourceConv = TransInnerAndCommit CanEliminate.Yes check immutOuterSource
        let mutInnerSource, innerSourceConv = TransInnerAndCommit CanEliminate.Yes check immutInnerSource
        let mutOuterKeyVar, mutOuterKeySelector = ConvertImmutableConsumerToMutableConsumer outerSourceConv (immutOuterKeyVar, MacroExpand immutOuterKeySelector)
        let mutInnerKeyVar, mutInnerKeySelector = ConvertImmutableConsumerToMutableConsumer innerSourceConv (immutInnerKeyVar, MacroExpand immutInnerKeySelector)

        // Keys may be composite tuples - convert them to be mutables. Note, if there is a tuple on one side, there must be a tuple on the other side.
        let mutOuterKey, _ = ProduceMoreMutables TransNone mutOuterKeySelector
        let mutInnerKey, _ = ProduceMoreMutables TransNone mutInnerKeySelector

        // A key that one side builds and the other gets ready-made changes its type on one side only. Both keep
        // the type they were written with then.
        let mutOuterKeySelector, mutInnerKeySelector =
            if mutOuterKey.Type = mutInnerKey.Type then
                mutOuterKey, mutInnerKey
            else
                mutOuterKeySelector, mutInnerKeySelector

        let mutOuterKeySelector = CleanupLeaf mutOuterKeySelector
        let mutInnerKeySelector = CleanupLeaf mutInnerKeySelector
        mutOuterSource, outerSourceConv, mutInnerSource, innerSourceConv, mutOuterKeyVar, mutOuterKeySelector, mutInnerKeyVar, mutInnerKeySelector

    /// Given a query expression in terms of query.For, query.Select, query.Yield, query.Where etc.,
    /// and including immutable tuples and immutable records, build an equivalent query expression
    /// in terms of LINQ operators, operating over mutable tuples. Return the conversion
    /// information for the immutable-to-mutable conversion performed so we can undo it where needed.
    ///
    /// Further, assume that the elements produced by the query will be consumed by the function "(fun immutConsumingVar -> immutConsumingExpr)"
    /// and produce the expressions for a new function that consume the results directly.
    and TransInnerApplicative check source (immutConsumingVar, immutConsumingExpr) =
        let source, sourceConv = TransInner CanEliminate.Yes check source
        let mutConsumingVar, mutConsumingExpr = ConvertImmutableConsumerToMutableConsumer sourceConv (immutConsumingVar, MacroExpand immutConsumingExpr)
        source, sourceConv, mutConsumingVar, mutConsumingExpr

    and TransInnerApplicativeAndCommit check source (immutConsumingVar, immutConsumingExpr) =
        let source, sourceConv, mutConsumingVar, mutConsumingExpr = TransInnerApplicative check source (immutConsumingVar, immutConsumingExpr)
        CommitTransInnerResult source, sourceConv, mutConsumingVar, mutConsumingExpr

    /// Given a query expression in terms of query.For, query.Select, query.Yield, query.Where etc.,
    /// and including immutable tuples and immutable records, build an equivalent query expression
    /// in terms of LINQ operators, operating over mutable tuples. If necessary, also add a "postfix" in-memory transformation
    /// converting the data back to immutable tuples and records.
    let TransInnerWithFinalConsume canElim immutSource =
        let mutSource, sourceConv = TransInner canElim true immutSource
        match sourceConv with
        | NoConv ->
            CommitTransInnerResult mutSource
        | _ ->
            // This function is used with inputs of
            //     - QuerySource<_, _> (for operators like Min)
            //     - IQueryable<_> (for operators like MinBy)
            //     - IEnumerable<_> (for nested queries)
            let immutSourceTy = immutSource.Type
            let immutSourceElemTy =
                assert immutSourceTy.IsGenericType
                assert (IsQuerySourceTy immutSourceTy || IsIQueryableTy immutSourceTy || IsIEnumerableTy immutSourceTy)
                immutSource.Type.GetGenericArguments().[0]
            // Determine if we need to use IQueryable-preserving Select
            let mustReturnIQueryable =
                IsQuerySourceTy immutSourceTy && qTyIsIQueryable (immutSourceTy.GetGenericArguments().[1]) ||
                IsIQueryableTy immutSourceTy
            match mutSource with
            | TransInnerResult.Select(selectCanElim, isQTy, selectSource, selectVar, selectBody) when isQTy = mustReturnIQueryable ->
                MakeSelect(selectCanElim, isQTy, CommitTransInnerResult selectSource, selectVar, ConvMutableToImmutable sourceConv selectBody)
            | _ ->
            let mutSource = CommitTransInnerResult mutSource
            // What reads the elements of a join or a second 'for' used to be the lambda of the query's next
            // operator, which the compiler names 'tupledArg'. Providers written for F# queries know those
            // elements by that name, so the conversion bears it where it is the one to read them.
            let name =
                match mutSource with
                | Call (_, source, _) when source.Name = "Select" -> "after"
                | _ -> "tupledArg"

            let immutVar = Var(name, immutSourceElemTy)
            let mutVar, mutToImmutSelector = ConvertImmutableConsumerToMutableConsumer sourceConv (immutVar, Expr.Var immutVar)
            // Use Queryable.Select when source should be IQueryable to preserve query composition
            MakeSelect(CanEliminate.Yes, mustReturnIQueryable, mutSource, mutVar, mutToImmutSelector)

    /// Like TransInnerApplicativeAndCommit but (a) assumes the query is nested and (b) throws away the conversion information,
    /// i.e. assumes that the function "(fun immutConsumingVar -> immutConsumingExpr)" is the only consumption of the query.
    let TransNestedInnerWithConsumer immutSource (immutConsumingVar, immutConsumingExpr) =
        let mutSource, _sourceConv, mutConsumingVar, mutConsumingExpr = TransInnerApplicativeAndCommit true immutSource (immutConsumingVar, immutConsumingExpr)
        mutSource, mutConsumingVar, mutConsumingExpr


    /// Translate nested query combinator calls to LINQ calls.
    let rec TransNestedOuter canElim quot =
        match quot with
        | CallMinBy (_, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeMinBy (qTyIsIQueryable qTy, source, v, valSelector)

        | CallMaxBy (_, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeMaxBy (qTyIsIQueryable qTy, source, v, valSelector)

        | CallMinByNullable (_, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeMinByNullable (qTyIsIQueryable qTy, source, v, valSelector)

        | CallMaxByNullable (_, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeMaxByNullable (qTyIsIQueryable qTy, source, v, valSelector)

        | CallCount (_, [srcItemTy; qTy], source)                      ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeCount (qTyIsIQueryable qTy, srcItemTy, source)

        | CallHead (_, [srcItemTy; qTy], source)                      ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeFirst (qTyIsIQueryable qTy, srcItemTy, source)

        | CallLast (_, [srcItemTy; qTy], source)                      ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeLast (qTyIsIQueryable qTy, srcItemTy, source)

        | CallHeadOrDefault (_, [srcItemTy; qTy], source)                      ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeFirstOrDefault (qTyIsIQueryable qTy, srcItemTy, source)

        | CallLastOrDefault (_, [srcItemTy; qTy], source)                      ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeLastOrDefault (qTyIsIQueryable qTy, srcItemTy, source)

        | CallExactlyOne (_, [srcItemTy; qTy], source)                      ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeSingle (qTyIsIQueryable qTy, srcItemTy, source)

        | CallExactlyOneOrDefault (_, [srcItemTy; qTy], source)                      ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeSingleOrDefault(qTyIsIQueryable qTy, srcItemTy, source)

        | CallAverageBy (qb, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeAverageBy (qb, qTyIsIQueryable qTy, source, v, valSelector)

        | CallAverageByNullable (qb, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeAverageByNullable(qb, qTyIsIQueryable qTy, source, v, valSelector)

        | CallSumBy (qb, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeSumBy (qb, qTyIsIQueryable qTy, source, v, valSelector)

        | CallSumByNullable (qb, [_; qTy; _], source, Lambda(v, valSelector)) ->
            let source, v, valSelector = TransNestedInnerWithConsumer source (v, valSelector)
            MakeSumByNullable (qb, qTyIsIQueryable qTy, source, v, valSelector)

        | CallExists (_, [_; qTy], source, Lambda(v, predicate)) ->
            let source, v, predicate = TransNestedInnerWithConsumer source (v, predicate)
            MakeAny (qTyIsIQueryable qTy, source, v, predicate)

        | CallForAll (_, [_; qTy], source, Lambda(v, predicate)) ->
            let source, v, predicate = TransNestedInnerWithConsumer source (v, predicate)
            MakeAll (qTyIsIQueryable qTy, source, v, predicate)

        // The element found is what the query gives, so it is found among the elements as the query wrote them
        | CallFind (_, [_; qTy], source, Lambda(v, predicate)) ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeFirstFind (qTyIsIQueryable qTy, source, v, MacroExpand predicate)

        | CallContains (_, [srcItemTy; qTy], source, valToFindExpr)         ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeContains (qTyIsIQueryable qTy, srcItemTy, source, MacroExpand valToFindExpr)

        | CallNth (_, [srcItemTy; qTy], source, valCountExpr)         ->
            let source = TransInnerWithFinalConsume CanEliminate.Yes source
            MakeElementAt (qTyIsIQueryable qTy, srcItemTy, source, MacroExpand valCountExpr)

        | LetExprReduction reduced ->
            TransNestedOuter canElim reduced

        | MacroReduction reduced ->
            TransNestedOuter canElim reduced

        | source ->
            TransInnerWithFinalConsume canElim source


    // Nested queries appear as query { .... }
    // [[ query { ... }  ]] = TransNestedOuter canElim[[q]]
    //    -- This is the primary translation for nested sequences.
    let EliminateNestedQueries q =
        q |> RewriteExpr (fun walk p ->
            match p with
            | AnyNestedQuery e -> Some (walk (TransNestedOuter CanEliminate.No (MarkGroupsBuiltHere e)))
            | _ -> None)

    /// Evaluate the inner core of a query that actually produces a sequence of results.
    /// Do this by converting to an expression tree for a LINQ query and evaluating that.
    let EvalNonNestedInner canElim (queryProducingSequence: Expr) =
        let linqQuery = TransInnerWithFinalConsume canElim queryProducingSequence
        let linqQueryAfterEliminatingNestedQueries = EliminateNestedQueries linqQuery

//#if DEBUG
//        let debug() =
//              Printf.printfn "----------------------queryProducingSequence-------------------------"
//              Printf.printfn "%A" queryProducingSequence
//              Printf.printfn "--------------------------linqQuery (before nested)------------------"
//              Printf.printfn "%A" linqQuery
//              Printf.printfn "--------------------------linqQuery (after nested)-------------------"
//              Printf.printfn "%A" linqQueryAfterEliminatingNestedQueries
//#endif

        let result =
           try
              EvaluateQuotation linqQueryAfterEliminatingNestedQueries
           with e ->
//#if DEBUG
//              debug()
//              Printf.printfn "--------------------------error--------------------------------------"
//              Printf.printfn "%A" (e.ToString())
//              Printf.printfn "---------------------------------------------------------------------"
//#endif
              reraise ()


        result

    /// Whether the translation turns the elements of this type into anonymous objects, and builds them again from those:
    /// tuples and records, of a class or of a struct, groups of such elements, and sequences of any of these. Only the
    /// type arguments of the sequences and groups are followed, so that a type which holds a sequence of itself ends
    /// the search at once.
    let rec IsConvertedElement (ty: Type) =
        FSharpType.IsTuple ty
        || isPartiallyImmutableRecord ty
        || ((IsIEnumerableTy ty || IsIQueryableTy ty) && IsConvertedElement (ty.GetGenericArguments().[0]))
        || (ty.IsGenericType
            && ty.GetGenericTypeDefinition() = typedefof<IGrouping<_, _>>
            && IsConvertedElement (ty.GetGenericArguments().[1]))

    /// A tuple or record of a class, which the translation builds anew from the elements it produces each time one
    /// is asked for, and a sequence of converted elements, which it selects anew over those elements
    let rec IsRebuiltObject (ty: Type) =
        if ty.IsValueType then
            // A struct holds an object that is rebuilt when one of its parts is one
            (FSharpType.IsTuple ty
             && FSharpType.GetTupleElements ty |> Array.exists IsRebuiltObject)
            || (isPartiallyImmutableRecord ty
                && FSharpType.GetRecordFields ty
                   |> Array.exists (fun field -> IsRebuiltObject field.PropertyType))
        else
            FSharpType.IsTuple ty
            || isPartiallyImmutableRecord ty
            || ((IsIEnumerableTy ty || IsIQueryableTy ty) && IsConvertedElement (ty.GetGenericArguments().[0]))

    /// Whether the property is a part of the record or tuple it is read from, and not a member that computes something
    /// from it: such a member gets the object itself
    let IsPartOf (owner: Type) (property: PropertyInfo) =
        if FSharpType.IsRecord owner then
            FSharpType.GetRecordFields owner
            |> Array.exists (fun field -> field.Name = property.Name)
        else
            FSharpType.IsTuple owner
            && property.Name.StartsWith("Item", StringComparison.Ordinal)

    /// Whether the expression uses the element, or a tuple or record in it, as a value of its own, and not only for
    /// what it holds. Where the function is rewritten over the elements the translation produces, each such use
    /// is an object of its own, and not the one object the element is.
    let rec UsesWholeElement (element: Var) (expr: Expr) =
        let rec readsPartOfElement (expr: Expr) =
            match expr with
            | Var used -> used = element
            | TupleGet (inner, _) -> readsPartOfElement inner
            | PropertyGet (Some inner, property, []) when IsPartOf inner.Type property -> readsPartOfElement inner
            | _ -> false

        if readsPartOfElement expr then
            IsRebuiltObject expr.Type
        else
            match expr with
            | ExprShape.ShapeVar _ -> false
            | ExprShape.ShapeLambda (_, body) -> UsesWholeElement element body
            | ExprShape.ShapeCombination (_, args) -> List.exists (UsesWholeElement element) args

    /// Evaluate the inner core of a query whose elements a function consumes. The function is rewritten over the
    /// elements as the query translation produces them, so they are not converted back to immutable tuples and
    /// records for it. A function that uses an element as a value of its own gets the elements as they are.
    let EvalNonNestedInnerWithConsumer (queryProducingSequence: Expr) (immutConsumingVar: Var, immutConsumingExpr: Expr) =
        if UsesWholeElement immutConsumingVar immutConsumingExpr then
            EvalNonNestedInner CanEliminate.Yes queryProducingSequence, immutConsumingVar, MacroExpand immutConsumingExpr
        else
            let mutSource, _, mutConsumingVar, mutConsumingExpr =
                TransInnerApplicativeAndCommit true queryProducingSequence (immutConsumingVar, immutConsumingExpr)
            EvaluateQuotation (EliminateNestedQueries mutSource), mutConsumingVar, mutConsumingExpr

    /// Evaluate the inner core of a query whose elements are only counted, with the type of the elements as the
    /// query translation produces them.
    let EvalNonNestedInnerForCount (queryProducingSequence: Expr) (immutElemTy: Type) =
        let mutSource, conv = TransInnerAndCommit CanEliminate.Yes true queryProducingSequence
        EvaluateQuotation (EliminateNestedQueries mutSource), ConvImmutableTypeToMutableType conv immutElemTy

    /// Evaluate the outer calls of a query until the inner core that actually produces a sequence of results is reached.
    let rec EvalNonNestedOuter canElim (tm: Expr) =
        match tm with

        | CallMinBy (_, [_; qTy; keyItemTy], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallMinBy (qTyIsIQueryable qTy, v.Type, keyItemTy, sourcev, keyItemTy, v, valSelector)

        | CallMaxBy (_, [_; qTy; keyItemTy], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallMaxBy (qTyIsIQueryable qTy, v.Type, keyItemTy, sourcev, keyItemTy, v, valSelector)

        | CallMinByNullable (_, [_; qTy; keyItemTy ], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallMinByNullable  (qTyIsIQueryable qTy, v.Type, keyItemTy, sourcev, MakeNullableTy keyItemTy, v, valSelector)

        | CallMaxByNullable (_, [_; qTy; keyItemTy ], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallMaxByNullable  (qTyIsIQueryable qTy, v.Type, keyItemTy, sourcev, MakeNullableTy keyItemTy, v, valSelector)

        | CallCount (_, [srcItemTy; qTy], source) ->
            let sourcev, mutSrcItemTy = EvalNonNestedInnerForCount source srcItemTy
            CallCount          (qTyIsIQueryable qTy, mutSrcItemTy, sourcev)

        | CallHead (_, [srcItemTy; qTy], source) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallFirst (qTyIsIQueryable qTy, srcItemTy, sourcev)

        | CallLast (_, [srcItemTy; qTy], source) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallLast           (qTyIsIQueryable qTy, srcItemTy, sourcev)

        | CallHeadOrDefault (_, [srcItemTy; qTy], source) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallFirstOrDefault (qTyIsIQueryable qTy, srcItemTy, sourcev)

        | CallLastOrDefault (_, [srcItemTy; qTy], source) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallLastOrDefault  (qTyIsIQueryable qTy, srcItemTy, sourcev)

        | CallExactlyOne (_, [srcItemTy; qTy], source) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallSingle         (qTyIsIQueryable qTy, srcItemTy, sourcev)

        | CallExactlyOneOrDefault (_, [srcItemTy; qTy], source) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallSingleOrDefault(qTyIsIQueryable qTy, srcItemTy, sourcev)

        | CallAverageBy (qb, [_; qTy; resTy], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallAverageBy        (qb, qTyIsIQueryable qTy, v.Type, resTy, sourcev, resTy, v, valSelector)

        | CallAverageByNullable (qb, [_; qTy; resTyNoNullable], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallAverageByNullable(qb, qTyIsIQueryable qTy, v.Type, resTyNoNullable, sourcev, MakeNullableTy resTyNoNullable, v, valSelector)

        | CallSumBy (qb, [_; qTy; resTy], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallSumBy (qb, qTyIsIQueryable qTy, v.Type, resTy, sourcev, resTy, v, valSelector)

        | CallSumByNullable (qb, [_; qTy; resTyNoNullable], source, Lambda(v, valSelector)) ->
            let sourcev, v, valSelector = EvalNonNestedInnerWithConsumer source (v, valSelector)
            CallSumByNullable (qb, qTyIsIQueryable qTy, v.Type, resTyNoNullable, sourcev, MakeNullableTy resTyNoNullable, v, valSelector)

        | CallExists (_, [_; qTy], source, Lambda(v, predicate)) ->
            let sourcev, v, predicate = EvalNonNestedInnerWithConsumer source (v, predicate)
            CallAny (qTyIsIQueryable qTy, v.Type, sourcev, v, predicate)

        | CallForAll (_, [_; qTy], source, Lambda(v, predicate)) ->
            let sourcev, v, predicate = EvalNonNestedInnerWithConsumer source (v, predicate)
            CallAll (qTyIsIQueryable qTy, v.Type, sourcev, v, predicate)

        | CallFind (_, [srcItemTy; qTy], source, Lambda(v, f)) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallFirstFind (qTyIsIQueryable qTy, srcItemTy, sourcev, v, MacroExpand f)

        | CallContains (_, [srcItemTy; qTy], source, v) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallContains (qTyIsIQueryable qTy, srcItemTy, sourcev, MacroExpand v)

        | CallNth (_, [srcItemTy; qTy], source, v) ->
            let sourcev = EvalNonNestedInner CanEliminate.Yes source
            CallElementAt (qTyIsIQueryable qTy, srcItemTy, sourcev, MacroExpand v)

        | LetExprReduction reduced ->
            EvalNonNestedOuter canElim reduced

        | MacroReduction reduced ->
            EvalNonNestedOuter canElim reduced

        | source ->
            EvalNonNestedInner canElim source

    let QueryExecute (p: Expr<'T>) : 'U =
        // We use Unchecked.unbox to allow headOrDefault, lastOrDefault and exactlyOneOrDefault to return Unchecked.defaultof<_> values for F# types
        Unchecked.unbox (EvalNonNestedOuter CanEliminate.No (MarkGroupsBuiltHere p))

    do ForwardDeclarations.Query <-
        {
            new ForwardDeclarations.IQueryMethods with
                member _.Execute q = QueryExecute q
                member _.EliminateNestedQueries e = EliminateNestedQueries e
        }


