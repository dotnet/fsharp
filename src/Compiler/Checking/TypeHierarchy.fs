// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module internal FSharp.Compiler.TypeHierarchy

open Internal.Utilities.Library
open Internal.Utilities.Library.Extras
open FSharp.Compiler.Text
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.Import
open FSharp.Compiler.Import.Nullness
open FSharp.Compiler.Features
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeOps
open FSharp.Compiler.TypedTreeOps.DebugPrint
#if !NO_TYPEPROVIDERS
#endif

//-------------------------------------------------------------------------
// Fold the hierarchy.
//  REVIEW: this code generalizes the iteration used below for member lookup.
//-------------------------------------------------------------------------

/// Get the base type of a type, taking into account type instantiations. Return None if the
/// type has no base type.
let GetSuperTypeOfType g amap m ty =
#if !NO_TYPEPROVIDERS
    let ty =
        match tryTcrefOfAppTy g ty with
        | ValueSome tcref when tcref.IsProvided -> stripTyEqns g ty
        | _ -> stripTyEqnsAndMeasureEqns g ty
#else
    let ty = stripTyEqnsAndMeasureEqns g ty
#endif

    let resBeforeNull =
        match metadataOfTy g ty with
#if !NO_TYPEPROVIDERS
        | ProvidedTypeMetadata info ->
            let st = info.ProvidedType
            let superOpt = st.PApplyOption((fun st -> match st.BaseType with null -> None | t -> Some t), m)
            match superOpt with
            | None -> None
            | Some super -> Some(ImportProvidedType amap m super)
#endif
        | ILTypeMetadata (TILObjectReprData(scoref, _, tdef)) ->
            let tinst = argsOfAppTy g ty
            match tdef.Extends.Value with
            | None -> None
            | Some ilTy ->   // 'inherit' can refer to a type which has nullable type arguments (e.g. List<string?>)
                let typeAttrs = AttributesFromIL(tdef.MetadataIndex,tdef.CustomAttrsStored)
                let nullness = {DirectAttributes = typeAttrs; Fallback = FromClass typeAttrs}
                Some (RescopeAndImportILType scoref amap m tinst nullness ilTy)

        | FSharpOrArrayOrByrefOrTupleOrExnTypeMetadata ->
            if isFSharpObjModelTy g ty || isFSharpExceptionTy g ty then
                let tcref = tcrefOfAppTy g ty
                Some (instType (mkInstForAppTy g ty) (superOfTycon g tcref.Deref))
            elif isArrayTy g ty then
                Some g.system_Array_ty
            elif isRefTy g ty && not (isObjTyAnyNullness g ty) then
                Some g.obj_ty_noNulls
            elif isStructTupleTy g ty then
                Some g.system_Value_ty
            elif isFSharpStructOrEnumTy g ty then
                if isFSharpEnumTy g ty then
                    Some g.system_Enum_ty
                else
                    Some g.system_Value_ty
            elif isStructAnonRecdTy g ty then
                Some g.system_Value_ty
            elif isAnonRecdTy g ty then
                Some g.obj_ty_noNulls
            elif isRecdTy g ty || isUnionTy g ty then
                Some g.obj_ty_noNulls
            else
                None

    match resBeforeNull with
    | Some superTy ->
        let nullness = nullnessOfTy g ty
        let superTyWithNull = addNullnessToTy nullness superTy
        Some superTyWithNull
    | None ->
        None

/// Make a type for System.Collections.Generic.IList<ty>
let mkSystemCollectionsGenericIListTy (g: TcGlobals) ty =
    TType_app(g.tcref_System_Collections_Generic_IList, [ty], g.knownWithoutNull)

/// Indicates whether we can skip interface types that lie outside the reference set
[<RequireQualifiedAccess>]
type SkipUnrefInterfaces = Yes | No

