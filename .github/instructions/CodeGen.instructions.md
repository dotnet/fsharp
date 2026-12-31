---
applyTo:
  - "src/Compiler/CodeGen/**/*.{fs,fsi}"
---

Read `docs/representations.md`.

The `cgbuf` stack model must equal the real IL stack before any code that can emit a debug point: `EmitDebugPoint` spills the model to locals. After a branch that leaves a fake or stale entry, call `CG.SetStack` first. Test with `compileAndRun` in Debug and Release. See [debug-point stack spill postmortem](../../docs/postmortems/regression-debug-point-stack-spill-invalid-il.md).

For `--realsig+` visibility / closure-placement bugs (MethodAccessException under realsig+, IL `private` vs `assembly`, where synthesized closures/state-machines/TLR-lifts nest via `eenv.cloc`), see the `realsig-codegen` skill.
