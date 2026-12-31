// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL

open Xunit
open FSharp.Test.Compiler

module ``SkipLocalsInit`` =
    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Init in function and closure not emitted when applied on function``() =
        FSharp """
module SkipLocalsInit

[<System.Runtime.CompilerServices.SkipLocalsInitAttribute>]
let x () =
    [||] |> Array.filter (fun x -> let y = "".Length in y + y = x) |> ignore
"""
         |> compile
         |> shouldSucceed
         |> verifyIL ["""
.method public static void  x() cil managed
{
  .custom instance void [runtime]System.Runtime.CompilerServices.SkipLocalsInitAttribute::.ctor() = ( 01 00 00 00 )

  .maxstack  4
  .locals (int32[] V_0)
"""

                      """
.method public strict virtual instance bool 
        Invoke(int32 x) cil managed
{
          
  .maxstack  6
  .locals (int32 V_0)"""]

    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Init in static method not emitted when applied on class``() =
        FSharp """
module SkipLocalsInit

[<System.Runtime.CompilerServices.SkipLocalsInitAttribute>]
type X () =
    static member Y () =
        let x = "ssa".Length
        x + x
         """
         |> compile
         |> shouldSucceed
         |> verifyIL ["""
.custom instance void [runtime]System.Runtime.CompilerServices.SkipLocalsInitAttribute::.ctor() = ( 01 00 00 00 ) 
.custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationMappingAttribute::.ctor(valuetype [FSharp.Core]Microsoft.FSharp.Core.SourceConstructFlags) = ( 01 00 03 00 00 00 00 00 ) 
"""

                      """
.method public static int32  Y() cil managed
{
  
  .maxstack  4
  .locals (int32 V_0)"""]

    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Init in static method and function not emitted when applied on module``() =
        FSharp """
[<System.Runtime.CompilerServices.SkipLocalsInitAttribute>]
module SkipLocalsInit

let x () =
    let x = "ssa".Length
    x + x

type X () =
    static member Y () =
        let x = "ssa".Length
        x + x
         """
         |> compile
         |> shouldSucceed
         |> verifyIL ["""
.custom instance void [runtime]System.Runtime.CompilerServices.SkipLocalsInitAttribute::.ctor() = ( 01 00 00 00 ) 
.custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationMappingAttribute::.ctor(valuetype [FSharp.Core]Microsoft.FSharp.Core.SourceConstructFlags) = ( 01 00 07 00 00 00 00 00 ) 
"""

                      """
.method public static int32  x() cil managed
{

  .maxstack  4
  .locals (int32 V_0)
"""

                      """
.method public static int32  Y() cil managed
{
  
  .maxstack  4
  .locals (int32 V_0)"""]

    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Init in method and closure not emitted when applied on method``() =
        FSharp """
module SkipLocalsInit

type X () =
    [<System.Runtime.CompilerServices.SkipLocalsInitAttribute>]
    member _.Y () =
        [||] |> Array.filter (fun x -> let y = "".Length in y + y = x) |> ignore
        let x = "ssa".Length
        x + x
         """
         |> compile
         |> shouldSucceed
         |> verifyIL ["""
.method public hidebysig instance int32 
        Y() cil managed
{
  .custom instance void [runtime]System.Runtime.CompilerServices.SkipLocalsInitAttribute::.ctor() = ( 01 00 00 00 ) 
  
  .maxstack  4
  .locals (int32[] V_0,
           int32 V_1)
"""

                      """
.method public strict virtual instance bool 
        Invoke(int32 x) cil managed
{
  
  .maxstack  6
  .locals (int32 V_0)
""" ]

    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Zero init performed to get defaults despite the attribute``() =
        FSharp """
module SkipLocalsInit
open System

[<System.Runtime.CompilerServices.SkipLocalsInit>]
let z () =
    let mutable a = Unchecked.defaultof<System.DateTime>
    a

[<System.Runtime.CompilerServices.SkipLocalsInitAttribute>]
let x f =
    let a = if 1 / 1 = 1 then Nullable () else Nullable 5L
    f a |> ignore
        """
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
.locals (valuetype [runtime]System.DateTime V_0)
IL_0000:  ldloca.s   V_0
IL_0002:  initobj    [runtime]System.DateTime
IL_0008:  ldloc.0
IL_0009:  ret
        """

                     """
