// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Editor.Tests.CodeFixes.RemoveSuperfluousCaptureForUnionCaseWithNoDataTests

open Microsoft.VisualStudio.FSharp.Editor
open Xunit

open CodeFixTestFramework

let private codeFix =
    RemoveSuperfluousCaptureForUnionCaseWithNoDataCodeFixProvider()

[<Fact>]
let ``Fixes FS3548 - DUs`` () =
    let code =
        """
type Type = | A | B of int

let f x =
    match x with
    | A _ -> 42
    | B number -> number
"""

    let expected =
        Some
            {
                Message = "Remove unused binding"
                FixedCode =
                    """
type Type = | A | B of int

let f x =
    match x with
    | A -> 42
    | B number -> number
"""
            }

    let actual = codeFix |> tryFix code (WithOption "--langversion:preview")

    Assert.Equal(expected, actual)

[<Fact>]
let ``Fixes FS3548 - discarded argument in function`` () =
    let code =
        """
type C = | C
        
let myDiscardedArgFunc(C _) = ()
"""

    let expected =
        Some
            {
                Message = "Remove unused binding"
                FixedCode =
                    """
type C = | C
        
let myDiscardedArgFunc(C) = ()
"""
            }

    let actual = codeFix |> tryFix code (WithOption "--langversion:preview")

    Assert.Equal(expected, actual)

[<Fact>]
let ``Fixes FS3548 - marker types`` () =
    let code =
        """
type Type = Type

let f x =
    match x with
    | Type _ -> ()
"""

    let expected =
        Some
            {
                Message = "Remove unused binding"
                FixedCode =
                    """
type Type = Type

let f x =
    match x with
    | Type -> ()
"""
            }

    let actual = codeFix |> tryFix code (WithOption "--langversion:preview")

    Assert.Equal(expected, actual)

[<Theory>]
[<InlineData "a">]
[<InlineData "__">]
let ``Fixes FS0725 - DUs`` caseValue =
    let code =
        $"""
type Type = | A | B of int

let f x =
    match x with
    | A {caseValue} -> 42
    | B number -> number
"""

    let expected =
        Some
            {
                Message = "Remove unused binding"
                FixedCode =
                    """
type Type = | A | B of int

let f x =
    match x with
    | A -> 42
    | B number -> number
"""
            }

    let actual = codeFix |> tryFix code Auto

    Assert.Equal(expected, actual)

[<Theory>]
[<InlineData "t">]
[<InlineData "__">]
let ``Fixes FS0725 - marker types`` caseValue =
    let code =
        $"""
type T = T

let f x =
    match x with
    | T {caseValue} -> ()
"""

    let expected =
        Some
            {
                Message = "Remove unused binding"
                FixedCode =
                    """
type T = T

let f x =
    match x with
    | T -> ()
"""
            }

    let actual = codeFix |> tryFix code Auto

    Assert.Equal(expected, actual)

let private prelude =
    """
type E =
    | A = 1
    | B = 2

let [<Literal>] L = 1

module M =
    let [<Literal>] L = 1
    let [<Literal>] op_Addition = 1

"""

[<Theory>]
[<InlineData("let f x = match x with | E.A x -> () | _ -> ()", "let f x = match x with | E.A -> () | _ -> ()")>]
[<InlineData("let f x = match x with | E.A _ -> () | _ -> ()", "let f x = match x with | E.A -> () | _ -> ()")>]
[<InlineData("let (E.A x) = E.A", "let (E.A) = E.A")>]
[<InlineData("let f x = match x with | L x -> () | _ -> ()", "let f x = match x with | L -> () | _ -> ()")>]
[<InlineData("let f x = match x with | (L _) -> () | _ -> ()", "let f x = match x with | (L) -> () | _ -> ()")>]
[<InlineData("let f x = match x with | M.L (x, y) -> () | _ -> ()", "let f x = match x with | M.L -> () | _ -> ()")>]
[<InlineData("let f x = match x with | M.(+) y -> () | _ -> ()", "let f x = match x with | M.(+) -> () | _ -> ()")>]
[<InlineData("let f x = match x with | System.Int32.MaxValue x -> () | _ -> ()",
             "let f x = match x with | System.Int32.MaxValue -> () | _ -> ()")>]
[<InlineData("let f x = match x with | System.StringComparison.Ordinal x -> () | _ -> ()",
             "let f x = match x with | System.StringComparison.Ordinal -> () | _ -> ()")>]
[<InlineData("let f x = match x with | E.A E.B -> () | _ -> ()", "let f x = match x with | E.A -> () | _ -> ()")>]
[<InlineData("let f x y = match x, y with | E.A a, (L b) -> () | _ -> ()", "let f x y = match x, y with | E.A, (L b) -> () | _ -> ()")>]
[<InlineData("let f x y = match x, y with | (L b), E.A a -> () | _ -> ()", "let f x y = match x, y with | (L), E.A a -> () | _ -> ()")>]
[<InlineData("let f x =\n    match x with\n    | E.A\n        x -> ()\n    | _ -> ()",
             "let f x =\n    match x with\n    | E.A -> ()\n    | _ -> ()")>]
[<InlineData("let f x = match x with | None<'a> x -> () | _ -> ()", "let f x = match x with | None<'a> -> () | _ -> ()")>]
[<InlineData("let g = fun (L x) -> ()", "let g = fun (L) -> ()")>]
[<InlineData("let g = fun a (None _) -> ()", "let g = fun a (None) -> ()")>]
[<InlineData("let g = List.map (fun (None x) -> ()) []", "let g = List.map (fun (None) -> ()) []")>]
[<InlineData("let (?) (_: obj) (s: string) = s\nlet f (x: int option) = (box x) ? (match x with | None n -> \"none\" | Some _ -> \"some\")",
             "let (?) (_: obj) (s: string) = s\nlet f (x: int option) = (box x) ? (match x with | None -> \"none\" | Some _ -> \"some\")")>]
[<InlineData("let f x y = match x, y with | E.A, L -> () | _ -> ()", null)>]
let ``Removes arguments of literal and case patterns that take none`` (input: string, expected: string) =
    let expected =
        expected
        |> Option.ofObj
        |> Option.map (fun fixedCode ->
            {
                Message = "Remove unused binding"
                FixedCode = prelude + fixedCode
            })

    let actual = codeFix |> tryFix (prelude + input) Auto

    Assert.Equal(expected, actual)

[<Fact>]
let ``Fix All removes only the outermost of nested literal patterns`` () =
    let input = "let f x = match x with | E.A (E.B x) -> () | E.B y -> () | _ -> ()"

    let expected = "let f x = match x with | E.A -> () | E.B -> () | _ -> ()"

    Assert.Equal(prelude + expected, fixAll (prelude + input) Auto codeFix)

[<Fact>]
let ``Fixes FS0725 inside exception members`` () =
    let code =
        """
exception E of int with
    member _.M(x: int option) =
        match x with
        | None n -> ()
        | _ -> ()
"""

    let expected =
        Some
            {
                Message = "Remove unused binding"
                FixedCode =
                    """
exception E of int with
    member _.M(x: int option) =
        match x with
        | None -> ()
        | _ -> ()
"""
            }

    let actual = codeFix |> tryFix code Auto

    Assert.Equal(expected, actual)
