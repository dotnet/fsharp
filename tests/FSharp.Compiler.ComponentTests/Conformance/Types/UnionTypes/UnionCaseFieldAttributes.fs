namespace Conformance.Types

open Xunit
open FSharp.Test.Compiler

module UnionCaseFieldAttributes =

    let private attributes = """
module Test
open System
open System.Reflection
open Microsoft.FSharp.Reflection

[<AttributeUsage(AttributeTargets.Property)>]
type PropAttribute(name: string) =
    inherit Attribute()
    member _.Name = name
    member val Extra = 0 with get, set

[<AttributeUsage(AttributeTargets.All, AllowMultiple = true)>]
type AnyAttribute([<ParamArray>] values: obj[]) =
    inherit Attribute()
    member _.Values = values

[<AttributeUsage(AttributeTargets.Field)>]
type OnFieldAttribute() =
    inherit Attribute()

type InheritsOnFieldAttribute() =
    inherit OnFieldAttribute()

type OverloadedAttribute(value: obj) =
    inherit Attribute()
    new(text: string) = OverloadedAttribute(box text)
    member _.Value = value

type TagAttribute() =
    inherit Attribute()
    let mutable value: obj = null
    member _.Value with get () : obj = value and set (v: obj) = value <- v

[<Measure>] type m

type FloatAttribute(value: float) =
    inherit Attribute()
    member _.Value = value

type DayAttribute(day: DayOfWeek) =
    inherit Attribute()
    member _.Day = day
    member val Other = DayOfWeek.Sunday with get, set

type TypeArgAttribute(ty: Type) =
    inherit Attribute()
    member _.Type = ty

let names (p: PropertyInfo) = [ for a in p.GetCustomAttributes<PropAttribute>() -> a.Name ]
let check what expected actual = if expected <> actual then failwithf "%s: expected %A, got %A" what expected actual
"""

    let private firstLine = attributes.Split('\n').Length

    let private preview code =
        FSharp(attributes + code) |> withLangVersionPreview

    let private shouldRun code =
        preview code |> asExe |> withOptions [ "--nowarn:988" ] |> compileAndRun |> shouldSucceed |> ignore

    let private withExactly (expected: ErrorType list) (result: CompilationResult) =
        Assert.Equal<ErrorType list>(expected, result.Output.Diagnostics |> List.map _.Error)

    [<Fact>]
    let ``Attributes need the preview language version`` () =
        FSharp """
module Test
type U = A of [<System.Obsolete>] int
exception E of [<System.Obsolete>] x: int
"""
        |> withLangVersion10
        |> typecheck
        |> shouldFail
        |> withExactly [ Error 3350; Error 3350 ]

    [<Fact>]
    let ``Attributes are emitted on the property only`` () =
        shouldRun """
type U =
    | A of [<Prop "a"; Any(1)>] a: int * [<property: Prop("i", Extra = 2)>] string
    | B of
        /// Doc
        [<Prop "b">]
        b: int
    | C of plain: int

[<Struct>]
type S = S of [<Prop "s">] int

exception E of [<Prop "x">] x: int * [<Prop "d">] string

let caseFields ty case =
    FSharpType.GetUnionCases ty |> Array.find (fun c -> c.Name = case) |> _.GetFields() |> List.ofArray

check "A" [ [ "a" ]; [ "i" ] ] (caseFields typeof<U> "A" |> List.map names)
check "B" [ [ "b" ] ] (caseFields typeof<U> "B" |> List.map names)
check "C" [ [] ] (caseFields typeof<U> "C" |> List.map names)
check "S" [ [ "s" ] ] (caseFields typeof<S> "S" |> List.map names)
check "E" [ [ "x" ]; [ "d" ] ] (FSharpType.GetExceptionFields typeof<E> |> List.ofArray |> List.map names)
let second = caseFields typeof<U> "A" |> List.item 1
check "Extra" 2 (second.GetCustomAttribute<PropAttribute>().Extra)

let all = BindingFlags.Public ||| BindingFlags.NonPublic ||| BindingFlags.Instance ||| BindingFlags.Static

for ty in [ typeof<U>; yield! typeof<U>.GetNestedTypes all; typeof<S>; typeof<E> ] do
    if not (ty.Name.Contains "DebugTypeProxy") then
        for field in ty.GetFields all do
            check field.Name 0 (Seq.length (field.GetCustomAttributes<PropAttribute>()))
        for ctorOrMethod in [ for m in ty.GetMethods all -> m :> MethodBase
                              for c in ty.GetConstructors all -> c :> MethodBase ] do
            for parameter in ctorOrMethod.GetParameters() do
                check ctorOrMethod.Name 0 (Seq.length (parameter.GetCustomAttributes<PropAttribute>()))
"""

    [<Fact>]
    let ``Attribute type that the compiler generates is emitted once`` () =
        shouldRun """
open System.Diagnostics
open System.Runtime.CompilerServices

type U = A of [<DebuggerNonUserCode; CompilerGenerated>] a: int | B

let property = typeof<U>.GetNestedType("A").GetProperty "a"
check "NonUserCode" 1 (Seq.length (property.GetCustomAttributes<DebuggerNonUserCodeAttribute>()))
check "CompilerGenerated" 1 (Seq.length (property.GetCustomAttributes<CompilerGeneratedAttribute>()))
"""

    [<Fact>]
    let ``DebuggerBrowsable reaches the debugger type proxy`` () =
        shouldRun """
open System.Diagnostics
type U = A of [<DebuggerBrowsable(DebuggerBrowsableState.Never)>] a: int | B of int
let proxy = typeof<U>.GetNestedType("A@DebugTypeProxy", BindingFlags.NonPublic)
check "browsable" 1 (Seq.length (proxy.GetProperty("a").GetCustomAttributes<DebuggerBrowsableAttribute>()))
"""

    [<Fact>]
    let ``CompiledName does not rename the property`` () =
        shouldRun """
type U = A of [<CompiledName "Renamed">] original: int
check "name" true (not (isNull (typeof<U>.GetProperty "original")))
match A(original = 1) with
| A(original = o) -> check "value" 1 o
"""

    [<Theory>]
    [<InlineData("type U = A of [<field: Any>] a: int", 3932)>]
    [<InlineData("type U = A of [<field: OnField>] int", 3932)>]
    [<InlineData("type U = A of [<param: Any>] a: int", 3932)>]
    [<InlineData("type U = A of [<assembly: Any>] a: int", 3932)>]
    [<InlineData("exception E of [<field: Any>] a: int", 3932)>]
    [<InlineData("type U = A of [<OnField>] a: int", 3933)>]
    [<InlineData("type U = A of [<property: OnField>] a: int", 3933)>]
    [<InlineData("type U = A of [<System.NonSerialized>] a: int", 3933)>]
    [<InlineData("exception E of [<OnField>] a: int", 3933)>]
    [<InlineData("type U = A of [<InheritsOnField>] a: int", 3933)>]
    [<InlineData("type U = A of [<Late>] a: int\nand LateAttribute() = inherit OnFieldAttribute()", 3933)>]
    [<InlineData("type U = A of [<Prop \"1\"; Prop \"2\">] a: int", 429)>]
    [<InlineData("type U = A of [<NoSuchName>] a: int", 39)>]
    let ``Invalid attribute gives one error`` (code: string, expectedCode: int) =
        preview ("\n" + code) |> compile |> shouldFail |> withExactly [ Error expectedCode ]

    [<Fact>]
    let ``Target errors are at the attribute`` () =
        preview "type U = A of [<field: Any; OnField>] a: int"
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            Error 3932, Line firstLine, Col 17, Line firstLine, Col 27, "An attribute on a field of a union case or exception applies to the property of the field. The only attribute target permitted here is 'property'."
            Error 3933, Line firstLine, Col 29, Line firstLine, Col 36, "The attribute 'OnFieldAttribute' cannot be used on a field of a union case or exception because it is not valid on properties."
        ]

    [<Fact>]
    let ``Struct union fields with equal attributes share a property`` () =
        shouldRun """
[<Struct>]
type S =
    | A of [<Prop("c", Extra = 1); TypeArg(typeof<int>)>] code: string
    | B of [<Prop("c", Extra = 1); TypeArg(typeof<int>)>] code: string * count: int
    | C of [<Any(1, "x")>] int
    | D of [<Any(1, "x")>] int
    | E of [<TypeArg(typedefof<list<_>>)>] ty: int
    | F of [<TypeArg(typedefof<list<_>>)>] ty: int
    | G of [<TypeArg(typedefof<int * int>)>] tuple: int
    | H of [<TypeArg(typedefof<string * string>)>] tuple: int
    | I of [<TypeArg(typeof<int>)>] plain: int
    | J of [<TypeArg(typedefof<int>)>] plain: int
    | K of [<Float(Double.NaN)>] nan: int
    | L of [<Float(Double.NaN)>] nan: int
    | M of [<Any(DayOfWeek.Monday)>] day: int
    | N of [<Any(DayOfWeek.Monday)>] day: int
    | O of [<Day(DayOfWeek.Monday, Other = DayOfWeek.Friday)>] typedDay: int
    | P of [<Day(enum<DayOfWeek> 1, Other = enum<DayOfWeek> 5)>] typedDay: int
    | Q of [<Tag(Value = DayOfWeek.Monday)>] boxedDay: int
    | R of [<Tag(Value = DayOfWeek.Monday)>] boxedDay: int
    | T of [<TypeArg(typeof<float<m>>)>] measured: int
    | U of [<TypeArg(typeof<float>)>] measured: int
    | V of [<TypeArg(typedefof<float<m>>)>] measured: int
    | W of [<TypeArg(typedefof<float>)>] measured: int
    | X of [<Overloaded([| 1.0<m> |] :> obj)>] measuredArray: int
    | Y of [<Overloaded([| 1.0 |] :> obj)>] measuredArray: int

let count<'A when 'A :> Attribute> (name: string) =
    typeof<S>.GetProperty(name).GetCustomAttributes(typeof<'A>, false).Length

check "Prop" 1 (count<PropAttribute> "code")
check "TypeArg" 1 (count<TypeArgAttribute> "code")
check "Any" 1 (count<AnyAttribute> "Item")
check "typedefof" 1 (count<TypeArgAttribute> "ty")
check "tuple" 1 (count<TypeArgAttribute> "tuple")
check "plain" 1 (count<TypeArgAttribute> "plain")
check "nan" 1 (count<FloatAttribute> "nan")
check "day" 1 (count<AnyAttribute> "day")
check "typedDay" 1 (count<DayAttribute> "typedDay")
check "boxedDay" 1 (count<TagAttribute> "boxedDay")
check "measured" 1 (count<TypeArgAttribute> "measured")
check "measuredArray" 1 (count<OverloadedAttribute> "measuredArray")
"""

    [<Theory>]
    [<InlineData("[<Any(1)>]", "")>]
    [<InlineData("[<Any(1)>]", "[<Any(2)>]")>]
    [<InlineData("[<Any(1)>]", "[<Any(1, 1)>]")>]
    [<InlineData("[<Any; Prop \"a\">]", "[<Prop \"a\"; Any>]")>]
    [<InlineData("[<Prop \"a\">]", "[<Prop(\"a\", Extra = 1)>]")>]
    [<InlineData("[<TypeArg(typeof<int>)>]", "[<TypeArg(typeof<string>)>]")>]
    [<InlineData("[<TypeArg(typedefof<int * int>)>]", "[<TypeArg(typedefof<int * int * int>)>]")>]
    [<InlineData("[<TypeArg(typeof<list<int>>)>]", "[<TypeArg(typedefof<list<int>>)>]")>]
    [<InlineData("[<Overloaded \"x\">]", "[<Overloaded(\"x\" :> obj)>]")>]
    [<InlineData("[<Overloaded(DayOfWeek.Monday)>]", "[<Overloaded 1>]")>]
    [<InlineData("[<Any(DayOfWeek.Monday)>]", "[<Any(1)>]")>]
    [<InlineData("[<Overloaded(DayOfWeek.Monday)>]", "[<Overloaded(enum<DayOfWeek> 1)>]")>]
    [<InlineData("[<Day(DayOfWeek.Monday)>]", "[<Day(DayOfWeek.Friday)>]")>]
    [<InlineData("[<Tag(Value = DayOfWeek.Monday)>]", "[<Tag(Value = 1)>]")>]
    [<InlineData("[<TypeArg(typeof<float<m>>)>]", "[<TypeArg(typeof<float32<m>>)>]")>]
    let ``Struct union fields with different attributes cannot share a property`` (first: string, second: string) =
        for name in [ ""; "x: " ] do
            preview $"\n[<Struct>]\ntype S =\n    | A of {first} {name}int\n    | B of {second} {name}int"
            |> typecheck
            |> shouldFail
            |> withExactly [ Error 3934; Error 3934 ]

    [<Fact>]
    let ``Struct union fields with different types give the type error only`` () =
        preview "\n[<Struct>]\ntype S =\n    | A of [<Any>] x: int\n    | B of x: string"
        |> typecheck
        |> shouldFail
        |> withExactly [ Error 3585; Error 3585 ]

    [<Fact>]
    let ``Obsolete field gives a diagnostic where code names the field`` () =
        preview """
type U = A of [<Obsolete "u">] a: int * b: int
exception E of [<Obsolete "e">] x: int * y: int
let unnamed = A(1, 2), E(1, 2)
let f u = match u with A(_, _) -> 0
let construct = A(a = 1, b = 2)
let g u = match u with A(a = 1) -> 0 | A(b = b) -> b
let constructExn = E(x = 1, y = 2)
let h e = match e with E(x = x) -> x | _ -> 0
let access (e: E) = e.x + e.y
"""
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            Warning 44, Line (firstLine + 5), Col 19, Line (firstLine + 5), Col 20, "This construct is deprecated. u"
            Warning 44, Line (firstLine + 6), Col 26, Line (firstLine + 6), Col 27, "This construct is deprecated. u"
            Warning 44, Line (firstLine + 7), Col 22, Line (firstLine + 7), Col 23, "This construct is deprecated. e"
            Warning 44, Line (firstLine + 8), Col 26, Line (firstLine + 8), Col 27, "This construct is deprecated. e"
            Warning 44, Line (firstLine + 9), Col 23, Line (firstLine + 9), Col 24, "This construct is deprecated. e"
        ]

    [<Theory>]
    [<InlineData("let f u = match u with A(x = v; y = w) -> v + w")>]
    [<InlineData("let f e = match e with E(x = v; y = w) -> v + w | _ -> 0")>]
    let ``Obsolete field that is an error does not stop the check of the pattern`` (code: string) =
        preview $"""
type U = A of [<Obsolete("o", true)>] x: int * y: int
exception E of [<Obsolete("o", true)>] x: int * y: int
{code}
"""
        |> typecheck
        |> shouldFail
        |> withExactly [ Error 101 ]

    [<Theory>]
    [<InlineData("A")>]
    [<InlineData("E")>]
    let ``Obsolete field that is an error does not stop the check of the constructor call`` (case: string) =
        preview $"""
type U = A of [<Obsolete("o", true)>] x: int * y: int
exception E of [<Obsolete("o", true)>] x: int * y: int
let value = {case}(x = 1, y = "text")
"""
        |> typecheck
        |> shouldFail
        |> withExactly [ Error 101; Error 1 ]

    [<Fact>]
    let ``Attribute type from the same recursive group`` () =
        shouldRun """
module rec Inner =
    type U = A of [<Rec 3>] a: int
    exception E of [<Rec 4>] x: int
    type RecAttribute(n: int) =
        inherit Attribute()
        member _.N = n

type Tree = Node of [<Mark>] int
and MarkAttribute() = inherit Attribute()

let value (ty: Type) (name: string) = ty.GetProperty(name).GetCustomAttribute<Inner.RecAttribute>().N
check "union" 3 (value typeof<Inner.U> "a")
check "exception" 4 (value typeof<Inner.E> "x")
check "and" 1 (Seq.length (typeof<Tree>.GetProperty("Item").GetCustomAttributes<MarkAttribute>()))
"""

    let private signature = """
module Lib
open System
type U = A of [<Obsolete "x">] a: int
exception E of [<Obsolete "y">] b: int
"""

    [<Fact>]
    let ``Attributes from the signature reach consumers and metadata`` () =
        let library =
            Fsi signature
            |> withAdditionalSourceFile (FsSource "module Lib\ntype U = A of a: int\nexception E of b: int")
            |> withLangVersionPreview
            |> withName "Lib"

        FSharp "module Consumer\nlet a = Lib.A(a = 1)\nlet f (e: Lib.E) = e.b"
        |> withReferences [ library ]
        |> compile
        |> withDiagnostics [
            Warning 44, Line 2, Col 15, Line 2, Col 16, "This construct is deprecated. x"
            Warning 44, Line 3, Col 22, Line 3, Col 23, "This construct is deprecated. y"
        ]

    [<Fact>]
    let ``Different attribute arguments in signature and implementation give a warning`` () =
        Fsi signature
        |> withAdditionalSourceFile (FsSource "module Lib\nopen System\ntype U = A of [<Obsolete \"z\">] a: int\nexception E of [<Obsolete \"y\">] b: int")
        |> withLangVersionPreview
        |> compile
        |> withWarningCode 1200

    [<Fact>]
    let ``Equal array arguments in signature and implementation give no warning`` () =
        let lib = "module Lib\ntype XAttribute(xs: int[]) =\n    inherit System.Attribute()\n"

        Fsi "module Lib\ntype XAttribute =\n    inherit System.Attribute\n    new: xs: int[] -> XAttribute\ntype U = A of [<X([| 1; 2 |])>] a: int"
        |> withAdditionalSourceFile (FsSource(lib + "type U = A of [<X([| 1; 2 |])>] a: int"))
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed
        |> withDiagnostics []

    [<Fact>]
    let ``Enum and integer elements of an obj array in signature and implementation give a warning`` () =
        Fsi "module Lib\ntype XAttribute =\n    inherit System.Attribute\n    new: xs: obj[] -> XAttribute\ntype U = A of [<X([| System.DayOfWeek.Monday :> obj |])>] a: int"
        |> withAdditionalSourceFile (FsSource "module Lib\ntype XAttribute(xs: obj[]) =\n    inherit System.Attribute()\ntype U = A of [<X([| 1 :> obj |])>] a: int")
        |> withLangVersionPreview
        |> compile
        |> withExactly [ Warning 1200 ]

    [<Fact>]
    let ``Generated signature has the attributes`` () =
        let source = """module Lib
open System
type U =
    | A of [<Obsolete "x">] a: int * [<ComponentModel.Description "y">] string
    | B of [<ComponentModel.Description "z">] int
exception E of [<Obsolete "e">] b: int * [<ComponentModel.Description "d">] string
"""
        let printed = FSharp source |> withLangVersionPreview |> printSignatures

        for expected in [ "[<System.Obsolete (\"x\")>] a: int"; "Description (\"y\")>] string"; "Description (\"z\")>] int"; "[<System.Obsolete (\"e\")>] b: int"; "Description (\"d\")>] string" ] do
            Assert.Contains(expected, printed)

        Fsi printed
        |> withAdditionalSourceFile (FsSource source)
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed
        |> withDiagnostics []
        |> ignore

    [<Fact>]
    let ``Property IL`` () =
        FSharp """
module Test
[<Struct>]
type S =
    | A of [<System.Obsolete "d">] x: int
    | B of [<System.Obsolete "d">] x: int
"""
        |> withLangVersionPreview
        |> withOptimize
        |> compile
        |> shouldSucceed
        |> verifyIL [ """
      .property instance int32 x()
      {
        .custom instance void [runtime]System.ObsoleteAttribute::.ctor(string) = ( 01 00 01 64 00 00 ) """ ]
