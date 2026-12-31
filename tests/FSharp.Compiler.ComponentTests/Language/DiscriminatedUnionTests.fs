// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Language

open Xunit
open FSharp.Test.Compiler

module DiscriminatedUnionTests =

    [<Fact>]
    let ``Simple Is* discriminated union properties are visible, proper values are returned`` () =
        Fsx """
type Foo = | Foo of string | Bar
let foo = Foo.Foo "hi"
if not foo.IsFoo then failwith "Should be Foo"
if foo.IsBar then failwith "Should not be Bar"
        """
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Simple Is* discriminated union properties are not visible for a single case union`` () =
        Fsx """
type Foo = Bar of string
let foo = Foo.Bar "hi"
if not foo.IsBar then failwith "Should be Bar"

        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics  [Error 39, Line 4, Col 12, Line 4, Col 17, "The type 'Foo' does not define a field, constructor, or member named 'IsBar'. Maybe you want one of the following:
   Bar"]

    [<Fact>]
    let ``Simple Is* discriminated union property satisfies SRTP constraint`` () =
        Fsx """
type X =
   | A of string
   | B

let inline test<'a when 'a: (member IsA: bool)> (v: 'a) =
    if not v.IsA then failwith "Should be A"

X.A "a" |> test
        """
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Lowercase Is* discriminated union properties are visible, proper values are returned`` () =
        Fsx """
[<RequireQualifiedAccess>]
type X =
   | A
   | a of int

let foo = X.a 1
if not foo.Isa then failwith "Should be a"
if foo.IsA then failwith "Should not be A"
        """
        |> compileExeAndRun
        |> shouldSucceed


    [<Fact>]
    let ``Is* discriminated union properties with backticks are visible, proper values are returned`` () =
        Fsx """
type Foo = | Foo of string | ``Mars Bar``
let foo = Foo.Foo "hi"
if not foo.IsFoo then failwith "Should be Foo"
if foo.``IsMars Bar`` then failwith "Should not be ``Mars Bar``"

let marsbar = ``Mars Bar``
if marsbar.IsFoo then failwith "Should not be Foo"
if not marsbar.``IsMars Bar`` then failwith "Should be ``Mars Bar``"
        """
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/18263
    [<Fact>]
    let ``Is* discriminated union properties are emitted once when the case name combines with the prefix`` () =
        let case = "\u0301A"

        Fsx $"""
[<RequireQualifiedAccess>]
type Foo = | ``{case}`` of string | B of string | C | D

let foo = Foo.``{case}`` "hi"
if not foo.``Is{case}`` then failwith "Should be the combining case"
if foo.IsB then failwith "Should not be B"
        """
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Is* discriminated union properties are visible, proper values are returned in recursive namespace, before the definition`` () =
        FSharp """
namespace rec Hello

module Main =
    [<EntryPoint>]
    let main _ =
        let foo = Foo.Foo "hi"
        if not foo.IsFoo then failwith "Should be Foo"
        if foo.IsBar then failwith "Should not be Bar"
        0

[<Struct>]
type Foo =
    | Foo of string
    | Bar
        """
        |> compileExeAndRun
        |> shouldSucceed


    [<Fact>]
    let ``Is* discriminated union properties are visible, proper values are returned in recursive namespace, in SRTP`` () =
        FSharp """
namespace Hello

[<Struct>]
type Foo =
    | Foo of string
    | Bar

module Main =

    let inline (|HasIsFoo|) x = fun () -> (^a : (member IsFoo: bool) x)
    let inline (|HasIsBar|) x = fun () -> (^a : (member IsBar: bool) x)
    let getIsFooIsBar (HasIsFoo isFoo & HasIsBar isBar) = (isFoo(), isBar())

    [<EntryPoint>]
    let main _ =
        let foo = Foo.Foo "hi"
        let (isFoo, isBar) = getIsFooIsBar foo
        if not isFoo then failwith "Should be Foo"
        if isBar then failwith "Should not be Bar"
        0
        """
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Is* discriminated union properties are unavailable with DefaultAugmentation(false)`` () =
        Fsx """
[<DefaultAugmentation(false)>]
type Foo = | Foo of string | Bar
let foo = Foo.Foo "hi"
let isFoo = foo.IsFoo
        """
        |> typecheck
        |> shouldFail
        |> withErrorMessage "The type 'Foo' does not define a field, constructor, or member named 'IsFoo'. Maybe you want one of the following:
   Foo"


    [<Fact>]
    let ``Is* discriminated union properties are unavailable on union case with lang version 8`` () =
        Fsx """
[<RequireQualifiedAccess>]
type PrimaryAssembly =
| Mscorlib
| System_Runtime
| NetStandard

let x = (PrimaryAssembly.Mscorlib).IsMscorlib
        """
        |> withLangVersion80
        |> typecheck
        |> shouldFail
        |> withErrorMessage "The type 'PrimaryAssembly' does not define a field, constructor, or member named 'IsMscorlib'. Maybe you want one of the following:
   Mscorlib"


    [<Fact>]
    let ``Is* discriminated union properties are available on union case after lang version 8`` () =
        Fsx """
[<RequireQualifiedAccess>]
type PrimaryAssembly =
| Mscorlib
| System_Runtime
| NetStandard

let x = (PrimaryAssembly.Mscorlib).IsMscorlib
        """
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Is* discriminated union properties work with UseNullAsTrueValue`` () =
        Fsx """
[<CompilationRepresentation(CompilationRepresentationFlags.UseNullAsTrueValue)>]
type T<'T> =
  | Z
  | X of 'T

[<System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)>]
let giveMeZ () = Z

if giveMeZ().IsX then failwith "Should not be X"
        """
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/6750
    [<Fact>]
    let ``Mutually recursive DU values are fully initialized`` () =
        Fsx """
type A = A of B
and B = B of A | C

// Case 1: non-recursive values declared with let rec
let rec a1 = B (A b1)
and b1 = B (A c1)
and c1 = C

// Case 2: truly recursive values
let rec a2 = A b2
and b2 = B a2

// Verify Case 1
match a1 with
| B (A (B (A C))) -> ()
| _ -> failwithf "a1 was not fully initialized: %A" a1

match b1 with
| B (A C) -> ()
| _ -> failwithf "b1 was not fully initialized: %A" b1

match c1 with
| C -> ()
| _ -> failwithf "c1 was not fully initialized: %A" c1

// Verify Case 2
match a2 with
| A (B a2ref) -> if not (obj.ReferenceEquals(a2ref, a2)) then failwithf "a2 inner ref is wrong: %A" a2
| _ -> failwithf "a2 was not fully initialized: %A" a2

match b2 with
| B (A b2inner) ->
    if not (obj.ReferenceEquals(b2inner, b2)) then failwithf "b2 inner ref is wrong: %A" b2
| _ -> failwithf "b2 was not fully initialized: %A" b2
        """
        |> compileExeAndRun
        |> shouldSucceed
