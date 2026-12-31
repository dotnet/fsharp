// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
namespace FSharp.Analyzers

/// Syntax views preserve source occurrences and expose only declared syntax, not compiler debug state.
[<Interface>]
type ISyntaxNode =
    inherit IAnalysisNode
    abstract Kind: SyntaxKind
    abstract Parent: ISyntaxNode option
    abstract Children: ISyntaxNode list

and [<Interface>] ISyntaxValue =
    inherit IAnalysisNode


and [<Interface>] INamePatPairField =
    inherit ISyntaxNode
    abstract FieldName: SyntaxLongIdentifier
    abstract EqualsRange: (SourceSpan) option
    abstract Range: SourceSpan
    abstract Pat: ISynPat
    abstract BlockSeparator: ((SourceSpan * (SourcePosition) option)) option

and [<Interface>] IParsedHashDirective =
    inherit ISyntaxNode
    abstract Ident: string
    abstract Args: (IParsedHashDirectiveArgument) list
    abstract Range: SourceSpan

and [<Interface>] IParsedHashDirectiveArgument =
    inherit ISyntaxNode


and [<Interface>] IParsedHashDirectiveArgumentIdent =
    inherit IParsedHashDirectiveArgument
    abstract Value: SyntaxToken
    abstract Range: SourceSpan

and [<Interface>] IParsedHashDirectiveArgumentInt32 =
    inherit IParsedHashDirectiveArgument
    abstract Value: int
    abstract Range: SourceSpan

and [<Interface>] IParsedHashDirectiveArgumentLongIdent =
    inherit IParsedHashDirectiveArgument
    abstract Value: SyntaxLongIdentifier
    abstract Range: SourceSpan

and [<Interface>] IParsedHashDirectiveArgumentString =
    inherit IParsedHashDirectiveArgument
    abstract Value: string
    abstract StringKind: SynStringKind
    abstract Range: SourceSpan

and [<Interface>] IParsedHashDirectiveArgumentSourceIdentifier =
    inherit IParsedHashDirectiveArgument
    abstract Constant: string
    abstract Value: string
    abstract Range: SourceSpan

and [<Interface>] IParsedImplFileInput =
    inherit ISyntaxNode
    abstract FileName: string
    abstract IsScript: bool
    abstract HashDirectives: (IParsedHashDirective) list
    abstract Contents: (ISynModuleOrNamespace) list
    abstract Flags: (bool * bool)
    abstract Identifiers: Set<string>
    abstract ConditionalDirectives: (IConditionalDirectiveTrivia) list
    abstract WarnDirectives: (IWarnDirectiveTrivia) list
    abstract CodeComments: (ICommentTrivia) list

and [<Interface>] IParsedInput =
    inherit ISyntaxNode


and [<Interface>] IParsedInputImplFile =
    inherit IParsedInput
    abstract Item: IParsedImplFileInput

and [<Interface>] IParsedInputSigFile =
    inherit IParsedInput
    abstract Item: IParsedSigFileInput

and [<Interface>] IParsedSigFileInput =
    inherit ISyntaxNode
    abstract FileName: string
    abstract HashDirectives: (IParsedHashDirective) list
    abstract Contents: (ISynModuleOrNamespaceSig) list
    abstract Identifiers: Set<string>
    abstract ConditionalDirectives: (IConditionalDirectiveTrivia) list
    abstract WarnDirectives: (IWarnDirectiveTrivia) list
    abstract CodeComments: (ICommentTrivia) list

and [<Interface>] ISynArgInfo =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract Optional: bool
    abstract Ident: (SyntaxToken) option

and [<Interface>] ISynArgPats =
    inherit ISyntaxNode


and [<Interface>] ISynArgPatsPats =
    inherit ISynArgPats
    abstract Pats: (ISynPat) list

and [<Interface>] ISynArgPatsNamePatPairs =
    inherit ISynArgPats
    abstract Pats: (INamePatPairField) list
    abstract Range: SourceSpan
    abstract ParenRange: SourceSpan

and [<Interface>] ISynAttribute =
    inherit ISyntaxNode
    abstract TypeName: SyntaxLongIdentifier
    abstract ArgExpr: ISynExpr
    abstract Target: (SyntaxToken) option
    abstract AppliesToGetterAndSetter: bool
    abstract Range: SourceSpan

and [<Interface>] ISynAttributeList =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttribute) list
    abstract Range: SourceSpan

and [<Interface>] ISynBinding =
    inherit ISyntaxNode
    abstract Accessibility: (SyntaxAccess) option
    abstract Kind: SynBindingKind
    abstract IsInline: bool
    abstract IsMutable: bool
    abstract Attributes: (ISynAttributeList) list
    abstract XmlDoc: XmlDocumentation
    abstract ValData: ISynValData
    abstract HeadPat: ISynPat
    abstract ReturnInfo: (ISynBindingReturnInfo) option
    abstract Expr: ISynExpr
    abstract Range: SourceSpan
    abstract LeadingKeyword: ISynLeadingKeyword
    abstract InlineKeyword: (SourceSpan) option
    abstract EqualsRange: (SourceSpan) option

and [<Interface>] ISynBindingReturnInfo =
    inherit ISyntaxNode
    abstract TypeName: ISynType
    abstract Range: SourceSpan
    abstract Attributes: (ISynAttributeList) list
    abstract ColonRange: (SourceSpan) option

and [<Interface>] ISynComponentInfo =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract TypeParams: (ISynTyparDecls) option
    abstract Constraints: (ISynTypeConstraint) list
    abstract SynType: (ISynType) option
    abstract XmlDoc: XmlDocumentation
    abstract PreferPostfix: bool
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan

and [<Interface>] ISynConst =
    inherit ISyntaxNode


and [<Interface>] ISynConstUnit =
    inherit ISynConst


and [<Interface>] ISynConstBool =
    inherit ISynConst
    abstract Item: bool

and [<Interface>] ISynConstSByte =
    inherit ISynConst
    abstract Item: sbyte

and [<Interface>] ISynConstByte =
    inherit ISynConst
    abstract Item: byte

and [<Interface>] ISynConstInt16 =
    inherit ISynConst
    abstract Item: int16

and [<Interface>] ISynConstUInt16 =
    inherit ISynConst
    abstract Item: uint16

and [<Interface>] ISynConstInt32 =
    inherit ISynConst
    abstract Item: int

and [<Interface>] ISynConstUInt32 =
    inherit ISynConst
    abstract Item: uint32

and [<Interface>] ISynConstInt64 =
    inherit ISynConst
    abstract Item: int64

and [<Interface>] ISynConstUInt64 =
    inherit ISynConst
    abstract Item: uint64

and [<Interface>] ISynConstIntPtr =
    inherit ISynConst
    abstract Item: int64

and [<Interface>] ISynConstUIntPtr =
    inherit ISynConst
    abstract Item: uint64

and [<Interface>] ISynConstSingle =
    inherit ISynConst
    abstract Item: float32

and [<Interface>] ISynConstDouble =
    inherit ISynConst
    abstract Item: float

and [<Interface>] ISynConstChar =
    inherit ISynConst
    abstract Item: char

and [<Interface>] ISynConstDecimal =
    inherit ISynConst
    abstract Item: decimal

and [<Interface>] ISynConstUserNum =
    inherit ISynConst
    abstract Value: string
    abstract Suffix: string

and [<Interface>] ISynConstString =
    inherit ISynConst
    abstract Text: string
    abstract SynStringKind: SynStringKind
    abstract Range: SourceSpan

and [<Interface>] ISynConstBytes =
    inherit ISynConst
    abstract Bytes: (byte) list
    abstract SynByteStringKind: SynByteStringKind
    abstract Range: SourceSpan

and [<Interface>] ISynConstUInt16s =
    inherit ISynConst
    abstract Item: (uint16) list

