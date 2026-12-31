---
name: dependency-flow
description: "How dotnet/fsharp dependencies flow: darc, Maestro channels, default channels, subscriptions, arcade, global.json, VMR codeflow, and the two product cuts (.NET SDK/source-build cut, VS net472 cut). Use for darc/Maestro flow PRs ('Update dependencies from ...', darc-* branches), NU1109/NU1605 on a flow PR, Maestro policy failures, Roslyn/MSBuild/Microsoft.VisualStudio.* versions, release/dev* branches, and before you edit eng/Version.Details.*, eng/Versions.props, eng/Packages.props or global.json."
---

# Dependency flow

Flow PR fails restore → its input is wrong. Fix the input, not the pins.

## Two product cuts

| | .NET SDK cut | VS cut |
|---|---|---|
| Ships in | .NET SDK: dotnet/dotnet build and source-build | Visual Studio, net472 |
| Runs in | own process: fsc, fsi, FSharp.Build in MSBuild | one `devenv.exe` process with Roslyn, MSBuild and the VS SDK |
| Version ceiling | live source-built runtime | Roslyn and MSBuild that ship in the target VS |
| Wrong version gives | prebuilts, NU1109 in the source-only build | MEF load failure, `MissingMethodException` in VS |
| Rules | `.github/instructions/EngVersioning.instructions.md` | this skill |

Target VS of a branch: `VSInsertionTargetBranchName` in `azure-pipelines.yml`.
- One VS branch has exactly one F# branch that inserts into it: `main` → VS `main`, `release/devX.Y` → `rel/...`.
- SDK branches (`release/N.0.Nxx`) flow to the VMR only. They have no VS insertion stage.
- The insert tasks run only when `Build.SourceBranch` is `refs/heads/$(FSharpReleaseBranchName)`.
- A new branch takes a moving VS branch (`rel/insiders`, `rel/stable`) → the old F# branch stops inserting into it.

## How a version arrives

```
build of repo X, branch B
  -> default channel (X, B) -> channel C          # Maestro assigns it at publish
  -> subscription (X, C)    -> dotnet/fsharp, branch T
  -> darc PR "[T] Update dependencies from X"    # edits eng/Version.Details.{xml,props}, global.json
```

- `eng/Version.Details.xml` is the source of truth. darc generates `eng/Version.Details.props` from it.
- `<Source Uri="https://github.com/dotnet/dotnet" Mapping="fsharp">` = VMR codeflow. System.* come from the VMR.
- Each `msbuild-sdks` entry in `global.json` needs a `ToolsetDependencies` entry.
  - Else the Maestro "MSBuild SDK Validation" policy fails on every flow PR.
  - Example: Helix.Sdk, fixed by #21027.
- Default channels, subscriptions and channels are configuration as code. Repo `dnceng/internal` `maestro-configuration`, branch `production`:
  - `configuration/default-channels/<org>-<repo>.yml`, grouped by source repo
  - `configuration/subscriptions/<org>-<repo>.yml`, grouped by target repo
  - Change them by PR. "Maestro Configuration Approvers" approve it.
  - Ingestion applies them after merge.
  - `darc add-default-channel` only opens such a PR.

## Owners

| Packages | Flow from | Fix in |
|---|---|---|
| `Microsoft.CodeAnalysis.*`, `Microsoft.VisualStudio.LanguageServices*` | roslyn | roslyn flow PR |
| `Microsoft.VisualStudio.*` that Roslyn pulls: editor, Threading | none, pinned in `eng/Versions.props` / `eng/Packages.props` | the roslyn flow PR that needs them |
| `Microsoft.Build.*` | msbuild | msbuild flow PR |
| `System.*` | VMR | VMR flow PR |
| `Microsoft.DotNet.Arcade.Sdk`, `Microsoft.DotNet.Helix.Sdk`, `eng/common`, SDK in `global.json` | arcade | arcade flow PR |
| `FSBuildVersion` | none | base branch, once. VMR-backed branches: match dotnet/dotnet `src/fsharp/eng/Versions.props` |

## Rules for flow PRs

1. Wrong version → fix the input.
   - Read the build (`BarId`): branch and channels.
   - Edit only F#-owned Maestro data: `dotnet-fsharp.yml` files and dotnet/fsharp builds.
   - Another repo's default channel or channel content is wrong → tell its owners. Do not edit it.