.locals (valuetype [runtime]System.Nullable`1<int64> V_0,
         valuetype [runtime]System.Nullable`1<int64> V_1,
         !!a V_2)
IL_0000:  ldc.i4.1
IL_0001:  ldc.i4.1
IL_0002:  div
IL_0003:  ldc.i4.1
IL_0004:  bne.un.s   IL_0011

IL_0006:  ldloca.s   V_1
IL_0008:  initobj    valuetype [runtime]System.Nullable`1<int64>
IL_000e:  ldloc.1
IL_000f:  br.s       IL_0018

IL_0011:  ldc.i4.5
IL_0012:  conv.i8
IL_0013:  newobj     instance void valuetype [runtime]System.Nullable`1<int64>::.ctor(!0)
IL_0018:  stloc.0
IL_0019:  ldarg.0
IL_001a:  ldloc.0
IL_001b:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<valuetype [runtime]System.Nullable`1<int64>,!!a>::Invoke(!0)
IL_0020:  stloc.2
IL_0021:  ret"""]

    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Zero init performed in state machine MoveNext despite the attribute``() =
        FSharp """
module SkipLocalsInit
open System

[<System.Runtime.CompilerServices.SkipLocalsInit>]
let compute () =
    task {
        try
            do! System.Threading.Tasks.Task.Delay 10
        with e ->
            printfn "%s" (e.ToString())
    }
        """
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
.override [runtime]System.Runtime.CompilerServices.IAsyncStateMachine::MoveNext

.maxstack  5
.locals init (int32 V_0,
        """

                     """
.method public static class [runtime]System.Threading.Tasks.Task`1<class [FSharp.Core]Microsoft.FSharp.Core.Unit> 
        compute() cil managed 
{
	.custom instance void [runtime]System.Runtime.CompilerServices.SkipLocalsInitAttribute::.ctor() = ( 01 00 00 00 )

	.maxstack  4
	.locals (valuetype SkipLocalsInit/compute@7 V_0,"""]

    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Struct locals bound to a zero constant are initialized despite the attribute``() =
        FSharp """
module SkipLocalsInit
open System

[<System.Runtime.CompilerServices.SkipLocalsInit>]
let ctor add =
    let mutable a = DateTime()
    if add then a <- DateTime.MaxValue
    a

[<System.Runtime.CompilerServices.SkipLocalsInit>]
let arrayCollector (xs: ResizeArray<int>) =
    [| for x in xs do if x > 0 then x |]

[<System.Runtime.CompilerServices.SkipLocalsInit>]
let listCollector (xs: ResizeArray<int>) =
    [ for x in xs do if x > 0 then x ]
        """
        |> compile
        |> shouldSucceed
        |> verifyIL [
            "initobj    [runtime]System.DateTime"
            "initobj    valuetype [FSharp.Core]Microsoft.FSharp.Core.CompilerServices.ArrayCollector`1<int32>"
            "initobj    valuetype [FSharp.Core]Microsoft.FSharp.Core.CompilerServices.ListCollector`1<int32>" ]

    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Struct default constructor yields zero on a dirty stack despite the attribute``() =
        FSharp """
module SkipLocalsInit
#nowarn "9"
open System
open System.Runtime.CompilerServices
open Microsoft.FSharp.NativeInterop

[<MethodImpl(MethodImplOptions.NoInlining)>]
let dirtyStack () =
    let span = Span<byte>(NativePtr.stackalloc<byte> 4096 |> NativePtr.toVoidPtr, 4096)
    span.Fill 0x7Fuy
    span.[5]

[<SkipLocalsInit; MethodImpl(MethodImplOptions.NoInlining)>]
let ticks add =
    let mutable a = DateTime()
    if add then a <- DateTime.MaxValue
    a.Ticks

// The first call is JIT-compiled on the same stack, which can overwrite the garbage
for _ in 1 .. 100 do
    dirtyStack () |> ignore
    let actual = ticks false
    if actual <> 0L then failwith $"Expected 0 ticks, got {actual}"
        """
        |> compileExeAndRun
        |> shouldSucceed
