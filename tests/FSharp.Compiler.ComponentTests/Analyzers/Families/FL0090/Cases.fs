// Parity: Project-name heuristics use the output assembly name because ProjectContext does not expose ProjectFileName.
module FL0090Cases

open System

module ``Async_RunSynchronously should not be used in library code`` =

    async {
        return ()
    }
    |> Async.RunSynchronously

module ``Async_RunSynchronously may be used in methods with Obsolete attribute`` =

    type FooTest () =
        [<Obsolete>]
        member this.Foo() =
            async {
                return ()
            }
            |> Async.RunSynchronously
module ``Async_RunSynchronously may be used in functions with Obsolete attribute`` =

    [<Obsolete>]
    let Foo() =
        async {
            return ()
        }
        |> Async.RunSynchronously
