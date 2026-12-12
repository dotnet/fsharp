// Copyright (c) Microsoft Corporation. All Rights Reserved.

module internal FSharp.Compiler.TypedTreeDiff

open System
open System.Collections.Generic
open System.Text

open Internal.Utilities.Collections
open Internal.Utilities.Library
open FSharp.Compiler
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.EnvironmentHelpers
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeOps

/// Describes the high-level category for a symbol participating in a hot reload edit.
[<RequireQualifiedAccess>]
type SymbolKind =
    | Value
    | Entity

[<RequireQualifiedAccess>]
type SymbolMemberKind =
    | Method
    | PropertyGet of propertyName: string
    | PropertySet of propertyName: string
    | EventAdd of eventName: string
    | EventRemove of eventName: string
    | EventInvoke of eventName: string

[<RequireQualifiedAccess>]
[<StructuralEquality; StructuralComparison>]
/// Typed runtime method-signature identity transported from typed-tree diff into delta mapping.
/// This avoids string-only parameter/return matching in DeltaBuilder.
type RuntimeTypeIdentity =
    | NamedType of fullName: string * genericArguments: RuntimeTypeIdentity list
    | ArrayType of rank: int * elementType: RuntimeTypeIdentity
    | ByRefType of elementType: RuntimeTypeIdentity
    | PointerType of elementType: RuntimeTypeIdentity
    | FunctionPointerType of returnType: RuntimeTypeIdentity * argumentTypes: RuntimeTypeIdentity list
    | TypeVariable of ordinal: int
    | VoidType

/// Joins a snapshot path + logical name into a dotted qualified name, dropping a redundant dotted
/// head. A `module A.B` is modelled as namespace A + module B, so the snapshot path can carry the
/// file's qualified name ("A.B") followed by that same prefix re-derived as individual segments
/// ("A", "B"); without this the name would render as "A.B.A.B.State" instead of "A.B.State".
/// Single-segment modules (`module Library`) have no such redundancy and are left untouched.
let internal canonicalQualifiedName (path: string list) (logicalName: string) =
    let canonical =
        match path with
        | head :: rest when head.IndexOf(".", StringComparison.Ordinal) >= 0 ->
            let segs = head.Split('.') |> Array.toList

            if List.truncate (List.length segs) rest = segs then
                rest
            else
                path
        | _ -> path

    match canonical with
    | [] -> logicalName
    | _ ->
        String.concat
            "."
            (seq {
                yield! canonical
                yield logicalName
            })

/// Stable identity for values and entities tracked across baseline/hot reload sessions.
type SymbolId =
    {
        Path: string list
        LogicalName: string
        Stamp: Stamp
        Kind: SymbolKind
        MemberKind: SymbolMemberKind option
        IsSynthesized: bool
        CompiledName: string option
        TotalArgCount: int option
        GenericArity: int option
        ParameterTypeIdentities: RuntimeTypeIdentity list option
        ReturnTypeIdentity: RuntimeTypeIdentity option
    }

    member x.QualifiedName = canonicalQualifiedName x.Path x.LogicalName

[<RequireQualifiedAccess>]
type SemanticEditKind =
    | MethodBody
    | Insert
    | Delete
    | TypeDefinition

[<RequireQualifiedAccess>]
type RudeEditKind =
    | SignatureChange
    | InlineChange
    | TypeLayoutChange
    | DeclarationAdded
    | DeclarationRemoved
    | LambdaShapeChange
    | StateMachineShapeChange
    | QueryExpressionShapeChange
    | SynthesizedDeclarationChange
    | Unsupported
    // Method addition restrictions (following Roslyn patterns)
    | InsertVirtual // Virtual/abstract/override methods cannot be added
    | InsertConstructor // Constructors cannot be added to existing types
    | InsertOperator // User-defined operators cannot be added
    | InsertExplicitInterface // Explicit interface implementations cannot be added
    | InsertIntoInterface // Members cannot be added to interfaces
    | FieldAdded // Fields cannot be added (type layout change)
    // The edit itself is valid for hot reload, but the runtime did not advertise the
    // capability required to apply it (mirrors Roslyn's RudeEditKind.NotSupportedByRuntime).
    | NotSupportedByRuntime

/// The category of declaration being added to an existing type or module, used to
/// determine which runtime capability gates emission of the addition.
[<RequireQualifiedAccess>]
type AdditionKind =
    | Method
    | InstanceField
    | StaticField

/// Single seam consulted by edit classification: the runtime capability required to apply an
/// addition of the given kind. Addition kinds (fields, new types) flip from always-rude to
/// capability-gated by implementing their emission and routing them through here.
let capabilityForAddition (kind: AdditionKind) : EditAndContinueCapability =
    match kind with
    | AdditionKind.Method -> EditAndContinueCapability.AddMethodToExistingType
    | AdditionKind.InstanceField -> EditAndContinueCapability.AddInstanceFieldToExistingType
    | AdditionKind.StaticField -> EditAndContinueCapability.AddStaticFieldToExistingType

/// Hot reload: when set, resumable computation expressions (task/taskSeq/user CEs) lower to
/// reference-type (class) state machines, so a task that cannot suspend yet can take a new
/// let!/do!/yield as an AddInstanceFieldToExistingType + method update (Roslyn parity) rather
/// than a forbidden struct re-layout. Must match the codegen gate
/// (FSHARP_HOTRELOAD_CLASS_STATEMACHINES in IlxGen) so the classifier and the emitted state
/// machine agree.
let classStateMachines (g: TcGlobals) =
    g.emitHotReloadClassStateMachines
    || isEnvVarTruthy EnvironmentVariableNames.HotReloadClassStateMachines

type SemanticEdit =
    {
        Symbol: SymbolId
        Kind: SemanticEditKind
        BaselineHash: int option
        UpdatedHash: int option
        IsSynthesized: bool
        ContainingEntity: string option
    }

type RudeEdit =
    {
        Symbol: SymbolId option
        Kind: RudeEditKind
        Message: string
    }

// ---------------------------------------------------------------------------
// Lambda occurrence model
//
// Each member body is summarized as an ordered sequence of lambda OCCURRENCES.
// Identity is structural and positional (traversal ordinal + enclosing-lambda
// chain + structural digest); source ranges are recorded for diagnostics only
// and never participate in identity, so unrelated line edits cannot perturb
// occurrence matching (Roslyn equivalent: syntax-offset matching through the
// SyntaxMap rather than absolute source positions).
// ---------------------------------------------------------------------------

/// Identity of a single lambda occurrence within a member body.
type LambdaOccurrenceId =
    {
        /// The member whose body contains this lambda occurrence.
        MemberSymbol: SymbolId
        /// Pre-order traversal index of this occurrence among all lambda occurrences
        /// extracted from the member body (consecutive curried lambdas form ONE occurrence).
        Ordinal: int
        /// Ordinals of the enclosing lambda occurrences, nearest enclosing first.
        /// Empty for occurrences directly inside the member body.
        ParentChain: int list
    }

/// Identity of a value captured by a lambda occurrence from an enclosing scope:
/// logical (source) name plus runtime type identity. Mirrors Roslyn's display-class
/// field matching, which keys captured variables by name and type. Self captures are
/// normalized to 'this'/'base' so renaming the F# self identifier is not a capture rename.
type CaptureIdentity =
    {
        /// Source-level logical name of the captured value.
        LogicalName: string
        /// Runtime type identity of the captured value.
        Type: RuntimeTypeIdentity
    }

/// A lambda occurrence extracted from a member body. Consecutive curried lambdas
/// (fun x -> fun y -> ...) are merged into one occurrence, matching how IlxGen forms
/// a single closure class for a curried lambda chain.
type LambdaOccurrence =
    {
        /// Structural/positional identity of this occurrence.
        Id: LambdaOccurrenceId
        /// Number of consecutive curried lambda groups merged into this occurrence.
        CurriedArity: int
        /// Runtime type identities of the parameters in each curried group. Part of the
        /// structural digest so parameter-shape changes never silently align (the legacy
        /// digest treated them as shape changes, and so do we).
        ParameterTypes: RuntimeTypeIdentity list list
        /// Values captured from enclosing scopes (free locals of the occurrence expression
        /// that are not module/member-level), ordered deterministically by identity.
        Captures: CaptureIdentity list
        /// Runtime type identity of the value produced after all curried groups are applied.
        ReturnTypeIdentity: RuntimeTypeIdentity
        /// Source name of the local value the lambda is bound to (let f = fun x -> ..., let f x = ...).
        /// Part of the structural digest, so a lambda with the same shape that is inserted or removed
        /// beside a named lambda cannot take its closure.
        BindingName: string voption
        /// Source names of the let bindings whose expressions hold the lambda, outermost first, with
        /// the binding of the lambda itself last. Not part of the structural digest: the same local
        /// name in another outer binding is another lambda, so the alignment trusts a pair that
        /// changes the path only with evidence that the closures still belong to the lambda.
        BindingPath: string list
        /// Binding paths of the places that use the innermost let binding that holds the lambda (the
        /// binding of the lambda itself, when a let binds it), in walk order. Empty when no let holds
        /// the lambda. Not part of the structural digest: it tells a rename of that binding from a move
        /// of the lambda to another receiver, and two bindings of one name apart.
        UsePaths: string list list
        /// True when another let binding of the member holds a lambda at the same binding path, such as
        /// a name bound twice in one scope. The path then does not tell the lambdas of the two bindings
        /// apart.
        SharesBindingPath: bool
        /// Digest of the occurrence expression, used to detect pure body edits between two
        /// occurrences that share the same structural digest. Never part of identity.
        BodyHash: int
        /// Unique stamp of the occurrence's root lambda expression (the outermost
        /// Expr.Lambda of a curried group). This is the bridge to IlxGen's closure naming
        /// call site, which sees the same stamp when lowering the same tree — extraction
        /// bookkeeping only, never part of the structural digest or alignment, and only
        /// meaningful within the compilation that produced the expression.
        RootExprStamp: int64
        /// Source range of the occurrence. Diagnostics only — never identity.
        Range: range
    }

/// A change to the captured-value set of a matched lambda occurrence pair, classified
/// with C#-parity kinds (RenamingCapturedVariable / ChangingCapturedVariableType /
/// ChangingCapturedVariableScope). All of these are permanently rude edits; capture
/// additions are also rude today but may become applicable via the
/// AddInstanceFieldToExistingType runtime capability once capture-field additions are supported.
[<RequireQualifiedAccess>]
type CaptureSetChange =
    /// A captured value kept its type but changed its logical name
    /// (C# parity: RenamingCapturedVariable).
    | Renamed of oldName: string * newName: string * captureType: RuntimeTypeIdentity
    /// A captured value kept its logical name but changed its type
    /// (C# parity: ChangingCapturedVariableType).
    | TypeChanged of name: string * oldType: RuntimeTypeIdentity * newType: RuntimeTypeIdentity
    /// A captured value moved between lambda occurrences: it stopped being captured by
    /// one occurrence and started being captured by another in the same member
    /// (C# parity: ChangingCapturedVariableScope).
    | ScopeChanged of name: string * captureType: RuntimeTypeIdentity
    /// The occurrence captures an additional value it did not capture before.
    | CaptureAdded of capture: CaptureIdentity
    /// The occurrence no longer captures a value it captured before.
    | CaptureRemoved of capture: CaptureIdentity

/// A classified edit for a single lambda occurrence, produced by aligning the baseline
/// and updated occurrence sequences of a matched member. Matched pairs always carry both
/// occurrences so downstream consumers (the added-lambda emitter and its verifier) never have
/// to re-derive the pairing.
[<RequireQualifiedAccess>]
type LambdaEdit =
    /// The occurrence matched structurally and only its body changed. This is the
    /// hot-reload-compatible case: the member body update covers it.
    | BodyEdited of baseline: LambdaOccurrence * updated: LambdaOccurrence
    /// The occurrence exists only in the updated member body.
    | Added of updated: LambdaOccurrence
    /// The occurrence exists only in the baseline member body.
    | Removed of baseline: LambdaOccurrence
    /// The occurrence matched on shape (arity, parameter and return identity, position)
    /// but its captured-value set is incompatible.
    | CaptureSetChanged of baseline: LambdaOccurrence * updated: LambdaOccurrence * changes: CaptureSetChange list

/// Lambda edits for a single member, keyed by the member symbol. Carried alongside the
/// semantic/rude edits so added-lambda emission can consume the structured data without
/// re-running occurrence extraction.
type MemberLambdaEdits =
    {
        /// The member whose body produced these lambda edits (baseline-side symbol).
        MemberSymbol: SymbolId
        /// Aligned per-occurrence edits, ordered by occurrence ordinal.
        Edits: LambdaEdit list
    }

type TypedTreeDiffResult =
    {
        SemanticEdits: SemanticEdit list
        RudeEdits: RudeEdit list
        /// Runtime capabilities required to apply every accepted semantic edit in this
        /// result. Baseline is present whenever at least one semantic edit is emitted.
        RequiredCapabilities: EditAndContinueCapability list
        /// Structured lambda occurrence edits for members whose lambda sets were analyzed,
        /// including members that produced rude edits (the payload names exactly which
        /// occurrences were added/removed/capture-incompatible).
        LambdaEdits: MemberLambdaEdits list
    }

// ---------------------------------------------------------------------------
// Helpers
// ---------------------------------------------------------------------------

let private stableHash (text: string) =
    if String.IsNullOrEmpty text then
        0
    else
        // FNV-1a hash for better collision resistance
        let mutable hash = 2166136261u // FNV offset basis

        for ch in text do
            hash <- (hash ^^^ uint32 ch) * 16777619u // FNV prime

        int hash

let private hashCombine (seed: int) (value: int) = (seed * 16777619) ^^^ value

let private hashList (items: seq<int>) =
    let mutable acc = 1

    for item in items do
        acc <- hashCombine acc item

    acc

let private traceHotReloadMethodDiff =
    isEnvVarTruthy EnvironmentVariableNames.HotReloadTraceMethods

let private propertyDisplayName (vref: ValRef) =
    let name = vref.PropertyName

    if String.IsNullOrWhiteSpace name then
        vref.DisplayName
    else
        name

let private tryEventMemberKind (compiledName: string) =
    if String.IsNullOrEmpty compiledName then
        None
    elif compiledName.StartsWith("add_", StringComparison.Ordinal) then
        Some(SymbolMemberKind.EventAdd(compiledName.Substring(4)))
    elif compiledName.StartsWith("remove_", StringComparison.Ordinal) then
        Some(SymbolMemberKind.EventRemove(compiledName.Substring(7)))
    elif compiledName.StartsWith("raise_", StringComparison.Ordinal) then
        Some(SymbolMemberKind.EventInvoke(compiledName.Substring(6)))
    else
        None

let private memberKindOfVal (var: Val) =
    let vref = mkLocalValRef var

    if vref.IsPropertyGetterMethod then
        Some(SymbolMemberKind.PropertyGet(propertyDisplayName vref))
    elif vref.IsPropertySetterMethod then
        Some(SymbolMemberKind.PropertySet(propertyDisplayName vref))
    else
        let compiledName = vref.CompiledName None

        match tryEventMemberKind compiledName with
        | Some accessor -> Some accessor
        | None when vref.MemberInfo.IsSome -> Some SymbolMemberKind.Method
        | _ -> None

let private tryGetDeclaringEntityCompiledName (vref: ValRef) =
    match vref.TryDeclaringEntity with
    | Parent parent ->
        try
            Some(parent.CompiledRepresentationForNamedType.FullName)
        with RecoverableException _ ->
            try
                Some(parent.CompiledName)
            with RecoverableException _ ->
                None
    | ParentNone -> None

let private tryStableValReferenceIdentity (vref: ValRef) =
    let compiledName =
        try
            vref.CompiledName None
        with RecoverableException _ ->
            vref.LogicalName

    let totalArgCount =
        vref.ValReprInfo
        |> Option.map (fun info -> info.TotalArgCount)
        |> Option.defaultValue 0

    let genericArity =
        vref.ValReprInfo
        |> Option.map (fun info -> info.NumTypars)
        |> Option.defaultValue 0

    let baseIdentity = $"{compiledName}|args={totalArgCount}|gen={genericArity}"

    match tryGetDeclaringEntityCompiledName vref with
    | Some declaringType -> Some($"{declaringType}::{baseIdentity}")
    | None when vref.IsCompiledAsTopLevel -> Some(baseIdentity)
    | _ -> None

let private normalizeTypeString (text: string) =
    let sb = StringBuilder(text.Length)
    let mutable i = 0
    let mutable skipParen = 0
    let solvedMarker = " (solved: "

    while i < text.Length do
        let ch = text[i]

        if ch = '?' then
            let mutable j = i + 1

            while j < text.Length && Char.IsDigit text[j] do
                j <- j + 1

            if
                j < text.Length
                && text.AsSpan(j).StartsWith(solvedMarker.AsSpan(), StringComparison.Ordinal)
            then
                i <- j + solvedMarker.Length
                skipParen <- skipParen + 1
            else
                sb.Append ch |> ignore
                i <- i + 1
        elif ch = ')' && skipParen > 0 then
            skipParen <- skipParen - 1
            i <- i + 1
        else
            sb.Append ch |> ignore
            i <- i + 1

    sb.ToString().Replace("  ", " ").Trim()

let private compiledTyconName (tcref: TyconRef) =
    try
        tcref.CompiledRepresentationForNamedType.FullName
    with RecoverableException _ ->
        tcref.CompiledName

/// Renders types with their compiled identities so equal display names from different
/// namespaces or enclosing types cannot collapse to the same hot reload signature.
let private tyToString (_: DisplayEnv) (ty: TType) =
    let rec render ty =
        let renderArgs tys =
            tys |> List.map render |> String.concat ","

        let withNullness (nullness: Nullness) text =
            match nullness.Evaluate() with
            | NullnessInfo.WithNull -> text + "|null"
            | NullnessInfo.WithoutNull
            | NullnessInfo.AmbivalentToNull -> text

        match ty with
        | TType_forall(typars, bodyTy) ->
            let names = typars |> List.map (fun typar -> typar.DisplayName) |> String.concat ","
            $"forall<{names}>.{render bodyTy}"
        | TType_app(tcref, typeArgs, nullness) ->
            let name = compiledTyconName tcref

            if List.isEmpty typeArgs then
                name
            else
                $"{name}<{renderArgs typeArgs}>"
            |> withNullness nullness
        | TType_anon(anonInfo, typeArgs) ->
            let name = anonInfo.ILTypeRef.FullName

            if List.isEmpty typeArgs then
                name
            else
                $"{name}<{renderArgs typeArgs}>"
        | TType_tuple(tupleInfo, typeArgs) ->
            let kind = if evalTupInfoIsStruct tupleInfo then "struct" else "ref"
            $"tuple:{kind}<{renderArgs typeArgs}>"
        | TType_fun(domainTy, rangeTy, nullness) -> withNullness nullness $"func<{render domainTy},{render rangeTy}>"
        | TType_ucase(caseRef, typeArgs) -> $"ucase:{compiledTyconName caseRef.TyconRef}.{caseRef.CaseName}<{renderArgs typeArgs}>"
        | TType_var(typar, nullness) ->
            match typar.Solution with
            | Some solution -> render (addNullnessToTy nullness solution)
            // Name, unlike DisplayName, omits the stamp of an unnamed inference variable.
            | None -> withNullness nullness $"typar:{typar.Name}"
        | TType_measure _ -> normalizeTypeString (ty.ToString())

    render ty

/// Nullable reference annotations change the emitted NullableAttribute data, but neither the
/// runtime type identity nor the IL signature, so identities built on those add them separately.
let private nullableAnnotations (ty: TType) =
    let annotations = StringBuilder()

    let annotate (nullness: Nullness) =
        match nullness.Evaluate() with
        | NullnessInfo.WithNull -> annotations.Append('?') |> ignore
        | NullnessInfo.WithoutNull
        | NullnessInfo.AmbivalentToNull -> annotations.Append('.') |> ignore

    let rec collect ty =
        match ty with
        | TType_forall(_, bodyTy) -> collect bodyTy
        | TType_app(_, typeArgs, nullness) ->
            annotate nullness
            List.iter collect typeArgs
        | TType_fun(domainTy, rangeTy, nullness) ->
            annotate nullness
            collect domainTy
            collect rangeTy
        | TType_var(typar, nullness) ->
            match typar.Solution with
            | Some solution -> collect (addNullnessToTy nullness solution)
            | None -> annotate nullness
        | TType_anon(_, typeArgs)
        | TType_tuple(_, typeArgs)
        | TType_ucase(_, typeArgs) -> List.iter collect typeArgs
        | TType_measure _ -> ()

    collect ty
    let text = annotations.ToString()

    if text.IndexOf('?') >= 0 then $"|nullable:{text}" else ""

/// The kind of each byref parameter and return type, in order. IlxGen emits [In] and
/// IsReadOnlyAttribute for an inref parameter, [Out] for an outref parameter, and
/// modreq(InAttribute) for an inref return or a virtual inref parameter. The runtime type
/// identity renders every kind as T&, so a kind change needs this separate record.
/// Independent compilations have distinct intrinsic type references, so this matches a byref
/// by its IL representation and its kind by the name of the kind type (In, Out or InOut).
let private byrefKinds g (ty: TType) =
    let kinds = StringBuilder()

    let rec collect ty =
        match stripTyEqns g ty with
        | TType_app(tcref, _ :: kindTys, _) when
            (match tcref.CompiledRepresentation with
             | CompiledTypeRepr.ILAsmOpen(ILType.Byref _) -> true
             | _ -> false)
            ->
            let kind =
                match kindTys |> List.map (stripTyEqns g) with
                | [ TType_app(kindTcref, [], _) ] -> kindTcref.LogicalName
                | _ -> "InOut"

            kinds.Append(kind).Append(';') |> ignore
        | TType_forall(_, bodyTy) -> collect bodyTy
        | TType_fun(domainTy, rangeTy, _) ->
            collect domainTy
            collect rangeTy
        | TType_tuple(_, elementTys) -> List.iter collect elementTys
        | _ -> ()

    collect ty
    if kinds.Length = 0 then "" else $"|byrefs:{kinds}"

let private runtimeNamedTypeIdentity (typeName: string) (args: RuntimeTypeIdentity list) =
    RuntimeTypeIdentity.NamedType(typeName, args)

