module Exceptions

open Microsoft.FSharp.Reflection
open Formatting

exception NoFields
exception OneField of code: int
exception TwoFields of code: int * reason: string
exception ThreeFields of int * string * bool
exception MessageField of Message: string
exception MessageOverride of int with
    override _.Message = "custom"
// Field names a trimmer cannot parse as a member signature must not produce trim warnings.
exception OddNames of ``a.b``: int * x': string
// Only constructed through the generated parameterless constructor.
exception DefaultCtorOnly of int

let message (e: exn) = e.Message

let runChecks () =
    check "NoFields" (message NoFields)
    check "OneField 4" (message (OneField 4))
    check "TwoFields (4, \"disk\")" (message (TwoFields(4, "disk")))
    check "m" (message (MessageField "m"))
    check "custom" (message (MessageOverride 1))
    check "OddNames" ((message (OddNames(1, "x"))).Split(' ').[0])
    check "DefaultCtorOnly 0" (message (System.Activator.CreateInstance<DefaultCtorOnly>()))
    check "3" (string (FSharpValue.GetExceptionFields(ThreeFields(1, "a", true))).Length)