and [<Interface>] ISynConstMeasure =
    inherit ISynConst
    abstract Constant: ISynConst
    abstract ConstantRange: SourceSpan
    abstract SynMeasure: ISynMeasure
    abstract LessRange: SourceSpan
    abstract GreaterRange: SourceSpan

and [<Interface>] ISynConstSourceIdentifier =
    inherit ISynConst
    abstract Constant: string
    abstract Value: string
    abstract Range: SourceSpan

and [<Interface>] ISynEnumCase =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract Ident: SyntaxToken
    abstract ValueExpr: ISynExpr
    abstract XmlDoc: XmlDocumentation
    abstract Range: SourceSpan
    abstract BarRange: (SourceSpan) option
    abstract EqualsRange: SourceSpan

and [<Interface>] ISynExceptionDefn =
    inherit ISyntaxNode
    abstract ExnRepr: ISynExceptionDefnRepr
    abstract WithKeyword: (SourceSpan) option
    abstract Members: (ISynMemberDefn) list
    abstract Range: SourceSpan

and [<Interface>] ISynExceptionDefnRepr =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract CaseName: ISynUnionCase
    abstract LongId: ((SyntaxToken) list) option
    abstract XmlDoc: XmlDocumentation
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan
    abstract ExceptionKeyword: SourceSpan

and [<Interface>] ISynExceptionSig =
    inherit ISyntaxNode
    abstract ExnRepr: ISynExceptionDefnRepr
    abstract WithKeyword: (SourceSpan) option
    abstract Members: (ISynMemberSig) list
    abstract Range: SourceSpan

and [<Interface>] ISynExpr =
    inherit ISyntaxNode


and [<Interface>] ISynExprParen =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract LeftParenRange: SourceSpan
    abstract RightParenRange: (SourceSpan) option
    abstract Range: SourceSpan
    abstract NeedsParentheses: bool

and [<Interface>] ISynExprQuote =
    inherit ISynExpr
    abstract Operator: ISynExpr
    abstract IsRaw: bool
    abstract QuotedExpr: ISynExpr
    abstract IsFromQueryExpression: bool
    abstract Range: SourceSpan

and [<Interface>] ISynExprConst =
    inherit ISynExpr
    abstract Constant: ISynConst
    abstract Range: SourceSpan

and [<Interface>] ISynExprTyped =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract TargetType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynExprTuple =
    inherit ISynExpr
    abstract IsStruct: bool
    abstract Exprs: (ISynExpr) list
    abstract CommaRanges: (SourceSpan) list
    abstract Range: SourceSpan

and [<Interface>] ISynExprAnonRecd =
    inherit ISynExpr
    abstract IsStruct: bool
    abstract CopyInfo: ((ISynExpr * (SourceSpan * (SourcePosition) option))) option
    abstract RecordFields: (ISynExprAnonRecordFieldOrSpread) list
    abstract Range: SourceSpan
    abstract OpeningBraceRange: SourceSpan

and [<Interface>] ISynExprArrayOrList =
    inherit ISynExpr
    abstract IsArray: bool
    abstract Exprs: (ISynExpr) list
    abstract Range: SourceSpan

and [<Interface>] ISynExprRecord =
    inherit ISynExpr
    abstract BaseInfo: ((ISynType * ISynExpr * SourceSpan * ((SourceSpan * (SourcePosition) option)) option * SourceSpan)) option
    abstract CopyInfo: ((ISynExpr * (SourceSpan * (SourcePosition) option))) option
    abstract RecordFields: (ISynExprRecordFieldOrSpread) list
    abstract Range: SourceSpan

and [<Interface>] ISynExprNew =
    inherit ISynExpr
    abstract IsProtected: bool
    abstract TargetType: ISynType
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprObjExpr =
    inherit ISynExpr
    abstract ObjType: ISynType
    abstract ArgOptions: ((ISynExpr * (SyntaxToken) option)) option
    abstract WithKeyword: (SourceSpan) option
    abstract Bindings: (ISynBinding) list
    abstract Members: (ISynMemberDefn) list
    abstract ExtraImpls: (ISynInterfaceImpl) list
    abstract NewExprRange: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynExprWhile =
    inherit ISynExpr
    abstract WhileExpr: ISynExpr
    abstract DoExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprFor =
    inherit ISynExpr
    abstract Ident: SyntaxToken
    abstract EqualsRange: (SourceSpan) option
    abstract IdentBody: ISynExpr
    abstract Direction: bool
    abstract ToBody: ISynExpr
    abstract DoBody: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprForEach =
    inherit ISynExpr
    abstract IsFromSource: bool
    abstract Pat: ISynPat
    abstract EnumExpr: ISynExpr
    abstract BodyExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprArrayOrListComputed =
    inherit ISynExpr
    abstract IsArray: bool
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprIndexRange =
    inherit ISynExpr
    abstract Expr1: (ISynExpr) option
    abstract Opm: SourceSpan
    abstract Expr2: (ISynExpr) option
    abstract Range1: SourceSpan
    abstract Range2: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynExprIndexFromEnd =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprComputationExpr =
    inherit ISynExpr
    abstract HasSeqBuilder: bool
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprLambda =
    inherit ISynExpr
    abstract FromMethod: bool
    abstract InLambdaSeq: bool
    abstract Args: ISynSimplePats
    abstract Body: ISynExpr
    abstract Range: SourceSpan
    abstract ArrowRange: (SourceSpan) option

and [<Interface>] ISynExprMatchLambda =
    inherit ISynExpr
    abstract IsExnMatch: bool
    abstract KeywordRange: SourceSpan
    abstract MatchClauses: (ISynMatchClause) list
    abstract Range: SourceSpan

and [<Interface>] ISynExprMatch =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Clauses: (ISynMatchClause) list
    abstract Range: SourceSpan
    abstract MatchKeyword: SourceSpan
    abstract WithKeyword: SourceSpan

and [<Interface>] ISynExprDo =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprAssert =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprApp =
    inherit ISynExpr
    abstract Flag: ExprAtomicFlag
    abstract IsInfix: bool
    abstract FuncExpr: ISynExpr
    abstract ArgExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprTypeApp =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract LessRange: SourceSpan
    abstract TypeArgs: (ISynType) list
    abstract CommaRanges: (SourceSpan) list
    abstract GreaterRange: (SourceSpan) option
    abstract TypeArgsRange: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynExprTryWith =
    inherit ISynExpr
    abstract TryExpr: ISynExpr
    abstract WithCases: (ISynMatchClause) list
    abstract Range: SourceSpan
    abstract TryKeyword: SourceSpan
    abstract TryToWithRange: SourceSpan
    abstract WithKeyword: SourceSpan
    abstract WithToEndRange: SourceSpan

and [<Interface>] ISynExprTryFinally =
    inherit ISynExpr
    abstract TryExpr: ISynExpr
    abstract FinallyExpr: ISynExpr
    abstract Range: SourceSpan
    abstract TryKeyword: SourceSpan
    abstract FinallyKeyword: SourceSpan

and [<Interface>] ISynExprLazy =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprSequential =
    inherit ISynExpr
    abstract IsTrueSeq: bool
    abstract Expr1: ISynExpr
    abstract Expr2: ISynExpr
    abstract Range: SourceSpan
    abstract SeparatorRange: (SourceSpan) option

and [<Interface>] ISynExprIfThenElse =
    inherit ISynExpr
    abstract IfExpr: ISynExpr
    abstract ThenExpr: ISynExpr
    abstract ElseExpr: (ISynExpr) option
    abstract IsFromErrorRecovery: bool
    abstract Range: SourceSpan
    abstract IfKeyword: SourceSpan
    abstract IsElif: bool
    abstract ThenKeyword: SourceSpan
    abstract ElseKeyword: (SourceSpan) option
    abstract IfToThenRange: SourceSpan

and [<Interface>] ISynExprTypar =
    inherit ISynExpr
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynExprIdent =
    inherit ISynExpr
    abstract Ident: SyntaxToken

