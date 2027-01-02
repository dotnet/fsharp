// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// Logic associated with checking "ObsoleteAttribute" and other attributes
/// on items from name resolution
module internal FSharp.Compiler.AttributeChecking

open System
open System.Collections.Generic
open System.ComponentModel
open FSharp.Compiler.Text.Range
open Internal.Utilities.Library
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.Import
open FSharp.Compiler.Infos
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeOps
open FSharp.Compiler.TypeHierarchy

#if !NO_TYPEPROVIDERS
open FSharp.Compiler.TypeProviders
open FSharp.Core.CompilerServices
#endif

let fail() = failwith "This custom attribute has an argument that cannot yet be converted using this API"

let rec private evalILAttribElem elem =
    match elem with
    | ILAttribElem.String (Some x) -> box x
    | ILAttribElem.String None -> null
    | ILAttribElem.Bool x -> box x
    | ILAttribElem.Char x -> box x
    | ILAttribElem.SByte x -> box x
    | ILAttribElem.Int16 x -> box x
    | ILAttribElem.Int32 x -> box x
    | ILAttribElem.Int64 x -> box x
    | ILAttribElem.Byte x -> box x
    | ILAttribElem.UInt16 x -> box x
    | ILAttribElem.UInt32 x -> box x
    | ILAttribElem.UInt64 x -> box x
    | ILAttribElem.Single x -> box x
    | ILAttribElem.Double x -> box x
    | ILAttribElem.Null -> null
    | ILAttribElem.Array (_, a) -> box [| for i in a -> evalILAttribElem i |]
    // An enum value: evaluate to its underlying integer value (the enum type itself is not materialized here).
    | ILAttribElem.Enum (_, value) -> evalILAttribElem value
    // TODO: typeof<..> in attribute values
    | ILAttribElem.Type (Some _t) -> fail()
    | ILAttribElem.Type None -> null
    | ILAttribElem.TypeRef (Some _t) -> fail()
    | ILAttribElem.TypeRef None -> null

let rec private evalFSharpAttribArg g attribExpr =
    match stripDebugPoints attribExpr with
    | Expr.Const (c, _, _) ->
        match c with
        | Const.Bool b -> box b
        | Const.SByte i -> box i
        | Const.Int16 i -> box  i
        | Const.Int32 i -> box i
        | Const.Int64 i -> box i
        | Const.Byte i -> box i
        | Const.UInt16 i -> box i
        | Const.UInt32 i -> box i
        | Const.UInt64 i -> box i
        | Const.Single i -> box i
        | Const.Double i -> box i
        | Const.Char i -> box i
        | Const.Zero -> null
        | Const.String s ->  box s
        | _ -> fail()
    | Expr.Op (TOp.Array, _, a, _) -> box [| for i in a -> evalFSharpAttribArg g i |]
    | TypeOfExpr g ty -> box ty
    // TODO: | TypeDefOfExpr g ty
    | _ -> fail()

type AttribInfo =
    | FSAttribInfo of TcGlobals * Attrib
    | ILAttribInfo of TcGlobals * ImportMap * ILScopeRef * ILAttribute * range

    member x.Range =
         match x with
         | FSAttribInfo(_, attrib) -> attrib.Range
         | ILAttribInfo (_, _, _, _, m) -> m

    member x.TyconRef =
         match x with
         | FSAttribInfo(_g, Attrib(tcref, _, _, _, _, _, _)) -> tcref
         | ILAttribInfo (g, amap, scoref, a, m) ->
             // We are skipping nullness check here because this reference is an attribute usage, nullness does not apply.
             let ty = RescopeAndImportILTypeSkipNullness scoref amap m [] a.Method.DeclaringType
             tcrefOfAppTy g ty

    member x.ConstructorArguments =
         match x with
         | FSAttribInfo(g, Attrib(_, _, unnamedArgs, _, _, _, _)) ->
             unnamedArgs
             |> List.map (fun (AttribExpr(origExpr, evaluatedExpr)) ->
                    let ty = tyOfExpr g origExpr
                    let obj = evalFSharpAttribArg g evaluatedExpr
                    ty, obj)
         | ILAttribInfo (_g, amap, scoref, cattr, m) ->
              let params_, _args = decodeILAttribData cattr
              [ for argTy, arg in Seq.zip cattr.Method.FormalArgTypes params_ ->
                    // We are skipping nullness check here because this reference is an attribute usage, nullness does not apply.
                    let ty = RescopeAndImportILTypeSkipNullness scoref amap m [] argTy
                    let obj = evalILAttribElem arg
                    ty, obj ]

    member x.NamedArguments =
         match x with
         | FSAttribInfo(g, Attrib(_, _, _, namedArgs, _, _, _)) ->
             namedArgs
             |> List.map (fun (AttribNamedArg(nm, _, isField, AttribExpr(origExpr, evaluatedExpr))) ->
                    let ty = tyOfExpr g origExpr
                    let obj = evalFSharpAttribArg g evaluatedExpr
                    ty, nm, isField, obj)
         | ILAttribInfo (_g, amap, scoref, cattr, m) ->
              let _params_, namedArgs = decodeILAttribData cattr
              [ for nm, argTy, isProp, arg in namedArgs ->
                    // We are skipping nullness check here because this reference is an attribute usage, nullness does not apply.
                    let ty = RescopeAndImportILTypeSkipNullness scoref amap m [] argTy
                    let obj = evalILAttribElem arg
                    let isField = not isProp
                    ty, nm, isField, obj ]


