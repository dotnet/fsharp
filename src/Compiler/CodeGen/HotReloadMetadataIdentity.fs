/// Structural identities of the definitions and references in a PE image. Hot reload pairs the
/// rows of two compiles by these identities, never by row number.
module internal FSharp.Compiler.HotReloadMetadataIdentity

open System
open System.Collections.Immutable
open System.Reflection
open System.Reflection.Metadata
open System.Reflection.Metadata.Ecma335

open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.AbstractIL.DeltaMetadataTypes

[<Literal>]
let private MaxNestingDepth = 64

let private failMalformed (message: string) : 'T = raise (BadImageFormatException message)

let private qualifiedName (reader: MetadataReader) (ns: StringHandle) (name: StringHandle) =
    let name = reader.GetString name

    match reader.GetString ns with
    | "" -> name
    | ns -> ns + "." + name

let rec private typeDefinitionPathAt depth (reader: MetadataReader) (handle: TypeDefinitionHandle) =
    if depth > MaxNestingDepth then
        failMalformed "TypeDef nesting is too deep."

    let typeDef = reader.GetTypeDefinition handle

    match typeDef.GetDeclaringType() with
    | declaring when declaring.IsNil -> [ qualifiedName reader typeDef.Namespace typeDef.Name ]
    | declaring ->
        typeDefinitionPathAt (depth + 1) reader declaring
        @ [ reader.GetString typeDef.Name ]

/// The enclosing type names, outermost first, then the type's own name. The outermost name
/// carries the namespace.
let typeDefinitionPath reader handle = typeDefinitionPathAt 0 reader handle

let private typeRefOfPath scope (path: string list) =
    let enclosing, name = List.splitAt (path.Length - 1) path
    ILTypeRef.Create(scope, enclosing, List.exactlyOne name)

/// The name that DeltaMetadataTypes keys use for a declaring type (ILTypeRef.FullName).
let typeDefinitionName reader handle =
    String.concat "." (typeDefinitionPath reader handle)

let rec private typeReferencePathAt depth (reader: MetadataReader) (handle: TypeReferenceHandle) =
    if depth > MaxNestingDepth then
        failMalformed "TypeRef nesting is too deep."

    let typeRef = reader.GetTypeReference handle
    let name = qualifiedName reader typeRef.Namespace typeRef.Name

    match typeRef.ResolutionScope.Kind with
    | HandleKind.TypeReference ->
        typeReferencePathAt (depth + 1) reader (TypeReferenceHandle.op_Explicit typeRef.ResolutionScope)
        @ [ name ]
    | _ -> [ name ]

let private nominalType (rawTypeKind: byte) typeRef =
    let typeSpec = ILTypeSpec.Create(typeRef, [])

    if rawTypeKind = byte SignatureTypeKind.ValueType then
        ILType.Value typeSpec
    else
        ILType.Boxed typeSpec

let private primitiveType (code: PrimitiveTypeCode) =
    let named isValueType =
        nominalType
            (if isValueType then
                 byte SignatureTypeKind.ValueType
             else
                 byte SignatureTypeKind.Class)
            (ILTypeRef.Create(ILScopeRef.Local, [], "System." + string code))

    match code with
    | PrimitiveTypeCode.Void -> ILType.Void
    | PrimitiveTypeCode.String
    | PrimitiveTypeCode.Object -> named false
    | _ -> named true

let private argConvention (convention: SignatureCallingConvention) =
    match convention with
    | SignatureCallingConvention.CDecl -> ILArgConvention.CDecl
    | SignatureCallingConvention.StdCall -> ILArgConvention.StdCall
    | SignatureCallingConvention.ThisCall -> ILArgConvention.ThisCall
    | SignatureCallingConvention.FastCall -> ILArgConvention.FastCall
    | SignatureCallingConvention.VarArgs -> ILArgConvention.VarArg
    | _ -> ILArgConvention.Default

let private callingConvention (header: SignatureHeader) =
    let thisConvention =
        if header.IsInstance then
            ILThisConvention.Instance
        else
            ILThisConvention.Static

    ILCallingConv.Create(thisConvention, argConvention header.CallingConvention)

let private typeOfDefinition reader handle rawTypeKind =
    nominalType rawTypeKind (typeRefOfPath ILScopeRef.Local (typeDefinitionPath reader handle))

let private typeOfReference reader handle rawTypeKind =
    nominalType rawTypeKind (typeRefOfPath ILScopeRef.Local (typeReferencePathAt 0 reader handle))

