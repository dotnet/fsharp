// Copyright (c) Microsoft Corporation. All Rights Reserved.

/// Classifies declaration and body differences between checked implementation files.
module internal FSharp.Compiler.TypedTreeDiff

open System
open System.Collections.Generic
open System.Text

open Internal.Utilities.Library

open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeOps

[<RequireQualifiedAccess>]
type SymbolKind =
    | Value
    | Entity
    /// The stamp identifies the declaring class.
    | Field

/// Identifies the emitted method or accessor represented by a value.
[<RequireQualifiedAccess>]
type SymbolMemberKind =
    | Method
    | PropertyGet of propertyName: string
    | PropertySet of propertyName: string
    | EventAdd of eventName: string
    | EventRemove of eventName: string
    | EventInvoke of eventName: string

/// Joins a snapshot path and logical name into a dotted qualified name, dropping a redundant dotted head.
let internal canonicalQualifiedName (path: string list) (logicalName: string) =
    let canonical =
        match path with
        | head :: rest when head.IndexOf(".", StringComparison.Ordinal) >= 0 ->
            let segments = head.Split('.') |> Array.toList

            if List.truncate (List.length segments) rest = segments then
                rest
            else
                path
        | _ -> path

    match canonical with
    | [] -> logicalName
    | _ ->
        seq {
            yield! canonical
            yield logicalName
        }
        |> String.concat "."

/// Identifies a declaration across snapshots and records its emitted member shape.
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
    }

    member x.QualifiedName = canonicalQualifiedName x.Path x.LogicalName

/// Describes the operation that a downstream delta emitter applies.
[<RequireQualifiedAccess>]
type SemanticEditKind =
    | MethodBody
    | Insert
    | Delete
    | TypeDefinition

/// Identifies the reason that a change requires a restart.
[<RequireQualifiedAccess>]
type RudeEditKind =
    | SignatureChange
    | InlineChange
    | TypeLayoutChange
    | DeclarationAdded
    | DeclarationRemoved
    | Unsupported

/// Describes an accepted edit and its diagnostic snapshot hashes.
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

/// Keeps accepted edits and restart diagnostics in deterministic comparison order.
type TypedTreeDiffResult =
    {
        SemanticEdits: SemanticEdit list
        RudeEdits: RudeEdit list
    }

let private emptyDiff = { SemanticEdits = []; RudeEdits = [] }

let private stableHash (text: string) =
    if String.IsNullOrEmpty text then
        0
    else
        let mutable hash = 2166136261u

        for ch in text do
            hash <- (hash ^^^ uint32 ch) * 16777619u

        int hash

let private propertyDisplayName (vref: ValRef) =
    let name = vref.PropertyName

    if String.IsNullOrWhiteSpace name then
        vref.DisplayName
    else
        name

let private tryEventMemberKind (compiledName: string) =
    if String.IsNullOrEmpty compiledName then
        ValueNone
    elif compiledName.StartsWith("add_", StringComparison.Ordinal) then
        ValueSome(SymbolMemberKind.EventAdd(compiledName.Substring(4)))
    elif compiledName.StartsWith("remove_", StringComparison.Ordinal) then
        ValueSome(SymbolMemberKind.EventRemove(compiledName.Substring(7)))
    elif compiledName.StartsWith("raise_", StringComparison.Ordinal) then
        ValueSome(SymbolMemberKind.EventInvoke(compiledName.Substring(6)))
    else
        ValueNone

let private memberKindOfVal (var: Val) =
    let vref = mkLocalValRef var

    if vref.IsPropertyGetterMethod then
        ValueSome(SymbolMemberKind.PropertyGet(propertyDisplayName vref))
    elif vref.IsPropertySetterMethod then
        ValueSome(SymbolMemberKind.PropertySet(propertyDisplayName vref))
    else
        let compiledName = vref.CompiledName None

        match tryEventMemberKind compiledName with
        | ValueSome accessor -> ValueSome accessor
        | ValueNone when vref.MemberInfo.IsSome -> ValueSome SymbolMemberKind.Method
        | ValueNone -> ValueNone

let private tryGetDeclaringEntityCompiledName (vref: ValRef) =
    match vref.TryDeclaringEntity with
    | Parent parent ->
        try
            ValueSome parent.CompiledRepresentationForNamedType.FullName
        with RecoverableException _ ->
            try
                ValueSome parent.CompiledName
            with RecoverableException _ ->
                ValueNone
    | ParentNone -> ValueNone

let private tryStableValReferenceIdentity (vref: ValRef) =
    let compiledName =
        try
            vref.CompiledName None
        with RecoverableException _ ->
            vref.LogicalName

    let totalArgCount =
        vref.ValReprInfo |> Option.map _.TotalArgCount |> Option.defaultValue 0

    let genericArity =
        vref.ValReprInfo |> Option.map _.NumTypars |> Option.defaultValue 0

    let baseIdentity = $"{compiledName}|args={totalArgCount}|gen={genericArity}"

    match tryGetDeclaringEntityCompiledName vref with
    | ValueSome declaringType -> ValueSome($"{declaringType}::{baseIdentity}")
    | ValueNone when vref.IsCompiledAsTopLevel -> ValueSome baseIdentity
    | ValueNone -> ValueNone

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

// Preserve abbreviation names that type normalization expands.
let private tyToString (_: DisplayEnv) (ty: TType) =
    let rec render ty =
        let renderArgs tys =
            tys |> Seq.map render |> String.concat ","

        // The compiled type omits the nullness that NullableAttribute records.
        let withNullness (nullness: Nullness) text =
            match nullness.Evaluate() with
            | NullnessInfo.WithNull -> text + "|null"
            | NullnessInfo.WithoutNull
            | NullnessInfo.AmbivalentToNull -> text

        match ty with
        | TType_forall(typars, bodyTy) ->
            let names = typars |> Seq.map _.DisplayName |> String.concat ","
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
            // DisplayName includes the stamp of an unnamed inference variable.
            | None -> withNullness nullness $"typar:{typar.Name}"
        | TType_measure _ -> normalizeTypeString (ty.ToString())

    render ty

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

