---
name: contribution-bar
description: Use when filing a dotnet/fsharp issue, filling the PR template, or deciding whether an issue or PR meets the bar for merge. Gives the decision tree for bug versus language change, when a language suggestion, RFC, RFC amendment, language version check, or design issue must come first, the evidence each kind of change needs, size against value, and the assessment result.
---

# Does this change deserve its place?

The F# team maintains every merged line for many years. Passing tests is not enough. A change must solve a real problem, and its value must be larger than its size, risk, and review cost.

Use the decision tree to find the approval route. Every route that does not stop goes through step 6 (evidence) and the [checks for every PR](#checks-for-every-pr). The `#N` references are past maintainer decisions in this repository.

## Decision tree for a PR

```mermaid
flowchart TD
    A[Start] --> B{1. Does the change belong in this repository?}
    B -- No --> X1[Stop: send it to the owner]
    B -- Yes --> C{2. Does it restore intended behavior?}
    C -- Yes, a bug fix --> G{3. Always-fix bug?}
    G -- Yes --> BR
    G -- No --> H{3. Is the benefit larger than the size and risk?}
    H -- No --> X3[Stop: not worth the change]
    H -- Yes --> BR{3. Can the fix break existing code or behavior?}
    BR -- Yes --> BR2[3. Language version check, opt-in warning, or maintainer decision]
    BR2 --> E
    BR -- No --> E
    C -- No --> D{4. Does it change the language or the FSharp.Core API?}
    D -- Yes --> L{4. Approved-in-principle suggestion?}
    L -- No --> X2[Stop: open a suggestion in fslang-suggestions]
    L -- Yes --> R[4. RFC or RFC amendment before merge; language version check for a language change]
    R --> E
    D -- No --> F{5. Large feature or large compiler service API?}
    F -- Yes --> Q{5. Design issue or maintainer agreement?}
    Q -- No --> X4[Stop: open a design issue first]
    Q -- Yes --> E
    F -- No --> E[6. Evidence for each kind of change]
    E --> K[Checks for every PR]
```

## Steps of the tree

### 1. Does the change belong in this repository?

| The change touches | Owner |
|---|---|
| Shared .NET build scripts in `eng/common` | [dotnet/arcade](https://github.com/dotnet/arcade). An automated process updates these files (#18884, #16298). |
| The bundled sources of the fslex and fsyacc tools | Not changed in this repository (#17748). |
| MSBuild resolution or a third-party library | The repository of that component, even when only F# shows the problem (#11928). |
| Helper functions for a special purpose | Usually a community library. To propose a function for FSharp.Core, use fslang-suggestions (#11876, #17277). |
| An optional style check | An F# analyzer, not a new compiler warning (#15816, #15759). |

### 2. Does it restore intended behavior?

A bug fix makes the compiler, FSharp.Core (the F# core library), or the tools do what the language specification, an RFC, the documentation, or an earlier release says. Go to step 3.

The change is not a bug fix when the current behavior is by design: the specification or an RFC defines it, or a maintainer decided it before (#15390, #18160, #17734). For every change that is not a bug fix, for example a feature, a performance improvement, a refactoring, or a build change, go to step 4.

### 3. The bug bar

These bugs are always worth fixing. They do not need proof of use in production:

- A regression: code that worked in an earlier released version. Name the versions (#12860). A bug in a preview feature is not a regression (#12011).
- A compiler crash, hang, internal error, stack overflow, invalid .NET intermediate language, or wrong runtime behavior of compiled code.
- A wrong error or warning on valid F# code.
- A crash, hang, race condition, or memory leak in the compiler service or the editor tools.

For all other bugs, weigh the benefit against the size and risk of the fix:

- Who can hit the problem, and how often?
- Is there a simple workaround?
- Does the triggering code use F# in a reasonable way?
- Is the fix small and safe?

A small, safe fix with a clear reproduction is usually sufficient. Improvements to error recovery, to the location of errors and warnings, to completion, and to tooltips are normal work in this repository. Maintainers reject a complex fix for a problem that nobody reported (#20852, #18483).

A fix can be correct and still break users who depend on the old behavior (#17809, #18049):

- The fix makes code that compiles today fail, or adds a warning to it. Make the new behavior active only for a new language version (a language version check), or make the warning opt-in (#16790, #15816, #17161). Prefer a warning to an error (#18314).
- The fix changes long-standing behavior of FSharp.Core or of compiled code that users can depend on: the printed format, the runtime type of a value, or which exception a public function throws. A maintainer must agree, and the change can wait for a major version (#19322, #12199, #13036).

Fixing a crash, a hang, or a race condition is not a breaking change. Fixing a result that differs from the documentation only on some platforms or cultures is not a breaking change either.

### 4. Language change or FSharp.Core API

These changes need the language design process:

- New syntax, or a change to lexing, parsing, or indentation rules (#11919, #18303, #15432).
- A new rule for type inference, overload resolution, or generic constraints (#16698, #12751, #17100).
- A change to by-design behavior of the language or FSharp.Core (step 2).
- New special handling of C# or .NET constructs (#16112).
- An addition to the language specification, for example new allowed attribute targets (#8547).
- A new or changed public function or type in FSharp.Core that users call (#12353, #9607). A type that only the compiler uses is not part of this.

What must exist:

1. Before the PR: an approved-in-principle suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions/blob/main/README.md) (#16199). Search first; if a suggestion already covers the change, link it. Work that an approved suggestion clearly includes is also approved (#18813).
2. Before the merge: an approved RFC (a language design document) in [fslang-design](https://github.com/fsharp/fslang-design#the-process) (#17387). The RFC and the PR can progress at the same time (#14755). A small addition to an existing feature can amend the existing RFC (#17436, #16112, #16698).
3. For a language change: a language version check. Until the feature ships, only `--langversion:preview` activates the new behavior, and older language versions keep the old behavior (#11368, #14370, #19974).

For FSharp.Core:

- A new function needs a strong reason, not only notational convenience (#12006, #17277).
- Do not remove or deprecate an API unless it is broken and cannot be fixed (#14504).
- FSharp.Core must stay usable by older compilers (#15343).

### 5. Large feature or large compiler service API

A large feature, a new compiler mode, a new protocol, or a large addition to the public compiler service API needs agreement before the PR. Open a design issue in this repository: describe the users, the problem, and the proposed behavior (#14300, #12895). A maintainer request in the PR or in a linked issue also counts as agreement. For a change that also goes through step 4, the RFC is the design document. A compiler option that does not change the language needs no RFC (#11203).

### 6. Evidence for each kind of change

Supply the evidence for every row that applies.

| Kind | Evidence |
|---|---|
| Editor or tool change | What the user sees, and in which tool or feature (for example Visual Studio, Rider, Ionide, Fantomas, completion, or tooltips). For visual changes, screenshots help (#14995). |
| Compiler service (FSharp.Compiler.Service) API | The use, when it is not obvious. Data that editors read, such as the syntax tree, symbols, ranges, and signatures, needs no more reason. Do not add public API only for internal or test use (#19804, #15093), or when an existing API or analyzer already does the same (#15668). |
| Performance of FSharp.Core functions | BenchmarkDotNet results before and after, on a Release build (#19292, #14775, #15457). No measured case becomes slower. Do not add a one-time benchmark to the repository (#16490). |
| Performance of generated code (optimizer) | The generated code before and after the change, for example in IL baseline test files, that shows the work the compiler no longer generates. A special case for one function needs benchmarks (#18128). |
| Performance of the compiler or the tools | Measurements, or a clear statement of the work that the change removes, for example repeated reads, extra allocations, or a quadratic loop. |
| Build, test, or infrastructure | The problem that it solves, for example a CI failure or slow tests. Updates of toolchain versions are routine. |
| Refactoring or cleanup | The reason: it prepares a fix or feature, removes duplication, makes the code simpler, or a maintainer asked for it. Do not mix unrelated whitespace changes into a PR (#11919). Do not send mass style changes without agreement (#13915). When you remove code, show why it was added and why it is safe to remove (#18610). |

## Checks for every PR

- **Target branch.** A PR to a release or servicing branch must fix a security problem, a serious crash, a regression, or a defect that stops a shipped feature from working as designed, with the smallest possible change (#17820, #18355, #20655). Features and fixes for preview features go to `main` (#17025, #17501).
- **Scope.** One purpose per PR. Changes that serve that purpose can stay together, including tests and refactoring in the same area. Put unrelated fixes and unrelated features in separate PRs (#19278, #16066). A separate PR for a refactoring is welcome (#17896). An RFC implementation does not include unrelated fixes (#15181).
- **Size.** The size must match the value. Count the product code that a reviewer must read. Generated test baseline files and test data do not count. If a large change has parts that each have value alone, consider a split (#10768, #17662).
- **Tests.** A change in how the compiler treats user code, or in what FSharp.Core returns, needs a test that shows it. A change that allows more code needs tests that show the new code (#11170). Race conditions, user-interface timing, performance-only changes, and output of developer switches such as `--times` often cannot have such a test.
- **Release notes.** If the PR changes a shipped component, add an entry for that component (#19069). Record a change that can break existing code or behavior in the Breaking Changes section (#17328, #18049). See the [release-notes skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md).
- **Repository rules.** Apply [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), the matching files in [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) (including [NoBloat](https://github.com/dotnet/fsharp/blob/main/.github/instructions/NoBloat.instructions.md)), and the [code-compaction skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md).
- **Description.** Use the [pr-description skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md). State the problem, who has it, and how you found it. If you are an agent, state the task that your user gave you. Describe what changes for the user. Do not list the code edits (#20534). Use `Fixes #N` only when the PR fully resolves issue N.

## Filing an issue

```mermaid
flowchart TD
    A[Start] --> C{Is the cause MSBuild, the dotnet/arcade build scripts, or a third-party library?}
    C -- Yes --> X2[Report it to that project]
    C -- No --> B{Do you propose to change the F# language or the FSharp.Core API?}
    B -- Yes --> X1[Find or open a suggestion in fslang-suggestions]
    B -- No --> D{Large feature or large compiler service API?}
    D -- Yes --> X3[Open a design issue here]
    D -- No --> E[File an issue here]
```

- A language or FSharp.Core change includes new syntax, a new FSharp.Core function, new support for a C# or .NET feature, an optimization that changes what compiled code means, and accepting code that the compiler rejects with a deliberate error. See step 4.
- If you are not sure whether the behavior is by design, file the bug here. Maintainers will tell you.
- For a bug, give a reproduction as text in the issue: few lines, one file, no external packages when possible. An issue without code or steps to reproduce gets the result "Needs reproduction". Maintainers can close an issue with a large reproduction until it is smaller (#12487).
- State the expected and the actual behavior. For a crash, the actual behavior is sufficient.
- State the F# or .NET SDK version. For a regression, give the last version without the problem.
- State who has the problem and how you found it. If you are an agent, state the task that your user gave you.
- Keep facts separate from guesses about the cause.

## Assessment

Give three parts: the merit result, the description result, and notes for code review. Look for links in the title, the description, the linked issues, and the release notes.

### Merit result

Select the first result that applies. Give the reason in one sentence, with the step of the tree.

| Result | When |
|---|---|
| Wrong repository | All of the change belongs to another owner (step 1). |
| Route to language suggestion | Step 4 applies, and the PR links no approved suggestion that covers the change. |
| Needs RFC or RFC amendment | Step 4 applies and the PR links a suggestion, but no RFC or amendment, draft or approved, covers the change. |
| Route to design issue | Step 5 applies, and the PR shows no design issue and no maintainer agreement. |
| Not worth the change | The change itself does not justify its risk or cost (step 3 or step 6). For example, whitespace churn, or a complex fix for a problem that nobody reported. |
| Needs language version check | A language change (step 4), or a fix that gives a new error on existing code (step 3), is not behind a language version check. Or a fix that gives a new warning on existing code is neither behind a language version check nor opt-in. |
| Too large for its value | The change is worth doing, but the PR mixes unrelated changes, or it is much larger than the benefit needs. |
| Needs evidence of need | Required evidence from step 6 is missing. Or a change to long-standing behavior (step 3) has no maintainer decision. |
| Needs tests | A change in how the compiler treats user code, or in what FSharp.Core returns, has no test, and none of the exceptions in the Tests check applies. |
| Needs retargeting | The PR targets a release or servicing branch, but it does not meet the Target branch check. |
| Ready for code review | None of the above. |

Do not select a result because of a fact that you cannot verify, such as the approval status of a linked suggestion. Report it in the notes for code review.

### Description result

| Result | When |
|---|---|
| Rewrite | The description and its links do not state the problem. Or the description goes through the changed files, functions, or line numbers. Or most of it explains internal mechanics instead of the problem and the visible behavior. |
| Acceptable | None of the above. A short description is not a defect. Short test results are not a defect. |

### Notes for code review

List items for the code reviewer: an RFC that is still a draft, a trade-off between two costs, missing release notes, a break that the release notes do not record, a breaking change to a public compiler service signature, which needs an overload or a maintainer decision before merge (#19155), tests that do not show the change, and facts that you could not verify. These items do not change the merit result. The code review starts after "Ready for code review", for example with the [expert-reviewer agent](https://github.com/dotnet/fsharp/blob/main/.github/agents/expert-reviewer.md).
