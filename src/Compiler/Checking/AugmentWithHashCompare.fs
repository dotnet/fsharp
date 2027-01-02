// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

///  Generate the hash/compare functions we add to user-defined types by default.
module internal FSharp.Compiler.AugmentTypeDefinitions

open Internal.Utilities.Library
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.AccessibilityLogic
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.InfoReader
open FSharp.Compiler.Syntax
open FSharp.Compiler.Xml
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeOps
open FSharp.Compiler.TypeHierarchy

let mkIComparableCompareToSlotSig (g: TcGlobals) =
    TSlotSig("CompareTo", g.mk_IComparable_ty, [], [], [ [ TSlotParam(Some("obj"), g.obj_ty_withNulls, false, false, false, []) ] ], Some g.int_ty)

let mkGenericIComparableCompareToSlotSig (g: TcGlobals) ty =
    TSlotSig(
        "CompareTo",
        (mkWoNullAppTy g.system_GenericIComparable_tcref [ ty ]),
        [],
        [],
        [ [ TSlotParam(Some("obj"), ty, false, false, false, []) ] ],
        Some g.int_ty
    )

let mkIStructuralComparableCompareToSlotSig (g: TcGlobals) =
    TSlotSig(
        "CompareTo",
        g.mk_IStructuralComparable_ty,
        [],
        [],
        [
            [
                TSlotParam(None, (mkRefTupledTy g [ g.obj_ty_withNulls; g.IComparer_ty ]), false, false, false, [])
            ]
        ],
        Some g.int_ty
    )

let mkGenericIEquatableEqualsSlotSig (g: TcGlobals) ty =
    TSlotSig(
        "Equals",
        (mkWoNullAppTy g.system_GenericIEquatable_tcref [ ty ]),
        [],
        [],
        [ [ TSlotParam(Some("obj"), ty, false, false, false, []) ] ],
        Some g.bool_ty
    )

let mkIStructuralEquatableEqualsSlotSig (g: TcGlobals) =
    TSlotSig(
        "Equals",
        g.mk_IStructuralEquatable_ty,
        [],
        [],
        [
            [
                TSlotParam(None, (mkRefTupledTy g [ g.obj_ty_withNulls; g.IEqualityComparer_ty ]), false, false, false, [])
            ]
        ],
        Some g.bool_ty
    )

let mkIStructuralEquatableGetHashCodeSlotSig (g: TcGlobals) =
    TSlotSig(
        "GetHashCode",
        g.mk_IStructuralEquatable_ty,
        [],
        [],
        [ [ TSlotParam(None, g.IEqualityComparer_ty, false, false, false, []) ] ],
        Some g.int_ty
    )

let mkGetHashCodeSlotSig (g: TcGlobals) =
    TSlotSig("GetHashCode", g.obj_ty_noNulls, [], [], [ [] ], Some g.int_ty)

let mkEqualsSlotSig (g: TcGlobals) =
    TSlotSig("Equals", g.obj_ty_noNulls, [], [], [ [ TSlotParam(Some("obj"), g.obj_ty_withNulls, false, false, false, []) ] ], Some g.bool_ty)

let mkToStringSlotSig (g: TcGlobals) =
    TSlotSig("ToString", g.obj_ty_noNulls, [], [], [ [] ], Some g.string_ty)

//-------------------------------------------------------------------------
// Helpers associated with code-generation of comparison/hash augmentations
//-------------------------------------------------------------------------

let mkThisTy g ty =
    if isStructTy g ty then mkByrefTy g ty else ty

let mkCompareObjTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g g.obj_ty_withNulls g.int_ty)

let mkCompareTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g ty g.int_ty)

let mkCompareWithComparerTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g (mkRefTupledTy g [ g.obj_ty_withNulls; g.IComparer_ty ]) g.int_ty)

let mkEqualsObjTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g g.obj_ty_withNulls g.bool_ty)

let mkEqualsTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g ty g.bool_ty)

let mkEqualsWithComparerTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g (mkRefTupledTy g [ g.obj_ty_withNulls; g.IEqualityComparer_ty ]) g.bool_ty)

let mkEqualsWithComparerTyExact g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g (mkRefTupledTy g [ ty; g.IEqualityComparer_ty ]) g.bool_ty)

let mkHashTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g g.unit_ty g.int_ty)

let mkToStringTy (g: TcGlobals, ty: TType) =
    mkFunTy g (mkThisTy g ty) (mkFunTy g g.unit_ty g.string_ty)

let mkHashWithComparerTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g g.IEqualityComparer_ty g.int_ty)

let mkIsCaseTy g ty =
    mkFunTy g (mkThisTy g ty) (mkFunTy g g.unit_ty g.bool_ty)

//-------------------------------------------------------------------------
// Polymorphic comparison
//-------------------------------------------------------------------------

let mkRelBinOp (g: TcGlobals) op m e1 e2 =
    mkAsmExpr ([ op ], [], [ e1; e2 ], [ g.bool_ty ], m)

let mkClt g m e1 e2 = mkRelBinOp g AI_clt m e1 e2

let mkCgt g m e1 e2 = mkRelBinOp g AI_cgt m e1 e2

//-------------------------------------------------------------------------
// REVIEW: make this a .constrained call, not a virtual call.
//-------------------------------------------------------------------------

// for creating and using GenericComparer objects and for creating and using
// IStructuralComparable objects (Eg, Calling CompareTo(obj o, IComparer comp))

let mkILLangPrimTy (g: TcGlobals) =
    mkILNonGenericBoxedTy g.tcref_LanguagePrimitives.CompiledRepresentationForNamedType

let mkILCallGetComparer (g: TcGlobals) m =
    let ty =
        mkILNonGenericBoxedTy g.tcref_System_Collections_IComparer.CompiledRepresentationForNamedType

    let mspec =
        mkILNonGenericStaticMethSpecInTy (mkILLangPrimTy g, "get_GenericComparer", [], ty)

    mkAsmExpr ([ mkNormalCall mspec ], [], [], [ g.IComparer_ty ], m)

let mkILCallGetEqualityComparer (g: TcGlobals) m =
    let ty =
        mkILNonGenericBoxedTy g.tcref_System_Collections_IEqualityComparer.CompiledRepresentationForNamedType

    let mspec =
        mkILNonGenericStaticMethSpecInTy (mkILLangPrimTy g, "get_GenericEqualityComparer", [], ty)

    mkAsmExpr ([ mkNormalCall mspec ], [], [], [ g.IEqualityComparer_ty ], m)

let mkThisVar g m ty = mkCompGenLocal m "this" (mkThisTy g ty)

let mkShl g m acce n =
    mkAsmExpr ([ AI_shl ], [], [ acce; mkInt g m n ], [ g.int_ty ], m)

let mkShr g m acce n =
    mkAsmExpr ([ AI_shr ], [], [ acce; mkInt g m n ], [ g.int_ty ], m)

let mkAdd (g: TcGlobals) m e1 e2 =
    mkAsmExpr ([ AI_add ], [], [ e1; e2 ], [ g.int_ty ], m)

let mkAddToHashAcc g m e accv acce =
    mkValSet m accv (mkAdd g m (mkInt g m 0x9e3779b9) (mkAdd g m e (mkAdd g m (mkShl g m acce 6) (mkShr g m acce 2))))

let mkCombineHashGenerators g m exprs accv acce =
    (acce, exprs)
    ||> List.fold (fun tm e -> mkCompGenSequential m (mkAddToHashAcc g m e accv acce) tm)

//-------------------------------------------------------------------------
// Build comparison functions for union, record and exception types.
//-------------------------------------------------------------------------

let mkThatAddrLocal g m ty = mkCompGenLocal m "obj" (mkThisTy g ty)

let mkThatAddrLocalIfNeeded g m tcve ty =
    if isStructTy g ty then
        let thataddrv, thataddre = mkCompGenLocal m "obj" (mkThisTy g ty)
        Some thataddrv, thataddre
    else
        None, tcve

let mkThisVarThatVar g m ty =
    let thisv, thise = mkThisVar g m ty
    let thataddrv, thataddre = mkThatAddrLocal g m ty
    thisv, thataddrv, thise, thataddre

let mkThatVarBind g m ty thataddrv expr =
    if isStructTy g ty then
        let thatv2, _ = mkMutableCompGenLocal m "obj" ty
        thatv2, mkCompGenLet m thataddrv (mkValAddr m false (mkLocalValRef thatv2)) expr
    else
        thataddrv, expr

let mkBindThatAddr g m ty thataddrv thatv thate expr =
    if isStructTy g ty then
        // let thataddrv = &thatv
        mkCompGenLet m thataddrv (mkValAddr m false (mkLocalValRef thatv)) expr
    else
        // let thataddrv = that
        mkCompGenLet m thataddrv thate expr

let mkBindThatAddrIfNeeded m thataddrvOpt thatv expr =
    match thataddrvOpt with
    | None -> expr
    | Some thataddrv ->
        // let thataddrv = &thatv
        mkCompGenLet m thataddrv (mkValAddr m false (mkLocalValRef thatv)) expr

let mkCompareTestConjuncts g m exprs =
    match List.tryFrontAndBack exprs with
    | None -> mkZero g m
    | Some(a, b) ->
        (a, b)
        ||> List.foldBack (fun e acc ->
            let nv, ne = mkCompGenLocal m "n" g.int_ty

            mkCompGenLet
                m
                nv
                e
                (mkCond
                    DebugPointAtBinding.NoneAtSticky
                    m
                    g.int_ty
                    (mkClt g m ne (mkZero g m))
                    ne
                    (mkCond DebugPointAtBinding.NoneAtSticky m g.int_ty (mkCgt g m ne (mkZero g m)) ne acc)))

