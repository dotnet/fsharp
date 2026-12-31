// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace ErrorMessages

open Xunit
open FSharp.Test.Compiler


module ``Wrong syntax in for loop`` =

    [<Fact(Skip="disabled after changes to range syntax processing")>]
    let ``Equals instead of in``() =
        FSharp """
module X
for i = 0 .. 100 do
    ()
        """
        |> parse
        |> shouldFail
        |> withSingleDiagnostic (Error 3215, Line 3, Col 7, Line 3, Col 8,
                                 "Unexpected symbol '=' in expression. Did you intend to use 'for x in y .. z do' instead?")

    // https://github.com/dotnet/fsharp/issues/2799
    [<Fact>]
    let ``Missing do keeps the loop body`` () =
        FSharp """
module X
let x =
    query {
        for i in [| 1; 2; 3 |]
        where (i < 2)
        select i
    }
let f xs =
    for x in xs
    printfn "%d" x
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3123, Line 5, Col 9, Line 5, Col 12, "Missing 'do' in 'for' expression. Expected 'for <pat> in <expr> do <expr>'.")
            (Error 3123, Line 10, Col 5, Line 10, Col 8, "Missing 'do' in 'for' expression. Expected 'for <pat> in <expr> do <expr>'.")
        ]

    [<Fact>]
    let ``Arrow on the next line is the loop body`` () =
        FSharp """
module X
let xs = [ 1; 2 ]
let l =
    [ for x in xs
      -> x ]
let a =
    [| for x in xs
       -> x |]
let s =
    seq {
        for x in xs
        -> x
    }
let i =
    [ for x in xs
        -> x ]
        """
        |> typecheck
        |> shouldSucceed
