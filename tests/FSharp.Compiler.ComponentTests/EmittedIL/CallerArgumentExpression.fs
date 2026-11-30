// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL

open Xunit
open FSharp.Test.Compiler
open FSharp.Test

module CallerArgumentExpression =

    [<FactForNETCOREAPP>]
    let ``CallerArgumentExpression passes the argument text as a string constant`` () =
        FSharp """
module Sample
open System.Runtime.CompilerServices

type C() =
    member _.M(x: int, [<CallerArgumentExpression("x")>] ?expr: string) = defaultArg expr ""

let callCae (c: C) = c.M(1 + 2)
"""
        |> withLangVersionPreview
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyIL [ """
  .method public static string  callCae(class Sample/C c) cil managed
  {
    // Code size
    .maxstack  8
    IL_0000:  ldstr      "1 + 2"
    IL_0005:  call       class [FSharp.Core]Microsoft.FSharp.Core.FSharpOption`1<!0> class [FSharp.Core]Microsoft.FSharp.Core.FSharpOption`1<string>::Some(!0)
    IL_000a:  ldstr      ""
    IL_000f:  tail.
    IL_0011:  call       !!0 [FSharp.Core]Microsoft.FSharp.Core.Operators::DefaultArg<string>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpOption`1<!!0>,
                                                                                              !!0)
    IL_0016:  ret
  }
""" ]

    [<FactForNETCOREAPP>]
    let ``assert call site passes expression text to Debug.Assert(bool, string)`` () =
        FSharp """
module Sample
let checkAssert () = assert (1 = 2)
"""
        |> withLangVersionPreview
        |> withOptions [ "--define:DEBUG" ]
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyIL [ """
  .method public static void  checkAssert() cil managed
  {
    // Code size
    .maxstack  8
    IL_0000:  ldc.i4.0
    IL_0001:  ldstr      "(1 = 2)"
    IL_0006:  call       void [runtime]System.Diagnostics.Debug::Assert(bool,
                                                                               string)
    IL_000b:  ret
  }
""" ]

    [<FactForNETCOREAPP>]
    let ``Partial application falls back to the default value instead of the argument text`` () =
        FSharp """
module Sample
open System.Runtime.CompilerServices
open System.Runtime.InteropServices

type A() =
    static member B(x: int, [<CallerArgumentExpression("x"); Optional; DefaultParameterValue("no value")>] expr: string) = expr

let direct () = A.B(1 + 2)
let partial () = (A.B) (1 + 2)
"""
        |> withLangVersionPreview
        |> withOptions [ "--nowarn:3929" ]
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyIL [ """
  .method public static string  direct() cil managed
  {
    // Code size
    .maxstack  8
    IL_0000:  ldstr      "1 + 2"
    IL_0005:  ret
  }

  .method public static string  partial() cil managed
  {
    // Code size
    .maxstack  8
    IL_0000:  ldstr      "no value"
    IL_0005:  ret
  }
""" ]
