module ErrorMessages.DuplicateDeclarationTests

open Xunit
open FSharp.Test.Compiler

[<Fact>]
let ``Duplicate method in an implementation file is an error`` () =
    FSharp
        """
module Library

type MyType() =
    member _.IsFunction() = true
    member _.IsFunction() = true
"""
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 6, Col 14, Line 6, Col 24, "Duplicate method. The method 'IsFunction' has the same name and signature as another method in type 'MyType'.")
          (Error 438, Line 5, Col 14, Line 5, Col 24, "Duplicate method. The method 'IsFunction' has the same name and signature as another method in type 'MyType'.") ]

[<Fact>]
let ``Duplicate property in an implementation file is an error`` () =
    FSharp
        """
module Library

type MyType() =
    member _.IsFunction = true
    member _.IsFunction = true
"""
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 6, Col 14, Line 6, Col 24, "Duplicate method. The method 'get_IsFunction' has the same name and signature as another method in type 'MyType'.")
          (Error 438, Line 5, Col 14, Line 5, Col 24, "Duplicate method. The method 'get_IsFunction' has the same name and signature as another method in type 'MyType'.") ]

[<Fact>]
let ``Duplicate value in an implementation file is an error`` () =
    FSharp
        """
module Library

let f (x: int) = x
let f (x: int) = x
"""
    |> typecheck
    |> shouldFail
    |> withSingleDiagnostic (Error 37, Line 5, Col 5, Line 5, Col 6, "Duplicate definition of value 'f'")

[<Fact>]
let ``Duplicate value with a different type in an implementation file is an error`` () =
    FSharp
        """
module Library

let f (x: int) = x
let f (x: string) = x.Length
"""
    |> typecheck
    |> shouldFail
    |> withSingleDiagnostic (Error 37, Line 5, Col 5, Line 5, Col 6, "Duplicate definition of value 'f'")

[<Fact>]
let ``Duplicate abstract and static members in an implementation file are errors`` () =
    FSharp
        """
module Library

type I =
    abstract M: int -> int
    abstract M: int -> int

type T =
    static member S(x: int) = x
    static member S(x: int) = x
"""
    |> typecheck
    |> shouldFail
    |> withErrorCodes [ 438; 438; 438; 438 ]

[<Fact>]
let ``Getter repeated by a get, set property in an implementation file is an error`` () =
    FSharp
        """
module Library

type T() =
    member _.P = 1

    member _.P
        with get () = 1
        and set (_: int) = ()
"""
    |> typecheck
    |> shouldFail
    |> withErrorCodes [ 438; 438 ]

[<Fact>]
let ``Member repeated in an augmentation in an implementation file is an error`` () =
    FSharp
        """
module Library

type T() =
    member _.M(x: int) = x

type T with
    member _.M(x: int) = x
"""
    |> typecheck
    |> shouldFail
    |> withErrorCodes [ 438; 438 ]

[<Fact>]
let ``Duplicate extension member in an implementation file is an error`` () =
    FSharp
        """
module Library

type System.String with
    member _.Foo = 1
    member _.Foo = 1
"""
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 37, Line 5, Col 14, Line 5, Col 17, "Two members called 'Foo' have the same signature")
          (Error 37, Line 6, Col 14, Line 6, Col 17, "Two members called 'Foo' have the same signature") ]

[<Fact>]
let ``Overloads, split accessors and abstract default pairs in an implementation file are not duplicates`` () =
    FSharp
        """
module Library

type C() =
    abstract A: int -> int
    default _.A(x: int) = x
    member _.M(x: int) = x
    member _.M(x: string) = x.Length
    member _.P with get () = 1
    member _.P with set (_: int) = ()
    static member op_Explicit(_: C) : int = 1
    static member op_Explicit(_: C) : string = ""

type System.String with
    member _.Foo = 1
    member _.Foo(x: int) = x
"""
    |> typecheck
    |> shouldSucceed

let private unionWithTesterMember =
    """
module Library

type U =
    | A of int
    | B of string
    member _.IsA = true
"""

[<Fact>]
let ``Member clashing with an implied union case tester in an implementation file is an error`` () =
    FSharp unionWithTesterMember
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 7, Col 14, Line 7, Col 17, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.")
          (Error 438, Line 5, Col 7, Line 5, Col 8, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.")
          (Error 23, Line 7, Col 14, Line 7, Col 17, "The member 'IsA' cannot be defined because the name 'IsA' clashes with the default augmentation of the union case 'A' in this type or module") ]

[<Fact>]
let ``Member clashing with the default union augmentation is an error before union case testers were visible`` () =
    FSharp unionWithTesterMember
    |> withLangVersion80
    |> typecheck
    |> shouldFail
    |> withSingleDiagnostic (Error 23, Line 7, Col 14, Line 7, Col 17, "The member 'IsA' cannot be defined because the name 'IsA' clashes with the default augmentation of the union case 'A' in this type or module")

[<Fact>]
let ``Duplicate tester member on a union without the default augmentation in an implementation file is an error`` () =
    FSharp
        """
module Library

[<DefaultAugmentation(false)>]
type U =
    | A of int
    | B of string
    member _.IsA = true
    member _.IsA = true
"""
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 438, Line 9, Col 14, Line 9, Col 17, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.")
          (Error 438, Line 8, Col 14, Line 8, Col 17, "Duplicate method. The method 'get_IsA' has the same name and signature as another method in type 'U'.") ]

[<Fact>]
let ``Tester member on a union without the default augmentation in an implementation file is accepted`` () =
    FSharp
        """
module Library

[<DefaultAugmentation(false)>]
type U =
    | A of int
    | B of string
    member u.IsA = match u with A _ -> true | B _ -> false
"""
    |> typecheck
    |> shouldSucceed
