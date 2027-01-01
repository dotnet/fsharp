module FANTOMAS_ARMORDER_001Cases

module ``a long arm before a one line arm is reported`` =

    let f (x: int option) : int =
        match x with
        | Some y ->
            let a: int = y
            a + 1
        | None -> 0

module ``the shorter arm coming first is not reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some y ->
            let a: int = y
            a + 1

module ``two one line arms are not reported`` =

    let f (x: int option) : int =
        match x with
        | Some y -> y
        | None -> 0

module ``a cons arm before an empty list arm is reported`` =

    let rec f (acc: int list) : int list -> int list =
        function
        | hd :: tl ->
            let a: int = hd
            f (a :: acc) tl
        | [] -> acc

module ``an empty list arm coming first is not reported`` =

    let rec f (acc: int list) : int list -> int list =
        function
        | [] -> acc
        | hd :: tl ->
            let a: int = hd
            f (a :: acc) tl

module ``a cons arm before a single element list arm is not reported`` =

    let f (xs: int list) : int =
        match xs with
        | hd :: _ ->
            let a: int = hd
            a + 1
        | [ x ] -> x

module ``a wildcard arm is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some y ->
            let a: int = y
            a + 1
        | _ -> 0

module ``a bare binder in the second arm is not reported`` =

    let f (x: int) : int =
        match x with
        | 1 ->
            let a: int = x
            a + 1
        | other -> other

module ``a guarded arm is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some y when y > 0 ->
            let a: int = y
            a + 1
        | None -> 0

module ``a guard on the second arm is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some y ->
            let a: int = y
            a + 1
        | None when true -> 0

module ``the same case in both arms is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some 1 ->
            let a: int = 1
            a + 1
        | Some y -> y

module ``more than two arms is not reported`` =

    type Choice3 =
        | A
        | B
        | C

    let f (x: Choice3) : int =
        match x with
        | A ->
            let a: int = 1
            a + 1
        | B -> 2
        | C -> 3

module ``a comment between the arms is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some y ->
            let a: int = y
            a + 1
        // the empty case
        | None -> 0

module ``a comment inside the long arm is still reported`` =

    let f (x: int option) : int =
        match x with
        | Some y ->
            // this travels with its arm
            let a: int = y
            a + 1
        | None -> 0

module ``a conditional directive inside the match is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some y ->
    #if DEBUG
            let a: int = y
    #else
            let a: int = 0
    #endif
            a + 1
        | None -> 0

module ``a qualified case name is compared on its final identifier`` =

    let f (x: int option) : int =
        match x with
        | Option.Some y ->
            let a: int = y
            a + 1
        | Option.None -> 0

module ``a function keyword is reported`` =

    let f: int option -> int =
        function
        | Some y ->
            let a: int = y
            a + 1
        | None -> 0

module ``a try with is not reported`` =

    open System

    let f (g: unit -> int) : int =
        try
            g ()
        with
        | :? InvalidOperationException ->
            let a: int = 1
            a + 1
        | :? NotSupportedException -> 0
