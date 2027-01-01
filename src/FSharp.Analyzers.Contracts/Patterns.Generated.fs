// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
namespace FSharp.Analyzers

[<AutoOpen>]
module private PatternHelpers =
    let inline tryAs<'T> (node: obj) = match node with | :? 'T as value -> ValueSome value | _ -> ValueNone

/// Allocation-free partial patterns narrow category views to their concrete typed fields.
[<RequireQualifiedAccess>]
module FSharpImplementationFileDeclaration =
    [<return: Struct>]
    let (|Entity|_|) (node: IExprNode) = tryAs<IFSharpImplementationFileDeclarationEntity> node
    [<return: Struct>]
    let (|MemberOrFunctionOrValue|_|) (node: IExprNode) = tryAs<IFSharpImplementationFileDeclarationMemberOrFunctionOrValue> node
    [<return: Struct>]
    let (|InitAction|_|) (node: IExprNode) = tryAs<IFSharpImplementationFileDeclarationInitAction> node

[<RequireQualifiedAccess>]
module ParsedHashDirectiveArgument =
    [<return: Struct>]
    let (|Ident|_|) (node: ISyntaxNode) = tryAs<IParsedHashDirectiveArgumentIdent> node
    [<return: Struct>]
    let (|Int32|_|) (node: ISyntaxNode) = tryAs<IParsedHashDirectiveArgumentInt32> node
    [<return: Struct>]
    let (|LongIdent|_|) (node: ISyntaxNode) = tryAs<IParsedHashDirectiveArgumentLongIdent> node
    [<return: Struct>]
    let (|String|_|) (node: ISyntaxNode) = tryAs<IParsedHashDirectiveArgumentString> node
    [<return: Struct>]
    let (|SourceIdentifier|_|) (node: ISyntaxNode) = tryAs<IParsedHashDirectiveArgumentSourceIdentifier> node

[<RequireQualifiedAccess>]
module ParsedInput =
    [<return: Struct>]
    let (|ImplFile|_|) (node: ISyntaxNode) = tryAs<IParsedInputImplFile> node
    [<return: Struct>]
    let (|SigFile|_|) (node: ISyntaxNode) = tryAs<IParsedInputSigFile> node

[<RequireQualifiedAccess>]
module SynArgPats =
    [<return: Struct>]
    let (|Pats|_|) (node: ISyntaxNode) = tryAs<ISynArgPatsPats> node
    [<return: Struct>]
    let (|NamePatPairs|_|) (node: ISyntaxNode) = tryAs<ISynArgPatsNamePatPairs> node

[<RequireQualifiedAccess>]
module SynConst =
    [<return: Struct>]
    let (|Unit|_|) (node: ISyntaxNode) = tryAs<ISynConstUnit> node
    [<return: Struct>]
    let (|Bool|_|) (node: ISyntaxNode) = tryAs<ISynConstBool> node
    [<return: Struct>]
    let (|SByte|_|) (node: ISyntaxNode) = tryAs<ISynConstSByte> node
    [<return: Struct>]
    let (|Byte|_|) (node: ISyntaxNode) = tryAs<ISynConstByte> node
    [<return: Struct>]
    let (|Int16|_|) (node: ISyntaxNode) = tryAs<ISynConstInt16> node
    [<return: Struct>]
    let (|UInt16|_|) (node: ISyntaxNode) = tryAs<ISynConstUInt16> node
    [<return: Struct>]
    let (|Int32|_|) (node: ISyntaxNode) = tryAs<ISynConstInt32> node
    [<return: Struct>]
    let (|UInt32|_|) (node: ISyntaxNode) = tryAs<ISynConstUInt32> node
    [<return: Struct>]
    let (|Int64|_|) (node: ISyntaxNode) = tryAs<ISynConstInt64> node
    [<return: Struct>]
    let (|UInt64|_|) (node: ISyntaxNode) = tryAs<ISynConstUInt64> node
    [<return: Struct>]
    let (|IntPtr|_|) (node: ISyntaxNode) = tryAs<ISynConstIntPtr> node
    [<return: Struct>]
    let (|UIntPtr|_|) (node: ISyntaxNode) = tryAs<ISynConstUIntPtr> node
    [<return: Struct>]
    let (|Single|_|) (node: ISyntaxNode) = tryAs<ISynConstSingle> node
    [<return: Struct>]
    let (|Double|_|) (node: ISyntaxNode) = tryAs<ISynConstDouble> node
    [<return: Struct>]
    let (|Char|_|) (node: ISyntaxNode) = tryAs<ISynConstChar> node
    [<return: Struct>]
    let (|Decimal|_|) (node: ISyntaxNode) = tryAs<ISynConstDecimal> node
    [<return: Struct>]
    let (|UserNum|_|) (node: ISyntaxNode) = tryAs<ISynConstUserNum> node
    [<return: Struct>]
    let (|String|_|) (node: ISyntaxNode) = tryAs<ISynConstString> node
    [<return: Struct>]
    let (|Bytes|_|) (node: ISyntaxNode) = tryAs<ISynConstBytes> node
    [<return: Struct>]
    let (|UInt16s|_|) (node: ISyntaxNode) = tryAs<ISynConstUInt16s> node
    [<return: Struct>]
    let (|Measure|_|) (node: ISyntaxNode) = tryAs<ISynConstMeasure> node
    [<return: Struct>]
    let (|SourceIdentifier|_|) (node: ISyntaxNode) = tryAs<ISynConstSourceIdentifier> node

