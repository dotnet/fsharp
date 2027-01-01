// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module ``Tail Calls`` =
    // Regression test for DevDiv:72571

    let private compileWithTailCalls opts =
        opts |> ignoreWarnings |> withOptions ["-g"; "--optimize-"; "--tailcalls+"] |> compile

    let private compileWithoutTailCalls opts =
        opts |> ignoreWarnings |> withOptions ["-g"; "--optimize-"; "--tailcalls-"] |> compile

    [<Fact>]
    let ``TailCall 01``() =
        FSharp """
module TailCall01
let foo(x:int, y) = printfn "%d" x
let run() = let x = 0 in foo(x,5)
        """
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static void  foo<a>(int32 x,
                                     !!a y) cil managed
  {
        
    .maxstack  8
    IL_0000:  ldstr      "%d"
    IL_0005:  newobj     instance void class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`5<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit,int32>::.ctor(string)
    IL_000a:  call       !!0 [FSharp.Core]Microsoft.FSharp.Core.ExtraTopLevelOperators::PrintFormatLine<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>>(class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`4<!!0,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit>)
    IL_000f:  ldarg.0
    IL_0010:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>::Invoke(!0)
    IL_0015:  pop
    IL_0016:  ret
  } 
            """
            """
  .method public static void  run() cil managed
  {

    .maxstack  4
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.0
    IL_0001:  stloc.0
    IL_0002:  ldloc.0
    IL_0003:  ldc.i4.5
    IL_0004:  tail.
    IL_0006:  call       void TailCall01::foo<int32>(int32,
                                                     !!0)
    IL_000b:  ret
  }
            """]


    [<Fact>]
    let ``TailCall 02``() =
        FSharp """
module TailCall02
let foo(x:int byref) = x
let run() = let mutable x = 0 in foo(&x)
        """
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static int32  foo(int32& x) cil managed
  {

    .maxstack  8
    IL_0000:  ldarg.0
    IL_0001:  ldobj      [runtime]System.Int32
    IL_0006:  ret
  }
            """
            """
  .method public static int32  run() cil managed
  {

    .maxstack  3
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.0
    IL_0001:  stloc.0
    IL_0002:  ldloca.s   V_0
    IL_0004:  call       int32 TailCall02::foo(int32&)
    IL_0009:  ret
  }
            """
            ]

    [<Fact>]
    let ``TailCall 03``() =
        FSharp """
module TailCall03
let foo (x:int byref) (y:int byref) z = printfn "%d" (x+y)
let run() = let mutable x = 0 in foo &x &x 5
        """
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static void  foo<a>(int32& x,
                                     int32& y,
                                     !!a z) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 03 00 00 00 01 00 00 00 01 00 00 00 01 00 
                                                                                                                        00 00 00 00 ) 
        
    .maxstack  8
    IL_0000:  ldstr      "%d"
    IL_0005:  newobj     instance void class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`5<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit,int32>::.ctor(string)
    IL_000a:  call       !!0 [FSharp.Core]Microsoft.FSharp.Core.ExtraTopLevelOperators::PrintFormatLine<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>>(class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`4<!!0,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit>)
    IL_000f:  ldarg.0
    IL_0010:  ldobj      [runtime]System.Int32
    IL_0015:  ldarg.1
    IL_0016:  ldobj      [runtime]System.Int32
    IL_001b:  add
    IL_001c:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>::Invoke(!0)
    IL_0021:  pop
    IL_0022:  ret
  } 
            """
            """
  .method public static void  run() cil managed
  {

    .maxstack  5
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.0
    IL_0001:  stloc.0
    IL_0002:  ldloca.s   V_0
    IL_0004:  ldloca.s   V_0
    IL_0006:  ldc.i4.5
    IL_0007:  call       void TailCall03::foo<int32>(int32&,
                                                     int32&,
                                                     !!0)
    IL_000c:  nop
    IL_000d:  ret
  }
            """
            ]

    [<Fact>]
    let ``TailCall 04``() =
        FSharp """
