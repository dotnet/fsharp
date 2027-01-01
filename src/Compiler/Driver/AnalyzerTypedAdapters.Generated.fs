// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
module internal FSharp.Compiler.AnalyzerTypedAdapters

open FSharp.Analyzers
open FSharp.Compiler.AnalyzerTree
open FSharp.Compiler.AnalyzerProjection
open FSharp.Compiler.NameResolution
open FSharp.Compiler.Symbols
open FSharp.Compiler.Symbols.FSharpExprPatterns
open FSharp.Compiler.Text

let normalize typeId (raw: obj) =
    if typeId = 65 then
        let rec strip (_value: FSharpExpr) =
            match _value.E with | E.DebugPoint(_, inner) -> strip inner | _ -> _value
        strip (unbox raw) :> obj
    else raw

type private FSharpExprAdapter(frame: Frame, expression: FSharpExpr) =
    inherit TypedAdapter(frame)
    member _.Expression = expression
    interface IFSharpExpr with
        member this.Type = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, expression.Type)
        member _.IsConstructorInitializer = expression.IsConstructorInitializer

type private FSharpExprValueAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprValue with
        member this.Value = AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _field0)

type private FSharpExprConstAdapter(frame: Frame, expression: FSharpExpr, _field0: objnull, _field1: FSharp.Compiler.Symbols.FSharpType) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprConst with
        member this.Value = AnalyzerSymbolAdapters.Constant(Some this.Frame, this.Frame.Projection, _field0, this.Expression.Type.IsUnitType)
        member this.ConstantType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)

type private FSharpExprTypeLambdaAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpGenericParameter) list, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprTypeLambda with
        member this.GenericParameters =
            (List.map (fun (_item294: FSharp.Compiler.Symbols.FSharpGenericParameter) -> AnalyzerSymbolAdapters.FSharpGenericParameter(Some this.Frame, this.Frame.Projection, _item294)) (_field0))
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprLambdaAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprLambda with
        member this.Parameter = AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _field0)
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprApplicationAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: (FSharp.Compiler.Symbols.FSharpType) list, _field2: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprApplication with
        member this.Function = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.TypeArgs =
            (List.map (fun (_item295: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item295)) (_field1))
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item296: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 2, occurrence, (_item296 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field2))

type private FSharpExprIfThenElseAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpExpr, _field2: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprIfThenElse with
        member this.Condition = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.Then = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))
        member this.Else = (owningChild<IFSharpExpr> (this.Frame) 65 2 0 (_field2 :> obj))

type private FSharpExprLetAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue * FSharp.Compiler.Symbols.FSharpExpr * FSharp.Compiler.Syntax.DebugPointAtBinding), _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprLet with
        member this.Binding =
            let mutable occurrence = 0
            (let (_item297, _item298, _item299) = _field0 in (AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _item297), (let child = this.Frame.Child(65, 0, occurrence, (_item298 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)))
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprLetRecAdapter(frame: Frame, expression: FSharpExpr, _field0: ((FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue * FSharp.Compiler.Symbols.FSharpExpr * FSharp.Compiler.Syntax.DebugPointAtBinding)) list, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprLetRec with
        member this.Bindings =
            let mutable occurrence = 0
            (List.map (fun (_item300: (FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue * FSharp.Compiler.Symbols.FSharpExpr * FSharp.Compiler.Syntax.DebugPointAtBinding)) -> (let (_item301, _item302, _item303) = _item300 in (AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _item301), (let child = this.Frame.Child(65, 0, occurrence, (_item302 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)))) (_field0))
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprNewRecordAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprNewRecord with
        member this.RecordType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item304: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 1, occurrence, (_item304 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field1))

type private FSharpExprNewAnonRecordAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprNewAnonRecord with
        member this.RecordType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item305: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 1, occurrence, (_item305 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field1))

type private FSharpExprNewUnionCaseAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: FSharp.Compiler.Symbols.FSharpUnionCase, _field2: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprNewUnionCase with
        member this.UnionType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Case = AnalyzerSymbolAdapters.FSharpUnionCase(Some this.Frame, this.Frame.Projection, _field1)
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item306: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 2, occurrence, (_item306 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field2))

type private FSharpExprNewTupleAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprNewTuple with
        member this.TupleType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item307: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 1, occurrence, (_item307 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field1))

type private FSharpExprTupleGetAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: int, _field2: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprTupleGet with
        member this.TupleType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member _.Index = _field1
        member this.Tuple = (owningChild<IFSharpExpr> (this.Frame) 65 2 0 (_field2 :> obj))

type private FSharpExprCallAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpExpr) option, _field1: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue, _field2: (FSharp.Compiler.Symbols.FSharpType) list, _field3: (FSharp.Compiler.Symbols.FSharpType) list, _field4: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    let mutable arguments: CallArgument list option = None
    interface IFSharpExprCall with
        member this.Object =
            let mutable occurrence = 0
            (Option.map (fun (_item308: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 0, occurrence, (_item308 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field0))
        member this.Member = AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _field1)
        member this.ObjectTypeArgs =
            (List.map (fun (_item309: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item309)) (_field2))
        member this.MemberTypeArgs =
            (List.map (fun (_item310: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item310)) (_field3))
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item311: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 4, occurrence, (_item311 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field4))
        member this.Arguments =
            lock this.Frame.Projection.Gate (fun () ->
                match arguments with
                | Some cached -> cached
                | None ->
                    let node = this :> IFSharpExprCall
                    let args = node.Args
                    let result = if args.IsEmpty then [] else AnalyzerArguments.create node.Member args node.Syntax node.Span node.Object.IsSome
                    arguments <- Some result
                    result)

