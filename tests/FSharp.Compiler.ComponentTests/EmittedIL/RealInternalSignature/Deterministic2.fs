// Bug-report repro (.opencode\realsig-deterministic2): originally f1.fs .. f80.fs,
// independent files each holding this shape. Built with --realsig+ --optimize+
// --deterministic the IL differed on each of 4 builds, with 15-39 ILVerify errors
// per build (main: identical and clean). Hypothesis: thread safety.
module F1
type C1<'T, 'U>(x: 'T, u: 'U) =
    member private _.X = x
    member this.M() =
        let pair (k: int) = (k, this.X, u)
        let rec loop n acc = if n = 0 then acc else loop (n - 1) (pair n :: acc)
        [1;2] |> List.map pair |> List.length |> fun l -> l + List.length (loop 3 [])