/// Import decodes an 8-tuple application into TType_tuple only when its last argument is already a tuple,
/// so a formal interface type that still contains one does not instantiate to what a per-use import yields.
let rec private containsUndecodedTupleTy g ty =
    match ty with
    | TType_app (tcref, tinst, _) ->
        tyconRefEq g tcref g.ref_tuple8_tcr
        || tyconRefEq g tcref g.struct_tuple8_tcr
        || List.exists (containsUndecodedTupleTy g) tinst
    | TType_tuple (_, tys) -> List.exists (containsUndecodedTupleTy g) tys
    | TType_fun (domainTy, rangeTy, _) -> containsUndecodedTupleTy g domainTy || containsUndecodedTupleTy g rangeTy
    | _ -> false

/// The interfaces of an IL type definition imported once with fresh type parameters, like
/// ImmediateInterfaceTypesOfFSharpTycon for F# types. ValueNone when they must be imported per use.
/// An unresolvable interface is not cached, so a later assembly load is seen on the next call.
/// tcref.Typars is not used: forcing it imports the constraint types, which may be unresolvable.
let private TryGetFormalInterfacesOfILTycon (amap: ImportMap) m scoref (tdef: ILTypeDef) (tcref: TyconRef) =
    match amap.ILInterfacesOfTyconCache.TryGetValue tcref.Stamp with
    | true, cached -> cached
    | _ ->
        let allImportable =
            tdef.Implements.Value |> List.forall (fun intf -> CanRescopeAndImportILType scoref amap m intf.Type)
        if not allImportable then
            ValueNone
        else
            let formalTypars = [ for gp in tdef.GenericParams -> Construct.NewRigidTypar gp.Name m ]
            let formalInst = generalizeTypars formalTypars
            let intfTys =
                [ for intf in tdef.Implements.Value -> RescopeAndImportILTypeSkipNullness scoref amap m formalInst intf.Type ]
            let cached =
                if intfTys |> List.exists (containsUndecodedTupleTy amap.g) then ValueNone
                else ValueSome (struct (formalTypars, intfTys))
            amap.ILInterfacesOfTyconCache.TryAdd(tcref.Stamp, cached) |> ignore
            cached

let GetImmediateInterfacesOfMetadataType g amap m skipUnref ty (tcref: TyconRef) tinst =
    [
        match metadataOfTy g ty with
#if !NO_TYPEPROVIDERS
        | ProvidedTypeMetadata info ->
            for intfTy in info.ProvidedType.PApplyArray((fun st -> st.GetInterfaces()), "GetInterfaces", m) do
                ImportProvidedType amap m intfTy
#endif
        | ILTypeMetadata (TILObjectReprData(scoref, _, tdef)) ->
            // ImportILType may fail for an interface if the assembly load set is incomplete and the interface
            // comes from another assembly. In this case we simply skip the interface:
            // if we don't skip it, then compilation will just fail here, and if type checking
            // succeeds with fewer non-dereferencable interfaces reported then it would have
            // succeeded with more reported. There are pathological corner cases where this
            // doesn't apply: e.g. for mscorlib interfaces like IComparable, but we can always
            // assume those are present.
            let checkNullness = g.langFeatureNullness && g.checkNullness
            // Name resolution can apply an enclosing type's arguments to a nested type that declares fewer
            // type parameters (see MakeNestedType), so the instantiation is not always well formed.
            let tinstMatchesTypars = List.length tinst = List.length tdef.GenericParams
            let formalIntfTys =
                if checkNullness || not tinstMatchesTypars then ValueNone
                else TryGetFormalInterfacesOfILTycon amap m scoref tdef tcref
            match formalIntfTys with
            | ValueSome (struct (formalTypars, formalIntfTys)) ->
                yield! instTypes (mkTyparInst formalTypars tinst) formalIntfTys
            | ValueNone ->
                for {Idx = attrsIdx; Type = intfTy; CustomAttrsStored = attrs} in tdef.Implements.Value do
                    if skipUnref = SkipUnrefInterfaces.No || CanRescopeAndImportILType scoref amap m intfTy then
                        if checkNullness then
                            let typeAttrs = AttributesFromIL(attrsIdx,attrs)
                            let nullness = {DirectAttributes = typeAttrs; Fallback = FromClass typeAttrs}
                            RescopeAndImportILType scoref amap m tinst nullness intfTy
                        else
                            RescopeAndImportILTypeSkipNullness scoref amap m tinst intfTy

        | FSharpOrArrayOrByrefOrTupleOrExnTypeMetadata ->
            for intfTy in tcref.ImmediateInterfaceTypesOfFSharpTycon do
               instType (mkInstForAppTy g ty) intfTy ]