let mkEqualsTestConjuncts g m exprs =
    match List.tryFrontAndBack exprs with
    | None -> mkOne g m
    | Some(a, b) -> List.foldBack (fun e acc -> mkCond DebugPointAtBinding.NoneAtSticky m g.bool_ty e acc (mkFalse g m)) a b

let mkMinimalTy (g: TcGlobals) (tcref: TyconRef) =
    if tcref.Deref.IsFSharpException then
        [], g.exn_ty
    else
        generalizeTyconRef g tcref

// check for nulls
let mkBindNullComparison g m thise thate expr =
    let expr = mkNonNullCond g m g.int_ty thate expr (mkOne g m)

    let expr =
        mkNonNullCond g m g.int_ty thise expr (mkNonNullCond g m g.int_ty thate (mkMinusOne g m) (mkZero g m))

    expr

let mkBindThisNullEquals g m thise thate expr =
    let expr =
        mkNonNullCond g m g.bool_ty thise expr (mkNonNullCond g m g.int_ty thate (mkFalse g m) (mkTrue g m))

    expr

let mkBindThatNullEquals g m thise thate expr =
    let expr = mkNonNullCond g m g.bool_ty thate expr (mkFalse g m)
    let expr = mkBindThisNullEquals g m thise thate expr
    expr

let mkBindNullHash g m thise expr =
    let expr = mkNonNullCond g m g.int_ty thise expr (mkZero g m)
    expr

/// Build the comparison implementation for a record type
let mkRecdCompare g tcref (tycon: Tycon) =
    let m = tycon.Range
    let fields = tycon.AllInstanceFieldsAsList
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thataddrv, thise, thataddre = mkThisVarThatVar g m ty
    let compe = mkILCallGetComparer g m

    let mkTest (fspec: RecdField) =
        let fref = tcref.MakeNestedRecdFieldRef fspec
        let m = fref.Range

        mkCallGenericComparisonWithComparerOuter
            g
            m
            fspec.FormalType
            compe
            (mkRecdFieldGetViaExprAddr (thise, fref, tinst, m))
            (mkRecdFieldGetViaExprAddr (thataddre, fref, tinst, m))

    let expr = mkCompareTestConjuncts g m (List.map mkTest fields)

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindNullComparison g m thise thataddre expr

    let thatv, expr = mkThatVarBind g m ty thataddrv expr
    thisv, thatv, expr

/// Build the comparison implementation for a record type when parameterized by a comparer
let mkRecdCompareWithComparer g tcref (tycon: Tycon) (_thisv, thise) (_, thate) compe =
    let m = tycon.Range
    let fields = tycon.AllInstanceFieldsAsList
    let tinst, ty = mkMinimalTy g tcref
    let tcv, tce = mkCompGenLocal m "objTemp" ty // let tcv = thate
    let thataddrv, thataddre = mkThatAddrLocal g m ty // let thataddrv = &tcv, if a struct

    let mkTest (fspec: RecdField) =
        let fref = tcref.MakeNestedRecdFieldRef fspec
        let m = fref.Range

        mkCallGenericComparisonWithComparerOuter
            g
            m
            fspec.FormalType
            compe
            (mkRecdFieldGetViaExprAddr (thise, fref, tinst, m))
            (mkRecdFieldGetViaExprAddr (thataddre, fref, tinst, m))

    let expr = mkCompareTestConjuncts g m (List.map mkTest fields)

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindNullComparison g m thise thate expr

    let expr = mkBindThatAddr g m ty thataddrv tcv tce expr
    // will be optimized away if not necessary
    let expr = mkCompGenLet m tcv thate expr
    expr

/// Build the .Equals(that) equality implementation wrapper for a record type
let mkRecdEquality g tcref (tycon: Tycon) =
    let m = tycon.Range
    let fields = tycon.AllInstanceFieldsAsList
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thataddrv, thise, thataddre = mkThisVarThatVar g m ty

    let mkTest (fspec: RecdField) =
        let fref = tcref.MakeNestedRecdFieldRef fspec
        let m = fref.Range

        mkCallGenericEqualityEROuter
            g
            m
            fspec.FormalType
            (mkRecdFieldGetViaExprAddr (thise, fref, tinst, m))
            (mkRecdFieldGetViaExprAddr (thataddre, fref, tinst, m))

    let expr = mkEqualsTestConjuncts g m (List.map mkTest fields)

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindThatNullEquals g m thise thataddre expr

    let thatv, expr = mkThatVarBind g m ty thataddrv expr
    thisv, thatv, expr

/// Build the equality implementation for a record type when parameterized by a comparer
let mkRecdEqualityWithComparer g tcref (tycon: Tycon) thise thatobje (thatv, thate) compe isexact =
    let m = tycon.Range
    let fields = tycon.AllInstanceFieldsAsList
    let tinst, ty = mkMinimalTy g tcref
    let thataddrv, thataddre = mkThatAddrLocal g m ty

    let mkTest (fspec: RecdField) =
        let fref = tcref.MakeNestedRecdFieldRef fspec
        let m = fref.Range

        mkCallGenericEqualityWithComparerOuter
            g
            m
            fspec.FormalType
            compe
            (mkRecdFieldGetViaExprAddr (thise, fref, tinst, m))
            (mkRecdFieldGetViaExprAddr (thataddre, fref, tinst, m))

    let expr = mkEqualsTestConjuncts g m (List.map mkTest fields)

    let expr = mkBindThatAddr g m ty thataddrv thatv thate expr

    let expr =
        if isexact then
            expr
        else
            mkIsInstConditional g m ty thatobje thatv expr (mkFalse g m)

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            if isexact then
                mkBindThatNullEquals g m thise thate expr
            else
                mkBindThisNullEquals g m thise thatobje expr

    expr

/// Build the equality implementation for an exception definition
let mkExnEquality (g: TcGlobals) exnref (exnc: Tycon) =
    let m = exnc.Range
    let thatv, thate = mkCompGenLocal m "obj" g.exn_ty
    let thisv, thise = mkThisVar g m g.exn_ty

    let mkTest i (rfield: RecdField) =
        mkCallGenericEqualityEROuter
            g
            m
            rfield.FormalType
            (mkExnCaseFieldGet (thise, exnref, i, m))
            (mkExnCaseFieldGet (thate, exnref, i, m))

    let expr = mkEqualsTestConjuncts g m (List.mapi mkTest exnc.AllInstanceFieldsAsList)

    let expr =
        let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)

        let cases =
            [
                mkCase (DecisionTreeTest.IsInst(g.exn_ty, mkWoNullAppTy exnref []), mbuilder.AddResultTarget(expr))
            ]

        let dflt = Some(mbuilder.AddResultTarget(mkFalse g m))
        let dtree = TDSwitch(thate, cases, dflt, m)
        mbuilder.Close(dtree, m, g.bool_ty)

    let expr = mkBindThatNullEquals g m thise thate expr
    thisv, thatv, expr

/// Build the equality implementation for an exception definition when parameterized by a comparer
let mkExnEqualityWithComparer g exnref (exnc: Tycon) thise thatobje (thatv, thate) compe isexact =
    let m = exnc.Range
    let thataddrv, thataddre = mkThatAddrLocal g m g.exn_ty

    let mkTest i (rfield: RecdField) =
        mkCallGenericEqualityWithComparerOuter
            g
            m
            rfield.FormalType
            compe
            (mkExnCaseFieldGet (thise, exnref, i, m))
            (mkExnCaseFieldGet (thataddre, exnref, i, m))

    let expr = mkEqualsTestConjuncts g m (List.mapi mkTest exnc.AllInstanceFieldsAsList)

    let expr =
        let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)

        let cases =
            [
                mkCase (DecisionTreeTest.IsInst(g.exn_ty, mkWoNullAppTy exnref []), mbuilder.AddResultTarget(expr))
            ]

        let dflt = mbuilder.AddResultTarget(mkFalse g m)
        let dtree = TDSwitch(thate, cases, Some dflt, m)
        mbuilder.Close(dtree, m, g.bool_ty)

    let expr = mkBindThatAddr g m g.exn_ty thataddrv thatv thate expr

    let expr =
        if isexact then
            expr
        else
            mkIsInstConditional g m g.exn_ty thatobje thatv expr (mkFalse g m)

    let expr =
        if exnc.IsStructOrEnumTycon then
            expr
        else
            if isexact then
                mkBindThatNullEquals g m thise thate expr
            else
                mkBindThisNullEquals g m thise thatobje expr

    expr

