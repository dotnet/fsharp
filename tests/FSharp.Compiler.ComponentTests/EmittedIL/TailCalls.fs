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

    let private compileOptimizedWithTailCalls opts =
        opts |> ignoreWarnings |> withOptions ["--optimize+"; "--tailcalls+"] |> compile

    let private verifyILThenRun il expectedOutput result =
        result |> verifyIL il
        result |> run |> shouldSucceed |> verifyOutput expectedOutput |> ignore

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

    // A call must not drop the frame with 'tail.' while an argument holds the address of one of its locals: '&x', or a
    // byref-like value made from it, such as 'Span<int>(&x)' (#21056).
    [<FactForNETCOREAPP>]
    let ``TailCall 12 - No tail call to an IL method with a Span argument``() =
        FSharp """
module TailCall12
open System
let run () : int =
    let mutable x = 7443
    let f = Func<Span<int>, int>(fun s -> s.[0])
    f.Invoke(Span<int>(&x))
"""
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static int32  run() cil managed
  {

    .maxstack  4
    .locals init (int32 V_0)
    IL_0000:  ldc.i4     0x1d13
    IL_0005:  stloc.0
    IL_0006:  ldnull
    IL_0007:  ldftn      int32 TailCall12/run@6::Invoke(valuetype [runtime]System.Span`1<int32>)
    IL_000d:  newobj     instance void class [runtime]System.Func`2<valuetype [runtime]System.Span`1<int32>,int32>::.ctor(object,
                                                                                                                       native int)
    IL_0012:  ldloca.s   V_0
    IL_0014:  newobj     instance void valuetype [runtime]System.Span`1<int32>::.ctor(!0&)
    IL_0019:  callvirt   instance !1 class [runtime]System.Func`2<valuetype [runtime]System.Span`1<int32>,int32>::Invoke(!0)
    IL_001e:  ret
  }
            """ ]

    [<FactForNETCOREAPP>]
    let ``TailCall 13 - No tail call to an F# function with a Span argument``() =
        FSharp """
module TailCall13
open System
open System.Runtime.CompilerServices
let sink = Func<int, int>(fun i -> i)
[<MethodImpl(MethodImplOptions.NoInlining)>]
let read (s: Span<int>) = sink.Invoke(s.[0])
let run () : int =
    let mutable x = 7443
    read (Span<int>(&x))
"""
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static int32  run() cil managed
  {

    .maxstack  3
    .locals init (int32 V_0)
    IL_0000:  ldc.i4     0x1d13
    IL_0005:  stloc.0
    IL_0006:  ldloca.s   V_0
    IL_0008:  newobj     instance void valuetype [runtime]System.Span`1<int32>::.ctor(!0&)
    IL_000d:  call       int32 TailCall13::read(valuetype [runtime]System.Span`1<int32>)
    IL_0012:  ret
  }
            """ ]

    [<FactForNETCOREAPP>]
    let ``TailCall 14 - No tail call to a tupled F# member with a Span argument``() =
        FSharp """
module TailCall14
open System
open System.Runtime.CompilerServices
let sink = Func<int, int>(fun i -> i)
type C =
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    static member ReadAt(i: int, s: Span<int>) = sink.Invoke(s.[i])
let run () : int =
    let mutable x = 7443
    C.ReadAt(0, Span<int>(&x))
"""
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static int32  run() cil managed
  {

    .maxstack  4
    .locals init (int32 V_0)
    IL_0000:  ldc.i4     0x1d13
    IL_0005:  stloc.0
    IL_0006:  ldc.i4.0
    IL_0007:  ldloca.s   V_0
    IL_0009:  newobj     instance void valuetype [runtime]System.Span`1<int32>::.ctor(!0&)
    IL_000e:  call       int32 TailCall14/C::ReadAt(int32,
                                                    valuetype [runtime]System.Span`1<int32>)
    IL_0013:  ret
  }
            """ ]

    [<FactForNETCOREAPP>]
    let ``TailCall 15 - No tail call to an F# instance member with a Span argument``() =
        FSharp """
