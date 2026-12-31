let inline twice (x: ^T) = x + x

type K<'T>() =
    member _.M() = twice 3

[<EntryPoint>]
let main _ =
    let i = K<int>().M()
    if i = 6 then 0 else 1
--------------------------------------------------------------------------------

Test::twice
  (2,28-2,33)  x + x
    IL_0000:  ldarg.0
    IL_0001:  stloc.0
    IL_0002:  ldarg.0
    IL_0003:  stloc.1
    IL_0004:  ldloc.0
    IL_0005:  ldloc.1
    IL_0006:  tail.
    IL_0008:  call LanguagePrimitives::AdditionDynamic
    IL_000d:  ret

Test::twice$W
  (2,28-2,33)  x + x
    IL_0000:  ldarg.1
    IL_0001:  stloc.0
    IL_0002:  ldarg.1
    IL_0003:  stloc.1
    IL_0004:  ldarg.0
    IL_0005:  ldloc.0
    IL_0006:  ldloc.1
    IL_0007:  tail.
    IL_0009:  call InvokeFast
    IL_000e:  ret

Test::main
  (9,5-9,25)  let i = K<int>().M()
    IL_0000:  newobj .ctor
    IL_0005:  callvirt M
    IL_000a:  stloc.0

  (10,5-10,18)  if i = 6 then
    IL_000b:  ldloc.0
    IL_000c:  ldc.i4.6
    IL_000d:  bne.un.s IL_0011

  (10,19-10,20)  0
    IL_000f:  ldc.i4.0
    IL_0010:  ret

  (10,26-10,27)  1
    IL_0011:  ldc.i4.1
    IL_0012:  ret

Test::<twice>__debug@5
  (2,28-2,33)  x + x
    IL_0000:  ldarg.0
    IL_0001:  ldarg.0
    IL_0002:  add
    IL_0003:  ret

K`1::.ctor
  (4,6-4,7)  K
    IL_0000:  ldarg.0
    IL_0001:  callvirt Object::.ctor
    IL_0006:  ldarg.0
    IL_0007:  pop
    IL_0008:  ret

K`1::M
  (5,20-5,27)  twice 3
    IL_0000:  ldc.i4.3
    IL_0001:  tail.
    IL_0003:  call Test::<twice>__debug@5
    IL_0008:  ret