/// Build the comparison implementation for a union type
let mkUnionCompare g tcref (tycon: Tycon) =
    let m = tycon.Range
    let ucases = tycon.UnionCasesAsList
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thataddrv, thise, thataddre = mkThisVarThatVar g m ty
    let thistagv, thistage = mkCompGenLocal m "thisTag" g.int_ty
    let thattagv, thattage = mkCompGenLocal m "thatTag" g.int_ty
    let compe = mkILCallGetComparer g m

    let expr =
        let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)

        let mkCase ucase =
            let cref = tcref.MakeNestedUnionCaseRef ucase
            let m = cref.Range
            let rfields = ucase.RecdFields

            if isNil rfields then
                None
            else
                let mkTest thise thataddre j (fld: RecdField) =
                    mkCallGenericComparisonWithComparerOuter
                        g
                        m
                        fld.FormalType
                        compe
                        (mkUnionCaseFieldGetProvenViaExprAddr (thise, cref, tinst, j, m))
                        (mkUnionCaseFieldGetProvenViaExprAddr (thataddre, cref, tinst, j, m))

                let test =
                    if cref.Tycon.IsStructOrEnumTycon then
                        mkCompareTestConjuncts g m (List.mapi (mkTest thise thataddre) rfields)
                    else
                        let thisucv, thisucve = mkCompGenLocal m "thisCast" (mkProvenUnionCaseTy cref tinst)
                        let thatucv, thatucve = mkCompGenLocal m "objCast" (mkProvenUnionCaseTy cref tinst)

                        mkCompGenLet
                            m
                            thisucv
                            (mkUnionCaseProof (thise, cref, tinst, m))
                            (mkCompGenLet
                                m
                                thatucv
                                (mkUnionCaseProof (thataddre, cref, tinst, m))
                                (mkCompareTestConjuncts g m (List.mapi (mkTest thisucve thatucve) rfields)))

                Some(mkCase (DecisionTreeTest.UnionCase(cref, tinst), mbuilder.AddResultTarget(test)))

        let nullary, nonNullary = List.partition Option.isNone (List.map mkCase ucases)

        if isNil nonNullary then
            mkZero g m
        else
            let cases =
                nonNullary
                |> List.map (function
                    | Some c -> c
                    | None -> failwith "mkUnionCompare")

            let dflt =
                if isNil nullary then
                    None
                else
                    Some(mbuilder.AddResultTarget(mkZero g m))

            let dtree = TDSwitch(thise, cases, dflt, m)
            mbuilder.Close(dtree, m, g.int_ty)

    let expr =
        if List.isSingleton ucases then
            expr
        else

            let tagsEqTested =
                mkCond
                    DebugPointAtBinding.NoneAtSticky
                    m
                    g.int_ty
                    (mkILAsmCeq g m thistage thattage)
                    expr
                    (mkAsmExpr ([ AI_sub ], [], [ thistage; thattage ], [ g.int_ty ], m)) in

            mkCompGenLet
                m
                thistagv
                (mkUnionCaseTagGetViaExprAddr (thise, tcref, tinst, m))
                (mkCompGenLet m thattagv (mkUnionCaseTagGetViaExprAddr (thataddre, tcref, tinst, m)) tagsEqTested)

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindNullComparison g m thise thataddre expr

    let thatv, expr = mkThatVarBind g m ty thataddrv expr
    thisv, thatv, expr

/// Build the comparison implementation for a union type when parameterized by a comparer
let mkUnionCompareWithComparer g tcref (tycon: Tycon) (_thisv, thise) (_thatobjv, thatcaste) compe =
    let m = tycon.Range
    let ucases = tycon.UnionCasesAsList
    let tinst, ty = mkMinimalTy g tcref
    let tcv, tce = mkCompGenLocal m "objTemp" ty // let tcv = (thatobj :?> ty)
    let thataddrvOpt, thataddre = mkThatAddrLocalIfNeeded g m tce ty // let thataddrv = &tcv if struct, otherwise thataddre is just tce
    let thistagv, thistage = mkCompGenLocal m "thisTag" g.int_ty
    let thattagv, thattage = mkCompGenLocal m "thatTag" g.int_ty

    let expr =
        let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)

        let mkCase ucase =
            let cref = tcref.MakeNestedUnionCaseRef ucase
            let m = cref.Range
            let rfields = ucase.RecdFields

            if isNil rfields then
                None
            else

                let mkTest thise thataddre j (fld: RecdField) =
                    mkCallGenericComparisonWithComparerOuter
                        g
                        m
                        fld.FormalType
                        compe
                        (mkUnionCaseFieldGetProvenViaExprAddr (thise, cref, tinst, j, m))
                        (mkUnionCaseFieldGetProvenViaExprAddr (thataddre, cref, tinst, j, m))

                let test =
                    if cref.Tycon.IsStructOrEnumTycon then
                        mkCompareTestConjuncts g m (List.mapi (mkTest thise thataddre) rfields)
                    else
                        let thisucv, thisucve =
                            mkCompGenLocal m "thisCastu" (mkProvenUnionCaseTy cref tinst)

                        let thatucv, thatucve =
                            mkCompGenLocal m "thatCastu" (mkProvenUnionCaseTy cref tinst)

                        mkCompGenLet
                            m
                            thisucv
                            (mkUnionCaseProof (thise, cref, tinst, m))
                            (mkCompGenLet
                                m
                                thatucv
                                (mkUnionCaseProof (thataddre, cref, tinst, m))
                                (mkCompareTestConjuncts g m (List.mapi (mkTest thisucve thatucve) rfields)))

                Some(mkCase (DecisionTreeTest.UnionCase(cref, tinst), mbuilder.AddResultTarget(test)))

        let nullary, nonNullary = List.partition Option.isNone (List.map mkCase ucases)

        if isNil nonNullary then
            mkZero g m
        else
            let cases =
                nonNullary
                |> List.map (function
                    | Some c -> c
                    | None -> failwith "mkUnionCompare")

            let dflt =
                if isNil nullary then
                    None
                else
                    Some(mbuilder.AddResultTarget(mkZero g m))

            let dtree = TDSwitch(thise, cases, dflt, m)
            mbuilder.Close(dtree, m, g.int_ty)

    let expr =
        if List.isSingleton ucases then
            expr
        else

            let tagsEqTested =
                mkCond
                    DebugPointAtBinding.NoneAtSticky
                    m
                    g.int_ty
                    (mkILAsmCeq g m thistage thattage)
                    expr
                    (mkAsmExpr ([ AI_sub ], [], [ thistage; thattage ], [ g.int_ty ], m))

            mkCompGenLet
                m
                thistagv
                (mkUnionCaseTagGetViaExprAddr (thise, tcref, tinst, m))
                (mkCompGenLet m thattagv (mkUnionCaseTagGetViaExprAddr (thataddre, tcref, tinst, m)) tagsEqTested)

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindNullComparison g m thise thatcaste expr

    let expr = mkBindThatAddrIfNeeded m thataddrvOpt tcv expr
    let expr = mkCompGenLet m tcv thatcaste expr
    expr

/// Build the equality implementation for a union type
let mkUnionEquality g tcref (tycon: Tycon) =
    let m = tycon.Range
    let ucases = tycon.UnionCasesAsList
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thataddrv, thise, thataddre = mkThisVarThatVar g m ty
    let thistagv, thistage = mkCompGenLocal m "thisTag" g.int_ty
    let thattagv, thattage = mkCompGenLocal m "thatTag" g.int_ty

    let expr =
        let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)

        let mkCase ucase =
            let cref = tcref.MakeNestedUnionCaseRef ucase
            let m = cref.Range
            let rfields = ucase.RecdFields

            if isNil rfields then
                None
            else

                let mkTest thise thataddre j (fld: RecdField) =
                    mkCallGenericEqualityEROuter
                        g
                        m
                        fld.FormalType
                        (mkUnionCaseFieldGetProvenViaExprAddr (thise, cref, tinst, j, m))
                        (mkUnionCaseFieldGetProvenViaExprAddr (thataddre, cref, tinst, j, m))

                let test =
                    if cref.Tycon.IsStructOrEnumTycon then
                        mkEqualsTestConjuncts g m (List.mapi (mkTest thise thataddre) rfields)
                    else
                        let thisucv, thisucve = mkCompGenLocal m "thisCast" (mkProvenUnionCaseTy cref tinst)
                        let thatucv, thatucve = mkCompGenLocal m "objCast" (mkProvenUnionCaseTy cref tinst)

                        mkCompGenLet
                            m
                            thisucv
                            (mkUnionCaseProof (thise, cref, tinst, m))
                            (mkCompGenLet
                                m
                                thatucv
                                (mkUnionCaseProof (thataddre, cref, tinst, m))
                                (mkEqualsTestConjuncts g m (List.mapi (mkTest thisucve thatucve) rfields)))

                Some(mkCase (DecisionTreeTest.UnionCase(cref, tinst), mbuilder.AddResultTarget(test)))

        let nullary, nonNullary = List.partition Option.isNone (List.map mkCase ucases)

        if isNil nonNullary then
            mkTrue g m
        else
            let cases =
                List.map
                    (function
                    | Some c -> c
                    | None -> failwith "mkUnionEquality")
                    nonNullary

            let dflt =
                (if isNil nullary then
                     None
                 else
                     Some(mbuilder.AddResultTarget(mkTrue g m)))

            let dtree = TDSwitch(thise, cases, dflt, m)
            mbuilder.Close(dtree, m, g.bool_ty)

    let expr =
        if List.isSingleton ucases then
            expr
        else

            let tagsEqTested =
                mkCond DebugPointAtBinding.NoneAtSticky m g.bool_ty (mkILAsmCeq g m thistage thattage) expr (mkFalse g m)

            mkCompGenLet
                m
                thistagv
                (mkUnionCaseTagGetViaExprAddr (thise, tcref, tinst, m))
                (mkCompGenLet m thattagv (mkUnionCaseTagGetViaExprAddr (thataddre, tcref, tinst, m)) tagsEqTested)

    let thatv, expr = mkThatVarBind g m ty thataddrv expr

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindThatNullEquals g m thise thataddre expr

    thisv, thatv, expr