and [<Interface>] ISynExprLongIdent =
    inherit ISynExpr
    abstract IsOptional: bool
    abstract LongDotId: SyntaxLongIdentifier
    abstract Range: SourceSpan

and [<Interface>] ISynExprLongIdentSet =
    inherit ISynExpr
    abstract LongDotId: SyntaxLongIdentifier
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprDotGet =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract RangeOfDot: SourceSpan
    abstract LongDotId: SyntaxLongIdentifier
    abstract Range: SourceSpan

and [<Interface>] ISynExprDotLambda =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan
    abstract UnderscoreRange: SourceSpan
    abstract DotRange: SourceSpan

and [<Interface>] ISynExprDotSet =
    inherit ISynExpr
    abstract TargetExpr: ISynExpr
    abstract LongDotId: SyntaxLongIdentifier
    abstract RhsExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprSet =
    inherit ISynExpr
    abstract TargetExpr: ISynExpr
    abstract RhsExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprDotIndexedGet =
    inherit ISynExpr
    abstract ObjectExpr: ISynExpr
    abstract IndexArgs: ISynExpr
    abstract DotRange: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynExprDotIndexedSet =
    inherit ISynExpr
    abstract ObjectExpr: ISynExpr
    abstract IndexArgs: ISynExpr
    abstract ValueExpr: ISynExpr
    abstract LeftOfSetRange: SourceSpan
    abstract DotRange: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynExprNamedIndexedPropertySet =
    inherit ISynExpr
    abstract LongDotId: SyntaxLongIdentifier
    abstract Expr1: ISynExpr
    abstract Expr2: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprDotNamedIndexedPropertySet =
    inherit ISynExpr
    abstract TargetExpr: ISynExpr
    abstract LongDotId: SyntaxLongIdentifier
    abstract ArgExpr: ISynExpr
    abstract RhsExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprTypeTest =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract TargetType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynExprUpcast =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract TargetType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynExprDowncast =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract TargetType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynExprInferredUpcast =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprInferredDowncast =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprNull =
    inherit ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprAddressOf =
    inherit ISynExpr
    abstract IsByref: bool
    abstract Expr: ISynExpr
    abstract OpRange: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynExprTraitCall =
    inherit ISynExpr
    abstract SupportTys: ISynType
    abstract TraitSig: ISynMemberSig
    abstract ArgExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprJoinIn =
    inherit ISynExpr
    abstract LhsExpr: ISynExpr
    abstract LhsRange: SourceSpan
    abstract RhsExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprImplicitZero =
    inherit ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprSequentialOrImplicitYield =
    inherit ISynExpr
    abstract Expr1: ISynExpr
    abstract Expr2: ISynExpr
    abstract IfNotStmt: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprYieldOrReturn =
    inherit ISynExpr
    abstract Flags: (bool * bool)
    abstract Expr: ISynExpr
    abstract Range: SourceSpan
    abstract YieldOrReturnKeyword: SourceSpan

and [<Interface>] ISynExprYieldOrReturnFrom =
    inherit ISynExpr
    abstract Flags: (bool * bool)
    abstract Expr: ISynExpr
    abstract Range: SourceSpan
    abstract YieldOrReturnFromKeyword: SourceSpan

and [<Interface>] ISynExprLetOrUse =
    inherit ISynExpr
    abstract Item: ISynLetOrUse

and [<Interface>] ISynExprMatchBang =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Clauses: (ISynMatchClause) list
    abstract Range: SourceSpan
    abstract MatchBangKeyword: SourceSpan
    abstract WithKeyword: SourceSpan

and [<Interface>] ISynExprDoBang =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan
    abstract DoBangKeyword: SourceSpan

and [<Interface>] ISynExprWhileBang =
    inherit ISynExpr
    abstract WhileExpr: ISynExpr
    abstract DoExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprLibraryOnlyILAssembly =
    inherit ISynExpr
    abstract TypeArgs: (ISynType) list
    abstract Args: (ISynExpr) list
    abstract RetTy: (ISynType) list
    abstract Range: SourceSpan

and [<Interface>] ISynExprLibraryOnlyStaticOptimization =
    inherit ISynExpr
    abstract Constraints: (ISynStaticOptimizationConstraint) list
    abstract Expr: ISynExpr
    abstract OptimizedExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprLibraryOnlyUnionCaseFieldGet =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract LongId: (SyntaxToken) list
    abstract FieldNum: int
    abstract Range: SourceSpan

and [<Interface>] ISynExprLibraryOnlyUnionCaseFieldSet =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract LongId: (SyntaxToken) list
    abstract FieldNum: int
    abstract RhsExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprArbitraryAfterError =
    inherit ISynExpr
    abstract DebugStr: string
    abstract Range: SourceSpan

and [<Interface>] ISynExprFromParseError =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprDiscardAfterMissingQualificationAfterDot =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract DotRange: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynExprFixed =
    inherit ISynExpr
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprInterpolatedString =
    inherit ISynExpr
    abstract Contents: (ISynInterpolatedStringPart) list
    abstract SynStringKind: SynStringKind
    abstract Range: SourceSpan

and [<Interface>] ISynExprDynamic =
    inherit ISynExpr
    abstract FuncExpr: ISynExpr
    abstract Qmark: SourceSpan
    abstract ArgExpr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprAnonRecordField =
    inherit ISyntaxNode
    abstract FieldName: SyntaxLongIdentifier
    abstract EqualsRange: (SourceSpan) option
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynExprAnonRecordFieldOrSpread =
    inherit ISyntaxNode


and [<Interface>] ISynExprAnonRecordFieldOrSpreadField =
    inherit ISynExprAnonRecordFieldOrSpread
    abstract Field: ISynExprAnonRecordField
    abstract BlockSeparator: ((SourceSpan * (SourcePosition) option)) option

and [<Interface>] ISynExprAnonRecordFieldOrSpreadSpread =
    inherit ISynExprAnonRecordFieldOrSpread
    abstract Spread: ISynExprSpread
    abstract BlockSeparator: ((SourceSpan * (SourcePosition) option)) option

and [<Interface>] ISynExprRecordField =
    inherit ISyntaxNode
    abstract FieldName: (SyntaxLongIdentifier * bool)
    abstract EqualsRange: (SourceSpan) option
    abstract Expr: (ISynExpr) option
    abstract Range: SourceSpan

and [<Interface>] ISynExprRecordFieldOrSpread =
    inherit ISyntaxNode


and [<Interface>] ISynExprRecordFieldOrSpreadField =
    inherit ISynExprRecordFieldOrSpread
    abstract Field: ISynExprRecordField
    abstract BlockSeparator: ((SourceSpan * (SourcePosition) option)) option

and [<Interface>] ISynExprRecordFieldOrSpreadSpread =
    inherit ISynExprRecordFieldOrSpread
    abstract Spread: ISynExprSpread
    abstract BlockSeparator: ((SourceSpan * (SourcePosition) option)) option

and [<Interface>] ISynExprSpread =
    inherit ISyntaxNode
    abstract SpreadRange: SourceSpan
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynField =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract IsStatic: bool
    abstract IdOpt: (SyntaxToken) option
    abstract FieldType: ISynType
    abstract IsMutable: bool
    abstract XmlDoc: XmlDocumentation
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan
    abstract LeadingKeyword: (ISynLeadingKeyword) option
    abstract MutableKeyword: (SourceSpan) option

and [<Interface>] ISynFieldOrSpread =
    inherit ISyntaxNode


and [<Interface>] ISynFieldOrSpreadField =
    inherit ISynFieldOrSpread
    abstract Field: ISynField

and [<Interface>] ISynFieldOrSpreadSpread =
    inherit ISynFieldOrSpread
    abstract Spread: ISynTypeSpread

and [<Interface>] ISynInterfaceImpl =
    inherit ISyntaxNode
    abstract InterfaceTy: ISynType
    abstract WithKeyword: (SourceSpan) option
    abstract Bindings: (ISynBinding) list
    abstract Members: (ISynMemberDefn) list
    abstract Range: SourceSpan