/// Check custom attributes. This is particularly messy because custom attributes come in in three different
/// formats.
let AttribInfosOfIL g amap scoref m (attribs: ILAttributes) =
    attribs.AsList()  |> List.map (fun a -> ILAttribInfo (g, amap, scoref, a, m))

let AttribInfosOfFS g attribs =
    attribs |> List.map (fun a -> FSAttribInfo (g, a))

let GetAttribInfosOfEntity g amap m (tcref:TyconRef) =
    match metadataOfTycon tcref.Deref with
#if !NO_TYPEPROVIDERS
    // TODO: provided attributes
    | ProvidedTypeMetadata _info -> []
        //let provAttribs = info.ProvidedType.PApply((fun a -> (a :> IProvidedCustomAttributeProvider)), m)
        //match provAttribs.PUntaint((fun a -> a. .GetAttributeConstructorArgs(provAttribs.TypeProvider.PUntaintNoFailure(id), atref.FullName)), m) with
        //| Some args -> f3 args
        //| None -> None
#endif
    | ILTypeMetadata (TILObjectReprData(scoref, _, tdef)) ->
        tdef.CustomAttrs |> AttribInfosOfIL g amap scoref m
    | FSharpOrArrayOrByrefOrTupleOrExnTypeMetadata ->
        tcref.Attribs |> List.map (fun a -> FSAttribInfo (g, a))


let rec GetAttribInfosOfMethod amap m minfo =
    match minfo with
    | ILMeth (g, ilminfo, _) -> ilminfo.RawMetadata.CustomAttrs  |> AttribInfosOfIL g amap ilminfo.MetadataScope m
    | FSMeth (g, _, vref, _) -> vref.Attribs |> AttribInfosOfFS g
    | MethInfoWithModifiedReturnType(mi,_) -> GetAttribInfosOfMethod amap m mi
    | DefaultStructCtor _ -> []
    | RecdCtor _ -> []
#if !NO_TYPEPROVIDERS
    // TODO: provided attributes
    | ProvidedMeth (_, _mi, _, _m) ->
            []

#endif

let GetAttribInfosOfProp amap m pinfo =
    match pinfo with
    | ILProp ilpinfo -> ilpinfo.RawMetadata.CustomAttrs |> AttribInfosOfIL ilpinfo.TcGlobals amap ilpinfo.ILTypeInfo.ILScopeRef m
    | FSProp(g, _, Some vref, _)
    | FSProp(g, _, _, Some vref) -> vref.Attribs |> AttribInfosOfFS g
    | FSProp _ -> failwith "GetAttribInfosOfProp: unreachable"
#if !NO_TYPEPROVIDERS
    // TODO: provided attributes
    | ProvidedProp _ ->  []
#endif

let GetAttribInfosOfEvent amap m einfo =
    match einfo with
    | ILEvent ileinfo -> ileinfo.RawMetadata.CustomAttrs |> AttribInfosOfIL einfo.TcGlobals amap ileinfo.ILTypeInfo.ILScopeRef m
    | FSEvent(_, pi, _vref1, _vref2) -> GetAttribInfosOfProp amap m pi
#if !NO_TYPEPROVIDERS
    // TODO: provided attributes
    | ProvidedEvent _ -> []
#endif

/// Analyze three cases for attributes declared on methods: IL-declared attributes, F#-declared attributes and
/// provided attributes.
let rec BindMethInfoAttributes m minfo f1 f2 f3 =
    ignore m; ignore f3
    match minfo with
    | ILMeth (_, x, _) -> f1 x.RawMetadata.CustomAttrs
    | FSMeth (_, _, vref, _) -> f2 vref.Attribs
    | MethInfoWithModifiedReturnType(mi,_) -> BindMethInfoAttributes m mi f1 f2 f3
    | DefaultStructCtor _ -> f2 []
    | RecdCtor _ -> f2 []
#if !NO_TYPEPROVIDERS
    | ProvidedMeth (_, mi, _, _) -> f3 (mi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m))
#endif

/// Analyze three cases for attributes declared on methods: IL-declared attributes, F#-declared attributes and
/// provided attributes.
let TryBindMethInfoAttribute g (m: range) (AttribInfo(atref, _) as attribSpec) minfo f1 f2 f3 =
#if NO_TYPEPROVIDERS
    // to prevent unused parameter warning
    ignore f3
#endif
    BindMethInfoAttributes m minfo
        (fun ilAttribs -> TryDecodeILAttribute atref ilAttribs |> Option.bind f1)
        (fun fsAttribs -> TryFindFSharpAttribute g attribSpec fsAttribs |> Option.bind f2)
#if !NO_TYPEPROVIDERS
        (fun provAttribs ->
            match provAttribs.PUntaint((fun a -> a.GetAttributeConstructorArgs(provAttribs.TypeProvider.PUntaintNoFailure(id), atref.FullName)), m) with
            | Some args -> f3 args
            | None -> None)
#else
        (fun _provAttribs -> None)
#endif