/// Collect the set of immediate declared interface types for an F# type, but do not
/// traverse the type hierarchy to collect further interfaces.
//
// NOTE: Anonymous record types are not directly considered to implement IComparable,
// IComparable<T> or IEquatable<T>. This is because whether they support these interfaces depend on their
// constituent types, which may not yet be known in type inference.
let rec GetImmediateInterfacesOfType skipUnref g amap m ty =
    [
        match tryAppTy g ty with
        | ValueSome(tcref, tinst) ->
            // Check if this is a measure-annotated type
            match tcref.TypeReprInfo with
            | TMeasureableRepr reprTy ->
                yield! GetImmediateInterfacesOfMeasureAnnotatedType skipUnref g amap m ty reprTy
            | _ ->
                yield! GetImmediateInterfacesOfMetadataType g amap m skipUnref ty tcref tinst

        | ValueNone ->
            // For tuple types, func types, check if we can eliminate to a type with metadata.
            let tyWithMetadata = convertToTypeWithMetadataIfPossible g ty
            match tryAppTy g tyWithMetadata with
            | ValueSome (tcref, tinst) ->
                if isAnyTupleTy g ty then
                    yield! GetImmediateInterfacesOfMetadataType g amap m skipUnref tyWithMetadata tcref tinst
            | _ -> ()

        // .NET array types are considered to implement IList<T>
        if isArray1DTy g ty then
            mkSystemCollectionsGenericIListTy g (destArrayTy g ty)
    ]

// Report the interfaces supported by a measure-annotated type.
//
// For example, consider:
//
//     [<MeasureAnnotatedAbbreviation>]
//     type A<[<Measure>] 'm> = A
//
// This measure-annotated type is considered to support the interfaces on its representation type A,
// with the exception that
//
//   1. Rewrite the IComparable and IEquatable interfaces, so that
//    IComparable<A> --> IComparable<A<'m>>
//    IEquatable<A> --> IEquatable<A<'m>>
//
//   2. Omit any other interfaces that derive from IComparable and IEquatable interfaces
//
// This rule is conservative and only applies to IComparable and IEquatable interfaces.
//
// We also:
//   3. Omit any interfaces in System.Numerics, since pretty much none of them are adequate for units of measure
//      There are some exceptions, e.g. IAdditiveIdentity, but these are available3 by different routes in F# and for clarity
//      it is better to imply omit all
and GetImmediateInterfacesOfMeasureAnnotatedType skipUnref g amap m ty reprTy =
    [
        // Suppress any interfaces that derive from IComparable<_> or IEquatable<_>
        // Suppress any interfaces in System.Numerics, since none of them are adequate for units of measure
        for intfTy in GetImmediateInterfacesOfType skipUnref g amap m reprTy do
            if not (ExistsHeadTypeInInterfaceHierarchy g.system_GenericIComparable_tcref skipUnref g amap m intfTy) &&
               not (ExistsHeadTypeInInterfaceHierarchy g.system_GenericIEquatable_tcref skipUnref g amap m intfTy) &&
               not (ExistsSystemNumericsTypeInInterfaceHierarchy skipUnref g amap m intfTy) then
                intfTy

        // NOTE: we should really only report the IComparable<A<'m>> interface for measure-annotated types
        // if the original type supports IComparable<A> somewhere in the hierarchy, likewise IEquatable<A<'m>>.
        //
        // However since F# 2.0 we have always reported these interfaces for all measure-annotated types.

        //if ExistsInInterfaceHierarchy (typeEquiv g (mkAppTy g.system_GenericIComparable_tcref [reprTy])) skipUnref g amap m ty then
        mkWoNullAppTy g.system_GenericIComparable_tcref [ty]

        //if ExistsInInterfaceHierarchy (typeEquiv g (mkAppTy g.system_GenericIEquatable_tcref [reprTy])) skipUnref g amap m ty then
        mkWoNullAppTy g.system_GenericIEquatable_tcref [ty]
    ]

