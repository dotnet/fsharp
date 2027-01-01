// Parity: Project-name heuristics use the output assembly name because ProjectContext does not expose ProjectFileName.
module FL0090_TestNameCases

open System

module ``Async_RunSynchronously should not be used in library code`` =

    async {
        return ()
    }
    |> Async.RunSynchronously
