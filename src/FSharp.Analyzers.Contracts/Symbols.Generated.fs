// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
namespace FSharp.Analyzers

/// Immutable symbol views retain FCS semantic equality.
/// Hosts built without type providers return false for provider flags and [] for StaticParameters.
[<Interface>]
type IFSharpAbstractParameter =
    inherit ISymbolView
    abstract Name: (string) option
    abstract Type: IFSharpType
    abstract IsInArg: bool
    abstract IsOutArg: bool
    abstract IsOptionalArg: bool
    abstract Attributes: (IFSharpAttribute) list

and [<Interface>] IFSharpAbstractSignature =
    inherit ISymbolView
    abstract AbstractArguments: ((IFSharpAbstractParameter) list) list
    abstract AbstractReturnType: IFSharpType
    abstract DeclaringTypeGenericParameters: (IFSharpGenericParameter) list
    abstract MethodGenericParameters: (IFSharpGenericParameter) list
    abstract Name: string
    abstract DeclaringType: IFSharpType

and [<Interface>] IFSharpAccessibility =
    inherit ISymbolView
    abstract IsPublic: bool
    abstract IsPrivate: bool
    abstract IsInternal: bool
    abstract IsProtected: bool

and [<Interface>] IFSharpAccessibilityRights =
    inherit ISymbolView


and [<Interface>] IFSharpActivePatternCase =
    inherit IFSharpSymbol
    abstract Name: string
    abstract Index: int
    abstract DeclarationLocation: SourceSpan
    abstract Group: IFSharpActivePatternGroup
    abstract XmlDoc: IFSharpXmlDoc
    abstract XmlDocSig: string

and [<Interface>] IFSharpActivePatternGroup =
    inherit ISymbolView
    abstract Name: (string) option
    abstract Names: (string) list
    abstract IsTotal: bool
    abstract OverallType: IFSharpType
    abstract DeclaringEntity: (IFSharpEntity) option

and [<Interface>] IFSharpAnonRecordTypeDetails =
    inherit ISymbolView
    abstract Assembly: IFSharpAssembly
    abstract EnclosingCompiledTypeNames: (string) list
    abstract CompiledName: string
    abstract SortedFieldNames: (string) list

and [<Interface>] IFSharpAssembly =
    inherit ISymbolView
    abstract QualifiedName: string
    abstract FileName: (string) option
    abstract SimpleName: string
    abstract IsFSharp: bool
    abstract IsProviderGenerated: bool
    abstract Contents: IFSharpAssemblySignature

and [<Interface>] IFSharpAssemblySignature =
    inherit ISymbolView
    abstract Entities: (IFSharpEntity) list
    abstract Attributes: (IFSharpAttribute) list
    abstract FindEntityByPath: string list -> IFSharpEntity option

and [<Interface>] IFSharpAttribute =
    inherit ISymbolView
    abstract AttributeType: IFSharpEntity
    abstract IsUnresolved: bool
    abstract ConstructorArguments: ((IFSharpType * ConstantValue)) list
    abstract NamedArguments: ((IFSharpType * string * bool * ConstantValue)) list
    abstract Range: SourceSpan

and [<Interface>] IFSharpDelegateSignature =
    inherit ISymbolView
    abstract DelegateArguments: (((string) option * IFSharpType)) list
    abstract DelegateReturnType: IFSharpType