/// Try to find a specific attribute on a method, where the attribute accepts a string argument.
///
/// This is just used for the 'ConditionalAttribute' attribute
let TryFindMethInfoStringAttribute g (m: range) attribSpec minfo  =
    TryBindMethInfoAttribute g m attribSpec minfo
                    (function [ILAttribElem.String (Some msg) ], _ -> Some msg | _ -> None)
                    (function Attrib(_, _, [ AttribStringArg msg ], _, _, _, _) -> Some msg | _ -> None)
                    (function [ Some (:? string as msg : obj) ], _ -> Some msg | _ -> None)

/// Check if a method has a specific attribute.
let MethInfoHasAttribute g m attribSpec minfo  =
    TryBindMethInfoAttribute g m attribSpec minfo
                    (fun _ -> Some ())
                    (fun _ -> Some ())
                    (fun _ -> Some ())
        |> Option.isSome

/// Bundles the IL flag, Val flag, and full type name for a well-known attribute
/// that can appear on method infos across metadata kinds.
[<Struct; NoEquality; NoComparison>]
type WellKnownMethAttribute =
    { ILFlag: WellKnownILAttributes
      ValFlag: WellKnownValAttributes
      AttributeName: string }

/// O(1) cached-flag attribute check for ILMeth and FSMeth. Provided methods have no cached
/// flags, so they fall back to a live scan by attribute type name.
let rec MethInfoHasWellKnownAttribute g (m: range) (ilFlag: WellKnownILAttributes) (valFlag: WellKnownValAttributes) (attribName: string) (minfo: MethInfo) =
    match minfo with
    | ILMeth(_, ilMethInfo, _) -> ilMethInfo.RawMetadata.HasWellKnownAttribute(g, ilFlag)
    | FSMeth(_, _, vref, _) -> ValHasWellKnownAttribute g valFlag vref.Deref
    | DefaultStructCtor _ -> false
    | RecdCtor _ -> false
    | MethInfoWithModifiedReturnType(mi, _) -> MethInfoHasWellKnownAttribute g m ilFlag valFlag attribName mi
#if !NO_TYPEPROVIDERS
    | ProvidedMeth(_, mi, _, _) ->
        let provAttribs = mi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m)
        provAttribs.PUntaint((fun a -> a.GetAttributeConstructorArgs(provAttribs.TypeProvider.PUntaintNoFailure(id), attribName).IsSome), m)
#endif

/// Check if a MethInfo has a well-known attribute, using a bundled spec.
let MethInfoHasWellKnownAttributeSpec (g: TcGlobals) (m: range) (spec: WellKnownMethAttribute) (minfo: MethInfo) =
    MethInfoHasWellKnownAttribute g m spec.ILFlag spec.ValFlag spec.AttributeName minfo

let private reportObsoleteDiagnostic m diagnostic =
    match diagnostic with
    | Some(ObsoleteDiagnosticInfo(isError, id, msg, urlFormat)) ->
        let obsoleteDiagnostic = ObsoleteDiagnostic(isError, id, msg |> Option.map RichText.mkText, urlFormat, m)
        if isError then
            ErrorD(obsoleteDiagnostic)
        else
            WarnD(obsoleteDiagnostic)

    | _ -> CompleteD

let private HasCompilerFeatureRequiredAttribute (cattrs: ILAttributes) =
    match cattrs with
    | ILAttribDecoded WellKnownILAttributes.CompilerFeatureRequiredAttribute ([ ILAttribElem.String(Some featureName) ], _) -> featureName = "RequiredMembers"
    | _ -> false

let private extractILAttribValueFrom name namedArgs   =
    match namedArgs with
    | ExtractILAttributeNamedArg name (AttribElemStringArg v) -> Some v
    | _ -> None

let private extractILObsoleteAttributeInfo namedArgs =
    let diagnosticId = extractILAttribValueFrom "DiagnosticId" namedArgs
    let urlFormat = extractILAttribValueFrom "UrlFormat" namedArgs
    diagnosticId, urlFormat

let private CheckILExperimentalAttributes cattrs m =
    match cattrs with
    // [Experimental("DiagnosticId")]
    // [Experimental(diagnosticId: "DiagnosticId")]
    // [Experimental("DiagnosticId", UrlFormat = "UrlFormat")]
    // [Experimental(diagnosticId = "DiagnosticId", UrlFormat = "UrlFormat")]
    // Constructors deciding on DiagnosticId and UrlFormat properties.
    | ILAttribDecoded WellKnownILAttributes.ExperimentalAttribute ([ attribElement ], namedArgs) ->
        let diagnosticId =
            match attribElement with
            | ILAttribElem.String (Some msg) -> Some msg
            | ILAttribElem.String None
            | _ -> None

        let message = extractILAttribValueFrom "Message" namedArgs
        let urlFormat = extractILAttribValueFrom "UrlFormat" namedArgs

        WarnD(Experimental(message, diagnosticId, urlFormat, m))
    // Empty constructor or only UrlFormat property are not allowed.
    | _ -> CompleteD

