// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
namespace FSharp.Compiler

open System
open FSharp.Analyzers
open FSharp.Compiler.AnalyzerTree
open FSharp.Compiler.AnalyzerProjection
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text

type internal AnalyzerSymbolAdapters =
    static member Constant(_owner, _projection, _value: objnull, isUnit) =
        let kind, typeValue =
            match _value with
            | null -> (if isUnit then ConstantKind.Unit else ConstantKind.Null), None
            | :? bool -> ConstantKind.Boolean, None
            | :? byte -> ConstantKind.Byte, None
            | :? sbyte -> ConstantKind.SByte, None
            | :? int16 -> ConstantKind.Int16, None
            | :? uint16 -> ConstantKind.UInt16, None
            | :? int -> ConstantKind.Int32, None
            | :? uint32 -> ConstantKind.UInt32, None
            | :? int64 -> ConstantKind.Int64, None
            | :? uint64 -> ConstantKind.UInt64, None
            | :? nativeint -> ConstantKind.NativeInt, None
            | :? unativeint -> ConstantKind.UNativeInt, None
            | :? float32 -> ConstantKind.Single, None
            | :? float -> ConstantKind.Double, None
            | :? decimal -> ConstantKind.Decimal, None
            | :? char -> ConstantKind.Char, None
            | :? string -> ConstantKind.String, None
            | :? FSharpType as ty -> ConstantKind.Type, Some(AnalyzerSymbolAdapters.FSharpType(_owner, _projection, ty))
            | :? Array -> ConstantKind.Array, None
            | _ -> invalidOp $"Unsupported FCS constant payload: {_value.GetType().FullName}"
        let arrayValue =
            lazy (match _value with
                  | :? Array as values -> Some [ for item in values -> AnalyzerSymbolAdapters.Constant(_owner, _projection, item, false) ]
                  | _ -> None)
        ConstantValue(kind, _value, typeValue, arrayValue)

    static member FSharpAbstractParameter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAbstractParameter) : IFSharpAbstractParameter =
        FSharpAbstractParameterAdapter(_owner, _projection, _value) :> IFSharpAbstractParameter

    static member FSharpAbstractSignature(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAbstractSignature) : IFSharpAbstractSignature =
        FSharpAbstractSignatureAdapter(_owner, _projection, _value) :> IFSharpAbstractSignature

    static member FSharpAccessibility(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAccessibility) : IFSharpAccessibility =
        FSharpAccessibilityAdapter(_owner, _projection, _value) :> IFSharpAccessibility

    static member FSharpActivePatternCase(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpActivePatternCase) : IFSharpActivePatternCase =
        FSharpActivePatternCaseAdapter(_owner, _projection, _value) :> IFSharpActivePatternCase

    static member FSharpActivePatternGroup(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpActivePatternGroup) : IFSharpActivePatternGroup =
        FSharpActivePatternGroupAdapter(_owner, _projection, _value) :> IFSharpActivePatternGroup

    static member FSharpAnonRecordTypeDetails(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAnonRecordTypeDetails) : IFSharpAnonRecordTypeDetails =
        FSharpAnonRecordTypeDetailsAdapter(_owner, _projection, _value) :> IFSharpAnonRecordTypeDetails

    static member FSharpAssembly(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAssembly) : IFSharpAssembly =
        FSharpAssemblyAdapter(_owner, _projection, _value) :> IFSharpAssembly

    static member FSharpAssemblySignature(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAssemblySignature) : IFSharpAssemblySignature =
        FSharpAssemblySignatureAdapter(_owner, _projection, _value) :> IFSharpAssemblySignature

    static member FSharpAttribute(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAttribute) : IFSharpAttribute =
        FSharpAttributeAdapter(_owner, _projection, _value) :> IFSharpAttribute

    static member FSharpDelegateSignature(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpDelegateSignature) : IFSharpDelegateSignature =
        FSharpDelegateSignatureAdapter(_owner, _projection, _value) :> IFSharpDelegateSignature

    static member FSharpEntity(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpEntity) : IFSharpEntity =
        FSharpEntityAdapter(_owner, _projection, _value) :> IFSharpEntity

    static member FSharpField(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpField) : IFSharpField =
        FSharpFieldAdapter(_owner, _projection, _value) :> IFSharpField

    static member FSharpGenericParameter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameter) : IFSharpGenericParameter =
        FSharpGenericParameterAdapter(_owner, _projection, _value) :> IFSharpGenericParameter

    static member FSharpGenericParameterConstraint(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterConstraint) : IFSharpGenericParameterConstraint =
        FSharpGenericParameterConstraintAdapter(_owner, _projection, _value) :> IFSharpGenericParameterConstraint

    static member FSharpGenericParameterDefaultsToConstraint(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterDefaultsToConstraint) : IFSharpGenericParameterDefaultsToConstraint =
        FSharpGenericParameterDefaultsToConstraintAdapter(_owner, _projection, _value) :> IFSharpGenericParameterDefaultsToConstraint

    static member FSharpGenericParameterDelegateConstraint(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterDelegateConstraint) : IFSharpGenericParameterDelegateConstraint =
        FSharpGenericParameterDelegateConstraintAdapter(_owner, _projection, _value) :> IFSharpGenericParameterDelegateConstraint

    static member FSharpGenericParameterMemberConstraint(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterMemberConstraint) : IFSharpGenericParameterMemberConstraint =
        FSharpGenericParameterMemberConstraintAdapter(_owner, _projection, _value) :> IFSharpGenericParameterMemberConstraint

    static member FSharpMemberOrFunctionOrValue(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) : IFSharpMemberOrFunctionOrValue =
        FSharpMemberOrFunctionOrValueAdapter(_owner, _projection, _value) :> IFSharpMemberOrFunctionOrValue

    static member FSharpObsoleteDiagnosticInfo(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpObsoleteDiagnosticInfo) : IFSharpObsoleteDiagnosticInfo =
        FSharpObsoleteDiagnosticInfoAdapter(_owner, _projection, _value) :> IFSharpObsoleteDiagnosticInfo

    static member FSharpOpenDeclaration(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpOpenDeclaration) : IFSharpOpenDeclaration =
        FSharpOpenDeclarationAdapter(_owner, _projection, _value) :> IFSharpOpenDeclaration

    static member FSharpParameter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpParameter) : IFSharpParameter =
        FSharpParameterAdapter(_owner, _projection, _value) :> IFSharpParameter

#if !NO_TYPEPROVIDERS
    static member FSharpStaticParameter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpStaticParameter) : IFSharpStaticParameter =
        FSharpStaticParameterAdapter(_owner, _projection, _value) :> IFSharpStaticParameter
#endif

    static member FSharpSymbol(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpSymbol) : IFSharpSymbol =
        match _value with
        | :? FSharp.Compiler.Symbols.FSharpActivePatternCase as _value -> FSharpActivePatternCaseAdapter(_owner, _projection, _value) :> IFSharpSymbol
        | :? FSharp.Compiler.Symbols.FSharpEntity as _value -> FSharpEntityAdapter(_owner, _projection, _value) :> IFSharpSymbol
        | :? FSharp.Compiler.Symbols.FSharpField as _value -> FSharpFieldAdapter(_owner, _projection, _value) :> IFSharpSymbol
        | :? FSharp.Compiler.Symbols.FSharpGenericParameter as _value -> FSharpGenericParameterAdapter(_owner, _projection, _value) :> IFSharpSymbol
        | :? FSharp.Compiler.Symbols.FSharpGenericParameterMemberConstraint as _value -> FSharpGenericParameterMemberConstraintAdapter(_owner, _projection, _value) :> IFSharpSymbol
        | :? FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue as _value -> FSharpMemberOrFunctionOrValueAdapter(_owner, _projection, _value) :> IFSharpSymbol
        | :? FSharp.Compiler.Symbols.FSharpParameter as _value -> FSharpParameterAdapter(_owner, _projection, _value) :> IFSharpSymbol
#if !NO_TYPEPROVIDERS
        | :? FSharp.Compiler.Symbols.FSharpStaticParameter as _value -> FSharpStaticParameterAdapter(_owner, _projection, _value) :> IFSharpSymbol
