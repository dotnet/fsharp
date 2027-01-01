module FANTOMAS_BRANCHORDER_001Cases

module ``a long then before a one line else is reported`` =

    let f (x: bool) : int =
        if x then
            let a: int = 1
            a + 1
        else
            0

module ``the shorter branch coming first is not reported`` =

    let f (x: bool) : int =
        if x then
            0
        else
            let a: int = 1
            a + 1

module ``two one line branches are not reported`` =

    let f (x: bool) : int = if x then 1 else 0

module ``two long branches are not reported`` =

    let f (x: bool) : int =
        if x then
            let a: int = 1
            a + 1
        else
            let b: int = 2
            b + 2

module ``an if without an else is not reported`` =

    let f (x: bool) : unit =
        if x then
            let a: int = 1
            printfn "%i" a

module ``an elif chain is not reported`` =

    let f (x: int) : int =
        if x = 1 then
            let a: int = 1
            a + 1
        elif x = 2 then
            2
        else
            3

module ``a condition joined by and is not reported`` =

    let f (x: bool) (y: bool) : int =
        if x && y then
            let a: int = 1
            a + 1
        else
            0

module ``a condition joined by or is not reported`` =

    let f (x: bool) (y: bool) : int =
        if x || y then
            let a: int = 1
            a + 1
        else
            0

module ``a comparison is reported`` =

    let f (x: int) : int =
        if x > 0 then
            let a: int = x
            a + 1
        else
            0

module ``an already negated condition is reported`` =

    let f (x: bool) : int =
        if not x then
            let a: int = 1
            a + 1
        else
            0

module ``a conditional directive inside the if is not reported`` =

    let f (x: bool) : int =
        if x then
    #if DEBUG
            let a: int = 1
    #else
            let a: int = 2
    #endif
            a + 1
        else
            0