// Check for any System.Numerics type in the interface hierarchy
and ExistsSystemNumericsTypeInInterfaceHierarchy skipUnref g amap m ity =
    ExistsInInterfaceHierarchy
        (fun ity2 ->
            match ity2 with
            | AppTy g (tcref,_) ->
                match tcref.CompilationPath.AccessPath with
                | [("System", _); ("Numerics", _)] -> true
                | _ -> false
            | _ -> false)
        skipUnref g amap m ity

// Check for IComparable<A>, IEquatable<A> and interfaces that derive from these
and ExistsHeadTypeInInterfaceHierarchy target skipUnref g amap m intfTy =
    ExistsInInterfaceHierarchy (function AppTy g (tcref,_) -> tyconRefEq g tcref target | _ -> false) skipUnref g amap m intfTy

// Check for IComparable<A>, IEquatable<A> and interfaces that derive from these
and ExistsInInterfaceHierarchy p skipUnref g amap m intfTy =
    match intfTy with
    | AppTy g (tcref, tinst) ->
        p intfTy ||
        (GetImmediateInterfacesOfMetadataType g amap m skipUnref intfTy tcref tinst
         |> List.exists (ExistsInInterfaceHierarchy p skipUnref g amap m))
    | _ -> false

/// Indicates whether we should visit multiple instantiations of the same generic interface or not
[<RequireQualifiedAccess>]
type AllowMultiIntfInstantiations = Yes | No

/// Traverse the type hierarchy, e.g. f D (f C (f System.Object acc)).
/// Visit base types and interfaces first.
let FoldHierarchyOfTypeAux followInterfaces allowMultiIntfInst skipUnref visitor g amap m ty acc =
    let rec loop ndeep ty (visitedTycon, visited: TyconRefMultiMap<_>, acc as state) =

        let tcrefOpt = tryTcrefOfAppTy g ty

        let seenThisTycon =
            match tcrefOpt with
            | ValueSome tcref -> Set.contains tcref.Stamp visitedTycon
            | _ -> false

        // Do not visit the same type twice. Could only be doing this if we've seen this tycon
        if seenThisTycon && (match tcrefOpt with ValueSome tcref -> ListInline.exists (typeEquiv g ty) (visited.Find tcref) | ValueNone -> false) then state else

        // Do not visit the same tycon twice, e.g. I<int> and I<string>, collect I<int> only, unless directed to allow this
        if seenThisTycon && allowMultiIntfInst = AllowMultiIntfInstantiations.No then state else

        let state =
            match tcrefOpt with
            | ValueSome tcref ->
                let visitedTycon = Set.add tcref.Stamp visitedTycon
                visitedTycon, visited.Add (tcref, ty), acc
            | _ ->
                state

        if ndeep > 100 then (errorR(Error((FSComp.SR.recursiveClassHierarchy (RichText.mkText (showType ty))), m)); (visitedTycon, visited, acc)) else
        // Local 'loop' is passed as a lambda, not 'loop (ndeep+1)': InlineIfLambda then inlines it instead of allocating it as a closure.
        let visitedTycon, visited, acc =
            if isInterfaceTy g ty then
                ListInline.foldBack
                   (fun ity st -> loop (ndeep+1) ity st)
                   (GetImmediateInterfacesOfType skipUnref g amap m ty)
                      (loop ndeep g.obj_ty_noNulls state)
            else
                match tryDestTyparTy g ty with
                | ValueSome tp ->
                    let state = loop (ndeep+1) g.obj_ty_noNulls state
                    List.foldBack
                        (fun x vacc ->
                          match x with
                          | TyparConstraint.MayResolveMember _
                          | TyparConstraint.DefaultsTo _
                          | TyparConstraint.SupportsComparison _
                          | TyparConstraint.SupportsEquality _
                          | TyparConstraint.IsEnum _
                          | TyparConstraint.IsDelegate _
                          | TyparConstraint.SupportsNull _
                          | TyparConstraint.NotSupportsNull _
                          | TyparConstraint.IsNonNullableStruct _
                          | TyparConstraint.IsUnmanaged _
                          | TyparConstraint.AllowsRefStruct _
                          | TyparConstraint.IsReferenceType _
                          | TyparConstraint.SimpleChoice _
                          | TyparConstraint.RequiresDefaultConstructor _ -> vacc
                          | TyparConstraint.CoercesTo(cty, _) ->
                                  loop (ndeep + 1)  cty vacc)
                        tp.Constraints
                        state
                | _ ->
                    let state =
                        if followInterfaces then
                            ListInline.foldBack
                              (fun ity st -> loop (ndeep+1) ity st)
                              (GetImmediateInterfacesOfType skipUnref g amap m ty)
                              state
                        else
                            state
                    let state =
                        Option.foldBack
                          (fun sty st -> loop (ndeep+1) sty st)
                          (GetSuperTypeOfType g amap m ty)
                          state
                    state
        let acc = visitor ty acc
        (visitedTycon, visited, acc)
    loop 0 ty (Set.empty, TyconRefMultiMap<_>.Empty, acc)  |> p33