module TailCall15
open System
open System.Runtime.CompilerServices
let sink = Func<int, int>(fun i -> i)
type C() =
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member _.Read(s: Span<int>) = sink.Invoke(s.[0])
let run (c: C) : int =
    let mutable x = 7443
    c.Read(Span<int>(&x))
"""
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static int32  run(class TailCall15/C c) cil managed
  {

    .maxstack  4
    .locals init (int32 V_0)
    IL_0000:  ldc.i4     0x1d13
    IL_0005:  stloc.0
    IL_0006:  ldarg.0
    IL_0007:  ldloca.s   V_0
    IL_0009:  newobj     instance void valuetype [runtime]System.Span`1<int32>::.ctor(!0&)
    IL_000e:  callvirt   instance int32 TailCall15/C::Read(valuetype [runtime]System.Span`1<int32>)
    IL_0013:  ret
  }
            """ ]

    [<FactForNETCOREAPP>]
    let ``TailCall 16 - No tail call with a Span made by a static IL method from the address of a local``() =
        FSharp """
module TailCall16
open System
open System.Runtime.CompilerServices
open System.Runtime.InteropServices
let sink = Func<int, int>(fun i -> i)
[<MethodImpl(MethodImplOptions.NoInlining)>]
let read (s: Span<int>) = sink.Invoke(s.[0])
[<MethodImpl(MethodImplOptions.NoInlining)>]
let run () : int =
    let mutable x = 7443
    read (MemoryMarshal.CreateSpan(&x, 1))
[<EntryPoint>]
let main _ =
    printfn "%d" (run ())
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static int32  run() cil managed noinlining
  {

    .maxstack  4
    .locals init (int32 V_0)
    IL_0000:  ldc.i4     0x1d13
    IL_0005:  stloc.0
    IL_0006:  ldloca.s   V_0
    IL_0008:  ldc.i4.1
    IL_0009:  call       valuetype [runtime]System.Span`1<!!0> [runtime]System.Runtime.InteropServices.MemoryMarshal::CreateSpan<int32>(!!0&,
                                                                                                                                  int32)
    IL_000e:  call       int32 TailCall16::read(valuetype [runtime]System.Span`1<int32>)
    IL_0013:  ret
  }
            """ ] "7443\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 17 - A Span over a caller's local is read after the call``() =
        FSharp """
module TailCall17
open System
open System.Runtime.CompilerServices
let sink = Func<int, int>(fun i -> i)
[<MethodImpl(MethodImplOptions.NoInlining)>]
let read (s: Span<int>) = sink.Invoke(s.[0])
type C() =
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    static member ReadAt(i: int, s: Span<int>) = sink.Invoke(s.[i])
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member _.Read(s: Span<int>) = sink.Invoke(s.[0])
[<MethodImpl(MethodImplOptions.NoInlining)>]
let runIL () : int =
    let mutable x = 7443
    let f = Func<Span<int>, int>(fun s -> s.[0])
    f.Invoke(Span<int>(&x))
[<MethodImpl(MethodImplOptions.NoInlining)>]
let runDirect () : int =
    let mutable x = 7443
    read (Span<int>(&x))
[<MethodImpl(MethodImplOptions.NoInlining)>]
let runTupled () : int =
    let mutable x = 7443
    C.ReadAt(0, Span<int>(&x))
[<MethodImpl(MethodImplOptions.NoInlining)>]
let runInstance (c: C) : int =
    let mutable x = 7443
    c.Read(Span<int>(&x))
[<EntryPoint>]
let main _ =
    printfn "%d %d %d %d" (runIL ()) (runDirect ()) (runTupled ()) (runInstance (C()))
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> verifyOutput "7443 7443 7443 7443\n"

    // Without such an argument the tail call stays.
    [<Fact>]
    let ``TailCall 18 - Calls with an int argument keep the tail call``() =
        FSharp """
module TailCall18
open System
open System.Runtime.CompilerServices
let sink = Func<int, int>(fun i -> i)
[<MethodImpl(MethodImplOptions.NoInlining)>]
let read (i: int) = sink.Invoke(i)
let runIL () : int =
    let x = 7443
    let f = Func<int, int>(fun i -> i)
    f.Invoke(x)
let runDirect () : int =
    let x = 7443
    read x
