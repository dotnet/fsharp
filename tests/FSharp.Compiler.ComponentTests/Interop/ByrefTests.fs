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

    // https://github.com/dotnet/fsharp/issues/7114
    [<FactForNETCOREAPP>]
    let ``Object members an F# byref-like struct does not override cannot be called on it`` () =
        FSharp """module Foo
open System
open System.Runtime.CompilerServices

type IShow =
    abstract ToString: unit -> string

[<IsByRefLike; Struct>]
type R =
    val X: int
    member this.OwnType() = this.GetType()

[<IsByRefLike; Struct>]
type G<'T> =
    val X: 'T

[<IsByRefLike; Struct>]
type NonVirtualEquals =
    val X: int
    member _.Equals(_: int) = true

[<IsByRefLike; Struct>]
type ShowOnly =
    val X: int
    interface IShow with
        member _.ToString() = "IShow"

[<Struct>]
type Plain =
    val X: int

let toString (r: R) = r.ToString()
let hashCode (r: R) = r.GetHashCode()
let equals (r: R) = r.Equals(null)
let getType (r: R) = r.GetType()
let generic (r: G<int>) = r.ToString()
let nonVirtual (r: NonVirtualEquals) = r.Equals(null)
let showOnly (r: ShowOnly) = r.ToString()
let plain (p: Plain) = p.ToString(), p.GetType()
let spanType (s: Span<int>) = s.GetType()
let byrefReceiver (r: byref<R>) = r.GetType()
let inrefReceiver (s: inref<Span<int>>) = s.GetType()
let mutableLocal () =
    let mutable s = Span<int>.Empty
    s.GetType()
let quoted () = <@ Span<int>.Empty.GetType() @>
let ownMember (s: Span<int>) = s.Length + s.Slice(1).Length

[<IsByRefLike; Struct>]
type Record = { X: int }

[<IsByRefLike; Struct>]
type Union = U of int

// The compiler generates an override of ToString for these.
let recordToString (r: Record) = r.ToString()
let unionToString (u: Union) = u.ToString()
let recordHashCode (r: Record) = r.GetHashCode()
let unionHashCode (u: Union) = u.GetHashCode()
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics
                [ Warning 52, Line 46, Col 30, Line 46, Col 45, "The value has been copied to ensure the original is not mutated by this operation or because the copy is implicit when returning a struct from a member and another member is then accessed"
                  Error 3930, Line 11, Col 29, Line 11, Col 43, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'R', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 32, Col 23, Line 32, Col 35, "The member 'ToString' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'R', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 33, Col 23, Line 33, Col 38, "The member 'GetHashCode' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'R', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 34, Col 21, Line 34, Col 35, "The member 'Equals' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'R', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 35, Col 22, Line 35, Col 33, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'R', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 36, Col 27, Line 36, Col 39, "The member 'ToString' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'G<int>', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 37, Col 40, Line 37, Col 54, "The member 'Equals' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'NonVirtualEquals', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 38, Col 30, Line 38, Col 42, "The member 'ToString' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'ShowOnly', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 40, Col 31, Line 40, Col 42, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'Span<int>', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 41, Col 35, Line 41, Col 46, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'R', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 42, Col 43, Line 42, Col 54, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'Span<int>', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 45, Col 5, Line 45, Col 16, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'Span<int>', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 58, Col 34, Line 58, Col 49, "The member 'GetHashCode' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'Record', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 59, Col 32, Line 59, Col 47, "The member 'GetHashCode' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'Union', because the call would box the value. Byref-like values cannot be boxed." ]

    // https://github.com/dotnet/fsharp/issues/7114
    [<FactForNETCOREAPP>]
    let ``Object members a C# ref struct does not override cannot be called on it`` () =
        let csharpLib =
            CSharp """
namespace CsLib
{
    public ref struct NoOverride { public int X; }

    public ref struct WithOverride
    {
        public int X;
        public override string ToString() => "WithOverride";
        public override int GetHashCode() => 42;
        public override bool Equals(object o) => false;
    }

