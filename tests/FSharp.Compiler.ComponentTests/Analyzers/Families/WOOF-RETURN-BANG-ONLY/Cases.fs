module WOOF_RETURN_BANG_ONLYCases
open System.Threading.Tasks

module ``negative ComplexComputations`` =


    // Has both let and return! - should NOT trigger
    let complexAsync (x : Async<int>) =
        async {
            let doubled = 2
            return! async { return doubled }
        }

    // Has try-with - should NOT trigger
    let withTryWith (x : Async<int>) =
        async {
            try
                return! x
            with ex ->
                return 0
        }

    // Has if-then-else - should NOT trigger
    let withConditional (condition : bool) (x : Async<int>) (y : Async<int>) =
        async { if condition then return! x else return! y }

    // Has for loop - should NOT trigger
    let withForLoop (items : int list) =
        task {
            for item in items do
                printfn "%d" item

            return! Task.FromResult (42)
        }

module ``negative NonComputationExpression`` =



    // Regular function - should NOT trigger
    let regularFunction (x : int) = x + 1

    // Direct async value - should NOT trigger
    let directAsync : Async<int> = async { return 42 }

    // Function returning the value directly - should NOT trigger
    let passthrough (x : Async<int>) = x

    // Lambda - should NOT trigger
    let lambda = fun (x : Task<int>) -> x