"""
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static int32  runIL() cil managed
  {

    .maxstack  8
    IL_0000:  ldnull
    IL_0001:  ldftn      int32 TailCall18/runIL@10::Invoke(int32)
    IL_0007:  newobj     instance void class [runtime]System.Func`2<int32,int32>::.ctor(object,
                                                                                         native int)
    IL_000c:  ldc.i4     0x1d13
    IL_0011:  tail.
    IL_0013:  callvirt   instance !1 class [runtime]System.Func`2<int32,int32>::Invoke(!0)
    IL_0018:  ret
  }
            """
            """
  .method public static int32  runDirect() cil managed
  {

    .maxstack  8
    IL_0000:  ldc.i4     0x1d13
    IL_0005:  tail.
    IL_0007:  call       int32 TailCall18::read(int32)
    IL_000c:  ret
  }
            """ ]

    [<FactForNETCOREAPP>]
    let ``TailCall 19 - Passing on an incoming Span or byref keeps the tail call``() =
        FSharp """
module TailCall19
open System
open System.Runtime.CompilerServices
let sink = Func<int, int>(fun i -> i)
let reader = Func<Span<int>, int>(fun s -> s.[0])
[<MethodImpl(MethodImplOptions.NoInlining)>]
let read (s: Span<int>) = sink.Invoke(s.[0])
[<MethodImpl(MethodImplOptions.NoInlining)>]
let forward (s: Span<int>) : int = read s
[<MethodImpl(MethodImplOptions.NoInlining)>]
let forwardIL (s: Span<int>) : int = reader.Invoke(s)
[<MethodImpl(MethodImplOptions.NoInlining)>]
let forwardRef (r: byref<int>) : int = read (Span<int>(&r))
[<EntryPoint>]
let main _ =
    let mutable x = 7443
    printfn "%d %d %d" (forward (Span<int>(&x))) (forwardIL (Span<int>(&x))) (forwardRef &x)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun
            [ """
  .method public static int32  forward(valuetype [runtime]System.Span`1<int32> s) cil managed noinlining
  {

    .maxstack  8
    IL_0000:  ldarg.0
    IL_0001:  tail.
    IL_0003:  call       int32 TailCall19::read(valuetype [runtime]System.Span`1<int32>)
    IL_0008:  ret
  }
            """; """
  .method public static int32  forwardIL(valuetype [runtime]System.Span`1<int32> s) cil managed noinlining
  {

    .maxstack  8
    IL_0000:  call       class [runtime]System.Func`2<valuetype [runtime]System.Span`1<int32>,int32> TailCall19::get_reader()
    IL_0005:  ldarg.0
    IL_0006:  tail.
    IL_0008:  callvirt   instance !1 class [runtime]System.Func`2<valuetype [runtime]System.Span`1<int32>,int32>::Invoke(!0)
    IL_000d:  ret
  }
            """; """
  .method public static int32  forwardRef(int32& r) cil managed noinlining
  {

    .maxstack  8
    IL_0000:  ldarg.0
    IL_0001:  newobj     instance void valuetype [runtime]System.Span`1<int32>::.ctor(!0&)
    IL_0006:  tail.
    IL_0008:  call       int32 TailCall19::read(valuetype [runtime]System.Span`1<int32>)
    IL_000d:  ret
  }
            """ ]
            "7443 7443 7443\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 20 - Mutual recursion over a heap ReadOnlySpan keeps its tail calls``() =
        FSharp """
module TailCall20
open System
let rec even (s: ReadOnlySpan<char>) : bool = if s.IsEmpty then true else odd (s.Slice 1)
and odd (s: ReadOnlySpan<char>) : bool = if s.IsEmpty then false else even (s.Slice 1)
[<EntryPoint>]
let main _ =
    printfn "%b" (even (String('a', 1000000).AsSpan()))
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static bool  even(valuetype [runtime]System.ReadOnlySpan`1<char> s) cil managed
  {

    .maxstack  8
    IL_0000:  ldarga.s   s
    IL_0002:  call       instance bool valuetype [runtime]System.ReadOnlySpan`1<char>::get_IsEmpty()
    IL_0007:  brfalse.s  IL_000b

    IL_0009:  ldc.i4.1
    IL_000a:  ret

    IL_000b:  ldarga.s   s
    IL_000d:  ldc.i4.1
    IL_000e:  call       instance valuetype [runtime]System.ReadOnlySpan`1<!0> valuetype [runtime]System.ReadOnlySpan`1<char>::Slice(int32)
    IL_0013:  tail.
    IL_0015:  call       bool TailCall20::odd(valuetype [runtime]System.ReadOnlySpan`1<char>)
    IL_001a:  ret
  }
            """; """
  .method public static bool  odd(valuetype [runtime]System.ReadOnlySpan`1<char> s) cil managed
  {

    .maxstack  8
    IL_0000:  ldarga.s   s
    IL_0002:  call       instance bool valuetype [runtime]System.ReadOnlySpan`1<char>::get_IsEmpty()
    IL_0007:  brfalse.s  IL_000b

    IL_0009:  ldc.i4.0
    IL_000a:  ret

    IL_000b:  ldarga.s   s
    IL_000d:  ldc.i4.1
    IL_000e:  call       instance valuetype [runtime]System.ReadOnlySpan`1<!0> valuetype [runtime]System.ReadOnlySpan`1<char>::Slice(int32)
    IL_0013:  tail.
    IL_0015:  call       bool TailCall20::even(valuetype [runtime]System.ReadOnlySpan`1<char>)
    IL_001a:  ret
  }
            """ ] "true\n"

    // A self call compiled as a branch reuses the frame, so it must not pass the address of one of its locals.
    [<Fact>]
    let ``TailCall 21 - Self call passing the address of a local reads the previous level``() =
        FSharp """
module TailCall21
let rec go (r: byref<int>) (n: int) : int =
    let mutable x = n + 7420
    if n = 0 then r
    else go &x (n - 1)
[<EntryPoint>]
let main _ =
    let mutable h = 999
    printfn "%d" (go &h 3)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> verifyOutput "7421\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 22 - Self call passing a Span over a local reads the previous level``() =
        FSharp """
module TailCall22
open System
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7440
    if n = 0 then s.[0]
    else go (Span<int>(&x)) (n - 1)
[<EntryPoint>]
let main _ =
    printfn "%d" (go (Span<int>([| 999 |])) 3)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> verifyOutput "7441\n"

    [<Fact>]
    let ``TailCall 23 - Self call passing the address of a local is a call``() =
        FSharp """
module TailCall23
let rec go (r: byref<int>) (n: int) : int =
    let mutable x = n + 7420
    if n = 0 then r
    else go &x (n - 1)
"""
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyIL [ """
  .method public static int32  go(int32& r,
                                  int32 n) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 02 00 00 00 01 00 00 00 01 00 00 00 00 00 )

    .maxstack  5
    .locals init (int32 V_0)
    IL_0000:  ldarg.1
    IL_0001:  ldc.i4     0x1cfc
    IL_0006:  add
    IL_0007:  stloc.0
    IL_0008:  ldarg.1
    IL_0009:  brtrue.s   IL_0012

    IL_000b:  ldarg.0
    IL_000c:  ldobj      [runtime]System.Int32
    IL_0011:  ret

    IL_0012:  ldloca.s   V_0
    IL_0014:  ldarg.1
    IL_0015:  ldc.i4.1
    IL_0016:  sub
    IL_0017:  call       int32 TailCall23::go(int32&,
                                              int32)
    IL_001c:  ret
  }
            """ ]

    [<FactForNETCOREAPP>]
    let ``TailCall 24 - Self call passing a Span over a local is a call without a tail call``() =
        let result =
            FSharp """
module TailCall24
open System
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7440
    if n = 0 then s.[0]
    else go (Span<int>(&x)) (n - 1)
"""
            |> compileOptimizedWithTailCalls
            |> shouldSucceed

        result |> verifyILPresent [ "call       int32 TailCall24::go(" ]
        result |> verifyILNotPresent [ "tail."; "br.s       IL_0000" ]

    [<Fact>]
    let ``TailCall 25 - Tupled self call passing the address of a local reads the previous level``() =
        FSharp """
module TailCall25
let rec goTup (r: byref<int>, n: int) : int =
    let mutable x = n
    if n = 0 then r else goTup (&x, n - 1)
type T =
    static member Go(r: byref<int>, n: int) : int =
        let mutable x = n
        if n = 0 then r else T.Go(&x, n - 1)
[<EntryPoint>]
let main _ =
    let mutable z = 99
    printfn "%d" (goTup (&z, 1))
    printfn "%d" (T.Go(&z, 1))
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> verifyOutput "1\n1\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 26 - Self call passing a Span from a tupled method over a local reads the previous level``() =
        FSharp """
module TailCall26
open System
open System.Runtime.CompilerServices
type H =
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    static member Wrap(r: byref<int>, k: int) : Span<int> = Span<int>(&r).Slice(k)
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n
    if n = 0 then s.[0] else go (H.Wrap(&x, 0)) (n - 1)
[<EntryPoint>]
let main _ =
    printfn "%d" (go (Span<int>([| 99 |])) 1)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> verifyOutput "1\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 27 - Debug self call passing a Span over a local has no tail call``() =
        let result =
            FSharp """
module TailCall27
open System
let rec go (s: Span<int>) (n: int) : int =
    let mutable x = n + 7440
    if n = 0 then s.[0]
    else go (Span<int>(&x)) (n - 1)
[<EntryPoint>]
let main _ =
    printfn "%d" (go (Span<int>([| 999 |])) 3)
    0
"""
            |> asExe
            |> compileWithTailCalls
            |> shouldSucceed

        result |> verifyILPresent [ "call       int32 TailCall27::go(" ]
        result |> verifyILNotPresent [ "tail." ]
        result |> run |> shouldSucceed |> verifyOutput "7441\n" |> ignore

    // Loops that pass no address of their own locals stay loops and take a deep input.
    [<FactForNETCOREAPP>]
    let ``TailCall 28 - ReadOnlySpan Slice loop stays a loop``() =
        FSharp """
module TailCall28
open System
let rec count (s: ReadOnlySpan<char>) (acc: int) : int =
    if s.IsEmpty then acc
    else count (s.Slice 1) (if s.[0] = 'a' then acc + 1 else acc)
[<EntryPoint>]
let main _ =
    printfn "%d" (count (String('a', 1000000).AsSpan()) 0)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static int32  count(valuetype [runtime]System.ReadOnlySpan`1<char> s,
                                     int32 acc) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 02 00 00 00 01 00 00 00 01 00 00 00 00 00 )

    .maxstack  5
    .locals init (char& V_0)
    IL_0000:  ldarga.s   s
    IL_0002:  call       instance bool valuetype [runtime]System.ReadOnlySpan`1<char>::get_IsEmpty()
    IL_0007:  brfalse.s  IL_000b

    IL_0009:  ldarg.1
    IL_000a:  ret

    IL_000b:  ldarga.s   s
    IL_000d:  ldc.i4.1
    IL_000e:  call       instance valuetype [runtime]System.ReadOnlySpan`1<!0> valuetype [runtime]System.ReadOnlySpan`1<char>::Slice(int32)
    IL_0013:  ldarga.s   s
    IL_0015:  ldc.i4.0
    IL_0016:  call       instance !0& modreq([runtime]System.Runtime.InteropServices.InAttribute) valuetype [runtime]System.ReadOnlySpan`1<char>::get_Item(int32)
    IL_001b:  stloc.0
    IL_001c:  ldloc.0
    IL_001d:  ldobj      [runtime]System.Char
    IL_0022:  ldc.i4.s   97
    IL_0024:  bne.un.s   IL_002b

    IL_0026:  ldarg.1
    IL_0027:  ldc.i4.1
    IL_0028:  add
    IL_0029:  br.s       IL_002c

    IL_002b:  ldarg.1
    IL_002c:  starg.s    acc
    IL_002e:  starg.s    s
    IL_0030:  br.s       IL_0000
  }
            """ ] "1000000\n"

    [<Fact>]
    let ``TailCall 29 - Loop passing its byref through stays a loop``() =
        FSharp """
