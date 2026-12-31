---
title: Overview
category: Postmortems
categoryindex: 550
index: 100
---
# Postmortems

Detailed write-ups of bugs that were hard to diagnose, had non-obvious root causes, or taught us something worth preserving. Each document captures the symptoms, root cause, fix, and timeline so that future contributors can recognize similar patterns early.

These are referenced from [agentic instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) and serve as deeper reading — the instructions tell you *what* to do, the postmortems explain *why* the rules exist.

## Index

- [`regression-fs0229-bstream-misalignment.md`](regression-fs0229-bstream-misalignment.md) — a conditional write with an unconditional read shifted the pickle B-stream, producing `FS0229` when reading older metadata.
- [`regression-legacy-inline-metadata-dynamic-invocation.md`](regression-legacy-inline-metadata-dynamic-invocation.md) — a new inline-flag case reused a serialized bit pattern that already meant "required inline" in F# 5 binaries, breaking cross-assembly SRTP at runtime.
- [`regression-sourcebuild-cpm-runtime-version-floor.md`](regression-sourcebuild-cpm-runtime-version-floor.md) — renaming the CPM runtime-package pins to computed `$(System*CentralVersion)` aliases with a floor defeated source-build's `$(System*Version)` override, causing prebuilt/`NU1109` failures in the VMR that fsharp CI could not see.
- [`regression-parse-tree-fidelity-return-attributes.md`](regression-parse-tree-fidelity-return-attributes.md) — a semantic lowering moved into the parser made `SynBinding.attributes` drop `[<return: X>]`, so tools reading the untyped tree silently deleted attributes the source visibly had.
- [`near-miss-core-language-feature-gate-skew.md`](near-miss-core-language-feature-gate-skew.md) — FSharp.Core adopted optimization metadata unconditionally while the new compiler kept its declaration preview-only, so only a fresh-compiler VMR stage-2 rebuild exposed the F# 11 mismatch.
- [`regression-extension-srtp-evidence-across-files.md`](regression-extension-srtp-evidence-across-files.md) — copied extension-SRTP constraints lost scope or selected witnesses across files, producing FS0001 and FS0971 in released RC1 bits.
- [`regression-debug-point-stack-spill-invalid-il.md`](regression-debug-point-stack-spill-invalid-il.md) — debug points began to spill the code generator's stack model, so stale model entries became real `stloc` instructions and produced `InvalidProgramException`.
- [`regression-recursive-inline-predicted-order.md`](regression-recursive-inline-predicted-order.md) — the optimizer predicted recursive-group order from the unoptimized tree, missed references created by inlining, and failed with FS1114.