[<RequireQualifiedAccess>]
module SynExpr =
    [<return: Struct>]
    let (|Paren|_|) (node: ISyntaxNode) = tryAs<ISynExprParen> node
    [<return: Struct>]
    let (|Quote|_|) (node: ISyntaxNode) = tryAs<ISynExprQuote> node
    [<return: Struct>]
    let (|Const|_|) (node: ISyntaxNode) = tryAs<ISynExprConst> node
    [<return: Struct>]
    let (|Typed|_|) (node: ISyntaxNode) = tryAs<ISynExprTyped> node
    [<return: Struct>]
    let (|Tuple|_|) (node: ISyntaxNode) = tryAs<ISynExprTuple> node
    [<return: Struct>]
    let (|AnonRecd|_|) (node: ISyntaxNode) = tryAs<ISynExprAnonRecd> node
    [<return: Struct>]
    let (|ArrayOrList|_|) (node: ISyntaxNode) = tryAs<ISynExprArrayOrList> node
    [<return: Struct>]
    let (|Record|_|) (node: ISyntaxNode) = tryAs<ISynExprRecord> node
    [<return: Struct>]
    let (|New|_|) (node: ISyntaxNode) = tryAs<ISynExprNew> node
    [<return: Struct>]
    let (|ObjExpr|_|) (node: ISyntaxNode) = tryAs<ISynExprObjExpr> node
    [<return: Struct>]
    let (|While|_|) (node: ISyntaxNode) = tryAs<ISynExprWhile> node
    [<return: Struct>]
    let (|For|_|) (node: ISyntaxNode) = tryAs<ISynExprFor> node
    [<return: Struct>]
    let (|ForEach|_|) (node: ISyntaxNode) = tryAs<ISynExprForEach> node
    [<return: Struct>]
    let (|ArrayOrListComputed|_|) (node: ISyntaxNode) = tryAs<ISynExprArrayOrListComputed> node
    [<return: Struct>]
    let (|IndexRange|_|) (node: ISyntaxNode) = tryAs<ISynExprIndexRange> node
    [<return: Struct>]
    let (|IndexFromEnd|_|) (node: ISyntaxNode) = tryAs<ISynExprIndexFromEnd> node
    [<return: Struct>]
    let (|ComputationExpr|_|) (node: ISyntaxNode) = tryAs<ISynExprComputationExpr> node
    [<return: Struct>]
    let (|Lambda|_|) (node: ISyntaxNode) = tryAs<ISynExprLambda> node
    [<return: Struct>]
    let (|MatchLambda|_|) (node: ISyntaxNode) = tryAs<ISynExprMatchLambda> node
    [<return: Struct>]
    let (|Match|_|) (node: ISyntaxNode) = tryAs<ISynExprMatch> node
    [<return: Struct>]
    let (|Do|_|) (node: ISyntaxNode) = tryAs<ISynExprDo> node
    [<return: Struct>]
    let (|Assert|_|) (node: ISyntaxNode) = tryAs<ISynExprAssert> node
    [<return: Struct>]
    let (|App|_|) (node: ISyntaxNode) = tryAs<ISynExprApp> node
    [<return: Struct>]
    let (|TypeApp|_|) (node: ISyntaxNode) = tryAs<ISynExprTypeApp> node
    [<return: Struct>]
    let (|TryWith|_|) (node: ISyntaxNode) = tryAs<ISynExprTryWith> node
    [<return: Struct>]
    let (|TryFinally|_|) (node: ISyntaxNode) = tryAs<ISynExprTryFinally> node
    [<return: Struct>]
    let (|Lazy|_|) (node: ISyntaxNode) = tryAs<ISynExprLazy> node
    [<return: Struct>]
    let (|Sequential|_|) (node: ISyntaxNode) = tryAs<ISynExprSequential> node
    [<return: Struct>]
    let (|IfThenElse|_|) (node: ISyntaxNode) = tryAs<ISynExprIfThenElse> node
    [<return: Struct>]
    let (|Typar|_|) (node: ISyntaxNode) = tryAs<ISynExprTypar> node
    [<return: Struct>]
    let (|Ident|_|) (node: ISyntaxNode) = tryAs<ISynExprIdent> node
    [<return: Struct>]
    let (|LongIdent|_|) (node: ISyntaxNode) = tryAs<ISynExprLongIdent> node
    [<return: Struct>]
    let (|LongIdentSet|_|) (node: ISyntaxNode) = tryAs<ISynExprLongIdentSet> node
    [<return: Struct>]
    let (|DotGet|_|) (node: ISyntaxNode) = tryAs<ISynExprDotGet> node
    [<return: Struct>]
    let (|DotLambda|_|) (node: ISyntaxNode) = tryAs<ISynExprDotLambda> node
    [<return: Struct>]
    let (|DotSet|_|) (node: ISyntaxNode) = tryAs<ISynExprDotSet> node
    [<return: Struct>]
    let (|Set|_|) (node: ISyntaxNode) = tryAs<ISynExprSet> node
    [<return: Struct>]
    let (|DotIndexedGet|_|) (node: ISyntaxNode) = tryAs<ISynExprDotIndexedGet> node
    [<return: Struct>]
    let (|DotIndexedSet|_|) (node: ISyntaxNode) = tryAs<ISynExprDotIndexedSet> node
    [<return: Struct>]
    let (|NamedIndexedPropertySet|_|) (node: ISyntaxNode) = tryAs<ISynExprNamedIndexedPropertySet> node
    [<return: Struct>]
    let (|DotNamedIndexedPropertySet|_|) (node: ISyntaxNode) = tryAs<ISynExprDotNamedIndexedPropertySet> node
    [<return: Struct>]
    let (|TypeTest|_|) (node: ISyntaxNode) = tryAs<ISynExprTypeTest> node
    [<return: Struct>]
    let (|Upcast|_|) (node: ISyntaxNode) = tryAs<ISynExprUpcast> node
    [<return: Struct>]
    let (|Downcast|_|) (node: ISyntaxNode) = tryAs<ISynExprDowncast> node
    [<return: Struct>]
    let (|InferredUpcast|_|) (node: ISyntaxNode) = tryAs<ISynExprInferredUpcast> node
    [<return: Struct>]
    let (|InferredDowncast|_|) (node: ISyntaxNode) = tryAs<ISynExprInferredDowncast> node
    [<return: Struct>]
    let (|Null|_|) (node: ISyntaxNode) = tryAs<ISynExprNull> node
    [<return: Struct>]
    let (|AddressOf|_|) (node: ISyntaxNode) = tryAs<ISynExprAddressOf> node
    [<return: Struct>]
    let (|TraitCall|_|) (node: ISyntaxNode) = tryAs<ISynExprTraitCall> node
    [<return: Struct>]
    let (|JoinIn|_|) (node: ISyntaxNode) = tryAs<ISynExprJoinIn> node
    [<return: Struct>]
    let (|ImplicitZero|_|) (node: ISyntaxNode) = tryAs<ISynExprImplicitZero> node
    [<return: Struct>]
    let (|SequentialOrImplicitYield|_|) (node: ISyntaxNode) = tryAs<ISynExprSequentialOrImplicitYield> node
    [<return: Struct>]
    let (|YieldOrReturn|_|) (node: ISyntaxNode) = tryAs<ISynExprYieldOrReturn> node
    [<return: Struct>]
    let (|YieldOrReturnFrom|_|) (node: ISyntaxNode) = tryAs<ISynExprYieldOrReturnFrom> node
    [<return: Struct>]
    let (|LetOrUse|_|) (node: ISyntaxNode) = tryAs<ISynExprLetOrUse> node
    [<return: Struct>]
    let (|MatchBang|_|) (node: ISyntaxNode) = tryAs<ISynExprMatchBang> node
    [<return: Struct>]
    let (|DoBang|_|) (node: ISyntaxNode) = tryAs<ISynExprDoBang> node
    [<return: Struct>]
    let (|WhileBang|_|) (node: ISyntaxNode) = tryAs<ISynExprWhileBang> node
    [<return: Struct>]
    let (|LibraryOnlyILAssembly|_|) (node: ISyntaxNode) = tryAs<ISynExprLibraryOnlyILAssembly> node
    [<return: Struct>]
    let (|LibraryOnlyStaticOptimization|_|) (node: ISyntaxNode) = tryAs<ISynExprLibraryOnlyStaticOptimization> node
    [<return: Struct>]
    let (|LibraryOnlyUnionCaseFieldGet|_|) (node: ISyntaxNode) = tryAs<ISynExprLibraryOnlyUnionCaseFieldGet> node
    [<return: Struct>]
    let (|LibraryOnlyUnionCaseFieldSet|_|) (node: ISyntaxNode) = tryAs<ISynExprLibraryOnlyUnionCaseFieldSet> node
    [<return: Struct>]
    let (|ArbitraryAfterError|_|) (node: ISyntaxNode) = tryAs<ISynExprArbitraryAfterError> node
    [<return: Struct>]
    let (|FromParseError|_|) (node: ISyntaxNode) = tryAs<ISynExprFromParseError> node
    [<return: Struct>]
    let (|DiscardAfterMissingQualificationAfterDot|_|) (node: ISyntaxNode) = tryAs<ISynExprDiscardAfterMissingQualificationAfterDot> node
    [<return: Struct>]
    let (|Fixed|_|) (node: ISyntaxNode) = tryAs<ISynExprFixed> node
    [<return: Struct>]
    let (|InterpolatedString|_|) (node: ISyntaxNode) = tryAs<ISynExprInterpolatedString> node
    [<return: Struct>]
    let (|Dynamic|_|) (node: ISyntaxNode) = tryAs<ISynExprDynamic> node