/// Encodes typed-tree parameter types into a typed runtime identity model that mirrors
/// IL signature structure closely enough for structural token matching in DeltaBuilder.
let rec private tryTypeIdentityFromTType (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (ty: TType) : RuntimeTypeIdentity option =
    let ty = stripTyEqnsAndMeasureEqns g ty

    let tryEncodeGenericArgs (args: TType list) =
        let encoded = args |> List.map (tryTypeIdentityFromTType g typarOrdinals)

        if encoded |> List.exists Option.isNone then
            None
        else
            Some(encoded |> List.choose id)

    match ty with
    | TType_forall(_, bodyTy) -> tryTypeIdentityFromTType g typarOrdinals bodyTy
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
        let elementType = destNativePtrTy g ty

        tryTypeIdentityFromTType g typarOrdinals elementType
        |> Option.map RuntimeTypeIdentity.PointerType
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
            // nativeptr stores a native-int representation, while emitted method signatures retain the element type.
            tryTypeIdentityFromTType g typarOrdinals elementType
            |> Option.map RuntimeTypeIdentity.PointerType
        | _ ->
            let fullName =
                try
                    tcref.CompiledRepresentationForNamedType.FullName
                with RecoverableException _ ->
                    tcref.CompiledName

            tryEncodeGenericArgs tinst |> Option.map (runtimeNamedTypeIdentity fullName)
    | TType_anon(anonInfo, tys) ->
        tryEncodeGenericArgs tys
        |> Option.map (runtimeNamedTypeIdentity anonInfo.ILTypeRef.FullName)
    | TType_tuple(tupInfo, tys) ->
        let tupleName =
            if evalTupInfoIsStruct tupInfo then
                $"System.ValueTuple`{List.length tys}"
            else
                $"System.Tuple`{List.length tys}"

        tryEncodeGenericArgs tys |> Option.map (runtimeNamedTypeIdentity tupleName)
    | TType_fun(domainTy, rangeTy, _) ->
        match tryTypeIdentityFromTType g typarOrdinals domainTy, tryTypeIdentityFromTType g typarOrdinals rangeTy with
        | Some domainIdentity, Some rangeIdentity ->
            Some(runtimeNamedTypeIdentity "Microsoft.FSharp.Core.FSharpFunc`2" [ domainIdentity; rangeIdentity ])
        | _ -> None
    | TType_ucase(ucref, tinst) ->
        let fullName =
            try
                ucref.TyconRef.CompiledRepresentationForNamedType.FullName
            with RecoverableException _ ->
                ucref.TyconRef.CompiledName

        tryEncodeGenericArgs tinst |> Option.map (runtimeNamedTypeIdentity fullName)
    | TType_var(typar, _) ->
        Map.tryFind typar.Stamp typarOrdinals
        |> Option.map RuntimeTypeIdentity.TypeVariable
    | TType_measure _ -> None

/// Renders a RuntimeTypeIdentity into a stable, injective string for shape digests.
let rec private formatRuntimeTypeIdentity (identity: RuntimeTypeIdentity) =
    match identity with
    | RuntimeTypeIdentity.NamedType(fullName, []) -> fullName
    | RuntimeTypeIdentity.NamedType(fullName, args) ->
        let argText = args |> List.map formatRuntimeTypeIdentity |> String.concat ","
        $"{fullName}<{argText}>"
    | RuntimeTypeIdentity.ArrayType(rank, elementType) ->
        let commas = String.replicate (max 0 (rank - 1)) ","
        $"{formatRuntimeTypeIdentity elementType}[{commas}]"
    | RuntimeTypeIdentity.ByRefType elementType -> $"{formatRuntimeTypeIdentity elementType}&"
    | RuntimeTypeIdentity.PointerType elementType -> $"{formatRuntimeTypeIdentity elementType}*"
    | RuntimeTypeIdentity.FunctionPointerType(returnType, argumentTypes) ->
        let argText =
            argumentTypes |> List.map formatRuntimeTypeIdentity |> String.concat ","

        $"fnptr({argText})->{formatRuntimeTypeIdentity returnType}"
    | RuntimeTypeIdentity.TypeVariable ordinal -> $"!{ordinal}"
    | RuntimeTypeIdentity.VoidType -> "System.Void"

/// Renders a type for the state-machine / trait shape digests using the injective runtime-identity
/// encoder (the same one the capture path stores), falling back to the display string only for the
/// types the encoder cannot represent (measures, free non-method typars). This deliberately avoids
/// the non-injective debug ToString() behind tyToString, whose depth-limited rendering collapses a
/// deeply-solved typar to the literal "True" (TType.LimitedToString) and produced false-positive
/// StateMachineShapeChange (FSHRDL013) rude edits — e.g. hoisting a mutable local inside a `task`.
let private renderTypeForShapeDigest (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (denv: DisplayEnv) (ty: TType) =
    match tryTypeIdentityFromTType g typarOrdinals ty with
    | Some identity -> formatRuntimeTypeIdentity identity
    | None -> tyToString denv ty

let private tryGetMethodTyparOrdinalsAndGenericArity (g: TcGlobals) (var: Val) =
    match var.ValReprInfo with
    | None -> None
    | Some valReprInfo ->
        let numEnclosingTypars = CountEnclosingTyparsOfActualParentOfVal var

        let tps, _, _, _, _ =
            GetValReprTypeInCompiledForm g valReprInfo numEnclosingTypars var.Type var.Range

        let nonErasedTypars = tps |> List.filter (fun typar -> not typar.IsErased)

        // Keep typar ordinals aligned with IL generation (TypeReprEnv.Add drops erased typars).
        let typarOrdinals =
            nonErasedTypars
            |> List.mapi (fun ordinal typar -> typar.Stamp, ordinal)
            |> Map.ofList

        // Split method typars using the compiled-form enclosing count (same partition used by IlxGen).
        let methodTypars, enclosingTypars =
            if numEnclosingTypars <= tps.Length then
                tps |> List.skip numEnclosingTypars, tps |> List.truncate numEnclosingTypars
            else
                [], tps

        let methodGenericArity =
            methodTypars |> List.filter (fun typar -> not typar.IsErased) |> List.length

        // Non-erased enclosing typars: > 0 when the member is declared in a generic type
        // (in IL terms its signatures may reference VAR elements). Measure-only generic
        // enclosing types erase to non-generic IL and do not count.
        let enclosingGenericArity =
            enclosingTypars |> List.filter (fun typar -> not typar.IsErased) |> List.length

        Some(typarOrdinals, methodGenericArity, enclosingGenericArity)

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
            let _, argInfos, _, _ = GetValReprTypeInFSharpForm g valReprInfo var.Type var.Range
            argInfos |> List.concat |> List.map fst
        | None, None -> []

    let encoded = parameterTypes |> List.map (tryTypeIdentityFromTType g typarOrdinals)

    if encoded |> List.forall Option.isSome then
        Some(encoded |> List.choose id)
    else
        None

let private tryGetReturnTypeIdentity (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (var: Val) =
    // Constructors are typed as returning the constructed type in the typed tree, but the
    // emitted .ctor/.cctor MethodDef returns void — use the IL truth so constructor body
    // updates resolve against baseline method tokens (instance-field ctor pairing).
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
                // A unit-returning F# method compiles to a void-returning IL method, so its
                // runtime return identity is void. GetValReprTypeInCompiledForm already folds a
                // unit return to None (-> void above), but it does so via `isUnitTy g`, which
                // compares the type's tycon to g.unit_tcr_canon by reference. diffImplementationFile
                // snapshots BOTH the baseline and the updated tree with a single TcGlobals, so for
                // whichever tree is not g-native the unit tycon is not reference-equal to
                // g.unit_tcr_canon, isUnitTy returns false, and the unit return leaks through here as
                // `Some unit`. Resolve the identity (tryTypeIdentityFromTType keys on the
                // compilation-independent compiled FQN) and fold that residual unit back to void so an
                // unchanged unit-returning member yields the same return identity on both sides.
                match tryTypeIdentityFromTType g typarOrdinals ty with
                | Some(RuntimeTypeIdentity.NamedType(unitName, [])) when unitName = "Microsoft.FSharp.Core.Unit" ->
                    Some RuntimeTypeIdentity.VoidType
                | other -> other
        | None -> None

/// Generates a stable digest of type parameter constraints for change detection.
let private constraintDigest (denv: DisplayEnv) (constraint_: TyparConstraint) =
    match constraint_ with
    | TyparConstraint.CoercesTo(ty, _) -> "coerces:" + tyToString denv ty
    | TyparConstraint.DefaultsTo(priority, ty, _) -> $"defaults:{priority}:{tyToString denv ty}"
    | TyparConstraint.SupportsNull _ -> "null"
    | TyparConstraint.NotSupportsNull _ -> "notnull"
    | TyparConstraint.MayResolveMember(traitInfo, _) -> "member:" + traitInfo.MemberLogicalName
    | TyparConstraint.IsNonNullableStruct _ -> "struct"
    | TyparConstraint.IsReferenceType _ -> "class"
    | TyparConstraint.SimpleChoice(tys, _) -> "choice:" + (tys |> Seq.map (tyToString denv) |> String.concat ",")
    | TyparConstraint.RequiresDefaultConstructor _ -> "new"
    | TyparConstraint.IsEnum(ty, _) -> "enum:" + tyToString denv ty
    | TyparConstraint.IsDelegate(ty1, ty2, _) -> "delegate:" + tyToString denv ty1 + "," + tyToString denv ty2
    | TyparConstraint.SupportsComparison _ -> "comparison"
    | TyparConstraint.SupportsEquality _ -> "equality"
    | TyparConstraint.IsUnmanaged _ -> "unmanaged"
    | TyparConstraint.AllowsRefStruct _ -> "allowsrefstruct"

/// Generates a stable digest of all type parameter constraints for a value.
let private typarConstraintsDigest (denv: DisplayEnv) (typars: Typar list) =
    if List.isEmpty typars then
        ""
    else
        typars
        |> Seq.collect (fun tp ->
            tp.Constraints
            |> Seq.map (fun c -> $"{tp.DisplayName}:{constraintDigest denv c}"))
        |> Seq.sort
        |> String.concat ";"

let private constDigest (c: Const) =
    match c with
    | Const.Bool v -> if v then "true" else "false"
    | Const.SByte v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.Int16 v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.Int32 v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.Int64 v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.Byte v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.UInt16 v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.UInt32 v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.UInt64 v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.IntPtr v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.UIntPtr v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.Single v -> v.ToString("r", Globalization.CultureInfo.InvariantCulture)
    | Const.Double v -> v.ToString("r", Globalization.CultureInfo.InvariantCulture)
    | Const.String v -> $"\"{v}\""
    | Const.Char v -> $"'{string v}'"
    | Const.Decimal v -> v.ToString("g", Globalization.CultureInfo.InvariantCulture)
    | Const.Unit -> "()"
    | Const.Zero -> "zero"

/// Generates a stable digest for TOp operations, handling F#-specific constructs
/// that have non-informative ToString() output.
/// Names locals the same way in every compilation of an unchanged body. The name of a
/// compiler-generated local can carry a process-unique number, such as
/// 'activePatternResult1234', so a generated local is named by its order of first occurrence.
[<Sealed>]
type private LocalNames() =
    let generatedLocals = Dictionary<Stamp, int>()

    member _.Identity(local: Val) =
        if local.IsCompilerGenerated then
            let ordinal =
                match generatedLocals.TryGetValue local.Stamp with
                | true, ordinal -> ordinal
                | _ ->
                    let ordinal = generatedLocals.Count
                    generatedLocals.Add(local.Stamp, ordinal)
                    ordinal

            $"generated-local:{ordinal}"
        else
            $"local:{local.LogicalName}"

let private valUseFlagIdentity denv (flag: ValUseFlag) =
    match flag with
    // The constrained type can be a solved inference variable, whose ToString includes its stamp.
    | PossibleConstrainedCall ty -> $"PossibleConstrainedCall:{tyToString denv ty}"
    | NormalValUse -> "NormalValUse"
    | CtorValUsedAsSuperInit -> "CtorValUsedAsSuperInit"
    | CtorValUsedAsSelfInit -> "CtorValUsedAsSelfInit"
    | VSlotDirectCall -> "VSlotDirectCall"

let private opDigest (denv: DisplayEnv) (locals: LocalNames) (op: TOp) =
    match op with
    | TOp.UnionCase ucref -> "UnionCase:" + ucref.CaseName
    | TOp.ExnConstr ecref -> "ExnConstr:" + ecref.LogicalName
    | TOp.Tuple(TupInfo.Const isStruct) ->
        let kind = if isStruct then "struct" else "ref"
        "Tuple:" + kind
    | TOp.AnonRecd anonInfo ->
        // Include anonymous record field names for stability
        let fields = anonInfo.SortedNames |> String.concat ","
        "AnonRecd:" + fields
    | TOp.AnonRecdGet(anonInfo, idx) ->
        let fields = anonInfo.SortedNames |> String.concat ","
        "AnonRecdGet:" + fields + ":" + string idx
    | TOp.Array -> "Array"
    | TOp.Bytes bytes ->
        // Hash the actual byte content
        let bytesHash = bytes |> Array.fold (fun acc b -> hashCombine acc (int b)) 17
        "Bytes:" + string bytesHash
    | TOp.UInt16s arr ->
        // Hash the actual uint16 content
        let arrHash = arr |> Array.fold (fun acc v -> hashCombine acc (int v)) 17
        "UInt16s:" + string arrHash
    | TOp.While(_, marker) -> "While:" + string marker
    | TOp.IntegerForLoop(_, _, style) -> "IntegerForLoop:" + string style
    | TOp.TryWith _ -> "TryWith"
    | TOp.TryFinally _ -> "TryFinally"
    | TOp.Recd(info, tcref) -> "Recd:" + string info + ":" + tcref.LogicalName
    | TOp.ValFieldSet rfref -> "ValFieldSet:" + rfref.FieldName
    | TOp.ValFieldGet rfref -> "ValFieldGet:" + rfref.FieldName
    | TOp.ValFieldGetAddr(rfref, readonly) -> "ValFieldGetAddr:" + rfref.FieldName + ":" + string readonly
    | TOp.UnionCaseTagGet tcref -> "UnionCaseTagGet:" + tcref.LogicalName
    | TOp.UnionCaseProof ucref -> "UnionCaseProof:" + ucref.CaseName
    | TOp.UnionCaseFieldGet(ucref, idx) -> "UnionCaseFieldGet:" + ucref.CaseName + ":" + string idx
    | TOp.UnionCaseFieldGetAddr(ucref, idx, readonly) ->
        "UnionCaseFieldGetAddr:"
        + ucref.CaseName
        + ":"
        + string idx
        + ":"
        + string readonly
    | TOp.UnionCaseFieldSet(ucref, idx) -> "UnionCaseFieldSet:" + ucref.CaseName + ":" + string idx
    | TOp.ExnFieldGet(tcref, idx) -> "ExnFieldGet:" + tcref.LogicalName + ":" + string idx
    | TOp.ExnFieldSet(tcref, idx) -> "ExnFieldSet:" + tcref.LogicalName + ":" + string idx
    | TOp.TupleFieldGet(TupInfo.Const isStruct, idx) ->
        let kind = if isStruct then "struct" else "ref"
        "TupleFieldGet:" + kind + ":" + string idx
    | TOp.ILAsm(instrs, retTypes) ->
        let instrsStr = instrs |> List.map (fun i -> i.ToString()) |> String.concat ";"
        let retStr = retTypes |> List.map (tyToString denv) |> String.concat ","
        "ILAsm:" + instrsStr + ":" + retStr
    | TOp.RefAddrGet readonly -> "RefAddrGet:" + string readonly
    | TOp.Coerce -> "Coerce"
    | TOp.Reraise -> "Reraise"
    | TOp.Return -> "Return"
    | TOp.Goto label -> "Goto:" + string label
    | TOp.Label label -> "Label:" + string label
    | TOp.TraitCall traitInfo -> "TraitCall:" + traitInfo.MemberLogicalName
    | TOp.LValueOp(lvOp, vref) -> "LValueOp:" + string lvOp + ":" + locals.Identity vref.Deref
    | TOp.DebugLocalScope(vref, name) -> "DebugLocalScope:" + locals.Identity vref.Deref + ":" + name
    | TOp.ILCall(isVirtual, isProtected, isStruct, isCtor, valUseFlag, isProperty, noTailCall, ilMethRef, _, _, _) ->
        "ILCall:"
        + string isVirtual
        + ":"
        + string isProtected
        + ":"
        + string isStruct
        + ":"
        + string isCtor
        + ":"
        + valUseFlagIdentity denv valUseFlag
        + ":"
        + string isProperty
        + ":"
        + string noTailCall
        + ":"
        + ilMethRef.DeclaringTypeRef.FullName
        + "."
        + ilMethRef.Name

type private LoweredShapeCollector =
    {
        LambdaArities: ResizeArray<int>
        // Ordered (source-order) sequence of calls into resumable-code builder members
        // (`task` and other [<ResumableCode>]-typed CEs). Genuine state machines lower
        // these to MoveNext resume points whose state numbers are assigned positionally,
        // so the ORDER of the sequence is part of the state machine shape.
        ResumableCodeCalls: ResizeArray<string>
        QueryStructuralOperations: ResizeArray<string>
        // False while every resumable call is a task builder step that cannot suspend.
        mutable MayHaveResumePoint: bool
    }

let private traitConstraintShapeDigest (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (denv: DisplayEnv) (traitInfo: TraitConstraintInfo) =
    // Capture a structural trait-call fingerprint for lowered-shape classification.
    // This tracks new builder operations without depending solely on member-name
    // heuristic lists that are brittle across compiler/runtime changes.
    let render = renderTypeForShapeDigest g typarOrdinals denv

    let supportTypes = traitInfo.SupportTypes |> List.map render |> String.concat ","

    let argumentTypes =
        traitInfo.GetCompiledArgumentTypes() |> List.map render |> String.concat ","

    let returnType =
        traitInfo.CompiledReturnType
        |> Option.map render
        |> Option.defaultValue "System.Void"

    $"member={traitInfo.MemberLogicalName}|kind={traitInfo.MemberFlags.MemberKind}|instance={traitInfo.MemberFlags.IsInstance}|support=[{supportTypes}]|args=[{argumentTypes}]|ret={returnType}"

let private addDistinct (items: ResizeArray<string>) (value: string) =
    if not (String.IsNullOrEmpty value) && not (items.Contains value) then
        items.Add value

let private formatLoweredShapeDigest (structural: ResizeArray<string>) =
    let structuralDigest = structural |> Seq.sort |> String.concat ","

    $"struct=[{structuralDigest}]"

/// Formats the resumable-code call sequence digest. Unlike the unordered query digest,
/// this is ORDER-PRESERVING: state machine resume points take their state numbers from
/// the lowering's traversal order, so reordering builder calls changes the shape.
let private formatResumableShapeDigest (calls: ResizeArray<string>) =
    let digest = calls |> String.concat ","
    $"resumable=[{digest}]"

/// True when 'ty' is ResumableCode<_, _> (after stripping abbreviations such as
/// TaskCode). Matches by COMPILED IDENTITY rather than TypedTreeOps.isResumableCodeTy's
/// entity-reference equality: the diff compares trees from different compilations, and
/// resolved nonlocal entity references only compare equal within one TcImports.
let private isResumableCodeAppTy g ty =
    match ty with
    | AppTy g (tcref, _) when tcref.LogicalName.Equals("ResumableCode`2", StringComparison.Ordinal) ->
        (try
            tcref.CompiledRepresentationForNamedType.FullName.Equals(
                "Microsoft.FSharp.Core.CompilerServices.ResumableCode`2",
                StringComparison.Ordinal
            )
         with RecoverableException _ ->
             false)
    | _ -> false

/// True when 'ty' is (a function type returning) ResumableCode<_, _>: the typed-tree
/// signature of a builder member participating in a genuine state machine CE.
let rec private isReturnsResumableCodeAppTy g ty =
    if isFunTy g ty then
        isReturnsResumableCodeAppTy g (rangeOfFunTy g ty)
    else
        isResumableCodeAppTy g ty

/// True for the intrinsic FSharp.Core TaskBuilderBase steps whose inline bodies reach no
/// __resumableEntry (only ResumableCode.Yield has one), so a task built from them alone never
/// suspends. Bind, ReturnFrom and the IAsyncDisposable Using can suspend.
let private isTaskStepWithoutResumePoint (g: TcGlobals) (vref: ValRef) =
    match vref.MemberInfo, vref.LogicalName with
    | Some memberInfo, ("Delay" | "Zero" | "Return" | "Combine" | "While" | "TryWith" | "TryFinally" | "For") when
        not vref.IsExtensionMember
        ->
        (try
            // Baseline and updated trees can come from different imports. Match the assembly identity across both.
            not vref.IsLocalRef
            && vref.nlr.Ccu.ILScopeRef = g.fslibCcu.ILScopeRef
            && memberInfo.ApparentEnclosingEntity.CompiledRepresentationForNamedType.FullName.Equals(
                "Microsoft.FSharp.Control.TaskBuilderBase",
                StringComparison.Ordinal
            )
         with RecoverableException _ ->
             false)
    | _ -> false

let private collectLoweredShapeInfo (g: TcGlobals) (typarOrdinals: Map<Stamp, int>) (denv: DisplayEnv) (expr: Expr) =
    let collector =
        {
            LambdaArities = ResizeArray()
            ResumableCodeCalls = ResizeArray()
            QueryStructuralOperations = ResizeArray()
            MayHaveResumePoint = false
        }

    // Strips wrappers off the applied function expression so builder member calls
    // (Expr.App over the member's Val) are recognized through debug points and links.
    let rec stripAppliedFunction (expr: Expr) =
        match expr with
        | Expr.DebugPoint(_, inner) -> stripAppliedFunction inner
        | Expr.Link eref -> stripAppliedFunction eref.Value
        | _ -> expr

    let rec walk (expr: Expr) =
        match expr with
        | Expr.Const _ -> ()
        | Expr.Val _ -> ()
        | Expr.App(funcExpr, _, tyargs, args, _) ->
            // Calls returning ResumableCode-typed values are the typed-tree shape of a
            // genuine state machine CE (`task` etc.): Bind/Combine/Delay/While/... all
            // return ResumableCode. Record them in source order with their type
            // instantiations: state numbers are positional, so this sequence IS the
            // resume-point structure the lowering will produce.
            (match stripAppliedFunction funcExpr with
             | Expr.Val(vref, _, _) when isReturnsResumableCodeAppTy g vref.TauType ->
                 let instantiation =
                     tyargs
                     |> List.map (renderTypeForShapeDigest g typarOrdinals denv)
                     |> String.concat ","

                 collector.ResumableCodeCalls.Add $"{vref.LogicalName}<{instantiation}>({args.Length})"

                 if not collector.MayHaveResumePoint && not (isTaskStepWithoutResumePoint g vref) then
                     collector.MayHaveResumePoint <- true
             | _ -> ())

            walk funcExpr
            walkArgs args
        | Expr.Sequential(expr1, expr2, _, _) ->
            walk expr1
            walk expr2
        | Expr.Lambda(_, _, _, valParams, bodyExpr, _, _) ->
            collector.LambdaArities.Add(valParams.Length)
            walk bodyExpr
        | Expr.TyLambda(_, _, bodyExpr, _, _) -> walk bodyExpr
        | Expr.Let(binding, bodyExpr, _, _) ->
            let (TBind(_, bindingExpr, _)) = binding
            walk bindingExpr
            walk bodyExpr
        | Expr.LetRec(bindings, bodyExpr, _, _) ->
            bindings |> List.iter (fun (TBind(_, bindingExpr, _)) -> walk bindingExpr)
            walk bodyExpr
        | Expr.Match(_, _, _, targets, _, _) -> targets |> Array.iter (fun (TTarget(_, targetExpr, _)) -> walk targetExpr)
        | Expr.Op(op, _, args, _) ->
            // Plain control flow (try/with, try/finally, while, for) lowers to ordinary
            // IL inside the containing method (or closure) body: it is NOT state machine
            // evidence and stays freely editable. Genuine state machines are detected
            // through ResumableCode-typed builder calls above.
            match op with
            | TOp.TraitCall traitInfo ->
                // SRTP-resolved builder steps (e.g. `let!` on a TaskLike value) surface
                // as trait calls; when they produce resumable code they are resume-point
                // structure like the direct member calls above.
                let isResumableTrait =
                    match traitInfo.CompiledReturnType with
                    | Some retTy -> isReturnsResumableCodeAppTy g retTy
                    | None -> false

                if isResumableTrait then
                    collector.ResumableCodeCalls.Add $"trait:{traitConstraintShapeDigest g typarOrdinals denv traitInfo}"
                    collector.MayHaveResumePoint <- true
                else
                    let traitDigest = traitConstraintShapeDigest g typarOrdinals denv traitInfo
                    addDistinct collector.QueryStructuralOperations traitDigest
            | _ -> ()

            walkArgs args
        | Expr.Obj(_, objTy, _, ctorCall, overrides, interfaceImpls, _) ->
            // Direct construction of a ResumableCode delegate (low-level resumable code,
            // `ResumableCode(fun sm -> ...)`) is state machine structure too.
            if isResumableCodeAppTy g objTy then
                collector.ResumableCodeCalls.Add "ResumableCode-delegate"
                collector.MayHaveResumePoint <- true

            walk ctorCall

            overrides |> List.iter (fun (TObjExprMethod(_, _, _, _, body, _)) -> walk body)

            interfaceImpls
            |> List.iter (fun (_, methods) -> methods |> List.iter (fun (TObjExprMethod(_, _, _, _, body, _)) -> walk body))
        | Expr.Quote(quotedExpr, _, _, _, _) -> walk quotedExpr
        | Expr.DebugPoint(_, body) -> walk body
        | Expr.Link eref -> walk eref.Value
        | Expr.TyChoose(_, bodyExpr, _) -> walk bodyExpr
        | Expr.WitnessArg(traitInfo, _) ->
            let traitDigest = traitConstraintShapeDigest g typarOrdinals denv traitInfo
            addDistinct collector.QueryStructuralOperations traitDigest
        | Expr.StaticOptimization(_, onExpr, elseExpr, _) ->
            walk onExpr
            walk elseExpr

    // Walks the last argument with a tail call: a list literal or a computation expression
    // continuation nests in it.
    and walkArgs args =
        match args with
        | [] -> ()
        | [ last ] -> walk last
        | arg :: rest ->
            walk arg
            walkArgs rest

    walk expr

    let lambdaDigest = collector.LambdaArities |> Seq.map string |> String.concat ","

    let stateMachineDigest = formatResumableShapeDigest collector.ResumableCodeCalls

    let queryDigest = formatLoweredShapeDigest collector.QueryStructuralOperations

    lambdaDigest, stateMachineDigest, queryDigest, collector.MayHaveResumePoint

let rec private exprDigestCore (denv: DisplayEnv) (locals: LocalNames) (expr: Expr) = exprDigestChain denv locals 1 expr

/// Folds the nodes that nest in their last child into `acc` and walks that child with a tail
/// call, as exprChainIdentity does, so a long statement sequence does not use the stack.
and private exprDigestChain (denv: DisplayEnv) (locals: LocalNames) (acc: int) (expr: Expr) =
    let recurse = exprDigestCore denv locals

    match expr with
    | Expr.Const(c, _, ty) ->
        [ 1; stableHash (constDigest c); stableHash (tyToString denv ty) ]
        |> hashList
        |> hashCombine acc
    | Expr.Val(vref, _, _) ->
        // References to top-level values/members hash by compiled identity rather than stamps.
        // This keeps caller hashes stable when callees are recompiled with new stamps.
        let referenceHash =
            match tryStableValReferenceIdentity vref with
            | Some identity -> stableHash identity
            | None ->
                // Local/parameter stamps are reallocated each compilation.
                // Hash by logical identity so unchanged method bodies stay stable across generations.
                stableHash $"{locals.Identity vref.Deref}|ty={tyToString denv vref.Type}"

        hashCombine acc (hashCombine 2 referenceHash)
    | Expr.App(funcExpr, _, _, args, _) when not args.IsEmpty ->
        let argsFront, rest = List.frontAndBack args

        let nodeHash =
            hashCombine (hashCombine 3 (recurse funcExpr)) (argsFront |> Seq.map recurse |> hashList)

        exprDigestChain denv locals (hashCombine acc nodeHash) rest
    | Expr.App(funcExpr, _, _, _, _) -> hashCombine acc (hashCombine (hashCombine 3 (recurse funcExpr)) (hashList []))
    | Expr.Sequential(first, rest, _, _) -> exprDigestChain denv locals (hashCombine acc (hashCombine 4 (recurse first))) rest
    | Expr.Lambda(_, _, _, valParams, rest, _, _) ->
        let paramsHash = valParams |> Seq.map (locals.Identity >> stableHash) |> hashList

        exprDigestChain denv locals (hashCombine acc (hashCombine 5 paramsHash)) rest
    | Expr.TyLambda(_, typars, bodyExpr, _, _) ->
        let typarHash = typars |> Seq.map (fun tp -> stableHash tp.DisplayName) |> hashList

        hashCombine acc (hashCombine (hashCombine 6 typarHash) (recurse bodyExpr))
    | Expr.Let(binding, rest, _, _) ->
        let bindHash = bindingDigest denv locals binding
        exprDigestChain denv locals (hashCombine acc (hashCombine 7 bindHash)) rest
    | Expr.LetRec(bindings, bodyExpr, _, _) ->
        let bindsHash = bindings |> Seq.map (bindingDigest denv locals) |> hashList

        hashCombine acc (hashCombine (hashCombine 8 bindsHash) (recurse bodyExpr))
    | Expr.Match(_, _, _, targets, _, _) ->
        let targetsHash =
            targets
            |> Array.map (fun tgt ->
                match tgt with
                | TTarget(boundVals, targetExpr, _) ->
                    let valsHash = boundVals |> Seq.map (locals.Identity >> stableHash) |> hashList

                    hashCombine valsHash (recurse targetExpr))
            |> hashList

        hashCombine acc (hashCombine 9 targetsHash)
    | Expr.Op(op, typeArgs, args, _) ->
        let opHash = stableHash (opDigest denv locals op)
        let tyHash = typeArgs |> Seq.map (tyToString denv >> stableHash) |> hashList

        match args with
        | [] -> [ 10; opHash; hashList []; tyHash ] |> hashList |> hashCombine acc
        | _ ->
            let argsFront, rest = List.frontAndBack args

            let nodeHash =
                [ 10; opHash; argsFront |> Seq.map recurse |> hashList; tyHash ] |> hashList

            exprDigestChain denv locals (hashCombine acc nodeHash) rest
    | Expr.Obj(_, objTy, _, ctorCall, overrides, interfaceImpls, _) ->
        let overridesHash =
            overrides
            |> Seq.map (fun (TObjExprMethod(_, _, _, _, body, _)) -> recurse body)
            |> hashList

        let interfaceHash =
            interfaceImpls
            |> Seq.map (fun (_, methods) ->
                methods
                |> Seq.map (fun (TObjExprMethod(_, _, _, _, body, _)) -> recurse body)
                |> hashList)
            |> hashList

        [
            11
            stableHash (tyToString denv objTy)
            recurse ctorCall
            overridesHash
            interfaceHash
        ]
        |> hashList
        |> hashCombine acc
    | Expr.Quote(quotedExpr, _, _, _, _) -> hashCombine acc (hashCombine 12 (recurse quotedExpr))
    | Expr.DebugPoint(_, rest) -> exprDigestChain denv locals acc rest
    | Expr.Link eref -> hashCombine acc (recurse eref.Value)
    | Expr.TyChoose(typars, bodyExpr, _) ->
        let typarHash = typars |> Seq.map (fun tp -> stableHash tp.DisplayName) |> hashList

        hashCombine acc (hashCombine (hashCombine 13 typarHash) (recurse bodyExpr))
    | Expr.WitnessArg(traitInfo, _) -> hashCombine acc (hashCombine 14 (stableHash traitInfo.MemberLogicalName))
    | Expr.StaticOptimization(_, onExpr, elseExpr, _) -> hashCombine acc (hashCombine (hashCombine 15 (recurse onExpr)) (recurse elseExpr))

and private bindingDigest denv locals (TBind(var, body, _)) =
    let sigHash = tyToString denv var.Type |> stableHash
    hashCombine sigHash (exprDigestCore denv locals body)

let private exprDigest denv expr = exprDigestCore denv (LocalNames()) expr

let private identityNode (tag: string) (fields: string seq) =
    let builder = StringBuilder(tag)

    for field in fields do
        builder.Append('|').Append(field.Length).Append(':').Append(field) |> ignore

    builder.ToString()

let private valIdentity denv (locals: LocalNames) (vref: ValRef) =
    let stableName =
        match tryStableValReferenceIdentity vref with
        | Some identity -> identity
        | None -> locals.Identity vref.Deref

    identityNode "val" [ stableName; tyToString denv vref.Type ]

let private traitIdentity denv (traitInfo: TraitConstraintInfo) =
    identityNode
        "trait"
        [
            traitInfo.MemberLogicalName
            string traitInfo.MemberFlags.IsInstance
            string traitInfo.MemberFlags.IsDispatchSlot
            string traitInfo.MemberFlags.IsOverrideOrExplicitImpl
            string traitInfo.MemberFlags.IsFinal
            string traitInfo.MemberFlags.MemberKind
            traitInfo.SupportTypes |> List.map (tyToString denv) |> String.concat ","
            traitInfo.CompiledObjectAndArgumentTypes
            |> List.map (tyToString denv)
            |> String.concat ","
            traitInfo.CompiledReturnType
            |> Option.map (tyToString denv)
            |> Option.defaultValue "void"
        ]

let private ilCallingConventionIdentity (callingConvention: ILCallingConv) =
    identityNode "calling-convention" [ string callingConvention.ThisConv; string callingConvention.BasicConv ]

let private ilScopeReferenceIdentity scope =
    match scope with
    | ILScopeRef.Local -> "local"
    | ILScopeRef.PrimaryAssembly -> "primary-assembly"
    | ILScopeRef.Module moduleRef ->
        identityNode
            "module"
            [
                moduleRef.Name
                string moduleRef.HasMetadata
                moduleRef.Hash |> Option.map BitConverter.ToString |> Option.defaultValue "none"
            ]
    | ILScopeRef.Assembly assemblyRef -> identityNode "assembly" [ assemblyRef.QualifiedName ]

let private ilTypeReferenceIdentityWithScope scopeIdentity (typeRef: ILTypeRef) =
    identityNode "type-reference" [ scopeIdentity; typeRef.Enclosing |> identityNode "enclosing"; typeRef.Name ]

let private ilTypeReferenceIdentity (typeRef: ILTypeRef) =
    ilTypeReferenceIdentityWithScope (ilScopeReferenceIdentity typeRef.Scope) typeRef

let rec private ilTypeIdentity ilType =
    let typeSpecificationIdentity (typeSpec: ILTypeSpec) =
        identityNode
            "type-specification"
            [
                ilTypeReferenceIdentity typeSpec.TypeRef
                typeSpec.GenericArgs
                |> List.map ilTypeIdentity
                |> identityNode "generic-arguments"
            ]

    match ilType with
    | ILType.Void -> "void"
    | ILType.Array(ILArrayShape bounds, elementType) ->
        let boundIdentity (lowerBound, size) =
            identityNode "bound" [ string lowerBound; string size ]

        identityNode
            "array"
            [
                bounds |> List.map boundIdentity |> identityNode "bounds"
                ilTypeIdentity elementType
            ]
    | ILType.Value typeSpec -> identityNode "value-type" [ typeSpecificationIdentity typeSpec ]
    | ILType.Boxed typeSpec -> identityNode "boxed-type" [ typeSpecificationIdentity typeSpec ]
    | ILType.Ptr elementType -> identityNode "pointer" [ ilTypeIdentity elementType ]
    | ILType.Byref elementType -> identityNode "byref" [ ilTypeIdentity elementType ]
    | ILType.FunctionPointer signature ->
        identityNode
            "function-pointer"
            [
                ilCallingConventionIdentity signature.CallingConv
                signature.ArgTypes |> List.map ilTypeIdentity |> identityNode "arguments"
                ilTypeIdentity signature.ReturnType
            ]
    | ILType.TypeVar index -> identityNode "type-variable" [ string index ]
    | ILType.Modified(isRequired, modifier, underlyingType) ->
        identityNode
            "modified"
            [
                string isRequired
                ilTypeReferenceIdentity modifier
                ilTypeIdentity underlyingType
            ]

let private ilMethodReferenceIdentityCore declaringTypeScopeIdentity (methodRef: ILMethodRef) =
    let declaringTypeIdentity =
        match declaringTypeScopeIdentity with
        | Some scopeIdentity -> ilTypeReferenceIdentityWithScope scopeIdentity methodRef.DeclaringTypeRef
        | None -> ilTypeReferenceIdentity methodRef.DeclaringTypeRef

    identityNode
        "method-reference"
        [
            declaringTypeIdentity
            ilCallingConventionIdentity methodRef.CallingConv
            string methodRef.GenericArity
            methodRef.Name
            methodRef.ArgTypes |> List.map ilTypeIdentity |> identityNode "arguments"
            ilTypeIdentity methodRef.ReturnType
        ]

let private ilMethodReferenceIdentity methodRef =
    ilMethodReferenceIdentityCore None methodRef

let rec private containsProvidedGeneratedType ty =
#if !NO_TYPEPROVIDERS
    match ty with
    | TType_forall(_, bodyType) -> containsProvidedGeneratedType bodyType
    | TType_app(typeRef, typeArguments, _) ->
        typeRef.IsProvidedGeneratedTycon
        || List.exists containsProvidedGeneratedType typeArguments
    | TType_anon(_, typeArguments)
    | TType_tuple(_, typeArguments) -> List.exists containsProvidedGeneratedType typeArguments
    | TType_fun(domainType, rangeType, _) ->
        containsProvidedGeneratedType domainType
        || containsProvidedGeneratedType rangeType
    | TType_ucase(_, typeArguments) -> List.exists containsProvidedGeneratedType typeArguments
    | TType_var(typeParameter, _) -> typeParameter.Solution |> Option.exists containsProvidedGeneratedType
    | TType_measure _ -> false
#else
    ignore ty
    false
#endif

/// Produces an exhaustive, payload-sensitive identity for every TOp case. Debug-point
/// payloads are intentionally excluded because they do not alter emitted instructions.
let private opIdentity denv (locals: LocalNames) (op: TOp) =
    let caseName (caseRef: UnionCaseRef) =
        $"{compiledTyconName caseRef.TyconRef}.{caseRef.CaseName}"

    let types tys =
        tys |> List.map (tyToString denv) |> String.concat ","

    match op with
    | TOp.UnionCase caseRef -> identityNode "union-case" [ caseName caseRef ]
    | TOp.ExnConstr typeRef -> identityNode "exn" [ compiledTyconName typeRef ]
    | TOp.Tuple tupleInfo -> identityNode "tuple" [ string (evalTupInfoIsStruct tupleInfo) ]
    | TOp.AnonRecd info -> identityNode "anon-record" [ info.ILTypeRef.FullName; String.concat "," info.SortedNames ]
    | TOp.AnonRecdGet(info, index) ->
        identityNode "anon-record-get" [ info.ILTypeRef.FullName; String.concat "," info.SortedNames; string index ]
    | TOp.Array -> "array"
    | TOp.Bytes bytes -> identityNode "bytes" [ BitConverter.ToString bytes ]
    | TOp.UInt16s values -> identityNode "uint16s" [ values |> Array.map string |> String.concat "," ]
    | TOp.While(_, marker) -> identityNode "while" [ string marker ]
    | TOp.IntegerForLoop(_, _, style) -> identityNode "for" [ string style ]
    | TOp.TryWith _ -> "try-with"
    | TOp.TryFinally _ -> "try-finally"
    | TOp.Recd(info, typeRef) -> identityNode "record" [ string info; compiledTyconName typeRef ]
    | TOp.ValFieldSet fieldRef -> identityNode "field-set" [ compiledTyconName fieldRef.TyconRef; fieldRef.FieldName ]
    | TOp.ValFieldGet fieldRef -> identityNode "field-get" [ compiledTyconName fieldRef.TyconRef; fieldRef.FieldName ]
    | TOp.ValFieldGetAddr(fieldRef, isReadonly) ->
        identityNode "field-address" [ compiledTyconName fieldRef.TyconRef; fieldRef.FieldName; string isReadonly ]
    | TOp.UnionCaseTagGet typeRef -> identityNode "union-tag" [ compiledTyconName typeRef ]
    | TOp.UnionCaseProof caseRef -> identityNode "union-proof" [ caseName caseRef ]
    | TOp.UnionCaseFieldGet(caseRef, index) -> identityNode "union-field-get" [ caseName caseRef; string index ]
    | TOp.UnionCaseFieldGetAddr(caseRef, index, isReadonly) ->
        identityNode "union-field-address" [ caseName caseRef; string index; string isReadonly ]
    | TOp.UnionCaseFieldSet(caseRef, index) -> identityNode "union-field-set" [ caseName caseRef; string index ]
    | TOp.ExnFieldGet(typeRef, index) -> identityNode "exn-field-get" [ compiledTyconName typeRef; string index ]
    | TOp.ExnFieldSet(typeRef, index) -> identityNode "exn-field-set" [ compiledTyconName typeRef; string index ]
    | TOp.TupleFieldGet(tupleInfo, index) -> identityNode "tuple-field-get" [ string (evalTupInfoIsStruct tupleInfo); string index ]
    | TOp.ILAsm(instructions, returnTypes) -> identityNode "il" [ instructions |> List.map string |> String.concat ";"; types returnTypes ]
    | TOp.RefAddrGet isReadonly -> identityNode "ref-address" [ string isReadonly ]
    | TOp.Coerce -> "coerce"
    | TOp.Reraise -> "reraise"
    | TOp.Return -> "return"
    | TOp.Goto label -> identityNode "goto" [ string label ]
    | TOp.Label label -> identityNode "label" [ string label ]
    | TOp.TraitCall traitInfo -> traitIdentity denv traitInfo
    | TOp.LValueOp(operation, vref) -> identityNode "lvalue" [ string operation; valIdentity denv locals vref ]
    // Runtime-async lowering exposes this storage under a source-level debug name.
    | TOp.DebugLocalScope(vref, name) -> identityNode "debug-local-scope" [ valIdentity denv locals vref; name ]
    | TOp.ILCall(isVirtual,
                 isProtected,
                 isStruct,
                 isCtor,
                 valUseFlag,
                 isProperty,
                 noTailCall,
                 methodRef,
                 enclosingTypeArgs,
                 methodTypeArgs,
                 returnTypes) ->
        // Generative type-provider assemblies are statically linked into the user output.
        // Their temporary pre-link AssemblyRef name changes on every provider invocation,
        // so it is not part of the emitted constructor identity. Keep every method and
        // signature discriminator, but compare that declaring scope as local.
        let methodIdentity =
            if isCtor && List.exists containsProvidedGeneratedType returnTypes then
                ilMethodReferenceIdentityCore (Some "local") methodRef
            else
                ilMethodReferenceIdentity methodRef

        identityNode
            "il-call"
            [
                string isVirtual
                string isProtected
                string isStruct
                string isCtor
                valUseFlagIdentity denv valUseFlag
                string isProperty
                string noTailCall
                methodIdentity
                types enclosingTypeArgs
                types methodTypeArgs
                types returnTypes
            ]

exception private ExpressionIdentityTraversalFailed of string

type private ExpressionIdentityTraversal() =
    let activeLinks = HashSet<Expr ref>(HashIdentity.Reference)
    let locals = LocalNames()
    let mutable depth = 0

    member _.Locals = locals

    member _.EnterNode() =
        // Expressions and decision trees share one budget because their mutually
        // recursive traversal must fail closed before either shape exhausts the stack.
        if depth >= 256 then
            raise (ExpressionIdentityTraversalFailed "Expression identity exceeded the supported nesting depth.")

        depth <- depth + 1

    member _.ExitNode() = depth <- depth - 1

    member _.EnterLink(expressionRef: Expr ref) =
        if not (activeLinks.Add expressionRef) then
            raise (ExpressionIdentityTraversalFailed "Expression identity encountered a cyclic link.")

    member _.ExitLink(expressionRef: Expr ref) =
        activeLinks.Remove expressionRef |> ignore

let rec private exprIdentityCore (denv: DisplayEnv) (traversal: ExpressionIdentityTraversal) (expr: Expr) =
    traversal.EnterNode()

    try
        let chain = ResizeArray()
        let last = exprChainIdentity denv traversal chain expr

        if chain.Count = 0 then
            last
        else
            chain.Add last
            identityNode "chain" chain
    finally
        traversal.ExitNode()

/// Statements, bindings, list elements and computation expression continuations nest in the
/// last child of their node. Tail calls walk that child, so the length of such a chain uses
/// neither the stack nor the nesting budget. Appends each node without its last child to the
/// chain and returns the identity of the final expression.
and private exprChainIdentity denv traversal (chain: ResizeArray<string>) (expr: Expr) =
    let recurse = exprIdentityCore denv traversal

    let expressions values =
        values |> Seq.map recurse |> identityNode "exprs"

    let types values =
        values |> Seq.map (tyToString denv) |> identityNode "types"

    match expr with
    | Expr.Const(value, _, ty) -> identityNode "const" [ constDigest value; tyToString denv ty ]
    | Expr.Val(vref, _, _) -> valIdentity denv traversal.Locals vref
    | Expr.App(functionExpr, _, typeArgs, args, _) when not args.IsEmpty ->
        let argsFront, rest = List.frontAndBack args
        chain.Add(identityNode "app" [ recurse functionExpr; types typeArgs; expressions argsFront ])
        exprChainIdentity denv traversal chain rest
    | Expr.App(functionExpr, _, typeArgs, args, _) -> identityNode "app" [ recurse functionExpr; types typeArgs; expressions args ]
    | Expr.Sequential(first, rest, kind, _) ->
        chain.Add(identityNode "sequential" [ string kind; recurse first ])
        exprChainIdentity denv traversal chain rest
    | Expr.Lambda(_, _, _, parameters, rest, _, _) ->
        let parameterIdentity =
            parameters
            |> Seq.map (fun parameter -> identityNode "parameter" [ traversal.Locals.Identity parameter; tyToString denv parameter.Type ])
            |> identityNode "parameters"

        chain.Add(identityNode "lambda" [ parameterIdentity ])
        exprChainIdentity denv traversal chain rest
    | Expr.TyLambda(_, typeParameters, body, _, _) ->
        let typeParameterIdentity =
            typeParameters
            |> Seq.map (fun parameter -> identityNode "type-parameter" [ parameter.DisplayName; typarConstraintsDigest denv [ parameter ] ])
            |> identityNode "type-parameters"

        identityNode "type-lambda" [ typeParameterIdentity; recurse body ]
    | Expr.Let(binding, rest, _, _) ->
        chain.Add(identityNode "let" [ bindingIdentityCore denv traversal binding ])
        exprChainIdentity denv traversal chain rest
    | Expr.LetRec(bindings, body, _, _) ->
        identityNode
            "let-rec"
            [
                bindings
                |> Seq.map (bindingIdentityCore denv traversal)
                |> identityNode "bindings"
                recurse body
            ]
    | Expr.Match(_, _, decision, targets, _, exprType) ->
        let targetIdentity =
            targets
            |> Seq.map (fun (TTarget(boundValues, targetExpr, stateFlags)) ->
                identityNode
                    "target"
                    [
                        boundValues
                        |> Seq.map (fun value -> identityNode "bound" [ traversal.Locals.Identity value; tyToString denv value.Type ])
                        |> identityNode "values"
                        stateFlags
                        |> Option.map (Seq.map string >> identityNode "state-flags")
                        |> Option.defaultValue "none"
                        recurse targetExpr
                    ])
            |> identityNode "targets"

        identityNode
            "match"
            [
                decisionTreeIdentityCore denv traversal decision
                targetIdentity
                tyToString denv exprType
            ]
    | Expr.Op(op, typeArgs, args, _) when not args.IsEmpty ->
        let argsFront, rest = List.frontAndBack args
        chain.Add(identityNode "op" [ opIdentity denv traversal.Locals op; types typeArgs; expressions argsFront ])
        exprChainIdentity denv traversal chain rest
    | Expr.Op(op, typeArgs, args, _) -> identityNode "op" [ opIdentity denv traversal.Locals op; types typeArgs; expressions args ]
    | Expr.Obj(_, objectType, baseValue, ctorCall, overrides, interfaceImpls, _) ->
        let methodIdentity (TObjExprMethod(slotSignature, attributes, typeParameters, parameters, body, _)) =
            identityNode
                "object-method"
                [
                    slotSignatureIdentityCore denv traversal slotSignature
                    attributes
                    |> Seq.map (attribIdentityCore denv traversal)
                    |> identityNode "attributes"
                    typeParameters
                    |> Seq.map (fun parameter -> parameter.DisplayName)
                    |> identityNode "type-parameters"
                    parameters
                    |> Seq.concat
                    |> Seq.map (fun parameter ->
                        identityNode "parameter" [ traversal.Locals.Identity parameter; tyToString denv parameter.Type ])
                    |> identityNode "parameters"
                    recurse body
                ]

        identityNode
            "object"
            [
                tyToString denv objectType
                baseValue
                |> Option.map (mkLocalValRef >> valIdentity denv traversal.Locals)
                |> Option.defaultValue "none"
                recurse ctorCall
                overrides |> Seq.map methodIdentity |> identityNode "overrides"
                interfaceImpls
                |> Seq.map (fun (interfaceType, methods) ->
                    identityNode
                        "interface"
                        [
                            tyToString denv interfaceType
                            methods |> Seq.map methodIdentity |> identityNode "methods"
                        ])
                |> identityNode "interfaces"
            ]
    | Expr.Quote(quotedExpr, _, isFromQueryExpression, _, quotedType) ->
        identityNode "quote" [ string isFromQueryExpression; recurse quotedExpr; tyToString denv quotedType ]
    | Expr.DebugPoint(_, rest) -> exprChainIdentity denv traversal chain rest
    | Expr.Link expressionRef ->
        traversal.EnterLink expressionRef

        try
            recurse expressionRef.Value
        finally
            traversal.ExitLink expressionRef
    | Expr.TyChoose(typeParameters, body, _) ->
        identityNode
            "type-choose"
            [
                typeParameters
                |> Seq.map (fun parameter -> parameter.DisplayName)
                |> identityNode "type-parameters"
                recurse body
            ]
    | Expr.WitnessArg(traitInfo, _) -> traitIdentity denv traitInfo
    | Expr.StaticOptimization(conditions, whenTrue, whenFalse, _) ->
        let conditionIdentity =
            conditions
            |> Seq.map (function
                | TTyconEqualsTycon(first, second) -> identityNode "type-equals" [ tyToString denv first; tyToString denv second ]
                | TTyconIsStruct ty -> identityNode "type-is-struct" [ tyToString denv ty ])
            |> identityNode "conditions"

        identityNode "static-optimization" [ conditionIdentity; recurse whenTrue; recurse whenFalse ]

and private bindingIdentityCore denv traversal (TBind(var, body, _)) =
    identityNode
        "binding"
        [
            traversal.Locals.Identity var
            tyToString denv var.Type
            exprIdentityCore denv traversal body
        ]

and private decisionTreeIdentityCore denv traversal decision =
    traversal.EnterNode()

    try
        match decision with
        | TDSwitch(input, cases, defaultCase, _) ->
            identityNode
                "switch"
                [
                    exprIdentityCore denv traversal input
                    cases
                    |> Seq.map (fun (TCase(test, caseTree)) ->
                        identityNode
                            "case"
                            [
                                decisionTestIdentityCore denv traversal test
                                decisionTreeIdentityCore denv traversal caseTree
                            ])
                    |> identityNode "cases"
                    defaultCase
                    |> Option.map (decisionTreeIdentityCore denv traversal)
                    |> Option.defaultValue "none"
                ]
        | TDSuccess(results, targetNumber) ->
            identityNode
                "success"
                [
                    string targetNumber
                    results |> Seq.map (exprIdentityCore denv traversal) |> identityNode "results"
                ]
        | TDBind(binding, body) ->
            identityNode
                "decision-bind"
                [
                    bindingIdentityCore denv traversal binding
                    decisionTreeIdentityCore denv traversal body
                ]
    finally
        traversal.ExitNode()

and private decisionTestIdentityCore denv traversal test =
    match test with
    | DecisionTreeTest.UnionCase(caseRef, typeArgs) ->
        identityNode
            "test-union"
            [
                $"{compiledTyconName caseRef.TyconRef}.{caseRef.CaseName}"
                typeArgs |> Seq.map (tyToString denv) |> identityNode "types"
            ]
    | DecisionTreeTest.ArrayLength(length, ty) -> identityNode "test-array-length" [ string length; tyToString denv ty ]
    | DecisionTreeTest.Const value -> identityNode "test-const" [ constDigest value ]
    | DecisionTreeTest.IsNull -> "test-null"
    | DecisionTreeTest.IsInst(sourceType, targetType) -> identityNode "test-type" [ tyToString denv sourceType; tyToString denv targetType ]
    | DecisionTreeTest.ActivePatternCase(activePatternExpr, resultTypes, returnKind, activePatternValue, index, info) ->
        identityNode
            "test-active-pattern"
            [
                exprIdentityCore denv traversal activePatternExpr
                resultTypes |> Seq.map (tyToString denv) |> identityNode "result-types"
                string returnKind
                activePatternValue
                |> Option.map (fun (vref, typeArgs) ->
                    identityNode
                        "active-pattern-value"
                        [
                            valIdentity denv traversal.Locals vref
                            typeArgs |> Seq.map (tyToString denv) |> identityNode "types"
                        ])
                |> Option.defaultValue "none"
                string index
                info.LogicalName
            ]
    | DecisionTreeTest.Error _ -> "test-error"

and private slotSignatureIdentityCore
    denv
    traversal
    (TSlotSig(name, declaringType, classTypeParameters, methodTypeParameters, parameterGroups, returnType))
    =
    let typeParameters (values: Typar list) =
        values
        |> Seq.map (fun parameter -> identityNode "type-parameter" [ parameter.DisplayName; typarConstraintsDigest denv [ parameter ] ])
        |> identityNode "type-parameters"

    let parameters =
        parameterGroups
        |> Seq.map (fun group ->
            group
            |> Seq.map (fun (TSlotParam(name, ty, isIn, isOut, isOptional, attributes)) ->
                identityNode
                    "slot-parameter"
                    [
                        name |> Option.defaultValue ""
                        tyToString denv ty
                        string isIn
                        string isOut
                        string isOptional
                        attributes
                        |> Seq.map (attribIdentityCore denv traversal)
                        |> identityNode "attributes"
                    ])
            |> identityNode "parameter-group")
        |> identityNode "parameters"

    identityNode
        "slot"
        [
            name
            tyToString denv declaringType
            typeParameters classTypeParameters
            typeParameters methodTypeParameters
            parameters
            returnType |> Option.map (tyToString denv) |> Option.defaultValue "void"
        ]

and private attribIdentityCore denv traversal (Attrib(typeRef, kind, unnamedArgs, namedArgs, appliedToAccessor, targets, _)) =
    let expressionIdentity (AttribExpr(_, evaluated)) =
        exprIdentityCore denv traversal evaluated

    let kindIdentity =
        match kind with
        | AttribKind.ILAttrib methodRef -> identityNode "il-attribute" [ ilMethodReferenceIdentity methodRef ]
        | AttribKind.FSAttrib valueRef -> identityNode "fs-attribute" [ valIdentity denv traversal.Locals valueRef ]

    let namedArgIdentity (AttribNamedArg(name, ty, isField, value)) =
        identityNode "named-argument" [ name; tyToString denv ty; string isField; expressionIdentity value ]

    identityNode
        "attribute"
        [
            compiledTyconName typeRef
            kindIdentity
            unnamedArgs |> Seq.map expressionIdentity |> identityNode "arguments"
            namedArgs |> Seq.map namedArgIdentity |> identityNode "named-arguments"
            string appliedToAccessor
            targets |> Option.map string |> Option.defaultValue "none"
        ]

let private exprIdentity denv expr =
    exprIdentityCore denv (ExpressionIdentityTraversal()) expr

let private slotSignatureIdentity denv signature =
    slotSignatureIdentityCore denv (ExpressionIdentityTraversal()) signature

let private attribIdentity denv attribute =
    attribIdentityCore denv (ExpressionIdentityTraversal()) attribute

/// Structured digest of a declaration's custom attributes: attribute type (compiled name),
/// positional arguments (evaluated-form digests), named arguments, getter/setter routing
/// and explicit targets. Order-sensitive — attribute rows are emitted in source order, so
/// a reorder is a content change exactly as for Roslyn.
let private attribsDigest (denv: DisplayEnv) (attribs: Attrib list) =
    attribs |> List.map (attribIdentity denv) |> identityNode "attributes"

/// Captures the GenericParam name and custom attributes that IlxGen.GenGenericParam emits.
/// typarConstraintsDigest owns the constraints. Erased measure parameters emit no row.
/// The delta writer emits no GenericParam or GenericParam-parented attribute rows, so this
/// identity must stay out of AttributesDigest, which ChangeCustomAttributes can accept.
let private typarMetadataIdentity denv (typars: Typar list) =
    typars
    |> Seq.filter (fun typar -> not typar.IsErased)
    |> Seq.map (fun typar ->
        identityNode
            "type-parameter"
            [
                typar.ILName |> Option.defaultValue typar.Name
                attribsDigest denv typar.Attribs
            ])
    |> identityNode "type-parameters"

/// Captures emitted argument names and attributes, including return-value attributes.
let private slotParameterMetadataIdentity denv (var: Val) =
    let argumentIdentity (argument: ArgReprInfo) =
        identityNode
            "argument"
            [
                argument.Name
                |> Option.map (fun name -> identityNode "name" [ name.idText ])
                |> Option.defaultValue "unnamed"
                argument.Attribs.AsList()
                |> List.map (attribIdentity denv)
                |> identityNode "attributes"
            ]

    match var.ValReprInfo with
    | None -> "none"
    | Some(ValReprInfo(_, arguments, result)) ->
        // Extension receivers are real parameters of static methods and retain their metadata.
        let emittedArguments =
            match arguments with
            | _ :: rest when ValSpecIsCompiledAsInstance denv.g var -> rest
            | _ -> arguments

        identityNode
            "parameters"
            [
                emittedArguments
                |> List.map (List.map argumentIdentity >> identityNode "group")
                |> identityNode "arguments"
                argumentIdentity result
            ]

let private bindingMetadataIdentity denv (var: Val) =
    let memberFlags =
        match var.MemberInfo with
        | None -> "none"
        | Some memberInfo ->
            let flags = memberInfo.MemberFlags

            identityNode
                "member"
                [
                    string flags.IsInstance
                    string flags.IsDispatchSlot
                    string flags.IsOverrideOrExplicitImpl
                    string flags.IsFinal
                    string flags.GetterOrSetterIsCompilerGenerated
                    string flags.MemberKind
                    string memberInfo.IsImplemented
                ]

    // The enclosing type emits its own type parameters. The entity snapshot captures them.
    let methodTypars =
        var.Typars
        |> List.skip (min var.Typars.Length (CountEnclosingTyparsOfActualParentOfVal var))

    identityNode
        "metadata"
        [
            string (var.Accessibility.AsILMemberAccess())
            memberFlags
            string var.IsMutable
            string var.IsExtensionMember
            string var.IsCompiledAsTopLevel
            var.LiteralValue |> Option.map constDigest |> Option.defaultValue "none"
            nullableAnnotations var.Type
            byrefKinds denv.g var.Type
            typarMetadataIdentity denv methodTypars
        ]

// ---------------------------------------------------------------------------
// Lambda occurrence extraction
// ---------------------------------------------------------------------------

/// Result of extracting lambda occurrences from a member body. Constructs we cannot yet
/// model faithfully (quotations, object expressions, local type functions, types without
/// a computable runtime identity) keep the member on the legacy whole-body digest path,
/// which classifies any lowered-shape change as rude exactly as before this model existed.
[<RequireQualifiedAccess>]
type private LambdaOccurrenceExtraction =
    /// The occurrences, and the source names of all let bindings of the member, also those that
    /// hold no lambda.
    | Extracted of occurrences: LambdaOccurrence list * bindingNames: Set<string>
    | Unsupported of reason: string

/// Looks through wrappers that carry no structure of their own.
let rec private stripDebugPointsAndLinks (expr: Expr) =
    match expr with
    | Expr.DebugPoint(_, inner) -> stripDebugPointsAndLinks inner
    | Expr.Link eref -> stripDebugPointsAndLinks eref.Value
    | _ -> expr

/// Strips the member's own top-level type lambdas and (up to) its declared curried
/// argument groups, leaving the body the diff should treat as "inside" the member.
/// The member's own parameter lambdas are not closures; IlxGen strips them the same way
/// via the binding's ValReprInfo before forming closure classes.
let private stripMemberTopLambdas (valReprInfo: ValReprInfo option) (expr: Expr) =
    let rec stripTyLambdas expr =
        match stripDebugPointsAndLinks expr with
        | Expr.TyLambda(_, _, body, _, _) -> stripTyLambdas body
        | stripped -> stripped

    let rec stripLambdas remaining expr =
        if remaining = 0 then
            expr
        else
            match stripDebugPointsAndLinks expr with
            | Expr.Lambda(_, _, _, _, body, _, _) -> stripLambdas (remaining - 1) body
            | stripped -> stripped

    match valReprInfo with
    | Some info -> stripLambdas info.NumCurriedArgs (stripTyLambdas expr)
    | None -> expr

/// Extracts the ordered lambda occurrence sequence from a member body, or reports the
/// member as unsupported for occurrence modelling (in which case the caller falls back
/// to the legacy whole-body lambda digest).
let private extractLambdaOccurrences
    (g: TcGlobals)
    (denv: DisplayEnv)
    (typarOrdinals: Map<Stamp, int>)
    (memberSymbol: SymbolId)
    (valReprInfo: ValReprInfo option)
    (expr: Expr)
    : LambdaOccurrenceExtraction =

    let occurrences = ResizeArray<LambdaOccurrence>()
    let mutable unsupported = None
    let mutable nextOrdinal = 0

    let markUnsupported (reason: string) =
        if unsupported.IsNone then
            unsupported <- Some reason

    let tryTypeIdentity (ty: TType) =
        match tryTypeIdentityFromTType g typarOrdinals ty with
        | Some identity -> Some identity
        | None ->
            markUnsupported "a type without a computable runtime identity"
            None

    // Captures = free locals of the occurrence expression that come from enclosing scopes.
    // Module/member-level values are accessed via static call/field paths in IL, never
    // hoisted into closure fields, so they are not captures.
    // A computation expression nests each continuation lambda in the previous one, so the
    // free-variable walk needs the stack guard that moves it to a new thread.
    let freeVarOptions = CollectTyparsAndLocalsWithStackGuard()

    let captureIdentities (lambdaExpr: Expr) =
        let freeVars = freeInExpr freeVarOptions lambdaExpr

        let captures =
            freeVars.FreeLocals
            |> Zset.elements
            |> List.choose (fun (v: Val) ->
                if v.IsCompiledAsTopLevel || v.IsMemberOrModuleBinding then
                    None
                else
                    // Normalize self captures: the user-chosen self identifier is not part
                    // of the runtime capture identity (it always lowers to the 'this' slot).
                    let logicalName =
                        if v.IsMemberThisVal || v.IsCtorThisVal then "this"
                        elif v.IsBaseVal then "base"
                        else v.LogicalName

                    tryTypeIdentity v.Type
                    |> Option.map (fun tyIdentity ->
                        {
                            LogicalName = logicalName
                            Type = tyIdentity
                        }))
            |> List.distinct
            |> List.sortBy (fun capture -> capture.LogicalName, capture.Type)

        captures

    // Gathers the consecutive curried lambda chain starting at a lambda node into one
    // occurrence: parameter groups plus the body/return type after the last group.
    let rec gatherCurriedGroups acc expr =
        match stripDebugPointsAndLinks expr with
        | Expr.Lambda(_, _, _, valParams, bodyExpr, _, bodyTy) -> gatherCurriedGroups ((valParams, bodyTy) :: acc) bodyExpr
        | _ -> List.rev acc, expr

    // The walk keeps the nodes it has still to visit on a heap stack, not on the thread stack.
    // A statement sequence, a list literal or a computation expression continuation nests the
    // rest of the body in its last child, so a recursive walk needs stack for each element.
    // Tail calls do not remove that use: the optimized compiler makes the walk a void method,
    // so the call through a unit closure cannot be a tail call. Each node pushes its children
    // in reverse, so the walk visits them in source order and gives the same ordinals.
    // Each node also carries the names of the let bindings whose expressions hold it, innermost first.
    let pending = Stack<struct (int list * struct (string * Stamp) list * Expr)>()

    let push parentChain bindingPath expr =
        pending.Push(struct (parentChain, bindingPath, expr))

    let pushAll parentChain bindingPath (exprs: Expr list) =
        for expr in List.rev exprs do
            push parentChain bindingPath expr

    let throughOperandLambda expr =
        match stripDebugPointsAndLinks expr with
        | Expr.Lambda(_, _, _, _, bodyExpr, _, _) -> bodyExpr
        | other -> other

    let bindingNamesByLambdaStamp = Dictionary<int64, string>()

    let recordBindingName (TBind(v, bindingExpr, _)) =
        match stripDebugPointsAndLinks bindingExpr with
        | Expr.Lambda(uniq, _, _, _, _, _, _) when not v.IsCompilerGenerated -> bindingNamesByLambdaStamp[uniq] <- v.LogicalName
        | _ -> ()

    // The innermost binding on the path of each occurrence, in the order of the occurrences, and the
    // binding paths of the uses of those bindings, newest first until the walk ends. The walk visits
    // the expression of a binding, and so its lambdas, before the uses of the binding.
    let holderOfOccurrence = ResizeArray<Stamp voption>()
    let usePathsByHolder = Dictionary<Stamp, string list list>()

    let pathNames (bindingPath: struct (string * Stamp) list) =
        bindingPath |> List.rev |> List.map (fun (struct (name, _)) -> name)

    let recordUse (vref: ValRef) bindingPath =
        match usePathsByHolder.TryGetValue vref.Stamp with
        | true, paths -> usePathsByHolder[vref.Stamp] <- pathNames bindingPath :: paths
        | false, _ -> ()

    let bindingNames = HashSet<string>(StringComparer.Ordinal)

    let enterBinding (v: Val) (bindingPath: struct (string * Stamp) list) =
        if v.IsCompilerGenerated then
            bindingPath
        else
            bindingNames.Add v.LogicalName |> ignore
            struct (v.LogicalName, v.Stamp) :: bindingPath

    let rec visit (parentChain: int list) (bindingPath: struct (string * Stamp) list) (expr: Expr) =
        match expr with
        | Expr.Lambda _ -> visitLambda parentChain bindingPath expr
        | Expr.TyLambda _ ->
            // Local type functions lower through a different IlxGen path (erased or TyFunc
            // closures); keep members containing them on the legacy digest path for now.
            markUnsupported "a local type function"
        | Expr.Const _ -> ()
        | Expr.Val(vref, _, _) -> recordUse vref bindingPath
        | Expr.App(funcExpr, _, _, args, _) ->
            pushAll parentChain bindingPath args
            push parentChain bindingPath funcExpr
        | Expr.Sequential(expr1, expr2, _, _) ->
            push parentChain bindingPath expr2
            push parentChain bindingPath expr1
        | Expr.Let(TBind(boundVar, bindingExpr, _) as binding, bodyExpr, _, _) ->
            recordBindingName binding
            push parentChain bindingPath bodyExpr
            push parentChain (enterBinding boundVar bindingPath) bindingExpr
        | Expr.LetRec(bindings, bodyExpr, _, _) ->
            List.iter recordBindingName bindings
            push parentChain bindingPath bodyExpr

            for binding in List.rev bindings do
                push parentChain (enterBinding binding.Var bindingPath) binding.Expr
        | Expr.Match(_, _, _, targets, _, _) ->
            // Mirrors the legacy digest traversal: classification is driven by the
            // expressions in the match targets.
            for index in targets.Length - 1 .. -1 .. 0 do
                let (TTarget(_, targetExpr, _)) = targets[index]
                push parentChain bindingPath targetExpr
        | Expr.Op(op, _, args, _) ->
            match op with
            | TOp.While _
            | TOp.IntegerForLoop _
            | TOp.TryWith _
            | TOp.TryFinally _ ->
                // Loop/try operands are wrapped in compiler-generated delay lambdas
                // (mkDummyLambda) that IlxGen always eliminates; they never become
                // closures, so walk through them without creating occurrences.
                pushAll parentChain bindingPath (args |> List.map throughOperandLambda)
            | _ -> pushAll parentChain bindingPath args
        | Expr.Obj _ ->
            // Object expressions form closure classes through a separate IlxGen path.
            markUnsupported "an object expression"
        | Expr.Quote _ ->
            // Quotation-bearing members stay entirely on the query/legacy digest paths.
            markUnsupported "a quotation"
        | Expr.DebugPoint(_, body) -> push parentChain bindingPath body
        | Expr.Link eref -> push parentChain bindingPath eref.Value
        | Expr.TyChoose(_, bodyExpr, _) -> push parentChain bindingPath bodyExpr
        | Expr.WitnessArg _ -> ()
        | Expr.StaticOptimization(_, onExpr, elseExpr, _) ->
            push parentChain bindingPath elseExpr
            push parentChain bindingPath onExpr

    and visitLambda parentChain bindingPath lambdaExpr =
        let groups, innerBody = gatherCurriedGroups [] lambdaExpr

        let m = lambdaExpr.Range

        if m.StartLine = 1 && m.StartColumn = 0 && m.EndLine = 1 && m.EndColumn = 0 then
            push parentChain bindingPath innerBody
        else
            let ordinal = nextOrdinal
            nextOrdinal <- nextOrdinal + 1

            // Stamp of the occurrence's root lambda: for a curried group this is the
            // OUTERMOST lambda's stamp — the same expression (and stamp) IlxGen's closure
            // call site receives when it forms the single closure for the curried chain.
            let rootExprStamp =
                match stripDebugPointsAndLinks lambdaExpr with
                | Expr.Lambda(uniq, _, _, _, _, _, _) -> uniq
                | _ -> 0L

            match groups with
            | [] -> push parentChain bindingPath innerBody
            | _ ->
                let parameterTypes =
                    groups
                    |> List.map (fun (valParams, _) -> valParams |> List.choose (fun (v: Val) -> tryTypeIdentity v.Type))

                let returnTypeIdentity =
                    let _, lastBodyTy = List.last groups
                    tryTypeIdentity lastBodyTy

                if unsupported.IsNone then
                    match returnTypeIdentity with
                    | Some returnIdentity ->
                        let holder =
                            match bindingPath with
                            | struct (_, stamp) :: _ ->
                                if not (usePathsByHolder.ContainsKey stamp) then
                                    usePathsByHolder[stamp] <- []

                                ValueSome stamp
                            | [] -> ValueNone

                        holderOfOccurrence.Add holder

                        occurrences.Add
                            {
                                Id =
                                    {
                                        MemberSymbol = memberSymbol
                                        Ordinal = ordinal
                                        ParentChain = parentChain
                                    }
                                CurriedArity = groups.Length
                                ParameterTypes = parameterTypes
                                Captures = captureIdentities lambdaExpr
                                ReturnTypeIdentity = returnIdentity
                                BindingName =
                                    match bindingNamesByLambdaStamp.TryGetValue rootExprStamp with
                                    | true, name -> ValueSome name
                                    | false, _ -> ValueNone
                                BindingPath = pathNames bindingPath
                                UsePaths = []
                                SharesBindingPath = false
                                BodyHash = exprDigest denv lambdaExpr
                                RootExprStamp = rootExprStamp
                                Range = lambdaExpr.Range
                            }
                    | None -> ()

                // The bindings that hold the lambda hold the lambdas of its body too.
                push (ordinal :: parentChain) bindingPath innerBody

    push [] [] (stripMemberTopLambdas valReprInfo expr)

    while pending.Count > 0 do
        let struct (parentChain, bindingPath, expr) = pending.Pop()
        visit parentChain bindingPath expr

    match unsupported with
    | Some reason -> LambdaOccurrenceExtraction.Unsupported reason
    | None ->
        let holdersByPath = Dictionary<string list, HashSet<Stamp>>(HashIdentity.Structural)

        for occurrence, holder in Seq.zip occurrences holderOfOccurrence do
            match holder with
            | ValueSome stamp ->
                match holdersByPath.TryGetValue occurrence.BindingPath with
                | true, holders -> holders.Add stamp |> ignore
                | false, _ -> holdersByPath[occurrence.BindingPath] <- HashSet [ stamp ]
            | ValueNone -> ()

        let withHolder (occurrence: LambdaOccurrence) holder =
            match holder with
            | ValueSome stamp ->
                { occurrence with
                    UsePaths = List.rev usePathsByHolder[stamp]
                    SharesBindingPath = holdersByPath[occurrence.BindingPath].Count > 1
                }
            | ValueNone -> occurrence

        LambdaOccurrenceExtraction.Extracted(Seq.map2 withHolder occurrences holderOfOccurrence |> Seq.toList, Set.ofSeq bindingNames)

// ---------------------------------------------------------------------------
// Lambda occurrence alignment
// ---------------------------------------------------------------------------

/// suffix[i, j] is the length of a longest pairing of the old elements from i on with the new
/// elements from j on, where equal[i, j] says whether old i and new j can pair.
let private lcsSuffixLengths (equal: bool[,]) =
    let oldCount = Array2D.length1 equal
    let newCount = Array2D.length2 equal
    let suffix = Array2D.zeroCreate (oldCount + 1) (newCount + 1)

    for i in oldCount - 1 .. -1 .. 0 do
        for j in newCount - 1 .. -1 .. 0 do
            suffix[i, j] <-
                if equal[i, j] then
                    suffix[i + 1, j + 1] + 1
                else
                    max suffix[i + 1, j] suffix[i, j + 1]

    suffix

/// Longest-common-subsequence pairing of two sequences under the given equality,
/// returning matched index pairs in order.
let private lcsMatchIndexes (isEqual: int -> int -> bool) (oldCount: int) (newCount: int) =
    let equal = Array2D.init oldCount newCount isEqual
    let table = lcsSuffixLengths equal
    let pairs = ResizeArray()
    let mutable i = 0
    let mutable j = 0

    while i < oldCount && j < newCount do
        if equal[i, j] then
            pairs.Add(i, j)
            i <- i + 1
            j <- j + 1
        elif table[i + 1, j] >= table[i, j + 1] then
            i <- i + 1
        else
            j <- j + 1

    List.ofSeq pairs

/// Every longest-common-subsequence pairing of two sequences under the given equality, as matched
/// index pairs in order. Stops after limit + 1 pairings.
let private longestPairings (limit: int) (isEqual: int -> int -> bool) (oldCount: int) (newCount: int) =
    let equal = Array2D.init oldCount newCount isEqual
    let suffix = lcsSuffixLengths equal
    let pairings = ResizeArray<(int * int) list>()

    // Each pairing is found once: by its first pair from (i, j) on, then the rest after that pair.
    let rec extend i j (reversedPairs: (int * int) list) =
        if pairings.Count <= limit then
            let remaining = suffix[i, j]

            if remaining = 0 then
                pairings.Add(List.rev reversedPairs)
            else
                for p in i .. oldCount - 1 do
                    for q in j .. newCount - 1 do
                        if equal[p, q] && suffix[p + 1, q + 1] = remaining - 1 then
                            extend (p + 1) (q + 1) ((p, q) :: reversedPairs)

    extend 0 0 []
    List.ofSeq pairings

/// Full structural digest of an occurrence (sans body): position, shape, captures, and binding name.
/// Occurrences equal under this key are perfectly matched.
let private occurrenceStructuralKey (occ: LambdaOccurrence) =
    occ.Id.ParentChain, occ.CurriedArity, occ.ParameterTypes, occ.ReturnTypeIdentity, occ.Captures, occ.BindingName

/// Shape-only digest of an occurrence: the structural digest without the capture set and
/// binding name. Occurrences equal under this key but not under the structural key form a
/// matched pair whose capture sets are incompatible or whose binding was renamed.
let private occurrenceShapeKey (occ: LambdaOccurrence) =
    occ.Id.ParentChain, occ.CurriedArity, occ.ParameterTypes, occ.ReturnTypeIdentity

/// Classifies the difference between the capture sets of a matched occurrence pair.
/// Pairing strategy: same-name/different-type pairs become TypeChanged, then
/// same-type/different-name pairs become Renamed, and the leftovers are reported as
/// plain additions/removals (the cross-occurrence scope post-pass may upgrade those).
let private diffCaptureSets (baseline: CaptureIdentity list) (updated: CaptureIdentity list) =
    let baselineSet = Set.ofList baseline
    let updatedSet = Set.ofList updated
    let removed = Set.difference baselineSet updatedSet |> Set.toList
    let added = Set.difference updatedSet baselineSet |> Set.toList

    if List.isEmpty removed && List.isEmpty added then
        []
    else
        let changes = ResizeArray()
        let mutable remainingAdded = added
        let mutable unpaired = []

        let takeAdded predicate =
            match remainingAdded |> List.tryFind predicate with
            | Some candidate ->
                remainingAdded <- remainingAdded |> List.filter (fun a -> a <> candidate)
                Some candidate
            | None -> None

        for removedCapture in removed do
            match takeAdded (fun a -> a.LogicalName = removedCapture.LogicalName) with
            | Some addedCapture ->
                changes.Add(CaptureSetChange.TypeChanged(removedCapture.LogicalName, removedCapture.Type, addedCapture.Type))
            | None -> unpaired <- removedCapture :: unpaired

        for removedCapture in List.rev unpaired do
            match takeAdded (fun a -> a.Type = removedCapture.Type) with
            | Some addedCapture ->
                changes.Add(CaptureSetChange.Renamed(removedCapture.LogicalName, addedCapture.LogicalName, removedCapture.Type))
            | None -> changes.Add(CaptureSetChange.CaptureRemoved removedCapture)

        for addedCapture in remainingAdded do
            changes.Add(CaptureSetChange.CaptureAdded addedCapture)

        List.ofSeq changes

/// Upgrades matching CaptureAdded/CaptureRemoved entries observed on DIFFERENT occurrence
/// pairs of the same member to ScopeChanged: the value did not stop being captured, it
/// moved between lambda scopes (C# parity: ChangingCapturedVariableScope).
let private classifyCaptureScopeMoves (edits: LambdaEdit list) =
    let capturesOf selector =
        edits
        |> List.collect (function
            | LambdaEdit.CaptureSetChanged(_, _, changes) -> changes |> List.choose selector
            | _ -> [])
        |> Set.ofList

    let addedIdentities =
        capturesOf (function
            | CaptureSetChange.CaptureAdded c -> Some c
            | _ -> None)

    let removedIdentities =
        capturesOf (function
            | CaptureSetChange.CaptureRemoved c -> Some c
            | _ -> None)

    let moved = Set.intersect addedIdentities removedIdentities

    if Set.isEmpty moved then
        edits
    else
        edits
        |> List.map (function
            | LambdaEdit.CaptureSetChanged(baseline, updated, changes) ->
                let upgraded =
                    changes
                    |> List.map (function
                        | CaptureSetChange.CaptureAdded c when Set.contains c moved -> CaptureSetChange.ScopeChanged(c.LogicalName, c.Type)
                        | CaptureSetChange.CaptureRemoved c when Set.contains c moved ->
                            CaptureSetChange.ScopeChanged(c.LogicalName, c.Type)
                        | other -> other)

                LambdaEdit.CaptureSetChanged(baseline, updated, upgraded)
            | other -> other)

/// The pairing of baseline and updated lambda occurrences, as (baselineIndex, updatedIndex)
/// pairs. Indexes absent from the pairs are removals (baseline side) or additions (updated side).
[<RequireQualifiedAccess>]
type LambdaOccurrenceAlignment =
    /// No other pairing fits, and no lambda that keeps its body pairs with another lambda.
    | Unique of pairs: (int * int) list
    /// Same-shape occurrences were inserted, removed or moved. Another pairing fits as well, the
    /// pairs give the closure of a lambda that keeps its body to another lambda, or the pairs give
    /// closures to a lambda without evidence that they still belong to it.
    | Ambiguous of pairs: (int * int) list

    member this.Pairs =
        match this with
        | Unique pairs
        | Ambiguous pairs -> pairs

/// Aligns the occurrences with one LCS pass per equality, each pass on the occurrences that the
/// passes before it left, taking the first fit in each pass.
let private firstFitPairsInPasses
    (passes: (LambdaOccurrence -> LambdaOccurrence -> bool) list)
    (olds: LambdaOccurrence[])
    (news: LambdaOccurrence[])
    =
    let rec align passes (leftoverOld: int[]) (leftoverNew: int[]) pairs =
        match passes with
        | [] -> pairs
        | sameOccurrence :: laterPasses ->
            let passPairs =
                lcsMatchIndexes (fun i j -> sameOccurrence olds[leftoverOld[i]] news[leftoverNew[j]]) leftoverOld.Length leftoverNew.Length
                |> List.map (fun (i, j) -> leftoverOld[i], leftoverNew[j])

            let matchedOld = HashSet(passPairs |> List.map fst)
            let matchedNew = HashSet(passPairs |> List.map snd)

            align
                laterPasses
                (leftoverOld |> Array.filter (matchedOld.Contains >> not))
                (leftoverNew |> Array.filter (matchedNew.Contains >> not))
                (pairs @ passPairs)

    align passes [| 0 .. olds.Length - 1 |] [| 0 .. news.Length - 1 |] []

/// The most pass pairings the alignment check walks; past it the check fails closed.
let private alignmentPairingLimit = 256

/// True when the passes give the expected pairs whichever longest pairing each pass takes.
/// False also when the passes allow more than alignmentPairingLimit pairings.
let private passesGiveOnly
    (expected: Set<int * int>)
    (passes: (LambdaOccurrence -> LambdaOccurrence -> bool) list)
    (olds: LambdaOccurrence[])
    (news: LambdaOccurrence[])
    =
    let mutable pairingCount = 0
    let mutable givesOnlyExpected = true

    let rec align passes (leftoverOld: int[]) (leftoverNew: int[]) pairs =
        if givesOnlyExpected then
            match passes with
            | [] -> givesOnlyExpected <- set pairs = expected
            | sameOccurrence :: laterPasses ->
                let pairings =
                    longestPairings
                        (alignmentPairingLimit - pairingCount)
                        (fun i j -> sameOccurrence olds[leftoverOld[i]] news[leftoverNew[j]])
                        leftoverOld.Length
                        leftoverNew.Length

                pairingCount <- pairingCount + pairings.Length

                if pairingCount > alignmentPairingLimit then
                    givesOnlyExpected <- false
                else
                    for pairing in pairings do
                        let passPairs = pairing |> List.map (fun (i, j) -> leftoverOld[i], leftoverNew[j])
                        let matchedOld = HashSet(passPairs |> List.map fst)
                        let matchedNew = HashSet(passPairs |> List.map snd)

                        align
                            laterPasses
                            (leftoverOld |> Array.filter (matchedOld.Contains >> not))
                            (leftoverNew |> Array.filter (matchedNew.Contains >> not))
                            (pairs @ passPairs)

    align passes [| 0 .. olds.Length - 1 |] [| 0 .. news.Length - 1 |] []
    givesOnlyExpected

let private sameStructure (baselineOcc: LambdaOccurrence) (updatedOcc: LambdaOccurrence) =
    occurrenceStructuralKey baselineOcc = occurrenceStructuralKey updatedOcc

let private sameShape (baselineOcc: LambdaOccurrence) (updatedOcc: LambdaOccurrence) =
    occurrenceShapeKey baselineOcc = occurrenceShapeKey updatedOcc

/// LCS index pairs of a baseline and an updated lambda occurrence sequence, as
/// (baselineIndex, updatedIndex). Pass 1 runs an LCS over the full structural digests (position,
/// shape, captures, binding name); pass 2 re-aligns the leftovers on the shape-only digest (sans
/// captures), pairing reordered survivors and capture-incompatible occurrences. Each pass takes
/// its first fit. The occurrence-keyed closure name allocator (ClosureNameAllocator) names the
/// closures from these pairs.
let firstFitLambdaOccurrenceIndexPairs (olds: LambdaOccurrence[]) (news: LambdaOccurrence[]) =
    firstFitPairsInPasses [ sameStructure; sameShape ] olds news

/// The occurrences whose structure and body no other occurrence of the sequence has.
let private soleWithTheirBodies (occurrences: LambdaOccurrence[]) =
    let sole = HashSet<LambdaOccurrence>(HashIdentity.Reference)

    for _, group in
        occurrences
        |> Array.groupBy (fun occurrence -> occurrenceStructuralKey occurrence, occurrence.BodyHash) do
        match group with
        | [| occurrence |] -> sole.Add occurrence |> ignore
        | _ -> ()

    sole

/// True when each occurrence keeps its place and structure and no body that one place alone has on
/// each side moves to another place. Then each pass pairs each place with itself and with no other.
let private keepPlaces (olds: LambdaOccurrence[]) (news: LambdaOccurrence[]) (soleOlds: HashSet<_>) (soleNews: HashSet<_>) =
    let soleBodyKey (occurrence: LambdaOccurrence) =
        occurrenceStructuralKey occurrence, occurrence.BodyHash

    olds.Length = news.Length
    && Array.forall2 sameStructure olds news
    && (let newPlaces = Dictionary(HashIdentity.Structural)

        news
        |> Array.iteri (fun place occurrence ->
            if soleNews.Contains occurrence then
                newPlaces[soleBodyKey occurrence] <- place)

        olds
        |> Array.indexed
        |> Array.forall (fun (oldPlace, occurrence) ->
            match soleOlds.Contains occurrence, newPlaces.TryGetValue(soleBodyKey occurrence) with
            | true, (true, newPlace) -> newPlace = oldPlace
            | _ -> true))

/// The first-fit pairs (firstFitLambdaOccurrenceIndexPairs), with whether the lambda-edit
/// classification (tryAlignLambdaOccurrences) can trust them. The binding names are those of all let
/// bindings of the baseline and the updated member.
///
/// The check runs the passes again after a first pass that pairs the unchanged occurrences: those
/// whose structure and body no other occurrence on either side has. The alignment is unique when
/// each longest pairing of each pass leads to the same pairs, and each pair that changes the binding
/// path of its lambda keeps code that no other lambda has. Such a pair must only wrap the lambda in
/// new bindings or unwrap it from bindings that are gone, or only rename the binding of the lambda,
/// whose uses stay at the same binding paths. A pair of a lambda at a binding path that two bindings
/// hold must keep the uses of its binding, and baseline lambdas there that nothing tells apart must
/// keep one code between them. The compile cannot run the check: it digests the tree before code
/// generation, where a body does not give its digest in the trees that the session keeps.
let alignLambdaOccurrenceIndexPairs
    (baselineBindingNames: Set<string>)
    (updatedBindingNames: Set<string>)
    (olds: LambdaOccurrence[])
    (news: LambdaOccurrence[])
    =
    let soleOlds = soleWithTheirBodies olds
    let soleNews = soleWithTheirBodies news

    let unchanged (baselineOcc: LambdaOccurrence) (updatedOcc: LambdaOccurrence) =
        baselineOcc.BodyHash = updatedOcc.BodyHash
        && soleOlds.Contains baselineOcc
        && soleNews.Contains updatedOcc
        && sameStructure baselineOcc updatedOcc

    let alignment =
        if keepPlaces olds news soleOlds soleNews then
            LambdaOccurrenceAlignment.Unique [ for place in 0 .. olds.Length - 1 -> place, place ]
        else

            let pairs = firstFitLambdaOccurrenceIndexPairs olds news

            if passesGiveOnly (set pairs) [ unchanged; sameStructure; sameShape ] olds news then
                LambdaOccurrenceAlignment.Unique pairs
            else
                LambdaOccurrenceAlignment.Ambiguous pairs

    // The edit only puts the lambda in bindings that are new to the member, or only takes it out of
    // bindings that are gone from it. A lambda that moves into, out of or between bindings that the
    // member keeps can have another receiver.
    let wrapsOrUnwraps (baselineOcc: LambdaOccurrence) (updatedOcc: LambdaOccurrence) =
        List.filter baselineBindingNames.Contains updatedOcc.BindingPath = baselineOcc.BindingPath
        || List.filter updatedBindingNames.Contains baselineOcc.BindingPath = updatedOcc.BindingPath

    // The edit only renames the binding of the lambda to a name that is new to the member. The uses
    // of the binding are not on its path, so they must stay at the same binding paths: a renamed
    // binding whose uses move can give the closures to another receiver.
    let renamesBinding (baselineOcc: LambdaOccurrence) (updatedOcc: LambdaOccurrence) =
        let enclosingBindings (occurrence: LambdaOccurrence) =
            List.truncate (occurrence.BindingPath.Length - 1) occurrence.BindingPath

        match baselineOcc.BindingName, updatedOcc.BindingName with
        | ValueSome baselineName, ValueSome updatedName ->
            not (updatedBindingNames.Contains baselineName)
            && not (baselineBindingNames.Contains updatedName)
            && enclosingBindings baselineOcc = enclosingBindings updatedOcc
            && baselineOcc.UsePaths = updatedOcc.UsePaths
        | _ -> false

    // A place, a local name or the same code does not show that the closures of a lambda belong to
    // the lambda of another binding path, such as the same local name under another outer binding.
    // A pair that is not trusted now would also give its closures to that lambda in later edits.
    let changesBindingPath (i, j) =
        olds[i].BindingPath <> news[j].BindingPath

    // The code of a lambda is its shape, captures and body, whatever its binding name.
    let code (occurrence: LambdaOccurrence) =
        occurrenceShapeKey occurrence, occurrence.Captures, occurrence.BodyHash

    // When two bindings hold lambdas at one binding path, such as a name bound twice in one scope,
    // the path does not tell their lambdas apart, but the uses of the bindings can. A pair of such a
    // lambda must keep the uses of its binding, or it can give the closures to another receiver.
    let keepsUses (i, j) =
        not (olds[i].SharesBindingPath || news[j].SharesBindingPath)
        || olds[i].UsePaths = news[j].UsePaths

    // Baseline lambdas at such a path that their uses do not tell apart either, and that have the
    // same code, have closures that run that code whichever lambda they belong to. An edit that gives
    // them different code would have to know which closure belongs to which lambda.
    let twinsKeepOneCode (pairs: (int * int) list) =
        let partners = dict pairs

        olds
        |> Array.indexed
        |> Array.filter (fun (_, occurrence) -> occurrence.SharesBindingPath)
        |> Array.groupBy (fun (_, occurrence) ->
            occurrenceStructuralKey occurrence, occurrence.BindingPath, occurrence.UsePaths, occurrence.BodyHash)
        |> Array.forall (fun (_, twins) ->
            let partnerCodes =
                twins
                |> Array.map (fun (i, _) ->
                    match partners.TryGetValue i with
                    | true, j -> ValueSome(code news[j])
                    | false, _ -> ValueNone)
                |> Array.distinct

            partnerCodes.Length <= 1)

    match alignment with
    | LambdaOccurrenceAlignment.Unique pairs ->
        let codeCounts =
            lazy (olds |> Array.countBy code |> dict, news |> Array.countBy code |> dict)

        let trusted (i, j) =
            keepsUses (i, j)
            && (not (changesBindingPath (i, j))
                || (let baselineCodes, updatedCodes = codeCounts.Value

                    code olds[i] = code news[j]
                    && baselineCodes[code olds[i]] = 1
                    && updatedCodes[code news[j]] = 1
                    && (wrapsOrUnwraps olds[i] news[j] || renamesBinding olds[i] news[j])))

        if List.forall trusted pairs && twinsKeepOneCode pairs then
            alignment
        else
            LambdaOccurrenceAlignment.Ambiguous pairs
    | LambdaOccurrenceAlignment.Ambiguous _ -> alignment

/// The lambda edits that a pairing of the occurrences describes.
let private lambdaEditsOfPairs (olds: LambdaOccurrence[]) (news: LambdaOccurrence[]) (allPairs: (int * int) list) =
    let pairedOld = HashSet(allPairs |> List.map fst)
    let pairedNew = HashSet(allPairs |> List.map snd)

    let pairEdits =
        allPairs
        |> List.choose (fun (i, j) ->
            let baselineOcc = olds[i]
            let updatedOcc = news[j]

            match diffCaptureSets baselineOcc.Captures updatedOcc.Captures with
            | [] when baselineOcc.BodyHash = updatedOcc.BodyHash -> None
            | [] -> Some(LambdaEdit.BodyEdited(baselineOcc, updatedOcc))
            | changes -> Some(LambdaEdit.CaptureSetChanged(baselineOcc, updatedOcc, changes)))

    let removedEdits =
        [
            for i in 0 .. olds.Length - 1 do
                if not (pairedOld.Contains i) then
                    yield LambdaEdit.Removed olds[i]
        ]

    let addedEdits =
        [
            for j in 0 .. news.Length - 1 do
                if not (pairedNew.Contains j) then
                    yield LambdaEdit.Added news[j]
        ]

    let ordinalOf =
        function
        | LambdaEdit.BodyEdited(_, updatedOcc)
        | LambdaEdit.CaptureSetChanged(_, updatedOcc, _)
        | LambdaEdit.Added updatedOcc -> updatedOcc.Id.Ordinal
        | LambdaEdit.Removed baselineOcc -> baselineOcc.Id.Ordinal

    pairEdits @ removedEdits @ addedEdits
    |> classifyCaptureScopeMoves
    |> List.sortBy ordinalOf

/// Aligns the baseline and updated occurrence sequences of a matched member.
///
/// Pass 1 runs an LCS over the full structural digests (position, shape, captures, binding name):
/// pairs matched here are compatible and become BodyEdited when their bodies differ.
/// Pass 2 re-aligns the leftovers on the shape-only digest: pairs matched here either
/// survived a reordering (capture sets still equal → BodyEdited) or have incompatible
/// capture sets (→ CaptureSetChanged). Anything still unmatched is Added/Removed.
///
/// Occurrences with the same digests differ only in their bodies, so a lambda of that shape
/// inserted, removed or moved beside them leaves more than one pairing. Only lambdas that keep
/// their bodies can decide it, because a body edit is allowed. ValueNone when the alignment is
/// ambiguous, or when it pairs a lambda that keeps its body with another one.
let private tryAlignLambdaOccurrences
    (baselineBindingNames: Set<string>)
    (baseline: LambdaOccurrence list)
    (updatedBindingNames: Set<string>)
    (updated: LambdaOccurrence list)
    =
    let olds = Array.ofList baseline
    let news = Array.ofList updated

    match alignLambdaOccurrenceIndexPairs baselineBindingNames updatedBindingNames olds news with
    | LambdaOccurrenceAlignment.Unique pairs -> ValueSome(lambdaEditsOfPairs olds news pairs)
    | LambdaOccurrenceAlignment.Ambiguous _ -> ValueNone

/// Properties needed to check if a method addition is allowed.
/// Following Roslyn patterns for Edit and Continue restrictions.
type private MethodAdditionInfo =
    {
        IsMethod: bool // True if this is a method (vs module value/field)
        IsDispatchSlot: bool // Virtual or abstract
        IsOverrideOrExplicitImpl: bool // Override or explicit interface impl
        IsExplicitInterfaceImplementation: bool // Explicit interface implementation
        IsConstructor: bool // .ctor or .cctor
        IsOperator: bool // User-defined operator
        IsInInterface: bool // Member of an interface type
        IsField: bool // Field (not a method)
        IsModuleBinding: bool
    } // Bound at module scope (lowers to static members of the module type)

    static member Default =
        {
            IsMethod = false
            IsDispatchSlot = false
            IsOverrideOrExplicitImpl = false
            IsExplicitInterfaceImplementation = false
            IsConstructor = false
            IsOperator = false
            IsInInterface = false
            IsField = false
            IsModuleBinding = false
        }

type private BindingSnapshot =
    {
        Symbol: SymbolId
        InlineInfo: ValInline
        SignatureText: string
        ConstraintsText: string
        MetadataIdentity: string
        ParameterMetadataIdentity: string
        BodyIdentity: string
        BodyHash: int
        LambdaShapeDigest: string
        StateMachineShapeDigest: string
        /// False when the body cannot suspend, so no run can wait at a resume point of it.
        MayHaveResumePoint: bool
        QueryShapeDigest: string
        // Structured lambda occurrence sequence (or the reason extraction was not possible,
        // in which case lambda classification falls back to LambdaShapeDigest).
        LambdaOccurrenceData: LambdaOccurrenceExtraction
        IsSynthesized: bool
        /// True when a module-level value is initialized into a static field during module
        /// initialization. Its initializer cannot be reapplied as an ordinary method update.
        IsOneTimeInitializer: bool
        ContainingEntity: string option
        /// True when editing this member touches generic IL: the compiled method has its own
        /// generic parameters (MVAR) or is declared in a generic type (VAR). Mirrors Roslyn's
        /// InGenericContext: such updates require the GenericUpdateMethod runtime capability,
        /// and such additions additionally require GenericAddMethodToExistingType /
        /// GenericAddFieldToExistingType.
        InGenericContext: bool
        /// Structured digest of the member's custom attributes (type, arguments, named
        /// arguments, targets). A digest change on a matched binding is an attribute edit:
        /// gated on the ChangeCustomAttributes runtime capability (Roslyn parity), emitted
        /// as a member update when the attribute rows are MethodDef-parented.
        AttributesDigest: string
        /// Source names of the compiled IL parameters (curried/tupled groups flattened, the
        /// implicit 'this' argument excluded). A name change on a matched binding is a
        /// parameter RENAME: gated on the UpdateParameters runtime capability (Roslyn
        /// parity), emitted as a member update whose Param rows carry the new names.
        ParameterNames: string option list
        AdditionInfo: MethodAdditionInfo
    }

/// Structured digest of a single entity field: staticness drives the runtime
/// capability required to add it; the digest captures mutability and formal type.
type private EntityFieldDigest = { IsStatic: bool; Digest: string }

type private EntitySnapshot =
    {
        Symbol: SymbolId
        RepresentationHash: int
        RepresentationText: string
        /// Representation digest with the field segment removed. When this matches between
        /// baseline and update and the baseline fields are preserved verbatim, the only
        /// representation change is added fields (the capability-gated field-addition edit).
        NonFieldRepresentationText: string
        /// Field digests keyed by logical name (class-like representations only).
        Fields: Map<string, EntityFieldDigest>
        /// True only for TFSharpClass representations: the CLR can append fields to classes
        /// (AddInstanceFieldToExistingType); struct/record/union layouts stay immutable.
        IsFSharpClass: bool
        /// True when the entity compiles to a generic IL type (non-erased typars). Field
        /// additions then also require GenericAddFieldToExistingType (Roslyn parity:
        /// GetRequiredAddFieldCapabilities ORs it in when InGenericContext).
        IsGeneric: bool
        /// IL-compiled full name, used to address the entity against baseline TypeDef tokens
        /// when a field addition is emitted as a TypeDefinition edit.
        CompiledFullName: string option
        /// True for representations the delta writer can emit as a NEW TypeDef (classes,
        /// records, unions, structs, enums, interfaces, delegates, modules; measure
        /// types classify as classes — their TypeDef carries MeasureAttribute and their
        /// uses erase). Type abbreviations and exotic representations stay rude when
        /// added.
        SupportsAddition: bool
        /// True when the entity is an F# module (lowered to a sealed abstract static
        /// class). Modules share their logical name space with types (`module X` +
        /// `type X` is legal; the module compiles with a ModuleSuffix), so the entity
        /// map key carries a module marker to keep the two snapshots distinct.
        IsModule: bool
        IsSynthesized: bool
    }

let private hasLoweredShapeDigestSegmentValues (segmentName: string) (digest: string) =
    let marker = segmentName + "=["
    let startIndex = digest.IndexOf(marker, StringComparison.Ordinal)

    if startIndex < 0 then
        false
    else
        let valueStart = startIndex + marker.Length
        let valueEnd = digest.IndexOf("]", valueStart, StringComparison.Ordinal)

        if valueEnd < valueStart then
            false
        else
            valueEnd > valueStart

let private tryClassifySynthesizedLoweredShapeChurn (snapshot: BindingSnapshot) =
    if not snapshot.IsSynthesized then
        None
    else
        let logicalName = snapshot.Symbol.LogicalName

        let hasQueryStructuralEvidence =
            hasLoweredShapeDigestSegmentValues "struct" snapshot.QueryShapeDigest

        let hasQueryEvidence = hasQueryStructuralEvidence

        let hasStateMachineStructuralEvidence =
            hasLoweredShapeDigestSegmentValues "resumable" snapshot.StateMachineShapeDigest

        let hasStateMachineEvidence =
            hasStateMachineStructuralEvidence
            || logicalName.Equals("MoveNext", StringComparison.Ordinal)

        let hasLambdaEvidence = not (String.IsNullOrEmpty snapshot.LambdaShapeDigest)

        if hasQueryEvidence then
            Some RudeEditKind.QueryExpressionShapeChange
        elif hasStateMachineEvidence then
            Some RudeEditKind.StateMachineShapeChange
        elif hasLambdaEvidence then
            Some RudeEditKind.LambdaShapeChange
        else
            // Fail closed when a synthesized declaration changes and we cannot confidently
            // classify it into a known lowered-shape bucket.
            Some RudeEditKind.SynthesizedDeclarationChange

let private symbolId
    path
    logicalName
    stamp
    kind
    memberKind
    isSynthesized
    compiledName
    totalArgCount
    genericArity
    parameterTypeIdentities
    returnTypeIdentity
    =
    {
        Path = path
        LogicalName = logicalName
        Stamp = stamp
        Kind = kind
        MemberKind = memberKind
        IsSynthesized = isSynthesized
        CompiledName = compiledName
        TotalArgCount = totalArgCount
        GenericArity = genericArity
        ParameterTypeIdentities = parameterTypeIdentities
        ReturnTypeIdentity = returnTypeIdentity
    }

let private bindingIdentityKey (symbol: SymbolId) (signatureText: string) (containingEntity: string option) =
    let entityKey = containingEntity |> Option.defaultValue ""
    $"{symbol.QualifiedName}|{signatureText}|{entityKey}"

let private bindingKey (snapshot: BindingSnapshot) =
    bindingIdentityKey snapshot.Symbol snapshot.SignatureText snapshot.ContainingEntity

let private entityKey (snapshot: EntitySnapshot) =
    // `module X` and `type X` can coexist (the module compiles with a ModuleSuffix);
    // the marker keeps their snapshots from colliding in the entity map.
    if snapshot.IsModule then
        snapshot.Symbol.QualifiedName + "|module"
    else
        snapshot.Symbol.QualifiedName

/// Snapshot for an F# MODULE entity. A module lowers to a sealed abstract static class;
/// its representation never changes shape on its own (members are diffed as module
/// bindings, nested types as their own entities), so the digest is a fixed marker — the
/// snapshot exists so an ADDED module classifies as a NewTypeDefinition insert instead of
/// failing closed at emission against the missing module TypeDef.
let private snapshotModuleEntity denv (moduleEntity: ModuleOrNamespace) path : EntitySnapshot =
    let reprText =
        identityNode
            "module"
            [
                string (moduleEntity.Accessibility.AsILTypeDefAccess())
                attribsDigest denv moduleEntity.Attribs
            ]

    let compiledFullName =
        try
            Some moduleEntity.CompiledRepresentationForNamedType.FullName
        with RecoverableException _ ->
            None

    {
        Symbol = symbolId path moduleEntity.LogicalName moduleEntity.Stamp SymbolKind.Entity None false None None None None None
        RepresentationHash = stableHash reprText
        RepresentationText = reprText
        NonFieldRepresentationText = reprText
        Fields = Map.empty
        IsFSharpClass = false
        IsGeneric = false
        CompiledFullName = compiledFullName
        SupportsAddition = true
        IsModule = true
        IsSynthesized = false
    }

/// Gets the emitted receiver name when an extension method lacks a signature argument name.
let private tryExtensionReceiverName (var: Val) expr =
    match var.MemberInfo with
    | Some memberInfo when var.IsExtensionMember && memberInfo.MemberFlags.IsInstance ->
        // IlxGen.GenParams falls back to the implementation binder for unnamed signature arguments.
        let rec receiverName expr =
            match stripDebugPoints expr with
            | Expr.TyLambda(_, _, body, _, _)
            | Expr.TyChoose(_, body, _) -> receiverName body
            | Expr.Lambda(_, _, _, receiver :: _, _, _, _) -> Some receiver.LogicalName
            | _ -> None

        receiverName expr
    | _ -> None

/// A step of the module initializer, in declaration order.
[<RequireQualifiedAccess; NoComparison; NoEquality>]
type private StartupStep =
    | Action of path: string list * expr: Expr
    | Initializer of BindingSnapshot

/// A declaration of an implementation file, with the path of its enclosing modules.
[<RequireQualifiedAccess; NoComparison; NoEquality>]
type private ModuleDeclaration =
    | Binding of path: string list * binding: Binding
    | Tycon of path: string list * tycon: Tycon
    | Module of path: string list * moduleEntity: ModuleOrNamespace
    | Action of path: string list * expr: Expr

let rec private iterModuleDeclarations (visit: ModuleDeclaration -> unit) (path: string list) contents =
    match contents with
    | ModuleOrNamespaceContents.TMDefs definitions -> definitions |> List.iter (iterModuleDeclarations visit path)
    | ModuleOrNamespaceContents.TMDefLet(binding, _) -> visit (ModuleDeclaration.Binding(path, binding))
    | ModuleOrNamespaceContents.TMDefRec(_, _, tycons, bindings, _) ->
        for tycon in tycons do
            visit (ModuleDeclaration.Tycon(path, tycon))

        for binding in bindings do
            match binding with
            | ModuleOrNamespaceBinding.Binding binding -> visit (ModuleDeclaration.Binding(path, binding))
            | ModuleOrNamespaceBinding.Module(moduleEntity, nested) ->
                visit (ModuleDeclaration.Module(path, moduleEntity))
                iterModuleDeclarations visit (path @ [ moduleEntity.LogicalName ]) nested
    | ModuleOrNamespaceContents.TMDefDo(expr, _) -> visit (ModuleDeclaration.Action(path, expr))
    | ModuleOrNamespaceContents.TMDefOpens _ -> ()

/// Visits the declarations of an implementation file in declaration order.
let private iterImplFileDeclarations visit (CheckedImplFile(qualifiedNameOfFile = qual; contents = contents)) =
    iterModuleDeclarations visit [ qual.Text ] contents

/// The symbol of a binding, with the compiled-form facts that its other identities reuse.
[<NoComparison; NoEquality>]
type private BindingSymbolInfo =
    {
        Symbol: SymbolId
        MethodTypeInfo: (Map<Stamp, int> * int * int) option
        /// Method typar to IL ordinal map, so resumable-code and trait type instantiations
        /// encode through the injective runtime identity rather than the non-injective debug
        /// ToString() (see renderTypeForShapeDigest, FSHRDL013 fix).
        TyparOrdinals: Map<Stamp, int>
        IsInstanceMember: bool
    }

/// Computes the symbol of a binding without walking its body.
let private bindingSymbolInfo g path (var: Val) =
    let methodTypeInfo = tryGetMethodTyparOrdinalsAndGenericArity g var

    let typarOrdinals =
        methodTypeInfo
        |> Option.map (fun (ordinals, _, _) -> ordinals)
        |> Option.defaultValue Map.empty

    let vref = mkLocalValRef var

    let compiledName =
        try
            Some(vref.CompiledName None)
        with RecoverableException _ ->
            None

    let isInstanceMember = ValRefIsCompiledAsInstanceMember g vref

    let totalArgCount =
        var.ValReprInfo
        |> Option.map (fun info ->
            // ValReprInfo.TotalArgCount includes the implicit 'this' argument for instance members.
            // MethodDefinitionKey.ParameterTypes only includes emitted IL parameters, so subtract it.
            if isInstanceMember then
                max 0 (info.TotalArgCount - 1)
            else
                info.TotalArgCount)

    let genericArity = methodTypeInfo |> Option.map (fun (_, arity, _) -> arity)

    {
        Symbol =
            symbolId
                path
                var.LogicalName
                var.Stamp
                SymbolKind.Value
                (memberKindOfVal var)
                var.IsCompilerGenerated
                compiledName
                totalArgCount
                genericArity
                (tryGetParameterTypeIdentities g typarOrdinals var)
                (tryGetReturnTypeIdentity g typarOrdinals var)
        MethodTypeInfo = methodTypeInfo
        TyparOrdinals = typarOrdinals
        IsInstanceMember = isInstanceMember
    }

let private tryGetContainingEntityFullName (var: Val) =
    match var.MemberInfo with
    | Some memberInfo ->
        try
            let tyconRef =
                if var.IsExtensionMember then
                    (mkLocalValRef var).DeclaringEntity
                else
                    memberInfo.ApparentEnclosingEntity

            let ilTypeRef = tyconRef.CompiledRepresentationForNamedType
            Some(ilTypeRef.FullName)
        with RecoverableException _ ->
            None
    | None -> None

let private snapshotBinding g denv path (TBind(var, expr, _)) =
    let signature = tyToString denv var.Type
    let constraints = typarConstraintsDigest denv var.Typars
    let bodyIdentity = exprIdentity denv expr
    let bodyHash = exprDigest denv expr
    let symbolInfo = bindingSymbolInfo g path var
    let symbol = symbolInfo.Symbol
    let isInstanceMember = symbolInfo.IsInstanceMember

    let lambdaShapeDigest, stateMachineShapeDigest, queryShapeDigest, mayHaveResumePoint =
        collectLoweredShapeInfo g symbolInfo.TyparOrdinals denv expr

    let containingEntity = tryGetContainingEntityFullName var

    // Source names of the emitted IL parameters: curried/tupled argument groups flatten in
    // order; the implicit 'this' group of instance members (the first curried group) is
    // not a Param row and is excluded — renaming the self identifier is not a parameter
    // rename.
    let parameterNames =
        match var.ValReprInfo with
        | Some(ValReprInfo(_, curriedArgInfos, _)) ->
            let argGroups =
                if isInstanceMember then
                    match curriedArgInfos with
                    | _ :: rest -> rest
                    | [] -> []
                else
                    curriedArgInfos

            argGroups
            |> List.collect (List.map (fun (argInfo: ArgReprInfo) -> argInfo.Name |> Option.map (fun ident -> ident.idText)))
        | None -> []

    let parameterNames =
        match parameterNames, tryExtensionReceiverName var expr with
        | None :: rest, Some receiverName -> Some receiverName :: rest
        | _ -> parameterNames

    let parameterMetadataIdentity =
        let argMetadata (argInfo: ArgReprInfo) =
            argInfo.Attribs.AsList()
            |> List.map (attribIdentity denv)
            |> identityNode "argument-attributes"

        match var.ValReprInfo with
        | Some(ValReprInfo(_, curriedArgInfos, resultInfo)) ->
            let argGroups =
                if isInstanceMember then
                    match curriedArgInfos with
                    | _ :: rest -> rest
                    | [] -> []
                else
                    curriedArgInfos

            identityNode
                "parameter-metadata"
                [
                    argGroups
                    |> List.collect id
                    |> List.map argMetadata
                    |> identityNode "parameters"
                    argMetadata resultInfo
                ]
        | None -> "none"

    // Roslyn InGenericContext parity: the member itself is generic, or it is declared in
    // a generic type. When the compiled-form split is unavailable, fall back to the
    // declared typars (conservative: erased-only typars do not count).
    let inGenericContext =
        match symbolInfo.MethodTypeInfo with
        | Some(_, methodArity, enclosingArity) -> methodArity > 0 || enclosingArity > 0
        | None -> var.Typars |> List.exists (fun typar -> not typar.IsErased)

    // Structured lambda occurrence sequence for the member body. Members with
    // constructs the model does not cover stay on the legacy whole-body digest path.
    let lambdaOccurrenceData =
        extractLambdaOccurrences g denv symbolInfo.TyparOrdinals symbol var.ValReprInfo expr

    // Determine addition info for hot reload restrictions
    let additionInfo =
        let isMethod = symbol.MemberKind.IsSome

        let isDispatchSlot =
            match var.MemberInfo with
            | Some memberInfo -> memberInfo.MemberFlags.IsDispatchSlot
            | None -> false

        let isOverrideOrExplicitImpl =
            match var.MemberInfo with
            | Some memberInfo -> memberInfo.MemberFlags.IsOverrideOrExplicitImpl
            | None -> false

        let isExplicitInterfaceImplementation =
            try
                ValRefIsExplicitImpl g (mkLocalValRef var)
            with RecoverableException _ ->
                false

        let isConstructor = var.IsConstructor || var.IsClassConstructor
        // Operators have logical names starting with "op_"
        let isOperator = var.LogicalName.StartsWith("op_", StringComparison.Ordinal)

        let isInInterface =
            match var.MemberInfo with
            | Some memberInfo ->
                try
                    memberInfo.ApparentEnclosingEntity.IsFSharpInterfaceTycon
                with RecoverableException _ ->
                    false
            | None -> false
        // A field is a module-level mutable value or a non-method member
        let isField = not isMethod && var.IsMutable

        {
            IsMethod = isMethod
            IsDispatchSlot = isDispatchSlot
            IsOverrideOrExplicitImpl = isOverrideOrExplicitImpl
            IsExplicitInterfaceImplementation = isExplicitInterfaceImplementation
            IsConstructor = isConstructor
            IsOperator = isOperator
            IsInInterface = isInInterface
            IsField = isField
            IsModuleBinding = var.IsModuleBinding
        }

    {
        Symbol = symbol
        InlineInfo = var.InlineInfo
        SignatureText = signature
        ConstraintsText = constraints
        MetadataIdentity = bindingMetadataIdentity denv var
        ParameterMetadataIdentity = parameterMetadataIdentity
        BodyIdentity = bodyIdentity
        BodyHash = bodyHash
        LambdaShapeDigest = lambdaShapeDigest
        StateMachineShapeDigest = stateMachineShapeDigest
        MayHaveResumePoint = mayHaveResumePoint
        QueryShapeDigest = queryShapeDigest
        LambdaOccurrenceData = lambdaOccurrenceData
        IsSynthesized = var.IsCompilerGenerated
        // IlxGen stores a value with no type parameters and no arguments in a static field, which the
        // module initializer sets once. That includes a function-typed value such as
        // 'let f = List.map id'. A type function such as 'let empty<'T> = []' is a generic method.
        IsOneTimeInitializer = IsCompiledAsStaticProperty g var || var.IsClassConstructor
        ContainingEntity = containingEntity
        InGenericContext = inGenericContext
        AttributesDigest = attribsDigest denv var.Attribs
        ParameterNames = parameterNames
        AdditionInfo = additionInfo
    }
    : BindingSnapshot

let private snapshotTycon g denv path (tycon: Tycon) =
    // The field segment of class-like representations is kept separate so a pure field
    // addition (non-field digest unchanged, baseline fields preserved) can be classified
    // against the runtime field-addition capabilities instead of as a layout change.
    let mutable fields: Map<string, EntityFieldDigest> = Map.empty
    let mutable isFSharpClass = false
    let fieldSegment = StringBuilder()

    let typarOrdinals =
        tycon.Typars
        |> List.filter (fun typar -> not typar.IsErased)
        |> List.mapi (fun ordinal typar -> typar.Stamp, ordinal)
        |> Map.ofList

    let renderEntityType ty =
        renderTypeForShapeDigest g typarOrdinals denv ty + nullableAnnotations ty

    let nonFieldText =
        let sb = StringBuilder()
        sb.Append("kind:").Append(tycon.TypeOrMeasureKind.ToString()) |> ignore

        sb.Append("|access:").Append(tycon.Accessibility.AsILTypeDefAccess().ToString())
        |> ignore

        sb.Append("|repr-access:").Append(tycon.TypeReprAccessibility.AsILTypeDefAccess().ToString())
        |> ignore

        sb.Append("|constraints:").Append(typarConstraintsDigest denv tycon.Typars)
        |> ignore

        // A type with no members records its type parameter names nowhere else.
        // Abbreviations emit no type definition.
        if not tycon.IsTypeAbbrev then
            sb.Append("|type-parameters:").Append(typarMetadataIdentity denv tycon.Typars)
            |> ignore

        sb.Append("|attributes:").Append(attribsDigest denv tycon.Attribs) |> ignore

        // Abstract slots have no body binding, so the entity owns their complete metadata identity.
        tycon.MembersOfFSharpTyconSorted
        |> List.filter (fun memberRef -> memberRef.IsDispatchSlot)
        |> List.map (fun memberRef ->
            identityNode
                "slot"
                [
                    memberRef.CompiledName None
                    tyToString denv memberRef.Type
                    typarConstraintsDigest denv memberRef.Typars
                    bindingMetadataIdentity denv memberRef.Deref
                    attribsDigest denv memberRef.Attribs
                    slotParameterMetadataIdentity denv memberRef.Deref
                ])
        |> List.sort
        |> identityNode "slots"
        |> fun slots -> sb.Append("|slots:").Append(slots) |> ignore

        match tycon.TypeReprInfo with
        | TFSharpTyconRepr data ->
            sb.Append("|fs-kind:").Append(data.fsobjmodel_kind.ToString()) |> ignore

            match data.fsobjmodel_kind with
            | FSharpTyconKind.TFSharpUnion ->
                data.fsobjmodel_cases.UnionCasesAsList
                |> List.iter (fun case ->
                    sb.Append("|case:") |> ignore

                    sb
                        .Append(case.LogicalName)
                        .Append("[access=")
                        .Append(case.Accessibility.AsILMemberAccess().ToString())
                        .Append(",attributes=")
                        .Append(attribsDigest denv case.Attribs)
                        .Append("]")
                    |> ignore

                    case.FieldTable.FieldsByIndex
                    |> Array.iter (fun field ->
                        sb.Append(":") |> ignore
                        sb.Append(field.LogicalName) |> ignore

                        sb
                            .Append("[access=")
                            .Append(field.Accessibility.AsILMemberAccess().ToString())
                            .Append(",static=")
                            .Append(field.IsStatic)
                            .Append(",mutable=")
                            .Append(field.IsMutable)
                            .Append(",volatile=")
                            .Append(field.IsVolatile)
                            .Append(",attributes=")
                            .Append(attribsDigest denv field.FieldAttribs)
                            .Append(",property-attributes=")
                            .Append(attribsDigest denv field.PropertyAttribs)
                            .Append("]=")
                        |> ignore

                        sb.Append(renderEntityType field.FormalType) |> ignore))
            | FSharpTyconKind.TFSharpRecord
            | FSharpTyconKind.TFSharpStruct
            | FSharpTyconKind.TFSharpClass
            | FSharpTyconKind.TFSharpInterface
            | FSharpTyconKind.TFSharpEnum ->
                isFSharpClass <-
                    match data.fsobjmodel_kind with
                    | FSharpTyconKind.TFSharpClass -> true
                    | _ -> false

                data.fsobjmodel_rfields.FieldsByIndex
                |> Array.iter (fun field ->
                    fieldSegment.Append("|field:") |> ignore

                    fieldSegment
                        .Append(field.LogicalName)
                        .Append("[access=")
                        .Append(field.Accessibility.AsILMemberAccess().ToString())
                        .Append(",static=")
                        .Append(field.IsStatic)
                        .Append(",mutable=")
                        .Append(field.IsMutable)
                        .Append(",volatile=")
                        .Append(field.IsVolatile)
                        .Append(",attributes=")
                        .Append(attribsDigest denv field.FieldAttribs)
                        .Append(",property-attributes=")
                        .Append(attribsDigest denv field.PropertyAttribs)
                        .Append("]=")
                    |> ignore

                    fieldSegment.Append(renderEntityType field.FormalType) |> ignore

                    let literalText =
                        field.LiteralValue
                        |> Option.map (fun value -> $"[literal:{constDigest value}]")
                        |> Option.defaultValue ""

                    fieldSegment.Append(literalText) |> ignore

                    let digest =
                        identityNode
                            "field"
                            [
                                string (field.Accessibility.AsILMemberAccess())
                                string field.IsStatic
                                string field.IsMutable
                                string field.IsVolatile
                                attribsDigest denv field.FieldAttribs
                                attribsDigest denv field.PropertyAttribs
                                renderEntityType field.FormalType
                                literalText
                            ]

                    fields <-
                        fields.Add(
                            field.LogicalName,
                            {
                                IsStatic = field.IsStatic
                                Digest = digest
                            }
                        ))
            | FSharpTyconKind.TFSharpDelegate slotSig ->
                sb.Append("|delegate:") |> ignore
                sb.Append(slotSignatureIdentity denv slotSig) |> ignore
        | TILObjectRepr(TILObjectReprData(_, _, definition)) ->
            sb.Append("|til:") |> ignore
            sb.Append(definition.Name) |> ignore
        | TAsmRepr ilTy ->
            sb.Append("|asm:") |> ignore
            sb.Append(ilTy.ToString()) |> ignore
        | TMeasureableRepr ty ->
            sb.Append("|measure:") |> ignore
            sb.Append(tyToString denv ty) |> ignore
#if !NO_TYPEPROVIDERS
        | TProvidedTypeRepr info ->
            sb.Append("|provided:") |> ignore
            sb.Append(string info.IsErased) |> ignore
        | TProvidedNamespaceRepr _ -> sb.Append("|provided-namespace") |> ignore
#endif
        | TNoRepr ->
            match tycon.ExceptionInfo with
            | TExnFresh fields ->
                fields.FieldsByIndex
                |> Seq.map (fun field ->
                    identityNode
                        "exception-field"
                        [
                            field.LogicalName
                            renderEntityType field.FormalType
                            attribsDigest denv field.FieldAttribs
                            attribsDigest denv field.PropertyAttribs
                        ])
                |> identityNode "exception"
                |> fun representation -> sb.Append(representation) |> ignore
            | TExnAbbrevRepr target -> sb.Append("|exception-alias:").Append(compiledTyconName target) |> ignore
            | TExnAsmRepr target -> sb.Append("|exception-il:").Append(ilTypeReferenceIdentity target) |> ignore
            | TExnNone ->
                match tycon.TypeAbbrev with
                // Code that uses an abbreviation compiles against its target, so a retarget changes
                // that code's IL even when no signature names the abbreviation. Measure abbreviations
                // and measure arguments erase from IL, which the runtime type identity reflects.
                | Some target when tycon.TypeOrMeasureKind = TyparKind.Type ->
                    sb.Append("|abbreviation:").Append(renderEntityType target) |> ignore
                | _ -> sb.Append("|norepr") |> ignore

        // Base type and implemented interfaces are part of the type's runtime layout but
        // are not carried in TypeReprInfo, so fold them into the non-field digest here. A
        // base-class change (inherit A() -> inherit B()) otherwise slips through as an
        // allowed ctor MethodBody edit while TypeDef.Extends stays A (an invalid delta),
        // and adding a member-less marker interface produces no field/member change at all
        // and would be silently dropped. Both must surface as a TypeLayoutChange rude edit.
        let superText =
            match tycon.TypeContents.tcaug_super with
            | Some t -> renderEntityType t
            | None -> ""

        sb.Append("|super:").Append(superText) |> ignore

        for intf in
            tycon.ImmediateInterfaceTypesOfFSharpTycon
            |> List.map renderEntityType
            |> List.sort do
            sb.Append("|intf:").Append(intf) |> ignore

        sb.ToString()

    // Field digests append directly after the fs-kind segment today, so concatenation
    // reproduces the historical representation text byte for byte.
    let reprText = nonFieldText + fieldSegment.ToString()

    let compiledFullName =
        try
            Some tycon.CompiledRepresentationForNamedType.FullName
        with RecoverableException _ ->
            None

    let supportsAddition =
        match tycon.TypeReprInfo with
        | TFSharpTyconRepr data ->
            match data.fsobjmodel_kind with
            | FSharpTyconKind.TFSharpClass
            | FSharpTyconKind.TFSharpRecord
            | FSharpTyconKind.TFSharpUnion
            | FSharpTyconKind.TFSharpStruct
            // Enums are supported as of the Constant-table writer support: the literal
            // member fields carry their values in Constant rows (C# 'new_enum' template).
            | FSharpTyconKind.TFSharpEnum
            // Interfaces and delegates are supported as of the bodiless added-method
            // support: abstract slots and runtime-implemented delegate members emit
            // MethodDef rows with RVA 0, exactly as Roslyn does (C# 'new_interface' /
            // 'new_delegate' templates).
            | FSharpTyconKind.TFSharpInterface
            | FSharpTyconKind.TFSharpDelegate _ -> true
        | _ -> false

    {
        Symbol = symbolId path tycon.LogicalName tycon.Stamp SymbolKind.Entity None false None None None None None
        RepresentationHash = stableHash reprText
        RepresentationText = reprText
        NonFieldRepresentationText = nonFieldText
        Fields = fields
        IsFSharpClass = isFSharpClass
        IsGeneric = tycon.Typars |> List.exists (fun typar -> not typar.IsErased)
        CompiledFullName = compiledFullName
        SupportsAddition = supportsAddition
        IsModule = false
        IsSynthesized = false
    }
    : EntitySnapshot

let private collectSnapshots g denv onStartupStep implFile =
    let bindings = ref Map.empty<string, BindingSnapshot>
    let entities = ref Map.empty<string, EntitySnapshot>

    let addEntity (snapshot: EntitySnapshot) =
        entities.Value <- Map.add (entityKey snapshot) snapshot entities.Value

    implFile
    |> iterImplFileDeclarations (fun declaration ->
        match declaration with
        | ModuleDeclaration.Binding(path, binding) ->
            let snapshot = snapshotBinding g denv path binding

            // A literal is metadata only; the module initializer does not set it.
            if snapshot.IsOneTimeInitializer && binding.Var.LiteralValue.IsNone then
                onStartupStep (StartupStep.Initializer snapshot)

            bindings.Value <- Map.add (bindingKey snapshot) snapshot bindings.Value
        | ModuleDeclaration.Tycon(path, tycon) -> addEntity (snapshotTycon g denv path tycon)
        | ModuleDeclaration.Module(path, moduleEntity) ->
            // A module lowers to a sealed abstract static class, so an added module is a new
            // type definition, gated on NewTypeDefinition like any other type addition. A
            // namespace has no type definition. The module's bindings are snapshotted as
            // ordinary module bindings and classify through the module function and value
            // addition paths.
            if moduleEntity.IsModule then
                addEntity (snapshotModuleEntity denv moduleEntity path)
        | ModuleDeclaration.Action(path, expr) -> onStartupStep (StartupStep.Action(path, expr)))

    bindings.Value, entities.Value

/// A recorded startup step: a 'do' action by its expression identity, or a one-time
/// initializer by its declaration.
[<RequireQualifiedAccess>]
type private StartupStepIdentity =
    | Action of path: string list * identity: string
    | Initializer of declaration: string

/// Keeps every 'do' action and only the initializers that both versions declare, in
/// declaration order. Added and removed initializers are classified by the binding diff,
/// so they do not count as reordering.
let private sharedStartupOrder (baselineSteps: StartupStepIdentity list) (updatedSteps: StartupStepIdentity list) =
    let initializers steps =
        steps
        |> List.choose (function
            | StartupStepIdentity.Initializer declaration -> Some declaration
            | StartupStepIdentity.Action _ -> None)
        |> Set.ofList

    let shared = Set.intersect (initializers baselineSteps) (initializers updatedSteps)

    let keepShared steps =
        steps
        |> List.filter (function
            | StartupStepIdentity.Initializer declaration -> shared.Contains declaration
            | StartupStepIdentity.Action _ -> true)

    keepShared baselineSteps, keepShared updatedSteps

/// Formats a structured message for a lambda-set change, naming the counts and ordinals
/// of the added/removed occurrences (e.g. "1 lambda added at ordinal 2").
let private formatLambdaSetChangeMessage (symbol: SymbolId) (added: LambdaOccurrence list) (removed: LambdaOccurrence list) =
    let describe verb (occs: LambdaOccurrence list) =
        let ordinals =
            occs |> List.map (fun occ -> string occ.Id.Ordinal) |> String.concat ", "

        if occs.Length = 1 then
            $"1 lambda {verb} at ordinal {ordinals}"
        else
            $"{occs.Length} lambdas {verb} at ordinals {ordinals}"

    let parts =
        [
            if not removed.IsEmpty then
                describe "removed" removed
            if not added.IsEmpty then
                describe "added" added
        ]

    $"""Lambda set changed for '{symbol.QualifiedName}': {String.concat "; " parts}."""

/// Formats a structured message for capture-set incompatibilities of matched lambda
/// occurrence pairs, using the C#-parity rude edit kind names.
let private formatCaptureSetChangeMessage (symbol: SymbolId) (captureChanged: LambdaEdit list) =
    let describeChange ordinal change =
        match change with
        | CaptureSetChange.Renamed(oldName, newName, _) ->
            $"RenamingCapturedVariable: captured value '{oldName}' renamed to '{newName}' (lambda ordinal {ordinal})"
        | CaptureSetChange.TypeChanged(name, _, _) ->
            $"ChangingCapturedVariableType: captured value '{name}' changed type (lambda ordinal {ordinal})"
        | CaptureSetChange.ScopeChanged(name, _) ->
            $"ChangingCapturedVariableScope: captured value '{name}' moved to a different lambda scope (lambda ordinal {ordinal})"
        | CaptureSetChange.CaptureAdded capture ->
            $"lambda at ordinal {ordinal} captures additional value '{capture.LogicalName}' (may become a supported edit via AddInstanceFieldToExistingType)"
        | CaptureSetChange.CaptureRemoved capture -> $"lambda at ordinal {ordinal} no longer captures value '{capture.LogicalName}'"

    let parts =
        captureChanged
        |> List.collect (function
            | LambdaEdit.CaptureSetChanged(_, updatedOcc, changes) -> changes |> List.map (describeChange updatedOcc.Id.Ordinal)
            | _ -> [])

    $"""Lambda capture set changed for '{symbol.QualifiedName}': {String.concat "; " parts}."""

/// True when the binding's custom attributes are emitted as MethodDef-parented CA rows
/// (plain members including constructors, and module functions). Property/event accessors
/// and module values route their attributes to Property/Event rows, which the delta
/// writer cannot update yet — attribute edits there fail closed.
let private attributeRowsAreMethodParented (snapshot: BindingSnapshot) =
    match snapshot.Symbol.MemberKind with
    | Some SymbolMemberKind.Method -> true
    | Some _ -> false
    | None ->
        match snapshot.Symbol.TotalArgCount with
        | Some argCount when argCount > 0 -> true
        | _ -> false

let private compareBindings
    (g: TcGlobals)
    (capabilities: EditAndContinueCapabilities)
    (addedEntityCompiledNames: Set<string>)
    (baseline: Map<string, BindingSnapshot>)
    (updated: Map<string, BindingSnapshot>)
    =
    let edits = ResizeArray()
    let rude = ResizeArray()
    let memberLambdaEdits = ResizeArray()
    let requiredCapabilities = ResizeArray<EditAndContinueCapability>()
    let matchedUpdatedKeys = HashSet()

    let handleEdit (snapshot: BindingSnapshot) kind baselineHash updatedHash editCapabilities =
        let symbol = snapshot.Symbol

        requiredCapabilities.Add EditAndContinueCapability.Baseline
        requiredCapabilities.AddRange editCapabilities

        edits.Add(
            {
                Symbol = symbol
                Kind = kind
                BaselineHash = baselineHash
                UpdatedHash = updatedHash
                IsSynthesized = snapshot.IsSynthesized
                ContainingEntity = snapshot.ContainingEntity
            }
        )

    let compareMatchedBindings (baselineBinding: BindingSnapshot) (updatedBinding: BindingSnapshot) =
        let runtimeSignatureIdentityKnown =
            baselineBinding.Symbol.CompiledName.IsSome
            && updatedBinding.Symbol.CompiledName.IsSome
            && baselineBinding.Symbol.TotalArgCount.IsSome
            && updatedBinding.Symbol.TotalArgCount.IsSome
            && baselineBinding.Symbol.GenericArity.IsSome
            && updatedBinding.Symbol.GenericArity.IsSome
            && baselineBinding.Symbol.ParameterTypeIdentities.IsSome
            && updatedBinding.Symbol.ParameterTypeIdentities.IsSome
            && baselineBinding.Symbol.ReturnTypeIdentity.IsSome
            && updatedBinding.Symbol.ReturnTypeIdentity.IsSome

        let hasEquivalentRuntimeSignature =
            runtimeSignatureIdentityKnown
            && baselineBinding.Symbol.CompiledName = updatedBinding.Symbol.CompiledName
            && baselineBinding.Symbol.TotalArgCount = updatedBinding.Symbol.TotalArgCount
            && baselineBinding.Symbol.GenericArity = updatedBinding.Symbol.GenericArity
            && baselineBinding.Symbol.ParameterTypeIdentities = updatedBinding.Symbol.ParameterTypeIdentities
            && baselineBinding.Symbol.ReturnTypeIdentity = updatedBinding.Symbol.ReturnTypeIdentity

        let hasSignatureChange =
            if runtimeSignatureIdentityKnown then
                not hasEquivalentRuntimeSignature
            else
                baselineBinding.SignatureText <> updatedBinding.SignatureText

        if hasSignatureChange then
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.SignatureChange
                    Message = $"Signature changed from '{baselineBinding.SignatureText}' to '{updatedBinding.SignatureText}'."
                }
            )
        elif baselineBinding.ConstraintsText <> updatedBinding.ConstraintsText then
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.SignatureChange
                    Message =
                        $"Type parameter constraints changed from '{baselineBinding.ConstraintsText}' to '{updatedBinding.ConstraintsText}'."
                }
            )
        elif baselineBinding.MetadataIdentity <> updatedBinding.MetadataIdentity then
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.SignatureChange
                    Message = "Metadata-affecting declaration flags changed."
                }
            )
        elif baselineBinding.InlineInfo <> updatedBinding.InlineInfo then
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.InlineChange
                    Message = "Inline annotation changed."
                }
            )
        elif
            baselineBinding.ParameterMetadataIdentity
            <> updatedBinding.ParameterMetadataIdentity
        then
            // Parameter and return-value attributes are not yet transported by the
            // delta emitter. Detect the change here so it cannot be silently committed.
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.Unsupported
                    Message = "Changing parameter or return-value metadata requires a rebuild."
                }
            )
        elif
            baselineBinding.AttributesDigest <> updatedBinding.AttributesDigest
            && not (capabilities.Supports EditAndContinueCapability.ChangeCustomAttributes)
        then
            // Roslyn parity (AbstractEditAndContinueAnalyzer: attribute updates require
            // EditAndContinueCapabilities.ChangeCustomAttributes, else
            // RudeEditKind.ChangingAttributesNotSupportedByRuntime).
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.NotSupportedByRuntime
                    Message =
                        FSComp.SR.hotReloadAttributeChangeNotSupportedByRuntime (
                            baselineBinding.Symbol.QualifiedName,
                            EditAndContinueCapability.ChangeCustomAttributes.Name
                        )
                }
            )
        elif
            baselineBinding.ParameterNames <> updatedBinding.ParameterNames
            && not (capabilities.Supports EditAndContinueCapability.UpdateParameters)
        then
            // Roslyn parity (AbstractEditAndContinueAnalyzer: renaming a parameter
            // requires EditAndContinueCapabilities.UpdateParameters, else
            // RudeEditKind.RenamingNotSupportedByRuntime). Parameter TYPE changes are
            // SignatureChange rude edits above; only names can differ here.
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.NotSupportedByRuntime
                    Message =
                        FSComp.SR.hotReloadParameterRenameNotSupportedByRuntime (
                            baselineBinding.Symbol.QualifiedName,
                            EditAndContinueCapability.UpdateParameters.Name
                        )
                }
            )
        elif
            baselineBinding.AttributesDigest <> updatedBinding.AttributesDigest
            && not (attributeRowsAreMethodParented updatedBinding)
        then
            // The attribute rows of property/event accessors and module values are
            // parented by Property/Event rows; the delta writer cannot update those rows
            // yet, so the edit fails closed instead of applying without the attribute
            // change.
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.Unsupported
                    Message =
                        $"Changing attributes of '{baselineBinding.Symbol.QualifiedName}' is not supported: its attribute rows are parented by a Property or Event row, which hot reload deltas cannot update yet. Please rebuild."
                }
            )
        elif
            (baselineBinding.IsOneTimeInitializer || updatedBinding.IsOneTimeInitializer)
            && baselineBinding.BodyIdentity <> updatedBinding.BodyIdentity
        then
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.Unsupported
                    Message = "An initializer that already ran cannot be reapplied."
                }
            )
        elif baselineBinding.QueryShapeDigest <> updatedBinding.QueryShapeDigest then
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.QueryExpressionShapeChange
                    Message =
                        $"Query-expression lowering shape changed from '{baselineBinding.QueryShapeDigest}' to '{updatedBinding.QueryShapeDigest}'."
                }
            )
        elif
            baselineBinding.StateMachineShapeDigest
            <> updatedBinding.StateMachineShapeDigest
            && (baselineBinding.MayHaveResumePoint || not (classStateMachines g))
        then
            // The resumable-code call sequence changed: the lowering assigns resume-point
            // state numbers positionally, and the state machine struct's hoisted/awaiter
            // field layout follows the sequence, so adding, removing, or reordering steps
            // changes the state machine shape (C# parity: ChangingStateMachineShape; F#
            // task state machines are structs, so even append-only new awaits would
            // change the immutable struct layout). Under class state machines (hot reload) a
            // baseline that cannot suspend takes new steps as an AddInstanceFieldToExistingType
            // + method update below. Otherwise a run suspended at a resume point resumes at its
            // positional state number, which another step can hold after the edit.
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.StateMachineShapeChange
                    Message =
                        $"Resumable state-machine structure changed for '{baselineBinding.Symbol.QualifiedName}': the sequence of computation-expression steps (let!/do!/return!/control flow) changed from '{baselineBinding.StateMachineShapeDigest}' to '{updatedBinding.StateMachineShapeDigest}'. Adding, removing, or reordering steps in a task or resumable computation requires a rebuild."
                }
            )
        else
            // Lambda classification: when occurrence extraction succeeded on both
            // sides, align the occurrence sequences and classify per occurrence; otherwise
            // fall back to the legacy whole-body lambda digest comparison.
            // A member whose body contains resumable code lowers to a struct state
            // machine: its lambdas are the CE step continuations, hoisted into MoveNext,
            // and its captures become struct fields. Structural lambda changes there are
            // state machine shape changes, not closure-class edits — the added-closure
            // emission path does not apply (there is no new closure class; the lowering
            // would re-lay-out the immutable struct instead).
            let isResumableMember =
                hasLoweredShapeDigestSegmentValues "resumable" baselineBinding.StateMachineShapeDigest
                || hasLoweredShapeDigestSegmentValues "resumable" updatedBinding.StateMachineShapeDigest

            let acceptedEditCapabilities = ResizeArray<EditAndContinueCapability>()

            let lambdaRudeEdit =
                match baselineBinding.LambdaOccurrenceData, updatedBinding.LambdaOccurrenceData with
                | LambdaOccurrenceExtraction.Extracted(baselineOccs, baselineBindingNames),
                  LambdaOccurrenceExtraction.Extracted(updatedOccs, updatedBindingNames) ->
                    let alignment =
                        tryAlignLambdaOccurrences baselineBindingNames baselineOccs updatedBindingNames updatedOccs

                    let lambdaEditList = alignment |> ValueOption.defaultValue []

                    if not lambdaEditList.IsEmpty then
                        memberLambdaEdits.Add
                            {
                                MemberSymbol = baselineBinding.Symbol
                                Edits = lambdaEditList
                            }

                    let hasStructuralLambdaEdit =
                        alignment.IsNone
                        || lambdaEditList
                           |> List.exists (function
                               | LambdaEdit.BodyEdited _ -> false
                               | _ -> true)

                    let added =
                        lambdaEditList
                        |> List.choose (function
                            | LambdaEdit.Added occ -> Some occ
                            | _ -> None)

                    let removed =
                        lambdaEditList
                        |> List.choose (function
                            | LambdaEdit.Removed occ -> Some occ
                            | _ -> None)

                    let captureChanged =
                        lambdaEditList
                        |> List.filter (function
                            | LambdaEdit.CaptureSetChanged _ -> true
                            | _ -> false)

                    if
                        isResumableMember
                        && classStateMachines g
                        && (not baselineBinding.MayHaveResumePoint || not hasStructuralLambdaEdit)
                    then
                        // Class state machine (hot reload): a baseline that cannot suspend can take
                        // new CE steps, and any baseline can take edits inside its steps. New steps
                        // grow the state machine's hoisted instance fields and update MoveNext - an
                        // AddInstanceFieldToExistingType + method update, not a forbidden struct
                        // re-layout (Roslyn parity: editing an existing state machine requires
                        // AddInstanceFieldToExistingType). The CE continuations are inlined into
                        // MoveNext, so the emitter applies the SM class's field/body changes
                        // directly rather than emitting per-continuation closure classes.
                        let requiredCapabilities =
                            [
                                EditAndContinueCapability.AddInstanceFieldToExistingType
                                EditAndContinueCapability.NewTypeDefinition
                                EditAndContinueCapability.AddMethodToExistingType
                            ]

                        match requiredCapabilities |> List.tryFind (capabilities.Supports >> not) with
                        | None ->
                            acceptedEditCapabilities.AddRange requiredCapabilities
                            None
                        | Some missing ->
                            Some(
                                RudeEditKind.NotSupportedByRuntime,
                                FSComp.SR.hotReloadAdditionNotSupportedByRuntime (
                                    $"resumable state-machine edit for '{baselineBinding.Symbol.QualifiedName}'",
                                    missing.Name
                                )
                            )
                    elif isResumableMember && hasStructuralLambdaEdit then
                        // Even with an unchanged step sequence, structural lambda churn
                        // inside a resumable member (a CE continuation gained or lost, or
                        // its captures changed) re-lays-out the state machine struct's
                        // hoisted fields; struct layouts are immutable under hot reload. In a
                        // class state machine that can suspend, a resumed run would read
                        // hoisted values it never stored.
                        Some(
                            RudeEditKind.StateMachineShapeChange,
                            $"Resumable state-machine structure changed for '{baselineBinding.Symbol.QualifiedName}': computation-expression continuations were added, removed, or changed their captured values, which changes the state machine's hoisted-variable layout. This requires a rebuild."
                        )
                    elif alignment.IsNone then
                        // A retained closure would run the body of whichever lambda takes its class.
                        Some(
                            RudeEditKind.LambdaShapeChange,
                            $"Lambdas of '{baselineBinding.Symbol.QualifiedName}' were added, removed or moved beside lambdas with the same parameter, return and captured value types, so the updated lambdas cannot be matched with the closures of the running code."
                        )
                    elif not captureChanged.IsEmpty then
                        // Capture-set changes of MATCHED occurrences stay rude this slice
                        // (the C#-parity allowance for compatible closure growth needs
                        // capture-field mapping, a later slice).
                        Some(RudeEditKind.LambdaShapeChange, formatCaptureSetChangeMessage baselineBinding.Symbol captureChanged)
                    elif not added.IsEmpty then
                        // ADDED lambdas lower to new closure classes (the name allocator assigns them
                        // generation-suffixed names) plus their .ctor/Invoke methods, so the
                        // edit needs the runtime to define new types and methods (C# parity:
                        // AbstractEditAndContinueAnalyzer requires NewTypeDefinition for
                        // lambdas with new closure scopes). When the capabilities are
                        // present the member body update covers the edit — the delta
                        // emitter discovers and emits the new closure TypeDef.
                        let requiredCapabilities =
                            [
                                EditAndContinueCapability.NewTypeDefinition
                                EditAndContinueCapability.AddMethodToExistingType
                            ]

                        match requiredCapabilities |> List.tryFind (capabilities.Supports >> not) with
                        | None ->
                            acceptedEditCapabilities.AddRange requiredCapabilities
                            None
                        | Some missing ->
                            Some(
                                RudeEditKind.NotSupportedByRuntime,
                                FSComp.SR.hotReloadAdditionNotSupportedByRuntime (
                                    formatLambdaSetChangeMessage baselineBinding.Symbol added removed,
                                    missing.Name
                                )
                            )
                    elif not removed.IsEmpty then
                        // REMOVED-only lambda sets need no new metadata at all (C# parity:
                        // deleted lambda bodies just become unreachable): the baseline
                        // closure class stays in place, unused, and survivors keep their
                        // names (closure name allocator). The member body update suffices.
                        None
                    else
                        // Only BodyEdited occurrences (or no lambda changes at all): the
                        // member body update covers the edit; fall through to body hashing.
                        None
                | _ ->
                    // Legacy digest path: extraction was unsupported on at least one side.
                    if baselineBinding.LambdaShapeDigest <> updatedBinding.LambdaShapeDigest then
                        Some(
                            RudeEditKind.LambdaShapeChange,
                            $"Lambda lowering shape changed from '{baselineBinding.LambdaShapeDigest}' to '{updatedBinding.LambdaShapeDigest}'."
                        )
                    else
                        None

            match lambdaRudeEdit with
            | Some(kind, message) ->
                rude.Add(
                    {
                        Symbol = Some baselineBinding.Symbol
                        Kind = kind
                        Message = message
                    }
                )
            | None ->
                // An attribute-only change still re-emits the member (the CA rows pair
                // against the baseline rows in emission), so it produces the same
                // MethodBody edit as a body change — gated above on
                // ChangeCustomAttributes and the MethodDef-parented restriction. A
                // parameter RENAME likewise re-emits the member so its Param rows carry
                // the new names (gated above on UpdateParameters; the body of a method
                // whose parameter is unused can be otherwise unchanged).
                let attributesChanged =
                    baselineBinding.AttributesDigest <> updatedBinding.AttributesDigest

                let parameterNamesChanged =
                    baselineBinding.ParameterNames <> updatedBinding.ParameterNames

                if attributesChanged then
                    acceptedEditCapabilities.Add EditAndContinueCapability.ChangeCustomAttributes

                if parameterNamesChanged then
                    acceptedEditCapabilities.Add EditAndContinueCapability.UpdateParameters

                if baselineBinding.InGenericContext || updatedBinding.InGenericContext then
                    acceptedEditCapabilities.Add EditAndContinueCapability.GenericUpdateMethod

                if
                    baselineBinding.BodyIdentity <> updatedBinding.BodyIdentity
                    || attributesChanged
                    || parameterNamesChanged
                then
                    if traceHotReloadMethodDiff then
                        printfn
                            "[fsharp-hotreload][typed-diff] body change symbol=%s synthesized=%b baselineHash=%d updatedHash=%d"
                            baselineBinding.Symbol.LogicalName
                            baselineBinding.IsSynthesized
                            baselineBinding.BodyHash
                            updatedBinding.BodyHash

                    // Updating within a generic context (the method is generic, or it is a
                    // member of a generic type) requires the GenericUpdateMethod runtime
                    // capability (Roslyn parity: AbstractEditAndContinueAnalyzer reports
                    // RudeEditKind.UpdatingGenericNotSupportedByRuntime when
                    // InGenericContext(oldSymbol) and the capability is not granted).
                    let requiredGenericCapability = EditAndContinueCapability.GenericUpdateMethod

                    if
                        (baselineBinding.InGenericContext || updatedBinding.InGenericContext)
                        && not (capabilities.Supports requiredGenericCapability)
                    then
                        rude.Add(
                            {
                                Symbol = Some baselineBinding.Symbol
                                Kind = RudeEditKind.NotSupportedByRuntime
                                Message =
                                    FSComp.SR.hotReloadGenericUpdateNotSupportedByRuntime (
                                        baselineBinding.Symbol.QualifiedName,
                                        requiredGenericCapability.Name
                                    )
                            }
                        )
                    else
                        handleEdit
                            baselineBinding
                            SemanticEditKind.MethodBody
                            (Some baselineBinding.BodyHash)
                            (Some updatedBinding.BodyHash)
                            (List.ofSeq acceptedEditCapabilities)

    let addRemovedDeclarationRudeEdit (baselineBinding: BindingSnapshot) =
        match tryClassifySynthesizedLoweredShapeChurn baselineBinding with
        | Some loweredKind ->
            let message =
                if loweredKind = RudeEditKind.SynthesizedDeclarationChange then
                    $"Synthesized declaration removed for '{baselineBinding.Symbol.QualifiedName}', but no known lowered-shape classifier matched."
                else
                    $"Synthesized declaration removed while lowered shape changed for '{baselineBinding.Symbol.QualifiedName}'."

            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = loweredKind
                    Message = message
                }
            )
        | None ->
            rude.Add(
                {
                    Symbol = Some baselineBinding.Symbol
                    Kind = RudeEditKind.DeclarationRemoved
                    Message = "Declaration removed."
                }
            )

    let addAddedDeclarationOrInsertEdit (updatedBinding: BindingSnapshot) =
        // Members of a type ADDED by this edit ride along with the entity-level Insert
        // edit (compareEntities gates it on NewTypeDefinition): the emitter discovers
        // every method/field/property of the new TypeDef by walking the fresh module, so
        // no member-level edit (and none of the existing-type member-addition gates —
        // virtual/constructor/operator restrictions exist to protect EXISTING types)
        // applies. This also covers the SYNTHESIZED members a record/union brings
        // (comparers, equality, accessors), which would otherwise fail the
        // lowered-shape classifier.
        match updatedBinding.ContainingEntity with
        | Some containingEntity when Set.contains containingEntity addedEntityCompiledNames -> ()
        | _ ->

            match tryClassifySynthesizedLoweredShapeChurn updatedBinding with
            | Some loweredKind ->
                let message =
                    if loweredKind = RudeEditKind.SynthesizedDeclarationChange then
                        $"Synthesized declaration added for '{updatedBinding.Symbol.QualifiedName}', but no known lowered-shape classifier matched."
                    else
                        $"Synthesized declaration added while lowered shape changed for '{updatedBinding.Symbol.QualifiedName}'."

                rude.Add(
                    {
                        Symbol = Some updatedBinding.Symbol
                        Kind = loweredKind
                        Message = message
                    }
                )
            | None ->
                let info = updatedBinding.AdditionInfo

                // Additions in a generic context (the added member is generic, or its declaring
                // type is generic) additionally require the generic-aware runtime capabilities
                // (Roslyn parity: GetRequiredAddMethodCapabilities /
                // GetRequiredAddFieldCapabilities OR in GenericAddMethodToExistingType /
                // GenericAddFieldToExistingType when InGenericContext).
                let genericMethodAdditionCapabilities =
                    if updatedBinding.InGenericContext then
                        [ EditAndContinueCapability.GenericAddMethodToExistingType ]
                    else
                        []

                let genericFieldAdditionCapabilities =
                    if updatedBinding.InGenericContext then
                        [ EditAndContinueCapability.GenericAddFieldToExistingType ]
                    else
                        []

                // Single insertion seam: emit the Insert edit when every required capability is
                // granted, otherwise report RudeEditKind.NotSupportedByRuntime naming the first
                // missing capability.
                let insertOrRude (requiredCapabilities: EditAndContinueCapability list) =
                    match requiredCapabilities |> List.tryFind (capabilities.Supports >> not) with
                    | None -> handleEdit updatedBinding SemanticEditKind.Insert None (Some updatedBinding.BodyHash) requiredCapabilities
                    | Some missing ->
                        rude.Add(
                            {
                                Symbol = Some updatedBinding.Symbol
                                Kind = RudeEditKind.NotSupportedByRuntime
                                Message =
                                    FSComp.SR.hotReloadAdditionNotSupportedByRuntime (updatedBinding.Symbol.QualifiedName, missing.Name)
                            }
                        )

                // Module-level values lower to a static field on the module type plus accessor
                // methods (get_/set_), with initialization appended to the startup-code class
                // constructor. Applying one therefore needs BOTH the static-field and the method
                // runtime capabilities (Roslyn parity: a C# static field with initializer needs
                // AddStaticFieldToExistingType, and our accessors additionally need
                // AddMethodToExistingType).
                let addModuleValueInsertOrRude () =
                    insertOrRude (
                        [
                            capabilityForAddition AdditionKind.StaticField
                            capabilityForAddition AdditionKind.Method
                        ]
                        @ genericFieldAdditionCapabilities
                        @ genericMethodAdditionCapabilities
                    )

                // Check restrictions following Roslyn patterns
                if info.IsField then
                    if info.IsModuleBinding then
                        // Mutable module-level value: static field + get_/set_ accessors.
                        addModuleValueInsertOrRude ()
                    else
                        // Instance fields on classes are capability-gated. Class
                        // let-bounds normally surface through the entity-level field diff (the
                        // binding folds into the constructor body); any field binding reaching
                        // here is gated on the same runtime capability. Struct field additions
                        // stay rude via the entity-level TypeLayoutChange (runtime restriction,
                        // identical for C#).
                        insertOrRude (
                            capabilityForAddition AdditionKind.InstanceField
                            :: genericFieldAdditionCapabilities
                        )
                elif info.IsExplicitInterfaceImplementation then
                    rude.Add(
                        {
                            Symbol = Some updatedBinding.Symbol
                            Kind = RudeEditKind.InsertExplicitInterface
                            Message = "Adding explicit interface implementations is not supported."
                        }
                    )
                elif info.IsDispatchSlot || info.IsOverrideOrExplicitImpl then
                    // Virtual, abstract, or override methods cannot be added
                    rude.Add(
                        {
                            Symbol = Some updatedBinding.Symbol
                            Kind = RudeEditKind.InsertVirtual
                            Message = "Adding virtual, abstract, or override methods is not supported."
                        }
                    )
                elif info.IsConstructor then
                    // Constructors cannot be added to existing types
                    rude.Add(
                        {
                            Symbol = Some updatedBinding.Symbol
                            Kind = RudeEditKind.InsertConstructor
                            Message = "Adding constructors is not supported."
                        }
                    )
                elif info.IsOperator then
                    // User-defined operators cannot be added
                    rude.Add(
                        {
                            Symbol = Some updatedBinding.Symbol
                            Kind = RudeEditKind.InsertOperator
                            Message = "Adding user-defined operators is not supported."
                        }
                    )
                elif info.IsInInterface then
                    // Members cannot be added to interfaces
                    rude.Add(
                        {
                            Symbol = Some updatedBinding.Symbol
                            Kind = RudeEditKind.InsertIntoInterface
                            Message = "Adding members to interfaces is not supported."
                        }
                    )
                elif info.IsMethod then
                    // The edit kind itself is supported; whether it can be applied depends on the
                    // capabilities the runtime negotiated at session start (Roslyn parity:
                    // AbstractEditAndContinueAnalyzer reports RudeEditKind.NotSupportedByRuntime
                    // when an otherwise-valid edit exceeds the runtime's capabilities).
                    insertOrRude (capabilityForAddition AdditionKind.Method :: genericMethodAdditionCapabilities)
                elif info.IsModuleBinding then
                    match updatedBinding.Symbol.TotalArgCount with
                    | Some argCount when argCount > 0 ->
                        // Module-level functions lower to plain static methods on the module type —
                        // the same edit shape as adding a type member, gated the same way (generic
                        // functions, including auto-generalized ones, also need the generic
                        // addition capability).
                        insertOrRude (capabilityForAddition AdditionKind.Method :: genericMethodAdditionCapabilities)
                    | _ when not updatedBinding.IsOneTimeInitializer ->
                        // A type function such as 'let empty<'T> : 'T list = []' takes no arguments,
                        // but IlxGen emits it as a generic method with no field and no accessor.
                        insertOrRude (capabilityForAddition AdditionKind.Method :: genericMethodAdditionCapabilities)
                    | _ ->
                        // Immutable module-level value: static field (+ getter) initialized from the
                        // startup-code class constructor — same capability pair as the mutable case.
                        addModuleValueInsertOrRude ()
                else
                    // Additions that are neither members, fields, nor module bindings (e.g. local
                    // bindings surfaced at this level) remain unsupported.
                    rude.Add(
                        {
                            Symbol = Some updatedBinding.Symbol
                            Kind = RudeEditKind.DeclarationAdded
                            Message = "Adding this kind of declaration is not supported."
                        }
                    )

    let hasSameBindingIdentity (baselineBinding: BindingSnapshot) (updatedBinding: BindingSnapshot) =
        baselineBinding.Symbol.QualifiedName = updatedBinding.Symbol.QualifiedName
        && baselineBinding.ContainingEntity = updatedBinding.ContainingEntity
        && baselineBinding.Symbol.MemberKind = updatedBinding.Symbol.MemberKind
        && baselineBinding.Symbol.CompiledName = updatedBinding.Symbol.CompiledName
        && baselineBinding.Symbol.TotalArgCount = updatedBinding.Symbol.TotalArgCount
        && baselineBinding.Symbol.GenericArity = updatedBinding.Symbol.GenericArity

    let tryFindFallbackUpdatedBinding (baselineBinding: BindingSnapshot) =
        updated
        |> Seq.tryPick (fun (KeyValue(updatedKey, updatedBinding)) ->
            if matchedUpdatedKeys.Contains updatedKey then
                None
            elif hasSameBindingIdentity baselineBinding updatedBinding then
                Some(updatedKey, updatedBinding)
            else
                None)

    // Pair exact snapshot keys across the whole overload set before considering a
    // signature-change fallback. Otherwise a removed middle overload can consume a later
    // unchanged overload and cascade into spurious edits.
    for KeyValue(key, baselineBinding) in baseline do
        match Map.tryFind key updated with
        | Some updatedBinding ->
            matchedUpdatedKeys.Add key |> ignore
            compareMatchedBindings baselineBinding updatedBinding
        | None -> ()

    for KeyValue(key, baselineBinding) in baseline do
        if not (Map.containsKey key updated) then
            match tryFindFallbackUpdatedBinding baselineBinding with
            | Some(updatedKey, updatedBinding) ->
                matchedUpdatedKeys.Add updatedKey |> ignore
                compareMatchedBindings baselineBinding updatedBinding
            | None -> addRemovedDeclarationRudeEdit baselineBinding

    for KeyValue(key, updatedBinding) in updated do
        if not (matchedUpdatedKeys.Contains key) && not (Map.containsKey key baseline) then
            addAddedDeclarationOrInsertEdit updatedBinding

    edits |> Seq.toList, rude |> Seq.toList, memberLambdaEdits |> Seq.toList, requiredCapabilities |> Set.ofSeq |> Set.toList

