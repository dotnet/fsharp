// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
module internal FSharp.Compiler.AnalyzerSyntaxAdapters

open FSharp.Analyzers
open FSharp.Compiler.AnalyzerTree
open FSharp.Compiler.AnalyzerProjection
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

let normalize typeId (raw: obj) =
    if typeId = 18 then
        let rec strip (_value: SynExpr) =
            match _value with | SynExpr.DebugPoint(_, _, inner) -> strip inner | _ -> _value
        strip (unbox raw) :> obj
    else raw

type private NamePatPairFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.NamePatPairField) =
    inherit SyntaxAdapter(frame)
    interface INamePatPairField with
        member _.FieldName = match _value with | NamePatPairField(_field0, _, _, _, _) -> (longIdentifier (_field0))
        member _.EqualsRange = match _value with | NamePatPairField(_, _field1, _, _, _) -> (Option.map span (_field1))
        member _.Range = match _value with | NamePatPairField(_, _, _field2, _, _) -> (span (_field2))
        member _.Pat = match _value with | NamePatPairField(_, _, _, _field3, _) -> (owningChild<ISynPat> (frame) 40 3 0 (_field3 :> obj))
        member _.BlockSeparator =
            match _value with
            | NamePatPairField(_, _, _, _, _field4) -> (Option.map (fun (_item1: (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option)) -> (let (_item2, _item3) = _item1 in ((span (_item2)), (Option.map position (_item3))))) (_field4))

