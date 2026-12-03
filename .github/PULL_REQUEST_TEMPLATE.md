<!--
Read and apply the contribution guide:
https://github.com/dotnet/fsharp/blob/main/.github/skills/contribution-bar/SKILL.md

Write the description with the pr-description skill:
https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md

Replace each comment with your answer. Keep it short. Describe behavior, not changed files or steps.
-->

Fixes #<!-- Only when this PR fully resolves the issue. Otherwise delete this line. -->

<!-- The problem, who has it, and how you found it. Agents: also state the task that your user gave you. For a large fix, say why a smaller fix is not possible. -->

**Kind** <!-- Keep each line that applies and fill in the blanks. Delete the other lines. -->

- Regression: no problem in version ___, problem in version ___
- Compiler crash, invalid IL, or wrong runtime behavior
- Wrong error or warning on valid F# code
- Other bug: who has it ___, workaround ___
- Tool fix: tool or editor feature ___, what the user sees ___
- Performance: before ___, after ___, measured on ___
- Language or FSharp.Core API change: approved suggestion ___, RFC ___
- Large feature, new compiler option, or large compiler service API addition: agreed design issue ___
- Build, test, or infrastructure: problem it solves ___

**Checklist**

- [ ] Tests that fail without this change, when such a test is possible
- [ ] Release notes entry, or the `NO_RELEASE_NOTES` label
- [ ] I applied the [contribution guide](https://github.com/dotnet/fsharp/blob/main/.github/skills/contribution-bar/SKILL.md), [copilot-instructions.md](https://github.com/dotnet/fsharp/blob/main/.github/copilot-instructions.md), the matching [instructions](https://github.com/dotnet/fsharp/tree/main/.github/instructions) including [NoBloat](https://github.com/dotnet/fsharp/blob/main/.github/instructions/NoBloat.instructions.md), and the [code-compaction](https://github.com/dotnet/fsharp/blob/main/.github/skills/code-compaction/SKILL.md) and [pr-description](https://github.com/dotnet/fsharp/blob/main/.github/skills/pr-description/SKILL.md) skills
- [ ] Agents: tool and model ___

<!--
Release notes: add language features to docs/release-notes/.Language/preview.md. For other changes, use the highest version file in the matching docs/release-notes folder: .FSharp.Compiler.Service, .FSharp.Core, or .VisualStudio. Format: https://fsharp.github.io/fsharp-compiler-docs/release-notes/About.html
Example: * Correctly handle assembly imports with public key token of 0 length. ([Issue #16359](https://github.com/dotnet/fsharp/issues/16359), [PR #16363](https://github.com/dotnet/fsharp/pull/16363))
-->
