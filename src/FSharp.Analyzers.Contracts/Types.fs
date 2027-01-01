// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// SpecialType names/values follow Roslyn da9878a16b492563fdcefc4259f2692fc07ddb24 (MIT).
namespace FSharp.Analyzers

[<RequireQualifiedAccess>]
type SpecialType =
    | None = 0
    | System_Object = 1
    | System_Enum = 2
    | System_MulticastDelegate = 3
    | System_Delegate = 4
    | System_ValueType = 5
    | System_Void = 6
    | System_Boolean = 7
    | System_Char = 8
    | System_SByte = 9
    | System_Byte = 10
    | System_Int16 = 11
    | System_UInt16 = 12
    | System_Int32 = 13
    | System_UInt32 = 14
    | System_Int64 = 15
    | System_UInt64 = 16
    | System_Decimal = 17
    | System_Single = 18
    | System_Double = 19
    | System_String = 20
    | System_IntPtr = 21
    | System_UIntPtr = 22
    | System_Array = 23
    | System_Collections_IEnumerable = 24
    | System_Collections_Generic_IEnumerable_T = 25
    | System_Collections_Generic_IList_T = 26
    | System_Collections_Generic_ICollection_T = 27
    | System_Collections_IEnumerator = 28
    | System_Collections_Generic_IEnumerator_T = 29
    | System_Collections_Generic_IReadOnlyList_T = 30
    | System_Collections_Generic_IReadOnlyCollection_T = 31
    | System_Nullable_T = 32
    | System_DateTime = 33
    | System_Runtime_CompilerServices_IsVolatile = 34
    | System_IDisposable = 35
    | System_TypedReference = 36
    | System_ArgIterator = 37
    | System_RuntimeArgumentHandle = 38
    | System_RuntimeFieldHandle = 39
    | System_RuntimeMethodHandle = 40
    | System_RuntimeTypeHandle = 41
    | System_IAsyncResult = 42
    | System_AsyncCallback = 43
    | System_Runtime_CompilerServices_RuntimeFeature = 44
    | System_Runtime_CompilerServices_PreserveBaseOverridesAttribute = 45
    | System_Runtime_CompilerServices_InlineArrayAttribute = 46

type ITypeIdentity =
    abstract IsCoreLibraryDefinition: bool

[<RequireQualifiedAccess>]
module Types =
    let rec private underlying (typ: IFSharpType) =
        match typ.TryAbbreviatedType with
        | Some typ -> underlying typ
        | None -> typ

    let private definition typ =
        let typ = underlying typ

        if
            typ.IsArrayType
            || typ.IsTupleType
            || typ.IsFunctionType
            || typ.IsGenericParameter
        then
            None
        else
            typ.TryTypeDefinition

    let fullName typ =
        definition typ |> Option.bind _.BasicQualifiedName

    let private names =
        [|
            ""
            "System.Object"
            "System.Enum"
            "System.MulticastDelegate"
            "System.Delegate"
            "System.ValueType"
            "System.Void"
            "System.Boolean"
            "System.Char"
            "System.SByte"
            "System.Byte"
            "System.Int16"
            "System.UInt16"
            "System.Int32"
            "System.UInt32"
            "System.Int64"
            "System.UInt64"
            "System.Decimal"
            "System.Single"
            "System.Double"
            "System.String"
            "System.IntPtr"
            "System.UIntPtr"
            "System.Array"
            "System.Collections.IEnumerable"
            "System.Collections.Generic.IEnumerable`1"
            "System.Collections.Generic.IList`1"
            "System.Collections.Generic.ICollection`1"
            "System.Collections.IEnumerator"
            "System.Collections.Generic.IEnumerator`1"
            "System.Collections.Generic.IReadOnlyList`1"
            "System.Collections.Generic.IReadOnlyCollection`1"
            "System.Nullable`1"
            "System.DateTime"
            "System.Runtime.CompilerServices.IsVolatile"
            "System.IDisposable"
            "System.TypedReference"
            "System.ArgIterator"
            "System.RuntimeArgumentHandle"
            "System.RuntimeFieldHandle"
            "System.RuntimeMethodHandle"
            "System.RuntimeTypeHandle"
            "System.IAsyncResult"
            "System.AsyncCallback"
            "System.Runtime.CompilerServices.RuntimeFeature"
            "System.Runtime.CompilerServices.PreserveBaseOverridesAttribute"
            "System.Runtime.CompilerServices.InlineArrayAttribute"
        |]

    let specialType typ =
        let typ = underlying typ

        match definition typ with
        | Some entity when
            (match typ.TryGenericArguments with
             | Some args ->
                 args.Length = entity.GenericParameters.Length
                 && List.forall2
                     (fun (arg: IFSharpType) parameter -> arg.TryGenericParameter = Some parameter)
                     args
                     entity.GenericParameters
             | None -> true)
            ->
            let coreLibrary =
                match typ with
                | :? ITypeIdentity as identity -> identity.IsCoreLibraryDefinition
                | _ -> false

            if coreLibrary then
                match
                    entity.TryFullName
                    |> Option.bind (fun name -> Array.tryFindIndex ((=) name) names)
                with
                | Some index -> enum<SpecialType> index
                | None -> SpecialType.None
            else
                SpecialType.None
        | _ -> SpecialType.None