and [<Interface>] IFSharpEntity =
    inherit IFSharpSymbol
    abstract LogicalName: string
    abstract CompiledName: string
    abstract DisplayName: string
    abstract AccessPath: string
    abstract DeclaringEntity: (IFSharpEntity) option
    abstract Namespace: (string) option
    abstract QualifiedName: (string) option
    abstract BasicQualifiedName: (string) option
    abstract TryFullName: (string) option
    abstract DeclarationLocation: SourceSpan
    abstract GenericParameters: (IFSharpGenericParameter) list
    abstract GenericArguments: (IFSharpType) list
    abstract IsMeasure: bool
    abstract IsAbstractClass: bool
    abstract IsFSharpModule: bool
    abstract HasFSharpModuleSuffix: bool
    abstract IsValueType: bool
    abstract IsArrayType: bool
    abstract ArrayRank: int
    abstract IsProvided: bool
    abstract IsProvidedAndErased: bool
    abstract IsStaticInstantiation: bool
    abstract IsProvidedAndGenerated: bool
    abstract IsClass: bool
    abstract IsByRef: bool
    abstract IsOpaque: bool
    abstract IsInterface: bool
    abstract IsDelegate: bool
    abstract IsEnum: bool
    abstract IsFSharpExceptionDeclaration: bool
    abstract IsUnresolved: bool
    abstract IsFSharp: bool
    abstract IsFSharpAbbreviation: bool
    abstract IsFSharpRecord: bool
    abstract IsFSharpUnion: bool
    abstract HasAssemblyCodeRepresentation: bool
    abstract TryFSharpDelegateSignature: (IFSharpDelegateSignature) option
    abstract Accessibility: IFSharpAccessibility
    abstract RepresentationAccessibility: IFSharpAccessibility
    abstract DeclaredInterfaces: (IFSharpType) list
    abstract AllInterfaces: (IFSharpType) list
    abstract IsAttributeType: bool
    abstract BaseType: (IFSharpType) option
    abstract UsesPrefixDisplay: bool
    abstract IsNamespace: bool
    abstract MembersFunctionsAndValues: (IFSharpMemberOrFunctionOrValue) list
    abstract XmlDocSig: string
    abstract XmlDoc: IFSharpXmlDoc
    abstract StaticParameters: (IFSharpStaticParameter) list
    abstract NestedEntities: (IFSharpEntity) list
    abstract UnionCases: (IFSharpUnionCase) list
    abstract FSharpFields: (IFSharpField) list
    abstract TryAbbreviatedType: (IFSharpType) option
    abstract Attributes: (IFSharpAttribute) list
    abstract AllCompilationPaths: (string) list
    abstract ActivePatternCases: (IFSharpActivePatternCase) list
    abstract ObsoleteDiagnosticInfo: (IFSharpObsoleteDiagnosticInfo) option

and [<Interface>] IFSharpField =
    inherit IFSharpSymbol
    abstract DeclaringEntity: (IFSharpEntity) option
    abstract IsUnresolved: bool
    abstract IsMutable: bool
    abstract IsLiteral: bool
    abstract LiteralValue: (ConstantValue) option
    abstract IsVolatile: bool
    abstract IsDefaultValue: bool
    abstract IsAnonRecordField: bool
    abstract TryAnonRecordFieldDetails: ((IFSharpAnonRecordTypeDetails * (IFSharpType) list * int)) option
    abstract IsUnionCaseField: bool
    abstract DeclaringUnionCase: (IFSharpUnionCase) option
    abstract XmlDocSig: string
    abstract XmlDoc: IFSharpXmlDoc
    abstract FieldType: IFSharpType
    abstract IsStatic: bool
    abstract Name: string
    abstract IsCompilerGenerated: bool
    abstract IsNameGenerated: bool
    abstract DeclarationLocation: SourceSpan
    abstract FieldAttributes: (IFSharpAttribute) list
    abstract PropertyAttributes: (IFSharpAttribute) list
    abstract Accessibility: IFSharpAccessibility
    abstract ObsoleteDiagnosticInfo: (IFSharpObsoleteDiagnosticInfo) option

and [<Interface>] IFSharpGenericParameter =
    inherit IFSharpSymbol
    abstract Name: string
    abstract DeclarationLocation: SourceSpan
    abstract IsCompilerGenerated: bool
    abstract IsMeasure: bool
    abstract XmlDoc: IFSharpXmlDoc
    abstract IsSolveAtCompileTime: bool
    abstract Attributes: (IFSharpAttribute) list
    abstract Constraints: (IFSharpGenericParameterConstraint) list