and [<Interface>] ISynInterpolatedStringPart =
    inherit ISyntaxNode


and [<Interface>] ISynInterpolatedStringPartString =
    inherit ISynInterpolatedStringPart
    abstract Value: string
    abstract Range: SourceSpan

and [<Interface>] ISynInterpolatedStringPartFillExpr =
    inherit ISynInterpolatedStringPart
    abstract FillExpr: ISynExpr
    abstract Formatting: ISynInterpolationFormatting

and [<Interface>] ISynInterpolationFormatting =
    inherit ISyntaxNode


and [<Interface>] ISynInterpolationFormattingDotNet =
    inherit ISynInterpolationFormatting
    abstract Alignment: (ISynExpr) option
    abstract Format: (SyntaxToken) option

and [<Interface>] ISynInterpolationFormattingPrintf =
    inherit ISynInterpolationFormatting
    abstract Specifier: string
    abstract Range: SourceSpan

and [<Interface>] ISynLetOrUse =
    inherit ISyntaxNode
    abstract IsRecursive: bool
    abstract Bindings: (ISynBinding) list
    abstract Body: ISynExpr
    abstract Range: SourceSpan
    abstract IsFromSource: bool
    abstract InKeyword: (SourceSpan) option

and [<Interface>] ISynMatchClause =
    inherit ISyntaxNode
    abstract Pat: ISynPat
    abstract WhenExpr: (ISynExpr) option
    abstract ResultExpr: ISynExpr
    abstract Range: SourceSpan
    abstract ArrowRange: (SourceSpan) option
    abstract BarRange: (SourceSpan) option
    abstract WhenKeyword: (SourceSpan) option

and [<Interface>] ISynMeasure =
    inherit ISyntaxNode


and [<Interface>] ISynMeasureNamed =
    inherit ISynMeasure
    abstract LongId: (SyntaxToken) list
    abstract Range: SourceSpan

and [<Interface>] ISynMeasureProduct =
    inherit ISynMeasure
    abstract Measure1: ISynMeasure
    abstract MAsterisk: SourceSpan
    abstract Measure2: ISynMeasure
    abstract Range: SourceSpan

and [<Interface>] ISynMeasureSeq =
    inherit ISynMeasure
    abstract Measures: (ISynMeasure) list
    abstract Range: SourceSpan

and [<Interface>] ISynMeasureDivide =
    inherit ISynMeasure
    abstract Measure1: (ISynMeasure) option
    abstract MSlash: SourceSpan
    abstract Measure2: ISynMeasure
    abstract Range: SourceSpan

and [<Interface>] ISynMeasurePower =
    inherit ISynMeasure
    abstract Measure: ISynMeasure
    abstract CaretRange: SourceSpan
    abstract Power: ISynRationalConst
    abstract Range: SourceSpan

and [<Interface>] ISynMeasureOne =
    inherit ISynMeasure
    abstract Range: SourceSpan

and [<Interface>] ISynMeasureAnon =
    inherit ISynMeasure
    abstract Range: SourceSpan

and [<Interface>] ISynMeasureVar =
    inherit ISynMeasure
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynMeasureParen =
    inherit ISynMeasure
    abstract Measure: ISynMeasure
    abstract Range: SourceSpan

and [<Interface>] ISynMemberDefn =
    inherit ISyntaxNode


and [<Interface>] ISynMemberDefnOpen =
    inherit ISynMemberDefn
    abstract Target: ISynOpenDeclTarget
    abstract Range: SourceSpan

and [<Interface>] ISynMemberDefnMember =
    inherit ISynMemberDefn
    abstract MemberDefn: ISynBinding
    abstract Range: SourceSpan

and [<Interface>] ISynMemberDefnGetSetMember =
    inherit ISynMemberDefn
    abstract MemberDefnForGet: (ISynBinding) option
    abstract MemberDefnForSet: (ISynBinding) option
    abstract Range: SourceSpan
    abstract InlineKeyword: (SourceSpan) option
    abstract WithKeyword: SourceSpan
    abstract GetKeyword: (SourceSpan) option
    abstract AndKeyword: (SourceSpan) option
    abstract SetKeyword: (SourceSpan) option

and [<Interface>] ISynMemberDefnImplicitCtor =
    inherit ISynMemberDefn
    abstract Accessibility: (SyntaxAccess) option
    abstract Attributes: (ISynAttributeList) list
    abstract CtorArgs: ISynPat
    abstract SelfIdentifier: (SyntaxToken) option
    abstract XmlDoc: XmlDocumentation
    abstract Range: SourceSpan
    abstract AsKeyword: (SourceSpan) option

and [<Interface>] ISynMemberDefnImplicitInherit =
    inherit ISynMemberDefn
    abstract InheritType: ISynType
    abstract InheritArgs: ISynExpr
    abstract InheritAlias: (SyntaxToken) option
    abstract Range: SourceSpan
    abstract InheritKeyword: SourceSpan

and [<Interface>] ISynMemberDefnLetBindings =
    inherit ISynMemberDefn
    abstract Bindings: (ISynBinding) list
    abstract IsStatic: bool
    abstract IsRecursive: bool
    abstract Range: SourceSpan
    abstract InKeyword: (SourceSpan) option

and [<Interface>] ISynMemberDefnAbstractSlot =
    inherit ISynMemberDefn
    abstract SlotSig: ISynValSig
    abstract Flags: ISynMemberFlags
    abstract Range: SourceSpan
    abstract GetSetKeywords: (IGetSetKeywords) option

and [<Interface>] ISynMemberDefnInterface =
    inherit ISynMemberDefn
    abstract InterfaceType: ISynType
    abstract WithKeyword: (SourceSpan) option
    abstract Members: ((ISynMemberDefn) list) option
    abstract Range: SourceSpan

and [<Interface>] ISynMemberDefnInherit =
    inherit ISynMemberDefn
    abstract BaseType: (ISynType) option
    abstract AsIdent: (SyntaxToken) option
    abstract Range: SourceSpan
    abstract InheritKeyword: SourceSpan

and [<Interface>] ISynMemberDefnValField =
    inherit ISynMemberDefn
    abstract FieldInfo: ISynField
    abstract Range: SourceSpan

and [<Interface>] ISynMemberDefnNestedType =
    inherit ISynMemberDefn
    abstract TypeDefn: ISynTypeDefn
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan

and [<Interface>] ISynMemberDefnAutoProperty =
    inherit ISynMemberDefn
    abstract Attributes: (ISynAttributeList) list
    abstract IsStatic: bool
    abstract Ident: SyntaxToken
    abstract TypeOpt: (ISynType) option
    abstract PropKind: SynMemberKind
    abstract MemberFlags: ISynMemberFlags
    abstract MemberFlagsForSet: ISynMemberFlags
    abstract XmlDoc: XmlDocumentation
    abstract Accessibility: ISynValSigAccess
    abstract SynExpr: ISynExpr
    abstract Range: SourceSpan
    abstract LeadingKeyword: ISynLeadingKeyword
    abstract WithKeyword: (SourceSpan) option
    abstract EqualsRange: (SourceSpan) option
    abstract GetSetKeywords: (IGetSetKeywords) option

and [<Interface>] ISynMemberFlags =
    inherit ISyntaxNode
    abstract IsInstance: bool
    abstract IsDispatchSlot: bool
    abstract IsOverrideOrExplicitImpl: bool
    abstract IsFinal: bool
    abstract GetterOrSetterIsCompilerGenerated: bool
    abstract MemberKind: SynMemberKind

and [<Interface>] ISynMemberSig =
    inherit ISyntaxNode


and [<Interface>] ISynMemberSigMember =
    inherit ISynMemberSig
    abstract MemberSig: ISynValSig
    abstract Flags: ISynMemberFlags
    abstract Range: SourceSpan
    abstract GetSetKeywords: (IGetSetKeywords) option