let private compareEntities
    (capabilities: EditAndContinueCapabilities)
    (baseline: Map<string, EntitySnapshot>)
    (updated: Map<string, EntitySnapshot>)
    =
    let edits = ResizeArray()
    let rude = ResizeArray()
    let acceptedCapabilities = ResizeArray<EditAndContinueCapability>()

    for KeyValue(key, baselineEntity) in baseline do
        match Map.tryFind key updated with
        | Some updatedEntity ->
            // Compare the full representation text rather than its 32-bit hash, so a hash
            // collision can never mask a real layout change as "no change".
            if baselineEntity.RepresentationText <> updatedEntity.RepresentationText then
                let addTypeLayoutChange () =
                    rude.Add(
                        {
                            Symbol = Some baselineEntity.Symbol
                            Kind = RudeEditKind.TypeLayoutChange
                            Message =
                                $"Type representation changed from '{baselineEntity.RepresentationText}' to '{updatedEntity.RepresentationText}'."
                        }
                    )

                // Pure field addition: the non-field representation is unchanged and every
                // baseline field survives verbatim — the only difference is new fields.
                let isPureFieldAddition =
                    baselineEntity.NonFieldRepresentationText = updatedEntity.NonFieldRepresentationText
                    && updatedEntity.Fields.Count > baselineEntity.Fields.Count
                    && baselineEntity.Fields
                       |> Map.forall (fun name digest -> updatedEntity.Fields.TryFind name = Some digest)

                // Only CLASS layouts can grow: the CLR appends fields to classes under the
                // field-addition capabilities, while struct/record/union/enum layout changes
                // stay rude permanently (runtime restriction, identical for C#).
                if not (isPureFieldAddition && updatedEntity.IsFSharpClass) then
                    addTypeLayoutChange ()
                else
                    let addedFields =
                        updatedEntity.Fields
                        |> Map.filter (fun name _ -> not (baselineEntity.Fields.ContainsKey name))

                    let requiredCapabilities =
                        addedFields
                        |> Map.toList
                        |> List.collect (fun (_, digest) ->
                            // Adding a field to a GENERIC type also requires the
                            // generic-aware runtime capability (Roslyn parity:
                            // GetRequiredAddFieldCapabilities ORs in
                            // GenericAddFieldToExistingType when InGenericContext).
                            [
                                if digest.IsStatic then
                                    capabilityForAddition AdditionKind.StaticField
                                else
                                    capabilityForAddition AdditionKind.InstanceField
                                if updatedEntity.IsGeneric then
                                    EditAndContinueCapability.GenericAddFieldToExistingType
                            ])
                        |> List.distinct

                    match requiredCapabilities |> List.tryFind (capabilities.Supports >> not) with
                    | Some missing ->
                        rude.Add(
                            {
                                Symbol = Some updatedEntity.Symbol
                                Kind = RudeEditKind.NotSupportedByRuntime
                                Message =
                                    FSComp.SR.hotReloadAdditionNotSupportedByRuntime (updatedEntity.Symbol.QualifiedName, missing.Name)
                            }
                        )
                    | None ->
                        match updatedEntity.CompiledFullName with
                        | None ->
                            // Fail closed: without a compiled type name the emitter cannot
                            // address the baseline TypeDef row for the AddField pair.
                            addTypeLayoutChange ()
                        | Some compiledFullName ->
                            // Surface the entity as an updated type so delta emission runs even
                            // when the addition produces no method-body edits (e.g. a
                            // [<DefaultValue>] val mutable field needs no constructor update).
                            // The symbol path mirrors the IL name so the delta builder can
                            // resolve it against baseline TypeDef tokens.
                            let segments =
                                compiledFullName.Split([| '.'; '+' |], StringSplitOptions.RemoveEmptyEntries)
                                |> Array.toList

                            let symbol =
                                match List.rev segments with
                                | [] -> updatedEntity.Symbol
                                | last :: revPrefix ->
                                    { updatedEntity.Symbol with
                                        Path = List.rev revPrefix
                                        LogicalName = last
                                    }

                            edits.Add(
                                {
                                    Symbol = symbol
                                    Kind = SemanticEditKind.TypeDefinition
                                    BaselineHash = Some baselineEntity.RepresentationHash
                                    UpdatedHash = Some updatedEntity.RepresentationHash
                                    IsSynthesized = false
                                    ContainingEntity = None
                                }
                            )

                            acceptedCapabilities.Add EditAndContinueCapability.Baseline
                            acceptedCapabilities.AddRange requiredCapabilities
        | None ->
            rude.Add(
                {
                    Symbol = Some baselineEntity.Symbol
                    Kind = RudeEditKind.DeclarationRemoved
                    Message = "Type declaration removed."
                }
            )

    for KeyValue(key, updatedEntity) in updated do
        if not (Map.containsKey key baseline) then
            // Adding a new TYPE definition gates on the NewTypeDefinition runtime
            // capability (Roslyn parity: inserting a type requires
            // EditAndContinueCapabilities.NewTypeDefinition). The emitter reuses the
            // added-TypeDef machinery: TypeDef row + members + GenericParam rows +
            // InterfaceImpl/MethodImpl rows + CustomAttribute rows (+ NestedClass when
            // declared inside a module). The new type's member bindings ride along with
            // this single Insert edit (compareBindings skips them).
            if not updatedEntity.SupportsAddition then
                rude.Add(
                    {
                        Symbol = Some updatedEntity.Symbol
                        Kind = RudeEditKind.DeclarationAdded
                        Message =
                            $"Adding type declaration '{updatedEntity.Symbol.QualifiedName}' is not supported: only classes, records, unions, structs, enums, interfaces, delegates, and modules can be added (type abbreviations and other representations require a rebuild)."
                    }
                )
            elif not (capabilities.Supports EditAndContinueCapability.NewTypeDefinition) then
                rude.Add(
                    {
                        Symbol = Some updatedEntity.Symbol
                        Kind = RudeEditKind.NotSupportedByRuntime
                        Message =
                            FSComp.SR.hotReloadAdditionNotSupportedByRuntime (
                                updatedEntity.Symbol.QualifiedName,
                                EditAndContinueCapability.NewTypeDefinition.Name
                            )
                    }
                )
            else
                match updatedEntity.CompiledFullName with
                | None ->
                    // Fail closed: without a compiled type name the emitter cannot match
                    // the fresh-compile TypeDef.
                    rude.Add(
                        {
                            Symbol = Some updatedEntity.Symbol
                            Kind = RudeEditKind.DeclarationAdded
                            Message =
                                $"Adding type declaration '{updatedEntity.Symbol.QualifiedName}' is not supported: the compiled type name could not be computed."
                        }
                    )
                | Some compiledFullName ->
                    // The symbol path mirrors the IL name (like the TypeDefinition edit
                    // path above) so the emitter can match the fresh-compile TypeDef.
                    let segments =
                        compiledFullName.Split([| '.'; '+' |], StringSplitOptions.RemoveEmptyEntries)
                        |> Array.toList

                    let symbol =
                        match List.rev segments with
                        | [] -> updatedEntity.Symbol
                        | last :: revPrefix ->
                            { updatedEntity.Symbol with
                                Path = List.rev revPrefix
                                LogicalName = last
                            }

                    edits.Add(
                        {
                            Symbol = symbol
                            Kind = SemanticEditKind.Insert
                            BaselineHash = None
                            UpdatedHash = Some updatedEntity.RepresentationHash
                            IsSynthesized = false
                            ContainingEntity = None
                        }
                    )

                    acceptedCapabilities.Add EditAndContinueCapability.Baseline
                    acceptedCapabilities.Add EditAndContinueCapability.NewTypeDefinition

    edits |> Seq.toList, rude |> Seq.toList, acceptedCapabilities |> Set.ofSeq |> Set.toList

