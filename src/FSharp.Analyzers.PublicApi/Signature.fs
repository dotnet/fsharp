// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Analyzers.PublicApi.Signature

open System
open System.Collections.Generic
open System.Text.RegularExpressions
open FSharp.Analyzers

type Entry =
    {
        Line: string
        Symbol: IFSharpSymbol
        Span: SourceSpan option
    }

let private qualified (entity: IFSharpEntity) =
    (match entity.TryFullName with
     | Some name -> name
     | None -> entity.AccessPath + "." + entity.DisplayName)
    |> fun name -> Regex.Replace(name, @"`\d+", "")

let private parameterName (parameter: IFSharpGenericParameter) =
    (if parameter.IsSolveAtCompileTime then "^" else "'") + parameter.Name

let private genericParameters (parameters: IFSharpGenericParameter list) =
    if parameters.IsEmpty then
        ""
    else
        "<" + (parameters |> List.map parameterName |> String.concat ", ") + ">"

let private primitives =
    dict
        [
            "System.Void", "unit"
            "Microsoft.FSharp.Core.Unit", "unit"
            "System.Boolean", "bool"
            "System.Byte", "byte"
            "System.SByte", "sbyte"
            "System.Int16", "int16"
            "System.UInt16", "uint16"
            "System.Int32", "int"
            "System.UInt32", "uint32"
            "System.Int64", "int64"
            "System.UInt64", "uint64"
            "System.IntPtr", "nativeint"
            "System.UIntPtr", "unativeint"
            "System.Single", "float32"
            "System.Double", "float"
            "System.Decimal", "decimal"
            "System.Char", "char"
            "System.String", "string"
            "System.Object", "obj"
        ]

let rec private render precedence (ty: IFSharpType) =
    let definition = ty.TryTypeDefinition

    let primitive =
        match definition with
        | Some entity ->
            match primitives.TryGetValue(qualified entity) with
            | true, name -> ValueSome name
            | _ -> ValueNone
        | None -> ValueNone

    let arguments =
        if primitive.IsSome then
            []
        else
            defaultArg ty.TryGenericArguments []

    let enclose required text =
        if precedence > required then "(" + text + ")" else text

    let text =
        if primitive.IsSome then
            primitive.Value
        elif ty.IsUnitType then
            "unit"
        elif ty.IsFunctionType && arguments.Length = 2 then
            enclose 0 (render 1 arguments[0] + " -> " + render 0 arguments[1])
        elif ty.IsTupleType then
            let tuple = arguments |> List.map (render 2) |> String.concat " * "

            if ty.IsStructTupleType then
                "struct (" + tuple + ")"
            else
                enclose 1 tuple
        elif ty.IsGenericParameter then
            ty.TryGenericParameter
            |> Option.map parameterName
            |> Option.defaultValue ty.DisplayName
        elif ty.IsAbbreviation then
            ty.TryAbbreviatedType
            |> Option.map (render precedence)
            |> Option.defaultValue ty.DisplayName
        elif ty.IsAnonRecordType then
            match ty.TryAnonRecordTypeDetails with
            | Some details ->
                "{| "
                + (List.zip details.SortedFieldNames arguments
                   |> List.map (fun (name, ty) -> name + ": " + render 0 ty)
                   |> String.concat "; ")
                + " |}"
            | None -> ty.DisplayName
        elif ty.IsArrayType && arguments.Length = 1 then
            let rank = ty.TryTypeDefinition |> Option.map _.ArrayRank |> Option.defaultValue 1
            render 2 arguments.Head + "[" + String.replicate (rank - 1) "," + "]"
        elif ty.IsFSharpList && arguments.Length = 1 then
            render 2 arguments.Head + " list"
        elif ty.IsFSharpOption && arguments.Length = 1 then
            render 2 arguments.Head + " option"
        elif ty.IsFSharpValueOption && arguments.Length = 1 then
            render 2 arguments.Head + " voption"
        else
            match definition with
            | Some entity ->
                let name = qualified entity

                match primitives.TryGetValue name with
                | true, name -> name
                | _ ->
                    name
                    + (if arguments.IsEmpty then
                           ""
                       else
                           "<" + (arguments |> List.map (render 0) |> String.concat ", ") + ">")
            | None -> ty.DisplayName

    if ty.HasNullAnnotation then
        enclose 0 (text + " | null")
    else
        text

let private typeName ty = render 0 ty

