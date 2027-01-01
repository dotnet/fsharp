module TypeAnnotationCases

module O = Microsoft.FSharp.Core.Operators
type Record = { Value: int }

let direct = string 1
let qualified = O.string 1
let full = Microsoft.FSharp.Core.Operators.string 1
let piped = 1 |> string
let qualifiedPipe = 1 |> O.string
let record = string { Value = 1 }
let typedArgument = string (1: int)
let boxedArgument = string (box 1)
let parenthesizedApplication = (string 1)

let bare: int -> string = string
let alias = Microsoft.FSharp.Core.Operators.string
let aliasUse = alias 1
let parenthesizedBare: int -> string = (string)
let typedBare = (string: int -> string)
let boxedFunction = box (string: int -> string)

let explicitDirect = string<int> 1
let explicitQualified = O.string<int> 1
let explicitFull = Microsoft.FSharp.Core.Operators.string<int> 1
let explicitPipe = 1 |> string<int>
let explicitQualifiedPipe = 1 |> O.string<int>
let explicitBare = string<int>

let parenthesizedHead = (string) 1
let typedHead = (string: int -> string) 1
let parenthesizedPipe = 1 |> (string)
let typedPipe = 1 |> (string: int -> string)
let parenthesizedExplicit = (string<int>) 1
let generic<'T> (value: 'T) = string value
let explicitGeneric<'T> (value: 'T) = string<'T> value
let name = nameof string

module Shadow =
    let string (value: int) = value
    let control = string 1

let suppressed () =
    #nowarn "GRA-TYPE-ANNOTATE-001"
    string 1
    #warnon "GRA-TYPE-ANNOTATE-001"
