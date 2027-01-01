module FANTOMAS_SNOBMATCH_001Cases

module ``a match on true and false is reported`` =

    let f (x: bool) : int =
        match x with
        | true -> 1
        | false -> 0

module ``a match on false and true is reported`` =

    let f (x: bool) : int =
        match x with
        | false -> 0
        | true -> 1

module ``a match on true and a wildcard is reported`` =

    let f (x: bool) : int =
        match x with
        | true -> 1
        | _ -> 0

module ``a match on a call returning a boolean is reported`` =

    let f (xs: int list) : int =
        match List.isEmpty xs with
        | true -> 0
        | false -> List.head xs

module ``a match on a union is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some value -> value
        | None -> 0

module ``a match on an integer constant and a binder is not reported`` =

    let f (text: string) : string =
        match text.IndexOf('=') with
        | -1 -> text
        | at -> text.Substring(0, at)

module ``a guarded arm is not reported`` =

    let f (x: bool) (y: bool) : int =
        match x with
        | true when y -> 1
        | _ -> 0

module ``a match bang is not reported`` =

    let f (x: Async<bool>) : Async<int> =
        async {
            match! x with
            | true -> return 1
            | false -> return 0
        }

module ``a function is not reported`` =

    let f: bool -> int =
        function
        | true -> 1
        | false -> 0

module ``a conditional directive inside the match is not reported`` =

    let f (x: bool) : int =
        match x with
        | true ->
    #if DEBUG
            1
    #else
            2
    #endif
        | false -> 0