let private constraints (parameters: IFSharpGenericParameter list) =
    let values =
        [
            for parameter in parameters do
                for constraintValue in parameter.Constraints do
                    let body =
                        if constraintValue.IsEqualityConstraint then
                            Some "equality"
                        elif constraintValue.IsComparisonConstraint then
                            Some "comparison"
                        elif constraintValue.IsSupportsNullConstraint then
                            Some "null"
                        elif constraintValue.IsNotSupportsNullConstraint then
                            Some "not null"
                        elif constraintValue.IsUnmanagedConstraint then
                            Some "unmanaged"
                        elif constraintValue.IsNonNullableValueTypeConstraint then
                            Some "struct"
                        elif constraintValue.IsReferenceTypeConstraint then
                            Some "not struct"
                        elif constraintValue.IsAllowsRefStructConstraint then
                            Some "allows ref struct"
                        elif constraintValue.IsRequiresDefaultConstructorConstraint then
                            Some("(new : unit -> " + parameterName parameter + ")")
                        elif constraintValue.IsCoercesToConstraint then
                            constraintValue.TryCoercesToTarget |> Option.map (fun ty -> "> " + typeName ty)
                        elif constraintValue.IsEnumConstraint then
                            constraintValue.TryEnumConstraintTarget
                            |> Option.map (fun ty -> "enum<" + typeName ty + ">")
                        elif constraintValue.IsDelegateConstraint then
                            constraintValue.TryDelegateConstraintData
                            |> Option.map (fun value ->
                                "delegate<"
                                + typeName value.DelegateTupledArgumentType
                                + ", "
                                + typeName value.DelegateReturnType
                                + ">")
                        elif constraintValue.IsMemberConstraint then
                            constraintValue.TryMemberConstraintData
                            |> Option.map (fun value ->
                                "("
                                + (if value.MemberIsStatic then "static " else "")
                                + "member "
                                + value.MemberName
                                + " : "
                                + (value.MemberArgumentTypes |> List.map (render 2) |> String.concat " * ")
                                + " -> "
                                + typeName value.MemberReturnType
                                + ")")
                        elif constraintValue.IsSimpleChoiceConstraint then
                            constraintValue.TrySimpleChoices
                            |> Option.map (fun choices -> "(" + (choices |> List.map typeName |> String.concat " or ") + ")")
                        else
                            None

                    match body with
                    | Some body -> yield parameterName parameter + " : " + body
                    | None -> ()
        ]

    if values.IsEmpty then
        ""
    else
        " when " + String.concat " and " values

let private publicAccess (access: IFSharpAccessibility) = access.IsPublic || access.IsProtected

let private access (symbol: IFSharpSymbol) =
    if symbol.Accessibility.IsProtected then
        "protected "
    else
        ""

let private source (symbol: IFSharpSymbol) =
    match symbol.SignatureLocation with
    | Some location -> Some location
    | None -> symbol.TryDeclarationLocation

let private entry symbol line =
    {
        Line = line
        Symbol = symbol
        Span = source symbol
    }

let private memberName owner (memberValue: IFSharpMemberOrFunctionOrValue) =
    let shortName = memberValue.DisplayName

    match owner with
    | Some entity -> qualified entity + "." + shortName
    | None -> defaultArg memberValue.TryFullName shortName

let private memberLine (memberValue: IFSharpMemberOrFunctionOrValue) =
    let owner = memberValue.DeclaringEntity
    let parameters = memberValue.GenericParameters
    let name = memberName owner memberValue
    let isModule = owner |> Option.exists _.IsFSharpModule

    let inlineText =
        if memberValue.InlineAnnotation = FSharpInlineAnnotation.AlwaysInline then
            "inline "
        else
            ""

    let prefix =
        if memberValue.IsConstructor then
            "new "
        elif isModule then
            "val " + (if memberValue.IsMutable then "mutable " else "")
        elif memberValue.IsDispatchSlot then
            "abstract member "
        elif not memberValue.IsInstanceMember then
            "static member "
        else
            "member "

    let argument (parameter: IFSharpParameter) =
        let name =
            parameter.Name
            |> Option.map (fun name -> (if parameter.IsOptionalArg then "?" else "") + name + ":")
            |> Option.defaultValue ""

        (if parameter.IsParamArrayArg then "[<ParamArray>] " else "")
        + name
        + render 2 parameter.Type

    let groups = memberValue.CurriedParameterGroups

    let groups =
        if groups.IsEmpty && (memberValue.IsMethod || memberValue.IsConstructor) then
            [ [] ]
        else
            groups

    let signature =
        [
            for group in groups do
                if group.IsEmpty then
                    "unit"
                else
                    group |> List.map argument |> String.concat " * "
            if memberValue.IsConstructor then
                owner
                |> Option.map (fun entity -> qualified entity + genericParameters entity.GenericParameters)
                |> Option.defaultValue "unit"
            else
                typeName memberValue.ReturnParameter.Type
        ]
        |> String.concat " -> "

    let methods =
        if memberValue.IsProperty then
            let getter =
                memberValue.TryGetterMethod
                |> Option.exists (fun value -> publicAccess value.Accessibility)

            let setter =
                memberValue.TrySetterMethod
                |> Option.exists (fun value -> publicAccess value.Accessibility)

            " with "
            + String.concat
                ","
                [
                    if getter then
                        "get"

                        if setter then
                            "set"
                ]
        else
            ""

    prefix
    + access memberValue
    + inlineText
    + name
    + genericParameters parameters
    + " : "
    + signature
    + methods
    + constraints parameters