module TailCall29
let rec bump (r: byref<int>) (n: int) : int =
    if n = 0 then r
    else
        r <- r + 1
        bump &r (n - 1)
[<EntryPoint>]
let main _ =
    let mutable h = 0
    printfn "%d" (bump &h 1000000)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static int32  bump(int32& r,
                                    int32 n) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 02 00 00 00 01 00 00 00 01 00 00 00 00 00 )

    .maxstack  8
    IL_0000:  ldarg.1
    IL_0001:  brtrue.s   IL_000a

    IL_0003:  ldarg.0
    IL_0004:  ldobj      [runtime]System.Int32
    IL_0009:  ret

    IL_000a:  ldarg.0
    IL_000b:  ldarg.0
    IL_000c:  ldobj      [runtime]System.Int32
    IL_0011:  ldc.i4.1
    IL_0012:  add
    IL_0013:  stobj      [runtime]System.Int32
    IL_0018:  ldarg.0
    IL_0019:  ldarg.1
    IL_001a:  ldc.i4.1
    IL_001b:  sub
    IL_001c:  starg.s    n
    IL_001e:  starg.s    r
    IL_0020:  br.s       IL_0000
  }
            """ ] "1000000\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 30 - Loop passing a Span over a heap array stays a loop``() =
        FSharp """
