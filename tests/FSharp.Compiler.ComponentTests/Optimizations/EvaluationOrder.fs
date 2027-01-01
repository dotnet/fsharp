// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Optimizations

open Xunit
open FSharp.Test.Compiler

module EvaluationOrder =

    let private prelude = """
module Program
open System

[<Struct>]
type S =
    val mutable F: int

[<Struct; Runtime.CompilerServices.IsReadOnly>]
type ReadOnlyS(value: int) =
    member _.Value = value

[<AllowNullLiteral>]
type C() =
    [<DefaultValue>] val mutable Mutable: S
    member val Property = 0 with get, set

[<AllowNullLiteral>]
type Immutable =
    val Field: S
    val ReadOnlyField: ReadOnlyS
    new() = { Field = S(); ReadOnlyField = ReadOnlyS 1 }

let log = ResizeArray<string>()

let effect () =
    log.Add "effect"
    7

[<Runtime.CompilerServices.MethodImpl(Runtime.CompilerServices.MethodImplOptions.NoInlining)>]
let add x y = x + y

[<Runtime.CompilerServices.MethodImpl(Runtime.CompilerServices.MethodImplOptions.NoInlining)>]
let addRef (x: inref<S>) y = x.F + y

let test name (f: unit -> string) =
    log.Clear()
    let result = try f () with e -> e.GetType().Name
    printfn "%s: %s [%s]" name result (String.concat "," log)
"""

    let private run optimize source =
        FSharp (prelude + source)
        |> asExe
        |> withOptimization optimize
        |> compileExeAndRun
        |> shouldSucceed

    [<Theory; InlineData(false); InlineData(true)>]
    let ``A bound value is evaluated before an operation that throws`` optimize =
        run optimize """
let arrayElementField (a: S[]) i =
    let v = effect ()
    a.[i].F <- v

let arrayElementProperty (a: C[]) i =
    let v = effect ()
    a.[i].Property <- v

let mutableField (c: C) =
    let v = effect ()
    c.Mutable.F <- v

let immutableField (c: Immutable) =
    let v = effect ()
    add c.Field.F v

let readOnlyStructMember (c: Immutable) =
    let v = effect ()
    add c.ReadOnlyField.Value v

let immutableFieldAddress (c: Immutable) =
    let v = effect ()
    addRef &c.Field v

let division x y =
    let v = effect ()
    x / y + v

let checkedAddition x y =
    let v = effect ()
    Checked.(+) x y - v

[<EntryPoint>]
let main _ =
    test "arrayElementField" (fun () -> arrayElementField (Array.zeroCreate 1) 10; "")
    test "arrayElementProperty" (fun () -> arrayElementProperty [| C() |] 10; "")
    test "mutableField" (fun () -> mutableField null; "")
    test "immutableField" (fun () -> string (immutableField null))
    test "readOnlyStructMember" (fun () -> string (readOnlyStructMember null))
    test "immutableFieldAddress" (fun () -> string (immutableFieldAddress null))
    test "division" (fun () -> string (division 1 0))
    test "checkedAddition" (fun () -> string (checkedAddition Int32.MaxValue 1))
    0
"""
        |> withStdOutContainsAllInOrder [
            "arrayElementField: IndexOutOfRangeException [effect]"
            "arrayElementProperty: IndexOutOfRangeException [effect]"
            "mutableField: NullReferenceException [effect]"
            "immutableField: NullReferenceException [effect]"
            "readOnlyStructMember: NullReferenceException [effect]"
            "immutableFieldAddress: NullReferenceException [effect]"
            "division: DivideByZeroException [effect]"
            "checkedAddition: OverflowException [effect]"
        ]

    [<Theory; InlineData(false); InlineData(true)>]
    let ``A bound value is evaluated before an operation that depends on its effect`` optimize =
        run optimize """
let arrayRead (a: int[]) i =
    let v = (a.[i] <- 5; 1)
    a.[i] - v

let methodCall (items: Collections.Generic.List<int>) x =
    let v = (items.Insert(0, x); 1)
    items.IndexOf x - v

let tuple (a: int[]) i =
    let v = (a.[i] <- 5; 1)
    a.[i], v

let list (a: int[]) i =
    let v = (a.[i] <- 5; [ 1 ])
    a.[i] :: v

let array (a: int[]) i =
    let v = (a.[i] <- 5; 1)
    [| a.[i]; v |]

let stringConcat (a: string[]) i =
    let v = (a.[i] <- "new"; "v")
    String.Concat(a.[i], v)

let tryFinally () =
    let v = effect ()
    (try (log.Add "body"; 10) finally log.Add "finally") - v

let nestedInFirstOperand (a: int[]) i =
    let v = (a.[i] <- 5; i)
    a.[v] - i

[<EntryPoint>]
let main _ =
    test "arrayRead" (fun () -> string (arrayRead [| 1 |] 0))
    test "methodCall" (fun () -> string (methodCall (ResizeArray [ 1; 2 ]) 2))
    test "tuple" (fun () -> string (tuple [| 1 |] 0))
    test "list" (fun () -> string (list [| 1 |] 0))
    test "array" (fun () -> sprintf "%A" (array [| 1 |] 0))
    test "stringConcat" (fun () -> stringConcat [| "old" |] 0)
    test "tryFinally" (fun () -> string (tryFinally ()))
    test "nestedInFirstOperand" (fun () -> string (nestedInFirstOperand [| 1 |] 0))
    0
"""
        |> withStdOutContainsAllInOrder [
            "arrayRead: 4 []"
            "methodCall: -1 []"
            "tuple: (5, 1) []"
            "list: [5; 1] []"
            "array: [|5; 1|] []"
            "stringConcat: newv []"
            "tryFinally: 3 [effect,body,finally]"
            "nestedInFirstOperand: 5 []"
        ]

    [<Fact>]
    let ``A bound value without an effect needs no local`` () =
        FSharp """
module Library

[<Struct; NoEquality; NoComparison>]
type S =
    val mutable F: int

let set (a: S[]) i x =
    let v = x + 1
    a.[i].F <- v
"""
        |> asLibrary
        |> withOptimize
        |> compile
        |> shouldSucceed
        |> verifyILNotPresent [ ".locals init" ]
