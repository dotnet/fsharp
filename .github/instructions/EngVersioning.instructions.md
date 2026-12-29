---
applyTo:
  - "eng/Packages.props"
  - "eng/Versions.props"
  - "eng/Version.Details.xml"
  - "eng/Version.Details.props"
---

These files feed the VMR source-build. The `System.*` dotnet/runtime packages marked *"Necessary for source-build"* in `eng/Version.Details.xml` are overridden at build time by the VMR's generated `PackageVersions.fsharp.props`, which replaces the darc-named `$(System*Version)` properties (e.g. `$(SystemCollectionsImmutableVersion)`) with the live source-built runtime version.

Rules:

- Consume those packages in `eng/Packages.props` through `$(System*Version)` **directly**. Never route them through a renamed or computed alias (e.g. a `$(System*CentralVersion)`) or a version floor — source-build overrides the darc-named property, and a renamed/eagerly-computed intermediate freezes the value so the override never reaches CPM, causing prebuilt packages and `NU1109` downgrades in the source-only build.
- When a transitive consumer (MSBuild, Roslyn) requires a higher minimum than the flowed baseline, raise the declared version in `eng/Version.Details.{xml,props}` instead of adding a floor. Source-build overrides it back down to the live runtime version; product/PR restore uses the declared value.
- fsharp PR/CI does **not** run the VMR source-only prebuilt gate (`SB_CentOSStream10_Online_MsftSdk_x64`), so a green PR restore does not prove source-build correctness. Reason about these edits against source-build.

See `docs/postmortems/regression-sourcebuild-cpm-runtime-version-floor.md` for why.

VS cut: net472, one `devenv.exe` process with Roslyn and MSBuild. It has a second ceiling:

- Roslyn and MSBuild must not be newer than the VS that `VSInsertionTargetBranchName` in `azure-pipelines.yml` names.
- A newer Roslyn or MSBuild that arrived through Maestro means a wrong channel. Fix the channel, not the pins.
- Exception: a Roslyn or MSBuild branch for a servicing VS branch can have no Maestro channel or public feed. Then pin it with `Pinned="true"` at the version that VS branch uses, in `eng/Version.Details.xml` (see the `dependency-flow` skill, rule 2, and #20950).
- Exception: newer packages lack assets for the branch's product target framework. Then pin with `Pinned="true"` the newest compatible build, still at or below the VS ceiling. Do not replace it with the VS-branch version (e.g. `release/dev18.11` pins MSBuild 18.9.27 for net10.0, #21049).
- Raise a `Microsoft.VisualStudio.*` pin only to the version that NU1109 names for that Roslyn or MSBuild. Never align pins to a newer VS.
- In a flow PR, keep the versions darc writes. Add no manual pins, `VersionOverride` or floors beyond the two `Pinned="true"` exceptions and NU1109 raises above.

See the `dependency-flow` skill for darc, Maestro, owners and recipes.
