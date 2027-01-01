module MixedFlowCases

let add (a: int) (b: int) = a + b
let f3 (a: int) (b: int) (c: int) = a + b + c
let f4 (a: int) (b: int) (c: int) (d: int) = a + b + c + d
let mixed x y = x |> add <| y
let reversed x = string <| x |> ignore
let longChain x y z = x |> add <| y |> add <| z
let doubleForward x y z = (x, y) ||> f3 <| z
let tripleForward x y z w = (x, y, z) |||> f4 <| w
let doubleBackward x y z = x |> f3 <|| (y, z)
let tripleBackward x y z w = x |> f4 <||| (y, z, w)
let backwardDouble x y = add <|| (x, y) |> string
let pair (x: int) = x, x
let triple (x: int) = x, x, x
let forwardDouble x = pair <| x ||> add
let forwardTriple x = triple <| x |||> f3
let inc (x: int) = x + 1
let text (x: int) = string x
let length (x: string) = x.Length
let composed = inc >> text << length
let composedBack = inc << length >> text
let longComposition = inc >> text << length >> id
let multiline x y =
    x
    |> add
    <| y
let forward x = x |> inc |> text
let backward x = add <| x <| x
let nested x = ignore <| (x |> inc)
let nestedLambda xs = xs |> List.map (fun x -> string <| x + 1) |> List.length
let forwardComposition = inc >> text >> id
let backwardComposition = inc << length << text
let notAnOperator = "|> <|"
let shadowed () =
    let (|>) a f = f a
    let (<|) f a = f a
    1 |> add <| 2
let suppressed x y =
    #nowarn "IONIDE-013"
    x |> add <| y
    #warnon "IONIDE-013"
let createAdder (x: int) = fun y -> x + y
let parseNumber (text: string) = int text
let pipeComposition x = x |> createAdder << parseNumber
let backwardPipeComposition x = createAdder <| x >> string
let compositionPipe = inc >> text <| 1
let backwardCompositionPipe = inc << length |> ignore
let separate x =
    x |> inc |> ignore
    string <| x
let separatedByParentheses x = (x |> inc) + (inc <| x)
