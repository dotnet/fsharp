module ReferenceEqualsCases

open System

let left = obj ()
let right = obj ()
let _ = Object.ReferenceEquals(left, right)
let _ = Object.ReferenceEquals(obj (), obj ())
let _ = Object.ReferenceEquals("hello", "world")
let _ = Object.ReferenceEquals(42, 42)
let _ = Object.ReferenceEquals("test", 42)
let _ = Object.ReferenceEquals(left, Unchecked.defaultof<obj>)
let _ = System.Object.ReferenceEquals(left, right)
let _ = obj.ReferenceEquals(left, right)
let _ = (System.Object.ReferenceEquals) (left, right)
let _ = (System.Object.ReferenceEquals: obj * obj -> bool) (left, right)
let methodValue = System.Object.ReferenceEquals
let _ = methodValue (left, right)
let _ = nameof (System.Object.ReferenceEquals)
let _ = System.Object.Equals(left, right)

type Fake =
    static member ReferenceEquals(_: obj, _: obj) = true

let _ = Fake.ReferenceEquals(left, right)

let referenceEquals<'a when 'a: not struct> (x: 'a) (y: 'a) : bool =
    #nowarn "WOOF-REFEQUALS"
    obj.ReferenceEquals(x, y)
    #warnon "WOOF-REFEQUALS"

let _ = referenceEquals left right
let _ = left = right
let _ = isNull (null: string)

let _ =
    match (null: string) with
    | null -> true
    | _ -> false

let _ =
    #nowarn "WOOF-REFEQUALS"
    Object.ReferenceEquals(left, right)
    #warnon "WOOF-REFEQUALS"

let _ =
    #nowarn "WOOF-REFEQUALS"
    Object.ReferenceEquals(left, right)
    #warnon "WOOF-REFEQUALS"

let qualifiedName =
    Microsoft.FSharp.Core.Operators.nameof (System.Object.ReferenceEquals)

let typedName = nameof (System.Object.ReferenceEquals: obj * obj -> bool)
let nameof value = value
let shadowed: obj * obj -> bool = nameof System.Object.ReferenceEquals
