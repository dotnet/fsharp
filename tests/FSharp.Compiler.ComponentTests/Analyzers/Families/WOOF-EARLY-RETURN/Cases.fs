module WOOF_EARLY_RETURNCases
open System.IO
open System.Threading.Tasks
module ``negative if-then-else-return`` =
    let f x =
        async { if x then return 1 else return 2 }

module ``negative match-all-cases-return`` =

    let f x =
        async {
            match x with
            | Some v -> return v
            | None -> return 0
        }

module ``negative terminal-return`` =

    let f () =
        async {
            printfn "work"
            return ()
        }

module ``negative use-binding-terminal-return`` =



    // Terminal return after use binding should NOT be flagged
    // The disposal happens as part of normal cleanup when exiting the computation
    let f (stream : Stream) =
        async {
            use reader = new StreamReader (stream)
            let! content = reader.ReadToEndAsync () |> Async.AwaitTask
            return content
        }

    // Multiple use bindings with terminal return
    let g (stream1 : Stream) (stream2 : Stream) =
        task {
            use reader1 = new StreamReader (stream1)
            use reader2 = new StreamReader (stream2)
            let! content1 = reader1.ReadToEndAsync ()
            let! content2 = reader2.ReadToEndAsync ()
            return content1 + content2
        }

    // use binding in nested scope with terminal return
    let h (stream : Stream) =
        async {
            do! Async.Sleep 100

            use reader = new StreamReader (stream)
            return! reader.ReadToEndAsync () |> Async.AwaitTask
        }

module ``positive early-return-before-use`` =



    let f (stream : Stream) =
        async {
            if stream.CanRead then
                return ()

            use reader = new StreamReader (stream)
            let! _ = reader.ReadToEndAsync () |> Async.AwaitTask
            return ()
        }

module ``positive for-loop-return`` =



    let f items =
        task {
            for item in items do
                return ()
        }

module ``positive if-then-return-without-else`` =

    let f () =
        async {
            if true then
                return ()

            printfn "still runs"
        }

module ``positive match-partial-return`` =

    let f x =
        async {
            match x with
            | Some v -> return v
            | None -> ()

            printfn "more work"
        }

module ``positive nested-ce`` =



    let condition = true

    let f () =
        async {
            let inner =
                task {
                    if condition then
                        return ()

                    printfn "inner continues"
                }

            do! Async.AwaitTask inner
            return ()
        }

module ``positive nested-loop-return`` =



    let f items =
        task {
            for item in items do
                if item > 10 then
                    return ()

            printfn "done"
        }

module ``positive return-bang`` =

    let f () =
        async {
            if true then
                return! async { return () }

            printfn "more"
        }

module ``positive try-with-return`` =

    let f () =
        async {
            try
                return ()
            with _ ->
                return ()

            printfn "cleanup"
        }

module ``positive while-loop-return`` =



    let mutable cond = true

    let f () =
        task {
            while cond do
                return ()
        }