/// Fold, do not follow interfaces (unless the type is itself an interface)
let FoldPrimaryHierarchyOfType f g amap m allowMultiIntfInst ty acc =
    FoldHierarchyOfTypeAux false allowMultiIntfInst SkipUnrefInterfaces.No f g amap m ty acc

/// Fold, following interfaces. Skipping interfaces that lie outside the referenced assembly set is allowed.
let FoldEntireHierarchyOfType f g amap m allowMultiIntfInst ty acc =
    FoldHierarchyOfTypeAux true allowMultiIntfInst SkipUnrefInterfaces.Yes f g amap m ty acc

/// Iterate, following interfaces. Skipping interfaces that lie outside the referenced assembly set is allowed.
let IterateEntireHierarchyOfType f g amap m allowMultiIntfInst ty =
    FoldHierarchyOfTypeAux true allowMultiIntfInst SkipUnrefInterfaces.Yes (fun ty () -> f ty) g amap m ty ()

/// Search for one element satisfying a predicate, following interfaces
let ExistsInEntireHierarchyOfType f g amap m allowMultiIntfInst ty =
    FoldHierarchyOfTypeAux true allowMultiIntfInst SkipUnrefInterfaces.Yes (fun ty acc -> acc || f ty ) g amap m ty false

/// Search for one element where a function returns a 'Some' result, following interfaces
let SearchEntireHierarchyOfType f g amap m ty =
    FoldHierarchyOfTypeAux true AllowMultiIntfInstantiations.Yes SkipUnrefInterfaces.Yes
        (fun ty acc ->
            match acc with
            | None -> if f ty then Some ty else None
            | Some _ -> acc)
        g amap m ty None

/// Get all super types of the type, including the type itself
let AllSuperTypesOfType g amap m allowMultiIntfInst ty =
    FoldHierarchyOfTypeAux true allowMultiIntfInst SkipUnrefInterfaces.No (ListSet.insert (typeEquiv g)) g amap m ty []

/// Get all interfaces of a type, including the type itself if it is an interface
let AllInterfacesOfType g amap m allowMultiIntfInst ty =
    AllSuperTypesOfType g amap m allowMultiIntfInst ty |> List.filter (isInterfaceTy g)

