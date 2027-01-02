// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Text
open System.Text.RegularExpressions

open FSharp.Compiler.Symbols

/// The names the C# library gives to what an assembly declares. It finds a member only by exactly the text of
/// its own row, `IndexOf(string, int)`, so this repeats the format of Roslyn's `CSharpLibraryService`. The names
/// of tuple items are missing, FCS does not report them.
[<RequireQualifiedAccess>]
module internal CSharpNames =

    let private keywords =
        dict
            [
                "System.Boolean", "bool"
                "System.Byte", "byte"
                "System.Char", "char"
                "System.Decimal", "decimal"
                "System.Double", "double"
                "System.Int16", "short"
                "System.Int32", "int"
                "System.Int64", "long"
                "System.Object", "object"
                "System.SByte", "sbyte"
                "System.Single", "float"
                "System.String", "string"
                "System.UInt16", "ushort"
                "System.UInt32", "uint"
                "System.UInt64", "ulong"
                "System.Void", "void"
            ]

    let private operators =
        dict
            [
                "op_Addition", "+"
                "op_BitwiseAnd", "&"
                "op_BitwiseOr", "|"
                "op_Decrement", "--"
                "op_Division", "/"
                "op_Equality", "=="
                "op_ExclusiveOr", "^"
                "op_False", "false"
                "op_GreaterThan", ">"
                "op_GreaterThanOrEqual", ">="
                "op_Increment", "++"
                "op_Inequality", "!="
                "op_LeftShift", "<<"
                "op_LessThan", "<"
                "op_LessThanOrEqual", "<="
                "op_LogicalNot", "!"
                "op_Modulus", "%"
                "op_Multiply", "*"
                "op_OnesComplement", "~"
                "op_RightShift", ">>"
                "op_Subtraction", "-"
                "op_True", "true"
                "op_UnaryNegation", "-"
                "op_UnaryPlus", "+"
                "op_UnsignedRightShift", ">>>"
            ]

    let private arity = Regex(@"`(\d+)", RegexOptions.CultureInvariant)

    /// Compiled names carry only the number of type parameters: ``Dictionary`2.KeyCollection``. In metadata
    /// a nested type repeats the parameters of its containers, so its own list covers the whole name.
    let withTypeArguments (arguments: string[]) (compiledName: string) =
        let name = StringBuilder()
        let mutable copied = 0
        let mutable used = 0

        for number in arity.Matches compiledName |> Seq.cast<Match> do
            let count = int number.Groups[1].Value

            if used + count <= arguments.Length then
                name
                    .Append(compiledName, copied, number.Index - copied)
                    .Append('<')
                    .Append(String.Join(", ", arguments, used, count))
                    .Append('>')
                |> ignore

                copied <- number.Index + number.Length
                used <- used + count

        name.Append(compiledName, copied, compiledName.Length - copied).ToString()

    /// C# writes `nint` where the two are one type, and there the type has the interfaces of a number.
    let private isNumericIntPtr (definition: FSharpEntity) =
        definition.DeclaredInterfaces
        |> Seq.exists (fun interfaceType ->
            interfaceType.HasTypeDefinition
            && interfaceType.TypeDefinition.TryFullName = Some "System.Numerics.INumber`1")

    let rec private typeName (fsharpType: FSharpType) =
        let fsharpType = fsharpType.StripAbbreviations()

        let arguments () =
            fsharpType.GenericArguments |> Seq.map typeName |> Seq.toArray

        if fsharpType.IsGenericParameter then
            fsharpType.GenericParameter.Name
        elif fsharpType.IsStructTupleType then
            $"""(%s{String.Join(", ", arguments ())})"""
        elif fsharpType.IsTupleType then
            $"""System.Tuple<%s{String.Join(", ", arguments ())}>"""
        elif fsharpType.IsFunctionType then
            $"""Microsoft.FSharp.Core.FSharpFunc<%s{String.Join(", ", arguments ())}>"""
        else
            let definition = fsharpType.TypeDefinition

            // The format leaves `ref`, `in` and `out` unsaid.
            if definition.IsByRef then
                typeName fsharpType.GenericArguments[0]
            elif definition.IsArrayType then
                arrayName "" fsharpType
            else
                match definition.TryFullName with
                | Some "System.Nullable`1" -> $"%s{typeName fsharpType.GenericArguments[0]}?"
                | Some "System.IntPtr" when isNumericIntPtr definition -> "nint"
                | Some "System.UIntPtr" when isNumericIntPtr definition -> "nuint"
                | Some fullName ->
                    match keywords.TryGetValue fullName with
                    | true, keyword -> keyword
                    | _ -> withTypeArguments (arguments ()) fullName
                | None ->
                    match definition.LogicalName with
                    | "nativeptr`1" -> $"%s{typeName fsharpType.GenericArguments[0]}*"
                    | "voidptr" -> "void*"
                    | _ -> definition.DisplayName

    /// The brackets of the outer array come first: an array of `int[,]` is `int[][,]`.
    and private arrayName brackets (fsharpType: FSharpType) =
        if fsharpType.HasTypeDefinition && fsharpType.TypeDefinition.IsArrayType then
            let commas = String(',', fsharpType.TypeDefinition.ArrayRank - 1)
            arrayName $"%s{brackets}[%s{commas}]" (fsharpType.GenericArguments[0].StripAbbreviations())
        else
            typeName fsharpType + brackets

    let private parameterTypes (value: FSharpMemberOrFunctionOrValue) =
        String.Join(
            ", ",
            value.CurriedParameterGroups
            |> Seq.concat
            |> Seq.map (fun parameter -> typeName parameter.Type)
        )

    let private methodName (value: FSharpMemberOrFunctionOrValue) =
        match value.CompiledName with
        | "op_Implicit" -> $"implicit operator %s{typeName value.ReturnParameter.Type}"
        | "op_Explicit" -> $"explicit operator %s{typeName value.ReturnParameter.Type}"
        | name ->
            match operators.TryGetValue name with
            | true, token -> $"operator %s{token}"
            | _ when value.GenericParameters.Count = 0 -> name
            | _ -> $"""%s{name}<%s{String.Join(", ", value.GenericParameters |> Seq.map _.Name)}>"""

    let private valueName (value: FSharpMemberOrFunctionOrValue) =
        if value.IsEvent then
            value.DisplayNameCore
        elif value.IsProperty then
            match parameterTypes value with
            | "" -> value.DisplayNameCore
            | indexes -> $"this[%s{indexes}]"
        else
            let name =
                match value.DeclaringEntity with
                | Some entity when value.IsConstructor -> entity.DisplayNameCore
                | _ -> methodName value

            $"%s{name}(%s{parameterTypes value})"

    /// ValueNone for what the C# library does not list: an assembly compiled from F# keeps its F# row.
    let tryMemberName (symbol: FSharpSymbol) =
        match symbol with
        | _ when symbol.Assembly.IsFSharp -> ValueNone
        | :? FSharpMemberOrFunctionOrValue as value -> ValueSome(valueName value)
        | :? FSharpField as field -> ValueSome field.Name
        | _ -> ValueNone