type MemberDebugInfoInput =
    {
        Symbol: SymbolId
        /// The lambda occurrences of the member, ValueNone when the occurrence model cannot read them.
        ExtractedLambdaOccurrences: LambdaOccurrence list voption
        HasResumableStateMachine: bool
    }

    /// The lambda occurrences of the member, none when the occurrence model cannot read them.
    member input.LambdaOccurrences =
        input.ExtractedLambdaOccurrences |> ValueOption.defaultValue []

/// Computes the debug-info input of a binding, keyed like its diff snapshot. It computes no
/// body identity, so a body that the diff rejects for its nesting depth still gets its
/// closure occurrences and debug information.
let private memberDebugInfoInput g denv path (TBind(var, expr, _)) =
    let symbolInfo = bindingSymbolInfo g path var

    let _, stateMachineShapeDigest, _, _ =
        collectLoweredShapeInfo g symbolInfo.TyparOrdinals denv expr

    let key =
        bindingIdentityKey symbolInfo.Symbol (tyToString denv var.Type) (tryGetContainingEntityFullName var)

    key,
    {
        Symbol = symbolInfo.Symbol
        ExtractedLambdaOccurrences =
            match extractLambdaOccurrences g denv symbolInfo.TyparOrdinals symbolInfo.Symbol var.ValReprInfo expr with
            | LambdaOccurrenceExtraction.Extracted(occurrences, _) -> ValueSome occurrences
            | LambdaOccurrenceExtraction.Unsupported _ -> ValueNone
        HasResumableStateMachine = hasLoweredShapeDigestSegmentValues "resumable" stateMachineShapeDigest
    }

