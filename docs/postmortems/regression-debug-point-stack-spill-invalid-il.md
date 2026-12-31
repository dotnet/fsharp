---
title: Debug-point stack spill
category: Postmortems
categoryindex: 550
index: 800
---
# Regression: Debug-point stack spill turns a stale stack model into invalid IL

## Summary

PR [#19877](https://github.com/dotnet/fsharp/pull/19877) made `EmitDebugPoint` spill the code generator's stack model to locals. Before, an incorrect model only affected `maxstack`. After, each stale or fake entry became a real `stloc`. The method then failed at run time with a stack underflow. Shipped in SDK 10.0.400 and 11.0.100. External users reported it 5 times.

## Error Manifestation

The code compiles without a warning. The method throws on its first call:

```text
System.InvalidProgramException: Common Language Runtime detected an invalid program.
ILVerify: [StackUnderflow] Repro::repro(bool) offset 0x0D
```

Known shapes:

```fsharp
// Debug only (#20910, #21228): non-tail match, last rule binds a parameterized active pattern
let (|Add|) k x = x + k
let f x = Some (match x with Add 1 0 -> 0 | Add 2 y -> y)

// Debug and Release (#20564, #20871, #21316): raise in an argument position
task { raise (Exception(if c then "a" else "b")) }
```

## Root Cause

`CodeGenBuffer` keeps a model of the IL evaluation stack. Code paths set it with `CG.SetStack`.

Before #19877, the model was bookkeeping. Two places left it wrong for a short time, without effect:

| Place | Model contains | Real IL stack |
|---|---|---|
| `GenDecisionTreeTarget` | stack left by the previous target, until after the bindings | incoming stack |
| `raise` in `GenAsmCode` | fake result value of the never-taken branch | no fake value |

#19877 added this to `EmitDebugPoint`:

```fsharp
for ty in stack ->                       // the model, not the real stack
    cgbuf.EmitInstr(pop 1, Push0, mkStloc idx)
```

Now a debug point in a target binding or a `raise` argument emitted `stloc` for a value that was not there.

Violated assumption: the stack model is exact at every point where code is emitted.

## Why It Escaped

- #19877 updated more than 20 IL baseline files. Baselines compare IL text. They do not verify or run the IL.
- No test put a debug point inside a match-target binding or a `raise` argument with a non-empty stack.
- The `raise` shape needs a spill. Before #19877 nothing spilled there, so the fake value was harmless.

## Fix

Restore the model before the code that can emit a debug point.

- [#21003](https://github.com/dotnet/fsharp/pull/21003): `GenDecisionTreeTarget` calls `CG.SetStack cgbuf stackAtTargets` before the bindings, not after.
- [#20885](https://github.com/dotnet/fsharp/pull/20885): `raise` resets the model to `stackBefore` on the throwing path.

## Timeline

| Date | Event |
|---|---|
| 2026-06-04 | #19877 merges: debug points spill the stack model. |
| 2026-08-11 | Ships in SDK 10.0.400. |
| 2026-09-16 | #20564: `raise` with `if` argument, stack underflow. |
| 2026-10-27 | #20871: `raise` with a record copy in `async`. |
| 2026-11-02 | #20910: active-pattern match, Debug. |
| 2026-11-10 | Ships in SDK 11.0.100. |
| 2026-11-27 | #20885 fixes `raise`. |
| 2026-11-28 | #21003 fixes match targets. |
| 2026-12-22 | #21228: backport request, all current SDKs affected. |
| 2026-12-30 | #21316: `raise` in `task`, SDK 10.0.405 and 11.0.101. |

## Prevention

- Rule in [`CodeGen.instructions.md`](https://github.com/dotnet/fsharp/blob/main/.github/instructions/CodeGen.instructions.md): the stack model must equal the real IL stack before any code that can emit a debug point.
- Tests for IL emit changes run the program with `compileAndRun` in Debug and Release.
