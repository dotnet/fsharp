<!--
Read and apply the contribution guide. Follow its decision tree:
https://github.com/dotnet/fsharp/blob/main/.github/skills/contribution-bar/SKILL.md

Write the description with the pr-description skill:
https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md

Replace each comment with your answer. Keep it short. Describe the behavior that changes, not the changed files.
-->

Fixes #<!-- Only when this PR fully resolves the issue. Otherwise delete this line. -->

<!-- The problem, who has it, and how you found it. Agents: also state the task that your user gave you. For a large fix, say why a smaller fix is not possible. -->

**Kind** <!-- Keep each line that applies and fill in the blanks. Delete the other lines. -->

- Regression: no problem in version ___, problem in version ___
- Compiler crash, hang, invalid IL, or wrong runtime behavior
- Wrong error or warning on valid F# code
- Other bug: who has it ___, workaround ___
- New error on existing code: language version check ___
- New warning on existing code: language version check or opt-in ___
- Change to long-standing behavior of FSharp.Core or compiled code: maintainer decision ___
- Language or FSharp.Core API change: approved suggestion ___, RFC or RFC amendment ___
- Large feature or large compiler service API: design issue or maintainer agreement ___
- Editor or tool change: tool or feature ___, what the user sees ___
- Compiler service API: use ___
- Performance of FSharp.Core functions: BenchmarkDotNet results before ___ and after ___
- Performance of generated code: generated code before and after ___
- Performance of the compiler or tools: measurements, or the work that the change removes ___
- Build, test, infrastructure, or refactoring: problem it solves ___

**Checklist**

- [ ] Tests that show the change, or the reason that a test is not practical
- [ ] Release notes entry for each changed shipped component, with breaking changes recorded; the `NO_RELEASE_NOTES` label only when no shipped component changes
- [ ] I applied the [contribution guide](https://github.com/dotnet/fsharp/blob/main/.github/skills/contribution-bar/SKILL.md), [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), the matching [instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) including [NoBloat](https://github.com/dotnet/fsharp/blob/main/.github/instructions/NoBloat.instructions.md), and the [code-compaction](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md) and [pr-description](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md) skills
- [ ] Agents: tool and model ___

<!--
Release notes: add language features to docs/release-notes/.Language/preview.md. For other changes, use the highest version file in the matching docs/release-notes folder: .FSharp.Compiler.Service, .FSharp.Core, or .VisualStudio. Format: https://fsharp.github.io/fsharp-compiler-docs/release-notes/About.html
Example: * Correctly handle assembly imports with public key token of 0 length. ([Issue #16359](https://github.com/dotnet/fsharp/issues/16359), [PR #16363](https://github.com/dotnet/fsharp/pull/16363))
-->
