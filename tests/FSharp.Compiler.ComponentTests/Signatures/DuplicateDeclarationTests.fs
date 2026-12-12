module Signatures.DuplicateDeclarationTests

open Xunit
open FSharp.Test.Compiler

let private sigAndImpl signature implementation =
    Fsi signature |> withAdditionalSourceFile (FsSource implementation) |> asLibrary

let private duplicateMethod =
    """
module Library

[<Sealed>]
type MyType =
    new: unit -> MyType
    member IsFunction: unit -> bool
    member IsFunction: unit -> bool
""",
    """
module Library

[<Sealed>]
type MyType() =
    member _.IsFunction() = true
"""

let private duplicateProperty =
    """
module Library

[<Sealed>]
type MyType =
    new: unit -> MyType
    member IsFunction: bool
    member IsFunction: bool
""",
    """
module Library

[<Sealed>]
type MyType() =
    member _.IsFunction = true
"""

let private duplicateValue =
    """
module Library

val f: int -> int
val f: int -> int
""",
    """
module Library

let f (x: int) = x
"""

[<Fact>]
let ``Issue 13981 - duplicate method in a signature file is an error`` () =
    duplicateMethod
    ||> sigAndImpl
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 8, Col 12, Line 8, Col 22, "Duplicate method. The method 'IsFunction' has the same name and signature as another method in type 'MyType'.")
          (Error 438, Line 7, Col 12, Line 7, Col 22, "Duplicate method. The method 'IsFunction' has the same name and signature as another method in type 'MyType'.") ]

[<Fact>]
let ``Issue 13981 - duplicate property in a signature file is an error`` () =
    duplicateProperty
    ||> sigAndImpl
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 8, Col 12, Line 8, Col 22, "Duplicate method. The method 'get_IsFunction' has the same name and signature as another method in type 'MyType'.")
          (Error 438, Line 7, Col 12, Line 7, Col 22, "Duplicate method. The method 'get_IsFunction' has the same name and signature as another method in type 'MyType'.") ]

[<Fact>]
let ``Issue 13981 - duplicate value in a signature file is an error`` () =
    duplicateValue
    ||> sigAndImpl
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withSingleDiagnostic (Error 37, Line 5, Col 5, Line 5, Col 6, "Duplicate definition of value 'f'")

[<Fact>]
let ``Issue 13981 - duplicate value with a different type in a signature file is an error`` () =
    sigAndImpl
        """
module Library

val f: int -> int
val f: string -> int
"""
        """
module Library

let f (x: int) = x
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withErrorCodes [ 37; 34 ]

[<Fact>]
let ``Issue 13981 - duplicate abstract, static and constructor signatures are errors`` () =
    sigAndImpl
        """
module Library

type I =
    abstract M: int -> int
    abstract M: int -> int

[<Sealed>]
type T =
    new: unit -> T
    new: unit -> T
    static member S: int -> int
    static member S: int -> int
"""
        """
module Library

type I =
    abstract M: int -> int

[<Sealed>]
type T() =
    static member S(x: int) = x
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withErrorCodes [ 438; 438; 438; 438; 438; 438 ]

[<Fact>]
let ``Issue 13981 - getter repeated by a get, set signature is an error`` () =
    sigAndImpl
        """
module Library

[<Sealed>]
type T =
    new: unit -> T
    member P: int with get
    member P: int with get, set
"""
        """
module Library

[<Sealed>]
type T() =
    member _.P
        with get () = 1
        and set (_: int) = ()
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withErrorCodes [ 438; 438 ]

[<Fact>]
let ``Issue 13981 - member repeated in a signature augmentation is an error`` () =
    sigAndImpl
        """
module Library

[<Sealed>]
type T =
    new: unit -> T
    member M: int -> int

type T with
    member M: int -> int
"""
        """
module Library

[<Sealed>]
type T() =
    member _.M(x: int) = x
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withErrorCodes [ 438; 438 ]

[<Fact>]
let ``Issue 13981 - duplicate extension member in a signature file is an error`` () =
    sigAndImpl
        """
module Library

type System.String with
    member Foo: int
    member Foo: int
"""
        """
module Library

type System.String with
    member _.Foo = 1
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics
        [ (Error 37, Line 5, Col 12, Line 5, Col 15, "Two members called 'Foo' have the same signature")
          (Error 37, Line 6, Col 12, Line 6, Col 15, "Two members called 'Foo' have the same signature") ]

[<Fact>]
let ``Issue 13981 - overloads, split accessors and abstract default pairs are not duplicates`` () =
    sigAndImpl
        """