let private typarConstraintsDigest (denv: DisplayEnv) (typars: Typar list) =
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

let private identityNode (tag: string) (fields: string seq) =
    let builder = StringBuilder(tag)

    for field in fields do
        builder.Append('|').Append(field.Length).Append(':').Append(field) |> ignore

    builder.ToString()

exception private ExpressionIdentityTraversalFailed of string

type private ExpressionIdentityTraversal() =
    let activeLinks = HashSet<Expr ref>(HashIdentity.Reference)
    let generatedLocals = Dictionary<Stamp, int>()
    let mutable depth = 0

    member _.EnterNode() =
        // Expressions and decision trees can recurse into each other, so they share one depth limit.
        if depth >= 256 then
            raise (ExpressionIdentityTraversalFailed "Expression identity exceeded the supported nesting depth.")

        depth <- depth + 1

    member _.ExitNode() = depth <- depth - 1

    member _.EnterLink(expressionRef: Expr ref) =
        if not (activeLinks.Add expressionRef) then
            raise (ExpressionIdentityTraversalFailed "Expression identity encountered a cyclic link.")

    member _.ExitLink(expressionRef: Expr ref) =
        activeLinks.Remove expressionRef |> ignore

    // Names of compiler-generated locals can contain numbers that differ across compilations.
    member _.LocalIdentity(local: Val) =
        if local.IsCompilerGenerated then
            let ordinal =
                match generatedLocals.TryGetValue local.Stamp with
                | true, ordinal -> ordinal
                | _ ->
                    let ordinal = generatedLocals.Count
                    generatedLocals.Add(local.Stamp, ordinal)
                    ordinal

            identityNode "generated-local" [ string ordinal ]
        else
            identityNode "local" [ local.LogicalName ]

let private valIdentity denv (traversal: ExpressionIdentityTraversal) (vref: ValRef) =
    let stableName =
        match tryStableValReferenceIdentity vref with
        | ValueSome identity -> identity
        | ValueNone -> traversal.LocalIdentity vref.Deref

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
            traitInfo.SupportTypes |> Seq.map (tyToString denv) |> String.concat ","
            traitInfo.CompiledObjectAndArgumentTypes
            |> Seq.map (tyToString denv)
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

let private ilTypeReferenceIdentity (typeRef: ILTypeRef) =
    identityNode
        "type-reference"
        [
            ilScopeReferenceIdentity typeRef.Scope
            typeRef.Enclosing |> identityNode "enclosing"
            typeRef.Name
        ]

