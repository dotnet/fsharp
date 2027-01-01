// Parity: Project-name heuristics use the output assembly name because ProjectContext does not expose ProjectFileName.
module FL0090_ExeCases

open System

module ``Async_RunSynchronously may be used in code module that has function with entry point`` =

    let foo () =
        async {
            return ()
        }
        |> Async.RunSynchronously

    [<EntryPoint>]
    let main (_: string array) =
        0