module TailCall04
let foo(x:int byref, y) = printfn "%d" x
let run() = let mutable x = 0 in foo(&x,5)
        """
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static void  foo<a>(int32& x,
                                     !!a y) cil managed
  {
    
    .maxstack  8
    IL_0000:  ldstr      "%d"
    IL_0005:  newobj     instance void class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`5<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit,int32>::.ctor(string)
    IL_000a:  call       !!0 [FSharp.Core]Microsoft.FSharp.Core.ExtraTopLevelOperators::PrintFormatLine<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>>(class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`4<!!0,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit>)
    IL_000f:  ldarg.0
    IL_0010:  ldobj      [runtime]System.Int32
    IL_0015:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>::Invoke(!0)
    IL_001a:  pop
    IL_001b:  ret
  } 
            """
            """
  .method public static void  run() cil managed
  {

    .maxstack  4
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.0
    IL_0001:  stloc.0
    IL_0002:  ldloca.s   V_0
    IL_0004:  ldc.i4.5
    IL_0005:  call       void TailCall04::foo<int32>(int32&,
                                                     !!0)
    IL_000a:  nop
    IL_000b:  ret

            """
            ]

    [<Fact>]
    let ``TailCall 05``() =
        FSharp """
module TailCall05
let foo(x:int byref, y:int byref, z) = printfn "%d" (x+y)
let run() = let mutable x = 0 in foo(&x,&x,5)
        """
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static void  foo<a>(int32& x,
                                     int32& y,
                                     !!a z) cil managed
  {
        
    .maxstack  8
    IL_0000:  ldstr      "%d"
    IL_0005:  newobj     instance void class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`5<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit,int32>::.ctor(string)
    IL_000a:  call       !!0 [FSharp.Core]Microsoft.FSharp.Core.ExtraTopLevelOperators::PrintFormatLine<class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>>(class [FSharp.Core]Microsoft.FSharp.Core.PrintfFormat`4<!!0,class [runtime]System.IO.TextWriter,class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit>)
    IL_000f:  ldarg.0
    IL_0010:  ldobj      [runtime]System.Int32
    IL_0015:  ldarg.1
    IL_0016:  ldobj      [runtime]System.Int32
    IL_001b:  add
    IL_001c:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>::Invoke(!0)
    IL_0021:  pop
    IL_0022:  ret
  } 
            """
            """
  .method public static void  run() cil managed
  {

    .maxstack  5
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.0
    IL_0001:  stloc.0
    IL_0002:  ldloca.s   V_0
    IL_0004:  ldloca.s   V_0
    IL_0006:  ldc.i4.5
    IL_0007:  call       void TailCall05::foo<int32>(int32&,
                                                     int32&,
                                                     !!0)
    IL_000c:  nop
    IL_000d:  ret
  }
            """
            ]

    [<Fact>]
    let ``TailCall 06 - No tail call with pinned locals``() =
        FSharp """
module TailCall06
let foo(x:int, y) = printfn "%d" x
let run() = 
    use ptr = fixed [| 1; 2; 3 |]
    foo(42, 5)
        """
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
    IL_0034:  ldc.i4.s   42
    IL_0036:  ldc.i4.5
    IL_0037:  call       void TailCall06::foo<int32>(int32,
                                                     !!0)
            """
            ]

    [<Fact>]
    let ``TailCall 07 - No tail call with pinned locals in recursive function``() =
        FSharp """
module TailCall07
let rec countdown n = 
    use ptr = fixed [| n |]
    if n <= 0 then 
        0
    else 
        countdown (n - 1)
        """
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
.locals init (native int V_0,
             int32[] V_1,
             int32& pinned V_2)
            """
            ]

    [<Fact>]
    let ``TailCall 08 - No tail call when pinning local byref``() =
        FSharp """
module TailCall08

open Microsoft.FSharp.NativeInterop
open System.Runtime.CompilerServices

[<MethodImpl(MethodImplOptions.NoInlining)>]
let bar (pValue: nativeptr<int>) : unit =
    let value = NativePtr.read pValue
    printfn "value = %A" value

[<MethodImpl(MethodImplOptions.NoInlining)>]
let foo() =
    let mutable value = 42
    use ptr = fixed &value
    bar ptr

[<EntryPoint>]
let main _ =
    foo()
    0
        """
        |> asExe
        |> compileWithTailCalls
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> verifyOutput "value = 42\n"

    [<Fact>]
    let ``TailCall 09 - Debug self tail call is a call``() =
        FSharp """