2. VS ceiling. Roslyn and MSBuild must not be newer than the target VS.
   - Roslyn in a VS branch = `RoslynVersion` in `src/ConfigData/Packages/roslyn.props` of devdiv `VS`, that branch.
   - Roslyn inserts into VS with its own pipeline (`eng/config/PublishData.json` `vsBranch`), not with Maestro.
   - So a Roslyn branch that inserts into a servicing VS branch can have no channel and no public feed.
   - Then pin: `Pinned="true"` at the `roslyn.props` version. Maestro skips pinned deps, so keep the subscription.
   - Example: the Roslyn flow into `release/dev18.11`, #20950.
   - Product-framework pin: newer packages lack assets for the branch's product TFM → pin the newest compatible build, at or below the VS ceiling. Do not replace it with the `roslyn.props` recipe.
   - Example: `release/dev18.11` pins MSBuild 18.9.27 (#21049). MSBuild 18.11.x ships only net11.0 and net472; the branch ships net10.0. Its MSBuild VS 18.11 subscription is disabled.
3. VS pins = closure of that Roslyn or MSBuild build.
   - Raise a pin only to the version that NU1109 names.
   - Never align pins to a newer VS.
4. `System.*`: use `$(System*Version)` directly.
   - Raise them in `eng/Version.Details.*`.
   - See `docs/postmortems/regression-sourcebuild-cpm-runtime-version-floor.md`.
5. Keep the versions darc writes to `eng/Version.Details.{xml,props}` and `global.json`.
   - Add no manual pins, no `VersionOverride` and no floors in a flow PR.
   - Exceptions: rule 2 `Pinned="true"` (VS ceiling or product-framework) and rule 3 NU1109 pins.
6. Same failure on the base branch or on other flow PRs = base-wide. Fix it once in its owner, not in each flow PR.
7. PR A needs a version that PR B brings → merge B first, then merge the base branch into A.

## Recipes

Maestro REST API. `darc get-subscriptions`, `get-default-channels` and `get-build` give the same data.

```bash
TOK=$(az account get-access-token --resource api://54c17f3d-7325-4eca-9db7-f090bfc765a8 --query accessToken -o tsv)
m() { curl -s -H "Authorization: Bearer $TOK" "https://maestro.dot.net/api/$1api-version=2020-02-20" "${@:2}"; }
m "subscriptions?targetRepository=https://github.com/dotnet/fsharp&"
m "default-channels?repository=https://github.com/dotnet/roslyn&"
m "builds/<barId>?"
m "builds?repository=https://github.com/dotnet/roslyn&perPage=100&page=1&"   # branch= is ignored: filter on .gitHubBranch
m "channels/<channelId>/builds/<barId>?" -X DELETE   # dotnet/fsharp builds only; POST adds it back
```

Roslyn in a VS branch:

```bash
AZ=$(az account get-access-token --resource 499b84ac-1321-427f-aa17-267ca6975798 --query accessToken -o tsv)
curl -s -H "Authorization: Bearer $AZ" "https://dev.azure.com/devdiv/DevDiv/_apis/git/repositories/VS/items?path=/src/ConfigData/Packages/roslyn.props&versionDescriptor.version=rel/d18.11-ltsc&versionDescriptor.versionType=branch&includeContent=true&api-version=7.1" | grep -o "<RoslynVersion>[^<]*"
```

VS closure check, on any OS:

```bash
BUILDING_USING_DOTNET=false dotnet restore vsintegration/src/FSharp.Editor/FSharp.Editor.fsproj
# NU1109: Detected package downgrade: X from <needed> to centrally defined <pin>  -> pin X = <needed>
```

Restore all `vsintegration/src/*/*.??proj` and `vsintegration/tests/*/*.??proj`. Zero NU1109 is the bar.

One inserting F# branch per VS branch. Output must be empty. Moving VS branches (`rel/insiders`, `rel/stable`) may show up: older F# branches keep their stale names, only the newest inserts. Any other line is a conflict: fix that branch's `azure-pipelines.yml` or tell its owners.

```bash
git fetch -q origin '+refs/heads/main:refs/remotes/origin/main' '+refs/heads/release/*:refs/remotes/origin/release/*'
for b in main $(git for-each-ref --format='%(refname:lstrip=3)' refs/remotes/origin/release/); do
  y=$(git show origin/$b:azure-pipelines.yml 2>/dev/null) || continue
  echo "$y" | grep -q 'insert-into-vs.yml' || continue
  [ "$(echo "$y" | grep -A1 'name: FSharpReleaseBranchName' | awk 'END{print $2}')" = "$b" ] &&
    echo "$y" | grep -A1 'name: VSInsertionTargetBranchName' | awk 'END{print $2}'
done | sort | uniq -d
```
