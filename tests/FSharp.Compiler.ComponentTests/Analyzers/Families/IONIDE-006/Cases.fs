module OptionCases

module O = Option
module V = ValueOption

let direct (option: int option) (valueOption: int voption) =
    Option.get option |> ignore
    ValueOption.get valueOption |> ignore
    option.Value |> ignore
    valueOption.Value |> ignore
    let _ = O.get option, V.get valueOption

    Option.get<int> option |> ignore
    ValueOption.get<int> valueOption |> ignore
    (Option.get: int option -> int) option |> ignore
    (Some 1).Value, (ValueSome 2).Value

let groups () =
    let get: int option -> int = Option.get
    let valueGet: int voption -> int = ValueOption.get
    get, valueGet

let pipelines (option: int option) (valueOption: int voption) =
    option |> Option.get |> ignore
    valueOption |> ValueOption.get |> ignore
    [ option ] |> List.map Option.get

let names (option: int option) (valueOption: int voption) =
    nameof Option.get, nameof ValueOption.get, nameof option.Value, nameof valueOption.Value

let safe option =
    match option with
    | Some value -> value
    | None -> 0

type Custom() =
    member _.Value = 3
    static member get(value: int) = value

let unrelated (value: Custom) = Custom.get value.Value

module Shadow =
    module Option =
        let get value = value
    let control () = Option.get 4

let suppressed option =
    #nowarn "IONIDE-006"
    Option.get option
    #warnon "IONIDE-006"

let higherOrder (value: (int -> int) option) = Option.get value 1

let twoArguments (value: (int -> int -> int) option) = Option.get value (1) 2

let annotated (value: (int -> int) option) = Option.get value (1: int)