[<RequireQualifiedAccess>]
module SynExprAnonRecordFieldOrSpread =
    [<return: Struct>]
    let (|Field|_|) (node: ISyntaxNode) = tryAs<ISynExprAnonRecordFieldOrSpreadField> node
    [<return: Struct>]
    let (|Spread|_|) (node: ISyntaxNode) = tryAs<ISynExprAnonRecordFieldOrSpreadSpread> node

[<RequireQualifiedAccess>]
module SynExprRecordFieldOrSpread =
    [<return: Struct>]
    let (|Field|_|) (node: ISyntaxNode) = tryAs<ISynExprRecordFieldOrSpreadField> node
    [<return: Struct>]
    let (|Spread|_|) (node: ISyntaxNode) = tryAs<ISynExprRecordFieldOrSpreadSpread> node

[<RequireQualifiedAccess>]
module SynFieldOrSpread =
    [<return: Struct>]
    let (|Field|_|) (node: ISyntaxNode) = tryAs<ISynFieldOrSpreadField> node
    [<return: Struct>]
    let (|Spread|_|) (node: ISyntaxNode) = tryAs<ISynFieldOrSpreadSpread> node

[<RequireQualifiedAccess>]
module SynInterpolatedStringPart =
    [<return: Struct>]
    let (|String|_|) (node: ISyntaxNode) = tryAs<ISynInterpolatedStringPartString> node
    [<return: Struct>]
    let (|FillExpr|_|) (node: ISyntaxNode) = tryAs<ISynInterpolatedStringPartFillExpr> node

[<RequireQualifiedAccess>]
module SynInterpolationFormatting =
    [<return: Struct>]
    let (|DotNet|_|) (node: ISyntaxNode) = tryAs<ISynInterpolationFormattingDotNet> node
    [<return: Struct>]
    let (|Printf|_|) (node: ISyntaxNode) = tryAs<ISynInterpolationFormattingPrintf> node

[<RequireQualifiedAccess>]
module SynMeasure =
    [<return: Struct>]
    let (|Named|_|) (node: ISyntaxNode) = tryAs<ISynMeasureNamed> node
    [<return: Struct>]
    let (|Product|_|) (node: ISyntaxNode) = tryAs<ISynMeasureProduct> node
    [<return: Struct>]
    let (|Seq|_|) (node: ISyntaxNode) = tryAs<ISynMeasureSeq> node
    [<return: Struct>]
    let (|Divide|_|) (node: ISyntaxNode) = tryAs<ISynMeasureDivide> node
    [<return: Struct>]
    let (|Power|_|) (node: ISyntaxNode) = tryAs<ISynMeasurePower> node
    [<return: Struct>]
    let (|One|_|) (node: ISyntaxNode) = tryAs<ISynMeasureOne> node
    [<return: Struct>]
    let (|Anon|_|) (node: ISyntaxNode) = tryAs<ISynMeasureAnon> node
    [<return: Struct>]
    let (|Var|_|) (node: ISyntaxNode) = tryAs<ISynMeasureVar> node
    [<return: Struct>]
    let (|Paren|_|) (node: ISyntaxNode) = tryAs<ISynMeasureParen> node