let TryGetILObsoleteInfo (g: TcGlobals) isByrefLikeTyconRef cattrs : ObsoleteDiagnosticInfo option =
    if isByrefLikeTyconRef then
        None
    else
        match TryDecodeILAttribute g.attrib_SystemObsolete.TypeRef cattrs with
        | Some([ attribElement ], namedArgs) ->
            let diagnosticId, urlFormat = extractILObsoleteAttributeInfo namedArgs
            let msg =
                match attribElement with
                | ILAttribElem.String(Some msg) -> Some msg
                | ILAttribElem.String None
                | _ -> None

            Some(ObsoleteDiagnosticInfo(false, diagnosticId, msg, urlFormat))

        | Some([ILAttribElem.String msg; ILAttribElem.Bool isError ], namedArgs) ->
            let diagnosticId, urlFormat = extractILObsoleteAttributeInfo namedArgs
            Some(ObsoleteDiagnosticInfo(isError, diagnosticId, msg, urlFormat))

        | Some(_, namedArgs) ->
            let diagnosticId, urlFormat = extractILObsoleteAttributeInfo namedArgs
            Some(ObsoleteDiagnosticInfo(false, diagnosticId, None, urlFormat))

        | None -> None

let private CheckILObsoleteAttributes (g: TcGlobals) isByrefLikeTyconRef cattrs m =
    // In some cases C# will generate both ObsoleteAttribute and CompilerFeatureRequiredAttribute.
    // Specifically, when default constructor is generated for class with any required members in them.
    // ObsoleteAttribute should be ignored if CompilerFeatureRequiredAttribute is present, and its name is "RequiredMembers".
    if isByrefLikeTyconRef || HasCompilerFeatureRequiredAttribute cattrs then
        CompleteD
    else
        TryGetILObsoleteInfo g isByrefLikeTyconRef cattrs |> reportObsoleteDiagnostic m

/// Check IL attributes for Experimental, warnings as data
let private CheckILAttributes (g: TcGlobals) isByrefLikeTyconRef cattrs m =
    trackErrors {
        do! CheckILObsoleteAttributes g isByrefLikeTyconRef cattrs m
        do! CheckILExperimentalAttributes cattrs m
    }

let private extractObsoleteAttributeInfo namedArgs =
    let extractILAttribValueFrom name namedArgs   =
        match namedArgs with
        | ExtractAttribNamedArg name (AttribStringArg v) -> Some v
        | _ -> None
    let diagnosticId = extractILAttribValueFrom "DiagnosticId" namedArgs
    let urlFormat = extractILAttribValueFrom "UrlFormat" namedArgs
    (diagnosticId, urlFormat)

let TryGetFSharpObsoleteInfo g attribs : ObsoleteDiagnosticInfo option =
    // [<Obsolete>]
    // [<Obsolete("Message")>]
    // [<Obsolete("Message", true)>]
    // [<Obsolete("Message", DiagnosticId = "DiagnosticId")>]
    // [<Obsolete("Message", DiagnosticId = "DiagnosticId", UrlFormat = "UrlFormat")>]
    // [<Obsolete(DiagnosticId = "DiagnosticId")>]
    // [<Obsolete(DiagnosticId = "DiagnosticId", UrlFormat = "UrlFormat")>]
    // [<Obsolete("Message", true, DiagnosticId = "DiagnosticId")>]
    // [<Obsolete("Message", true, DiagnosticId = "DiagnosticId", UrlFormat = "UrlFormat")>]
    // Constructors deciding on IsError and Message properties.
    match TryFindFSharpAttribute g g.attrib_SystemObsolete attribs with
    | Some(Attrib(unnamedArgs = [ AttribStringArg s ]; propVal = namedArgs)) ->
        let diagnosticId, urlFormat = extractObsoleteAttributeInfo namedArgs
        Some(ObsoleteDiagnosticInfo(false, diagnosticId, Some s, urlFormat))

    | Some(Attrib(unnamedArgs = [ AttribStringArg s; AttribBoolArg(isError) ]; propVal = namedArgs)) ->
        let diagnosticId, urlFormat = extractObsoleteAttributeInfo namedArgs
        Some(ObsoleteDiagnosticInfo(isError, diagnosticId, Some s, urlFormat))

    // Only DiagnosticId, UrlFormat
    | Some(Attrib(propVal = namedArgs)) ->
        let diagnosticId, urlFormat = extractObsoleteAttributeInfo namedArgs
        Some(ObsoleteDiagnosticInfo(false, diagnosticId, None, urlFormat))

    | None -> None

let private CheckObsoleteAttributes g attribs m =
    trackErrors {
        match TryGetFSharpObsoleteInfo g attribs with
        | Some _ as diag ->
            do! reportObsoleteDiagnostic m diag
        | _ -> ()
    }

let private CheckCompilerMessageAttribute g attribs m =
    trackErrors {
        match attribs with
        | EntityAttrib g WellKnownEntityAttributes.CompilerMessageAttribute (Attrib(unnamedArgs= [ AttribStringArg s ; AttribInt32Arg n ]; propVal= namedArgs)) ->
            let msg = UserCompilerMessage(RichText.mkText s, n, m)
            let isError =
                match namedArgs with
                | ExtractAttribNamedArg "IsError" (AttribBoolArg v) -> v
                | _ -> false
            // If we are using a compiler that supports nameof then error 3501 is always suppressed.
            // See attribute on FSharp.Core 'nameof'
            if n = 3501 then
                ()
            elif isError && (not g.compilingFSharpCore || n <> 1204) then
                do! ErrorD msg
            else
                do! WarnD msg
        | _ ->
            ()
    }

