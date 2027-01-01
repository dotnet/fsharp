module Program

open Microsoft.FSharp.Reflection

[<Struct>]
type TupleItemA = { A: int }

[<Struct>]
type TupleItemB = { B: string }

// Tuple types used nowhere else, so nothing else keeps their metadata alive.
let runTupleChecks () =
    Formatting.check "(1y, \"two\")" (sprintf "%A" (1y, "two"))
    let a, b =
        FSharpValue.MakeTuple([| box { A = 1 }; box { B = "b" } |], typeof<TupleItemA * TupleItemB>)
        |> unbox<TupleItemA * TupleItemB>
    Formatting.check "1,b" $"{a.A},{b.B}"

[<EntryPoint>]
let main _ =
    Formatting.runChecks ()
    runTupleChecks ()
    let now = System.DateTime(2026, 10, 13, 1, 2, 3)
    let startAt = Formatting.timestamp now
    Formatting.check "01:02:03" startAt
    System.Console.WriteLine(startAt)
    0