and [<Interface>] ISynMemberSigInterface =
    inherit ISynMemberSig
    abstract InterfaceType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynMemberSigInherit =
    inherit ISynMemberSig
    abstract InheritedType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynMemberSigValField =
    inherit ISynMemberSig
    abstract Field: ISynField
    abstract Range: SourceSpan

and [<Interface>] ISynMemberSigNestedType =
    inherit ISynMemberSig
    abstract NestedType: ISynTypeDefnSig
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDecl =
    inherit ISyntaxNode


and [<Interface>] ISynModuleDeclModuleAbbrev =
    inherit ISynModuleDecl
    abstract Ident: SyntaxToken
    abstract LongId: (SyntaxToken) list
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDeclNestedModule =
    inherit ISynModuleDecl
    abstract ModuleInfo: ISynComponentInfo
    abstract IsRecursive: bool
    abstract Decls: (ISynModuleDecl) list
    abstract IsContinuing: bool
    abstract Range: SourceSpan
    abstract ModuleKeyword: (SourceSpan) option
    abstract EqualsRange: (SourceSpan) option

and [<Interface>] ISynModuleDeclLet =
    inherit ISynModuleDecl
    abstract IsRecursive: bool
    abstract Bindings: (ISynBinding) list
    abstract Range: SourceSpan
    abstract InKeyword: (SourceSpan) option

and [<Interface>] ISynModuleDeclExpr =
    inherit ISynModuleDecl
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDeclTypes =
    inherit ISynModuleDecl
    abstract TypeDefns: (ISynTypeDefn) list
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDeclException =
    inherit ISynModuleDecl
    abstract ExnDefn: ISynExceptionDefn
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDeclOpen =
    inherit ISynModuleDecl
    abstract Target: ISynOpenDeclTarget
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDeclAttributes =
    inherit ISynModuleDecl
    abstract Attributes: (ISynAttributeList) list
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDeclHashDirective =
    inherit ISynModuleDecl
    abstract HashDirective: IParsedHashDirective
    abstract Range: SourceSpan

and [<Interface>] ISynModuleDeclNamespaceFragment =
    inherit ISynModuleDecl
    abstract Fragment: ISynModuleOrNamespace

and [<Interface>] ISynModuleOrNamespace =
    inherit ISyntaxNode
    abstract LongId: (SyntaxToken) list
    abstract IsRecursive: bool
    abstract Kind: SynModuleOrNamespaceKind
    abstract Decls: (ISynModuleDecl) list
    abstract XmlDoc: XmlDocumentation
    abstract Attribs: (ISynAttributeList) list
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan
    abstract LeadingKeyword: ISynModuleOrNamespaceLeadingKeyword

and [<Interface>] ISynModuleOrNamespaceSig =
    inherit ISyntaxNode
    abstract LongId: (SyntaxToken) list
    abstract IsRecursive: bool
    abstract Kind: SynModuleOrNamespaceKind
    abstract Decls: (ISynModuleSigDecl) list
    abstract XmlDoc: XmlDocumentation
    abstract Attribs: (ISynAttributeList) list
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan
    abstract LeadingKeyword: ISynModuleOrNamespaceLeadingKeyword

and [<Interface>] ISynModuleSigDecl =
    inherit ISyntaxNode


and [<Interface>] ISynModuleSigDeclModuleAbbrev =
    inherit ISynModuleSigDecl
    abstract Ident: SyntaxToken
    abstract LongId: (SyntaxToken) list
    abstract Range: SourceSpan

and [<Interface>] ISynModuleSigDeclNestedModule =
    inherit ISynModuleSigDecl
    abstract ModuleInfo: ISynComponentInfo
    abstract IsRecursive: bool
    abstract ModuleDecls: (ISynModuleSigDecl) list
    abstract Range: SourceSpan
    abstract ModuleKeyword: (SourceSpan) option
    abstract EqualsRange: (SourceSpan) option

and [<Interface>] ISynModuleSigDeclVal =
    inherit ISynModuleSigDecl
    abstract ValSig: ISynValSig
    abstract Range: SourceSpan

and [<Interface>] ISynModuleSigDeclTypes =
    inherit ISynModuleSigDecl
    abstract Types: (ISynTypeDefnSig) list
    abstract Range: SourceSpan

and [<Interface>] ISynModuleSigDeclException =
    inherit ISynModuleSigDecl
    abstract ExnSig: ISynExceptionSig
    abstract Range: SourceSpan

and [<Interface>] ISynModuleSigDeclOpen =
    inherit ISynModuleSigDecl
    abstract Target: ISynOpenDeclTarget
    abstract Range: SourceSpan

and [<Interface>] ISynModuleSigDeclHashDirective =
    inherit ISynModuleSigDecl
    abstract HashDirective: IParsedHashDirective
    abstract Range: SourceSpan

and [<Interface>] ISynModuleSigDeclNamespaceFragment =
    inherit ISynModuleSigDecl
    abstract Item: ISynModuleOrNamespaceSig

and [<Interface>] ISynOpenDeclTarget =
    inherit ISyntaxNode


and [<Interface>] ISynOpenDeclTargetModuleOrNamespace =
    inherit ISynOpenDeclTarget
    abstract LongId: SyntaxLongIdentifier
    abstract Range: SourceSpan

and [<Interface>] ISynOpenDeclTargetType =
    inherit ISynOpenDeclTarget
    abstract TypeName: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynPat =
    inherit ISyntaxNode


and [<Interface>] ISynPatConst =
    inherit ISynPat
    abstract Constant: ISynConst
    abstract Range: SourceSpan

and [<Interface>] ISynPatWild =
    inherit ISynPat
    abstract Range: SourceSpan

and [<Interface>] ISynPatNamed =
    inherit ISynPat
    abstract Ident: SyntaxToken
    abstract IsThisVal: bool
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan

and [<Interface>] ISynPatTyped =
    inherit ISynPat
    abstract Pat: ISynPat
    abstract TargetType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynPatAttrib =
    inherit ISynPat
    abstract Pat: ISynPat
    abstract Attributes: (ISynAttributeList) list
    abstract Range: SourceSpan

and [<Interface>] ISynPatOr =
    inherit ISynPat
    abstract LhsPat: ISynPat
    abstract RhsPat: ISynPat
    abstract Range: SourceSpan
    abstract BarRange: SourceSpan

and [<Interface>] ISynPatListCons =
    inherit ISynPat
    abstract LhsPat: ISynPat
    abstract RhsPat: ISynPat
    abstract Range: SourceSpan
    abstract ColonColonRange: SourceSpan

and [<Interface>] ISynPatAnds =
    inherit ISynPat
    abstract Pats: (ISynPat) list
    abstract Range: SourceSpan

and [<Interface>] ISynPatAs =
    inherit ISynPat
    abstract LhsPat: ISynPat
    abstract RhsPat: ISynPat
    abstract Range: SourceSpan

and [<Interface>] ISynPatLongIdent =
    inherit ISynPat
    abstract LongDotId: SyntaxLongIdentifier
    abstract ExtraId: (SyntaxToken) option
    abstract TyparDecls: (ISynValTyparDecls) option
    abstract ArgPats: ISynArgPats
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan

and [<Interface>] ISynPatTuple =
    inherit ISynPat
    abstract IsStruct: bool
    abstract ElementPats: (ISynPat) list
    abstract CommaRanges: (SourceSpan) list
    abstract Range: SourceSpan

and [<Interface>] ISynPatParen =
    inherit ISynPat
    abstract Pat: ISynPat
    abstract Range: SourceSpan
    abstract NeedsParentheses: bool

and [<Interface>] ISynPatArrayOrList =
    inherit ISynPat
    abstract IsArray: bool
    abstract ElementPats: (ISynPat) list
    abstract Range: SourceSpan

and [<Interface>] ISynPatRecord =
    inherit ISynPat
    abstract FieldPats: (INamePatPairField) list
    abstract Range: SourceSpan

