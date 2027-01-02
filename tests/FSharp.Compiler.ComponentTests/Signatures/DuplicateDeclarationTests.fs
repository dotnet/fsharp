module Signatures.DuplicateDeclarationTests

open Xunit
open FSharp.Test.Compiler

let private sigAndImpl signature implementation =
    Fsi signature |> withAdditionalSourceFile (FsSource implementation) |> asLibrary

let private duplicateDeclarations =
    sigAndImpl
        """
module Library

val f: int -> int
val f: int -> int

type MyType =
    new: unit -> MyType
    member Method: unit -> bool
    member Method: unit -> bool
    member Property: bool
    member Property: bool
"""
        """
module Library

let f (x: int) = x

type MyType() =
    member _.Method() = true
    member _.Property = true
"""

[<Fact>]
let ``Issue 13981 - duplicate value, method and property in a signature file are errors`` () =
    duplicateDeclarations
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics [
        (Error 37, Line 5, Col 5, Line 5, Col 6, "Duplicate definition of value 'f'")
        (Error 438, Line 10, Col 12, Line 10, Col 18, "Duplicate method. The method 'Method' has the same name and signature as another method in type 'MyType'.")
        (Error 438, Line 9, Col 12, Line 9, Col 18, "Duplicate method. The method 'Method' has the same name and signature as another method in type 'MyType'.")
        (Error 438, Line 12, Col 12, Line 12, Col 20, "Duplicate method. The method 'get_Property' has the same name and signature as another method in type 'MyType'.")
        (Error 438, Line 11, Col 12, Line 11, Col 20, "Duplicate method. The method 'get_Property' has the same name and signature as another method in type 'MyType'.")
    ]

[<Fact>]
let ``Issue 13981 - duplicate abstract, static, constructor, accessor, augmentation and override signatures are errors`` () =
    sigAndImpl
        """
module Library

type I =
    abstract M: int -> int
    abstract M: int -> int

type T =
    new: unit -> T
    new: unit -> T
    static member S: int -> int
    static member S: int -> int
    member P: int with get
    member P: int with get, set
    member A: int -> int
    override ToString: unit -> string
    override ToString: unit -> string

type T with
    member A: int -> int
"""
        """
module Library

type I =
    abstract M: int -> int

type T() =
    static member S(x: int) = x

    member _.P
        with get () = 1
        and set (_: int) = ()

    member _.A(x: int) = x
    override _.ToString() = ""
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics [
        (Error 438, Line 6, Col 14, Line 6, Col 15, "Duplicate method. The method 'M' has the same name and signature as another method in type 'I'.")
        (Error 438, Line 5, Col 14, Line 5, Col 15, "Duplicate method. The method 'M' has the same name and signature as another method in type 'I'.")
        (Error 438, Line 10, Col 5, Line 10, Col 8, "Duplicate method. The method '.ctor' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 9, Col 5, Line 9, Col 8, "Duplicate method. The method '.ctor' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 20, Col 12, Line 20, Col 13, "Duplicate method. The method 'A' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 15, Col 12, Line 15, Col 13, "Duplicate method. The method 'A' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 12, Col 19, Line 12, Col 20, "Duplicate method. The method 'S' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 11, Col 19, Line 11, Col 20, "Duplicate method. The method 'S' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 17, Col 14, Line 17, Col 22, "Duplicate method. The method 'ToString' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 16, Col 14, Line 16, Col 22, "Duplicate method. The method 'ToString' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 14, Col 12, Line 14, Col 13, "Duplicate method. The method 'get_P' has the same name and signature as another method in type 'T'.")
        (Error 438, Line 13, Col 12, Line 13, Col 13, "Duplicate method. The method 'get_P' has the same name and signature as another method in type 'T'.")
    ]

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
    |> withDiagnostics [
        (Error 37, Line 5, Col 12, Line 5, Col 15, "Two members called 'Foo' have the same signature")
        (Error 37, Line 6, Col 12, Line 6, Col 15, "Two members called 'Foo' have the same signature")
    ]

[<Fact>]
let ``Issue 13981 - duplicate extension member of a generic type in a signature file is an error`` () =
    sigAndImpl
        """
module Library

open System.Collections.Generic

type List<'T> with
    member Foo: int
    member Foo: int
"""
        """
module Library

open System.Collections.Generic

type List<'T> with
    member _.Foo = 1
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics [
        (Error 37, Line 7, Col 12, Line 7, Col 15, "Two members called 'Foo' have the same signature")
        (Error 37, Line 8, Col 12, Line 8, Col 15, "Two members called 'Foo' have the same signature")
    ]

[<Fact>]
let ``Issue 13981 - overloads in a signature file that differ only by unit of measure are an error`` () =
    sigAndImpl
        """
module Library

[<Measure>] type kg
[<Measure>] type m

type T =
    new: unit -> T
    member M: float<kg> -> unit
    member M: float<m> -> unit
"""
        """
module Library

[<Measure>] type kg
[<Measure>] type m

type T() =
    member _.M(_: float<kg>) = ()
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withDiagnostics [
        (Error 438, Line 10, Col 12, Line 10, Col 13, "Duplicate method. The method 'M' has the same name and signature as another method in type 'T' once tuples, functions, units of measure and/or provided types are erased.")
        (Error 438, Line 9, Col 12, Line 9, Col 13, "Duplicate method. The method 'M' has the same name and signature as another method in type 'T' once tuples, functions, units of measure and/or provided types are erased.")
        (Error 34, Line 8, Col 14, Line 8, Col 15, "Module 'Library' contains\nmember T.M: float<kg> -> unit \nbut its signature specifies\nmember T.M: float<m> -> unit \nThe types differ")
    ]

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
    duplicateDeclarations
    |> withLangVersion "11.2"
    |> compile
    |> shouldSucceed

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
    |> withDiagnostics [
        (Error 438, Line 7, Col 12, Line 7, Col 15, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.")
        (Error 438, Line 5, Col 7, Line 5, Col 8, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.")
    ]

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
