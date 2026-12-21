




.assembly extern runtime { }
.assembly extern FSharp.Core { }
.assembly assembly
{
  .custom instance void [FSharp.Core]Microsoft.FSharp.Core.FSharpInterfaceDataVersionAttribute::.ctor(int32,
                                                                                                      int32,
                                                                                                      int32) = ( 01 00 02 00 00 00 00 00 00 00 00 00 00 00 00 00 ) 

  
  

  .hash algorithm 0x00008004
  .ver 0:0:0:0
}
.module assembly.exe

.imagebase {value}
.file alignment 0x00000200
.stackreserve 0x00100000
.subsystem 0x0003       
.corflags 0x00000001    





.class public abstract auto ansi sealed assembly
       extends [runtime]System.Object
{
  .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationMappingAttribute::.ctor(valuetype [FSharp.Core]Microsoft.FSharp.Core.SourceConstructFlags) = ( 01 00 07 00 00 00 00 00 ) 
  .field static assembly class [runtime]System.Tuple`4<int32,int32,int32,int32> arg@1
  .custom instance void [runtime]System.Diagnostics.DebuggerBrowsableAttribute::.ctor(valuetype [runtime]System.Diagnostics.DebuggerBrowsableState) = ( 01 00 00 00 00 00 00 00 ) 
  .method public static class [runtime]System.Tuple`4<int32,int32,int32,int32> F<a>(!!a y) cil managed
  {
    
    .maxstack  7
    .locals init (valuetype [runtime]System.DateTime V_0,
             int32 V_1,
             valuetype [runtime]System.DateTime V_2,
             int32 V_3,
             valuetype [runtime]System.DateTime V_4,
             int32 V_5,
             valuetype [runtime]System.DateTime V_6)
    IL_0000:  nop
    IL_0001:  call       valuetype [runtime]System.DateTime [runtime]System.DateTime::get_Now()
    IL_0006:  stloc.0
    IL_0007:  ldloca.s   V_0
    IL_0009:  call       instance int32 [runtime]System.DateTime::get_Year()
    IL_000e:  ldc.i4     0x7d0
    IL_0013:  ble.s      IL_0019

    IL_0015:  ldc.i4.1
    IL_0016:  nop
    IL_0017:  br.s       IL_001b

    IL_0019:  ldc.i4.2
    IL_001a:  nop
    IL_001b:  stloc.1
    IL_001c:  ldloc.1
    IL_001d:  call       valuetype [runtime]System.DateTime [runtime]System.DateTime::get_Now()
    IL_0022:  stloc.2
    IL_0023:  ldloca.s   V_2
    IL_0025:  call       instance int32 [runtime]System.DateTime::get_Year()
    IL_002a:  ldc.i4     0x7d0
    IL_002f:  ble.s      IL_0037

    IL_0031:  stloc.1
    IL_0032:  ldloc.1
    IL_0033:  ldc.i4.1
    IL_0034:  nop
    IL_0035:  br.s       IL_003b

    IL_0037:  stloc.1
    IL_0038:  ldloc.1
    IL_0039:  ldc.i4.2
    IL_003a:  nop
    IL_003b:  stloc.1
    IL_003c:  stloc.3
    IL_003d:  ldloc.3
    IL_003e:  ldloc.1
    IL_003f:  call       valuetype [runtime]System.DateTime [runtime]System.DateTime::get_Now()
    IL_0044:  stloc.s    V_4
    IL_0046:  ldloca.s   V_4
    IL_0048:  call       instance int32 [runtime]System.DateTime::get_Year()
    IL_004d:  ldc.i4     0x7d0
    IL_0052:  bge.s      IL_005c

    IL_0054:  stloc.1
    IL_0055:  stloc.3
    IL_0056:  ldloc.3
    IL_0057:  ldloc.1
    IL_0058:  ldc.i4.1
    IL_0059:  nop
    IL_005a:  br.s       IL_0062

    IL_005c:  stloc.1
    IL_005d:  stloc.3
    IL_005e:  ldloc.3
    IL_005f:  ldloc.1
    IL_0060:  ldc.i4.2
    IL_0061:  nop
    IL_0062:  stloc.1
    IL_0063:  stloc.3
    IL_0064:  stloc.s    V_5
    IL_0066:  ldloc.s    V_5
    IL_0068:  ldloc.3
    IL_0069:  ldloc.1
    IL_006a:  call       valuetype [runtime]System.DateTime [runtime]System.DateTime::get_Now()
    IL_006f:  stloc.s    V_6
    IL_0071:  ldloca.s   V_6
    IL_0073:  call       instance int32 [runtime]System.DateTime::get_Year()
    IL_0078:  ldc.i4     0x7d0
    IL_007d:  bge.s      IL_008b

    IL_007f:  stloc.1
    IL_0080:  stloc.3
    IL_0081:  stloc.s    V_5
    IL_0083:  ldloc.s    V_5
    IL_0085:  ldloc.3
    IL_0086:  ldloc.1
    IL_0087:  ldc.i4.1
    IL_0088:  nop
    IL_0089:  br.s       IL_0095

    IL_008b:  stloc.1
    IL_008c:  stloc.3
    IL_008d:  stloc.s    V_5
    IL_008f:  ldloc.s    V_5
    IL_0091:  ldloc.3
    IL_0092:  ldloc.1
    IL_0093:  ldc.i4.2
    IL_0094:  nop
    IL_0095:  newobj     instance void class [runtime]System.Tuple`4<int32,int32,int32,int32>::.ctor(!0,
                                                                                                            !1,
                                                                                                            !2,
                                                                                                            !3)
    IL_009a:  ret
  } 

  .method assembly specialname static class [runtime]System.Tuple`4<int32,int32,int32,int32> get_arg@1() cil managed
  {
    
    .maxstack  8
    IL_0000:  ldsfld     class [runtime]System.Tuple`4<int32,int32,int32,int32> assembly::arg@1
    IL_0005:  ret
  } 

  .method private specialname rtspecialname static void  .cctor() cil managed
  {
    
    .maxstack  8
    IL_0000:  ldc.i4.0
    IL_0001:  stsfld     int32 '<StartupCode$assembly>'.$assembly::init@
    IL_0006:  ldsfld     int32 '<StartupCode$assembly>'.$assembly::init@
    IL_000b:  pop
    IL_000c:  ret
  } 

  .method assembly static void  staticInitialization@() cil managed
  {
    
    .maxstack  8
    IL_0000:  ldc.i4.1
    IL_0001:  call       class [runtime]System.Tuple`4<int32,int32,int32,int32> assembly::F<int32>(!!0)
    IL_0006:  stsfld     class [runtime]System.Tuple`4<int32,int32,int32,int32> assembly::arg@1
    IL_000b:  ret
  } 

  .property class [runtime]System.Tuple`4<int32,int32,int32,int32>
          arg@1()
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationMappingAttribute::.ctor(valuetype [FSharp.Core]Microsoft.FSharp.Core.SourceConstructFlags) = ( 01 00 09 00 00 00 00 00 ) 
    .get class [runtime]System.Tuple`4<int32,int32,int32,int32> assembly::get_arg@1()
  } 
} 

.class private abstract auto ansi sealed '<StartupCode$assembly>'.$assembly
       extends [runtime]System.Object
{
  .field static assembly int32 init@
  .custom instance void [runtime]System.Diagnostics.DebuggerBrowsableAttribute::.ctor(valuetype [runtime]System.Diagnostics.DebuggerBrowsableState) = ( 01 00 00 00 00 00 00 00 ) 
  .custom instance void [runtime]System.Runtime.CompilerServices.CompilerGeneratedAttribute::.ctor() = ( 01 00 00 00 ) 
  .custom instance void [runtime]System.Diagnostics.DebuggerNonUserCodeAttribute::.ctor() = ( 01 00 00 00 ) 
  .method public static void  main@() cil managed
  {
    .entrypoint
    
    .maxstack  8
    IL_0000:  call       void assembly::staticInitialization@()
    IL_0005:  ret
  } 

} 