/// Per-member debug-info inputs for an implementation file, extracted with the same
/// occurrence and lowered-shape model the typed-tree diff uses. Every member binding of
/// the file is returned so callers can detect compiled-name collisions across ALL
/// members; members whose bodies the occurrence model cannot represent (quotations,
/// object expressions, local type functions, uncomputable type identities) yield an empty
/// occurrence list. Results are ordered deterministically by binding key.
let collectMemberDebugInfoInputs (g: TcGlobals) (implFile: CheckedImplFile) : MemberDebugInfoInput list =
    let denv = DisplayEnv.Empty g
    let inputs = ref Map.empty<string, MemberDebugInfoInput>

    implFile
    |> iterImplFileDeclarations (fun declaration ->
        match declaration with
        | ModuleDeclaration.Binding(path, binding) ->
            let key, input = memberDebugInfoInput g denv path binding
            inputs.Value <- Map.add key input inputs.Value
        | ModuleDeclaration.Tycon _
        | ModuleDeclaration.Module _
        | ModuleDeclaration.Action _ -> ())

    inputs.Value |> Map.toList |> List.map snd

/// Per-member lambda occurrence sequences for an implementation file, extracted with the
/// same occurrence model the typed-tree diff uses (consumed by baseline-time EnC
/// CustomDebugInformation emission).
let collectMemberLambdaOccurrences (g: TcGlobals) (implFile: CheckedImplFile) : (SymbolId * LambdaOccurrence list) list =
    collectMemberDebugInfoInputs g implFile
    |> List.map (fun input -> input.Symbol, input.LambdaOccurrences)

