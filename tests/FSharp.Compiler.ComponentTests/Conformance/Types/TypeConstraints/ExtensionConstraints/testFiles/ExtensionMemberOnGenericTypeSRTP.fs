// https://github.com/dotnet/fsharp/issues/20860
// A static extension member on a generic type, solving an SRTP constraint, must be called at the
// method instantiation chosen by type checking, so each value's runtime type equals its static type.
module ExtensionMemberOnGenericTypeSRTP

open System

let check (label: string) (x: 'T) =
    let actual = (box x).GetType()

    if actual <> typeof<'T> then
        failwith $"{label}: static type {typeof<'T>}, runtime type {actual}"

module Types =
    type Box<'T> = Box of 'T
    type I<'T> = interface end
    type PObj() = interface I<obj>
    type C<'P, 'T when 'P :> I<'T>> = class end
    type D<'P, 'T when 'P :> IComparable> = class end

module Extensions =
    open Types

    type FSharpFunc<'Input, 'Output> with
        static member ToFunc(f: FSharpFunc<'Input[], 'Output>) =
            Func<obj, 'Input[], 'Output>(fun _ args -> f args)

        static member Adapt<'Extra>(f: FSharpFunc<'Input[], 'Output>, e: 'Extra) =
            Func<'Input[], 'Extra * 'Output>(fun args -> e, f args)

    type Box<'T> with
        static member Unwrap(b: Box<'T[]>) : 'T[] = let (Box v) = b in Array.append v [||]
        static member Name() = typeof<'T>.Name
        member b.Value = let (Box v) = b in v

    type C<'P, 'T when 'P :> I<'T>> with
        static member M(x: 'T) : Type * obj = typeof<'P>, box x

    type D<'P, 'T when 'P :> IComparable> with
        static member M(x: 'T) : string = typeof<'P>.Name + "/" + typeof<'T>.Name + "/" + (box x).GetType().Name

open Types
open Extensions

type Helper =
    static member inline toInvocable(x: ^T) =
        ((^T or Helper): (static member ToFunc: ^T -> _) x)

    static member inline adapt(x: ^T, e: 'E) =
        ((^T or Helper): (static member Adapt: ^T * 'E -> _) (x, e))

let inline unwrap (b: ^B) = (^B: (static member Unwrap: ^B -> _) b)
let inline name< ^B when ^B: (static member Name: unit -> string)> () =
    (^B: (static member Name: unit -> string) ())
let inline value (b: ^B) = (^B: (member Value: _) b)
let inline callM< ^S when ^S: (static member M: string -> Type * obj)> (x: string) =
    (^S: (static member M: string -> Type * obj) x)
let inline callStructM< ^S when ^S: (static member M: int -> string)> (x: int) =
    (^S: (static member M: int -> string) x)

let objFunc = Helper.toInvocable (fun (args: obj[]) -> box args.Length)
check "obj[] -> obj" objFunc
if objFunc.Invoke(null, [| 1; 2 |]) <> box 2 then failwith "obj[] -> obj: wrong result"

let intFunc = Helper.toInvocable (fun (args: int[]) -> string args.Length)
check "int[] -> string" intFunc
if intFunc.Invoke(null, [| 1; 2; 3 |]) <> "3" then failwith "int[] -> string: wrong result"

let unwrapped = unwrap (Box [| 1; 2 |])
check "Box<int[]>.Unwrap" unwrapped
if unwrapped <> [| 1; 2 |] then failwith "Box<int[]>.Unwrap: wrong result"

let adapted = Helper.adapt ((fun (args: int[]) -> string args.Length), 'x')
check "Adapt<char>" adapted
if adapted.Invoke [| 1 |] <> ('x', "1") then failwith "Adapt<char>: wrong result"

if name<Box<int>> () <> "Int32" then failwith "Box<int>.Name: wrong result"
if value (Box 42) <> 42 then failwith "Box<int>.Value: wrong result"
if value (Box "s") <> "s" then failwith "Box<string>.Value: wrong result"
if callM<C<PObj, obj>> "s" <> (typeof<PObj>, box "s") then failwith "C<PObj, obj>.M: wrong result"
if callStructM<D<int, obj>> 42 <> "Int32/Int32/Int32" then failwith "D<int, obj>.M: wrong result"

printfn "ok"
