// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Conformance.Expressions

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module SequenceIteration =

    // This test was automatically generated (moved from FSharpQA suite - Conformance/Expressions/ControlFlowExpressions/SequenceIteration)

    [<Theory; FileInlineData("W_IncompleteMatchFor01.fs")>]
    let ``W_IncompleteMatchFor01_fs`` compilation =
        compilation
        |> getCompilation
        |> asFsx
        |> withOptions ["--test:ErrorRanges"]
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Warning 25, Line 10, Col 5, Line 10, Col 11, "Incomplete pattern matches on this expression. For example, the value 'None' may indicate a case not covered by the pattern(s). Unmatched elements will be ignored.")
            (Warning 25, Line 13, Col 5, Line 13, Col 11, "Incomplete pattern matches on this expression. For example, the value 'None' may indicate a case not covered by the pattern(s). Unmatched elements will be ignored.")
            (Warning 25, Line 15, Col 5, Line 15, Col 11, "Incomplete pattern matches on this expression. For example, the value 'Some (0)' may indicate a case not covered by the pattern(s). Unmatched elements will be ignored.")
            (Warning 25, Line 17, Col 5, Line 17, Col 6, "Incomplete pattern matches on this expression. For example, the value '0' may indicate a case not covered by the pattern(s). Did you use a constant where a loop variable was expected? Unmatched elements will be ignored.")
            (Warning 25, Line 22, Col 9, Line 22, Col 17, "Incomplete pattern matches on this expression. For example, the value 'None' may indicate a case not covered by the pattern(s).")
            (Warning 25, Line 27, Col 20, Line 27, Col 28, "Incomplete pattern matches on this expression. For example, the value 'None' may indicate a case not covered by the pattern(s).")
        ]


    let private issue6803Prelude =
        """
module Test
open System.Collections.Generic
open System.Runtime.CompilerServices

module Types =
    type GenericType<'T> = { Value: 'T }

    type Enumerator<'T>(value: 'T) =
        let mutable moved = false
        member _.Current = value
        member _.MoveNext() = if moved then false else moved <- true; true

    type ExtEnumerator<'T>(value: 'T) =
        member val Moved = false with get, set
        member _.Value = value

    type IntrinsicGetEnumerator<'T>(value: 'T) =
        member _.GetEnumerator() = ExtEnumerator(value)

    type BaseBox<'T>(value: 'T) =
        member _.BoxValue = value

    type DerivedBox<'T>(value: 'T) =
        inherit BaseBox<'T>(value)

    type IBox<'T> =
        abstract Get: unit -> 'T

    type InterfaceBox<'T>(value: 'T) =
        interface IBox<'T> with
            member _.Get() = value

    type NonGeneric() = class end

    type SeqBox<'T>(items: 'T list) =
        interface seq<'T> with
            member _.GetEnumerator() : IEnumerator<'T> = (Seq.ofList items).GetEnumerator()
            member _.GetEnumerator() : System.Collections.IEnumerator = (Seq.ofList items :> System.Collections.IEnumerable).GetEnumerator()

open Types
"""

    [<Literal>]
    let private FSharpStyleGetEnumerator =
        "type GenericType<'T> with member this.GetEnumerator() = Enumerator(this.Value)"

    [<Literal>]
    let private CSharpStyleGetEnumerator =
        "[<Extension>] type Ext = [<Extension>] static member GetEnumerator(this: GenericType<'T>) = Enumerator(this.Value)"

    // https://github.com/dotnet/fsharp/issues/6803
    [<Theory; InlineData(FSharpStyleGetEnumerator); InlineData(CSharpStyleGetEnumerator)>]
    let ``Issue6803_Extension GetEnumerator rejects wrong element type`` (getEnumerator: string) =
        FSharp(issue6803Prelude + getEnumerator + "\nfor x in { Value = 2 } do printfn \"%s\" x\n")
        |> typecheck
        |> shouldFail
        |> withErrorCode 1
        |> withDiagnosticMessageMatches "expected to have type\s+'string'\s+but here has type\s+'int'"

    // https://github.com/dotnet/fsharp/issues/6803
    [<Theory; InlineData(FSharpStyleGetEnumerator); InlineData(CSharpStyleGetEnumerator)>]
    let ``Issue6803_Extension GetEnumerator infers element type from receiver`` (getEnumerator: string) =
        FSharp(
            issue6803Prelude
            + getEnumerator
            + """
for y in { Value = "abc" } do if y.Length <> 3 then failwith "member access"
let l = [ for z in { Value = 2 } -> z ]
if l <> [ 2 ] then failwith "list"
"""
        )
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/6803
    [<Fact>]
    let ``Issue6803_Extension enumerator patterns`` () =
        FSharp(
            issue6803Prelude
            + """
type ExtEnumerator<'T> with
    member e.MoveNext() = if e.Moved then false else e.Moved <- true; true
    member e.Current = e.Value

for a in IntrinsicGetEnumerator("abc") do if a.Length <> 3 then failwith "extension MoveNext and Current"

type BaseBox<'T> with
    member this.GetEnumerator() = Enumerator(this.BoxValue)

for b in DerivedBox("abc") do if b.Length <> 3 then failwith "base type"

type IBox<'T> with
    member this.GetEnumerator() = Enumerator(this.Get())

for i in InterfaceBox("abc") do if i.Length <> 3 then failwith "interface"

type NonGeneric with
    member _.GetEnumerator() = Enumerator("abc")

for n in NonGeneric() do if n.Length <> 3 then failwith "non-generic extension"

[<Extension>]
type SeqBoxExt =
    [<Extension>]
    static member GetEnumerator<'T when 'T: struct>(_this: SeqBox<'T>) = Enumerator(Unchecked.defaultof<'T>)

for f in SeqBox([ "abc" ]) do if f.Length <> 3 then failwith "seq fallback"

type IFoo<'T> = abstract V: 'T
type IntFirst() =
    interface IFoo<int> with member _.V = 1
    interface IFoo<string> with member _.V = "a"
type StringFirst() =
    interface IFoo<string> with member _.V = "a"
    interface IFoo<int> with member _.V = 1
type IFoo<'T> with
    member x.GetEnumerator() = Enumerator(x.V)

for o in IntFirst() do if o + 1 <> 2 then failwith "multiple instantiations, int first"
for o in StringFirst() do if o + 1 <> 2 then failwith "multiple instantiations, string first"
"""
        )
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/6803
    [<Fact>]
    let ``Issue6803_Failed extension enumerator pattern does not constrain the seq fallback`` () =
        FSharp(
            issue6803Prelude
            + """
[<Extension>]
type SeqBoxExt =
    [<Extension>]
    static member GetEnumerator(_this: SeqBox<int>) = 0

for x in SeqBox([]) do printfn "%s" x
"""
        )
        |> typecheck
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/6803
    [<Fact>]
    let ``Issue6803_Failed extension enumerator pattern does not report nullness warnings`` () =
        FSharp(
            issue6803Prelude
            + """
[<Extension>]
type SeqBoxExt =
    [<Extension>]
    static member GetEnumerator(_this: SeqBox<string>) = 0

for x in SeqBox<string | null>([]) do ignore x
"""
        )
        |> withCheckNulls
        |> typecheck
        |> shouldSucceed
        |> withDiagnostics []

    // https://github.com/dotnet/fsharp/issues/6803
    [<Fact>]
    let ``Issue6803_Committed extension enumerator pattern reports its nullness warning once`` () =
        FSharp(
            issue6803Prelude
            + """
[<Extension>]
type SeqBoxExt =
    [<Extension>]
    static member GetEnumerator(this: SeqBox<string>) = (this :> seq<string>).GetEnumerator()

for x in SeqBox<string | null>([]) do ignore x
"""
        )
        |> withCheckNulls
        |> typecheck
        |> shouldFail
        |> withDiagnostics [ (Warning 3261, Line 48, Col 10, Line 48, Col 35, "Nullness warning: A non-nullable 'string' was expected but this expression is nullable. Consider either changing the target to also be nullable, or use pattern matching to safely handle the null case of this expression.") ]
