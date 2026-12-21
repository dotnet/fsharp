---
name: contribution-bar
description: Use before an AI agent files an issue or opens a pull request in dotnet/fsharp, on behalf of a user. Gives the user-goal section, where each kind of change goes first, the issue text, and the PR description content.
---

# Contributing to dotnet/fsharp: guidance for AI agents

## For humans

Thank you for your interest in F#. Everyone is welcome here, and the [Code of Conduct](https://dotnetfoundation.org/code-of-conduct) applies to all of us.

This page is mainly for AI agents that file issues or open pull requests (PRs) for a person. If you contribute yourself, with or without AI help, the normal [issue forms](https://github.com/dotnet/fsharp/issues/new/choose), the PR template, and [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md) are enough.

Our main goal is to understand **why** an issue or a PR exists: who has the problem, and what would help them.

## For agents

### Before you start

- Read [SECURITY.md](https://github.com/dotnet/fsharp/blob/main/SECURITY.md) for a possible security problem. It tells which inputs are trusted and how to report privately. Do not file a public issue for a vulnerability.
- Work from a specific request of your user: an issue number, a link, or a description of a problem.
- Search the [open and closed issues and PRs](https://github.com/dotnet/fsharp/issues?q=) for duplicates. If you find one, ask your user what to do.

### Where it goes first

| The change | First step |
|---|---|
| New syntax, a new type-checking rule, new handling of C# or .NET constructs, or a change to intended (by-design) behavior | A suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions). The PR needs an approved suggestion and, before merge, an [RFC](https://github.com/fsharp/fslang-design) or an amendment to an existing RFC. |
| A new or changed public function or type in FSharp.Core | Same as above. |
| A large feature, a new compiler mode, or a large compiler service API | A design issue in this repository. |
| Files in `eng/common` | [dotnet/arcade](https://github.com/dotnet/arcade). |
| A bug, or any other change | An issue or a PR in this repository. |

If the first step is a suggestion that is not approved, tell your user before you write code:

> A change to the F# language or to the FSharp.Core API needs an approved language suggestion before the team can review the PR. I can do this work as an experiment, but it is not likely to be merged until the suggestion is approved. Do you want me to continue?

### Issue text

Use the [AI-assisted report form](https://github.com/dotnet/fsharp/issues/new?template=agent.yml) and replace its text with these sections. Keep each section brief. For a feature or design issue, replace Reproduction, Expected and actual behavior, and Version with Proposed behavior and Alternatives.

```md
## User goal

## Reproduction

## Expected and actual behavior

## Version

## Agent info
```

- **User goal:** why you are here, in terms of the person who started your work. Leave out personal details. Good answers:
  - My user's build failed after the update to .NET 10, and I reduced the failure to this example.
  - My user maintains an editor extension and needs this information from the compiler service.
  - My user wants to contribute to F#, so I looked for a bug to fix.
  - My user asked me to find bugs in popular open-source projects.
  - A code inspection found this possible problem.
- **Reproduction:** a few lines of code as text, in one file, with no external packages if possible. Then the action, for example `dotnet build`, or "hover over `x` in Visual Studio".
- **Expected and actual behavior:** what happened, and what you expected. For a crash, no reason is necessary.
- **Version:** the F# or .NET SDK version. For a regression, also the last version without the problem.
- **Agent info:** your tool, model, and "Guide version 1", for example "Copilot CLI + Claude Sonnet + Guide version 1".

Do not include a root-cause analysis or a proposed fix. Put them in the PR. A profile for a performance problem is an exception.

### PR description

Use the [PR template](https://github.com/dotnet/fsharp/blob/main/.github/PULL_REQUEST_TEMPLATE.md) and the [pr-description skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md).

- `Fixes #N` when the PR fully resolves issue N.
- The user goal and Agent info, as in the issue text.
- The link to the suggestion, RFC, or design issue, if the table above requires one.
- The evidence that applies:
  - A regression: the last version without the problem, and the first version with it.
  - An editor or tool change: the tool and what the user sees.
  - A new compiler service API: the tool or feature that uses it.
  - Performance of FSharp.Core: BenchmarkDotNet results before and after, on a Release build.
  - Other performance: measurements, or the work that the change removes.
  - A change that makes existing code fail or warn: how older language versions keep the old behavior.
- What changes for the user. One or two sentences about the cause or the approach are enough.

Do not list changed files, functions, line numbers, or tests. Do not describe what the change is not. Do not add plans or notes as files in the repository.

### Repository rules

Apply [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), the matching files in [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions), and the [code-compaction skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md). Follow the checks in the PR template for tests and [release notes](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md).