/// Per-member lambda occurrence sequences for an implementation file, ValueNone for a member whose
/// lambdas the occurrence model cannot read.
let collectMemberExtractedLambdaOccurrences (g: TcGlobals) (implFile: CheckedImplFile) : (SymbolId * LambdaOccurrence list voption) list =
    collectMemberDebugInfoInputs g implFile
    |> List.map (fun input -> input.Symbol, input.ExtractedLambdaOccurrences)

/// Computes semantic edits between two checked implementation files, classifying additions
/// against the runtime capabilities negotiated for the active hot reload session.
let diffImplementationFile (g: TcGlobals) (capabilities: EditAndContinueCapabilities) baseline updated =
    if obj.ReferenceEquals(baseline, updated) then
        {
            SemanticEdits = []
            RudeEdits = []
            RequiredCapabilities = []
            LambdaEdits = []
        }
    else
        try
            let denv = DisplayEnv.Empty g

            let snapshotsWithStartupSteps implFile =
                let steps = ResizeArray()

                let recordStep step =
                    match step with
                    | StartupStep.Action(path, expr) -> steps.Add(StartupStepIdentity.Action(path, exprIdentity denv expr))
                    | StartupStep.Initializer snapshot ->
                        let containingEntity = snapshot.ContainingEntity |> Option.defaultValue ""
                        steps.Add(StartupStepIdentity.Initializer $"{snapshot.Symbol.QualifiedName}|{containingEntity}")

                let bindings, entities = collectSnapshots g denv recordStep implFile
                bindings, entities, List.ofSeq steps

            let baselineBindings, baselineEntities, baselineStartupSteps =
                snapshotsWithStartupSteps baseline

            let updatedBindings, updatedEntities, updatedStartupSteps =
                snapshotsWithStartupSteps updated

            let baselineStartupOrder, updatedStartupOrder =
                sharedStartupOrder baselineStartupSteps updatedStartupSteps

            // Compiled names of entities ADDED by this edit: their member bindings are skipped by
            // the binding diff (they ride along with the entity-level Insert edit) regardless of
            // whether the entity-level gating allows the addition — the entity edit reports the
            // outcome exactly once.
            let addedEntityCompiledNames =
                updatedEntities
                |> Map.toSeq
                |> Seq.choose (fun (key, entity) ->
                    if Map.containsKey key baselineEntities then
                        None
                    else
                        entity.CompiledFullName)
                |> Set.ofSeq

            let semanticEdits, bindingRudeEdits, lambdaEdits, bindingRequiredCapabilities =
                compareBindings g capabilities addedEntityCompiledNames baselineBindings updatedBindings

            let entityEdits, entityRudeEdits, entityRequiredCapabilities =
                compareEntities capabilities baselineEntities updatedEntities

            {
                SemanticEdits = semanticEdits @ entityEdits
                RudeEdits =
                    [
                        yield! bindingRudeEdits
                        yield! entityRudeEdits
                        // Startup actions and one-time initializers execute once, in declaration order.
                        if baselineStartupOrder <> updatedStartupOrder then
                            yield
                                {
                                    Symbol = None
                                    Kind = RudeEditKind.Unsupported
                                    Message = "Module initialization actions cannot be reapplied."
                                }
                    ]
                RequiredCapabilities =
                    bindingRequiredCapabilities @ entityRequiredCapabilities
                    |> Set.ofList
                    |> Set.toList
                LambdaEdits = lambdaEdits
            }
        with ExpressionIdentityTraversalFailed message ->
            {
                SemanticEdits = []
                RudeEdits =
                    [
                        {
                            Symbol = None
                            Kind = RudeEditKind.Unsupported
                            Message = message
                        }
                    ]
                RequiredCapabilities = []
                LambdaEdits = []
            }
