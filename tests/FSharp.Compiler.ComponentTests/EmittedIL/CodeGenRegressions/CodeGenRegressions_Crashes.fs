// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL

open Xunit
open FSharp.Test
open FSharp.Test.Compiler
open FSharp.Test.Utilities

module CodeGenRegressions_Crashes =

    let private getActualIL (result: CompilationResult) =
        match result with
        | CompilationResult.Success s ->
            match s.OutputPath with
            | Some p ->
                let (_, _, actualIL) = ILChecker.verifyILAndReturnActual [] p [ "// dummy" ]
                actualIL
            | None -> failwith "No output path"
        | _ -> failwith "Compilation failed"

    // https://github.com/dotnet/fsharp/issues/18956
    [<Fact>]
    let ``Issue_18956_DecimalConstantInvalidProgram`` () =
        let source = """
module A =
    [<Literal>]
    let B = 42m

[<EntryPoint>]
let main args =
    printfn "%M" A.B
    0
"""
        FSharp source
        |> asExe
        |> withDebug
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/18319
    [<Fact>]
    let ``Issue_18319_LiteralUpcastMissingBox`` () =
        let source = """
module Test

[<Literal>]
let badobj: System.ValueType = 1

[<EntryPoint>]
let main _ =
    System.Console.WriteLine(badobj)
    0
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/18319
    // Second case from issue: literal upcast used as default parameter value
    [<Fact>]
    let ``Issue_18319_LiteralUpcastDefaultParam`` () =
        let source = """
module Test

open System.Runtime.InteropServices

[<Literal>]
let lit: System.ValueType = 1

type C() =
    static member M([<Optional; DefaultParameterValue(lit)>] param: System.ValueType) =
        System.Console.WriteLine(param)

[<EntryPoint>]
let main _ =
    C.M()
    C.M(42)
    0
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14508
    [<Fact>]
    let ``Issue_14508_NativeptrInInterfaces_CompileOnly`` () =
        let source = """
module Test

open Microsoft.FSharp.NativeInterop

type IFoo<'T when 'T : unmanaged> =
    abstract member Pointer : nativeptr<'T>

type Broken() =
    member x.Pointer : nativeptr<int> = Unchecked.defaultof<_>
    interface IFoo<int> with
        member x.Pointer = x.Pointer

type Working<'T when 'T : unmanaged>() =
    member x.Pointer : nativeptr<'T> = Unchecked.defaultof<_>
    interface IFoo<'T> with
        member x.Pointer = x.Pointer
"""
        FSharp source
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14508
    [<Fact>]
    let ``Issue_14508_NativeptrInInterfaces_RuntimeWorking`` () =
        let source = """
open Microsoft.FSharp.NativeInterop

type IFoo<'T when 'T : unmanaged> =
    abstract member Pointer : nativeptr<'T>

type Working<'T when 'T : unmanaged>() =
    member x.Pointer : nativeptr<'T> = Unchecked.defaultof<_>
    interface IFoo<'T> with
        member x.Pointer = x.Pointer

printfn "Working type loaded successfully"
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14508
    [<Fact>]
    let ``Issue_14508_NativeptrInInterfaces_RuntimeBroken`` () =
        let source = """
open Microsoft.FSharp.NativeInterop

type IFoo<'T when 'T : unmanaged> =
    abstract member Pointer : nativeptr<'T>

type Broken() =
    member x.Pointer : nativeptr<int> = Unchecked.defaultof<_>
    interface IFoo<int> with
        member x.Pointer = x.Pointer

let b = Broken()
let p = (b :> IFoo<int>).Pointer
printfn "Broken type loaded and Pointer accessed: %A" p
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14508
    [<Fact>]
    let ``Issue_14508_NativeptrInInterfaceParams`` () =
        let source = """
open Microsoft.FSharp.NativeInterop

type IBar<'T when 'T : unmanaged> =
    abstract member DoSomething : nativeptr<'T> -> unit

type BarImpl() =
    interface IBar<int> with
        member _.DoSomething(_p: nativeptr<int>) = ()

let b = BarImpl()
(b :> IBar<int>).DoSomething(Unchecked.defaultof<_>)
printfn "BarImpl loaded and DoSomething called"
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14508
    [<Fact>]
    let ``Issue_14508_NativeptrInInterfaceParamsAndReturn`` () =
        let source = """
open Microsoft.FSharp.NativeInterop

type ITransform<'T when 'T : unmanaged> =
    abstract member Transform : nativeptr<'T> -> nativeptr<'T>

type TransformImpl() =
    interface ITransform<int> with
        member _.Transform(p: nativeptr<int>) : nativeptr<int> = p