and [<Interface>] ISynPatNull =
    inherit ISynPat
    abstract Range: SourceSpan

and [<Interface>] ISynPatOptionalVal =
    inherit ISynPat
    abstract Ident: SyntaxToken
    abstract Range: SourceSpan

and [<Interface>] ISynPatIsInst =
    inherit ISynPat
    abstract Pat: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynPatQuoteExpr =
    inherit ISynPat
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynPatInstanceMember =
    inherit ISynPat
    abstract ThisId: SyntaxToken
    abstract MemberId: SyntaxToken
    abstract ToolingId: (SyntaxToken) option
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan

and [<Interface>] ISynPatFromParseError =
    inherit ISynPat
    abstract Pat: ISynPat
    abstract Range: SourceSpan

and [<Interface>] ISynRationalConst =
    inherit ISyntaxNode


and [<Interface>] ISynRationalConstInteger =
    inherit ISynRationalConst
    abstract Value: int
    abstract Range: SourceSpan

and [<Interface>] ISynRationalConstRational =
    inherit ISynRationalConst
    abstract Numerator: int
    abstract NumeratorRange: SourceSpan
    abstract DivRange: SourceSpan
    abstract Denominator: int
    abstract DenominatorRange: SourceSpan
    abstract Range: SourceSpan

and [<Interface>] ISynRationalConstNegate =
    inherit ISynRationalConst
    abstract RationalConst: ISynRationalConst
    abstract Range: SourceSpan

and [<Interface>] ISynRationalConstParen =
    inherit ISynRationalConst
    abstract RationalConst: ISynRationalConst
    abstract Range: SourceSpan

and [<Interface>] ISynSimplePat =
    inherit ISyntaxNode


and [<Interface>] ISynSimplePatId =
    inherit ISynSimplePat
    abstract Ident: SyntaxToken
    abstract IsCompilerGenerated: bool
    abstract IsThisVal: bool
    abstract IsOptional: bool
    abstract Range: SourceSpan

and [<Interface>] ISynSimplePatTyped =
    inherit ISynSimplePat
    abstract Pat: ISynSimplePat
    abstract TargetType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynSimplePatAttrib =
    inherit ISynSimplePat
    abstract Pat: ISynSimplePat
    abstract Attributes: (ISynAttributeList) list
    abstract Range: SourceSpan

and [<Interface>] ISynSimplePats =
    inherit ISyntaxNode
    abstract Pats: (ISynSimplePat) list
    abstract CommaRanges: (SourceSpan) list
    abstract Range: SourceSpan

and [<Interface>] ISynStaticOptimizationConstraint =
    inherit ISyntaxNode


and [<Interface>] ISynStaticOptimizationConstraintWhenTyparTyconEqualsTycon =
    inherit ISynStaticOptimizationConstraint
    abstract Typar: ISynTypar
    abstract RhsType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynStaticOptimizationConstraintWhenTyparIsStruct =
    inherit ISynStaticOptimizationConstraint
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTupleTypeSegment =
    inherit ISyntaxNode


and [<Interface>] ISynTupleTypeSegmentType =
    inherit ISynTupleTypeSegment
    abstract TypeName: ISynType

and [<Interface>] ISynTupleTypeSegmentStar =
    inherit ISynTupleTypeSegment
    abstract Range: SourceSpan

and [<Interface>] ISynTupleTypeSegmentSlash =
    inherit ISynTupleTypeSegment
    abstract Range: SourceSpan

and [<Interface>] ISynTypar =
    inherit ISyntaxNode
    abstract Ident: SyntaxToken
    abstract StaticReq: TyparStaticReq
    abstract IsCompGen: bool

and [<Interface>] ISynTyparDecl =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract Typar: ISynTypar
    abstract IntersectionConstraints: (ISynType) list
    abstract AmpersandRanges: (SourceSpan) list

and [<Interface>] ISynTyparDecls =
    inherit ISyntaxNode


and [<Interface>] ISynTyparDeclsPostfixList =
    inherit ISynTyparDecls
    abstract Decls: (ISynTyparDecl) list
    abstract Constraints: (ISynTypeConstraint) list
    abstract Range: SourceSpan

and [<Interface>] ISynTyparDeclsPrefixList =
    inherit ISynTyparDecls
    abstract Decls: (ISynTyparDecl) list
    abstract Range: SourceSpan

and [<Interface>] ISynTyparDeclsSinglePrefix =
    inherit ISynTyparDecls
    abstract Decl: ISynTyparDecl
    abstract Range: SourceSpan

and [<Interface>] ISynType =
    inherit ISyntaxNode


and [<Interface>] ISynTypeLongIdent =
    inherit ISynType
    abstract LongDotId: SyntaxLongIdentifier

and [<Interface>] ISynTypeApp =
    inherit ISynType
    abstract TypeName: ISynType
    abstract LessRange: (SourceSpan) option
    abstract TypeArgs: (ISynType) list
    abstract CommaRanges: (SourceSpan) list
    abstract GreaterRange: (SourceSpan) option
    abstract IsPostfix: bool
    abstract Range: SourceSpan

and [<Interface>] ISynTypeLongIdentApp =
    inherit ISynType
    abstract TypeName: ISynType
    abstract LongDotId: SyntaxLongIdentifier
    abstract LessRange: (SourceSpan) option
    abstract TypeArgs: (ISynType) list
    abstract CommaRanges: (SourceSpan) list
    abstract GreaterRange: (SourceSpan) option
    abstract Range: SourceSpan

and [<Interface>] ISynTypeTuple =
    inherit ISynType
    abstract IsStruct: bool
    abstract Path: (ISynTupleTypeSegment) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeAnonRecd =
    inherit ISynType
    abstract IsStruct: bool
    abstract Fields: ((SyntaxToken * ISynType)) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeArray =
    inherit ISynType
    abstract Rank: int
    abstract ElementType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeFun =
    inherit ISynType
    abstract ArgType: ISynType
    abstract ReturnType: ISynType
    abstract Range: SourceSpan
    abstract ArrowRange: SourceSpan

and [<Interface>] ISynTypeVar =
    inherit ISynType
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTypeAnon =
    inherit ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeWithGlobalConstraints =
    inherit ISynType
    abstract TypeName: ISynType
    abstract Constraints: (ISynTypeConstraint) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeHashConstraint =
    inherit ISynType
    abstract InnerType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeMeasurePower =
    inherit ISynType
    abstract BaseMeasure: ISynType
    abstract Exponent: ISynRationalConst
    abstract Range: SourceSpan

and [<Interface>] ISynTypeStaticConstant =
    inherit ISynType
    abstract Constant: ISynConst
    abstract Range: SourceSpan

and [<Interface>] ISynTypeStaticConstantNull =
    inherit ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeStaticConstantExpr =
    inherit ISynType
    abstract Expr: ISynExpr
    abstract Range: SourceSpan

and [<Interface>] ISynTypeStaticConstantNamed =
    inherit ISynType
    abstract Ident: ISynType
    abstract Value: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeWithNull =
    inherit ISynType
    abstract InnerType: ISynType
    abstract Ambivalent: bool
    abstract Range: SourceSpan
    abstract BarRange: SourceSpan

and [<Interface>] ISynTypeParen =
    inherit ISynType
    abstract InnerType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeSignatureParameter =
    inherit ISynType
    abstract Attributes: (ISynAttributeList) list
    abstract Optional: bool
    abstract Id: (SyntaxToken) option
    abstract UsedType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeOr =
    inherit ISynType
    abstract LhsType: ISynType
    abstract RhsType: ISynType
    abstract Range: SourceSpan
    abstract OrKeyword: SourceSpan

and [<Interface>] ISynTypeFromParseError =
    inherit ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeIntersection =
    inherit ISynType
    abstract Typar: (ISynTypar) option
    abstract Types: (ISynType) list
    abstract Range: SourceSpan
    abstract AmpersandRanges: (SourceSpan) list

and [<Interface>] ISynTypeConstraint =
    inherit ISyntaxNode