#endif
        | :? FSharp.Compiler.Symbols.FSharpUnionCase as _value -> FSharpUnionCaseAdapter(_owner, _projection, _value) :> IFSharpSymbol
        | _ -> FSharpSymbolAdapter(_owner, _projection, _value) :> IFSharpSymbol

    static member FSharpType(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpType) : IFSharpType =
        FSharpTypeAdapter(_owner, _projection, _value) :> IFSharpType

    static member FSharpUnionCase(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpUnionCase) : IFSharpUnionCase =
        FSharpUnionCaseAdapter(_owner, _projection, _value) :> IFSharpUnionCase

    static member FSharpXmlDoc(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpXmlDoc) : IFSharpXmlDoc =
        match _value with
        | FSharpXmlDoc.None -> FSharpXmlDocNoneAdapter(_owner, _projection, _value) :> IFSharpXmlDoc
        | FSharpXmlDoc.FromXmlText(_) -> FSharpXmlDocFromXmlTextAdapter(_owner, _projection, _value) :> IFSharpXmlDoc
        | FSharpXmlDoc.FromXmlFile(_, _) -> FSharpXmlDocFromXmlFileAdapter(_owner, _projection, _value) :> IFSharpXmlDoc

    static member CommentTrivia(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.CommentTrivia) : ICommentTrivia =
        match _value with
        | CommentTrivia.LineComment(_) -> CommentTriviaLineCommentAdapter(_owner, _projection, _value) :> ICommentTrivia
        | CommentTrivia.BlockComment(_) -> CommentTriviaBlockCommentAdapter(_owner, _projection, _value) :> ICommentTrivia

    static member ConditionalDirectiveTrivia(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.ConditionalDirectiveTrivia) : IConditionalDirectiveTrivia =
        match _value with
        | ConditionalDirectiveTrivia.If(_, _) -> ConditionalDirectiveTriviaIfAdapter(_owner, _projection, _value) :> IConditionalDirectiveTrivia
        | ConditionalDirectiveTrivia.Elif(_, _) -> ConditionalDirectiveTriviaElifAdapter(_owner, _projection, _value) :> IConditionalDirectiveTrivia
        | ConditionalDirectiveTrivia.Else(_) -> ConditionalDirectiveTriviaElseAdapter(_owner, _projection, _value) :> IConditionalDirectiveTrivia
        | ConditionalDirectiveTrivia.EndIf(_) -> ConditionalDirectiveTriviaEndIfAdapter(_owner, _projection, _value) :> IConditionalDirectiveTrivia

    static member GetSetKeywords(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.GetSetKeywords) : IGetSetKeywords =
        match _value with
        | GetSetKeywords.Get(_) -> GetSetKeywordsGetAdapter(_owner, _projection, _value) :> IGetSetKeywords
        | GetSetKeywords.Set(_) -> GetSetKeywordsSetAdapter(_owner, _projection, _value) :> IGetSetKeywords
        | GetSetKeywords.GetSet(_, _) -> GetSetKeywordsGetSetAdapter(_owner, _projection, _value) :> IGetSetKeywords

    static member IfDirectiveExpression(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.IfDirectiveExpression) : IIfDirectiveExpression =
        match _value with
        | IfDirectiveExpression.And(_, _) -> IfDirectiveExpressionAndAdapter(_owner, _projection, _value) :> IIfDirectiveExpression
        | IfDirectiveExpression.Or(_, _) -> IfDirectiveExpressionOrAdapter(_owner, _projection, _value) :> IIfDirectiveExpression
        | IfDirectiveExpression.Not(_) -> IfDirectiveExpressionNotAdapter(_owner, _projection, _value) :> IIfDirectiveExpression
        | IfDirectiveExpression.Ident(_) -> IfDirectiveExpressionIdentAdapter(_owner, _projection, _value) :> IIfDirectiveExpression

    static member SynLeadingKeyword(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) : ISynLeadingKeyword =
        match _value with
        | SynLeadingKeyword.Let(_) -> SynLeadingKeywordLetAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.LetBang(_) -> SynLeadingKeywordLetBangAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.LetRec(_, _) -> SynLeadingKeywordLetRecAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.And(_) -> SynLeadingKeywordAndAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.AndBang(_) -> SynLeadingKeywordAndBangAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Use(_) -> SynLeadingKeywordUseAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.UseBang(_) -> SynLeadingKeywordUseBangAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.UseRec(_, _) -> SynLeadingKeywordUseRecAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Extern(_) -> SynLeadingKeywordExternAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Member(_) -> SynLeadingKeywordMemberAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.MemberVal(_, _) -> SynLeadingKeywordMemberValAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Override(_) -> SynLeadingKeywordOverrideAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.OverrideVal(_, _) -> SynLeadingKeywordOverrideValAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Abstract(_) -> SynLeadingKeywordAbstractAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.AbstractMember(_, _) -> SynLeadingKeywordAbstractMemberAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Static(_) -> SynLeadingKeywordStaticAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticMember(_, _) -> SynLeadingKeywordStaticMemberAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticMemberVal(_, _, _) -> SynLeadingKeywordStaticMemberValAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticAbstract(_, _) -> SynLeadingKeywordStaticAbstractAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticAbstractMember(_, _, _) -> SynLeadingKeywordStaticAbstractMemberAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticVal(_, _) -> SynLeadingKeywordStaticValAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticLet(_, _) -> SynLeadingKeywordStaticLetAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticLetRec(_, _, _) -> SynLeadingKeywordStaticLetRecAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.StaticDo(_, _) -> SynLeadingKeywordStaticDoAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Default(_) -> SynLeadingKeywordDefaultAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.DefaultVal(_, _) -> SynLeadingKeywordDefaultValAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Val(_) -> SynLeadingKeywordValAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.New(_) -> SynLeadingKeywordNewAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Do(_) -> SynLeadingKeywordDoAdapter(_owner, _projection, _value) :> ISynLeadingKeyword
        | SynLeadingKeyword.Synthetic -> SynLeadingKeywordSyntheticAdapter(_owner, _projection, _value) :> ISynLeadingKeyword

    static member SynModuleOrNamespaceLeadingKeyword(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynModuleOrNamespaceLeadingKeyword) : ISynModuleOrNamespaceLeadingKeyword =
        match _value with
        | SynModuleOrNamespaceLeadingKeyword.Module(_) -> SynModuleOrNamespaceLeadingKeywordModuleAdapter(_owner, _projection, _value) :> ISynModuleOrNamespaceLeadingKeyword
        | SynModuleOrNamespaceLeadingKeyword.Namespace(_) -> SynModuleOrNamespaceLeadingKeywordNamespaceAdapter(_owner, _projection, _value) :> ISynModuleOrNamespaceLeadingKeyword
        | SynModuleOrNamespaceLeadingKeyword.None -> SynModuleOrNamespaceLeadingKeywordNoneAdapter(_owner, _projection, _value) :> ISynModuleOrNamespaceLeadingKeyword

    static member SynTypeDefnLeadingKeyword(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynTypeDefnLeadingKeyword) : ISynTypeDefnLeadingKeyword =
        match _value with
        | SynTypeDefnLeadingKeyword.Type(_) -> SynTypeDefnLeadingKeywordTypeAdapter(_owner, _projection, _value) :> ISynTypeDefnLeadingKeyword
        | SynTypeDefnLeadingKeyword.And(_) -> SynTypeDefnLeadingKeywordAndAdapter(_owner, _projection, _value) :> ISynTypeDefnLeadingKeyword
        | SynTypeDefnLeadingKeyword.StaticType(_, _) -> SynTypeDefnLeadingKeywordStaticTypeAdapter(_owner, _projection, _value) :> ISynTypeDefnLeadingKeyword
        | SynTypeDefnLeadingKeyword.Synthetic -> SynTypeDefnLeadingKeywordSyntheticAdapter(_owner, _projection, _value) :> ISynTypeDefnLeadingKeyword

    static member WarnDirectiveTrivia(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.WarnDirectiveTrivia) : IWarnDirectiveTrivia =
        match _value with
        | WarnDirectiveTrivia.Nowarn(_) -> WarnDirectiveTriviaNowarnAdapter(_owner, _projection, _value) :> IWarnDirectiveTrivia
        | WarnDirectiveTrivia.Warnon(_) -> WarnDirectiveTriviaWarnonAdapter(_owner, _projection, _value) :> IWarnDirectiveTrivia

and private SymbolAdapter<'T when 'T :> FSharpSymbol>(_owner: Frame option, _projection: IProjection, _value: 'T) =
    member _.Owner = _owner
    member _.Projection = _projection
    member _.Value = _value
    override _.Equals other =
        match other with | :? SymbolAdapter<'T> as other -> _value.IsEffectivelySameAs other.Value | _ -> false
    override _.GetHashCode() = _value.GetEffectivelySameAsHash()
    member _.BaseTryFullName = guarded (fun () -> (_value :> FSharpSymbol).FullName)
    member _.BaseTryDeclarationLocation = (Option.map span ((_value :> FSharpSymbol).DeclarationLocation))
    member _.BaseDisplayName = (_value :> FSharpSymbol).DisplayName
    member _.BaseAccessibility = AnalyzerSymbolAdapters.FSharpAccessibility(_owner, _projection, (_value :> FSharpSymbol).Accessibility)
    member _.BaseAttributes =
            (Seq.map (fun (_item208: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(_owner, _projection, _item208)) ((_value :> FSharpSymbol).Attributes) |> Seq.toList)
    member _.BaseObsoleteDiagnosticInfo =
            (Option.map (fun (_item209: FSharp.Compiler.Symbols.FSharpObsoleteDiagnosticInfo) -> AnalyzerSymbolAdapters.FSharpObsoleteDiagnosticInfo(_owner, _projection, _item209)) ((_value :> FSharpSymbol).ObsoleteDiagnosticInfo))
    interface IFSharpSymbol with
        member _.Assembly = AnalyzerSymbolAdapters.FSharpAssembly(_owner, _projection, (_value :> FSharpSymbol).Assembly)
        member _.IsExplicitlySuppressed = (_value :> FSharpSymbol).IsExplicitlySuppressed
        member this.TryFullName = this.BaseTryFullName
        member this.TryDeclarationLocation = this.BaseTryDeclarationLocation
        member _.ImplementationLocation = (Option.map span ((_value :> FSharpSymbol).ImplementationLocation))
        member _.SignatureLocation = (Option.map span ((_value :> FSharpSymbol).SignatureLocation))
        member _.DisplayNameCore = (_value :> FSharpSymbol).DisplayNameCore
        member this.DisplayName = this.BaseDisplayName
        member this.Accessibility = this.BaseAccessibility
        member this.Attributes = this.BaseAttributes
        member this.ObsoleteDiagnosticInfo = this.BaseObsoleteDiagnosticInfo

and private FSharpSymbolAdapter(_owner, _projection, _value) =
    inherit SymbolAdapter<FSharpSymbol>(_owner, _projection, _value)

and private FSharpAbstractParameterAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAbstractParameter) =
    interface IFSharpAbstractParameter with
        member _.Name = (Option.map (fun (_item210: string) -> _item210) (_value.Name))
        member _.Type = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.Type)
        member _.IsInArg = _value.IsInArg
        member _.IsOutArg = _value.IsOutArg
        member _.IsOptionalArg = _value.IsOptionalArg
        member _.Attributes =
            (Seq.map (fun (_item211: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(_owner, _projection, _item211)) (_value.Attributes) |> Seq.toList)

and private FSharpAbstractSignatureAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAbstractSignature) =
    interface IFSharpAbstractSignature with
        member _.AbstractArguments =
            (Seq.map (fun (_item212: System.Collections.Generic.IList<FSharp.Compiler.Symbols.FSharpAbstractParameter>) -> (Seq.map (fun (_item213: FSharp.Compiler.Symbols.FSharpAbstractParameter) -> AnalyzerSymbolAdapters.FSharpAbstractParameter(_owner, _projection, _item213)) (_item212) |> Seq.toList)) (_value.AbstractArguments) |> Seq.toList)
        member _.AbstractReturnType = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.AbstractReturnType)
        member _.DeclaringTypeGenericParameters =
            (Seq.map (fun (_item214: FSharp.Compiler.Symbols.FSharpGenericParameter) -> AnalyzerSymbolAdapters.FSharpGenericParameter(_owner, _projection, _item214)) (_value.DeclaringTypeGenericParameters) |> Seq.toList)
        member _.MethodGenericParameters =
            (Seq.map (fun (_item215: FSharp.Compiler.Symbols.FSharpGenericParameter) -> AnalyzerSymbolAdapters.FSharpGenericParameter(_owner, _projection, _item215)) (_value.MethodGenericParameters) |> Seq.toList)
        member _.Name = _value.Name
        member _.DeclaringType = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.DeclaringType)