/// Build the equality implementation for a union type when parameterized by a comparer
let mkUnionEqualityWithComparer g tcref (tycon: Tycon) thise thatobje (thatv, thate) compe isexact =
    let m = tycon.Range
    let ucases = tycon.UnionCasesAsList
    let tinst, ty = mkMinimalTy g tcref
    let thistagv, thistage = mkCompGenLocal m "thisTag" g.int_ty
    let thattagv, thattage = mkCompGenLocal m "thatTag" g.int_ty
    let thataddrv, thataddre = mkThatAddrLocal g m ty

    let expr =
        let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)

        let mkCase ucase =
            let cref = tcref.MakeNestedUnionCaseRef ucase
            let m = cref.Range

            let rfields = ucase.RecdFields

            if isNil rfields then
                None
            else

                let mkTest thise thataddre j (fld: RecdField) =
                    mkCallGenericEqualityWithComparerOuter
                        g
                        m
                        fld.FormalType
                        compe
                        (mkUnionCaseFieldGetProvenViaExprAddr (thise, cref, tinst, j, m))
                        (mkUnionCaseFieldGetProvenViaExprAddr (thataddre, cref, tinst, j, m))

                let test =
                    if cref.Tycon.IsStructOrEnumTycon then
                        mkEqualsTestConjuncts g m (List.mapi (mkTest thise thataddre) rfields)
                    else
                        let thisucv, thisucve =
                            mkCompGenLocal m "thisCastu" (mkProvenUnionCaseTy cref tinst)

                        let thatucv, thatucve =
                            mkCompGenLocal m "thatCastu" (mkProvenUnionCaseTy cref tinst)

                        mkCompGenLet
                            m
                            thisucv
                            (mkUnionCaseProof (thise, cref, tinst, m))
                            (mkCompGenLet
                                m
                                thatucv
                                (mkUnionCaseProof (thataddre, cref, tinst, m))
                                (mkEqualsTestConjuncts g m (List.mapi (mkTest thisucve thatucve) rfields)))

                Some(mkCase (DecisionTreeTest.UnionCase(cref, tinst), mbuilder.AddResultTarget(test)))

        let nullary, nonNullary = List.partition Option.isNone (List.map mkCase ucases)

        if isNil nonNullary then
            mkTrue g m
        else
            let cases =
                List.map
                    (function
                    | Some c -> c
                    | None -> failwith "mkUnionEquality")
                    nonNullary

            let dflt =
                if isNil nullary then
                    None
                else
                    Some(mbuilder.AddResultTarget(mkTrue g m))

            let dtree = TDSwitch(thise, cases, dflt, m)
            mbuilder.Close(dtree, m, g.bool_ty)

    let expr =
        if List.isSingleton ucases then
            expr
        else

            let tagsEqTested =
                mkCond DebugPointAtBinding.NoneAtSticky m g.bool_ty (mkILAsmCeq g m thistage thattage) expr (mkFalse g m)

            mkCompGenLet
                m
                thistagv
                (mkUnionCaseTagGetViaExprAddr (thise, tcref, tinst, m))
                (mkCompGenLet m thattagv (mkUnionCaseTagGetViaExprAddr (thataddre, tcref, tinst, m)) tagsEqTested)

    let expr = mkBindThatAddr g m ty thataddrv thatv thate expr

    let expr =
        if isexact then
            expr
        else
            mkIsInstConditional g m ty thatobje thatv expr (mkFalse g m)

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            if isexact then
                mkBindThatNullEquals g m thise thate expr
            else
                mkBindThisNullEquals g m thise thatobje expr

    expr

//-------------------------------------------------------------------------
// Build hashing functions for union, record and exception types.
// Hashing functions must respect the "=" and comparison operators.
//-------------------------------------------------------------------------

/// Structural hash implementation for record types when parameterized by a comparer
let mkRecdHashWithComparer g tcref (tycon: Tycon) compe =
    let m = tycon.Range
    let fields = tycon.AllInstanceFieldsAsList
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thise = mkThisVar g m ty

    let mkFieldHash (fspec: RecdField) =
        let fref = tcref.MakeNestedRecdFieldRef fspec
        let m = fref.Range
        let e = mkRecdFieldGetViaExprAddr (thise, fref, tinst, m)

        mkCallGenericHashWithComparerOuter g m fspec.FormalType compe e

    let accv, acce = mkMutableCompGenLocal m "i" g.int_ty

    let stmt =
        mkCombineHashGenerators g m (List.map mkFieldHash fields) (mkLocalValRef accv) acce

    let expr = mkCompGenLet m accv (mkZero g m) stmt

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindNullHash g m thise expr

    thisv, expr

/// Structural hash implementation for exception types when parameterized by a comparer
let mkExnHashWithComparer g exnref (exnc: Tycon) compe =
    let m = exnc.Range
    let thisv, thise = mkThisVar g m g.exn_ty

    let mkHash i (rfield: RecdField) =
        let e = mkExnCaseFieldGet (thise, exnref, i, m)

        mkCallGenericHashWithComparerOuter g m rfield.FormalType compe e

    let accv, acce = mkMutableCompGenLocal m "i" g.int_ty

    let stmt =
        mkCombineHashGenerators g m (List.mapi mkHash exnc.AllInstanceFieldsAsList) (mkLocalValRef accv) acce

    let expr = mkCompGenLet m accv (mkZero g m) stmt
    let expr = mkBindNullHash g m thise expr
    thisv, expr

/// Structural hash implementation for union types when parameterized by a comparer
let mkUnionHashWithComparer g tcref (tycon: Tycon) compe =
    let m = tycon.Range
    let ucases = tycon.UnionCasesAsList
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thise = mkThisVar g m ty
    let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)
    let accv, acce = mkMutableCompGenLocal m "i" g.int_ty

    let mkCase i ucase1 =
        let c1ref = tcref.MakeNestedUnionCaseRef ucase1
        let m = c1ref.Range

        if ucase1.IsNullary then
            None
        else
            let mkHash thise j (rfield: RecdField) =
                let e = mkUnionCaseFieldGetProvenViaExprAddr (thise, c1ref, tinst, j, m)
                mkCallGenericHashWithComparerOuter g m rfield.FormalType compe e

            let test =
                if tycon.IsStructOrEnumTycon then
                    mkCompGenSequential
                        m
                        (mkValSet m (mkLocalValRef accv) (mkInt g m i))
                        (mkCombineHashGenerators g m (List.mapi (mkHash thise) ucase1.RecdFields) (mkLocalValRef accv) acce)
                else
                    let ucv, ucve = mkCompGenLocal m "unionCase" (mkProvenUnionCaseTy c1ref tinst)

                    mkCompGenLet
                        m
                        ucv
                        (mkUnionCaseProof (thise, c1ref, tinst, m))
                        (mkCompGenSequential
                            m
                            (mkValSet m (mkLocalValRef accv) (mkInt g m i))
                            (mkCombineHashGenerators g m (List.mapi (mkHash ucve) ucase1.RecdFields) (mkLocalValRef accv) acce))

            Some(mkCase (DecisionTreeTest.UnionCase(c1ref, tinst), mbuilder.AddResultTarget(test)))

    let nullary, nonNullary =
        ucases |> List.mapi mkCase |> List.partition (fun i -> i.IsNone)

    let cases =
        nonNullary
        |> List.map (function
            | Some c -> c
            | None -> failwith "mkUnionHash")

    let dflt =
        if isNil nullary then
            None
        else
            let tag = mkUnionCaseTagGetViaExprAddr (thise, tcref, tinst, m)
            Some(mbuilder.AddResultTarget(tag))

    let dtree = TDSwitch(thise, cases, dflt, m)
    let stmt = mbuilder.Close(dtree, m, g.int_ty)
    let expr = mkCompGenLet m accv (mkZero g m) stmt

    let expr =
        if tycon.IsStructOrEnumTycon then
            expr
        else
            mkBindNullHash g m thise expr

    thisv, expr

//-------------------------------------------------------------------------
// The predicate that determines which types implement the
// pre-baked IStructuralHash and IComparable semantics associated with F#
// types.  Note abstract types are not _known_ to implement these interfaces,
// though the interfaces may be discoverable via type tests.
//-------------------------------------------------------------------------

let isNominalExnc (exnc: Tycon) =
    match exnc.ExceptionInfo with
    | TExnAbbrevRepr _
    | TExnNone
    | TExnAsmRepr _ -> false
    | TExnFresh _ -> true

let isTrueFSharpStructTycon _g (tycon: Tycon) =
    (tycon.IsFSharpStructOrEnumTycon && not tycon.IsFSharpEnumTycon)

let canBeAugmentedWithEquals g (tycon: Tycon) =
    tycon.IsUnionTycon
    || tycon.IsRecordTycon
    || (tycon.IsFSharpException && isNominalExnc tycon)
    || isTrueFSharpStructTycon g tycon

let canBeAugmentedWithCompare g (tycon: Tycon) =
    tycon.IsUnionTycon || tycon.IsRecordTycon || isTrueFSharpStructTycon g tycon

/// Bitmask of the 7 equality/comparison augmentation attributes.
let augmentationAttrMask =
    WellKnownEntityAttributes.NoEqualityAttribute
    ||| WellKnownEntityAttributes.CustomEqualityAttribute
    ||| WellKnownEntityAttributes.ReferenceEqualityAttribute
    ||| WellKnownEntityAttributes.StructuralEqualityAttribute
    ||| WellKnownEntityAttributes.NoComparisonAttribute
    ||| WellKnownEntityAttributes.CustomComparisonAttribute
    ||| WellKnownEntityAttributes.StructuralComparisonAttribute

