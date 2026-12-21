---
name: contribution-bar
description: Use before an AI agent files an issue or opens a pull request in dotnet/fsharp, on behalf of a user. Gives the user-goal section, where each kind of change goes first, compatibility rules, the issue text, and the PR description content.
---

# dotnet/fsharp: guide for AI agents

For AI agents filing issues/PRs for a user (direct contributors: [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md)). Everyone is welcome; [Code of Conduct](https://dotnetfoundation.org/code-of-conduct) applies. F# serves tens of thousands of developers: state **why** the change exists and who benefits.

## Before you start

- Possible vulnerability → [SECURITY.md](https://github.com/dotnet/fsharp/blob/main/SECURITY.md); no public issue.
- Work from a specific user request (issue, link, or problem).
- Search open/closed [issues and PRs](https://github.com/dotnet/fsharp/issues?q=); duplicate → ask user.

## Where it goes first

| Change | First step |
|---|---|
| syntax, lexing, parsing, indentation; type inference, name/overload resolution, constraints; by-design behavior change or lifting a language restriction; special C#/.NET construct handling or unsupported construct; spec; public FSharp.Core function/type | approved suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions); [RFC](https://github.com/fsharp/fslang-design) before merge |
| large feature, new compiler mode, large compiler service API | design issue here |
| `eng/common/` | [dotnet/arcade](https://github.com/dotnet/arcade) |
| optional style check (no approved RFC) | F# analyzer, not compiler warning |
| bug, other change | issue or PR here |
| unsure if bug or by design; why F# does X | issue here |

No approved suggestion → ask user before coding:

> F# language or FSharp.Core API changes need an approved language suggestion before review. I can prototype it, but it is unlikely to merge without approval. Continue?

## Compatibility

- Language change or new warning on compiling code → `LanguageFeature` check or opt-in warning.
- New error on compiling code, warning→error, or behavior change (inference, output, codegen, defaults) → maintainer decision in an issue first.
- Changed public compiler service signature → prefer new overload.
- Same rule across analogous constructs (records/unions/classes; `List`/`Array`/`Seq`); works in `fsc`, F# Interactive, and all editors.
- Fix the general case, not one shape. Target `main`. One purpose per PR. Add a test showing the change.

## Issue text

Use [AI-assisted report form](https://github.com/dotnet/fsharp/issues/new?template=agent.yml) with:

```md
## User goal
## Reproduction
## Expected and actual behavior
## Version
## Agent info
```

Feature/design issue: replace middle three with `## Proposed behavior` and `## Alternatives`.

- User goal: why you are here, in terms of the person who started your work. No personal details. Examples:
  - My user's build failed after updating to .NET 10; I reduced it to this example.
  - My user maintains an editor extension and needs this from the compiler service.
  - My user wants to contribute to F#, so I looked for a bug to fix.
  - My user asked me to find bugs in popular open-source projects.
  - A code inspection found this possible problem.
- Reproduction: minimal single-file repro (no packages if possible) + action (`dotnet build`, "hover `x` in Visual Studio").
- Expected and actual behavior: crash needs no reason.
- Version: F#/.NET SDK (+ last good version if regression).
- Agent info: `<tool> + <model> + Guide version 1`.

No root-cause analysis or proposed fix (put in PR); perf profile ok.

## PR description

[PR template](https://github.com/dotnet/fsharp/blob/main/.github/PULL_REQUEST_TEMPLATE.md), [pr-description skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md). Include:

- `Fixes #N` if it resolves #N
- User goal and Agent info (as above)
- suggestion/RFC/design issue link if required
- user-visible change; 1–2 sentences on cause/approach
- evidence:

| Change | Evidence |
|---|---|
| regression | last good and first bad version |
| editor/tool | tool, user-visible symptom |
| new compiler service API | using tool/feature |
| FSharp.Core perf | Release BenchmarkDotNet before/after |
| optimizer perf | IL baselines before/after |
| other perf | measurements or removed work |
| refactoring | reason; why removed code is safe |

Omit: changed files/functions/lines/tests; "this PR does not…" lists; plan/notes files in repo.

## Repository rules

[copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), matching [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions), [code-compaction](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md), [release-notes](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md).