let private CheckFSharpExperimentalAttribute g attribs m =
    trackErrors {
        match attribs with
        // [<Experimental("Message")>]
        | EntityAttrib g WellKnownEntityAttributes.ExperimentalAttribute (Attrib(unnamedArgs= [ AttribStringArg(s) ])) ->
            let isExperimentalAttributeDisabled (s:string) =
                if g.compilingFSharpCore then
                    true
                else
                    g.langVersion.IsPreviewEnabled && (s.IndexOf("--langversion:preview", StringComparison.OrdinalIgnoreCase) >= 0)
            if not (isExperimentalAttributeDisabled s) then
                do! WarnD(Experimental(Some s, None, None, m))
        // Empty constructor is not allowed.
        | _ -> ()
    }

let private CheckUnverifiableAttribute g attribs m  =
    trackErrors {
        match attribs with
        | EntityAttrib g WellKnownEntityAttributes.UnverifiableAttribute _ ->
            do! WarnD(PossibleUnverifiableCode(m))
        | _ -> ()
    }

/// Check F# attributes for 'ObsoleteAttribute', 'CompilerMessageAttribute' and 'ExperimentalAttribute',
/// returning errors and warnings as data
let CheckFSharpAttributes (g:TcGlobals) attribs m =
    if isNil attribs then CompleteD
    else
        trackErrors {
            do! CheckObsoleteAttributes g attribs m
            do! CheckCompilerMessageAttribute g attribs m
            do! CheckFSharpExperimentalAttribute g attribs m
            do! CheckUnverifiableAttribute g attribs m
        }

#if !NO_TYPEPROVIDERS
let TryGetProvidedObsoleteInfo (g: TcGlobals) m (provAttribs: Tainted<IProvidedCustomAttributeProvider>) : ObsoleteDiagnosticInfo option =
    let (AttribInfo(tref, _)) = g.attrib_SystemObsolete
    match provAttribs.PUntaint(_.GetAttributeConstructorArgs(provAttribs.TypeProvider.PUntaintNoFailure(id), tref.FullName), m) with
    | Some([ Some (:? string as msg) ], _) ->
        Some(ObsoleteDiagnosticInfo(false, None, Some msg, None))

    | Some([ Some (:? string as msg); Some (:? bool as isError) ], _) ->
        Some(ObsoleteDiagnosticInfo(isError, None, Some msg, None))

    | Some _ ->
        Some(ObsoleteDiagnosticInfo(false, None, None, None))

    | _ -> None

/// Check a list of provided attributes for 'ObsoleteAttribute', returning errors and warnings as data
let private CheckProvidedAttributes (g: TcGlobals) m (provAttribs: Tainted<IProvidedCustomAttributeProvider>) =
    TryGetProvidedObsoleteInfo g m provAttribs |> reportObsoleteDiagnostic m
#endif

[<Flags>]
type UnseenItems =
    | None = 0
    | Obsolete = 1
    | EditorBrowsableNever = 2
    | CompilerMessageHidden = 4
    | EditorBrowsableAdvanced = 8

module UnseenItems =
    let All = ~~~UnseenItems.None

    let ofBool cond unseen = if cond then unseen else UnseenItems.None

let IsUnseen (allowUnseen: UnseenItems) (unseen: UnseenItems) =
    unseen &&& ~~~allowUnseen <> UnseenItems.None

let private ILWellKnownFlagsUnseenItems (flags: WellKnownILAttributes) =
    let has flag = flags &&& flag <> WellKnownILAttributes.None
    UnseenItems.ofBool (has WellKnownILAttributes.ObsoleteAttribute && not (has WellKnownILAttributes.IsByRefLikeAttribute)) UnseenItems.Obsolete
    ||| UnseenItems.ofBool (has WellKnownILAttributes.EditorBrowsableNever) UnseenItems.EditorBrowsableNever
    ||| UnseenItems.ofBool (has WellKnownILAttributes.EditorBrowsableAdvanced) UnseenItems.EditorBrowsableAdvanced

let ILAttributesStoredUnseenItems (g: TcGlobals) (cattrsStored: ILAttributesStored) =
    cattrsStored.GetOrComputeWellKnownFlags(computeILWellKnownFlags g) |> ILWellKnownFlagsUnseenItems

let ILAttributesUnseenItems (g: TcGlobals) (cattrs: ILAttributes) =
    computeILWellKnownFlags g cattrs |> ILWellKnownFlagsUnseenItems

let private FSharpAttributesEditorBrowsableUnseenItems g attribs =
    match attribs with
    | EntityAttribInt g WellKnownEntityAttributes.EditorBrowsableAttribute state ->
        match enum<EditorBrowsableState> state with
        | EditorBrowsableState.Never -> UnseenItems.EditorBrowsableNever
        | EditorBrowsableState.Advanced -> UnseenItems.EditorBrowsableAdvanced
        | _ -> UnseenItems.None
    | _ -> UnseenItems.None

/// Report the diagnostics of the attributes without raising an exception, so that checking continues after an error
let ReportFSharpAttributes g attribs m =
    match CheckFSharpAttributes g attribs m with
    | OkResult(warns, ()) -> ReportWarnings warns
    | ErrorResult(warns, err) ->
        ReportWarnings warns
        errorR err

let private CheckFSharpAttributesForCompilerMessageHidden g attribs =
    match attribs with
    | EntityAttrib g WellKnownEntityAttributes.CompilerMessageAttribute (Attrib(_, _, _, ExtractAttribNamedArg "IsHidden" (AttribBoolArg v), _, _, _)) -> v
    | _ -> false

