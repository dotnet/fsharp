module GRA_DISPBEFOREASYNC_001Cases
open System
open System.IO

type DisposableThing () =
    interface IDisposable with
        member _.Dispose() = ()

module ``LetBeforeUseBeforeAsync`` =

    let asyncReturningFunc () =
        let x = 2 + 3
        // should warn
        use theThing = new DisposableThing()
        async {
            return "hi"
        }

module ``LetBeforeUseThenMatch`` =







    [<RequireQualifiedAccess>]
    module DisposableThing =
        let make () =
            new DisposableThing (), 5

    module Program =
        let pushFiles () =
            let blah, anInt = DisposableThing.make ()
            use blah = blah
            match anInt with
            | 3 -> failwith "it wasn't 5"
            | _ ->
                async {
                    return "hi"
                }

module ``MultipleUsesBeforeAsync`` =



    let asyncReturningFunc () =
        // should warn
        use t1 = new IO.FileStream("x", IO.FileMode.Open)
        // should warn
        use t2 = new IO.FileStream("x", IO.FileMode.Open)
        async {
            return "hi"
        }

module ``UseBeforeAsync`` =







    let asyncReturningFunc () =
        // should warn
        use t = new DisposableThing()
        async {
            return "hi"
        }

module ``UseBeforeAsyncInNestedFunc`` =



    let f () =
        
        let asyncReturningFunc () =
            // should warn
            use t1 = new IO.FileStream("x", IO.FileMode.Open)
            // should warn
            use t2 = new IO.FileStream("x", IO.FileMode.Open)
            async {
                // should not warn
                use t3 = new IO.FileStream("x", IO.FileMode.Open)
                return 23
        }

        asyncReturningFunc ()

module ``UseBeforeAsyncInNestedFunc2`` =



    let f (x: int) =
        
        let asyncReturningFunc () =
            // should warn
            use t1 = new IO.FileStream("x", IO.FileMode.Open)
            // should warn
            use t2 = new IO.FileStream("x", IO.FileMode.Open)
            async {
                // should not warn
                use t3 = new IO.FileStream("x", IO.FileMode.Open)
                return 23
        }

        42

module ``UseBeforeAsyncInNestedModule`` =







    module M2 =
        let asyncReturningFunc () =
            // should warn
            use t = new DisposableThing()
            async {
                return "hi"
            }

module ``UseBeforeIfThenElseAsync`` =



    let f1() =
        use disp = new IO.FileStream("", IO.FileMode.Append)
        if true then
            async {
                return ""
            }
        else 
            failwith ""

    let f2() =
        use disp = new IO.FileStream("", IO.FileMode.Append)
        if true then
            failwith ""
        else
            async {
                return ""
            }

module ``UseBeforeTask`` =







    let taskReturningFunc () =
        use t = new DisposableThing()
        task {
            return "hi"
        }

module ``UseBeforeTryTask`` =



    let f1() =
        use disp = new IO.FileStream("", IO.FileMode.Append)
        
        try
            task {
                return ""
            }
        with
        | _ -> failwith ""

    let f2() =
        use disp = new IO.FileStream("", IO.FileMode.Append)
        
        try
            task {
                return ""
            }
        finally
            ()

module ``UseInSequentialBeforeAsync`` =



    let asyncReturningFunc () =
        id 3; id 4
        use t = new IO.FileStream("", IO.FileMode.Append)
        async {
            return "hi"
        }

module ``negative CommentOnUseBeforeAsync`` =







    let asyncReturningFunc () =
        // Note: disposed before returned workflow runs
        use t = new DisposableThing()
        async {
            return "hi"
        }

module ``negative CommentOnUseBeforeTask`` =







    let taskReturningFunc () =
        // Note: disposed before returned workflow runs
        use t = new DisposableThing()
        task {
            return "hi"
        }

module ``negative NoUseBeforeAsync`` =

    let foo () =
        async {
            return "hi"
        }

module ``negative NoUseBeforeTask`` =

    let foo () =
        task {
            return "hi"
        }

module ``negative UseBeforeAsyncInNonAsyncReturningFunc`` =







    let top () =
        let asyncReturningFunc () =
            let f () =
                use t = new DisposableThing()

                async {
                    return "hi"
                }

                23
            
            async {
                return "hi"
            } 
        ()

module ``negative UseInDoBeforeAsync`` =




    let asyncReturningFunc () =
        do
            use t1 = new System.IO.FileStream("", IO.FileMode.Open)
            use t2 = new System.IO.FileStream("", IO.FileMode.Open)
            ()
        async {
            return "hi"
        }

module ``negative UseInLocalBindingBeforeAsync`` =




    let asyncReturningFunc () =
        let localFunc () =
            // should not warn
            use t = new System.IO.FileStream("", IO.FileMode.Open)
            t |> ignore
            ()
        localFunc ()
        async {
            return "hi"
        }

module ``negative UseInsideAsync`` =







    let asyncReturningFunc () =
        async {
            use t = new DisposableThing()
            return "hi"
        }

module ``negative UseInsideTask`` =







    let taskReturningFunc () =
        task {
            use t = new DisposableThing()
            return "hi"
        }
