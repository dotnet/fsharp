module EmptyStringCases

[<Literal>]
let Empty = ""

let empty = ""
let s = "foo"

let _ = s = ""
let _ = "" = s
let _ = s = "bar"
let _ = "bar" = s
let _ = s = null
let _ = null = s
let _ = s.Length = 0

let handleTypesWithoutFullNames () =
    let mutable bom = Array.zeroCreate 3
    let mutable bom2 = Array.zeroCreate 3
    bom = bom2

let _ = s = Empty
let _ = Empty = s
let _ = s = empty
let _ = (=) s ""
let _ = Operators.(=) s ""
let _ = s <> ""
let _ = s = "nonempty"
let _ = let (=) (_: string) (_: string) = true in s = ""
let _ = System.String.op_Equality (s, "")
let _ = s = (id "")
let _ = s = (let value = "" in value)
let _ = not (s = "")

let _ = s = $""
let _ = s = ("": string)
let _ = (=) ""
let _ = s |> (=) ""

let _ = ((=): string -> string -> bool) s ""
