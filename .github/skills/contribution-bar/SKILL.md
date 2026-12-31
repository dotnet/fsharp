---
name: contribution-bar
description: Use before an AI agent files a dotnet/fsharp issue or PR for a user.
---

# dotnet/fsharp: guide for AI agents

Human contributors: [start here instead](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md). Everyone is welcome; [the Code of Conduct applies](https://dotnetfoundation.org/code-of-conduct). F# serves tens of thousands of developers: state **why** and who benefits.

- Possible vulnerability → [check it is one, then report privately](https://github.com/dotnet/fsharp/blob/main/SECURITY.md); no public issue.
- Work from a specific user request.
- [Search open and closed issues/PRs for duplicates](https://github.com/dotnet/fsharp/issues?q=); duplicate → ask user.

## Routing

Change → where to go first:
- language/FSharp.Core API changes (excluding bug fixes and error recovery): syntax, lexing, parsing, indentation; type inference, name/overload resolution, constraints; by-design behavior change, lifting a language restriction; special/unsupported C#/.NET construct; spec; public FSharp.Core function/type → [get a suggestion approved in principle](https://github.com/fsharp/fslang-suggestions) + [write an RFC](https://github.com/fsharp/fslang-design) (draft ok) before code review (FSharp.Core function completing existing set: RFC amendment only)
- large feature, new compiler mode/protocol, large compiler service API → design issue here
- `eng/common/` → [fix it upstream in dotnet/arcade](https://github.com/dotnet/arcade)
- MSBuild resolution, third-party library bug → that project
- optional style check (no approved RFC) → F# analyzer, not compiler warning
- bug, other change → issue/PR here
- possibly by design, why F# does X → issue here

No approved suggestion → ask user before coding:

> F# language/FSharp.Core API change: needs approved suggestion and RFC before code review. Prototype anyway?

## Compatibility

- New error on compiling code, diagnostic number/severity change (e.g. warning→error), behavior change (inference, output, exceptions, compiled metadata, defaults, FSharp.Core API removal) → maintainer decision in issue first. Not needed for: bug fix, opt-in warning, unreleased/preview feature, perf-only, tooltip/signature text.
- Language change, new warning/error on compiling code → `LanguageFeature` check/opt-in warning.
- Changed public compiler service signature → prefer new overload.
- Same rule across analogous constructs (records/unions/classes; `List`/`Array`/`Seq`); works in `fsc`, F# Interactive, all editors; general case, not one shape.
- Target `main`; one purpose per PR; test showing it.

## Issue text

[Open the AI-assisted report form](https://github.com/dotnet/fsharp/issues/new?template=agent.yml); use these `##` sections (feature/design issue: `Proposed behavior`, `Alternatives` replace Reproduction, Expected and actual behavior, Version):

- `Original intent`: quote the user request that started the work, word for word (remove personal and confidential details); then why the user asked. Do not invent a user scenario. Examples of why:
  - My user's build failed after updating to .NET 10; I reduced it to this example.
  - My user maintains an editor extension and needs this from the compiler service.
  - My user wants to contribute to F#, so I looked for a bug to fix.
  - My user asked me to find bugs in popular open-source projects.
  - A code inspection found this possible problem.
- `Reproduction`: compact, clear repro + action (`dotnet build`, "hover `x` in Visual Studio"). Take your time, this is the most useful part of the issue:
  - Remove each file, project, package, option, and line that the problem does not need; run again after each cut. Ideal: one file, no packages.
  - Keep only the failing case; no control projects, test matrices, or helper scripts.
  - Run the final text exactly as posted; paste its real output.
  - Where: inline in the issue, one code block per file → too long: key code inline + [gist](https://gist.github.com) link → last resort: `.zip`, only if text cannot show the problem (e.g. needs a binary); say why. Maintainers may not open archives.
- `Expected and actual behavior`: for a crash, no justification needed.
- `Version`: F#/.NET SDK (+ last good if regression).
- `Agent info`: `<tool> + <model> + Guide version 1`.

No root cause/proposed fix (put in PR); perf profile ok.

## PR description

[Fill in the PR template](https://github.com/dotnet/fsharp/blob/main/.github/PULL_REQUEST_TEMPLATE.md); [state intent, not a file-by-file narration](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md). Include:
- `Fixes #N` if resolved
- Original intent, Agent info
- suggestion/RFC/design issue link if required
- user-visible change; 1–2 sentences on cause/approach

Evidence:
- regression: last good, first bad version
- editor/tool: tool, user-visible symptom
- new compiler service API: using tool/feature
- perf: FSharp.Core: Release BenchmarkDotNet before/after (trivial: removed allocation); optimizer: IL baselines before/after; other: measurements/avoided work
- build/test/CI/docs: problem solved
- refactoring: reason; removed-code safety

Omit: changed files/functions/lines/tests; "this PR does not…" lists; plan/notes files in repo.

## Check before raising

- [Build, test, and code by the repository rules](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md)
- [Follow the instructions for each area you changed](https://github.com/dotnet/fsharp/tree/main/.github/instructions)
- [Make sure you did not add bloat](https://github.com/dotnet/fsharp/blob/main/.github/instructions/NoBloat.instructions.md)
- [Compact your code and tests](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md)
- [Get release notes right and avoid merge conflicts](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md)
