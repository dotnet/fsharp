module Program

open System
open Microsoft.FSharp.Quotations
open Microsoft.FSharp.Quotations.Patterns

let check (name: string) (expected: string) (f: unit -> string) =
    let actual =
        try
            f ()
        with ex ->
            ex.GetType().FullName

    if actual <> expected then
        Console.WriteLine $"FAILED {name}: expected '{expected}' but got '{actual}'"

type Holder() =
    member _.Capture([<ReflectedDefinition(true)>] expr: Expr<float>) =
        match expr with
        | WithValue(value, _, _) -> unbox<float> value
        | _ -> -1.0

let holder = Holder()

let typeSplice<'T> () = <@ typeof<'T> @>

[<EntryPoint>]
let main argv =
    // https://github.com/dotnet/fsharp/issues/20942: the quotation bytes are built while 'holder' is on the IL stack.
    check "quoted-average" "2" (fun () -> string (holder.Capture(List.average [ 1.0; 2.0; 3.0 ])))
    let addOne = fun (x: int) -> <@ x + 1 @>
    check "closure" "Call (None, op_Addition, [ValueWithName (0, x), Value (1)])" (fun () -> string (addOne argv.Length))
    check "type-splice" "Call (None, TypeOf, [])" (fun () -> string (typeSplice<int> ()))
    check "untyped" "Call (None, op_Addition, [Value (\"a\"), Value (\"b\")])" (fun () -> string <@@ "a" + "b" @@>)
    Console.WriteLine "Finished"
    0
