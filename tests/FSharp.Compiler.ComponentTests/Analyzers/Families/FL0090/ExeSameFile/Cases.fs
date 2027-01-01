// Parity: Project-name heuristics use the output assembly name because ProjectContext does not expose ProjectFileName.
module FL0090_ExeSameFileCases

open System

module ``Async_RunSynchronously may be used in code that declares entry point`` =

    [<EntryPoint>]
    let main (_: string array) =
        async {
            return ()
        }
        |> Async.RunSynchronously
        0
