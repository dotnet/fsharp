module FANTOMAS_KEEPINDENT_001Cases

module ``a last arm holding a block is reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some y ->
            let a: int = y
            a + 1

module ``a last arm already keeping the indentation is not reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some y ->

        let a: int = y
        a + 1

module ``a last arm holding a nested match is reported`` =

    let f (x: int option) (y: int option) : int =
        match x with
        | Some a -> a
        | None ->
            match y with
            | None -> 0
            | Some b -> b

module ``a match with a second block arm is not reported`` =

    let f (x: int option) : int =
        match x with
        | None ->
            let b: int = 1
            b + 1
        | Some y ->
            let a: int = y
            a + 1

module ``a single arm destructuring is reported`` =

    type Wrapper = Wrapper of int

    let f (x: Wrapper) : int =
        match x with
        | Wrapper y ->
            let a: int = y
            a + 1

module ``a last arm holding a list is reported`` =

    let f (xs: string list) : string list =
        match xs with
        | [] -> []
        | files ->
            [
                for file in files do
                    let path: string = file
                    path

                "trailing line"
            ]

module ``a body piping a record into a name is reported`` =

    type T = { A: int; B: int }

    let f (x: bool) : T option =
        if x then
            None
        else
            {
                A = 1
                B = 2
            }
            |> Some

module ``a body piping an application into a name is not reported`` =

    let f (x: bool) (g: int -> int -> int) : int option =
        let y: bool = not x

        if y then
            None
        else
            g
                1
                2
            |> Some

module ``a last arm holding a single expression is not reported`` =

    let f (x: int option) : string =
        let y: int option = x

        match y with
        | None -> ""
        | Some y ->
            y
            |> string
            |> String.replicate 2

module ``an else branch holding a single expression is reported when the if is all of the binding`` =

    let f (x: bool) : string =
        if x then
            ""
        else
            "a"
            |> string
            |> String.replicate 2

module ``a last arm holding a single expression is reported when the match is all of the binding`` =

    let f (x: int option) : string =
        match x with
        | None -> ""
        | Some y ->
            y
            |> string
            |> String.replicate 2

module ``a single expression is reported when the if is all of a binding without a return type`` =

    let f (x: bool) =
        if x then
            ""
        else
            "a"
            |> string
            |> String.replicate 2

module ``a single expression is reported when the if is all of a local binding`` =

    let f (x: bool) : int =
        let s: string =
            if x then
                ""
            else
                "a"
                |> string
                |> String.replicate 2

        s.Length

module ``a single expression is reported when the if is all of a member`` =

    type T() =
        member _.F(x: bool) : string =
            if x then
                ""
            else
                "a"
                |> string
                |> String.replicate 2

module ``a single expression in a lambda is not reported`` =

    let f (xs: bool list) : string list =
        xs
        |> List.map (fun x ->
            if x then
                ""
            else
                "a"
                |> string
                |> String.replicate 2
        )

module ``a one line last arm is not reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some y -> y + 1

module ``a block in an arm that is not the last one is not reported`` =

    let f (x: int option) : int =
        match x with
        | Some y ->
            let a: int = y
            a + 1
        | None -> 0

module ``code following the match in the same block is not reported`` =

    let f (x: int option) : unit =
        match x with
        | None -> ()
        | Some y ->
            let a: int = y
            printfn "%i" a

        printfn "done"

module ``code following the match is not reported when a statement comes first`` =

    let f (x: int option) : unit =
        printfn "start"

        match x with
        | None -> ()
        | Some y ->
            let a: int = y
            printfn "%i" a

        printfn "done"

module ``an operator under the match is not reported`` =

    let f (x: int option) : string =
        match x with
        | None -> "none"
        | Some y ->
            let a: int = y
            string a
        |> sprintf "%s!"

module ``a comment under the match is not reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some y ->
            let a: int = y
            a + 1

        // this would end up inside the arm

module ``a closing bracket on the last line of the match is still reported`` =

    let f (xs: int option list) : int list =
        xs
        |> List.map (fun x ->
            match x with
            | None -> 0
            | Some y ->
                let a: int = y
                a + 1)

module ``code following the match further left is still reported`` =

    let f (x: int option) : int =
        let r: int =
            match x with
            | None -> 0
            | Some y ->
                let a: int = y
                a + 1

        r + 1

module ``a guarded last arm is not reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some y when y > 0 ->
            let a: int = y
            a + 1

module ``a conditional directive inside the match is not reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some y ->
    #if DEBUG
            let a: int = y
    #else
            let a: int = 0
    #endif
            a + 1

module ``an else branch holding a block is reported`` =

    let f (x: bool) : int =
        if x then
            0
        else
            let a: int = 1
            a + 1

module ``an else branch already keeping the indentation is not reported`` =

    let f (x: bool) : int =
        if x then
            0
        else

        let a: int = 1
        a + 1

module ``the final else of an elif chain is reported`` =

    let f (x: int) : string =
        if x = 1 then
            "one"
        elif x = 2 then
            "two"
        else
            let label: string = string x
            label + "!"

module ``an else branch beside a multiline then branch is not reported`` =

    let f (x: bool) : int =
        if x then
            let b: int = 1
            b + 1
        else
            let a: int = 2
            a + 1

module ``an elif chain with a multiline branch is not reported`` =

    let f (x: int) : int =
        if x = 1 then
            1
        elif x = 2 then
            let b: int = 2
            b
        else
            let a: int = 3
            a + 1

module ``an if without an else is not reported`` =

    let f (x: bool) : unit =
        if x then
            let a: int = 1
            printfn "%i" a

module ``an else branch holding a single expression is not reported`` =

    let f (x: bool) : string =
        let y: bool = x

        if y then
            ""
        else
            "a"
            |> string
            |> String.replicate 2

module ``code following the if in the same block is not reported`` =

    let f (x: bool) : unit =
        if x then
            ()
        else
            let a: int = 1
            printfn "%i" a

        printfn "done"

module ``a conditional directive inside the if is not reported`` =

    let f (x: bool) : int =
        if x then
            0
        else
    #if DEBUG
            let a: int = 1
    #else
            let a: int = 2
    #endif
            a + 1

module ``an else branch reported once, not once per elif`` =

    let f (x: int) : int =
        if x = 1 then
            1
        elif x = 2 then
            2
        elif x = 3 then
            3
        else
            let a: int = 4
            a + 1

module ``the last arm of a function keyword is reported`` =

    let f: int option -> int =
        function
        | None -> 0
        | Some y ->
            let a: int = y
            a + 1

module ``the last arm of a match bang is reported`` =

    let f (x: Async<int option>) : Async<int> =
        async {
            match! x with
            | None -> return 0
            | Some y ->
                let a: int = y
                return a + 1
        }
