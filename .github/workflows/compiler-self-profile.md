---
name: Compiler Self Profile
description: |
  Weekly profiling of the F# compiler compiling its own FSharp.Compiler.Service
  sources. Keeps a short investigation log in repo memory and opens at most one
  draft PR with a measured, tested optimization.

imports:
  - shared/model-defaults.md

on:
  schedule: weekly
  workflow_dispatch:

if: github.event_name != 'schedule' || github.repository == 'dotnet/fsharp'

timeout-minutes: 300

permissions: read-all

network:
  allowed:
  - defaults
  - dotnet

tools:
  github:
    toolsets: [pull_requests]
  bash: true
  edit:
  repo-memory:
    branch-name: memory/compiler-self-profile
    allowed-extensions: [".md"]
    max-file-count: 1
    max-file-size: 16384

safe-outputs:
  report-failure-as-issue: false
  noop:
    report-as-issue: false
  # Strict mode fails detection on a threat verdict or detector failure, so push_repo_memory does not persist the notes.
  threat-detection:
    continue-on-error: false
  create-pull-request:
    draft: true
    title-prefix: "[compiler-self-profile] "
    labels: [automation, Performance]
    max: 1
    allowed-files: ["src/Compiler/**", "docs/release-notes/.FSharp.Compiler.Service/**", "tests/**"]

steps:
  - name: Build the Release compiler and keep a baseline copy
    run: |
      export DOTNET_INSTALL_DIR="$PWD/.dotnet"
      ./build.sh -c Release
      ./.dotnet/dotnet tool restore
      cp -r artifacts/bin/fsc/Release/net*.0 artifacts/fsc-baseline
---

# Compiler self-profile

The Release compiler built from the checked-out commit is in `artifacts/bin/fsc/Release/<tfm>/`,
with an untouched copy in `artifacts/fsc-baseline/`. Use `./.dotnet/dotnet`; do not change
`global.json`. The workload is compiling `src/Compiler/FSharp.Compiler.Service.fsproj` (Release,
`netstandard2.0`); `eng/scripts/compiler-self-profile.py` prints its exact `workload:` command.

## 1. Recall

Read `/tmp/gh-aw/repo-memory/default/notes.md`. Do not retry an idea recorded as rejected unless
the code it depends on has changed.

If an open pull request labelled `automation` has a title starting with `[compiler-self-profile]`,
append a line saying so to the notes, call `noop` and stop.

## 2. Profile

Run the workload command once with `artifacts/fsc-baseline/fsc.dll`, after `mkdir -p artifacts/traces`,
with these variables set:

```bash
DOTNET_EnableEventPipe=1
DOTNET_EventPipeOutputPath=$PWD/artifacts/traces/trace-{pid}.nettrace
DOTNET_EventPipeConfig=Microsoft-DotNETCore-SampleProfiler:0:5,Microsoft-Windows-DotNETRuntime:0x1:5
```

This samples CPU stacks plus GC and allocation-tick events. The largest trace is the fsc process;
analyze it with `./.dotnet/dotnet dotnet-trace report <trace> topN` or `dotnet-trace convert`. The
sampler records idle threads too, so look past wait and block frames. Pick one hot spot with a
plausible, local fix.

## 3. Change and validate

Make the smallest change in `src/Compiler` that addresses it. Then:

1. Rebuild the compiler: `./.dotnet/dotnet build src/fsc/fscProject/fsc.fsproj -c Release`.
2. Run the tests that cover the changed code, e.g.
   `./.dotnet/dotnet test --project tests/FSharp.Compiler.ComponentTests -c Release -- --filter-class "<area>*"`.
3. Measure noise, then the change. Both arms compile the same sources, so the comparison is fair
   even though the workload includes your edit.

   ```bash
   rm -rf artifacts/fsc-candidate && cp -r artifacts/bin/fsc/Release/net*.0 artifacts/fsc-candidate
   python3 eng/scripts/compiler-self-profile.py artifacts/fsc-baseline artifacts/fsc-baseline
   python3 eng/scripts/compiler-self-profile.py artifacts/fsc-baseline artifacts/fsc-candidate
   ```

Keep the change only if the tests pass and the candidate's improvement in elapsed time or peak RSS
is clearly larger than the A/A difference. Otherwise revert it and record why in the notes. Try
another hot spot only if fewer than 150 minutes have passed since you started; then go to step 4.

## 4. Report

Append one line per idea to `notes.md`: date, hot spot, change, A/A and A/B results, outcome.
Keep the file under 12 KB by deleting the oldest lines.

If a change was kept, add a release note to the highest-versioned file in
`docs/release-notes/.FSharp.Compiler.Service/`, run `./.dotnet/dotnet fantomas` on the changed
files, and open a draft pull request whose body contains the hot spot, the trace evidence, both
measurement outputs verbatim, and the tests run. CI on the draft is the full correctness gate.
Otherwise call `noop` with the summary.