/// Decodes definition signatures into ILType without assembly scopes, so that keys read from a PE
/// image compare equal to keys built from the ILModuleDef that produced it. A method type parameter
/// follows the declaring type's parameters, as in ILType.TypeVar; the context is the declaring
/// type's generic arity.
type private ScopelessTypeProvider() =
    interface ISignatureTypeProvider<ILType, int> with
        member _.GetPrimitiveType code = primitiveType code

        member _.GetTypeFromDefinition(reader, handle, rawTypeKind) =
            typeOfDefinition reader handle rawTypeKind

        member _.GetTypeFromReference(reader, handle, rawTypeKind) =
            typeOfReference reader handle rawTypeKind

        member this.GetTypeFromSpecification(reader, typeArity, handle, _) =
            reader.GetTypeSpecification(handle).DecodeSignature(this, typeArity)

        member _.GetSZArrayType elementType =
            ILType.Array(ILArrayShape.SingleDimensional, elementType)

        member _.GetArrayType(elementType, shape) =
            let bound (values: ImmutableArray<int>) index =
                if index < values.Length then Some values[index] else None

            let dimensions =
                [
                    for i in 0 .. shape.Rank - 1 -> bound shape.LowerBounds i, bound shape.Sizes i
                ]

            ILType.Array(ILArrayShape dimensions, elementType)

        member _.GetByReferenceType elementType = ILType.Byref elementType
        member _.GetPointerType elementType = ILType.Ptr elementType
        member _.GetPinnedType elementType = elementType

        member _.GetGenericInstantiation(genericType, typeArguments) =
            let instantiate (typeSpec: ILTypeSpec) =
                ILTypeSpec.Create(typeSpec.TypeRef, List.ofSeq typeArguments)

            match genericType with
            | ILType.Boxed typeSpec -> ILType.Boxed(instantiate typeSpec)
            | ILType.Value typeSpec -> ILType.Value(instantiate typeSpec)
            | _ -> failMalformed "A generic instantiation must name a nominal type."

        member _.GetGenericTypeParameter(_, index) = ILType.TypeVar(uint16 index)

        member _.GetGenericMethodParameter(typeArity, index) =
            ILType.TypeVar(uint16 (typeArity + index))

        member _.GetFunctionPointerType signature =
            ILType.FunctionPointer(
                mkILCallSig (callingConvention signature.Header, List.ofSeq signature.ParameterTypes, signature.ReturnType)
            )

        member _.GetModifiedType(modifier, unmodifiedType, isRequired) =
            ILType.Modified(isRequired, modifier.TypeRef, unmodifiedType)

let private scopelessTypes = ScopelessTypeProvider()

let private typeArity (reader: MetadataReader) (handle: TypeDefinitionHandle) =
    reader.GetTypeDefinition(handle).GetGenericParameters().Count

let methodDefinitionKey (reader: MetadataReader) (handle: MethodDefinitionHandle) : MethodDefinitionKey =
    let methodDef = reader.GetMethodDefinition handle
    let declaringType = methodDef.GetDeclaringType()

    let signature =
        methodDef.DecodeSignature(scopelessTypes, typeArity reader declaringType)

    {
        DeclaringType = typeDefinitionName reader declaringType
        Name = reader.GetString methodDef.Name
        GenericArity = signature.GenericParameterCount
        ParameterTypes = List.ofSeq signature.ParameterTypes
        ReturnType = signature.ReturnType
    }

let fieldDefinitionKey (reader: MetadataReader) (handle: FieldDefinitionHandle) : FieldDefinitionKey =
    let fieldDef = reader.GetFieldDefinition handle
    let declaringType = fieldDef.GetDeclaringType()

    {
        DeclaringType = typeDefinitionName reader declaringType
        Name = reader.GetString fieldDef.Name
        FieldType = fieldDef.DecodeSignature(scopelessTypes, typeArity reader declaringType)
    }

/// The tokens of the definitions a module holds, by structural key. A key that names more than one
/// definition is left out, so it never matches.
type DefinitionTokens =
    {
        Types: Map<string, int>
        Methods: Map<MethodDefinitionKey, int>
        Fields: Map<FieldDefinitionKey, int>
    }