module ``negative SimpleReturn`` =

    // Define a simple option builder for testing
    type OptionBuilder () =
        member _.Return (x) = Some x
        member _.ReturnFrom (x : 'a option) = x
        member _.Bind (x : 'a option, f : 'a -> 'b option) = Option.bind f x
        member _.Zero () = None
        member _.Delay (f) = f ()

    let option = OptionBuilder ()

    // Uses return (not return!) - should NOT trigger
    let simpleReturn () = async { return 42 }

    // Option with return
    let optionReturn (x : int) = option { return x }

    // Task with computation
    let taskReturn () =
        task {
            let x = 1 + 1
            return x
        }

module ``negative WithBindings`` =

    // Has let! binding - should NOT trigger
    let withLetBang (x : Async<int>) =
        async {
            let! value = x
            return value
        }

    // Has multiple operations - should NOT trigger
    let withMultipleOps (x : Async<int>) (y : Async<int>) =
        async {
            let! a = x
            let! b = y
            return! async { return a + b }
        }

    // Has do! binding - should NOT trigger
    let withDoBang (x : Async<unit>) (y : Async<int>) =
        async {
            do! x
            return! y
        }

module ``negative WithMatch`` =

    type Choice =
        | A of int
        | B of int

    // Has pattern match with multiple branches - should NOT trigger
    // Pattern matching is control flow, even if all branches use return!
    // This matches the example from the review comment
    let withMatch (x : Choice) (f : int -> Async<int>) (g : int -> Async<int>) =
        async {
            match x with
            | A v -> return! f v
            | B w -> return! g w
        }

    // Pattern match on a simpler type with function calls
    let withSimpleMatch (x : int option) (f : int -> Async<string>) (g : unit -> Async<string>) =
        async {
            match x with
            | Some v -> return! f v
            | None -> return! g ()
        }

    // Pattern match with Result type
    let withResultMatch (x : Result<int, string>) (onOk : int -> Async<bool>) (onError : string -> Async<bool>) =
        async {
            match x with
            | Ok v -> return! onOk v
            | Error e -> return! onError e
        }

    // Nested pattern matching
    let withNestedMatch
        (x : Result<int option, string>)
        (some : int -> Async<int>)
        (none : unit -> Async<int>)
        (error : string -> Async<int>)
        =
        async {
            match x with
            | Ok (Some v) -> return! some v
            | Ok None -> return! none ()
            | Error e -> return! error e
        }

    // Pattern match without extracting variables (just matching on values)
    // This is the critical test case - no Let bindings, just pure control flow
    let withBoolMatch (x : bool) (f : Async<int>) (g : Async<int>) =
        async {
            match x with
            | true -> return! f
            | false -> return! g
        }

    // Pattern match on option without extracting the value
    // This compiles to DecisionTree without Let bindings - the critical test case!
    let withOptionMatchNoExtract (x : int option) (f : Async<int>) (g : Async<int>) =
        async {
            match x with
            | Some _ -> return! f
            | None -> return! g
        }

module ``positive AsyncReturnBang`` =

    // Simple async { return! } - should trigger analyzer
    let simpleAsync (x : Async<int>) = async { return! x }

    // With more complex expression
    let complexAsync () =
        let inner = async { return 42 }
        async { return! inner }

    // Multiple examples in one file
    let example1 (value : Async<string>) = async { return! value }

    let example2 (computation : Async<bool>) = async { return! computation }

module ``positive InArgumentControlFlow`` =

    // Control flow as the argument to return! - SHOULD trigger
    // The computation expression adds no value; the control flow could be outside the CE

    // If-then-else as argument to return!
    let withIfThenElse (condition : bool) (x : Async<int>) (y : Async<int>) =
        async { return! (if condition then x else y) }

    // Match expression as argument to return!
    let withMatchAsArg (opt : int option) (some : int -> Async<int>) (none : Async<int>) =
        async {
            return!
                (match opt with
                 | Some v -> some v
                 | None -> none)
        }

    // Match on Result as argument to return!
    let withResultMatchAsArg (result : Result<int, string>) (onOk : int -> Async<bool>) (onError : string -> Async<bool>) =
        async {
            return!
                (match result with
                 | Ok v -> onOk v
                 | Error e -> onError e)
        }

    // More complex if-then-else with function calls
    let withComplexIf (x : int) (f : int -> Async<string>) (g : int -> Async<string>) =
        async { return! (if x > 0 then f x else g x) }

    // Match with guards as argument
    let withGuardMatch (x : int) (pos : int -> Async<int>) (neg : int -> Async<int>) (zero : Async<int>) =
        async {
            return!
                (match x with
                 | x when x > 0 -> pos x
                 | x when x < 0 -> neg x
                 | _ -> zero)
        }

    // Nested control flow as argument
    let withNestedControlFlow (a : bool) (b : bool) (w : Async<int>) (x : Async<int>) (y : Async<int>) (z : Async<int>) =
        async { return! (if a then (if b then w else x) else (if b then y else z)) }

module ``positive OptionReturnBang`` =

    // Define a simple option builder for testing
    type OptionBuilder () =
        member _.Return (x) = Some x
        member _.ReturnFrom (x : 'a option) = x
        member _.Bind (x : 'a option, f : 'a -> 'b option) = Option.bind f x
        member _.Zero () = None
        member _.Delay (f) = f ()

    let option = OptionBuilder ()

    // Simple option { return! } - should trigger analyzer
    let simpleOption (x : int option) = option { return! x }

    // With pattern matching result
    let wrappedOption (maybeValue : string option) = option { return! maybeValue }

module ``positive ResultReturnBang`` =

    // Define a simple result builder for testing
    type ResultBuilder () =
        member _.Return (x) = Ok x
        member _.ReturnFrom (x : Result<'a, 'b>) = x
        member _.Bind (x : Result<'a, 'b>, f : 'a -> Result<'c, 'b>) = Result.bind f x
        member _.Zero () = Ok ()
        member _.Delay (f) = f ()

    let result = ResultBuilder ()

    // Simple result { return! } - should trigger analyzer
    let simpleResult (x : Result<int, string>) = result { return! x }

    // With error type
    let wrappedResult (r : Result<bool, exn>) = result { return! r }

module ``positive TaskReturnBang`` =



    // Simple task { return! } - should trigger analyzer
    let simpleTask (x : Task<int>) = task { return! x }

    // With more complex expression
    let complexTask () =
        let inner = task { return 42 }
        task { return! inner }

    // Multiple examples in one file
    let example1 (value : Task<string>) = task { return! value }

    let example2 (computation : Task<bool>) = task { return! computation }