and [<Interface>] ISynTypeConstraintWhereTyparIsValueType =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparIsReferenceType =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparIsUnmanaged =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparSupportsNull =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparNotSupportsNull =
    inherit ISynTypeConstraint
    abstract GenericName: ISynTypar
    abstract Range: SourceSpan
    abstract ColonRange: SourceSpan
    abstract NotRange: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparIsComparable =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparIsEquatable =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparDefaultsToType =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract TypeName: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparSubtypeOfType =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract TypeName: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparSupportsMember =
    inherit ISynTypeConstraint
    abstract Typars: ISynType
    abstract MemberSig: ISynMemberSig
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparIsEnum =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract TypeArgs: (ISynType) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereTyparIsDelegate =
    inherit ISynTypeConstraint
    abstract Typar: ISynTypar
    abstract TypeArgs: (ISynType) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeConstraintWhereSelfConstrained =
    inherit ISynTypeConstraint
    abstract SelfConstraint: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefn =
    inherit ISyntaxNode
    abstract TypeInfo: ISynComponentInfo
    abstract TypeRepr: ISynTypeDefnRepr
    abstract Members: (ISynMemberDefn) list
    abstract ImplicitConstructor: (ISynMemberDefn) option
    abstract Range: SourceSpan
    abstract LeadingKeyword: ISynTypeDefnLeadingKeyword
    abstract EqualsRange: (SourceSpan) option
    abstract WithKeyword: (SourceSpan) option

and [<Interface>] ISynTypeDefnKind =
    inherit ISyntaxNode


and [<Interface>] ISynTypeDefnKindUnspecified =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindClass =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindInterface =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindStruct =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindRecord =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindUnion =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindAbbrev =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindOpaque =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindAugmentation =
    inherit ISynTypeDefnKind
    abstract WithKeyword: SourceSpan

and [<Interface>] ISynTypeDefnKindIL =
    inherit ISynTypeDefnKind


and [<Interface>] ISynTypeDefnKindDelegate =
    inherit ISynTypeDefnKind
    abstract Signature: ISynType
    abstract SignatureInfo: ISynValInfo

and [<Interface>] ISynTypeDefnRepr =
    inherit ISyntaxNode


and [<Interface>] ISynTypeDefnReprObjectModel =
    inherit ISynTypeDefnRepr
    abstract Kind: ISynTypeDefnKind
    abstract Members: (ISynMemberDefn) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnReprSimple =
    inherit ISynTypeDefnRepr
    abstract SimpleRepr: ISynTypeDefnSimpleRepr
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnReprException =
    inherit ISynTypeDefnRepr
    abstract ExnRepr: ISynExceptionDefnRepr

and [<Interface>] ISynTypeDefnSig =
    inherit ISyntaxNode
    abstract TypeInfo: ISynComponentInfo
    abstract TypeRepr: ISynTypeDefnSigRepr
    abstract Members: (ISynMemberSig) list
    abstract Range: SourceSpan
    abstract LeadingKeyword: ISynTypeDefnLeadingKeyword
    abstract EqualsRange: (SourceSpan) option
    abstract WithKeyword: (SourceSpan) option

and [<Interface>] ISynTypeDefnSigRepr =
    inherit ISyntaxNode


and [<Interface>] ISynTypeDefnSigReprObjectModel =
    inherit ISynTypeDefnSigRepr
    abstract Kind: ISynTypeDefnKind
    abstract MemberSigs: (ISynMemberSig) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSigReprSimple =
    inherit ISynTypeDefnSigRepr
    abstract Repr: ISynTypeDefnSimpleRepr
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSigReprException =
    inherit ISynTypeDefnSigRepr
    abstract Repr: ISynExceptionDefnRepr

and [<Interface>] ISynTypeDefnSimpleRepr =
    inherit ISyntaxNode


and [<Interface>] ISynTypeDefnSimpleReprUnion =
    inherit ISynTypeDefnSimpleRepr
    abstract Accessibility: (SyntaxAccess) option
    abstract UnionCases: (ISynUnionCase) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSimpleReprEnum =
    inherit ISynTypeDefnSimpleRepr
    abstract Cases: (ISynEnumCase) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSimpleReprRecord =
    inherit ISynTypeDefnSimpleRepr
    abstract Accessibility: (SyntaxAccess) option
    abstract RecordFieldsAndSpreads: (ISynFieldOrSpread) list
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSimpleReprGeneral =
    inherit ISynTypeDefnSimpleRepr
    abstract Kind: ISynTypeDefnKind
    abstract Inherits: ((ISynType * SourceSpan * (SyntaxToken) option)) list
    abstract Slotsigs: ((ISynValSig * ISynMemberFlags)) list
    abstract Fields: (ISynField) list
    abstract IsConcrete: bool
    abstract IsIncrClass: bool
    abstract ImplicitCtorSynPats: (ISynPat) option
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSimpleReprLibraryOnlyILAssembly =
    inherit ISynTypeDefnSimpleRepr
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSimpleReprTypeAbbrev =
    inherit ISynTypeDefnSimpleRepr
    abstract Detail: ParserDetail
    abstract RhsType: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSimpleReprNone =
    inherit ISynTypeDefnSimpleRepr
    abstract Range: SourceSpan

and [<Interface>] ISynTypeDefnSimpleReprException =
    inherit ISynTypeDefnSimpleRepr
    abstract ExnRepr: ISynExceptionDefnRepr

and [<Interface>] ISynTypeSpread =
    inherit ISyntaxNode
    abstract SpreadRange: SourceSpan
    abstract Ty: ISynType
    abstract Range: SourceSpan

and [<Interface>] ISynUnionCase =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract Ident: SyntaxToken
    abstract CaseType: ISynUnionCaseKind
    abstract XmlDoc: XmlDocumentation
    abstract Accessibility: (SyntaxAccess) option
    abstract Range: SourceSpan
    abstract BarRange: (SourceSpan) option
    abstract OfKeyword: (SourceSpan) option

and [<Interface>] ISynUnionCaseKind =
    inherit ISyntaxNode


and [<Interface>] ISynUnionCaseKindFields =
    inherit ISynUnionCaseKind
    abstract Fields: (ISynField) list

and [<Interface>] ISynUnionCaseKindFullType =
    inherit ISynUnionCaseKind
    abstract FullType: ISynType
    abstract FullTypeInfo: ISynValInfo

and [<Interface>] ISynValData =
    inherit ISyntaxNode
    abstract MemberFlags: (ISynMemberFlags) option
    abstract ValInfo: ISynValInfo
    abstract ThisIdOpt: (SyntaxToken) option

and [<Interface>] ISynValInfo =
    inherit ISyntaxNode
    abstract CurriedArgInfos: ((ISynArgInfo) list) list
    abstract ReturnInfo: ISynArgInfo

and [<Interface>] ISynValSig =
    inherit ISyntaxNode
    abstract Attributes: (ISynAttributeList) list
    abstract Ident: SyntaxToken
    abstract ExplicitTypeParams: ISynValTyparDecls
    abstract SynType: ISynType
    abstract Arity: ISynValInfo
    abstract IsInline: bool
    abstract IsMutable: bool
    abstract XmlDoc: XmlDocumentation
    abstract Accessibility: ISynValSigAccess
    abstract SynExpr: (ISynExpr) option
    abstract Range: SourceSpan
    abstract LeadingKeyword: ISynLeadingKeyword
    abstract InlineKeyword: (SourceSpan) option
    abstract WithKeyword: (SourceSpan) option
    abstract EqualsRange: (SourceSpan) option

and [<Interface>] ISynValSigAccess =
    inherit ISyntaxNode


and [<Interface>] ISynValSigAccessSingle =
    inherit ISynValSigAccess
    abstract Accessibility: (SyntaxAccess) option

and [<Interface>] ISynValSigAccessGetSet =
    inherit ISynValSigAccess
    abstract Accessibility: (SyntaxAccess) option
    abstract GetterAccessibility: (SyntaxAccess) option
    abstract SetterAccessibility: (SyntaxAccess) option