and private FSharpAccessibilityAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAccessibility) =
    interface IFSharpAccessibility with
        member _.IsPublic = _value.IsPublic
        member _.IsPrivate = _value.IsPrivate
        member _.IsInternal = _value.IsInternal
        member _.IsProtected = _value.IsProtected

and private FSharpActivePatternCaseAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpActivePatternCase) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpActivePatternCase>(_owner, _projection, _value)
    interface IFSharpActivePatternCase with
        member this.Name = this.Value.Name
        member this.Index = this.Value.Index
        member this.DeclarationLocation = (span (this.Value.DeclarationLocation))
        member this.Group = AnalyzerSymbolAdapters.FSharpActivePatternGroup(this.Owner, this.Projection, this.Value.Group)
        member this.XmlDoc = AnalyzerSymbolAdapters.FSharpXmlDoc(this.Owner, this.Projection, this.Value.XmlDoc)
        member this.XmlDocSig = this.Value.XmlDocSig

and private FSharpActivePatternGroupAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpActivePatternGroup) =
    interface IFSharpActivePatternGroup with
        member _.Name = (Option.map (fun (_item216: string) -> _item216) (_value.Name))
        member _.Names = (Seq.map (fun (_item217: string) -> _item217) (_value.Names) |> Seq.toList)
        member _.IsTotal = _value.IsTotal
        member _.OverallType = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.OverallType)
        member _.DeclaringEntity =
            (Option.map (fun (_item218: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(_owner, _projection, _item218)) (_value.DeclaringEntity))

and private FSharpAnonRecordTypeDetailsAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAnonRecordTypeDetails) =
    interface IFSharpAnonRecordTypeDetails with
        member _.Assembly = AnalyzerSymbolAdapters.FSharpAssembly(_owner, _projection, _value.Assembly)
        member _.EnclosingCompiledTypeNames = (List.map (fun (_item219: string) -> _item219) (_value.EnclosingCompiledTypeNames))
        member _.CompiledName = _value.CompiledName
        member _.SortedFieldNames = (Seq.map (fun (_item220: string) -> _item220) (_value.SortedFieldNames) |> Seq.toList)

and private FSharpAssemblyAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAssembly) =
    interface IFSharpAssembly with
        member _.QualifiedName = _value.QualifiedName
        member _.FileName = (Option.map (fun (_item221: string) -> _item221) (_value.FileName))
        member _.SimpleName = _value.SimpleName
        member _.IsFSharp = _value.IsFSharp
        member _.IsProviderGenerated =
#if !NO_TYPEPROVIDERS
            _value.IsProviderGenerated
#else
            false
#endif
        member _.Contents = AnalyzerSymbolAdapters.FSharpAssemblySignature(_owner, _projection, _value.Contents)

and private FSharpAssemblySignatureAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAssemblySignature) =
    interface IFSharpAssemblySignature with
        member _.Entities =
            (Seq.map (fun (_item222: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(_owner, _projection, _item222)) (_value.Entities) |> Seq.toList)
        member _.Attributes =
            (Seq.map (fun (_item223: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(_owner, _projection, _item223)) (_value.Attributes) |> Seq.toList)
        member _.FindEntityByPath path =
            _value.FindEntityByPath path |> Option.map (fun entity -> AnalyzerSymbolAdapters.FSharpEntity(_owner, _projection, entity))

and private FSharpAttributeAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpAttribute) =
    interface IFSharpAttribute with
        member _.AttributeType = AnalyzerSymbolAdapters.FSharpEntity(_owner, _projection, _value.AttributeType)
        member _.IsUnresolved = _value.IsUnresolved
        member _.ConstructorArguments =
            (Seq.map (fun (_item224: (FSharp.Compiler.Symbols.FSharpType * objnull)) -> (let (_item225, _item226) = _item224 in (AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item225), AnalyzerSymbolAdapters.Constant(_owner, _projection, _item226, false)))) (_value.ConstructorArguments) |> Seq.toList)
        member _.NamedArguments =
            (Seq.map (fun (_item227: (FSharp.Compiler.Symbols.FSharpType * string * bool * objnull)) -> (let (_item228, _item229, _item230, _item231) = _item227 in (AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item228), _item229, _item230, AnalyzerSymbolAdapters.Constant(_owner, _projection, _item231, false)))) (_value.NamedArguments) |> Seq.toList)
        member _.Range = (span (_value.Range))

and private FSharpDelegateSignatureAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpDelegateSignature) =
    interface IFSharpDelegateSignature with
        member _.DelegateArguments =
            (Seq.map (fun (_item232: ((string) option * FSharp.Compiler.Symbols.FSharpType)) -> (let (_item233, _item234) = _item232 in ((Option.map (fun (_item235: string) -> _item235) (_item233)), AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item234)))) (_value.DelegateArguments) |> Seq.toList)
        member _.DelegateReturnType = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.DelegateReturnType)