module TailCall30
open System
let rec go (s: Span<int>) (arr: int[]) (n: int) : int =
    if n = 0 then s.[0]
    else
        arr.[0] <- arr.[0] + 1
        go (Span<int>(arr)) arr (n - 1)
[<EntryPoint>]
let main _ =
    let arr = [| 0 |]
    printfn "%d" (go (Span<int>(arr)) arr 1000000)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static int32  go(valuetype [runtime]System.Span`1<int32> s,
                                  int32[] arr,
                                  int32 n) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 03 00 00 00 01 00 00 00 01 00 00 00 01 00
                                                                                                                    00 00 00 00 )

    .maxstack  6
    .locals init (int32& V_0)
    IL_0000:  ldarg.2
    IL_0001:  brtrue.s   IL_0013

    IL_0003:  ldarga.s   s
    IL_0005:  ldc.i4.0
    IL_0006:  call       instance !0& valuetype [runtime]System.Span`1<int32>::get_Item(int32)
    IL_000b:  stloc.0
    IL_000c:  ldloc.0
    IL_000d:  ldobj      [runtime]System.Int32
    IL_0012:  ret

    IL_0013:  ldarg.1
    IL_0014:  ldc.i4.0
    IL_0015:  ldarg.1
    IL_0016:  ldc.i4.0
    IL_0017:  ldelem.i4
    IL_0018:  ldc.i4.1
    IL_0019:  add
    IL_001a:  stelem.i4
    IL_001b:  ldarg.1
    IL_001c:  newobj     instance void valuetype [runtime]System.Span`1<int32>::.ctor(!0[])
    IL_0021:  ldarg.1
    IL_0022:  ldarg.2
    IL_0023:  ldc.i4.1
    IL_0024:  sub
    IL_0025:  starg.s    n
    IL_0027:  starg.s    arr
    IL_0029:  starg.s    s
    IL_002b:  br.s       IL_0000
  }
            """ ] "1000000\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 31 - Span loop giving a local's address to TryParse stays a loop``() =
        FSharp """
module TailCall31
open System
let rec sum (s: ReadOnlySpan<char>) (acc: int) : int =
    let mutable d = 0
    if s.IsEmpty then acc
    elif Int32.TryParse(s.Slice(0, 1), &d) then sum (s.Slice 1) (acc + d)
    else sum (s.Slice 1) acc
[<EntryPoint>]
let main _ =
    printfn "%d" (sum (String('1', 1000000).AsSpan()) 0)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static int32  sum(valuetype [runtime]System.ReadOnlySpan`1<char> s,
                                   int32 acc) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 02 00 00 00 01 00 00 00 01 00 00 00 00 00 )

    .maxstack  5
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.0
    IL_0001:  stloc.0
    IL_0002:  ldarga.s   s
    IL_0004:  call       instance bool valuetype [runtime]System.ReadOnlySpan`1<char>::get_IsEmpty()
    IL_0009:  brfalse.s  IL_000d

    IL_000b:  ldarg.1
    IL_000c:  ret

    IL_000d:  ldarga.s   s
    IL_000f:  ldc.i4.0
    IL_0010:  ldc.i4.1
    IL_0011:  call       instance valuetype [runtime]System.ReadOnlySpan`1<!0> valuetype [runtime]System.ReadOnlySpan`1<char>::Slice(int32,
                                                                                                                                                   int32)
    IL_0016:  ldloca.s   V_0
    IL_0018:  call       bool [runtime]System.Int32::TryParse(valuetype [runtime]System.ReadOnlySpan`1<char>,
                                                                     int32&)
    IL_001d:  brfalse.s  IL_0030

    IL_001f:  ldarga.s   s
    IL_0021:  ldc.i4.1
    IL_0022:  call       instance valuetype [runtime]System.ReadOnlySpan`1<!0> valuetype [runtime]System.ReadOnlySpan`1<char>::Slice(int32)
    IL_0027:  ldarg.1
    IL_0028:  ldloc.0
    IL_0029:  add
    IL_002a:  starg.s    acc
    IL_002c:  starg.s    s
    IL_002e:  br.s       IL_0000

    IL_0030:  ldarga.s   s
    IL_0032:  ldc.i4.1
    IL_0033:  call       instance valuetype [runtime]System.ReadOnlySpan`1<!0> valuetype [runtime]System.ReadOnlySpan`1<char>::Slice(int32)
    IL_0038:  ldarg.1
    IL_0039:  starg.s    acc
    IL_003b:  starg.s    s
    IL_003d:  br.s       IL_0000
  }
            """ ] "1000000\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 32 - Loop with no byref-like parameter stays a loop when it makes a Span over a local``() =
        FSharp """
