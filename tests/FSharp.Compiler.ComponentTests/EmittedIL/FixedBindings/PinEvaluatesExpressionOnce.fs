module FixedExpressions
open Microsoft.FSharp.NativeInterop

type Holder() =
    let mutable value = 42
    member _.GetPinnableReference () : byref<int> = &value

let mutable evaluations = 0

let evaluate x =
    evaluations <- evaluations + 1
    x

let pinString () =
    use ptr = fixed (evaluate "abc")
    NativePtr.read ptr

let pinObject () =
    use ptr = fixed (evaluate (Holder()))
    NativePtr.read ptr

let check name pinned =
    if not pinned || evaluations <> 1 then
        failwith $"Test failed - {name}: pinned the right value: {pinned}, evaluations: {evaluations}"
    evaluations <- 0

[<EntryPoint>]
let main _ =
    check "object" (pinObject () = 42)
    check "string" (pinString () = 'a')
    0
