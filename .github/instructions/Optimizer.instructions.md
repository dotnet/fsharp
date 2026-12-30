---
applyTo:
  - "src/Compiler/Optimize/**/*.{fs,fsi}"
---

Read `docs/optimizations.md`.

Do not compute an optimization order from the unoptimized tree: inlining and trait resolution add references. See [predicted inline order postmortem](../../docs/postmortems/regression-recursive-inline-predicted-order.md).