    // An implicit interface implementation is a new slot: it does not override Object.Equals.
    public ref struct EquatableInt : System.IEquatable<int>
    {
        public int X;
        public bool Equals(int other) => X == other;
    }

    public ref struct NonVirtualEquals
    {
        public int X;
        public bool Equals(int other) => X == other;
    }
}"""
            |> withName "csLib"
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview

        FSharp """module Foo
open CsLib

let noToString (r: NoOverride) = r.ToString()
let noHashCode (r: NoOverride) = r.GetHashCode()
let noEquals (r: NoOverride) = r.Equals(null)
let noGetType (r: NoOverride) = r.GetType()
let withToString (r: WithOverride) = r.ToString()
let withHashCode (r: WithOverride) = r.GetHashCode()
let withEquals (r: WithOverride) = r.Equals(null)
let withGetType (r: WithOverride) = r.GetType()
let equatable (r: EquatableInt) = r.Equals(null)
let nonVirtual (r: NonVirtualEquals) = r.Equals(null)
        """
        |> withReferences [csharpLib]
        |> compile
        |> shouldFail
        |> withDiagnostics
                [ Error 3930, Line 4, Col 34, Line 4, Col 46, "The member 'ToString' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'NoOverride', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 5, Col 34, Line 5, Col 49, "The member 'GetHashCode' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'NoOverride', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 6, Col 32, Line 6, Col 46, "The member 'Equals' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'NoOverride', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 7, Col 33, Line 7, Col 44, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'NoOverride', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 11, Col 37, Line 11, Col 48, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'WithOverride', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 12, Col 35, Line 12, Col 49, "The member 'Equals' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'EquatableInt', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 13, Col 40, Line 13, Col 54, "The member 'Equals' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'NonVirtualEquals', because the call would box the value. Byref-like values cannot be boxed." ]

    // https://github.com/dotnet/fsharp/issues/7114
    [<FactForNETCOREAPP>]
    let ``Object members a byref-like struct overrides can be called on it`` () =
        FSharp """module Foo
open System
open System.Runtime.CompilerServices

[<IsByRefLike; Struct; CustomEquality; NoComparison>]
type R =
    val X: int
    override _.ToString() = "R"
    override _.GetHashCode() = 42
    override _.Equals(_: obj) = false

[<EntryPoint>]
let main _ =
    let r = R()
    if r.ToString() <> "R" || r.GetHashCode() <> 42 || r.Equals(null) then failwith "an override was not called"
    let mutable s = "abc".AsSpan()
    if s.ToString() <> "abc" then failwith "Span.ToString"
    0
        """
        |> asExe
        |> compile
        |> shouldSucceed
        |> withDiagnostics []
        |> run
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/7114
    // The signature file hides the override, so the call gets the warning, and it runs.
    [<FactForNETCOREAPP>]
    let ``Object member overridden behind a signature file in the same assembly gives a warning and runs`` () =
        let implementation =
            FsSource """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int
    override _.ToString() = "R"
"""

        let caller =
            FsSourceWithFileName "Use.fs" """module Use

[<EntryPoint>]
let main _ =
    let r = Lib.R()
    if r.ToString() <> "R" then failwith "the override was not called"
    0
"""

        Fsi """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int
        """
        |> withAdditionalSourceFiles [ implementation; caller ]
        |> asExe
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> withDiagnostics
                [ Warning 3931, Line 6, Col 8, Line 6, Col 20, "No override of 'ToString' is declared in the signature file of the byref-like type 'Lib.R'. If the type does not override it, this call requires boxing the value and will fail at run time. If the type does override it, declare the override in the signature file." ]
        |> run
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/7114
    [<FactForNETCOREAPP>]
    let ``Object member overridden behind a signature file in another assembly gives a warning and runs`` () =
        let implementation =
            FsSource """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int
    override _.ToString() = "R"
