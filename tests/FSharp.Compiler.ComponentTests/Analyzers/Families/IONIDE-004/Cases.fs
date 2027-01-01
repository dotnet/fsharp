module UnionFieldCases

type Cases =
    | Empty
    | Single of int
    | NamedSingle of value: int
    | Flat of int * string
    | Mixed of name: string * int * enabled: bool
    | Named of first: int * second: string
    | OneTuple of (int * string)
    | TupleAndField of (int * string) * bool
    | FunctionAndField of (int -> string) * int
    | Generic of Map<string, int option> * string list

[<Struct>]
type StructCase = StructCase of int * string

module Nested =
    type Cases<'T> =
        | GenericFlat of 'T * ('T -> bool)
        | GenericSingle of ('T * 'T)
        | Named of item: 'T * count: int

exception EmptyException
exception SingleException of int
exception FlatException of int * string
exception MixedException of int * description: string
exception NamedException of code: int * description: string
exception TupleException of (int * string)
exception AliasException = System.Exception

type FullType =
    | FullType: int * string -> FullType

#nowarn "IONIDE-004"
type Suppressed = Suppressed of int * string
#warnon "IONIDE-004"

let control = "control"
