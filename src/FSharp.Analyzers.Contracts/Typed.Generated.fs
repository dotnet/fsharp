// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
namespace FSharp.Analyzers

/// Checked, pre-optimization source views omit compiler witnesses and debug state.
[<Interface>]
type IExprNode =
    inherit IAnalysisNode
    abstract Kind: ExprKind
    abstract Parent: IExprNode option
    abstract Children: IExprNode list
    /// The associated source occurrence, resolved lazily from the shared file syntax view.
    abstract Syntax: ISyntaxNode option

and [<Interface>] IFSharpExpr =
    inherit IExprNode
    abstract Type: IFSharpType
    /// True for a base/self constructor initializer or object-expression base, not an ordinary object creation.
    abstract IsConstructorInitializer: bool

and [<Interface>] IFSharpFile =
    inherit IExprNode
    abstract Syntax: ISyntaxNode
    abstract Signature: IFSharpAssemblySignature
    abstract OpenDeclarations: IFSharpOpenDeclaration list
    abstract SymbolUses: IFSharpSymbolUse list

and [<Interface>] IFSharpAssemblyContents =
    inherit ISymbolView
    abstract ImplementationFiles: (IFSharpImplementationFileContents) list

and [<Interface>] IFSharpImplementationFileContents =
    inherit IExprNode
    abstract QualifiedName: string
    abstract FileName: string
    abstract Declarations: (IFSharpImplementationFileDeclaration) list
    abstract HasExplicitEntryPoint: bool
    abstract IsScript: bool

and [<Interface>] IFSharpImplementationFileDeclaration =
    inherit IExprNode


and [<Interface>] IFSharpImplementationFileDeclarationEntity =
    inherit IFSharpImplementationFileDeclaration
    abstract Entity: IFSharpEntity
    abstract Declarations: (IFSharpImplementationFileDeclaration) list

and [<Interface>] IFSharpImplementationFileDeclarationMemberOrFunctionOrValue =
    inherit IFSharpImplementationFileDeclaration
    abstract Value: IFSharpMemberOrFunctionOrValue
    abstract CurriedArgs: ((IFSharpMemberOrFunctionOrValue) list) list
    abstract Body: IFSharpExpr

and [<Interface>] IFSharpImplementationFileDeclarationInitAction =
    inherit IFSharpImplementationFileDeclaration
    abstract Action: IFSharpExpr

and [<Interface>] IFSharpObjectExprOverride =
    inherit IExprNode
    abstract Signature: IFSharpAbstractSignature
    abstract GenericParameters: (IFSharpGenericParameter) list
    abstract CurriedParameterGroups: ((IFSharpMemberOrFunctionOrValue) list) list
    abstract Body: IFSharpExpr

and [<Interface>] IFSharpExprValue =
    inherit IFSharpExpr
    abstract Value: IFSharpMemberOrFunctionOrValue

and [<Interface>] IFSharpExprConst =
    inherit IFSharpExpr
    abstract Value: ConstantValue
    abstract ConstantType: IFSharpType

and [<Interface>] IFSharpExprTypeLambda =
    inherit IFSharpExpr
    abstract GenericParameters: (IFSharpGenericParameter) list
    abstract Body: IFSharpExpr

and [<Interface>] IFSharpExprLambda =
    inherit IFSharpExpr
    abstract Parameter: IFSharpMemberOrFunctionOrValue
    abstract Body: IFSharpExpr

and [<Interface>] IFSharpExprApplication =
    inherit IFSharpExpr
    abstract Function: IFSharpExpr
    abstract TypeArgs: (IFSharpType) list
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprIfThenElse =
    inherit IFSharpExpr
    abstract Condition: IFSharpExpr
    abstract Then: IFSharpExpr
    abstract Else: IFSharpExpr

and [<Interface>] IFSharpExprLet =
    inherit IFSharpExpr
    abstract Binding: (IFSharpMemberOrFunctionOrValue * IFSharpExpr)
    abstract Body: IFSharpExpr

and [<Interface>] IFSharpExprLetRec =
    inherit IFSharpExpr
    abstract Bindings: ((IFSharpMemberOrFunctionOrValue * IFSharpExpr)) list
    abstract Body: IFSharpExpr

and [<Interface>] IFSharpExprNewRecord =
    inherit IFSharpExpr
    abstract RecordType: IFSharpType
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprNewAnonRecord =
    inherit IFSharpExpr
    abstract RecordType: IFSharpType
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprNewUnionCase =
    inherit IFSharpExpr
    abstract UnionType: IFSharpType
    abstract Case: IFSharpUnionCase
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprNewTuple =
    inherit IFSharpExpr
    abstract TupleType: IFSharpType
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprTupleGet =
    inherit IFSharpExpr
    abstract TupleType: IFSharpType
    abstract Index: int
    abstract Tuple: IFSharpExpr