type private FSharpExprNewObjectAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue, _field1: (FSharp.Compiler.Symbols.FSharpType) list, _field2: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    let mutable arguments: CallArgument list option = None
    interface IFSharpExprNewObject with
        member this.Constructor = AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _field0)
        member this.TypeArgs =
            (List.map (fun (_item312: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item312)) (_field1))
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item313: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 2, occurrence, (_item313 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field2))
        member this.Arguments =
            lock this.Frame.Projection.Gate (fun () ->
                match arguments with
                | Some cached -> cached
                | None ->
                    let node = this :> IFSharpExprNewObject
                    let args = node.Args
                    let result = if args.IsEmpty then [] else AnalyzerArguments.create node.Constructor args node.Syntax node.Span false
                    arguments <- Some result
                    result)

type private FSharpExprFSharpFieldGetAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpExpr) option, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: FSharp.Compiler.Symbols.FSharpField) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprFSharpFieldGet with
        member this.Object =
            let mutable occurrence = 0
            (Option.map (fun (_item314: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 0, occurrence, (_item314 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field0))
        member this.RecordType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member this.Field = AnalyzerSymbolAdapters.FSharpField(Some this.Frame, this.Frame.Projection, _field2)

type private FSharpExprAnonRecordGetAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: int) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprAnonRecordGet with
        member this.Record = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.RecordType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member _.Index = _field2

type private FSharpExprFSharpFieldSetAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpExpr) option, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: FSharp.Compiler.Symbols.FSharpField, _field3: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprFSharpFieldSet with
        member this.Object =
            let mutable occurrence = 0
            (Option.map (fun (_item315: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 0, occurrence, (_item315 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field0))
        member this.RecordType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member this.Field = AnalyzerSymbolAdapters.FSharpField(Some this.Frame, this.Frame.Projection, _field2)
        member this.Value = (owningChild<IFSharpExpr> (this.Frame) 65 3 0 (_field3 :> obj))

type private FSharpExprUnionCaseGetAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: FSharp.Compiler.Symbols.FSharpUnionCase, _field3: FSharp.Compiler.Symbols.FSharpField) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprUnionCaseGet with
        member this.Union = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.UnionType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member this.Case = AnalyzerSymbolAdapters.FSharpUnionCase(Some this.Frame, this.Frame.Projection, _field2)
        member this.Field = AnalyzerSymbolAdapters.FSharpField(Some this.Frame, this.Frame.Projection, _field3)

type private FSharpExprUnionCaseTagAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpType) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprUnionCaseTag with
        member this.Union = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.UnionType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)

type private FSharpExprUnionCaseTestAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: FSharp.Compiler.Symbols.FSharpUnionCase) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprUnionCaseTest with
        member this.Union = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.UnionType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member this.Case = AnalyzerSymbolAdapters.FSharpUnionCase(Some this.Frame, this.Frame.Projection, _field2)

type private FSharpExprNewArrayAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprNewArray with
        member this.ElementType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item316: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 1, occurrence, (_item316 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field1))

type private FSharpExprCoerceAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprCoerce with
        member this.TargetType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Expr = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprQuoteAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprQuote with
        member this.Quoted = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))

type private FSharpExprTypeTestAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprTypeTest with
        member this.TargetType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Expr = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprSequentialAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprSequential with
        member this.First = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.Second = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprFastIntegerForLoopAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpExpr, _field2: FSharp.Compiler.Symbols.FSharpExpr, _field3: bool, _field4: FSharp.Compiler.Syntax.DebugPointAtFor, _field5: FSharp.Compiler.Syntax.DebugPointAtInOrTo) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprFastIntegerForLoop with
        member this.Start = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.Finish = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 2 0 (_field2 :> obj))
        member _.IsUp = _field3

type private FSharpExprWhileLoopAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpExpr, _field2: FSharp.Compiler.Syntax.DebugPointAtWhile) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprWhileLoop with
        member this.Condition = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprTryFinallyAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpExpr, _field2: FSharp.Compiler.Syntax.DebugPointAtTry, _field3: FSharp.Compiler.Syntax.DebugPointAtFinally) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprTryFinally with
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.Finally = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprTryWithAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue, _field2: FSharp.Compiler.Symbols.FSharpExpr, _field3: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue, _field4: FSharp.Compiler.Symbols.FSharpExpr, _field5: FSharp.Compiler.Syntax.DebugPointAtTry, _field6: FSharp.Compiler.Syntax.DebugPointAtWith) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprTryWith with
        member this.Body = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.FilterVariable = AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _field1)
        member this.Filter = (owningChild<IFSharpExpr> (this.Frame) 65 2 0 (_field2 :> obj))
        member this.CatchVariable = AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _field3)
        member this.Catch = (owningChild<IFSharpExpr> (this.Frame) 65 4 0 (_field4 :> obj))

type private FSharpExprNewDelegateAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprNewDelegate with
        member this.DelegateType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.Expr = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprDefaultValueAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprDefaultValue with
        member this.ValueType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)

type private FSharpExprAddressSetAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprAddressSet with
        member this.Address = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.Value = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprValueSetAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue, _field1: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprValueSet with
        member this.Variable = AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _field0)
        member this.Value = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))

type private FSharpExprAddressOfAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprAddressOf with
        member this.Expr = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))

type private FSharpExprThisValueAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprThisValue with
        member this.ValueType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)

type private FSharpExprBaseValueAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprBaseValue with
        member this.ValueType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)

type private FSharpExprILAsmAdapter(frame: Frame, expression: FSharpExpr, _field0: string, _field1: (FSharp.Compiler.Symbols.FSharpType) list, _field2: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprILAsm with
        member _.Code = _field0
        member this.TypeArgs =
            (List.map (fun (_item317: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item317)) (_field1))
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item318: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 2, occurrence, (_item318 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field2))

type private FSharpExprILFieldGetAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpExpr) option, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: string) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprILFieldGet with
        member this.Object =
            let mutable occurrence = 0
            (Option.map (fun (_item319: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 0, occurrence, (_item319 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field0))
        member this.DeclaringType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member _.Name = _field2

type private FSharpExprILFieldSetAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpExpr) option, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: string, _field3: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprILFieldSet with
        member this.Object =
            let mutable occurrence = 0
            (Option.map (fun (_item320: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 0, occurrence, (_item320 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field0))
        member this.DeclaringType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member _.Name = _field2
        member this.Value = (owningChild<IFSharpExpr> (this.Frame) 65 3 0 (_field3 :> obj))

type private FSharpExprObjectExprAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpType, _field1: FSharp.Compiler.Symbols.FSharpExpr, _field2: (FSharp.Compiler.Symbols.FSharpObjectExprOverride) list, _field3: ((FSharp.Compiler.Symbols.FSharpType * (FSharp.Compiler.Symbols.FSharpObjectExprOverride) list)) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprObjectExpr with
        member this.ObjectType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field0)
        member this.BaseCall = (owningChild<IFSharpExpr> (this.Frame) 65 1 0 (_field1 :> obj))
        member this.Overrides =
            let mutable occurrence = 0
            (List.map (fun (_item321: FSharp.Compiler.Symbols.FSharpObjectExprOverride) -> (let child = this.Frame.Child(68, 2, occurrence, (_item321 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpObjectExprOverride)) (_field2))
        member this.InterfaceImplementations =
            let mutable occurrence = 0
            (List.map (fun (_item322: (FSharp.Compiler.Symbols.FSharpType * (FSharp.Compiler.Symbols.FSharpObjectExprOverride) list)) -> (let (_item323, _item324) = _item322 in (AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item323), (List.map (fun (_item325: FSharp.Compiler.Symbols.FSharpObjectExprOverride) -> (let child = this.Frame.Child(68, 3, occurrence, (_item325 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpObjectExprOverride)) (_item324))))) (_field3))

type private FSharpExprDecisionTreeAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: (((FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) list * FSharp.Compiler.Symbols.FSharpExpr)) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprDecisionTree with
        member this.Decision = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.Targets =
            let mutable occurrence = 0
            (List.map (fun (_item326: ((FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) list * FSharp.Compiler.Symbols.FSharpExpr)) -> (let (_item327, _item328) = _item326 in ((List.map (fun (_item329: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) -> AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some this.Frame, this.Frame.Projection, _item329)) (_item327)), (let child = this.Frame.Child(65, 1, occurrence, (_item328 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)))) (_field1))

type private FSharpExprDecisionTreeSuccessAdapter(frame: Frame, expression: FSharpExpr, _field0: int, _field1: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprDecisionTreeSuccess with
        member _.Target = _field0
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item330: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 1, occurrence, (_item330 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field1))

type private FSharpExprUnionCaseSetAdapter(frame: Frame, expression: FSharpExpr, _field0: FSharp.Compiler.Symbols.FSharpExpr, _field1: FSharp.Compiler.Symbols.FSharpType, _field2: FSharp.Compiler.Symbols.FSharpUnionCase, _field3: FSharp.Compiler.Symbols.FSharpField, _field4: FSharp.Compiler.Symbols.FSharpExpr) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprUnionCaseSet with
        member this.Union = (owningChild<IFSharpExpr> (this.Frame) 65 0 0 (_field0 :> obj))
        member this.UnionType = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _field1)
        member this.Case = AnalyzerSymbolAdapters.FSharpUnionCase(Some this.Frame, this.Frame.Projection, _field2)
        member this.Field = AnalyzerSymbolAdapters.FSharpField(Some this.Frame, this.Frame.Projection, _field3)
        member this.Value = (owningChild<IFSharpExpr> (this.Frame) 65 4 0 (_field4 :> obj))

type private FSharpExprTraitCallAdapter(frame: Frame, expression: FSharpExpr, _field0: (FSharp.Compiler.Symbols.FSharpType) list, _field1: string, _field2: FSharp.Compiler.Syntax.SynMemberFlags, _field3: (FSharp.Compiler.Symbols.FSharpType) list, _field4: (FSharp.Compiler.Symbols.FSharpType) list, _field5: (FSharp.Compiler.Symbols.FSharpExpr) list) =
    inherit FSharpExprAdapter(frame, expression)
    interface IFSharpExprTraitCall with
        member this.SourceTypes =
            (List.map (fun (_item331: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item331)) (_field0))
        member _.TraitName = _field1
        member this.MemberFlags = (this.Frame.Projection.AdaptNode(33, (_field2 :> obj)) :?> ISynMemberFlags)
        member this.TypeArgs =
            (List.map (fun (_item332: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item332)) (_field3))
        member this.ArgumentTypes =
            (List.map (fun (_item333: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, _item333)) (_field4))
        member this.Args =
            let mutable occurrence = 0
            (List.map (fun (_item334: FSharp.Compiler.Symbols.FSharpExpr) -> (let child = this.Frame.Child(65, 5, occurrence, (_item334 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpExpr)) (_field5))

type private FSharpImplementationFileDeclarationEntityAdapter(frame: Frame, _value: FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration) =
    inherit TypedAdapter(frame)
    interface IFSharpImplementationFileDeclarationEntity with
        member _.Entity =
            match _value with
            | FSharpImplementationFileDeclaration.Entity(_field0, _) -> AnalyzerSymbolAdapters.FSharpEntity(Some frame, frame.Projection, _field0)
            | _ -> invalidOp "Invalid IFSharpImplementationFileDeclarationEntity wrapper."
        member _.Declarations =
            let mutable occurrence = 0
            match _value with
            | FSharpImplementationFileDeclaration.Entity(_, _field1) -> (List.map (fun (_item350: FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration) -> (let child = frame.Child(67, 1, occurrence, (_item350 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpImplementationFileDeclaration)) (_field1))
            | _ -> invalidOp "Invalid IFSharpImplementationFileDeclarationEntity wrapper."

type private FSharpImplementationFileDeclarationMemberOrFunctionOrValueAdapter(frame: Frame, _value: FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration) =
    inherit TypedAdapter(frame)
    interface IFSharpImplementationFileDeclarationMemberOrFunctionOrValue with
        member _.Value =
            match _value with
            | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(_field0, _, _) -> AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some frame, frame.Projection, _field0)
            | _ -> invalidOp "Invalid IFSharpImplementationFileDeclarationMemberOrFunctionOrValue wrapper."
        member _.CurriedArgs =
            match _value with
            | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(_, _field1, _) -> (List.map (fun (_item351: (FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) list) -> (List.map (fun (_item352: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) -> AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some frame, frame.Projection, _item352)) (_item351))) (_field1))
            | _ -> invalidOp "Invalid IFSharpImplementationFileDeclarationMemberOrFunctionOrValue wrapper."
        member _.Body =
            match _value with
            | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(_, _, _field2) -> (owningChild<IFSharpExpr> (frame) 65 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid IFSharpImplementationFileDeclarationMemberOrFunctionOrValue wrapper."

type private FSharpImplementationFileDeclarationInitActionAdapter(frame: Frame, _value: FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration) =
    inherit TypedAdapter(frame)
    interface IFSharpImplementationFileDeclarationInitAction with
        member _.Action =
            match _value with
            | FSharpImplementationFileDeclaration.InitAction(_field0) -> (owningChild<IFSharpExpr> (frame) 65 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid IFSharpImplementationFileDeclarationInitAction wrapper."

type private FSharpObjectExprOverrideAdapter(frame: Frame, _value: FSharp.Compiler.Symbols.FSharpObjectExprOverride) =
    inherit TypedAdapter(frame)
    interface IFSharpObjectExprOverride with
        member _.Signature = AnalyzerSymbolAdapters.FSharpAbstractSignature(Some frame, frame.Projection, _value.Signature)
        member _.GenericParameters =
            (List.map (fun (_item353: FSharp.Compiler.Symbols.FSharpGenericParameter) -> AnalyzerSymbolAdapters.FSharpGenericParameter(Some frame, frame.Projection, _item353)) (_value.GenericParameters))
        member _.CurriedParameterGroups =
            (List.map (fun (_item354: (FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) list) -> (List.map (fun (_item355: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) -> AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(Some frame, frame.Projection, _item355)) (_item354))) (_value.CurriedParameterGroups))
        member _.Body = (owningChild<IFSharpExpr> (frame) 65 3 0 (_value.Body :> obj))

type private DeclarationFileAdapter(frame: Frame) =
    inherit TypedAdapter(frame)
    interface IFSharpDeclarationFile with
        member _.FileName = frame.Projection.Source.FileName

type private DeclaredSymbolAdapter(frame: Frame, value: AnalyzerDeclaredSymbols.Declaration) =
    inherit TypedAdapter(frame)
    interface IFSharpDeclaredSymbol with
        member _.Symbol = AnalyzerSymbolAdapters.FSharpSymbol(Some frame, frame.Projection, value.Symbol)

type private SymbolUseAdapter(parent: Frame, index: int, _value: SymbolUseData) =
    override _.Equals other =
        match other with
        | :? SymbolUseAdapter as other -> index = other.Index && parent.SameOccurrence other.Parent
        | _ -> false
    override _.GetHashCode() = ((parent.OccurrenceHash * 397) ^^^ 69) * 397 ^^^ 99 * 31 ^^^ index
    member private _.Index = index
    member private _.Parent = parent
    interface IAnalysisNode with
        member _.Span = span _value.Range
        member _.SourceText = parent.Projection.Source.Text _value.Range
        member _.Parent = Some parent.Node
        member _.Children = []
    interface IExprNode with
        member _.Kind = ExprKind.FSharpSymbolUse
        member this.Syntax = parent.Projection.SyntaxFor(this :> IAnalysisNode)
        member _.Parent = Some(parent.Node :?> IExprNode)
        member _.Children = []
    interface IFSharpSymbolUse with
        member _.Symbol = AnalyzerSymbolAdapters.FSharpSymbol(Some parent, parent.Projection, _value.Symbol)
        member _.Occurrence =
            match _value.Occurrence with
            | ItemOccurrence.Binding -> SymbolUseKind.Definition
            | ItemOccurrence.Pattern -> SymbolUseKind.Pattern
            | ItemOccurrence.UseInType -> SymbolUseKind.Type
            | ItemOccurrence.UseInAttribute -> SymbolUseKind.Attribute
            | ItemOccurrence.Implemented -> SymbolUseKind.DispatchSlotImplementation
            | ItemOccurrence.Open -> SymbolUseKind.OpenStatement
            | ItemOccurrence.Use -> SymbolUseKind.Use
            | _ -> SymbolUseKind.Other
        member _.IsFromDefinition = _value.Occurrence = ItemOccurrence.Binding
        member _.IsFromPattern = _value.Occurrence = ItemOccurrence.Pattern
        member _.IsFromType = _value.Occurrence = ItemOccurrence.UseInType
        member _.IsFromAttribute = _value.Occurrence = ItemOccurrence.UseInAttribute
        member _.IsFromDispatchSlotImplementation = _value.Occurrence = ItemOccurrence.Implemented
        member _.IsFromOpenStatement = _value.Occurrence = ItemOccurrence.Open
        member _.IsFromUse = _value.Occurrence = ItemOccurrence.Use
        member _.IsFromNameOf = parent.Projection.IsFromNameOf(span _value.Range)

let private symbolUses (frame: Frame) (data: FileViewData) =
    data.SymbolUses.Value |> List.mapi (fun index value ->
        SymbolUseAdapter(frame, index, value) :> IFSharpSymbolUse)

type private ImplementationContentsAdapter(frame: Frame, contents: Lazy<FSharpImplementationFileContents>, declarations: Lazy<FSharpImplementationFileDeclaration list>, declarationOwner: Lazy<Frame>) =
    inherit TypedAdapter(frame)
    interface IFSharpImplementationFileContents with
        member _.QualifiedName =
            let _value = contents.Value
            _value.QualifiedName
        member _.FileName =
            let _value = contents.Value
            _value.FileName
        member _.Declarations =
            let frame = declarationOwner.Value
            let mutable occurrence = 0
            (List.map (fun (_item335: FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration) -> (let child = frame.Child(67, 2, occurrence, (_item335 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IFSharpImplementationFileDeclaration)) (declarations.Value))
        member _.HasExplicitEntryPoint =
            let _value = contents.Value
            _value.HasExplicitEntryPoint
        member _.IsScript =
            let _value = contents.Value
            _value.IsScript

type private ImplementationFileAdapter(frame: Frame, data: FileViewData) =
    inherit ImplementationContentsAdapter(frame, lazy data.File.Contents.Value.Value, data.Declarations, lazy (frame.Child(66, 0, 0, data)))
    interface IFSharpFile with
        member _.Syntax = data.Syntax.Value
        member _.Signature = AnalyzerSymbolAdapters.FSharpAssemblySignature(Some frame, frame.Projection, data.File.Signature.Value)
        member _.OpenDeclarations = data.File.OpenDeclarations.Value |> List.map (fun item -> AnalyzerSymbolAdapters.FSharpOpenDeclaration(Some frame, frame.Projection, item))
        member _.SymbolUses = symbolUses frame data

type private SignatureFileAdapter(frame: Frame, data: FileViewData) =
    inherit TypedAdapter(frame)
    interface IFSharpFile with
        member _.Syntax = data.Syntax.Value
        member _.Signature = AnalyzerSymbolAdapters.FSharpAssemblySignature(Some frame, frame.Projection, data.File.Signature.Value)
        member _.OpenDeclarations = data.File.OpenDeclarations.Value |> List.map (fun item -> AnalyzerSymbolAdapters.FSharpOpenDeclaration(Some frame, frame.Projection, item))
        member _.SymbolUses = symbolUses frame data
    interface IFSharpSignatureFile

type private ProjectSignatureAdapter(frame: Frame, _value: ProjectSignatureData) =
    inherit TypedAdapter(frame)
    interface IFSharpProjectSignature with
        member _.Assembly = AnalyzerSymbolAdapters.FSharpAssemblySignature(Some frame, frame.Projection, _value.Assembly.Value)
        member _.SourceFiles = _value.SourceFiles
        member _.ReferencedAssemblies = _value.ReferencedAssemblies.Value |> List.map (fun item -> AnalyzerSymbolAdapters.FSharpAssembly(Some frame, frame.Projection, item))

type private ProjectAdapter(frame: Frame, _value: ProjectData) =
    inherit ProjectSignatureAdapter(frame, _value.Signature)
    override _.Children = _value.Files.Value |> List.map (fun file -> file :> IExprNode)
    interface IFSharpProject with
        member _.Files = _value.Files.Value
        member _.OutputKind = _value.OutputKind
        member _.EntryPoint = _value.EntryPoint.Value
        member _.GetTypeByMetadataName metadataName = _value.GetTypeByMetadataName metadataName

let describe typeId (raw: obj) _fallback =
    match typeId with
    | 65 ->
        let _value = unbox<FSharpExpr> raw
        let m = _value.Range
        match _value.E with
        | E.Value _ -> struct (6, m)
        | E.Const (_, _) -> struct (7, m)
        | E.TypeLambda (_, _) -> struct (8, m)
        | E.Lambda (_, _) -> struct (9, m)
        | E.Application (_, _, _) -> struct (10, m)
        | E.IfThenElse (_, _, _) -> struct (11, m)
        | E.Let (_, _) -> struct (12, m)
        | E.LetRec (_, _) -> struct (13, m)
        | E.NewRecord (_, _) -> struct (14, m)
        | E.NewAnonRecord (_, _) -> struct (15, m)
        | E.NewUnionCase (_, _, _) -> struct (16, m)
        | E.NewTuple (_, _) -> struct (17, m)
        | E.TupleGet (_, _, _) -> struct (18, m)
        | E.Call (_, _, _, _, _, _, _) -> struct (19, m)
        | E.NewObject (_, _, _, _) -> struct (20, m)
        | E.FSharpFieldGet (_, _, _) -> struct (21, m)
        | E.AnonRecordGet (_, _, _) -> struct (22, m)
        | E.FSharpFieldSet (_, _, _, _) -> struct (23, m)
        | E.UnionCaseGet (_, _, _, _) -> struct (24, m)
        | E.UnionCaseTag (_, _) -> struct (25, m)
        | E.UnionCaseTest (_, _, _) -> struct (26, m)
        | E.NewArray (_, _) -> struct (27, m)
        | E.Coerce (_, _) -> struct (28, m)
        | E.Quote _ -> struct (29, m)
        | E.TypeTest (_, _) -> struct (30, m)
        | E.Sequential (_, _) -> struct (31, m)
        | E.IntegerForLoop (_, _, _, _, _, _) -> struct (33, m)
        | E.WhileLoop (_, _, _) -> struct (34, m)
        | E.TryFinally (_, _, _, _) -> struct (35, m)
        | E.TryWith (_, _, _, _, _, _, _) -> struct (36, m)
        | E.NewDelegate (_, _) -> struct (37, m)
        | E.DefaultValue _ -> struct (38, m)
        | E.AddressSet (_, _) -> struct (39, m)
        | E.ValueSet (_, _) -> struct (40, m)
        | E.AddressOf _ -> struct (41, m)
        | E.ThisValue _ -> struct (42, m)
        | E.BaseValue _ -> struct (43, m)
        | E.ILAsm (_, _, _) -> struct (44, m)
        | E.ILFieldGet (_, _, _) -> struct (45, m)
        | E.ILFieldSet (_, _, _, _) -> struct (46, m)
        | E.ObjectExpr (_, _, _, _) -> struct (47, m)
        | E.DecisionTree (_, _) -> struct (48, m)
        | E.DecisionTreeSuccess (_, _) -> struct (49, m)
        | E.UnionCaseSet (_, _, _, _, _) -> struct (50, m)
        | E.TraitCall (_, _, _, _, _, _) -> struct (51, m)
        | E.WitnessArg _ -> struct (0, m)
        | _ -> invalidOp "Unmapped checked expression."
    | 67 ->
        let value = unbox<FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration> raw
        match value with
        | FSharpImplementationFileDeclaration.Entity(_field0, _field1) -> struct (2, _field0.DeclarationLocation)
        | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(_field0, _field1, _field2) -> struct (3, _field0.DeclarationLocation)
        | FSharpImplementationFileDeclaration.InitAction(_field0) -> struct (4, _field0.Range)
    | 68 ->
        let value = unbox<FSharp.Compiler.Symbols.FSharpObjectExprOverride> raw
        struct (5, value.Body.Range)
    | 66 ->
        match raw with
        | :? FileViewData -> struct (1, _fallback)
        | :? FSharpImplementationFileContents -> struct (1, _fallback)
        | _ -> invalidOp "Invalid checked file."
    | 71 -> struct ((if (unbox<FileViewData> raw).File.IsSignature then 52 else 55), _fallback)
    | 69 -> struct (53, (unbox<SymbolUseData> raw).Range)
    | 72 -> struct (56, (unbox<AnalyzerDeclaredSymbols.Declaration> raw).Range)
    | 73 -> struct (57, _fallback)
    | 70 -> struct (54, Range.rangeCmdArgs)
    | _ -> invalidOp "Unmapped typed type."

let collect typeId (raw: obj) (collector: ICollector) =
    match typeId with
    | 65 ->
        match (unbox<FSharpExpr> raw).E with
        | E.Value _ -> ()
        | E.Const (_, _) -> ()
        | E.TypeLambda (_, _field1) ->
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.Lambda (_, _field1) ->
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.Application (_field0, _, _field2) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collectList collector 65 2 (_field2)
        | E.IfThenElse (_field0, _field1, _field2) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 1, 0, (_field1 :> obj))
            collector.Add(65, 2, 0, (_field2 :> obj))
        | E.Let (_field0, _field1) ->
            let mutable occurrence = 0
            let (_item336, _item337, _item338) = _field0
            collector.Add(65, 0, occurrence, (_item337 :> obj))
            occurrence <- occurrence + 1
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.LetRec (_field0, _field1) ->
            let mutable occurrence = 0
            for _item339 in _field0 do
                let (_item340, _item341, _item342) = _item339
                collector.Add(65, 0, occurrence, (_item341 :> obj))
                occurrence <- occurrence + 1
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.NewRecord (_, _field1) ->
            collectList collector 65 1 (_field1)
        | E.NewAnonRecord (_, _field1) ->
            collectList collector 65 1 (_field1)
        | E.NewUnionCase (_, _, _field2) ->
            collectList collector 65 2 (_field2)
        | E.NewTuple (_, _field1) ->
            collectList collector 65 1 (_field1)
        | E.TupleGet (_, _, _field2) ->
            collector.Add(65, 2, 0, (_field2 :> obj))
        | E.Call (_field0, _, _, _, _, _field4, _) ->
            collectOption collector 65 0 (_field0)
            collectList collector 65 4 (_field4)
        | E.NewObject (_, _, _field2, _) ->
            collectList collector 65 2 (_field2)
        | E.FSharpFieldGet (_field0, _, _) ->
            collectOption collector 65 0 (_field0)
        | E.AnonRecordGet (_field0, _, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
        | E.FSharpFieldSet (_field0, _, _, _field3) ->
            collectOption collector 65 0 (_field0)
            collector.Add(65, 3, 0, (_field3 :> obj))
        | E.UnionCaseGet (_field0, _, _, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
        | E.UnionCaseTag (_field0, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
        | E.UnionCaseTest (_field0, _, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
        | E.NewArray (_, _field1) ->
            collectList collector 65 1 (_field1)
        | E.Coerce (_, _field1) ->
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.Quote _field0 ->
            collector.Add(65, 0, 0, (_field0 :> obj))
        | E.TypeTest (_, _field1) ->
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.Sequential (_field0, _field1) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.IntegerForLoop (_field0, _field1, _field2, _, _, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 1, 0, (_field1 :> obj))
            collector.Add(65, 2, 0, (_field2 :> obj))
        | E.WhileLoop (_field0, _field1, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.TryFinally (_field0, _field1, _, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.TryWith (_field0, _, _field2, _, _field4, _, _) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 2, 0, (_field2 :> obj))
            collector.Add(65, 4, 0, (_field4 :> obj))
        | E.NewDelegate (_, _field1) ->
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.DefaultValue _ -> ()
        | E.AddressSet (_field0, _field1) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.ValueSet (_, _field1) ->
            collector.Add(65, 1, 0, (_field1 :> obj))
        | E.AddressOf _field0 ->
            collector.Add(65, 0, 0, (_field0 :> obj))
        | E.ThisValue _ -> ()
        | E.BaseValue _ -> ()
        | E.ILAsm (_, _, _field2) ->
            collectList collector 65 2 (_field2)
        | E.ILFieldGet (_field0, _, _) ->
            collectOption collector 65 0 (_field0)
        | E.ILFieldSet (_field0, _, _, _field3) ->
            collectOption collector 65 0 (_field0)
            collector.Add(65, 3, 0, (_field3 :> obj))
        | E.ObjectExpr (_, _field1, _field2, _field3) ->
            collector.Add(65, 1, 0, (_field1 :> obj))
            collectList collector 68 2 (_field2)
            let mutable occurrence = 0
            for _item343 in _field3 do
                let (_item344, _item345) = _item343
                for _item346 in _item345 do
                    collector.Add(68, 3, occurrence, (_item346 :> obj))
                    occurrence <- occurrence + 1
        | E.DecisionTree (_field0, _field1) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            let mutable occurrence = 0
            for _item347 in _field1 do
                let (_item348, _item349) = _item347
                collector.Add(65, 1, occurrence, (_item349 :> obj))
                occurrence <- occurrence + 1
        | E.DecisionTreeSuccess (_, _field1) ->
            collectList collector 65 1 (_field1)
        | E.UnionCaseSet (_field0, _, _, _, _field4) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
            collector.Add(65, 4, 0, (_field4 :> obj))
        | E.TraitCall (_, _, _, _, _, _field5) ->
            collectList collector 65 5 (_field5)
        | E.WitnessArg _ -> ()
        | _ -> invalidOp "Unmapped checked expression."
    | 67 ->
        let _value = unbox<FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration> raw
        match _value with
        | FSharpImplementationFileDeclaration.Entity(_, _field1) ->
            collectList collector 67 1 (_field1)
        | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(_, _, _field2) ->
            collector.Add(65, 2, 0, (_field2 :> obj))
        | FSharpImplementationFileDeclaration.InitAction(_field0) ->
            collector.Add(65, 0, 0, (_field0 :> obj))
    | 68 ->
        let _value = unbox<FSharp.Compiler.Symbols.FSharpObjectExprOverride> raw
        collector.Add(65, 3, 0, (_value.Body :> obj))
    | 66 ->
        if collector.WantsType 67 then
            let declarations =
                match raw with
                | :? FileViewData as data -> data.Declarations.Value
                | :? FSharpImplementationFileContents as contents -> AnalyzerDeclarations.normalize contents.Declarations
                | _ -> invalidOp "Invalid checked file."
            collectList collector 67 2 (declarations)
    | 71 ->
        let data = unbox<FileViewData> raw
        if not data.File.IsSignature && collector.WantsType 66 then
            collector.Add(66, 0, 0, data)
        if collector.WantsType 69 then
            collectList collector 69 99 data.SymbolUses.Value
    | 73 ->
        if collector.WantsType 72 then
            collectList collector 72 0 ((unbox<DeclarationViewData> raw).Symbols collector.CancellationToken)
    | 72 ->
        collectList collector 72 0 (unbox<AnalyzerDeclaredSymbols.Declaration> raw).Children
    | 69 | 70 -> ()
    | _ -> invalidOp "Unmapped typed type."

let wrap (frame: Frame) : IAnalysisNode =
    match frame.TypeId with
    | 65 ->
        let value = unbox<FSharpExpr> frame.Value
        match value with
        | Value _field0 -> FSharpExprValueAdapter(frame, value, _field0) :> IAnalysisNode
        | Const (_field0, _field1) -> FSharpExprConstAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | TypeLambda (_field0, _field1) -> FSharpExprTypeLambdaAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | Lambda (_field0, _field1) -> FSharpExprLambdaAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | Application (_field0, _field1, _field2) -> FSharpExprApplicationAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | IfThenElse (_field0, _field1, _field2) -> FSharpExprIfThenElseAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | Let (_field0, _field1) -> FSharpExprLetAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | LetRec (_field0, _field1) -> FSharpExprLetRecAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | NewRecord (_field0, _field1) -> FSharpExprNewRecordAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | NewAnonRecord (_field0, _field1) -> FSharpExprNewAnonRecordAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | NewUnionCase (_field0, _field1, _field2) -> FSharpExprNewUnionCaseAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | NewTuple (_field0, _field1) -> FSharpExprNewTupleAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | TupleGet (_field0, _field1, _field2) -> FSharpExprTupleGetAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | Call (_field0, _field1, _field2, _field3, _field4) -> FSharpExprCallAdapter(frame, value, _field0, _field1, _field2, _field3, _field4) :> IAnalysisNode
        | NewObject (_field0, _field1, _field2) -> FSharpExprNewObjectAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | FSharpFieldGet (_field0, _field1, _field2) -> FSharpExprFSharpFieldGetAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | AnonRecordGet (_field0, _field1, _field2) -> FSharpExprAnonRecordGetAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | FSharpFieldSet (_field0, _field1, _field2, _field3) -> FSharpExprFSharpFieldSetAdapter(frame, value, _field0, _field1, _field2, _field3) :> IAnalysisNode
        | UnionCaseGet (_field0, _field1, _field2, _field3) -> FSharpExprUnionCaseGetAdapter(frame, value, _field0, _field1, _field2, _field3) :> IAnalysisNode
        | UnionCaseTag (_field0, _field1) -> FSharpExprUnionCaseTagAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | UnionCaseTest (_field0, _field1, _field2) -> FSharpExprUnionCaseTestAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | NewArray (_field0, _field1) -> FSharpExprNewArrayAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | Coerce (_field0, _field1) -> FSharpExprCoerceAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | Quote _field0 -> FSharpExprQuoteAdapter(frame, value, _field0) :> IAnalysisNode
        | TypeTest (_field0, _field1) -> FSharpExprTypeTestAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | Sequential (_field0, _field1) -> FSharpExprSequentialAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | FastIntegerForLoop (_field0, _field1, _field2, _field3, _field4, _field5) -> FSharpExprFastIntegerForLoopAdapter(frame, value, _field0, _field1, _field2, _field3, _field4, _field5) :> IAnalysisNode
        | WhileLoop (_field0, _field1, _field2) -> FSharpExprWhileLoopAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | TryFinally (_field0, _field1, _field2, _field3) -> FSharpExprTryFinallyAdapter(frame, value, _field0, _field1, _field2, _field3) :> IAnalysisNode
        | TryWith (_field0, _field1, _field2, _field3, _field4, _field5, _field6) -> FSharpExprTryWithAdapter(frame, value, _field0, _field1, _field2, _field3, _field4, _field5, _field6) :> IAnalysisNode
        | NewDelegate (_field0, _field1) -> FSharpExprNewDelegateAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | DefaultValue _field0 -> FSharpExprDefaultValueAdapter(frame, value, _field0) :> IAnalysisNode
        | AddressSet (_field0, _field1) -> FSharpExprAddressSetAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | ValueSet (_field0, _field1) -> FSharpExprValueSetAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | AddressOf _field0 -> FSharpExprAddressOfAdapter(frame, value, _field0) :> IAnalysisNode
        | ThisValue _field0 -> FSharpExprThisValueAdapter(frame, value, _field0) :> IAnalysisNode
        | BaseValue _field0 -> FSharpExprBaseValueAdapter(frame, value, _field0) :> IAnalysisNode
        | ILAsm (_field0, _field1, _field2) -> FSharpExprILAsmAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | ILFieldGet (_field0, _field1, _field2) -> FSharpExprILFieldGetAdapter(frame, value, _field0, _field1, _field2) :> IAnalysisNode
        | ILFieldSet (_field0, _field1, _field2, _field3) -> FSharpExprILFieldSetAdapter(frame, value, _field0, _field1, _field2, _field3) :> IAnalysisNode
        | ObjectExpr (_field0, _field1, _field2, _field3) -> FSharpExprObjectExprAdapter(frame, value, _field0, _field1, _field2, _field3) :> IAnalysisNode
        | DecisionTree (_field0, _field1) -> FSharpExprDecisionTreeAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | DecisionTreeSuccess (_field0, _field1) -> FSharpExprDecisionTreeSuccessAdapter(frame, value, _field0, _field1) :> IAnalysisNode
        | UnionCaseSet (_field0, _field1, _field2, _field3, _field4) -> FSharpExprUnionCaseSetAdapter(frame, value, _field0, _field1, _field2, _field3, _field4) :> IAnalysisNode
        | TraitCall (_field0, _field1, _field2, _field3, _field4, _field5) -> FSharpExprTraitCallAdapter(frame, value, _field0, _field1, _field2, _field3, _field4, _field5) :> IAnalysisNode
        | _ -> invalidOp "Unmapped checked expression."
    | 67 ->
        let value = unbox<FSharp.Compiler.Symbols.FSharpImplementationFileDeclaration> frame.Value
        match value with
        | FSharpImplementationFileDeclaration.Entity(_, _) -> FSharpImplementationFileDeclarationEntityAdapter(frame, value) :> IAnalysisNode
        | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(_, _, _) -> FSharpImplementationFileDeclarationMemberOrFunctionOrValueAdapter(frame, value) :> IAnalysisNode
        | FSharpImplementationFileDeclaration.InitAction(_) -> FSharpImplementationFileDeclarationInitActionAdapter(frame, value) :> IAnalysisNode
    | 68 ->
        let value = unbox<FSharp.Compiler.Symbols.FSharpObjectExprOverride> frame.Value
        FSharpObjectExprOverrideAdapter(frame, value) :> IAnalysisNode
    | 66 ->
        match frame.Value with
        | :? FileViewData as data ->
            ImplementationContentsAdapter(frame, lazy data.File.Contents.Value.Value, data.Declarations, lazy frame) :> IAnalysisNode
        | :? FSharpImplementationFileContents as value -> ImplementationContentsAdapter(frame, lazy value, lazy (AnalyzerDeclarations.normalize value.Declarations), lazy frame) :> IAnalysisNode
        | _ -> invalidOp "Invalid checked file."
    | 71 ->
        let data = unbox<FileViewData> frame.Value
        if data.File.IsSignature then SignatureFileAdapter(frame, data) :> IAnalysisNode
        else ImplementationFileAdapter(frame, data) :> IAnalysisNode
    | 69 -> SymbolUseAdapter(frame.Parent.Value, frame.Index, unbox<SymbolUseData> frame.Value) :> IAnalysisNode
    | 72 -> DeclaredSymbolAdapter(frame, unbox<AnalyzerDeclaredSymbols.Declaration> frame.Value) :> IAnalysisNode
    | 73 -> DeclarationFileAdapter(frame) :> IAnalysisNode
    | 70 ->
        match frame.Value with
        | :? ProjectSignatureData as data -> ProjectSignatureAdapter(frame, data) :> IAnalysisNode
        | :? ProjectData as data -> ProjectAdapter(frame, data) :> IAnalysisNode
        | _ -> invalidOp "Invalid project view."
    | _ -> invalidOp "Unmapped typed type."