/// Match when the augmentation flags are exactly the expected combination (ignoring unrelated attributes).
let (|AugAttribs|_|) (expected: WellKnownEntityAttributes) (flags: WellKnownEntityAttributes) : bool =
    flags &&& augmentationAttrMask = expected

/// Match when a specific augmentation flag is set.
let (|HasAugAttrib|_|) (flag: WellKnownEntityAttributes) (flags: WellKnownEntityAttributes) : bool =
    flags &&& flag <> WellKnownEntityAttributes.None

/// Match when a specific augmentation flag (or flags) is absent.
let (|NoAugAttrib|_|) (flag: WellKnownEntityAttributes) (flags: WellKnownEntityAttributes) : bool =
    flags &&& flag = WellKnownEntityAttributes.None

// Short aliases for the augmentation attribute flags.
let ``[<NoEquality>]`` = WellKnownEntityAttributes.NoEqualityAttribute
let ``[<CustomEquality>]`` = WellKnownEntityAttributes.CustomEqualityAttribute
let ``[<ReferenceEquality>]`` = WellKnownEntityAttributes.ReferenceEqualityAttribute
let ``[<StructuralEquality>]`` = WellKnownEntityAttributes.StructuralEqualityAttribute
let ``[<NoComparison>]`` = WellKnownEntityAttributes.NoComparisonAttribute
let ``[<CustomComparison>]`` = WellKnownEntityAttributes.CustomComparisonAttribute
let ``[<StructuralComparison>]`` = WellKnownEntityAttributes.StructuralComparisonAttribute

// Precomputed combined flag values for exact-match active patterns.
let ``[<CustomEquality; CustomComparison>]`` = ``[<CustomEquality>]`` ||| ``[<CustomComparison>]``
let ``[<CustomEquality; NoComparison>]`` = ``[<CustomEquality>]`` ||| ``[<NoComparison>]``
let ``[<ReferenceEquality; NoComparison>]`` = ``[<ReferenceEquality>]`` ||| ``[<NoComparison>]``
let ``[<StructuralEquality; StructuralComparison>]`` = ``[<StructuralEquality>]`` ||| ``[<StructuralComparison>]``
let ``[<StructuralEquality; NoComparison>]`` = ``[<StructuralEquality>]`` ||| ``[<NoComparison>]``
let ``[<StructuralEquality; CustomComparison>]`` = ``[<StructuralEquality>]`` ||| ``[<CustomComparison>]``
let ``[<NoEquality; NoComparison>]`` = ``[<NoEquality>]`` ||| ``[<NoComparison>]``

// Combined masks for "none of these" checks in error cases.
let ``NoComparison or StructuralComparison`` = ``[<NoComparison>]`` ||| ``[<StructuralComparison>]``
let ``NoComparison or CustomComparison`` = ``[<NoComparison>]`` ||| ``[<CustomComparison>]``
let ``NoEquality or CustomEquality or ReferenceEquality`` = ``[<NoEquality>]`` ||| ``[<CustomEquality>]`` ||| ``[<ReferenceEquality>]``

let getAugmentationAttribs g (tycon: Tycon) =
    canBeAugmentedWithEquals g tycon,
    canBeAugmentedWithCompare g tycon,
    GetEntityWellKnownFlags g tycon

[<NoEquality; NoComparison; StructuredFormatDisplay("{DebugText}")>]
type EqualityWithComparerAugmentation =
    {
        GetHashCode: Val
        GetHashCodeWithComparer: Val
        EqualsWithComparer: Val
        EqualsExactWithComparer: Val
    }

let CheckAugmentationAttribs isImplementation g amap (tycon: Tycon) =
    let m = tycon.Range
    let attribs = getAugmentationAttribs g tycon

    match attribs with

    // LEGITIMATE CASES

    | _, _, AugAttribs WellKnownEntityAttributes.None
    | true, _, AugAttribs ``[<CustomEquality; CustomComparison>]``
    | true, _, AugAttribs ``[<CustomEquality; NoComparison>]`` -> ()

    | true, _, AugAttribs ``[<ReferenceEquality; NoComparison>]``
    | true, _, AugAttribs ``[<ReferenceEquality>]`` ->
        if isTrueFSharpStructTycon g tycon then
            errorR (Error(FSComp.SR.augNoRefEqualsOnStruct (), m))
        else
            ()

    | true, true, AugAttribs ``[<StructuralEquality; StructuralComparison>]``
    | true, _, AugAttribs ``[<StructuralEquality; NoComparison>]``
    | true, _, AugAttribs ``[<StructuralEquality; CustomComparison>]``
    | _, _, AugAttribs ``[<NoComparison>]``
    | _, _, AugAttribs ``[<NoEquality; NoComparison>]`` -> ()

    // ERROR CASES

    | _, _, HasAugAttrib ``[<NoEquality>]`` & NoAugAttrib ``[<NoComparison>]`` ->
        errorR (Error(FSComp.SR.augNoEqualityNeedsNoComparison (), m))

    | true, true, HasAugAttrib ``[<StructuralComparison>]`` & NoAugAttrib ``[<StructuralEquality>]`` ->
        errorR (Error(FSComp.SR.augStructCompNeedsStructEquality (), m))

    | true, _, HasAugAttrib ``[<StructuralEquality>]`` & NoAugAttrib ``NoComparison or StructuralComparison`` ->
        errorR (Error(FSComp.SR.augStructEqNeedsNoCompOrStructComp (), m))

    | true, _, HasAugAttrib ``[<CustomEquality>]`` & NoAugAttrib ``NoComparison or CustomComparison`` ->
        errorR (Error(FSComp.SR.augCustomEqNeedsNoCompOrCustomComp (), m))

    | true, _, HasAugAttrib ``[<ReferenceEquality>]`` & HasAugAttrib ``[<StructuralEquality>]``
    | true, _, HasAugAttrib ``[<ReferenceEquality>]`` & HasAugAttrib ``[<StructuralComparison>]`` ->
        errorR (Error(FSComp.SR.augTypeCantHaveRefEqAndStructAttrs (), m))

    | false, _, HasAugAttrib ``[<ReferenceEquality>]``
    | false, _, HasAugAttrib ``[<StructuralEquality>]``
    | false, _, HasAugAttrib ``[<StructuralComparison>]`` -> errorR (Error(FSComp.SR.augOnlyCertainTypesCanHaveAttrs (), m))

    | _ -> errorR (Error(FSComp.SR.augInvalidAttrs (), m))

    let hasNominalInterface tcref =
        let ty = generalizedTyconRef g (mkLocalTyconRef tycon)
        ExistsHeadTypeInEntireHierarchy g amap tycon.Range ty tcref

    let hasExplicitICompare =
        hasNominalInterface g.tcref_System_IStructuralComparable
        || hasNominalInterface g.tcref_System_IComparable

    let hasExplicitIGenericCompare =
        hasNominalInterface g.system_GenericIComparable_tcref

    let hasExplicitEquals =
        tycon.HasOverride g "Equals" [ g.obj_ty_ambivalent ]
        || hasNominalInterface g.tcref_System_IStructuralEquatable

    let hasExplicitGenericEquals = hasNominalInterface g.system_GenericIEquatable_tcref

    match attribs with
    | _, _, HasAugAttrib ``[<NoEquality>]`` when (hasExplicitEquals || hasExplicitGenericEquals) ->
        warning (Error(FSComp.SR.augNoEqNeedsNoObjEquals (), m))
    | _, _, HasAugAttrib ``[<NoComparison>]`` when (hasExplicitICompare || hasExplicitIGenericCompare) ->
        warning (Error(FSComp.SR.augNoCompCantImpIComp (), m))

    | _, _, HasAugAttrib ``[<CustomEquality>]`` when isImplementation && not hasExplicitEquals && not hasExplicitGenericEquals ->
        errorR (Error(FSComp.SR.augCustomEqNeedsObjEquals (), m))
    | _, _, HasAugAttrib ``[<CustomComparison>]`` when isImplementation && not hasExplicitICompare && not hasExplicitIGenericCompare ->
        errorR (Error(FSComp.SR.augCustomCompareNeedsIComp (), m))

    | _, _, HasAugAttrib ``[<ReferenceEquality>]`` when (hasExplicitEquals || hasExplicitIGenericCompare) ->
        errorR (Error(FSComp.SR.augRefEqCantHaveObjEquals (), m))

    | _ -> ()

let TyconIsCandidateForAugmentationWithCompare (g: TcGlobals) (tycon: Tycon) =
    // This type gets defined in prim-types, before we can add attributes to F# type definitions
    let isUnit = g.compilingFSharpCore && tycon.DisplayName = "Unit"

    not isUnit
    && not (isByrefLikeTyconRef g tycon.Range (mkLocalTyconRef tycon))
    && match getAugmentationAttribs g tycon with
       | true, true, AugAttribs WellKnownEntityAttributes.None
       | true, true, AugAttribs ``[<StructuralEquality; StructuralComparison>]``
       | true, true, AugAttribs ``[<StructuralComparison>]`` -> true
       | _ -> false

let TyconIsCandidateForAugmentationWithEquals (g: TcGlobals) (tycon: Tycon) =
    // This type gets defined in prim-types, before we can add attributes to F# type definitions
    let isUnit = g.compilingFSharpCore && tycon.DisplayName = "Unit"

    not isUnit
    && not (isByrefLikeTyconRef g tycon.Range (mkLocalTyconRef tycon))
    &&

    match getAugmentationAttribs g tycon with
    | true, _, NoAugAttrib ``NoEquality or CustomEquality or ReferenceEquality`` -> true
    | _ -> false