and [<Interface>] IFSharpExprCall =
    inherit IFSharpExpr
    abstract Object: (IFSharpExpr) option
    abstract Member: IFSharpMemberOrFunctionOrValue
    abstract ObjectTypeArgs: (IFSharpType) list
    abstract MemberTypeArgs: (IFSharpType) list
    abstract Args: (IFSharpExpr) list
    /// Checked arguments in formal parameter order, including any extension receiver; metadata is computed only when requested.
    abstract Arguments: CallArgument list

and [<Interface>] IFSharpExprNewObject =
    inherit IFSharpExpr
    abstract Constructor: IFSharpMemberOrFunctionOrValue
    abstract TypeArgs: (IFSharpType) list
    abstract Args: (IFSharpExpr) list
    /// Checked arguments in formal parameter order, including any extension receiver; metadata is computed only when requested.
    abstract Arguments: CallArgument list

and [<Interface>] IFSharpExprFSharpFieldGet =
    inherit IFSharpExpr
    abstract Object: (IFSharpExpr) option
    abstract RecordType: IFSharpType
    abstract Field: IFSharpField

and [<Interface>] IFSharpExprAnonRecordGet =
    inherit IFSharpExpr
    abstract Record: IFSharpExpr
    abstract RecordType: IFSharpType
    abstract Index: int

and [<Interface>] IFSharpExprFSharpFieldSet =
    inherit IFSharpExpr
    abstract Object: (IFSharpExpr) option
    abstract RecordType: IFSharpType
    abstract Field: IFSharpField
    abstract Value: IFSharpExpr

and [<Interface>] IFSharpExprUnionCaseGet =
    inherit IFSharpExpr
    abstract Union: IFSharpExpr
    abstract UnionType: IFSharpType
    abstract Case: IFSharpUnionCase
    abstract Field: IFSharpField

and [<Interface>] IFSharpExprUnionCaseTag =
    inherit IFSharpExpr
    abstract Union: IFSharpExpr
    abstract UnionType: IFSharpType

and [<Interface>] IFSharpExprUnionCaseTest =
    inherit IFSharpExpr
    abstract Union: IFSharpExpr
    abstract UnionType: IFSharpType
    abstract Case: IFSharpUnionCase

and [<Interface>] IFSharpExprNewArray =
    inherit IFSharpExpr
    abstract ElementType: IFSharpType
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprCoerce =
    inherit IFSharpExpr
    abstract TargetType: IFSharpType
    abstract Expr: IFSharpExpr

and [<Interface>] IFSharpExprQuote =
    inherit IFSharpExpr
    abstract Quoted: IFSharpExpr

and [<Interface>] IFSharpExprTypeTest =
    inherit IFSharpExpr
    abstract TargetType: IFSharpType
    abstract Expr: IFSharpExpr

and [<Interface>] IFSharpExprSequential =
    inherit IFSharpExpr
    abstract First: IFSharpExpr
    abstract Second: IFSharpExpr

and [<Interface>] IFSharpExprFastIntegerForLoop =
    inherit IFSharpExpr
    abstract Start: IFSharpExpr
    abstract Finish: IFSharpExpr
    abstract Body: IFSharpExpr
    abstract IsUp: bool

and [<Interface>] IFSharpExprWhileLoop =
    inherit IFSharpExpr
    abstract Condition: IFSharpExpr
    abstract Body: IFSharpExpr

and [<Interface>] IFSharpExprTryFinally =
    inherit IFSharpExpr
    abstract Body: IFSharpExpr
    abstract Finally: IFSharpExpr

and [<Interface>] IFSharpExprTryWith =
    inherit IFSharpExpr
    abstract Body: IFSharpExpr
    abstract FilterVariable: IFSharpMemberOrFunctionOrValue
    abstract Filter: IFSharpExpr
    abstract CatchVariable: IFSharpMemberOrFunctionOrValue
    abstract Catch: IFSharpExpr

and [<Interface>] IFSharpExprNewDelegate =
    inherit IFSharpExpr
    abstract DelegateType: IFSharpType
    abstract Expr: IFSharpExpr

and [<Interface>] IFSharpExprDefaultValue =
    inherit IFSharpExpr
    abstract ValueType: IFSharpType

and [<Interface>] IFSharpExprAddressSet =
    inherit IFSharpExpr
    abstract Address: IFSharpExpr
    abstract Value: IFSharpExpr

