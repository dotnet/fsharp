// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL

open Xunit
open FSharp.Test
open FSharp.Test.Compiler
open FSharp.Test.Utilities

module CodeGenRegressions_Signatures =

    let private getActualIL (result: CompilationResult) =
        match result with
        | CompilationResult.Success s ->
            match s.OutputPath with
            | Some p ->
                let (_, _, actualIL) = ILChecker.verifyILAndReturnActual [] p [ "// dummy" ]
                actualIL
            | None -> failwith "No output path"
        | _ -> failwith "Compilation failed"

    // https://github.com/dotnet/fsharp/issues/18135
    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Issue_18135_StaticAbstractByrefParams`` () =
        let source = """
module Test

#nowarn "3535"

[<Interface>]
type I =
    static abstract Foo: int inref -> int

type T =
    interface I with
        static member Foo i = i

let f<'T when 'T :> I>() =
    let x = 123
    printfn "%d" ('T.Foo &x)

[<EntryPoint>]
let main _ =
    f<T>()
    0
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/13468
    [<Fact>]
    let ``Issue_13468_OutrefAsByref_IL`` () =
        let csCode = "namespace CSharpLib { public interface IOutTest { void TryGet(string k, out int v); } }"
        let csLib = CSharp csCode |> withName "CSharpLib"
        let fsCode = "module Test\nopen CSharpLib\ntype MyImpl() =\n    interface IOutTest with\n        member this.TryGet(k, v) = v <- 42"
        let actualIL =
            FSharp fsCode
            |> withReferences [csLib]
            |> asLibrary
            |> compile
            |> shouldSucceed
            |> getActualIL
        Assert.Contains("[out]", actualIL)

    // https://github.com/dotnet/fsharp/issues/13468
    [<Fact>]
    let ``Issue_13468_OutrefAsByref_Runtime`` () =
        let csCode = """
namespace CSharpLib {
    public interface IOutTest { bool TryGet(string k, out int v); }
    public static class OutTestHelper {
        public static string Run(IOutTest impl) {
            int v;
            bool ok = impl.TryGet("key", out v);
            return ok ? v.ToString() : "fail";
        }
    }
}"""
        let csLib = CSharp csCode |> withName "CSharpLib"
        let fsCode = """
module Test
open CSharpLib
type MyImpl() =
    interface IOutTest with
        member this.TryGet(k, v) = v <- 42; true

[<EntryPoint>]
let main _ =
    let result = OutTestHelper.Run(MyImpl())
    if result <> "42" then failwithf "Expected 42, got %s" result
    printfn "Success: %s" result
    0
"""
        FSharp fsCode
        |> withReferences [csLib]
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    /// Exe that fails unless the last parameter of the override `ov` has the expected IL in/out flags
    /// and the same modreqs and IsReadOnlyAttribute as the slot parameter.
    let private slotFlagsExe (decls: string) (ovAndSlot: string) (expectedIn: bool) (expectedOut: bool) =
        $"""
module Repro
open System
open System.Runtime.InteropServices

{decls}

let implOf (t: Type) (i: Type) = t.GetInterfaceMap(i).TargetMethods.[0]

[<EntryPoint>]
let main _ =
    let (ov: Reflection.MethodInfo), (slot: Reflection.MethodInfo) = {ovAndSlot}
    let last (m: Reflection.MethodInfo) = m.GetParameters() |> Array.last
    let p, s = last ov, last slot
    let shape (p: Reflection.ParameterInfo) =
        p.GetRequiredCustomModifiers() |> Array.map _.FullName |> Array.toList,
        p.GetCustomAttributes(false) |> Array.exists (fun a -> a.GetType().Name = "IsReadOnlyAttribute")
    let actual = p.IsIn, p.IsOut, shape p
    let expected = {expectedIn.ToString().ToLowerInvariant()}, {expectedOut.ToString().ToLowerInvariant()}, shape s
    if actual <> expected then failwithf "Expected %%A, got %%A" expected actual
    0