/// Indicate if a list of F# attributes contains 'ObsoleteAttribute'. Used to suppress the item in intellisense.
let CheckFSharpAttributesForObsolete (g: TcGlobals) attribs =
    not (isNil attribs)
    && (attribsHaveEntityFlag g WellKnownEntityAttributes.ObsoleteAttribute attribs)
    && // Exclude types marked with IsByRefLikeAttribute from being considered obsolete,
       // even if ObsoleteAttribute is present. This avoids improper suppression of types
       // like Span and ReadOnlySpan in completion lists due to their dual attributes.
    not (attribsHaveEntityFlag g WellKnownEntityAttributes.IsByRefLikeAttribute attribs)

let FSharpAttributesUnseenItems g attribs =
    if isNil attribs then
        UnseenItems.None
    else
        let flags = computeEntityWellKnownFlags g attribs
        let has flag = flags &&& flag <> WellKnownEntityAttributes.None

        UnseenItems.ofBool (has WellKnownEntityAttributes.ObsoleteAttribute && not (has WellKnownEntityAttributes.IsByRefLikeAttribute)) UnseenItems.Obsolete
        ||| (if has WellKnownEntityAttributes.EditorBrowsableAttribute then FSharpAttributesEditorBrowsableUnseenItems g attribs else UnseenItems.None)
        ||| UnseenItems.ofBool (has WellKnownEntityAttributes.CompilerMessageAttribute && CheckFSharpAttributesForCompilerMessageHidden g attribs) UnseenItems.CompilerMessageHidden

let CheckFSharpAttributesForUnseen g attribs allowUnseen =
    FSharpAttributesUnseenItems g attribs |> IsUnseen allowUnseen

let CheckFSharpAttributesForHidden g attribs =
    CheckFSharpAttributesForUnseen g attribs (UnseenItems.Obsolete ||| UnseenItems.EditorBrowsableAdvanced)

#if !NO_TYPEPROVIDERS
/// Indicate if a list of provided attributes contains 'ObsoleteAttribute'. Used to suppress the item in intellisense.
let ProvidedAttributesUnseenItems (provAttribs: Tainted<IProvidedCustomAttributeProvider>) m =
    if provAttribs.PUntaint((fun a -> a.GetAttributeConstructorArgs(provAttribs.TypeProvider.PUntaintNoFailure(id), !! typeof<ObsoleteAttribute>.FullName).IsSome), m) then
        UnseenItems.Obsolete
    else
        UnseenItems.None
#endif

/// Check the attributes associated with a property, returning warnings and errors as data.
let CheckPropInfoAttributes pinfo m =
    match pinfo with
    | ILProp(ILPropInfo(_, pdef)) -> CheckILAttributes pinfo.TcGlobals false pdef.CustomAttrs m
    | FSProp(g, _, Some vref, _)
    | FSProp(g, _, _, Some vref) -> CheckFSharpAttributes g vref.Attribs m
    | FSProp _ -> failwith "CheckPropInfoAttributes: unreachable"
#if !NO_TYPEPROVIDERS
    | ProvidedProp (amap, pi, m) ->
        CheckProvidedAttributes amap.g m (pi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m))
#endif

let TryGetPropObsoleteInfo pinfo =
    match pinfo with
    | ILProp(ILPropInfo(_, pdef)) -> TryGetILObsoleteInfo pinfo.TcGlobals false pdef.CustomAttrs
    | FSProp(g, _, Some vref, _)
    | FSProp(g, _, _, Some vref) -> TryGetFSharpObsoleteInfo g vref.Attribs
    | FSProp _ -> failwith "CheckPropInfoAttributes: unreachable"
#if !NO_TYPEPROVIDERS
    | ProvidedProp (amap, pi, m) ->
        TryGetProvidedObsoleteInfo amap.g m (pi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m))
#endif

/// Check the attributes associated with a IL field, returning warnings and errors as data.
let CheckILFieldAttributes g (finfo: ILFieldInfo) m =
    match finfo with
    | ILFieldInfo(_, pd) ->
        CheckILAttributes g false pd.CustomAttrs m |> CommitOperationResult
#if !NO_TYPEPROVIDERS
    | ProvidedField (amap, fi, m) ->
        CheckProvidedAttributes amap.g m (fi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m)) |> CommitOperationResult
#endif

let TryGetILFieldObsoleteInfo g (finfo : ILFieldInfo) =
    match finfo with
    | ILFieldInfo(_, pd) -> TryGetILObsoleteInfo g false pd.CustomAttrs
#if !NO_TYPEPROVIDERS
    | ProvidedField (amap, fi, m) ->
        TryGetProvidedObsoleteInfo amap.g m (fi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m))
#endif

/// Check the attributes on an entity, returning errors and warnings as data.
let CheckEntityAttributes g (tcref: TyconRef) m =
    if tcref.IsILTycon then
        CheckILAttributes g (isByrefLikeTyconRef g m tcref) tcref.ILTyconRawMetadata.CustomAttrs m
    else
        CheckFSharpAttributes g tcref.Attribs m