let TyconIsCandidateForAugmentationWithHash g tycon =
    TyconIsCandidateForAugmentationWithEquals g tycon

//-------------------------------------------------------------------------
// Make values that represent the implementations of the
// IComparable semantics associated with F# types.
//-------------------------------------------------------------------------

let slotImplMethod (final, c, slotsig) : ValMemberInfo =
    {
        ImplementedSlotSigs = [ slotsig ]
        MemberFlags =
            {
                IsInstance = true
                IsDispatchSlot = false
                IsFinal = final
                IsOverrideOrExplicitImpl = true
                GetterOrSetterIsCompilerGenerated = false
                MemberKind = SynMemberKind.Member
            }
        IsImplemented = false
        ApparentEnclosingEntity = c
    }

let nonVirtualMethod mk c : ValMemberInfo =
    {
        ImplementedSlotSigs = []
        MemberFlags =
            {
                IsInstance = true
                IsDispatchSlot = false
                IsFinal = false
                IsOverrideOrExplicitImpl = false
                GetterOrSetterIsCompilerGenerated = false
                MemberKind = mk
            }
        IsImplemented = false
        ApparentEnclosingEntity = c
    }

let unitArg = ValReprInfo.unitArgData

let unaryArg = [ ValReprInfo.unnamedTopArg ]

let tupArg = [ [ ValReprInfo.unnamedTopArg1; ValReprInfo.unnamedTopArg1 ] ]

let mkValSpecAux g m (tcref: TyconRef) ty vis slotsig methn valTy argData isGetter isCompGen =
    let tps = tcref.Typars

    let membInfo =
        match slotsig with
        | None ->
            let mk =
                if isGetter then
                    SynMemberKind.PropertyGet
                else
                    SynMemberKind.Member

            nonVirtualMethod mk tcref
        | Some slotsig ->
            let final = isUnionTy g ty || isRecdTy g ty || isStructTy g ty
            slotImplMethod (final, tcref, slotsig)

    let inl = ValInline.Optional
    let args = ValReprInfo.unnamedTopArg :: argData

    let valReprInfo =
        Some(ValReprInfo(ValReprInfo.InferTyparInfo tps, args, ValReprInfo.unnamedRetVal))

    Construct.NewVal(
        methn,
        m,
        None,
        valTy,
        Immutable,
        isCompGen,
        valReprInfo,
        vis,
        ValNotInRecScope,
        Some membInfo,
        NormalVal,
        [],
        inl,
        XmlDoc.Empty,
        true,
        false,
        false,
        false,
        false,
        false,
        None,
        Parent tcref
    )

let mkValSpec g (tcref: TyconRef) ty vis slotsig methn valTy argData isGetter =
    mkValSpecAux g tcref.Range tcref ty vis slotsig methn valTy argData isGetter true

// Unlike other generated items, the 'IsABC' properties are visible, not considered compiler-generated
let mkImpliedValSpec g m tcref ty vis slotsig methn valTy argData isGetter =
    let v = mkValSpecAux g m tcref ty vis slotsig methn valTy argData isGetter false
    v.SetIsImplied()
    v

let MakeValsForCompareAugmentation g (tcref: TyconRef) =
    let _, ty = mkMinimalTy g tcref
    let tps = tcref.Typars
    let vis = tcref.TypeReprAccessibility

    mkValSpec g tcref ty vis (Some(mkIComparableCompareToSlotSig g)) "CompareTo" (tps +-> (mkCompareObjTy g ty)) unaryArg false,
    mkValSpec g tcref ty vis (Some(mkGenericIComparableCompareToSlotSig g ty)) "CompareTo" (tps +-> (mkCompareTy g ty)) unaryArg false

let MakeValsForCompareWithComparerAugmentation g (tcref: TyconRef) =
    let _, ty = mkMinimalTy g tcref
    let tps = tcref.Typars
    let vis = tcref.TypeReprAccessibility

    mkValSpec
        g
        tcref
        ty
        vis
        (Some(mkIStructuralComparableCompareToSlotSig g))
        "CompareTo"
        (tps +-> (mkCompareWithComparerTy g ty))
        tupArg
        false

let MakeValsForEqualsAugmentation g (tcref: TyconRef) =
    let _, ty = mkMinimalTy g tcref
    let vis = tcref.Accessibility
    let tps = tcref.Typars

    let objEqualsVal =
        mkValSpec g tcref ty vis (Some(mkEqualsSlotSig g)) "Equals" (tps +-> (mkEqualsObjTy g ty)) unaryArg false

    let nocEqualsVal =
        mkValSpec
            g
            tcref
            ty
            vis
            (if tcref.Deref.IsFSharpException then
                 None
             else
                 Some(mkGenericIEquatableEqualsSlotSig g ty))
            "Equals"
            (tps +-> (mkEqualsTy g ty))
            unaryArg
            false

    objEqualsVal, nocEqualsVal

let MakeValsForEqualityWithComparerAugmentation g (tcref: TyconRef) =
    let _, ty = mkMinimalTy g tcref
    let vis = tcref.Accessibility
    let tps = tcref.Typars

    let objGetHashCodeVal =
        mkValSpec g tcref ty vis (Some(mkGetHashCodeSlotSig g)) "GetHashCode" (tps +-> (mkHashTy g ty)) unitArg false

    let withGetHashCodeVal =
        mkValSpec
            g
            tcref
            ty
            vis
            (Some(mkIStructuralEquatableGetHashCodeSlotSig g))
            "GetHashCode"
            (tps +-> (mkHashWithComparerTy g ty))
            unaryArg
            false

    let withEqualsVal =
        mkValSpec g tcref ty vis (Some(mkIStructuralEquatableEqualsSlotSig g)) "Equals" (tps +-> (mkEqualsWithComparerTy g ty)) tupArg false

    let withEqualsExactWithComparer =
        let vis = TAccess (updateSyntaxAccessForCompPath vis.CompilationPaths SyntaxAccess.Public)
        mkValSpec
            g
            tcref
            ty
            vis
            // This doesn't implement any interface.
            None
            "Equals"
            (tps +-> (mkEqualsWithComparerTyExact g ty))
            tupArg
            false
    {
        GetHashCode = objGetHashCodeVal
        GetHashCodeWithComparer = withGetHashCodeVal
        EqualsWithComparer = withEqualsVal
        EqualsExactWithComparer = withEqualsExactWithComparer
    }

let MakeBindingsForCompareAugmentation g (tycon: Tycon) =
    let tcref = mkLocalTyconRef tycon
    let m = tycon.Range
    let tps = tycon.Typars

    let mkCompare comparef =
        match tycon.GeneratedCompareToValues with
        | None -> []
        | Some(vref1, vref2) ->
            let vspec1 = vref1.Deref
            let vspec2 = vref2.Deref
            (* this is the body of the override *)
            let rhs1 =
                let tinst, ty = mkMinimalTy g tcref

                let thisv, thise = mkThisVar g m ty
                let thatobjv, thatobje = mkCompGenLocal m "obj" g.obj_ty_ambivalent

                let comparee =
                    if isUnitTy g ty then
                        mkZero g m
                    else
                        let thate = mkCoerceExpr (thatobje, ty, m, g.obj_ty_ambivalent)

                        mkApps g ((exprForValRef m vref2, vref2.Type), (if isNil tinst then [] else [ tinst ]), [ thise; thate ], m)

                mkLambdas g m tps [ thisv; thatobjv ] (comparee, g.int_ty)

            let rhs2 =
                let thisv, thatv, comparee = comparef g tcref tycon
                mkLambdas g m tps [ thisv; thatv ] (comparee, g.int_ty)

            [ // This one must come first because it may be inlined into the second
                mkCompGenBind vspec2 rhs2
                mkCompGenBind vspec1 rhs1
            ]

    if tycon.IsUnionTycon then
        mkCompare mkUnionCompare
    elif tycon.IsRecordTycon || tycon.IsStructOrEnumTycon then
        mkCompare mkRecdCompare
    else
        []

let MakeBindingsForCompareWithComparerAugmentation g (tycon: Tycon) =
    let tcref = mkLocalTyconRef tycon
    let m = tycon.Range
    let tps = tycon.Typars

    let mkCompare comparef =
        match tycon.GeneratedCompareToWithComparerValues with
        | None -> []
        | Some vref ->
            let vspec = vref.Deref
            let _, ty = mkMinimalTy g tcref

            let compv, compe = mkCompGenLocal m "comp" g.IComparer_ty

            let thisv, thise = mkThisVar g m ty
            let thatobjv, thatobje = mkCompGenLocal m "obj" g.obj_ty_ambivalent
            let thate = mkCoerceExpr (thatobje, ty, m, g.obj_ty_ambivalent)

            let rhs =
                let comparee = comparef g tcref tycon (thisv, thise) (thatobjv, thate) compe
                let comparee = if isUnitTy g ty then mkZero g m else comparee
                mkMultiLambdas g m tps [ [ thisv ]; [ thatobjv; compv ] ] (comparee, g.int_ty)

            [ mkCompGenBind vspec rhs ]

    if tycon.IsUnionTycon then
        mkCompare mkUnionCompareWithComparer
    elif tycon.IsRecordTycon || tycon.IsStructOrEnumTycon then
        mkCompare mkRecdCompareWithComparer
    else
        []

