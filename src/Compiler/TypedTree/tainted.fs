// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler

#if !NO_TYPEPROVIDERS

open System
open Internal.Utilities.Library
open FSharp.Core.CompilerServices
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.Text
open FSharp.Compiler.Text.Range

[<Sealed>]
type internal TypeProviderToken() = interface LockToken

[<Sealed>]
type internal TypeProviderLock() =
    inherit Lock<TypeProviderToken>()

type internal TypeProviderError
    (
        errNum: int,
        tpDesignation: string,
        m: range,
        errors: RichText list,
        typeNameContext: string option,
        methodNameContext: string option
    ) =

    inherit Exception()

    new((errNum, msg: RichText), tpDesignation,m) =
        TypeProviderError(errNum, tpDesignation, m, [msg])

    new((errNum, msg: string), tpDesignation, m) =
        TypeProviderError(errNum, tpDesignation, m, [RichText.mkText msg])

    new(errNum, tpDesignation, m, messages: seq<RichText>) =
        TypeProviderError(errNum, tpDesignation, m, List.ofSeq messages, None, None)

    new(errNum, tpDesignation, m, messages: seq<string>) =
        let messages = messages |> Seq.map RichText.mkText |> List.ofSeq
        TypeProviderError(errNum, tpDesignation, m, messages, None, None)

    member _.Number = errNum
    member _.Range = m

    member _.RichMessage =
        match errors with
        | [text] -> text
        | inner ->
            // imitates old-fashioned behavior with merged text
            // usually should not fall into this case (only if someone takes Message directly instead of using Iter)
            inner
            |> RichText.concatWith (RichText.mkText Environment.NewLine)

    override this.Message = this.RichMessage.Text

    member _.MapText(f: RichText -> int * RichText, tpDesignation, m) =
        let (errNum: int), _ = f RichText.empty
        TypeProviderError(errNum, tpDesignation, m,  (Seq.map (f >> snd) errors))

    member _.WithContext(typeNameContext:string, methodNameContext:string) =
        TypeProviderError(errNum, tpDesignation, m, errors, Some typeNameContext, Some methodNameContext)

    // .Message is just the error, whereas .ContextualErrorMessage has contextual prefix information
    // for example if InvokeCode in provided method is not set or has value that cannot be translated -then initial TPE will be wrapped in
    // TPE having type\method name as contextual information
    // without context: Type Provider 'TP' has reported the error: MSG
    // with context: Type Provider 'TP' has reported the error in method M of type T: MSG
    member this.ContextualErrorRichMessage =
        match typeNameContext, methodNameContext with
        | Some tc, Some mc ->
            let _,msgWithPrefix =
                FSComp.SR.etProviderErrorWithContext(
                    RichText.mkText tpDesignation,
                    RichText.ofQualifiedTypeName tc,
                    RichText.mkMethod mc,
                    this.RichMessage)
            msgWithPrefix
        | _ ->
            let _,msgWithPrefix = FSComp.SR.etProviderError(RichText.mkText tpDesignation, this.RichMessage)
            msgWithPrefix

    member this.ContextualErrorMessage = this.ContextualErrorRichMessage.Text

    /// provides uniform way to handle plain and composite instances of TypeProviderError
    member this.Iter f =
        match errors with
        | [_] -> f this
        | errors ->
            for msg in errors do
                f (TypeProviderError(errNum, tpDesignation, m, [msg], typeNameContext, methodNameContext))

type TaintedContext = { TypeProvider: ITypeProvider; TypeProviderAssemblyRef: ILScopeRef; Lock: TypeProviderLock; GenerativeDeclarationLock: obj }

