module internal FSharp.Compiler.HotReload.MemberSignatures

open Internal.Utilities.Library
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeOps

[<RequireQualifiedAccess>]
[<StructuralEquality; StructuralComparison>]
type RuntimeTypeIdentity =
    | NamedType of fullName: string * genericArguments: RuntimeTypeIdentity list
    | ArrayType of rank: int * elementType: RuntimeTypeIdentity
    | ByRefType of elementType: RuntimeTypeIdentity
    | PointerType of elementType: RuntimeTypeIdentity
    | FunctionPointerType of returnType: RuntimeTypeIdentity * argumentTypes: RuntimeTypeIdentity list
    | TypeVariable of ordinal: int
    | VoidType

type MemberSignature =
    {
        ParameterTypes: RuntimeTypeIdentity list
        ReturnType: RuntimeTypeIdentity
    }

let private runtimeNamedTypeIdentity (typeName: string) (args: RuntimeTypeIdentity list) =
    RuntimeTypeIdentity.NamedType(typeName, args)

let rec private tryTypeIdentityFromTType (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (ty: TType) : RuntimeTypeIdentity option =
    let ty = stripTyEqnsAndMeasureEqns g ty

    let tryEncodeGenericArgs (args: TType list) =
        let encoded =
            args
            |> List.filter (function
                | TType_measure _ -> false
                | _ -> true)
            |> List.map (tryTypeIdentityFromTType g typarOrdinals)

        if encoded |> List.exists Option.isNone then
            None
        else
            Some(encoded |> List.choose id)

    match ty with
    | TType_forall(typars, bodyTy) when List.forall (fun (typar: Typar) -> typar.IsErased) typars ->
        tryTypeIdentityFromTType g typarOrdinals bodyTy
    | TType_forall _ -> None
    | _ when isVoidTy g ty -> Some RuntimeTypeIdentity.VoidType
    | _ when isArrayTy g ty ->
        let rank = rankOfArrayTy g ty
        let elementType = destArrayTy g ty

        tryTypeIdentityFromTType g typarOrdinals elementType
        |> Option.map (fun elementIdentity -> RuntimeTypeIdentity.ArrayType(rank, elementIdentity))
    | _ when isByrefTy g ty ->
        let elementType = destByrefTy g ty

        tryTypeIdentityFromTType g typarOrdinals elementType
        |> Option.map RuntimeTypeIdentity.ByRefType
    | _ when isNativePtrTy g ty ->
        // Generic native pointers erase to native int in method signatures.
        let elementType = destNativePtrTy g ty

        if (freeInTypes CollectTypars [ elementType ]).FreeTypars.IsEmpty then
            tryTypeIdentityFromTType g typarOrdinals elementType
            |> Option.map RuntimeTypeIdentity.PointerType
        else
            None
    | TType_app(tcref, tinst, _) ->
        // Independent compilations have distinct intrinsic type references. Their IL representation stays stable.
        match tcref.CompiledRepresentation, tinst with
        | CompiledTypeRepr.ILAsmOpen(ILType.Array(shape, ILType.TypeVar 0us)), [ elementType ] ->
            tryTypeIdentityFromTType g typarOrdinals elementType
            |> Option.map (fun elementIdentity -> RuntimeTypeIdentity.ArrayType(shape.Rank, elementIdentity))
        | CompiledTypeRepr.ILAsmOpen(ILType.Byref(ILType.TypeVar 0us)), elementType :: _ ->
            tryTypeIdentityFromTType g typarOrdinals elementType
            |> Option.map RuntimeTypeIdentity.ByRefType
        | CompiledTypeRepr.ILAsmOpen(ILType.Value typeSpec), [ elementType ] when
            typeSpec.TypeRef.FullName = "System.IntPtr"
            && tcref.LogicalName = g.nativeptr_tcr.LogicalName
            ->
            if (freeInTypes CollectTypars [ elementType ]).FreeTypars.IsEmpty then
                tryTypeIdentityFromTType g typarOrdinals elementType
                |> Option.map RuntimeTypeIdentity.PointerType
            else
                None
        | _ ->
            try
                let fullName = tcref.CompiledRepresentationForNamedType.FullName
                tryEncodeGenericArgs tinst |> Option.map (runtimeNamedTypeIdentity fullName)
            with RecoverableException _ ->
                None
    | TType_anon(anonInfo, tys) ->
        tryEncodeGenericArgs tys
        |> Option.map (runtimeNamedTypeIdentity anonInfo.ILTypeRef.FullName)
    | TType_tuple(tupInfo, tys) -> tryTypeIdentityFromTType g typarOrdinals (mkCompiledTupleTy g (evalTupInfoIsStruct tupInfo) tys)
    | TType_fun(domainTy, rangeTy, _) ->
        match tryTypeIdentityFromTType g typarOrdinals domainTy, tryTypeIdentityFromTType g typarOrdinals rangeTy with
        | Some domainIdentity, Some rangeIdentity ->
            Some(runtimeNamedTypeIdentity "Microsoft.FSharp.Core.FSharpFunc`2" [ domainIdentity; rangeIdentity ])
        | _ -> None
    | TType_ucase _ -> None
    | TType_var(typar, _) ->
        Map.tryFind typar.Stamp typarOrdinals
        |> Option.map RuntimeTypeIdentity.TypeVariable
    | TType_measure _ -> None

let private tryGetMethodTyparOrdinals (g: TcGlobals) (var: Val) =
    var.ValReprInfo
    |> Option.map (fun valReprInfo ->
        let numEnclosingTypars = CountEnclosingTyparsOfActualParentOfVal var

        let tps, _, _, _, _ =
            GetValReprTypeInCompiledForm g valReprInfo numEnclosingTypars var.Type var.Range

        // TypeReprEnv.Add omits erased typars.
        tps
        |> List.filter (fun typar -> not typar.IsErased)
        |> List.mapi (fun ordinal typar -> typar.Stamp, ordinal)
        |> Map.ofList)

let private tryGetParameterTypeIdentities (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (var: Val) =
    let parameterTypes =
        match var.MemberInfo, var.ValReprInfo with
        | Some _, Some valReprInfo when var.IsExtensionMember ->
            let numEnclosingTypars = CountEnclosingTyparsOfActualParentOfVal var

            let _, _, argInfos, _, _ =
                GetValReprTypeInCompiledForm g valReprInfo numEnclosingTypars var.Type var.Range

            argInfos |> List.concat |> List.map fst
        | Some _, _ -> ArgInfosOfMember g (mkLocalValRef var) |> List.concat |> List.map fst
        | None, Some valReprInfo ->
            let _, _, argInfos, _, _ =
                GetValReprTypeInCompiledForm g valReprInfo 0 var.Type var.Range

            argInfos |> List.concat |> List.map fst
        | None, None -> []

    let encoded = parameterTypes |> List.map (tryTypeIdentityFromTType g typarOrdinals)

    if encoded |> List.forall Option.isSome then
        Some(encoded |> List.choose id)
    else
        None

let private tryGetReturnTypeIdentity (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (var: Val) =
    if var.IsConstructor || var.IsClassConstructor then
        Some RuntimeTypeIdentity.VoidType
    else
        match var.ValReprInfo with
        | Some valReprInfo ->
            let numEnclosingTypars = CountEnclosingTyparsOfActualParentOfVal var

            let _, _, _, returnTy, _ =
                GetValReprTypeInCompiledForm g valReprInfo numEnclosingTypars var.Type var.Range

            match returnTy with
            | None -> Some RuntimeTypeIdentity.VoidType
            | Some ty ->
                // Independent compilations can use different unit tycon references.
                match tryTypeIdentityFromTType g typarOrdinals ty with
                | Some(RuntimeTypeIdentity.NamedType(unitName, [])) when unitName = "Microsoft.FSharp.Core.Unit" ->
                    Some RuntimeTypeIdentity.VoidType
                | other -> other
        | None -> None

let rec ilTypeIdentity (ilType: ILType) : RuntimeTypeIdentity =
    match ilType with
    | ILType.Void -> RuntimeTypeIdentity.VoidType
    | ILType.Array(ILArrayShape shape, elementType) -> RuntimeTypeIdentity.ArrayType(shape.Length, ilTypeIdentity elementType)
    | ILType.Value typeSpec
    | ILType.Boxed typeSpec -> RuntimeTypeIdentity.NamedType(typeSpec.TypeRef.FullName, typeSpec.GenericArgs |> List.map ilTypeIdentity)
    | ILType.Ptr elementType -> RuntimeTypeIdentity.PointerType(ilTypeIdentity elementType)
    | ILType.Byref elementType -> RuntimeTypeIdentity.ByRefType(ilTypeIdentity elementType)
    | ILType.FunctionPointer signature ->
        RuntimeTypeIdentity.FunctionPointerType(ilTypeIdentity signature.ReturnType, signature.ArgTypes |> List.map ilTypeIdentity)
    | ILType.TypeVar index -> RuntimeTypeIdentity.TypeVariable(int index)
    | ILType.Modified(_, _, innerType) -> ilTypeIdentity innerType

let tryMemberSignature (g: TcGlobals) (var: Val) =
    match tryGetMethodTyparOrdinals g var with
    | None -> ValueNone
    | Some typarOrdinals ->
        match tryGetParameterTypeIdentities g typarOrdinals var, tryGetReturnTypeIdentity g typarOrdinals var with
        | Some parameterTypes, Some returnType ->
            ValueSome
                {
                    ParameterTypes = parameterTypes
                    ReturnType = returnType
                }
        | _ -> ValueNone

let valsByStamp (CheckedAssemblyAfterOptimization files) =
    files
    |> Seq.collect (fun file ->
        let (CheckedImplFile(contents = contents)) = file.ImplFile
        allValsOfModDef contents)
    |> Seq.map (fun var -> var.Stamp, var)
    |> Map.ofSeq