and private FSharpEntityAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpEntity) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpEntity>(_owner, _projection, _value)
    interface IFSharpSymbol with
        member this.TryFullName = this.BaseTryFullName
        member this.DisplayName = this.BaseDisplayName
        member this.Accessibility = this.BaseAccessibility
        member this.Attributes = this.BaseAttributes
        member this.ObsoleteDiagnosticInfo = this.BaseObsoleteDiagnosticInfo
    interface IFSharpEntity with
        member this.LogicalName = this.Value.LogicalName
        member this.CompiledName = this.Value.CompiledName
        member this.DisplayName = this.Value.DisplayName
        member this.AccessPath = this.Value.AccessPath
        member this.DeclaringEntity =
            (Option.map (fun (_item236: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(this.Owner, this.Projection, _item236)) (this.Value.DeclaringEntity))
        member this.Namespace = (Option.map (fun (_item237: string) -> _item237) (this.Value.Namespace))
        member this.QualifiedName = (Option.map (fun (_item238: string) -> _item238) (this.Value.QualifiedName))
        member this.BasicQualifiedName = (Option.map (fun (_item239: string) -> _item239) (this.Value.BasicQualifiedName))
        member this.TryFullName = (Option.map (fun (_item240: string) -> _item240) (this.Value.TryFullName))
        member this.DeclarationLocation = (span (this.Value.DeclarationLocation))
        member this.GenericParameters =
            (Seq.map (fun (_item241: FSharp.Compiler.Symbols.FSharpGenericParameter) -> AnalyzerSymbolAdapters.FSharpGenericParameter(this.Owner, this.Projection, _item241)) (this.Value.GenericParameters) |> Seq.toList)
        member this.GenericArguments =
            (Seq.map (fun (_item242: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item242)) (this.Value.GenericArguments) |> Seq.toList)
        member this.IsMeasure = this.Value.IsMeasure
        member this.IsAbstractClass = this.Value.IsAbstractClass
        member this.IsFSharpModule = this.Value.IsFSharpModule
        member this.HasFSharpModuleSuffix = this.Value.HasFSharpModuleSuffix
        member this.IsValueType = this.Value.IsValueType
        member this.IsArrayType = this.Value.IsArrayType
        member this.ArrayRank = this.Value.ArrayRank
        member this.IsProvided =
#if !NO_TYPEPROVIDERS
            this.Value.IsProvided
#else
            false
#endif
        member this.IsProvidedAndErased =
#if !NO_TYPEPROVIDERS
            this.Value.IsProvidedAndErased
#else
            false
#endif
        member this.IsStaticInstantiation =
#if !NO_TYPEPROVIDERS
            this.Value.IsStaticInstantiation
#else
            false
#endif
        member this.IsProvidedAndGenerated =
#if !NO_TYPEPROVIDERS
            this.Value.IsProvidedAndGenerated
#else
            false
#endif
        member this.IsClass = this.Value.IsClass
        member this.IsByRef = this.Value.IsByRef
        member this.IsOpaque = this.Value.IsOpaque
        member this.IsInterface = this.Value.IsInterface
        member this.IsDelegate = this.Value.IsDelegate
        member this.IsEnum = this.Value.IsEnum
        member this.IsFSharpExceptionDeclaration = this.Value.IsFSharpExceptionDeclaration
        member this.IsUnresolved = this.Value.IsUnresolved
        member this.IsFSharp = this.Value.IsFSharp
        member this.IsFSharpAbbreviation = this.Value.IsFSharpAbbreviation
        member this.IsFSharpRecord = this.Value.IsFSharpRecord
        member this.IsFSharpUnion = this.Value.IsFSharpUnion
        member this.HasAssemblyCodeRepresentation = this.Value.HasAssemblyCodeRepresentation
        member this.TryFSharpDelegateSignature =
            (if this.Value.IsDelegate then Some(AnalyzerSymbolAdapters.FSharpDelegateSignature(this.Owner, this.Projection, this.Value.FSharpDelegateSignature)) else None)
        member this.Accessibility = AnalyzerSymbolAdapters.FSharpAccessibility(this.Owner, this.Projection, this.Value.Accessibility)
        member this.RepresentationAccessibility = AnalyzerSymbolAdapters.FSharpAccessibility(this.Owner, this.Projection, this.Value.RepresentationAccessibility)
        member this.DeclaredInterfaces =
            (Seq.map (fun (_item243: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item243)) (this.Value.DeclaredInterfaces) |> Seq.toList)
        member this.AllInterfaces =
            (Seq.map (fun (_item244: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item244)) (this.Value.AllInterfaces) |> Seq.toList)
        member this.IsAttributeType = this.Value.IsAttributeType
        member this.BaseType =
            (Option.map (fun (_item245: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item245)) (this.Value.BaseType))
        member this.UsesPrefixDisplay = this.Value.UsesPrefixDisplay
        member this.IsNamespace = this.Value.IsNamespace
        member this.MembersFunctionsAndValues =
            (Seq.map (fun (_item246: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) -> AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(this.Owner, this.Projection, _item246)) (this.Value.MembersFunctionsAndValues) |> Seq.toList)
        member this.XmlDocSig = this.Value.XmlDocSig
        member this.XmlDoc = AnalyzerSymbolAdapters.FSharpXmlDoc(this.Owner, this.Projection, this.Value.XmlDoc)
        member this.StaticParameters =
#if !NO_TYPEPROVIDERS
            (Seq.map (fun (_item247: FSharp.Compiler.Symbols.FSharpStaticParameter) -> AnalyzerSymbolAdapters.FSharpStaticParameter(this.Owner, this.Projection, _item247)) (this.Value.StaticParameters) |> Seq.toList)
#else
            []
#endif
        member this.NestedEntities =
            (Seq.map (fun (_item248: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(this.Owner, this.Projection, _item248)) (this.Value.NestedEntities) |> Seq.toList)
        member this.UnionCases =
            (Seq.map (fun (_item249: FSharp.Compiler.Symbols.FSharpUnionCase) -> AnalyzerSymbolAdapters.FSharpUnionCase(this.Owner, this.Projection, _item249)) (this.Value.UnionCases) |> Seq.toList)
        member this.FSharpFields =
            (Seq.map (fun (_item250: FSharp.Compiler.Symbols.FSharpField) -> AnalyzerSymbolAdapters.FSharpField(this.Owner, this.Projection, _item250)) (this.Value.FSharpFields) |> Seq.toList)
        member this.TryAbbreviatedType =
            (if this.Value.IsFSharpAbbreviation then Some(AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.AbbreviatedType)) else None)
        member this.Attributes =
            (Seq.map (fun (_item251: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(this.Owner, this.Projection, _item251)) (this.Value.Attributes) |> Seq.toList)
        member this.AllCompilationPaths = (List.map (fun (_item252: string) -> _item252) (this.Value.AllCompilationPaths))
        member this.ActivePatternCases =
            (List.map (fun (_item253: FSharp.Compiler.Symbols.FSharpActivePatternCase) -> AnalyzerSymbolAdapters.FSharpActivePatternCase(this.Owner, this.Projection, _item253)) (this.Value.ActivePatternCases))
        member this.ObsoleteDiagnosticInfo =
            (Option.map (fun (_item254: FSharp.Compiler.Symbols.FSharpObsoleteDiagnosticInfo) -> AnalyzerSymbolAdapters.FSharpObsoleteDiagnosticInfo(this.Owner, this.Projection, _item254)) (this.Value.ObsoleteDiagnosticInfo))

and private FSharpFieldAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpField) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpField>(_owner, _projection, _value)
    interface IFSharpSymbol with
        member this.Accessibility = this.BaseAccessibility
        member this.ObsoleteDiagnosticInfo = this.BaseObsoleteDiagnosticInfo
    interface IFSharpField with
        member this.DeclaringEntity =
            (Option.map (fun (_item255: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(this.Owner, this.Projection, _item255)) (this.Value.DeclaringEntity))
        member this.IsUnresolved = this.Value.IsUnresolved
        member this.IsMutable = this.Value.IsMutable
        member this.IsLiteral = this.Value.IsLiteral
        member this.LiteralValue =
            (Option.map (fun (_item256: objnull) -> AnalyzerSymbolAdapters.Constant(this.Owner, this.Projection, _item256, false)) (this.Value.LiteralValue))
        member this.IsVolatile = this.Value.IsVolatile
        member this.IsDefaultValue = this.Value.IsDefaultValue
        member this.IsAnonRecordField = this.Value.IsAnonRecordField
        member this.TryAnonRecordFieldDetails =
            (if this.Value.IsAnonRecordField then Some((let (_item257, _item258, _item259) = this.Value.AnonRecordFieldDetails in (AnalyzerSymbolAdapters.FSharpAnonRecordTypeDetails(this.Owner, this.Projection, _item257), (Seq.map (fun (_item260: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item260)) (_item258) |> Seq.toList), _item259))) else None)
        member this.IsUnionCaseField = this.Value.IsUnionCaseField
        member this.DeclaringUnionCase =
            (Option.map (fun (_item261: FSharp.Compiler.Symbols.FSharpUnionCase) -> AnalyzerSymbolAdapters.FSharpUnionCase(this.Owner, this.Projection, _item261)) (this.Value.DeclaringUnionCase))
        member this.XmlDocSig = this.Value.XmlDocSig
        member this.XmlDoc = AnalyzerSymbolAdapters.FSharpXmlDoc(this.Owner, this.Projection, this.Value.XmlDoc)
        member this.FieldType = AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.FieldType)
        member this.IsStatic = this.Value.IsStatic
        member this.Name = this.Value.Name
        member this.IsCompilerGenerated = this.Value.IsCompilerGenerated
        member this.IsNameGenerated = this.Value.IsNameGenerated
        member this.DeclarationLocation = (span (this.Value.DeclarationLocation))
        member this.FieldAttributes =
            (Seq.map (fun (_item262: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(this.Owner, this.Projection, _item262)) (this.Value.FieldAttributes) |> Seq.toList)
        member this.PropertyAttributes =
            (Seq.map (fun (_item263: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(this.Owner, this.Projection, _item263)) (this.Value.PropertyAttributes) |> Seq.toList)
        member this.Accessibility = AnalyzerSymbolAdapters.FSharpAccessibility(this.Owner, this.Projection, this.Value.Accessibility)
        member this.ObsoleteDiagnosticInfo =
            (Option.map (fun (_item264: FSharp.Compiler.Symbols.FSharpObsoleteDiagnosticInfo) -> AnalyzerSymbolAdapters.FSharpObsoleteDiagnosticInfo(this.Owner, this.Projection, _item264)) (this.Value.ObsoleteDiagnosticInfo))

and private FSharpGenericParameterAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameter) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpGenericParameter>(_owner, _projection, _value)
    interface IFSharpSymbol with
        member this.Attributes = this.BaseAttributes
    interface IFSharpGenericParameter with
        member this.Name = this.Value.Name
        member this.DeclarationLocation = (span (this.Value.DeclarationLocation))
        member this.IsCompilerGenerated = this.Value.IsCompilerGenerated
        member this.IsMeasure = this.Value.IsMeasure
        member this.XmlDoc = AnalyzerSymbolAdapters.FSharpXmlDoc(this.Owner, this.Projection, this.Value.XmlDoc)
        member this.IsSolveAtCompileTime = this.Value.IsSolveAtCompileTime
        member this.Attributes =
            (Seq.map (fun (_item265: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(this.Owner, this.Projection, _item265)) (this.Value.Attributes) |> Seq.toList)
        member this.Constraints =
            (Seq.map (fun (_item266: FSharp.Compiler.Symbols.FSharpGenericParameterConstraint) -> AnalyzerSymbolAdapters.FSharpGenericParameterConstraint(this.Owner, this.Projection, _item266)) (this.Value.Constraints) |> Seq.toList)

and private FSharpGenericParameterConstraintAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterConstraint) =
    interface IFSharpGenericParameterConstraint with
        member _.IsCoercesToConstraint = _value.IsCoercesToConstraint
        member _.TryCoercesToTarget =
            (if _value.IsCoercesToConstraint then Some(AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.CoercesToTarget)) else None)
        member _.IsDefaultsToConstraint = _value.IsDefaultsToConstraint
        member _.TryDefaultsToConstraintData =
            (if _value.IsDefaultsToConstraint then Some(AnalyzerSymbolAdapters.FSharpGenericParameterDefaultsToConstraint(_owner, _projection, _value.DefaultsToConstraintData)) else None)
        member _.IsSupportsNullConstraint = _value.IsSupportsNullConstraint
        member _.IsMemberConstraint = _value.IsMemberConstraint
        member _.TryMemberConstraintData =
            (if _value.IsMemberConstraint then Some(AnalyzerSymbolAdapters.FSharpGenericParameterMemberConstraint(_owner, _projection, _value.MemberConstraintData)) else None)
        member _.IsNonNullableValueTypeConstraint = _value.IsNonNullableValueTypeConstraint
        member _.IsReferenceTypeConstraint = _value.IsReferenceTypeConstraint
        member _.IsSimpleChoiceConstraint = _value.IsSimpleChoiceConstraint
        member _.TrySimpleChoices =
            (if _value.IsSimpleChoiceConstraint then Some((Seq.map (fun (_item267: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item267)) (_value.SimpleChoices) |> Seq.toList)) else None)
        member _.IsRequiresDefaultConstructorConstraint = _value.IsRequiresDefaultConstructorConstraint
        member _.IsEnumConstraint = _value.IsEnumConstraint
        member _.TryEnumConstraintTarget =
            (if _value.IsEnumConstraint then Some(AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.EnumConstraintTarget)) else None)
        member _.IsComparisonConstraint = _value.IsComparisonConstraint
        member _.IsNotSupportsNullConstraint = _value.IsNotSupportsNullConstraint
        member _.IsEqualityConstraint = _value.IsEqualityConstraint
        member _.IsUnmanagedConstraint = _value.IsUnmanagedConstraint
        member _.IsDelegateConstraint = _value.IsDelegateConstraint
        member _.TryDelegateConstraintData =
            (if _value.IsDelegateConstraint then Some(AnalyzerSymbolAdapters.FSharpGenericParameterDelegateConstraint(_owner, _projection, _value.DelegateConstraintData)) else None)
        member _.IsAllowsRefStructConstraint = _value.IsAllowsRefStructConstraint

and private FSharpGenericParameterDefaultsToConstraintAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterDefaultsToConstraint) =
    interface IFSharpGenericParameterDefaultsToConstraint with
        member _.DefaultsToPriority = _value.DefaultsToPriority
        member _.DefaultsToTarget = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.DefaultsToTarget)

and private FSharpGenericParameterDelegateConstraintAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterDelegateConstraint) =
    interface IFSharpGenericParameterDelegateConstraint with
        member _.DelegateTupledArgumentType = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.DelegateTupledArgumentType)
        member _.DelegateReturnType = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.DelegateReturnType)

and private FSharpGenericParameterMemberConstraintAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpGenericParameterMemberConstraint) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpGenericParameterMemberConstraint>(_owner, _projection, _value)
    interface IFSharpGenericParameterMemberConstraint with
        member this.MemberSources =
            (Seq.map (fun (_item268: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item268)) (this.Value.MemberSources) |> Seq.toList)
        member this.MemberName = this.Value.MemberName
        member this.MemberIsStatic = this.Value.MemberIsStatic
        member this.MemberArgumentTypes =
            (Seq.map (fun (_item269: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item269)) (this.Value.MemberArgumentTypes) |> Seq.toList)
        member this.MemberReturnType = AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.MemberReturnType)

and private FSharpMemberOrFunctionOrValueAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue>(_owner, _projection, _value)
    interface IFSharpSymbol with
        member this.TryDeclarationLocation = this.BaseTryDeclarationLocation
        member this.DisplayName = this.BaseDisplayName
        member this.Accessibility = this.BaseAccessibility
        member this.Attributes = this.BaseAttributes
        member this.ObsoleteDiagnosticInfo = this.BaseObsoleteDiagnosticInfo
    interface IFSharpMemberOrFunctionOrValue with
        member this.IsUnresolved = this.Value.IsUnresolved
        member this.TryDeclarationLocation = guarded (fun () -> (span (this.Value.DeclarationLocation)))
        member this.DeclaringEntity =
            (Option.map (fun (_item270: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(this.Owner, this.Projection, _item270)) (this.Value.DeclaringEntity))
        member this.TryApparentEnclosingEntity =
            (guarded (fun () -> (Option.map (fun (_item271: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(this.Owner, this.Projection, _item271)) (this.Value.ApparentEnclosingEntity))) |> Option.flatten)
        member this.TryApparentEnclosingType =
            guarded (fun () -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.ApparentEnclosingType))
        member this.GenericParameters =
            (Seq.map (fun (_item272: FSharp.Compiler.Symbols.FSharpGenericParameter) -> AnalyzerSymbolAdapters.FSharpGenericParameter(this.Owner, this.Projection, _item272)) (this.Value.GenericParameters) |> Seq.toList)
        member this.TryFullType = guarded (fun () -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.FullType))
        member this.HasGetterMethod = this.Value.HasGetterMethod
        member this.TryGetterMethod =
            (if this.Value.HasGetterMethod then Some(AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(this.Owner, this.Projection, this.Value.GetterMethod)) else None)
        member this.HasSetterMethod = this.Value.HasSetterMethod
        member this.TrySetterMethod =
            (if this.Value.HasSetterMethod then Some(AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(this.Owner, this.Projection, this.Value.SetterMethod)) else None)
        member this.IsUnionCaseTester = this.Value.IsUnionCaseTester
        member this.TryEventAddMethod =
            (if this.Value.IsEvent then Some(AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(this.Owner, this.Projection, this.Value.EventAddMethod)) else None)
        member this.TryEventRemoveMethod =
            (if this.Value.IsEvent then Some(AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(this.Owner, this.Projection, this.Value.EventRemoveMethod)) else None)
        member this.TryEventDelegateType =
            (if this.Value.IsEvent then Some(AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.EventDelegateType)) else None)
        member this.TryEventIsStandard = (if this.Value.IsEvent then Some(this.Value.EventIsStandard) else None)
        member this.IsCompilerGenerated = this.Value.IsCompilerGenerated
        member this.InlineAnnotation =
            (match this.Value.InlineAnnotation with | FSharp.Compiler.Symbols.FSharpInlineAnnotation.AlwaysInline -> FSharp.Analyzers.FSharpInlineAnnotation.AlwaysInline | FSharp.Compiler.Symbols.FSharpInlineAnnotation.OptionalInline -> FSharp.Analyzers.FSharpInlineAnnotation.OptionalInline | FSharp.Compiler.Symbols.FSharpInlineAnnotation.NeverInline -> FSharp.Analyzers.FSharpInlineAnnotation.NeverInline | FSharp.Compiler.Symbols.FSharpInlineAnnotation.AggressiveInline -> FSharp.Analyzers.FSharpInlineAnnotation.AggressiveInline)
        member this.IsMutable = this.Value.IsMutable
        member this.IsModuleValueOrMember = this.Value.IsModuleValueOrMember
        member this.IsMember = this.Value.IsMember
        member this.IsDispatchSlot = this.Value.IsDispatchSlot
        member this.IsMethod = this.Value.IsMethod
        member this.IsProperty = this.Value.IsProperty
        member this.HasSignatureFile = this.Value.HasSignatureFile
        member this.IsEvent = this.Value.IsEvent
        member this.EventForFSharpProperty =
            (Option.map (fun (_item273: FSharp.Compiler.Symbols.FSharpMemberOrFunctionOrValue) -> AnalyzerSymbolAdapters.FSharpMemberOrFunctionOrValue(this.Owner, this.Projection, _item273)) (this.Value.EventForFSharpProperty))
        member this.IsEventAddMethod = this.Value.IsEventAddMethod
        member this.IsEventRemoveMethod = this.Value.IsEventRemoveMethod
        member this.IsPropertyGetterMethod = this.Value.IsPropertyGetterMethod
        member this.IsPropertySetterMethod = this.Value.IsPropertySetterMethod
        member this.IsPropertyAccessor = this.Value.IsPropertyAccessor
        member this.IsInstanceMember = this.Value.IsInstanceMember
        member this.IsInstanceMemberInCompiledCode = this.Value.IsInstanceMemberInCompiledCode
        member this.IsExtensionMember = this.Value.IsExtensionMember
        member this.IsOverrideOrExplicitInterfaceImplementation = this.Value.IsOverrideOrExplicitInterfaceImplementation
        member this.IsExplicitInterfaceImplementation = this.Value.IsExplicitInterfaceImplementation
        member this.ImplementedAbstractSignatures =
            (Seq.map (fun (_item274: FSharp.Compiler.Symbols.FSharpAbstractSignature) -> AnalyzerSymbolAdapters.FSharpAbstractSignature(this.Owner, this.Projection, _item274)) (this.Value.ImplementedAbstractSignatures) |> Seq.toList)
        member this.IsImplicitConstructor = this.Value.IsImplicitConstructor
        member this.IsTypeFunction = this.Value.IsTypeFunction
        member this.IsActivePattern = this.Value.IsActivePattern
        member this.CompiledName = this.Value.CompiledName
        member this.LogicalName = this.Value.LogicalName
        member this.DisplayName = this.Value.DisplayName
        member this.XmlDocSig = this.Value.XmlDocSig
        member this.XmlDoc = AnalyzerSymbolAdapters.FSharpXmlDoc(this.Owner, this.Projection, this.Value.XmlDoc)
        member this.CurriedParameterGroups =
            (Seq.map (fun (_item275: System.Collections.Generic.IList<FSharp.Compiler.Symbols.FSharpParameter>) -> (Seq.map (fun (_item276: FSharp.Compiler.Symbols.FSharpParameter) -> AnalyzerSymbolAdapters.FSharpParameter(this.Owner, this.Projection, _item276)) (_item275) |> Seq.toList)) (this.Value.CurriedParameterGroups) |> Seq.toList)
        member this.ReturnParameter = AnalyzerSymbolAdapters.FSharpParameter(this.Owner, this.Projection, this.Value.ReturnParameter)
        member this.Attributes =
            (Seq.map (fun (_item277: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(this.Owner, this.Projection, _item277)) (this.Value.Attributes) |> Seq.toList)
        member this.IsBaseValue = this.Value.IsBaseValue
        member this.IsConstructorThisValue = this.Value.IsConstructorThisValue
        member this.IsMemberThisValue = this.Value.IsMemberThisValue
        member this.LiteralValue =
            (Option.map (fun (_item278: objnull) -> AnalyzerSymbolAdapters.Constant(this.Owner, this.Projection, _item278, false)) (this.Value.LiteralValue))
        member this.Accessibility = AnalyzerSymbolAdapters.FSharpAccessibility(this.Owner, this.Projection, this.Value.Accessibility)
        member this.IsConstructor = this.Value.IsConstructor
        member this.IsValCompiledAsMethod = this.Value.IsValCompiledAsMethod
        member this.IsValue = this.Value.IsValue
        member this.IsFunction = this.Value.IsFunction
        member this.IsRefCell = this.Value.IsRefCell
        member this.IsReferencedValue = this.Value.IsReferencedValue
        member this.FullTypeSafe =
            (Option.map (fun (_item279: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, _item279)) (this.Value.FullTypeSafe))
        member this.ObsoleteDiagnosticInfo =
            (Option.map (fun (_item280: FSharp.Compiler.Symbols.FSharpObsoleteDiagnosticInfo) -> AnalyzerSymbolAdapters.FSharpObsoleteDiagnosticInfo(this.Owner, this.Projection, _item280)) (this.Value.ObsoleteDiagnosticInfo))

and private FSharpObsoleteDiagnosticInfoAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpObsoleteDiagnosticInfo) =
    interface IFSharpObsoleteDiagnosticInfo with
        member _.IsError = _value.IsError
        member _.DiagnosticId = (Option.map (fun (_item281: string) -> _item281) (_value.DiagnosticId))
        member _.Message = (Option.map (fun (_item282: string) -> _item282) (_value.Message))
        member _.UrlFormat = (Option.map (fun (_item283: string) -> _item283) (_value.UrlFormat))

and private FSharpOpenDeclarationAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpOpenDeclaration) =
    interface IFSharpOpenDeclaration with
        member _.Target = (_projection.AdaptNode(39, (_value.Target :> obj)) :?> ISynOpenDeclTarget)
        member _.LongId = (List.map token (_value.LongId))
        member _.Range = (Option.map span (_value.Range))
        member _.Types =
            (List.map (fun (_item284: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item284)) (_value.Types))
        member _.Modules =
            (List.map (fun (_item285: FSharp.Compiler.Symbols.FSharpEntity) -> AnalyzerSymbolAdapters.FSharpEntity(_owner, _projection, _item285)) (_value.Modules))
        member _.AppliedScope = (span (_value.AppliedScope))
        member _.IsOwnNamespace = _value.IsOwnNamespace