/// Check if two types have the same nominal head type
let HaveSameHeadType g ty1 ty2 =
    match tryTcrefOfAppTy g ty1 with
    | ValueSome tcref1 ->
        match tryTcrefOfAppTy g ty2 with
        | ValueSome tcref2 -> tyconRefEq g tcref1 tcref2
        | _ -> false
    | _ -> false

/// Check if a type has a particular head type
let HasHeadType g tcref ty2 =
    match tryTcrefOfAppTy g ty2 with
    | ValueSome tcref2 -> tyconRefEq g tcref tcref2
    | ValueNone -> false

/// Check if a type exists somewhere in the hierarchy which has the same head type as the given type (note, the given type need not have a head type at all)
let ExistsSameHeadTypeInHierarchy g amap m typeToSearchFrom typeToLookFor =
    ExistsInEntireHierarchyOfType (HaveSameHeadType g typeToLookFor)  g amap m AllowMultiIntfInstantiations.Yes typeToSearchFrom

/// Check if a type exists somewhere in the hierarchy which has the given head type.
let ExistsHeadTypeInEntireHierarchy g amap m typeToSearchFrom tcrefToLookFor =
    ExistsInEntireHierarchyOfType (HasHeadType g tcrefToLookFor) g amap m AllowMultiIntfInstantiations.Yes typeToSearchFrom

/// Read an Abstract IL type from metadata and convert to an F# type.
let ImportILTypeFromMetadata amap m scoref tinst minst nullnessSource ilTy =
    RescopeAndImportILType scoref amap m (tinst@minst) nullnessSource ilTy

/// Read an Abstract IL type from metadata and convert to an F# type, ignoring nullness checking.
let ImportILTypeFromMetadataSkipNullness amap m scoref tinst minst ilTy =
    RescopeAndImportILTypeSkipNullness scoref amap m (tinst@minst) ilTy

/// Read an Abstract IL type from metadata, including any attributes that may affect the type itself, and convert to an F# type.
let ImportILTypeFromMetadataWithAttributes amap m scoref tinst minst nullnessSource ilTy =
    let ty = RescopeAndImportILType scoref amap m (tinst@minst) nullnessSource ilTy

    // If the type is a byref and one of attributes from a return, parameter or field has
    // - a `IsReadOnlyAttribute` - it's an inref
    // - a `RequiresLocationAttribute` (in which case it's a `ref readonly`) which we treat as inref,
    // latter is an ad-hoc fix for https://github.com/dotnet/runtime/issues/94317.
    let (AttributesFromIL(_, storedAttrs)) = nullnessSource.DirectAttributes

    if isByrefTy amap.g ty
       && (storedAttrs.HasWellKnownAttribute(amap.g, WellKnownILAttributes.IsReadOnlyAttribute)
           || storedAttrs.HasWellKnownAttribute(amap.g, WellKnownILAttributes.RequiresLocationAttribute)) then
        mkInByrefTy amap.g (destByrefTy amap.g ty)
    else
        ty

/// Get the parameter type of an IL method.
let ImportParameterTypeFromMetadata amap m nullnessSource ilTy scoref tinst mist =
    ImportILTypeFromMetadataWithAttributes amap m scoref tinst mist nullnessSource ilTy

/// Get the return type of an IL method, taking into account instantiations for type, return attributes and method generic parameters, and
/// translating 'void' to 'None'.
let ImportReturnTypeFromMetadata amap m nullnessSource ilTy scoref tinst minst =
    match ilTy with
    | ILType.Void -> None
    | retTy -> Some(ImportILTypeFromMetadataWithAttributes amap m scoref tinst minst nullnessSource retTy )


/// Copy constraints.  If the constraint comes from a type parameter associated
/// with a type constructor then we are simply renaming type variables.  If it comes
/// from a generic method in a generic class (e.g. ty.M<_>) then we may be both substituting the
/// instantiation associated with 'ty' as well as copying the type parameters associated with
/// M and instantiating their constraints
///
/// Note: this now looks identical to constraint instantiation.