let rec private ilTypeIdentity ilType =
    let typeSpecificationIdentity (typeSpec: ILTypeSpec) =
        identityNode
            "type-specification"
            [
                ilTypeReferenceIdentity typeSpec.TypeRef
                typeSpec.GenericArgs
                |> Seq.map ilTypeIdentity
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
                bounds |> Seq.map boundIdentity |> identityNode "bounds"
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
                signature.ArgTypes |> Seq.map ilTypeIdentity |> identityNode "arguments"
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

let private ilMethodReferenceIdentity (methodRef: ILMethodRef) =
    identityNode
        "method-reference"
        [
            ilTypeReferenceIdentity methodRef.DeclaringTypeRef
            ilCallingConventionIdentity methodRef.CallingConv
            string methodRef.GenericArity
            methodRef.Name
            methodRef.ArgTypes |> Seq.map ilTypeIdentity |> identityNode "arguments"
            ilTypeIdentity methodRef.ReturnType
        ]

// Source locations can move between snapshots even when the expressions stay the same.
let private opIdentity denv traversal (op: TOp) =
    let tyconName = compiledTyconName

    let caseName (caseRef: UnionCaseRef) =
        $"{tyconName caseRef.TyconRef}.{caseRef.CaseName}"

    let types tys =
        tys |> Seq.map (tyToString denv) |> String.concat ","

    match op with
    | TOp.UnionCase caseRef -> identityNode "union-case" [ caseName caseRef ]
    | TOp.ExnConstr typeRef -> identityNode "exn" [ tyconName typeRef ]
    | TOp.Tuple tupleInfo -> identityNode "tuple" [ string (evalTupInfoIsStruct tupleInfo) ]
    | TOp.AnonRecd info -> identityNode "anon-record" [ info.ILTypeRef.FullName; String.concat "," info.SortedNames ]
    | TOp.AnonRecdGet(info, index) ->
        identityNode "anon-record-get" [ info.ILTypeRef.FullName; String.concat "," info.SortedNames; string index ]
    | TOp.Array -> "array"
    | TOp.Bytes bytes -> identityNode "bytes" [ BitConverter.ToString bytes ]
    | TOp.UInt16s values -> identityNode "uint16s" [ values |> Seq.map string |> String.concat "," ]
    | TOp.While(_, marker) -> identityNode "while" [ string marker ]
    | TOp.IntegerForLoop(_, _, style) -> identityNode "for" [ string style ]
    | TOp.TryWith _ -> "try-with"
    | TOp.TryFinally _ -> "try-finally"
    | TOp.Recd(info, typeRef) -> identityNode "record" [ string info; tyconName typeRef ]
    | TOp.ValFieldSet fieldRef -> identityNode "field-set" [ tyconName fieldRef.TyconRef; fieldRef.FieldName ]
    | TOp.ValFieldGet fieldRef -> identityNode "field-get" [ tyconName fieldRef.TyconRef; fieldRef.FieldName ]
    | TOp.ValFieldGetAddr(fieldRef, isReadonly) ->
        identityNode "field-address" [ tyconName fieldRef.TyconRef; fieldRef.FieldName; string isReadonly ]
    | TOp.UnionCaseTagGet typeRef -> identityNode "union-tag" [ tyconName typeRef ]
    | TOp.UnionCaseProof caseRef -> identityNode "union-proof" [ caseName caseRef ]
    | TOp.UnionCaseFieldGet(caseRef, index) -> identityNode "union-field-get" [ caseName caseRef; string index ]
    | TOp.UnionCaseFieldGetAddr(caseRef, index, isReadonly) ->
        identityNode "union-field-address" [ caseName caseRef; string index; string isReadonly ]
    | TOp.UnionCaseFieldSet(caseRef, index) -> identityNode "union-field-set" [ caseName caseRef; string index ]
    | TOp.ExnFieldGet(typeRef, index) -> identityNode "exn-field-get" [ tyconName typeRef; string index ]
    | TOp.ExnFieldSet(typeRef, index) -> identityNode "exn-field-set" [ tyconName typeRef; string index ]
    | TOp.TupleFieldGet(tupleInfo, index) -> identityNode "tuple-field-get" [ string (evalTupInfoIsStruct tupleInfo); string index ]
    | TOp.ILAsm(instructions, returnTypes) -> identityNode "il" [ instructions |> Seq.map string |> String.concat ";"; types returnTypes ]
    | TOp.RefAddrGet isReadonly -> identityNode "ref-address" [ string isReadonly ]
    | TOp.Coerce -> "coerce"
    | TOp.Reraise -> "reraise"
    | TOp.Return -> "return"
    | TOp.Goto label -> identityNode "goto" [ string label ]
    | TOp.Label label -> identityNode "label" [ string label ]
    | TOp.TraitCall traitInfo -> traitIdentity denv traitInfo
    | TOp.LValueOp(operation, vref) -> identityNode "lvalue" [ string operation; valIdentity denv traversal vref ]
    // Runtime-async lowering exposes this storage under a source-level debug name.
    | TOp.DebugLocalScope(vref, name) -> identityNode "debug-local-scope" [ valIdentity denv traversal vref; name ]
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
        identityNode
            "il-call"
            [
                string isVirtual
                string isProtected
                string isStruct
                string isCtor
                string valUseFlag
                string isProperty
                string noTailCall
                ilMethodReferenceIdentity methodRef
                types enclosingTypeArgs
                types methodTypeArgs
                types returnTypes
            ]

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

// The length of a last-child chain does not count toward the depth limit.
and private exprChainIdentity denv traversal (chain: ResizeArray<string>) (expr: Expr) =
    let recurse = exprIdentityCore denv traversal

    let expressions values =
        values |> Seq.map recurse |> identityNode "exprs"

    let types values =
        values |> Seq.map (tyToString denv) |> identityNode "types"

    match expr with
    | Expr.Const(value, _, ty) -> identityNode "const" [ constDigest value; tyToString denv ty ]
    | Expr.Val(vref, _, _) -> valIdentity denv traversal vref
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
            |> Seq.map (fun parameter -> identityNode "parameter" [ traversal.LocalIdentity parameter; tyToString denv parameter.Type ])
            |> identityNode "parameters"

        chain.Add(identityNode "lambda" [ parameterIdentity ])
        exprChainIdentity denv traversal chain rest
    | Expr.TyLambda(_, typeParameters, body, _, _) ->
        identityNode
            "type-lambda"
            [
                typeParameters |> Seq.map _.DisplayName |> identityNode "type-parameters"
                recurse body
            ]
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
                        |> Seq.map (fun value -> identityNode "bound" [ traversal.LocalIdentity value; tyToString denv value.Type ])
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
        chain.Add(identityNode "op" [ opIdentity denv traversal op; types typeArgs; expressions argsFront ])
        exprChainIdentity denv traversal chain rest
    | Expr.Op(op, typeArgs, args, _) -> identityNode "op" [ opIdentity denv traversal op; types typeArgs; expressions args ]
    | Expr.Obj(_, objectType, baseValue, ctorCall, overrides, interfaceImpls, _) ->
        let methodIdentity (TObjExprMethod(slotSignature, attributes, typeParameters, parameters, body, _)) =
            identityNode
                "object-method"
                [
                    slotSignatureIdentityCore denv traversal slotSignature
                    attributes
                    |> Seq.map (attribIdentityCore denv traversal)
                    |> identityNode "attributes"
                    typeParameters |> Seq.map _.DisplayName |> identityNode "type-parameters"
                    parameters
                    |> Seq.concat
                    |> Seq.map (fun parameter ->
                        identityNode "parameter" [ traversal.LocalIdentity parameter; tyToString denv parameter.Type ])
                    |> identityNode "parameters"
                    recurse body
                ]

        identityNode
            "object"
            [
                tyToString denv objectType
                baseValue
                |> Option.map (mkLocalValRef >> valIdentity denv traversal)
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
                typeParameters |> Seq.map _.DisplayName |> identityNode "type-parameters"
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
            traversal.LocalIdentity var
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
    | DecisionTreeTest.ActivePatternCase(activePatternExpr, resultTypes, returnKind, activePatternIdentity, index, info) ->
        identityNode
            "test-active-pattern"
            [
                exprIdentityCore denv traversal activePatternExpr
                resultTypes |> Seq.map (tyToString denv) |> identityNode "result-types"
                string returnKind
                activePatternIdentity
                |> Option.map (fun (vref, typeArgs) ->
                    identityNode
                        "active-pattern-value"
                        [
                            valIdentity denv traversal vref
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
        | AttribKind.FSAttrib valueRef -> identityNode "fs-attribute" [ valIdentity denv traversal valueRef ]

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

// IlxGen.GenGenericParams skips erased parameters.
let private typarMetadataIdentity denv (typars: Typar list) =
    typars
    |> Seq.filter (fun typar -> not typar.IsErased)
    |> Seq.map (fun typar ->
        identityNode
            "type-parameter"
            [
                typar.ILName |> Option.defaultValue typar.Name
                typar.Attribs |> Seq.map (attribIdentity denv) |> identityNode "attributes"
            ])
    |> identityNode "type-parameters"

type private BindingSnapshot =
    {
        Symbol: SymbolId
        InlineInfo: ValInline
        SignatureText: string
        ConstraintsText: string
        MetadataText: string
        BodyIdentity: string
        IsSynthesized: bool
        IsOneTimeInitializer: bool
        IsConstantModuleValue: bool
        ContainingEntity: string voption
    }

type private ClassFields =
    {
        Layout: string
        Fields: struct (string * SymbolId) list
        ConstructorValues: Set<string>
    }

type private EntitySnapshot =
    {
        Symbol: SymbolId
        RepresentationHash: int
        RepresentationText: string
        CompiledFullName: string voption
        ClassFields: ClassFields voption
    }

[<Struct>]
type private FileSnapshot =
    {
        Bindings: Map<string, BindingSnapshot list>
        Entities: Map<string, EntitySnapshot>
        // Startup actions and one-time initializers execute in declaration order.
        ModuleActions: struct (string list * string) list
    }

let private symbolId path logicalName stamp kind memberKind isSynthesized compiledName totalArgCount genericArity =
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
    }

let private bindingKey (snapshot: BindingSnapshot) =
    let entityKey = snapshot.ContainingEntity |> ValueOption.defaultValue ""

    let memberKind =
        snapshot.Symbol.MemberKind |> Option.map string |> Option.defaultValue ""

    let compiledName = snapshot.Symbol.CompiledName |> Option.defaultValue ""

    // A changed signature must stay in the same overload group to report a signature change.
    $"{snapshot.Symbol.QualifiedName}|entity={entityKey}|kind={memberKind}|compiled={compiledName}"

let private entityKey (snapshot: EntitySnapshot) = snapshot.Symbol.QualifiedName

let private tryGetMethodGenericArity (var: Val) =
    match var.ValReprInfo with
    | None -> None
    | Some valReprInfo ->
        let numEnclosingTypars = CountEnclosingTyparsOfActualParentOfVal var

        if
            var.Typars.Length = valReprInfo.NumTypars
            && numEnclosingTypars <= var.Typars.Length
        then
            var.Typars
            |> Seq.skip numEnclosingTypars
            |> Seq.filter (fun typeParameter -> not typeParameter.IsErased)
            |> Seq.length
            |> Some
        else
            Some(max 0 (valReprInfo.NumTypars - numEnclosingTypars))

let private parameterMetadataIdentity denv (var: Val) =
    let argumentIdentity (argument: ArgReprInfo) =
        identityNode
            "argument"
            [
                argument.Name
                |> Option.map (fun name -> identityNode "name" [ name.idText ])
                |> Option.defaultValue "unnamed"
                argument.Attribs.AsList()
                |> Seq.map (attribIdentity denv)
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
                |> Seq.map (Seq.map argumentIdentity >> identityNode "group")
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
            var.Attribs |> Seq.map (attribIdentity denv) |> identityNode "attributes"
            parameterMetadataIdentity denv var
            typarMetadataIdentity denv methodTypars
        ]

let private tryExtensionReceiverName (var: Val) expr =
    match var.MemberInfo with
    | Some memberInfo when var.IsExtensionMember && memberInfo.MemberFlags.IsInstance ->
        // IlxGen.GenParams falls back to the implementation binder for unnamed signature arguments.
        let rec receiverName expr =
            match stripDebugPoints expr with
            | Expr.TyLambda(_, _, body, _, _)
            | Expr.TyChoose(_, body, _) -> receiverName body
            | Expr.Lambda(_, _, _, receiver :: _, _, _, _) -> ValueSome receiver.LogicalName
            | _ -> ValueNone

        receiverName expr
    | _ -> ValueNone

let private constructorValues (bindings: ModuleOrNamespaceBinding list) =
    let folder =
        { ExprFolder0 with
            valBindingSiteIntercept = fun names (_, var: Val) -> Set.add var.LogicalName names
        }

    let rec collect names expr =
        match stripDebugPoints expr with
        | Expr.TyLambda(_, _, body, _, _) -> collect names body
        | Expr.Lambda(_, _, _, parameters, body, _, _) ->
            collect
                (parameters
                 |> List.fold (fun names (var: Val) -> Set.add var.LogicalName names) names)
                body
        | body -> FoldExpr folder names body

    bindings
    |> List.choose (fun binding ->
        match binding with
        | ModuleOrNamespaceBinding.Binding(TBind(var, expr, _)) when var.IsIncrClassConstructor && var.IsMember ->
            Some(var.MemberApparentEntity.Stamp, collect Set.empty expr)
        | _ -> None)
    |> Map.ofList

let rec private snapshotModuleBinding g denv (path: string list) (snapshots: FileSnapshot) binding =
    match binding with
    | ModuleOrNamespaceBinding.Binding b -> addBinding path (snapshotBinding g denv path b) snapshots
    | ModuleOrNamespaceBinding.Module(moduleEntity, contents) ->
        let snapshots =
            if moduleEntity.IsModule then
                let snapshot = snapshotTycon denv path Set.empty moduleEntity

                // A module and a type can share a name within one scope.
                { snapshots with
                    Entities = Map.add (entityKey snapshot + "|module") snapshot snapshots.Entities
                }
            else
                snapshots

        snapshotModuleContents g denv [ yield! path; moduleEntity.LogicalName ] snapshots contents

and private snapshotModuleContents g denv path snapshots contents =
    match contents with
    | ModuleOrNamespaceContents.TMDefs defs -> (snapshots, defs) ||> List.fold (snapshotModuleContents g denv path)
    | ModuleOrNamespaceContents.TMDefLet(binding, _) -> addBinding path (snapshotBinding g denv path binding) snapshots
    | ModuleOrNamespaceContents.TMDefRec(_, _, tycons, moduleBindings, _) ->
        let snapshots =
            List.fold (snapshotModuleBinding g denv path) snapshots moduleBindings

        let constructorValues = constructorValues moduleBindings

        let entitiesWithTypes =
            (snapshots.Entities, tycons)
            ||> List.fold (fun acc tycon ->
                let values = constructorValues.TryFind tycon.Stamp |> Option.defaultValue Set.empty

                let snapshot = snapshotTycon denv path values tycon
                Map.add (entityKey snapshot) snapshot acc)

        { snapshots with
            Entities = entitiesWithTypes
        }
    | ModuleOrNamespaceContents.TMDefDo(expr, _) ->
        { snapshots with
            ModuleActions = struct (path, exprIdentity denv expr) :: snapshots.ModuleActions
        }
    | ModuleOrNamespaceContents.TMDefOpens _ -> snapshots

and private tryGetContainingEntityFullName (var: Val) =
    match var.MemberInfo with
    | Some memberInfo ->
        try
            let owner =
                if var.IsExtensionMember then
                    (mkLocalValRef var).DeclaringEntity
                else
                    memberInfo.ApparentEnclosingEntity

            ValueSome owner.CompiledRepresentationForNamedType.FullName
        with RecoverableException _ ->
            ValueNone
    | None -> ValueNone

and private snapshotBinding g denv path (TBind(var, expr, _)) =
    let signature = tyToString denv var.Type
    let constraints = typarConstraintsDigest denv var.Typars
    let containingEntity = tryGetContainingEntityFullName var
    let memberKind = memberKindOfVal var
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
            if isInstanceMember then
                max 0 (info.TotalArgCount - 1)
            else
                info.TotalArgCount)

    let genericArity = tryGetMethodGenericArity var
    let bodyIdentity = exprIdentity denv expr

    let isModuleValue = IsCompiledAsStaticProperty g var

    {
        Symbol =
            symbolId
                path
                var.LogicalName
                var.Stamp
                SymbolKind.Value
                (ValueOption.toOption memberKind)
                var.IsCompilerGenerated
                compiledName
                totalArgCount
                genericArity
        InlineInfo = var.InlineInfo
        SignatureText = signature
        ConstraintsText = constraints
        MetadataText =
            identityNode
                "binding-metadata"
                [
                    bindingMetadataIdentity denv var
                    tryExtensionReceiverName var expr |> ValueOption.defaultValue "none"
                ]
        BodyIdentity = bodyIdentity
        IsSynthesized = var.IsCompilerGenerated
        IsOneTimeInitializer = isModuleValue || var.IsClassConstructor
        IsConstantModuleValue =
            isModuleValue
            && (match stripDebugPoints expr with
                | Expr.Const _ -> true
                | _ -> false)
        ContainingEntity = containingEntity
    }

and private snapshotTycon denv path (constructorValues: Set<string>) (tycon: Tycon) =
    let fieldText (field: RecdField) =
        let sb = StringBuilder()

        sb
            .Append("|field:")
            .Append(field.LogicalName)
            .Append(",compiled=")
            .Append(ComputeFieldName tycon field)
            .Append("[")
            .Append(field.Accessibility.AsILMemberAccess().ToString())
            .Append(",static=")
            .Append(field.IsStatic)
            .Append(",mutable=")
            .Append(field.IsMutable)
            .Append(",volatile=")
            .Append(field.IsVolatile)
            .Append(",field-attributes=")
            .Append(field.FieldAttribs |> Seq.map (attribIdentity denv) |> identityNode "attributes")
            .Append(",property-attributes=")
            .Append(
                field.PropertyAttribs
                |> Seq.map (attribIdentity denv)
                |> identityNode "attributes"
            )
            .Append("]")
        |> ignore

        sb.Append("=").Append(tyToString denv field.FormalType) |> ignore

        field.LiteralValue
        |> Option.iter (fun value -> sb.Append("[literal:").Append(constDigest value).Append("]") |> ignore)

        sb.ToString()

    let representation (includeField: RecdField -> bool) =
        let sb = StringBuilder()
        sb.Append("kind:").Append(tycon.TypeOrMeasureKind.ToString()) |> ignore

        sb.Append("|access:").Append(tycon.Accessibility.AsILTypeDefAccess().ToString())
        |> ignore

        sb.Append("|repr-access:").Append(tycon.TypeReprAccessibility.AsILTypeDefAccess().ToString())
        |> ignore

        sb.Append("|constraints:").Append(typarConstraintsDigest denv tycon.Typars)
        |> ignore

        // Abbreviations emit no type definition.
        if not tycon.IsTypeAbbrev then
            sb.Append("|type-parameters:").Append(typarMetadataIdentity denv tycon.Typars)
            |> ignore

        sb.Append("|attributes:").Append(tycon.Attribs |> Seq.map (attribIdentity denv) |> identityNode "attributes")
        |> ignore

        // A self identifier on the constructor adds a field that every instance member checks.
        if tycon.HasSelfReferentialConstructor then
            sb.Append("|self-referential-constructor") |> ignore

        // Abstract slots have no body binding.
        tycon.MembersOfFSharpTyconSorted
        |> Seq.filter _.IsDispatchSlot
        |> Seq.map (fun memberRef ->
            identityNode
                "slot"
                [
                    memberRef.CompiledName None
                    tyToString denv memberRef.Type
                    typarConstraintsDigest denv memberRef.Typars
                    bindingMetadataIdentity denv memberRef.Deref
                ])
        |> Seq.sort
        |> identityNode "slots"
        |> fun slots -> sb.Append("|slots:").Append(slots) |> ignore

        match tycon.TypeReprInfo with
        | TFSharpTyconRepr data ->
            sb.Append("|fs-kind:").Append(data.fsobjmodel_kind.ToString()) |> ignore

            match data.fsobjmodel_kind with
            | FSharpTyconKind.TFSharpUnion ->
                data.fsobjmodel_cases.UnionCasesAsList
                |> List.iter (fun case ->
                    sb
                        .Append("|case:")
                        .Append(case.LogicalName)
                        .Append("[")
                        .Append(case.Accessibility.AsILMemberAccess().ToString())
                        .Append(",attributes=")
                        .Append(case.Attribs |> Seq.map (attribIdentity denv) |> identityNode "attributes")
                        .Append("]")
                    |> ignore

                    case.FieldTable.FieldsByIndex
                    |> Array.iter (fun field ->
                        sb
                            .Append(":")
                            .Append(field.LogicalName)
                            .Append("[")
                            .Append(field.Accessibility.AsILMemberAccess().ToString())
                            .Append(",static=")
                            .Append(field.IsStatic)
                            .Append(",mutable=")
                            .Append(field.IsMutable)
                            .Append(",volatile=")
                            .Append(field.IsVolatile)
                            .Append(",field-attributes=")
                            .Append(field.FieldAttribs |> Seq.map (attribIdentity denv) |> identityNode "attributes")
                            .Append(",property-attributes=")
                            .Append(
                                field.PropertyAttribs
                                |> Seq.map (attribIdentity denv)
                                |> identityNode "attributes"
                            )
                            .Append("]=")
                            .Append(tyToString denv field.FormalType)
                        |> ignore))
            | FSharpTyconKind.TFSharpRecord
            | FSharpTyconKind.TFSharpStruct
            | FSharpTyconKind.TFSharpClass
            | FSharpTyconKind.TFSharpInterface
            | FSharpTyconKind.TFSharpEnum ->
                data.fsobjmodel_rfields.FieldsByIndex
                |> Array.iter (fun field ->
                    if includeField field then
                        sb.Append(fieldText field) |> ignore)
            | FSharpTyconKind.TFSharpDelegate slotSig -> sb.Append("|delegate:").Append(slotSignatureIdentity denv slotSig) |> ignore
        | TILObjectRepr(TILObjectReprData(_, _, definition)) -> sb.Append("|til:").Append(definition.Name) |> ignore
        | TAsmRepr ilTy -> sb.Append("|asm:").Append(ilTy.ToString()) |> ignore
        | TMeasureableRepr ty -> sb.Append("|measure:").Append(tyToString denv ty) |> ignore
#if !NO_TYPEPROVIDERS
        | TProvidedTypeRepr info -> sb.Append("|provided:").Append(string info.IsErased) |> ignore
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
                            tyToString denv field.FormalType
                            field.FieldAttribs
                            |> Seq.map (attribIdentity denv)
                            |> identityNode "field-attributes"
                            field.PropertyAttribs
                            |> Seq.map (attribIdentity denv)
                            |> identityNode "property-attributes"
                        ])
                |> identityNode "exception"
                |> fun representation -> sb.Append(representation) |> ignore
            | TExnAbbrevRepr target -> sb.Append("|exception-alias:").Append(compiledTyconName target) |> ignore
            | TExnAsmRepr target -> sb.Append("|exception-il:").Append(ilTypeReferenceIdentity target) |> ignore
            | TExnNone ->
                match tycon.TypeAbbrev with
                | Some target -> sb.Append("|abbreviation:").Append(tyToString denv target) |> ignore
                | None -> sb.Append("|norepr") |> ignore

        let superText =
            match tycon.TypeContents.tcaug_super with
            | Some ty -> tyToString denv ty
            | None -> ""

        sb.Append("|super:").Append(superText) |> ignore

        tycon.ImmediateInterfaceTypesOfFSharpTycon
        |> Seq.map (tyToString denv)
        |> Seq.sort
        |> Seq.iter (fun interfaceText -> sb.Append("|intf:").Append(interfaceText) |> ignore)

        sb.ToString()

    let compiledFullName =
        try
            ValueSome tycon.CompiledRepresentationForNamedType.FullName
        with RecoverableException _ ->
            ValueNone

    let reprText = representation (fun _ -> true)

    let hasLayoutAttribute =
        tycon.Attribs
        |> List.exists (fun (Attrib(typeRef, _, _, _, _, _, _)) ->
            compiledTyconName typeRef = "System.Runtime.InteropServices.StructLayoutAttribute")

    let classFields =
        match tycon.TypeReprInfo with
        | TFSharpTyconRepr data when data.fsobjmodel_kind.IsTFSharpClass && not hasLayoutAttribute ->
            ValueSome
                {
                    Layout = representation _.IsStatic
                    Fields =
                        [
                            for field in data.fsobjmodel_rfields.FieldsByIndex do
                                if not field.IsStatic then
                                    let symbol =
                                        symbolId
                                            [ yield! path; tycon.LogicalName ]
                                            field.LogicalName
                                            tycon.Stamp
                                            SymbolKind.Field
                                            None
                                            field.IsCompilerGenerated
                                            (Some(ComputeFieldName tycon field))
                                            None
                                            None

                                    struct (fieldText field, symbol)
                        ]
                    ConstructorValues = constructorValues
                }
        | _ -> ValueNone

    {
        Symbol = symbolId path tycon.LogicalName tycon.Stamp SymbolKind.Entity None false None None None
        RepresentationHash = stableHash reprText
        RepresentationText = reprText
        CompiledFullName = compiledFullName
        ClassFields = classFields
    }

and private addBinding path (snapshot: BindingSnapshot) (snapshots: FileSnapshot) =
    let key = bindingKey snapshot
    let existing = snapshots.Bindings |> Map.tryFind key |> Option.defaultValue []

    { snapshots with
        Bindings = snapshots.Bindings |> Map.add key (snapshot :: existing)
        ModuleActions =
            if snapshot.IsOneTimeInitializer then
                struct (path, identityNode "initializer" [ key ]) :: snapshots.ModuleActions
            else
                snapshots.ModuleActions
    }

let private collectSnapshots g denv (CheckedImplFile(qualifiedNameOfFile = qual; contents = contents)) =
    let initialPath = [ qual.Text ]

    snapshotModuleContents
        g
        denv
        initialPath
        {
            Bindings = Map.empty
            Entities = Map.empty
            ModuleActions = []
        }
        contents

let private semanticEdit (snapshot: BindingSnapshot) kind baselineHash updatedHash : SemanticEdit =
    {
        Symbol = snapshot.Symbol
        Kind = kind
        BaselineHash = baselineHash
        UpdatedHash = updatedHash
        IsSynthesized = snapshot.IsSynthesized
        ContainingEntity = ValueOption.toOption snapshot.ContainingEntity
    }

let private compareMatchedBinding (baseline: BindingSnapshot) (updated: BindingSnapshot) : Choice<SemanticEdit voption, RudeEdit> =
    if baseline.SignatureText <> updated.SignatureText then
        Choice2Of2
            {
                Symbol = Some baseline.Symbol
                Kind = RudeEditKind.SignatureChange
                Message = $"Signature changed from '{baseline.SignatureText}' to '{updated.SignatureText}'."
            }
    elif baseline.ConstraintsText <> updated.ConstraintsText then
        Choice2Of2
            {
                Symbol = Some baseline.Symbol
                Kind = RudeEditKind.SignatureChange
                Message = $"Type parameter constraints changed from '{baseline.ConstraintsText}' to '{updated.ConstraintsText}'."
            }
    elif baseline.MetadataText <> updated.MetadataText then
        Choice2Of2
            {
                Symbol = Some baseline.Symbol
                Kind = RudeEditKind.SignatureChange
                Message = "Metadata-affecting declaration flags changed."
            }
    elif baseline.InlineInfo <> updated.InlineInfo then
        Choice2Of2
            {
                Symbol = Some baseline.Symbol
                Kind = RudeEditKind.InlineChange
                Message = "Inline annotation changed."
            }
    elif baseline.BodyIdentity = updated.BodyIdentity then
        Choice1Of2 ValueNone
    elif baseline.InlineInfo.ShouldInline then
        Choice2Of2
            {
                Symbol = Some baseline.Symbol
                Kind = RudeEditKind.InlineChange
                Message = "An inline body changed. Callers can retain the previous body until restart."
            }
    elif baseline.IsOneTimeInitializer then
        Choice2Of2
            {
                Symbol = Some baseline.Symbol
                Kind = RudeEditKind.Unsupported
                Message = "An initializer that already ran cannot be reapplied."
            }
    else
        // Use hashes only for diagnostics. Collisions can hide body changes.
        let baselineHash = stableHash baseline.BodyIdentity
        let updatedHash = stableHash updated.BodyIdentity
        Choice1Of2(ValueSome(semanticEdit baseline SemanticEditKind.MethodBody (Some baselineHash) (Some updatedHash)))

[<Struct>]
type private ExactBindingMatch =
    {
        Match: BindingSnapshot
        Remaining: BindingSnapshot list
    }

[<Struct>]
type private BindingMatches =
    {
        Pairs: struct (BindingSnapshot * BindingSnapshot) list
        UnmatchedBaseline: BindingSnapshot list
        UnmatchedUpdated: BindingSnapshot list
    }

[<Struct>]
type private BindingComparison =
    {
        SemanticEdits: ResizeArray<SemanticEdit>
        RudeEdits: ResizeArray<RudeEdit>
    }

let private compareBindingLists (baseline: BindingSnapshot list) (updated: BindingSnapshot list) : BindingComparison =
    let edits = ResizeArray<SemanticEdit>()
    let rude = ResizeArray<RudeEdit>()

    let addComparison baselineSnapshot updatedSnapshot =
        match compareMatchedBinding baselineSnapshot updatedSnapshot with
        | Choice1Of2(ValueSome edit) -> edits.Add edit
        | Choice1Of2 ValueNone -> ()
        | Choice2Of2 rudeEdit -> rude.Add rudeEdit

    let addRemoved (removed: BindingSnapshot) =
        rude.Add
            {
                Symbol = Some removed.Symbol
                Kind = RudeEditKind.DeclarationRemoved
                Message = "Declaration removed."
            }

    let addAdded (added: BindingSnapshot) =
        rude.Add
            {
                Symbol = Some added.Symbol
                Kind = RudeEditKind.DeclarationAdded
                Message = "An added declaration requires a restart."
            }

    let rec tryTakeExact signature skipped candidates =
        match candidates with
        | [] -> ValueNone
        | candidate :: tail when candidate.SignatureText = signature ->
            ValueSome
                {
                    Match = candidate
                    Remaining = List.fold (fun rest item -> item :: rest) tail skipped
                }
        | candidate :: tail -> tryTakeExact signature (candidate :: skipped) tail

    // Match exact signatures first so a removed overload cannot shift unrelated pairs.
    let matches =
        ({
            Pairs = []
            UnmatchedBaseline = []
            UnmatchedUpdated = updated
         },
         baseline)
        ||> List.fold (fun state baselineSnapshot ->
            match tryTakeExact baselineSnapshot.SignatureText [] state.UnmatchedUpdated with
            | ValueSome matched ->
                {
                    Pairs = struct (baselineSnapshot, matched.Match) :: state.Pairs
                    UnmatchedBaseline = state.UnmatchedBaseline
                    UnmatchedUpdated = matched.Remaining
                }
            | ValueNone ->
                {
                    Pairs = state.Pairs
                    UnmatchedBaseline = baselineSnapshot :: state.UnmatchedBaseline
                    UnmatchedUpdated = state.UnmatchedUpdated
                })

    matches.Pairs
    |> List.iter (fun (struct (baselineSnapshot, updatedSnapshot)) -> addComparison baselineSnapshot updatedSnapshot)

    let unmatchedBaseline =
        matches.UnmatchedBaseline
        |> List.sortBy (fun snapshot -> struct (snapshot.SignatureText, snapshot.Symbol.LogicalName))

    let unmatchedUpdated =
        matches.UnmatchedUpdated
        |> List.sortBy (fun snapshot -> struct (snapshot.SignatureText, snapshot.Symbol.LogicalName))

    if unmatchedBaseline.Length = unmatchedUpdated.Length then
        List.iter2 addComparison unmatchedBaseline unmatchedUpdated
    else
        unmatchedBaseline |> List.iter addRemoved
        unmatchedUpdated |> List.iter addAdded

    {
        SemanticEdits = edits
        RudeEdits = rude
    }

let private compareBindings (baseline: Map<string, BindingSnapshot list>) (updated: Map<string, BindingSnapshot list>) : BindingComparison =
    let edits = ResizeArray<SemanticEdit>()
    let rude = ResizeArray<RudeEdit>()
    let matchedUpdatedKeys = HashSet<string>(StringComparer.Ordinal)

    for KeyValue(key, baselineList) in baseline do
        match Map.tryFind key updated with
        | Some updatedList ->
            matchedUpdatedKeys.Add key |> ignore
            let result = compareBindingLists baselineList updatedList
            edits.AddRange result.SemanticEdits
            rude.AddRange result.RudeEdits
        | None ->
            baselineList
            |> List.iter (fun removed ->
                rude.Add
                    {
                        Symbol = Some removed.Symbol
                        Kind = RudeEditKind.DeclarationRemoved
                        Message = "Declaration removed."
                    })

    for KeyValue(key, updatedList) in updated do
        if not (matchedUpdatedKeys.Contains key) then
            updatedList
            |> List.iter (fun added ->
                rude.Add
                    {
                        Symbol = Some added.Symbol
                        Kind = RudeEditKind.DeclarationAdded
                        Message = "An added declaration requires a restart."
                    })

    {
        SemanticEdits = edits
        RudeEdits = rude
    }

let private addedInstanceFields (baseline: EntitySnapshot) (updated: EntitySnapshot) =
    match baseline.ClassFields, updated.ClassFields with
    | ValueSome baselineClass, ValueSome updatedClass when baselineClass.Layout = updatedClass.Layout ->
        let baselineFields = baselineClass.Fields |> List.map (fun struct (text, _) -> text)

        let held = HashSet(baselineFields, StringComparer.Ordinal)

        let kept, added =
            updatedClass.Fields
            |> List.partition (fun struct (text, _) -> held.Contains text)

        if
            not added.IsEmpty
            && held.Count = baselineFields.Length
            && (kept |> List.map (fun struct (text, _) -> text)) = baselineFields
        then
            ValueSome(added |> List.map (fun struct (_, symbol) -> symbol))
        else
            ValueNone
    | _ -> ValueNone

// The compiler can append an @ suffix to the field name when the value name is already taken.
let private capturedConstructorValue (baseline: EntitySnapshot) (field: SymbolId) =
    match baseline.ClassFields with
    | ValueSome baselineClass when field.IsSynthesized ->
        baselineClass.ConstructorValues
        |> Seq.tryFind (fun name ->
            field.LogicalName = name
            || field.LogicalName.StartsWith(name + "@", StringComparison.Ordinal))
        |> ValueOption.ofOption
    | _ -> ValueNone

let private compareEntities (baseline: Map<string, EntitySnapshot>) (updated: Map<string, EntitySnapshot>) =
    let rude = ResizeArray<RudeEdit>()

    for KeyValue(key, baselineEntity) in baseline do
        match Map.tryFind key updated with
        | Some updatedEntity ->
            if baselineEntity.RepresentationText <> updatedEntity.RepresentationText then
                match addedInstanceFields baselineEntity updatedEntity with
                | ValueSome added ->
                    for symbol in added do
                        rude.Add(
                            match capturedConstructorValue baselineEntity symbol with
                            | ValueSome value ->
                                {
                                    Symbol = Some symbol
                                    Kind = RudeEditKind.TypeLayoutChange
                                    Message =
                                        $"The constructor already binds '{value}'. Instances built before the edit have the value, but not the field that a member now reads."
                                }
                            | ValueNone ->
                                {
                                    Symbol = Some symbol
                                    Kind = RudeEditKind.DeclarationAdded
                                    Message = "An instance field was added to an existing class."
                                }
                        )
                | ValueNone ->
                    rude.Add
                        {
                            Symbol = Some baselineEntity.Symbol
                            Kind = RudeEditKind.TypeLayoutChange
                            Message =
                                $"Type representation changed from '{baselineEntity.RepresentationText}' to '{updatedEntity.RepresentationText}'."
                        }
        | None ->
            rude.Add
                {
                    Symbol = Some baselineEntity.Symbol
                    Kind = RudeEditKind.DeclarationRemoved
                    Message = "Type declaration removed."
                }

    for KeyValue(key, updatedEntity) in updated do
        if not (Map.containsKey key baseline) then
            rude.Add
                {
                    Symbol = Some updatedEntity.Symbol
                    Kind = RudeEditKind.DeclarationAdded
                    Message = "An added type or module requires a restart."
                }

    rude

// Once the runtime initializes a class, new module values start with their default values.
let private initializesOnlyAddedValues (baseline: FileSnapshot) (updated: FileSnapshot) =
    let addedInitializers =
        updated.Bindings
        |> Seq.collect (fun (KeyValue(key, snapshots)) ->
            if baseline.Bindings.ContainsKey key then
                Seq.empty
            else
                snapshots
                |> Seq.filter _.IsConstantModuleValue
                |> Seq.map (fun _ -> identityNode "initializer" [ key ]))
        |> fun actions -> HashSet(actions, StringComparer.Ordinal)

    updated.ModuleActions
    |> List.filter (fun struct (_, action) -> not (addedInitializers.Contains action))
    |> (=) baseline.ModuleActions

/// Compares checked files without code emission. Identity resolution propagates cancellation.
let diffImplementationFile (g: TcGlobals) (baseline: CheckedImplFile) (updated: CheckedImplFile) : TypedTreeDiffResult =
    if obj.ReferenceEquals(baseline, updated) then
        emptyDiff
    else
        try
            let denv = DisplayEnv.Empty g
            let baselineSnapshots = collectSnapshots g denv baseline
            let updatedSnapshots = collectSnapshots g denv updated

            let bindingDiff =
                compareBindings baselineSnapshots.Bindings updatedSnapshots.Bindings

            let entityRudeEdits =
                compareEntities baselineSnapshots.Entities updatedSnapshots.Entities

            {
                SemanticEdits = List.ofSeq bindingDiff.SemanticEdits
                RudeEdits =
                    [
                        yield! bindingDiff.RudeEdits
                        yield! entityRudeEdits
                        if
                            baselineSnapshots.ModuleActions <> updatedSnapshots.ModuleActions
                            && not (initializesOnlyAddedValues baselineSnapshots updatedSnapshots)
                        then
                            yield
                                {
                                    Symbol = None
                                    Kind = RudeEditKind.Unsupported
                                    Message = "Module initialization actions cannot be reapplied."
                                }
                    ]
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
            }
