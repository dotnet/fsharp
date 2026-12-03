---
name: pr-assessment
description: "Assess whether a dotnet/fsharp issue or PR deserves review before code review: bug versus language change, suggestion/RFC/design routing, the bug bar, required evidence, scope, and description. Read-only; reports a merit result, a description result, and notes. Invoke before expert-reviewer."
---

# PR assessment

Read-only. Do not post to GitHub, edit code, or run builds. Read the PR or issue, its linked issues, and its release notes. Then apply the rules below and report the three results. After "Ready for code review", hand over to [expert-reviewer](expert-reviewer.md).

## Decision tree

```mermaid
flowchart TD
    B{1. Belongs here?} -- No --> X1[Send to owner]
    B -- Yes --> C{2. Bug fix?}
    C -- Yes --> G{3. Always-fix?}
    G -- Yes --> BR
    G -- No --> H{3. Benefit over risk and size?}
    H -- No --> X3[Discuss in an issue]
    H -- Yes --> BR{3. Breaking?}
    BR -- Yes --> BR2[Version check, opt-in warning, or maintainer decision]
    BR2 --> E
    BR -- No --> E
    C -- No --> D{4. Language or FSharp.Core API?}
    D -- Yes --> L{4. Approved suggestion?}
    L -- No --> X2[Find or open a suggestion]
    L -- Yes --> R[RFC before merge; version check if language]
    R --> E
    D -- No --> F{5. Large feature or service API?}
    F -- Yes --> Q{5. Design agreement?}
    Q -- No --> X4[Open a design issue]
    Q -- Yes --> E
    F -- No --> E[6. Evidence]
    E --> K[Checks for every PR]
```

### 1. Belongs here?