let t = TransformImpl()
let result = (t :> ITransform<int>).Transform(Unchecked.defaultof<_>)
printfn "TransformImpl loaded, result: %A" result
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14508
    [<Fact>]
    let ``Issue_14508_NativeptrInInterfaceParamWithOtherParams`` () =
        let source = """
open Microsoft.FSharp.NativeInterop

type IProcess<'T when 'T : unmanaged> =
    abstract member Process : nativeptr<'T> * int -> unit

type ProcessImpl() =
    interface IProcess<int> with
        member _.Process((_p: nativeptr<int>), (_len: int)) = ()

let p = ProcessImpl()
(p :> IProcess<int>).Process(Unchecked.defaultof<_>, 42)
printfn "ProcessImpl loaded and Process called"
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14508
    [<Fact>]
    let ``Issue_14508_NativeptrMultipleParams`` () =
        let source = """
open Microsoft.FSharp.NativeInterop

type ICopy<'T when 'T : unmanaged> =
    abstract member Copy : nativeptr<'T> * nativeptr<'T> * int -> unit

type CopyImpl() =
    interface ICopy<int> with
        member _.Copy((_src: nativeptr<int>), (_dst: nativeptr<int>), (_len: int)) = ()

let c = CopyImpl()
(c :> ICopy<int>).Copy(Unchecked.defaultof<_>, Unchecked.defaultof<_>, 10)
printfn "CopyImpl loaded and Copy called"
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14492
    // Same-assembly variant: constrained generics inlined into closures trigger Specialize
    [<Fact>]
    let ``Issue_14492_SameAssemblyInline`` () =
        let source = """
module Test

#nowarn "3370"

let inline refEquals<'a when 'a : not struct> (a : 'a) (b : 'a) = obj.ReferenceEquals (a, b)

let inline tee f x = 
    f x
    x

let memoizeLatestRef (f: 'a -> 'b) =
    let cell = ref None
    let f' (x: 'a) =
        match !cell with
        | Some (x', value) when refEquals x' x -> value
        | _ -> f x |> tee (fun y -> cell := Some (x, y))
    f'

module BugInReleaseConfig = 
    let test f x = 
        printfn "%s" (f x)

    let f: string -> string = memoizeLatestRef id

    let run () = test f "ok"

[<EntryPoint>]
let main _ =
    BugInReleaseConfig.run ()
    0
"""
        FSharp source
        |> asExe
        |> withOptimize
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/13447
    [<FactForNETCOREAPP>]
    let ``Issue_13447_TailInstructionCorruption`` () =
        let source = """
module Test
open System
open Microsoft.FSharp.NativeInterop

#nowarn "9" // Uses of this construct may result in the generation of unverifiable .NET IL code

[<Struct>]
type MyResult<'T, 'E> = 
    | Ok of value: 'T 
    | Error of error: 'E

let useStackAlloc () : MyResult<int, string> =
    let ptr = NativePtr.stackalloc<byte> 100
    let span = Span<byte>(NativePtr.toVoidPtr ptr, 100)
    span.[0] <- 42uy
    Ok (int span.[0])

let test () =
    match useStackAlloc () with
    | Ok v -> v
    | Error _ -> -1
"""
        let actualIL =
            FSharp source
            |> asLibrary
            |> withOptimize
            |> compile
            |> shouldSucceed
            |> getActualIL

        let useStackAllocIdx = actualIL.IndexOf("useStackAlloc")
        Assert.True(useStackAllocIdx >= 0, "useStackAlloc method not found in IL")
        let methodEnd = actualIL.IndexOf("\n    } ", useStackAllocIdx)
        let methodIL = if methodEnd > 0 then actualIL.Substring(useStackAllocIdx, methodEnd - useStackAllocIdx) else actualIL.Substring(useStackAllocIdx)
        Assert.DoesNotContain("tail.", methodIL)

    // https://github.com/dotnet/fsharp/issues/11132
    [<FactForNETCOREAPP>]
    let ``Issue_11132_VoidptrDelegate`` () =
        let source = """
module Test
#nowarn "9"

open System

type MyDelegate = delegate of voidptr -> unit

let method (ptr: voidptr) = ()

let getDelegate (m: voidptr -> unit) : MyDelegate = MyDelegate(m)

let test() =
    let d = getDelegate method
    d.Invoke(IntPtr.Zero.ToPointer())

do test()
"""
        FSharp source
        |> asExe
        |> withOptimize
        |> compileAndRun
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/14492
    // Variant: cross-assembly inlining with constrained generics triggers Specialize closure
    [<Fact>]
    let ``Issue_14492_CrossAssemblyInline`` () =
        let lib = FSharp """
module Lib

let inline refEquals<'a when 'a : not struct> (a : 'a) (b : 'a) = obj.ReferenceEquals (a, b)

let inline tee f x = 
    f x
    x
"""                     |> withOptimize
                        |> asLibrary

        let app = FSharp """
module App

open Lib

let memoizeLatestRef (f: 'a -> 'b) =
    let cell = ref None
    let f' (x: 'a) =
        match cell.Value with
        | Some (x', value) when refEquals x' x -> value
        | _ -> f x |> tee (fun y -> cell.Value <- Some (x, y))
    f'

module Test = 
    let f: string -> string = memoizeLatestRef id
    let run () = printfn "%s" (f "ok")

[<EntryPoint>]
let main _ = Test.run(); 0
"""
        app
        |> withOptimize
        |> asExe
        |> withReferences [lib]
        |> compileAndRun
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/20732
    [<Fact>]
    let ``Issue_20732_ForLoopBoundLocalReusesLiveLocal`` () =
        FSharp """
module Test

let add (a: int) (b: int) = a + b

let lastFromStart k =
    add (k * 100)
        (let mutable last = -1
         for i in (let d = k - 1 in if d > 0 then d else 0) .. 3 do last <- i
         last)

let lastBeforeLength (xs: int[]) (ys: int[]) k =
    add (k * 100)
        (let mutable last = -1
         for i in 0 .. (let d = k - 1 in if d > 0 then xs else ys).Length - 1 do last <- i
         last)

[<EntryPoint>]
let main _ =
    for k in 0 .. 2 do
        if lastFromStart k <> k * 100 + 3 then failwithf "start, k = %d" k
        if lastBeforeLength [| 1; 2; 3 |] [| 1; 2 |] k <> k * 100 + (if k > 1 then 2 else 1) then failwithf "length, k = %d" k
    0
"""
        |> withOptimize
        |> asExe
        |> compileAndRun
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/21077
    [<TheoryForNETCOREAPP>]
    [<InlineData("pattern variable", """
    let s = match o with :? int as v -> ReadOnlySpan<int>(&v) | _ -> ReadOnlySpan<int>.Empty
    let mutable w = 99
    keep &w
    s.[0] * 1000 + w""", 48099)>]
    [<InlineData("nested let", """
    let s = (let mutable y = 48 in Span<int>(&y))
    let mutable w = 99
    keep &w
    s.[0] * 1000 + w""", 48099)>]
    [<InlineData("if branch", """
    let s = if n > 0 then (let mutable y = 48 in Span<int>(&y)) else Span<int>.Empty
    let mutable w = 99
    keep &w
    s.[0] * 1000 + w""", 48099)>]
    [<InlineData("try finally", """
    let s = try (let mutable y = 48 in Span<int>(&y)) finally ()
    let mutable w = 99
    keep &w
    s.[0] * 1000 + w""", 48099)>]
    [<InlineData("while condition", """
    let mutable s = Span<int>.Empty
    let mutable r = 0
    let mutable i = 0
    while (s <- (let mutable y = 48 in Span<int>(&y)); i < 1) do
        let mutable w = 99
        keep &w
        r <- s.[0] * 1000 + w
        i <- i + 1
    r""", 48099)>]
    [<InlineData("call arguments", """
    combine (let mutable a = 48 in ReadOnlySpan<int>(&a)) (let mutable b = 99 in ReadOnlySpan<int>(&b))""", 48099)>]
    [<InlineData("loop reuses earlier slot", """
    let mutable s = Span<int>.Empty
    let mutable r = 0
    for i in 0 .. n do
        r <- (let a = i + 98 in if i = 1 then s.[0] * 1000 + a else 0)
        s <- (let mutable y = 48 in Span<int>(&y))
    r""", 48099)>]
    [<InlineData("native pointer", """
    let p = (let mutable y = 48 in &&y)
    let mutable w = 99
    keep &w
    NativePtr.read p * 1000 + w""", 48099)>]
    [<InlineData("Unsafe.AsPointer", """
    let p = (let mutable y = 48 in Unsafe.AsPointer(&y))
    let mutable w = 99
    keep &w
    NativePtr.read (NativePtr.ofVoidPtr<int> p) * 1000 + w""", 48099)>]
    [<InlineData("closure body", """
    (fun () ->
        let s = (let mutable y = 48 in Span<int>(&y))
        let mutable w = 99
        keep &w
        s.[0] * 1000 + w) ()""", 48099)>]
    [<InlineData("sequence finally", """
    let r = ref 0
    for _ in seq { try yield 1 finally (
                     let p = (let mutable y = 48 in &&y)
                     let mutable w = 99
                     keep &w
                     r.Value <- NativePtr.read p * 1000 + w) } do ()
    r.Value""", 48099)>]
    [<InlineData("int64 array comprehension", """
    let arr =
        [| for _ in int64 n .. int64 n ->
             let s = (let mutable y = 48 in Span<int>(&y))
             let mutable w = 99
             keep &w
             s.[0] * 1000 + w |]
    arr.[0]""", 48099)>]
    [<InlineData("callee retains address", """
    (let mutable y = 48 in save &y)
    let mutable w = 99
    keep &w
    NativePtr.read (NativePtr.ofNativeInt<int> saved) * 1000 + w""", 48099)>]
    [<InlineData("callee returns address in record", """
    let h = (let mutable y = 48 in wrap &y)
    let mutable w = 99
    keep &w
    NativePtr.read (NativePtr.ofNativeInt<int> h.P) * 1000 + w""", 48099)>]
    [<InlineData("callee returns address in array", """
    let a = (let mutable y = 48 in wrapArray &y)
    let mutable w = 99
    keep &w
    NativePtr.read (NativePtr.ofNativeInt<int> a.[0]) * 1000 + w""", 48099)>]
    let ``Issue_21077_AddressTakenLocalSlotReuse`` (_case: string, body: string, expected: int) =
        let source = $"""
module Test
#nowarn "9" "51"
open System
open System.Runtime.CompilerServices
open Microsoft.FSharp.NativeInterop

[<MethodImpl(MethodImplOptions.NoInlining)>]
let keep (r: byref<int>) = r <- r + 0

[<MethodImpl(MethodImplOptions.NoInlining)>]
let combine (a: ReadOnlySpan<int>) (b: ReadOnlySpan<int>) = a.[0] * 1000 + b.[0]

let addressOf (r: byref<int>) = NativePtr.toNativeInt (NativePtr.ofVoidPtr<int> (Unsafe.AsPointer(&r)))

let mutable saved = 0n

[<MethodImpl(MethodImplOptions.NoInlining)>]
let save (r: byref<int>) = saved <- addressOf &r

type Holder = {{ P: nativeint }}

[<MethodImpl(MethodImplOptions.NoInlining)>]
let wrap (r: byref<int>) = {{ P = addressOf &r }}

[<MethodImpl(MethodImplOptions.NoInlining)>]
let wrapArray (r: byref<int>) = [| addressOf &r |]

[<MethodImpl(MethodImplOptions.NoInlining)>]
let test (o: obj) (n: int) : int =
{body}

[<EntryPoint>]
let main _ =
    let r = test (box 48) 1
    printfn "%%d" r
    if r = {expected} then 0 else 1
"""
        for optimize in [ true; false ] do
            FSharp source
            |> withOptimization optimize
            |> asExe
            |> compileAndRun
            |> shouldSucceed
            |> withStdOutContains (string expected)
            |> ignore

    [<Fact>]
    let ``Issue_21077_LocalSlotSharingIL`` () =
        FSharp """
module Test
#nowarn "9" "51"
open Microsoft.FSharp.NativeInterop

let keep (r: byref<int>) = r <- r + 0

let inline witnessCopy (x: ^T) =
    let p = (let mutable y = 48 in &&y)
    let mutable w = 99
    keep &w
    NativePtr.read p * 1000 + w + int x

let sequentialScopes (n: int) =
    let a = (let x = n + 1 in x * x)
    let b = (let y = n + 2 in y * y)
    a + b

let byrefLocals (arr: int[]) =
    let a = (let r = &arr.[0] in r <- r + 1; r)
    let b = (let r2 = &arr.[1] in r2 <- r2 + 2; r2)
    a + b

let receiverTemps () = string 1 + string 2 + string 3 + string 4 + string 5
"""
        |> withOptimize
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static int32  sequentialScopes(int32 n) cil managed
  {
    
    .maxstack  5
    .locals init (int32 V_0)
    IL_0000:  ldarg.0
    IL_0001:  ldc.i4.1
    IL_0002:  add
    IL_0003:  stloc.0
    IL_0004:  ldloc.0
    IL_0005:  ldloc.0
    IL_0006:  mul
    IL_0007:  ldarg.0
    IL_0008:  ldc.i4.2
    IL_0009:  add
    IL_000a:  stloc.0
    IL_000b:  ldloc.0
    IL_000c:  ldloc.0
    IL_000d:  mul
    IL_000e:  add
    IL_000f:  ret
  }"""
            """
  .method public static int32  byrefLocals(int32[] arr) cil managed
  {
    
    .maxstack  6
    .locals init (int32& V_0)"""
            """
  .method public static string  receiverTemps() cil managed
  {
    
    .maxstack  8
    .locals init (int32 V_0,
             int32 V_1,
             int32 V_2,
             int32 V_3,
             int32 V_4)"""
            """
  .method public static int32  witnessCopy$W<T>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!T,int32> op_Explicit,
                                                !!T x) cil managed
  {
    
    .maxstack  5
    .locals init (native int V_0,
             int32 V_1,
             int32 V_2)"""
        ]
