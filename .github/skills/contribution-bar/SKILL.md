---
name: contribution-bar
description: Use before an AI agent files an issue or opens a pull request in dotnet/fsharp, on behalf of a user. Gives the user-goal section, where each kind of change goes first, compatibility rules, the issue text, and the PR description content.
---

# dotnet/fsharp: guide for AI agents

For AI agents that file issues or open PRs for a person. Direct contributors: [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md). Everyone is welcome; the [Code of Conduct](https://dotnetfoundation.org/code-of-conduct) applies.

F# serves tens of thousands of developers. Maintainers need to know **why** a change exists: who has the problem, and what helps them.

## Before you start

- Possible security problem → [SECURITY.md](https://github.com/dotnet/fsharp/blob/main/SECURITY.md). No public issue for a vulnerability.
- Work from a specific user request: issue, link, or problem.
- Search [issues and PRs](https://github.com/dotnet/fsharp/issues?q=), open and closed. Duplicate → ask your user.

## Where it goes first

| Change | First step |
|---|---|
| syntax, lexing, parsing, indentation; type inference, name or overload resolution, constraints; change to by-design behavior or lifting a language restriction; special handling of C# or .NET constructs; the specification; public FSharp.Core function or type | approved suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions); [RFC](https://github.com/fsharp/fslang-design) before merge |
| large feature, new compiler mode, large compiler service API | design issue here |
| `eng/common/` | [dotnet/arcade](https://github.com/dotnet/arcade) |
| optional style check, not from an approved RFC | an F# analyzer, not a compiler warning |
| bug (crash, regression, wrong runtime behavior, differs from spec or docs), other change | issue or PR here |
| not sure if bug or by design | issue here |

No approved suggestion → tell your user before writing code:

> A change to the F# language or FSharp.Core API needs an approved language suggestion before the team can review the PR. I can do it as an experiment, but it is unlikely to be merged until the suggestion is approved. Continue?

## Compatibility

- Language change, or new warning on code that compiles today → `LanguageFeature` check or opt-in warning.
- New error on code that compiles today, warning made an error, or changed behavior (inference, output, codegen, defaults) → maintainer decision in an issue first.
- Changed public compiler service signature → prefer a new overload.
- Same rule for analogous constructs (records, unions, classes; `List`, `Array`, `Seq`); works in `fsc`, F# Interactive, and every editor.
- Fix the general case, not one code shape.
- Target `main`. One purpose per PR. Add a test that shows the change.

## Issue text

Use the [AI-assisted report form](https://github.com/dotnet/fsharp/issues/new?template=agent.yml). Replace its text with:

```md
## User goal
## Reproduction
## Expected and actual behavior
## Version
## Agent info
```

Feature or design issue: replace Reproduction, Expected and actual behavior, Version with `## Proposed behavior` and `## Alternatives`.

- User goal: why you are here, in terms of the person who started your work. No personal details. Examples:
  - My user's build failed after updating to .NET 10; I reduced it to this example.
  - My user maintains an editor extension and needs this from the compiler service.
  - My user wants to contribute to F#, so I looked for a bug to fix.
  - My user asked me to find bugs in popular open-source projects.
  - A code inspection found this possible problem.
- Reproduction: few lines, one file, no packages if possible; plus the action (`dotnet build`, "hover over `x` in Visual Studio").
- Expected and actual behavior: a crash needs no reason.
- Version: F# or .NET SDK; regression → also the last good version.
- Agent info: tool, model, `Guide version 1`. Example: `Copilot CLI + Claude Sonnet + Guide version 1`.

No root-cause analysis or proposed fix; those go in the PR. A performance profile is fine.

## PR description

[PR template](https://github.com/dotnet/fsharp/blob/main/.github/PULL_REQUEST_TEMPLATE.md), [pr-description skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md). Include:

- `Fixes #N` if it fully resolves issue N
- User goal and Agent info, as in the issue text
- suggestion, RFC, or design issue link, if required above
- what changes for the user; one or two sentences on cause or approach
- evidence:

| Change | Evidence |
|---|---|
| regression | last good and first bad version |
| editor or tool | tool, and what the user sees |
| new compiler service API | the tool or feature that uses it |
| FSharp.Core performance | Release BenchmarkDotNet before and after |
| optimizer performance | IL baselines before and after |
| other performance | measurements, or the removed work |
| refactoring | reason; why removed code is safe |

Do not include: changed files, functions, lines, or tests; "this PR does not…" lists; plan or notes files in the repository.

## Repository rules

[copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), matching [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions), [code-compaction](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md), [release-notes](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md).
