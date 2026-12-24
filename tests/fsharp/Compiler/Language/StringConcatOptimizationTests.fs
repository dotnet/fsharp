// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler.UnitTests

open System
open Xunit
open FSharp.Test

#if !NETCOREAPP

module StringConcatOptimizationTests =

    // helper methods in this test only run on the full framework
    [<Fact>]
    let Optimizations () =
        let baseSource = """
module Test

open System

let arr = ResizeArray()

let inline ss (x: int) =
    arr.Add(x)
    "_" + x.ToString() + "_"
"""

        let test1Source = """
let test1 () =
    ss 1 + ss 2 + ss 3
"""
        let test1IL = """.method public static string  test1() cil managed
  {
    
    .maxstack  7
    .locals init (int32 V_0,
             int32 V_1,
             int32 V_2)
    IL_0000:  ldc.i4.1
    IL_0001:  stloc.0
    IL_0002:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0007:  ldc.i4.1
    IL_0008:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_000d:  ldstr      "_"
    IL_0012:  ldloca.s   V_0
    IL_0014:  constrained. [mscorlib]System.Int32
    IL_001a:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_001f:  ldstr      "_"
    IL_0024:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0029:  ldc.i4.2
    IL_002a:  stloc.1
    IL_002b:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0030:  ldc.i4.2
    IL_0031:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0036:  ldstr      "_"
    IL_003b:  ldloca.s   V_1
    IL_003d:  constrained. [mscorlib]System.Int32
    IL_0043:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0048:  ldstr      "_"
    IL_004d:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0052:  ldc.i4.3
    IL_0053:  stloc.2
    IL_0054:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0059:  ldc.i4.3
    IL_005a:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_005f:  ldstr      "_"
    IL_0064:  ldloca.s   V_2
    IL_0066:  constrained. [mscorlib]System.Int32
    IL_006c:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0071:  ldstr      "_"
    IL_0076:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_007b:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0080:  ret
  }"""

        let test2Source = """
let test2 () =
    ss 1 + ss 2 + ss 3 + ss 4
"""
        let test2IL = """.method public static string  test2() cil managed
  {
    
    .maxstack  8
    .locals init (int32 V_0,
             int32 V_1,
             int32 V_2,
             int32 V_3)
    IL_0000:  ldc.i4.1
    IL_0001:  stloc.0
    IL_0002:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0007:  ldc.i4.1
    IL_0008:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_000d:  ldstr      "_"
    IL_0012:  ldloca.s   V_0
    IL_0014:  constrained. [mscorlib]System.Int32
    IL_001a:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_001f:  ldstr      "_"
    IL_0024:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0029:  ldc.i4.2
    IL_002a:  stloc.1
    IL_002b:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0030:  ldc.i4.2
    IL_0031:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0036:  ldstr      "_"
    IL_003b:  ldloca.s   V_1
    IL_003d:  constrained. [mscorlib]System.Int32
    IL_0043:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0048:  ldstr      "_"
    IL_004d:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0052:  ldc.i4.3
    IL_0053:  stloc.2
    IL_0054:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0059:  ldc.i4.3
    IL_005a:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_005f:  ldstr      "_"
    IL_0064:  ldloca.s   V_2
    IL_0066:  constrained. [mscorlib]System.Int32
    IL_006c:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0071:  ldstr      "_"
    IL_0076:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_007b:  ldc.i4.4
    IL_007c:  stloc.3
    IL_007d:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0082:  ldc.i4.4
    IL_0083:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0088:  ldstr      "_"
    IL_008d:  ldloca.s   V_3
    IL_008f:  constrained. [mscorlib]System.Int32
    IL_0095:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_009a:  ldstr      "_"
    IL_009f:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_00a4:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string,
                                                                string)
    IL_00a9:  ret
  }"""

        let test3Source = """
let test3 () =
    ss 1 + ss 2 + ss 3 + ss 4 + ss 5
"""
        let test3IL = """.method public static string  test3() cil managed
  {
    
    .maxstack  8
    .locals init (int32 V_0,
             int32 V_1,
             int32 V_2,
             int32 V_3,
             int32 V_4)
    IL_0000:  ldc.i4.5
    IL_0001:  newarr     [mscorlib]System.String
    IL_0006:  dup
    IL_0007:  ldc.i4.0
    IL_0008:  ldc.i4.1
    IL_0009:  stloc.0
    IL_000a:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_000f:  ldc.i4.1
    IL_0010:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0015:  ldstr      "_"
    IL_001a:  ldloca.s   V_0
    IL_001c:  constrained. [mscorlib]System.Int32
    IL_0022:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0027:  ldstr      "_"
    IL_002c:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0031:  stelem     [mscorlib]System.String
    IL_0036:  dup
    IL_0037:  ldc.i4.1
    IL_0038:  ldc.i4.2
    IL_0039:  stloc.1
    IL_003a:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_003f:  ldc.i4.2
    IL_0040:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0045:  ldstr      "_"
    IL_004a:  ldloca.s   V_1
    IL_004c:  constrained. [mscorlib]System.Int32
    IL_0052:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0057:  ldstr      "_"
    IL_005c:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0061:  stelem     [mscorlib]System.String
    IL_0066:  dup
    IL_0067:  ldc.i4.2
    IL_0068:  ldc.i4.3
    IL_0069:  stloc.2
    IL_006a:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_006f:  ldc.i4.3
    IL_0070:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0075:  ldstr      "_"
    IL_007a:  ldloca.s   V_2
    IL_007c:  constrained. [mscorlib]System.Int32
    IL_0082:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0087:  ldstr      "_"
    IL_008c:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0091:  stelem     [mscorlib]System.String
    IL_0096:  dup
    IL_0097:  ldc.i4.3
    IL_0098:  ldc.i4.4
    IL_0099:  stloc.3
    IL_009a:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_009f:  ldc.i4.4
    IL_00a0:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_00a5:  ldstr      "_"
    IL_00aa:  ldloca.s   V_3
    IL_00ac:  constrained. [mscorlib]System.Int32
    IL_00b2:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_00b7:  ldstr      "_"
    IL_00bc:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_00c1:  stelem     [mscorlib]System.String
    IL_00c6:  dup
    IL_00c7:  ldc.i4.4
    IL_00c8:  ldc.i4.5
    IL_00c9:  stloc.s    V_4
    IL_00cb:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_00d0:  ldc.i4.5
    IL_00d1:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_00d6:  ldstr      "_"
    IL_00db:  ldloca.s   V_4
    IL_00dd:  constrained. [mscorlib]System.Int32
    IL_00e3:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_00e8:  ldstr      "_"
    IL_00ed:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_00f2:  stelem     [mscorlib]System.String
    IL_00f7:  call       string [mscorlib]System.String::Concat(string[])
    IL_00fc:  ret
  }"""

        let test4Source = """
let test4 () =
    ss 5 + ss 6 + ss 7 + String.Concat(ss 8, ss 9) + ss 10 + "_50_" + "_60_" + String.Concat(ss 100, String.Concat(ss 101, ss 102), ss 103) + String.Concat([|"_104_";"_105_"|]) + ss 106
"""
        let test4IL = """.method public static string  test4() cil managed
  {
    
    .maxstack  8
        .locals init (int32 V_0,
                 int32 V_1,
                 int32 V_2,
                 int32 V_3,
                 int32 V_4,
                 int32 V_5,
                 int32 V_6,
                 int32 V_7,
                 int32 V_8,
                 int32 V_9,
                 int32 V_10)
        IL_0000:  ldc.i4.s   15
        IL_0002:  newarr     [runtime]System.String
        IL_0007:  dup
        IL_0008:  ldc.i4.0
        IL_0009:  ldc.i4.5
        IL_000a:  stloc.0
        IL_000b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0010:  ldc.i4.5
        IL_0011:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0016:  ldstr      "_"
        IL_001b:  ldloca.s   V_0
        IL_001d:  constrained. [runtime]System.Int32
        IL_0023:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0028:  ldstr      "_"
        IL_002d:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0032:  stelem     [runtime]System.String
        IL_0037:  dup
        IL_0038:  ldc.i4.1
        IL_0039:  ldc.i4.6
        IL_003a:  stloc.1
        IL_003b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0040:  ldc.i4.6
        IL_0041:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0046:  ldstr      "_"
        IL_004b:  ldloca.s   V_1
        IL_004d:  constrained. [runtime]System.Int32
        IL_0053:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0058:  ldstr      "_"
        IL_005d:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0062:  stelem     [runtime]System.String
        IL_0067:  dup
        IL_0068:  ldc.i4.2
        IL_0069:  ldc.i4.7
        IL_006a:  stloc.2
        IL_006b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0070:  ldc.i4.7
        IL_0071:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0076:  ldstr      "_"
        IL_007b:  ldloca.s   V_2
        IL_007d:  constrained. [runtime]System.Int32
        IL_0083:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0088:  ldstr      "_"
        IL_008d:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0092:  stelem     [runtime]System.String
        IL_0097:  dup
        IL_0098:  ldc.i4.3
        IL_0099:  ldc.i4.8
        IL_009a:  stloc.3
        IL_009b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_00a0:  ldc.i4.8
        IL_00a1:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_00a6:  ldstr      "_"
        IL_00ab:  ldloca.s   V_3
        IL_00ad:  constrained. [runtime]System.Int32
        IL_00b3:  callvirt   instance string [runtime]System.Object::ToString()
        IL_00b8:  ldstr      "_"
        IL_00bd:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_00c2:  stelem     [runtime]System.String
        IL_00c7:  dup
        IL_00c8:  ldc.i4.4
        IL_00c9:  ldc.i4.s   9
        IL_00cb:  stloc.s    V_4
        IL_00cd:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_00d2:  ldc.i4.s   9
        IL_00d4:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_00d9:  ldstr      "_"
        IL_00de:  ldloca.s   V_4
        IL_00e0:  constrained. [runtime]System.Int32
        IL_00e6:  callvirt   instance string [runtime]System.Object::ToString()
        IL_00eb:  ldstr      "_"
        IL_00f0:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_00f5:  stelem     [runtime]System.String
        IL_00fa:  dup
        IL_00fb:  ldc.i4.5
        IL_00fc:  ldc.i4.s   10
        IL_00fe:  stloc.s    V_5
        IL_0100:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0105:  ldc.i4.s   10
        IL_0107:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_010c:  ldstr      "_"
        IL_0111:  ldloca.s   V_5
        IL_0113:  constrained. [runtime]System.Int32
        IL_0119:  callvirt   instance string [runtime]System.Object::ToString()
        IL_011e:  ldstr      "_"
        IL_0123:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0128:  stelem     [runtime]System.String
        IL_012d:  dup
        IL_012e:  ldc.i4.6
        IL_012f:  ldstr      "_50_"
        IL_0134:  stelem     [runtime]System.String
        IL_0139:  dup
        IL_013a:  ldc.i4.7
        IL_013b:  ldstr      "_60_"
        IL_0140:  stelem     [runtime]System.String
        IL_0145:  dup
        IL_0146:  ldc.i4.8
        IL_0147:  ldc.i4.s   100
        IL_0149:  stloc.s    V_6
        IL_014b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0150:  ldc.i4.s   100
        IL_0152:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0157:  ldstr      "_"
        IL_015c:  ldloca.s   V_6
        IL_015e:  constrained. [runtime]System.Int32
        IL_0164:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0169:  ldstr      "_"
        IL_016e:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0173:  stelem     [runtime]System.String
        IL_0178:  dup
        IL_0179:  ldc.i4.s   9
        IL_017b:  ldc.i4.s   101
        IL_017d:  stloc.s    V_7
        IL_017f:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0184:  ldc.i4.s   101
        IL_0186:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_018b:  ldstr      "_"
        IL_0190:  ldloca.s   V_7
        IL_0192:  constrained. [runtime]System.Int32
        IL_0198:  callvirt   instance string [runtime]System.Object::ToString()
        IL_019d:  ldstr      "_"
        IL_01a2:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_01a7:  stelem     [runtime]System.String
        IL_01ac:  dup
        IL_01ad:  ldc.i4.s   10
        IL_01af:  ldc.i4.s   102
        IL_01b1:  stloc.s    V_8
        IL_01b3:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_01b8:  ldc.i4.s   102
        IL_01ba:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_01bf:  ldstr      "_"
        IL_01c4:  ldloca.s   V_8
        IL_01c6:  constrained. [runtime]System.Int32
        IL_01cc:  callvirt   instance string [runtime]System.Object::ToString()
        IL_01d1:  ldstr      "_"
        IL_01d6:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_01db:  stelem     [runtime]System.String
        IL_01e0:  dup
        IL_01e1:  ldc.i4.s   11
        IL_01e3:  ldc.i4.s   103
        IL_01e5:  stloc.s    V_9
        IL_01e7:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_01ec:  ldc.i4.s   103
        IL_01ee:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_01f3:  ldstr      "_"
        IL_01f8:  ldloca.s   V_9
        IL_01fa:  constrained. [runtime]System.Int32
        IL_0200:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0205:  ldstr      "_"
        IL_020a:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_020f:  stelem     [runtime]System.String
        IL_0214:  dup
        IL_0215:  ldc.i4.s   12
        IL_0217:  ldstr      "_104_"
        IL_021c:  stelem     [runtime]System.String
        IL_0221:  dup
        IL_0222:  ldc.i4.s   13
        IL_0224:  ldstr      "_105_"
        IL_0229:  stelem     [runtime]System.String
        IL_022e:  dup
        IL_022f:  ldc.i4.s   14
        IL_0231:  ldc.i4.s   106
        IL_0233:  stloc.s    V_10
        IL_0235:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_023a:  ldc.i4.s   106
        IL_023c:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0241:  ldstr      "_"
        IL_0246:  ldloca.s   V_10
        IL_0248:  constrained. [runtime]System.Int32
        IL_024e:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0253:  ldstr      "_"
        IL_0258:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_025d:  stelem     [runtime]System.String
        IL_0262:  call       string [runtime]System.String::Concat(string[])
        IL_0267:  ret
  }"""

        let test5Source = """
let test5 () =
    ss 5 + ss 6 + ss 7 + String.Concat(ss 8, ss 9) + ss 10 + "_50_" + "_60_" + String.Concat(ss 100, (let x = String.Concat(ss 101, ss 102) in Console.WriteLine(x);x), ss 103) + String.Concat([|"_104_";"_105_"|]) + ss 106
"""
        let test5IL = """.method public static string  test5() cil managed
  {
    
.maxstack  9
        .locals init (int32 V_0,
                 int32 V_1,
                 int32 V_2,
                 int32 V_3,
                 int32 V_4,
                 int32 V_5,
                 int32 V_6,
                 string V_7,
                 int32 V_8,
                 int32 V_9,
                 int32 V_10,
                 int32 V_11)
        IL_0000:  ldc.i4.s   14
        IL_0002:  newarr     [runtime]System.String
        IL_0007:  dup
        IL_0008:  ldc.i4.0
        IL_0009:  ldc.i4.5
        IL_000a:  stloc.0
        IL_000b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0010:  ldc.i4.5
        IL_0011:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0016:  ldstr      "_"
        IL_001b:  ldloca.s   V_0
        IL_001d:  constrained. [runtime]System.Int32
        IL_0023:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0028:  ldstr      "_"
        IL_002d:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0032:  stelem     [runtime]System.String
        IL_0037:  dup
        IL_0038:  ldc.i4.1
        IL_0039:  ldc.i4.6
        IL_003a:  stloc.1
        IL_003b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0040:  ldc.i4.6
        IL_0041:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0046:  ldstr      "_"
        IL_004b:  ldloca.s   V_1
        IL_004d:  constrained. [runtime]System.Int32
        IL_0053:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0058:  ldstr      "_"
        IL_005d:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0062:  stelem     [runtime]System.String
        IL_0067:  dup
        IL_0068:  ldc.i4.2
        IL_0069:  ldc.i4.7
        IL_006a:  stloc.2
        IL_006b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0070:  ldc.i4.7
        IL_0071:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0076:  ldstr      "_"
        IL_007b:  ldloca.s   V_2
        IL_007d:  constrained. [runtime]System.Int32
        IL_0083:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0088:  ldstr      "_"
        IL_008d:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0092:  stelem     [runtime]System.String
        IL_0097:  dup
        IL_0098:  ldc.i4.3
        IL_0099:  ldc.i4.8
        IL_009a:  stloc.3
        IL_009b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_00a0:  ldc.i4.8
        IL_00a1:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_00a6:  ldstr      "_"
        IL_00ab:  ldloca.s   V_3
        IL_00ad:  constrained. [runtime]System.Int32
        IL_00b3:  callvirt   instance string [runtime]System.Object::ToString()
        IL_00b8:  ldstr      "_"
        IL_00bd:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_00c2:  stelem     [runtime]System.String
        IL_00c7:  dup
        IL_00c8:  ldc.i4.4
        IL_00c9:  ldc.i4.s   9
        IL_00cb:  stloc.s    V_4
        IL_00cd:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_00d2:  ldc.i4.s   9
        IL_00d4:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_00d9:  ldstr      "_"
        IL_00de:  ldloca.s   V_4
        IL_00e0:  constrained. [runtime]System.Int32
        IL_00e6:  callvirt   instance string [runtime]System.Object::ToString()
        IL_00eb:  ldstr      "_"
        IL_00f0:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_00f5:  stelem     [runtime]System.String
        IL_00fa:  dup
        IL_00fb:  ldc.i4.5
        IL_00fc:  ldc.i4.s   10
        IL_00fe:  stloc.s    V_5
        IL_0100:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0105:  ldc.i4.s   10
        IL_0107:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_010c:  ldstr      "_"
        IL_0111:  ldloca.s   V_5
        IL_0113:  constrained. [runtime]System.Int32
        IL_0119:  callvirt   instance string [runtime]System.Object::ToString()
        IL_011e:  ldstr      "_"
        IL_0123:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0128:  stelem     [runtime]System.String
        IL_012d:  dup
        IL_012e:  ldc.i4.6
        IL_012f:  ldstr      "_50_"
        IL_0134:  stelem     [runtime]System.String
        IL_0139:  dup
        IL_013a:  ldc.i4.7
        IL_013b:  ldstr      "_60_"
        IL_0140:  stelem     [runtime]System.String
        IL_0145:  dup
        IL_0146:  ldc.i4.8
        IL_0147:  ldc.i4.s   100
        IL_0149:  stloc.s    V_6
        IL_014b:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0150:  ldc.i4.s   100
        IL_0152:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0157:  ldstr      "_"
        IL_015c:  ldloca.s   V_6
        IL_015e:  constrained. [runtime]System.Int32
        IL_0164:  callvirt   instance string [runtime]System.Object::ToString()
        IL_0169:  ldstr      "_"
        IL_016e:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0173:  stelem     [runtime]System.String
        IL_0178:  dup
        IL_0179:  ldc.i4.s   9
        IL_017b:  ldc.i4.s   101
        IL_017d:  stloc.s    V_8
        IL_017f:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0184:  ldc.i4.s   101
        IL_0186:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_018b:  ldstr      "_"
        IL_0190:  ldloca.s   V_8
        IL_0192:  constrained. [runtime]System.Int32
        IL_0198:  callvirt   instance string [runtime]System.Object::ToString()
        IL_019d:  ldstr      "_"
        IL_01a2:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_01a7:  ldc.i4.s   102
        IL_01a9:  stloc.s    V_9
        IL_01ab:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_01b0:  ldc.i4.s   102
        IL_01b2:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_01b7:  ldstr      "_"
        IL_01bc:  ldloca.s   V_9
        IL_01be:  constrained. [runtime]System.Int32
        IL_01c4:  callvirt   instance string [runtime]System.Object::ToString()
        IL_01c9:  ldstr      "_"
        IL_01ce:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_01d3:  call       string [runtime]System.String::Concat(string,
                                                                    string)
        IL_01d8:  stloc.s    V_7
        IL_01da:  ldloc.s    V_7
        IL_01dc:  call       void [runtime]System.Console::WriteLine(string)
        IL_01e1:  ldloc.s    V_7
        IL_01e3:  stelem     [runtime]System.String
        IL_01e8:  dup
        IL_01e9:  ldc.i4.s   10
        IL_01eb:  ldc.i4.s   103
        IL_01ed:  stloc.s    V_10
        IL_01ef:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_01f4:  ldc.i4.s   103
        IL_01f6:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_01fb:  ldstr      "_"
        IL_0200:  ldloca.s   V_10
        IL_0202:  constrained. [runtime]System.Int32
        IL_0208:  callvirt   instance string [runtime]System.Object::ToString()
        IL_020d:  ldstr      "_"
        IL_0212:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0217:  stelem     [runtime]System.String
        IL_021c:  dup
        IL_021d:  ldc.i4.s   11
        IL_021f:  ldstr      "_104_"
        IL_0224:  stelem     [runtime]System.String
        IL_0229:  dup
        IL_022a:  ldc.i4.s   12
        IL_022c:  ldstr      "_105_"
        IL_0231:  stelem     [runtime]System.String
        IL_0236:  dup
        IL_0237:  ldc.i4.s   13
        IL_0239:  ldc.i4.s   106
        IL_023b:  stloc.s    V_11
        IL_023d:  call       class [runtime]System.Collections.Generic.List`1<int32> Test::get_arr()
        IL_0242:  ldc.i4.s   106
        IL_0244:  callvirt   instance void class [runtime]System.Collections.Generic.List`1<int32>::Add(!0)
        IL_0249:  ldstr      "_"
        IL_024e:  ldloca.s   V_11
        IL_0250:  constrained. [runtime]System.Int32
        IL_0256:  callvirt   instance string [runtime]System.Object::ToString()
        IL_025b:  ldstr      "_"
        IL_0260:  call       string [runtime]System.String::Concat(string,
                                                                    string,
                                                                    string)
        IL_0265:  stelem     [runtime]System.String
        IL_026a:  call       string [runtime]System.String::Concat(string[])
        IL_026f:  ret
  }"""

        let test6Source = """
let inline inlineStringConcat str1 str2 = str1 + str2

let test6 () =
    inlineStringConcat (inlineStringConcat (ss 1) (ss 2)) (ss 3) + ss 4
"""
        let test6IL = """.method public static string  test6() cil managed
  {
    
    .maxstack  8
    .locals init (int32 V_0,
             int32 V_1,
             int32 V_2,
             int32 V_3)
    IL_0000:  ldc.i4.1
    IL_0001:  stloc.0
    IL_0002:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0007:  ldc.i4.1
    IL_0008:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_000d:  ldstr      "_"
    IL_0012:  ldloca.s   V_0
    IL_0014:  constrained. [mscorlib]System.Int32
    IL_001a:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_001f:  ldstr      "_"
    IL_0024:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0029:  ldc.i4.2
    IL_002a:  stloc.1
    IL_002b:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0030:  ldc.i4.2
    IL_0031:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0036:  ldstr      "_"
    IL_003b:  ldloca.s   V_1
    IL_003d:  constrained. [mscorlib]System.Int32
    IL_0043:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0048:  ldstr      "_"
    IL_004d:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_0052:  ldc.i4.3
    IL_0053:  stloc.2
    IL_0054:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0059:  ldc.i4.3
    IL_005a:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_005f:  ldstr      "_"
    IL_0064:  ldloca.s   V_2
    IL_0066:  constrained. [mscorlib]System.Int32
    IL_006c:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0071:  ldstr      "_"
    IL_0076:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_007b:  ldc.i4.4
    IL_007c:  stloc.3
    IL_007d:  call       class [mscorlib]System.Collections.Generic.List`1<int32> Test::get_arr()
    IL_0082:  ldc.i4.4
    IL_0083:  callvirt   instance void class [mscorlib]System.Collections.Generic.List`1<int32>::Add(!0)
    IL_0088:  ldstr      "_"
    IL_008d:  ldloca.s   V_3
    IL_008f:  constrained. [mscorlib]System.Int32
    IL_0095:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_009a:  ldstr      "_"
    IL_009f:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_00a4:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string,
                                                                string)
    IL_00a9:  ret
  }"""

        let test7Source = """
let test7 () =
    let x = 1
    x.ToString() + x.ToString() + x.ToString()
"""
        let test7IL = """.method public static string  test7() cil managed
  {
    
    .maxstack  5
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.1
    IL_0001:  stloc.0
    IL_0002:  ldloca.s   V_0
    IL_0004:  constrained. [mscorlib]System.Int32
    IL_000a:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_000f:  ldloca.s   V_0
    IL_0011:  constrained. [mscorlib]System.Int32
    IL_0017:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_001c:  ldloca.s   V_0
    IL_001e:  constrained. [mscorlib]System.Int32
    IL_0024:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0029:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string)
    IL_002e:  ret
  }"""

        let test8Source = """
let test8 () =
    let x = 1
    x.ToString() + x.ToString() + x.ToString() + x.ToString()
"""
        let test8IL = """.method public static string  test8() cil managed
  {
    
    .maxstack  6
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.1
    IL_0001:  stloc.0
    IL_0002:  ldloca.s   V_0
    IL_0004:  constrained. [mscorlib]System.Int32
    IL_000a:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_000f:  ldloca.s   V_0
    IL_0011:  constrained. [mscorlib]System.Int32
    IL_0017:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_001c:  ldloca.s   V_0
    IL_001e:  constrained. [mscorlib]System.Int32
    IL_0024:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0029:  ldloca.s   V_0
    IL_002b:  constrained. [mscorlib]System.Int32
    IL_0031:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0036:  call       string [mscorlib]System.String::Concat(string,
                                                                string,
                                                                string,
                                                                string)
    IL_003b:  ret
  }"""

        let test9Source = """
let test9 () =
    let x = 1
    x.ToString() + x.ToString() + x.ToString() + x.ToString() + x.ToString()
"""
        let test9IL = """.method public static string  test9() cil managed
  {
    
    .maxstack  6
    .locals init (int32 V_0)
    IL_0000:  ldc.i4.1
    IL_0001:  stloc.0
    IL_0002:  ldc.i4.5
    IL_0003:  newarr     [mscorlib]System.String
    IL_0008:  dup
    IL_0009:  ldc.i4.0
    IL_000a:  ldloca.s   V_0
    IL_000c:  constrained. [mscorlib]System.Int32
    IL_0012:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0017:  stelem     [mscorlib]System.String
    IL_001c:  dup
    IL_001d:  ldc.i4.1
    IL_001e:  ldloca.s   V_0
    IL_0020:  constrained. [mscorlib]System.Int32
    IL_0026:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_002b:  stelem     [mscorlib]System.String
    IL_0030:  dup
    IL_0031:  ldc.i4.2
    IL_0032:  ldloca.s   V_0
    IL_0034:  constrained. [mscorlib]System.Int32
    IL_003a:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_003f:  stelem     [mscorlib]System.String
    IL_0044:  dup
    IL_0045:  ldc.i4.3
    IL_0046:  ldloca.s   V_0
    IL_0048:  constrained. [mscorlib]System.Int32
    IL_004e:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0053:  stelem     [mscorlib]System.String
    IL_0058:  dup
    IL_0059:  ldc.i4.4
    IL_005a:  ldloca.s   V_0
    IL_005c:  constrained. [mscorlib]System.Int32
    IL_0062:  callvirt   instance string [mscorlib]System.Object::ToString()
    IL_0067:  stelem     [mscorlib]System.String
    IL_006c:  call       string [mscorlib]System.String::Concat(string[])
    IL_0071:  ret
  }"""

        let sources =
            [
                baseSource
                test1Source
                test2Source
                test3Source
                test4Source
                test5Source
                test6Source
                test7Source
                test8Source
                test9Source
            ]
        let source = String.Join("", sources)
        CompilerAssert.CompileLibraryAndVerifyIL(
            source,
            (fun verifier ->
                verifier.VerifyIL
                    [
                        test1IL
                        test2IL
                        test3IL
                        test4IL
                        test5IL
                        test6IL
                        test7IL
                        test8IL
                        test9IL
                    ]
            ))
#endif
