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

    [<Fact>]
    let ``Enum without equals keeps its cases`` () =
        FSharp """
module M

type E | A = 1 | B = 2

type F
| C = 1
| D = 2

let x = E.B
let y = F.D
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3927, Line 4, Col 8, Line 4, Col 9, missingEquals)
            (Error 3927, Line 7, Col 1, Line 7, Col 2, missingEquals)
        ]