module Library

type C =
    new: unit -> C
    abstract A: int -> int
    default A: int -> int
    member M: int -> int
    member M: string -> int
    member P: int with get
    member P: int with set
    static member op_Explicit: C -> int
    static member op_Explicit: C -> string

type System.String with
    member Foo: int
    member Foo: int -> int
    member Bar: int -> int
    static member Bar: int -> int

val f: int -> int
val g: int -> int
"""
        """
module Library

type C() =
    abstract A: int -> int
    default _.A(x: int) = x
    member _.M(x: int) = x
    member _.M(x: string) = x.Length

    member _.P
        with get () = 1
        and set (_: int) = ()

    static member op_Explicit(_: C) : int = 1
    static member op_Explicit(_: C) : string = ""

type System.String with
    member _.Foo = 1
    member _.Foo(x: int) = x
    member _.Bar(x: int) = x
    static member Bar(x: int) = x

let f (x: int) = x
let g (x: int) = x
"""
    |> withLangVersionPreview
    |> compile
    |> shouldSucceed

[<Fact>]
let ``Issue 13981 - duplicates in a signature file are accepted before the preview language version`` () =
    for signature, implementation in [ duplicateMethod; duplicateProperty; duplicateValue ] do
        sigAndImpl signature implementation
        |> withLangVersion "11.2"
        |> compile
        |> shouldSucceed
        |> ignore

[<Fact>]
let ``Issue 13981 - implied union case testers in a signature file are not duplicates`` () =
    sigAndImpl
        """
module Library

type U =
    | A of int
    | B of string

[<Struct>]
type S<'T> =
    | C of c: 'T
    | D of d: int

[<DefaultAugmentation(false)>]
type V =
    | E
    | F
    member IsE: bool
"""
        """
module Library

type U =
    | A of int
    | B of string

[<Struct>]
type S<'T> =
    | C of c: 'T
    | D of d: int

[<DefaultAugmentation(false)>]
type V =
    | E
    | F
    member v.IsE = match v with E -> true | F -> false

let f (u: U) (s: S<int>) = u.IsA, u.IsB, s.IsC, s.IsD
"""
    |> withLangVersionPreview
    |> compile
    |> shouldSucceed

[<Fact>]
let ``Issue 13981 - member declared in a signature file clashing with an implied union case tester is an error`` () =
    sigAndImpl
        """
module Library

type U =
    | A of int
    | B of string
    member IsA: bool
"""
        """
module Library

type U =
    | A of int
    | B of string
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 7, Col 12, Line 7, Col 15, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.")
          (Error 438, Line 5, Col 7, Line 5, Col 8, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.") ]

[<Fact>]
let ``Issue 13981 - duplicate tester member on a union without the default augmentation in a signature file is an error`` () =
    sigAndImpl
        """
module Library

[<DefaultAugmentation(false)>]
type U =
    | A of int
    | B of string
    member IsA: bool
    member IsA: bool
"""
        """
module Library

[<DefaultAugmentation(false)>]
type U =
    | A of int
    | B of string
    member _.IsA = true
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 9, Col 12, Line 9, Col 15, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.")
          (Error 438, Line 8, Col 12, Line 8, Col 15, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.") ]

[<Fact>]
let ``Issue 13981 - duplicate override in a signature file is an error`` () =
    sigAndImpl
        """
module Library

type C =
    new: unit -> C
    override ToString: unit -> string
    override ToString: unit -> string
"""
        """
module Library

type C() =
    override _.ToString() = ""
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withErrorCodes [ 438; 438 ]

[<Theory>]
[<InlineData true>]
[<InlineData false>]
let ``Implied union case testers are published once for a type with a signature file`` useTransparentCompiler =
    Fsi
        """
module Library

type U =
    | A of int
    | B of string
"""
    |> withAdditionalSourceFile (
        FsSource
            """
module Library

type U =
    | A of int
    | B of string
"""
    )
    |> typecheckProject false useTransparentCompiler
    |> fun projectResults ->
        let union =
            projectResults.AssemblySignature.Entities
            |> Seq.collect _.NestedEntities
            |> Seq.find (fun entity -> entity.DisplayName = "U")

        let memberNames =
            union.MembersFunctionsAndValues |> Seq.map _.LogicalName |> Seq.sort |> Seq.toList

        Assert.Equal<string list>([ "IsA"; "IsB"; "get_IsA"; "get_IsB" ], memberNames)