"""

    // https://github.com/dotnet/fsharp/issues/21080
    [<Theory>]
    [<InlineData("[<AbstractClass>]\ntype A() =\n    abstract Fill: x: byref<int> * [<Out>] dst: byref<int> -> unit\ntype S() =\n    inherit A()\n    override _.Fill(x: byref<int>, dst: byref<int>) = dst <- x",
                 "typeof<S>.GetMethod \"Fill\", typeof<A>.GetMethod \"Fill\"", false, true)>]
    [<InlineData("type I =\n    abstract Fill: x: byref<int> * [<Out>] dst: byref<int> -> unit\ntype S() =\n    interface I with\n        member _.Fill(x: byref<int>, dst: byref<int>) = dst <- x",
                 "implOf typeof<S> typeof<I>, typeof<I>.GetMethod \"Fill\"", false, true)>]
    [<InlineData("type I =\n    abstract Fill: x: byref<int> * [<Out>] dst: byref<int> -> unit\nlet o = { new I with member _.Fill(x, dst) = dst <- x }",
                 "implOf (o.GetType()) typeof<I>, typeof<I>.GetMethod \"Fill\"", false, true)>]
    [<InlineData("type B() =\n    abstract TryGet: [<Out>] v: byref<int> -> bool\n    default _.TryGet(v: byref<int>) = v <- 1; true",
                 "typeof<B>.GetMethod \"TryGet\", typeof<B>.GetMethod \"TryGet\"", false, true)>]
    [<InlineData("[<AbstractClass>]\ntype A() =\n    abstract Fill: x: byref<int> * [<In>] dst: outref<int> -> unit\ntype S() =\n    inherit A()\n    override _.Fill(_x, dst) = dst <- 0",
                 "typeof<S>.GetMethod \"Fill\", typeof<A>.GetMethod \"Fill\"", true, true)>]
    [<InlineData("[<AbstractClass>]\ntype A() =\n    abstract Fill: dst: outref<int> -> unit\ntype S() =\n    inherit A()\n    override _.Fill(dst) = dst <- 0",
                 "typeof<S>.GetMethod \"Fill\", typeof<A>.GetMethod \"Fill\"", false, true)>]
    [<InlineData("[<AbstractClass>]\ntype A() =\n    abstract Read: src: inref<int> -> int\ntype S() =\n    inherit A()\n    override _.Read(src) = src",
                 "typeof<S>.GetMethod \"Read\", typeof<A>.GetMethod \"Read\"", true, false)>]
    [<InlineData("[<AbstractClass>]\ntype A() =\n    abstract Fill<'T> : [<Out>] dst: byref<'T> -> unit\ntype S() =\n    inherit A()\n    override _.Fill<'T>(dst: byref<'T>) = dst <- Unchecked.defaultof<'T>",
                 "typeof<S>.GetMethod \"Fill\", typeof<A>.GetMethod \"Fill\"", false, true)>]
    [<InlineData("[<AbstractClass>]\ntype A() =\n    abstract Fill: dst: byref<int> -> unit\ntype S() =\n    inherit A()\n    override _.Fill(dst) = dst <- 0",
                 "typeof<S>.GetMethod \"Fill\", typeof<A>.GetMethod \"Fill\"", false, false)>]
    [<InlineData("[<AbstractClass>]\ntype A() =\n    abstract Fill: [<Out>] dst: int[] -> unit\ntype S() =\n    inherit A()\n    override _.Fill(dst) = dst.[0] <- 0",
                 "typeof<S>.GetMethod \"Fill\", typeof<A>.GetMethod \"Fill\"", false, false)>]
    let ``Issue_21080_FSharpSlotInOutFlags_Runtime`` (decls: string, ovAndSlot: string, expectedIn: bool, expectedOut: bool) =
        FSharp(slotFlagsExe decls ovAndSlot expectedIn expectedOut)
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/21080
    [<Fact>]
    let ``Issue_21080_FSharpSlotInOutFlags_CrossAssembly`` () =
        let slotLib =
            FSharp "namespace SlotLib\nopen System.Runtime.InteropServices\n[<AbstractClass>]\ntype A() =\n    abstract Fill: [<Out>] dst: byref<int> -> unit"
            |> asLibrary
            |> withName "SlotLib"

        FSharp(slotFlagsExe "open SlotLib\ntype S() =\n    inherit A()\n    override _.Fill(dst: byref<int>) = dst <- 1" "typeof<S>.GetMethod \"Fill\", typeof<A>.GetMethod \"Fill\"" false true)
        |> withReferences [ slotLib ]
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