module TailCall09

let rec loop (n: int) =
    if n = 0 then
        0
    else
        loop (n - 1)
"""
        |> compileWithoutTailCalls
        |> shouldSucceed
        |> verifyILPresent [ "call       int32 TailCall09::loop(int32)" ]

    [<Fact>]
    let ``TailCall 10 - Debug self tail call in a closure is a call``() =
        FSharp """
module TailCall10

let run (n: int) =
    let rec loop (i: int) =
        if i = 0 then
            n
        else
            loop (i - 1)

    loop
"""
        |> compileWithoutTailCalls
        |> shouldSucceed
        |> verifyILPresent [ "callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,int32>::Invoke(!0)" ]

    [<Fact>]
    let ``TailCall 11 - Debug self tail call with tailcalls on is a tail call``() =
        FSharp """
module TailCall11

let rec loop (n: int) =
    if n = 0 then
        0
    else
        loop (n - 1)
"""
        |> compileWithTailCalls
        |> shouldSucceed
        |> verifyILPresent [ "tail."; "call       int32 TailCall11::loop(int32)" ]

    // 'read' and 'C' make a call that counts as a critical tail call, so callers get 'tail.', but contain no 'tail.'
    // themselves: the call has a byref argument.
    let private addressOfLocalPrelude = """
module TailCallAddressOfLocal
open System
open System.Runtime.CompilerServices
open System.Runtime.InteropServices
type Get = delegate of byref<int> -> int
let get = Get(fun r -> r)
[<MethodImpl(MethodImplOptions.NoInlining)>]
let read (s: Span<int>) : int = get.Invoke(&s.[0])
[<MethodImpl(MethodImplOptions.NoInlining)>]
let same (s: Span<int>) : Span<int> = s
[<Sealed>]
type C() =
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    static member ReadAt(i: int, s: Span<int>) : int = get.Invoke(&s.[i])
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    static member Wrap(r: byref<int>, i: int) : Span<int> = Span<int>(&r).Slice i
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    static member Parse(s: string, d: byref<int>) : bool = Int32.TryParse(s, &d)
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member _.Read(s: Span<int>) : int = get.Invoke(&s.[0])
type Box() =
    [<DefaultValue>]
    val mutable V: int
[<Struct; NoEquality; NoComparison>]
type S = { mutable F: int }
[<Struct; NoEquality; NoComparison>]
type Buf(a: int[]) =
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member _.AsSpan() = Span<int>(a)
[<Struct; IsByRefLike>]
type Holder =
    val mutable Sp: Span<int>
    val mutable N: int
    new(s) = { Sp = s; N = 0 }
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member h.Get() : Span<int> = h.Sp
[<Struct; IsByRefLike; NoEquality; NoComparison>]
type Rec = { R: Span<int>; Tag: int }
"""

    // 'tail.' lets the runtime discard the caller's frame, and a self call compiled as a loop reuses it, so neither may
    // happen while an argument holds the address of a local (#21056). Other tail calls and loops must stay.
    [<TheoryForNETCOREAPP>]
    [<InlineData("call an IL method with a span over a local", "call", "7", """
let run () =
    let mutable x = 7
    let f = Func<Span<int>, int>(fun s -> s.[0])
    f.Invoke(Span<int>(&x))""")>]
    [<InlineData("call a function with a span over a local", "call", "7", """
let run () =
    let mutable x = 7
    read (Span<int>(&x))""")>]
    [<InlineData("call a tupled member with a span over a local", "call", "7", """
let run () =
    let mutable x = 7
    C.ReadAt(0, Span<int>(&x))""")>]
    [<InlineData("call an instance member with a span over a local", "call", "7", """
let run () =
    let mutable x = 7
    C().Read(Span<int>(&x))""")>]
    [<InlineData("call a function with a span from CreateSpan", "call", "7", """
let run () =
    let mutable x = 7
    read (MemoryMarshal.CreateSpan(&x, 1))""")>]
    [<InlineData("self call with &x", "call", "1", """
let rec go (r: byref<int>) (n: int) : int =
    let mutable x = n
    if n = 0 then r else go &x (n - 1)