let TryGetEntityObsoleteInfo g (tcref: TyconRef) =
    if tcref.IsILTycon then
        TryGetILObsoleteInfo g (isByrefLikeTyconRef g range0 tcref) tcref.ILTyconRawMetadata.CustomAttrs
    else
        TryGetFSharpObsoleteInfo g tcref.Attribs

let CheckILEventAttributes g (tcref: TyconRef) cattrs m  =
    CheckILAttributes g (isByrefLikeTyconRef g m tcref) cattrs m

let TryGetEventObsoleteInfo (einfo: EventInfo) =
    match einfo with
    | ILEvent(ILEventInfo(_, ilEventDef)) -> TryGetILObsoleteInfo einfo.TcGlobals false ilEventDef.CustomAttrs
    | _ -> None

let CheckUnitOfMeasureAttributes g (measure: Measure) =
    let checkAttribs tm m =
        let attribs =
            ListMeasureConOccsWithNonZeroExponents g true tm
            |> List.map fst
            |> List.map(_.Attribs)
            |> List.concat

        CheckFSharpAttributes g attribs m |> CommitOperationResult

    match measure with
    | Measure.Const(range = m) -> checkAttribs measure m
    | Measure.Inv ms -> checkAttribs measure ms.Range
    | Measure.One(m) -> checkAttribs measure m
    | Measure.RationalPower(measure = ms1) -> checkAttribs measure ms1.Range
    | Measure.Prod(measure1= ms1; measure2= ms2) ->
        checkAttribs ms1 ms1.Range
        checkAttribs ms2 ms2.Range
    | Measure.Var(typar) -> checkAttribs measure typar.Range

/// Check the attributes associated with a method, returning warnings and errors as data.
let CheckMethInfoAttributes g m tyargsOpt (minfo: MethInfo) =
    trackErrors {
        match stripTyEqns g minfo.ApparentEnclosingAppType with
        | TType_app(tcref, _, _) -> do! CheckEntityAttributes g tcref m
        | _ -> ()

        let search =
            BindMethInfoAttributes m minfo
                (fun ilAttribs -> Some(CheckILAttributes g false ilAttribs m))
                (fun fsAttribs ->
                    let res =
                        trackErrors {
                             do! CheckFSharpAttributes g fsAttribs m
                             if Option.isNone tyargsOpt && (attribsHaveValFlag g WellKnownValAttributes.RequiresExplicitTypeArgumentsAttribute fsAttribs) then
                                do! ErrorD(Error(FSComp.SR.tcFunctionRequiresExplicitTypeArguments(RichText.mkMethod minfo.LogicalName), m))
                        }

                    Some res)
#if !NO_TYPEPROVIDERS
                (fun provAttribs -> Some (CheckProvidedAttributes g m provAttribs))
#else
                (fun _provAttribs -> None)
#endif
        match search with
        | Some res -> do! res
        | None -> () // no attribute = no errors
}

let TryGetMethodObsoleteInfo minfo =
    BindMethInfoAttributes range0 minfo
        (TryGetILObsoleteInfo minfo.TcGlobals false)
        (TryGetFSharpObsoleteInfo minfo.TcGlobals)
#if !NO_TYPEPROVIDERS
        (TryGetProvidedObsoleteInfo minfo.TcGlobals range0)
#else
        (fun _provAttribs -> None)
#endif

/// Indicate if a method has 'Obsolete', 'CompilerMessageAttribute' or 'TypeProviderEditorHideMethodsAttribute'.
/// Used to suppress the item in intellisense.
let MethInfoIsUnseen g (m: range) (ty: TType) minfo allowUnseen =
    let isUnseenItemsObsoleteAttrib () =
        match BindMethInfoAttributes m minfo
                (fun ilAttribs -> Some(ILAttributesUnseenItems g ilAttribs))
                (fun fsAttribs -> Some(FSharpAttributesUnseenItems g fsAttribs))
#if !NO_TYPEPROVIDERS
                (fun provAttribs -> Some(ProvidedAttributesUnseenItems provAttribs m))
#else
                (fun _provAttribs -> None)
#endif
                    with
        | Some unseen -> IsUnseen allowUnseen unseen
        | None -> false

    let isUnseenItemsHidingAttribute () =
#if !NO_TYPEPROVIDERS
        not (isObjTyAnyNullness g ty) &&
        isAppTy g ty &&
        isObjTyAnyNullness g minfo.ApparentEnclosingType &&
        let tcref = tcrefOfAppTy g ty
        match tcref.TypeReprInfo with
        | TProvidedTypeRepr info ->
            info.ProvidedType.PUntaint((fun st -> (st :> IProvidedCustomAttributeProvider).GetHasTypeProviderEditorHideMethodsAttribute(info.ProvidedType.TypeProvider.PUntaintNoFailure(id))), m)
        | _ ->
        // This attribute check is done by name to ensure compilation doesn't take a dependency
        // on Microsoft.FSharp.Core.CompilerServices.TypeProviderEditorHideMethodsAttribute.
        //
        // We are only interested in filtering out the method on System.Object, so it is sufficient
        // just to look at the attributes on IL methods.
        if tcref.IsILTycon then
                tcref.ILTyconRawMetadata.CustomAttrs.AsArray()
                |> Array.exists (fun attr -> attr.Method.DeclaringType.TypeSpec.Name = !! typeof<TypeProviderEditorHideMethodsAttribute>.FullName)
        else
            false