module TailCall32
open System
open System.Runtime.CompilerServices
[<MethodImpl(MethodImplOptions.NoInlining)>]
let first (s: Span<int>) = s.[0]
let rec loop (n: int) (acc: int) : int =
    let mutable x = 1
    if n = 0 then acc
    else loop (n - 1) (acc + first (Span<int>(&x)))
[<EntryPoint>]
let main _ =
    printfn "%d" (loop 1000000 0)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static int32  loop(int32 n,
                                    int32 acc) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 02 00 00 00 01 00 00 00 01 00 00 00 00 00 )

    .maxstack  5
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.1
    IL_0001:  stloc.0
    IL_0002:  ldarg.0
    IL_0003:  brtrue.s   IL_0007

    IL_0005:  ldarg.1
    IL_0006:  ret

    IL_0007:  ldarg.0
    IL_0008:  ldc.i4.1
    IL_0009:  sub
    IL_000a:  ldarg.1
    IL_000b:  ldloca.s   V_0
    IL_000d:  newobj     instance void valuetype [runtime]System.Span`1<int32>::.ctor(!0&)
    IL_0012:  call       int32 TailCall32::first(valuetype [runtime]System.Span`1<int32>)
    IL_0017:  add
    IL_0018:  starg.s    acc
    IL_001a:  starg.s    n
    IL_001c:  br.s       IL_0000
  }
            """ ] "1000000\n"

    [<Fact>]
    let ``TailCall 33 - Loop passing the address of a module value stays a loop``() =
        FSharp """
