---
name: contribution-bar
description: Use when filing a dotnet/fsharp issue, writing a PR description, or assessing whether an issue or PR is ready for review. Gives the user-goal statement, the decision tree for bug versus language change, when a language suggestion, RFC, RFC amendment, language version check, or design discussion comes first, the evidence each kind of change needs, and the assessment result.
---

# Contributing to dotnet/fsharp: guidance for AI agents

## For humans

Thank you for your interest in F#. Everyone is welcome here, and the [Code of Conduct](https://dotnetfoundation.org/code-of-conduct) applies to all of us.

This page is written mainly for AI coding agents that file issues or open pull requests (PRs) for a person. If you contribute yourself, with or without AI help, the normal [issue forms](https://github.com/dotnet/fsharp/issues/new/choose), the PR template, and [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md) are enough. You are welcome to read this page to see how maintainers look at a change.

Our main goal is to understand **why** an issue or a PR exists: who has the problem, and what would help them. Small changes, including typo fixes, are welcome. Because the F# team maintains every merged line for many years, each change needs a clear purpose, and its benefit must justify the time to review it and the risk to existing code.

Please report security problems privately, as [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md#reporting-security-issues-and-bugs) describes, not in a public issue.

## For agents

Follow this page when you file an issue or write a PR description in this repository.

### Before you start

- Do not file a public issue for a security problem. Tell your user to report it privately, as [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md#reporting-security-issues-and-bugs) describes.
- Work from a specific request of your user: an issue number, a link, or a description of a problem. If you plan to open many issues or PRs, first discuss it with the maintainers in one issue.
- Search the [open and closed issues](https://github.com/dotnet/fsharp/issues?q=is%3Aissue) and PRs for duplicates. If you find one, tell your user and ask what to do.
- Read the relevant [F# documentation](https://learn.microsoft.com/dotnet/fsharp/) and the [language specification](https://fsharp.org/specs/language-spec/).
- If the change needs a language suggestion that is not approved (see step 4), tell your user before you write code:

  > A change to the F# language or to the FSharp.Core API needs an approved language suggestion before the team can review the PR. I can do this work as an experiment, but it is not likely to be merged until the suggestion is approved. Do you want me to continue?

### The user goal

In each issue or PR that you prepare, state what your user asked you to do and why. Leave out personal details.

Examples:

- My user's build failed after the update to .NET 10, and I reduced the failure to this example.
- My user maintains an editor extension and needs this information from the compiler service.
- My user asked me to fix issue #N.
- My user asked me to look for bugs in the compiler, and I found this one by reading the code.
- My user asked me to find a performance improvement, and I measured this one.

These are all valid goals. The goal helps maintainers understand the context and decide what evidence the change needs (steps 3 and 6).

## Decision tree for a PR

```mermaid
flowchart TD
    A[Start] --> B{1. Does the change belong in this repository?}
    B -- No --> X1[Send it to the owner]
    B -- Yes --> C{2. Does it restore intended behavior?}
    C -- Yes, a bug fix --> G{3. Always-fix bug?}
    G -- Yes --> BR
    G -- No --> H{3. Is the benefit larger than the size and risk?}
    H -- No --> X3[Discuss the need in an issue first]
    H -- Yes --> BR{3. Can the fix break existing code or behavior?}
    BR -- Yes --> BR2[3. Language version check, opt-in warning, or maintainer decision]
    BR2 --> E
    BR -- No --> E
    C -- No --> D{4. Does it change the language or the FSharp.Core API?}
    D -- Yes --> L{4. Approved-in-principle suggestion?}
    L -- No --> X2[Find or open a suggestion in fslang-suggestions]
    L -- Yes --> R[4. RFC or RFC amendment before merge; language version check for a language change]
    R --> E
    D -- No --> F{5. Large feature or large compiler service API?}
    F -- Yes --> Q{5. Design discussion with maintainer agreement?}
    Q -- No --> X4[Open a design issue first]
    Q -- Yes --> E
    F -- No --> E[6. Evidence for each kind of change]
    E --> K[Checks for every PR]
```

### 1. Does the change belong in this repository?

| The change touches | Owner |
|---|---|
| Shared .NET build scripts in `eng/common` | [dotnet/arcade](https://github.com/dotnet/arcade). An automated process updates these files. |
| The bundled sources of the fslex and fsyacc tools | Not changed in this repository. |
| MSBuild resolution or a third-party library | The repository of that component, even when only F# shows the problem. |
| Helper functions for a special purpose | Usually a community library. To propose a function for FSharp.Core, use [fslang-suggestions](https://github.com/fsharp/fslang-suggestions). |
| An optional style check | An F# analyzer, not a new compiler warning. |

### 2. Does it restore intended behavior?

A bug fix makes the compiler, FSharp.Core (the F# core library), or the tools do what the language specification, an RFC, the documentation, or an earlier release says. Go to step 3.

The change is not a bug fix when the current behavior is intended (by design): the specification or an RFC defines it, or a maintainer decided it before. For every change that is not a bug fix, for example a feature, a performance improvement, a refactoring, or a build change, go to step 4.

### 3. The bug bar

These bugs are always worth fixing. They do not need proof of use in production:

- A regression: code that worked in an earlier released version. Name the versions. A bug in a preview feature is not a regression.
- A compiler crash, hang, internal error, stack overflow, invalid .NET intermediate language, or wrong runtime behavior of compiled code.
- A wrong error or warning on valid F# code.
- A crash, hang, race condition, or memory leak in the compiler service or the editor tools.

For other bugs, compare the benefit with the size and risk of the fix:

- Who encounters the problem, and how often?
- Is there a simple workaround?
- In what practical scenario does the problem occur?
- Is the fix small and safe?

A small, safe fix with a clear reproduction is usually sufficient. Improvements to error recovery, to the location of errors and warnings, to completion, and to tooltips are normal work in this repository. If a fix is complex and no affected users are known, discuss the need in an issue first.

A fix can be correct and still break users who depend on the old behavior:

- The fix makes code that compiles today fail, or adds a warning to it. Make the new behavior active only for a new language version (a language version check), or make the warning opt-in. Prefer a warning to an error.
- The fix changes long-standing behavior of FSharp.Core or of compiled code that users can depend on: the printed format, the runtime type of a value, or which exception a public function throws. A maintainer must agree, and the change can wait for a major version.

Fixing a crash, a hang, or a race condition is not a breaking change. Fixing a result that differs from the documentation only on some platforms or cultures is not a breaking change either.

### 4. Language change or FSharp.Core API

These changes need the [language design process](https://github.com/fsharp/fslang-design#the-process):

- New syntax, or a change to lexing, parsing, or indentation rules.
- A new rule for type inference, overload resolution, or generic constraints.
- A change to by-design behavior of the language or FSharp.Core.
- New special handling of C# or .NET constructs.
- An addition to the language specification, for example new allowed attribute targets.
- A new or changed public function or type in FSharp.Core that users call. A type that only the compiler uses is not part of this.

What must exist:

1. Before the PR: an approved-in-principle suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions/blob/main/README.md). Search first; if a suggestion already covers the change, link it. Work that an approved suggestion clearly includes is also approved.
2. Before the merge: an approved RFC (a language design document) in [fslang-design](https://github.com/fsharp/fslang-design). The RFC and the PR can progress at the same time. A small addition to an existing feature can amend the existing RFC.
3. For a language change: a language version check. Until the feature ships, only `--langversion:preview` activates the new behavior, and older language versions keep the old behavior.

For FSharp.Core:

- A new function needs a strong reason, not only shorter code.
- Do not remove or deprecate an API unless it is broken and cannot be fixed.
- FSharp.Core must stay usable by older compilers.

### 5. Large feature or large compiler service API

A large feature, a new compiler mode, a new protocol, or a large addition to the public compiler service API needs agreement before the PR. Open a design issue in this repository. Describe the users, the problem, the proposed behavior, and the implementation approach, including editor integration. A maintainer request in the PR or in a linked issue also counts as agreement. For a change that also goes through step 4, the RFC is the design document. A compiler option that does not change the language needs no RFC.

### 6. Evidence for each kind of change

Supply the evidence for every row that applies.

| Kind | Evidence |
|---|---|
| Editor or tool change | What the user sees, and in which tool or feature (for example Visual Studio, Rider, Ionide, Fantomas, completion, or tooltips). For visual changes, screenshots help. |
| Compiler service (FSharp.Compiler.Service) API | The use, when it is not obvious. Data that editors read, such as the syntax tree, symbols, ranges, and signatures, needs no more reason. Do not add public API only for internal or test use, or when an existing API or analyzer already does the same. |
| Performance of FSharp.Core functions | BenchmarkDotNet results before and after, on a Release build. No measured case becomes slower. Do not add a one-time benchmark to the repository. |
| Performance of generated code (optimizer) | The generated code before and after the change, for example in intermediate language (IL) baseline test files, that shows the work the compiler no longer generates. A special case for one function needs benchmarks. |
| Performance of the compiler or the tools | Measurements, or a clear statement of the work that the change removes, for example repeated reads, extra allocations, or a quadratic loop. |
| Build, test, or infrastructure | The problem that it solves, for example a CI failure or slow tests. Updates of toolchain versions are routine. |
| Refactoring or cleanup | The reason: it prepares a fix or feature, removes duplication, makes the code simpler, or a maintainer asked for it. Typo fixes in messages and documentation are welcome. Do not mix unrelated whitespace changes into a PR, and discuss large style changes first. When you remove code, explain why it is safe to remove. |

## Checks for every PR

- **Target branch.** A PR to a release or servicing branch must fix a security problem, a serious crash, a regression, or a defect that stops a shipped feature from working as designed, with the smallest possible change. Features and fixes for preview features go to `main`.
- **Scope.** One purpose per PR. Changes that serve that purpose can stay together, including tests and refactoring in the same area. Put unrelated fixes and unrelated features in separate PRs. A separate PR for a refactoring is welcome.
- **Size.** The size must match the value. Count the product code that a reviewer must read. Generated test baseline files and test data do not count. If a large change has parts that each have value alone, consider a split.
- **Tests.** A change in how the compiler treats user code, or in what FSharp.Core returns, needs a test that shows it. A change that accepts code that the compiler rejected before needs tests that compile that code. Race conditions, user-interface timing, performance-only changes, and output of developer switches such as `--times` often cannot have such a test.
- **Release notes.** If the PR changes a shipped component, add an entry for that component (see the [release-notes skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md)). Record a change that can break existing code or behavior in the Breaking Changes section.
- **Repository rules.** Apply [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), the matching files in [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) (including [NoBloat](https://github.com/dotnet/fsharp/blob/main/.github/instructions/NoBloat.instructions.md)), and the [code-compaction skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md).

## Issue template for agents

For a security problem, follow the private reporting instructions in [CONTRIBUTING.md](https://github.com/dotnet/fsharp/blob/main/CONTRIBUTING.md#reporting-security-issues-and-bugs). For other issues, use the [AI-assisted report form](https://github.com/dotnet/fsharp/issues/new?template=agent.yml) and fill in this text.

```mermaid
flowchart TD
    A[Start] --> C{Do you already know that the problem belongs to MSBuild, dotnet/arcade, or a third-party library?}
    C -- Yes --> X2[Report it to that project]
    C -- No or not sure --> B{Do you propose to change the F# language or the FSharp.Core API?}
    B -- Yes --> X1[Find or open a suggestion in fslang-suggestions]
    B -- No --> D{Large feature or large compiler service API?}
    D -- Yes --> X3[Open a design issue here]
    D -- No --> E[File an issue here]
```

If you are not sure whether the behavior is by design, file the issue here. Maintainers will tell you.

```md
## User goal

<!-- Why you are here. See "The user goal". -->

## Reproduction

<!-- Minimal code as text: few lines, one file, no external packages when possible. Then the action: for example `dotnet build`, or "hover over `x` in Visual Studio". -->

## Expected and actual behavior

**Actual:** <!-- what happened -->

**Expected:** <!-- what should happen, and why. For a crash, no reason is necessary. -->

## Version

<!-- F# or .NET SDK version. For a regression, also the last version without the problem. Add the OS or the editor if it matters. -->

## Agent info

<!-- Your tool and model, for example "Copilot CLI + Claude Sonnet". -->
```

For a design issue, replace the reproduction with: the users, the problem, why current features are not sufficient, and the proposed behavior.

## PR description for agents

Use the [PR template](https://github.com/dotnet/fsharp/blob/main/.github/PULL_REQUEST_TEMPLATE.md) and the [pr-description skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md).

- Start with `Fixes #N` when the PR fully resolves issue N.
- State the problem, who has it, and the user goal.
- State the route from the decision tree and its evidence: the linked suggestion, RFC, or design issue, the measurements, or the tool that shows the problem.
- Describe what changes for the user. One or two sentences about the cause or the approach are enough.
- For a large fix, say why a smaller fix is not possible.

## What not to include

- In a bug report: a root-cause analysis or a proposed fix. Keep the issue on the problem and the reproduction, and put analysis and fixes in the PR. A profile for a performance problem and the design information of step 5 are exceptions.
- In a PR description: a list of changed files, functions, line numbers, or tests. Reviewers see the diff.
- Statements about what the change is not. State what it is.
- Plans, notes, or analysis documents as files in the repository.

Keep it short. Include the details that a reviewer needs to understand the problem and the change.

## For maintainers

Maintainers and their review agents use [assessment.md](https://github.com/dotnet/fsharp/blob/main/.github/skills/contribution-bar/assessment.md) to decide whether a PR is ready for code review.