and [<Interface>] IFSharpExprValueSet =
    inherit IFSharpExpr
    abstract Variable: IFSharpMemberOrFunctionOrValue
    abstract Value: IFSharpExpr

and [<Interface>] IFSharpExprAddressOf =
    inherit IFSharpExpr
    abstract Expr: IFSharpExpr

and [<Interface>] IFSharpExprThisValue =
    inherit IFSharpExpr
    abstract ValueType: IFSharpType

and [<Interface>] IFSharpExprBaseValue =
    inherit IFSharpExpr
    abstract ValueType: IFSharpType

and [<Interface>] IFSharpExprILAsm =
    inherit IFSharpExpr
    abstract Code: string
    abstract TypeArgs: (IFSharpType) list
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprILFieldGet =
    inherit IFSharpExpr
    abstract Object: (IFSharpExpr) option
    abstract DeclaringType: IFSharpType
    abstract Name: string

and [<Interface>] IFSharpExprILFieldSet =
    inherit IFSharpExpr
    abstract Object: (IFSharpExpr) option
    abstract DeclaringType: IFSharpType
    abstract Name: string
    abstract Value: IFSharpExpr

and [<Interface>] IFSharpExprObjectExpr =
    inherit IFSharpExpr
    abstract ObjectType: IFSharpType
    abstract BaseCall: IFSharpExpr
    abstract Overrides: (IFSharpObjectExprOverride) list
    abstract InterfaceImplementations: ((IFSharpType * (IFSharpObjectExprOverride) list)) list

and [<Interface>] IFSharpExprDecisionTree =
    inherit IFSharpExpr
    abstract Decision: IFSharpExpr
    abstract Targets: (((IFSharpMemberOrFunctionOrValue) list * IFSharpExpr)) list

and [<Interface>] IFSharpExprDecisionTreeSuccess =
    inherit IFSharpExpr
    abstract Target: int
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpExprUnionCaseSet =
    inherit IFSharpExpr
    abstract Union: IFSharpExpr
    abstract UnionType: IFSharpType
    abstract Case: IFSharpUnionCase
    abstract Field: IFSharpField
    abstract Value: IFSharpExpr

and [<Interface>] IFSharpExprTraitCall =
    inherit IFSharpExpr
    abstract SourceTypes: (IFSharpType) list
    abstract TraitName: string
    abstract MemberFlags: ISynMemberFlags
    abstract TypeArgs: (IFSharpType) list
    abstract ArgumentTypes: (IFSharpType) list
    abstract Args: (IFSharpExpr) list

and [<Interface>] IFSharpSignatureFile =
    inherit IFSharpFile


and [<Interface>] IFSharpDeclarationFile =
    inherit IExprNode
    abstract FileName: string

and [<Interface>] IFSharpDeclaredSymbol =
    inherit IExprNode
    abstract Symbol: IFSharpSymbol

and [<Interface>] IFSharpSymbolUse =
    inherit IExprNode
    abstract Symbol: IFSharpSymbol
    abstract Occurrence: SymbolUseKind
    abstract IsFromDefinition: bool
    abstract IsFromPattern: bool
    abstract IsFromType: bool
    abstract IsFromAttribute: bool
    abstract IsFromDispatchSlotImplementation: bool
    abstract IsFromOpenStatement: bool
    abstract IsFromUse: bool
    /// True for an unevaluated intrinsic nameof operand; IsFromUse retains its original source-reference meaning.
    abstract IsFromNameOf: bool

and [<Interface>] IFSharpProjectSignature =
    inherit IExprNode
    abstract Assembly: IFSharpAssemblySignature
    abstract SourceFiles: string list
    abstract ReferencedAssemblies: IFSharpAssembly list

and [<Interface>] IFSharpProject =
    inherit IFSharpProjectSignature
    abstract Files: IFSharpFile list
    abstract OutputKind: OutputKind
    /// None for libraries/netmodules; implicit main has no fabricated member symbol.
    abstract EntryPoint: ProjectEntryPoint option
    /// Case-sensitive CLR name (nested types use +, generic arity uses `).
    /// Searches this compilation, its core library, then its references.
    /// Missing or ambiguous names return None; both hits and misses are cached.
    abstract GetTypeByMetadataName: metadataName: string -> IFSharpEntity option

/// Argument kind distinguishes explicit input, an omitted optional default and expanded param-array input; IsNamed is independent.
and [<Struct; NoEquality; NoComparison>] CallArgument =
    { Expression: IFSharpExpr
      Parameter: IFSharpParameter option
      Kind: ArgumentKind
      IsNamed: bool
      IsExtensionReceiver: bool }
