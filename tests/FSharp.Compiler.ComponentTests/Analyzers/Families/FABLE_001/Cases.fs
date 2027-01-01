namespace StdOutCases

open System

type Alias = Console

type CustomConsole() =
    member _.Write(_: string) = ()
    member _.WriteLine(_: string) = ()

module Calls =
    let direct () =
        Console.Write("one")
        Console.WriteLine("two")
        printf "three"
        printfn "%d" 4
        Printf.printf "five"
        Alias.WriteLine("alias")

    let groups () =
        let write: string -> unit = Console.Write
        let print: string -> unit = printfn "%s"
        write, print

    let stderr () =
        Console.Error.Write("error")
        Console.Error.WriteLine("error")
        eprintf "error"
        eprintfn "error"
        stderr.WriteLine("error")

    let other (value: CustomConsole) =
        value.Write("custom")
        value.WriteLine("custom")
        Console.Out.WriteLine("writer")
        Console.Out.WriteAsync("writer") |> ignore
        Console.Out.WriteLineAsync("writer") |> ignore
        sprintf "text" |> ignore
        nameof printfn |> ignore

    let suppressed () =
        #nowarn "FABLE_001"
        printfn "suppressed"
        #warnon "FABLE_001"

namespace System

type Console =
    static member WriteAsync(_: string) = Threading.Tasks.Task.CompletedTask
    static member WriteLineAsync(_: string) = Threading.Tasks.Task.CompletedTask

module AsyncNames =
    let calls () =
        Console.WriteAsync("async") |> ignore
        Console.WriteLineAsync("async") |> ignore