and [<Interface>] IFSharpGenericParameterConstraint =
    inherit ISymbolView
    abstract IsCoercesToConstraint: bool
    abstract TryCoercesToTarget: (IFSharpType) option
    abstract IsDefaultsToConstraint: bool
    abstract TryDefaultsToConstraintData: (IFSharpGenericParameterDefaultsToConstraint) option
    abstract IsSupportsNullConstraint: bool
    abstract IsMemberConstraint: bool
    abstract TryMemberConstraintData: (IFSharpGenericParameterMemberConstraint) option
    abstract IsNonNullableValueTypeConstraint: bool
    abstract IsReferenceTypeConstraint: bool
    abstract IsSimpleChoiceConstraint: bool
    abstract TrySimpleChoices: ((IFSharpType) list) option
    abstract IsRequiresDefaultConstructorConstraint: bool
    abstract IsEnumConstraint: bool
    abstract TryEnumConstraintTarget: (IFSharpType) option
    abstract IsComparisonConstraint: bool
    abstract IsNotSupportsNullConstraint: bool
    abstract IsEqualityConstraint: bool
    abstract IsUnmanagedConstraint: bool
    abstract IsDelegateConstraint: bool
    abstract TryDelegateConstraintData: (IFSharpGenericParameterDelegateConstraint) option
    abstract IsAllowsRefStructConstraint: bool

and [<Interface>] IFSharpGenericParameterDefaultsToConstraint =
    inherit ISymbolView
    abstract DefaultsToPriority: int
    abstract DefaultsToTarget: IFSharpType

and [<Interface>] IFSharpGenericParameterDelegateConstraint =
    inherit ISymbolView
    abstract DelegateTupledArgumentType: IFSharpType
    abstract DelegateReturnType: IFSharpType

and [<Interface>] IFSharpGenericParameterMemberConstraint =
    inherit IFSharpSymbol
    abstract MemberSources: (IFSharpType) list
    abstract MemberName: string
    abstract MemberIsStatic: bool
    abstract MemberArgumentTypes: (IFSharpType) list
    abstract MemberReturnType: IFSharpType

and [<Interface>] IFSharpMemberOrFunctionOrValue =
    inherit IFSharpSymbol
    abstract IsUnresolved: bool
    abstract TryDeclarationLocation: (SourceSpan) option
    abstract DeclaringEntity: (IFSharpEntity) option
    abstract TryApparentEnclosingEntity: (IFSharpEntity) option
    abstract TryApparentEnclosingType: (IFSharpType) option
    abstract GenericParameters: (IFSharpGenericParameter) list
    abstract TryFullType: (IFSharpType) option
    abstract HasGetterMethod: bool
    abstract TryGetterMethod: (IFSharpMemberOrFunctionOrValue) option
    abstract HasSetterMethod: bool
    abstract TrySetterMethod: (IFSharpMemberOrFunctionOrValue) option
    abstract IsUnionCaseTester: bool
    abstract TryEventAddMethod: (IFSharpMemberOrFunctionOrValue) option
    abstract TryEventRemoveMethod: (IFSharpMemberOrFunctionOrValue) option
    abstract TryEventDelegateType: (IFSharpType) option
    abstract TryEventIsStandard: (bool) option
    abstract IsCompilerGenerated: bool
    abstract InlineAnnotation: FSharpInlineAnnotation
    abstract IsMutable: bool
    abstract IsModuleValueOrMember: bool
    abstract IsMember: bool
    abstract IsDispatchSlot: bool
    abstract IsMethod: bool
    abstract IsProperty: bool
    abstract HasSignatureFile: bool
    abstract IsEvent: bool
    abstract EventForFSharpProperty: (IFSharpMemberOrFunctionOrValue) option
    abstract IsEventAddMethod: bool
    abstract IsEventRemoveMethod: bool
    abstract IsPropertyGetterMethod: bool
    abstract IsPropertySetterMethod: bool
    abstract IsPropertyAccessor: bool
    abstract IsInstanceMember: bool
    abstract IsInstanceMemberInCompiledCode: bool
    abstract IsExtensionMember: bool
    abstract IsOverrideOrExplicitInterfaceImplementation: bool
    abstract IsExplicitInterfaceImplementation: bool
    abstract ImplementedAbstractSignatures: (IFSharpAbstractSignature) list
    abstract IsImplicitConstructor: bool
    abstract IsTypeFunction: bool
    abstract IsActivePattern: bool
    abstract CompiledName: string
    abstract LogicalName: string
    abstract DisplayName: string
    abstract XmlDocSig: string
    abstract XmlDoc: IFSharpXmlDoc
    abstract CurriedParameterGroups: ((IFSharpParameter) list) list
    abstract ReturnParameter: IFSharpParameter
    abstract Attributes: (IFSharpAttribute) list
    abstract IsBaseValue: bool
    abstract IsConstructorThisValue: bool
    abstract IsMemberThisValue: bool
    abstract LiteralValue: (ConstantValue) option
    abstract Accessibility: IFSharpAccessibility
    abstract IsConstructor: bool
    abstract IsValCompiledAsMethod: bool
    abstract IsValue: bool
    abstract IsFunction: bool
    abstract IsRefCell: bool
    abstract IsReferencedValue: bool
    abstract FullTypeSafe: (IFSharpType) option
    abstract ObsoleteDiagnosticInfo: (IFSharpObsoleteDiagnosticInfo) option

