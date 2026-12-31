---
title: Predicted inline order
category: Postmortems
categoryindex: 550
index: 900
---
# Regression: Predicted optimization order misses references created by inlining

## Summary

PR [#20111](https://github.com/dotnet/fsharp/pull/20111) made the optimizer process a recursive group in a predicted dependency order. It found dependencies in the unoptimized tree. Inlining creates new references, so the prediction missed some. A member then used an inline sibling that was not optimized yet, and the build failed with FS1114. Shipped in SDK 11.0.100.

## Error Manifestation

```fsharp
type X(y: int) =
    member x.Y = y
    static member inline (*) (a: int, b: X) = X(a * b.Y)
    member x.Multiply (a: int) = a * x
```

```text
test.fsx(4,34): error FS1114: The value 'FSI_0001.X.(*)' was marked inline but was not bound in the optimization environment
```

SDK 10.0.4xx compiles this code. Workarounds: remove `inline`, or move the caller out of the type.

## Root Cause

An inline value can be inlined only after the optimizer has its optimized body in the environment. In a recursive group, a caller can come before the inline member in source order.

#20111 (`GetBindingOptimizationOrder`, `TopologicalPostOrder`) read the free variables of each binding and optimized inline siblings first.

In `Multiply`, the source has no reference to `X.(*)`. It calls FSharp.Core `(*)`. After the optimizer inlines that operator, the trait call resolves to `X.(*)`. The predicted order did not contain this edge.

Violated assumption: the references of a binding before optimization are all its references after optimization.

## Why It Escaped

- The #20111 tests used inline siblings that the source names directly, or through a trait witness.
- No test reached a sibling only through another inline function, such as an FSharp.Core operator.

## Fix

[#21017](https://github.com/dotnet/fsharp/pull/21017) removes the prediction: Optimizer.fs +75 -225. `OptimizeRecGroup` processes the group in source order. At the first lookup of a pending inline sibling, `TryGetInfoForLocalValue` optimizes that sibling on demand.

## Timeline

| Date | Event |
|---|---|
| 2026-09-16 | #20111 merges: predicted dependency order for recursive groups. |
| 2026-11-10 | Ships in SDK 11.0.100. |
| 2026-11-23 | #21016 reported: FS1114 with an inline operator on a type. |
| 2026-11-23 | #21017 merges: on-demand optimization of inline siblings. |
| 2026-12-08 | SDK 11.0.101 ships, still affected. |

## Prevention

- Rule in [`Optimizer.instructions.md`](https://github.com/dotnet/fsharp/blob/main/.github/instructions/Optimizer.instructions.md): do not compute optimization order from the unoptimized tree. Inlining and trait resolution add references.
- [`Regression_RecursiveInlineMemberDependencies.fs`](https://github.com/dotnet/fsharp/blob/main/tests/FSharp.Compiler.ComponentTests/EmittedIL/Inlining/Regression_RecursiveInlineMemberDependencies.fs) now covers references through FSharp.Core operators and generic collection functions.
