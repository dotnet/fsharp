module IgnoreCases

open System
module O = Microsoft.FSharp.Core.Operators
type Transform = int -> int
let partial = (+) 1
let callable: Transform = id

let direct (text: string) =
    ignore (fun value -> value)
    ignore partial
    ignore callable
    O.ignore (fun value -> value)
    Microsoft.FSharp.Core.Operators.ignore callable
    ignore<int -> int> id
    ignore<int -> int -> int> (+)
    ignore (id: int -> int)
    callable |> ignore
    partial |> O.ignore
    ignore text.ToUpperInvariant
    ignore (if text = "" then id else partial)
    ignore (id |> fun value -> value)
    ignore (box callable)
    ignore<obj> callable
    ignore (Some callable)
    ignore (ValueSome callable)
    ignore [ callable ]
    ignore (callable, 1)
    ignore (Func<int, int>(callable))
    ignore (Action(fun () -> ()))
    ignore ()
    ignore 1
    ignore "text"
    ignore (nameof callable)

let bare: (int -> int) -> unit = ignore
let unconstrained = ignore
let alias: (int -> int) -> unit = ignore
let useAlias () = alias callable
let known (value: Transform) = ignore value
let generic<'T> (value: 'T) = ignore value
let name = nameof ignore

module Shadow =
    let ignore _ = ()
    let control () = ignore (fun value -> value)

let suppressed () =
    #nowarn "IONIDE-003"
    ignore (fun value -> value)
    #warnon "IONIDE-003"