- `eng/common`: [dotnet/arcade](https://github.com/dotnet/arcade), by automatic update.
- Bundled fslex/fsyacc sources: not changed here.
- MSBuild resolution or a third-party library: that component, even if only F# shows the problem.
- Special-purpose helpers: a community library, or for FSharp.Core [fslang-suggestions](https://github.com/fsharp/fslang-suggestions).
- An optional style check: an F# analyzer, not a compiler warning.

### 2. Bug fix?

Yes if the compiler, FSharp.Core, or tools then match the specification, an RFC, the documentation, or an earlier release. No if by design: the specification or an RFC defines it, or a maintainer decided it. Every change that is not a bug fix (feature, performance, refactoring, build) goes to step 4.

### 3. Bug bar

Always fix, without proof of use:

- A regression from an earlier released version. Name the versions. A preview-feature bug is not a regression.
- A compiler crash, hang, internal error, stack overflow, invalid IL, or wrong runtime behavior of compiled code.
- A wrong error or warning on valid code.
- A crash, hang, race condition, or memory leak in the compiler service or editor tools.

Other bugs: Who hits it, how often? Simple workaround? Practical scenario? Small, safe fix? A small, safe fix with a clear reproduction is usually enough. Better error recovery, diagnostic locations, completion, and tooltips are normal work.

Breaking changes:

- New error or warning on code that compiles today: language version check, or opt-in warning. Prefer a warning.
- Changed long-standing behavior of FSharp.Core or compiled code (printed format, runtime type, exception a public function throws): needs maintainer agreement; can wait for a major version.
- Not breaking: fixing a crash, hang, race condition, or a result that differs from the documentation only on some platforms or cultures.

### 4. Language change or FSharp.Core API

These need the [language design process](https://github.com/fsharp/fslang-design#the-process): new syntax or changed lexing, parsing, or indentation rules; new type inference, overload resolution, or generic constraint rules; changed by-design behavior of the language or FSharp.Core; new special handling of C# or .NET constructs; specification additions, such as new allowed attribute targets; a new or changed public FSharp.Core function or type that users call (not compiler-only types).

1. Before the PR: an approved-in-principle suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions/blob/main/README.md). Link an existing one; it also covers work it clearly includes.
2. Before merge: an approved RFC in [fslang-design](https://github.com/fsharp/fslang-design). Both can progress together. A small addition can amend an existing RFC.
3. Language change: a language version check. Until it ships, only `--langversion:preview` activates it, and older language versions keep the old behavior.

FSharp.Core: a new function needs a strong reason, not only shorter code. Remove or deprecate only broken APIs that cannot be fixed. FSharp.Core must stay usable by older compilers.

### 5. Large feature or service API

A large feature, a new compiler mode, a new protocol, or a large addition to the public compiler service API needs agreement before the PR: a design issue here (users, problem, behavior, approach, editor integration), or a maintainer request in the PR or a linked issue. A small API addition does not need this. Under step 4, the RFC is the design. A compiler option that does not change the language needs no RFC.

### 6. Evidence

Supply each that applies:

- **Editor or tool:** what the user sees, and where.
- **Compiler service API:** the use, if not obvious. Editor data (syntax tree, symbols, ranges, signatures) needs no reason. No public API only for internal or test use, or duplicating an existing API or analyzer.
- **FSharp.Core performance:** Release-build BenchmarkDotNet before and after; no measured case slower. Do not commit one-time benchmarks.
- **Optimizer performance:** IL baselines before and after, showing removed work. A special case for one function needs benchmarks.
- **Compiler or tool performance:** measurements, or the removed work (repeated reads, allocations, quadratic loops).
- **Build, test, infrastructure:** the problem solved. Toolchain updates are routine.
- **Refactoring or cleanup:** the reason (prepares a fix or feature, removes duplication, simplifies, or a maintainer asked). Typo fixes are welcome. No unrelated whitespace changes. Discuss large style changes first. Explain why removed code is safe.

## Checks for every PR

- **Target branch.** Release and servicing branches take only a minimal fix for a security problem, serious crash, regression, or defect that stops a shipped feature working as designed. Features and preview-feature fixes go to `main`.
- **Scope.** One purpose. Tests and same-area refactoring that serve it can stay. Unrelated fixes and features need separate PRs. Separate refactoring PRs are welcome.
- **Size.** Size must match value. Count product code a reviewer reads, not generated baselines or test data. Split if parts have value alone.
- **Tests.** A change in how the compiler treats user code, or in what FSharp.Core returns, needs a test that shows it. Newly accepted code needs tests that compile it. Exceptions: race conditions, UI timing, performance-only changes, developer-switch output such as `--times`.
- **Release notes.** An entry for each changed shipped component ([release-notes skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md)). Breaking changes go in Breaking Changes.
- **Repository rules.** Apply [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), matching [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) files including NoBloat, and the [code-compaction skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md).

## Assessment

Find links in the title, description, linked issues, and release notes. The user goal sets the step 3 evidence.

### Merit result

Select the first that applies. Give the step and a one-sentence reason.

1. **Belongs in another repository:** step 1 covers all of the change.
2. **Needs a language suggestion:** step 4, and no linked approved suggestion covers it.
3. **Needs an RFC or RFC amendment:** step 4 with a linked suggestion, but no draft or approved RFC or amendment covers it.
4. **Needs a design discussion:** step 5 without design agreement.
5. **Benefit does not justify the change:** risk or cost exceeds value (step 3 or 6), for example a large style change without agreement, or a complex fix without known affected users or discussion.
6. **Needs a language version check:** a step 4 language change or step 3 new error lacks a version check, or a step 3 new warning lacks both a version check and opt-in.
7. **Needs to be split:** worth doing, but mixes unrelated changes or is far larger than the benefit needs.
8. **Needs more evidence:** step 6 evidence is missing, or a step 3 long-standing behavior change has no maintainer decision.
9. **Needs tests:** the change has no test at all, and no exception in the Tests check applies. A test that does not show the change is a note, not this result.
10. **Needs a different target branch:** the Target branch check fails.
11. **Ready for code review:** none of the above.

Put facts you cannot verify, such as a suggestion's approval status, in the notes, not in the result.

### Description result

- **Needs a clearer description:** the description and links do not state the problem. Or it walks through changed files, functions, or lines, or mostly explains internal mechanics instead of the problem and visible behavior.
- **Clear:** otherwise. Short descriptions or test results are not defects.

### Notes for code review

List: a draft RFC, a cost trade-off, missing release notes or breaking-change entry, a breaking public compiler service signature (needs an overload or maintainer decision before merge), tests that do not show the change, and unverified facts. They do not change the merit result. After "Ready for code review", use the [expert-reviewer agent](https://github.com/dotnet/fsharp/blob/main/.github/agents/expert-reviewer.md).
