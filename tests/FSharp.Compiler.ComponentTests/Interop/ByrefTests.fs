// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Interop

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module ``Byref interop verification tests`` =

    [<FactForNETCOREAPP>]
    let ``Test that ref readonly is treated as inref`` () =

        FSharp """
        module ByrefTest
        open System.Runtime.CompilerServices
        type MyRecord = { Value : int } with
            member this.SetValue(v: int) = (Unsafe.AsRef<int> &this.Value) <- v

        let check mr =
            if mr.Value <> 1 then
                failwith "Value should be 1"

            mr.SetValue(42)

            if mr.Value <> 42 then
                failwith $"Value should be 42, but is {mr.Value}"
            0

        [<EntryPoint>]
        let main _ =
            let mr = { Value = 1 }
            check mr
        """
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Test that ref readonly is treated as inref for ROS .ctor`` () =
        FSharp """
        module Foo
        open System


        [<EntryPoint>]
        let main _ =
            let mutable bt: int = 42
            let ros = ReadOnlySpan<int>(&bt)

            if ros.Length <> 1 || ros[0] <> 42 then
                failwith "Unexpected result"
            0
        """
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Ref structs in generics - can declare`` () =
        FSharp """module Foo
open System
let x(a:Action<ReadOnlySpan<int>>) = a.Invoke(ReadOnlySpan([||]))
        """
        |> withLangVersion10
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Ref structs in generics - can return as inner`` () =

        FSharp """module Foo
open System
let x() =
    let a:(Action<ReadOnlySpan<int>>) = Unchecked.defaultof<_>
    a
        """
        |> withLangVersion10
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Ref structs in generics - can use in object expressions`` () =
        FSharp """module Foo
open System

let main _args = 
    let comparer = 
        { new System.IComparable<ReadOnlySpan<int>>
                with member x.CompareTo(o) = 42 }
    comparer.CompareTo(ReadOnlySpan([||]))
        """
        |> withLangVersion10
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Ref structs in generics - can use in foreach`` () =
        FSharp """module Foo
open System

let processSeq (input:seq<ReadOnlySpan<int>>) = 
    for ros in input do
        printfn "%i" (ros.Length)
        """
        |> withLangVersion10
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Ref structs in generics - IL and runtime test`` () =
        FSharp """module Foo
open System
open System.Collections.Generic

let myDict = ["x",1;"xyz",2] |> dict |> Dictionary 

let checkIfPresent (input:ReadOnlySpan<char>) = 
    let altLookup = myDict.GetAlternateLookup<ReadOnlySpan<char>>()
    let present = altLookup.ContainsKey(input)
    for c in input do
        printf "%c" c
    printfn ": %A" present

[<EntryPoint>]
let main _args = 
    checkIfPresent(ReadOnlySpan<char>([||]))
    checkIfPresent("x".AsSpan())
    checkIfPresent(ReadOnlySpan([|'x';'y';'z'|]))
    0
        """
        |> asExe
        |> withLangVersion10
        |> compileAndRun
        |> shouldSucceed
        |> verifyOutputContains [|": false";"x: true";"xyz: true"|]
        |> verifyIL
            ["callvirt   instance valuetype [System.Collections]System.Collections.Generic.Dictionary`2/AlternateLookup`1<!0,!1,!!0> class [System.Collections]System.Collections.Generic.Dictionary`2<string,int32>::GetAlternateLookup<valuetype [runtime]System.ReadOnlySpan`1<char>>()"]

    [<FactForNETCOREAPP>]
    let ``Ref structs in generics - GetAlternateLookup`` () =
        FSharp """module Foo
open System
open System.Collections.Generic

let main _args = 
    let myDict = ["x",1;"y",2] |> dict |> Dictionary 
    let altLookup = myDict.GetAlternateLookup<ReadOnlySpan<char>>()
    altLookup.ContainsKey(ReadOnlySpan([|'x'|]))
        """
        |> withLangVersion10
        |> typecheck
        |> shouldSucceed

    [<Xunit.InlineData("task",".Result")>]
    [<Xunit.InlineData("async"," |> Async.RunSynchronously")>]
    [<TheoryForNETCOREAPP>]
    let ``Ref structs in generics - builders`` (build:string) (getter:string) =

        FSharp $$$"""module Foo
open System

let getAction() =        
    {{{build}}} {
        let x = new Action<ReadOnlySpan<int>>(fun ros -> printfn "%i" ros.Length)
        return x
    }

let getBuilderResult() = 
    {{{build}}} {
        let! myAction = getAction()
        myAction.Invoke(ReadOnlySpan([|1|]))
        return myAction
    }

[<EntryPoint>]
let main _args = 
    let myTask = getBuilderResult(){{{getter}}}
    printfn "%O" myTask
    0
        """
        |> asExe
        |> withLangVersion10
        |> compileAndRun
        |> shouldSucceed
        |> verifyOutputContains [|"1";"System.Action`1[System.ReadOnlySpan`1[System.Int32]]"|]
        |> verifyIL
               [ if build = "task" then
                    "valuetype [FSharp.Core]Microsoft.FSharp.Control.TaskStateMachineData`1<class [runtime]System.Action`1<valuetype [runtime]System.ReadOnlySpan`1<int32>>>>"
                 else "[FSharp.Core]Microsoft.FSharp.Control.FSharpAsync`1<class [runtime]System.Action`1<valuetype [runtime]System.ReadOnlySpan`1<int32>>>>" ]

    [<FactForNETCOREAPP>]
    let ``Ref structs in generics - negative tests`` () =
        FSharp """module Foo
open System
open System.Collections.Generic

[<NoComparison>]
type MyRecordFullOfWrongStuff<'T> =
    { Value : Span<'T> 
      MyMap : list<Span<int>>
      MyDict: Dictionary<string,byref<char>>
      Nested: Span<MyRecordFullOfWrongStuff<int>> }

let processRecord (recd:MyRecordFullOfWrongStuff<Span<Span<Uri>>>) =
    recd.MyDict.["x"]

        """
        |> withLangVersion10
        |> typecheck
        |> shouldFail
        |> withDiagnostics
                [ Error 412, Line 7, Col 7, Line 7, Col 12, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL."
                  Error 437, Line 6, Col 6, Line 6, Col 30, "A type would store a byref typed value. This is not permitted by Common IL."
                  Error 412, Line 8, Col 7, Line 8, Col 12, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL."
                  Error 412, Line 9, Col 7, Line 9, Col 13, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL."
                  Error 412, Line 10, Col 7, Line 10, Col 13, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL."
                  Error 3300, Line 12, Col 20, Line 12, Col 24, "The parameter 'recd' has an invalid type 'MyRecordFullOfWrongStuff<Span<Span<Uri>>>'. This is not permitted by the rules of Common IL."
                  Error 412, Line 13, Col 5, Line 13, Col 22, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL."
                  Error 412, Line 13, Col 5, Line 13, Col 16, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL."
                  Error 412, Line 13, Col 5, Line 13, Col 9, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL."]

    let private compileAllowsRefStructUse src =
        let csLib =
            CSharp
                "namespace CsLib { public static class C { public static void M<T>() where T : allows ref struct { } } public static class G<T> where T : allows ref struct { public static void M() { } } }"
            |> withCSharpLanguageVersionPreview
            |> withName "CsLib"

        FSharp ("module Foo\nopen System\nopen CsLib\n" + src)
        |> withReferences [ csLib ]
        |> compile

    // https://github.com/dotnet/fsharp/issues/20936
    [<TheoryForNETCOREAPP>]
    [<InlineData("let g (xs: seq<byref<int>>) = ()", "3300")>]
    [<InlineData("let f xs = for x: int byref in xs do ()", "412,3300")>]
    [<InlineData("let g (xs: seq<inref<int>>) = ()", "3300")>]
    [<InlineData("let g (xs: seq<outref<int>>) = ()", "3300")>]
    [<InlineData("let a (x: Action<byref<int>>) = ()", "3300")>]
    [<InlineData("let b (x: Func<inref<int>, int>) = ()", "3300")>]
    [<InlineData("let n (x: Action<seq<byref<int>>>) = ()", "3300")>]
    [<InlineData("let h (xs: byref<int> list) = ()", "3300")>]
    [<InlineData("let v : seq<byref<int>> = Unchecked.defaultof<_>", "412,431")>]
    [<InlineData("let m () = C.M<byref<int>>()", "412")>]
    [<InlineData("let m () = G<byref<int>>.M()", "412")>]
    [<InlineData("let m () = C.M<list<Span<int>>>()", "412")>]
    [<InlineData("let m () = G<list<Span<int>>>.M()", "412")>]
    [<InlineData("let m () = C.M<Collections.Generic.List<Span<int>>>()", "412")>]
    [<InlineData("let a (x: Action<TypedReference>) = ()", "3300")>]
    [<InlineData("let m () = Runtime.CompilerServices.Unsafe.SizeOf<TypedReference>()", "412")>]
    let ``Ref structs in generics - managed pointer and TypedReference instantiations are rejected - issue 20936`` (src: string) (codes: string) =
        let result = compileAllowsRefStructUse src |> shouldFail

        let actual =
            result.Output.Diagnostics
            |> List.choose (fun d -> match d.Error with Error n -> Some n | _ -> None)
            |> List.distinct
            |> List.sort

        Assert.Equal<int list>(codes.Split ',' |> Array.map int |> List.ofArray, actual)

    [<TheoryForNETCOREAPP>]
    [<InlineData("let x (a: Action<ReadOnlySpan<int>>) = ()")>]
    [<InlineData("let y (s: seq<Span<int>>) = ()")>]
    [<InlineData("let z (r: byref<Span<int>>) = ()")>]
    [<InlineData("let m () = C.M<Span<int>>()")>]
    [<InlineData("let m () = C.M<Action<Span<int>>>()")>]
    [<InlineData("let m () = G<Span<int>>.M()")>]
    [<InlineData("let a (x: Action<ArgIterator>) = ()")>]
    [<InlineData("let a (x: Action<RuntimeArgumentHandle>) = ()")>]
    [<InlineData("let m () = C.M<ArgIterator>()")>]
    [<InlineData("let m () = G<RuntimeArgumentHandle>.M()")>]
    let ``Ref structs in generics - byref-like instantiations are accepted - issue 20936`` (src: string) =
        compileAllowsRefStructUse src |> shouldSucceed