"""

        let fsLib =
            Fsi """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int
            """
            |> withAdditionalSourceFile implementation
            |> withName "fsLib"

        FSharp """module Use

[<EntryPoint>]
let main _ =
    let r = Lib.R()
    if r.ToString() <> "R" then failwith "the override was not called"
    0
        """
        |> withReferences [fsLib]
        |> asExe
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> withDiagnostics
                [ Warning 3931, Line 6, Col 8, Line 6, Col 20, "No override of 'ToString' is declared in the signature file of the byref-like type 'Lib.R'. If the type does not override it, this call requires boxing the value and will fail at run time. If the type does override it, declare the override in the signature file." ]
        |> run
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/7114
    [<FactForNETCOREAPP>]
    let ``Object member override declared in a signature file can be called`` () =
        let implementation =
            FsSource """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int
    override _.ToString() = "R"
"""

        let caller =
            FsSourceWithFileName "Use.fs" """module Use

[<EntryPoint>]
let main _ =
    let r = Lib.R()
    if r.ToString() <> "R" then failwith "the override was not called"
    0
"""

        Fsi """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int
    override ToString: unit -> string
        """
        |> withAdditionalSourceFiles [ implementation; caller ]
        |> asExe
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> withDiagnostics []
        |> run
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/7114
    // The implementation file sees the whole type, and GetType cannot be overridden.
    [<FactForNETCOREAPP>]
    let ``Object member calls that must box are errors when the type has a signature file`` () =
        let implementation =
            FsSource """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int

let inImplementation (r: R) = r.ToString()
"""

        let caller =
            FsSourceWithFileName "Use.fs" """module Use

let getType (r: Lib.R) = r.GetType()
"""

        Fsi """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int
        """
        |> withAdditionalSourceFiles [ implementation; caller ]
        |> compile
        |> shouldFail
        |> withDiagnostics
                [ Error 3930, Line 8, Col 31, Line 8, Col 43, "The member 'ToString' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'R', because the call would box the value. Byref-like values cannot be boxed."
                  Error 3930, Line 3, Col 26, Line 3, Col 37, "The member 'GetType' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'Lib.R', because the call would box the value. Byref-like values cannot be boxed." ]

    // https://github.com/dotnet/fsharp/issues/7114
    [<FactForNETCOREAPP>]
    let ``Object member an F# byref-like struct in another assembly does not override cannot be called on it`` () =
        let fsLib =
            FSharp """module Lib
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type R =
    val X: int

[<IsByRefLike; Struct>]
type WithOverride =
    val X: int
    override _.ToString() = "WithOverride"
            """
            |> withName "fsLib"

        FSharp """module Use

let noOverride (r: Lib.R) = r.ToString()
let withOverride (r: Lib.WithOverride) = r.ToString()
        """
        |> withReferences [fsLib]
        |> compile
        |> shouldFail
        |> withDiagnostics
                [ Error 3930, Line 3, Col 29, Line 3, Col 41, "The member 'ToString' is inherited from 'System.Object' and cannot be called on a value of the byref-like type 'Lib.R', because the call would box the value. Byref-like values cannot be boxed." ]

    // https://github.com/dotnet/fsharp/issues/7114
    [<FactForNETCOREAPP>]
    let ``The generated ToString of a byref-like record or union can be called with reflectionfree`` () =
        FSharp """module Foo
open System.Runtime.CompilerServices

[<IsByRefLike; Struct>]
type Record = { X: int }

[<IsByRefLike; Struct>]
type Union = U of int

[<EntryPoint>]
let main _ =
    let r = { X = 1 }
    let u = U 1
    if r.ToString() <> "{ X = 1 }" || u.ToString() <> "U(1)" then failwith "unexpected ToString"
    0
        """
        |> withOptions [ "--reflectionfree" ]
        |> asExe
        |> compile
        |> shouldSucceed
        |> withDiagnostics []
        |> run
        |> shouldSucceed
