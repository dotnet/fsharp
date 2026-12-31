module Program

open System
open Microsoft.FSharp.Reflection

// Check a rendering against an expected string literal; a mismatch prints a "FAILED" line.
let check (actual: string, expected: string) =
    if actual <> expected then
        Console.WriteLine $"FAILED: expected '{expected}' but got '{actual}'"

let runChecks () =
    let x = 42
    let name = "world"
    let pi = 3.14159
    let initial = 'F'
    check ($"answer = {x}", "answer = 42")
    check ($"hello {name}", "hello world")
    check ($"pi ~ {pi:F2}", "pi ~ 3.14")
    check ($"padded:{x,6}", "padded:    42")
    check ($"greeting %s{name}", "greeting world")
    // Bare '%d'/'%i'/'%c'/'%M' specifiers lower to the same reflection-free path as a plain hole.
    check ($"answer = %d{x}", "answer = 42")
    check ($"initial = %c{initial}", "initial = F")

    // Captured printf compatibility is tested separately: its Core analysis warnings are not reflection-free.

// Each check uses its own tuple type, so no other code keeps that type's metadata alive.
// The %A and MakeTuple checks live in PrintfInterpolation: they reach FSharp.Core code with trim warnings.
let runTupleReflectionChecks () =
    let show (values: obj array) = values |> Array.map string |> String.concat ","
    let attempt expected f = check ((try f () with e -> e.GetType().Name), expected)
    attempt "1,2" (fun () -> show (FSharpValue.GetTupleFields(box (1s, 2y))))
    attempt "1,2" (fun () -> show (FSharpValue.GetTupleFields(box (struct (1us, 2uy)))))
    attempt "1" (fun () -> string (FSharpValue.GetTupleField(box (1L, 'x', "last"), 0)))
    attempt "last" (fun () -> string (FSharpValue.GetTupleField(box (1L, 'x', "last"), 2)))
    attempt "1,2,3,4,5,6,7,8" (fun () ->
        let read = FSharpValue.PreComputeTupleReader(typeof<uint32 * uint32 * uint32 * uint32 * uint32 * uint32 * uint32 * uint32>)
        show (read (box (1u, 2u, 3u, 4u, 5u, 6u, 7u, 8u))))
    attempt "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15" (fun () ->
        let read = FSharpValue.PreComputeTupleReader(typeof<struct (uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64 * uint64)>)
        show (read (box (struct (1UL, 2UL, 3UL, 4UL, 5UL, 6UL, 7UL, 8UL, 9UL, 10UL, 11UL, 12UL, 13UL, 14UL, 15UL)))))
    attempt "InvalidCastException" (fun () ->
        let read = FSharpValue.PreComputeTupleReader(typeof<char * int16>)
        show (read (box ('c', "a"))))

[<EntryPoint>]
let main argv =
    runChecks ()
    runTupleReflectionChecks ()
    Array2DProgram.run argv
    // Success sentinel; a failed check above printed a "FAILED" line first, so the output won't be just this.
    Console.WriteLine "Finished"
    0