module TailCall33
let mutable total = 0
let rec go (r: byref<int>) (n: int) : int =
    if n = 0 then r
    else
        r <- r + 1
        go &total (n - 1)
[<EntryPoint>]
let main _ =
    printfn "%d" (go &total 1000000)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> verifyILThenRun [ """
  .method public static int32  go(int32& r,
                                  int32 n) cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationArgumentCountsAttribute::.ctor(int32[]) = ( 01 00 02 00 00 00 01 00 00 00 01 00 00 00 00 00 )

    .maxstack  8
    IL_0000:  ldarg.1
    IL_0001:  brtrue.s   IL_000a

    IL_0003:  ldarg.0
    IL_0004:  ldobj      [runtime]System.Int32
    IL_0009:  ret

    IL_000a:  ldarg.0
    IL_000b:  ldarg.0
    IL_000c:  ldobj      [runtime]System.Int32
    IL_0011:  ldc.i4.1
    IL_0012:  add
    IL_0013:  stobj      [runtime]System.Int32
    IL_0018:  ldsflda    int32 TailCall33::total@3
    IL_001d:  ldarg.1
    IL_001e:  ldc.i4.1
    IL_001f:  sub
    IL_0020:  starg.s    n
    IL_0022:  starg.s    r
    IL_0024:  br.s       IL_0000
  }
            """ ] "1000000\n"

    [<FactForNETCOREAPP>]
    let ``TailCall 34 - Loop passing a Span made by a member of a struct local stays a loop``() =
        let result =
            FSharp """
module TailCall34
open System
open System.Runtime.CompilerServices
[<Struct>]
type Buf(arr: int[]) =
    [<MethodImpl(MethodImplOptions.NoInlining)>]
    member _.AsSpan() = Span<int>(arr)
let rec go (s: Span<int>) (b: Buf) (n: int) : int =
    if n = 0 then s.[0]
    else
        let mutable c = b
        go (c.AsSpan()) b (n - 1)
[<EntryPoint>]
let main _ =
    let b = Buf([| 1 |])
    printfn "%d" (go (b.AsSpan()) b 1000000)
    0
"""
            |> asExe
            |> compileOptimizedWithTailCalls
            |> shouldSucceed

        result |> verifyILPresent [ "starg.s    s" ]
        result |> run |> shouldSucceed |> verifyOutput "1\n" |> ignore

    [<Fact>]
    let ``TailCall 35 - Loop passing a value that is not byref-like, made from the address of a local, stays a loop``() =
        let result =
            FSharp """
module TailCall35
open System
open System.Runtime.CompilerServices
[<MethodImpl(MethodImplOptions.NoInlining)>]
let parseInto (s: string) (d: byref<int>) : bool = Int32.TryParse(s, &d)
let rec countIL (n: int) (okIL: bool) : bool =
    let mutable d = 0
    if n = 0 then okIL else countIL (n - 1) (Int32.TryParse("7", &d))
let rec countFS (n: int) (okFS: bool) : bool =
    let mutable d = 0
    if n = 0 then okFS else countFS (n - 1) (parseInto "7" &d)
[<EntryPoint>]
let main _ =
    printfn "%b %b" (countIL 1000000 false) (countFS 1000000 false)
    0
"""
            |> asExe
            |> compileOptimizedWithTailCalls
            |> shouldSucceed

        result |> verifyILPresent [ "starg.s    okIL"; "starg.s    okFS" ]
        result |> run |> shouldSucceed |> verifyOutput "true true\n" |> ignore

    // A Span over a local that is converted before it is passed still holds the address.
    [<FactForNETCOREAPP>]
    let ``TailCall 36 - Self call passing a converted Span over a local reads the previous level``() =
        FSharp """
module TailCall36
open System
open System.Runtime.CompilerServices
open System.Runtime.InteropServices
[<MethodImpl(MethodImplOptions.NoInlining)>]
let same (s: Span<int>) : Span<int> = s
let rec goRos (s: ReadOnlySpan<int>) (n: int) : int =
    let mutable x = n + 7440
    if n = 0 then s.[0]
    else goRos (Span<int>(&x)) (n - 1)
let rec goCast (s: Span<int>) (n: int) : int =
    let mutable x = n + 7440
    if n = 0 then s.[0]
    else goCast (MemoryMarshal.Cast<int, int>(Span<int>(&x))) (n - 1)
let rec goSame (s: Span<int>) (n: int) : int =
    let mutable x = n + 7440
    if n = 0 then s.[0]
    else goSame (same (Span<int>(&x))) (n - 1)
[<EntryPoint>]
let main _ =
    let a = [| 999 |]
    printfn "%d %d %d" (goRos (ReadOnlySpan<int>(a)) 3) (goCast (Span<int>(a)) 3) (goSame (Span<int>(a)) 3)
    0
"""
        |> asExe
        |> compileOptimizedWithTailCalls
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> verifyOutput "7441 7441 7441\n"
