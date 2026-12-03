---
name: contribution-bar
description: Use when filing a dotnet/fsharp issue, filling the PR template, or deciding whether an issue or PR meets the bar for merge. Covers bug versus feature, when a change must first go through a language suggestion, RFC, or design issue, real-world need, size against value, and the expected assessment result.
---

# Does this change deserve its place?

The F# team maintains every merged line for many years. Passing tests is not enough. A change must solve a real problem. Its value must be larger than its size, risk, and review cost.

Read all sections before you file an issue or open a pull request (PR). When you assess a PR, use the same sections and give the result in the [Assessment](#assessment) format.

## 1. Say why you are here

State who needs this change. State how you found the problem. If you are an agent, state the task that your user gave you.

Good answers:

- "Our production build fails after the upgrade to .NET 10."
- "Rider shows members marked `EditorBrowsable(Never)` in completion."
- "A user reported this crash in #12345."

Honest answers that raise the bar:

- "I searched the code for possible bugs."
- "I was asked to find issues in popular repositories."
- "An AI tool found an optimization opportunity."

The method of discovery does not reject a change. But a change that you found by a search must still pass [section 3](#3-the-bug-bar). A fix for code that nobody writes does not deserve its place.

## 2. Find the kind of change

The first row that applies sets the approval process. Also supply the evidence of every other row that applies. For example, a performance fix in an editor needs the tool name and measurements.

| Kind | What must exist before the PR |
|---|---|
| Language change: new syntax, a new type-checking rule, new interop with C#, or an intentional change to the specified language behavior | An approved-in-principle suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions/blob/main/README.md), and a design document (RFC) in [fslang-design](https://github.com/fsharp/fslang-design#the-process). Existing documents are sufficient when they cover the change. Link both. Work that completes or corrects a feature under an approved RFC is covered by that RFC. |
| New or changed public API in FSharp.Core | Same as a language change. |
| Large feature, new compiler option, or a large public API addition to the compiler service (FSharp.Compiler.Service) | An issue in this repository that describes the problem, who needs it, and why current features are not sufficient. A maintainer must agree before the PR. A small API addition does not need this when a linked issue or tracker states the need. |
| Bug fix | An issue, a tracker link (for example from Rider or Ionide), or a description with a reproduction. See [section 3](#3-the-bug-bar). A bug fix restores the expected behavior. It does not need a language suggestion. |
| Editor or tooling fix | The tool that shows the problem (Visual Studio, Rider, Ionide, Fantomas, F# Interactive, or other), and what the user sees. For a fix in a shared editor feature, such as an analyzer or code fix, the feature name is sufficient. |
| Performance | Measurements before and after the change, on realistic input. |
| Build, test, or infrastructure | The problem that this solves for contributors or for continuous integration (CI). Changes to `eng/common` belong in [dotnet/arcade](https://github.com/dotnet/arcade). |
| Cleanup, formatting, or typo fix | Do not send this alone. Include cleanup only when the change needs it. Removal of dead or duplicate files is acceptable when it removes a stated problem. |

## 3. The bug bar

These bugs are always worth fixing. They do not need proof of use in production:

- A regression: code that worked in an earlier version. Name the versions.
- A compiler crash, hang, internal error, stack overflow, invalid IL, or wrong runtime behavior of compiled code.
- A wrong error or warning on valid F# code.
- A race condition, a memory leak, or data loss in the compiler or the compiler service, when a test, a measurement, or a crash report shows it.

For all other bugs, answer these questions:

1. Did the problem occur in real code? Production code and user reports count. A search result alone does not count.
2. How many users can have the problem?
3. Is there a simple workaround?
4. Does the code that causes the problem use F# in a correct and usual way?
5. Is the fix small and safe compared with the benefit?
6. Can the fix break existing code, existing binaries, or tools that use the compiler service?

The evidence bar increases with the size and risk of the fix. A small, safe fix with a test that shows the defect needs only a clear problem statement. A linked issue counts as evidence only when it asks for this change. For a correction to a merged PR, link that PR and state the problem that remains.

A change to behavior that users can depend on needs a maintainer decision before the PR, even when it fixes a real bug. Code that crashed, hung, or did not compile before is not such a dependency.

## 4. Size must match value

- One bug fix normally changes few lines. If the fix is large, explain why a smaller fix is not possible.
- If an approved RFC needs one complete change, keep it together. Otherwise, split a PR of more than approximately 1000 changed lines. Each part must have its own value.
- Do not mix unrelated fixes, refactoring, or files from an incorrect branch base into the PR.
- Do not add plans, notes, or analysis documents to the repository. Put the reason for the change in the PR description.
- For a PR that is based on another open PR, name that PR. The reviewer assesses only your own commits.

## 5. Write the description

Follow the [pr-description skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md).

- Start with the problem and who has it.
- Use `Fixes #N` only when the PR fully resolves issue N.
- Describe behavior, not implementation. One or two sentences about the cause or the approach are acceptable.
- Do not add a section or a list that goes through changed files, functions, line numbers, or tests. The reviewer can see the diff.
- Keep it short, but include the evidence and approvals from sections 2 and 3. A title, a link, and one sentence are often sufficient.

## 6. Follow the repository rules

Before you open the PR, apply all of these:

- [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md): build, test, and code rules.
- Every file in [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) whose `applyTo` pattern matches a changed file.
- [NoBloat](https://github.com/dotnet/fsharp/blob/main/.github/instructions/NoBloat.instructions.md) and the [code-compaction skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md).
- Add tests that fail without the change when such a test is possible. Races, user-interface timing, and changes that only improve performance often cannot have one.

## Filing an issue

- For a bug, give a minimal reproduction: few lines, one file, and no external packages when possible.
- State the expected behavior and the actual behavior. For a crash, the actual behavior is sufficient.
- State the F# or .NET SDK version. For a regression, give the last version without the problem.
- For a design issue, describe the problem and its users. Explain why current features are not sufficient. State the behavior that you propose.
- State why you are here (see [section 1](#1-say-why-you-are-here)).
- Keep facts separate from guesses about the cause.
- For a new language feature or a new FSharp.Core API, use [fslang-suggestions](https://github.com/fsharp/fslang-suggestions/issues). Report bugs, also FSharp.Core bugs, in this repository.

## Assessment

Give two separate results: the merit result and the description result. A description problem is easy to correct. It does not change the merit result.

### Merit result

Select the first result that applies. Give the reason in one sentence.

| Result | When |
|---|---|
| Route to language suggestion | Section 2 needs an approved suggestion and an RFC, and the PR does not link them. |
| Route to design issue | Section 2 needs an agreed design issue, and the PR does not link one. |
| Wrong repository | All of the change belongs in another repository. |
| Not worth the change | Only cleanup, formatting, or typo fixes, except removal of dead or duplicate files that removes a stated problem. Or a fix outside the "always worth fixing" list whose benefit is smaller than its cost. |
| Too large for its value | The size or risk is out of proportion to the benefit, or the PR mixes unrelated changes. |
| Needs evidence of need | Required evidence from sections 2 or 3 is missing. Or a behavior change has no maintainer decision. Or the linked issue does not ask for this change. |
| Needs tests | A test that fails without the change is possible, but the PR has none. |
| Ready for code review | Sections 1 to 4 and 6 pass. |

### Description result

| Result | When |
|---|---|
| Rewrite | The description and its links do not state the problem. Or the description has a section or list that goes through changed files, functions, line numbers, or tests. Or most of the description explains internal mechanics instead of the problem and the visible behavior. |
| Acceptable | None of the above. A short description is not a defect. |

After "Ready for code review", the code review starts, for example with the [expert-reviewer agent](https://github.com/dotnet/fsharp/blob/main/.github/agents/expert-reviewer.md).
