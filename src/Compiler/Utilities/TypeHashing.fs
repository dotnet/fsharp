module internal Internal.Utilities.TypeHashing

open System

open Internal.Utilities.Rational
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.Syntax
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeOps

type ObserverVisibility =
    | PublicOnly
    | PublicAndInternal

[<AutoOpen>]
module internal HashingPrimitives =

    type Hash = int64

    /// FNV-1a 64-bit over UTF-16 code units – deterministic across processes
    /// (unlike String.GetHashCode which is randomized in .NET 6+).
    let hashStableString (s: string) : Hash =
        let mutable h = 0xCBF29CE484222325UL

        for c in s do
            h <- (h ^^^ uint64 c) * 0x100000001B3UL

        int64 h

    let hashText (s: string) : Hash = hashStableString s

    let inline combineHash (acc: Hash) (y: Hash) : Hash = (acc ^^^ y) * 1099511628211L
    let inline pipeToHash (value: Hash) (acc: Hash) = combineHash acc value
    let inline addFullStructuralHash value (acc: Hash) = combineHash acc (int64 (hash value))

    let inline hashListOrderMatters ([<InlineIfLambda>] func) (items: #seq<'T>) : Hash =
        let mutable acc = 0L

        for i in items do
            let valHash = func i
            // We are calling hashListOrderMatters for things like list of types, list of properties, list of fields etc. The ones which are visibility-hidden will return 0, and are omitted.
            if valHash <> 0L then
                acc <- combineHash acc valHash

        acc

    /// MurmurHash3 fmix64 finalizer: spreads every input bit over the result (so items differing only in high bits
    /// cannot cancel in a sum) and maps 0 to 0 (so hidden items still contribute nothing).
    let mixHash (h: Hash) : Hash =
        let mutable x = uint64 h
        x <- (x ^^^ (x >>> 33)) * 0xff51afd7ed558ccdUL
        x <- (x ^^^ (x >>> 33)) * 0xc4ceb9fe1a85ec53UL
        int64 (x ^^^ (x >>> 33))

    let inline hashListOrderIndependent ([<InlineIfLambda>] func) (items: #seq<'T>) : Hash =
        let mutable acc = 0L

        for i in items do
            let valHash = func i
            acc <- acc + mixHash valHash

        acc

    let (@@) (h1: Hash) (h2: Hash) = combineHash h1 h2

    /// Maximum number of tokens emitted when generating type structure fingerprints.
    /// Limits memory usage and prevents infinite type loops.
    [<Literal>]
    let MaxTokenCount = 256

[<AutoOpen>]
module internal HashUtilities =

    let private hashEntityRefName (xref: EntityRef) name =
        let tag =
            if xref.IsNamespace then
                TextTag.Namespace
            elif xref.IsModule then
                TextTag.Module
            elif xref.IsTypeAbbrev then
                TextTag.Alias
            elif xref.IsFSharpDelegateTycon then
                TextTag.Delegate
            elif xref.IsILEnumTycon || xref.IsFSharpEnumTycon then
                TextTag.Enum
            elif xref.IsStructOrEnumTycon then
                TextTag.Struct
            elif isInterfaceTyconRef xref then
                TextTag.Interface
            elif xref.IsUnionTycon then
                TextTag.Union
            elif xref.IsRecordTycon then
                TextTag.Record
            else
                TextTag.Class

        (int64 (hash tag)) @@ (hashText name)

    let hashTyconRefImpl (tcref: TyconRef) =
        let demangled = tcref.DisplayNameWithStaticParameters
        let tyconHash = hashEntityRefName tcref demangled

        tcref.CompilationPath.AccessPath
        |> hashListOrderMatters (fst >> hashText)
        |> pipeToHash tyconHash

module HashIL =

    let hashILTypeRef (tref: ILTypeRef) =
        tref.Enclosing
        |> hashListOrderMatters hashText
        |> pipeToHash (hashText tref.Name)

    let private hashILArrayShape (sh: ILArrayShape) : Hash = int64 sh.Rank

    let rec hashILType (ty: ILType) : Hash =
        match ty with
        | ILType.Void -> int64 (hash ILType.Void)
        | ILType.Array(sh, t) -> hashILType t @@ hashILArrayShape sh
        | ILType.Value t
        | ILType.Boxed t -> hashILTypeRef t.TypeRef @@ (t.GenericArgs |> hashListOrderMatters hashILType)
        | ILType.Ptr t
        | ILType.Byref t -> hashILType t
        | ILType.FunctionPointer t -> hashILCallingSignature t
        | ILType.TypeVar n -> int64 (hash n)
        | ILType.Modified(_, _, t) -> hashILType t

    and hashILCallingSignature (signature: ILCallingSignature) =
        let res = signature.ReturnType |> hashILType
        signature.ArgTypes |> hashListOrderMatters hashILType |> pipeToHash res

module HashAccessibility =

    let isHiddenToObserver (TAccess access) (observer: ObserverVisibility) =
        let isInternalCompPath x =
            match x with
            | CompPath(ILScopeRef.Local, _, []) -> true
            | _ -> false

        match access with
        | [] -> false
        | _ when List.forall isInternalCompPath access ->
            match observer with
            // The 'access' means internal, but our observer can see it (e.g. because of IVT attribute)
            | PublicAndInternal -> false
            | PublicOnly -> true
        | _ -> true

module rec HashTypes =

    /// Hash a reference to a type
    let hashTyconRef tcref = hashTyconRefImpl tcref

    /// Hash the flags of a member
    let hashMemberFlags (memFlags: SynMemberFlags) = int64 (hash memFlags)

    /// Hash a constant by its full value, so that e.g. 0L and -1L, 0.0 and -0.0, or 1.0M and 1.00M differ
    let hashConst (constVal: Const) : Hash =
        match constVal with
        | Const.Bool b -> if b then 1L else 0L
        | Const.SByte x -> int64 x
        | Const.Byte x -> int64 x
        | Const.Int16 x -> int64 x
        | Const.UInt16 x -> int64 x
        | Const.Int32 x -> int64 x
        | Const.UInt32 x -> int64 x
        | Const.Int64 x -> x
        | Const.UInt64 x -> int64 x
        | Const.IntPtr x -> x
        | Const.UIntPtr x -> int64 x
        | Const.Single x -> BitConverter.DoubleToInt64Bits(float x)
        | Const.Double x -> BitConverter.DoubleToInt64Bits x
        | Const.Char x -> int64 x
        | Const.String x -> hashText x
        | Const.Decimal x -> Decimal.GetBits x |> Array.fold (fun acc bits -> acc @@ int64 bits) 0L
        | Const.Unit
        | Const.Zero -> 0L

    // Assembly attributes are hashed without TcGlobals, so attribute arguments cannot use hashTType.
    let rec private hashTypeInAttribArg ty =
        match stripTyparEqns ty with
        | TType_app(tcref, tys, _) when tcref.IsTypeAbbrev -> hashTypeInAttribArg (reduceTyconRefAbbrev tcref tys)
        | TType_app(tcref, tys, _) ->
            tys
            |> hashListOrderMatters hashTypeInAttribArg
            |> pipeToHash (hashTyconRef tcref)
        | TType_tuple(_, tys) -> tys |> hashListOrderMatters hashTypeInAttribArg
        | TType_fun(domainTy, rangeTy, _) -> hashTypeInAttribArg domainTy @@ hashTypeInAttribArg rangeTy
        | TType_anon _
        | TType_forall _
        | TType_ucase _
        | TType_var _
        | TType_measure _ -> 0L

    let rec private hashAttribArgExpr expr =
        match stripDebugPoints expr with
        | Expr.Const(c, _, ty) -> hashConst c @@ hashTypeInAttribArg ty
        | Expr.Op(TOp.Array, [ elemTy ], args, _) ->
            args
            |> hashListOrderMatters hashAttribArgExpr
            |> pipeToHash (hashTypeInAttribArg elemTy)
        | Expr.Op(TOp.Coerce, _, [ arg ], _) -> hashAttribArgExpr arg
        // typeof<_> and typedefof<_>
        | Expr.App(Expr.Val(vref, _, _), _, tys, [], _) ->
            tys
            |> hashListOrderMatters hashTypeInAttribArg
            |> pipeToHash (hashText vref.LogicalName)
        | _ -> 0L

    /// Hash an attribute 'Type(arg1, ..., argN, Name = value)'
    let hashAttrib (Attrib(tyconRef = tcref; unnamedArgs = args; propVal = namedArgs)) =
        let namedArgsHash =
            namedArgs
            |> hashListOrderIndependent (fun (AttribNamedArg(name, ty, isField, AttribExpr(_, value))) ->
                hashText name
                @@ hashTypeInAttribArg ty
                @@ (if isField then 1L else 2L)
                @@ hashAttribArgExpr value)

        args
        |> hashListOrderMatters (fun (AttribExpr(_, value)) -> hashAttribArgExpr value)
        |> pipeToHash namedArgsHash
        |> pipeToHash (hashTyconRef tcref)

    let hashAttributeList attrs =
        attrs |> hashListOrderIndependent hashAttrib

    let private hashTyparRef (typar: Typar) =
        hashText typar.DisplayName
        |> addFullStructuralHash typar.Rigidity
        |> addFullStructuralHash typar.StaticReq

    let private hashTyparRefWithInfo (typar: Typar) =
        hashTyparRef typar @@ hashAttributeList typar.Attribs

    let private hashConstraint (g: TcGlobals) struct (tp, tpc) =
        let tpHash = hashTyparRefWithInfo tp

        match tpc with
        | TyparConstraint.CoercesTo(tgtTy, _) -> tpHash @@ 1 @@ hashTType g tgtTy
        | TyparConstraint.MayResolveMember(traitInfo, _) -> tpHash @@ 2 @@ hashTraitWithInfo (* denv *) g traitInfo
        | TyparConstraint.DefaultsTo(_, ty, _) -> tpHash @@ 3 @@ hashTType g ty
        | TyparConstraint.IsEnum(ty, _) -> tpHash @@ 4 @@ hashTType g ty
        | TyparConstraint.SupportsComparison _ -> tpHash @@ 5
        | TyparConstraint.SupportsEquality _ -> tpHash @@ 6
        | TyparConstraint.IsDelegate(aty, bty, _) -> tpHash @@ 7 @@ hashTType g aty @@ hashTType g bty
        | TyparConstraint.SupportsNull _ -> tpHash @@ 8
        | TyparConstraint.IsNonNullableStruct _ -> tpHash @@ 9
        | TyparConstraint.IsUnmanaged _ -> tpHash @@ 10
        | TyparConstraint.IsReferenceType _ -> tpHash @@ 11
        | TyparConstraint.SimpleChoice(tys, _) -> tpHash @@ 12 @@ (tys |> hashListOrderIndependent (hashTType g))
        | TyparConstraint.RequiresDefaultConstructor _ -> tpHash @@ 13
        | TyparConstraint.NotSupportsNull _ -> tpHash @@ 14
        | TyparConstraint.AllowsRefStruct _ -> tpHash @@ 15

    /// Hash type parameter constraints
    let private hashConstraints (g: TcGlobals) cxs =
        cxs |> hashListOrderIndependent (hashConstraint g)

    let private hashTraitWithInfo (g: TcGlobals) traitInfo =
        let nameHash = hashText traitInfo.MemberLogicalName
        let memberHash = hashMemberFlags traitInfo.MemberFlags

        let returnTypeHash =
            match traitInfo.CompiledReturnType with
            | Some t -> hashTType g t
            | _ -> -1

        traitInfo.CompiledObjectAndArgumentTypes
        |> hashListOrderIndependent (hashTType g)
        |> pipeToHash nameHash
        |> pipeToHash returnTypeHash
        |> pipeToHash memberHash

    /// Hash a unit of measure expression
    let private hashMeasure g unt =
        let measureVarsWithExponents =
            ListMeasureVarOccsWithNonZeroExponents unt
            |> List.sortBy (fun (tp: Typar, _) -> tp.DisplayName)

        let measureConsWithExponents = ListMeasureConOccsWithNonZeroExponents g false unt

        let varHash =
            measureVarsWithExponents
            |> hashListOrderIndependent (fun (typar, exp: Rational) -> hashTyparRef typar @@ int64 (hash exp))

        let conHash =
            measureConsWithExponents
            |> hashListOrderIndependent (fun (tcref, exp: Rational) -> hashTyconRef tcref @@ int64 (hash exp))

        varHash @@ conHash

    // Nullable metadata is only emitted with --checknulls+; otherwise inferred nullness depends on method bodies
    let private hashNullness (g: TcGlobals) (nullness: Nullness) =
        if not (g.langFeatureNullness && g.checkNullness) then
            0L
        else
            match nullness.Evaluate() with
            | NullnessInfo.WithNull -> 1L
            | NullnessInfo.WithoutNull -> 2L
            | NullnessInfo.AmbivalentToNull -> 3L

    /// Hash a type, taking precedence into account to insert brackets where needed
    let hashTType (g: TcGlobals) ty =

        match stripTyparEqns ty |> (stripTyEqns g) with
        | TType_ucase(UnionCaseRef(tc, _), args) -> args |> hashListOrderMatters (hashTType g) |> pipeToHash (hashTyconRef tc)
        | TType_app(tc, args, nullness) ->
            args
            |> hashListOrderMatters (hashTType g)
            |> pipeToHash (hashTyconRef tc)
            |> pipeToHash (hashNullness g nullness)
        | TType_anon(anonInfo, tys) ->
            tys
            |> hashListOrderMatters (hashTType g)
            |> pipeToHash (anonInfo.SortedNames |> hashListOrderMatters hashText)
            |> addFullStructuralHash (evalAnonInfoIsStruct anonInfo)
        | TType_tuple(tupInfo, t) ->
            t
            |> hashListOrderMatters (hashTType g)
            |> addFullStructuralHash (evalTupInfoIsStruct tupInfo)
        // Hash a first-class generic type.
        | TType_forall(tps, tau) -> tps |> hashListOrderMatters hashTyparRef |> pipeToHash (hashTType g tau)
        | TType_fun(_, _, nullness) ->
            let argTys, retTy = stripFunTy g ty

            argTys
            |> hashListOrderMatters (hashTType g)
            |> pipeToHash (hashTType g retTy)
            |> pipeToHash (hashNullness g nullness)
        | TType_var(r, nullness) -> hashTyparRefWithInfo r |> pipeToHash (hashNullness g nullness)
        | TType_measure unt -> hashMeasure g unt

    // Hash a single argument, including its name and type
    let private hashArgInfo (g: TcGlobals) (ty, argInfo: ArgReprInfo) =

        let attributesHash = hashAttributeList (argInfo.Attribs.AsList())

        let nameHash =
            match argInfo.Name with
            | Some i -> hashText i.idText
            | _ -> -1L

        let typeHash = hashTType g ty

        typeHash @@ nameHash @@ attributesHash

    let private hashCurriedArgInfos (g: TcGlobals) argInfos =
        argInfos
        |> hashListOrderMatters (fun l -> l |> hashListOrderMatters (hashArgInfo g))

    /// Hash a single type used as the type of a member or value
    let hashTopType (g: TcGlobals) argInfos retTy cxs =
        let retTypeHash = hashTType g retTy
        let cxsHash = hashConstraints g cxs
        let argHash = hashCurriedArgInfos g argInfos

        retTypeHash @@ cxsHash @@ argHash

    let private hashTyparInclConstraints (g: TcGlobals) (typar: Typar) =
        typar.Constraints
        |> hashListOrderIndependent (fun tpc -> hashConstraint g (typar, tpc))
        |> pipeToHash (hashTyparRef typar)

    /// Hash type parameters
    let hashTyparDecls (g: TcGlobals) (typars: Typars) =
        typars |> hashListOrderMatters (hashTyparInclConstraints g)

    let private hashUncurriedSig (g: TcGlobals) typarInst argInfos retTy =
        typarInst
        |> hashListOrderMatters (fun (typar, ttype) -> hashTyparInclConstraints g typar @@ hashTType g ttype)
        |> pipeToHash (hashTopType g argInfos retTy [])

    let private hashMemberSigCore (g: TcGlobals) memberToParentInst (typarInst, methTypars: Typars, argInfos, retTy) =
        typarInst
        |> hashListOrderMatters (fun (typar, ttype) -> hashTyparInclConstraints g typar @@ hashTType g ttype)
        |> pipeToHash (hashTopType g argInfos retTy [])
        |> pipeToHash (
            memberToParentInst
            |> hashListOrderMatters (fun (typar, ty) -> hashTyparRef typar @@ hashTType g ty)
        )
        |> pipeToHash (hashTyparDecls g methTypars)

    let hashMemberType (g: TcGlobals) vref typarInst argInfos retTy =
        match PartitionValRefTypars g vref with
        | Some(_, _, memberMethodTypars, memberToParentInst, _) ->
            hashMemberSigCore g memberToParentInst (typarInst, memberMethodTypars, argInfos, retTy)
        | None -> hashUncurriedSig g typarInst argInfos retTy

module HashTastMemberOrVals =
    open HashTypes

    // Seeding the value slot keeps an attribute moved to the return value from hashing the same
    let private hashValAndReturnAttribs attribs retAttribs =
        (hashAttributeList attribs @@ 1L) @@ hashAttributeList retAttribs

    let private hashMember (g: TcGlobals, observer) typarInst (v: Val) =
        let vref = mkLocalValRef v

        if HashAccessibility.isHiddenToObserver vref.Accessibility observer then
            0L
        else
            let membInfo = Option.get vref.MemberInfo
            let _tps, argInfos, retTy, retInfo = GetTypeOfMemberInFSharpForm g vref

            let memberFlagsHash = hashMemberFlags membInfo.MemberFlags
            let parentTypeHash = hashTyconRef membInfo.ApparentEnclosingEntity
            let memberTypeHash = hashMemberType g vref typarInst argInfos retTy
            let flagsHash = int64 (hash v.val_flags.PickledBits)
            let nameHash = hashText v.DisplayNameCoreMangled

            let attribsHash = hashValAndReturnAttribs v.Attribs (retInfo.Attribs.AsList())

            let combinedHash =
                memberFlagsHash
                @@ parentTypeHash
                @@ memberTypeHash
                @@ flagsHash
                @@ nameHash
                @@ attribsHash

            combinedHash

    let private hashNonMemberVal (g: TcGlobals, observer) (tps, v: Val, tau, cxs) =
        if HashAccessibility.isHiddenToObserver v.Accessibility observer then
            0L
        else
            let (ValReprInfo(_, _, retInfo) as valReprInfo) = arityOfValForDisplay v
            let nameHash = hashText v.DisplayNameCoreMangled
            let typarHash = hashTyparDecls g tps
            let argInfos, retTy = GetTopTauTypeInFSharpForm g valReprInfo.ArgInfos tau v.Range
            let typeHash = hashTopType g argInfos retTy cxs
            let flagsHash = int64 (hash v.val_flags.PickledBits)

            let attribsHash = hashValAndReturnAttribs v.Attribs (retInfo.Attribs.AsList())

            let combinedHash = nameHash @@ typarHash @@ typeHash @@ flagsHash @@ attribsHash

            // Include literal constant value in hash for deterministic builds
            match v.LiteralValue with
            | Some constVal ->
                let constHash = hashConst constVal
                combinedHash @@ constHash
            | None -> combinedHash

    let hashValOrMemberNoInst (g, obs) (vref: ValRef) =
        match vref.MemberInfo with
        | None ->
            let tps, tau = vref.GeneralizedType

            let cxs =
                tps
                |> Seq.collect (fun tp -> tp.Constraints |> Seq.map (fun cx -> struct (tp, cx)))

            hashNonMemberVal (g, obs) (tps, vref.Deref, tau, cxs)
        | Some _ -> hashMember (g, obs) emptyTyparInst vref.Deref

/// <summary>
/// StructuralUtilities: produce a conservative structural fingerprint of <c>TType</c>.
///
/// Current (sole) usage:
///   Key in the typeSubsumptionCache. The key must never give a false positive
///   (two non-subsuming types producing identical token sequences). False negatives
///   are acceptable and simply reduce cache hit rate.
///
/// Properties:
///   * Uses per-compilation stamps (entities, typars, anon records, measures).
///   * Emits shape for union cases (declaring type stamp + case name), tuple structness,
///     function arrows, forall binders, nullness, measures, generic arguments.
///   * Does not include type constraints.
///
/// Non-goals:
///   * Cross-compilation stability.
///   * Perfect canonicalisation or alpha-equivalence collapsing.
///
/// </summary>
module StructuralUtilities =
    open Internal.Utilities.Library.Extras

    [<Struct; NoComparison; RequireQualifiedAccess>]
    type TypeToken =
        | Stamp of int
        | UCase of int
        | Nullness of int
        | NullnessUnsolved
        | TupInfo of int
        | Forall of int
        | MeasureOne
        | MeasureDenominator of int
        | MeasureNumerator of int
        | Solved of int
        | Unsolved of int
        | Rigid of int

    let private hashTokenArray (tokens: TypeToken[]) : int =
        let mutable acc = 0L

        for t in tokens do
            acc <- combineHash acc (int64 (hash t))

        int acc

    [<CustomEquality; NoComparison>]
    type TypeStructure =
        | Stable of hash: int * tokens: TypeToken[]
        // Unstable means that the type structure of a given TType may change because of constraint solving or Trace.Undo.
        | Unstable of hash: int * tokens: TypeToken[]
        | PossiblyInfinite

        override this.GetHashCode() =
            match this with
            | Stable(h, _) -> h
            | Unstable(h, _) -> h ||| 0x40000000
            | PossiblyInfinite -> 0

        override this.Equals(obj) =
            match obj with
            | :? TypeStructure as other ->
                match this, other with
                | Stable(h1, a), Stable(h2, b) -> h1 = h2 && a = b
                | Unstable(h1, a), Unstable(h2, b) -> h1 = h2 && a = b
                | PossiblyInfinite, PossiblyInfinite -> true
                | _ -> false
            | _ -> false

    type private GenerationContext() =
        member val TyparMap = System.Collections.Generic.Dictionary<Stamp, int>(4)
        member val Tokens = ResizeArray<TypeToken>(MaxTokenCount)
        member val EmitNullness = false with get, set
        member val Stable = true with get, set

        member this.Reset() =
            this.TyparMap.Clear()
            this.Tokens.Clear()
            this.EmitNullness <- false
            this.Stable <- true

    let private context =
        new System.Threading.ThreadLocal<GenerationContext>(fun () -> GenerationContext())

    let private getContext () =
        let ctx = context.Value
        ctx.Reset()
        ctx

    let inline private encodeNullness (n: NullnessInfo) =
        match n with
        | NullnessInfo.AmbivalentToNull -> 0
        | NullnessInfo.WithNull -> 1
        | NullnessInfo.WithoutNull -> 2

    let private emitNullness (ctx: GenerationContext) (n: Nullness) =
        if ctx.EmitNullness then
            ctx.Stable <- false

            let out = ctx.Tokens

            if out.Count < MaxTokenCount then
                match n.TryEvaluate() with
                | ValueSome k -> out.Add(TypeToken.Nullness(encodeNullness k))
                | ValueNone -> out.Add(TypeToken.NullnessUnsolved)

    let inline private emitStamp (ctx: GenerationContext) (stamp: Stamp) =
        let out = ctx.Tokens

        if out.Count < MaxTokenCount then
            // Emit low 32 bits first
            let lo = int (stamp &&& 0xFFFFFFFFL)
            out.Add(TypeToken.Stamp lo)
            // If high 32 bits are non-zero, emit them as another token
            let hi64 = stamp >>> 32

            if hi64 <> 0L && out.Count < MaxTokenCount then
                out.Add(TypeToken.Stamp(int hi64))

    let rec private emitMeasure (ctx: GenerationContext) (m: Measure) =
        let out = ctx.Tokens

        if out.Count >= MaxTokenCount then
            ()
        else
            match m with
            | Measure.Var mv -> emitStamp ctx mv.Stamp
            | Measure.Const(tcref, _) -> emitStamp ctx tcref.Stamp
            | Measure.Prod(m1, m2, _) ->
                emitMeasure ctx m1
                emitMeasure ctx m2
            | Measure.Inv m1 -> emitMeasure ctx m1
            | Measure.One _ -> out.Add(TypeToken.MeasureOne)
            | Measure.RationalPower(m1, r) ->
                emitMeasure ctx m1

                if out.Count < MaxTokenCount then
                    out.Add(TypeToken.MeasureNumerator(GetNumerator r))
                    out.Add(TypeToken.MeasureDenominator(GetDenominator r))

    let rec private emitTType (ctx: GenerationContext) (ty: TType) =
        let out = ctx.Tokens

        if out.Count >= MaxTokenCount then
            ()
        else
            match ty with
            | TType_ucase(u, tinst) ->
                emitStamp ctx u.TyconRef.Stamp

                if out.Count < MaxTokenCount then
                    out.Add(TypeToken.UCase(int (hashText u.CaseName)))

                for arg in tinst do
                    emitTType ctx arg

            | TType_app(tcref, tinst, n) ->
                emitStamp ctx tcref.Stamp
                emitNullness ctx n

                for arg in tinst do
                    emitTType ctx arg

            | TType_anon(info, tys) ->
                emitStamp ctx info.Stamp

                for arg in tys do
                    emitTType ctx arg

            | TType_tuple(tupInfo, tys) ->
                out.Add(TypeToken.TupInfo(if evalTupInfoIsStruct tupInfo then 1 else 0))

                for arg in tys do
                    emitTType ctx arg

            | TType_forall(tps, tau) ->
                for tp in tps do
                    ctx.TyparMap.[tp.Stamp] <- ctx.TyparMap.Count

                out.Add(TypeToken.Forall tps.Length)

                emitTType ctx tau

            | TType_fun(d, r, n) ->
                emitTType ctx d
                emitTType ctx r
                emitNullness ctx n

            | TType_var(r, n) ->
                emitNullness ctx n

                let typarId =
                    match ctx.TyparMap.TryGetValue r.Stamp with
                    | true, idx -> idx
                    | _ ->
                        let idx = ctx.TyparMap.Count
                        ctx.TyparMap.[r.Stamp] <- idx
                        idx

                // Solved may become unsolved, in case of Trace.Undo.
                if not r.IsFromError then
                    ctx.Stable <- false

                match r.Solution with
                | Some ty -> emitTType ctx ty
                | None ->
                    if out.Count < MaxTokenCount then
                        if r.Rigidity = TyparRigidity.Rigid then
                            out.Add(TypeToken.Rigid typarId)
                        else
                            out.Add(TypeToken.Unsolved typarId)

            | TType_measure m -> emitMeasure ctx m

    let private getTypeStructureOfStrippedTypeUncached (ty: TType) =
        let ctx = getContext ()
        emitTType ctx ty

        let out = ctx.Tokens

        // If the sequence got too long, just drop it, we could be dealing with an infinite type.
        if out.Count >= MaxTokenCount then
            PossiblyInfinite
        else
            let tokens = out.ToArray()
            let h = hashTokenArray tokens

            if not ctx.Stable then
                Unstable(h, tokens)
            else
                Stable(h, tokens)

    // Speed up repeated calls by memoizing results for types that yield a stable structure.
    let private getTypeStructureOfStrippedType =
        WeakMap.cacheConditionally
            (function
            | Stable _ -> true
            | _ -> false)
            getTypeStructureOfStrippedTypeUncached

    let tryGetTypeStructureOfStrippedType ty =
        match getTypeStructureOfStrippedType ty with
        | PossiblyInfinite -> ValueNone
        | ts -> ValueSome ts