let private uniqueTokens (entries: seq<'Key * int>) =
    entries
    |> Seq.groupBy fst
    |> Seq.choose (fun (key, rows) ->
        match List.ofSeq rows with
        | [ (_, token) ] -> Some(key, token)
        | _ -> None)
    |> Map.ofSeq

let readDefinitionTokens (reader: MetadataReader) =
    let token (handle: EntityHandle) = MetadataTokens.GetToken handle

    {
        Types =
            reader.TypeDefinitions
            |> Seq.map (fun handle -> typeDefinitionName reader handle, token (TypeDefinitionHandle.op_Implicit handle))
            |> uniqueTokens
        Methods =
            reader.MethodDefinitions
            |> Seq.map (fun handle -> methodDefinitionKey reader handle, token (MethodDefinitionHandle.op_Implicit handle))
            |> uniqueTokens
        Fields =
            reader.FieldDefinitions
            |> Seq.map (fun handle -> fieldDefinitionKey reader handle, token (FieldDefinitionHandle.op_Implicit handle))
            |> uniqueTokens
    }

/// The parts of a type definition that its existing methods and fields depend on. Two closures
/// with the same name are the same class only when their shapes are equal.
type TypeShape =
    {
        Attributes: TypeAttributes
        GenericArity: int
        Extends: ILType option
        Interfaces: ILType list
        Fields: (FieldDefinitionKey * FieldAttributes) list
        Methods: (MethodDefinitionKey * MethodAttributes * MethodImplAttributes) list
    }

let private decodeTypeDefOrSpec (reader: MetadataReader) arity (handle: EntityHandle) =
    match handle.Kind with
    | HandleKind.TypeDefinition -> typeOfDefinition reader (TypeDefinitionHandle.op_Explicit handle) 0uy
    | HandleKind.TypeReference -> typeOfReference reader (TypeReferenceHandle.op_Explicit handle) 0uy
    | HandleKind.TypeSpecification ->
        reader.GetTypeSpecification(TypeSpecificationHandle.op_Explicit handle).DecodeSignature(scopelessTypes, arity)
    | kind -> failMalformed $"Unexpected base type handle kind {kind}."

let typeShape (reader: MetadataReader) (handle: TypeDefinitionHandle) =
    let typeDef = reader.GetTypeDefinition handle
    let arity = typeDef.GetGenericParameters().Count

    {
        Attributes = typeDef.Attributes
        GenericArity = arity
        Extends =
            if typeDef.BaseType.IsNil then
                None
            else
                Some(decodeTypeDefOrSpec reader arity typeDef.BaseType)
        Interfaces =
            typeDef.GetInterfaceImplementations()
            |> Seq.map (fun impl -> decodeTypeDefOrSpec reader arity (reader.GetInterfaceImplementation(impl).Interface))
            |> Seq.sort
            |> Seq.toList
        Fields =
            typeDef.GetFields()
            |> Seq.map (fun field -> fieldDefinitionKey reader field, reader.GetFieldDefinition(field).Attributes)
            |> Seq.sort
            |> Seq.toList
        Methods =
            typeDef.GetMethods()
            |> Seq.map (fun method ->
                let methodDef = reader.GetMethodDefinition method
                methodDefinitionKey reader method, methodDef.Attributes, methodDef.ImplAttributes)
            |> Seq.sort
            |> Seq.toList
    }

let assemblyReferenceIdentity (reader: MetadataReader) (handle: AssemblyReferenceHandle) =
    let row = reader.GetAssemblyReference handle

    let blob (handle: BlobHandle) =
        match reader.GetBlobBytes handle with
        | [||] -> None
        | bytes -> Some bytes

    let publicKey =
        blob row.PublicKeyOrToken
        |> Option.map (fun bytes ->
            if row.Flags.HasFlag AssemblyFlags.PublicKey then
                PublicKey bytes
            else
                PublicKeyToken bytes)

    let version = row.Version

    ILAssemblyRef.Create(
        reader.GetString row.Name,
        blob row.HashValue,
        publicKey,
        row.Flags.HasFlag AssemblyFlags.Retargetable,
        Some(ILVersionInfo(uint16 version.Major, uint16 version.Minor, uint16 version.Build, uint16 version.Revision)),
        (match reader.GetString row.Culture with
         | "" -> None
         | culture -> Some culture)
    )

/// A TypeRef row's identity: its resolution scope, enclosing types and name.
let typeReferenceIdentity (reader: MetadataReader) (handle: TypeReferenceHandle) =
    let rec outermostScope depth (handle: TypeReferenceHandle) =
        if depth > MaxNestingDepth then
            failMalformed "TypeRef nesting is too deep."

        let scope = reader.GetTypeReference(handle).ResolutionScope

        match scope.Kind with
        | HandleKind.TypeReference -> outermostScope (depth + 1) (TypeReferenceHandle.op_Explicit scope)
        | HandleKind.AssemblyReference -> ILScopeRef.Assembly(assemblyReferenceIdentity reader (AssemblyReferenceHandle.op_Explicit scope))
        | HandleKind.ModuleReference ->
            let moduleRef = reader.GetModuleReference(ModuleReferenceHandle.op_Explicit scope)
            ILScopeRef.Module(ILModuleRef.Create(reader.GetString moduleRef.Name, true, None))
        | _ -> ILScopeRef.Local

    typeRefOfPath (outermostScope 0 handle) (typeReferencePathAt 0 reader handle)