type private ParsedHashDirectiveAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedHashDirective) =
    inherit SyntaxAdapter(frame)
    interface IParsedHashDirective with
        member _.Ident = match _value with | ParsedHashDirective(_field0, _, _) -> _field0
        member _.Args =
            let mutable occurrence = 0
            match _value with
            | ParsedHashDirective(_, _field1, _) -> (List.map (fun (_item4: FSharp.Compiler.Syntax.ParsedHashDirectiveArgument) -> (let child = frame.Child(2, 1, occurrence, (_item4 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IParsedHashDirectiveArgument)) (_field1))
        member _.Range = match _value with | ParsedHashDirective(_, _, _field2) -> (span (_field2))

type private ParsedHashDirectiveArgumentIdentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedHashDirectiveArgument) =
    inherit SyntaxAdapter(frame)
    interface IParsedHashDirectiveArgumentIdent with
        member _.Value =
            match _value with
            | ParsedHashDirectiveArgument.Ident(_field0, _) -> (token (_field0))
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentIdent wrapper."
        member _.Range =
            match _value with
            | ParsedHashDirectiveArgument.Ident(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentIdent wrapper."

type private ParsedHashDirectiveArgumentInt32Adapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedHashDirectiveArgument) =
    inherit SyntaxAdapter(frame)
    interface IParsedHashDirectiveArgumentInt32 with
        member _.Value =
            match _value with | ParsedHashDirectiveArgument.Int32(_field0, _) -> _field0 | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentInt32 wrapper."
        member _.Range =
            match _value with
            | ParsedHashDirectiveArgument.Int32(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentInt32 wrapper."

type private ParsedHashDirectiveArgumentLongIdentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedHashDirectiveArgument) =
    inherit SyntaxAdapter(frame)
    interface IParsedHashDirectiveArgumentLongIdent with
        member _.Value =
            match _value with
            | ParsedHashDirectiveArgument.LongIdent(_field0, _) -> (longIdentifier (_field0))
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentLongIdent wrapper."
        member _.Range =
            match _value with
            | ParsedHashDirectiveArgument.LongIdent(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentLongIdent wrapper."

type private ParsedHashDirectiveArgumentStringAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedHashDirectiveArgument) =
    inherit SyntaxAdapter(frame)
    interface IParsedHashDirectiveArgumentString with
        member _.Value =
            match _value with
            | ParsedHashDirectiveArgument.String(_field0, _, _) -> _field0
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentString wrapper."
        member _.StringKind =
            match _value with
            | ParsedHashDirectiveArgument.String(_, _field1, _) -> (match _field1 with | FSharp.Compiler.Syntax.SynStringKind.Regular -> FSharp.Analyzers.SynStringKind.Regular | FSharp.Compiler.Syntax.SynStringKind.Verbatim -> FSharp.Analyzers.SynStringKind.Verbatim | FSharp.Compiler.Syntax.SynStringKind.TripleQuote -> FSharp.Analyzers.SynStringKind.TripleQuote)
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentString wrapper."
        member _.Range =
            match _value with
            | ParsedHashDirectiveArgument.String(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentString wrapper."

type private ParsedHashDirectiveArgumentSourceIdentifierAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedHashDirectiveArgument) =
    inherit SyntaxAdapter(frame)
    interface IParsedHashDirectiveArgumentSourceIdentifier with
        member _.Constant =
            match _value with
            | ParsedHashDirectiveArgument.SourceIdentifier(_field0, _, _) -> _field0
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentSourceIdentifier wrapper."
        member _.Value =
            match _value with
            | ParsedHashDirectiveArgument.SourceIdentifier(_, _field1, _) -> _field1
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentSourceIdentifier wrapper."
        member _.Range =
            match _value with
            | ParsedHashDirectiveArgument.SourceIdentifier(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid IParsedHashDirectiveArgumentSourceIdentifier wrapper."

type private ParsedImplFileInputAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedImplFileInput) =
    inherit SyntaxAdapter(frame)
    interface IParsedImplFileInput with
        member _.FileName = match _value with | ParsedImplFileInput(_field0, _, _, _, _, _, _, _) -> _field0
        member _.IsScript = match _value with | ParsedImplFileInput(_, _field1, _, _, _, _, _, _) -> _field1
        member _.HashDirectives =
            let mutable occurrence = 0
            match _value with
            | ParsedImplFileInput(_, _, _, _field3, _, _, _, _) -> (List.map (fun (_item5: FSharp.Compiler.Syntax.ParsedHashDirective) -> (let child = frame.Child(1, 3, occurrence, (_item5 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IParsedHashDirective)) (_field3))
        member _.Contents =
            let mutable occurrence = 0
            match _value with
            | ParsedImplFileInput(_, _, _, _, _field4, _, _, _) -> (List.map (fun (_item6: FSharp.Compiler.Syntax.SynModuleOrNamespace) -> (let child = frame.Child(36, 4, occurrence, (_item6 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynModuleOrNamespace)) (_field4))
        member _.Flags = match _value with | ParsedImplFileInput(_, _, _, _, _, _field5, _, _) -> (let (_item7, _item8) = _field5 in (_item7, _item8))
        member _.Identifiers = match _value with | ParsedImplFileInput(_, _, _, _, _, _, _, _field7) -> (Set.map (fun (_item9: string) -> _item9) (_field7))
        member _.ConditionalDirectives =
            match _value with
            | ParsedImplFileInput(_, _, _, _, _, _, _field6, _) -> (List.map (fun (_item10: FSharp.Compiler.SyntaxTrivia.ConditionalDirectiveTrivia) -> AnalyzerSymbolAdapters.ConditionalDirectiveTrivia(Some frame, frame.Projection, _item10)) (_field6.ConditionalDirectives))
        member _.WarnDirectives =
            match _value with
            | ParsedImplFileInput(_, _, _, _, _, _, _field6, _) -> (List.map (fun (_item11: FSharp.Compiler.SyntaxTrivia.WarnDirectiveTrivia) -> AnalyzerSymbolAdapters.WarnDirectiveTrivia(Some frame, frame.Projection, _item11)) (_field6.WarnDirectives))
        member _.CodeComments =
            match _value with
            | ParsedImplFileInput(_, _, _, _, _, _, _field6, _) -> (List.map (fun (_item12: FSharp.Compiler.SyntaxTrivia.CommentTrivia) -> AnalyzerSymbolAdapters.CommentTrivia(Some frame, frame.Projection, _item12)) (_field6.CodeComments))

type private ParsedInputImplFileAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedInput) =
    inherit SyntaxAdapter(frame)
    interface IParsedInputImplFile with
        member _.Item =
            match _value with
            | ParsedInput.ImplFile(_field0) -> (owningChild<IParsedImplFileInput> (frame) 3 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid IParsedInputImplFile wrapper."

type private ParsedInputSigFileAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedInput) =
    inherit SyntaxAdapter(frame)
    interface IParsedInputSigFile with
        member _.Item =
            match _value with
            | ParsedInput.SigFile(_field0) -> (owningChild<IParsedSigFileInput> (frame) 5 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid IParsedInputSigFile wrapper."

type private ParsedSigFileInputAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.ParsedSigFileInput) =
    inherit SyntaxAdapter(frame)
    interface IParsedSigFileInput with
        member _.FileName = match _value with | ParsedSigFileInput(_field0, _, _, _, _, _) -> _field0
        member _.HashDirectives =
            let mutable occurrence = 0
            match _value with
            | ParsedSigFileInput(_, _, _field2, _, _, _) -> (List.map (fun (_item13: FSharp.Compiler.Syntax.ParsedHashDirective) -> (let child = frame.Child(1, 2, occurrence, (_item13 :> obj)) in occurrence <- occurrence + 1; child.Node :?> IParsedHashDirective)) (_field2))
        member _.Contents =
            let mutable occurrence = 0
            match _value with
            | ParsedSigFileInput(_, _, _, _field3, _, _) -> (List.map (fun (_item14: FSharp.Compiler.Syntax.SynModuleOrNamespaceSig) -> (let child = frame.Child(37, 3, occurrence, (_item14 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynModuleOrNamespaceSig)) (_field3))
        member _.Identifiers = match _value with | ParsedSigFileInput(_, _, _, _, _, _field5) -> (Set.map (fun (_item15: string) -> _item15) (_field5))
        member _.ConditionalDirectives =
            match _value with
            | ParsedSigFileInput(_, _, _, _, _field4, _) -> (List.map (fun (_item16: FSharp.Compiler.SyntaxTrivia.ConditionalDirectiveTrivia) -> AnalyzerSymbolAdapters.ConditionalDirectiveTrivia(Some frame, frame.Projection, _item16)) (_field4.ConditionalDirectives))
        member _.WarnDirectives =
            match _value with
            | ParsedSigFileInput(_, _, _, _, _field4, _) -> (List.map (fun (_item17: FSharp.Compiler.SyntaxTrivia.WarnDirectiveTrivia) -> AnalyzerSymbolAdapters.WarnDirectiveTrivia(Some frame, frame.Projection, _item17)) (_field4.WarnDirectives))
        member _.CodeComments =
            match _value with
            | ParsedSigFileInput(_, _, _, _, _field4, _) -> (List.map (fun (_item18: FSharp.Compiler.SyntaxTrivia.CommentTrivia) -> AnalyzerSymbolAdapters.CommentTrivia(Some frame, frame.Projection, _item18)) (_field4.CodeComments))

type private SynArgInfoAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynArgInfo) =
    inherit SyntaxAdapter(frame)
    interface ISynArgInfo with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynArgInfo(_field0, _, _) -> (List.map (fun (_item19: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item19 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.Optional = match _value with | SynArgInfo(_, _field1, _) -> _field1
        member _.Ident = match _value with | SynArgInfo(_, _, _field2) -> (Option.map token (_field2))

type private SynArgPatsPatsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynArgPats) =
    inherit SyntaxAdapter(frame)
    interface ISynArgPatsPats with
        member _.Pats =
            let mutable occurrence = 0
            match _value with
            | SynArgPats.Pats(_field0) -> (List.map (fun (_item20: FSharp.Compiler.Syntax.SynPat) -> (let child = frame.Child(40, 0, occurrence, (_item20 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynPat)) (_field0))
            | _ -> invalidOp "Invalid ISynArgPatsPats wrapper."

type private SynArgPatsNamePatPairsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynArgPats) =
    inherit SyntaxAdapter(frame)
    interface ISynArgPatsNamePatPairs with
        member _.Pats =
            let mutable occurrence = 0
            match _value with
            | SynArgPats.NamePatPairs(_field0, _, _) -> (List.map (fun (_item21: FSharp.Compiler.Syntax.NamePatPairField) -> (let child = frame.Child(0, 0, occurrence, (_item21 :> obj)) in occurrence <- occurrence + 1; child.Node :?> INamePatPairField)) (_field0))
            | _ -> invalidOp "Invalid ISynArgPatsNamePatPairs wrapper."
        member _.Range =
            match _value with | SynArgPats.NamePatPairs(_, _field1, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynArgPatsNamePatPairs wrapper."
        member _.ParenRange =
            match _value with
            | SynArgPats.NamePatPairs(_, _, _field2) -> (span (_field2.ParenRange))
            | _ -> invalidOp "Invalid ISynArgPatsNamePatPairs wrapper."

type private SynAttributeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynAttribute) =
    inherit SyntaxAdapter(frame)
    interface ISynAttribute with
        member _.TypeName = (longIdentifier (_value.TypeName))
        member _.ArgExpr = (owningChild<ISynExpr> (frame) 18 1 0 (_value.ArgExpr :> obj))
        member _.Target = (Option.map token (_value.Target))
        member _.AppliesToGetterAndSetter = _value.AppliesToGetterAndSetter
        member _.Range = (span (_value.Range))

type private SynAttributeListAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynAttributeList) =
    inherit SyntaxAdapter(frame)
    interface ISynAttributeList with
        member _.Attributes =
            let mutable occurrence = 0
            (List.map (fun (_item22: FSharp.Compiler.Syntax.SynAttribute) -> (let child = frame.Child(8, 0, occurrence, (_item22 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttribute)) (_value.Attributes))
        member _.Range = (span (_value.Range))

type private SynBindingAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynBinding) =
    inherit SyntaxAdapter(frame)
    interface ISynBinding with
        member _.Accessibility = match _value with | SynBinding(_field0, _, _, _, _, _, _, _, _, _, _, _, _) -> (Option.map access (_field0))
        member _.Kind =
            match _value with
            | SynBinding(_, _field1, _, _, _, _, _, _, _, _, _, _, _) -> (match _field1 with | FSharp.Compiler.Syntax.SynBindingKind.StandaloneExpression -> FSharp.Analyzers.SynBindingKind.StandaloneExpression | FSharp.Compiler.Syntax.SynBindingKind.Normal -> FSharp.Analyzers.SynBindingKind.Normal | FSharp.Compiler.Syntax.SynBindingKind.Do -> FSharp.Analyzers.SynBindingKind.Do)
        member _.IsInline = match _value with | SynBinding(_, _, _field2, _, _, _, _, _, _, _, _, _, _) -> _field2
        member _.IsMutable = match _value with | SynBinding(_, _, _, _field3, _, _, _, _, _, _, _, _, _) -> _field3
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynBinding(_, _, _, _, _field4, _, _, _, _, _, _, _, _) -> (List.map (fun (_item23: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 4, occurrence, (_item23 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field4))
        member _.XmlDoc = match _value with | SynBinding(_, _, _, _, _, _field5, _, _, _, _, _, _, _) -> (xml (_field5))
        member _.ValData =
            match _value with | SynBinding(_, _, _, _, _, _, _field6, _, _, _, _, _, _) -> (owningChild<ISynValData> (frame) 60 6 0 (_field6 :> obj))
        member _.HeadPat = match _value with | SynBinding(_, _, _, _, _, _, _, _field7, _, _, _, _, _) -> (owningChild<ISynPat> (frame) 40 7 0 (_field7 :> obj))
        member _.ReturnInfo =
            let mutable occurrence = 0
            match _value with
            | SynBinding(_, _, _, _, _, _, _, _, _field8, _, _, _, _) -> (Option.map (fun (_item24: FSharp.Compiler.Syntax.SynBindingReturnInfo) -> (let child = frame.Child(11, 8, occurrence, (_item24 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBindingReturnInfo)) (_field8))
        member _.Expr = match _value with | SynBinding(_, _, _, _, _, _, _, _, _, _field9, _, _, _) -> (owningChild<ISynExpr> (frame) 18 9 0 (_field9 :> obj))
        member _.Range = match _value with | SynBinding(_, _, _, _, _, _, _, _, _, _, _field10, _, _) -> (span (_field10))
        member _.LeadingKeyword =
            match _value with
            | SynBinding(_, _, _, _, _, _, _, _, _, _, _, _, _field12) -> AnalyzerSymbolAdapters.SynLeadingKeyword(Some frame, frame.Projection, _field12.LeadingKeyword)
        member _.InlineKeyword = match _value with | SynBinding(_, _, _, _, _, _, _, _, _, _, _, _, _field12) -> (Option.map span (_field12.InlineKeyword))
        member _.EqualsRange = match _value with | SynBinding(_, _, _, _, _, _, _, _, _, _, _, _, _field12) -> (Option.map span (_field12.EqualsRange))

type private SynBindingReturnInfoAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynBindingReturnInfo) =
    inherit SyntaxAdapter(frame)
    interface ISynBindingReturnInfo with
        member _.TypeName = match _value with | SynBindingReturnInfo(_field0, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
        member _.Range = match _value with | SynBindingReturnInfo(_, _field1, _, _) -> (span (_field1))
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynBindingReturnInfo(_, _, _field2, _) -> (List.map (fun (_item25: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 2, occurrence, (_item25 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field2))
        member _.ColonRange = match _value with | SynBindingReturnInfo(_, _, _, _field3) -> (Option.map span (_field3.ColonRange))

type private SynComponentInfoAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynComponentInfo) =
    inherit SyntaxAdapter(frame)
    interface ISynComponentInfo with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynComponentInfo(_field0, _, _, _, _, _, _, _) -> (List.map (fun (_item26: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item26 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.TypeParams =
            let mutable occurrence = 0
            match _value with
            | SynComponentInfo(_, _field1, _, _, _, _, _, _) -> (Option.map (fun (_item27: FSharp.Compiler.Syntax.SynTyparDecls) -> (let child = frame.Child(48, 1, occurrence, (_item27 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTyparDecls)) (_field1))
        member _.Constraints =
            let mutable occurrence = 0
            match _value with
            | SynComponentInfo(_, _, _field2, _, _, _, _, _) -> (List.map (fun (_item28: FSharp.Compiler.Syntax.SynTypeConstraint) -> (let child = frame.Child(50, 2, occurrence, (_item28 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTypeConstraint)) (_field2))
        member _.SynType =
            let mutable occurrence = 0
            match _value with
            | SynComponentInfo(_, _, _, _field3, _, _, _, _) -> (Option.map (fun (_item29: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 3, occurrence, (_item29 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field3))
        member _.XmlDoc = match _value with | SynComponentInfo(_, _, _, _, _field4, _, _, _) -> (xml (_field4))
        member _.PreferPostfix = match _value with | SynComponentInfo(_, _, _, _, _, _field5, _, _) -> _field5
        member _.Accessibility = match _value with | SynComponentInfo(_, _, _, _, _, _, _field6, _) -> (Option.map access (_field6))
        member _.Range = match _value with | SynComponentInfo(_, _, _, _, _, _, _, _field7) -> (span (_field7))

type private SynConstUnitAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstUnit

type private SynConstBoolAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstBool with
        member _.Item = match _value with | SynConst.Bool(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstBool wrapper."

type private SynConstSByteAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstSByte with
        member _.Item = match _value with | SynConst.SByte(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstSByte wrapper."

type private SynConstByteAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstByte with
        member _.Item = match _value with | SynConst.Byte(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstByte wrapper."

type private SynConstInt16Adapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstInt16 with
        member _.Item = match _value with | SynConst.Int16(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstInt16 wrapper."

type private SynConstUInt16Adapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstUInt16 with
        member _.Item = match _value with | SynConst.UInt16(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstUInt16 wrapper."

type private SynConstInt32Adapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstInt32 with
        member _.Item = match _value with | SynConst.Int32(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstInt32 wrapper."

type private SynConstUInt32Adapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstUInt32 with
        member _.Item = match _value with | SynConst.UInt32(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstUInt32 wrapper."

type private SynConstInt64Adapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstInt64 with
        member _.Item = match _value with | SynConst.Int64(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstInt64 wrapper."

type private SynConstUInt64Adapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstUInt64 with
        member _.Item = match _value with | SynConst.UInt64(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstUInt64 wrapper."

type private SynConstIntPtrAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstIntPtr with
        member _.Item = match _value with | SynConst.IntPtr(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstIntPtr wrapper."

type private SynConstUIntPtrAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstUIntPtr with
        member _.Item = match _value with | SynConst.UIntPtr(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstUIntPtr wrapper."

type private SynConstSingleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstSingle with
        member _.Item = match _value with | SynConst.Single(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstSingle wrapper."

type private SynConstDoubleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstDouble with
        member _.Item = match _value with | SynConst.Double(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstDouble wrapper."

type private SynConstCharAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstChar with
        member _.Item = match _value with | SynConst.Char(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstChar wrapper."

type private SynConstDecimalAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstDecimal with
        member _.Item = match _value with | SynConst.Decimal(_field0) -> _field0 | _ -> invalidOp "Invalid ISynConstDecimal wrapper."

type private SynConstUserNumAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstUserNum with
        member _.Value = match _value with | SynConst.UserNum(_field0, _) -> _field0 | _ -> invalidOp "Invalid ISynConstUserNum wrapper."
        member _.Suffix = match _value with | SynConst.UserNum(_, _field1) -> _field1 | _ -> invalidOp "Invalid ISynConstUserNum wrapper."

type private SynConstStringAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstString with
        member _.Text = match _value with | SynConst.String(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynConstString wrapper."
        member _.SynStringKind =
            match _value with
            | SynConst.String(_, _field1, _) -> (match _field1 with | FSharp.Compiler.Syntax.SynStringKind.Regular -> FSharp.Analyzers.SynStringKind.Regular | FSharp.Compiler.Syntax.SynStringKind.Verbatim -> FSharp.Analyzers.SynStringKind.Verbatim | FSharp.Compiler.Syntax.SynStringKind.TripleQuote -> FSharp.Analyzers.SynStringKind.TripleQuote)
            | _ -> invalidOp "Invalid ISynConstString wrapper."
        member _.Range = match _value with | SynConst.String(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynConstString wrapper."

type private SynConstBytesAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstBytes with
        member _.Bytes =
            match _value with
            | SynConst.Bytes(_field0, _, _) -> (Seq.map (fun (_item30: byte) -> _item30) (_field0) |> Seq.toList)
            | _ -> invalidOp "Invalid ISynConstBytes wrapper."
        member _.SynByteStringKind =
            match _value with
            | SynConst.Bytes(_, _field1, _) -> (match _field1 with | FSharp.Compiler.Syntax.SynByteStringKind.Regular -> FSharp.Analyzers.SynByteStringKind.Regular | FSharp.Compiler.Syntax.SynByteStringKind.Verbatim -> FSharp.Analyzers.SynByteStringKind.Verbatim)
            | _ -> invalidOp "Invalid ISynConstBytes wrapper."
        member _.Range = match _value with | SynConst.Bytes(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynConstBytes wrapper."

type private SynConstUInt16sAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstUInt16s with
        member _.Item =
            match _value with
            | SynConst.UInt16s(_field0) -> (Seq.map (fun (_item31: uint16) -> _item31) (_field0) |> Seq.toList)
            | _ -> invalidOp "Invalid ISynConstUInt16s wrapper."

type private SynConstMeasureAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstMeasure with
        member _.Constant =
            match _value with
            | SynConst.Measure(_field0, _, _, _) -> (owningChild<ISynConst> (frame) 13 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynConstMeasure wrapper."
        member _.ConstantRange = match _value with | SynConst.Measure(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynConstMeasure wrapper."
        member _.SynMeasure =
            match _value with
            | SynConst.Measure(_, _, _field2, _) -> (owningChild<ISynMeasure> (frame) 31 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynConstMeasure wrapper."
        member _.LessRange =
            match _value with | SynConst.Measure(_, _, _, _field3) -> (span (_field3.LessRange)) | _ -> invalidOp "Invalid ISynConstMeasure wrapper."
        member _.GreaterRange =
            match _value with | SynConst.Measure(_, _, _, _field3) -> (span (_field3.GreaterRange)) | _ -> invalidOp "Invalid ISynConstMeasure wrapper."

type private SynConstSourceIdentifierAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynConst) =
    inherit SyntaxAdapter(frame)
    interface ISynConstSourceIdentifier with
        member _.Constant = match _value with | SynConst.SourceIdentifier(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynConstSourceIdentifier wrapper."
        member _.Value = match _value with | SynConst.SourceIdentifier(_, _field1, _) -> _field1 | _ -> invalidOp "Invalid ISynConstSourceIdentifier wrapper."
        member _.Range =
            match _value with | SynConst.SourceIdentifier(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynConstSourceIdentifier wrapper."

type private SynEnumCaseAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynEnumCase) =
    inherit SyntaxAdapter(frame)
    interface ISynEnumCase with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynEnumCase(_field0, _, _, _, _, _) -> (List.map (fun (_item32: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item32 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.Ident = match _value with | SynEnumCase(_, _field1, _, _, _, _) -> (identifier (_field1))
        member _.ValueExpr = match _value with | SynEnumCase(_, _, _field2, _, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
        member _.XmlDoc = match _value with | SynEnumCase(_, _, _, _field3, _, _) -> (xml (_field3))
        member _.Range = match _value with | SynEnumCase(_, _, _, _, _field4, _) -> (span (_field4))
        member _.BarRange = match _value with | SynEnumCase(_, _, _, _, _, _field5) -> (Option.map span (_field5.BarRange))
        member _.EqualsRange = match _value with | SynEnumCase(_, _, _, _, _, _field5) -> (span (_field5.EqualsRange))

type private SynExceptionDefnAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExceptionDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynExceptionDefn with
        member _.ExnRepr = match _value with | SynExceptionDefn(_field0, _, _, _) -> (owningChild<ISynExceptionDefnRepr> (frame) 16 0 0 (_field0 :> obj))
        member _.WithKeyword = match _value with | SynExceptionDefn(_, _field1, _, _) -> (Option.map span (_field1))
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynExceptionDefn(_, _, _field2, _) -> (List.map (fun (_item33: FSharp.Compiler.Syntax.SynMemberDefn) -> (let child = frame.Child(32, 2, occurrence, (_item33 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberDefn)) (_field2))
        member _.Range = match _value with | SynExceptionDefn(_, _, _, _field3) -> (span (_field3))

type private SynExceptionDefnReprAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExceptionDefnRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynExceptionDefnRepr with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynExceptionDefnRepr(_field0, _, _, _, _, _, _) -> (List.map (fun (_item34: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item34 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.CaseName = match _value with | SynExceptionDefnRepr(_, _field1, _, _, _, _, _) -> (owningChild<ISynUnionCase> (frame) 58 1 0 (_field1 :> obj))
        member _.LongId =
            match _value with
            | SynExceptionDefnRepr(_, _, _field2, _, _, _, _) -> (Option.map (fun (_item35: (FSharp.Compiler.Syntax.Ident) list) -> (List.map token (_item35))) (_field2))
        member _.XmlDoc = match _value with | SynExceptionDefnRepr(_, _, _, _field3, _, _, _) -> (xml (_field3))
        member _.Accessibility = match _value with | SynExceptionDefnRepr(_, _, _, _, _field4, _, _) -> (Option.map access (_field4))
        member _.Range = match _value with | SynExceptionDefnRepr(_, _, _, _, _, _field5, _) -> (span (_field5))
        member _.ExceptionKeyword = match _value with | SynExceptionDefnRepr(_, _, _, _, _, _, _field6) -> (span (_field6.ExceptionKeyword))

type private SynExceptionSigAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExceptionSig) =
    inherit SyntaxAdapter(frame)
    interface ISynExceptionSig with
        member _.ExnRepr = match _value with | SynExceptionSig(_field0, _, _, _) -> (owningChild<ISynExceptionDefnRepr> (frame) 16 0 0 (_field0 :> obj))
        member _.WithKeyword = match _value with | SynExceptionSig(_, _field1, _, _) -> (Option.map span (_field1))
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynExceptionSig(_, _, _field2, _) -> (List.map (fun (_item36: FSharp.Compiler.Syntax.SynMemberSig) -> (let child = frame.Child(34, 2, occurrence, (_item36 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberSig)) (_field2))
        member _.Range = match _value with | SynExceptionSig(_, _, _, _field3) -> (span (_field3))

type private SynExprParenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprParen with
        member _.Expr =
            match _value with
            | SynExpr.Paren(_field0, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprParen wrapper."
        member _.LeftParenRange = match _value with | SynExpr.Paren(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprParen wrapper."
        member _.RightParenRange =
            match _value with | SynExpr.Paren(_, _, _field2, _) -> (Option.map span (_field2)) | _ -> invalidOp "Invalid ISynExprParen wrapper."
        member _.Range = match _value with | SynExpr.Paren(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprParen wrapper."
        member _.NeedsParentheses =
            match _value with
            | SynExpr.Paren(expr = expr) -> pathOf frame.Parent |> Option.forall (fun path -> FSharp.Compiler.Syntax.SynExpr.shouldBeParenthesizedInContext frame.Projection.Source.Line path expr)
            | _ -> invalidOp "Invalid parenthesis wrapper."

type private SynExprQuoteAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprQuote with
        member _.Operator =
            match _value with
            | SynExpr.Quote(_field0, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprQuote wrapper."
        member _.IsRaw = match _value with | SynExpr.Quote(_, _field1, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynExprQuote wrapper."
        member _.QuotedExpr =
            match _value with
            | SynExpr.Quote(_, _, _field2, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprQuote wrapper."
        member _.IsFromQueryExpression = match _value with | SynExpr.Quote(_, _, _, _field3, _) -> _field3 | _ -> invalidOp "Invalid ISynExprQuote wrapper."
        member _.Range = match _value with | SynExpr.Quote(_, _, _, _, _field4) -> (span (_field4)) | _ -> invalidOp "Invalid ISynExprQuote wrapper."

type private SynExprConstAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprConst with
        member _.Constant =
            match _value with
            | SynExpr.Const(_field0, _) -> (owningChild<ISynConst> (frame) 13 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprConst wrapper."
        member _.Range = match _value with | SynExpr.Const(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprConst wrapper."

type private SynExprTypedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTyped with
        member _.Expr =
            match _value with
            | SynExpr.Typed(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprTyped wrapper."
        member _.TargetType =
            match _value with
            | SynExpr.Typed(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprTyped wrapper."
        member _.Range = match _value with | SynExpr.Typed(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprTyped wrapper."

type private SynExprTupleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTuple with
        member _.IsStruct = match _value with | SynExpr.Tuple(_field0, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprTuple wrapper."
        member _.Exprs =
            let mutable occurrence = 0
            match _value with
            | SynExpr.Tuple(_, _field1, _, _) -> (List.map (fun (_item37: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 1, occurrence, (_item37 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field1))
            | _ -> invalidOp "Invalid ISynExprTuple wrapper."
        member _.CommaRanges = match _value with | SynExpr.Tuple(_, _, _field2, _) -> (List.map span (_field2)) | _ -> invalidOp "Invalid ISynExprTuple wrapper."
        member _.Range = match _value with | SynExpr.Tuple(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprTuple wrapper."

type private SynExprAnonRecdAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprAnonRecd with
        member _.IsStruct = match _value with | SynExpr.AnonRecd(_field0, _, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprAnonRecd wrapper."
        member _.CopyInfo =
            let mutable occurrence = 0
            match _value with
            | SynExpr.AnonRecd(_, _field1, _, _, _) -> (Option.map (fun (_item38: (FSharp.Compiler.Syntax.SynExpr * (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option))) -> (let (_item39, _item40) = _item38 in ((let child = frame.Child(18, 1, occurrence, (_item39 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr), (let (_item41, _item42) = _item40 in ((span (_item41)), (Option.map position (_item42))))))) (_field1))
            | _ -> invalidOp "Invalid ISynExprAnonRecd wrapper."
        member _.RecordFields =
            let mutable occurrence = 0
            match _value with
            | SynExpr.AnonRecd(_, _, _field2, _, _) -> (List.map (fun (_item43: FSharp.Compiler.Syntax.SynExprAnonRecordFieldOrSpread) -> (let child = frame.Child(20, 2, occurrence, (_item43 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExprAnonRecordFieldOrSpread)) (_field2))
            | _ -> invalidOp "Invalid ISynExprAnonRecd wrapper."
        member _.Range = match _value with | SynExpr.AnonRecd(_, _, _, _field3, _) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprAnonRecd wrapper."
        member _.OpeningBraceRange =
            match _value with | SynExpr.AnonRecd(_, _, _, _, _field4) -> (span (_field4.OpeningBraceRange)) | _ -> invalidOp "Invalid ISynExprAnonRecd wrapper."

type private SynExprArrayOrListAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprArrayOrList with
        member _.IsArray = match _value with | SynExpr.ArrayOrList(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprArrayOrList wrapper."
        member _.Exprs =
            let mutable occurrence = 0
            match _value with
            | SynExpr.ArrayOrList(_, _field1, _) -> (List.map (fun (_item44: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 1, occurrence, (_item44 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field1))
            | _ -> invalidOp "Invalid ISynExprArrayOrList wrapper."
        member _.Range = match _value with | SynExpr.ArrayOrList(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprArrayOrList wrapper."

type private SynExprRecordAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprRecord with
        member _.BaseInfo =
            let mutable occurrence = 0
            match _value with
            | SynExpr.Record(_field0, _, _, _) -> (Option.map (fun (_item45: (FSharp.Compiler.Syntax.SynType * FSharp.Compiler.Syntax.SynExpr * FSharp.Compiler.Text.Range * ((FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option)) option * FSharp.Compiler.Text.Range)) -> (let (_item46, _item47, _item48, _item49, _item50) = _item45 in ((let child = frame.Child(49, 0, occurrence, (_item46 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType), (let child = frame.Child(18, 0, occurrence, (_item47 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr), (span (_item48)), (Option.map (fun (_item51: (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option)) -> (let (_item52, _item53) = _item51 in ((span (_item52)), (Option.map position (_item53))))) (_item49)), (span (_item50))))) (_field0))
            | _ -> invalidOp "Invalid ISynExprRecord wrapper."
        member _.CopyInfo =
            let mutable occurrence = 0
            match _value with
            | SynExpr.Record(_, _field1, _, _) -> (Option.map (fun (_item54: (FSharp.Compiler.Syntax.SynExpr * (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option))) -> (let (_item55, _item56) = _item54 in ((let child = frame.Child(18, 1, occurrence, (_item55 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr), (let (_item57, _item58) = _item56 in ((span (_item57)), (Option.map position (_item58))))))) (_field1))
            | _ -> invalidOp "Invalid ISynExprRecord wrapper."
        member _.RecordFields =
            let mutable occurrence = 0
            match _value with
            | SynExpr.Record(_, _, _field2, _) -> (List.map (fun (_item59: FSharp.Compiler.Syntax.SynExprRecordFieldOrSpread) -> (let child = frame.Child(22, 2, occurrence, (_item59 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExprRecordFieldOrSpread)) (_field2))
            | _ -> invalidOp "Invalid ISynExprRecord wrapper."
        member _.Range = match _value with | SynExpr.Record(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprRecord wrapper."

type private SynExprNewAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprNew with
        member _.IsProtected = match _value with | SynExpr.New(_field0, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprNew wrapper."
        member _.TargetType =
            match _value with
            | SynExpr.New(_, _field1, _, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprNew wrapper."
        member _.Expr =
            match _value with
            | SynExpr.New(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprNew wrapper."
        member _.Range = match _value with | SynExpr.New(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprNew wrapper."

type private SynExprObjExprAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprObjExpr with
        member _.ObjType =
            match _value with
            | SynExpr.ObjExpr(_field0, _, _, _, _, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."
        member _.ArgOptions =
            let mutable occurrence = 0
            match _value with
            | SynExpr.ObjExpr(_, _field1, _, _, _, _, _, _) -> (Option.map (fun (_item60: (FSharp.Compiler.Syntax.SynExpr * (FSharp.Compiler.Syntax.Ident) option)) -> (let (_item61, _item62) = _item60 in ((let child = frame.Child(18, 1, occurrence, (_item61 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr), (Option.map token (_item62))))) (_field1))
            | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."
        member _.WithKeyword =
            match _value with | SynExpr.ObjExpr(_, _, _field2, _, _, _, _, _) -> (Option.map span (_field2)) | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."
        member _.Bindings =
            let mutable occurrence = 0
            match _value with
            | SynExpr.ObjExpr(_, _, _, _field3, _, _, _, _) -> (List.map (fun (_item63: FSharp.Compiler.Syntax.SynBinding) -> (let child = frame.Child(10, 3, occurrence, (_item63 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBinding)) (_field3))
            | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynExpr.ObjExpr(_, _, _, _, _field4, _, _, _) -> (List.map (fun (_item64: FSharp.Compiler.Syntax.SynMemberDefn) -> (let child = frame.Child(32, 4, occurrence, (_item64 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberDefn)) (_field4))
            | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."
        member _.ExtraImpls =
            let mutable occurrence = 0
            match _value with
            | SynExpr.ObjExpr(_, _, _, _, _, _field5, _, _) -> (List.map (fun (_item65: FSharp.Compiler.Syntax.SynInterfaceImpl) -> (let child = frame.Child(26, 5, occurrence, (_item65 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynInterfaceImpl)) (_field5))
            | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."
        member _.NewExprRange =
            match _value with | SynExpr.ObjExpr(_, _, _, _, _, _, _field6, _) -> (span (_field6)) | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."
        member _.Range =
            match _value with | SynExpr.ObjExpr(_, _, _, _, _, _, _, _field7) -> (span (_field7)) | _ -> invalidOp "Invalid ISynExprObjExpr wrapper."

type private SynExprWhileAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprWhile with
        member _.WhileExpr =
            match _value with
            | SynExpr.While(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprWhile wrapper."
        member _.DoExpr =
            match _value with
            | SynExpr.While(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprWhile wrapper."
        member _.Range = match _value with | SynExpr.While(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprWhile wrapper."

type private SynExprForAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprFor with
        member _.Ident = match _value with | SynExpr.For(_, _, _field2, _, _, _, _, _, _) -> (token (_field2)) | _ -> invalidOp "Invalid ISynExprFor wrapper."
        member _.EqualsRange =
            match _value with | SynExpr.For(_, _, _, _field3, _, _, _, _, _) -> (Option.map span (_field3)) | _ -> invalidOp "Invalid ISynExprFor wrapper."
        member _.IdentBody =
            match _value with
            | SynExpr.For(_, _, _, _, _field4, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 4 0 (_field4 :> obj))
            | _ -> invalidOp "Invalid ISynExprFor wrapper."
        member _.Direction = match _value with | SynExpr.For(_, _, _, _, _, _field5, _, _, _) -> _field5 | _ -> invalidOp "Invalid ISynExprFor wrapper."
        member _.ToBody =
            match _value with
            | SynExpr.For(_, _, _, _, _, _, _field6, _, _) -> (owningChild<ISynExpr> (frame) 18 6 0 (_field6 :> obj))
            | _ -> invalidOp "Invalid ISynExprFor wrapper."
        member _.DoBody =
            match _value with
            | SynExpr.For(_, _, _, _, _, _, _, _field7, _) -> (owningChild<ISynExpr> (frame) 18 7 0 (_field7 :> obj))
            | _ -> invalidOp "Invalid ISynExprFor wrapper."
        member _.Range = match _value with | SynExpr.For(_, _, _, _, _, _, _, _, _field8) -> (span (_field8)) | _ -> invalidOp "Invalid ISynExprFor wrapper."

type private SynExprForEachAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprForEach with
        member _.IsFromSource = match _value with | SynExpr.ForEach(_, _, _, _field3, _, _, _, _) -> _field3 | _ -> invalidOp "Invalid ISynExprForEach wrapper."
        member _.Pat =
            match _value with
            | SynExpr.ForEach(_, _, _, _, _field4, _, _, _) -> (owningChild<ISynPat> (frame) 40 4 0 (_field4 :> obj))
            | _ -> invalidOp "Invalid ISynExprForEach wrapper."
        member _.EnumExpr =
            match _value with
            | SynExpr.ForEach(_, _, _, _, _, _field5, _, _) -> (owningChild<ISynExpr> (frame) 18 5 0 (_field5 :> obj))
            | _ -> invalidOp "Invalid ISynExprForEach wrapper."
        member _.BodyExpr =
            match _value with
            | SynExpr.ForEach(_, _, _, _, _, _, _field6, _) -> (owningChild<ISynExpr> (frame) 18 6 0 (_field6 :> obj))
            | _ -> invalidOp "Invalid ISynExprForEach wrapper."
        member _.Range =
            match _value with | SynExpr.ForEach(_, _, _, _, _, _, _, _field7) -> (span (_field7)) | _ -> invalidOp "Invalid ISynExprForEach wrapper."

type private SynExprArrayOrListComputedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprArrayOrListComputed with
        member _.IsArray =
            match _value with | SynExpr.ArrayOrListComputed(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprArrayOrListComputed wrapper."
        member _.Expr =
            match _value with
            | SynExpr.ArrayOrListComputed(_, _field1, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprArrayOrListComputed wrapper."
        member _.Range =
            match _value with | SynExpr.ArrayOrListComputed(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprArrayOrListComputed wrapper."

type private SynExprIndexRangeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprIndexRange with
        member _.Expr1 =
            let mutable occurrence = 0
            match _value with
            | SynExpr.IndexRange(_field0, _, _, _, _, _) -> (Option.map (fun (_item66: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 0, occurrence, (_item66 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field0))
            | _ -> invalidOp "Invalid ISynExprIndexRange wrapper."
        member _.Opm = match _value with | SynExpr.IndexRange(_, _field1, _, _, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprIndexRange wrapper."
        member _.Expr2 =
            let mutable occurrence = 0
            match _value with
            | SynExpr.IndexRange(_, _, _field2, _, _, _) -> (Option.map (fun (_item67: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 2, occurrence, (_item67 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field2))
            | _ -> invalidOp "Invalid ISynExprIndexRange wrapper."
        member _.Range1 =
            match _value with | SynExpr.IndexRange(_, _, _, _field3, _, _) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprIndexRange wrapper."
        member _.Range2 =
            match _value with | SynExpr.IndexRange(_, _, _, _, _field4, _) -> (span (_field4)) | _ -> invalidOp "Invalid ISynExprIndexRange wrapper."
        member _.Range =
            match _value with | SynExpr.IndexRange(_, _, _, _, _, _field5) -> (span (_field5)) | _ -> invalidOp "Invalid ISynExprIndexRange wrapper."

type private SynExprIndexFromEndAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprIndexFromEnd with
        member _.Expr =
            match _value with
            | SynExpr.IndexFromEnd(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprIndexFromEnd wrapper."
        member _.Range = match _value with | SynExpr.IndexFromEnd(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprIndexFromEnd wrapper."

type private SynExprComputationExprAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprComputationExpr with
        member _.HasSeqBuilder =
            match _value with | SynExpr.ComputationExpr(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprComputationExpr wrapper."
        member _.Expr =
            match _value with
            | SynExpr.ComputationExpr(_, _field1, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprComputationExpr wrapper."
        member _.Range =
            match _value with | SynExpr.ComputationExpr(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprComputationExpr wrapper."

type private SynExprLambdaAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLambda with
        member _.FromMethod = match _value with | SynExpr.Lambda(_field0, _, _, _, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprLambda wrapper."
        member _.InLambdaSeq = match _value with | SynExpr.Lambda(_, _field1, _, _, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynExprLambda wrapper."
        member _.Args =
            match _value with
            | SynExpr.Lambda(_, _, _field2, _, _, _, _) -> (owningChild<ISynSimplePats> (frame) 43 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprLambda wrapper."
        member _.Body =
            match _value with
            | SynExpr.Lambda(_, _, _, _field3, _, _, _) -> (owningChild<ISynExpr> (frame) 18 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynExprLambda wrapper."
        member _.Range = match _value with | SynExpr.Lambda(_, _, _, _, _, _field5, _) -> (span (_field5)) | _ -> invalidOp "Invalid ISynExprLambda wrapper."
        member _.ArrowRange =
            match _value with
            | SynExpr.Lambda(_, _, _, _, _, _, _field6) -> (Option.map span (_field6.ArrowRange))
            | _ -> invalidOp "Invalid ISynExprLambda wrapper."

type private SynExprMatchLambdaAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprMatchLambda with
        member _.IsExnMatch = match _value with | SynExpr.MatchLambda(_field0, _, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprMatchLambda wrapper."
        member _.KeywordRange =
            match _value with | SynExpr.MatchLambda(_, _field1, _, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprMatchLambda wrapper."
        member _.MatchClauses =
            let mutable occurrence = 0
            match _value with
            | SynExpr.MatchLambda(_, _, _field2, _, _) -> (List.map (fun (_item68: FSharp.Compiler.Syntax.SynMatchClause) -> (let child = frame.Child(30, 2, occurrence, (_item68 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMatchClause)) (_field2))
            | _ -> invalidOp "Invalid ISynExprMatchLambda wrapper."
        member _.Range = match _value with | SynExpr.MatchLambda(_, _, _, _, _field4) -> (span (_field4)) | _ -> invalidOp "Invalid ISynExprMatchLambda wrapper."

type private SynExprMatchAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprMatch with
        member _.Expr =
            match _value with
            | SynExpr.Match(_, _field1, _, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprMatch wrapper."
        member _.Clauses =
            let mutable occurrence = 0
            match _value with
            | SynExpr.Match(_, _, _field2, _, _) -> (List.map (fun (_item69: FSharp.Compiler.Syntax.SynMatchClause) -> (let child = frame.Child(30, 2, occurrence, (_item69 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMatchClause)) (_field2))
            | _ -> invalidOp "Invalid ISynExprMatch wrapper."
        member _.Range = match _value with | SynExpr.Match(_, _, _, _field3, _) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprMatch wrapper."
        member _.MatchKeyword =
            match _value with | SynExpr.Match(_, _, _, _, _field4) -> (span (_field4.MatchKeyword)) | _ -> invalidOp "Invalid ISynExprMatch wrapper."
        member _.WithKeyword =
            match _value with | SynExpr.Match(_, _, _, _, _field4) -> (span (_field4.WithKeyword)) | _ -> invalidOp "Invalid ISynExprMatch wrapper."

type private SynExprDoAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDo with
        member _.Expr =
            match _value with | SynExpr.Do(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj)) | _ -> invalidOp "Invalid ISynExprDo wrapper."
        member _.Range = match _value with | SynExpr.Do(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprDo wrapper."

type private SynExprAssertAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprAssert with
        member _.Expr =
            match _value with
            | SynExpr.Assert(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprAssert wrapper."
        member _.Range = match _value with | SynExpr.Assert(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprAssert wrapper."

type private SynExprAppAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprApp with
        member _.Flag =
            match _value with
            | SynExpr.App(_field0, _, _, _, _) -> (match _field0 with | FSharp.Compiler.Syntax.ExprAtomicFlag.Atomic -> FSharp.Analyzers.ExprAtomicFlag.Atomic | FSharp.Compiler.Syntax.ExprAtomicFlag.NonAtomic -> FSharp.Analyzers.ExprAtomicFlag.NonAtomic | _ -> invalidOp "Unknown FCS enum _value.")
            | _ -> invalidOp "Invalid ISynExprApp wrapper."
        member _.IsInfix = match _value with | SynExpr.App(_, _field1, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynExprApp wrapper."
        member _.FuncExpr =
            match _value with
            | SynExpr.App(_, _, _field2, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprApp wrapper."
        member _.ArgExpr =
            match _value with
            | SynExpr.App(_, _, _, _field3, _) -> (owningChild<ISynExpr> (frame) 18 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynExprApp wrapper."
        member _.Range = match _value with | SynExpr.App(_, _, _, _, _field4) -> (span (_field4)) | _ -> invalidOp "Invalid ISynExprApp wrapper."

type private SynExprTypeAppAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTypeApp with
        member _.Expr =
            match _value with
            | SynExpr.TypeApp(_field0, _, _, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprTypeApp wrapper."
        member _.LessRange =
            match _value with | SynExpr.TypeApp(_, _field1, _, _, _, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprTypeApp wrapper."
        member _.TypeArgs =
            let mutable occurrence = 0
            match _value with
            | SynExpr.TypeApp(_, _, _field2, _, _, _, _) -> (List.map (fun (_item70: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 2, occurrence, (_item70 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field2))
            | _ -> invalidOp "Invalid ISynExprTypeApp wrapper."
        member _.CommaRanges =
            match _value with | SynExpr.TypeApp(_, _, _, _field3, _, _, _) -> (List.map span (_field3)) | _ -> invalidOp "Invalid ISynExprTypeApp wrapper."
        member _.GreaterRange =
            match _value with | SynExpr.TypeApp(_, _, _, _, _field4, _, _) -> (Option.map span (_field4)) | _ -> invalidOp "Invalid ISynExprTypeApp wrapper."
        member _.TypeArgsRange =
            match _value with | SynExpr.TypeApp(_, _, _, _, _, _field5, _) -> (span (_field5)) | _ -> invalidOp "Invalid ISynExprTypeApp wrapper."
        member _.Range = match _value with | SynExpr.TypeApp(_, _, _, _, _, _, _field6) -> (span (_field6)) | _ -> invalidOp "Invalid ISynExprTypeApp wrapper."

type private SynExprTryWithAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTryWith with
        member _.TryExpr =
            match _value with
            | SynExpr.TryWith(_field0, _, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprTryWith wrapper."
        member _.WithCases =
            let mutable occurrence = 0
            match _value with
            | SynExpr.TryWith(_, _field1, _, _, _, _) -> (List.map (fun (_item71: FSharp.Compiler.Syntax.SynMatchClause) -> (let child = frame.Child(30, 1, occurrence, (_item71 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMatchClause)) (_field1))
            | _ -> invalidOp "Invalid ISynExprTryWith wrapper."
        member _.Range = match _value with | SynExpr.TryWith(_, _, _field2, _, _, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprTryWith wrapper."
        member _.TryKeyword =
            match _value with | SynExpr.TryWith(_, _, _, _, _, _field5) -> (span (_field5.TryKeyword)) | _ -> invalidOp "Invalid ISynExprTryWith wrapper."
        member _.TryToWithRange =
            match _value with | SynExpr.TryWith(_, _, _, _, _, _field5) -> (span (_field5.TryToWithRange)) | _ -> invalidOp "Invalid ISynExprTryWith wrapper."
        member _.WithKeyword =
            match _value with | SynExpr.TryWith(_, _, _, _, _, _field5) -> (span (_field5.WithKeyword)) | _ -> invalidOp "Invalid ISynExprTryWith wrapper."
        member _.WithToEndRange =
            match _value with | SynExpr.TryWith(_, _, _, _, _, _field5) -> (span (_field5.WithToEndRange)) | _ -> invalidOp "Invalid ISynExprTryWith wrapper."

type private SynExprTryFinallyAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTryFinally with
        member _.TryExpr =
            match _value with
            | SynExpr.TryFinally(_field0, _, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprTryFinally wrapper."
        member _.FinallyExpr =
            match _value with
            | SynExpr.TryFinally(_, _field1, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprTryFinally wrapper."
        member _.Range =
            match _value with | SynExpr.TryFinally(_, _, _field2, _, _, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprTryFinally wrapper."
        member _.TryKeyword =
            match _value with | SynExpr.TryFinally(_, _, _, _, _, _field5) -> (span (_field5.TryKeyword)) | _ -> invalidOp "Invalid ISynExprTryFinally wrapper."
        member _.FinallyKeyword =
            match _value with
            | SynExpr.TryFinally(_, _, _, _, _, _field5) -> (span (_field5.FinallyKeyword))
            | _ -> invalidOp "Invalid ISynExprTryFinally wrapper."

type private SynExprLazyAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLazy with
        member _.Expr =
            match _value with
            | SynExpr.Lazy(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprLazy wrapper."
        member _.Range = match _value with | SynExpr.Lazy(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprLazy wrapper."

type private SynExprSequentialAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprSequential with
        member _.IsTrueSeq = match _value with | SynExpr.Sequential(_, _field1, _, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynExprSequential wrapper."
        member _.Expr1 =
            match _value with
            | SynExpr.Sequential(_, _, _field2, _, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprSequential wrapper."
        member _.Expr2 =
            match _value with
            | SynExpr.Sequential(_, _, _, _field3, _, _) -> (owningChild<ISynExpr> (frame) 18 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynExprSequential wrapper."
        member _.Range =
            match _value with | SynExpr.Sequential(_, _, _, _, _field4, _) -> (span (_field4)) | _ -> invalidOp "Invalid ISynExprSequential wrapper."
        member _.SeparatorRange =
            match _value with
            | SynExpr.Sequential(_, _, _, _, _, _field5) -> (Option.map span (_field5.SeparatorRange))
            | _ -> invalidOp "Invalid ISynExprSequential wrapper."

type private SynExprIfThenElseAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprIfThenElse with
        member _.IfExpr =
            match _value with
            | SynExpr.IfThenElse(_field0, _, _, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.ThenExpr =
            match _value with
            | SynExpr.IfThenElse(_, _field1, _, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.ElseExpr =
            let mutable occurrence = 0
            match _value with
            | SynExpr.IfThenElse(_, _, _field2, _, _, _, _) -> (Option.map (fun (_item72: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 2, occurrence, (_item72 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field2))
            | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.IsFromErrorRecovery =
            match _value with | SynExpr.IfThenElse(_, _, _, _, _field4, _, _) -> _field4 | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.Range =
            match _value with | SynExpr.IfThenElse(_, _, _, _, _, _field5, _) -> (span (_field5)) | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.IfKeyword =
            match _value with
            | SynExpr.IfThenElse(_, _, _, _, _, _, _field6) -> (span (_field6.IfKeyword))
            | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.IsElif =
            match _value with | SynExpr.IfThenElse(_, _, _, _, _, _, _field6) -> _field6.IsElif | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.ThenKeyword =
            match _value with
            | SynExpr.IfThenElse(_, _, _, _, _, _, _field6) -> (span (_field6.ThenKeyword))
            | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.ElseKeyword =
            match _value with
            | SynExpr.IfThenElse(_, _, _, _, _, _, _field6) -> (Option.map span (_field6.ElseKeyword))
            | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."
        member _.IfToThenRange =
            match _value with
            | SynExpr.IfThenElse(_, _, _, _, _, _, _field6) -> (span (_field6.IfToThenRange))
            | _ -> invalidOp "Invalid ISynExprIfThenElse wrapper."

type private SynExprTyparAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTypar with
        member _.Typar =
            match _value with
            | SynExpr.Typar(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprTypar wrapper."
        member _.Range = match _value with | SynExpr.Typar(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprTypar wrapper."

type private SynExprIdentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprIdent with
        member _.Ident = match _value with | SynExpr.Ident(_field0) -> (token (_field0)) | _ -> invalidOp "Invalid ISynExprIdent wrapper."

type private SynExprLongIdentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLongIdent with
        member _.IsOptional = match _value with | SynExpr.LongIdent(_field0, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprLongIdent wrapper."
        member _.LongDotId =
            match _value with | SynExpr.LongIdent(_, _field1, _, _) -> (longIdentifier (_field1)) | _ -> invalidOp "Invalid ISynExprLongIdent wrapper."
        member _.Range = match _value with | SynExpr.LongIdent(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprLongIdent wrapper."

type private SynExprLongIdentSetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLongIdentSet with
        member _.LongDotId =
            match _value with | SynExpr.LongIdentSet(_field0, _, _) -> (longIdentifier (_field0)) | _ -> invalidOp "Invalid ISynExprLongIdentSet wrapper."
        member _.Expr =
            match _value with
            | SynExpr.LongIdentSet(_, _field1, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprLongIdentSet wrapper."
        member _.Range = match _value with | SynExpr.LongIdentSet(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprLongIdentSet wrapper."

type private SynExprDotGetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDotGet with
        member _.Expr =
            match _value with
            | SynExpr.DotGet(_field0, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotGet wrapper."
        member _.RangeOfDot = match _value with | SynExpr.DotGet(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprDotGet wrapper."
        member _.LongDotId =
            match _value with | SynExpr.DotGet(_, _, _field2, _) -> (longIdentifier (_field2)) | _ -> invalidOp "Invalid ISynExprDotGet wrapper."
        member _.Range = match _value with | SynExpr.DotGet(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprDotGet wrapper."

type private SynExprDotLambdaAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDotLambda with
        member _.Expr =
            match _value with
            | SynExpr.DotLambda(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotLambda wrapper."
        member _.Range = match _value with | SynExpr.DotLambda(_, _field1, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprDotLambda wrapper."
        member _.UnderscoreRange =
            match _value with | SynExpr.DotLambda(_, _, _field2) -> (span (_field2.UnderscoreRange)) | _ -> invalidOp "Invalid ISynExprDotLambda wrapper."
        member _.DotRange =
            match _value with | SynExpr.DotLambda(_, _, _field2) -> (span (_field2.DotRange)) | _ -> invalidOp "Invalid ISynExprDotLambda wrapper."

type private SynExprDotSetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDotSet with
        member _.TargetExpr =
            match _value with
            | SynExpr.DotSet(_field0, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotSet wrapper."
        member _.LongDotId =
            match _value with | SynExpr.DotSet(_, _field1, _, _) -> (longIdentifier (_field1)) | _ -> invalidOp "Invalid ISynExprDotSet wrapper."
        member _.RhsExpr =
            match _value with
            | SynExpr.DotSet(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotSet wrapper."
        member _.Range = match _value with | SynExpr.DotSet(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprDotSet wrapper."

type private SynExprSetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprSet with
        member _.TargetExpr =
            match _value with
            | SynExpr.Set(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprSet wrapper."
        member _.RhsExpr =
            match _value with
            | SynExpr.Set(_, _field1, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprSet wrapper."
        member _.Range = match _value with | SynExpr.Set(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprSet wrapper."

type private SynExprDotIndexedGetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDotIndexedGet with
        member _.ObjectExpr =
            match _value with
            | SynExpr.DotIndexedGet(_field0, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotIndexedGet wrapper."
        member _.IndexArgs =
            match _value with
            | SynExpr.DotIndexedGet(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotIndexedGet wrapper."
        member _.DotRange =
            match _value with | SynExpr.DotIndexedGet(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprDotIndexedGet wrapper."
        member _.Range =
            match _value with | SynExpr.DotIndexedGet(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprDotIndexedGet wrapper."

type private SynExprDotIndexedSetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDotIndexedSet with
        member _.ObjectExpr =
            match _value with
            | SynExpr.DotIndexedSet(_field0, _, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotIndexedSet wrapper."
        member _.IndexArgs =
            match _value with
            | SynExpr.DotIndexedSet(_, _field1, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotIndexedSet wrapper."
        member _.ValueExpr =
            match _value with
            | SynExpr.DotIndexedSet(_, _, _field2, _, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotIndexedSet wrapper."
        member _.LeftOfSetRange =
            match _value with | SynExpr.DotIndexedSet(_, _, _, _field3, _, _) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprDotIndexedSet wrapper."
        member _.DotRange =
            match _value with | SynExpr.DotIndexedSet(_, _, _, _, _field4, _) -> (span (_field4)) | _ -> invalidOp "Invalid ISynExprDotIndexedSet wrapper."
        member _.Range =
            match _value with | SynExpr.DotIndexedSet(_, _, _, _, _, _field5) -> (span (_field5)) | _ -> invalidOp "Invalid ISynExprDotIndexedSet wrapper."

type private SynExprNamedIndexedPropertySetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprNamedIndexedPropertySet with
        member _.LongDotId =
            match _value with
            | SynExpr.NamedIndexedPropertySet(_field0, _, _, _) -> (longIdentifier (_field0))
            | _ -> invalidOp "Invalid ISynExprNamedIndexedPropertySet wrapper."
        member _.Expr1 =
            match _value with
            | SynExpr.NamedIndexedPropertySet(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprNamedIndexedPropertySet wrapper."
        member _.Expr2 =
            match _value with
            | SynExpr.NamedIndexedPropertySet(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprNamedIndexedPropertySet wrapper."
        member _.Range =
            match _value with
            | SynExpr.NamedIndexedPropertySet(_, _, _, _field3) -> (span (_field3))
            | _ -> invalidOp "Invalid ISynExprNamedIndexedPropertySet wrapper."

type private SynExprDotNamedIndexedPropertySetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDotNamedIndexedPropertySet with
        member _.TargetExpr =
            match _value with
            | SynExpr.DotNamedIndexedPropertySet(_field0, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotNamedIndexedPropertySet wrapper."
        member _.LongDotId =
            match _value with
            | SynExpr.DotNamedIndexedPropertySet(_, _field1, _, _, _) -> (longIdentifier (_field1))
            | _ -> invalidOp "Invalid ISynExprDotNamedIndexedPropertySet wrapper."
        member _.ArgExpr =
            match _value with
            | SynExpr.DotNamedIndexedPropertySet(_, _, _field2, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotNamedIndexedPropertySet wrapper."
        member _.RhsExpr =
            match _value with
            | SynExpr.DotNamedIndexedPropertySet(_, _, _, _field3, _) -> (owningChild<ISynExpr> (frame) 18 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynExprDotNamedIndexedPropertySet wrapper."
        member _.Range =
            match _value with
            | SynExpr.DotNamedIndexedPropertySet(_, _, _, _, _field4) -> (span (_field4))
            | _ -> invalidOp "Invalid ISynExprDotNamedIndexedPropertySet wrapper."

type private SynExprTypeTestAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTypeTest with
        member _.Expr =
            match _value with
            | SynExpr.TypeTest(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprTypeTest wrapper."
        member _.TargetType =
            match _value with
            | SynExpr.TypeTest(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprTypeTest wrapper."
        member _.Range = match _value with | SynExpr.TypeTest(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprTypeTest wrapper."

type private SynExprUpcastAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprUpcast with
        member _.Expr =
            match _value with
            | SynExpr.Upcast(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprUpcast wrapper."
        member _.TargetType =
            match _value with
            | SynExpr.Upcast(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprUpcast wrapper."
        member _.Range = match _value with | SynExpr.Upcast(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprUpcast wrapper."

type private SynExprDowncastAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDowncast with
        member _.Expr =
            match _value with
            | SynExpr.Downcast(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDowncast wrapper."
        member _.TargetType =
            match _value with
            | SynExpr.Downcast(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprDowncast wrapper."
        member _.Range = match _value with | SynExpr.Downcast(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprDowncast wrapper."

type private SynExprInferredUpcastAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprInferredUpcast with
        member _.Expr =
            match _value with
            | SynExpr.InferredUpcast(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprInferredUpcast wrapper."
        member _.Range = match _value with | SynExpr.InferredUpcast(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprInferredUpcast wrapper."

type private SynExprInferredDowncastAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprInferredDowncast with
        member _.Expr =
            match _value with
            | SynExpr.InferredDowncast(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprInferredDowncast wrapper."
        member _.Range =
            match _value with | SynExpr.InferredDowncast(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprInferredDowncast wrapper."

type private SynExprNullAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprNull with
        member _.Range = match _value with | SynExpr.Null(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynExprNull wrapper."

type private SynExprAddressOfAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprAddressOf with
        member _.IsByref = match _value with | SynExpr.AddressOf(_field0, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynExprAddressOf wrapper."
        member _.Expr =
            match _value with
            | SynExpr.AddressOf(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprAddressOf wrapper."
        member _.OpRange = match _value with | SynExpr.AddressOf(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprAddressOf wrapper."
        member _.Range = match _value with | SynExpr.AddressOf(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprAddressOf wrapper."

type private SynExprTraitCallAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprTraitCall with
        member _.SupportTys =
            match _value with
            | SynExpr.TraitCall(_field0, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprTraitCall wrapper."
        member _.TraitSig =
            match _value with
            | SynExpr.TraitCall(_, _field1, _, _) -> (owningChild<ISynMemberSig> (frame) 34 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprTraitCall wrapper."
        member _.ArgExpr =
            match _value with
            | SynExpr.TraitCall(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprTraitCall wrapper."
        member _.Range = match _value with | SynExpr.TraitCall(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprTraitCall wrapper."

type private SynExprJoinInAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprJoinIn with
        member _.LhsExpr =
            match _value with
            | SynExpr.JoinIn(_field0, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprJoinIn wrapper."
        member _.LhsRange = match _value with | SynExpr.JoinIn(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprJoinIn wrapper."
        member _.RhsExpr =
            match _value with
            | SynExpr.JoinIn(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprJoinIn wrapper."
        member _.Range = match _value with | SynExpr.JoinIn(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprJoinIn wrapper."

type private SynExprImplicitZeroAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprImplicitZero with
        member _.Range = match _value with | SynExpr.ImplicitZero(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynExprImplicitZero wrapper."

type private SynExprSequentialOrImplicitYieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprSequentialOrImplicitYield with
        member _.Expr1 =
            match _value with
            | SynExpr.SequentialOrImplicitYield(_, _field1, _, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprSequentialOrImplicitYield wrapper."
        member _.Expr2 =
            match _value with
            | SynExpr.SequentialOrImplicitYield(_, _, _field2, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprSequentialOrImplicitYield wrapper."
        member _.IfNotStmt =
            match _value with
            | SynExpr.SequentialOrImplicitYield(_, _, _, _field3, _) -> (owningChild<ISynExpr> (frame) 18 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynExprSequentialOrImplicitYield wrapper."
        member _.Range =
            match _value with
            | SynExpr.SequentialOrImplicitYield(_, _, _, _, _field4) -> (span (_field4))
            | _ -> invalidOp "Invalid ISynExprSequentialOrImplicitYield wrapper."

type private SynExprYieldOrReturnAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprYieldOrReturn with
        member _.Flags =
            match _value with
            | SynExpr.YieldOrReturn(_field0, _, _, _) -> (let (_item73, _item74) = _field0 in (_item73, _item74))
            | _ -> invalidOp "Invalid ISynExprYieldOrReturn wrapper."
        member _.Expr =
            match _value with
            | SynExpr.YieldOrReturn(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprYieldOrReturn wrapper."
        member _.Range =
            match _value with | SynExpr.YieldOrReturn(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprYieldOrReturn wrapper."
        member _.YieldOrReturnKeyword =
            match _value with
            | SynExpr.YieldOrReturn(_, _, _, _field3) -> (span (_field3.YieldOrReturnKeyword))
            | _ -> invalidOp "Invalid ISynExprYieldOrReturn wrapper."

type private SynExprYieldOrReturnFromAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprYieldOrReturnFrom with
        member _.Flags =
            match _value with
            | SynExpr.YieldOrReturnFrom(_field0, _, _, _) -> (let (_item75, _item76) = _field0 in (_item75, _item76))
            | _ -> invalidOp "Invalid ISynExprYieldOrReturnFrom wrapper."
        member _.Expr =
            match _value with
            | SynExpr.YieldOrReturnFrom(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprYieldOrReturnFrom wrapper."
        member _.Range =
            match _value with | SynExpr.YieldOrReturnFrom(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprYieldOrReturnFrom wrapper."
        member _.YieldOrReturnFromKeyword =
            match _value with
            | SynExpr.YieldOrReturnFrom(_, _, _, _field3) -> (span (_field3.YieldOrReturnFromKeyword))
            | _ -> invalidOp "Invalid ISynExprYieldOrReturnFrom wrapper."

type private SynExprLetOrUseAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLetOrUse with
        member _.Item =
            match _value with
            | SynExpr.LetOrUse(_field0) -> (owningChild<ISynLetOrUse> (frame) 29 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprLetOrUse wrapper."

type private SynExprMatchBangAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprMatchBang with
        member _.Expr =
            match _value with
            | SynExpr.MatchBang(_, _field1, _, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprMatchBang wrapper."
        member _.Clauses =
            let mutable occurrence = 0
            match _value with
            | SynExpr.MatchBang(_, _, _field2, _, _) -> (List.map (fun (_item77: FSharp.Compiler.Syntax.SynMatchClause) -> (let child = frame.Child(30, 2, occurrence, (_item77 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMatchClause)) (_field2))
            | _ -> invalidOp "Invalid ISynExprMatchBang wrapper."
        member _.Range = match _value with | SynExpr.MatchBang(_, _, _, _field3, _) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprMatchBang wrapper."
        member _.MatchBangKeyword =
            match _value with
            | SynExpr.MatchBang(_, _, _, _, _field4) -> (span (_field4.MatchBangKeyword))
            | _ -> invalidOp "Invalid ISynExprMatchBang wrapper."
        member _.WithKeyword =
            match _value with | SynExpr.MatchBang(_, _, _, _, _field4) -> (span (_field4.WithKeyword)) | _ -> invalidOp "Invalid ISynExprMatchBang wrapper."

type private SynExprDoBangAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDoBang with
        member _.Expr =
            match _value with
            | SynExpr.DoBang(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDoBang wrapper."
        member _.Range = match _value with | SynExpr.DoBang(_, _field1, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprDoBang wrapper."
        member _.DoBangKeyword =
            match _value with | SynExpr.DoBang(_, _, _field2) -> (span (_field2.DoBangKeyword)) | _ -> invalidOp "Invalid ISynExprDoBang wrapper."

type private SynExprWhileBangAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprWhileBang with
        member _.WhileExpr =
            match _value with
            | SynExpr.WhileBang(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprWhileBang wrapper."
        member _.DoExpr =
            match _value with
            | SynExpr.WhileBang(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprWhileBang wrapper."
        member _.Range = match _value with | SynExpr.WhileBang(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprWhileBang wrapper."

type private SynExprLibraryOnlyILAssemblyAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLibraryOnlyILAssembly with
        member _.TypeArgs =
            let mutable occurrence = 0
            match _value with
            | SynExpr.LibraryOnlyILAssembly(_, _field1, _, _, _) -> (List.map (fun (_item78: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 1, occurrence, (_item78 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field1))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyILAssembly wrapper."
        member _.Args =
            let mutable occurrence = 0
            match _value with
            | SynExpr.LibraryOnlyILAssembly(_, _, _field2, _, _) -> (List.map (fun (_item79: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 2, occurrence, (_item79 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field2))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyILAssembly wrapper."
        member _.RetTy =
            let mutable occurrence = 0
            match _value with
            | SynExpr.LibraryOnlyILAssembly(_, _, _, _field3, _) -> (List.map (fun (_item80: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 3, occurrence, (_item80 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field3))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyILAssembly wrapper."
        member _.Range =
            match _value with
            | SynExpr.LibraryOnlyILAssembly(_, _, _, _, _field4) -> (span (_field4))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyILAssembly wrapper."

type private SynExprLibraryOnlyStaticOptimizationAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLibraryOnlyStaticOptimization with
        member _.Constraints =
            let mutable occurrence = 0
            match _value with
            | SynExpr.LibraryOnlyStaticOptimization(_field0, _, _, _) -> (List.map (fun (_item81: FSharp.Compiler.Syntax.SynStaticOptimizationConstraint) -> (let child = frame.Child(44, 0, occurrence, (_item81 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynStaticOptimizationConstraint)) (_field0))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyStaticOptimization wrapper."
        member _.Expr =
            match _value with
            | SynExpr.LibraryOnlyStaticOptimization(_, _field1, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyStaticOptimization wrapper."
        member _.OptimizedExpr =
            match _value with
            | SynExpr.LibraryOnlyStaticOptimization(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyStaticOptimization wrapper."
        member _.Range =
            match _value with
            | SynExpr.LibraryOnlyStaticOptimization(_, _, _, _field3) -> (span (_field3))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyStaticOptimization wrapper."

type private SynExprLibraryOnlyUnionCaseFieldGetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLibraryOnlyUnionCaseFieldGet with
        member _.Expr =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldGet(_field0, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldGet wrapper."
        member _.LongId =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldGet(_, _field1, _, _) -> (List.map token (_field1))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldGet wrapper."
        member _.FieldNum =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldGet(_, _, _field2, _) -> _field2
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldGet wrapper."
        member _.Range =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldGet(_, _, _, _field3) -> (span (_field3))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldGet wrapper."

type private SynExprLibraryOnlyUnionCaseFieldSetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprLibraryOnlyUnionCaseFieldSet with
        member _.Expr =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldSet(_field0, _, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldSet wrapper."
        member _.LongId =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldSet(_, _field1, _, _, _) -> (List.map token (_field1))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldSet wrapper."
        member _.FieldNum =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldSet(_, _, _field2, _, _) -> _field2
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldSet wrapper."
        member _.RhsExpr =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldSet(_, _, _, _field3, _) -> (owningChild<ISynExpr> (frame) 18 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldSet wrapper."
        member _.Range =
            match _value with
            | SynExpr.LibraryOnlyUnionCaseFieldSet(_, _, _, _, _field4) -> (span (_field4))
            | _ -> invalidOp "Invalid ISynExprLibraryOnlyUnionCaseFieldSet wrapper."

type private SynExprArbitraryAfterErrorAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprArbitraryAfterError with
        member _.DebugStr =
            match _value with | SynExpr.ArbitraryAfterError(_field0, _) -> _field0 | _ -> invalidOp "Invalid ISynExprArbitraryAfterError wrapper."
        member _.Range =
            match _value with | SynExpr.ArbitraryAfterError(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprArbitraryAfterError wrapper."

type private SynExprFromParseErrorAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprFromParseError with
        member _.Expr =
            match _value with
            | SynExpr.FromParseError(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprFromParseError wrapper."
        member _.Range = match _value with | SynExpr.FromParseError(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprFromParseError wrapper."

type private SynExprDiscardAfterMissingQualificationAfterDotAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDiscardAfterMissingQualificationAfterDot with
        member _.Expr =
            match _value with
            | SynExpr.DiscardAfterMissingQualificationAfterDot(_field0, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDiscardAfterMissingQualificationAfterDot wrapper."
        member _.DotRange =
            match _value with
            | SynExpr.DiscardAfterMissingQualificationAfterDot(_, _field1, _) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynExprDiscardAfterMissingQualificationAfterDot wrapper."
        member _.Range =
            match _value with
            | SynExpr.DiscardAfterMissingQualificationAfterDot(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynExprDiscardAfterMissingQualificationAfterDot wrapper."

type private SynExprFixedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprFixed with
        member _.Expr =
            match _value with
            | SynExpr.Fixed(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprFixed wrapper."
        member _.Range = match _value with | SynExpr.Fixed(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprFixed wrapper."

type private SynExprInterpolatedStringAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprInterpolatedString with
        member _.Contents =
            let mutable occurrence = 0
            match _value with
            | SynExpr.InterpolatedString(_field0, _, _) -> (List.map (fun (_item82: FSharp.Compiler.Syntax.SynInterpolatedStringPart) -> (let child = frame.Child(27, 0, occurrence, (_item82 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynInterpolatedStringPart)) (_field0))
            | _ -> invalidOp "Invalid ISynExprInterpolatedString wrapper."
        member _.SynStringKind =
            match _value with
            | SynExpr.InterpolatedString(_, _field1, _) -> (match _field1 with | FSharp.Compiler.Syntax.SynStringKind.Regular -> FSharp.Analyzers.SynStringKind.Regular | FSharp.Compiler.Syntax.SynStringKind.Verbatim -> FSharp.Analyzers.SynStringKind.Verbatim | FSharp.Compiler.Syntax.SynStringKind.TripleQuote -> FSharp.Analyzers.SynStringKind.TripleQuote)
            | _ -> invalidOp "Invalid ISynExprInterpolatedString wrapper."
        member _.Range =
            match _value with | SynExpr.InterpolatedString(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynExprInterpolatedString wrapper."

type private SynExprDynamicAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExpr) =
    inherit SyntaxAdapter(frame)
    interface ISynExprDynamic with
        member _.FuncExpr =
            match _value with
            | SynExpr.Dynamic(_field0, _, _, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprDynamic wrapper."
        member _.Qmark = match _value with | SynExpr.Dynamic(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynExprDynamic wrapper."
        member _.ArgExpr =
            match _value with
            | SynExpr.Dynamic(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynExprDynamic wrapper."
        member _.Range = match _value with | SynExpr.Dynamic(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynExprDynamic wrapper."

type private SynExprAnonRecordFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExprAnonRecordField) =
    inherit SyntaxAdapter(frame)
    interface ISynExprAnonRecordField with
        member _.FieldName = match _value with | SynExprAnonRecordField(_field0, _, _, _) -> (longIdentifier (_field0))
        member _.EqualsRange = match _value with | SynExprAnonRecordField(_, _field1, _, _) -> (Option.map span (_field1))
        member _.Expr = match _value with | SynExprAnonRecordField(_, _, _field2, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
        member _.Range = match _value with | SynExprAnonRecordField(_, _, _, _field3) -> (span (_field3))

type private SynExprAnonRecordFieldOrSpreadFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExprAnonRecordFieldOrSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynExprAnonRecordFieldOrSpreadField with
        member _.Field =
            match _value with
            | SynExprAnonRecordFieldOrSpread.Field(_field0, _) -> (owningChild<ISynExprAnonRecordField> (frame) 19 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprAnonRecordFieldOrSpreadField wrapper."
        member _.BlockSeparator =
            match _value with
            | SynExprAnonRecordFieldOrSpread.Field(_, _field1) -> (Option.map (fun (_item83: (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option)) -> (let (_item84, _item85) = _item83 in ((span (_item84)), (Option.map position (_item85))))) (_field1))
            | _ -> invalidOp "Invalid ISynExprAnonRecordFieldOrSpreadField wrapper."

type private SynExprAnonRecordFieldOrSpreadSpreadAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExprAnonRecordFieldOrSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynExprAnonRecordFieldOrSpreadSpread with
        member _.Spread =
            match _value with
            | SynExprAnonRecordFieldOrSpread.Spread(_field0, _) -> (owningChild<ISynExprSpread> (frame) 23 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprAnonRecordFieldOrSpreadSpread wrapper."
        member _.BlockSeparator =
            match _value with
            | SynExprAnonRecordFieldOrSpread.Spread(_, _field1) -> (Option.map (fun (_item86: (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option)) -> (let (_item87, _item88) = _item86 in ((span (_item87)), (Option.map position (_item88))))) (_field1))
            | _ -> invalidOp "Invalid ISynExprAnonRecordFieldOrSpreadSpread wrapper."

type private SynExprRecordFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExprRecordField) =
    inherit SyntaxAdapter(frame)
    interface ISynExprRecordField with
        member _.FieldName =
            match _value with | SynExprRecordField(_field0, _, _, _) -> (let (_item89, _item90) = _field0 in ((longIdentifier (_item89)), _item90))
        member _.EqualsRange = match _value with | SynExprRecordField(_, _field1, _, _) -> (Option.map span (_field1))
        member _.Expr =
            let mutable occurrence = 0
            match _value with
            | SynExprRecordField(_, _, _field2, _) -> (Option.map (fun (_item91: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 2, occurrence, (_item91 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field2))
        member _.Range = match _value with | SynExprRecordField(_, _, _, _field3) -> (span (_field3))

type private SynExprRecordFieldOrSpreadFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExprRecordFieldOrSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynExprRecordFieldOrSpreadField with
        member _.Field =
            match _value with
            | SynExprRecordFieldOrSpread.Field(_field0, _) -> (owningChild<ISynExprRecordField> (frame) 21 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprRecordFieldOrSpreadField wrapper."
        member _.BlockSeparator =
            match _value with
            | SynExprRecordFieldOrSpread.Field(_, _field1) -> (Option.map (fun (_item92: (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option)) -> (let (_item93, _item94) = _item92 in ((span (_item93)), (Option.map position (_item94))))) (_field1))
            | _ -> invalidOp "Invalid ISynExprRecordFieldOrSpreadField wrapper."

type private SynExprRecordFieldOrSpreadSpreadAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExprRecordFieldOrSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynExprRecordFieldOrSpreadSpread with
        member _.Spread =
            match _value with
            | SynExprRecordFieldOrSpread.Spread(_field0, _) -> (owningChild<ISynExprSpread> (frame) 23 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynExprRecordFieldOrSpreadSpread wrapper."
        member _.BlockSeparator =
            match _value with
            | SynExprRecordFieldOrSpread.Spread(_, _field1) -> (Option.map (fun (_item95: (FSharp.Compiler.Text.Range * (FSharp.Compiler.Text.Position) option)) -> (let (_item96, _item97) = _item95 in ((span (_item96)), (Option.map position (_item97))))) (_field1))
            | _ -> invalidOp "Invalid ISynExprRecordFieldOrSpreadSpread wrapper."

type private SynExprSpreadAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynExprSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynExprSpread with
        member _.SpreadRange = match _value with | SynExprSpread(_field0, _, _) -> (span (_field0))
        member _.Expr = match _value with | SynExprSpread(_, _field1, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
        member _.Range = match _value with | SynExprSpread(_, _, _field2) -> (span (_field2))

type private SynFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynField) =
    inherit SyntaxAdapter(frame)
    interface ISynField with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynField(_field0, _, _, _, _, _, _, _, _) -> (List.map (fun (_item98: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item98 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.IsStatic = match _value with | SynField(_, _field1, _, _, _, _, _, _, _) -> _field1
        member _.IdOpt = match _value with | SynField(_, _, _field2, _, _, _, _, _, _) -> (Option.map token (_field2))
        member _.FieldType = match _value with | SynField(_, _, _, _field3, _, _, _, _, _) -> (owningChild<ISynType> (frame) 49 3 0 (_field3 :> obj))
        member _.IsMutable = match _value with | SynField(_, _, _, _, _field4, _, _, _, _) -> _field4
        member _.XmlDoc = match _value with | SynField(_, _, _, _, _, _field5, _, _, _) -> (xml (_field5))
        member _.Accessibility = match _value with | SynField(_, _, _, _, _, _, _field6, _, _) -> (Option.map access (_field6))
        member _.Range = match _value with | SynField(_, _, _, _, _, _, _, _field7, _) -> (span (_field7))
        member _.LeadingKeyword =
            match _value with
            | SynField(_, _, _, _, _, _, _, _, _field8) -> (Option.map (fun (_item99: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) -> AnalyzerSymbolAdapters.SynLeadingKeyword(Some frame, frame.Projection, _item99)) (_field8.LeadingKeyword))
        member _.MutableKeyword = match _value with | SynField(_, _, _, _, _, _, _, _, _field8) -> (Option.map span (_field8.MutableKeyword))

type private SynFieldOrSpreadFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynFieldOrSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynFieldOrSpreadField with
        member _.Field =
            match _value with
            | SynFieldOrSpread.Field(_field0) -> (owningChild<ISynField> (frame) 24 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynFieldOrSpreadField wrapper."

type private SynFieldOrSpreadSpreadAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynFieldOrSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynFieldOrSpreadSpread with
        member _.Spread =
            match _value with
            | SynFieldOrSpread.Spread(_field0) -> (owningChild<ISynTypeSpread> (frame) 57 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynFieldOrSpreadSpread wrapper."

type private SynInterfaceImplAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynInterfaceImpl) =
    inherit SyntaxAdapter(frame)
    interface ISynInterfaceImpl with
        member _.InterfaceTy = match _value with | SynInterfaceImpl(_field0, _, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
        member _.WithKeyword = match _value with | SynInterfaceImpl(_, _field1, _, _, _) -> (Option.map span (_field1))
        member _.Bindings =
            let mutable occurrence = 0
            match _value with
            | SynInterfaceImpl(_, _, _field2, _, _) -> (List.map (fun (_item100: FSharp.Compiler.Syntax.SynBinding) -> (let child = frame.Child(10, 2, occurrence, (_item100 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBinding)) (_field2))
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynInterfaceImpl(_, _, _, _field3, _) -> (List.map (fun (_item101: FSharp.Compiler.Syntax.SynMemberDefn) -> (let child = frame.Child(32, 3, occurrence, (_item101 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberDefn)) (_field3))
        member _.Range = match _value with | SynInterfaceImpl(_, _, _, _, _field4) -> (span (_field4))

type private SynInterpolatedStringPartStringAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynInterpolatedStringPart) =
    inherit SyntaxAdapter(frame)
    interface ISynInterpolatedStringPartString with
        member _.Value =
            match _value with | SynInterpolatedStringPart.String(_field0, _) -> _field0 | _ -> invalidOp "Invalid ISynInterpolatedStringPartString wrapper."
        member _.Range =
            match _value with
            | SynInterpolatedStringPart.String(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynInterpolatedStringPartString wrapper."

type private SynInterpolatedStringPartFillExprAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynInterpolatedStringPart) =
    inherit SyntaxAdapter(frame)
    interface ISynInterpolatedStringPartFillExpr with
        member _.FillExpr =
            match _value with
            | SynInterpolatedStringPart.FillExpr(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynInterpolatedStringPartFillExpr wrapper."
        member _.Formatting =
            match _value with
            | SynInterpolatedStringPart.FillExpr(_, _field1) -> (owningChild<ISynInterpolationFormatting> (frame) 28 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynInterpolatedStringPartFillExpr wrapper."

type private SynInterpolationFormattingDotNetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynInterpolationFormatting) =
    inherit SyntaxAdapter(frame)
    interface ISynInterpolationFormattingDotNet with
        member _.Alignment =
            let mutable occurrence = 0
            match _value with
            | SynInterpolationFormatting.DotNet(_field0, _) -> (Option.map (fun (_item102: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 0, occurrence, (_item102 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field0))
            | _ -> invalidOp "Invalid ISynInterpolationFormattingDotNet wrapper."
        member _.Format =
            match _value with
            | SynInterpolationFormatting.DotNet(_, _field1) -> (Option.map token (_field1))
            | _ -> invalidOp "Invalid ISynInterpolationFormattingDotNet wrapper."

type private SynInterpolationFormattingPrintfAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynInterpolationFormatting) =
    inherit SyntaxAdapter(frame)
    interface ISynInterpolationFormattingPrintf with
        member _.Specifier =
            match _value with | SynInterpolationFormatting.Printf(_field0, _) -> _field0 | _ -> invalidOp "Invalid ISynInterpolationFormattingPrintf wrapper."
        member _.Range =
            match _value with
            | SynInterpolationFormatting.Printf(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynInterpolationFormattingPrintf wrapper."

type private SynLetOrUseAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynLetOrUse) =
    inherit SyntaxAdapter(frame)
    interface ISynLetOrUse with
        member _.IsRecursive = _value.IsRecursive
        member _.Bindings =
            let mutable occurrence = 0
            (List.map (fun (_item103: FSharp.Compiler.Syntax.SynBinding) -> (let child = frame.Child(10, 1, occurrence, (_item103 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBinding)) (_value.Bindings))
        member _.Body = (owningChild<ISynExpr> (frame) 18 2 0 (_value.Body :> obj))
        member _.Range = (span (_value.Range))
        member _.IsFromSource = _value.IsFromSource
        member _.InKeyword = (Option.map span (_value.Trivia.InKeyword))

type private SynMatchClauseAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMatchClause) =
    inherit SyntaxAdapter(frame)
    interface ISynMatchClause with
        member _.Pat = match _value with | SynMatchClause(_field0, _, _, _, _, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj))
        member _.WhenExpr =
            let mutable occurrence = 0
            match _value with
            | SynMatchClause(_, _field1, _, _, _, _) -> (Option.map (fun (_item104: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 1, occurrence, (_item104 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field1))
        member _.ResultExpr = match _value with | SynMatchClause(_, _, _field2, _, _, _) -> (owningChild<ISynExpr> (frame) 18 2 0 (_field2 :> obj))
        member _.Range = match _value with | SynMatchClause(_, _, _, _field3, _, _) -> (span (_field3))
        member _.ArrowRange = match _value with | SynMatchClause(_, _, _, _, _, _field5) -> (Option.map span (_field5.ArrowRange))
        member _.BarRange = match _value with | SynMatchClause(_, _, _, _, _, _field5) -> (Option.map span (_field5.BarRange))
        member _.WhenKeyword = match _value with | SynMatchClause(_, _, _, _, _, _field5) -> (Option.map span (_field5.WhenKeyword))

type private SynMeasureNamedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureNamed with
        member _.LongId = match _value with | SynMeasure.Named(_field0, _) -> (List.map token (_field0)) | _ -> invalidOp "Invalid ISynMeasureNamed wrapper."
        member _.Range = match _value with | SynMeasure.Named(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMeasureNamed wrapper."

type private SynMeasureProductAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureProduct with
        member _.Measure1 =
            match _value with
            | SynMeasure.Product(_field0, _, _, _) -> (owningChild<ISynMeasure> (frame) 31 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMeasureProduct wrapper."
        member _.MAsterisk = match _value with | SynMeasure.Product(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMeasureProduct wrapper."
        member _.Measure2 =
            match _value with
            | SynMeasure.Product(_, _, _field2, _) -> (owningChild<ISynMeasure> (frame) 31 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynMeasureProduct wrapper."
        member _.Range = match _value with | SynMeasure.Product(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynMeasureProduct wrapper."

type private SynMeasureSeqAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureSeq with
        member _.Measures =
            let mutable occurrence = 0
            match _value with
            | SynMeasure.Seq(_field0, _) -> (List.map (fun (_item105: FSharp.Compiler.Syntax.SynMeasure) -> (let child = frame.Child(31, 0, occurrence, (_item105 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMeasure)) (_field0))
            | _ -> invalidOp "Invalid ISynMeasureSeq wrapper."
        member _.Range = match _value with | SynMeasure.Seq(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMeasureSeq wrapper."

type private SynMeasureDivideAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureDivide with
        member _.Measure1 =
            let mutable occurrence = 0
            match _value with
            | SynMeasure.Divide(_field0, _, _, _) -> (Option.map (fun (_item106: FSharp.Compiler.Syntax.SynMeasure) -> (let child = frame.Child(31, 0, occurrence, (_item106 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMeasure)) (_field0))
            | _ -> invalidOp "Invalid ISynMeasureDivide wrapper."
        member _.MSlash = match _value with | SynMeasure.Divide(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMeasureDivide wrapper."
        member _.Measure2 =
            match _value with
            | SynMeasure.Divide(_, _, _field2, _) -> (owningChild<ISynMeasure> (frame) 31 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynMeasureDivide wrapper."
        member _.Range = match _value with | SynMeasure.Divide(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynMeasureDivide wrapper."

type private SynMeasurePowerAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasurePower with
        member _.Measure =
            match _value with
            | SynMeasure.Power(_field0, _, _, _) -> (owningChild<ISynMeasure> (frame) 31 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMeasurePower wrapper."
        member _.CaretRange = match _value with | SynMeasure.Power(_, _field1, _, _) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMeasurePower wrapper."
        member _.Power =
            match _value with
            | SynMeasure.Power(_, _, _field2, _) -> (owningChild<ISynRationalConst> (frame) 41 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynMeasurePower wrapper."
        member _.Range = match _value with | SynMeasure.Power(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynMeasurePower wrapper."

type private SynMeasureOneAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureOne with
        member _.Range = match _value with | SynMeasure.One(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynMeasureOne wrapper."

type private SynMeasureAnonAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureAnon with
        member _.Range = match _value with | SynMeasure.Anon(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynMeasureAnon wrapper."

type private SynMeasureVarAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureVar with
        member _.Typar =
            match _value with
            | SynMeasure.Var(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMeasureVar wrapper."
        member _.Range = match _value with | SynMeasure.Var(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMeasureVar wrapper."

type private SynMeasureParenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMeasure) =
    inherit SyntaxAdapter(frame)
    interface ISynMeasureParen with
        member _.Measure =
            match _value with
            | SynMeasure.Paren(_field0, _) -> (owningChild<ISynMeasure> (frame) 31 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMeasureParen wrapper."
        member _.Range = match _value with | SynMeasure.Paren(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMeasureParen wrapper."

type private SynMemberDefnOpenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnOpen with
        member _.Target =
            match _value with
            | SynMemberDefn.Open(_field0, _) -> (owningChild<ISynOpenDeclTarget> (frame) 39 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnOpen wrapper."
        member _.Range = match _value with | SynMemberDefn.Open(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMemberDefnOpen wrapper."

type private SynMemberDefnMemberAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnMember with
        member _.MemberDefn =
            match _value with
            | SynMemberDefn.Member(_field0, _) -> (owningChild<ISynBinding> (frame) 10 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnMember wrapper."
        member _.Range = match _value with | SynMemberDefn.Member(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMemberDefnMember wrapper."

type private SynMemberDefnGetSetMemberAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnGetSetMember with
        member _.MemberDefnForGet =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.GetSetMember(_field0, _, _, _) -> (Option.map (fun (_item107: FSharp.Compiler.Syntax.SynBinding) -> (let child = frame.Child(10, 0, occurrence, (_item107 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBinding)) (_field0))
            | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."
        member _.MemberDefnForSet =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.GetSetMember(_, _field1, _, _) -> (Option.map (fun (_item108: FSharp.Compiler.Syntax.SynBinding) -> (let child = frame.Child(10, 1, occurrence, (_item108 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBinding)) (_field1))
            | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."
        member _.Range =
            match _value with | SynMemberDefn.GetSetMember(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."
        member _.InlineKeyword =
            match _value with
            | SynMemberDefn.GetSetMember(_, _, _, _field3) -> (Option.map span (_field3.InlineKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."
        member _.WithKeyword =
            match _value with
            | SynMemberDefn.GetSetMember(_, _, _, _field3) -> (span (_field3.WithKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."
        member _.GetKeyword =
            match _value with
            | SynMemberDefn.GetSetMember(_, _, _, _field3) -> (Option.map span (_field3.GetKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."
        member _.AndKeyword =
            match _value with
            | SynMemberDefn.GetSetMember(_, _, _, _field3) -> (Option.map span (_field3.AndKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."
        member _.SetKeyword =
            match _value with
            | SynMemberDefn.GetSetMember(_, _, _, _field3) -> (Option.map span (_field3.SetKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnGetSetMember wrapper."

type private SynMemberDefnImplicitCtorAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnImplicitCtor with
        member _.Accessibility =
            match _value with
            | SynMemberDefn.ImplicitCtor(_field0, _, _, _, _, _, _) -> (Option.map access (_field0))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitCtor wrapper."
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.ImplicitCtor(_, _field1, _, _, _, _, _) -> (List.map (fun (_item109: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 1, occurrence, (_item109 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field1))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitCtor wrapper."
        member _.CtorArgs =
            match _value with
            | SynMemberDefn.ImplicitCtor(_, _, _field2, _, _, _, _) -> (owningChild<ISynPat> (frame) 40 2 0 (_field2 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitCtor wrapper."
        member _.SelfIdentifier =
            match _value with
            | SynMemberDefn.ImplicitCtor(_, _, _, _field3, _, _, _) -> (Option.map token (_field3))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitCtor wrapper."
        member _.XmlDoc =
            match _value with
            | SynMemberDefn.ImplicitCtor(_, _, _, _, _field4, _, _) -> (xml (_field4))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitCtor wrapper."
        member _.Range =
            match _value with
            | SynMemberDefn.ImplicitCtor(_, _, _, _, _, _field5, _) -> (span (_field5))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitCtor wrapper."
        member _.AsKeyword =
            match _value with
            | SynMemberDefn.ImplicitCtor(_, _, _, _, _, _, _field6) -> (Option.map span (_field6.AsKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitCtor wrapper."

type private SynMemberDefnImplicitInheritAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnImplicitInherit with
        member _.InheritType =
            match _value with
            | SynMemberDefn.ImplicitInherit(_field0, _, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitInherit wrapper."
        member _.InheritArgs =
            match _value with
            | SynMemberDefn.ImplicitInherit(_, _field1, _, _, _) -> (owningChild<ISynExpr> (frame) 18 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitInherit wrapper."
        member _.InheritAlias =
            match _value with
            | SynMemberDefn.ImplicitInherit(_, _, _field2, _, _) -> (Option.map token (_field2))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitInherit wrapper."
        member _.Range =
            match _value with
            | SynMemberDefn.ImplicitInherit(_, _, _, _field3, _) -> (span (_field3))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitInherit wrapper."
        member _.InheritKeyword =
            match _value with
            | SynMemberDefn.ImplicitInherit(_, _, _, _, _field4) -> (span (_field4.InheritKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnImplicitInherit wrapper."

type private SynMemberDefnLetBindingsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnLetBindings with
        member _.Bindings =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.LetBindings(_field0, _, _, _, _) -> (List.map (fun (_item110: FSharp.Compiler.Syntax.SynBinding) -> (let child = frame.Child(10, 0, occurrence, (_item110 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBinding)) (_field0))
            | _ -> invalidOp "Invalid ISynMemberDefnLetBindings wrapper."
        member _.IsStatic =
            match _value with | SynMemberDefn.LetBindings(_, _field1, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynMemberDefnLetBindings wrapper."
        member _.IsRecursive =
            match _value with | SynMemberDefn.LetBindings(_, _, _field2, _, _) -> _field2 | _ -> invalidOp "Invalid ISynMemberDefnLetBindings wrapper."
        member _.Range =
            match _value with | SynMemberDefn.LetBindings(_, _, _, _field3, _) -> (span (_field3)) | _ -> invalidOp "Invalid ISynMemberDefnLetBindings wrapper."
        member _.InKeyword =
            match _value with
            | SynMemberDefn.LetBindings(_, _, _, _, _field4) -> (Option.map span (_field4.InKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnLetBindings wrapper."

type private SynMemberDefnAbstractSlotAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnAbstractSlot with
        member _.SlotSig =
            match _value with
            | SynMemberDefn.AbstractSlot(_field0, _, _, _) -> (owningChild<ISynValSig> (frame) 62 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnAbstractSlot wrapper."
        member _.Flags =
            match _value with
            | SynMemberDefn.AbstractSlot(_, _field1, _, _) -> (owningChild<ISynMemberFlags> (frame) 33 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnAbstractSlot wrapper."
        member _.Range =
            match _value with | SynMemberDefn.AbstractSlot(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynMemberDefnAbstractSlot wrapper."
        member _.GetSetKeywords =
            match _value with
            | SynMemberDefn.AbstractSlot(_, _, _, _field3) -> (Option.map (fun (_item111: FSharp.Compiler.SyntaxTrivia.GetSetKeywords) -> AnalyzerSymbolAdapters.GetSetKeywords(Some frame, frame.Projection, _item111)) (_field3.GetSetKeywords))
            | _ -> invalidOp "Invalid ISynMemberDefnAbstractSlot wrapper."

type private SynMemberDefnInterfaceAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnInterface with
        member _.InterfaceType =
            match _value with
            | SynMemberDefn.Interface(_field0, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnInterface wrapper."
        member _.WithKeyword =
            match _value with
            | SynMemberDefn.Interface(_, _field1, _, _) -> (Option.map span (_field1))
            | _ -> invalidOp "Invalid ISynMemberDefnInterface wrapper."
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.Interface(_, _, _field2, _) -> (Option.map (fun (_item112: (FSharp.Compiler.Syntax.SynMemberDefn) list) -> (List.map (fun (_item113: FSharp.Compiler.Syntax.SynMemberDefn) -> (let child = frame.Child(32, 2, occurrence, (_item113 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberDefn)) (_item112))) (_field2))
            | _ -> invalidOp "Invalid ISynMemberDefnInterface wrapper."
        member _.Range =
            match _value with | SynMemberDefn.Interface(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynMemberDefnInterface wrapper."

type private SynMemberDefnInheritAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnInherit with
        member _.BaseType =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.Inherit(_field0, _, _, _) -> (Option.map (fun (_item114: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 0, occurrence, (_item114 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field0))
            | _ -> invalidOp "Invalid ISynMemberDefnInherit wrapper."
        member _.AsIdent =
            match _value with
            | SynMemberDefn.Inherit(_, _field1, _, _) -> (Option.map token (_field1))
            | _ -> invalidOp "Invalid ISynMemberDefnInherit wrapper."
        member _.Range =
            match _value with | SynMemberDefn.Inherit(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynMemberDefnInherit wrapper."
        member _.InheritKeyword =
            match _value with
            | SynMemberDefn.Inherit(_, _, _, _field3) -> (span (_field3.InheritKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnInherit wrapper."

type private SynMemberDefnValFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnValField with
        member _.FieldInfo =
            match _value with
            | SynMemberDefn.ValField(_field0, _) -> (owningChild<ISynField> (frame) 24 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnValField wrapper."
        member _.Range = match _value with | SynMemberDefn.ValField(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMemberDefnValField wrapper."

type private SynMemberDefnNestedTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnNestedType with
        member _.TypeDefn =
            match _value with
            | SynMemberDefn.NestedType(_field0, _, _) -> (owningChild<ISynTypeDefn> (frame) 51 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnNestedType wrapper."
        member _.Accessibility =
            match _value with
            | SynMemberDefn.NestedType(_, _field1, _) -> (Option.map access (_field1))
            | _ -> invalidOp "Invalid ISynMemberDefnNestedType wrapper."
        member _.Range =
            match _value with | SynMemberDefn.NestedType(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynMemberDefnNestedType wrapper."

type private SynMemberDefnAutoPropertyAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberDefnAutoProperty with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.AutoProperty(_field0, _, _, _, _, _, _, _, _, _, _, _) -> (List.map (fun (_item115: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item115 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.IsStatic =
            match _value with
            | SynMemberDefn.AutoProperty(_, _field1, _, _, _, _, _, _, _, _, _, _) -> _field1
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.Ident =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _field2, _, _, _, _, _, _, _, _, _) -> (token (_field2))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.TypeOpt =
            let mutable occurrence = 0
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _field3, _, _, _, _, _, _, _, _) -> (Option.map (fun (_item116: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 3, occurrence, (_item116 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field3))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.PropKind =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _field4, _, _, _, _, _, _, _) -> (match _field4 with | FSharp.Compiler.Syntax.SynMemberKind.ClassConstructor -> FSharp.Analyzers.SynMemberKind.ClassConstructor | FSharp.Compiler.Syntax.SynMemberKind.Constructor -> FSharp.Analyzers.SynMemberKind.Constructor | FSharp.Compiler.Syntax.SynMemberKind.Member -> FSharp.Analyzers.SynMemberKind.Member | FSharp.Compiler.Syntax.SynMemberKind.PropertyGet -> FSharp.Analyzers.SynMemberKind.PropertyGet | FSharp.Compiler.Syntax.SynMemberKind.PropertySet -> FSharp.Analyzers.SynMemberKind.PropertySet | FSharp.Compiler.Syntax.SynMemberKind.PropertyGetSet -> FSharp.Analyzers.SynMemberKind.PropertyGetSet)
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.MemberFlags =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _field5, _, _, _, _, _, _) -> (owningChild<ISynMemberFlags> (frame) 33 5 0 (_field5 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.MemberFlagsForSet =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _field6, _, _, _, _, _) -> (owningChild<ISynMemberFlags> (frame) 33 6 0 (_field6 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.XmlDoc =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _field7, _, _, _, _) -> (xml (_field7))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.Accessibility =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _field8, _, _, _) -> (owningChild<ISynValSigAccess> (frame) 63 8 0 (_field8 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.SynExpr =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _, _field9, _, _) -> (owningChild<ISynExpr> (frame) 18 9 0 (_field9 :> obj))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.Range =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _, _, _field10, _) -> (span (_field10))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.LeadingKeyword =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _, _, _, _field11) -> AnalyzerSymbolAdapters.SynLeadingKeyword(Some frame, frame.Projection, _field11.LeadingKeyword)
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.WithKeyword =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _, _, _, _field11) -> (Option.map span (_field11.WithKeyword))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.EqualsRange =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _, _, _, _field11) -> (Option.map span (_field11.EqualsRange))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."
        member _.GetSetKeywords =
            match _value with
            | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _, _, _, _field11) -> (Option.map (fun (_item117: FSharp.Compiler.SyntaxTrivia.GetSetKeywords) -> AnalyzerSymbolAdapters.GetSetKeywords(Some frame, frame.Projection, _item117)) (_field11.GetSetKeywords))
            | _ -> invalidOp "Invalid ISynMemberDefnAutoProperty wrapper."

type private SynMemberFlagsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberFlags) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberFlags with
        member _.IsInstance = _value.IsInstance
        member _.IsDispatchSlot = _value.IsDispatchSlot
        member _.IsOverrideOrExplicitImpl = _value.IsOverrideOrExplicitImpl
        member _.IsFinal = _value.IsFinal
        member _.GetterOrSetterIsCompilerGenerated = _value.GetterOrSetterIsCompilerGenerated
        member _.MemberKind =
            (match _value.MemberKind with | FSharp.Compiler.Syntax.SynMemberKind.ClassConstructor -> FSharp.Analyzers.SynMemberKind.ClassConstructor | FSharp.Compiler.Syntax.SynMemberKind.Constructor -> FSharp.Analyzers.SynMemberKind.Constructor | FSharp.Compiler.Syntax.SynMemberKind.Member -> FSharp.Analyzers.SynMemberKind.Member | FSharp.Compiler.Syntax.SynMemberKind.PropertyGet -> FSharp.Analyzers.SynMemberKind.PropertyGet | FSharp.Compiler.Syntax.SynMemberKind.PropertySet -> FSharp.Analyzers.SynMemberKind.PropertySet | FSharp.Compiler.Syntax.SynMemberKind.PropertyGetSet -> FSharp.Analyzers.SynMemberKind.PropertyGetSet)

type private SynMemberSigMemberAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberSig) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberSigMember with
        member _.MemberSig =
            match _value with
            | SynMemberSig.Member(_field0, _, _, _) -> (owningChild<ISynValSig> (frame) 62 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberSigMember wrapper."
        member _.Flags =
            match _value with
            | SynMemberSig.Member(_, _field1, _, _) -> (owningChild<ISynMemberFlags> (frame) 33 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynMemberSigMember wrapper."
        member _.Range = match _value with | SynMemberSig.Member(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynMemberSigMember wrapper."
        member _.GetSetKeywords =
            match _value with
            | SynMemberSig.Member(_, _, _, _field3) -> (Option.map (fun (_item118: FSharp.Compiler.SyntaxTrivia.GetSetKeywords) -> AnalyzerSymbolAdapters.GetSetKeywords(Some frame, frame.Projection, _item118)) (_field3.GetSetKeywords))
            | _ -> invalidOp "Invalid ISynMemberSigMember wrapper."

type private SynMemberSigInterfaceAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberSig) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberSigInterface with
        member _.InterfaceType =
            match _value with
            | SynMemberSig.Interface(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberSigInterface wrapper."
        member _.Range = match _value with | SynMemberSig.Interface(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMemberSigInterface wrapper."

type private SynMemberSigInheritAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberSig) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberSigInherit with
        member _.InheritedType =
            match _value with
            | SynMemberSig.Inherit(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberSigInherit wrapper."
        member _.Range = match _value with | SynMemberSig.Inherit(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMemberSigInherit wrapper."

type private SynMemberSigValFieldAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberSig) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberSigValField with
        member _.Field =
            match _value with
            | SynMemberSig.ValField(_field0, _) -> (owningChild<ISynField> (frame) 24 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberSigValField wrapper."
        member _.Range = match _value with | SynMemberSig.ValField(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMemberSigValField wrapper."

type private SynMemberSigNestedTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynMemberSig) =
    inherit SyntaxAdapter(frame)
    interface ISynMemberSigNestedType with
        member _.NestedType =
            match _value with
            | SynMemberSig.NestedType(_field0, _) -> (owningChild<ISynTypeDefnSig> (frame) 54 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynMemberSigNestedType wrapper."
        member _.Range = match _value with | SynMemberSig.NestedType(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynMemberSigNestedType wrapper."

type private SynModuleDeclModuleAbbrevAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclModuleAbbrev with
        member _.Ident =
            match _value with | SynModuleDecl.ModuleAbbrev(_field0, _, _) -> (token (_field0)) | _ -> invalidOp "Invalid ISynModuleDeclModuleAbbrev wrapper."
        member _.LongId =
            match _value with
            | SynModuleDecl.ModuleAbbrev(_, _field1, _) -> (List.map token (_field1))
            | _ -> invalidOp "Invalid ISynModuleDeclModuleAbbrev wrapper."
        member _.Range =
            match _value with | SynModuleDecl.ModuleAbbrev(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynModuleDeclModuleAbbrev wrapper."

type private SynModuleDeclNestedModuleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclNestedModule with
        member _.ModuleInfo =
            match _value with
            | SynModuleDecl.NestedModule(_field0, _, _, _, _, _) -> (owningChild<ISynComponentInfo> (frame) 12 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleDeclNestedModule wrapper."
        member _.IsRecursive =
            match _value with | SynModuleDecl.NestedModule(_, _field1, _, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynModuleDeclNestedModule wrapper."
        member _.Decls =
            let mutable occurrence = 0
            match _value with
            | SynModuleDecl.NestedModule(_, _, _field2, _, _, _) -> (List.map (fun (_item119: FSharp.Compiler.Syntax.SynModuleDecl) -> (let child = frame.Child(35, 2, occurrence, (_item119 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynModuleDecl)) (_field2))
            | _ -> invalidOp "Invalid ISynModuleDeclNestedModule wrapper."
        member _.IsContinuing =
            match _value with | SynModuleDecl.NestedModule(_, _, _, _field3, _, _) -> _field3 | _ -> invalidOp "Invalid ISynModuleDeclNestedModule wrapper."
        member _.Range =
            match _value with
            | SynModuleDecl.NestedModule(_, _, _, _, _field4, _) -> (span (_field4))
            | _ -> invalidOp "Invalid ISynModuleDeclNestedModule wrapper."
        member _.ModuleKeyword =
            match _value with
            | SynModuleDecl.NestedModule(_, _, _, _, _, _field5) -> (Option.map span (_field5.ModuleKeyword))
            | _ -> invalidOp "Invalid ISynModuleDeclNestedModule wrapper."
        member _.EqualsRange =
            match _value with
            | SynModuleDecl.NestedModule(_, _, _, _, _, _field5) -> (Option.map span (_field5.EqualsRange))
            | _ -> invalidOp "Invalid ISynModuleDeclNestedModule wrapper."

type private SynModuleDeclLetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclLet with
        member _.IsRecursive = match _value with | SynModuleDecl.Let(_field0, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynModuleDeclLet wrapper."
        member _.Bindings =
            let mutable occurrence = 0
            match _value with
            | SynModuleDecl.Let(_, _field1, _, _) -> (List.map (fun (_item120: FSharp.Compiler.Syntax.SynBinding) -> (let child = frame.Child(10, 1, occurrence, (_item120 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynBinding)) (_field1))
            | _ -> invalidOp "Invalid ISynModuleDeclLet wrapper."
        member _.Range = match _value with | SynModuleDecl.Let(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynModuleDeclLet wrapper."
        member _.InKeyword =
            match _value with
            | SynModuleDecl.Let(_, _, _, _field3) -> (Option.map span (_field3.InKeyword))
            | _ -> invalidOp "Invalid ISynModuleDeclLet wrapper."

type private SynModuleDeclExprAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclExpr with
        member _.Expr =
            match _value with
            | SynModuleDecl.Expr(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleDeclExpr wrapper."
        member _.Range = match _value with | SynModuleDecl.Expr(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleDeclExpr wrapper."

type private SynModuleDeclTypesAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclTypes with
        member _.TypeDefns =
            let mutable occurrence = 0
            match _value with
            | SynModuleDecl.Types(_field0, _) -> (List.map (fun (_item121: FSharp.Compiler.Syntax.SynTypeDefn) -> (let child = frame.Child(51, 0, occurrence, (_item121 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTypeDefn)) (_field0))
            | _ -> invalidOp "Invalid ISynModuleDeclTypes wrapper."
        member _.Range = match _value with | SynModuleDecl.Types(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleDeclTypes wrapper."

type private SynModuleDeclExceptionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclException with
        member _.ExnDefn =
            match _value with
            | SynModuleDecl.Exception(_field0, _) -> (owningChild<ISynExceptionDefn> (frame) 15 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleDeclException wrapper."
        member _.Range = match _value with | SynModuleDecl.Exception(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleDeclException wrapper."

type private SynModuleDeclOpenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclOpen with
        member _.Target =
            match _value with
            | SynModuleDecl.Open(_field0, _) -> (owningChild<ISynOpenDeclTarget> (frame) 39 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleDeclOpen wrapper."
        member _.Range = match _value with | SynModuleDecl.Open(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleDeclOpen wrapper."

type private SynModuleDeclAttributesAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclAttributes with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynModuleDecl.Attributes(_field0, _) -> (List.map (fun (_item122: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item122 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
            | _ -> invalidOp "Invalid ISynModuleDeclAttributes wrapper."
        member _.Range =
            match _value with | SynModuleDecl.Attributes(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleDeclAttributes wrapper."

type private SynModuleDeclHashDirectiveAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclHashDirective with
        member _.HashDirective =
            match _value with
            | SynModuleDecl.HashDirective(_field0, _) -> (owningChild<IParsedHashDirective> (frame) 1 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleDeclHashDirective wrapper."
        member _.Range =
            match _value with | SynModuleDecl.HashDirective(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleDeclHashDirective wrapper."

type private SynModuleDeclNamespaceFragmentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleDeclNamespaceFragment with
        member _.Fragment =
            match _value with
            | SynModuleDecl.NamespaceFragment(_field0) -> (owningChild<ISynModuleOrNamespace> (frame) 36 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleDeclNamespaceFragment wrapper."

type private SynModuleOrNamespaceAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleOrNamespace) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleOrNamespace with
        member _.LongId = match _value with | SynModuleOrNamespace(_field0, _, _, _, _, _, _, _, _) -> (List.map token (_field0))
        member _.IsRecursive = match _value with | SynModuleOrNamespace(_, _field1, _, _, _, _, _, _, _) -> _field1
        member _.Kind =
            match _value with
            | SynModuleOrNamespace(_, _, _field2, _, _, _, _, _, _) -> (match _field2 with | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.NamedModule -> FSharp.Analyzers.SynModuleOrNamespaceKind.NamedModule | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.AnonModule -> FSharp.Analyzers.SynModuleOrNamespaceKind.AnonModule | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.DeclaredNamespace -> FSharp.Analyzers.SynModuleOrNamespaceKind.DeclaredNamespace | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.GlobalNamespace -> FSharp.Analyzers.SynModuleOrNamespaceKind.GlobalNamespace)
        member _.Decls =
            let mutable occurrence = 0
            match _value with
            | SynModuleOrNamespace(_, _, _, _field3, _, _, _, _, _) -> (List.map (fun (_item123: FSharp.Compiler.Syntax.SynModuleDecl) -> (let child = frame.Child(35, 3, occurrence, (_item123 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynModuleDecl)) (_field3))
        member _.XmlDoc = match _value with | SynModuleOrNamespace(_, _, _, _, _field4, _, _, _, _) -> (xml (_field4))
        member _.Attribs =
            let mutable occurrence = 0
            match _value with
            | SynModuleOrNamespace(_, _, _, _, _, _field5, _, _, _) -> (List.map (fun (_item124: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 5, occurrence, (_item124 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field5))
        member _.Accessibility = match _value with | SynModuleOrNamespace(_, _, _, _, _, _, _field6, _, _) -> (Option.map access (_field6))
        member _.Range = match _value with | SynModuleOrNamespace(_, _, _, _, _, _, _, _field7, _) -> (span (_field7))
        member _.LeadingKeyword =
            match _value with
            | SynModuleOrNamespace(_, _, _, _, _, _, _, _, _field8) -> AnalyzerSymbolAdapters.SynModuleOrNamespaceLeadingKeyword(Some frame, frame.Projection, _field8.LeadingKeyword)

type private SynModuleOrNamespaceSigAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleOrNamespaceSig) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleOrNamespaceSig with
        member _.LongId = match _value with | SynModuleOrNamespaceSig(_field0, _, _, _, _, _, _, _, _) -> (List.map token (_field0))
        member _.IsRecursive = match _value with | SynModuleOrNamespaceSig(_, _field1, _, _, _, _, _, _, _) -> _field1
        member _.Kind =
            match _value with
            | SynModuleOrNamespaceSig(_, _, _field2, _, _, _, _, _, _) -> (match _field2 with | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.NamedModule -> FSharp.Analyzers.SynModuleOrNamespaceKind.NamedModule | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.AnonModule -> FSharp.Analyzers.SynModuleOrNamespaceKind.AnonModule | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.DeclaredNamespace -> FSharp.Analyzers.SynModuleOrNamespaceKind.DeclaredNamespace | FSharp.Compiler.Syntax.SynModuleOrNamespaceKind.GlobalNamespace -> FSharp.Analyzers.SynModuleOrNamespaceKind.GlobalNamespace)
        member _.Decls =
            let mutable occurrence = 0
            match _value with
            | SynModuleOrNamespaceSig(_, _, _, _field3, _, _, _, _, _) -> (List.map (fun (_item125: FSharp.Compiler.Syntax.SynModuleSigDecl) -> (let child = frame.Child(38, 3, occurrence, (_item125 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynModuleSigDecl)) (_field3))
        member _.XmlDoc = match _value with | SynModuleOrNamespaceSig(_, _, _, _, _field4, _, _, _, _) -> (xml (_field4))
        member _.Attribs =
            let mutable occurrence = 0
            match _value with
            | SynModuleOrNamespaceSig(_, _, _, _, _, _field5, _, _, _) -> (List.map (fun (_item126: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 5, occurrence, (_item126 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field5))
        member _.Accessibility = match _value with | SynModuleOrNamespaceSig(_, _, _, _, _, _, _field6, _, _) -> (Option.map access (_field6))
        member _.Range = match _value with | SynModuleOrNamespaceSig(_, _, _, _, _, _, _, _field7, _) -> (span (_field7))
        member _.LeadingKeyword =
            match _value with
            | SynModuleOrNamespaceSig(_, _, _, _, _, _, _, _, _field8) -> AnalyzerSymbolAdapters.SynModuleOrNamespaceLeadingKeyword(Some frame, frame.Projection, _field8.LeadingKeyword)

type private SynModuleSigDeclModuleAbbrevAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclModuleAbbrev with
        member _.Ident =
            match _value with
            | SynModuleSigDecl.ModuleAbbrev(_field0, _, _) -> (token (_field0))
            | _ -> invalidOp "Invalid ISynModuleSigDeclModuleAbbrev wrapper."
        member _.LongId =
            match _value with
            | SynModuleSigDecl.ModuleAbbrev(_, _field1, _) -> (List.map token (_field1))
            | _ -> invalidOp "Invalid ISynModuleSigDeclModuleAbbrev wrapper."
        member _.Range =
            match _value with
            | SynModuleSigDecl.ModuleAbbrev(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynModuleSigDeclModuleAbbrev wrapper."

type private SynModuleSigDeclNestedModuleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclNestedModule with
        member _.ModuleInfo =
            match _value with
            | SynModuleSigDecl.NestedModule(_field0, _, _, _, _) -> (owningChild<ISynComponentInfo> (frame) 12 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleSigDeclNestedModule wrapper."
        member _.IsRecursive =
            match _value with | SynModuleSigDecl.NestedModule(_, _field1, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynModuleSigDeclNestedModule wrapper."
        member _.ModuleDecls =
            let mutable occurrence = 0
            match _value with
            | SynModuleSigDecl.NestedModule(_, _, _field2, _, _) -> (List.map (fun (_item127: FSharp.Compiler.Syntax.SynModuleSigDecl) -> (let child = frame.Child(38, 2, occurrence, (_item127 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynModuleSigDecl)) (_field2))
            | _ -> invalidOp "Invalid ISynModuleSigDeclNestedModule wrapper."
        member _.Range =
            match _value with
            | SynModuleSigDecl.NestedModule(_, _, _, _field3, _) -> (span (_field3))
            | _ -> invalidOp "Invalid ISynModuleSigDeclNestedModule wrapper."
        member _.ModuleKeyword =
            match _value with
            | SynModuleSigDecl.NestedModule(_, _, _, _, _field4) -> (Option.map span (_field4.ModuleKeyword))
            | _ -> invalidOp "Invalid ISynModuleSigDeclNestedModule wrapper."
        member _.EqualsRange =
            match _value with
            | SynModuleSigDecl.NestedModule(_, _, _, _, _field4) -> (Option.map span (_field4.EqualsRange))
            | _ -> invalidOp "Invalid ISynModuleSigDeclNestedModule wrapper."

type private SynModuleSigDeclValAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclVal with
        member _.ValSig =
            match _value with
            | SynModuleSigDecl.Val(_field0, _) -> (owningChild<ISynValSig> (frame) 62 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleSigDeclVal wrapper."
        member _.Range = match _value with | SynModuleSigDecl.Val(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleSigDeclVal wrapper."

type private SynModuleSigDeclTypesAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclTypes with
        member _.Types =
            let mutable occurrence = 0
            match _value with
            | SynModuleSigDecl.Types(_field0, _) -> (List.map (fun (_item128: FSharp.Compiler.Syntax.SynTypeDefnSig) -> (let child = frame.Child(54, 0, occurrence, (_item128 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTypeDefnSig)) (_field0))
            | _ -> invalidOp "Invalid ISynModuleSigDeclTypes wrapper."
        member _.Range = match _value with | SynModuleSigDecl.Types(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleSigDeclTypes wrapper."

type private SynModuleSigDeclExceptionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclException with
        member _.ExnSig =
            match _value with
            | SynModuleSigDecl.Exception(_field0, _) -> (owningChild<ISynExceptionSig> (frame) 17 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleSigDeclException wrapper."
        member _.Range =
            match _value with | SynModuleSigDecl.Exception(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleSigDeclException wrapper."

type private SynModuleSigDeclOpenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclOpen with
        member _.Target =
            match _value with
            | SynModuleSigDecl.Open(_field0, _) -> (owningChild<ISynOpenDeclTarget> (frame) 39 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleSigDeclOpen wrapper."
        member _.Range = match _value with | SynModuleSigDecl.Open(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynModuleSigDeclOpen wrapper."

type private SynModuleSigDeclHashDirectiveAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclHashDirective with
        member _.HashDirective =
            match _value with
            | SynModuleSigDecl.HashDirective(_field0, _) -> (owningChild<IParsedHashDirective> (frame) 1 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleSigDeclHashDirective wrapper."
        member _.Range =
            match _value with
            | SynModuleSigDecl.HashDirective(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynModuleSigDeclHashDirective wrapper."

type private SynModuleSigDeclNamespaceFragmentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynModuleSigDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynModuleSigDeclNamespaceFragment with
        member _.Item =
            match _value with
            | SynModuleSigDecl.NamespaceFragment(_field0) -> (owningChild<ISynModuleOrNamespaceSig> (frame) 37 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynModuleSigDeclNamespaceFragment wrapper."

type private SynOpenDeclTargetModuleOrNamespaceAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynOpenDeclTarget) =
    inherit SyntaxAdapter(frame)
    interface ISynOpenDeclTargetModuleOrNamespace with
        member _.LongId =
            match _value with
            | SynOpenDeclTarget.ModuleOrNamespace(_field0, _) -> (longIdentifier (_field0))
            | _ -> invalidOp "Invalid ISynOpenDeclTargetModuleOrNamespace wrapper."
        member _.Range =
            match _value with
            | SynOpenDeclTarget.ModuleOrNamespace(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynOpenDeclTargetModuleOrNamespace wrapper."

type private SynOpenDeclTargetTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynOpenDeclTarget) =
    inherit SyntaxAdapter(frame)
    interface ISynOpenDeclTargetType with
        member _.TypeName =
            match _value with
            | SynOpenDeclTarget.Type(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynOpenDeclTargetType wrapper."
        member _.Range = match _value with | SynOpenDeclTarget.Type(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynOpenDeclTargetType wrapper."

type private SynPatConstAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatConst with
        member _.Constant =
            match _value with
            | SynPat.Const(_field0, _) -> (owningChild<ISynConst> (frame) 13 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatConst wrapper."
        member _.Range = match _value with | SynPat.Const(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatConst wrapper."

type private SynPatWildAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatWild with
        member _.Range = match _value with | SynPat.Wild(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynPatWild wrapper."

type private SynPatNamedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatNamed with
        member _.Ident = match _value with | SynPat.Named(_field0, _, _, _) -> (identifier (_field0)) | _ -> invalidOp "Invalid ISynPatNamed wrapper."
        member _.IsThisVal = match _value with | SynPat.Named(_, _field1, _, _) -> _field1 | _ -> invalidOp "Invalid ISynPatNamed wrapper."
        member _.Accessibility =
            match _value with | SynPat.Named(_, _, _field2, _) -> (Option.map access (_field2)) | _ -> invalidOp "Invalid ISynPatNamed wrapper."
        member _.Range = match _value with | SynPat.Named(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynPatNamed wrapper."

type private SynPatTypedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatTyped with
        member _.Pat =
            match _value with
            | SynPat.Typed(_field0, _, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatTyped wrapper."
        member _.TargetType =
            match _value with
            | SynPat.Typed(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynPatTyped wrapper."
        member _.Range = match _value with | SynPat.Typed(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynPatTyped wrapper."

type private SynPatAttribAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatAttrib with
        member _.Pat =
            match _value with
            | SynPat.Attrib(_field0, _, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatAttrib wrapper."
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynPat.Attrib(_, _field1, _) -> (List.map (fun (_item129: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 1, occurrence, (_item129 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field1))
            | _ -> invalidOp "Invalid ISynPatAttrib wrapper."
        member _.Range = match _value with | SynPat.Attrib(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynPatAttrib wrapper."

type private SynPatOrAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatOr with
        member _.LhsPat =
            match _value with
            | SynPat.Or(_field0, _, _, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatOr wrapper."
        member _.RhsPat =
            match _value with
            | SynPat.Or(_, _field1, _, _) -> (owningChild<ISynPat> (frame) 40 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynPatOr wrapper."
        member _.Range = match _value with | SynPat.Or(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynPatOr wrapper."
        member _.BarRange = match _value with | SynPat.Or(_, _, _, _field3) -> (span (_field3.BarRange)) | _ -> invalidOp "Invalid ISynPatOr wrapper."

type private SynPatListConsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatListCons with
        member _.LhsPat =
            match _value with
            | SynPat.ListCons(_field0, _, _, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatListCons wrapper."
        member _.RhsPat =
            match _value with
            | SynPat.ListCons(_, _field1, _, _) -> (owningChild<ISynPat> (frame) 40 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynPatListCons wrapper."
        member _.Range = match _value with | SynPat.ListCons(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynPatListCons wrapper."
        member _.ColonColonRange =
            match _value with | SynPat.ListCons(_, _, _, _field3) -> (span (_field3.ColonColonRange)) | _ -> invalidOp "Invalid ISynPatListCons wrapper."

type private SynPatAndsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatAnds with
        member _.Pats =
            let mutable occurrence = 0
            match _value with
            | SynPat.Ands(_field0, _) -> (List.map (fun (_item130: FSharp.Compiler.Syntax.SynPat) -> (let child = frame.Child(40, 0, occurrence, (_item130 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynPat)) (_field0))
            | _ -> invalidOp "Invalid ISynPatAnds wrapper."
        member _.Range = match _value with | SynPat.Ands(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatAnds wrapper."

type private SynPatAsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatAs with
        member _.LhsPat =
            match _value with | SynPat.As(_field0, _, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj)) | _ -> invalidOp "Invalid ISynPatAs wrapper."
        member _.RhsPat =
            match _value with | SynPat.As(_, _field1, _) -> (owningChild<ISynPat> (frame) 40 1 0 (_field1 :> obj)) | _ -> invalidOp "Invalid ISynPatAs wrapper."
        member _.Range = match _value with | SynPat.As(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynPatAs wrapper."

type private SynPatLongIdentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatLongIdent with
        member _.LongDotId =
            match _value with | SynPat.LongIdent(_field0, _, _, _, _, _) -> (longIdentifier (_field0)) | _ -> invalidOp "Invalid ISynPatLongIdent wrapper."
        member _.ExtraId =
            match _value with | SynPat.LongIdent(_, _field1, _, _, _, _) -> (Option.map token (_field1)) | _ -> invalidOp "Invalid ISynPatLongIdent wrapper."
        member _.TyparDecls =
            let mutable occurrence = 0
            match _value with
            | SynPat.LongIdent(_, _, _field2, _, _, _) -> (Option.map (fun (_item131: FSharp.Compiler.Syntax.SynValTyparDecls) -> (let child = frame.Child(64, 2, occurrence, (_item131 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynValTyparDecls)) (_field2))
            | _ -> invalidOp "Invalid ISynPatLongIdent wrapper."
        member _.ArgPats =
            match _value with
            | SynPat.LongIdent(_, _, _, _field3, _, _) -> (owningChild<ISynArgPats> (frame) 7 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynPatLongIdent wrapper."
        member _.Accessibility =
            match _value with | SynPat.LongIdent(_, _, _, _, _field4, _) -> (Option.map access (_field4)) | _ -> invalidOp "Invalid ISynPatLongIdent wrapper."
        member _.Range = match _value with | SynPat.LongIdent(_, _, _, _, _, _field5) -> (span (_field5)) | _ -> invalidOp "Invalid ISynPatLongIdent wrapper."

type private SynPatTupleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatTuple with
        member _.IsStruct = match _value with | SynPat.Tuple(_field0, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynPatTuple wrapper."
        member _.ElementPats =
            let mutable occurrence = 0
            match _value with
            | SynPat.Tuple(_, _field1, _, _) -> (List.map (fun (_item132: FSharp.Compiler.Syntax.SynPat) -> (let child = frame.Child(40, 1, occurrence, (_item132 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynPat)) (_field1))
            | _ -> invalidOp "Invalid ISynPatTuple wrapper."
        member _.CommaRanges = match _value with | SynPat.Tuple(_, _, _field2, _) -> (List.map span (_field2)) | _ -> invalidOp "Invalid ISynPatTuple wrapper."
        member _.Range = match _value with | SynPat.Tuple(_, _, _, _field3) -> (span (_field3)) | _ -> invalidOp "Invalid ISynPatTuple wrapper."

type private SynPatParenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatParen with
        member _.Pat =
            match _value with
            | SynPat.Paren(_field0, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatParen wrapper."
        member _.Range = match _value with | SynPat.Paren(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatParen wrapper."
        member _.NeedsParentheses =
            match _value with
            | SynPat.Paren(pat = pat) -> pathOf frame.Parent |> Option.forall (fun path -> FSharp.Compiler.Syntax.SynPat.shouldBeParenthesizedInContext path pat)
            | _ -> invalidOp "Invalid parenthesis wrapper."

type private SynPatArrayOrListAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatArrayOrList with
        member _.IsArray = match _value with | SynPat.ArrayOrList(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynPatArrayOrList wrapper."
        member _.ElementPats =
            let mutable occurrence = 0
            match _value with
            | SynPat.ArrayOrList(_, _field1, _) -> (List.map (fun (_item133: FSharp.Compiler.Syntax.SynPat) -> (let child = frame.Child(40, 1, occurrence, (_item133 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynPat)) (_field1))
            | _ -> invalidOp "Invalid ISynPatArrayOrList wrapper."
        member _.Range = match _value with | SynPat.ArrayOrList(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynPatArrayOrList wrapper."

type private SynPatRecordAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatRecord with
        member _.FieldPats =
            let mutable occurrence = 0
            match _value with
            | SynPat.Record(_field0, _) -> (List.map (fun (_item134: FSharp.Compiler.Syntax.NamePatPairField) -> (let child = frame.Child(0, 0, occurrence, (_item134 :> obj)) in occurrence <- occurrence + 1; child.Node :?> INamePatPairField)) (_field0))
            | _ -> invalidOp "Invalid ISynPatRecord wrapper."
        member _.Range = match _value with | SynPat.Record(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatRecord wrapper."

type private SynPatNullAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatNull with
        member _.Range = match _value with | SynPat.Null(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynPatNull wrapper."

type private SynPatOptionalValAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatOptionalVal with
        member _.Ident = match _value with | SynPat.OptionalVal(_field0, _) -> (token (_field0)) | _ -> invalidOp "Invalid ISynPatOptionalVal wrapper."
        member _.Range = match _value with | SynPat.OptionalVal(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatOptionalVal wrapper."

type private SynPatIsInstAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatIsInst with
        member _.Pat =
            match _value with
            | SynPat.IsInst(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatIsInst wrapper."
        member _.Range = match _value with | SynPat.IsInst(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatIsInst wrapper."

type private SynPatQuoteExprAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatQuoteExpr with
        member _.Expr =
            match _value with
            | SynPat.QuoteExpr(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatQuoteExpr wrapper."
        member _.Range = match _value with | SynPat.QuoteExpr(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatQuoteExpr wrapper."

type private SynPatInstanceMemberAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatInstanceMember with
        member _.ThisId =
            match _value with | SynPat.InstanceMember(_field0, _, _, _, _) -> (token (_field0)) | _ -> invalidOp "Invalid ISynPatInstanceMember wrapper."
        member _.MemberId =
            match _value with | SynPat.InstanceMember(_, _field1, _, _, _) -> (token (_field1)) | _ -> invalidOp "Invalid ISynPatInstanceMember wrapper."
        member _.ToolingId =
            match _value with
            | SynPat.InstanceMember(_, _, _field2, _, _) -> (Option.map token (_field2))
            | _ -> invalidOp "Invalid ISynPatInstanceMember wrapper."
        member _.Accessibility =
            match _value with
            | SynPat.InstanceMember(_, _, _, _field3, _) -> (Option.map access (_field3))
            | _ -> invalidOp "Invalid ISynPatInstanceMember wrapper."
        member _.Range =
            match _value with | SynPat.InstanceMember(_, _, _, _, _field4) -> (span (_field4)) | _ -> invalidOp "Invalid ISynPatInstanceMember wrapper."

type private SynPatFromParseErrorAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynPat) =
    inherit SyntaxAdapter(frame)
    interface ISynPatFromParseError with
        member _.Pat =
            match _value with
            | SynPat.FromParseError(_field0, _) -> (owningChild<ISynPat> (frame) 40 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynPatFromParseError wrapper."
        member _.Range = match _value with | SynPat.FromParseError(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynPatFromParseError wrapper."

type private SynRationalConstIntegerAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynRationalConst) =
    inherit SyntaxAdapter(frame)
    interface ISynRationalConstInteger with
        member _.Value = match _value with | SynRationalConst.Integer(_field0, _) -> _field0 | _ -> invalidOp "Invalid ISynRationalConstInteger wrapper."
        member _.Range =
            match _value with | SynRationalConst.Integer(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynRationalConstInteger wrapper."

type private SynRationalConstRationalAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynRationalConst) =
    inherit SyntaxAdapter(frame)
    interface ISynRationalConstRational with
        member _.Numerator =
            match _value with | SynRationalConst.Rational(_field0, _, _, _, _, _) -> _field0 | _ -> invalidOp "Invalid ISynRationalConstRational wrapper."
        member _.NumeratorRange =
            match _value with
            | SynRationalConst.Rational(_, _field1, _, _, _, _) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynRationalConstRational wrapper."
        member _.DivRange =
            match _value with
            | SynRationalConst.Rational(_, _, _field2, _, _, _) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynRationalConstRational wrapper."
        member _.Denominator =
            match _value with | SynRationalConst.Rational(_, _, _, _field3, _, _) -> _field3 | _ -> invalidOp "Invalid ISynRationalConstRational wrapper."
        member _.DenominatorRange =
            match _value with
            | SynRationalConst.Rational(_, _, _, _, _field4, _) -> (span (_field4))
            | _ -> invalidOp "Invalid ISynRationalConstRational wrapper."
        member _.Range =
            match _value with
            | SynRationalConst.Rational(_, _, _, _, _, _field5) -> (span (_field5))
            | _ -> invalidOp "Invalid ISynRationalConstRational wrapper."

type private SynRationalConstNegateAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynRationalConst) =
    inherit SyntaxAdapter(frame)
    interface ISynRationalConstNegate with
        member _.RationalConst =
            match _value with
            | SynRationalConst.Negate(_field0, _) -> (owningChild<ISynRationalConst> (frame) 41 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynRationalConstNegate wrapper."
        member _.Range = match _value with | SynRationalConst.Negate(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynRationalConstNegate wrapper."

type private SynRationalConstParenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynRationalConst) =
    inherit SyntaxAdapter(frame)
    interface ISynRationalConstParen with
        member _.RationalConst =
            match _value with
            | SynRationalConst.Paren(_field0, _) -> (owningChild<ISynRationalConst> (frame) 41 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynRationalConstParen wrapper."
        member _.Range = match _value with | SynRationalConst.Paren(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynRationalConstParen wrapper."

type private SynSimplePatIdAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynSimplePat) =
    inherit SyntaxAdapter(frame)
    interface ISynSimplePatId with
        member _.Ident = match _value with | SynSimplePat.Id(_field0, _, _, _, _, _) -> (token (_field0)) | _ -> invalidOp "Invalid ISynSimplePatId wrapper."
        member _.IsCompilerGenerated = match _value with | SynSimplePat.Id(_, _, _field2, _, _, _) -> _field2 | _ -> invalidOp "Invalid ISynSimplePatId wrapper."
        member _.IsThisVal = match _value with | SynSimplePat.Id(_, _, _, _field3, _, _) -> _field3 | _ -> invalidOp "Invalid ISynSimplePatId wrapper."
        member _.IsOptional = match _value with | SynSimplePat.Id(_, _, _, _, _field4, _) -> _field4 | _ -> invalidOp "Invalid ISynSimplePatId wrapper."
        member _.Range = match _value with | SynSimplePat.Id(_, _, _, _, _, _field5) -> (span (_field5)) | _ -> invalidOp "Invalid ISynSimplePatId wrapper."

type private SynSimplePatTypedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynSimplePat) =
    inherit SyntaxAdapter(frame)
    interface ISynSimplePatTyped with
        member _.Pat =
            match _value with
            | SynSimplePat.Typed(_field0, _, _) -> (owningChild<ISynSimplePat> (frame) 42 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynSimplePatTyped wrapper."
        member _.TargetType =
            match _value with
            | SynSimplePat.Typed(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynSimplePatTyped wrapper."
        member _.Range = match _value with | SynSimplePat.Typed(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynSimplePatTyped wrapper."

type private SynSimplePatAttribAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynSimplePat) =
    inherit SyntaxAdapter(frame)
    interface ISynSimplePatAttrib with
        member _.Pat =
            match _value with
            | SynSimplePat.Attrib(_field0, _, _) -> (owningChild<ISynSimplePat> (frame) 42 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynSimplePatAttrib wrapper."
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynSimplePat.Attrib(_, _field1, _) -> (List.map (fun (_item135: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 1, occurrence, (_item135 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field1))
            | _ -> invalidOp "Invalid ISynSimplePatAttrib wrapper."
        member _.Range = match _value with | SynSimplePat.Attrib(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynSimplePatAttrib wrapper."

type private SynSimplePatsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynSimplePats) =
    inherit SyntaxAdapter(frame)
    interface ISynSimplePats with
        member _.Pats =
            let mutable occurrence = 0
            match _value with
            | SynSimplePats.SimplePats(_field0, _, _) -> (List.map (fun (_item136: FSharp.Compiler.Syntax.SynSimplePat) -> (let child = frame.Child(42, 0, occurrence, (_item136 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynSimplePat)) (_field0))
        member _.CommaRanges = match _value with | SynSimplePats.SimplePats(_, _field1, _) -> (List.map span (_field1))
        member _.Range = match _value with | SynSimplePats.SimplePats(_, _, _field2) -> (span (_field2))

type private SynStaticOptimizationConstraintWhenTyparTyconEqualsTyconAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynStaticOptimizationConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynStaticOptimizationConstraintWhenTyparTyconEqualsTycon with
        member _.Typar =
            match _value with
            | SynStaticOptimizationConstraint.WhenTyparTyconEqualsTycon(_field0, _, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynStaticOptimizationConstraintWhenTyparTyconEqualsTycon wrapper."
        member _.RhsType =
            match _value with
            | SynStaticOptimizationConstraint.WhenTyparTyconEqualsTycon(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynStaticOptimizationConstraintWhenTyparTyconEqualsTycon wrapper."
        member _.Range =
            match _value with
            | SynStaticOptimizationConstraint.WhenTyparTyconEqualsTycon(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynStaticOptimizationConstraintWhenTyparTyconEqualsTycon wrapper."

type private SynStaticOptimizationConstraintWhenTyparIsStructAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynStaticOptimizationConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynStaticOptimizationConstraintWhenTyparIsStruct with
        member _.Typar =
            match _value with
            | SynStaticOptimizationConstraint.WhenTyparIsStruct(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynStaticOptimizationConstraintWhenTyparIsStruct wrapper."
        member _.Range =
            match _value with
            | SynStaticOptimizationConstraint.WhenTyparIsStruct(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynStaticOptimizationConstraintWhenTyparIsStruct wrapper."

type private SynTupleTypeSegmentTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTupleTypeSegment) =
    inherit SyntaxAdapter(frame)
    interface ISynTupleTypeSegmentType with
        member _.TypeName =
            match _value with
            | SynTupleTypeSegment.Type(_field0) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTupleTypeSegmentType wrapper."

type private SynTupleTypeSegmentStarAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTupleTypeSegment) =
    inherit SyntaxAdapter(frame)
    interface ISynTupleTypeSegmentStar with
        member _.Range = match _value with | SynTupleTypeSegment.Star(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTupleTypeSegmentStar wrapper."

type private SynTupleTypeSegmentSlashAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTupleTypeSegment) =
    inherit SyntaxAdapter(frame)
    interface ISynTupleTypeSegmentSlash with
        member _.Range = match _value with | SynTupleTypeSegment.Slash(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTupleTypeSegmentSlash wrapper."

type private SynTyparAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypar) =
    inherit SyntaxAdapter(frame)
    interface ISynTypar with
        member _.Ident = match _value with | SynTypar(_field0, _, _) -> (token (_field0))
        member _.StaticReq =
            match _value with
            | SynTypar(_, _field1, _) -> (match _field1 with | FSharp.Compiler.Syntax.TyparStaticReq.None -> FSharp.Analyzers.TyparStaticReq.None | FSharp.Compiler.Syntax.TyparStaticReq.HeadType -> FSharp.Analyzers.TyparStaticReq.HeadType)
        member _.IsCompGen = match _value with | SynTypar(_, _, _field2) -> _field2

type private SynTyparDeclAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTyparDecl) =
    inherit SyntaxAdapter(frame)
    interface ISynTyparDecl with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynTyparDecl(_field0, _, _, _) -> (List.map (fun (_item137: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item137 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.Typar = match _value with | SynTyparDecl(_, _field1, _, _) -> (owningChild<ISynTypar> (frame) 46 1 0 (_field1 :> obj))
        member _.IntersectionConstraints =
            let mutable occurrence = 0
            match _value with
            | SynTyparDecl(_, _, _field2, _) -> (List.map (fun (_item138: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 2, occurrence, (_item138 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field2))
        member _.AmpersandRanges = match _value with | SynTyparDecl(_, _, _, _field3) -> (List.map span (_field3.AmpersandRanges))

type private SynTyparDeclsPostfixListAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTyparDecls) =
    inherit SyntaxAdapter(frame)
    interface ISynTyparDeclsPostfixList with
        member _.Decls =
            let mutable occurrence = 0
            match _value with
            | SynTyparDecls.PostfixList(_field0, _, _) -> (List.map (fun (_item139: FSharp.Compiler.Syntax.SynTyparDecl) -> (let child = frame.Child(47, 0, occurrence, (_item139 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTyparDecl)) (_field0))
            | _ -> invalidOp "Invalid ISynTyparDeclsPostfixList wrapper."
        member _.Constraints =
            let mutable occurrence = 0
            match _value with
            | SynTyparDecls.PostfixList(_, _field1, _) -> (List.map (fun (_item140: FSharp.Compiler.Syntax.SynTypeConstraint) -> (let child = frame.Child(50, 1, occurrence, (_item140 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTypeConstraint)) (_field1))
            | _ -> invalidOp "Invalid ISynTyparDeclsPostfixList wrapper."
        member _.Range =
            match _value with | SynTyparDecls.PostfixList(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTyparDeclsPostfixList wrapper."

type private SynTyparDeclsPrefixListAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTyparDecls) =
    inherit SyntaxAdapter(frame)
    interface ISynTyparDeclsPrefixList with
        member _.Decls =
            let mutable occurrence = 0
            match _value with
            | SynTyparDecls.PrefixList(_field0, _) -> (List.map (fun (_item141: FSharp.Compiler.Syntax.SynTyparDecl) -> (let child = frame.Child(47, 0, occurrence, (_item141 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTyparDecl)) (_field0))
            | _ -> invalidOp "Invalid ISynTyparDeclsPrefixList wrapper."
        member _.Range =
            match _value with | SynTyparDecls.PrefixList(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTyparDeclsPrefixList wrapper."

type private SynTyparDeclsSinglePrefixAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTyparDecls) =
    inherit SyntaxAdapter(frame)
    interface ISynTyparDeclsSinglePrefix with
        member _.Decl =
            match _value with
            | SynTyparDecls.SinglePrefix(_field0, _) -> (owningChild<ISynTyparDecl> (frame) 47 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTyparDeclsSinglePrefix wrapper."
        member _.Range =
            match _value with | SynTyparDecls.SinglePrefix(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTyparDeclsSinglePrefix wrapper."

type private SynTypeLongIdentAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeLongIdent with
        member _.LongDotId = match _value with | SynType.LongIdent(_field0) -> (longIdentifier (_field0)) | _ -> invalidOp "Invalid ISynTypeLongIdent wrapper."

type private SynTypeAppAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeApp with
        member _.TypeName =
            match _value with
            | SynType.App(_field0, _, _, _, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeApp wrapper."
        member _.LessRange =
            match _value with | SynType.App(_, _field1, _, _, _, _, _) -> (Option.map span (_field1)) | _ -> invalidOp "Invalid ISynTypeApp wrapper."
        member _.TypeArgs =
            let mutable occurrence = 0
            match _value with
            | SynType.App(_, _, _field2, _, _, _, _) -> (List.map (fun (_item142: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 2, occurrence, (_item142 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field2))
            | _ -> invalidOp "Invalid ISynTypeApp wrapper."
        member _.CommaRanges =
            match _value with | SynType.App(_, _, _, _field3, _, _, _) -> (List.map span (_field3)) | _ -> invalidOp "Invalid ISynTypeApp wrapper."
        member _.GreaterRange =
            match _value with | SynType.App(_, _, _, _, _field4, _, _) -> (Option.map span (_field4)) | _ -> invalidOp "Invalid ISynTypeApp wrapper."
        member _.IsPostfix = match _value with | SynType.App(_, _, _, _, _, _field5, _) -> _field5 | _ -> invalidOp "Invalid ISynTypeApp wrapper."
        member _.Range = match _value with | SynType.App(_, _, _, _, _, _, _field6) -> (span (_field6)) | _ -> invalidOp "Invalid ISynTypeApp wrapper."

type private SynTypeLongIdentAppAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeLongIdentApp with
        member _.TypeName =
            match _value with
            | SynType.LongIdentApp(_field0, _, _, _, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeLongIdentApp wrapper."
        member _.LongDotId =
            match _value with
            | SynType.LongIdentApp(_, _field1, _, _, _, _, _) -> (longIdentifier (_field1))
            | _ -> invalidOp "Invalid ISynTypeLongIdentApp wrapper."
        member _.LessRange =
            match _value with
            | SynType.LongIdentApp(_, _, _field2, _, _, _, _) -> (Option.map span (_field2))
            | _ -> invalidOp "Invalid ISynTypeLongIdentApp wrapper."
        member _.TypeArgs =
            let mutable occurrence = 0
            match _value with
            | SynType.LongIdentApp(_, _, _, _field3, _, _, _) -> (List.map (fun (_item143: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 3, occurrence, (_item143 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field3))
            | _ -> invalidOp "Invalid ISynTypeLongIdentApp wrapper."
        member _.CommaRanges =
            match _value with
            | SynType.LongIdentApp(_, _, _, _, _field4, _, _) -> (List.map span (_field4))
            | _ -> invalidOp "Invalid ISynTypeLongIdentApp wrapper."
        member _.GreaterRange =
            match _value with
            | SynType.LongIdentApp(_, _, _, _, _, _field5, _) -> (Option.map span (_field5))
            | _ -> invalidOp "Invalid ISynTypeLongIdentApp wrapper."
        member _.Range =
            match _value with | SynType.LongIdentApp(_, _, _, _, _, _, _field6) -> (span (_field6)) | _ -> invalidOp "Invalid ISynTypeLongIdentApp wrapper."

type private SynTypeTupleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeTuple with
        member _.IsStruct = match _value with | SynType.Tuple(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynTypeTuple wrapper."
        member _.Path =
            let mutable occurrence = 0
            match _value with
            | SynType.Tuple(_, _field1, _) -> (List.map (fun (_item144: FSharp.Compiler.Syntax.SynTupleTypeSegment) -> (let child = frame.Child(45, 1, occurrence, (_item144 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTupleTypeSegment)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeTuple wrapper."
        member _.Range = match _value with | SynType.Tuple(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeTuple wrapper."

type private SynTypeAnonRecdAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeAnonRecd with
        member _.IsStruct = match _value with | SynType.AnonRecd(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynTypeAnonRecd wrapper."
        member _.Fields =
            let mutable occurrence = 0
            match _value with
            | SynType.AnonRecd(_, _field1, _) -> (List.map (fun (_item145: (FSharp.Compiler.Syntax.Ident * FSharp.Compiler.Syntax.SynType)) -> (let (_item146, _item147) = _item145 in ((token (_item146)), (let child = frame.Child(49, 1, occurrence, (_item147 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)))) (_field1))
            | _ -> invalidOp "Invalid ISynTypeAnonRecd wrapper."
        member _.Range = match _value with | SynType.AnonRecd(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeAnonRecd wrapper."

type private SynTypeArrayAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeArray with
        member _.Rank = match _value with | SynType.Array(_field0, _, _) -> _field0 | _ -> invalidOp "Invalid ISynTypeArray wrapper."
        member _.ElementType =
            match _value with
            | SynType.Array(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeArray wrapper."
        member _.Range = match _value with | SynType.Array(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeArray wrapper."

type private SynTypeFunAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeFun with
        member _.ArgType =
            match _value with
            | SynType.Fun(_field0, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeFun wrapper."
        member _.ReturnType =
            match _value with
            | SynType.Fun(_, _field1, _, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeFun wrapper."
        member _.Range = match _value with | SynType.Fun(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeFun wrapper."
        member _.ArrowRange = match _value with | SynType.Fun(_, _, _, _field3) -> (span (_field3.ArrowRange)) | _ -> invalidOp "Invalid ISynTypeFun wrapper."

type private SynTypeVarAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeVar with
        member _.Typar =
            match _value with
            | SynType.Var(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeVar wrapper."
        member _.Range = match _value with | SynType.Var(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeVar wrapper."

type private SynTypeAnonAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeAnon with
        member _.Range = match _value with | SynType.Anon(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTypeAnon wrapper."

type private SynTypeWithGlobalConstraintsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeWithGlobalConstraints with
        member _.TypeName =
            match _value with
            | SynType.WithGlobalConstraints(_field0, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeWithGlobalConstraints wrapper."
        member _.Constraints =
            let mutable occurrence = 0
            match _value with
            | SynType.WithGlobalConstraints(_, _field1, _) -> (List.map (fun (_item148: FSharp.Compiler.Syntax.SynTypeConstraint) -> (let child = frame.Child(50, 1, occurrence, (_item148 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTypeConstraint)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeWithGlobalConstraints wrapper."
        member _.Range =
            match _value with
            | SynType.WithGlobalConstraints(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeWithGlobalConstraints wrapper."

type private SynTypeHashConstraintAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeHashConstraint with
        member _.InnerType =
            match _value with
            | SynType.HashConstraint(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeHashConstraint wrapper."
        member _.Range = match _value with | SynType.HashConstraint(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeHashConstraint wrapper."

type private SynTypeMeasurePowerAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeMeasurePower with
        member _.BaseMeasure =
            match _value with
            | SynType.MeasurePower(_field0, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeMeasurePower wrapper."
        member _.Exponent =
            match _value with
            | SynType.MeasurePower(_, _field1, _) -> (owningChild<ISynRationalConst> (frame) 41 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeMeasurePower wrapper."
        member _.Range = match _value with | SynType.MeasurePower(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeMeasurePower wrapper."

type private SynTypeStaticConstantAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeStaticConstant with
        member _.Constant =
            match _value with
            | SynType.StaticConstant(_field0, _) -> (owningChild<ISynConst> (frame) 13 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeStaticConstant wrapper."
        member _.Range = match _value with | SynType.StaticConstant(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeStaticConstant wrapper."

type private SynTypeStaticConstantNullAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeStaticConstantNull with
        member _.Range =
            match _value with | SynType.StaticConstantNull(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTypeStaticConstantNull wrapper."

type private SynTypeStaticConstantExprAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeStaticConstantExpr with
        member _.Expr =
            match _value with
            | SynType.StaticConstantExpr(_field0, _) -> (owningChild<ISynExpr> (frame) 18 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeStaticConstantExpr wrapper."
        member _.Range =
            match _value with | SynType.StaticConstantExpr(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeStaticConstantExpr wrapper."

type private SynTypeStaticConstantNamedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeStaticConstantNamed with
        member _.Ident =
            match _value with
            | SynType.StaticConstantNamed(_field0, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeStaticConstantNamed wrapper."
        member _.Value =
            match _value with
            | SynType.StaticConstantNamed(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeStaticConstantNamed wrapper."
        member _.Range =
            match _value with | SynType.StaticConstantNamed(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeStaticConstantNamed wrapper."

type private SynTypeWithNullAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeWithNull with
        member _.InnerType =
            match _value with
            | SynType.WithNull(_field0, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeWithNull wrapper."
        member _.Ambivalent = match _value with | SynType.WithNull(_, _field1, _, _) -> _field1 | _ -> invalidOp "Invalid ISynTypeWithNull wrapper."
        member _.Range = match _value with | SynType.WithNull(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeWithNull wrapper."
        member _.BarRange =
            match _value with | SynType.WithNull(_, _, _, _field3) -> (span (_field3.BarRange)) | _ -> invalidOp "Invalid ISynTypeWithNull wrapper."

type private SynTypeParenAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeParen with
        member _.InnerType =
            match _value with
            | SynType.Paren(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeParen wrapper."
        member _.Range = match _value with | SynType.Paren(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeParen wrapper."

type private SynTypeSignatureParameterAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeSignatureParameter with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynType.SignatureParameter(_field0, _, _, _, _) -> (List.map (fun (_item149: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item149 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
            | _ -> invalidOp "Invalid ISynTypeSignatureParameter wrapper."
        member _.Optional =
            match _value with | SynType.SignatureParameter(_, _field1, _, _, _) -> _field1 | _ -> invalidOp "Invalid ISynTypeSignatureParameter wrapper."
        member _.Id =
            match _value with
            | SynType.SignatureParameter(_, _, _field2, _, _) -> (Option.map token (_field2))
            | _ -> invalidOp "Invalid ISynTypeSignatureParameter wrapper."
        member _.UsedType =
            match _value with
            | SynType.SignatureParameter(_, _, _, _field3, _) -> (owningChild<ISynType> (frame) 49 3 0 (_field3 :> obj))
            | _ -> invalidOp "Invalid ISynTypeSignatureParameter wrapper."
        member _.Range =
            match _value with
            | SynType.SignatureParameter(_, _, _, _, _field4) -> (span (_field4))
            | _ -> invalidOp "Invalid ISynTypeSignatureParameter wrapper."

type private SynTypeOrAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeOr with
        member _.LhsType =
            match _value with
            | SynType.Or(_field0, _, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeOr wrapper."
        member _.RhsType =
            match _value with
            | SynType.Or(_, _field1, _, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeOr wrapper."
        member _.Range = match _value with | SynType.Or(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeOr wrapper."
        member _.OrKeyword = match _value with | SynType.Or(_, _, _, _field3) -> (span (_field3.OrKeyword)) | _ -> invalidOp "Invalid ISynTypeOr wrapper."

type private SynTypeFromParseErrorAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeFromParseError with
        member _.Range = match _value with | SynType.FromParseError(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTypeFromParseError wrapper."

type private SynTypeIntersectionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynType) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeIntersection with
        member _.Typar =
            let mutable occurrence = 0
            match _value with
            | SynType.Intersection(_field0, _, _, _) -> (Option.map (fun (_item150: FSharp.Compiler.Syntax.SynTypar) -> (let child = frame.Child(46, 0, occurrence, (_item150 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTypar)) (_field0))
            | _ -> invalidOp "Invalid ISynTypeIntersection wrapper."
        member _.Types =
            let mutable occurrence = 0
            match _value with
            | SynType.Intersection(_, _field1, _, _) -> (List.map (fun (_item151: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 1, occurrence, (_item151 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeIntersection wrapper."
        member _.Range = match _value with | SynType.Intersection(_, _, _field2, _) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeIntersection wrapper."
        member _.AmpersandRanges =
            match _value with
            | SynType.Intersection(_, _, _, _field3) -> (List.map span (_field3.AmpersandRanges))
            | _ -> invalidOp "Invalid ISynTypeIntersection wrapper."

type private SynTypeConstraintWhereTyparIsValueTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparIsValueType with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparIsValueType(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsValueType wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparIsValueType(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsValueType wrapper."

type private SynTypeConstraintWhereTyparIsReferenceTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparIsReferenceType with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparIsReferenceType(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsReferenceType wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparIsReferenceType(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsReferenceType wrapper."

type private SynTypeConstraintWhereTyparIsUnmanagedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparIsUnmanaged with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparIsUnmanaged(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsUnmanaged wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparIsUnmanaged(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsUnmanaged wrapper."

type private SynTypeConstraintWhereTyparSupportsNullAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparSupportsNull with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparSupportsNull(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSupportsNull wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparSupportsNull(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSupportsNull wrapper."

type private SynTypeConstraintWhereTyparNotSupportsNullAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparNotSupportsNull with
        member _.GenericName =
            match _value with
            | SynTypeConstraint.WhereTyparNotSupportsNull(_field0, _, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparNotSupportsNull wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparNotSupportsNull(_, _field1, _) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparNotSupportsNull wrapper."
        member _.ColonRange =
            match _value with
            | SynTypeConstraint.WhereTyparNotSupportsNull(_, _, _field2) -> (span (_field2.ColonRange))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparNotSupportsNull wrapper."
        member _.NotRange =
            match _value with
            | SynTypeConstraint.WhereTyparNotSupportsNull(_, _, _field2) -> (span (_field2.NotRange))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparNotSupportsNull wrapper."

type private SynTypeConstraintWhereTyparIsComparableAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparIsComparable with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparIsComparable(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsComparable wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparIsComparable(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsComparable wrapper."

type private SynTypeConstraintWhereTyparIsEquatableAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparIsEquatable with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparIsEquatable(_field0, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsEquatable wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparIsEquatable(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsEquatable wrapper."

type private SynTypeConstraintWhereTyparDefaultsToTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparDefaultsToType with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparDefaultsToType(_field0, _, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparDefaultsToType wrapper."
        member _.TypeName =
            match _value with
            | SynTypeConstraint.WhereTyparDefaultsToType(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparDefaultsToType wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparDefaultsToType(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparDefaultsToType wrapper."

type private SynTypeConstraintWhereTyparSubtypeOfTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparSubtypeOfType with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparSubtypeOfType(_field0, _, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSubtypeOfType wrapper."
        member _.TypeName =
            match _value with
            | SynTypeConstraint.WhereTyparSubtypeOfType(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSubtypeOfType wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparSubtypeOfType(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSubtypeOfType wrapper."

type private SynTypeConstraintWhereTyparSupportsMemberAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparSupportsMember with
        member _.Typars =
            match _value with
            | SynTypeConstraint.WhereTyparSupportsMember(_field0, _, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSupportsMember wrapper."
        member _.MemberSig =
            match _value with
            | SynTypeConstraint.WhereTyparSupportsMember(_, _field1, _) -> (owningChild<ISynMemberSig> (frame) 34 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSupportsMember wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparSupportsMember(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparSupportsMember wrapper."

type private SynTypeConstraintWhereTyparIsEnumAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparIsEnum with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparIsEnum(_field0, _, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsEnum wrapper."
        member _.TypeArgs =
            let mutable occurrence = 0
            match _value with
            | SynTypeConstraint.WhereTyparIsEnum(_, _field1, _) -> (List.map (fun (_item152: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 1, occurrence, (_item152 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsEnum wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparIsEnum(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsEnum wrapper."

type private SynTypeConstraintWhereTyparIsDelegateAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereTyparIsDelegate with
        member _.Typar =
            match _value with
            | SynTypeConstraint.WhereTyparIsDelegate(_field0, _, _) -> (owningChild<ISynTypar> (frame) 46 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsDelegate wrapper."
        member _.TypeArgs =
            let mutable occurrence = 0
            match _value with
            | SynTypeConstraint.WhereTyparIsDelegate(_, _field1, _) -> (List.map (fun (_item153: FSharp.Compiler.Syntax.SynType) -> (let child = frame.Child(49, 1, occurrence, (_item153 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsDelegate wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereTyparIsDelegate(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereTyparIsDelegate wrapper."

type private SynTypeConstraintWhereSelfConstrainedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeConstraint) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeConstraintWhereSelfConstrained with
        member _.SelfConstraint =
            match _value with
            | SynTypeConstraint.WhereSelfConstrained(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereSelfConstrained wrapper."
        member _.Range =
            match _value with
            | SynTypeConstraint.WhereSelfConstrained(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeConstraintWhereSelfConstrained wrapper."

type private SynTypeDefnAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefn) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefn with
        member _.TypeInfo = match _value with | SynTypeDefn(_field0, _, _, _, _, _) -> (owningChild<ISynComponentInfo> (frame) 12 0 0 (_field0 :> obj))
        member _.TypeRepr = match _value with | SynTypeDefn(_, _field1, _, _, _, _) -> (owningChild<ISynTypeDefnRepr> (frame) 53 1 0 (_field1 :> obj))
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefn(_, _, _field2, _, _, _) -> (List.map (fun (_item154: FSharp.Compiler.Syntax.SynMemberDefn) -> (let child = frame.Child(32, 2, occurrence, (_item154 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberDefn)) (_field2))
        member _.ImplicitConstructor =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefn(_, _, _, _field3, _, _) -> (Option.map (fun (_item155: FSharp.Compiler.Syntax.SynMemberDefn) -> (let child = frame.Child(32, 3, occurrence, (_item155 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberDefn)) (_field3))
        member _.Range = match _value with | SynTypeDefn(_, _, _, _, _field4, _) -> (span (_field4))
        member _.LeadingKeyword =
            match _value with
            | SynTypeDefn(_, _, _, _, _, _field5) -> AnalyzerSymbolAdapters.SynTypeDefnLeadingKeyword(Some frame, frame.Projection, _field5.LeadingKeyword)
        member _.EqualsRange = match _value with | SynTypeDefn(_, _, _, _, _, _field5) -> (Option.map span (_field5.EqualsRange))
        member _.WithKeyword = match _value with | SynTypeDefn(_, _, _, _, _, _field5) -> (Option.map span (_field5.WithKeyword))

type private SynTypeDefnKindUnspecifiedAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindUnspecified

type private SynTypeDefnKindClassAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindClass

type private SynTypeDefnKindInterfaceAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindInterface

type private SynTypeDefnKindStructAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindStruct

type private SynTypeDefnKindRecordAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindRecord

type private SynTypeDefnKindUnionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindUnion

type private SynTypeDefnKindAbbrevAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindAbbrev

type private SynTypeDefnKindOpaqueAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindOpaque

type private SynTypeDefnKindAugmentationAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindAugmentation with
        member _.WithKeyword =
            match _value with | SynTypeDefnKind.Augmentation(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTypeDefnKindAugmentation wrapper."

type private SynTypeDefnKindILAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindIL

type private SynTypeDefnKindDelegateAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnKind) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnKindDelegate with
        member _.Signature =
            match _value with
            | SynTypeDefnKind.Delegate(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnKindDelegate wrapper."
        member _.SignatureInfo =
            match _value with
            | SynTypeDefnKind.Delegate(_, _field1) -> (owningChild<ISynValInfo> (frame) 61 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnKindDelegate wrapper."

type private SynTypeDefnReprObjectModelAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnReprObjectModel with
        member _.Kind =
            match _value with
            | SynTypeDefnRepr.ObjectModel(_field0, _, _) -> (owningChild<ISynTypeDefnKind> (frame) 52 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnReprObjectModel wrapper."
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnRepr.ObjectModel(_, _field1, _) -> (List.map (fun (_item156: FSharp.Compiler.Syntax.SynMemberDefn) -> (let child = frame.Child(32, 1, occurrence, (_item156 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberDefn)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeDefnReprObjectModel wrapper."
        member _.Range =
            match _value with | SynTypeDefnRepr.ObjectModel(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeDefnReprObjectModel wrapper."

type private SynTypeDefnReprSimpleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnReprSimple with
        member _.SimpleRepr =
            match _value with
            | SynTypeDefnRepr.Simple(_field0, _) -> (owningChild<ISynTypeDefnSimpleRepr> (frame) 56 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnReprSimple wrapper."
        member _.Range = match _value with | SynTypeDefnRepr.Simple(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeDefnReprSimple wrapper."

type private SynTypeDefnReprExceptionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnReprException with
        member _.ExnRepr =
            match _value with
            | SynTypeDefnRepr.Exception(_field0) -> (owningChild<ISynExceptionDefnRepr> (frame) 16 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnReprException wrapper."

type private SynTypeDefnSigAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSig) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSig with
        member _.TypeInfo = match _value with | SynTypeDefnSig(_field0, _, _, _, _) -> (owningChild<ISynComponentInfo> (frame) 12 0 0 (_field0 :> obj))
        member _.TypeRepr = match _value with | SynTypeDefnSig(_, _field1, _, _, _) -> (owningChild<ISynTypeDefnSigRepr> (frame) 55 1 0 (_field1 :> obj))
        member _.Members =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSig(_, _, _field2, _, _) -> (List.map (fun (_item157: FSharp.Compiler.Syntax.SynMemberSig) -> (let child = frame.Child(34, 2, occurrence, (_item157 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberSig)) (_field2))
        member _.Range = match _value with | SynTypeDefnSig(_, _, _, _field3, _) -> (span (_field3))
        member _.LeadingKeyword =
            match _value with
            | SynTypeDefnSig(_, _, _, _, _field4) -> AnalyzerSymbolAdapters.SynTypeDefnLeadingKeyword(Some frame, frame.Projection, _field4.LeadingKeyword)
        member _.EqualsRange = match _value with | SynTypeDefnSig(_, _, _, _, _field4) -> (Option.map span (_field4.EqualsRange))
        member _.WithKeyword = match _value with | SynTypeDefnSig(_, _, _, _, _field4) -> (Option.map span (_field4.WithKeyword))

type private SynTypeDefnSigReprObjectModelAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSigRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSigReprObjectModel with
        member _.Kind =
            match _value with
            | SynTypeDefnSigRepr.ObjectModel(_field0, _, _) -> (owningChild<ISynTypeDefnKind> (frame) 52 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnSigReprObjectModel wrapper."
        member _.MemberSigs =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSigRepr.ObjectModel(_, _field1, _) -> (List.map (fun (_item158: FSharp.Compiler.Syntax.SynMemberSig) -> (let child = frame.Child(34, 1, occurrence, (_item158 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberSig)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeDefnSigReprObjectModel wrapper."
        member _.Range =
            match _value with
            | SynTypeDefnSigRepr.ObjectModel(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeDefnSigReprObjectModel wrapper."

type private SynTypeDefnSigReprSimpleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSigRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSigReprSimple with
        member _.Repr =
            match _value with
            | SynTypeDefnSigRepr.Simple(_field0, _) -> (owningChild<ISynTypeDefnSimpleRepr> (frame) 56 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnSigReprSimple wrapper."
        member _.Range =
            match _value with | SynTypeDefnSigRepr.Simple(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeDefnSigReprSimple wrapper."

type private SynTypeDefnSigReprExceptionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSigRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSigReprException with
        member _.Repr =
            match _value with
            | SynTypeDefnSigRepr.Exception(_field0) -> (owningChild<ISynExceptionDefnRepr> (frame) 16 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnSigReprException wrapper."

type private SynTypeDefnSimpleReprUnionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprUnion with
        member _.Accessibility =
            match _value with
            | SynTypeDefnSimpleRepr.Union(_field0, _, _) -> (Option.map access (_field0))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprUnion wrapper."
        member _.UnionCases =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSimpleRepr.Union(_, _field1, _) -> (List.map (fun (_item159: FSharp.Compiler.Syntax.SynUnionCase) -> (let child = frame.Child(58, 1, occurrence, (_item159 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynUnionCase)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprUnion wrapper."
        member _.Range =
            match _value with | SynTypeDefnSimpleRepr.Union(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprUnion wrapper."

type private SynTypeDefnSimpleReprEnumAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprEnum with
        member _.Cases =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSimpleRepr.Enum(_field0, _) -> (List.map (fun (_item160: FSharp.Compiler.Syntax.SynEnumCase) -> (let child = frame.Child(14, 0, occurrence, (_item160 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynEnumCase)) (_field0))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprEnum wrapper."
        member _.Range =
            match _value with | SynTypeDefnSimpleRepr.Enum(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprEnum wrapper."

type private SynTypeDefnSimpleReprRecordAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprRecord with
        member _.Accessibility =
            match _value with
            | SynTypeDefnSimpleRepr.Record(_field0, _, _) -> (Option.map access (_field0))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprRecord wrapper."
        member _.RecordFieldsAndSpreads =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSimpleRepr.Record(_, _field1, _) -> (List.map (fun (_item161: FSharp.Compiler.Syntax.SynFieldOrSpread) -> (let child = frame.Child(25, 1, occurrence, (_item161 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynFieldOrSpread)) (_field1))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprRecord wrapper."
        member _.Range =
            match _value with | SynTypeDefnSimpleRepr.Record(_, _, _field2) -> (span (_field2)) | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprRecord wrapper."

type private SynTypeDefnSimpleReprGeneralAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprGeneral with
        member _.Kind =
            match _value with
            | SynTypeDefnSimpleRepr.General(_field0, _, _, _, _, _, _, _) -> (owningChild<ISynTypeDefnKind> (frame) 52 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."
        member _.Inherits =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSimpleRepr.General(_, _field1, _, _, _, _, _, _) -> (List.map (fun (_item162: (FSharp.Compiler.Syntax.SynType * FSharp.Compiler.Text.Range * (FSharp.Compiler.Syntax.Ident) option)) -> (let (_item163, _item164, _item165) = _item162 in ((let child = frame.Child(49, 1, occurrence, (_item163 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynType), (span (_item164)), (Option.map token (_item165))))) (_field1))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."
        member _.Slotsigs =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSimpleRepr.General(_, _, _field2, _, _, _, _, _) -> (List.map (fun (_item166: (FSharp.Compiler.Syntax.SynValSig * FSharp.Compiler.Syntax.SynMemberFlags)) -> (let (_item167, _item168) = _item166 in ((let child = frame.Child(62, 2, occurrence, (_item167 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynValSig), (let child = frame.Child(33, 2, occurrence, (_item168 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberFlags)))) (_field2))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."
        member _.Fields =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSimpleRepr.General(_, _, _, _field3, _, _, _, _) -> (List.map (fun (_item169: FSharp.Compiler.Syntax.SynField) -> (let child = frame.Child(24, 3, occurrence, (_item169 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynField)) (_field3))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."
        member _.IsConcrete =
            match _value with
            | SynTypeDefnSimpleRepr.General(_, _, _, _, _field4, _, _, _) -> _field4
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."
        member _.IsIncrClass =
            match _value with
            | SynTypeDefnSimpleRepr.General(_, _, _, _, _, _field5, _, _) -> _field5
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."
        member _.ImplicitCtorSynPats =
            let mutable occurrence = 0
            match _value with
            | SynTypeDefnSimpleRepr.General(_, _, _, _, _, _, _field6, _) -> (Option.map (fun (_item170: FSharp.Compiler.Syntax.SynPat) -> (let child = frame.Child(40, 6, occurrence, (_item170 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynPat)) (_field6))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."
        member _.Range =
            match _value with
            | SynTypeDefnSimpleRepr.General(_, _, _, _, _, _, _, _field7) -> (span (_field7))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprGeneral wrapper."

type private SynTypeDefnSimpleReprLibraryOnlyILAssemblyAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprLibraryOnlyILAssembly with
        member _.Range =
            match _value with
            | SynTypeDefnSimpleRepr.LibraryOnlyILAssembly(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprLibraryOnlyILAssembly wrapper."

type private SynTypeDefnSimpleReprTypeAbbrevAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprTypeAbbrev with
        member _.Detail =
            match _value with
            | SynTypeDefnSimpleRepr.TypeAbbrev(_field0, _, _) -> (match _field0 with | FSharp.Compiler.Syntax.ParserDetail.Ok -> FSharp.Analyzers.ParserDetail.Ok | FSharp.Compiler.Syntax.ParserDetail.ErrorRecovery -> FSharp.Analyzers.ParserDetail.ErrorRecovery)
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprTypeAbbrev wrapper."
        member _.RhsType =
            match _value with
            | SynTypeDefnSimpleRepr.TypeAbbrev(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprTypeAbbrev wrapper."
        member _.Range =
            match _value with
            | SynTypeDefnSimpleRepr.TypeAbbrev(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprTypeAbbrev wrapper."

type private SynTypeDefnSimpleReprNoneAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprNone with
        member _.Range =
            match _value with | SynTypeDefnSimpleRepr.None(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprNone wrapper."

type private SynTypeDefnSimpleReprExceptionAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeDefnSimpleReprException with
        member _.ExnRepr =
            match _value with
            | SynTypeDefnSimpleRepr.Exception(_field0) -> (owningChild<ISynExceptionDefnRepr> (frame) 16 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynTypeDefnSimpleReprException wrapper."

type private SynTypeSpreadAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynTypeSpread) =
    inherit SyntaxAdapter(frame)
    interface ISynTypeSpread with
        member _.SpreadRange = match _value with | SynTypeSpread(_field0, _, _) -> (span (_field0))
        member _.Ty = match _value with | SynTypeSpread(_, _field1, _) -> (owningChild<ISynType> (frame) 49 1 0 (_field1 :> obj))
        member _.Range = match _value with | SynTypeSpread(_, _, _field2) -> (span (_field2))

type private SynUnionCaseAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynUnionCase) =
    inherit SyntaxAdapter(frame)
    interface ISynUnionCase with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynUnionCase(_field0, _, _, _, _, _, _) -> (List.map (fun (_item171: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item171 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.Ident = match _value with | SynUnionCase(_, _field1, _, _, _, _, _) -> (identifier (_field1))
        member _.CaseType = match _value with | SynUnionCase(_, _, _field2, _, _, _, _) -> (owningChild<ISynUnionCaseKind> (frame) 59 2 0 (_field2 :> obj))
        member _.XmlDoc = match _value with | SynUnionCase(_, _, _, _field3, _, _, _) -> (xml (_field3))
        member _.Accessibility = match _value with | SynUnionCase(_, _, _, _, _field4, _, _) -> (Option.map access (_field4))
        member _.Range = match _value with | SynUnionCase(_, _, _, _, _, _field5, _) -> (span (_field5))
        member _.BarRange = match _value with | SynUnionCase(_, _, _, _, _, _, _field6) -> (Option.map span (_field6.BarRange))
        member _.OfKeyword = match _value with | SynUnionCase(_, _, _, _, _, _, _field6) -> (Option.map span (_field6.OfKeyword))

type private SynUnionCaseKindFieldsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynUnionCaseKind) =
    inherit SyntaxAdapter(frame)
    interface ISynUnionCaseKindFields with
        member _.Fields =
            let mutable occurrence = 0
            match _value with
            | SynUnionCaseKind.Fields(_field0) -> (List.map (fun (_item172: FSharp.Compiler.Syntax.SynField) -> (let child = frame.Child(24, 0, occurrence, (_item172 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynField)) (_field0))
            | _ -> invalidOp "Invalid ISynUnionCaseKindFields wrapper."

type private SynUnionCaseKindFullTypeAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynUnionCaseKind) =
    inherit SyntaxAdapter(frame)
    interface ISynUnionCaseKindFullType with
        member _.FullType =
            match _value with
            | SynUnionCaseKind.FullType(_field0, _) -> (owningChild<ISynType> (frame) 49 0 0 (_field0 :> obj))
            | _ -> invalidOp "Invalid ISynUnionCaseKindFullType wrapper."
        member _.FullTypeInfo =
            match _value with
            | SynUnionCaseKind.FullType(_, _field1) -> (owningChild<ISynValInfo> (frame) 61 1 0 (_field1 :> obj))
            | _ -> invalidOp "Invalid ISynUnionCaseKindFullType wrapper."

type private SynValDataAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynValData) =
    inherit SyntaxAdapter(frame)
    interface ISynValData with
        member _.MemberFlags =
            let mutable occurrence = 0
            match _value with
            | SynValData(_field0, _, _) -> (Option.map (fun (_item173: FSharp.Compiler.Syntax.SynMemberFlags) -> (let child = frame.Child(33, 0, occurrence, (_item173 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynMemberFlags)) (_field0))
        member _.ValInfo = match _value with | SynValData(_, _field1, _) -> (owningChild<ISynValInfo> (frame) 61 1 0 (_field1 :> obj))
        member _.ThisIdOpt = match _value with | SynValData(_, _, _field2) -> (Option.map token (_field2))

type private SynValInfoAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynValInfo) =
    inherit SyntaxAdapter(frame)
    interface ISynValInfo with
        member _.CurriedArgInfos =
            let mutable occurrence = 0
            match _value with
            | SynValInfo(_field0, _) -> (List.map (fun (_item174: (FSharp.Compiler.Syntax.SynArgInfo) list) -> (List.map (fun (_item175: FSharp.Compiler.Syntax.SynArgInfo) -> (let child = frame.Child(6, 0, occurrence, (_item175 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynArgInfo)) (_item174))) (_field0))
        member _.ReturnInfo = match _value with | SynValInfo(_, _field1) -> (owningChild<ISynArgInfo> (frame) 6 1 0 (_field1 :> obj))

type private SynValSigAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynValSig) =
    inherit SyntaxAdapter(frame)
    interface ISynValSig with
        member _.Attributes =
            let mutable occurrence = 0
            match _value with
            | SynValSig(_field0, _, _, _, _, _, _, _, _, _, _, _) -> (List.map (fun (_item176: FSharp.Compiler.Syntax.SynAttributeList) -> (let child = frame.Child(9, 0, occurrence, (_item176 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynAttributeList)) (_field0))
        member _.Ident = match _value with | SynValSig(_, _field1, _, _, _, _, _, _, _, _, _, _) -> (identifier (_field1))
        member _.ExplicitTypeParams =
            match _value with | SynValSig(_, _, _field2, _, _, _, _, _, _, _, _, _) -> (owningChild<ISynValTyparDecls> (frame) 64 2 0 (_field2 :> obj))
        member _.SynType = match _value with | SynValSig(_, _, _, _field3, _, _, _, _, _, _, _, _) -> (owningChild<ISynType> (frame) 49 3 0 (_field3 :> obj))
        member _.Arity = match _value with | SynValSig(_, _, _, _, _field4, _, _, _, _, _, _, _) -> (owningChild<ISynValInfo> (frame) 61 4 0 (_field4 :> obj))
        member _.IsInline = match _value with | SynValSig(_, _, _, _, _, _field5, _, _, _, _, _, _) -> _field5
        member _.IsMutable = match _value with | SynValSig(_, _, _, _, _, _, _field6, _, _, _, _, _) -> _field6
        member _.XmlDoc = match _value with | SynValSig(_, _, _, _, _, _, _, _field7, _, _, _, _) -> (xml (_field7))
        member _.Accessibility =
            match _value with | SynValSig(_, _, _, _, _, _, _, _, _field8, _, _, _) -> (owningChild<ISynValSigAccess> (frame) 63 8 0 (_field8 :> obj))
        member _.SynExpr =
            let mutable occurrence = 0
            match _value with
            | SynValSig(_, _, _, _, _, _, _, _, _, _field9, _, _) -> (Option.map (fun (_item177: FSharp.Compiler.Syntax.SynExpr) -> (let child = frame.Child(18, 9, occurrence, (_item177 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynExpr)) (_field9))
        member _.Range = match _value with | SynValSig(_, _, _, _, _, _, _, _, _, _, _field10, _) -> (span (_field10))
        member _.LeadingKeyword =
            match _value with
            | SynValSig(_, _, _, _, _, _, _, _, _, _, _, _field11) -> AnalyzerSymbolAdapters.SynLeadingKeyword(Some frame, frame.Projection, _field11.LeadingKeyword)
        member _.InlineKeyword = match _value with | SynValSig(_, _, _, _, _, _, _, _, _, _, _, _field11) -> (Option.map span (_field11.InlineKeyword))
        member _.WithKeyword = match _value with | SynValSig(_, _, _, _, _, _, _, _, _, _, _, _field11) -> (Option.map span (_field11.WithKeyword))
        member _.EqualsRange = match _value with | SynValSig(_, _, _, _, _, _, _, _, _, _, _, _field11) -> (Option.map span (_field11.EqualsRange))

type private SynValSigAccessSingleAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynValSigAccess) =
    inherit SyntaxAdapter(frame)
    interface ISynValSigAccessSingle with
        member _.Accessibility =
            match _value with | SynValSigAccess.Single(_field0) -> (Option.map access (_field0)) | _ -> invalidOp "Invalid ISynValSigAccessSingle wrapper."

type private SynValSigAccessGetSetAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynValSigAccess) =
    inherit SyntaxAdapter(frame)
    interface ISynValSigAccessGetSet with
        member _.Accessibility =
            match _value with
            | SynValSigAccess.GetSet(_field0, _, _) -> (Option.map access (_field0))
            | _ -> invalidOp "Invalid ISynValSigAccessGetSet wrapper."
        member _.GetterAccessibility =
            match _value with
            | SynValSigAccess.GetSet(_, _field1, _) -> (Option.map access (_field1))
            | _ -> invalidOp "Invalid ISynValSigAccessGetSet wrapper."
        member _.SetterAccessibility =
            match _value with
            | SynValSigAccess.GetSet(_, _, _field2) -> (Option.map access (_field2))
            | _ -> invalidOp "Invalid ISynValSigAccessGetSet wrapper."

type private SynValTyparDeclsAdapter(frame: Frame, _value: FSharp.Compiler.Syntax.SynValTyparDecls) =
    inherit SyntaxAdapter(frame)
    interface ISynValTyparDecls with
        member _.Typars =
            let mutable occurrence = 0
            match _value with
            | SynValTyparDecls(_field0, _) -> (Option.map (fun (_item178: FSharp.Compiler.Syntax.SynTyparDecls) -> (let child = frame.Child(48, 0, occurrence, (_item178 :> obj)) in occurrence <- occurrence + 1; child.Node :?> ISynTyparDecls)) (_field0))
        member _.CanInfer = match _value with | SynValTyparDecls(_, _field1) -> _field1

let describe typeId (raw: obj) _fallback =
    match typeId with
    | 0 ->
        let _value = unbox<FSharp.Compiler.Syntax.NamePatPairField> raw
        match _value with
        | NamePatPairField(_, _, _, _, _) -> struct (19, _value.Range)
    | 1 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedHashDirective> raw
        match _value with
        | ParsedHashDirective(_, _, _field2) -> struct (20, _field2)
    | 2 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedHashDirectiveArgument> raw
        match _value with
        | ParsedHashDirectiveArgument.Ident(_, _) -> struct (21, _value.Range)
        | ParsedHashDirectiveArgument.Int32(_, _) -> struct (22, _value.Range)
        | ParsedHashDirectiveArgument.LongIdent(_, _) -> struct (23, _value.Range)
        | ParsedHashDirectiveArgument.String(_, _, _) -> struct (24, _value.Range)
        | ParsedHashDirectiveArgument.SourceIdentifier(_, _, _) -> struct (25, _value.Range)
    | 3 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedImplFileInput> raw
        match _value with
        | ParsedImplFileInput(_, _, _, _, _, _, _, _) -> struct (26, _fallback)
    | 4 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedInput> raw
        match _value with
        | ParsedInput.ImplFile(_) -> struct (27, _value.Range)
        | ParsedInput.SigFile(_) -> struct (28, _value.Range)
    | 5 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedSigFileInput> raw
        match _value with
        | ParsedSigFileInput(_, _, _, _, _, _) -> struct (29, _fallback)
    | 6 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynArgInfo> raw
        match _value with
        | SynArgInfo(_, _, _) -> struct (32, _fallback)
    | 7 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynArgPats> raw
        match _value with
        | SynArgPats.Pats(_) -> struct (33, _fallback)
        | SynArgPats.NamePatPairs(_, _field1, _) -> struct (34, _field1)
    | 8 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynAttribute> raw
        struct (35, _value.Range)
    | 9 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynAttributeList> raw
        struct (36, _value.Range)
    | 10 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynBinding> raw
        match _value with
        | SynBinding(_, _, _, _, _, _, _, _, _, _, _field10, _, _) -> struct (37, _field10)
    | 11 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynBindingReturnInfo> raw
        match _value with
        | SynBindingReturnInfo(_, _field1, _, _) -> struct (38, _field1)
    | 12 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynComponentInfo> raw
        match _value with
        | SynComponentInfo(_, _, _, _, _, _, _, _) -> struct (39, _value.Range)
    | 13 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynConst> raw
        match _value with
        | SynConst.Unit -> struct (40, _fallback)
        | SynConst.Bool(_) -> struct (41, _fallback)
        | SynConst.SByte(_) -> struct (42, _fallback)
        | SynConst.Byte(_) -> struct (43, _fallback)
        | SynConst.Int16(_) -> struct (44, _fallback)
        | SynConst.UInt16(_) -> struct (45, _fallback)
        | SynConst.Int32(_) -> struct (46, _fallback)
        | SynConst.UInt32(_) -> struct (47, _fallback)
        | SynConst.Int64(_) -> struct (48, _fallback)
        | SynConst.UInt64(_) -> struct (49, _fallback)
        | SynConst.IntPtr(_) -> struct (50, _fallback)
        | SynConst.UIntPtr(_) -> struct (51, _fallback)
        | SynConst.Single(_) -> struct (52, _fallback)
        | SynConst.Double(_) -> struct (53, _fallback)
        | SynConst.Char(_) -> struct (54, _fallback)
        | SynConst.Decimal(_) -> struct (55, _fallback)
        | SynConst.UserNum(_, _) -> struct (56, _fallback)
        | SynConst.String(_, _, _field2) -> struct (57, _field2)
        | SynConst.Bytes(_, _, _field2) -> struct (58, _field2)
        | SynConst.UInt16s(_) -> struct (59, _fallback)
        | SynConst.Measure(_, _field1, _, _) -> struct (60, _field1)
        | SynConst.SourceIdentifier(_, _, _field2) -> struct (61, _field2)
    | 14 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynEnumCase> raw
        match _value with
        | SynEnumCase(_, _, _, _, _, _) -> struct (62, _value.Range)
    | 15 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExceptionDefn> raw
        match _value with
        | SynExceptionDefn(_, _, _, _) -> struct (63, _value.Range)
    | 16 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExceptionDefnRepr> raw
        match _value with
        | SynExceptionDefnRepr(_, _, _, _, _, _, _) -> struct (64, _value.Range)
    | 17 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExceptionSig> raw
        match _value with
        | SynExceptionSig(_, _, _, _field3) -> struct (65, _field3)
    | 18 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExpr> raw
        match _value with
        | SynExpr.Paren(_, _, _, _) -> struct (66, _value.Range)
        | SynExpr.Quote(_, _, _, _, _) -> struct (67, _value.Range)
        | SynExpr.Const(_, _) -> struct (68, _value.Range)
        | SynExpr.Typed(_, _, _) -> struct (69, _value.Range)
        | SynExpr.Tuple(_, _, _, _) -> struct (70, _value.Range)
        | SynExpr.AnonRecd(_, _, _, _, _) -> struct (71, _value.Range)
        | SynExpr.ArrayOrList(_, _, _) -> struct (72, _value.Range)
        | SynExpr.Record(_, _, _, _) -> struct (73, _value.Range)
        | SynExpr.New(_, _, _, _) -> struct (74, _value.Range)
        | SynExpr.ObjExpr(_, _, _, _, _, _, _, _) -> struct (75, _value.Range)
        | SynExpr.While(_, _, _, _) -> struct (76, _value.Range)
        | SynExpr.For(_, _, _, _, _, _, _, _, _) -> struct (77, _value.Range)
        | SynExpr.ForEach(_, _, _, _, _, _, _, _) -> struct (78, _value.Range)
        | SynExpr.ArrayOrListComputed(_, _, _) -> struct (79, _value.Range)
        | SynExpr.IndexRange(_, _, _, _, _, _) -> struct (80, _value.Range)
        | SynExpr.IndexFromEnd(_, _) -> struct (81, _value.Range)
        | SynExpr.ComputationExpr(_, _, _) -> struct (82, _value.Range)
        | SynExpr.Lambda(_, _, _, _, _, _, _) -> struct (83, _value.Range)
        | SynExpr.MatchLambda(_, _, _, _, _) -> struct (84, _value.Range)
        | SynExpr.Match(_, _, _, _, _) -> struct (85, _value.Range)
        | SynExpr.Do(_, _) -> struct (86, _value.Range)
        | SynExpr.Assert(_, _) -> struct (87, _value.Range)
        | SynExpr.App(_, _, _, _, _) -> struct (88, _value.Range)
        | SynExpr.TypeApp(_, _, _, _, _, _, _) -> struct (89, _value.Range)
        | SynExpr.TryWith(_, _, _, _, _, _) -> struct (90, _value.Range)
        | SynExpr.TryFinally(_, _, _, _, _, _) -> struct (91, _value.Range)
        | SynExpr.Lazy(_, _) -> struct (92, _value.Range)
        | SynExpr.Sequential(_, _, _, _, _, _) -> struct (93, _value.Range)
        | SynExpr.IfThenElse(_, _, _, _, _, _, _) -> struct (94, _value.Range)
        | SynExpr.Typar(_, _) -> struct (95, _value.Range)
        | SynExpr.Ident(_) -> struct (96, _value.Range)
        | SynExpr.LongIdent(_, _, _, _) -> struct (97, _value.Range)
        | SynExpr.LongIdentSet(_, _, _) -> struct (98, _value.Range)
        | SynExpr.DotGet(_, _, _, _) -> struct (99, _value.Range)
        | SynExpr.DotLambda(_, _, _) -> struct (100, _value.Range)
        | SynExpr.DotSet(_, _, _, _) -> struct (101, _value.Range)
        | SynExpr.Set(_, _, _) -> struct (102, _value.Range)
        | SynExpr.DotIndexedGet(_, _, _, _) -> struct (103, _value.Range)
        | SynExpr.DotIndexedSet(_, _, _, _, _, _) -> struct (104, _value.Range)
        | SynExpr.NamedIndexedPropertySet(_, _, _, _) -> struct (105, _value.Range)
        | SynExpr.DotNamedIndexedPropertySet(_, _, _, _, _) -> struct (106, _value.Range)
        | SynExpr.TypeTest(_, _, _) -> struct (107, _value.Range)
        | SynExpr.Upcast(_, _, _) -> struct (108, _value.Range)
        | SynExpr.Downcast(_, _, _) -> struct (109, _value.Range)
        | SynExpr.InferredUpcast(_, _) -> struct (110, _value.Range)
        | SynExpr.InferredDowncast(_, _) -> struct (111, _value.Range)
        | SynExpr.Null(_) -> struct (112, _value.Range)
        | SynExpr.AddressOf(_, _, _, _) -> struct (113, _value.Range)
        | SynExpr.TraitCall(_, _, _, _) -> struct (114, _value.Range)
        | SynExpr.JoinIn(_, _, _, _) -> struct (115, _value.Range)
        | SynExpr.ImplicitZero(_) -> struct (116, _value.Range)
        | SynExpr.SequentialOrImplicitYield(_, _, _, _, _) -> struct (117, _value.Range)
        | SynExpr.YieldOrReturn(_, _, _, _) -> struct (118, _value.Range)
        | SynExpr.YieldOrReturnFrom(_, _, _, _) -> struct (119, _value.Range)
        | SynExpr.LetOrUse(_) -> struct (120, _value.Range)
        | SynExpr.MatchBang(_, _, _, _, _) -> struct (121, _value.Range)
        | SynExpr.DoBang(_, _, _) -> struct (122, _value.Range)
        | SynExpr.WhileBang(_, _, _, _) -> struct (123, _value.Range)
        | SynExpr.LibraryOnlyILAssembly(_, _, _, _, _) -> struct (124, _value.Range)
        | SynExpr.LibraryOnlyStaticOptimization(_, _, _, _) -> struct (125, _value.Range)
        | SynExpr.LibraryOnlyUnionCaseFieldGet(_, _, _, _) -> struct (126, _value.Range)
        | SynExpr.LibraryOnlyUnionCaseFieldSet(_, _, _, _, _) -> struct (127, _value.Range)
        | SynExpr.ArbitraryAfterError(_, _) -> struct (128, _value.Range)
        | SynExpr.FromParseError(_, _) -> struct (129, _value.Range)
        | SynExpr.DiscardAfterMissingQualificationAfterDot(_, _, _) -> struct (130, _value.Range)
        | SynExpr.Fixed(_, _) -> struct (131, _value.Range)
        | SynExpr.InterpolatedString(_, _, _) -> struct (132, _value.Range)
        | SynExpr.Dynamic(_, _, _, _) -> struct (134, _value.Range)
        | _ -> invalidOp "Unnormalized syntax debug wrapper."
    | 19 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprAnonRecordField> raw
        match _value with
        | SynExprAnonRecordField(_, _, _, _field3) -> struct (135, _field3)
    | 20 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprAnonRecordFieldOrSpread> raw
        match _value with
        | SynExprAnonRecordFieldOrSpread.Field(_, _) -> struct (136, _value.Range)
        | SynExprAnonRecordFieldOrSpread.Spread(_, _) -> struct (137, _value.Range)
    | 21 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprRecordField> raw
        match _value with
        | SynExprRecordField(_, _, _, _field3) -> struct (138, _field3)
    | 22 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprRecordFieldOrSpread> raw
        match _value with
        | SynExprRecordFieldOrSpread.Field(_, _) -> struct (139, _fallback)
        | SynExprRecordFieldOrSpread.Spread(_, _) -> struct (140, _fallback)
    | 23 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprSpread> raw
        match _value with
        | SynExprSpread(_, _, _field2) -> struct (141, _field2)
    | 24 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynField> raw
        match _value with
        | SynField(_, _, _, _, _, _, _, _, _) -> struct (142, _value.Range)
    | 25 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynFieldOrSpread> raw
        match _value with
        | SynFieldOrSpread.Field(_) -> struct (143, _fallback)
        | SynFieldOrSpread.Spread(_) -> struct (144, _fallback)
    | 26 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynInterfaceImpl> raw
        match _value with
        | SynInterfaceImpl(_, _, _, _, _field4) -> struct (145, _field4)
    | 27 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynInterpolatedStringPart> raw
        match _value with
        | SynInterpolatedStringPart.String(_, _field1) -> struct (146, _field1)
        | SynInterpolatedStringPart.FillExpr(_, _) -> struct (147, _fallback)
    | 28 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynInterpolationFormatting> raw
        match _value with
        | SynInterpolationFormatting.DotNet(_, _) -> struct (148, _fallback)
        | SynInterpolationFormatting.Printf(_, _field1) -> struct (149, _field1)
    | 29 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynLetOrUse> raw
        struct (150, _value.Range)
    | 30 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMatchClause> raw
        match _value with
        | SynMatchClause(_, _, _, _, _, _) -> struct (151, _value.Range)
    | 31 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMeasure> raw
        match _value with
        | SynMeasure.Named(_, _) -> struct (152, _value.Range)
        | SynMeasure.Product(_, _, _, _) -> struct (153, _value.Range)
        | SynMeasure.Seq(_, _) -> struct (154, _value.Range)
        | SynMeasure.Divide(_, _, _, _) -> struct (155, _value.Range)
        | SynMeasure.Power(_, _, _, _) -> struct (156, _value.Range)
        | SynMeasure.One(_) -> struct (157, _value.Range)
        | SynMeasure.Anon(_) -> struct (158, _value.Range)
        | SynMeasure.Var(_, _) -> struct (159, _value.Range)
        | SynMeasure.Paren(_, _) -> struct (160, _value.Range)
    | 32 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMemberDefn> raw
        match _value with
        | SynMemberDefn.Open(_, _) -> struct (161, _value.Range)
        | SynMemberDefn.Member(_, _) -> struct (162, _value.Range)
        | SynMemberDefn.GetSetMember(_, _, _, _) -> struct (163, _value.Range)
        | SynMemberDefn.ImplicitCtor(_, _, _, _, _, _, _) -> struct (164, _value.Range)
        | SynMemberDefn.ImplicitInherit(_, _, _, _, _) -> struct (165, _value.Range)
        | SynMemberDefn.LetBindings(_, _, _, _, _) -> struct (166, _value.Range)
        | SynMemberDefn.AbstractSlot(_, _, _, _) -> struct (167, _value.Range)
        | SynMemberDefn.Interface(_, _, _, _) -> struct (168, _value.Range)
        | SynMemberDefn.Inherit(_, _, _, _) -> struct (169, _value.Range)
        | SynMemberDefn.ValField(_, _) -> struct (170, _value.Range)
        | SynMemberDefn.NestedType(_, _, _) -> struct (171, _value.Range)
        | SynMemberDefn.AutoProperty(_, _, _, _, _, _, _, _, _, _, _, _) -> struct (172, _value.Range)
    | 33 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMemberFlags> raw
        struct (173, _fallback)
    | 34 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMemberSig> raw
        match _value with
        | SynMemberSig.Member(_, _, _, _) -> struct (174, _value.Range)
        | SynMemberSig.Interface(_, _) -> struct (175, _value.Range)
        | SynMemberSig.Inherit(_, _) -> struct (176, _value.Range)
        | SynMemberSig.ValField(_, _) -> struct (177, _value.Range)
        | SynMemberSig.NestedType(_, _) -> struct (178, _value.Range)
    | 35 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleDecl> raw
        match _value with
        | SynModuleDecl.ModuleAbbrev(_, _, _) -> struct (179, _value.Range)
        | SynModuleDecl.NestedModule(_, _, _, _, _, _) -> struct (180, _value.Range)
        | SynModuleDecl.Let(_, _, _, _) -> struct (181, _value.Range)
        | SynModuleDecl.Expr(_, _) -> struct (182, _value.Range)
        | SynModuleDecl.Types(_, _) -> struct (183, _value.Range)
        | SynModuleDecl.Exception(_, _) -> struct (184, _value.Range)
        | SynModuleDecl.Open(_, _) -> struct (185, _value.Range)
        | SynModuleDecl.Attributes(_, _) -> struct (186, _value.Range)
        | SynModuleDecl.HashDirective(_, _) -> struct (187, _value.Range)
        | SynModuleDecl.NamespaceFragment(_) -> struct (188, _value.Range)
    | 36 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleOrNamespace> raw
        match _value with
        | SynModuleOrNamespace(_, _, _, _, _, _, _, _, _) -> struct (189, _value.Range)
    | 37 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleOrNamespaceSig> raw
        match _value with
        | SynModuleOrNamespaceSig(_, _, _, _, _, _, _, _, _) -> struct (190, _value.Range)
    | 38 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> raw
        match _value with
        | SynModuleSigDecl.ModuleAbbrev(_, _, _) -> struct (191, _value.Range)
        | SynModuleSigDecl.NestedModule(_, _, _, _, _) -> struct (192, _value.Range)
        | SynModuleSigDecl.Val(_, _) -> struct (193, _value.Range)
        | SynModuleSigDecl.Types(_, _) -> struct (194, _value.Range)
        | SynModuleSigDecl.Exception(_, _) -> struct (195, _value.Range)
        | SynModuleSigDecl.Open(_, _) -> struct (196, _value.Range)
        | SynModuleSigDecl.HashDirective(_, _) -> struct (197, _value.Range)
        | SynModuleSigDecl.NamespaceFragment(_) -> struct (198, _value.Range)
    | 39 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynOpenDeclTarget> raw
        match _value with
        | SynOpenDeclTarget.ModuleOrNamespace(_, _) -> struct (199, _value.Range)
        | SynOpenDeclTarget.Type(_, _) -> struct (200, _value.Range)
    | 40 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynPat> raw
        match _value with
        | SynPat.Const(_, _) -> struct (201, _value.Range)
        | SynPat.Wild(_) -> struct (202, _value.Range)
        | SynPat.Named(_, _, _, _) -> struct (203, _value.Range)
        | SynPat.Typed(_, _, _) -> struct (204, _value.Range)
        | SynPat.Attrib(_, _, _) -> struct (205, _value.Range)
        | SynPat.Or(_, _, _, _) -> struct (206, _value.Range)
        | SynPat.ListCons(_, _, _, _) -> struct (207, _value.Range)
        | SynPat.Ands(_, _) -> struct (208, _value.Range)
        | SynPat.As(_, _, _) -> struct (209, _value.Range)
        | SynPat.LongIdent(_, _, _, _, _, _) -> struct (210, _value.Range)
        | SynPat.Tuple(_, _, _, _) -> struct (211, _value.Range)
        | SynPat.Paren(_, _) -> struct (212, _value.Range)
        | SynPat.ArrayOrList(_, _, _) -> struct (213, _value.Range)
        | SynPat.Record(_, _) -> struct (214, _value.Range)
        | SynPat.Null(_) -> struct (215, _value.Range)
        | SynPat.OptionalVal(_, _) -> struct (216, _value.Range)
        | SynPat.IsInst(_, _) -> struct (217, _value.Range)
        | SynPat.QuoteExpr(_, _) -> struct (218, _value.Range)
        | SynPat.InstanceMember(_, _, _, _, _) -> struct (219, _value.Range)
        | SynPat.FromParseError(_, _) -> struct (220, _value.Range)
    | 41 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynRationalConst> raw
        match _value with
        | SynRationalConst.Integer(_, _field1) -> struct (221, _field1)
        | SynRationalConst.Rational(_, _, _, _, _, _field5) -> struct (222, _field5)
        | SynRationalConst.Negate(_, _field1) -> struct (223, _field1)
        | SynRationalConst.Paren(_, _field1) -> struct (224, _field1)
    | 42 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynSimplePat> raw
        match _value with
        | SynSimplePat.Id(_, _, _, _, _, _) -> struct (225, _value.Range)
        | SynSimplePat.Typed(_, _, _) -> struct (226, _value.Range)
        | SynSimplePat.Attrib(_, _, _) -> struct (227, _value.Range)
    | 43 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynSimplePats> raw
        match _value with
        | SynSimplePats.SimplePats(_, _, _) -> struct (230, _value.Range)
    | 44 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynStaticOptimizationConstraint> raw
        match _value with
        | SynStaticOptimizationConstraint.WhenTyparTyconEqualsTycon(_, _, _field2) -> struct (231, _field2)
        | SynStaticOptimizationConstraint.WhenTyparIsStruct(_, _field1) -> struct (232, _field1)
    | 45 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTupleTypeSegment> raw
        match _value with
        | SynTupleTypeSegment.Type(_) -> struct (233, _value.Range)
        | SynTupleTypeSegment.Star(_) -> struct (234, _value.Range)
        | SynTupleTypeSegment.Slash(_) -> struct (235, _value.Range)
    | 46 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypar> raw
        match _value with
        | SynTypar(_, _, _) -> struct (236, _value.Range)
    | 47 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTyparDecl> raw
        match _value with
        | SynTyparDecl(_, _, _, _) -> struct (237, _fallback)
    | 48 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTyparDecls> raw
        match _value with
        | SynTyparDecls.PostfixList(_, _, _) -> struct (238, _value.Range)
        | SynTyparDecls.PrefixList(_, _) -> struct (239, _value.Range)
        | SynTyparDecls.SinglePrefix(_, _) -> struct (240, _value.Range)
    | 49 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynType> raw
        match _value with
        | SynType.LongIdent(_) -> struct (241, _value.Range)
        | SynType.App(_, _, _, _, _, _, _) -> struct (242, _value.Range)
        | SynType.LongIdentApp(_, _, _, _, _, _, _) -> struct (243, _value.Range)
        | SynType.Tuple(_, _, _) -> struct (244, _value.Range)
        | SynType.AnonRecd(_, _, _) -> struct (245, _value.Range)
        | SynType.Array(_, _, _) -> struct (246, _value.Range)
        | SynType.Fun(_, _, _, _) -> struct (247, _value.Range)
        | SynType.Var(_, _) -> struct (248, _value.Range)
        | SynType.Anon(_) -> struct (249, _value.Range)
        | SynType.WithGlobalConstraints(_, _, _) -> struct (250, _value.Range)
        | SynType.HashConstraint(_, _) -> struct (251, _value.Range)
        | SynType.MeasurePower(_, _, _) -> struct (252, _value.Range)
        | SynType.StaticConstant(_, _) -> struct (253, _value.Range)
        | SynType.StaticConstantNull(_) -> struct (254, _value.Range)
        | SynType.StaticConstantExpr(_, _) -> struct (255, _value.Range)
        | SynType.StaticConstantNamed(_, _, _) -> struct (256, _value.Range)
        | SynType.WithNull(_, _, _, _) -> struct (257, _value.Range)
        | SynType.Paren(_, _) -> struct (258, _value.Range)
        | SynType.SignatureParameter(_, _, _, _, _) -> struct (259, _value.Range)
        | SynType.Or(_, _, _, _) -> struct (260, _value.Range)
        | SynType.FromParseError(_) -> struct (261, _value.Range)
        | SynType.Intersection(_, _, _, _) -> struct (262, _value.Range)
    | 50 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeConstraint> raw
        match _value with
        | SynTypeConstraint.WhereTyparIsValueType(_, _) -> struct (263, _value.Range)
        | SynTypeConstraint.WhereTyparIsReferenceType(_, _) -> struct (264, _value.Range)
        | SynTypeConstraint.WhereTyparIsUnmanaged(_, _) -> struct (265, _value.Range)
        | SynTypeConstraint.WhereTyparSupportsNull(_, _) -> struct (266, _value.Range)
        | SynTypeConstraint.WhereTyparNotSupportsNull(_, _, _) -> struct (267, _value.Range)
        | SynTypeConstraint.WhereTyparIsComparable(_, _) -> struct (268, _value.Range)
        | SynTypeConstraint.WhereTyparIsEquatable(_, _) -> struct (269, _value.Range)
        | SynTypeConstraint.WhereTyparDefaultsToType(_, _, _) -> struct (270, _value.Range)
        | SynTypeConstraint.WhereTyparSubtypeOfType(_, _, _) -> struct (271, _value.Range)
        | SynTypeConstraint.WhereTyparSupportsMember(_, _, _) -> struct (272, _value.Range)
        | SynTypeConstraint.WhereTyparIsEnum(_, _, _) -> struct (273, _value.Range)
        | SynTypeConstraint.WhereTyparIsDelegate(_, _, _) -> struct (274, _value.Range)
        | SynTypeConstraint.WhereSelfConstrained(_, _) -> struct (275, _value.Range)
    | 51 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefn> raw
        match _value with
        | SynTypeDefn(_, _, _, _, _, _) -> struct (276, _value.Range)
    | 52 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> raw
        match _value with
        | SynTypeDefnKind.Unspecified -> struct (277, _fallback)
        | SynTypeDefnKind.Class -> struct (278, _fallback)
        | SynTypeDefnKind.Interface -> struct (279, _fallback)
        | SynTypeDefnKind.Struct -> struct (280, _fallback)
        | SynTypeDefnKind.Record -> struct (281, _fallback)
        | SynTypeDefnKind.Union -> struct (282, _fallback)
        | SynTypeDefnKind.Abbrev -> struct (283, _fallback)
        | SynTypeDefnKind.Opaque -> struct (284, _fallback)
        | SynTypeDefnKind.Augmentation(_field0) -> struct (285, _field0)
        | SynTypeDefnKind.IL -> struct (286, _fallback)
        | SynTypeDefnKind.Delegate(_, _) -> struct (287, _fallback)
    | 53 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnRepr> raw
        match _value with
        | SynTypeDefnRepr.ObjectModel(_, _, _) -> struct (288, _value.Range)
        | SynTypeDefnRepr.Simple(_, _) -> struct (289, _value.Range)
        | SynTypeDefnRepr.Exception(_) -> struct (290, _value.Range)
    | 54 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnSig> raw
        match _value with
        | SynTypeDefnSig(_, _, _, _, _) -> struct (291, _value.Range)
    | 55 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnSigRepr> raw
        match _value with
        | SynTypeDefnSigRepr.ObjectModel(_, _, _) -> struct (292, _value.Range)
        | SynTypeDefnSigRepr.Simple(_, _) -> struct (293, _value.Range)
        | SynTypeDefnSigRepr.Exception(_) -> struct (294, _value.Range)
    | 56 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> raw
        match _value with
        | SynTypeDefnSimpleRepr.Union(_, _, _) -> struct (295, _value.Range)
        | SynTypeDefnSimpleRepr.Enum(_, _) -> struct (296, _value.Range)
        | SynTypeDefnSimpleRepr.Record(_, _, _) -> struct (297, _value.Range)
        | SynTypeDefnSimpleRepr.General(_, _, _, _, _, _, _, _) -> struct (298, _value.Range)
        | SynTypeDefnSimpleRepr.LibraryOnlyILAssembly(_, _) -> struct (299, _value.Range)
        | SynTypeDefnSimpleRepr.TypeAbbrev(_, _, _) -> struct (300, _value.Range)
        | SynTypeDefnSimpleRepr.None(_) -> struct (301, _value.Range)
        | SynTypeDefnSimpleRepr.Exception(_) -> struct (302, _value.Range)
    | 57 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeSpread> raw
        match _value with
        | SynTypeSpread(_, _, _field2) -> struct (303, _field2)
    | 58 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynUnionCase> raw
        match _value with
        | SynUnionCase(_, _, _, _, _, _, _) -> struct (304, _value.Range)
    | 59 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynUnionCaseKind> raw
        match _value with
        | SynUnionCaseKind.Fields(_) -> struct (305, _fallback)
        | SynUnionCaseKind.FullType(_, _) -> struct (306, _fallback)
    | 60 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValData> raw
        match _value with
        | SynValData(_, _, _) -> struct (307, _fallback)
    | 61 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValInfo> raw
        match _value with
        | SynValInfo(_, _) -> struct (308, _fallback)
    | 62 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValSig> raw
        match _value with
        | SynValSig(_, _, _, _, _, _, _, _, _, _, _field10, _) -> struct (309, _field10)
    | 63 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValSigAccess> raw
        match _value with
        | SynValSigAccess.Single(_) -> struct (310, _fallback)
        | SynValSigAccess.GetSet(_, _, _) -> struct (311, _fallback)
    | 64 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValTyparDecls> raw
        match _value with
        | SynValTyparDecls(_, _) -> struct (312, _fallback)
    | _ -> invalidOp "Unmapped syntax type."

let collect typeId (raw: obj) (collector: ICollector) =
    match typeId with
    | 0 ->
        let _value = unbox<FSharp.Compiler.Syntax.NamePatPairField> raw
        match _value with
        | NamePatPairField(_, _, _, _field3, _) ->
            collector.Add(40, 3, 0, (_field3 :> obj))
    | 1 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedHashDirective> raw
        match _value with
        | ParsedHashDirective(_, _field1, _) ->
            collectList collector 2 1 (_field1)
    | 2 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedHashDirectiveArgument> raw
        match _value with
        | ParsedHashDirectiveArgument.Ident(_, _) -> ()
        | ParsedHashDirectiveArgument.Int32(_, _) -> ()
        | ParsedHashDirectiveArgument.LongIdent(_, _) -> ()
        | ParsedHashDirectiveArgument.String(_, _, _) -> ()
        | ParsedHashDirectiveArgument.SourceIdentifier(_, _, _) -> ()
    | 3 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedImplFileInput> raw
        match _value with
        | ParsedImplFileInput(_, _, _, _field3, _field4, _, _, _) ->
            collectList collector 1 3 (_field3)
            collectList collector 36 4 (_field4)
    | 4 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedInput> raw
        match _value with
        | ParsedInput.ImplFile(_field0) ->
            collector.Add(3, 0, 0, (_field0 :> obj))
        | ParsedInput.SigFile(_field0) ->
            collector.Add(5, 0, 0, (_field0 :> obj))
    | 5 ->
        let _value = unbox<FSharp.Compiler.Syntax.ParsedSigFileInput> raw
        match _value with
        | ParsedSigFileInput(_, _, _field2, _field3, _, _) ->
            collectList collector 1 2 (_field2)
            collectList collector 37 3 (_field3)
    | 6 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynArgInfo> raw
        match _value with
        | SynArgInfo(_field0, _, _) ->
            collectList collector 9 0 (_field0)
    | 7 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynArgPats> raw
        match _value with
        | SynArgPats.Pats(_field0) ->
            collectList collector 40 0 (_field0)
        | SynArgPats.NamePatPairs(_field0, _, _) ->
            collectList collector 0 0 (_field0)
    | 8 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynAttribute> raw
        collector.Add(18, 1, 0, (_value.ArgExpr :> obj))
    | 9 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynAttributeList> raw
        collectList collector 8 0 (_value.Attributes)
    | 10 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynBinding> raw
        match _value with
        | SynBinding(_, _, _, _, _field4, _, _field6, _field7, _field8, _field9, _, _, _) ->
            collectList collector 9 4 (_field4)
            collector.Add(60, 6, 0, (_field6 :> obj))
            collector.Add(40, 7, 0, (_field7 :> obj))
            collectOption collector 11 8 (_field8)
            collector.Add(18, 9, 0, (_field9 :> obj))
    | 11 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynBindingReturnInfo> raw
        match _value with
        | SynBindingReturnInfo(_field0, _, _field2, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collectList collector 9 2 (_field2)
    | 12 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynComponentInfo> raw
        match _value with
        | SynComponentInfo(_field0, _field1, _field2, _field3, _, _, _, _) ->
            collectList collector 9 0 (_field0)
            collectOption collector 48 1 (_field1)
            collectList collector 50 2 (_field2)
            collectOption collector 49 3 (_field3)
    | 13 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynConst> raw
        match _value with
        | SynConst.Unit -> ()
        | SynConst.Bool(_) -> ()
        | SynConst.SByte(_) -> ()
        | SynConst.Byte(_) -> ()
        | SynConst.Int16(_) -> ()
        | SynConst.UInt16(_) -> ()
        | SynConst.Int32(_) -> ()
        | SynConst.UInt32(_) -> ()
        | SynConst.Int64(_) -> ()
        | SynConst.UInt64(_) -> ()
        | SynConst.IntPtr(_) -> ()
        | SynConst.UIntPtr(_) -> ()
        | SynConst.Single(_) -> ()
        | SynConst.Double(_) -> ()
        | SynConst.Char(_) -> ()
        | SynConst.Decimal(_) -> ()
        | SynConst.UserNum(_, _) -> ()
        | SynConst.String(_, _, _) -> ()
        | SynConst.Bytes(_, _, _) -> ()
        | SynConst.UInt16s(_) -> ()
        | SynConst.Measure(_field0, _, _field2, _) ->
            collector.Add(13, 0, 0, (_field0 :> obj))
            collector.Add(31, 2, 0, (_field2 :> obj))
        | SynConst.SourceIdentifier(_, _, _) -> ()
    | 14 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynEnumCase> raw
        match _value with
        | SynEnumCase(_field0, _, _field2, _, _, _) ->
            collectList collector 9 0 (_field0)
            collector.Add(18, 2, 0, (_field2 :> obj))
    | 15 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExceptionDefn> raw
        match _value with
        | SynExceptionDefn(_field0, _, _field2, _) ->
            collector.Add(16, 0, 0, (_field0 :> obj))
            collectList collector 32 2 (_field2)
    | 16 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExceptionDefnRepr> raw
        match _value with
        | SynExceptionDefnRepr(_field0, _field1, _, _, _, _, _) ->
            collectList collector 9 0 (_field0)
            collector.Add(58, 1, 0, (_field1 :> obj))
    | 17 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExceptionSig> raw
        match _value with
        | SynExceptionSig(_field0, _, _field2, _) ->
            collector.Add(16, 0, 0, (_field0 :> obj))
            collectList collector 34 2 (_field2)
    | 18 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExpr> raw
        match _value with
        | SynExpr.Paren(_field0, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.Quote(_field0, _, _field2, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.Const(_field0, _) ->
            collector.Add(13, 0, 0, (_field0 :> obj))
        | SynExpr.Typed(_field0, _field1, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            if not (collector.IsReturnTypeAlias(_field1 :> obj)) then
                collector.Add(49, 1, 0, (_field1 :> obj))
        | SynExpr.Tuple(_, _field1, _, _) ->
            collectList collector 18 1 (_field1)
        | SynExpr.AnonRecd(_, _field1, _field2, _, _) ->
            let mutable occurrence = 0
            match _field1 with
            | Some _item179 ->
                let (_item180, _item181) = _item179
                collector.Add(18, 1, occurrence, (_item180 :> obj))
                occurrence <- occurrence + 1
            | None -> ()
            collectList collector 20 2 (_field2)
        | SynExpr.ArrayOrList(_, _field1, _) ->
            collectList collector 18 1 (_field1)
        | SynExpr.Record(_field0, _field1, _field2, _) ->
            let mutable occurrence = 0
            match _field0 with
            | Some _item182 ->
                let (_item183, _item184, _item185, _item186, _item187) = _item182
                collector.Add(49, 0, occurrence, (_item183 :> obj))
                occurrence <- occurrence + 1
                collector.Add(18, 0, occurrence, (_item184 :> obj))
                occurrence <- occurrence + 1
            | None -> ()
            let mutable occurrence = 0
            match _field1 with
            | Some _item188 ->
                let (_item189, _item190) = _item188
                collector.Add(18, 1, occurrence, (_item189 :> obj))
                occurrence <- occurrence + 1
            | None -> ()
            collectList collector 22 2 (_field2)
        | SynExpr.New(_, _field1, _field2, _) ->
            collector.Add(49, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.ObjExpr(_field0, _field1, _, _field3, _field4, _field5, _, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            let mutable occurrence = 0
            match _field1 with
            | Some _item191 ->
                let (_item192, _item193) = _item191
                collector.Add(18, 1, occurrence, (_item192 :> obj))
                occurrence <- occurrence + 1
            | None -> ()
            collectList collector 10 3 (_field3)
            collectList collector 32 4 (_field4)
            collectList collector 26 5 (_field5)
        | SynExpr.While(_, _field1, _field2, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.For(_, _, _, _, _field4, _, _field6, _field7, _) ->
            collector.Add(18, 4, 0, (_field4 :> obj))
            collector.Add(18, 6, 0, (_field6 :> obj))
            collector.Add(18, 7, 0, (_field7 :> obj))
        | SynExpr.ForEach(_, _, _, _, _field4, _field5, _field6, _) ->
            collector.Add(40, 4, 0, (_field4 :> obj))
            collector.Add(18, 5, 0, (_field5 :> obj))
            collector.Add(18, 6, 0, (_field6 :> obj))
        | SynExpr.ArrayOrListComputed(_, _field1, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.IndexRange(_field0, _, _field2, _, _, _) ->
            collectOption collector 18 0 (_field0)
            collectOption collector 18 2 (_field2)
        | SynExpr.IndexFromEnd(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.ComputationExpr(_, _field1, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.Lambda(_, _, _field2, _field3, _, _, _) ->
            collector.Add(43, 2, 0, (_field2 :> obj))
            collector.Add(18, 3, 0, (_field3 :> obj))
        | SynExpr.MatchLambda(_, _, _field2, _, _) ->
            collectList collector 30 2 (_field2)
        | SynExpr.Match(_, _field1, _field2, _, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
            collectList collector 30 2 (_field2)
        | SynExpr.Do(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.Assert(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.App(_, _, _field2, _field3, _) ->
            collector.Add(18, 2, 0, (_field2 :> obj))
            collector.Add(18, 3, 0, (_field3 :> obj))
        | SynExpr.TypeApp(_field0, _, _field2, _, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collectList collector 49 2 (_field2)
        | SynExpr.TryWith(_field0, _field1, _, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collectList collector 30 1 (_field1)
        | SynExpr.TryFinally(_field0, _field1, _, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.Lazy(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.Sequential(_, _, _field2, _field3, _, _) ->
            collector.Add(18, 2, 0, (_field2 :> obj))
            collector.Add(18, 3, 0, (_field3 :> obj))
        | SynExpr.IfThenElse(_field0, _field1, _field2, _, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 1, 0, (_field1 :> obj))
            collectOption collector 18 2 (_field2)
        | SynExpr.Typar(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynExpr.Ident(_) -> ()
        | SynExpr.LongIdent(_, _, _, _) -> ()
        | SynExpr.LongIdentSet(_, _field1, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.DotGet(_field0, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.DotLambda(_field0, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.DotSet(_field0, _, _field2, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.Set(_field0, _field1, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.DotIndexedGet(_field0, _field1, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.DotIndexedSet(_field0, _field1, _field2, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.NamedIndexedPropertySet(_, _field1, _field2, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.DotNamedIndexedPropertySet(_field0, _, _field2, _field3, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
            collector.Add(18, 3, 0, (_field3 :> obj))
        | SynExpr.TypeTest(_field0, _field1, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynExpr.Upcast(_field0, _field1, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynExpr.Downcast(_field0, _field1, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynExpr.InferredUpcast(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.InferredDowncast(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.Null(_) -> ()
        | SynExpr.AddressOf(_, _field1, _, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.TraitCall(_field0, _field1, _field2, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(34, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.JoinIn(_field0, _, _field2, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.ImplicitZero(_) -> ()
        | SynExpr.SequentialOrImplicitYield(_, _field1, _field2, _field3, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
            collector.Add(18, 3, 0, (_field3 :> obj))
        | SynExpr.YieldOrReturn(_, _field1, _, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.YieldOrReturnFrom(_, _field1, _, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynExpr.LetOrUse(_field0) ->
            collector.Add(29, 0, 0, (_field0 :> obj))
        | SynExpr.MatchBang(_, _field1, _field2, _, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
            collectList collector 30 2 (_field2)
        | SynExpr.DoBang(_field0, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.WhileBang(_, _field1, _field2, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.LibraryOnlyILAssembly(_, _field1, _field2, _field3, _) ->
            collectList collector 49 1 (_field1)
            collectList collector 18 2 (_field2)
            collectList collector 49 3 (_field3)
        | SynExpr.LibraryOnlyStaticOptimization(_field0, _field1, _field2, _) ->
            collectList collector 44 0 (_field0)
            collector.Add(18, 1, 0, (_field1 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | SynExpr.LibraryOnlyUnionCaseFieldGet(_field0, _, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.LibraryOnlyUnionCaseFieldSet(_field0, _, _, _field3, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 3, 0, (_field3 :> obj))
        | SynExpr.ArbitraryAfterError(_, _) -> ()
        | SynExpr.FromParseError(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.DiscardAfterMissingQualificationAfterDot(_field0, _, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.Fixed(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynExpr.InterpolatedString(_field0, _, _) ->
            collectList collector 27 0 (_field0)
        | SynExpr.Dynamic(_field0, _, _field2, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(18, 2, 0, (_field2 :> obj))
        | _ -> invalidOp "Unnormalized syntax debug wrapper."
    | 19 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprAnonRecordField> raw
        match _value with
        | SynExprAnonRecordField(_, _, _field2, _) ->
            collector.Add(18, 2, 0, (_field2 :> obj))
    | 20 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprAnonRecordFieldOrSpread> raw
        match _value with
        | SynExprAnonRecordFieldOrSpread.Field(_field0, _) ->
            collector.Add(19, 0, 0, (_field0 :> obj))
        | SynExprAnonRecordFieldOrSpread.Spread(_field0, _) ->
            collector.Add(23, 0, 0, (_field0 :> obj))
    | 21 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprRecordField> raw
        match _value with
        | SynExprRecordField(_, _, _field2, _) ->
            collectOption collector 18 2 (_field2)
    | 22 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprRecordFieldOrSpread> raw
        match _value with
        | SynExprRecordFieldOrSpread.Field(_field0, _) ->
            collector.Add(21, 0, 0, (_field0 :> obj))
        | SynExprRecordFieldOrSpread.Spread(_field0, _) ->
            collector.Add(23, 0, 0, (_field0 :> obj))
    | 23 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynExprSpread> raw
        match _value with
        | SynExprSpread(_, _field1, _) ->
            collector.Add(18, 1, 0, (_field1 :> obj))
    | 24 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynField> raw
        match _value with
        | SynField(_field0, _, _, _field3, _, _, _, _, _) ->
            collectList collector 9 0 (_field0)
            collector.Add(49, 3, 0, (_field3 :> obj))
    | 25 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynFieldOrSpread> raw
        match _value with
        | SynFieldOrSpread.Field(_field0) ->
            collector.Add(24, 0, 0, (_field0 :> obj))
        | SynFieldOrSpread.Spread(_field0) ->
            collector.Add(57, 0, 0, (_field0 :> obj))
    | 26 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynInterfaceImpl> raw
        match _value with
        | SynInterfaceImpl(_field0, _, _field2, _field3, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collectList collector 10 2 (_field2)
            collectList collector 32 3 (_field3)
    | 27 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynInterpolatedStringPart> raw
        match _value with
        | SynInterpolatedStringPart.String(_, _) -> ()
        | SynInterpolatedStringPart.FillExpr(_field0, _field1) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
            collector.Add(28, 1, 0, (_field1 :> obj))
    | 28 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynInterpolationFormatting> raw
        match _value with
        | SynInterpolationFormatting.DotNet(_field0, _) ->
            collectOption collector 18 0 (_field0)
        | SynInterpolationFormatting.Printf(_, _) -> ()
    | 29 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynLetOrUse> raw
        collectList collector 10 1 (_value.Bindings)
        collector.Add(18, 2, 0, (_value.Body :> obj))
    | 30 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMatchClause> raw
        match _value with
        | SynMatchClause(_field0, _field1, _field2, _, _, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
            collectOption collector 18 1 (_field1)
            collector.Add(18, 2, 0, (_field2 :> obj))
    | 31 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMeasure> raw
        match _value with
        | SynMeasure.Named(_, _) -> ()
        | SynMeasure.Product(_field0, _, _field2, _) ->
            collector.Add(31, 0, 0, (_field0 :> obj))
            collector.Add(31, 2, 0, (_field2 :> obj))
        | SynMeasure.Seq(_field0, _) ->
            collectList collector 31 0 (_field0)
        | SynMeasure.Divide(_field0, _, _field2, _) ->
            collectOption collector 31 0 (_field0)
            collector.Add(31, 2, 0, (_field2 :> obj))
        | SynMeasure.Power(_field0, _, _field2, _) ->
            collector.Add(31, 0, 0, (_field0 :> obj))
            collector.Add(41, 2, 0, (_field2 :> obj))
        | SynMeasure.One(_) -> ()
        | SynMeasure.Anon(_) -> ()
        | SynMeasure.Var(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynMeasure.Paren(_field0, _) ->
            collector.Add(31, 0, 0, (_field0 :> obj))
    | 32 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMemberDefn> raw
        match _value with
        | SynMemberDefn.Open(_field0, _) ->
            collector.Add(39, 0, 0, (_field0 :> obj))
        | SynMemberDefn.Member(_field0, _) ->
            collector.Add(10, 0, 0, (_field0 :> obj))
        | SynMemberDefn.GetSetMember(_field0, _field1, _, _) ->
            collectOption collector 10 0 (_field0)
            collectOption collector 10 1 (_field1)
        | SynMemberDefn.ImplicitCtor(_, _field1, _field2, _, _, _, _) ->
            collectList collector 9 1 (_field1)
            collector.Add(40, 2, 0, (_field2 :> obj))
        | SynMemberDefn.ImplicitInherit(_field0, _field1, _, _, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(18, 1, 0, (_field1 :> obj))
        | SynMemberDefn.LetBindings(_field0, _, _, _, _) ->
            collectList collector 10 0 (_field0)
        | SynMemberDefn.AbstractSlot(_field0, _field1, _, _) ->
            collector.Add(62, 0, 0, (_field0 :> obj))
            collector.Add(33, 1, 0, (_field1 :> obj))
        | SynMemberDefn.Interface(_field0, _, _field2, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            let mutable occurrence = 0
            match _field2 with
            | Some _item194 ->
                for _item195 in _item194 do
                    collector.Add(32, 2, occurrence, (_item195 :> obj))
                    occurrence <- occurrence + 1
            | None -> ()
        | SynMemberDefn.Inherit(_field0, _, _, _) ->
            collectOption collector 49 0 (_field0)
        | SynMemberDefn.ValField(_field0, _) ->
            collector.Add(24, 0, 0, (_field0 :> obj))
        | SynMemberDefn.NestedType(_field0, _, _) ->
            collector.Add(51, 0, 0, (_field0 :> obj))
        | SynMemberDefn.AutoProperty(_field0, _, _, _field3, _, _field5, _field6, _, _field8, _field9, _, _) ->
            collectList collector 9 0 (_field0)
            collectOption collector 49 3 (_field3)
            collector.Add(33, 5, 0, (_field5 :> obj))
            collector.Add(33, 6, 0, (_field6 :> obj))
            collector.Add(63, 8, 0, (_field8 :> obj))
            collector.Add(18, 9, 0, (_field9 :> obj))
    | 33 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMemberFlags> raw
        ()
    | 34 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynMemberSig> raw
        match _value with
        | SynMemberSig.Member(_field0, _field1, _, _) ->
            collector.Add(62, 0, 0, (_field0 :> obj))
            collector.Add(33, 1, 0, (_field1 :> obj))
        | SynMemberSig.Interface(_field0, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
        | SynMemberSig.Inherit(_field0, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
        | SynMemberSig.ValField(_field0, _) ->
            collector.Add(24, 0, 0, (_field0 :> obj))
        | SynMemberSig.NestedType(_field0, _) ->
            collector.Add(54, 0, 0, (_field0 :> obj))
    | 35 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleDecl> raw
        match _value with
        | SynModuleDecl.ModuleAbbrev(_, _, _) -> ()
        | SynModuleDecl.NestedModule(_field0, _, _field2, _, _, _) ->
            collector.Add(12, 0, 0, (_field0 :> obj))
            collectList collector 35 2 (_field2)
        | SynModuleDecl.Let(_, _field1, _, _) ->
            collectList collector 10 1 (_field1)
        | SynModuleDecl.Expr(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynModuleDecl.Types(_field0, _) ->
            collectList collector 51 0 (_field0)
        | SynModuleDecl.Exception(_field0, _) ->
            collector.Add(15, 0, 0, (_field0 :> obj))
        | SynModuleDecl.Open(_field0, _) ->
            collector.Add(39, 0, 0, (_field0 :> obj))
        | SynModuleDecl.Attributes(_field0, _) ->
            collectList collector 9 0 (_field0)
        | SynModuleDecl.HashDirective(_field0, _) ->
            collector.Add(1, 0, 0, (_field0 :> obj))
        | SynModuleDecl.NamespaceFragment(_field0) ->
            collector.Add(36, 0, 0, (_field0 :> obj))
    | 36 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleOrNamespace> raw
        match _value with
        | SynModuleOrNamespace(_, _, _, _field3, _, _field5, _, _, _) ->
            collectList collector 35 3 (_field3)
            collectList collector 9 5 (_field5)
    | 37 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleOrNamespaceSig> raw
        match _value with
        | SynModuleOrNamespaceSig(_, _, _, _field3, _, _field5, _, _, _) ->
            collectList collector 38 3 (_field3)
            collectList collector 9 5 (_field5)
    | 38 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> raw
        match _value with
        | SynModuleSigDecl.ModuleAbbrev(_, _, _) -> ()
        | SynModuleSigDecl.NestedModule(_field0, _, _field2, _, _) ->
            collector.Add(12, 0, 0, (_field0 :> obj))
            collectList collector 38 2 (_field2)
        | SynModuleSigDecl.Val(_field0, _) ->
            collector.Add(62, 0, 0, (_field0 :> obj))
        | SynModuleSigDecl.Types(_field0, _) ->
            collectList collector 54 0 (_field0)
        | SynModuleSigDecl.Exception(_field0, _) ->
            collector.Add(17, 0, 0, (_field0 :> obj))
        | SynModuleSigDecl.Open(_field0, _) ->
            collector.Add(39, 0, 0, (_field0 :> obj))
        | SynModuleSigDecl.HashDirective(_field0, _) ->
            collector.Add(1, 0, 0, (_field0 :> obj))
        | SynModuleSigDecl.NamespaceFragment(_field0) ->
            collector.Add(37, 0, 0, (_field0 :> obj))
    | 39 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynOpenDeclTarget> raw
        match _value with
        | SynOpenDeclTarget.ModuleOrNamespace(_, _) -> ()
        | SynOpenDeclTarget.Type(_field0, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
    | 40 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynPat> raw
        match _value with
        | SynPat.Const(_field0, _) ->
            collector.Add(13, 0, 0, (_field0 :> obj))
        | SynPat.Wild(_) -> ()
        | SynPat.Named(_, _, _, _) -> ()
        | SynPat.Typed(_field0, _field1, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynPat.Attrib(_field0, _field1, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
            collectList collector 9 1 (_field1)
        | SynPat.Or(_field0, _field1, _, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
            collector.Add(40, 1, 0, (_field1 :> obj))
        | SynPat.ListCons(_field0, _field1, _, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
            collector.Add(40, 1, 0, (_field1 :> obj))
        | SynPat.Ands(_field0, _) ->
            collectList collector 40 0 (_field0)
        | SynPat.As(_field0, _field1, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
            collector.Add(40, 1, 0, (_field1 :> obj))
        | SynPat.LongIdent(_, _, _field2, _field3, _, _) ->
            collectOption collector 64 2 (_field2)
            collector.Add(7, 3, 0, (_field3 :> obj))
        | SynPat.Tuple(_, _field1, _, _) ->
            collectList collector 40 1 (_field1)
        | SynPat.Paren(_field0, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
        | SynPat.ArrayOrList(_, _field1, _) ->
            collectList collector 40 1 (_field1)
        | SynPat.Record(_field0, _) ->
            collectList collector 0 0 (_field0)
        | SynPat.Null(_) -> ()
        | SynPat.OptionalVal(_, _) -> ()
        | SynPat.IsInst(_field0, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
        | SynPat.QuoteExpr(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynPat.InstanceMember(_, _, _, _, _) -> ()
        | SynPat.FromParseError(_field0, _) ->
            collector.Add(40, 0, 0, (_field0 :> obj))
    | 41 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynRationalConst> raw
        match _value with
        | SynRationalConst.Integer(_, _) -> ()
        | SynRationalConst.Rational(_, _, _, _, _, _) -> ()
        | SynRationalConst.Negate(_field0, _) ->
            collector.Add(41, 0, 0, (_field0 :> obj))
        | SynRationalConst.Paren(_field0, _) ->
            collector.Add(41, 0, 0, (_field0 :> obj))
    | 42 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynSimplePat> raw
        match _value with
        | SynSimplePat.Id(_, _, _, _, _, _) -> ()
        | SynSimplePat.Typed(_field0, _field1, _) ->
            collector.Add(42, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynSimplePat.Attrib(_field0, _field1, _) ->
            collector.Add(42, 0, 0, (_field0 :> obj))
            collectList collector 9 1 (_field1)
    | 43 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynSimplePats> raw
        match _value with
        | SynSimplePats.SimplePats(_field0, _, _) ->
            collectList collector 42 0 (_field0)
    | 44 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynStaticOptimizationConstraint> raw
        match _value with
        | SynStaticOptimizationConstraint.WhenTyparTyconEqualsTycon(_field0, _field1, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynStaticOptimizationConstraint.WhenTyparIsStruct(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
    | 45 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTupleTypeSegment> raw
        match _value with
        | SynTupleTypeSegment.Type(_field0) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
        | SynTupleTypeSegment.Star(_) -> ()
        | SynTupleTypeSegment.Slash(_) -> ()
    | 46 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypar> raw
        match _value with
        | SynTypar(_, _, _) -> ()
    | 47 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTyparDecl> raw
        match _value with
        | SynTyparDecl(_field0, _field1, _field2, _) ->
            collectList collector 9 0 (_field0)
            collector.Add(46, 1, 0, (_field1 :> obj))
            collectList collector 49 2 (_field2)
    | 48 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTyparDecls> raw
        match _value with
        | SynTyparDecls.PostfixList(_field0, _field1, _) ->
            collectList collector 47 0 (_field0)
            collectList collector 50 1 (_field1)
        | SynTyparDecls.PrefixList(_field0, _) ->
            collectList collector 47 0 (_field0)
        | SynTyparDecls.SinglePrefix(_field0, _) ->
            collector.Add(47, 0, 0, (_field0 :> obj))
    | 49 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynType> raw
        match _value with
        | SynType.LongIdent(_) -> ()
        | SynType.App(_field0, _, _field2, _, _, _, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collectList collector 49 2 (_field2)
        | SynType.LongIdentApp(_field0, _, _, _field3, _, _, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collectList collector 49 3 (_field3)
        | SynType.Tuple(_, _field1, _) ->
            collectList collector 45 1 (_field1)
        | SynType.AnonRecd(_, _field1, _) ->
            let mutable occurrence = 0
            for _item196 in _field1 do
                let (_item197, _item198) = _item196
                collector.Add(49, 1, occurrence, (_item198 :> obj))
                occurrence <- occurrence + 1
        | SynType.Array(_, _field1, _) ->
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynType.Fun(_field0, _field1, _, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynType.Var(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynType.Anon(_) -> ()
        | SynType.WithGlobalConstraints(_field0, _field1, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collectList collector 50 1 (_field1)
        | SynType.HashConstraint(_field0, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
        | SynType.MeasurePower(_field0, _field1, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(41, 1, 0, (_field1 :> obj))
        | SynType.StaticConstant(_field0, _) ->
            collector.Add(13, 0, 0, (_field0 :> obj))
        | SynType.StaticConstantNull(_) -> ()
        | SynType.StaticConstantExpr(_field0, _) ->
            collector.Add(18, 0, 0, (_field0 :> obj))
        | SynType.StaticConstantNamed(_field0, _field1, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynType.WithNull(_field0, _, _, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
        | SynType.Paren(_field0, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
        | SynType.SignatureParameter(_field0, _, _, _field3, _) ->
            collectList collector 9 0 (_field0)
            collector.Add(49, 3, 0, (_field3 :> obj))
        | SynType.Or(_field0, _field1, _, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynType.FromParseError(_) -> ()
        | SynType.Intersection(_field0, _field1, _, _) ->
            collectOption collector 46 0 (_field0)
            collectList collector 49 1 (_field1)
    | 50 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeConstraint> raw
        match _value with
        | SynTypeConstraint.WhereTyparIsValueType(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynTypeConstraint.WhereTyparIsReferenceType(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynTypeConstraint.WhereTyparIsUnmanaged(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynTypeConstraint.WhereTyparSupportsNull(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynTypeConstraint.WhereTyparNotSupportsNull(_field0, _, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynTypeConstraint.WhereTyparIsComparable(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynTypeConstraint.WhereTyparIsEquatable(_field0, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
        | SynTypeConstraint.WhereTyparDefaultsToType(_field0, _field1, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynTypeConstraint.WhereTyparSubtypeOfType(_field0, _field1, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynTypeConstraint.WhereTyparSupportsMember(_field0, _field1, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(34, 1, 0, (_field1 :> obj))
        | SynTypeConstraint.WhereTyparIsEnum(_field0, _field1, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
            collectList collector 49 1 (_field1)
        | SynTypeConstraint.WhereTyparIsDelegate(_field0, _field1, _) ->
            collector.Add(46, 0, 0, (_field0 :> obj))
            collectList collector 49 1 (_field1)
        | SynTypeConstraint.WhereSelfConstrained(_field0, _) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
    | 51 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefn> raw
        match _value with
        | SynTypeDefn(_field0, _field1, _field2, _field3, _, _) ->
            collector.Add(12, 0, 0, (_field0 :> obj))
            collector.Add(53, 1, 0, (_field1 :> obj))
            collectList collector 32 2 (_field2)
            collectOption collector 32 3 (_field3)
    | 52 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> raw
        match _value with
        | SynTypeDefnKind.Unspecified -> ()
        | SynTypeDefnKind.Class -> ()
        | SynTypeDefnKind.Interface -> ()
        | SynTypeDefnKind.Struct -> ()
        | SynTypeDefnKind.Record -> ()
        | SynTypeDefnKind.Union -> ()
        | SynTypeDefnKind.Abbrev -> ()
        | SynTypeDefnKind.Opaque -> ()
        | SynTypeDefnKind.Augmentation(_) -> ()
        | SynTypeDefnKind.IL -> ()
        | SynTypeDefnKind.Delegate(_field0, _field1) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(61, 1, 0, (_field1 :> obj))
    | 53 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnRepr> raw
        match _value with
        | SynTypeDefnRepr.ObjectModel(_field0, _field1, _) ->
            collector.Add(52, 0, 0, (_field0 :> obj))
            collectList collector 32 1 (_field1)
        | SynTypeDefnRepr.Simple(_field0, _) ->
            collector.Add(56, 0, 0, (_field0 :> obj))
        | SynTypeDefnRepr.Exception(_field0) ->
            collector.Add(16, 0, 0, (_field0 :> obj))
    | 54 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnSig> raw
        match _value with
        | SynTypeDefnSig(_field0, _field1, _field2, _, _) ->
            collector.Add(12, 0, 0, (_field0 :> obj))
            collector.Add(55, 1, 0, (_field1 :> obj))
            collectList collector 34 2 (_field2)
    | 55 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnSigRepr> raw
        match _value with
        | SynTypeDefnSigRepr.ObjectModel(_field0, _field1, _) ->
            collector.Add(52, 0, 0, (_field0 :> obj))
            collectList collector 34 1 (_field1)
        | SynTypeDefnSigRepr.Simple(_field0, _) ->
            collector.Add(56, 0, 0, (_field0 :> obj))
        | SynTypeDefnSigRepr.Exception(_field0) ->
            collector.Add(16, 0, 0, (_field0 :> obj))
    | 56 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> raw
        match _value with
        | SynTypeDefnSimpleRepr.Union(_, _field1, _) ->
            collectList collector 58 1 (_field1)
        | SynTypeDefnSimpleRepr.Enum(_field0, _) ->
            collectList collector 14 0 (_field0)
        | SynTypeDefnSimpleRepr.Record(_, _field1, _) ->
            collectList collector 25 1 (_field1)
        | SynTypeDefnSimpleRepr.General(_field0, _field1, _field2, _field3, _, _, _field6, _) ->
            collector.Add(52, 0, 0, (_field0 :> obj))
            let mutable occurrence = 0
            for _item199 in _field1 do
                let (_item200, _item201, _item202) = _item199
                collector.Add(49, 1, occurrence, (_item200 :> obj))
                occurrence <- occurrence + 1
            let mutable occurrence = 0
            for _item203 in _field2 do
                let (_item204, _item205) = _item203
                collector.Add(62, 2, occurrence, (_item204 :> obj))
                occurrence <- occurrence + 1
                collector.Add(33, 2, occurrence, (_item205 :> obj))
                occurrence <- occurrence + 1
            collectList collector 24 3 (_field3)
            collectOption collector 40 6 (_field6)
        | SynTypeDefnSimpleRepr.LibraryOnlyILAssembly(_, _) -> ()
        | SynTypeDefnSimpleRepr.TypeAbbrev(_, _field1, _) ->
            collector.Add(49, 1, 0, (_field1 :> obj))
        | SynTypeDefnSimpleRepr.None(_) -> ()
        | SynTypeDefnSimpleRepr.Exception(_field0) ->
            collector.Add(16, 0, 0, (_field0 :> obj))
    | 57 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynTypeSpread> raw
        match _value with
        | SynTypeSpread(_, _field1, _) ->
            collector.Add(49, 1, 0, (_field1 :> obj))
    | 58 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynUnionCase> raw
        match _value with
        | SynUnionCase(_field0, _, _field2, _, _, _, _) ->
            collectList collector 9 0 (_field0)
            collector.Add(59, 2, 0, (_field2 :> obj))
    | 59 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynUnionCaseKind> raw
        match _value with
        | SynUnionCaseKind.Fields(_field0) ->
            collectList collector 24 0 (_field0)
        | SynUnionCaseKind.FullType(_field0, _field1) ->
            collector.Add(49, 0, 0, (_field0 :> obj))
            collector.Add(61, 1, 0, (_field1 :> obj))
    | 60 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValData> raw
        match _value with
        | SynValData(_field0, _field1, _) ->
            collectOption collector 33 0 (_field0)
            collector.Add(61, 1, 0, (_field1 :> obj))
    | 61 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValInfo> raw
        match _value with
        | SynValInfo(_field0, _field1) ->
            let mutable occurrence = 0
            for _item206 in _field0 do
                for _item207 in _item206 do
                    collector.Add(6, 0, occurrence, (_item207 :> obj))
                    occurrence <- occurrence + 1
            collector.Add(6, 1, 0, (_field1 :> obj))
    | 62 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValSig> raw
        match _value with
        | SynValSig(_field0, _, _field2, _field3, _field4, _, _, _, _field8, _field9, _, _) ->
            collectList collector 9 0 (_field0)
            collector.Add(64, 2, 0, (_field2 :> obj))
            collector.Add(49, 3, 0, (_field3 :> obj))
            collector.Add(61, 4, 0, (_field4 :> obj))
            collector.Add(63, 8, 0, (_field8 :> obj))
            collectOption collector 18 9 (_field9)
    | 63 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValSigAccess> raw
        match _value with
        | SynValSigAccess.Single(_) -> ()
        | SynValSigAccess.GetSet(_, _, _) -> ()
    | 64 ->
        let _value = unbox<FSharp.Compiler.Syntax.SynValTyparDecls> raw
        match _value with
        | SynValTyparDecls(_field0, _) ->
            collectOption collector 48 0 (_field0)
    | _ -> invalidOp "Unmapped syntax type."

let wrap (frame: Frame) : IAnalysisNode =
    match frame.Kind with
    | 19 -> NamePatPairFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.NamePatPairField> frame.Value) :> IAnalysisNode
    | 20 -> ParsedHashDirectiveAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedHashDirective> frame.Value) :> IAnalysisNode
    | 21 -> ParsedHashDirectiveArgumentIdentAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedHashDirectiveArgument> frame.Value) :> IAnalysisNode
    | 22 -> ParsedHashDirectiveArgumentInt32Adapter(frame, unbox<FSharp.Compiler.Syntax.ParsedHashDirectiveArgument> frame.Value) :> IAnalysisNode
    | 23 -> ParsedHashDirectiveArgumentLongIdentAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedHashDirectiveArgument> frame.Value) :> IAnalysisNode
    | 24 -> ParsedHashDirectiveArgumentStringAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedHashDirectiveArgument> frame.Value) :> IAnalysisNode
    | 25 -> ParsedHashDirectiveArgumentSourceIdentifierAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedHashDirectiveArgument> frame.Value) :> IAnalysisNode
    | 26 -> ParsedImplFileInputAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedImplFileInput> frame.Value) :> IAnalysisNode
    | 27 -> ParsedInputImplFileAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedInput> frame.Value) :> IAnalysisNode
    | 28 -> ParsedInputSigFileAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedInput> frame.Value) :> IAnalysisNode
    | 29 -> ParsedSigFileInputAdapter(frame, unbox<FSharp.Compiler.Syntax.ParsedSigFileInput> frame.Value) :> IAnalysisNode
    | 32 -> SynArgInfoAdapter(frame, unbox<FSharp.Compiler.Syntax.SynArgInfo> frame.Value) :> IAnalysisNode
    | 33 -> SynArgPatsPatsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynArgPats> frame.Value) :> IAnalysisNode
    | 34 -> SynArgPatsNamePatPairsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynArgPats> frame.Value) :> IAnalysisNode
    | 35 -> SynAttributeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynAttribute> frame.Value) :> IAnalysisNode
    | 36 -> SynAttributeListAdapter(frame, unbox<FSharp.Compiler.Syntax.SynAttributeList> frame.Value) :> IAnalysisNode
    | 37 -> SynBindingAdapter(frame, unbox<FSharp.Compiler.Syntax.SynBinding> frame.Value) :> IAnalysisNode
    | 38 -> SynBindingReturnInfoAdapter(frame, unbox<FSharp.Compiler.Syntax.SynBindingReturnInfo> frame.Value) :> IAnalysisNode
    | 39 -> SynComponentInfoAdapter(frame, unbox<FSharp.Compiler.Syntax.SynComponentInfo> frame.Value) :> IAnalysisNode
    | 40 -> SynConstUnitAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 41 -> SynConstBoolAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 42 -> SynConstSByteAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 43 -> SynConstByteAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 44 -> SynConstInt16Adapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 45 -> SynConstUInt16Adapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 46 -> SynConstInt32Adapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 47 -> SynConstUInt32Adapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 48 -> SynConstInt64Adapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 49 -> SynConstUInt64Adapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 50 -> SynConstIntPtrAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 51 -> SynConstUIntPtrAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 52 -> SynConstSingleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 53 -> SynConstDoubleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 54 -> SynConstCharAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 55 -> SynConstDecimalAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 56 -> SynConstUserNumAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 57 -> SynConstStringAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 58 -> SynConstBytesAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 59 -> SynConstUInt16sAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 60 -> SynConstMeasureAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 61 -> SynConstSourceIdentifierAdapter(frame, unbox<FSharp.Compiler.Syntax.SynConst> frame.Value) :> IAnalysisNode
    | 62 -> SynEnumCaseAdapter(frame, unbox<FSharp.Compiler.Syntax.SynEnumCase> frame.Value) :> IAnalysisNode
    | 63 -> SynExceptionDefnAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExceptionDefn> frame.Value) :> IAnalysisNode
    | 64 -> SynExceptionDefnReprAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExceptionDefnRepr> frame.Value) :> IAnalysisNode
    | 65 -> SynExceptionSigAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExceptionSig> frame.Value) :> IAnalysisNode
    | 66 -> SynExprParenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 67 -> SynExprQuoteAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 68 -> SynExprConstAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 69 -> SynExprTypedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 70 -> SynExprTupleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 71 -> SynExprAnonRecdAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 72 -> SynExprArrayOrListAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 73 -> SynExprRecordAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 74 -> SynExprNewAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 75 -> SynExprObjExprAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 76 -> SynExprWhileAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 77 -> SynExprForAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 78 -> SynExprForEachAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 79 -> SynExprArrayOrListComputedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 80 -> SynExprIndexRangeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 81 -> SynExprIndexFromEndAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 82 -> SynExprComputationExprAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 83 -> SynExprLambdaAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 84 -> SynExprMatchLambdaAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 85 -> SynExprMatchAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 86 -> SynExprDoAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 87 -> SynExprAssertAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 88 -> SynExprAppAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 89 -> SynExprTypeAppAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 90 -> SynExprTryWithAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 91 -> SynExprTryFinallyAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 92 -> SynExprLazyAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 93 -> SynExprSequentialAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 94 -> SynExprIfThenElseAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 95 -> SynExprTyparAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 96 -> SynExprIdentAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 97 -> SynExprLongIdentAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 98 -> SynExprLongIdentSetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 99 -> SynExprDotGetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 100 -> SynExprDotLambdaAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 101 -> SynExprDotSetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 102 -> SynExprSetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 103 -> SynExprDotIndexedGetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 104 -> SynExprDotIndexedSetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 105 -> SynExprNamedIndexedPropertySetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 106 -> SynExprDotNamedIndexedPropertySetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 107 -> SynExprTypeTestAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 108 -> SynExprUpcastAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 109 -> SynExprDowncastAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 110 -> SynExprInferredUpcastAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 111 -> SynExprInferredDowncastAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 112 -> SynExprNullAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 113 -> SynExprAddressOfAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 114 -> SynExprTraitCallAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 115 -> SynExprJoinInAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 116 -> SynExprImplicitZeroAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 117 -> SynExprSequentialOrImplicitYieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 118 -> SynExprYieldOrReturnAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 119 -> SynExprYieldOrReturnFromAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 120 -> SynExprLetOrUseAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 121 -> SynExprMatchBangAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 122 -> SynExprDoBangAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 123 -> SynExprWhileBangAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 124 -> SynExprLibraryOnlyILAssemblyAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 125 -> SynExprLibraryOnlyStaticOptimizationAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 126 -> SynExprLibraryOnlyUnionCaseFieldGetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 127 -> SynExprLibraryOnlyUnionCaseFieldSetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 128 -> SynExprArbitraryAfterErrorAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 129 -> SynExprFromParseErrorAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 130 -> SynExprDiscardAfterMissingQualificationAfterDotAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 131 -> SynExprFixedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 132 -> SynExprInterpolatedStringAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 134 -> SynExprDynamicAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExpr> frame.Value) :> IAnalysisNode
    | 135 -> SynExprAnonRecordFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExprAnonRecordField> frame.Value) :> IAnalysisNode
    | 136 -> SynExprAnonRecordFieldOrSpreadFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExprAnonRecordFieldOrSpread> frame.Value) :> IAnalysisNode
    | 137 -> SynExprAnonRecordFieldOrSpreadSpreadAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExprAnonRecordFieldOrSpread> frame.Value) :> IAnalysisNode
    | 138 -> SynExprRecordFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExprRecordField> frame.Value) :> IAnalysisNode
    | 139 -> SynExprRecordFieldOrSpreadFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExprRecordFieldOrSpread> frame.Value) :> IAnalysisNode
    | 140 -> SynExprRecordFieldOrSpreadSpreadAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExprRecordFieldOrSpread> frame.Value) :> IAnalysisNode
    | 141 -> SynExprSpreadAdapter(frame, unbox<FSharp.Compiler.Syntax.SynExprSpread> frame.Value) :> IAnalysisNode
    | 142 -> SynFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynField> frame.Value) :> IAnalysisNode
    | 143 -> SynFieldOrSpreadFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynFieldOrSpread> frame.Value) :> IAnalysisNode
    | 144 -> SynFieldOrSpreadSpreadAdapter(frame, unbox<FSharp.Compiler.Syntax.SynFieldOrSpread> frame.Value) :> IAnalysisNode
    | 145 -> SynInterfaceImplAdapter(frame, unbox<FSharp.Compiler.Syntax.SynInterfaceImpl> frame.Value) :> IAnalysisNode
    | 146 -> SynInterpolatedStringPartStringAdapter(frame, unbox<FSharp.Compiler.Syntax.SynInterpolatedStringPart> frame.Value) :> IAnalysisNode
    | 147 -> SynInterpolatedStringPartFillExprAdapter(frame, unbox<FSharp.Compiler.Syntax.SynInterpolatedStringPart> frame.Value) :> IAnalysisNode
    | 148 -> SynInterpolationFormattingDotNetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynInterpolationFormatting> frame.Value) :> IAnalysisNode
    | 149 -> SynInterpolationFormattingPrintfAdapter(frame, unbox<FSharp.Compiler.Syntax.SynInterpolationFormatting> frame.Value) :> IAnalysisNode
    | 150 -> SynLetOrUseAdapter(frame, unbox<FSharp.Compiler.Syntax.SynLetOrUse> frame.Value) :> IAnalysisNode
    | 151 -> SynMatchClauseAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMatchClause> frame.Value) :> IAnalysisNode
    | 152 -> SynMeasureNamedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 153 -> SynMeasureProductAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 154 -> SynMeasureSeqAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 155 -> SynMeasureDivideAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 156 -> SynMeasurePowerAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 157 -> SynMeasureOneAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 158 -> SynMeasureAnonAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 159 -> SynMeasureVarAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 160 -> SynMeasureParenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMeasure> frame.Value) :> IAnalysisNode
    | 161 -> SynMemberDefnOpenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 162 -> SynMemberDefnMemberAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 163 -> SynMemberDefnGetSetMemberAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 164 -> SynMemberDefnImplicitCtorAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 165 -> SynMemberDefnImplicitInheritAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 166 -> SynMemberDefnLetBindingsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 167 -> SynMemberDefnAbstractSlotAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 168 -> SynMemberDefnInterfaceAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 169 -> SynMemberDefnInheritAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 170 -> SynMemberDefnValFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 171 -> SynMemberDefnNestedTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 172 -> SynMemberDefnAutoPropertyAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberDefn> frame.Value) :> IAnalysisNode
    | 173 -> SynMemberFlagsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberFlags> frame.Value) :> IAnalysisNode
    | 174 -> SynMemberSigMemberAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberSig> frame.Value) :> IAnalysisNode
    | 175 -> SynMemberSigInterfaceAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberSig> frame.Value) :> IAnalysisNode
    | 176 -> SynMemberSigInheritAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberSig> frame.Value) :> IAnalysisNode
    | 177 -> SynMemberSigValFieldAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberSig> frame.Value) :> IAnalysisNode
    | 178 -> SynMemberSigNestedTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynMemberSig> frame.Value) :> IAnalysisNode
    | 179 -> SynModuleDeclModuleAbbrevAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 180 -> SynModuleDeclNestedModuleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 181 -> SynModuleDeclLetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 182 -> SynModuleDeclExprAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 183 -> SynModuleDeclTypesAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 184 -> SynModuleDeclExceptionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 185 -> SynModuleDeclOpenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 186 -> SynModuleDeclAttributesAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 187 -> SynModuleDeclHashDirectiveAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 188 -> SynModuleDeclNamespaceFragmentAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleDecl> frame.Value) :> IAnalysisNode
    | 189 -> SynModuleOrNamespaceAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleOrNamespace> frame.Value) :> IAnalysisNode
    | 190 -> SynModuleOrNamespaceSigAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleOrNamespaceSig> frame.Value) :> IAnalysisNode
    | 191 -> SynModuleSigDeclModuleAbbrevAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 192 -> SynModuleSigDeclNestedModuleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 193 -> SynModuleSigDeclValAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 194 -> SynModuleSigDeclTypesAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 195 -> SynModuleSigDeclExceptionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 196 -> SynModuleSigDeclOpenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 197 -> SynModuleSigDeclHashDirectiveAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 198 -> SynModuleSigDeclNamespaceFragmentAdapter(frame, unbox<FSharp.Compiler.Syntax.SynModuleSigDecl> frame.Value) :> IAnalysisNode
    | 199 -> SynOpenDeclTargetModuleOrNamespaceAdapter(frame, unbox<FSharp.Compiler.Syntax.SynOpenDeclTarget> frame.Value) :> IAnalysisNode
    | 200 -> SynOpenDeclTargetTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynOpenDeclTarget> frame.Value) :> IAnalysisNode
    | 201 -> SynPatConstAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 202 -> SynPatWildAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 203 -> SynPatNamedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 204 -> SynPatTypedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 205 -> SynPatAttribAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 206 -> SynPatOrAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 207 -> SynPatListConsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 208 -> SynPatAndsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 209 -> SynPatAsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 210 -> SynPatLongIdentAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 211 -> SynPatTupleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 212 -> SynPatParenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 213 -> SynPatArrayOrListAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 214 -> SynPatRecordAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 215 -> SynPatNullAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 216 -> SynPatOptionalValAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 217 -> SynPatIsInstAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 218 -> SynPatQuoteExprAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 219 -> SynPatInstanceMemberAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 220 -> SynPatFromParseErrorAdapter(frame, unbox<FSharp.Compiler.Syntax.SynPat> frame.Value) :> IAnalysisNode
    | 221 -> SynRationalConstIntegerAdapter(frame, unbox<FSharp.Compiler.Syntax.SynRationalConst> frame.Value) :> IAnalysisNode
    | 222 -> SynRationalConstRationalAdapter(frame, unbox<FSharp.Compiler.Syntax.SynRationalConst> frame.Value) :> IAnalysisNode
    | 223 -> SynRationalConstNegateAdapter(frame, unbox<FSharp.Compiler.Syntax.SynRationalConst> frame.Value) :> IAnalysisNode
    | 224 -> SynRationalConstParenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynRationalConst> frame.Value) :> IAnalysisNode
    | 225 -> SynSimplePatIdAdapter(frame, unbox<FSharp.Compiler.Syntax.SynSimplePat> frame.Value) :> IAnalysisNode
    | 226 -> SynSimplePatTypedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynSimplePat> frame.Value) :> IAnalysisNode
    | 227 -> SynSimplePatAttribAdapter(frame, unbox<FSharp.Compiler.Syntax.SynSimplePat> frame.Value) :> IAnalysisNode
    | 230 -> SynSimplePatsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynSimplePats> frame.Value) :> IAnalysisNode
    | 231 -> SynStaticOptimizationConstraintWhenTyparTyconEqualsTyconAdapter(frame, unbox<FSharp.Compiler.Syntax.SynStaticOptimizationConstraint> frame.Value) :> IAnalysisNode
    | 232 -> SynStaticOptimizationConstraintWhenTyparIsStructAdapter(frame, unbox<FSharp.Compiler.Syntax.SynStaticOptimizationConstraint> frame.Value) :> IAnalysisNode
    | 233 -> SynTupleTypeSegmentTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTupleTypeSegment> frame.Value) :> IAnalysisNode
    | 234 -> SynTupleTypeSegmentStarAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTupleTypeSegment> frame.Value) :> IAnalysisNode
    | 235 -> SynTupleTypeSegmentSlashAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTupleTypeSegment> frame.Value) :> IAnalysisNode
    | 236 -> SynTyparAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypar> frame.Value) :> IAnalysisNode
    | 237 -> SynTyparDeclAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTyparDecl> frame.Value) :> IAnalysisNode
    | 238 -> SynTyparDeclsPostfixListAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTyparDecls> frame.Value) :> IAnalysisNode
    | 239 -> SynTyparDeclsPrefixListAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTyparDecls> frame.Value) :> IAnalysisNode
    | 240 -> SynTyparDeclsSinglePrefixAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTyparDecls> frame.Value) :> IAnalysisNode
    | 241 -> SynTypeLongIdentAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 242 -> SynTypeAppAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 243 -> SynTypeLongIdentAppAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 244 -> SynTypeTupleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 245 -> SynTypeAnonRecdAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 246 -> SynTypeArrayAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 247 -> SynTypeFunAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 248 -> SynTypeVarAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 249 -> SynTypeAnonAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 250 -> SynTypeWithGlobalConstraintsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 251 -> SynTypeHashConstraintAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 252 -> SynTypeMeasurePowerAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 253 -> SynTypeStaticConstantAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 254 -> SynTypeStaticConstantNullAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 255 -> SynTypeStaticConstantExprAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 256 -> SynTypeStaticConstantNamedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 257 -> SynTypeWithNullAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 258 -> SynTypeParenAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 259 -> SynTypeSignatureParameterAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 260 -> SynTypeOrAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 261 -> SynTypeFromParseErrorAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 262 -> SynTypeIntersectionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynType> frame.Value) :> IAnalysisNode
    | 263 -> SynTypeConstraintWhereTyparIsValueTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 264 -> SynTypeConstraintWhereTyparIsReferenceTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 265 -> SynTypeConstraintWhereTyparIsUnmanagedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 266 -> SynTypeConstraintWhereTyparSupportsNullAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 267 -> SynTypeConstraintWhereTyparNotSupportsNullAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 268 -> SynTypeConstraintWhereTyparIsComparableAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 269 -> SynTypeConstraintWhereTyparIsEquatableAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 270 -> SynTypeConstraintWhereTyparDefaultsToTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 271 -> SynTypeConstraintWhereTyparSubtypeOfTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 272 -> SynTypeConstraintWhereTyparSupportsMemberAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 273 -> SynTypeConstraintWhereTyparIsEnumAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 274 -> SynTypeConstraintWhereTyparIsDelegateAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 275 -> SynTypeConstraintWhereSelfConstrainedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeConstraint> frame.Value) :> IAnalysisNode
    | 276 -> SynTypeDefnAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefn> frame.Value) :> IAnalysisNode
    | 277 -> SynTypeDefnKindUnspecifiedAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 278 -> SynTypeDefnKindClassAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 279 -> SynTypeDefnKindInterfaceAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 280 -> SynTypeDefnKindStructAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 281 -> SynTypeDefnKindRecordAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 282 -> SynTypeDefnKindUnionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 283 -> SynTypeDefnKindAbbrevAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 284 -> SynTypeDefnKindOpaqueAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 285 -> SynTypeDefnKindAugmentationAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 286 -> SynTypeDefnKindILAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 287 -> SynTypeDefnKindDelegateAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnKind> frame.Value) :> IAnalysisNode
    | 288 -> SynTypeDefnReprObjectModelAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnRepr> frame.Value) :> IAnalysisNode
    | 289 -> SynTypeDefnReprSimpleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnRepr> frame.Value) :> IAnalysisNode
    | 290 -> SynTypeDefnReprExceptionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnRepr> frame.Value) :> IAnalysisNode
    | 291 -> SynTypeDefnSigAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSig> frame.Value) :> IAnalysisNode
    | 292 -> SynTypeDefnSigReprObjectModelAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSigRepr> frame.Value) :> IAnalysisNode
    | 293 -> SynTypeDefnSigReprSimpleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSigRepr> frame.Value) :> IAnalysisNode
    | 294 -> SynTypeDefnSigReprExceptionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSigRepr> frame.Value) :> IAnalysisNode
    | 295 -> SynTypeDefnSimpleReprUnionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 296 -> SynTypeDefnSimpleReprEnumAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 297 -> SynTypeDefnSimpleReprRecordAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 298 -> SynTypeDefnSimpleReprGeneralAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 299 -> SynTypeDefnSimpleReprLibraryOnlyILAssemblyAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 300 -> SynTypeDefnSimpleReprTypeAbbrevAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 301 -> SynTypeDefnSimpleReprNoneAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 302 -> SynTypeDefnSimpleReprExceptionAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeDefnSimpleRepr> frame.Value) :> IAnalysisNode
    | 303 -> SynTypeSpreadAdapter(frame, unbox<FSharp.Compiler.Syntax.SynTypeSpread> frame.Value) :> IAnalysisNode
    | 304 -> SynUnionCaseAdapter(frame, unbox<FSharp.Compiler.Syntax.SynUnionCase> frame.Value) :> IAnalysisNode
    | 305 -> SynUnionCaseKindFieldsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynUnionCaseKind> frame.Value) :> IAnalysisNode
    | 306 -> SynUnionCaseKindFullTypeAdapter(frame, unbox<FSharp.Compiler.Syntax.SynUnionCaseKind> frame.Value) :> IAnalysisNode
    | 307 -> SynValDataAdapter(frame, unbox<FSharp.Compiler.Syntax.SynValData> frame.Value) :> IAnalysisNode
    | 308 -> SynValInfoAdapter(frame, unbox<FSharp.Compiler.Syntax.SynValInfo> frame.Value) :> IAnalysisNode
    | 309 -> SynValSigAdapter(frame, unbox<FSharp.Compiler.Syntax.SynValSig> frame.Value) :> IAnalysisNode
    | 310 -> SynValSigAccessSingleAdapter(frame, unbox<FSharp.Compiler.Syntax.SynValSigAccess> frame.Value) :> IAnalysisNode
    | 311 -> SynValSigAccessGetSetAdapter(frame, unbox<FSharp.Compiler.Syntax.SynValSigAccess> frame.Value) :> IAnalysisNode
    | 312 -> SynValTyparDeclsAdapter(frame, unbox<FSharp.Compiler.Syntax.SynValTyparDecls> frame.Value) :> IAnalysisNode
    | _ -> invalidOp "Unmapped syntax kind."