and [<Interface>] ISynValTyparDecls =
    inherit ISyntaxNode
    abstract Typars: (ISynTyparDecls) option
    abstract CanInfer: bool

and [<Interface>] ICommentTrivia =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] ICommentTriviaLineComment =
    inherit ICommentTrivia
    abstract Range: SourceSpan

and [<Interface>] ICommentTriviaBlockComment =
    inherit ICommentTrivia
    abstract Range: SourceSpan

and [<Interface>] IConditionalDirectiveTrivia =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] IConditionalDirectiveTriviaIf =
    inherit IConditionalDirectiveTrivia
    abstract Expr: IIfDirectiveExpression
    abstract Range: SourceSpan

and [<Interface>] IConditionalDirectiveTriviaElif =
    inherit IConditionalDirectiveTrivia
    abstract Expr: IIfDirectiveExpression
    abstract Range: SourceSpan

and [<Interface>] IConditionalDirectiveTriviaElse =
    inherit IConditionalDirectiveTrivia
    abstract Range: SourceSpan

and [<Interface>] IConditionalDirectiveTriviaEndIf =
    inherit IConditionalDirectiveTrivia
    abstract Range: SourceSpan

and [<Interface>] IGetSetKeywords =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] IGetSetKeywordsGet =
    inherit IGetSetKeywords
    abstract Item: SourceSpan

and [<Interface>] IGetSetKeywordsSet =
    inherit IGetSetKeywords
    abstract Item: SourceSpan

and [<Interface>] IGetSetKeywordsGetSet =
    inherit IGetSetKeywords
    abstract Get: SourceSpan
    abstract Set: SourceSpan

and [<Interface>] IIfDirectiveExpression =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] IIfDirectiveExpressionAnd =
    inherit IIfDirectiveExpression
    abstract Item1: IIfDirectiveExpression
    abstract Item2: IIfDirectiveExpression

and [<Interface>] IIfDirectiveExpressionOr =
    inherit IIfDirectiveExpression
    abstract Item1: IIfDirectiveExpression
    abstract Item2: IIfDirectiveExpression

and [<Interface>] IIfDirectiveExpressionNot =
    inherit IIfDirectiveExpression
    abstract Item: IIfDirectiveExpression

and [<Interface>] IIfDirectiveExpressionIdent =
    inherit IIfDirectiveExpression
    abstract Item: string

and [<Interface>] ISynLeadingKeyword =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] ISynLeadingKeywordLet =
    inherit ISynLeadingKeyword
    abstract LetRange: SourceSpan

and [<Interface>] ISynLeadingKeywordLetBang =
    inherit ISynLeadingKeyword
    abstract LetBangRange: SourceSpan

and [<Interface>] ISynLeadingKeywordLetRec =
    inherit ISynLeadingKeyword
    abstract LetRange: SourceSpan
    abstract RecRange: SourceSpan

and [<Interface>] ISynLeadingKeywordAnd =
    inherit ISynLeadingKeyword
    abstract AndRange: SourceSpan

and [<Interface>] ISynLeadingKeywordAndBang =
    inherit ISynLeadingKeyword
    abstract AndBangRange: SourceSpan

and [<Interface>] ISynLeadingKeywordUse =
    inherit ISynLeadingKeyword
    abstract UseRange: SourceSpan

and [<Interface>] ISynLeadingKeywordUseBang =
    inherit ISynLeadingKeyword
    abstract UseBangRange: SourceSpan

and [<Interface>] ISynLeadingKeywordUseRec =
    inherit ISynLeadingKeyword
    abstract UseRange: SourceSpan
    abstract RecRange: SourceSpan

and [<Interface>] ISynLeadingKeywordExtern =
    inherit ISynLeadingKeyword
    abstract ExternRange: SourceSpan

and [<Interface>] ISynLeadingKeywordMember =
    inherit ISynLeadingKeyword
    abstract MemberRange: SourceSpan

and [<Interface>] ISynLeadingKeywordMemberVal =
    inherit ISynLeadingKeyword
    abstract MemberRange: SourceSpan
    abstract ValRange: SourceSpan

and [<Interface>] ISynLeadingKeywordOverride =
    inherit ISynLeadingKeyword
    abstract OverrideRange: SourceSpan

and [<Interface>] ISynLeadingKeywordOverrideVal =
    inherit ISynLeadingKeyword
    abstract OverrideRange: SourceSpan
    abstract ValRange: SourceSpan

and [<Interface>] ISynLeadingKeywordAbstract =
    inherit ISynLeadingKeyword
    abstract AbstractRange: SourceSpan

and [<Interface>] ISynLeadingKeywordAbstractMember =
    inherit ISynLeadingKeyword
    abstract AbstractRange: SourceSpan
    abstract MemberRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStatic =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticMember =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract MemberRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticMemberVal =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract MemberRange: SourceSpan
    abstract ValRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticAbstract =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract AbstractRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticAbstractMember =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract AbstractMember: SourceSpan
    abstract MemberRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticVal =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract ValRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticLet =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract LetRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticLetRec =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract LetRange: SourceSpan
    abstract RecRange: SourceSpan

and [<Interface>] ISynLeadingKeywordStaticDo =
    inherit ISynLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract DoRange: SourceSpan

and [<Interface>] ISynLeadingKeywordDefault =
    inherit ISynLeadingKeyword
    abstract DefaultRange: SourceSpan

and [<Interface>] ISynLeadingKeywordDefaultVal =
    inherit ISynLeadingKeyword
    abstract DefaultRange: SourceSpan
    abstract ValRange: SourceSpan

and [<Interface>] ISynLeadingKeywordVal =
    inherit ISynLeadingKeyword
    abstract ValRange: SourceSpan

and [<Interface>] ISynLeadingKeywordNew =
    inherit ISynLeadingKeyword
    abstract NewRange: SourceSpan

and [<Interface>] ISynLeadingKeywordDo =
    inherit ISynLeadingKeyword
    abstract DoRange: SourceSpan

and [<Interface>] ISynLeadingKeywordSynthetic =
    inherit ISynLeadingKeyword


and [<Interface>] ISynModuleOrNamespaceLeadingKeyword =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] ISynModuleOrNamespaceLeadingKeywordModule =
    inherit ISynModuleOrNamespaceLeadingKeyword
    abstract ModuleRange: SourceSpan

and [<Interface>] ISynModuleOrNamespaceLeadingKeywordNamespace =
    inherit ISynModuleOrNamespaceLeadingKeyword
    abstract NamespaceRange: SourceSpan

and [<Interface>] ISynModuleOrNamespaceLeadingKeywordNone =
    inherit ISynModuleOrNamespaceLeadingKeyword


and [<Interface>] ISynTypeDefnLeadingKeyword =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] ISynTypeDefnLeadingKeywordType =
    inherit ISynTypeDefnLeadingKeyword
    abstract Item: SourceSpan

and [<Interface>] ISynTypeDefnLeadingKeywordAnd =
    inherit ISynTypeDefnLeadingKeyword
    abstract Item: SourceSpan

and [<Interface>] ISynTypeDefnLeadingKeywordStaticType =
    inherit ISynTypeDefnLeadingKeyword
    abstract StaticRange: SourceSpan
    abstract TypeRange: SourceSpan

and [<Interface>] ISynTypeDefnLeadingKeywordSynthetic =
    inherit ISynTypeDefnLeadingKeyword


and [<Interface>] IWarnDirectiveTrivia =
    inherit ISyntaxValue
    abstract Kind: TriviaKind

and [<Interface>] IWarnDirectiveTriviaNowarn =
    inherit IWarnDirectiveTrivia
    abstract Item: SourceSpan

and [<Interface>] IWarnDirectiveTriviaWarnon =
    inherit IWarnDirectiveTrivia
    abstract Item: SourceSpan
