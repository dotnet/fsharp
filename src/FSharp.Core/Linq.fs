// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.FSharp.Linq.RuntimeHelpers

open System
open System.Collections.Generic
open System.Linq.Expressions
open System.Reflection
open Microsoft.FSharp.Collections
open Microsoft.FSharp.Core
open Microsoft.FSharp.Linq
open Microsoft.FSharp.Core.LanguagePrimitives.IntrinsicOperators
open Microsoft.FSharp.Reflection
open Microsoft.FSharp.Quotations
open Microsoft.FSharp.Quotations.Patterns
open Microsoft.FSharp.Quotations.DerivedPatterns

#nowarn "1204"

module LeafExpressionConverter =

    // The following is recognized as a LINQ 'member initialization pattern' in a quotation.
    let MemberInitializationHelper (_x:'T) : 'T =  raise (NotSupportedException "This function should not be called directly")

    // The following is recognized as a LINQ 'member initialization pattern' in a quotation.
    let NewAnonymousObjectHelper (_x:'T) : 'T =  raise (NotSupportedException "This function should not be called directly")

    // This is used to mark expressions inserted to satisfy C#'s design where, inside C#-compiler generated
    // LINQ expressions, they pass an argument or type T to an argument expecting Expression<T>.
    let ImplicitExpressionConversionHelper (_x:'T) : Expression<'T> = raise (NotSupportedException "This function should not be called directly")

    [<NoEquality; NoComparison>]
    type ConvEnv =
        {   varEnv : Map<Var, Expression>
            /// Inside a lambda that a LINQ provider receives as an expression tree, which, like a C# expression
            /// lambda, must not contain statements.
            inExpressionLambda : bool
            /// That lambda neither assigns nor runs a statement. Only then can a 'let' in it give way to its
            /// value: nothing is written between the place of the 'let' and the place of a read.
            substituteLets : bool
            /// The variables of the lets around, as opposed to the parameters of the lambdas around
            letVariables : ParameterExpression list
            /// Operators on enums stay nodes on the enum type that name the F# operator. LINQ providers read
            /// this shape in the trees of 'query'.
            keepEnumOperators : bool }
    let asExpr x = (x :> Expression)

    let isNamedType(typ:Type) = not (typ.IsArray || typ.IsByRef || typ.IsPointer)

    /// Determines if a property access on a derived union case type needs to be coerced to the declaring type.
    /// This handles the case where a property is defined on a specific union case type that inherits from the union type.
    let getUnionCaseCoercionType (objOpt: Expr option) (declaringType: Type) =
        if objOpt.IsSome &&
           FSharpType.IsUnion declaringType &&
           not (isNull declaringType.BaseType) &&
           FSharpType.IsUnion declaringType.BaseType then
            Some declaringType
        else
            None

    let usesNullAsTrueValue (unionType: Type) =
        unionType.GetCustomAttributes(typeof<CompilationRepresentationAttribute>, false)
        |> Array.exists (fun attr ->
            let flags = (attr :?> CompilationRepresentationAttribute).Flags
            (flags &&& CompilationRepresentationFlags.UseNullAsTrueValue) = CompilationRepresentationFlags.UseNullAsTrueValue)

    let equivHeadTypes (ty1:Type) (ty2:Type) =
        isNamedType(ty1) &&
        if ty1.IsGenericType then
            ty2.IsGenericType && Type.op_Equality(ty1.GetGenericTypeDefinition(), ty2.GetGenericTypeDefinition())
        else
            Type.op_Equality(ty1, ty2)

    let isFunctionType typ = equivHeadTypes typ typeof<int -> int>

    let getFunctionType typ =
        if not (isFunctionType typ) then invalidArg "typ" "cannot convert recursion except for function types"
        let tyargs = typ.GetGenericArguments()
        tyargs.[0], tyargs.[1]

    let StringConcat =
       methodhandleof (fun (x:objnull, y:objnull) -> String.Concat (x, y))
       |> MethodInfo.GetMethodFromHandle
       :?> MethodInfo

    let SubstHelperRaw (q:Expr, x:Var array, y:objnull array) : Expr =
        let d = Map.ofArray (Array.zip x y)
        q.Substitute(fun v -> v |> d.TryFind |> Option.map (fun x -> Expr.Value (x, v.Type)))

    let SubstHelper<'T> (q:Expr, x:Var array, y:objnull array) : Expr<'T> =
        SubstHelperRaw(q, x, y) |> Expr.Cast

    let showAll =
        BindingFlags.Public ||| BindingFlags.NonPublic

    // For the getter of a nullary union case: its static property, or the getter itself to keep the call.
    // Weak keys, so the cache does not keep types in collectible assemblies alive.
    let nullaryCaseMembers = System.Runtime.CompilerServices.ConditionalWeakTable<MethodInfo, MemberInfo>()

    let getNullaryCaseMember (unionType: Type) (getter: MethodInfo) =
        match nullaryCaseMembers.TryGetValue getter with
        | true, caseMember -> caseMember
        | _ ->
            nullaryCaseMembers.GetValue(getter, fun _ ->
                let caseProperty =
                    if usesNullAsTrueValue unionType then None
                    else
                        unionType.GetProperties(BindingFlags.Static ||| showAll)
                        |> Array.tryFind (fun p -> getter.Equals(p.GetGetMethod(true)))
                match caseProperty with
                | Some p -> p :> MemberInfo
                | None -> getter :> MemberInfo)

    let getNonNullableType typ = match Nullable.GetUnderlyingType typ with null -> typ | t -> t

    // https://github.com/dotnet/runtime/blob/fa779e8cb2b5868a0ac2fd4215f39ffb91f0dab0/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L72
    /// Can LINQ Expressions' BinaryExpression's (Left/Right)Shift construct a SimpleBinaryExpression from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsInteger typ =
        let typ = getNonNullableType typ
        not typ.IsEnum &&
        match Type.GetTypeCode typ with
        | TypeCode.Byte
        | TypeCode.SByte
        | TypeCode.Int16
        | TypeCode.Int32
        | TypeCode.Int64
        | TypeCode.UInt16
        | TypeCode.UInt32
        | TypeCode.UInt64 -> true
        | _ -> false

    // https://github.com/dotnet/runtime/blob/fa779e8cb2b5868a0ac2fd4215f39ffb91f0dab0/src/libraries/System.Linq.Expressions/src/System/Linq/Expressions/BinaryExpression.cs#L2226
    /// Can LINQ Expressions' BinaryExpression's (Left/Right)Shift construct a SimpleBinaryExpression from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsSimpleShift left right =
        isLinqExpressionsInteger left && getNonNullableType right = typeof<int>

    // https://github.com/dotnet/runtime/blob/cf7e7a46f8a4a6225a8f1e059a846ccdebf0454c/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L110
    /// Can LINQ Expressions' (UnaryExpression/BinaryExpression)'s arithmetic operations construct a (SimpleBinaryExpression/UnaryExpression) from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsArithmeticType typ =
        let typ = getNonNullableType typ
        not typ.IsEnum &&
        match Type.GetTypeCode typ with
        | TypeCode.Int16
        | TypeCode.Int32
        | TypeCode.Int64
        | TypeCode.Double
        | TypeCode.Single
        | TypeCode.UInt16
        | TypeCode.UInt32
        | TypeCode.UInt64 -> true
        | _ -> false

    // https://github.com/dotnet/runtime/blob/7bd472498e690e9421df86d5a9d728faa939742c/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L132
    /// Can LINQ Expressions' UnaryExpression.(Checked)Negate construct a UnaryExpression from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsArithmeticTypeButNotUnsignedInt typ =
        isLinqExpressionsArithmeticType typ &&
        let typ = getNonNullableType typ
        not typ.IsEnum &&
        match Type.GetTypeCode typ with
        | TypeCode.UInt16
        | TypeCode.UInt32
        | TypeCode.UInt64 -> false
        | _ -> true

    // https://github.com/dotnet/runtime/blob/7bd472498e690e9421df86d5a9d728faa939742c/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L149
    /// Can LINQ Expressions' (UnaryExpression.Not/BinaryExpression.Binary(And/Or/ExclusiveOr)) construct a (UnaryExpression/SimpleBinaryExpression) from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsIntegerOrBool typ =
        let typ = getNonNullableType typ
        not typ.IsEnum &&
        match Type.GetTypeCode typ with
        | TypeCode.Int64
        | TypeCode.Int32
        | TypeCode.Int16
        | TypeCode.UInt64
        | TypeCode.UInt32
        | TypeCode.UInt16
        | TypeCode.Boolean
        | TypeCode.SByte
        | TypeCode.Byte -> true
        | _ -> false

    /// The F# operator to pass as the user-defined method, or null where LINQ Expressions have the operator built in
    let operatorMethod isBuiltIn fallback (typeArgs: Type array) : MethodInfo =
        if isBuiltIn then null
        else (MethodInfo.GetMethodFromHandle fallback :?> MethodInfo).MakeGenericMethod typeArgs

    /// LINQ Expressions' built-in operators reject enums, so, like C#, apply the operator to the underlying type and convert the result back.
    let onUnderlyingType (enumType: Type) operator =
        Expression.Convert(operator (Enum.GetUnderlyingType enumType), enumType) |> asExpr

    // https://github.com/dotnet/runtime/blob/7bd472498e690e9421df86d5a9d728faa939742c/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L47
    /// Can LINQ Expressions' BinaryExpression's comparison operations construct a (SimpleBinaryExpression/LogicalBinaryExpression) from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsNumeric typ =
        let typ = getNonNullableType typ
        not typ.IsEnum &&
        match Type.GetTypeCode typ with
        | TypeCode.Char
        | TypeCode.SByte
        | TypeCode.Byte
        | TypeCode.Int16
        | TypeCode.Int32
        | TypeCode.Int64
        | TypeCode.Double
        | TypeCode.Single
        | TypeCode.UInt16
        | TypeCode.UInt32
        | TypeCode.UInt64 -> true
        | _ -> false

    // https://github.com/dotnet/runtime/blob/afaf666eff08435123eb649ac138419f4c9b9344/src/libraries/System.Linq.Expressions/src/System/Linq/Expressions/BinaryExpression.cs#L1047
    /// Can LINQ Expressions' BinaryExpression's equality operations provide built-in structural equality from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsStructurallyEquatable typ =
        isLinqExpressionsNumeric typ || typ = typeof<bool> || getNonNullableType(typ).IsEnum

    // https://github.com/dotnet/runtime/blob/4c92aef2b08f9c4374c520e7e664a44f1ad8ce56/src/libraries/System.Linq.Expressions/src/System/Linq/Expressions/BinaryExpression.cs#L1221
    /// Can LINQ Expressions' BinaryExpression's comparison operations provide built-in comparison from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsComparable = isLinqExpressionsNumeric

    /// Can LINQ Expressions' BinaryExpression's equality operations provide built-in equality from the type in question? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsEquatable typ =
        isLinqExpressionsStructurallyEquatable typ || typ = typeof<obj>

    /// Can LINQ Expressions' BinaryExpression's conversion operations provide built-in conversion from source to dest? Otherwise, use the F# operator as the user-defined method.
    let isLinqExpressionsConvertible source dest =
        // https://github.com/dotnet/runtime/blob/4c92aef2b08f9c4374c520e7e664a44f1ad8ce56/src/libraries/System.Linq.Expressions/src/System/Linq/Expressions/UnaryExpression.cs#L757
        // expression.Type.HasIdentityPrimitiveOrNullableConversionTo(type) || expression.Type.HasReferenceConversionTo(type))
        // In other words, source.HasIdentityPrimitiveOrNullableConversionTo dest || source.HasReferenceConversionTo dest

        // https://github.com/dotnet/runtime/blob/4c92aef2b08f9c4374c520e7e664a44f1ad8ce56/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L532
        let isConvertible typ =
            let typ = getNonNullableType typ
            typ.IsEnum ||
            match Type.GetTypeCode typ with
            | TypeCode.Boolean
            | TypeCode.Byte
            | TypeCode.SByte
            | TypeCode.Int16
            | TypeCode.Int32
            | TypeCode.Int64
            | TypeCode.UInt16
            | TypeCode.UInt32
            | TypeCode.UInt64
            | TypeCode.Single
            | TypeCode.Double
            | TypeCode.Char -> true
            | _ -> false
        // https://github.com/dotnet/runtime/blob/4c92aef2b08f9c4374c520e7e664a44f1ad8ce56/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L229
        // HasIdentityPrimitiveOrNullableConversionTo
        getNonNullableType(source).IsEquivalentTo dest
        || dest.IsEquivalentTo(getNonNullableType source)
        || isConvertible source && isConvertible dest
           && (getNonNullableType dest <> typeof<bool> || source.IsEnum && source.GetEnumUnderlyingType() = typeof<bool>)

        ||
        // https://github.com/dotnet/runtime/blob/4c92aef2b08f9c4374c520e7e664a44f1ad8ce56/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L458
        // IsLegalExplicitVariantDelegateConversion
        // https://github.com/dotnet/runtime/blob/4c92aef2b08f9c4374c520e7e664a44f1ad8ce56/src/libraries/System.Linq.Expressions/src/System/Dynamic/Utils/TypeUtils.cs#L260
        // HasReferenceConversionTo
        let rec hasReferenceConversionTo source dest =

            // { if (source == typeof(void) || dest == typeof(void)) return false; } invalidates an identity conversion. This is handled by the IsEquivalentTo check above.
            let nnSourceType, nnDestType = getNonNullableType source, getNonNullableType dest

            // Down conversion
            nnSourceType.IsAssignableFrom nnDestType
            // Up conversion
            || nnDestType.IsAssignableFrom nnSourceType

            // Interface conversion
            || source.IsInterface || dest.IsInterface

            // The following part shouldn't be needed for our usage of isLinqExpressionsConvertible here because we only use this for potentially nullable built-in numeric types
(*
            // Variant delegate conversion
            if (IsLegalExplicitVariantDelegateConversion(source, dest))
            {
                return true;
            }

            // Object conversion handled by assignable above.
            Debug.Assert(source != typeof(object) && dest != typeof(object));

            return (source.IsArray || dest.IsArray) && StrictHasReferenceConversionTo(source, dest, true);
*)
        hasReferenceConversionTo source dest
    let SpecificCallToMethodInfo (minfo: MethodInfo) =
        let isg1 = minfo.IsGenericMethod
        let gmd = if isg1 then minfo.GetGenericMethodDefinition() else null
        (fun tm ->
            match tm with
            | Call(obj, minfo2, args)
                when (
                        minfo.MetadataToken = minfo2.MetadataToken &&
                        if isg1 then minfo2.IsGenericMethod && gmd = minfo2.GetGenericMethodDefinition()
                        else minfo = minfo2
                     ) ->
                Some (obj, minfo2, args)
            | _ -> None)

    let (|SpecificCallToMethod|_|) (mhandle: RuntimeMethodHandle) =
        let minfo = (MethodInfo.GetMethodFromHandle mhandle) :?> MethodInfo
        SpecificCallToMethodInfo minfo
    let (|GenericArgs|) (minfo: MethodInfo) = minfo.GetGenericArguments()

    let (|PhysicalEqualityQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> LanguagePrimitives.PhysicalEquality x y))
    let (|GenericEqualityQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> LanguagePrimitives.GenericEquality x y))
    let (|EqualsQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x = y))
    let (|GreaterQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x > y))
    let (|GreaterEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x >= y))
    let (|LessQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x < y))
    let (|LessEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x <= y))
    let (|NotEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x <> y))

    let (|StaticEqualsQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x:int, y:int) -> NonStructuralComparison.(=) x y))
    let (|StaticGreaterQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x:int, y:int) -> NonStructuralComparison.(>) x y))
    let (|StaticGreaterEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x:int, y:int) -> NonStructuralComparison.(>=) x y))
    let (|StaticLessQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x:int, y:int) -> NonStructuralComparison.(<) x y))
    let (|StaticLessEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x:int, y:int) -> NonStructuralComparison.(<=) x y))
    let (|StaticNotEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x:int, y:int) -> NonStructuralComparison.(<>) x y))

    let (|NullableEqualsQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?=  ) x y))
    let (|NullableNotEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?<> ) x y))
    let (|NullableGreaterQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?>  ) x y))
    let (|NullableGreaterEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?>= ) x y))
    let (|NullableLessQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?<  ) x y))
    let (|NullableLessEqQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?<= ) x y))

    let (|NullableEqualsNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?=?  ) x y))
    let (|NullableNotEqNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?<>? ) x y))
    let (|NullableGreaterNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?>?  ) x y))
    let (|NullableGreaterEqNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?>=? ) x y))
    let (|NullableLessNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?<?  ) x y))
    let (|NullableLessEqNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?<=? ) x y))

    let (|EqualsNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( =?  ) x y))
    let (|NotEqNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( <>? ) x y))
    let (|GreaterNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( >?  ) x y))
    let (|GreaterEqNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( >=? ) x y))
    let (|LessNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( <?  ) x y))
    let (|LessEqNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( <=? ) x y))

    let (|MakeDecimalQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (a1, a2, a3, a4, a5) -> LanguagePrimitives.IntrinsicFunctions.MakeDecimal a1 a2 a3 a4 a5))

    let (|NullablePlusQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?+ ) x y))
    let (|NullablePlusNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?+? ) x y))
    let (|PlusNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( +? ) x y))

    let (|NullableMinusQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?- ) x y))
    let (|NullableMinusNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?-? ) x y))
    let (|MinusNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( -? ) x y))

    let (|NullableMultiplyQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?* ) x y))
    let (|NullableMultiplyNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?*? ) x y))
    let (|MultiplyNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( *? ) x y))

    let (|NullableDivideQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?/ ) x y))
    let (|NullableDivideNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?/? ) x y))
    let (|DivideNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( /? ) x y))

    let (|NullableModuloQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?% ) x y))
    let (|NullableModuloNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( ?%? ) x y))
    let (|ModuloNullableQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> NullableOperators.( %? ) x y))

    let (|NotQ|_|) =  (|SpecificCallToMethod|_|) (methodhandleof not)
    let (|NegQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x:int) -> -x))
    let (|PlusQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x + y))
    let (|DivideQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x / y))
    let (|MinusQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x - y))
    let (|MultiplyQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x * y))
    let (|ModuloQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x % y))
    let (|ShiftLeftQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x <<< y))
    let (|ShiftRightQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x >>> y))
    let (|BitwiseAndQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x &&& y))
    let (|BitwiseOrQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x ||| y))
    let (|BitwiseXorQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> x ^^^ y))
    let (|BitwiseNotQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof ( ~~~ ))
    let (|CheckedNeg|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.( ~-))
    let (|CheckedPlusQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> Checked.( + ) x y))
    let (|CheckedMinusQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> Checked.( - ) x y))
    let (|CheckedMultiplyQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> Checked.( * ) x y))

    let (|ConvCharQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof char)
    let (|ConvDecimalQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof decimal)
    let (|ConvFloatQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof float)
    let (|ConvFloat32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof float32)
    let (|ConvSByteQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof sbyte)

    let (|ConvInt16Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof int16)
    let (|ConvInt32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof int32)
    let (|ConvIntQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof int)
    let (|ConvInt64Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof int64)
    let (|ConvByteQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof byte)
    let (|ConvUInt16Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof uint16)
    let (|ConvUInt32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof uint32)
    let (|ConvUInt64Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof uint64)
    let (|ConvIntPtrQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof nativeint)
    let (|ConvUIntPtrQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof unativeint)

    let (|ConvInt8Q|_|) = SpecificCallToMethodInfo (typeof<ConvEnv>.Assembly.GetType("Microsoft.FSharp.Core.ExtraTopLevelOperators").GetMethod("ToSByte"))
    let (|ConvUInt8Q|_|) = SpecificCallToMethodInfo (typeof<ConvEnv>.Assembly.GetType("Microsoft.FSharp.Core.ExtraTopLevelOperators").GetMethod("ToByte"))
    let (|ConvDoubleQ|_|) = SpecificCallToMethodInfo (typeof<ConvEnv>.Assembly.GetType("Microsoft.FSharp.Core.ExtraTopLevelOperators").GetMethod("ToDouble"))
    let (|ConvSingleQ|_|) = SpecificCallToMethodInfo (typeof<ConvEnv>.Assembly.GetType("Microsoft.FSharp.Core.ExtraTopLevelOperators").GetMethod("ToSingle"))

    let (|ConvNullableCharQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.char)
    let (|ConvNullableDecimalQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.decimal)
    let (|ConvNullableFloatQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.float)
    let (|ConvNullableDoubleQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.double)
    let (|ConvNullableFloat32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.float32)
    let (|ConvNullableSingleQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.single)
    let (|ConvNullableSByteQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.sbyte)
    let (|ConvNullableInt8Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.int8)
    let (|ConvNullableInt16Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.int16)
    let (|ConvNullableInt32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.int32)
    let (|ConvNullableIntQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.int)
    let (|ConvNullableInt64Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.int64)
    let (|ConvNullableByteQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.byte)
    let (|ConvNullableUInt8Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.uint8)
    let (|ConvNullableUInt16Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.uint16)
    let (|ConvNullableUInt32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.uint32)
    let (|ConvNullableUInt64Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.uint64)
    let (|ConvNullableIntPtrQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.nativeint)
    let (|ConvNullableUIntPtrQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Nullable.unativeint)

    let (|UnboxGeneric|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun x -> LanguagePrimitives.IntrinsicFunctions.UnboxGeneric x))
    let (|TypeTestGeneric|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun x -> LanguagePrimitives.IntrinsicFunctions.TypeTestGeneric x))
    let (|CheckedConvCharQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.char)
    let (|CheckedConvSByteQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.sbyte)
    let (|CheckedConvInt8Q|_|) = SpecificCallToMethodInfo (typeof<ConvEnv>.Assembly.GetType("Microsoft.FSharp.Core.ExtraTopLevelOperators+Checked").GetMethod("ToSByte"))
    let (|CheckedConvUInt8Q|_|) = SpecificCallToMethodInfo (typeof<ConvEnv>.Assembly.GetType("Microsoft.FSharp.Core.ExtraTopLevelOperators+Checked").GetMethod("ToByte"))
    let (|CheckedConvInt16Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.int16)
    let (|CheckedConvInt32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.int32)
    let (|CheckedConvInt64Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.int64)
    let (|CheckedConvByteQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.byte)
    let (|CheckedConvUInt16Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.uint16)
    let (|CheckedConvUInt32Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.uint32)
    let (|CheckedConvUInt64Q|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.uint64)
    let (|CheckedConvIntPtrQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.nativeint)
    let (|CheckedConvUIntPtrQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof Checked.unativeint)
    let (|ImplicitExpressionConversionHelperQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof
                                                                                    ImplicitExpressionConversionHelper)
    let (|MemberInitializationHelperQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof MemberInitializationHelper)
    let (|NewAnonymousObjectHelperQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof NewAnonymousObjectHelper)
    let (|ArrayLookupQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun (x, y) -> LanguagePrimitives.IntrinsicFunctions.GetArray x y))
    // QuotationToLambdaExpression is defined after the converter, so it cannot be named with methodhandleof here.
    let (|QuotationToLambdaExpressionQ|_|) = SpecificCallToMethodInfo (typeof<ConvEnv>.DeclaringType.GetMethod "QuotationToLambdaExpression")

    //let (|ArrayAssignQ|_|) = (|SpecificCallToMethod|_|) (methodhandleof (fun -> LanguagePrimitives.IntrinsicFunctions.SetArray : int array -> int -> int -> unit))
    //let (|ArrayTypeQ|_|) (ty:System.Type) = if ty.IsArray && ty.GetArrayRank() = 1 then Some (ty.GetElementType()) else None
    let substHelperMeth =
        methodhandleof (fun (x:Expr, y:Var array, z:objnull array) -> SubstHelper<obj> (x, y, z))
        |> MethodInfo.GetMethodFromHandle
        :?> MethodInfo

    let substHelperRawMeth =
        methodhandleof (fun (x:Expr, y:Var array, z:objnull array) -> SubstHelperRaw (x, y, z))
        |> MethodInfo.GetMethodFromHandle
        :?> MethodInfo

    let (-->) ty1 ty2 = FSharpType.MakeFunctionType(ty1, ty2)

    /// Extract member initialization expression stored in 'MemberInitializationHelper' (by QueryExtensions.fs)
    let rec (|Sequentials|) = function
        | Sequential(a, Sequentials (b, c)) -> (a :: b, c)
        | a -> [], a

    let (|MemberInitializationQ|_|) = function
        | MemberInitializationHelperQ (None, _, [  Sequentials (propSets, init) ]) -> Some (init, propSets)
        | _ -> None

    /// Extract construction of anonymous object noted by use of in 'NewAnonymousObjectHelper' (by QueryExtensions.fs)
    let (|NewAnonymousObjectQ|_|) = function
        | NewAnonymousObjectHelperQ (None, _, [ NewObject(ctor, args) ]) -> Some (ctor, args)
        | _ -> None

    /// Extract nullable constructions
    let (|NullableConstruction|_|) = function
      | NewObject(c, [arg]) when equivHeadTypes c.DeclaringType typeof<Nullable<int>> -> Some arg
      | _ -> None

    /// Whether the application asks for the lets in lambdas handed to a LINQ provider to give way to their values, with
    /// the AppContext switch 'Switch.Microsoft.FSharp.Linq.ReplaceLetsInExpressionLambdas'. It is off by default, and
    /// then every let stays a block.
    let replacesLets () =
        match AppContext.TryGetSwitch "Switch.Microsoft.FSharp.Linq.ReplaceLetsInExpressionLambdas" with
        | true, isEnabled -> isEnabled
        | _ -> false

    /// Whether the expression assigns or runs statements, which no provider translates
    let rec hasStatements (expr: Expr) =
        match expr with
        | VarSet _
        | PropertySet _
        | FieldSet _
        | AddressSet _
        | Sequential _
        | WhileLoop _
        | ForIntegerRangeLoop _
        | TryWith _
        | TryFinally _ -> true
        | ExprShape.ShapeVar _ -> false
        | ExprShape.ShapeLambda (_, body) -> hasStatements body
        | ExprShape.ShapeCombination (_, args) -> List.exists hasStatements args

    /// A conversion of a reference to a type its object already has, which runs no code, cannot fail and gives
    /// the same object. Boxing does not: each box is an object of its own.
    let isUpcast (conversion: UnaryExpression) =
        match conversion.Method with
        | null ->
            (conversion.NodeType = ExpressionType.Convert || conversion.NodeType = ExpressionType.TypeAs)
            && not conversion.Operand.Type.IsValueType
            && conversion.Type.IsAssignableFrom conversion.Operand.Type
        | _ -> false

    /// A type whose values cannot change and have no identity, so that its methods give an equal result for
    /// equal arguments every time: a number, a string, a date and the like, and a nullable of one of those
    let rec isPlainValueType (ty: Type) =
        ty.IsPrimitive
        || ty.IsEnum
        || Type.op_Equality (ty, typeof<string>)
        || Type.op_Equality (ty, typeof<decimal>)
        || Type.op_Equality (ty, typeof<DateTime>)
        || Type.op_Equality (ty, typeof<DateTimeOffset>)
        || Type.op_Equality (ty, typeof<TimeSpan>)
        || Type.op_Equality (ty, typeof<Guid>)
        || (ty.IsGenericType
            && Type.op_Equality (ty.GetGenericTypeDefinition (), typedefof<Nullable<_>>)
            && isPlainValueType (ty.GetGenericArguments().[0]))

    /// A method of a plain value that gives a plain value, like 'ToUpper' of a string
    let isPlainValueMethod (call: MethodCallExpression) =
        match call.Object with
        | null -> false
        | _ -> isPlainValueType call.Method.DeclaringType && isPlainValueType call.Type

    /// Whether the expression reads the data a lambda is given: a parameter of a lambda in the tree, or a member
    /// of one. The variable of a 'let' is no such parameter.
    let rec isElementRead (letVariables: ParameterExpression list) (expr: Expression) =
        match expr with
        | :? ParameterExpression as parameter ->
            not (letVariables |> List.exists (fun variable -> obj.ReferenceEquals (variable, parameter)))
        | :? MemberExpression as read ->
            match read.Expression with
            | null -> false
            // A struct can be changed in place by a call on it: its members are no stable reads
            | source -> (not source.Type.IsValueType || isPlainValueType source.Type) && isElementRead letVariables source
        | :? UnaryExpression as conversion -> isUpcast conversion && isElementRead letVariables conversion.Operand
        | _ -> false

    /// A conversion between primitive types that runs no code of the user's and cannot fail
    let isPrimitiveConversion (conversion: UnaryExpression) =
        conversion.NodeType = ExpressionType.Convert
        && (match conversion.Method with
            | null -> true
            | _ -> false)
        && conversion.Type.IsPrimitive
        && conversion.Operand.Type.IsPrimitive

    /// An operand of arithmetic that a 'let' may give way to: a constant or the data a lambda is given, as a number
    /// of another type if it has to be. Not arithmetic itself, so that a value does not grow with every 'let' that
    /// builds on it.
    let isOperand (letVariables: ParameterExpression list) (expr: Expression) =
        match expr with
        | :? ConstantExpression -> true
        | :? UnaryExpression as conversion when isPrimitiveConversion conversion ->
            conversion.Operand :? ConstantExpression || isElementRead letVariables conversion.Operand
        | _ -> isElementRead letVariables expr

    /// A constant integer of a fixed width other than 0, which fails a division, and -1, which overflows the division of
    /// the smallest integer. A native integer or a character is no such number, and 'Convert.ToDecimal' throws for
    /// both: a division by one of those is taken as one that can fail.
    let isDivisorThatCannotFail (divisor: ConstantExpression) =
        match divisor.Value with
        | null -> false
        | value ->
            match Type.GetTypeCode (value.GetType ()) with
            | TypeCode.SByte
            | TypeCode.Byte
            | TypeCode.Int16
            | TypeCode.UInt16
            | TypeCode.Int32
            | TypeCode.UInt32
            | TypeCode.Int64
            | TypeCode.UInt64 ->
                let number = Convert.ToDecimal value
                number <> 0m && number <> -1m
            | _ -> false

    /// A division or remainder that cannot fail: one of floating point numbers, which give infinity or NaN, or one of
    /// integers by a constant other than 0 and -1, which overflows for the smallest integer
    let isSafeDivision (operation: BinaryExpression) =
        (operation.NodeType = ExpressionType.Divide || operation.NodeType = ExpressionType.Modulo)
        && operation.Type.IsPrimitive
        && (Type.op_Equality (operation.Type, typeof<float>)
            || Type.op_Equality (operation.Type, typeof<float32>)
            || (match operation.Right with
                | :? ConstantExpression as divisor -> isDivisorThatCannotFail divisor
                | _ -> false))

    /// An addition, subtraction or multiplication of plain values, or a division that cannot fail: it runs no code of
    /// the user's
    let isPlainArithmetic (operation: BinaryExpression) =
        (operation.NodeType = ExpressionType.Add
         || operation.NodeType = ExpressionType.Subtract
         || operation.NodeType = ExpressionType.Multiply
         || isSafeDivision operation)
        && isPlainValueType operation.Type
        && (match operation.Method with
            | null -> true
            | meth -> isPlainValueType meth.DeclaringType)

    /// Whether the expression only reads: a constant, the data a lambda is given, what a member or method of a
    /// plain value makes of those, or plain arithmetic on those. Where a 'let' gives such a read a name, the read
    /// can be made wherever the name is used, and as often as it is used.
    let rec isRead (letVariables: ParameterExpression list) (expr: Expression) =
        match expr with
        | :? ConstantExpression -> true
        | :? BinaryExpression as arithmetic when isPlainArithmetic arithmetic ->
            isOperand letVariables arithmetic.Left && isOperand letVariables arithmetic.Right
        | :? MemberExpression as read when isPlainValueType read.Member.DeclaringType ->
            match read.Expression with
            | null -> false
            | source -> isRead letVariables source
        | :? UnaryExpression as conversion when isUpcast conversion -> isRead letVariables conversion.Operand
        // The arguments are no calls themselves: a value that mentions another one several times would
        // otherwise grow with every 'let' that builds on it.
        | :? MethodCallExpression as call ->
            isPlainValueMethod call
            && isRead letVariables call.Object
            // The method can run code of the user's on an argument that is no plain value, as often as it is made
            && call.Arguments
               |> Seq.forall (fun argument ->
                   isPlainValueType argument.Type
                   && (argument :? ConstantExpression || isElementRead letVariables argument))
        | _ -> isElementRead letVariables expr

    /// The number of operations in an expression that is plain arithmetic, of any depth, on constants and on the data a
    /// lambda is given. ValueNone for any other expression.
    let rec arithmeticOperations (letVariables: ParameterExpression list) (expr: Expression) =
        match expr with
        | :? BinaryExpression as arithmetic when isPlainArithmetic arithmetic ->
            match arithmeticOperations letVariables arithmetic.Left, arithmeticOperations letVariables arithmetic.Right with
            | ValueSome left, ValueSome right -> ValueSome (left + right + 1)
            | _ -> ValueNone
        | _ when isOperand letVariables expr -> ValueSome 0
        | :? UnaryExpression as conversion when isPrimitiveConversion conversion -> arithmeticOperations letVariables conversion.Operand
        | _ -> ValueNone

    /// Whether the expression is plain arithmetic, of a size that can be repeated where a nested lambda mentions it. The
    /// bound keeps a value from growing with every 'let' that builds on it.
    let isSmallArithmetic letVariables expr =
        match arithmeticOperations letVariables expr with
        | ValueSome operations -> operations <= 16
        | ValueNone -> false

    /// Whether the read of the variable is the first thing that evaluating the expression does, on every path:
    /// before it come only constants and reads of other variables. The value of the variable can then be
    /// computed at that read instead of before the expression, and nothing can tell the difference.
    let readsFirst (variable: ParameterExpression) (expr: Expression) =
        // ValueSome true: the variable is read. ValueSome false: nothing ran so far, what comes next may read
        // it. ValueNone: something else ran, or may not run at all.
        let rec walk (node: Expression) =
            match node with
            | null -> ValueSome false
            | :? ParameterExpression as other ->
                if obj.ReferenceEquals (other, variable) then ValueSome true
                // What computes the value can change a struct in place, so the struct has to be read after it
                elif other.Type.IsValueType && not (isPlainValueType other.Type) then ValueNone
                else ValueSome false
            | :? ConstantExpression
            | :? DefaultExpression
            // A lambda only runs later, any number of times
            | :? LambdaExpression -> ValueSome false
            | :? UnaryExpression as unary ->
                if unary.NodeType = ExpressionType.Quote then ValueSome false
                elif isUpcast unary then walk unary.Operand
                else thenRuns [ unary.Operand ]
            | :? BinaryExpression as binary ->
                match binary.NodeType with
                | ExpressionType.Assign -> walk binary.Right
                // The right side runs on some paths only
                | ExpressionType.AndAlso
                | ExpressionType.OrElse
                | ExpressionType.Coalesce -> thenRuns [ binary.Left ]
                | _ -> thenRuns [ binary.Left; binary.Right ]
            | :? ConditionalExpression as choice -> thenRuns [ choice.Test ]
            | :? MemberExpression as read -> thenRuns [ read.Expression ]
            | :? TypeBinaryExpression as test -> thenRuns [ test.Expression ]
            | :? MethodCallExpression as call -> thenRuns (call.Object :: List.ofSeq call.Arguments)
            | :? NewExpression as construction -> thenRuns (List.ofSeq construction.Arguments)
            | :? InvocationExpression as invocation -> thenRuns (invocation.Expression :: List.ofSeq invocation.Arguments)
            | :? NewArrayExpression as array when array.NodeType = ExpressionType.NewArrayInit -> inOrder (List.ofSeq array.Expressions)
            | :? BlockExpression as block -> inOrder (List.ofSeq block.Expressions)
            | _ -> ValueNone

        // The parts run one after another
        and inOrder (parts: Expression list) =
            match parts with
            | [] -> ValueSome false
            | part :: rest ->
                match walk part with
                | ValueSome false -> inOrder rest
                | reached -> reached

        // The parts run one after another, and then the node itself runs
        and thenRuns (parts: Expression list) =
            match inOrder parts with
            | ValueSome false -> ValueNone
            | reached -> reached

        walk expr = ValueSome true
    /// Puts an expression in the place of every occurrence of another one, such as a variable, and counts them
    type Replacement (target: Expression, replacement: Expression) =
        inherit ExpressionVisitor ()

        member val Count = 0 with get, set

        override this.Visit (node: Expression) : Expression =
            if obj.ReferenceEquals (node, target) then
                this.Count <- this.Count + 1
                replacement
            else
                base.Visit node

    /// Whether evaluating the expression makes an object: a call or an addition with an object as its result, like the
    /// upper case of a string. Evaluated twice, it gives two objects.
    let makesNewObject (expr: Expression) =
        not expr.Type.IsValueType && (expr :? MethodCallExpression || expr :? BinaryExpression)

    /// Whether the expression may give the object of a value: the value itself, a method or an operator of a string,
    /// number or date that gives an object, which can be the one it got ('Substring 0', 'Trim' and '+ ""' do give it
    /// back), and a choice or a block of those
    let rec mayGiveObjectOf (value: Expression) (expr: Expression) =
        match expr with
        | null -> false
        | _ when obj.ReferenceEquals (expr, value) -> true
        | :? MethodCallExpression as call when isPlainValueType call.Method.DeclaringType && not call.Type.IsValueType ->
            mayGiveObjectOf value call.Object || call.Arguments |> Seq.exists (mayGiveObjectOf value)
        | :? BinaryExpression as operation when
            not operation.Type.IsValueType
            && (match operation.Method with
                | null -> false
                | operator -> isPlainValueType operator.DeclaringType)
            ->
            mayGiveObjectOf value operation.Left || mayGiveObjectOf value operation.Right
        | :? UnaryExpression as conversion when isUpcast conversion -> mayGiveObjectOf value conversion.Operand
        | :? ConditionalExpression as choice -> mayGiveObjectOf value choice.IfTrue || mayGiveObjectOf value choice.IfFalse
        | :? BlockExpression as block -> mayGiveObjectOf value block.Result
        | _ -> false

    /// Finds where the object of a value goes to a place that can tell one object from another of the same value, and
    /// counts those places. A method, an operator or a member of a string, number or date only looks at what the object
    /// holds when it gives a number or a boolean; when it gives an object, that can be the one it got, and then the
    /// place is where that object goes in turn. Every other place can tell: a method of the user's, a constructor, an
    /// argument of 'ReferenceEquals', the result of a lambda, a variable.
    type ObjectIdentityUses (value: Expression) =
        inherit ExpressionVisitor ()

        let parents = Stack<Expression> ()
        let mutable lambdas = 0

        /// The number of places that can tell one object from another
        member val Places = 0 with get, set
        /// One of them is in a lambda inside the scope of the variable, which runs as often as it is called
        member val PlaceInLambda = false with get, set

        member private this.Place (count: int) =
            this.Places <- this.Places + count

            if lambdas > 0 then
                this.PlaceInLambda <- true

        /// Whether the object only goes on to the parent, or is only looked at there
        member private this.GoesOn (parent: Expression) (child: Expression) =
            match parent with
            | :? MethodCallExpression as call -> isPlainValueType call.Method.DeclaringType
            | :? BinaryExpression as operation ->
                match operation.Method with
                | null -> false
                | operator -> isPlainValueType operator.DeclaringType
            | :? MemberExpression as read -> isPlainValueType read.Member.DeclaringType
            | :? UnaryExpression as conversion -> isUpcast conversion
            | :? ConditionalExpression as choice -> not (obj.ReferenceEquals (choice.Test, child))
            | :? BlockExpression -> true
            | _ -> false

        override this.Visit (node: Expression) : Expression =
            match node with
            | null -> null
            | _ ->
                if mayGiveObjectOf value node then
                    if parents.Count = 0 then
                        this.Place 1
                    else
                        let parent = parents.Peek ()

                        if not (this.GoesOn parent node) then
                            match parent with
                            // The object is kept in a variable, which can be used any number of times
                            | :? BinaryExpression as assignment when assignment.NodeType = ExpressionType.Assign -> this.Place 2
                            | _ -> this.Place 1

                parents.Push node
                let visited = base.Visit node
                parents.Pop () |> ignore
                visited

        override this.VisitLambda<'T> (node: Expression<'T>) : Expression =
            lambdas <- lambdas + 1
            let visited = base.VisitLambda node
            lambdas <- lambdas - 1
            visited

    /// Finds a parameter that an expression reads without being the one to bind it. The variables of the lets
    /// around stand for values, and are no such parameters.
    type FreeParameterFinder (letVariables: ParameterExpression list) =
        inherit ExpressionVisitor ()

        let bound = HashSet<ParameterExpression> (letVariables, HashIdentity.Reference)

        member val Found = false with get, set

        override _.VisitLambda<'T> (node: Expression<'T>) : Expression =
            for parameter in node.Parameters do
                bound.Add parameter |> ignore

            base.VisitLambda node

        override _.VisitBlock (node: BlockExpression) : Expression =
            for variable in node.Variables do
                bound.Add variable |> ignore

            base.VisitBlock node

        override this.VisitParameter (node: ParameterExpression) : Expression =
            if not (bound.Contains node) then
                this.Found <- true

            node :> Expression

    /// Whether the lambda reads a parameter of a lambda in the tree being built, directly or through a 'let' whose
    /// value took its place. A lambda inside such a value has parameters of its own, as the witness of 'abs' does.
    let usesEnclosingParameter (env: ConvEnv) (lambda: Expr) =
        lambda.GetFreeVars()
        |> Seq.exists (fun v ->
            match env.varEnv.TryFind v with
            | Some bound ->
                let finder = FreeParameterFinder env.letVariables
                finder.Visit bound |> ignore
                finder.Found
            | None -> false)

    /// Whether a nested lambda that is converted from its quotation reads one of the variables, directly or through a
    /// 'let' whose value reads it
    let rec isReadByNestedLambda (variables: Var list) (expr: Expr) =
        let isFreeIn (expr: Expr) = expr.GetFreeVars() |> Seq.exists (fun free -> List.contains free variables)

        match expr with
        | QuotationToLambdaExpressionQ (None, _, [ QuoteTyped (NewDelegate _ as lambda) ]) -> isFreeIn lambda
        | Let (v, e, body) ->
            isReadByNestedLambda variables e
            || isReadByNestedLambda (if isFreeIn e then v :: variables else variables) body
        | ExprShape.ShapeVar _ -> false
        | ExprShape.ShapeLambda (_, body) -> isReadByNestedLambda variables body
        | ExprShape.ShapeCombination (_, args) -> args |> List.exists (isReadByNestedLambda variables)

    /// Convert F# quotations to LINQ expression trees.
    /// A more polished LINQ-Quotation translator will be published
    /// concert with later versions of LINQ.
    let rec ConvExprToLinqInContext (env:ConvEnv) (inp:Expr) =
        //printf "ConvExprToLinqInContext : %A\n" inp
        match inp with

        // Generic cases
        | Var v ->
            try
                Map.find v env.varEnv
            with
            |   :? KeyNotFoundException -> invalidOp ("The variable '"+ v.Name + "' was not found in the translation context'")

        | AndAlso(x1, x2) ->
            Expression.AndAlso(ConvExprToLinqInContext env x1, ConvExprToLinqInContext env x2) |> asExpr

        | OrElse(x1, x2) ->
            Expression.OrElse(ConvExprToLinqInContext env x1, ConvExprToLinqInContext env x2) |> asExpr

        | Value(x, ty) ->
            Expression.Constant(x, ty) |> asExpr

        | UnboxGeneric(_, GenericArgs [|toTy|], [x])
        | Coerce(x, toTy) ->
            let converted = ConvExprToLinqInContext env x

            // Most of conversion scenarios in C# are covered by Expression.Convert
            if Type.op_Equality(x.Type, toTy) then converted // source and target types match - do nothing
            elif not (x.Type.IsValueType || toTy.IsValueType) && toTy.IsAssignableFrom x.Type then converted // converting reference type to supertype - do nothing
            else Expression.Convert(converted, toTy) |> asExpr // emit Expression.Convert

        | TypeTest(x, toTy) ->
            Expression.TypeIs(ConvExprToLinqInContext env x, toTy) |> asExpr

        | TypeTestGeneric(_, GenericArgs [|toTy|], [x]) ->
            Expression.TypeIs(ConvExprToLinqInContext env x, toTy) |> asExpr

        // Expr.*Get
        | FieldGet(objOpt, fieldInfo) ->
            Expression.Field(ConvObjArg env objOpt None, fieldInfo) |> asExpr

        | TupleGet(arg, n) ->
             let argP = ConvExprToLinqInContext env arg
             let rec build (ty: Type) argP n =
                 if ty.IsValueType then
                     if n < 7 then
                         Expression.Field(argP, ty.GetField("Item" + string (n + 1))) |> asExpr
                     else
                         build (ty.GetGenericArguments().[7]) (Expression.Field(argP, ty.GetField "Rest") |> asExpr) (n - 7)
                 else
                     match FSharpValue.PreComputeTuplePropertyInfo(ty, n) with
                     | propInfo, None ->
                         Expression.Property(argP, propInfo) |> asExpr
                     | propInfo, Some (nestedTy, n2) ->
                         build nestedTy (Expression.Property(argP, propInfo) |> asExpr) n2
             build arg.Type argP n

        | PropertyGet(objOpt, propInfo, args) ->
            let coerceTo = getUnionCaseCoercionType objOpt propInfo.DeclaringType
            match args with
            | [] ->
                Expression.Property(ConvObjArg env objOpt coerceTo, propInfo) |> asExpr
            | _ ->
                let argsP = ConvExprsToLinq env args
                Expression.Call(ConvObjArg env objOpt coerceTo, propInfo.GetGetMethod(true), argsP) |> asExpr

        // Expr.(Call, Application)
        | Call(objOpt, minfo, args) ->

            match inp with
            // Special cases for this translation

            // Object initialization generated by LinqQueries
            | MemberInitializationQ(ctor, propInfos) ->
                let bindings =
                  [| for p in propInfos ->
                      match p with
                      | PropertySet(_, pinfo, args, assign) ->
                          if args <> [] then raise (NotSupportedException "Parameterized properties not supported in member initialization.")
                          Expression.Bind(pinfo, ConvExprToLinqInContext env assign) :> MemberBinding
                      | _ ->
                          raise (NotSupportedException "Expected PropertySet in member initialization") |]
                match ConvExprToLinqInContext env ctor with
                | :? NewExpression as converted -> Expression.MemberInit(converted, bindings) |> asExpr
                | _ -> raise (NotSupportedException "Expected Constructor call in member initialization")

            // Anonymous type initialization generated by LinqQueries
            | NewAnonymousObjectQ(ctor, args) ->
                let argsR = ConvExprsToLinq env args
                let props = ctor.DeclaringType.GetProperties()
                Expression.New(ctor, argsR, [| for p in props -> (p :> MemberInfo) |]) |> asExpr

            // Do the same thing as C# compiler for string addition
            | PlusQ (_, GenericArgs [|ty1; ty2; ty3|], [x1; x2])
                when Type.op_Equality(ty1, typeof<string>) &&
                     Type.op_Equality(ty2, typeof<string>) &&
                     Type.op_Equality(ty3, typeof<string>) ->
                 Expression.Add(ConvExprToLinqInContext env x1, ConvExprToLinqInContext env x2, StringConcat) |> asExpr

            // LanguagePrimitives.PhysicalEquality's generic constraint of both sides being the same reference type is already sufficient for Linq Expressions' requirements
            | PhysicalEqualityQ (_, m, [x1; x2]) -> transBoolOpNoWitness (fun _ -> true) env false x1 x2 false (fun (l, r, _, _) -> Expression.ReferenceEqual(l, r)) m
            | GenericEqualityQ (_, m, [x1; x2])
            | EqualsQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env false x1 x2 false Expression.Equal m
            | NotEqQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env false x1 x2 false Expression.NotEqual m
            | GreaterQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.GreaterThan m
            | GreaterEqQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.GreaterThanOrEqual m
            | LessQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.LessThan m
            | LessEqQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.LessThanOrEqual m
            | NotQ (_, _, [x1]) -> Expression.Not(ConvExprToLinqInContext env x1) |> asExpr

            | StaticEqualsQ (_, _, [x1; x2]) -> transBoolOp isLinqExpressionsEquatable inp env x1 x2 Expression.Equal (methodhandleof (fun (x, y) -> LanguagePrimitives.EqualityDynamic x y))
            | StaticNotEqQ (_, _, [x1; x2]) -> transBoolOp isLinqExpressionsEquatable inp env x1 x2 Expression.NotEqual (methodhandleof (fun (x, y) -> LanguagePrimitives.InequalityDynamic x y))
            | StaticGreaterQ (_, _, [x1; x2]) -> transBoolOp isLinqExpressionsComparable inp env x1 x2 Expression.GreaterThan (methodhandleof (fun (x, y) -> LanguagePrimitives.GreaterThanDynamic x y))
            | StaticGreaterEqQ (_, _, [x1; x2]) -> transBoolOp isLinqExpressionsComparable inp env x1 x2 Expression.GreaterThanOrEqual (methodhandleof (fun (x, y) -> LanguagePrimitives.GreaterThanOrEqualDynamic x y))
            | StaticLessQ (_, _, [x1; x2]) -> transBoolOp isLinqExpressionsComparable inp env x1 x2 Expression.LessThan (methodhandleof (fun (x, y) -> LanguagePrimitives.LessThanDynamic x y))
            | StaticLessEqQ (_, _, [x1; x2]) -> transBoolOp isLinqExpressionsComparable inp env x1 x2 Expression.LessThanOrEqual (methodhandleof (fun (x, y) -> LanguagePrimitives.LessThanOrEqualDynamic x y))

            | NullableEqualsQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env false x1 x2 true Expression.Equal m
            | NullableNotEqQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env false x1 x2 true Expression.NotEqual m
            | NullableGreaterQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 true Expression.GreaterThan m
            | NullableGreaterEqQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 true Expression.GreaterThanOrEqual m
            | NullableLessQ  (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 true Expression.LessThan m
            | NullableLessEqQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 true Expression.LessThanOrEqual m

            | EqualsNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env true x1 x2 false Expression.Equal m
            | NotEqNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env true x1 x2 false Expression.NotEqual m
            | GreaterNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env true x1 x2 false Expression.GreaterThan m
            | GreaterEqNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env true x1 x2 false Expression.GreaterThanOrEqual m
            | LessNullableQ  (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env true x1 x2 false Expression.LessThan m
            | LessEqNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env true x1 x2 false Expression.LessThanOrEqual m

            | NullableEqualsNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env false x1 x2 false Expression.Equal m
            | NullableNotEqNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsStructurallyEquatable env false x1 x2 false Expression.NotEqual m
            | NullableGreaterNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.GreaterThan m
            | NullableGreaterEqNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.GreaterThanOrEqual m
            | NullableLessNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.LessThan m
            | NullableLessEqNullableQ (_, m, [x1; x2]) -> transBoolOpNoWitness isLinqExpressionsComparable env false x1 x2 false Expression.LessThanOrEqual m

            // Detect the F# quotation encoding of decimal literals
            | MakeDecimalQ (_, _, [Int32 lo; Int32 med; Int32 hi; Bool isNegative; Byte scale]) ->
                Expression.Constant (System.Decimal(lo, med, hi, isNegative, scale)) |> asExpr

            | NegQ (_, _, [x]) -> transUnaryOp isLinqExpressionsArithmeticTypeButNotUnsignedInt inp env x Expression.Negate (methodhandleof
                                                                                                                                 LanguagePrimitives.UnaryNegationDynamic
                                      )
            | PlusQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Add (methodhandleof (fun (x, y) -> LanguagePrimitives.AdditionDynamic x y))
            | MinusQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Subtract (methodhandleof (fun (x, y) -> LanguagePrimitives.SubtractionDynamic x y))
            | MultiplyQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Multiply (methodhandleof (fun (x, y) -> LanguagePrimitives.MultiplyDynamic x y))
            | DivideQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Divide (methodhandleof (fun (x, y) -> LanguagePrimitives.DivisionDynamic x y))
            | ModuloQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Modulo (methodhandleof (fun (x, y) -> LanguagePrimitives.ModulusDynamic x y))

            | ShiftLeftQ (_, _, [x1; x2]) -> transShiftOp inp env false x1 x2 false Expression.LeftShift (methodhandleof (fun (x, y) -> LanguagePrimitives.LeftShiftDynamic x y))
            | ShiftRightQ (_, _, [x1; x2]) -> transShiftOp inp env false x1 x2 false Expression.RightShift (methodhandleof (fun (x, y) -> LanguagePrimitives.RightShiftDynamic x y))
            | BitwiseAndQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsIntegerOrBool inp env false x1 x2 false Expression.And (methodhandleof (fun (x, y) -> LanguagePrimitives.BitwiseAndDynamic x y))
            | BitwiseOrQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsIntegerOrBool inp env false x1 x2 false Expression.Or (methodhandleof (fun (x, y) -> LanguagePrimitives.BitwiseOrDynamic x y))
            | BitwiseXorQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsIntegerOrBool inp env false x1 x2 false Expression.ExclusiveOr (methodhandleof (fun (x, y) -> LanguagePrimitives.ExclusiveOrDynamic x y))
            | BitwiseNotQ (_, _, [x]) -> transUnaryOp isLinqExpressionsIntegerOrBool inp env x Expression.Not (methodhandleof
                                                                                                                   LanguagePrimitives.LogicalNotDynamic
                                             )

            | CheckedNeg (_, _, [x]) -> transUnaryOp isLinqExpressionsArithmeticTypeButNotUnsignedInt inp env x Expression.NegateChecked (methodhandleof (fun x -> LanguagePrimitives.CheckedUnaryNegationDynamic x))
            | CheckedPlusQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.AddChecked (methodhandleof (fun (x, y) -> LanguagePrimitives.CheckedAdditionDynamic x y))
            | CheckedMinusQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.SubtractChecked (methodhandleof (fun (x, y) -> LanguagePrimitives.CheckedSubtractionDynamic x y))
            | CheckedMultiplyQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.MultiplyChecked (methodhandleof (fun (x, y) -> LanguagePrimitives.CheckedMultiplyDynamic x y))

            | NullablePlusQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 true Expression.Add (methodhandleof (fun (x, y) -> LanguagePrimitives.AdditionDynamic x y))
            | PlusNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env true x1 x2 false Expression.Add (methodhandleof (fun (x, y) -> LanguagePrimitives.AdditionDynamic x y))
            | NullablePlusNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Add (methodhandleof (fun (x, y) -> LanguagePrimitives.AdditionDynamic x y))

            | NullableMinusQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 true Expression.Subtract (methodhandleof (fun (x, y) -> LanguagePrimitives.SubtractionDynamic x y))
            | MinusNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env true x1 x2 false Expression.Subtract (methodhandleof (fun (x, y) -> LanguagePrimitives.SubtractionDynamic x y))
            | NullableMinusNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Subtract (methodhandleof (fun (x, y) -> LanguagePrimitives.SubtractionDynamic x y))

            | NullableMultiplyQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 true Expression.Multiply (methodhandleof (fun (x, y) -> LanguagePrimitives.MultiplyDynamic x y))
            | MultiplyNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env true x1 x2 false Expression.Multiply (methodhandleof (fun (x, y) -> LanguagePrimitives.MultiplyDynamic x y))
            | NullableMultiplyNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Multiply (methodhandleof (fun (x, y) -> LanguagePrimitives.MultiplyDynamic x y))

            | NullableDivideQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 true Expression.Divide (methodhandleof (fun (x, y) -> LanguagePrimitives.DivisionDynamic x y))
            | DivideNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env true x1 x2 false Expression.Divide (methodhandleof (fun (x, y) -> LanguagePrimitives.DivisionDynamic x y))
            | NullableDivideNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Divide (methodhandleof (fun (x, y) -> LanguagePrimitives.DivisionDynamic x y))

            | NullableModuloQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 true Expression.Modulo (methodhandleof (fun (x, y) -> LanguagePrimitives.ModulusDynamic x y))
            | ModuloNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env true x1 x2 false Expression.Modulo (methodhandleof (fun (x, y) -> LanguagePrimitives.ModulusDynamic x y))
            | NullableModuloNullableQ (_, _, [x1; x2]) -> transBinOp isLinqExpressionsArithmeticType inp env false x1 x2 false Expression.Modulo (methodhandleof (fun (x, y) -> LanguagePrimitives.ModulusDynamic x y))

            | ConvNullableCharQ (_, _, [x]) | ConvNullableDecimalQ (_, _, [x]) | ConvNullableFloatQ (_, _, [x]) | ConvNullableDoubleQ (_, _, [x]) -> transConv inp env false x
            | ConvNullableFloat32Q (_, _, [x]) | ConvNullableSingleQ (_, _, [x]) | ConvNullableSByteQ (_, _, [x]) | ConvNullableInt8Q (_, _, [x]) -> transConv inp env false x
            | ConvNullableInt16Q (_, _, [x]) | ConvNullableInt32Q (_, _, [x]) | ConvNullableIntQ (_, _, [x]) | ConvNullableInt64Q (_, _, [x]) -> transConv inp env false x
            | ConvNullableByteQ (_, _, [x]) | ConvNullableUInt8Q (_, _, [x]) | ConvNullableUInt16Q (_, _, [x]) | ConvNullableUInt32Q (_, _, [x]) -> transConv inp env false x
            | ConvNullableUInt64Q (_, _, [x]) | ConvNullableIntPtrQ (_, _, [x]) | ConvNullableUIntPtrQ (_, _, [x]) -> transConv inp env false x

            | ConvCharQ (_, _, [x]) | ConvDecimalQ (_, _, [x]) | ConvFloatQ (_, _, [x]) | ConvDoubleQ (_, _, [x]) -> transConv inp env false x
            | ConvFloat32Q (_, _, [x]) | ConvSingleQ (_, _, [x]) | ConvSByteQ (_, _, [x]) | ConvInt8Q (_, _, [x]) -> transConv inp env false x
            | ConvInt16Q (_, _, [x]) | ConvInt32Q (_, _, [x]) | ConvIntQ (_, _, [x]) | ConvInt64Q (_, _, [x]) -> transConv inp env false x
            | ConvByteQ (_, _, [x]) | ConvUInt8Q (_, _, [x]) | ConvUInt16Q (_, _, [x]) | ConvUInt32Q (_, _, [x]) -> transConv inp env false x
            | ConvUInt64Q (_, _, [x]) | ConvIntPtrQ (_, _, [x]) | ConvUIntPtrQ (_, _, [x]) -> transConv inp env false x

            | CheckedConvCharQ (_, _, [x]) | CheckedConvSByteQ (_, _, [x]) | CheckedConvInt8Q (_, _, [x]) | CheckedConvInt16Q (_, _, [x]) -> transConv inp env true x
            | CheckedConvInt32Q (_, _, [x]) | CheckedConvInt64Q (_, _, [x]) | CheckedConvByteQ (_, _, [x]) | CheckedConvUInt8Q (_, _, [x]) -> transConv inp env true x
            | CheckedConvUInt16Q (_, _, [x]) | CheckedConvUInt32Q (_, _, [x]) | CheckedConvUInt64Q (_, _, [x]) | CheckedConvIntPtrQ (_, _, [x]) -> transConv inp env true x
            | CheckedConvUIntPtrQ (_, _, [x]) -> transConv inp env true x

            // Issue #16918: ArrayLookupQ pattern expects GenericArgs [|_|] (1 type param) not [|_; _; _|] (3 params)
            // because GetArray only has 1 type parameter. This enables proper Expression.ArrayIndex generation
            // that LINQ providers can translate, instead of falling through to method call handling.
            | ArrayLookupQ (_, GenericArgs [|_|], [x1; x2]) ->
                Expression.ArrayIndex(ConvExprToLinqInContext env x1, ConvExprToLinqInContext env x2) |> asExpr

            // Throw away markers inserted to satisfy C#'s design where they pass an argument
            // or type T to an argument expecting Expression<T>.
            | ImplicitExpressionConversionHelperQ (_, GenericArgs [|_|], [x1]) ->
                let substituteLets =
                    replacesLets () && (env.substituteLets || not env.inExpressionLambda) && not (hasStatements x1)
                ConvExprToLinqInContext { env with inExpressionLambda = true; substituteLets = substituteLets } x1

            // The compiler turns a lambda passed where Expression<T> is expected into a call that converts
            // its quotation when the tree runs, with the values of the variables it captures. A provider does
            // not run the tree, so a nested lambda that reads a parameter of the tree never gets a value:
            // that one is quoted, as C# does. Any other keeps the call, which a provider can evaluate, and so
            // does one that cannot be converted, whatever the conversion fails with: its call fails the same
            // way, and only when the tree gets to run it.
            | QuotationToLambdaExpressionQ (None, _, [ QuoteTyped (NewDelegate _ as lambda) ])
                  when env.inExpressionLambda && usesEnclosingParameter env lambda ->
                try
                    Expression.Quote(ConvExprToLinqInContext env lambda) |> asExpr
                with _ ->
                    Expression.Call(minfo, ConvExprsToLinq env args) |> asExpr

            // Use witnesses if they are available
            | CallWithWitnesses (objArgOpt, _, minfo2, witnessArgs, args) ->
                let fullArgs = witnessArgs @ args
                let replacementExpr =
                    match objArgOpt with
                    | None -> Expr.Call(minfo2, fullArgs)
                    | Some objArg -> Expr.Call(objArg, minfo2, fullArgs)
                ConvExprToLinqInContext env replacementExpr

            | _ ->
                let argsP = ConvExprsToLinq env args
                Expression.Call(ConvObjArg env objOpt None, minfo, argsP) |> asExpr

#if !NO_CURRIED_FUNCTION_OPTIMIZATIONS
        // f x1 x2 x3 x4 --> InvokeFast4
        | Application(Application(Application(Application(f, arg1), arg2), arg3), arg4) ->
            // TODO: amortize this computation based on f.Type
            let meth =
                let domainTy1, rangeTy = getFunctionType f.Type
                let domainTy2, rangeTy = getFunctionType rangeTy
                let domainTy3, rangeTy = getFunctionType rangeTy
                let domainTy4, rangeTy = getFunctionType rangeTy
                let ty = domainTy1 --> domainTy2
                (ty.GetMethods() |> Array.find (fun minfo -> minfo.Name = "InvokeFast" && minfo.GetParameters().Length = 5)).MakeGenericMethod [| domainTy3; domainTy4; rangeTy |]
            let argsP = ConvExprsToLinq env [f; arg1; arg2; arg3; arg4]
            Expression.Call((null:Expression), meth, argsP) |> asExpr

        // f x1 x2 x3 --> InvokeFast3
        | Application(Application(Application(f, arg1), arg2), arg3) ->
            // TODO: amortize this computation based on f.Type
            let meth =
                let domainTy1, rangeTy = getFunctionType f.Type
                let domainTy2, rangeTy = getFunctionType rangeTy
                let domainTy3, rangeTy = getFunctionType rangeTy
                let ty = domainTy1 --> domainTy2
                (ty.GetMethods() |> Array.find (fun minfo -> minfo.Name = "InvokeFast" && minfo.GetParameters().Length = 4)).MakeGenericMethod [| domainTy3; rangeTy |]
            let argsP = ConvExprsToLinq env [f; arg1; arg2; arg3]
            Expression.Call((null:Expression), meth, argsP) |> asExpr

        // f x1 x2 --> InvokeFast2
        | Application(Application(f, arg1), arg2) ->
            // TODO: amortize this computation based on f.Type
            let meth =
                let domainTy1, rangeTy = getFunctionType f.Type
                let domainTy2, rangeTy = getFunctionType rangeTy
                let ty = domainTy1 --> domainTy2
                (ty.GetMethods() |> Array.find (fun minfo -> minfo.Name = "InvokeFast" && minfo.GetParameters().Length = 3)).MakeGenericMethod [| rangeTy |]
            let argsP = ConvExprsToLinq env [f; arg1; arg2]
            Expression.Call((null:Expression), meth, argsP) |> asExpr
#endif

        // f x1 --> Invoke
        | Application(f, arg) ->
            let fP = ConvExprToLinqInContext env f
            let argP = ConvExprToLinqInContext env arg
            // TODO: amortize this computation based on f.Type
            let meth = f.Type.GetMethod("Invoke")
            Expression.Call(fP, meth, [| argP |]) |> asExpr

        // Expr.New*
        | NewRecord(recdTy, args) ->
            let ctorInfo = FSharpValue.PreComputeRecordConstructorInfo(recdTy, showAll)
            Expression.New(ctorInfo, ConvExprsToLinq env args) |> asExpr

        | NewArray(ty, args) ->
            Expression.NewArrayInit(ty, ConvExprsToLinq env args) |> asExpr

        | DefaultValue ty ->
            Expression.New ty |> asExpr

        | NewUnionCase(unionCaseInfo, args) ->
            let methInfo = FSharpValue.PreComputeUnionConstructorInfo(unionCaseInfo, showAll)
            // Read a nullary case through its static property, as C# does. UseNullAsTrueValue unions such as option
            // keep the getter call, which F# LINQ providers match (get_None); so does a getter with no property.
            let caseMember =
                match args with
                | [] -> getNullaryCaseMember unionCaseInfo.DeclaringType methInfo
                | _ -> methInfo :> MemberInfo
            match caseMember with
            | :? PropertyInfo as propInfo -> Expression.Property((null:Expression), propInfo) |> asExpr
            | _ ->
                let argsR = ConvExprsToLinq env args
                Expression.Call((null:Expression), methInfo, argsR) |> asExpr

#if !NO_PATTERN_MATCHING_IN_INPUT_LANGUAGE
        | UnionCaseTest(e, unionCaseInfo) ->
            let methInfo = FSharpValue.PreComputeUnionTagMemberInfo(unionCaseInfo.DeclaringType, showAll)
            let obj = ConvExprToLinqInContext env e
            let tagE =
                match methInfo with
                | :? PropertyInfo as p ->
                    Expression.Property(obj, p) |> asExpr
                | :? MethodInfo as m ->
                    Expression.Call((null:Expression), m, [| obj |]) |> asExpr
                | _ -> failwith "unreachable case"
            Expression.Equal(tagE, Expression.Constant(unionCaseInfo.Tag)) |> asExpr
#endif

        | NewObject(ctorInfo, args) as x ->
            match x with
            // LINQ providers prefer C# "Nullable x" to be "Convert x", since that's what C# uses
            // to construct nullable values.
            | NullableConstruction arg -> Expression.Convert(ConvExprToLinqInContext env arg, x.Type) |> asExpr
            | _ -> Expression.New(ctorInfo, ConvExprsToLinq env args) |> asExpr

        | NewDelegate(delegateTy, vs, b) ->
            let vsP = List.map ConvVarToLinq vs
            let env = { env with varEnv = List.foldBack2 (fun (v:Var) vP -> Map.add v (vP |> asExpr)) vs vsP env.varEnv }
            let bodyP = ConvExprToLinqInContext env b
            Expression.Lambda(delegateTy, bodyP, vsP) |> asExpr

        | NewTuple args ->
             let tupTy =
                let argTypes = args |> List.map (fun arg -> arg.Type) |> Array.ofList
                if inp.Type.IsValueType then
                    FSharpType.MakeStructTupleType(inp.Type.Assembly, argTypes)
                else
                    FSharpType.MakeTupleType(argTypes)
             let argsP = ConvExprsToLinq env args
             let rec build ty (argsP: Expression array) =
                 match FSharpValue.PreComputeTupleConstructorInfo ty with
                 | ctorInfo, None -> Expression.New(ctorInfo, argsP) |> asExpr
                 | ctorInfo, Some nestedTy ->
                     let n = ctorInfo.GetParameters().Length - 1
                     Expression.New(ctorInfo, Array.append argsP.[0..n-1] [| build nestedTy argsP.[n..] |]) |> asExpr
             build tupTy argsP

        | IfThenElse(g, t, e) ->
            Expression.Condition(ConvExprToLinqInContext env g, ConvExprToLinqInContext env t, ConvExprToLinqInContext env e) |> asExpr

        | QuoteTyped x ->
            let fvs = x.GetFreeVars()

            Expression.Call(substHelperMeth.MakeGenericMethod [| x.Type |],
                            [| (Expression.Constant x) |> asExpr
                               (Expression.NewArrayInit(typeof<Var>, [| for fv in fvs -> Expression.Constant fv |> asExpr |]) |> asExpr)
                               (Expression.NewArrayInit(typeof<obj>, [| for fv in fvs -> Expression.Convert(env.varEnv.[fv], typeof<obj>) |> asExpr |]) |> asExpr) |])
                    |> asExpr

        | QuoteRaw x ->
            let fvs = x.GetFreeVars()

            Expression.Call(substHelperRawMeth,
                            [| (Expression.Constant x) |> asExpr
                               (Expression.NewArrayInit(typeof<Var>, [| for fv in fvs -> Expression.Constant fv |> asExpr |]) |> asExpr)
                               (Expression.NewArrayInit(typeof<obj>, [| for fv in fvs -> Expression.Convert(env.varEnv.[fv], typeof<obj>) |> asExpr |]) |> asExpr) |])
                    |> asExpr

        | Let (v, e, b) ->
            // Use Expression.Block to properly scope the variable. This:
            // 1. Evaluates the expression exactly once (preserving reference semantics)
            // 2. Avoids Lambda.Invoke which EF Core cannot translate
            // 3. Works for both mutable and immutable variables
            let vP = ConvVarToLinq v
            let eP = ConvExprToLinqInContext env e

            // No provider translates a block. In a lambda that goes to one, the value takes the place of the
            // variable where that computes the same: the value is a mere read, which can be made at every use,
            // or the variable is read once, before anything else happens.
            let isStructCopy = v.IsMutable && String.Equals (v.Name, "copyOfStruct", StringComparison.Ordinal)

            // A struct of the user's bound by a 'let' is a copy, and what is done to the copy must not reach
            // the original, which the value would stand for. The name the compiler gives to its copies makes no
            // difference to that: only a copy of a plain value, which nothing is done to, gives way.
            let mayGiveWay =
                env.substituteLets
                && (not v.IsMutable || isStructCopy)
                && (not v.Type.IsValueType || isPlainValueType v.Type)
                && not (Type.op_Equality (eP.Type, typeof<Void>))

            // The Coerce case drops reference upcasts, and uses of the variable may need its own type.
            let value () = if Type.op_Equality (eP.Type, v.Type) then eP else Expression.Convert (eP, v.Type) |> asExpr

            // A nested lambda that reads arithmetic on a parameter can only be quoted if it gets the arithmetic itself: the
            // call that converts it at run time would depend on the parameter through the value.
            let isReadValue =
                mayGiveWay
                && (isRead env.letVariables eP || (isSmallArithmetic env.letVariables eP && isReadByNestedLambda [ v ] b))
            // The body is converted only once on every path: converted twice, it would double for every let around it
            let convertWith (value: Expression) = ConvExprToLinqInContext { env with varEnv = Map.add v value env.varEnv } b
            // Create a block with the variable declaration, initial assignment, and body
            let block (bodyP: Expression) = Expression.Block([| vP |], Expression.Assign(vP, eP), bodyP) |> asExpr

            if isReadValue && not (makesNewObject eP) then
                convertWith (value ())
            elif isReadValue then
                // The object is made anew at every use, and a lambda inside the scope makes it as often as it runs: it
                // can go to one place that tells one object from another, outside a lambda, and to any number of places
                // that only look at what it holds. Where it cannot, the variable takes the places of the value again.
                let made = value ()
                let replaced = convertWith made
                let identity = ObjectIdentityUses made
                identity.Visit replaced |> ignore

                if identity.Places = 0 || (identity.Places = 1 && not identity.PlaceInLambda) then
                    replaced
                else
                    block (Replacement(made, vP).Visit replaced)
            else
                let envinner = { env with varEnv = Map.add v (vP |> asExpr) env.varEnv; letVariables = vP :: env.letVariables }
                let bodyP = ConvExprToLinqInContext envinner b

                if mayGiveWay then
                    let reads = Replacement (vP, value ())
                    let replaced = reads.Visit bodyP

                    if reads.Count = 1 && readsFirst vP bodyP then
                        replaced
                    else
                        block bodyP
                else
                    block bodyP

        | Lambda(v, body) ->
            let vP = ConvVarToLinq v
            let env = { env with varEnv = Map.add v (vP |> asExpr) env.varEnv }
            let bodyP = ConvExprToLinqInContext env body
            let lambdaTy, tyargs =
                if bodyP.Type = typeof<Void> then
                    let tyargs = [| vP.Type |]
                    typedefof<Action<_>>, tyargs
                else
                    let tyargs = [| vP.Type; bodyP.Type |]
                    typedefof<Func<_, _>>, tyargs
            let convType = lambdaTy.MakeGenericType tyargs
            let convDelegate = Expression.Lambda(convType, bodyP, [| vP |]) |> asExpr
            Expression.Call(typeof<FuncConvert>, "ToFSharpFunc", tyargs, [| convDelegate |]) |> asExpr

        // Issue #19099: Handle Sequential (e1; e2) expressions
        | Sequential(e1, e2) ->
            let e1P = ConvExprToLinqInContext env e1
            let e2P = ConvExprToLinqInContext env e2
            Expression.Block(e1P, e2P) |> asExpr

        // Issue #19099: Handle VarSet (v <- value) expressions
        | VarSet(v, value) ->
            let vP =
                try Map.find v env.varEnv
                with :? KeyNotFoundException -> invalidOp ("The variable '"+ v.Name + "' was not found in the translation context'")
            let valueP = ConvExprToLinqInContext env value
            Expression.Assign(vP, valueP) |> asExpr

        // Issue #19099: Handle FieldSet (obj.field <- value) expressions
        | FieldSet(objOpt, fieldInfo, value) ->
            let objP = ConvObjArg env objOpt None
            let valueP = ConvExprToLinqInContext env value
            Expression.Assign(Expression.Field(objP, fieldInfo), valueP) |> asExpr

        // Issue #19099: Handle PropertySet (obj.prop <- value) expressions
        | PropertySet(objOpt, propInfo, args, value) ->
            let coerceTo = getUnionCaseCoercionType objOpt propInfo.DeclaringType
            let valueP = ConvExprToLinqInContext env value
            match args with
            | [] ->
                let propExpr = Expression.Property(ConvObjArg env objOpt coerceTo, propInfo)
                Expression.Assign(propExpr, valueP) |> asExpr
            | _ ->
                // For indexed property sets, use the setter method directly
                let argsP = ConvExprsToLinq env args
                let allArgsP = Array.append argsP [| valueP |]
                Expression.Call(ConvObjArg env objOpt coerceTo, propInfo.GetSetMethod(true), allArgsP) |> asExpr

        | _ ->
            failConvert inp

    and failConvert inp =
        raise (
            NotSupportedException(Printf.sprintf "Could not convert the following F# Quotation to a LINQ Expression Tree\n--------\n%s\n-------------\n" (inp.ToString()))
            )

    /// Translate a unary operator
    and transUnaryOp linqExpressionsCondition inp env x (exprErasedConstructor: _ * _ -> _) fallback =
        let e = ConvExprToLinqInContext env x
        if linqExpressionsCondition e.Type then
            exprErasedConstructor(e, null) |> asExpr
        elif e.Type.IsEnum && not env.keepEnumOperators then
            onUnderlyingType e.Type (fun typ -> exprErasedConstructor(Expression.Convert(e, typ), operatorMethod (linqExpressionsCondition typ) fallback [| typ; typ |]) |> asExpr)
        else
            exprErasedConstructor(e, operatorMethod false fallback [| getNonNullableType x.Type; getNonNullableType inp.Type |]) |> asExpr

    /// Translate a shift operator
    and transShiftOp inp env addConvertLeft x1 x2 addConvertRight (exprErasedConstructor: _ * _ * _ -> _) fallback =
        let e1 = ConvExprToLinqInContext env x1
        let e2 = ConvExprToLinqInContext env x2
        let e1 = if addConvertLeft  then Expression.Convert(e1, typedefof<Nullable<int>>.MakeGenericType [| e1.Type |]) |> asExpr else e1
        let e2 = if addConvertRight then Expression.Convert(e2, typedefof<Nullable<int>>.MakeGenericType [| e2.Type |]) |> asExpr else e2
        let isBuiltIn typ = typ = e2.Type && isLinqExpressionsSimpleShift typ e2.Type
        if isBuiltIn e1.Type then
            exprErasedConstructor(e1, e2, null) |> asExpr
        elif e1.Type.IsEnum && not env.keepEnumOperators then
            onUnderlyingType e1.Type (fun typ -> exprErasedConstructor(Expression.Convert(e1, typ), e2, operatorMethod (isBuiltIn typ) fallback [| typ; e2.Type; typ |]) |> asExpr)
        else
            exprErasedConstructor(e1, e2, operatorMethod false fallback [| getNonNullableType x1.Type; getNonNullableType x2.Type; getNonNullableType inp.Type |]) |> asExpr

    /// Translate a non-shift binary operator that does not return a boolean
    and transBinOp linqExpressionsCondition inp env addConvertLeft x1 x2 addConvertRight (exprErasedConstructor: _ * _ * _ -> _) fallback =
        let e1 = ConvExprToLinqInContext env x1
        let e2 = ConvExprToLinqInContext env x2
        let e1 = if addConvertLeft  then Expression.Convert(e1, typedefof<Nullable<int>>.MakeGenericType [| e1.Type |]) |> asExpr else e1
        let e2 = if addConvertRight then Expression.Convert(e2, typedefof<Nullable<int>>.MakeGenericType [| e2.Type |]) |> asExpr else e2
        if e1.Type = e2.Type && linqExpressionsCondition e1.Type then
            exprErasedConstructor(e1, e2, null) |> asExpr
        elif e1.Type = e2.Type && e1.Type.IsEnum && not env.keepEnumOperators then
            onUnderlyingType e1.Type (fun typ -> exprErasedConstructor(Expression.Convert(e1, typ), Expression.Convert(e2, typ), operatorMethod (linqExpressionsCondition typ) fallback [| typ; typ; typ |]) |> asExpr)
        else
            exprErasedConstructor(e1, e2, operatorMethod false fallback [| getNonNullableType x1.Type; getNonNullableType x2.Type; getNonNullableType inp.Type |]) |> asExpr

    // The F# boolean structural equality / comparison operators do not take witnesses and the referenced methods are callable directly
    /// Translate a non-shift binary operator without witnesses that does not return a boolean
    and transBoolOpNoWitness linqExpressionsCondition env addConvertLeft x1 x2 addConvertRight (exprErasedConstructor: _ * _ * _ * _ -> _) method =
        let e1 = ConvExprToLinqInContext env x1
        let e2 = ConvExprToLinqInContext env x2
        let e1' = if addConvertLeft  then Expression.Convert(e1, typedefof<Nullable<int>>.MakeGenericType [| e1.Type |]) |> asExpr else e1
        let e2' = if addConvertRight then Expression.Convert(e2, typedefof<Nullable<int>>.MakeGenericType [| e2.Type |]) |> asExpr else e2
        if e1'.Type = e2'.Type && linqExpressionsCondition e1.Type then
            // The false for (liftToNull: bool) indicates whether equality operators return a Nullable<bool> like in VB.NET (null when either argument is null) instead of bool like in C# (nulls equate to nulls). F# follows C# here.
            exprErasedConstructor(e1', e2', false, null)
        else
            exprErasedConstructor(e1, e2, false, method)
        |> asExpr

    // But the static boolean operators do take witnesses!
    /// Translate a non-shift binary operator that returns a boolean
    and transBoolOp linqExpressionsCondition inp env x1 x2 (exprErasedConstructor: _ * _ * _ * _ -> _) fallback =
        let e1 = ConvExprToLinqInContext env x1
        let e2 = ConvExprToLinqInContext env x2
        if e1.Type = e2.Type && linqExpressionsCondition e1.Type then
            // The false for (liftToNull: bool) indicates whether equality operators return a Nullable<bool> like in VB.NET (null when either argument is null) instead of bool like in C# (nulls equate to nulls). F# follows C# here.
            exprErasedConstructor(e1, e2, false, null)
        else
            let method = MethodInfo.GetMethodFromHandle fallback :?> MethodInfo
            exprErasedConstructor(e1, e2, false, method.MakeGenericMethod [| getNonNullableType x1.Type; getNonNullableType x2.Type; getNonNullableType inp.Type |])
        |> asExpr

    /// Translate a conversion operator
    and transConv (inp: Expr) env isChecked x =
        let e = ConvExprToLinqInContext env x
        let exprErasedConstructor: _ * _ * _ -> _ = if isChecked then Expression.ConvertChecked else Expression.Convert
        if isLinqExpressionsConvertible e.Type inp.Type then
            exprErasedConstructor(e, inp.Type, null)
        else
            let method = MethodInfo.GetMethodFromHandle (if isChecked then methodhandleof
                                                                               LanguagePrimitives.CheckedExplicitDynamic
                                                         else methodhandleof LanguagePrimitives.ExplicitDynamic) :?> MethodInfo
            exprErasedConstructor(e, inp.Type, method.MakeGenericMethod [| getNonNullableType x.Type; getNonNullableType inp.Type |])
        |> asExpr

    and ConvObjArg env objOpt coerceTo : Expression =
        match objOpt with
        | Some obj ->
            let expr = ConvExprToLinqInContext env obj
            match coerceTo with
            | None -> expr
            | Some ty -> Expression.TypeAs(expr, ty) :> Expression
        | None ->
            null

    and ConvExprsToLinq env es : Expression array =
        es |> List.map (ConvExprToLinqInContext env) |> Array.ofList

    and ConvVarToLinq (v: Var) =
        //printf "** Expression .Parameter(%a, %a)\n" output_any ty output_any nm
        Expression.Parameter(v.Type, v.Name)

    let ConvExprToLinq keepEnumOperators (e: Expr) =
        ConvExprToLinqInContext { varEnv = Map.empty; inExpressionLambda = false; substituteLets = false; letVariables = []; keepEnumOperators = keepEnumOperators } e

    let QuotationToExpression (e: Expr) = ConvExprToLinq false e
    let QueryQuotationToExpression (e: Expr) = ConvExprToLinq true e
    let QuotationToLambdaExpression (e: Microsoft.FSharp.Quotations.Expr<'T>) =
        let substituteLets = replacesLets () && not (hasStatements e)
        ConvExprToLinqInContext { varEnv = Map.empty; inExpressionLambda = true; substituteLets = substituteLets; letVariables = []; keepEnumOperators = false } e :?> Expression<'T>

    // This contorted compilation is used because LINQ's "Compile" is only allowed on lambda expressions, and LINQ
    // provides no other way to evaluate the expression.
    //
    // REVIEW: It is possible it is just better to interpret the expression in many common cases, e.g. property-gets, values etc.
    let EvaluateWith (convert: Expr -> Expression) (e: Expr) : objnull =
#if FX_NO_QUOTATIONS_COMPILE
       raise (new NotSupportedException())
#else
       match e with
       | Value (obj, _) -> obj
       | _ ->
       let ty = e.Type
       // Helper to compile and invoke a delegate, re-raising inner exceptions
       let compileAndInvoke (delegateExpr: Expr) =
           let linqExpr = convert delegateExpr :?> LambdaExpression
           let d = linqExpr.Compile()
           try
               d.DynamicInvoke [| box () |]
           with :? TargetInvocationException as exn ->
               raise exn.InnerException

       // Issue #19099: Handle unit/void return types by wrapping in an Action instead of Func
       // When the expression returns unit, the LINQ expression will have type System.Void which cannot
       // be a return type of Func<unit, unit>. We use Action<unit> instead and return box().
       if ty = typeof<unit> then
           let unitVar = new Var("unit", typeof<unit>)
           compileAndInvoke (Expr.NewDelegate(typeof<Action<unit>>, [unitVar], e)) |> ignore
           box ()
       else
           let unitVar = new Var("unit", typeof<unit>)
           compileAndInvoke (Expr.NewDelegate(Expression.GetFuncType([|typeof<unit>; ty|]), [unitVar], e))
#endif

    let EvaluateQuotation (e: Expr) = EvaluateWith QuotationToExpression e
    let EvaluateQueryQuotation (e: Expr) = EvaluateWith QueryQuotationToExpression e