and [<Interface>] IFSharpObsoleteDiagnosticInfo =
    inherit ISymbolView
    abstract IsError: bool
    abstract DiagnosticId: (string) option
    abstract Message: (string) option
    abstract UrlFormat: (string) option

and [<Interface>] IFSharpOpenDeclaration =
    inherit ISymbolView
    abstract Target: ISynOpenDeclTarget
    abstract LongId: (SyntaxToken) list
    abstract Range: (SourceSpan) option
    abstract Types: (IFSharpType) list
    abstract Modules: (IFSharpEntity) list
    abstract AppliedScope: SourceSpan
    abstract IsOwnNamespace: bool

and [<Interface>] IFSharpParameter =
    inherit IFSharpSymbol
    abstract Name: (string) option
    abstract Type: IFSharpType
    abstract DeclarationLocation: SourceSpan
    abstract Attributes: (IFSharpAttribute) list
    abstract IsParamArrayArg: bool
    abstract IsInArg: bool
    abstract IsOutArg: bool
    abstract IsOptionalArg: bool

and [<Interface>] IFSharpStaticParameter =
    inherit IFSharpSymbol
    abstract Name: string
    abstract DeclarationLocation: SourceSpan
    abstract Kind: IFSharpType
    abstract IsOptional: bool
    abstract HasDefaultValue: bool
    abstract DefaultValue: ConstantValue
    abstract Range: SourceSpan

and [<Interface>] IFSharpSymbol =
    inherit ISymbolView
    abstract Assembly: IFSharpAssembly
    abstract IsExplicitlySuppressed: bool
    abstract TryFullName: (string) option
    abstract TryDeclarationLocation: (SourceSpan) option
    abstract ImplementationLocation: (SourceSpan) option
    abstract SignatureLocation: (SourceSpan) option
    abstract DisplayNameCore: string
    abstract DisplayName: string
    abstract Accessibility: IFSharpAccessibility
    abstract Attributes: (IFSharpAttribute) list
    abstract ObsoleteDiagnosticInfo: (IFSharpObsoleteDiagnosticInfo) option