#else
        ty |> ignore
        false
#endif

    isUnseenItemsObsoleteAttrib () || isUnseenItemsHidingAttribute ()

/// Indicate if a property has 'Obsolete' or 'CompilerMessageAttribute'.
/// Used to suppress the item in intellisense.
let PropInfoIsUnseen _m allowUnseen pinfo =
    match pinfo with
    | ILProp (ILPropInfo(_, pdef) as ilpinfo) ->
        // Properties on .NET tuple types are resolvable but unseen
        isAnyTupleTy pinfo.TcGlobals ilpinfo.ILTypeInfo.ToType ||
        (ILAttributesUnseenItems pinfo.TcGlobals pdef.CustomAttrs |> IsUnseen allowUnseen)
    | FSProp (g, _, Some vref, _)
    | FSProp (g, _, _, Some vref) -> CheckFSharpAttributesForUnseen g vref.Attribs allowUnseen
    | FSProp _ -> failwith "CheckPropInfoAttributes: unreachable"
#if !NO_TYPEPROVIDERS
    | ProvidedProp (_amap, pi, m) ->
        ProvidedAttributesUnseenItems (pi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m)) m |> IsUnseen allowUnseen
#endif

/// Indicate if an ILFieldInfo has 'Obsolete' attribute.
/// Used to suppress the item in intellisense.
let ILFieldInfoIsUnseen allowUnseen (finfo: ILFieldInfo) =
    match finfo with
    | ILFieldInfo(_, fdef) -> ILAttributesUnseenItems finfo.TcGlobals fdef.CustomAttrs |> IsUnseen allowUnseen
#if !NO_TYPEPROVIDERS
    | ProvidedField(_amap, fi, m) ->
        ProvidedAttributesUnseenItems (fi.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m)) m |> IsUnseen allowUnseen
#endif

/// Indicate if an EventInfo has 'Obsolete' or 'CompilerMessageAttribute'.
/// Used to suppress the item in intellisense.
let EventInfoIsUnseen allowUnseen (einfo: EventInfo) =
    match einfo with
    | ILEvent(ILEventInfo(_, ilEventDef)) -> ILAttributesUnseenItems einfo.TcGlobals ilEventDef.CustomAttrs |> IsUnseen allowUnseen
    | FSEvent(g, _, addValRef, _) -> CheckFSharpAttributesForUnseen g addValRef.Attribs allowUnseen
#if !NO_TYPEPROVIDERS
    | ProvidedEvent(_amap, ei, m) ->
        ProvidedAttributesUnseenItems (ei.PApply((fun st -> (st :> IProvidedCustomAttributeProvider)), m)) m |> IsUnseen allowUnseen
#endif

/// Check the attributes on a union case, returning errors and warnings as data.
let CheckUnionCaseAttributes g (x:UnionCaseRef) m =
    trackErrors {
        do! CheckEntityAttributes g x.TyconRef m
        do! CheckFSharpAttributes g x.Attribs m
    }

/// Check the attributes on a record field, returning errors and warnings as data.
let CheckRecdFieldAttributes g (x:RecdFieldRef) m =
    trackErrors {
        do! CheckEntityAttributes g x.TyconRef m
        do! CheckFSharpAttributes g x.PropertyAttribs m
        do! CheckFSharpAttributes g x.RecdField.FieldAttribs m
    }

/// Check the attributes on an F# value, returning errors and warnings as data.
let CheckValAttributes g (x:ValRef) m =
    CheckFSharpAttributes g x.Attribs m

/// Check the attributes on a record field, returning errors and warnings as data.
let CheckRecdFieldInfoAttributes g (x:RecdFieldInfo) m =
    CheckRecdFieldAttributes g x.RecdFieldRef m

// Identify any security attributes
let IsSecurityAttribute (g: TcGlobals) amap (casmap : IDictionary<Stamp, bool>) (Attrib(tcref, _, _, _, _, _, _)) m =
    // There's no CAS on Silverlight, so we have to be careful here
    match g.attrib_SecurityAttribute with
    | None -> false
    | Some attr ->
        match attr.TyconRef.TryDeref with
        | ValueSome _ ->
            let tcs = tcref.Stamp
            match casmap.TryGetValue tcs with
            | true, c -> c
            | _ ->
                let exists = ExistsInEntireHierarchyOfType (fun t -> typeEquiv g t (mkWoNullAppTy attr.TyconRef [])) g amap m AllowMultiIntfInstantiations.Yes (mkWoNullAppTy tcref [])
                casmap[tcs] <- exists
                exists
        | ValueNone -> false

let IsSecurityCriticalAttribute g (Attrib(tcref, _, _, _, _, _, _)) =
    (tyconRefEq g tcref g.attrib_SecurityCriticalAttribute.TyconRef || tyconRefEq g tcref g.attrib_SecuritySafeCriticalAttribute.TyconRef)

// Identify any AssemblyVersion attributes
let IsAssemblyVersionAttribute (g: TcGlobals) (Attrib(tcref, _, _, _, _, _, _)) =

    match g.TryFindSysAttrib("System.Reflection.AssemblyVersionAttribute") with
    | None -> false
    | Some attr ->
        attr.TyconRef.CompiledRepresentationForNamedType.QualifiedName = tcref.CompiledRepresentationForNamedType.QualifiedName
