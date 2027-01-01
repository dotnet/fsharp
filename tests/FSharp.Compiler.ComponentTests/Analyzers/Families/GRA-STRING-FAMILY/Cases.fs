module StringCases

open System
open System.Globalization
type Text = string

let direct (value: string) (needle: string) =
    value.EndsWith needle |> ignore
    value.StartsWith needle |> ignore
    value.IndexOf needle |> ignore
    value.IndexOf(needle, 1) |> ignore
    value.IndexOf(needle, 1, 2) |> ignore
    value.LastIndexOf needle |> ignore
    value.LastIndexOf(needle, 1) |> ignore
    value.LastIndexOf(needle, 1, 2) |> ignore

let groups (value: string) =
    let ends: string -> bool = value.EndsWith
    let starts: string -> bool = value.StartsWith
    let index: string -> int = value.IndexOf
    let last: string -> int = value.LastIndexOf
    let indexStart: string * int -> int = value.IndexOf
    let indexRange: string * int * int -> int = value.IndexOf
    let lastStart: string * int -> int = value.LastIndexOf
    let lastRange: string * int * int -> int = value.LastIndexOf
    ends, starts, index, last, indexStart, indexRange, lastStart, lastRange

let pipes (value: string) (needle: string) =
    needle |> value.EndsWith |> ignore
    needle |> value.StartsWith |> ignore
    needle |> value.IndexOf |> ignore
    needle |> value.LastIndexOf |> ignore

let controls (value: string) =
    value.EndsWith 'x' |> ignore
    value.StartsWith 'x' |> ignore
    value.EndsWith("x", StringComparison.Ordinal) |> ignore
    value.StartsWith("x", false, CultureInfo.InvariantCulture) |> ignore
    value.IndexOf('x', 1, 2) |> ignore
    value.LastIndexOf('x', 1, 2) |> ignore
    value.IndexOf("x", StringComparison.Ordinal) |> ignore
    value.IndexOf("x", 1, StringComparison.Ordinal) |> ignore
    value.IndexOf("x", 1, 2, StringComparison.Ordinal) |> ignore
    value.LastIndexOf("x", StringComparison.Ordinal) |> ignore
    value.LastIndexOf("x", 1, StringComparison.Ordinal) |> ignore
    value.LastIndexOf("x", 1, 2, StringComparison.Ordinal) |> ignore
    let charGroup: char -> bool = value.EndsWith
    let compareGroup: string * StringComparison -> int = value.IndexOf
    charGroup, compareGroup, nameof (value.EndsWith: string -> bool)

let aliases (value: Text) =
    value.StartsWith(null: string) |> ignore
    value.EndsWith(unbox<string> (box "x")) |> ignore

type Lookalike() =
    member _.EndsWith(_: string) = true
    member _.StartsWith(_: string) = true
    member _.IndexOf(_: string) = 1
    member _.LastIndexOf(_: string) = 1

let shadows (value: Lookalike) =
    value.EndsWith "x", value.StartsWith "x", value.IndexOf "x", value.LastIndexOf "x"

let suppressed (value: string) =
    #nowarn "GRA-STRING-001" "GRA-STRING-002" "GRA-STRING-003" "GRA-STRING-004"
    value.EndsWith "x", value.StartsWith "x", value.IndexOf "x", value.LastIndexOf "x"
    #warnon "GRA-STRING-001" "GRA-STRING-002" "GRA-STRING-003" "GRA-STRING-004"

let legacy value = Object.ReferenceEquals(value, value)
