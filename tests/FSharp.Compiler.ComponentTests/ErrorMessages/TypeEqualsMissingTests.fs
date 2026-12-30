// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace ErrorMessages

open Xunit
open FSharp.Test.Compiler

module ``Type definition missing equals`` =

    let private missingEquals = "Missing '=' in type definition."

    // https://github.com/dotnet/fsharp/issues/16367
    [<Fact>]
    let ``Union without equals keeps its cases and the following declarations`` () =
        FSharp """
module M

type U
| A of int
| B

let u = A 1
let f (x: U) = match x with A n -> n | B -> 0
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 3927, Line 5, Col 1, Line 5, Col 2, missingEquals)

    [<Fact>]
    let ``One-line union without equals`` () =
        FSharp """
module M

type X | A | B

let x = B
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 3927, Line 4, Col 8, Line 4, Col 9, missingEquals)

    // LexFilter reads the '=' of the first enum case as the '=' of the type, so the enum cases are not recovered.
    [<Fact>]
    let ``Enum without equals reports the missing equals first`` () =
        FSharp """
module M

type E | A = 1 | B = 2

let x = 1
        """
        |> parse
        |> shouldFail
        |> withDiagnostics [
            (Error 10, Line 4, Col 14, Line 4, Col 15, "Unexpected start of structured construct in union case")
            (Error 3927, Line 4, Col 8, Line 4, Col 9, missingEquals)
            (Error 10, Line 6, Col 1, Line 6, Col 4, "Unexpected keyword 'let' or 'use' in implementation file")
        ]