and private FSharpParameterAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpParameter) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpParameter>(_owner, _projection, _value)
    interface IFSharpSymbol with
        member this.Attributes = this.BaseAttributes
    interface IFSharpParameter with
        member this.Name = (Option.map (fun (_item286: string) -> _item286) (this.Value.Name))
        member this.Type = AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.Type)
        member this.DeclarationLocation = (span (this.Value.DeclarationLocation))
        member this.Attributes =
            (Seq.map (fun (_item287: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(this.Owner, this.Projection, _item287)) (this.Value.Attributes) |> Seq.toList)
        member this.IsParamArrayArg = this.Value.IsParamArrayArg
        member this.IsInArg = this.Value.IsInArg
        member this.IsOutArg = this.Value.IsOutArg
        member this.IsOptionalArg = this.Value.IsOptionalArg

#if !NO_TYPEPROVIDERS
and private FSharpStaticParameterAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpStaticParameter) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpStaticParameter>(_owner, _projection, _value)
    interface IFSharpStaticParameter with
        member this.Name = this.Value.Name
        member this.DeclarationLocation = (span (this.Value.DeclarationLocation))
        member this.Kind = AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.Kind)
        member this.IsOptional = this.Value.IsOptional
        member this.HasDefaultValue = this.Value.HasDefaultValue
        member this.DefaultValue = AnalyzerSymbolAdapters.Constant(this.Owner, this.Projection, this.Value.DefaultValue, false)
        member this.Range = (span (this.Value.Range))

#endif
and private FSharpTypeAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpType) =
    member private _.Value = _value
    override _.Equals other =
        match other with | :? FSharpTypeAdapter as other -> sameType _value other.Value | _ -> false
    override _.GetHashCode() = typeHash _value
    interface ITypeIdentity with
        member _.IsCoreLibraryDefinition = _value.IsCoreLibraryType
    interface IFSharpType with
        member _.IsUnresolved = _value.IsUnresolved
        member _.HasTypeDefinition = _value.HasTypeDefinition
        member _.IsMeasureType = _value.IsMeasureType
        member _.IsTupleType = _value.IsTupleType
        member _.IsReferenceTupleType = _value.IsReferenceTupleType
        member _.IsStructTupleType = _value.IsStructTupleType
        member _.IsUnitType = _value.IsUnitType
        member _.IsArrayType = _value.IsArrayType
        member _.IsNativePointerType = _value.IsNativePointerType
        member _.IsFSharpList = _value.IsFSharpList
        member _.IsFSharpChoice = _value.IsFSharpChoice
        member _.IsFSharpOption = _value.IsFSharpOption
        member _.IsFSharpValueOption = _value.IsFSharpValueOption
        member _.IsStringType = _value.IsStringType
        member _.IsObjectType = _value.IsObjectType
        member _.IsBooleanType = _value.IsBooleanType
        member _.TryTypeDefinition =
            (if _value.HasTypeDefinition then Some(AnalyzerSymbolAdapters.FSharpEntity(_owner, _projection, _value.TypeDefinition)) else None)
        member _.HasNullAnnotation = _value.HasNullAnnotation
        member _.IsNullAmbivalent = _value.IsNullAmbivalent
        member _.TryGenericArguments =
            guarded (fun () -> (Seq.map (fun (_item288: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item288)) (_value.GenericArguments) |> Seq.toList))
        member _.IsAbbreviation = _value.IsAbbreviation
        member _.TryAbbreviatedType =
            (if _value.IsAbbreviation then Some(AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.AbbreviatedType)) else None)
        member _.IsFunctionType = _value.IsFunctionType
        member _.IsAnonRecordType = _value.IsAnonRecordType
        member _.TryAnonRecordTypeDetails =
            (if _value.IsAnonRecordType then Some(AnalyzerSymbolAdapters.FSharpAnonRecordTypeDetails(_owner, _projection, _value.AnonRecordTypeDetails)) else None)
        member _.IsGenericParameter = _value.IsGenericParameter
        member _.TryGenericParameter =
            (if _value.IsGenericParameter then Some(AnalyzerSymbolAdapters.FSharpGenericParameter(_owner, _projection, _value.GenericParameter)) else None)
        member _.AllInterfaces =
            (Seq.map (fun (_item289: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item289)) (_value.AllInterfaces) |> Seq.toList)
        member _.BaseType =
            (Option.map (fun (_item290: FSharp.Compiler.Symbols.FSharpType) -> AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _item290)) (_value.BaseType))
        member _.ErasedType = AnalyzerSymbolAdapters.FSharpType(_owner, _projection, _value.ErasedType)
        member _.BasicQualifiedName = (Option.map (fun (_item291: string) -> _item291) (_value.BasicQualifiedName))
        member _.DisplayName = _value.Format FSharp.Compiler.Symbols.FSharpDisplayContext.Empty

and private FSharpUnionCaseAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpUnionCase) =
    inherit SymbolAdapter<FSharp.Compiler.Symbols.FSharpUnionCase>(_owner, _projection, _value)
    interface IFSharpSymbol with
        member this.Accessibility = this.BaseAccessibility
        member this.Attributes = this.BaseAttributes
    interface IFSharpUnionCase with
        member this.IsUnresolved = this.Value.IsUnresolved
        member this.Name = this.Value.Name
        member this.DeclarationLocation = (span (this.Value.DeclarationLocation))
        member this.DeclaringEntity = AnalyzerSymbolAdapters.FSharpEntity(this.Owner, this.Projection, this.Value.DeclaringEntity)
        member this.HasFields = this.Value.HasFields
        member this.Fields =
            (Seq.map (fun (_item292: FSharp.Compiler.Symbols.FSharpField) -> AnalyzerSymbolAdapters.FSharpField(this.Owner, this.Projection, _item292)) (this.Value.Fields) |> Seq.toList)
        member this.ReturnType = AnalyzerSymbolAdapters.FSharpType(this.Owner, this.Projection, this.Value.ReturnType)
        member this.CompiledName = this.Value.CompiledName
        member this.XmlDocSig = this.Value.XmlDocSig
        member this.XmlDoc = AnalyzerSymbolAdapters.FSharpXmlDoc(this.Owner, this.Projection, this.Value.XmlDoc)
        member this.Attributes =
            (Seq.map (fun (_item293: FSharp.Compiler.Symbols.FSharpAttribute) -> AnalyzerSymbolAdapters.FSharpAttribute(this.Owner, this.Projection, _item293)) (this.Value.Attributes) |> Seq.toList)
        member this.Accessibility = AnalyzerSymbolAdapters.FSharpAccessibility(this.Owner, this.Projection, this.Value.Accessibility)

and private FSharpXmlDocNoneAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpXmlDoc) =
    interface IFSharpXmlDocNone

and private FSharpXmlDocFromXmlTextAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpXmlDoc) =
    interface IFSharpXmlDocFromXmlText with
        member _.Item = match _value with | FSharpXmlDoc.FromXmlText(_field0) -> (xmlText (_field0)) | _ -> invalidOp "Invalid IFSharpXmlDocFromXmlText wrapper."

and private FSharpXmlDocFromXmlFileAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.Symbols.FSharpXmlDoc) =
    interface IFSharpXmlDocFromXmlFile with
        member _.DllName = match _value with | FSharpXmlDoc.FromXmlFile(_field0, _) -> _field0 | _ -> invalidOp "Invalid IFSharpXmlDocFromXmlFile wrapper."
        member _.XmlSig = match _value with | FSharpXmlDoc.FromXmlFile(_, _field1) -> _field1 | _ -> invalidOp "Invalid IFSharpXmlDocFromXmlFile wrapper."

and private CommentTriviaLineCommentAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.CommentTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | CommentTrivia.LineComment(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface ICommentTrivia with
        member _.Kind = TriviaKind.CommentTriviaLineComment
    interface ICommentTriviaLineComment with
        member _.Range = match _value with | CommentTrivia.LineComment(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ICommentTriviaLineComment wrapper."

and private CommentTriviaBlockCommentAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.CommentTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | CommentTrivia.BlockComment(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface ICommentTrivia with
        member _.Kind = TriviaKind.CommentTriviaBlockComment
    interface ICommentTriviaBlockComment with
        member _.Range =
            match _value with | CommentTrivia.BlockComment(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ICommentTriviaBlockComment wrapper."

and private ConditionalDirectiveTriviaIfAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.ConditionalDirectiveTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | ConditionalDirectiveTrivia.If(_, _field1) -> _field1 | _ -> invalidOp "Invalid trivia wrapper."))
    interface IConditionalDirectiveTrivia with
        member _.Kind = TriviaKind.ConditionalDirectiveTriviaIf
    interface IConditionalDirectiveTriviaIf with
        member _.Expr =
            match _value with
            | ConditionalDirectiveTrivia.If(_field0, _) -> AnalyzerSymbolAdapters.IfDirectiveExpression(_owner, _projection, _field0)
            | _ -> invalidOp "Invalid IConditionalDirectiveTriviaIf wrapper."
        member _.Range =
            match _value with | ConditionalDirectiveTrivia.If(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid IConditionalDirectiveTriviaIf wrapper."

and private ConditionalDirectiveTriviaElifAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.ConditionalDirectiveTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | ConditionalDirectiveTrivia.Elif(_, _field1) -> _field1 | _ -> invalidOp "Invalid trivia wrapper."))
    interface IConditionalDirectiveTrivia with
        member _.Kind = TriviaKind.ConditionalDirectiveTriviaElif
    interface IConditionalDirectiveTriviaElif with
        member _.Expr =
            match _value with
            | ConditionalDirectiveTrivia.Elif(_field0, _) -> AnalyzerSymbolAdapters.IfDirectiveExpression(_owner, _projection, _field0)
            | _ -> invalidOp "Invalid IConditionalDirectiveTriviaElif wrapper."
        member _.Range =
            match _value with
            | ConditionalDirectiveTrivia.Elif(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid IConditionalDirectiveTriviaElif wrapper."

and private ConditionalDirectiveTriviaElseAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.ConditionalDirectiveTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | ConditionalDirectiveTrivia.Else(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface IConditionalDirectiveTrivia with
        member _.Kind = TriviaKind.ConditionalDirectiveTriviaElse
    interface IConditionalDirectiveTriviaElse with
        member _.Range =
            match _value with | ConditionalDirectiveTrivia.Else(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid IConditionalDirectiveTriviaElse wrapper."

and private ConditionalDirectiveTriviaEndIfAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.ConditionalDirectiveTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | ConditionalDirectiveTrivia.EndIf(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface IConditionalDirectiveTrivia with
        member _.Kind = TriviaKind.ConditionalDirectiveTriviaEndIf
    interface IConditionalDirectiveTriviaEndIf with
        member _.Range =
            match _value with
            | ConditionalDirectiveTrivia.EndIf(_field0) -> (span (_field0))
            | _ -> invalidOp "Invalid IConditionalDirectiveTriviaEndIf wrapper."

and private GetSetKeywordsGetAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.GetSetKeywords) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | GetSetKeywords.Get(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface IGetSetKeywords with
        member _.Kind = TriviaKind.GetSetKeywordsGet
    interface IGetSetKeywordsGet with
        member _.Item = match _value with | GetSetKeywords.Get(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid IGetSetKeywordsGet wrapper."

and private GetSetKeywordsSetAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.GetSetKeywords) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | GetSetKeywords.Set(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface IGetSetKeywords with
        member _.Kind = TriviaKind.GetSetKeywordsSet
    interface IGetSetKeywordsSet with
        member _.Item = match _value with | GetSetKeywords.Set(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid IGetSetKeywordsSet wrapper."

and private GetSetKeywordsGetSetAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.GetSetKeywords) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | GetSetKeywords.GetSet(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface IGetSetKeywords with
        member _.Kind = TriviaKind.GetSetKeywordsGetSet
    interface IGetSetKeywordsGetSet with
        member _.Get = match _value with | GetSetKeywords.GetSet(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid IGetSetKeywordsGetSet wrapper."
        member _.Set = match _value with | GetSetKeywords.GetSet(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid IGetSetKeywordsGetSet wrapper."

and private IfDirectiveExpressionAndAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.IfDirectiveExpression) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | IfDirectiveExpression.And(_, _) -> (_owner |> Option.map _.Range |> Option.defaultValue Range.range0) | _ -> invalidOp "Invalid trivia wrapper."))
    interface IIfDirectiveExpression with
        member _.Kind = TriviaKind.IfDirectiveExpressionAnd
    interface IIfDirectiveExpressionAnd with
        member _.Item1 =
            match _value with
            | IfDirectiveExpression.And(_field0, _) -> AnalyzerSymbolAdapters.IfDirectiveExpression(_owner, _projection, _field0)
            | _ -> invalidOp "Invalid IIfDirectiveExpressionAnd wrapper."
        member _.Item2 =
            match _value with
            | IfDirectiveExpression.And(_, _field1) -> AnalyzerSymbolAdapters.IfDirectiveExpression(_owner, _projection, _field1)
            | _ -> invalidOp "Invalid IIfDirectiveExpressionAnd wrapper."

and private IfDirectiveExpressionOrAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.IfDirectiveExpression) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | IfDirectiveExpression.Or(_, _) -> (_owner |> Option.map _.Range |> Option.defaultValue Range.range0) | _ -> invalidOp "Invalid trivia wrapper."))
    interface IIfDirectiveExpression with
        member _.Kind = TriviaKind.IfDirectiveExpressionOr
    interface IIfDirectiveExpressionOr with
        member _.Item1 =
            match _value with
            | IfDirectiveExpression.Or(_field0, _) -> AnalyzerSymbolAdapters.IfDirectiveExpression(_owner, _projection, _field0)
            | _ -> invalidOp "Invalid IIfDirectiveExpressionOr wrapper."
        member _.Item2 =
            match _value with
            | IfDirectiveExpression.Or(_, _field1) -> AnalyzerSymbolAdapters.IfDirectiveExpression(_owner, _projection, _field1)
            | _ -> invalidOp "Invalid IIfDirectiveExpressionOr wrapper."

and private IfDirectiveExpressionNotAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.IfDirectiveExpression) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | IfDirectiveExpression.Not(_) -> (_owner |> Option.map _.Range |> Option.defaultValue Range.range0) | _ -> invalidOp "Invalid trivia wrapper."))
    interface IIfDirectiveExpression with
        member _.Kind = TriviaKind.IfDirectiveExpressionNot
    interface IIfDirectiveExpressionNot with
        member _.Item =
            match _value with
            | IfDirectiveExpression.Not(_field0) -> AnalyzerSymbolAdapters.IfDirectiveExpression(_owner, _projection, _field0)
            | _ -> invalidOp "Invalid IIfDirectiveExpressionNot wrapper."

and private IfDirectiveExpressionIdentAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.IfDirectiveExpression) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | IfDirectiveExpression.Ident(_) -> (_owner |> Option.map _.Range |> Option.defaultValue Range.range0) | _ -> invalidOp "Invalid trivia wrapper."))
    interface IIfDirectiveExpression with
        member _.Kind = TriviaKind.IfDirectiveExpressionIdent
    interface IIfDirectiveExpressionIdent with
        member _.Item = match _value with | IfDirectiveExpression.Ident(_field0) -> _field0 | _ -> invalidOp "Invalid IIfDirectiveExpressionIdent wrapper."

and private SynLeadingKeywordLetAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Let(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordLet
    interface ISynLeadingKeywordLet with
        member _.LetRange = match _value with | SynLeadingKeyword.Let(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordLet wrapper."

and private SynLeadingKeywordLetBangAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.LetBang(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordLetBang
    interface ISynLeadingKeywordLetBang with
        member _.LetBangRange =
            match _value with | SynLeadingKeyword.LetBang(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordLetBang wrapper."

and private SynLeadingKeywordLetRecAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.LetRec(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordLetRec
    interface ISynLeadingKeywordLetRec with
        member _.LetRange =
            match _value with | SynLeadingKeyword.LetRec(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordLetRec wrapper."
        member _.RecRange =
            match _value with | SynLeadingKeyword.LetRec(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordLetRec wrapper."

and private SynLeadingKeywordAndAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.And(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordAnd
    interface ISynLeadingKeywordAnd with
        member _.AndRange = match _value with | SynLeadingKeyword.And(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordAnd wrapper."

and private SynLeadingKeywordAndBangAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.AndBang(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordAndBang
    interface ISynLeadingKeywordAndBang with
        member _.AndBangRange =
            match _value with | SynLeadingKeyword.AndBang(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordAndBang wrapper."

and private SynLeadingKeywordUseAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Use(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordUse
    interface ISynLeadingKeywordUse with
        member _.UseRange = match _value with | SynLeadingKeyword.Use(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordUse wrapper."

and private SynLeadingKeywordUseBangAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.UseBang(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordUseBang
    interface ISynLeadingKeywordUseBang with
        member _.UseBangRange =
            match _value with | SynLeadingKeyword.UseBang(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordUseBang wrapper."

and private SynLeadingKeywordUseRecAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.UseRec(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordUseRec
    interface ISynLeadingKeywordUseRec with
        member _.UseRange =
            match _value with | SynLeadingKeyword.UseRec(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordUseRec wrapper."
        member _.RecRange =
            match _value with | SynLeadingKeyword.UseRec(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordUseRec wrapper."

and private SynLeadingKeywordExternAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Extern(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordExtern
    interface ISynLeadingKeywordExtern with
        member _.ExternRange =
            match _value with | SynLeadingKeyword.Extern(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordExtern wrapper."

and private SynLeadingKeywordMemberAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Member(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordMember
    interface ISynLeadingKeywordMember with
        member _.MemberRange =
            match _value with | SynLeadingKeyword.Member(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordMember wrapper."

and private SynLeadingKeywordMemberValAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.MemberVal(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordMemberVal
    interface ISynLeadingKeywordMemberVal with
        member _.MemberRange =
            match _value with | SynLeadingKeyword.MemberVal(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordMemberVal wrapper."
        member _.ValRange =
            match _value with | SynLeadingKeyword.MemberVal(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordMemberVal wrapper."

and private SynLeadingKeywordOverrideAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Override(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordOverride
    interface ISynLeadingKeywordOverride with
        member _.OverrideRange =
            match _value with | SynLeadingKeyword.Override(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordOverride wrapper."

and private SynLeadingKeywordOverrideValAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.OverrideVal(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordOverrideVal
    interface ISynLeadingKeywordOverrideVal with
        member _.OverrideRange =
            match _value with | SynLeadingKeyword.OverrideVal(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordOverrideVal wrapper."
        member _.ValRange =
            match _value with | SynLeadingKeyword.OverrideVal(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordOverrideVal wrapper."

and private SynLeadingKeywordAbstractAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Abstract(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordAbstract
    interface ISynLeadingKeywordAbstract with
        member _.AbstractRange =
            match _value with | SynLeadingKeyword.Abstract(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordAbstract wrapper."

and private SynLeadingKeywordAbstractMemberAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.AbstractMember(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordAbstractMember
    interface ISynLeadingKeywordAbstractMember with
        member _.AbstractRange =
            match _value with
            | SynLeadingKeyword.AbstractMember(_field0, _) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynLeadingKeywordAbstractMember wrapper."
        member _.MemberRange =
            match _value with
            | SynLeadingKeyword.AbstractMember(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynLeadingKeywordAbstractMember wrapper."

and private SynLeadingKeywordStaticAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Static(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStatic
    interface ISynLeadingKeywordStatic with
        member _.StaticRange =
            match _value with | SynLeadingKeyword.Static(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordStatic wrapper."

and private SynLeadingKeywordStaticMemberAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticMember(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticMember
    interface ISynLeadingKeywordStaticMember with
        member _.StaticRange =
            match _value with
            | SynLeadingKeyword.StaticMember(_field0, _) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticMember wrapper."
        member _.MemberRange =
            match _value with
            | SynLeadingKeyword.StaticMember(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticMember wrapper."

and private SynLeadingKeywordStaticMemberValAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticMemberVal(_, _, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticMemberVal
    interface ISynLeadingKeywordStaticMemberVal with
        member _.StaticRange =
            match _value with
            | SynLeadingKeyword.StaticMemberVal(_field0, _, _) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticMemberVal wrapper."
        member _.MemberRange =
            match _value with
            | SynLeadingKeyword.StaticMemberVal(_, _field1, _) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticMemberVal wrapper."
        member _.ValRange =
            match _value with
            | SynLeadingKeyword.StaticMemberVal(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticMemberVal wrapper."

and private SynLeadingKeywordStaticAbstractAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticAbstract(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticAbstract
    interface ISynLeadingKeywordStaticAbstract with
        member _.StaticRange =
            match _value with
            | SynLeadingKeyword.StaticAbstract(_field0, _) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticAbstract wrapper."
        member _.AbstractRange =
            match _value with
            | SynLeadingKeyword.StaticAbstract(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticAbstract wrapper."

and private SynLeadingKeywordStaticAbstractMemberAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticAbstractMember(_, _, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticAbstractMember
    interface ISynLeadingKeywordStaticAbstractMember with
        member _.StaticRange =
            match _value with
            | SynLeadingKeyword.StaticAbstractMember(_field0, _, _) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticAbstractMember wrapper."
        member _.AbstractMember =
            match _value with
            | SynLeadingKeyword.StaticAbstractMember(_, _field1, _) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticAbstractMember wrapper."
        member _.MemberRange =
            match _value with
            | SynLeadingKeyword.StaticAbstractMember(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticAbstractMember wrapper."

and private SynLeadingKeywordStaticValAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticVal(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticVal
    interface ISynLeadingKeywordStaticVal with
        member _.StaticRange =
            match _value with | SynLeadingKeyword.StaticVal(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordStaticVal wrapper."
        member _.ValRange =
            match _value with | SynLeadingKeyword.StaticVal(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordStaticVal wrapper."

and private SynLeadingKeywordStaticLetAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticLet(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticLet
    interface ISynLeadingKeywordStaticLet with
        member _.StaticRange =
            match _value with | SynLeadingKeyword.StaticLet(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordStaticLet wrapper."
        member _.LetRange =
            match _value with | SynLeadingKeyword.StaticLet(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordStaticLet wrapper."

and private SynLeadingKeywordStaticLetRecAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticLetRec(_, _, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticLetRec
    interface ISynLeadingKeywordStaticLetRec with
        member _.StaticRange =
            match _value with
            | SynLeadingKeyword.StaticLetRec(_field0, _, _) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticLetRec wrapper."
        member _.LetRange =
            match _value with
            | SynLeadingKeyword.StaticLetRec(_, _field1, _) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticLetRec wrapper."
        member _.RecRange =
            match _value with
            | SynLeadingKeyword.StaticLetRec(_, _, _field2) -> (span (_field2))
            | _ -> invalidOp "Invalid ISynLeadingKeywordStaticLetRec wrapper."

and private SynLeadingKeywordStaticDoAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.StaticDo(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordStaticDo
    interface ISynLeadingKeywordStaticDo with
        member _.StaticRange =
            match _value with | SynLeadingKeyword.StaticDo(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordStaticDo wrapper."
        member _.DoRange =
            match _value with | SynLeadingKeyword.StaticDo(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordStaticDo wrapper."

and private SynLeadingKeywordDefaultAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Default(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordDefault
    interface ISynLeadingKeywordDefault with
        member _.DefaultRange =
            match _value with | SynLeadingKeyword.Default(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordDefault wrapper."

and private SynLeadingKeywordDefaultValAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.DefaultVal(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordDefaultVal
    interface ISynLeadingKeywordDefaultVal with
        member _.DefaultRange =
            match _value with | SynLeadingKeyword.DefaultVal(_field0, _) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordDefaultVal wrapper."
        member _.ValRange =
            match _value with | SynLeadingKeyword.DefaultVal(_, _field1) -> (span (_field1)) | _ -> invalidOp "Invalid ISynLeadingKeywordDefaultVal wrapper."

and private SynLeadingKeywordValAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Val(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordVal
    interface ISynLeadingKeywordVal with
        member _.ValRange = match _value with | SynLeadingKeyword.Val(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordVal wrapper."

and private SynLeadingKeywordNewAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.New(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordNew
    interface ISynLeadingKeywordNew with
        member _.NewRange = match _value with | SynLeadingKeyword.New(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordNew wrapper."

and private SynLeadingKeywordDoAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Do(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordDo
    interface ISynLeadingKeywordDo with
        member _.DoRange = match _value with | SynLeadingKeyword.Do(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynLeadingKeywordDo wrapper."

and private SynLeadingKeywordSyntheticAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynLeadingKeyword.Synthetic -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynLeadingKeyword with
        member _.Kind = TriviaKind.SynLeadingKeywordSynthetic
    interface ISynLeadingKeywordSynthetic

and private SynModuleOrNamespaceLeadingKeywordModuleAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynModuleOrNamespaceLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynModuleOrNamespaceLeadingKeyword.Module(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynModuleOrNamespaceLeadingKeyword with
        member _.Kind = TriviaKind.SynModuleOrNamespaceLeadingKeywordModule
    interface ISynModuleOrNamespaceLeadingKeywordModule with
        member _.ModuleRange =
            match _value with
            | SynModuleOrNamespaceLeadingKeyword.Module(_field0) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynModuleOrNamespaceLeadingKeywordModule wrapper."

and private SynModuleOrNamespaceLeadingKeywordNamespaceAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynModuleOrNamespaceLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynModuleOrNamespaceLeadingKeyword.Namespace(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynModuleOrNamespaceLeadingKeyword with
        member _.Kind = TriviaKind.SynModuleOrNamespaceLeadingKeywordNamespace
    interface ISynModuleOrNamespaceLeadingKeywordNamespace with
        member _.NamespaceRange =
            match _value with
            | SynModuleOrNamespaceLeadingKeyword.Namespace(_field0) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynModuleOrNamespaceLeadingKeywordNamespace wrapper."

and private SynModuleOrNamespaceLeadingKeywordNoneAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynModuleOrNamespaceLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynModuleOrNamespaceLeadingKeyword.None -> (_owner |> Option.map _.Range |> Option.defaultValue Range.range0) | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynModuleOrNamespaceLeadingKeyword with
        member _.Kind = TriviaKind.SynModuleOrNamespaceLeadingKeywordNone
    interface ISynModuleOrNamespaceLeadingKeywordNone

and private SynTypeDefnLeadingKeywordTypeAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynTypeDefnLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynTypeDefnLeadingKeyword.Type(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynTypeDefnLeadingKeyword with
        member _.Kind = TriviaKind.SynTypeDefnLeadingKeywordType
    interface ISynTypeDefnLeadingKeywordType with
        member _.Item =
            match _value with | SynTypeDefnLeadingKeyword.Type(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTypeDefnLeadingKeywordType wrapper."

and private SynTypeDefnLeadingKeywordAndAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynTypeDefnLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynTypeDefnLeadingKeyword.And(_) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynTypeDefnLeadingKeyword with
        member _.Kind = TriviaKind.SynTypeDefnLeadingKeywordAnd
    interface ISynTypeDefnLeadingKeywordAnd with
        member _.Item =
            match _value with | SynTypeDefnLeadingKeyword.And(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid ISynTypeDefnLeadingKeywordAnd wrapper."

and private SynTypeDefnLeadingKeywordStaticTypeAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynTypeDefnLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynTypeDefnLeadingKeyword.StaticType(_, _) -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynTypeDefnLeadingKeyword with
        member _.Kind = TriviaKind.SynTypeDefnLeadingKeywordStaticType
    interface ISynTypeDefnLeadingKeywordStaticType with
        member _.StaticRange =
            match _value with
            | SynTypeDefnLeadingKeyword.StaticType(_field0, _) -> (span (_field0))
            | _ -> invalidOp "Invalid ISynTypeDefnLeadingKeywordStaticType wrapper."
        member _.TypeRange =
            match _value with
            | SynTypeDefnLeadingKeyword.StaticType(_, _field1) -> (span (_field1))
            | _ -> invalidOp "Invalid ISynTypeDefnLeadingKeywordStaticType wrapper."

and private SynTypeDefnLeadingKeywordSyntheticAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.SynTypeDefnLeadingKeyword) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | SynTypeDefnLeadingKeyword.Synthetic -> _value.Range | _ -> invalidOp "Invalid trivia wrapper."))
    interface ISynTypeDefnLeadingKeyword with
        member _.Kind = TriviaKind.SynTypeDefnLeadingKeywordSynthetic
    interface ISynTypeDefnLeadingKeywordSynthetic

and private WarnDirectiveTriviaNowarnAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.WarnDirectiveTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | WarnDirectiveTrivia.Nowarn(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface IWarnDirectiveTrivia with
        member _.Kind = TriviaKind.WarnDirectiveTriviaNowarn
    interface IWarnDirectiveTriviaNowarn with
        member _.Item =
            match _value with | WarnDirectiveTrivia.Nowarn(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid IWarnDirectiveTriviaNowarn wrapper."

and private WarnDirectiveTriviaWarnonAdapter(_owner: Frame option, _projection: IProjection, _value: FSharp.Compiler.SyntaxTrivia.WarnDirectiveTrivia) =
    inherit ValueAdapter(_owner, _projection.Source, (match _value with | WarnDirectiveTrivia.Warnon(_field0) -> _field0 | _ -> invalidOp "Invalid trivia wrapper."))
    interface IWarnDirectiveTrivia with
        member _.Kind = TriviaKind.WarnDirectiveTriviaWarnon
    interface IWarnDirectiveTriviaWarnon with
        member _.Item =
            match _value with | WarnDirectiveTrivia.Warnon(_field0) -> (span (_field0)) | _ -> invalidOp "Invalid IWarnDirectiveTriviaWarnon wrapper."