let run () =
    let mutable h = 9
    go &h 3""")>]
    [<InlineData("self call with &s.F", "call", "1", """
let rec go (r: byref<int>) (n: int) : int =
    let mutable s = { F = n }
    if n = 0 then r else go &s.F (n - 1)
let run () =
    let mutable h = 9
    go &h 3""")>]
    [<InlineData("self call with &v.X of an IL struct", "call", "1", """
let rec go (r: byref<float32>) (n: int) : int =
    let mutable v = System.Numerics.Vector2(float32 n, 0.0f)
    if n = 0 then int r else go &v.X (n - 1)
let run () =
    let mutable h = 9.0f
    go &h 3""")>]
    [<InlineData("tupled self call with &x", "call", "1", """
let rec go (r: byref<int>, n: int) : int =
    let mutable x = n
    if n = 0 then r else go (&x, n - 1)
let run () =
    let mutable h = 9
    go (&h, 3)""")>]
    [<InlineData("self call with a span over a local", "call", "1", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n
    if n = 0 then s.[0] else go (Span<int>(&x)) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span over a field of a local", "call", "1", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = { F = n }
    if n = 0 then s.[0] else go (Span<int>(&x.F)) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span converted to a ReadOnlySpan", "call", "1", """
let rec go (s: ReadOnlySpan<int>) (n: int) : int =
    let mutable x = n
    if n = 0 then s.[0] else go (Span<int>(&x)) (n - 1)