let CopyTyparConstraints (traitCtxt: ITraitContext option) m tprefInst (tporig: Typar) =
    tporig.Constraints
    // F# does not have escape analysis for authoring 'allows ref struct' generic code. Therefore, typar is not copied, can only come from C# authored code
    |> List.filter (fun tp -> match tp with | TyparConstraint.AllowsRefStruct _ -> false | _ -> true)
    |> List.map (fun tpc ->
           match tpc with
           | TyparConstraint.CoercesTo(ty, _) ->
               TyparConstraint.CoercesTo (instType tprefInst ty, m)
           | TyparConstraint.DefaultsTo(priority, ty, _) ->
               TyparConstraint.DefaultsTo (priority, instType tprefInst ty, m)
           | TyparConstraint.SupportsNull _ ->
               TyparConstraint.SupportsNull m
           | TyparConstraint.IsEnum (underlyingTy, _) ->
               TyparConstraint.IsEnum (instType tprefInst underlyingTy, m)
           | TyparConstraint.SupportsComparison _ ->
               TyparConstraint.SupportsComparison m
           | TyparConstraint.NotSupportsNull _ ->
               TyparConstraint.NotSupportsNull m
           | TyparConstraint.SupportsEquality _ ->
               TyparConstraint.SupportsEquality m
           | TyparConstraint.IsDelegate(argTys, retTy, _) ->
               TyparConstraint.IsDelegate (instType tprefInst argTys, instType tprefInst retTy, m)
           | TyparConstraint.IsNonNullableStruct _ ->
               TyparConstraint.IsNonNullableStruct m
           | TyparConstraint.IsUnmanaged _ ->
               TyparConstraint.IsUnmanaged m
           | TyparConstraint.AllowsRefStruct _ -> failwith "impossible, filtered above"
           | TyparConstraint.IsReferenceType _ ->
               TyparConstraint.IsReferenceType m
           | TyparConstraint.SimpleChoice (tys, _) ->
               TyparConstraint.SimpleChoice (List.map (instType tprefInst) tys, m)
           | TyparConstraint.RequiresDefaultConstructor _ ->
               TyparConstraint.RequiresDefaultConstructor m
           | TyparConstraint.MayResolveMember(traitInfo, _) ->
               let traitInfo = instTrait tprefInst traitInfo
               let traitInfo =
                   match traitCtxt, traitInfo with
                   | Some _, TTrait(a, b, c, d, e, f, g, None) -> TTrait(a, b, c, d, e, f, g, traitCtxt)
                   | _ -> traitInfo
               TyparConstraint.MayResolveMember (traitInfo, m))

/// The constraints for each typar copied from another typar can only be fixed up once
/// we have generated all the new constraints, e.g. f<A :> List<B>, B :> List<A>> ...
let FixupNewTypars (traitCtxt: ITraitContext option) m (formalEnclosingTypars: Typars) (tinst: TType list) (tpsorig: Typars) (tps: Typars) =
    // Checks.. These are defensive programming against early reported errors.
    let n0 = formalEnclosingTypars.Length
    let n1 = tinst.Length
    let n2 = tpsorig.Length
    let n3 = tps.Length
    if n0 <> n1 then error(Error(FSComp.SR.tcInvalidTypeArgumentCount(n0, n1), m))
    if n2 <> n3 then error(Error(FSComp.SR.tcInvalidTypeArgumentCount(n2, n3), m))

    // The real code..
    let renaming, tptys = mkTyparToTyparRenaming tpsorig tps
    let tprefInst = mkTyparInst formalEnclosingTypars tinst @ renaming
    (tpsorig, tps) ||> List.iter2 (fun tporig tp -> tp.SetConstraints (CopyTyparConstraints traitCtxt m tprefInst tporig))
    renaming, tptys
