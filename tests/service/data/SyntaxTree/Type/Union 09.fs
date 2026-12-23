module M

type U =
| A
| B
[1] |> ignore

type V =
    | C
    | [<Obsolete>] D

match 1 with
| _ -> ()
