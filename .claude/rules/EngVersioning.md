---
paths:
  - "eng/Packages.props"
  - "eng/Versions.props"
  - "eng/Version.Details.xml"
  - "eng/Version.Details.props"
---

Read `.github/instructions/EngVersioning.instructions.md`.

VS cut: net472, one `devenv.exe` process with Roslyn and MSBuild. It has a second ceiling:

- Roslyn and MSBuild must not be newer than the VS that `VSInsertionTargetBranchName` in `azure-pipelines.yml` names.
- A newer Roslyn or MSBuild in a flow PR means a wrong Maestro channel. Fix the channel, not the pins.
- Raise a `Microsoft.VisualStudio.*` pin only to the version that NU1109 names for that Roslyn or MSBuild. Never align pins to a newer VS.
- In a flow PR, add no literal versions, no `VersionOverride` and no floors.

See the `dependency-flow` skill for darc, Maestro, owners and recipes.