and [<Interface>] IFSharpType =
    inherit ISymbolView
    abstract IsUnresolved: bool
    abstract HasTypeDefinition: bool
    abstract IsMeasureType: bool
    abstract IsTupleType: bool
    abstract IsReferenceTupleType: bool
    abstract IsStructTupleType: bool
    abstract IsUnitType: bool
    abstract IsArrayType: bool
    abstract IsNativePointerType: bool
    abstract IsFSharpList: bool
    abstract IsFSharpChoice: bool
    abstract IsFSharpOption: bool
    abstract IsFSharpValueOption: bool
    abstract IsStringType: bool
    abstract IsObjectType: bool
    abstract IsBooleanType: bool
    abstract TryTypeDefinition: (IFSharpEntity) option
    abstract HasNullAnnotation: bool
    abstract IsNullAmbivalent: bool
    abstract TryGenericArguments: ((IFSharpType) list) option
    abstract IsAbbreviation: bool
    abstract TryAbbreviatedType: (IFSharpType) option
    abstract IsFunctionType: bool
    abstract IsAnonRecordType: bool
    abstract TryAnonRecordTypeDetails: (IFSharpAnonRecordTypeDetails) option
    abstract IsGenericParameter: bool
    abstract TryGenericParameter: (IFSharpGenericParameter) option
    abstract AllInterfaces: (IFSharpType) list
    abstract BaseType: (IFSharpType) option
    abstract ErasedType: IFSharpType
    abstract BasicQualifiedName: (string) option
    abstract DisplayName: string

and [<Interface>] IFSharpUnionCase =
    inherit IFSharpSymbol
    abstract IsUnresolved: bool
    abstract Name: string
    abstract DeclarationLocation: SourceSpan
    abstract DeclaringEntity: IFSharpEntity
    abstract HasFields: bool
    abstract Fields: (IFSharpField) list
    abstract ReturnType: IFSharpType
    abstract CompiledName: string
    abstract XmlDocSig: string
    abstract XmlDoc: IFSharpXmlDoc
    abstract Attributes: (IFSharpAttribute) list
    abstract Accessibility: IFSharpAccessibility

and [<Interface>] IFSharpXmlDoc =
    inherit ISymbolView


and [<Interface>] IFSharpXmlDocNone =
    inherit IFSharpXmlDoc


and [<Interface>] IFSharpXmlDocFromXmlText =
    inherit IFSharpXmlDoc
    abstract Item: XmlDocumentation

and [<Interface>] IFSharpXmlDocFromXmlFile =
    inherit IFSharpXmlDoc
    abstract DllName: string
    abstract XmlSig: string

and [<Sealed>] ConstantValue internal (kind: ConstantKind, value: objnull, typeValue: IFSharpType option, arrayValue: System.Lazy<ConstantValue list option>) =
    member _.Kind = kind
    member _.TryBoolean = tryUnbox<bool> value
    member _.TryByte = tryUnbox<byte> value
    member _.TrySByte = tryUnbox<sbyte> value
    member _.TryInt16 = tryUnbox<int16> value
    member _.TryUInt16 = tryUnbox<uint16> value
    member _.TryInt32 = tryUnbox<int> value
    member _.TryUInt32 = tryUnbox<uint32> value
    member _.TryInt64 = tryUnbox<int64> value
    member _.TryUInt64 = tryUnbox<uint64> value
    member _.TryNativeInt = tryUnbox<nativeint> value
    member _.TryUNativeInt = tryUnbox<unativeint> value
    member _.TrySingle = tryUnbox<float32> value
    member _.TryDouble = tryUnbox<float> value
    member _.TryDecimal = tryUnbox<decimal> value
    member _.TryChar = tryUnbox<char> value
    member _.TryString = tryUnbox<string> value
    member _.TryType = typeValue
    member _.TryArray = arrayValue.Value
    member internal _.RawValue = value
    override _.Equals other =
        match other with | :? ConstantValue as other -> System.Object.Equals(value, other.RawValue) | _ -> false
    override _.GetHashCode() = if isNull value then 0 else value.GetHashCode()
