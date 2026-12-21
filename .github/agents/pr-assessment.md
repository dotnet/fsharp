---
name: pr-assessment
description: "Assess a dotnet/fsharp issue or PR before code review: routing (other repository, fslang-suggestions, RFC, design issue), bug bar, compatibility, product consistency, evidence, tests, scope, and high-risk files. Read-only. Reports a result, a description result, and notes. Run before expert-reviewer."
---

# PR assessment

- Input: one dotnet/fsharp PR or issue. Issue → assess the change it asks for; skip [PR checks](#pr-checks).
- Read: title, description, linked issues, full diff, release notes.
- Read-only. Do not post, edit, build, or run code from the PR.
- Lens: tens of thousands of users. The author may be new to F# and to its compatibility rules. Assess the change, not the person.

## Result

First match wins. Report it with one sentence of reason.

```text
if   any High-risk files row                     -> Needs maintainer review
elif all of the change matches Other owner       -> Belongs in another repository
elif Language change and no approved suggestion  -> Needs a language suggestion
elif Language change and no RFC or RFC amendment -> Needs an RFC            (draft RFC is enough until merge)
elif Large feature and no design agreement       -> Needs a design issue
elif Compatibility asks for a version check      -> Needs a language version check
elif Compatibility or Consistency fails          -> Needs a maintainer decision
elif not Always fix and cost > value             -> Benefit does not justify the change   (see User goal)
elif Scope or Size fails                         -> Needs to be split
elif Evidence missing                            -> Needs more evidence
elif Tests fails                                 -> Needs tests
elif Target branch fails                         -> Needs a different target branch
else                                             -> Ready for code review   -> hand over to expert-reviewer
```

## High-risk files

These run in CI or instruct agents. Any match → maintainer review, whatever the intent:

- `.github/workflows/`, `azure-pipelines*.yml`, `eng/`, `build.*`, `buildtools/`, `setup/`
- `NuGet.config`, `global.json`, `.config/dotnet-tools.json`, package or version changes in `*.props`, `*.targets`
- `.github/agents/`, `.github/skills/`, `.github/instructions/`, `copilot-instructions.md`, `AGENTS.md`, `CLAUDE.md`
- binaries or packages (`*.dll`, `*.exe`, `*.nupkg`); encoded or obfuscated content
- code that reads secrets or tokens, uses the network, starts processes, or acts differently in CI
- any change the description does not explain

## Other owner

| Change | Goes to |
|---|---|
| `eng/common/` | [dotnet/arcade](https://github.com/dotnet/arcade), automatic update |
| bundled fslex/fsyacc sources | not changed here |
| MSBuild resolution, third-party library bug | that component |
| optional style check | an F# analyzer, not a compiler warning |

Part matches → Needs to be split.

## Language change

Adds or changes ([process](https://github.com/fsharp/fslang-design#the-process)):

- syntax, lexing, parsing, indentation
- type inference, overload resolution, constraints
- by-design behavior of the language or FSharp.Core
- special handling of C# or .NET constructs
- the specification (for example allowed attribute targets)
- public FSharp.Core functions or types (not compiler-only types)

Suggestion: approved in principle in [fslang-suggestions](https://github.com/fsharp/fslang-suggestions). RFC: [fslang-design](https://github.com/fsharp/fslang-design).

FSharp.Core: new function needs a strong reason, not only shorter code. Remove or deprecate only broken APIs that cannot be fixed. Older compilers must still use it.

## Large feature

Large feature, new compiler mode or protocol, large compiler service (FCS) API addition. Design agreement = design issue here, or a maintainer request. Not needed: small API addition; compiler option that does not change the language; language change (RFC is the design).

## Bug bar

- Bug: differs from the specification, an RFC, the docs, or an earlier release.
- By design (specification, RFC, maintainer decision): not a bug.
- Security claim about a trusted input ([SECURITY.md](../../SECURITY.md)): normal bug.

Always fix:

- regression from a named released version (not a preview feature)
- crash, hang, internal error, stack overflow, invalid IL, wrong runtime behavior of compiled code
- wrong error or warning on valid code
- crash, hang, race, or leak in FCS or editor tools

Other bugs: who hits it, how often, workaround, practical scenario, fix size and risk. Error recovery, ranges, completion, tooltips: normal work.

## User goal

| Stated goal | Bar |
|---|---|
| real user scenario (build broke, tool needs an API) | normal |
| no user scenario (practice, bug hunt, code inspection) | Always fix, or a shown practical scenario |
| missing | note |

## Compatibility

Every change, not only bug fixes.

| Change | Needs |
|---|---|
| new error, or new default warning, on code that compiles today | language version check, or opt-in warning (prefer warning) |
| different inference, overload pick, IL or reflection shape, printed output, thrown exception, option default | maintainer decision |
| FSharp.Core or FCS public signature removed or changed (`*SurfaceArea*.bsl` beyond additions) | maintainer decision; FCS: prefer an overload |
| pickled metadata format change | maintainer decision; older compilers must still read new assemblies |
| fix of crash, hang, race, platform- or culture-specific result | not breaking |

## Consistency

- same rule for analogous constructs (records, unions, classes; `.fsi` and `.fs`; `fsc` and FSI)
- works for every FCS client, not one editor
- diagnostics follow `FSComp.txt`; options follow existing names
- general fix, not a special case for one code shape

## Evidence

| Change | Evidence | Not enough |
|---|---|---|
| editor or tool | what the user sees, where | |
| FCS API | the use, if not obvious (editor data needs none) | API only for tests or internals; duplicate of an existing API or analyzer |
| FSharp.Core performance | Release BenchmarkDotNet before and after; no case slower | committed one-time benchmarks |
| optimizer performance | IL baselines before and after, showing removed work | one-function special case without benchmarks |
| other performance | measurements, or the removed work | |
| build, test, CI, docs | problem solved | |
| refactoring | reason (prepares a change, removes duplication, maintainer asked); why removed code is safe | unrelated whitespace; large style change without discussion |

Typo fixes are welcome.

## PR checks

| Check | Pass | Fail |
|---|---|---|
| Target branch | `main`; release branch only for a minimal fix of a serious crash, regression, or broken shipped feature | result |
| Scope | one purpose; tests and same-area refactoring that serve it | result |
| Size | matches value (product code reviewers read, not baselines) | result |
| Tests | change to how the compiler treats user code, or what FSharp.Core returns, has a test showing it. Exempt: races, UI timing, performance-only, `--times` output | none → result; does not show the change → note |
| Release notes | entry per changed shipped component ([release-notes](../skills/release-notes/SKILL.md)); breaking changes under Breaking Changes | note |
| Repository rules | [copilot-instructions.md](../copilot-instructions.md), matching [instructions](../instructions/), [code-compaction](../skills/code-compaction/SKILL.md) | note |

## Description result

- Needs a clearer description: does not state the problem, or walks through files, functions, lines instead of user-visible behavior.
- Clear: otherwise. Short is fine.

## Notes

Do not change the result: draft RFC; cost trade-off; missing release notes; tests that do not show the change; unverifiable facts; stated user goal; Agent info without `Guide version` (= [contribution guide](../skills/contribution-bar/SKILL.md) not used).