[<NoEquality>][<NoComparison>]
type internal Tainted<'T> (context: TaintedContext, value: 'T) =
    do
        match box context.TypeProvider with
        | null ->
            assert false
            failwith "null ITypeProvider in Tainted constructor"
        | _ -> ()

    member _.TypeProviderDesignation =
        !! context.TypeProvider.GetType().FullName

    member _.TypeProviderAssemblyRef =
        context.TypeProviderAssemblyRef

    member this.Protect f  (range: range) =
        try
            context.Lock.AcquireLock(fun _ -> f value)
        with
            | :? TypeProviderError -> reraise()
            | :? AggregateException as ae ->
                    let errNum,_ = FSComp.SR.etProviderError("", "")
                    let messages = [for e in ae.InnerExceptions -> if isNull e.InnerException then e.Message else (e.Message + ": " + e.GetBaseException().Message)]
                    raise <| TypeProviderError(errNum, this.TypeProviderDesignation, range, messages)
            | e ->
                    let errNum,_ = FSComp.SR.etProviderError("", "")
                    let error = if isNull e.InnerException then e.Message else (e.Message + ": " + e.GetBaseException().Message)
                    raise <| TypeProviderError((errNum, error), this.TypeProviderDesignation, range)

    member _.TypeProvider = Tainted<_>(context, context.TypeProvider)

    member this.PApply(f,range: range) =
        let u = this.Protect f range
        Tainted(context, u)

    member this.PApply2(f,range: range) =
        let u1,u2 = this.Protect f range
        Tainted(context, u1), Tainted(context, u2)

    member this.PApply3(f,range: range) =
        let u1,u2,u3 = this.Protect f range
        Tainted(context, u1), Tainted(context, u2), Tainted(context, u3)

    member this.PApply4(f,range: range) =
        let u1,u2,u3,u4 = this.Protect f range
        Tainted(context, u1), Tainted(context, u2), Tainted(context, u3), Tainted(context, u4)

    member this.PApplyNoFailure f = this.PApply (f, range0)

    member _.SerializeGenerativeDeclaration (f: unit -> 'U) = lock context.GenerativeDeclarationLock f

    member this.PApplyWithProvider(f, range: range) =
        let u = this.Protect (fun x -> f (x, context.TypeProvider)) range
        Tainted(context, u)

    member this.PApplyArray(f, methodName: string, range:range) =
        let a : 'U[] | null = this.Protect f range
        match a with
        | Null -> raise <| TypeProviderError(FSComp.SR.etProviderReturnedNull(RichText.mkMethod methodName), this.TypeProviderDesignation, range)
        | NonNull a -> a |> Array.map (fun u -> Tainted(context,u))

    member this.PApplyFilteredArray(factory, filter, methodName: string, range:range) =
        let a : 'U[] | null = this.Protect factory range
        match a with
        | Null -> raise <| TypeProviderError(FSComp.SR.etProviderReturnedNull(RichText.mkMethod methodName), this.TypeProviderDesignation, range)
        | NonNull a -> a |> Array.filter filter |> Array.map (fun u -> Tainted(context,u))

    member this.PApplyOption(f, range: range) =
        let a = this.Protect f range
        match a with
        | None ->  None
        | Some x -> Some (Tainted(context, x))

    member this.PUntaint(f,range: range) = this.Protect f range

    member this.PUntaintNoFailure f = this.PUntaint(f, range0)

    /// Access the target object directly. Use with extreme caution.
    member _.AccessObjectDirectly = value

    static member CreateAll(providerSpecs: (ITypeProvider * ILScopeRef) list) =
        [for tp,nm in providerSpecs do
             yield Tainted<_>({ TypeProvider=tp; TypeProviderAssemblyRef=nm; Lock=TypeProviderLock(); GenerativeDeclarationLock=obj() },tp) ]

    member _.OfType<'U> () =
        match box value with
        | :? 'U as u -> Some (Tainted(context,u))
        | _ -> None

    member this.Coerce<'U> (range: range) =
        Tainted(context, this.Protect(fun value -> box value :?> 'U) range)

module internal Tainted =

    let (|Null|NonNull|) (p:Tainted<'T | null>) : Choice<unit, Tainted<'T>> when 'T : not null and 'T : not struct =
        if p.PUntaintNoFailure isNull then Null else NonNull (p.PApplyNoFailure nonNull)

    let Eq (p:Tainted<'T>) (v:'T) = p.PUntaintNoFailure (fun pv -> pv = v)

    let EqTainted (t1:Tainted<'T>) (t2:Tainted<'T>) =
        t1.PUntaintNoFailure(fun t1 -> t1 === t2.AccessObjectDirectly)

    let GetHashCodeTainted (t:Tainted<'T>) = t.PUntaintNoFailure hash

#endif