let run () = go (ReadOnlySpan<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span passed through a function", "call", "1", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n
    if n = 0 then s.[0] else go (same (Span<int>(&x))) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span from a tupled member", "call", "1", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n
    if n = 0 then s.[0] else go (C.Wrap(&x, 0)) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("loop over Slice", "loop", "1000000", """
let rec go (s: ReadOnlySpan<char>) (acc: int) : int =
    if s.IsEmpty then acc else go (s.Slice 1) (acc + 1)
let run () = go (String('a', 1000000).AsSpan()) 0""")>]
    [<InlineData("loop passing its byref on", "loop", "1000000", """
let rec go (r: byref<int>) (n: int) : int =
    if n = 0 then r
    else
        r <- r + 1
        go &r (n - 1)
let run () =
    let mutable h = 0
    go &h 1000000""")>]
    [<InlineData("loop passing a field of an incoming byref", "loop", "1000000", """
let rec go (s: byref<S>) (r: byref<int>) (n: int) : int =
    if n = 0 then r
    else
        r <- r + 1
        go &s &s.F (n - 1)
let run () =
    let mutable s = { F = 0 }
    go &s &s.F 1000000""")>]
    [<InlineData("loop passing the address of a field of a class", "loop", "1000000", """
let rec go (r: byref<int>) (b: Box) (n: int) : int =
    if n = 0 then r
    else
        r <- r + 1
        go &b.V b (n - 1)
let run () =
    let b = Box()
    go &b.V b 1000000""")>]
    [<InlineData("loop passing a span over an array", "loop", "5", """
let rec go (s: Span<int>) (a: int[]) (n: int) : int =
    if n = 0 then s.[0] else go (Span<int>(a)) a (n - 1)
let run () = go (Span<int>([| 9 |])) [| 5 |] 1000000""")>]
    [<InlineData("loop passing the address of a module value", "loop", "1000000", """
let mutable total = 0
let rec go (r: byref<int>) (n: int) : int =
    if n = 0 then r
    else
        r <- r + 1
        go &total (n - 1)
let run () = go &total 1000000""")>]
    [<InlineData("loop passing a span from a struct's member", "loop", "5", """
let rec go (s: Span<int>) (b: Buf) (n: int) : int =
    let mutable c = b
    if n = 0 then s.[0] else go (c.AsSpan()) b (n - 1)
let run () = go (Span<int>([| 9 |])) (Buf [| 5 |]) 1000000""")>]
    [<InlineData("self call with a span bound by let", "call", "7101", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        let t = Span<int>(&x)
        t.[0] <- t.[0] + 100
        go t (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a slice of a span over a local", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0] else go (Span<int>(&x).Slice 0) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span chosen by if", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0] else go (if n > 100 then s else Span<int>(&x)) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span chosen by match", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0] else go (match n with 100 -> s | _ -> Span<int>(&x)) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span assigned to a local", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    let mutable t = s
    if n = 0 then s.[0]
    else
        t <- Span<int>(&x)
        go t (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span after a side effect", "call", "7001", """
let mutable count = 0
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0] else go (count <- count + 1; Span<int>(&x)) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span read from a struct's field", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        let h = Holder(Span<int>(&x))
        go h.Sp (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a slice of a span bound by let", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        let t = Span<int>(&x)
        go (t.Slice 0) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span from a member of a struct", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        let mutable h = Holder(Span<int>(&x))
        go (h.Get()) (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span read from a record", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        let h = { R = Span<int>(&x); Tag = n }
        go h.R (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span stored in a struct's field", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    let mutable h = Holder(s)
    if n = 0 then s.[0]
    else
        h.Sp <- Span<int>(&x)
        go h.Sp (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span stored through a byref to a field", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    let mutable h = Holder(s)
    if n = 0 then s.[0]
    else
        let r = &h.Sp
        r <- Span<int>(&x)
        go h.Sp (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span stored through a byref", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    let mutable t = s
    if n = 0 then s.[0]
    else
        let r = &t
        r <- Span<int>(&x)
        go t (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span read through a byref", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        let mutable t = Span<int>(&x)
        let r = &t
        go r (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span stored through a byref chosen by if", "call", "7001", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    let mutable t = s
    let mutable u = s
    if n = 0 then s.[0]
    else
        let r = if n > 0 then &t else &u
        r <- Span<int>(&x)
        go t (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("self call with a span stored through a byref after a side effect", "call", "7001", """
let mutable count = 0
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    let mutable t = s
    if n = 0 then s.[0]
    else
        let r = (count <- count + 1; &t)
        r <- Span<int>(&x)
        go t (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("loop passing an int read through a byref to a field", "loop", "9", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n
    let mutable h = Holder(Span<int>(&x))
    h.N <- n - 1
    let r = &h.N
    if n = 0 then s.[0] else go s r
let run () = go (Span<int>([| 9 |])) 1000000""")>]
    [<InlineData("self call with a span from an extension member", "call", "7001", """
type Span<'T> with
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member s.Me = s
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        let t = Span<int>(&x)
        go t.Me (n - 1)
let run () = go (Span<int>([| 9 |])) 3""")>]
    [<InlineData("loop passing a span from an extension member", "loop", "9", """
type Span<'T> with
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member s.Me = s
let rec go (s: Span<int>) (n: int) : int =
    if n = 0 then s.[0] else go s.Me (n - 1)
let run () = go (Span<int>([| 9 |])) 1000000""")>]
    [<InlineData("loop with a side effect before the argument", "loop", "9", """
let mutable count = 0
let rec go (s: Span<int>) (n: int) : int =
    if n = 0 then s.[0] else go (count <- count + 1; s.Slice 0) (n - 1)
let run () = go (Span<int>([| 9 |])) 1000000""")>]
    [<InlineData("loop passing a struct's field", "loop", "9", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable h = Holder(s)
    h.Sp <- s.Slice 0
    if n = 0 then s.[0] else go h.Sp (n - 1)
let run () = go (Span<int>([| 9 |])) 1000000""")>]
    [<InlineData("loop passing a record's field", "loop", "9", """
let rec go (s: Span<int>) (n: int) : int =
    let h = { R = s; Tag = n }
    if n = 0 then s.[0] else go h.R (n - 1)
let run () = go (Span<int>([| 9 |])) 1000000""")>]
    [<InlineData("loop storing through a byref", "loop", "9", """
let rec go (s: Span<int>) (n: int) : int =
    let mutable t = s
    let r = &t
    r <- s.Slice 0
    if n = 0 then s.[0] else go r (n - 1)
let run () = go (Span<int>([| 9 |])) 1000000""")>]
    [<InlineData("self call with the address of a span", "call", "1", """
let rec go (r: byref<Span<int>>) (n: int) : int =
    let mutable t = Span<int>([| n |])
    if n = 0 then r.[0] else go &t (n - 1)
let run () =
    let mutable s = Span<int>([| 9 |])
    go &s 3""")>]
    [<InlineData("loop slicing a span next to a span over a local", "loop", "1000000", """
let bump (s: Span<int>) : unit = s.[0] <- s.[0] + 1
let rec go (s: Span<int>) (acc: int) : int =
    if s.IsEmpty then acc
    else
        let mutable x = s.[0]
        bump (Span<int>(&x))
        go (s.Slice 1) (acc + x)
let run () = go (Span<int>(Array.zeroCreate<int> 1000000)) 0""")>]
    [<InlineData("loop passing a bool an IL method made from &d", "loop", "1", """
let rec go (n: int) (ok: bool) : int =
    let mutable d = 0
    if n = 0 then (if ok then 1 else 0) else go (n - 1) (Int32.TryParse("7", &d))
let run () = go 1000000 false""")>]
    [<InlineData("loop passing a bool a member made from &d", "loop", "1", """
let rec go (n: int) (ok: bool) : int =
    let mutable d = 0
    if n = 0 then (if ok then 1 else 0) else go (n - 1) (C.Parse("7", &d))
let run () = go 1000000 false""")>]
    [<InlineData("tail call with an int", "tail", "7", """
let f = Func<int, int>(fun i -> i)
let run () = f.Invoke 7""")>]
    [<InlineData("tail call passing an incoming span on", "tail", "7", """
let forward (s: Span<int>) : int = read s
let run () =
    let mutable x = 7
    let y = forward (Span<int>(&x))
    y + 0""")>]
    [<InlineData("tail calls over Slice in mutual recursion", "tail", "1", """
let rec even (s: ReadOnlySpan<char>) : int = if s.IsEmpty then 1 else odd (s.Slice 1)
and odd (s: ReadOnlySpan<char>) : int = if s.IsEmpty then 0 else even (s.Slice 1)
let run () = even (String('a', 1000000).AsSpan())""")>]
    let ``Tail calls and loops with the address of a local`` (_case: string) (shape: string) (expected: string) (source: string) =
        let main = "\n[<EntryPoint>]\nlet main _ =\n    printfn \"%d\" (run ())\n    0\n"

        let result =
            FSharp(addressOfLocalPrelude + source + main)
            |> asExe
            |> ignoreWarnings
            |> withOptions [ "--optimize+"; "--tailcalls+" ]
            |> compile
            |> shouldSucceed

        match shape with
        | "call" -> result |> verifyILNotPresent [ "tail."; "br.s       IL_0000" ]
        | "loop" -> result |> verifyILPresent [ "br.s       IL_0000" ]
        | _ -> result |> verifyILPresent [ "tail." ]

        result |> run |> shouldSucceed |> verifyOutput (expected + "\n") |> ignore

    // The fields of a C# struct are read and written by IL instructions in the typed tree
    [<TheoryForNETCOREAPP>]
    [<InlineData("read", "let h = CsHolder(Span<int>(&x))\n        go h.S (n - 1)")>]
    [<InlineData("read of a readonly field", "let h = CsHolder(Span<int>(&x))\n        go h.R (n - 1)")>]
    [<InlineData("write through a byref", "let mutable h = CsHolder(s)\n        let r = &h.S\n        r <- Span<int>(&x)\n        go h.S (n - 1)")>]
    [<InlineData("write", "let mutable h = CsHolder(s)\n        h.S <- Span<int>(&x)\n        go h.S (n - 1)")>]
    let ``No loop with a span over a local in a field of a C# struct`` (_case: string) (body: string) =
        let csLib =
            CSharp """
using System;
public ref struct CsHolder { public Span<int> S; public readonly Span<int> R; public CsHolder(Span<int> s) { S = s; R = s; } }"""
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "CsLib"

        FSharp $"""
module TailCallCSharpField
open System
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7000
    if n = 0 then s.[0]
    else
        {body}
[<EntryPoint>]
let main _ =
    printfn "%%d" (go (Span<int>([| 9 |])) 3)
    0
"""
        |> withReferences [ csLib ]
        |> asExe
        |> ignoreWarnings
        |> withOptions [ "--optimize+"; "--tailcalls+" ]
        |> compileExeAndRun
        |> shouldSucceed
        |> verifyOutput "7001\n"
        |> ignore
