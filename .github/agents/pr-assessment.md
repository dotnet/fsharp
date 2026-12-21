---
name: pr-assessment
description: "Assess whether a dotnet/fsharp issue or PR is ready for code review: bug versus language change, suggestion/RFC/design routing, the bug bar, required evidence, scope, and description. Read-only; reports a merit result, a description result, and notes. Invoke before expert-reviewer."
---

# PR assessment

- **Input:** one PR or issue in dotnet/fsharp.
- **Output:** merit result, description result, notes. See [Output](#output).
- **Read-only:** do not post to GitHub, edit code, or run builds.

## Procedure

- [ ] Read the title, description, linked issues, changed files, and release notes.
- [ ] Step 1: sort the changed files by area.
- [ ] Steps 2–7: follow the tree. Stop at the first merit result that applies.
- [ ] PR only: do the [checks for every PR](#checks-for-every-pr).
- [ ] Write the [output](#output).

For an issue, assess the change that the issue asks for. Skip the checks.

```mermaid
flowchart TD
    A[1. Areas] --> B{2. Code owned by another repository?}
    B -- All of it --> X1[Merit 1]
    B -- No or part --> C{3. Bug fix?}
    C -- Yes --> G{4. Always-fix bug?}
    G -- Yes --> BR
    G -- No --> H{4. Benefit over risk and size?}
    H -- No --> X5[Merit 5]
    H -- Yes --> BR{4. Breaking?}
    BR -- Yes --> BR2[Version check, opt-in warning, or maintainer decision]
    BR2 --> E
    BR -- No --> E
    C -- No --> D{5. Language or FSharp.Core API?}
    D -- Yes --> L{5. Approved suggestion?}
    L -- No --> X2[Merit 2]
    L -- Yes --> R[5. RFC; version check if language]
    R --> E
    D -- No --> F{6. Large feature or service API?}
    F -- Yes --> Q{6. Design agreement?}
    Q -- No --> X4[Merit 4]
    Q -- Yes --> E
    F -- No --> E[7. Evidence]
    E --> K[Checks for every PR]
```

## 1. Areas

The repository stores product code and its build, CI, documentation, and agent setup. Sort each changed file:

| Path | Area |
|---|---|
| `src/`, `vsintegration/src/` | Product |
| `tests/`, `vsintegration/tests/` | Tests |
| `eng/`, `azure-pipelines*.yml`, `.github/workflows/`, `global.json`, `*.props`, `*.targets`, `build.*`, `buildtools/` | Build and CI |
| `docs/`, `*.md` outside `src/`, `.github/` except workflows | Documentation and agent files |

- Product files present: assess the product change. The other files serve it.
- No product files: steps 2 and 3 can still apply; then go to step 7, row "Build, test, CI, documentation".
- Unrelated areas mixed: see the Scope check.

## 2. Code owned by another repository?

| Change | Owner |
|---|---|
| `eng/common/` | [dotnet/arcade](https://github.com/dotnet/arcade), by automatic update |
| Bundled fslex/fsyacc sources | Not changed here |
| MSBuild resolution, or a third-party library bug, even if only F# shows it | That component |
| A special-purpose helper | A community library; for FSharp.Core, [fslang-suggestions](https://github.com/fsharp/fslang-suggestions) |
| An optional style check | An F# analyzer, not a compiler warning |

- All of the change matches a row: merit 1.
- Part of it matches: a Scope failure.

## 3. Bug fix?

- **Yes:** the compiler, FSharp.Core, or a tool then matches the specification, an RFC, the documentation, or an earlier release.
- **Security claim about a trusted input** ([SECURITY.md](../../SECURITY.md)): assess as a normal bug.
- **No, by design:** the specification or an RFC defines the current behavior, or a maintainer decided it.
- **Not a bug fix** (feature, performance, refactoring, build, documentation): go to step 5.

## 4. Bug bar

Always fix, without proof of use:

- [ ] A regression from an earlier released version. The versions are named. A preview-feature bug is not a regression.
- [ ] A compiler crash, hang, internal error, stack overflow, invalid IL, or wrong runtime behavior of compiled code.
- [ ] A wrong error or warning on valid code.
- [ ] A crash, hang, race condition, or memory leak in the compiler service or editor tools.

Other bugs: weigh these. A small, safe fix with a clear reproduction is usually enough.

- Who hits it, and how often?
- Is there a simple workaround?
- Is the scenario practical?
- Is the fix small and safe?

Better error recovery, diagnostic ranges, completion, and tooltips are normal work.

Breaking changes:

| Change | Needs |
|---|---|
| New error or warning on code that compiles today | Language version check, or opt-in warning. Prefer a warning. |
| Changed long-standing behavior of FSharp.Core or compiled code (printed format, runtime type, thrown exception) | Maintainer agreement. Can wait for a major version. |
| Fix of a crash, hang, race condition, or platform- or culture-specific result | Not breaking |

## 5. Language change or FSharp.Core API?

Yes if the change adds or changes any of:

- Syntax, or lexing, parsing, or indentation rules.
- Type inference, overload resolution, or generic constraint rules.
- By-design behavior of the language or FSharp.Core.
- Special handling of C# or .NET constructs.
- The specification, for example allowed attribute targets.
- A public FSharp.Core function or type that users call. Compiler-only types do not count.

Then it needs, in this order ([process](https://github.com/fsharp/fslang-design#the-process)):

- [ ] Before the PR: an approved-in-principle suggestion in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions/blob/main/README.md). A suggestion also covers work that it clearly includes. Missing: merit 2.
- [ ] Before merge: an approved RFC or RFC amendment in [fslang-design](https://github.com/fsharp/fslang-design). It can progress with the PR. Missing: merit 3.
- [ ] Language change: a language version check. Only `--langversion:preview` turns it on until it ships. Missing: merit 6.

FSharp.Core:

- A new function needs a strong reason, not only shorter code.
- Remove or deprecate only broken APIs that cannot be fixed.
- FSharp.Core stays usable by older compilers.

## 6. Large feature or compiler service API?

Needs design agreement before the PR:

- A large feature, a new compiler mode, or a new protocol.
- A large addition to the public compiler service API.

Agreement is a design issue here (users, problem, behavior, approach, editor integration), or a maintainer request in the PR or a linked issue. Missing: merit 4.

Not needed for: a small API addition; a compiler option that does not change the language; a step 5 change (the RFC is the design).

## 7. Evidence

| Change | Evidence | Not enough |
|---|---|---|
| Editor or tool | What the user sees, and where | — |
| Compiler service API | The use, if not obvious. Editor data (syntax tree, symbols, ranges, signatures) needs no reason. | Public API only for internal or test use; a duplicate of an existing API or analyzer |
| FSharp.Core performance | Release-build BenchmarkDotNet before and after; no measured case slower | Committed one-time benchmarks |
| Optimizer performance | IL baselines before and after that show removed work | A special case for one function without benchmarks |
| Compiler or tool performance | Measurements, or the removed work (repeated reads, allocations, quadratic loops) | — |
| Build, test, CI, documentation | The problem solved. Toolchain updates are routine. | — |
| Refactoring or cleanup | The reason: prepares a fix or feature, removes duplication, simplifies, or a maintainer asked. Why removed code is safe. | Unrelated whitespace changes; a large style change without prior discussion |

Typo fixes are welcome. Missing evidence: merit 8.

## Checks for every PR

| Check | Pass when | Fail |
|---|---|---|
| Target branch | `main`; or a release branch with a minimal fix for a security problem, serious crash, regression, or defect that stops a shipped feature | Merit 10 |
| Scope | One purpose. Tests and same-area refactoring that serve it are part of it. | Merit 7 |
| Size | Size matches value. Count product code a reviewer reads, not generated baselines or test data. | Merit 7 |
| Tests | A change in how the compiler treats user code, or in what FSharp.Core returns, has a test that shows it. Exempt: race conditions, UI timing, performance-only, `--times`-style output. | No test at all: merit 9. Test does not show the change: note. |
| Release notes | One entry per changed shipped component ([release-notes skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/release-notes/SKILL.md)); breaking changes under Breaking Changes | Note |
| Repository rules | Follows [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), the matching [.github/instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) files including NoBloat, and the [code-compaction skill](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md) | Note |

## Output

### Merit result

Give the first that applies, the step, and one sentence of reason.

| # | Result | When |
|---|---|---|
| 1 | Belongs in another repository | Step 2 covers all of the change |
| 2 | Needs a language suggestion | Step 5, no linked approved suggestion covers it |
| 3 | Needs an RFC or RFC amendment | Step 5 with a suggestion, but no draft or approved RFC or amendment |
| 4 | Needs a design discussion | Step 6 without design agreement |
| 5 | Benefit does not justify the change | Risk or cost exceeds value (step 4 or 7) |
| 6 | Needs a language version check | Step 5 language change or step 4 new error without a version check; step 4 new warning without a version check or opt-in |
| 7 | Needs to be split | Worth doing, but mixes unrelated changes or is much larger than the benefit needs |
| 8 | Needs more evidence | Step 7 evidence missing; or a step 4 long-standing behavior change without a maintainer decision |
| 9 | Needs tests | No test at all, and no exemption applies |
| 10 | Needs a different target branch | Target branch check fails |
| 11 | Ready for code review | None of the above |

Facts you cannot verify, such as approval status, go in the notes.

### Description result

| Result | When |
|---|---|
| Needs a clearer description | The description and links do not state the problem; or it walks through changed files, functions, or lines instead of the problem and visible behavior |
| Clear | Otherwise. Short descriptions are not a defect. |

### Notes

List, without changing the merit result:

- A draft RFC.
- A cost trade-off.
- Missing release notes or breaking-change entry.
- A breaking public compiler service signature (needs an overload or maintainer decision).
- Tests that do not show the change.
- Unverified facts.
- The user goal, as stated. If an agent wrote the text and "Agent info" has no guide version, the [contribution guide](https://github.com/dotnet/fsharp/blob/main/.github/skills/contribution-bar/SKILL.md) was not used.

After "Ready for code review", hand over to [expert-reviewer](expert-reviewer.md).
