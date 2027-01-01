module WOOF_VALUETASK_AWAITCases
open System.Threading.Tasks

module ``negative direct-await`` =


    let getValueTask () : ValueTask<int> = ValueTask<int> (42)

    let ok () =
        task {
            let! result1 = getValueTask ()
            let! result2 = getValueTask ()
            return result1 + result2
        }

module ``negative loop-safe-await`` =



    let getValueTask () : ValueTask<int> = ValueTask<int> (42)

    // This is safe: ValueTask is created fresh on each iteration
    let safe () =
        task {
            for _ in 1..10 do
                let vt = getValueTask ()
                let! result = vt
                printfn "Result: %d" result
        }

module ``negative separate-valuetasks`` =



    let getValueTask () : ValueTask<int> = ValueTask<int> (42)

    let ok () =
        task {
            let vt1 = getValueTask ()
            let vt2 = getValueTask ()
            let! result1 = vt1
            let! result2 = vt2
            return result1 + result2
        }

module ``negative single-await`` =



    let getValueTask () : ValueTask<int> = ValueTask<int> (42)

    let ok () =
        task {
            let vt = getValueTask ()
            let! result = vt
            return result
        }

module ``negative task-not-valuetask`` =



    let getTask () : Task<int> = Task.FromResult (42)

    let ok () =
        task {
            let t = getTask ()
            let! result1 = t
            let! result2 = t
            return result1 + result2
        }

module ``positive loop-await`` =



    let getValueTask () : ValueTask<int> = ValueTask<int> (42)

    let problematic () =
        task {
            let vt = getValueTask ()

            for i in 1..3 do
                let! result = vt
                printfn "Result: %d" result
        }

module ``positive mixed-let-do`` =



    let getValueTask () : ValueTask = ValueTask ()

    let problematic () =
        task {
            let vt = getValueTask ()
            let! _ = vt
            do! vt
        }

module ``positive nested-module`` =



    module Outer =
        module Inner =
            module DeepNested =
                let getValueTask () : ValueTask<int> = ValueTask<int> (42)

                let problematic () =
                    task {
                        let vt = getValueTask ()
                        let! result1 = vt
                        let! result2 = vt
                        return result1 + result2
                    }

module ``positive parameter-await`` =



    let awaitParameter (vt : ValueTask<int>) =
        task {
            let! x = vt
            let! y = vt
            return x + y
        }

module ``positive sequential-double-await`` =



    let getValueTask () : ValueTask<int> = ValueTask<int> (42)

    let problematic () =
        task {
            let vt = getValueTask ()
            let! result1 = vt
            let! result2 = vt
            return result1 + result2
        }

module ``positive triple-await`` =



    let getValueTask () : ValueTask<string> = ValueTask<string> ("hello")

    let problematic () =
        task {
            let vt = getValueTask ()
            let! result1 = vt
            let! result2 = vt
            let! result3 = vt
            return result1 + result2 + result3
        }