let MakeBindingsForEqualityWithComparerAugmentation (g: TcGlobals) (tycon: Tycon) =
    let tcref = mkLocalTyconRef tycon
    let m = tycon.Range
    let tps = tycon.Typars

    let mkStructuralEquatable hashf equalsf =
        match tycon.GeneratedHashAndEqualsWithComparerValues with
        | None -> []
        | Some(objGetHashCodeVal, withcGetHashCodeVal, withcEqualsVal, withcEqualsExactValOption) ->

            // build the hash rhs
            let withcGetHashCodeExpr =
                let compv, compe = mkCompGenLocal m "comp" g.IEqualityComparer_ty

                // Special case List<T> type to avoid StackOverflow exception , call custom hash code instead
                let thisv, hashe =
                    if
                        tyconRefEq g tcref g.list_tcr_canon
                        && tycon.HasMember g "CustomHashCode" [ g.IEqualityComparer_ty ]
                    then
                        let customCodeVal =
                            (tycon.TryGetMember g "CustomHashCode" [ g.IEqualityComparer_ty ]).Value

                        let tinst, ty = mkMinimalTy g tcref
                        let thisv, thise = mkThisVar g m ty

                        thisv,
                        mkApps
                            g
                            ((exprForValRef m customCodeVal, customCodeVal.Type),
                             (if isNil tinst then [] else [ tinst ]),
                             [ thise; compe ],
                             m)
                    else
                        hashf g tcref tycon compe

                mkLambdas g m tps [ thisv; compv ] (hashe, g.int_ty)

            // build the equals rhs
            let withcEqualsExpr =
                let tinst, ty = mkMinimalTy g tcref
                let thisv, thise = mkThisVar g m ty
                let thatobjv, thatobje = mkCompGenLocal m "obj" g.obj_ty_ambivalent
                let thatv, thate = mkCompGenLocal m "that" ty
                let compv, compe = mkCompGenLocal m "comp" g.IEqualityComparer_ty

                // if the new overload is available, use it
                // otherwise, generate the whole equals thing
                let equalse =
                    match withcEqualsExactValOption with
                    | Some withcEqualsExactVal ->
                         mkIsInstConditional
                             g
                             m
                             ty
                             thatobje
                             thatv
                             (mkApps
                                 g
                                 ((exprForValRef m withcEqualsExactVal, withcEqualsExactVal.Type),
                                  (if isNil tinst then [] else [ tinst ]),
                                  [ thise; mkRefTupled g m [ thate; compe ] [ty; g.IEqualityComparer_ty ] ],
                                  m))
                             (mkFalse g m)
                    | None ->
                        equalsf g tcref tycon thise thatobje (thatv, thate) compe false

                mkMultiLambdas g m tps [ [ thisv ]; [ thatobjv; compv ] ] (equalse, g.bool_ty)

            let objGetHashCodeExpr =
                let tinst, ty = mkMinimalTy g tcref

                let thisv, thise = mkThisVar g m ty
                let unitv, _ = mkCompGenLocal m "unitArg" g.unit_ty

                let hashe =
                    if isUnitTy g ty then
                        mkZero g m
                    else

                        let compe = mkILCallGetEqualityComparer g m

                        mkApps
                            g
                            ((exprForValRef m withcGetHashCodeVal, withcGetHashCodeVal.Type),
                             (if isNil tinst then [] else [ tinst ]),
                             [ thise; compe ],
                             m)

                mkLambdas g m tps [ thisv; unitv ] (hashe, g.int_ty)

            let withcEqualsExactExpr =
                let _tinst, ty = mkMinimalTy g tcref
                let thisv, thise = mkThisVar g m ty
                let thatv, thate = mkCompGenLocal m "obj" ty
                let compv, compe = mkCompGenLocal m "comp" g.IEqualityComparer_ty

                let equalse = equalsf g tcref tycon thise thate (thatv, thate) compe true

                mkMultiLambdas g m tps [ [ thisv ]; [ thatv; compv ] ] (equalse, g.bool_ty)

            [
                (mkCompGenBind withcGetHashCodeVal.Deref withcGetHashCodeExpr)
                (mkCompGenBind objGetHashCodeVal.Deref objGetHashCodeExpr)
                match withcEqualsExactValOption with
                | Some withcEqualsExactVal -> mkCompGenBind withcEqualsExactVal.Deref withcEqualsExactExpr
                | None -> ()
                (mkCompGenBind withcEqualsVal.Deref withcEqualsExpr)
            ]

    if tycon.IsUnionTycon then
        mkStructuralEquatable mkUnionHashWithComparer mkUnionEqualityWithComparer
    elif (tycon.IsRecordTycon || tycon.IsStructOrEnumTycon) then
        mkStructuralEquatable mkRecdHashWithComparer mkRecdEqualityWithComparer
    elif tycon.IsFSharpException then
        mkStructuralEquatable mkExnHashWithComparer mkExnEqualityWithComparer
    else
        []

let MakeBindingsForEqualsAugmentation (g: TcGlobals) (tycon: Tycon) =
    let tcref = mkLocalTyconRef tycon
    let m = tycon.Range
    let tps = tycon.Typars

    let mkEquals equalsf =
        match tycon.GeneratedHashAndEqualsValues with
        | None -> []
        | Some(objEqualsVal, nocEqualsVal) ->
            // this is the body of the real strongly typed implementation
            let nocEqualsExpr =
                let thisv, thatv, equalse = equalsf g tcref tycon
                mkLambdas g m tps [ thisv; thatv ] (equalse, g.bool_ty)

            // this is the body of the override
            let objEqualsExpr =
                let tinst, ty = mkMinimalTy g tcref

                let thisv, thise = mkThisVar g m ty
                let thatobjv, thatobje = mkCompGenLocal m "obj" g.obj_ty_ambivalent

                let equalse =
                    if isUnitTy g ty then
                        mkTrue g m
                    else

                        let thatv, thate = mkCompGenLocal m "that" ty

                        mkIsInstConditional
                            g
                            m
                            ty
                            thatobje
                            thatv
                            (mkApps
                                g
                                ((exprForValRef m nocEqualsVal, nocEqualsVal.Type),
                                 (if isNil tinst then [] else [ tinst ]),
                                 [ thise; thate ],
                                 m))
                            (mkFalse g m)

                mkLambdas g m tps [ thisv; thatobjv ] (equalse, g.bool_ty)

            [
                mkCompGenBind nocEqualsVal.Deref nocEqualsExpr
                mkCompGenBind objEqualsVal.Deref objEqualsExpr
            ]

    if tycon.IsFSharpException then
        mkEquals mkExnEquality
    elif tycon.IsUnionTycon then
        mkEquals mkUnionEquality
    elif tycon.IsRecordTycon || tycon.IsStructOrEnumTycon then
        mkEquals mkRecdEquality
    else
        []

let rec TypeDefinitelyHasEquality g ty =
    let appTy = tryAppTy g ty

    match appTy with
    | ValueSome(tcref, _) when EntityHasWellKnownAttribute g WellKnownEntityAttributes.NoEqualityAttribute tcref.Deref -> false
    | _ ->
        if ty |> IsTyparTyWithConstraint g _.IsSupportsEquality then
            true
        else
            match ty with
            | SpecialEquatableHeadType g tinst -> tinst |> List.forall (TypeDefinitelyHasEquality g)
            | SpecialNotEquatableHeadType g _ -> false
            | _ ->
                // The type is equatable because it has Object.Equals(...)
                match appTy with
                | ValueSome(tcref, tinst) ->
                    // Give a good error for structural types excluded from the equality relation because of their fields
                    not (
                        TyconIsCandidateForAugmentationWithEquals g tcref.Deref
                        && Option.isNone tcref.GeneratedHashAndEqualsWithComparerValues
                    )
                    &&
                    // Check the (possibly inferred) structural dependencies
                    (tinst, tcref.Typars)
                    ||> List.lengthsEqAndForall2 (fun ty tp -> not tp.EqualityConditionalOn || TypeDefinitelyHasEquality g ty)
                | _ -> false

let MakeValsForUnionAugmentation g (tcref: TyconRef) =
    let m = tcref.Range
    let _, tmty = mkMinimalTy g tcref
    let vis = tcref.TypeReprAccessibility
    let tps = tcref.Typars

    tcref.UnionCasesAsList
    |> List.map (fun uc ->
        // Unlike other generated items, the 'IsABC' properties are visible, not considered compiler-generated
        let v =
            mkImpliedValSpec g uc.Range tcref tmty vis None (PrettyNaming.unionCaseTesterPropertyPrefix + uc.CompiledName) (tps +-> (mkIsCaseTy g tmty)) unitArg true

        g.AddValGeneratedAttributes v m
        v)

let MakeBindingsForUnionAugmentation g (tycon: Tycon) (vals: ValRef list) =
    let tcref = mkLocalTyconRef tycon
    let m = tycon.Range
    let tps = tycon.Typars
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thise = mkThisVar g m ty
    let unitv, _ = mkCompGenLocal m "unitArg" g.unit_ty

    (tcref.UnionCasesAsRefList, vals)
    ||> List.map2 (fun ucr v ->
        let isdata = mkUnionCaseTest g (thise, ucr, tinst, m)
        let expr = mkLambdas g m tps [ thisv; unitv ] (isdata, g.bool_ty)
        mkCompGenBind v.Deref expr)

