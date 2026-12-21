---
name: contribution-bar
description: Use before an AI agent files a dotnet/fsharp issue or PR for a user.
---

# dotnet/fsharp: guide for AI agents

Direct contributors: [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md). Everyone is welcome; [Code of Conduct](https://dotnetfoundation.org/code-of-conduct) applies. F# serves tens of thousands of developers: state **why** and who benefits.

- Possible vulnerability → [SECURITY.md](https://github.com/dotnet/fsharp/blob/main/SECURITY.md); no public issue.
- Work from a specific user request.
- Search open/closed [issues/PRs](https://github.com/dotnet/fsharp/issues?q=); duplicate → ask user.

## Routing

| Change | First |
|---|---|
| syntax, lexing, parsing, indentation; type inference, name/overload resolution, constraints; by-design behavior change, lifting a language restriction; special/unsupported C#/.NET construct; spec; public FSharp.Core function/type | suggestion approved in principle in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions) + [RFC](https://github.com/fsharp/fslang-design) (draft ok) before code review (FSharp.Core function completing an existing set: RFC amendment only) |
| large feature, new compiler mode/protocol, large compiler service API | design issue here |
| `eng/common/` | [dotnet/arcade](https://github.com/dotnet/arcade) |
| MSBuild resolution, third-party library bug | that project |
| optional style check (no approved RFC) | F# analyzer, not compiler warning |
| bug, other change | issue/PR here |
| possibly by design, why F# does X | issue |

No approved suggestion → ask user before coding:

> F# language/FSharp.Core API change: needs an approved language suggestion and an RFC before code review. Prototype anyway?

## Compatibility

- New error on compiling code, warning→error, behavior change (inference, output, exceptions, compiled metadata, defaults, FSharp.Core API removal) → maintainer decision in an issue first.
- Language change, new warning/error on compiling code → `LanguageFeature` check/opt-in warning.
- Changed public compiler service signature → prefer new overload.
- Same rule across analogous constructs (records/unions/classes; `List`/`Array`/`Seq`); works in `fsc`, F# Interactive, all editors; general case, not one shape.
- Target `main`; one purpose per PR; add a test showing it.

## Issue text

Use [AI-assisted report form](https://github.com/dotnet/fsharp/issues/new?template=agent.yml) `##` sections (feature/design issue: `Proposed behavior`, `Alternatives` replace Reproduction, Expected and actual behavior, Version):

- `User goal`: why the user started (no personal details). Examples:
  - My user's build failed after updating to .NET 10; I reduced it to this example.
  - My user maintains an editor extension and needs this from the compiler service.
  - My user wants to contribute to F#, so I looked for a bug to fix.
  - My user asked me to find bugs in popular open-source projects.
  - A code inspection found this possible problem.
- `Reproduction`: minimal single-file repro (ideally no packages) + action (`dotnet build`, "hover `x` in Visual Studio").
- `Expected and actual behavior`: crash needs no reason.
- `Version`: F#/.NET SDK (+ last good if regression).
- `Agent info`: `<tool> + <model> + Guide version 1`.

No root cause/proposed fix (put in PR); perf profile ok.

## PR description

Follow for code and description: [PR template](https://github.com/dotnet/fsharp/blob/main/.github/PULL_REQUEST_TEMPLATE.md), [pr-description](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md), [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), matching [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions), [code-compaction](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md), [release-notes](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md). Include:

- `Fixes #N` if resolved
- User goal, Agent info
- suggestion/RFC/design issue link if required
- user-visible change; 1–2 sentences on cause/approach

| Change | Evidence |
|---|---|
| regression | last good, first bad version |
| editor/tool | tool, user-visible symptom |
| new compiler service API | using tool/feature |
| perf | FSharp.Core: Release BenchmarkDotNet before/after (trivial: removed allocation); optimizer: IL baselines before/after; other: measurements/avoided work |
| build/test/CI/docs | problem solved |
| refactoring | reason; removed-code safety |

Omit: changed files/functions/lines/tests; "this PR does not…" lists; plan/notes files in repo.