[<RequireQualifiedAccess>]
module SynMemberDefn =
    [<return: Struct>]
    let (|Open|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnOpen> node
    [<return: Struct>]
    let (|Member|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnMember> node
    [<return: Struct>]
    let (|GetSetMember|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnGetSetMember> node
    [<return: Struct>]
    let (|ImplicitCtor|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnImplicitCtor> node
    [<return: Struct>]
    let (|ImplicitInherit|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnImplicitInherit> node
    [<return: Struct>]
    let (|LetBindings|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnLetBindings> node
    [<return: Struct>]
    let (|AbstractSlot|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnAbstractSlot> node
    [<return: Struct>]
    let (|Interface|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnInterface> node
    [<return: Struct>]
    let (|Inherit|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnInherit> node
    [<return: Struct>]
    let (|ValField|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnValField> node
    [<return: Struct>]
    let (|NestedType|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnNestedType> node
    [<return: Struct>]
    let (|AutoProperty|_|) (node: ISyntaxNode) = tryAs<ISynMemberDefnAutoProperty> node

[<RequireQualifiedAccess>]
module SynMemberSig =
    [<return: Struct>]
    let (|Member|_|) (node: ISyntaxNode) = tryAs<ISynMemberSigMember> node
    [<return: Struct>]
    let (|Interface|_|) (node: ISyntaxNode) = tryAs<ISynMemberSigInterface> node
    [<return: Struct>]
    let (|Inherit|_|) (node: ISyntaxNode) = tryAs<ISynMemberSigInherit> node
    [<return: Struct>]
    let (|ValField|_|) (node: ISyntaxNode) = tryAs<ISynMemberSigValField> node
    [<return: Struct>]
    let (|NestedType|_|) (node: ISyntaxNode) = tryAs<ISynMemberSigNestedType> node

[<RequireQualifiedAccess>]
module SynModuleDecl =
    [<return: Struct>]
    let (|ModuleAbbrev|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclModuleAbbrev> node
    [<return: Struct>]
    let (|NestedModule|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclNestedModule> node
    [<return: Struct>]
    let (|Let|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclLet> node
    [<return: Struct>]
    let (|Expr|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclExpr> node
    [<return: Struct>]
    let (|Types|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclTypes> node
    [<return: Struct>]
    let (|Exception|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclException> node
    [<return: Struct>]
    let (|Open|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclOpen> node
    [<return: Struct>]
    let (|Attributes|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclAttributes> node
    [<return: Struct>]
    let (|HashDirective|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclHashDirective> node
    [<return: Struct>]
    let (|NamespaceFragment|_|) (node: ISyntaxNode) = tryAs<ISynModuleDeclNamespaceFragment> node

[<RequireQualifiedAccess>]
module SynModuleSigDecl =
    [<return: Struct>]
    let (|ModuleAbbrev|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclModuleAbbrev> node
    [<return: Struct>]
    let (|NestedModule|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclNestedModule> node
    [<return: Struct>]
    let (|Val|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclVal> node
    [<return: Struct>]
    let (|Types|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclTypes> node
    [<return: Struct>]
    let (|Exception|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclException> node
    [<return: Struct>]
    let (|Open|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclOpen> node
    [<return: Struct>]
    let (|HashDirective|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclHashDirective> node
    [<return: Struct>]
    let (|NamespaceFragment|_|) (node: ISyntaxNode) = tryAs<ISynModuleSigDeclNamespaceFragment> node

[<RequireQualifiedAccess>]
module SynOpenDeclTarget =
    [<return: Struct>]
    let (|ModuleOrNamespace|_|) (node: ISyntaxNode) = tryAs<ISynOpenDeclTargetModuleOrNamespace> node
    [<return: Struct>]
    let (|Type|_|) (node: ISyntaxNode) = tryAs<ISynOpenDeclTargetType> node

[<RequireQualifiedAccess>]
module SynPat =
    [<return: Struct>]
    let (|Const|_|) (node: ISyntaxNode) = tryAs<ISynPatConst> node
    [<return: Struct>]
    let (|Wild|_|) (node: ISyntaxNode) = tryAs<ISynPatWild> node
    [<return: Struct>]
    let (|Named|_|) (node: ISyntaxNode) = tryAs<ISynPatNamed> node
    [<return: Struct>]
    let (|Typed|_|) (node: ISyntaxNode) = tryAs<ISynPatTyped> node
    [<return: Struct>]
    let (|Attrib|_|) (node: ISyntaxNode) = tryAs<ISynPatAttrib> node
    [<return: Struct>]
    let (|Or|_|) (node: ISyntaxNode) = tryAs<ISynPatOr> node
    [<return: Struct>]
    let (|ListCons|_|) (node: ISyntaxNode) = tryAs<ISynPatListCons> node
    [<return: Struct>]
    let (|Ands|_|) (node: ISyntaxNode) = tryAs<ISynPatAnds> node
    [<return: Struct>]
    let (|As|_|) (node: ISyntaxNode) = tryAs<ISynPatAs> node
    [<return: Struct>]
    let (|LongIdent|_|) (node: ISyntaxNode) = tryAs<ISynPatLongIdent> node
    [<return: Struct>]
    let (|Tuple|_|) (node: ISyntaxNode) = tryAs<ISynPatTuple> node
    [<return: Struct>]
    let (|Paren|_|) (node: ISyntaxNode) = tryAs<ISynPatParen> node
    [<return: Struct>]
    let (|ArrayOrList|_|) (node: ISyntaxNode) = tryAs<ISynPatArrayOrList> node
    [<return: Struct>]
    let (|Record|_|) (node: ISyntaxNode) = tryAs<ISynPatRecord> node
    [<return: Struct>]
    let (|Null|_|) (node: ISyntaxNode) = tryAs<ISynPatNull> node
    [<return: Struct>]
    let (|OptionalVal|_|) (node: ISyntaxNode) = tryAs<ISynPatOptionalVal> node
    [<return: Struct>]
    let (|IsInst|_|) (node: ISyntaxNode) = tryAs<ISynPatIsInst> node
    [<return: Struct>]
    let (|QuoteExpr|_|) (node: ISyntaxNode) = tryAs<ISynPatQuoteExpr> node
    [<return: Struct>]
    let (|InstanceMember|_|) (node: ISyntaxNode) = tryAs<ISynPatInstanceMember> node
    [<return: Struct>]
    let (|FromParseError|_|) (node: ISyntaxNode) = tryAs<ISynPatFromParseError> node

[<RequireQualifiedAccess>]
module SynRationalConst =
    [<return: Struct>]
    let (|Integer|_|) (node: ISyntaxNode) = tryAs<ISynRationalConstInteger> node
    [<return: Struct>]
    let (|Rational|_|) (node: ISyntaxNode) = tryAs<ISynRationalConstRational> node
    [<return: Struct>]
    let (|Negate|_|) (node: ISyntaxNode) = tryAs<ISynRationalConstNegate> node
    [<return: Struct>]
    let (|Paren|_|) (node: ISyntaxNode) = tryAs<ISynRationalConstParen> node

[<RequireQualifiedAccess>]
module SynSimplePat =
    [<return: Struct>]
    let (|Id|_|) (node: ISyntaxNode) = tryAs<ISynSimplePatId> node
    [<return: Struct>]
    let (|Typed|_|) (node: ISyntaxNode) = tryAs<ISynSimplePatTyped> node
    [<return: Struct>]
    let (|Attrib|_|) (node: ISyntaxNode) = tryAs<ISynSimplePatAttrib> node

[<RequireQualifiedAccess>]
module SynStaticOptimizationConstraint =
    [<return: Struct>]
    let (|WhenTyparTyconEqualsTycon|_|) (node: ISyntaxNode) = tryAs<ISynStaticOptimizationConstraintWhenTyparTyconEqualsTycon> node
    [<return: Struct>]
    let (|WhenTyparIsStruct|_|) (node: ISyntaxNode) = tryAs<ISynStaticOptimizationConstraintWhenTyparIsStruct> node

[<RequireQualifiedAccess>]
module SynTupleTypeSegment =
    [<return: Struct>]
    let (|Type|_|) (node: ISyntaxNode) = tryAs<ISynTupleTypeSegmentType> node
    [<return: Struct>]
    let (|Star|_|) (node: ISyntaxNode) = tryAs<ISynTupleTypeSegmentStar> node
    [<return: Struct>]
    let (|Slash|_|) (node: ISyntaxNode) = tryAs<ISynTupleTypeSegmentSlash> node

[<RequireQualifiedAccess>]
module SynTyparDecls =
    [<return: Struct>]
    let (|PostfixList|_|) (node: ISyntaxNode) = tryAs<ISynTyparDeclsPostfixList> node
    [<return: Struct>]
    let (|PrefixList|_|) (node: ISyntaxNode) = tryAs<ISynTyparDeclsPrefixList> node
    [<return: Struct>]
    let (|SinglePrefix|_|) (node: ISyntaxNode) = tryAs<ISynTyparDeclsSinglePrefix> node

[<RequireQualifiedAccess>]
module SynType =
    [<return: Struct>]
    let (|LongIdent|_|) (node: ISyntaxNode) = tryAs<ISynTypeLongIdent> node
    [<return: Struct>]
    let (|App|_|) (node: ISyntaxNode) = tryAs<ISynTypeApp> node
    [<return: Struct>]
    let (|LongIdentApp|_|) (node: ISyntaxNode) = tryAs<ISynTypeLongIdentApp> node
    [<return: Struct>]
    let (|Tuple|_|) (node: ISyntaxNode) = tryAs<ISynTypeTuple> node
    [<return: Struct>]
    let (|AnonRecd|_|) (node: ISyntaxNode) = tryAs<ISynTypeAnonRecd> node
    [<return: Struct>]
    let (|Array|_|) (node: ISyntaxNode) = tryAs<ISynTypeArray> node
    [<return: Struct>]
    let (|Fun|_|) (node: ISyntaxNode) = tryAs<ISynTypeFun> node
    [<return: Struct>]
    let (|Var|_|) (node: ISyntaxNode) = tryAs<ISynTypeVar> node
    [<return: Struct>]
    let (|Anon|_|) (node: ISyntaxNode) = tryAs<ISynTypeAnon> node
    [<return: Struct>]
    let (|WithGlobalConstraints|_|) (node: ISyntaxNode) = tryAs<ISynTypeWithGlobalConstraints> node
    [<return: Struct>]
    let (|HashConstraint|_|) (node: ISyntaxNode) = tryAs<ISynTypeHashConstraint> node
    [<return: Struct>]
    let (|MeasurePower|_|) (node: ISyntaxNode) = tryAs<ISynTypeMeasurePower> node
    [<return: Struct>]
    let (|StaticConstant|_|) (node: ISyntaxNode) = tryAs<ISynTypeStaticConstant> node
    [<return: Struct>]
    let (|StaticConstantNull|_|) (node: ISyntaxNode) = tryAs<ISynTypeStaticConstantNull> node
    [<return: Struct>]
    let (|StaticConstantExpr|_|) (node: ISyntaxNode) = tryAs<ISynTypeStaticConstantExpr> node
    [<return: Struct>]
    let (|StaticConstantNamed|_|) (node: ISyntaxNode) = tryAs<ISynTypeStaticConstantNamed> node
    [<return: Struct>]
    let (|WithNull|_|) (node: ISyntaxNode) = tryAs<ISynTypeWithNull> node
    [<return: Struct>]
    let (|Paren|_|) (node: ISyntaxNode) = tryAs<ISynTypeParen> node
    [<return: Struct>]
    let (|SignatureParameter|_|) (node: ISyntaxNode) = tryAs<ISynTypeSignatureParameter> node
    [<return: Struct>]
    let (|Or|_|) (node: ISyntaxNode) = tryAs<ISynTypeOr> node
    [<return: Struct>]
    let (|FromParseError|_|) (node: ISyntaxNode) = tryAs<ISynTypeFromParseError> node
    [<return: Struct>]
    let (|Intersection|_|) (node: ISyntaxNode) = tryAs<ISynTypeIntersection> node

[<RequireQualifiedAccess>]
module SynTypeConstraint =
    [<return: Struct>]
    let (|WhereTyparIsValueType|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparIsValueType> node
    [<return: Struct>]
    let (|WhereTyparIsReferenceType|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparIsReferenceType> node
    [<return: Struct>]
    let (|WhereTyparIsUnmanaged|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparIsUnmanaged> node
    [<return: Struct>]
    let (|WhereTyparSupportsNull|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparSupportsNull> node
    [<return: Struct>]
    let (|WhereTyparNotSupportsNull|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparNotSupportsNull> node
    [<return: Struct>]
    let (|WhereTyparIsComparable|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparIsComparable> node
    [<return: Struct>]
    let (|WhereTyparIsEquatable|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparIsEquatable> node
    [<return: Struct>]
    let (|WhereTyparDefaultsToType|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparDefaultsToType> node
    [<return: Struct>]
    let (|WhereTyparSubtypeOfType|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparSubtypeOfType> node
    [<return: Struct>]
    let (|WhereTyparSupportsMember|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparSupportsMember> node
    [<return: Struct>]
    let (|WhereTyparIsEnum|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparIsEnum> node
    [<return: Struct>]
    let (|WhereTyparIsDelegate|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereTyparIsDelegate> node
    [<return: Struct>]
    let (|WhereSelfConstrained|_|) (node: ISyntaxNode) = tryAs<ISynTypeConstraintWhereSelfConstrained> node

[<RequireQualifiedAccess>]
module SynTypeDefnKind =
    [<return: Struct>]
    let (|Unspecified|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindUnspecified> node
    [<return: Struct>]
    let (|Class|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindClass> node
    [<return: Struct>]
    let (|Interface|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindInterface> node
    [<return: Struct>]
    let (|Struct|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindStruct> node
    [<return: Struct>]
    let (|Record|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindRecord> node
    [<return: Struct>]
    let (|Union|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindUnion> node
    [<return: Struct>]
    let (|Abbrev|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindAbbrev> node
    [<return: Struct>]
    let (|Opaque|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindOpaque> node
    [<return: Struct>]
    let (|Augmentation|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindAugmentation> node
    [<return: Struct>]
    let (|IL|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindIL> node
    [<return: Struct>]
    let (|Delegate|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnKindDelegate> node

[<RequireQualifiedAccess>]
module SynTypeDefnRepr =
    [<return: Struct>]
    let (|ObjectModel|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnReprObjectModel> node
    [<return: Struct>]
    let (|Simple|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnReprSimple> node
    [<return: Struct>]
    let (|Exception|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnReprException> node

[<RequireQualifiedAccess>]
module SynTypeDefnSigRepr =
    [<return: Struct>]
    let (|ObjectModel|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSigReprObjectModel> node
    [<return: Struct>]
    let (|Simple|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSigReprSimple> node
    [<return: Struct>]
    let (|Exception|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSigReprException> node

[<RequireQualifiedAccess>]
module SynTypeDefnSimpleRepr =
    [<return: Struct>]
    let (|Union|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprUnion> node
    [<return: Struct>]
    let (|Enum|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprEnum> node
    [<return: Struct>]
    let (|Record|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprRecord> node
    [<return: Struct>]
    let (|General|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprGeneral> node
    [<return: Struct>]
    let (|LibraryOnlyILAssembly|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprLibraryOnlyILAssembly> node
    [<return: Struct>]
    let (|TypeAbbrev|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprTypeAbbrev> node
    [<return: Struct>]
    let (|None|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprNone> node
    [<return: Struct>]
    let (|Exception|_|) (node: ISyntaxNode) = tryAs<ISynTypeDefnSimpleReprException> node

[<RequireQualifiedAccess>]
module SynUnionCaseKind =
    [<return: Struct>]
    let (|Fields|_|) (node: ISyntaxNode) = tryAs<ISynUnionCaseKindFields> node
    [<return: Struct>]
    let (|FullType|_|) (node: ISyntaxNode) = tryAs<ISynUnionCaseKindFullType> node

[<RequireQualifiedAccess>]
module SynValSigAccess =
    [<return: Struct>]
    let (|Single|_|) (node: ISyntaxNode) = tryAs<ISynValSigAccessSingle> node
    [<return: Struct>]
    let (|GetSet|_|) (node: ISyntaxNode) = tryAs<ISynValSigAccessGetSet> node

[<RequireQualifiedAccess>]
module CommentTrivia =
    [<return: Struct>]
    let (|LineComment|_|) (node: ISyntaxValue) = tryAs<ICommentTriviaLineComment> node
    [<return: Struct>]
    let (|BlockComment|_|) (node: ISyntaxValue) = tryAs<ICommentTriviaBlockComment> node

[<RequireQualifiedAccess>]
module ConditionalDirectiveTrivia =
    [<return: Struct>]
    let (|If|_|) (node: ISyntaxValue) = tryAs<IConditionalDirectiveTriviaIf> node
    [<return: Struct>]
    let (|Elif|_|) (node: ISyntaxValue) = tryAs<IConditionalDirectiveTriviaElif> node
    [<return: Struct>]
    let (|Else|_|) (node: ISyntaxValue) = tryAs<IConditionalDirectiveTriviaElse> node
    [<return: Struct>]
    let (|EndIf|_|) (node: ISyntaxValue) = tryAs<IConditionalDirectiveTriviaEndIf> node

[<RequireQualifiedAccess>]
module GetSetKeywords =
    [<return: Struct>]
    let (|Get|_|) (node: ISyntaxValue) = tryAs<IGetSetKeywordsGet> node
    [<return: Struct>]
    let (|Set|_|) (node: ISyntaxValue) = tryAs<IGetSetKeywordsSet> node
    [<return: Struct>]
    let (|GetSet|_|) (node: ISyntaxValue) = tryAs<IGetSetKeywordsGetSet> node

[<RequireQualifiedAccess>]
module IfDirectiveExpression =
    [<return: Struct>]
    let (|And|_|) (node: ISyntaxValue) = tryAs<IIfDirectiveExpressionAnd> node
    [<return: Struct>]
    let (|Or|_|) (node: ISyntaxValue) = tryAs<IIfDirectiveExpressionOr> node
    [<return: Struct>]
    let (|Not|_|) (node: ISyntaxValue) = tryAs<IIfDirectiveExpressionNot> node
    [<return: Struct>]
    let (|Ident|_|) (node: ISyntaxValue) = tryAs<IIfDirectiveExpressionIdent> node

[<RequireQualifiedAccess>]
module SynLeadingKeyword =
    [<return: Struct>]
    let (|Let|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordLet> node
    [<return: Struct>]
    let (|LetBang|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordLetBang> node
    [<return: Struct>]
    let (|LetRec|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordLetRec> node
    [<return: Struct>]
    let (|And|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordAnd> node
    [<return: Struct>]
    let (|AndBang|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordAndBang> node
    [<return: Struct>]
    let (|Use|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordUse> node
    [<return: Struct>]
    let (|UseBang|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordUseBang> node
    [<return: Struct>]
    let (|UseRec|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordUseRec> node
    [<return: Struct>]
    let (|Extern|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordExtern> node
    [<return: Struct>]
    let (|Member|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordMember> node
    [<return: Struct>]
    let (|MemberVal|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordMemberVal> node
    [<return: Struct>]
    let (|Override|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordOverride> node
    [<return: Struct>]
    let (|OverrideVal|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordOverrideVal> node
    [<return: Struct>]
    let (|Abstract|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordAbstract> node
    [<return: Struct>]
    let (|AbstractMember|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordAbstractMember> node
    [<return: Struct>]
    let (|Static|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStatic> node
    [<return: Struct>]
    let (|StaticMember|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticMember> node
    [<return: Struct>]
    let (|StaticMemberVal|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticMemberVal> node
    [<return: Struct>]
    let (|StaticAbstract|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticAbstract> node
    [<return: Struct>]
    let (|StaticAbstractMember|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticAbstractMember> node
    [<return: Struct>]
    let (|StaticVal|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticVal> node
    [<return: Struct>]
    let (|StaticLet|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticLet> node
    [<return: Struct>]
    let (|StaticLetRec|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticLetRec> node
    [<return: Struct>]
    let (|StaticDo|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordStaticDo> node
    [<return: Struct>]
    let (|Default|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordDefault> node
    [<return: Struct>]
    let (|DefaultVal|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordDefaultVal> node
    [<return: Struct>]
    let (|Val|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordVal> node
    [<return: Struct>]
    let (|New|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordNew> node
    [<return: Struct>]
    let (|Do|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordDo> node
    [<return: Struct>]
    let (|Synthetic|_|) (node: ISyntaxValue) = tryAs<ISynLeadingKeywordSynthetic> node

[<RequireQualifiedAccess>]
module SynModuleOrNamespaceLeadingKeyword =
    [<return: Struct>]
    let (|Module|_|) (node: ISyntaxValue) = tryAs<ISynModuleOrNamespaceLeadingKeywordModule> node
    [<return: Struct>]
    let (|Namespace|_|) (node: ISyntaxValue) = tryAs<ISynModuleOrNamespaceLeadingKeywordNamespace> node
    [<return: Struct>]
    let (|None|_|) (node: ISyntaxValue) = tryAs<ISynModuleOrNamespaceLeadingKeywordNone> node

[<RequireQualifiedAccess>]
module SynTypeDefnLeadingKeyword =
    [<return: Struct>]
    let (|Type|_|) (node: ISyntaxValue) = tryAs<ISynTypeDefnLeadingKeywordType> node
    [<return: Struct>]
    let (|And|_|) (node: ISyntaxValue) = tryAs<ISynTypeDefnLeadingKeywordAnd> node
    [<return: Struct>]
    let (|StaticType|_|) (node: ISyntaxValue) = tryAs<ISynTypeDefnLeadingKeywordStaticType> node
    [<return: Struct>]
    let (|Synthetic|_|) (node: ISyntaxValue) = tryAs<ISynTypeDefnLeadingKeywordSynthetic> node

[<RequireQualifiedAccess>]
module WarnDirectiveTrivia =
    [<return: Struct>]
    let (|Nowarn|_|) (node: ISyntaxValue) = tryAs<IWarnDirectiveTriviaNowarn> node
    [<return: Struct>]
    let (|Warnon|_|) (node: ISyntaxValue) = tryAs<IWarnDirectiveTriviaWarnon> node

[<RequireQualifiedAccess>]
module FSharpExpr =
    [<return: Struct>]
    let (|Value|_|) (node: IExprNode) = tryAs<IFSharpExprValue> node
    [<return: Struct>]
    let (|Const|_|) (node: IExprNode) = tryAs<IFSharpExprConst> node
    [<return: Struct>]
    let (|TypeLambda|_|) (node: IExprNode) = tryAs<IFSharpExprTypeLambda> node
    [<return: Struct>]
    let (|Lambda|_|) (node: IExprNode) = tryAs<IFSharpExprLambda> node
    [<return: Struct>]
    let (|Application|_|) (node: IExprNode) = tryAs<IFSharpExprApplication> node
    [<return: Struct>]
    let (|IfThenElse|_|) (node: IExprNode) = tryAs<IFSharpExprIfThenElse> node
    [<return: Struct>]
    let (|Let|_|) (node: IExprNode) = tryAs<IFSharpExprLet> node
    [<return: Struct>]
    let (|LetRec|_|) (node: IExprNode) = tryAs<IFSharpExprLetRec> node
    [<return: Struct>]
    let (|NewRecord|_|) (node: IExprNode) = tryAs<IFSharpExprNewRecord> node
    [<return: Struct>]
    let (|NewAnonRecord|_|) (node: IExprNode) = tryAs<IFSharpExprNewAnonRecord> node
    [<return: Struct>]
    let (|NewUnionCase|_|) (node: IExprNode) = tryAs<IFSharpExprNewUnionCase> node
    [<return: Struct>]
    let (|NewTuple|_|) (node: IExprNode) = tryAs<IFSharpExprNewTuple> node
    [<return: Struct>]
    let (|TupleGet|_|) (node: IExprNode) = tryAs<IFSharpExprTupleGet> node
    [<return: Struct>]
    let (|Call|_|) (node: IExprNode) = tryAs<IFSharpExprCall> node
    [<return: Struct>]
    let (|NewObject|_|) (node: IExprNode) = tryAs<IFSharpExprNewObject> node
    [<return: Struct>]
    let (|FSharpFieldGet|_|) (node: IExprNode) = tryAs<IFSharpExprFSharpFieldGet> node
    [<return: Struct>]
    let (|AnonRecordGet|_|) (node: IExprNode) = tryAs<IFSharpExprAnonRecordGet> node
    [<return: Struct>]
    let (|FSharpFieldSet|_|) (node: IExprNode) = tryAs<IFSharpExprFSharpFieldSet> node
    [<return: Struct>]
    let (|UnionCaseGet|_|) (node: IExprNode) = tryAs<IFSharpExprUnionCaseGet> node
    [<return: Struct>]
    let (|UnionCaseTag|_|) (node: IExprNode) = tryAs<IFSharpExprUnionCaseTag> node
    [<return: Struct>]
    let (|UnionCaseTest|_|) (node: IExprNode) = tryAs<IFSharpExprUnionCaseTest> node
    [<return: Struct>]
    let (|NewArray|_|) (node: IExprNode) = tryAs<IFSharpExprNewArray> node
    [<return: Struct>]
    let (|Coerce|_|) (node: IExprNode) = tryAs<IFSharpExprCoerce> node
    [<return: Struct>]
    let (|Quote|_|) (node: IExprNode) = tryAs<IFSharpExprQuote> node
    [<return: Struct>]
    let (|TypeTest|_|) (node: IExprNode) = tryAs<IFSharpExprTypeTest> node
    [<return: Struct>]
    let (|Sequential|_|) (node: IExprNode) = tryAs<IFSharpExprSequential> node
    [<return: Struct>]
    let (|FastIntegerForLoop|_|) (node: IExprNode) = tryAs<IFSharpExprFastIntegerForLoop> node
    [<return: Struct>]
    let (|WhileLoop|_|) (node: IExprNode) = tryAs<IFSharpExprWhileLoop> node
    [<return: Struct>]
    let (|TryFinally|_|) (node: IExprNode) = tryAs<IFSharpExprTryFinally> node
    [<return: Struct>]
    let (|TryWith|_|) (node: IExprNode) = tryAs<IFSharpExprTryWith> node
    [<return: Struct>]
    let (|NewDelegate|_|) (node: IExprNode) = tryAs<IFSharpExprNewDelegate> node
    [<return: Struct>]
    let (|DefaultValue|_|) (node: IExprNode) = tryAs<IFSharpExprDefaultValue> node
    [<return: Struct>]
    let (|AddressSet|_|) (node: IExprNode) = tryAs<IFSharpExprAddressSet> node
    [<return: Struct>]
    let (|ValueSet|_|) (node: IExprNode) = tryAs<IFSharpExprValueSet> node
    [<return: Struct>]
    let (|AddressOf|_|) (node: IExprNode) = tryAs<IFSharpExprAddressOf> node
    [<return: Struct>]
    let (|ThisValue|_|) (node: IExprNode) = tryAs<IFSharpExprThisValue> node
    [<return: Struct>]
    let (|BaseValue|_|) (node: IExprNode) = tryAs<IFSharpExprBaseValue> node
    [<return: Struct>]
    let (|ILAsm|_|) (node: IExprNode) = tryAs<IFSharpExprILAsm> node
    [<return: Struct>]
    let (|ILFieldGet|_|) (node: IExprNode) = tryAs<IFSharpExprILFieldGet> node
    [<return: Struct>]
    let (|ILFieldSet|_|) (node: IExprNode) = tryAs<IFSharpExprILFieldSet> node
    [<return: Struct>]
    let (|ObjectExpr|_|) (node: IExprNode) = tryAs<IFSharpExprObjectExpr> node
    [<return: Struct>]
    let (|DecisionTree|_|) (node: IExprNode) = tryAs<IFSharpExprDecisionTree> node
    [<return: Struct>]
    let (|DecisionTreeSuccess|_|) (node: IExprNode) = tryAs<IFSharpExprDecisionTreeSuccess> node
    [<return: Struct>]
    let (|UnionCaseSet|_|) (node: IExprNode) = tryAs<IFSharpExprUnionCaseSet> node
    [<return: Struct>]
    let (|TraitCall|_|) (node: IExprNode) = tryAs<IFSharpExprTraitCall> node