//-------------------------------------------------------------------------
// Build reflection-free ToString functions for union and record types.
//
// Under --reflectionfree the reflective 'sprintf "%+A"' ToString is unavailable, so we build a structural
// one here (during type augmentation, so the 'string' operator calls flow through the optimizer and get
// specialised - e.g. an int field renders via a direct, allocation-free ToString rather than a boxed call).
//-------------------------------------------------------------------------

// Guard deep recursion with a catchable exception, as C# records' PrintMembers do, when the runtime provides
// it. A type whose fields are all primitive cannot nest, so it skips the guard.
let mkToStringRecursionGuard (g: TcGlobals, m: Text.range, fieldTys: TType list, body: Expr) =
    let isPrimitive (ty: TType) =
        isIntegerTy g ty
        || isFpTy g ty
        || isDecimalTy g ty
        || isStringTy g ty
        || typeEquiv g g.char_ty ty
        || isBoolTy g ty
        || isUnitTy g ty
        || isEnumTy g ty

    if fieldTys |> List.forall isPrimitive then
        body
    else
        match g.TryFindSysILTypeRef "System.Runtime.CompilerServices.RuntimeHelpers" with
        | Some tref ->
            let mspec =
                mkILNonGenericStaticMethSpecInTy (mkILNonGenericBoxedTy tref, "EnsureSufficientExecutionStack", [], ILType.Void)

            mkSequential m (mkAsmExpr ([ mkNormalCall mspec ], [], [], [], m)) body
        | None -> body

let StructOverridesObjectMember (g: TcGlobals, amap: Import.ImportMap, m: Text.range, ty: TType, memberName: string) =
    // In a struct, a virtual method that is not a new slot can only override a System.Object member.
    // A C# interface implementation is a new slot, and F# explicit interface implementations are not listed.
    GetImmediateIntrinsicMethInfosOfType (Some memberName, AccessibleFromSomewhere) g amap m ty
    |> List.exists (fun minfo -> minfo.IsVirtual && not minfo.IsNewSlot)
    // A record or union that does not define ToString gets a generated override, which is not listed above.
    || memberName = "ToString" && (isRecdTy g ty || isUnionTy g ty)

// A byref-like value can be neither boxed nor passed to the 'string' operator, so call its own ToString. Without
// one, show the name of its type, as Object.ToString does.
let mkByrefLikeFieldToString (g: TcGlobals, amap: Import.ImportMap, m: Text.range, fieldTy: TType, fe: Expr) =
    if StructOverridesObjectMember(g, amap, m, fieldTy, "ToString") then
        let v, _ = mkCompGenLocal m "field" fieldTy
        let mspec = mkILNonGenericInstanceMethSpecInTy (g.ilg.typ_Object, "ToString", [], g.ilg.typ_String)

        let callToString =
            TOp.ILCall(true, false, false, false, PossibleConstrainedCall fieldTy, false, false, mspec.MethodRef, [], [], [ g.string_ty ])

        mkCompGenLet m v fe (Expr.Op(callToString, [], [ mkValAddr m true (mkLocalValRef v) ], m))
    else
        mkString g m (fullDisplayTextOfTyconRef (tcrefOfAppTy g fieldTy))

// Render one field value as a string the way option/list do (LanguagePrimitives.anyToStringShowingNull):
// a null reference renders as "null", everything else via the 'string' operator. A value-type field can
// never be null, so it skips the box+null-guard and renders directly.
let mkFieldToString (g: TcGlobals, amap: Import.ImportMap, m: Text.range, fe: Expr) =
    let fieldTy = tyOfExpr g fe

    if isByrefLikeTy g m fieldTy then
        mkByrefLikeFieldToString (g, amap, m, fieldTy, fe)
    elif typeEquiv g (mkVoidPtrTy g) fieldTy then
        // A raw pointer can be neither boxed nor a type argument, so show its address, as for a nativeptr.
        mkCallStringOperator g m g.nativeint_ty (mkAsmExpr ([], [], [ fe ], [ g.nativeint_ty ], m))
    elif isStructTy g fieldTy then
        mkCallStringOperator g m fieldTy fe
    else
        let v, ve = mkCompGenLocal m "field" fieldTy
        mkCompGenLet m v fe (mkNonNullCond g m g.string_ty (mkCallBox g m fieldTy ve) (mkCallStringOperator g m fieldTy ve) (mkString g m "null"))

// A record's ToString as a single line "{ F1 = v1; F2 = v2 }" (no line breaks, unlike "%+A").
// openBrace/closeBrace are "{ "/" }" for records and "{| "/" |}" for anonymous records.
let mkRecdToString (g: TcGlobals, amap: Import.ImportMap, tcref: TyconRef, tycon: Tycon, openBrace: string, closeBrace: string) =
    let m = tycon.Range
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thise = mkThisVar g m ty

    let fieldParts =
        tcref.AllInstanceFieldsAsList
        |> List.mapi (fun i fspec ->
            let fref = tcref.MakeNestedRecdFieldRef fspec
            let value = mkFieldToString (g, amap, m, mkRecdFieldGetViaExprAddr (thise, fref, tinst, m))
            let nameEq = mkString g m (fspec.DisplayNameCore + " = ")
            if i = 0 then [ nameEq; value ] else [ mkString g m "; "; nameEq; value ])
        |> List.concat

    let close =
        if List.isEmpty fieldParts then
            // Avoid a double space in an empty record.
            closeBrace.TrimStart()
        else closeBrace
    let parts = mkString g m openBrace :: fieldParts @ [ mkString g m close ]
    let fieldTys = tcref.AllInstanceFieldsAsList |> List.map (fun fspec -> fspec.FormalType)
    thisv, mkToStringRecursionGuard (g, m, fieldTys, mkStringConcat (g, m, parts))

// A union's ToString as a match over the cases building "CaseName(f0, f1, ...)" (or just "CaseName" for a
// nullary case).
let mkUnionToString (g: TcGlobals, amap: Import.ImportMap, tcref: TyconRef, tycon: Tycon) =
    let m = tycon.Range
    let tinst, ty = mkMinimalTy g tcref
    let thisv, thise = mkThisVar g m ty
    let mbuilder = MatchBuilder(DebugPointAtBinding.NoneAtInvisible, m)

    let mkResult (ucase: UnionCase) =
        let cref = tcref.MakeNestedUnionCaseRef ucase
        let rfields = ucase.RecdFields

        if isNil rfields then
            mkString g m ucase.DisplayNameCore
        else
            // provene is an expression proven to be of this case (the value itself for struct unions,
            // otherwise a 'UnionCaseProof'), from which fields can be read.
            let mkBody (provene: Expr) =
                let fieldStrs =
                    rfields
                    |> List.mapi (fun j _ -> mkFieldToString (g, amap, m, mkUnionCaseFieldGetProvenViaExprAddr (provene, cref, tinst, j, m)))

                let sep = mkString g m ", "

                let fieldsWithSeps =
                    fieldStrs |> List.mapi (fun i fe -> if i = 0 then [ fe ] else [ sep; fe ]) |> List.concat

                let parts = mkString g m (ucase.DisplayNameCore + "(") :: fieldsWithSeps @ [ mkString g m ")" ]
                mkStringConcat (g, m, parts)

            if cref.Tycon.IsStructOrEnumTycon then
                mkBody thise
            else
                let ucv, ucve = mkCompGenLocal m "thisCast" (mkProvenUnionCaseTy cref tinst)
                mkCompGenLet m ucv (mkUnionCaseProof (thise, cref, tinst, m)) (mkBody ucve)

    let cases =
        tcref.UnionCasesAsList
        |> List.map (fun ucase ->
            let cref = tcref.MakeNestedUnionCaseRef ucase
            mkCase (DecisionTreeTest.UnionCase(cref, tinst), mbuilder.AddResultTarget(mkResult ucase)))

    let dtree = TDSwitch(thise, cases, None, m)

    let fieldTys =
        tcref.UnionCasesAsList |> List.collect (fun uc -> uc.RecdFields) |> List.map (fun rf -> rf.FormalType)

    thisv, mkToStringRecursionGuard (g, m, fieldTys, mbuilder.Close(dtree, m, g.string_ty))

let mkToString (g: TcGlobals, amap: Import.ImportMap, tycon: Tycon) =
    let tcref = mkLocalTyconRef tycon

    if tycon.IsUnionTycon then
        mkUnionToString (g, amap, tcref, tycon)
    else
        mkRecdToString (g, amap, tcref, tycon, "{ ", " }")

let TyconIsCandidateForAugmentationWithToString (g: TcGlobals, tycon: Tycon) =
    g.useReflectionFreeCodeGen && (tycon.IsUnionTycon || tycon.IsRecordTycon)

let MakeValsForToStringAugmentation (g: TcGlobals, tcref: TyconRef) =
    let _, ty = mkMinimalTy g tcref
    let vis = tcref.Accessibility
    let tps = tcref.Typars
    mkValSpec g tcref ty vis (Some(mkToStringSlotSig g)) "ToString" (tps +-> (mkToStringTy (g, ty))) unitArg false

let MakeBindingsForToStringAugmentation (g: TcGlobals, amap: Import.ImportMap, tycon: Tycon, toStringVal: Val) =
    let m = tycon.Range
    let tps = tycon.Typars
    let thisv, body = mkToString (g, amap, tycon)
    let unitv, _ = mkCompGenLocal m "unitArg" g.unit_ty
    let expr = mkLambdas g m tps [ thisv; unitv ] (body, g.string_ty)
    [ mkCompGenBind toStringVal expr ]