[<Struct; NoEquality; NoComparison>]
type private Candidate =
    | Entity of entity: IFSharpEntity
    | Member of memberValue: IFSharpMemberOrFunctionOrValue
    | Field of fieldOwner: IFSharpEntity * fieldValue: IFSharpField

let private candidates (cancellationToken: System.Threading.CancellationToken) (assembly: IFSharpAssemblySignature) =
    let rec entity (value: IFSharpEntity) =
        seq {
            cancellationToken.ThrowIfCancellationRequested()

            if value.IsNamespace then
                for nested in value.NestedEntities do
                    yield! entity nested
            elif publicAccess value.Accessibility then
                yield Entity value

                for memberValue in value.MembersFunctionsAndValues do
                    cancellationToken.ThrowIfCancellationRequested()
                    yield Member memberValue

                if not value.IsFSharpUnion && not value.IsFSharpRecord then
                    for field in value.FSharpFields do
                        yield Field(value, field)

                for nested in value.NestedEntities do
                    yield! entity nested
        }

    assembly.Entities |> Seq.collect entity

let private formatField (field: IFSharpField) =
    (if field.IsMutable then "mutable " else "")
    + field.Name
    + ":"
    + typeName field.FieldType

let private renderCandidate candidate =
    match candidate with
    | Member value -> entry value (memberLine value)
    | Field(owner, field) ->
        entry
            field
            ("val "
             + (if field.IsStatic then "static " else "")
             + qualified owner
             + "."
             + formatField field)
    | Entity value ->
        let parameters = value.GenericParameters
        let name = qualified value + genericParameters parameters

        let declaration =
            if value.IsFSharpModule then
                "module " + qualified value
            elif value.IsFSharpAbbreviation then
                "type "
                + name
                + " = "
                + (value.TryAbbreviatedType |> Option.map typeName |> Option.defaultValue "_")
            elif value.IsFSharpUnion && publicAccess value.RepresentationAccessibility then
                "type "
                + name
                + " = "
                + (value.UnionCases
                   |> List.filter (fun case -> publicAccess case.Accessibility)
                   |> List.map (fun case ->
                       case.Name
                       + (if case.Fields.IsEmpty then
                              ""
                          else
                              " of " + (case.Fields |> List.map formatField |> String.concat " * ")))
                   |> String.concat " | ")
            elif value.IsFSharpRecord && publicAccess value.RepresentationAccessibility then
                "type "
                + name
                + " = { "
                + (value.FSharpFields
                   |> List.filter (fun field -> publicAccess field.Accessibility)
                   |> List.map formatField
                   |> String.concat "; ")
                + " }"
            else
                "type "
                + name
                + " = "
                + (if value.IsInterface then "interface"
                   elif value.IsEnum then "enum"
                   elif value.IsValueType then "struct"
                   else "class")

        entry value (declaration + constraints parameters)

let declaredEntry (symbol: IFSharpSymbol) =
    match symbol with
    | :? IFSharpEntity as entity when not entity.IsNamespace && publicAccess entity.Accessibility -> Some(renderCandidate (Entity entity))
    | :? IFSharpMemberOrFunctionOrValue as value when
        publicAccess value.Accessibility
        && not value.IsCompilerGenerated
        && not value.IsPropertyAccessor
        && not value.IsEventAddMethod
        && not value.IsEventRemoveMethod
        && not value.IsExplicitInterfaceImplementation
        ->
        Some(renderCandidate (Member value))
    | :? IFSharpField as field when publicAccess field.Accessibility && not field.IsCompilerGenerated ->
        match field.DeclaringEntity with
        | Some owner when not owner.IsFSharpUnion && not owner.IsFSharpRecord -> Some(renderCandidate (Field(owner, field)))
        | _ -> None
    | _ -> None

let entries cancellationToken assembly (entryOf: IFSharpSymbol -> Entry option) =
    candidates cancellationToken assembly
    |> Seq.choose (function
        | Entity entity -> entryOf entity
        | Member memberValue -> entryOf memberValue
        | Field(_, field) -> entryOf field)
    |> Seq.distinctBy _.Line
    |> Seq.toList
