// Parity: The pinned foundational policy is supplied as an AdditionalFile rather than an analyzer-embedded resource.
module PureCases

let arithmetic x = x + 1
let constant () = 42
let localMutable () =
    let mutable value = 0
    value <- value + 1
    value
let localRef () =
    let value = ref 0
    value := !value + 1
    !value
let mutable globalValue = 0
let writesGlobal () = globalValue <- globalValue + 1
let callsImpure () = writesGlobal ()
let externalUnknown () = System.Console.WriteLine "effect"
let transitiveUnknown () = externalUnknown ()
let rec recursive n = if n = 0 then 0 else recursive (n - 1)
let higherOrder (xs: int list) = List.map (fun (x: int) -> System.Console.WriteLine x; x) xs
let quoted () = <@ System.Console.WriteLine "quoted" @>
