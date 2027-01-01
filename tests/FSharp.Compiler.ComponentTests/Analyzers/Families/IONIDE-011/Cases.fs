module IONIDE_011Cases

module ``a = null`` =

    let a = "3"
    do (a = null)

module ``null = a`` =

    let a = "3"
    do (null = a)

module ``equals fix with parens`` =

    let a () = "3"
    a () = null
    |> ignore

module ``equals fix without parens`` =

    "meh" = null
    |> ignore

module ``a <> null`` =

    let a = "3"
    do (a <> null)

module ``null <> a`` =

    let a = "3"
    do (null <> a)

module ``inequals fix with parens`` =

    let a () = "3"
    a () <> null
    |> ignore

module ``inequals fix without parens`` =

    "meh" <> null
    |> ignore

module ``named ctor parameter does not trigger`` =

    type X(y:obj) = class end

    let x = X(y = null)
