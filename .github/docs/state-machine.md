# Workflow State-Machine Catalogue

This document maps the 21 workflow sources in `.github/workflows/` for engineers reviewing automation behavior, handovers, and safeguards. Read the overview and handover map first, then use the lifecycle diagrams and label index for implementation-level tracing.

## Glossary and diagram key

- **gh-aw**: GitHub Agentic Workflows, where Markdown frontmatter configures an AI-driven workflow.
- **safe outputs**: constrained write actions that a gh-aw agent may emit, such as comments, labels, pull requests, or `noop`.
- **`noop`**: an explicit successful result with no repository mutation.
- **repo memory**: persistent workflow state stored on a dedicated branch.
- **CCA**: Copilot Coding Agent, used by `create-agent-session` to delegate code changes.
- **LabelOps**: the PR maintenance, flake-fix, and tooling-risk automation family.
- **DartLab**: the external validation pipeline queued by PR Validation.
- **Arcade**: dotnet-wide reusable GitHub Actions workflows used for backports and branch flow.
- **`flaky-test-detector`**: repository skill that checks whether a test fails across unrelated PRs.
- **`skill-validator`**: downloaded validator for repository skills and custom agents.
- **`report-as-issue`**: safe-output setting that controls whether a no-op or failure opens a tracking issue.
- **`VNEXT`**: repository variable naming the release-notes version expected by the release-note check.
- **`fsharp-ci`**: the Azure Pipelines PR build analyzed by the build-failure workflows.
- **CI**: continuous integration checks and builds.
- **SHA**: Git commit identifier used to bind work to an exact revision.
- **Reusable workflow**: a job implemented by another workflow through `jobs.<id>.uses`; its internals are not expanded here.
- **Shared model defaults**: eight gh-aw workflows import `shared/model-defaults.md`; it selects `gpt-5.6-sol` unless repository variables override agent/detection models, and passes the configured reasoning effort, defaulting to `high`.
- **Actors**: ⏰ scheduled event, 👤 human-originated event, ⚙️ workflow engine or shell logic, 🤖 agent or bot action.
- **Nodes**: `<<choice>>` is one binary decision; `<<fork>>` and `<<join>>` mark overlapping or parallel lanes.

## Overview

| # | Workflow | Trigger | Inputs | Primary Actions |
|---|---|---|---|---|
| 1 | `agentic-state-machine.md` | every 7d; manual | inputs: none | regenerate this catalogue; `noop` or documentation PR (src L415-566) |
| 2 | `aw-auto-update.md` | manual | inputs: none | detect gh-aw updates; `noop` or CCA session (src L69-89) |
| 3 | `build-failure-analysis-command.md` | `/analyze-build-failure` PR comment | trigger config: roles admin/maintainer/write; concurrency queued per PR/comment | ⚠️ Excluded — too complex for accurate automated documentation |
| 4 | `build-failure-analysis.md` | `check_run.completed`; manual | `ado-build-id`, `pr-number`; cancel older run per PR | ⚠️ Excluded — too complex for accurate automated documentation |
| 5 | `labelops-flake-fix.md` | manual dispatch | `failing_test`, `affected_prs`, `originating_pr`; concurrency per test | ⚠️ Excluded — too complex for accurate automated documentation |
| 6 | `labelops-pr-maintenance.md` | every 3h; manual | inputs: none; single queued group | repair eligible PRs, escalate CI, dispatch flake fixer (src L92-148) |
| 7 | `labelops-pr-security-scan.md` | PR opened/synchronize; Sunday weekly | inputs: none; single queued group | scan fork tooling risk, label/comment, prune repo memory (src L95-99) |
| 8 | `msbuild-quality-review.md` | weekly; manual | inputs: none | audit MSBuild files; issue and optional draft PR (src L60-230) |
| 9 | `regression-pr-shepherd.md` | every 4h; manual | inputs: none | ⚠️ Excluded — too complex for accurate automated documentation |
| 10 | `regression-triage.md` | issue opened/reopened/labeled | inputs: none | add `Regression` when an open `Needs-Triage` issue qualifies (src L8-39) |
| 11 | `repo-assist-scheduled.md` | cron `30 */12 * * *`; manual | inputs: none | ⚠️ Excluded — too complex for accurate automated documentation |
| 12 | `add_to_project.yml` | issue opened/transferred; PR opened on `main` | none | issue-only cleanup, `Needs-Triage`, milestone 29 (L3-57) |
| 13 | `backport.yml` | comment created; daily 13:00 UTC | none | call Arcade backport workflow (L2-34) |
| 14 | `branch-merge.yml` | push to `release/*`; push to `main` | none | call Arcade inter-branch merge workflow (L4-18) |
| 15 | `build-failure-analysis-test-failure.yml` | test workflow completed | none; fixed concurrency group | notify matching PR author or repository owners (L3-110) |
| 16 | `build-failure-analysis-tests.yml` | PR; push `main`; weekly; manual | inputs: none | compile both gh-aw callers and run regression tests (L5-36) |
| 17 | `check_release_notes.yml` | PR target opened/synchronize/reopened/labeled/unlabeled on `main` | none; cancel older PR run | validate release notes and maintain one bot comment (L2-13, L29-385) |
| 18 | `copilot-setup-steps.yml` | manual | inputs: none | checkout, configure .NET, restore build and tools (L4-28) |
| 19 | `pr-validation.yml` | comment created | none | validate request, authenticate, queue DartLab, report (L3-67) |
| 20 | `repository_lockdown_check.yml` | PR target opened/synchronize/reopened on `main`, `release/*` | none | create, update, or delete lockdown comment (L2-77) |
| 21 | `skill-validation.yml` | matching PR; matching push to `main`; manual | inputs: none; cancel older ref run | download and run `skill-validator` (L3-93) |

## Handover map

| Producer | Consumer | Signal | Event and token semantics |
|---|---|---|---|
| `labelops-pr-maintenance.md` | `labelops-flake-fix.md` | `dispatch-workflow` with test and PR inputs | Explicit gh-aw dispatch handover (src L64-66). |
| `aw-auto-update.md` | CCA | `create-agent-session` | Safe-output job uses `COPILOT_GITHUB_TOKEN` to start the delegated session (src L54-65, L85-89). |
| `repo-assist-scheduled.md` | `regression-pr-shepherd.md` | PR label `AI-Issue-Regression-PR` | Repo Assist creates the labeled test PR; shepherd lists that label later (src L221-293; shepherd L72-80). |
| `repo-assist-scheduled.md` | regression test pipeline | issue label `AI-thinks-issue-fixed` | Repo Assist Task 2 consumes the label and may create the shepherded test PR (src L193, L221-313). |
| `repo-assist-scheduled.md` | `check_release_notes.yml` | PR label `NO_RELEASE_NOTES` | Release-note check reads the label on a qualifying PR event; no event emission is inferred (src L293; check L285-358). |
| `labelops-flake-fix.md` | `check_release_notes.yml` | PR label `NO_RELEASE_NOTES` | Same label contract; no event emission is inferred (src L55-60). |
| `build-failure-analysis-tests.yml` | `build-failure-analysis-test-failure.yml` | `workflow_run.completed` | GitHub emits the completion event; notifier filters failure conclusions (tests L5-11; notifier L3-18). |
| `build-failure-analysis.md` and command variant | shared analyst body | `imports: shared/build-failure-analysis-shared.md` | Local source import, not a workflow dispatch (src L40-41 and command L33-34). |
| `add_to_project.yml` | `regression-triage.md` | `Needs-Triage` label | No automatic handover: the imperative label uses `GITHUB_TOKEN`, which does not emit a new issue event (L24, L40-45). |
| `backport.yml` / `branch-merge.yml` | `dotnet/arcade` | reusable workflow call | Delegation only; external workflow internals are intentionally omitted (backport L18; branch merge L16). |

## Agentic maintenance

```mermaid
stateDiagram-v2
direction LR
state "Agentic state-machine generator" as ASM {
  state ASM_Draft; state ASM_Extract; state ASM_Fix; state ASM_Full; state ASM_Incremental; state ASM_Model; state ASM_Noop; state ASM_PR; state ASM_Parse; state ASM_PreStep; state ASM_Review; state ASM_Sanitize; state ASM_Subagent
  state ASM_Repo <<choice>>
  state ASM_NoopCheck <<choice>>
  state ASM_Mode <<choice>>
  state ASM_Verified <<choice>>
  [*] --> ASM_Repo : ⏰ schedule every 7d
  [*] --> ASM_PreStep : 👤 workflow_dispatch, inputs none
  ASM_Repo --> ASM_PreStep : ⚙️ repository is dotnet/fsharp
  ASM_Repo --> [*] : ⚙️ other repository
  ASM_PreStep --> ASM_NoopCheck : ⚙️ build manifest and compare source SHAs
  ASM_NoopCheck --> ASM_Noop : ⚙️ incremental sources unchanged
  ASM_NoopCheck --> ASM_Mode : ⚙️ rewrite required
  ASM_Mode --> ASM_Full : ⚙️ full rewrite
  ASM_Mode --> ASM_Incremental : ⚙️ incremental update
  ASM_Full --> ASM_Extract : ⚙️ ignore old document
  ASM_Incremental --> ASM_Extract : ⚙️ preserve unchanged sections
  ASM_Extract --> ASM_Model : ⚙️ read every workflow and shared import
  ASM_Model --> ASM_Draft : ⚙️ build structured model
  ASM_Draft --> ASM_Review : ⚙️ write Mermaid and run local audits
  ASM_Review --> ASM_Subagent : ⚙️ launch strict verification subagent
  ASM_Subagent --> ASM_Verified : ⚙️ inspect verifier findings
  ASM_Verified --> ASM_Fix : ⚙️ failures remain
  ASM_Verified --> ASM_Sanitize : ⚙️ clean or at most 2 minor findings
  ASM_Fix --> ASM_Subagent : ⚙️ fix and rerun verification
  ASM_Sanitize --> ASM_Parse : ⚙️ replace lethal edge-label characters
  ASM_Parse --> ASM_PR : ⚙️ rerun Mermaid parse and emit final file
  ASM_PR --> [*] : 🤖 create-pull-request
  ASM_Noop --> [*] : 🤖 noop
}
state "Agentic workflow auto-update" as AW {
  state AW_Capture; state AW_Compile; state AW_Install; state AW_Noop; state AW_Reset; state AW_Session; state AW_Upgrade
  state AW_InstallOK <<choice>>
  state AW_UpgradeOK <<choice>>
  state AW_CompileOK <<choice>>
  state AW_Dedup <<choice>>
  state AW_Changed <<choice>>
  [*] --> AW_Install : 👤 workflow_dispatch, inputs none
  AW_Install --> AW_InstallOK : ⚙️ install or locate gh-aw
  AW_InstallOK --> AW_Upgrade : ⚙️ success
  AW_InstallOK --> AW_Noop : ⚙️ failure
  AW_Upgrade --> AW_UpgradeOK : ⚙️ gh aw upgrade
  AW_UpgradeOK --> AW_Compile : ⚙️ success
  AW_UpgradeOK --> AW_Noop : ⚙️ failure
  AW_Compile --> AW_CompileOK : ⚙️ gh aw compile
  AW_CompileOK --> AW_Capture : ⚙️ success
  AW_CompileOK --> AW_Noop : ⚙️ failure
  AW_Capture --> AW_Reset : ⚙️ capture version and diff
  AW_Reset --> AW_Dedup : ⚙️ reset working tree
  AW_Dedup --> AW_Noop : ⚙️ matching PR or issue exists
  AW_Dedup --> AW_Changed : ⚙️ no matching follow-up
  AW_Changed --> AW_Session : ⚙️ changed files exist
  AW_Changed --> AW_Noop : ⚙️ no changed files
  AW_Session --> [*] : 🤖 create-agent-session
  AW_Noop --> [*] : 🤖 noop
}
state "MSBuild quality review" as MSQ {
  state MSQ_Audit; state MSQ_Classify; state MSQ_Dedup; state MSQ_Discover; state MSQ_Issue; state MSQ_Noop; state MSQ_PR
  state MSQ_Repo <<choice>>
  state MSQ_New <<choice>>
  state MSQ_Fork <<fork>>
  state MSQ_Join <<join>>
  [*] --> MSQ_Repo : ⏰ weekly schedule
  [*] --> MSQ_Discover : 👤 workflow_dispatch, inputs none
  MSQ_Repo --> MSQ_Discover : ⚙️ repository is dotnet/fsharp
  MSQ_Repo --> [*] : ⚙️ other repository
  MSQ_Discover --> MSQ_Audit : ⚙️ enumerate repo-owned MSBuild files
  MSQ_Audit --> MSQ_Classify : ⚙️ review all files against rule categories
  MSQ_Classify --> MSQ_Dedup : ⚙️ classify finding severity
  MSQ_Dedup --> MSQ_New : ⚙️ search open matching issues
  MSQ_New --> MSQ_Noop : ⚙️ no new findings
  MSQ_New --> MSQ_Fork : ⚙️ new findings
  MSQ_Fork --> MSQ_Issue : 🤖 create-issue
  MSQ_Fork --> MSQ_PR : 🤖 optional draft pull request
  MSQ_Issue --> MSQ_Join : ⚙️ output recorded
  MSQ_PR --> MSQ_Join : ⚙️ safe fix available or skipped
  MSQ_Join --> [*] : ⚙️ run complete
  MSQ_Noop --> [*] : 🤖 noop
}
```

## LabelOps lifecycle

```mermaid
stateDiagram-v2
direction LR
state "LabelOps PR maintenance" as LPM {
  state LPM_Classify; state LPM_Comment; state LPM_ConflictComment; state LPM_Dispatch; state LPM_Escalate; state LPM_EscalationComment; state LPM_FixComment; state LPM_MergeTree; state LPM_Next; state LPM_Noop; state LPM_PushConflict; state LPM_PushFix; state LPM_Resolve; state LPM_RunCI; state LPM_Select
  state LPM_Repo <<choice>>
  state LPM_HasPR <<choice>>
  state LPM_CIEligible <<choice>>
  state LPM_Healthy <<choice>>
  state LPM_Fixable <<choice>>
  state LPM_Flake <<choice>>
  state LPM_FlakeDedup <<choice>>
  state LPM_TestIntroduced <<choice>>
  state LPM_FixFork <<fork>>
  state LPM_FixJoin <<join>>
  state LPM_EscalationDedup <<choice>>
  state LPM_EscalationFork <<fork>>
  state LPM_EscalationJoin <<join>>
  state LPM_ConflictEligible <<choice>>
  state LPM_RealConflict <<choice>>
  state LPM_Resolved <<choice>>
  state LPM_ConflictFork <<fork>>
  state LPM_ConflictJoin <<join>>
  state LPM_CommentDedup <<choice>>
  state LPM_More <<choice>>
  [*] --> LPM_Repo : ⏰ schedule every 3h
  [*] --> LPM_Select : 👤 workflow_dispatch, inputs none
  LPM_Repo --> LPM_Select : ⚙️ repository is dotnet/fsharp
  LPM_Repo --> [*] : ⚙️ other repository
  LPM_Select --> LPM_HasPR : ⚙️ filter candidates and cap at 3
  LPM_HasPR --> LPM_Classify : ⚙️ eligible PR exists
  LPM_HasPR --> LPM_Noop : ⚙️ no eligible PR
  LPM_Classify --> LPM_CIEligible : ⚙️ derive CI, conflict, blocked flags
  LPM_CIEligible --> LPM_RunCI : ⚙️ CI label and not blocked
  LPM_CIEligible --> LPM_ConflictEligible : ⚙️ CI skipped
  LPM_RunCI --> LPM_Healthy : ⚙️ collect all platform failures
  LPM_Healthy --> LPM_ConflictEligible : ⚙️ checks healthy
  LPM_Healthy --> LPM_Fixable : ⚙️ checks unhealthy
  LPM_Fixable --> LPM_FixFork : ⚙️ verified fix within limits
  LPM_Fixable --> LPM_Flake : ⚙️ not directly fixable
  LPM_FixFork --> LPM_PushFix : 🤖 push branch fix
  LPM_FixFork --> LPM_FixComment : 🤖 comment with validation
  LPM_PushFix --> LPM_FixJoin : ⚙️ push output staged
  LPM_FixComment --> LPM_FixJoin : ⚙️ comment output staged
  LPM_FixJoin --> LPM_Next : ⚙️ CI restarts, stop this PR
  LPM_Flake --> LPM_FlakeDedup : ⚙️ proven on at least 3 unrelated PRs
  LPM_Flake --> LPM_Noop : ⚙️ insufficient flake evidence
  LPM_FlakeDedup --> LPM_ConflictEligible : ⚙️ matching flake PR exists
  LPM_FlakeDedup --> LPM_TestIntroduced : ⚙️ no matching flake PR
  LPM_TestIntroduced --> LPM_ConflictEligible : ⚙️ test introduced by this PR
  LPM_TestIntroduced --> LPM_Dispatch : ⚙️ test predates this PR
  LPM_RunCI --> LPM_EscalationDedup : ⚙️ unfixable non-flake failure
  LPM_Dispatch --> LPM_ConflictEligible : 🤖 dispatch-workflow
  LPM_EscalationDedup --> LPM_EscalationFork : ⚙️ no marker for current head
  LPM_EscalationDedup --> LPM_ConflictEligible : ⚙️ current head already escalated
  LPM_EscalationFork --> LPM_Escalate : 🤖 add needs-input label
  LPM_EscalationFork --> LPM_EscalationComment : 🤖 post escalation comment
  LPM_Escalate --> LPM_EscalationJoin : ⚙️ label output staged
  LPM_EscalationComment --> LPM_EscalationJoin : ⚙️ comment output staged
  LPM_EscalationJoin --> LPM_ConflictEligible : ⚙️ escalation complete
  LPM_ConflictEligible --> LPM_MergeTree : ⚙️ conflict label and no CI push
  LPM_ConflictEligible --> LPM_Next : ⚙️ no conflict work
  LPM_MergeTree --> LPM_RealConflict : ⚙️ inspect merge-tree output
  LPM_RealConflict --> LPM_Resolve : ⚙️ conflict lines exist
  LPM_RealConflict --> LPM_Next : ⚙️ merges cleanly
  LPM_Resolve --> LPM_Resolved : ⚙️ build and targeted tests
  LPM_Resolved --> LPM_ConflictFork : ⚙️ resolution verified
  LPM_Resolved --> LPM_CommentDedup : ⚙️ resolution failed
  LPM_ConflictFork --> LPM_PushConflict : 🤖 push merge resolution
  LPM_ConflictFork --> LPM_ConflictComment : 🤖 comment with resolved files
  LPM_PushConflict --> LPM_ConflictJoin : ⚙️ push output staged
  LPM_ConflictComment --> LPM_ConflictJoin : ⚙️ comment output staged
  LPM_ConflictJoin --> LPM_Next : ⚙️ conflict repair complete
  LPM_CommentDedup --> LPM_Comment : ⚙️ no matching result marker
  LPM_CommentDedup --> LPM_Next : ⚙️ matching result already posted
  LPM_Comment --> LPM_Next : 🤖 explain unresolved conflict
  LPM_Next --> LPM_More : ⚙️ finish current PR
  LPM_More --> LPM_Classify : ⚙️ another selected PR
  LPM_More --> [*] : ⚙️ selection exhausted
  LPM_Noop --> [*] : 🤖 noop
}
state "LabelOps tooling security scan" as LPS {
  state LPS_Comment; state LPS_Download; state LPS_Gate; state LPS_Labels; state LPS_Memory; state LPS_PREvent; state LPS_Prune; state LPS_Scan; state LPS_Schedule; state LPS_Suppress; state LPS_Upload
  state LPS_Proceed <<choice>>
  state LPS_Mode <<choice>>
  state LPS_Fork <<fork>>
  state LPS_Join <<join>>
  [*] --> LPS_PREvent : 👤 PR opened or synchronize
  [*] --> LPS_Schedule : ⏰ weekly Sunday schedule
  LPS_PREvent --> LPS_Gate : ⚙️ route PR event
  LPS_Schedule --> LPS_Gate : ⚙️ route scheduled event
  LPS_Gate --> LPS_Proceed : ⚙️ check live head and stored SHA
  LPS_Proceed --> LPS_Upload : ⚙️ proceed
  LPS_Proceed --> [*] : ⚙️ pre-activation failed or proceed is false
  LPS_Upload --> LPS_Mode : ⚙️ upload category baseline
  LPS_Mode --> LPS_Prune : ⏰ schedule
  LPS_Mode --> LPS_Scan : ⚙️ PR event
  LPS_Prune --> LPS_Download : 🤖 prune memory and noop
  LPS_Scan --> LPS_Memory : ⚙️ classify fork tooling risk
  LPS_Memory --> LPS_Fork : ⚙️ save processed SHA and categories
  LPS_Fork --> LPS_Labels : 🤖 add all matching labels
  LPS_Fork --> LPS_Comment : 🤖 optional new-category comment
  LPS_Labels --> LPS_Join : ⚙️ output staged
  LPS_Comment --> LPS_Join : ⚙️ output staged or omitted
  LPS_Join --> LPS_Download : ⚙️ safe outputs staged
  LPS_Download --> LPS_Suppress : ⚙️ download baseline artifact
  LPS_Suppress --> [*] : ⚙️ if: always(), remove redundant comments
}
```

**LabelOps safeguards:** PR maintenance processes at most three non-draft, same-repository PRs, excludes regression PRs and PRs updated within ten minutes, stops CI repair when a LabelOps commit is less than 12 hours old, allows at most three attempts and 500 changed lines, requires local verification before pushes, gates fixes/escalations/comments through prior-action markers, deduplicates flake PRs, and checks real merge conflicts before merging. Flake fix requires `affected_prs` to be a JSON array of positive integers and `originating_pr` to be a positive integer, requires three unrelated failures, limits reproduction to 20 iterations and 15 minutes, rejects tests introduced by affected PRs, and requires `0/20` after a determinism fix. Security scan skips stale or already-recorded heads, bypasses non-forks, aborts incomplete scheduled pruning, stores at most 500 JSON files with 32 KiB file and patch caps in 100-PR shards, records the processed SHA/categories, and suppresses comments unless a warning category is newly added.

## Build-failure analysis and its regression checks

```mermaid
stateDiagram-v2
direction LR
state "Build-failure workflow tests" as BFT {
  state BFT_Checkout; state BFT_Compile; state BFT_DispatchEvent; state BFT_Failure; state BFT_PREvent; state BFT_PushEvent; state BFT_PyYAML; state BFT_ScheduleEvent; state BFT_Setup; state BFT_Success; state BFT_Unit
  state BFT_Result <<choice>>
  [*] --> BFT_PREvent : 👤 pull_request
  [*] --> BFT_PushEvent : ⚙️ push to main
  [*] --> BFT_ScheduleEvent : ⏰ cron 23 6 * * 1
  [*] --> BFT_DispatchEvent : 👤 workflow_dispatch, inputs none
  BFT_PREvent --> BFT_Checkout : ⚙️ route PR event
  BFT_PushEvent --> BFT_Checkout : ⚙️ route push event
  BFT_ScheduleEvent --> BFT_Checkout : ⚙️ route scheduled event
  BFT_DispatchEvent --> BFT_Checkout : ⚙️ route manual event
  BFT_Checkout --> BFT_Setup : ⚙️ checkout repository
  BFT_Setup --> BFT_PyYAML : ⚙️ setup .NET 10
  BFT_PyYAML --> BFT_Compile : ⚙️ install pinned PyYAML
  BFT_Compile --> BFT_Unit : ⚙️ compile both gh-aw callers
  BFT_Unit --> BFT_Result : ⚙️ run workflow regression tests
  BFT_Result --> BFT_Success : ⚙️ success
  BFT_Result --> BFT_Failure : ⚙️ failure or timeout
  BFT_Success --> [*] : ⚙️ workflow complete
  BFT_Failure --> [*] : ⚙️ workflow complete
}
state "Build-failure test notifier" as BFN {
  state BFN_Notify; state BFN_OwnerCreate; state BFN_OwnerIssue; state BFN_OwnerUpdate; state BFN_PRCreate; state BFN_PRUpdate
  state BFN_Guard <<choice>>
  state BFN_Associated <<choice>>
  state BFN_Matching <<choice>>
  state BFN_Default <<choice>>
  state BFN_RunIsPR <<choice>>
  state BFN_PRReport <<choice>>
  state BFN_PRChanged <<choice>>
  state BFN_OwnerReport <<choice>>
  [*] --> BFN_Guard : ⚙️ workflow_run.completed
  BFN_Guard --> BFN_Notify : ⚙️ dotnet/fsharp and failure conclusion
  BFN_Guard --> [*] : ⚙️ guard false
  BFN_Notify --> BFN_RunIsPR : ⚙️ validate identity and failure subtype
  BFN_RunIsPR --> BFN_Associated : ⚙️ original event is pull_request
  BFN_RunIsPR --> BFN_Default : ⚙️ original event is not pull_request
  BFN_Associated --> BFN_Matching : ⚙️ associated PR list is nonempty
  BFN_Associated --> BFN_OwnerIssue : ⚙️ GitHub supplied no associated PR
  BFN_Matching --> BFN_PRReport : ⚙️ open PR at same head and base repo
  BFN_Matching --> [*] : ⚙️ only stale or unrelated associations
  BFN_PRReport --> BFN_PRChanged : ⚙️ matching bot report exists
  BFN_PRReport --> BFN_PRCreate : ⚙️ no matching bot report
  BFN_PRChanged --> BFN_PRUpdate : ⚙️ report body changed
  BFN_PRChanged --> [*] : ⚙️ report already current
  BFN_PRCreate --> [*] : 🤖 create PR comment
  BFN_PRUpdate --> [*] : 🤖 update PR comment
  BFN_Default --> BFN_OwnerIssue : ⚙️ default-branch run
  BFN_Default --> [*] : ⚙️ unrelated event or branch
  BFN_OwnerIssue --> BFN_OwnerReport : ⚙️ search open bot-owned report issue
  BFN_OwnerReport --> BFN_OwnerUpdate : ⚙️ matching report exists
  BFN_OwnerReport --> BFN_OwnerCreate : ⚙️ no matching report
  BFN_OwnerUpdate --> [*] : 🤖 update owner issue
  BFN_OwnerCreate --> [*] : 🤖 create owner issue
}
BFT_Failure --> BFN_Guard : ⚙️ failed run emits workflow_run.completed
```

**Build-analysis safeguards:** both callers trust scripts from the default branch, require execution in the non-fork base repository, use a 600-second binlog-fetch timeout, validate PR/build identities before outputs, and reject stale revisions. Automatic analysis requires a failed `fsharp-ci` check; manual analysis requires the default branch. Same-repository PRs may receive a push, while contributor-fork PRs receive only a checked patch. The command variant additionally resolves actual write permission, fails closed above 1,000 searched runs, and deduplicates publication by request ID, head SHA, output type, path, and line span. Imported output processing limits patches to 64 KiB and 25 regular files, excludes unsafe paths/file types, permits at most three 20-line suggestions for one file, and requires one validated summary with matching delivery. The notifier validates run identity/login, caps associated PRs at ten, ignores superseded reruns, terminates stale association lists, and escalates pull-request runs with no association directly to owners.

## Issue and pull-request governance

```mermaid
stateDiagram-v2
direction LR
state "Add issue metadata" as ATP {
  state ATP_Cleanup; state ATP_Label; state ATP_Milestone; state ATP_Opened; state ATP_Transferred
  state ATP_Fork <<fork>>
  state ATP_Join <<join>>
  [*] --> ATP_Opened : 👤 issue opened
  [*] --> ATP_Transferred : 👤 issue transferred
  ATP_Opened --> ATP_Fork : ⚙️ route opened issue
  ATP_Transferred --> ATP_Fork : ⚙️ route transferred issue
  ATP_Fork --> ATP_Cleanup : ⚙️ independent cleanup job
  ATP_Fork --> ATP_Label : ⚙️ independent label job
  ATP_Fork --> ATP_Milestone : ⚙️ independent milestone job
  ATP_Cleanup --> ATP_Join : 🤖 delete completed workflow runs
  ATP_Label --> ATP_Join : 🤖 add Needs-Triage
  ATP_Milestone --> ATP_Join : 🤖 set milestone 29
  ATP_Join --> [*] : ⚙️ all issue jobs complete
}
state "Regression triage" as RT {
  state RT_Label; state RT_Labeled; state RT_Noop; state RT_Opened; state RT_Read; state RT_Reopened
  state RT_Guard <<choice>>
  state RT_Regression <<choice>>
  [*] --> RT_Opened : 👤 issue opened
  [*] --> RT_Reopened : 👤 issue reopened
  [*] --> RT_Labeled : 👤 issue labeled
  RT_Opened --> RT_Guard : ⚙️ route opened issue
  RT_Reopened --> RT_Guard : ⚙️ route reopened issue
  RT_Labeled --> RT_Guard : ⚙️ route labeled issue
  RT_Guard --> RT_Read : ⚙️ open issue, Needs-Triage, correct label event
  RT_Guard --> [*] : ⚙️ guard false
  RT_Read --> RT_Regression : 🤖 compare previously working behavior
  RT_Regression --> RT_Label : 🤖 regression evidence supported
  RT_Regression --> RT_Noop : 🤖 evidence missing or contradictory
  RT_Label --> [*] : 🤖 add Regression
  RT_Noop --> [*] : 🤖 noop
}
state "Release-note check" as CRN {
  state CRN_Check; state CRN_Create; state CRN_Find; state CRN_Update
  state CRN_Message <<choice>>
  state CRN_Identical <<choice>>
  state CRN_Needed <<choice>>
  state CRN_Current <<choice>>
  state CRN_Existing <<choice>>
  [*] --> CRN_Check : 👤 PR target events on main
  CRN_Check --> CRN_Message : ⚙️ if: success() || failure()
  CRN_Message --> CRN_Find : ⚙️ generated message is nonempty
  CRN_Message --> [*] : ⚙️ generated message is empty
  CRN_Find --> CRN_Identical : ⚙️ find marker comment by actions bot
  CRN_Identical --> [*] : ⚙️ existing body is identical
  CRN_Identical --> CRN_Needed : ⚙️ body differs or comment absent
  CRN_Needed --> CRN_Current : ⚙️ existing comment or comment needed
  CRN_Needed --> [*] : ⚙️ absent comment and comment not needed
  CRN_Current --> CRN_Existing : ⚙️ head and exemption still match
  CRN_Current --> [*] : ⚙️ stale head or exemption state
  CRN_Existing --> CRN_Update : ⚙️ existing marker comment
  CRN_Existing --> CRN_Create : ⚙️ no marker comment
  CRN_Update --> [*] : 🤖 update comment, suppress API failure
  CRN_Create --> [*] : 🤖 create comment, suppress API failure
}
state "Repository lockdown" as RLC {
  state RLC_Check; state RLC_CreateComment; state RLC_DeleteComment; state RLC_Find; state RLC_Main; state RLC_Release; state RLC_UpdateComment
  state RLC_Create <<choice>>
  state RLC_Update <<choice>>
  state RLC_Delete <<choice>>
  [*] --> RLC_Main : 👤 PR target opened, synchronize, reopened on main
  [*] --> RLC_Release : 👤 PR target opened, synchronize, reopened on release/*
  RLC_Main --> RLC_Check : ⚙️ route main event
  RLC_Release --> RLC_Check : ⚙️ route release event
  RLC_Check --> RLC_Find : ⚙️ check LOCKDOWN, success or failure continues
  RLC_Find --> RLC_Create : ⚙️ find existing bot comment
  RLC_Create --> RLC_CreateComment : ⚙️ no comment and lockdown active
  RLC_Create --> RLC_Update : ⚙️ otherwise
  RLC_CreateComment --> RLC_Update : 🤖 create lockdown comment
  RLC_Update --> RLC_UpdateComment : ⚙️ comment exists and lockdown active
  RLC_Update --> RLC_Delete : ⚙️ otherwise
  RLC_UpdateComment --> RLC_Delete : 🤖 update lockdown comment
  RLC_Delete --> RLC_DeleteComment : ⚙️ comment exists and lockdown inactive
  RLC_Delete --> [*] : ⚙️ otherwise
  RLC_DeleteComment --> [*] : 🤖 delete lockdown comment
}
state "PR validation" as PRV {
  state PRV_Checkout; state PRV_Failure; state PRV_Login; state PRV_Membership; state PRV_Queue; state PRV_Report; state PRV_Request; state PRV_Success
  state PRV_Guard <<choice>>
  state PRV_Result <<choice>>
  state PRV_CheckoutOK <<choice>>
  state PRV_RequestOK <<choice>>
  state PRV_MembershipOK <<choice>>
  state PRV_LoginOK <<choice>>
  [*] --> PRV_Guard : 👤 issue comment created
  PRV_Guard --> PRV_Checkout : ⚙️ dotnet/fsharp PR with /pr-val or /dart
  PRV_Guard --> [*] : ⚙️ guard false
  PRV_Checkout --> PRV_CheckoutOK : ⚙️ checkout trusted default-branch code
  PRV_CheckoutOK --> PRV_Request : ⚙️ success
  PRV_CheckoutOK --> PRV_Report : ⚙️ failure
  PRV_Request --> PRV_RequestOK : ⚙️ validate request and capture revision
  PRV_RequestOK --> PRV_Membership : ⚙️ success
  PRV_RequestOK --> PRV_Report : ⚙️ failure
  PRV_Membership --> PRV_MembershipOK : ⚙️ verify Microsoft membership
  PRV_MembershipOK --> PRV_Login : ⚙️ success
  PRV_MembershipOK --> PRV_Report : ⚙️ failure
  PRV_Login --> PRV_LoginOK : ⚙️ Azure OpenID Connect login
  PRV_LoginOK --> PRV_Queue : ⚙️ success
  PRV_LoginOK --> PRV_Report : ⚙️ failure
  PRV_Queue --> PRV_Result : ⚙️ queue DartLab pipeline
  PRV_Result --> PRV_Success : ⚙️ success
  PRV_Result --> PRV_Failure : ⚙️ failure
  PRV_Success --> PRV_Report : ⚙️ if: success() || failure()
  PRV_Failure --> PRV_Report : ⚙️ if: success() || failure()
  PRV_Report --> [*] : 🤖 report request result
}
```

The `pull_request_target.opened` path in `add_to_project.yml` is dead: all three jobs require `github.event_name != 'pull_request_target'` (L20, L35, L48). Release-note validation rejects stale heads, missing or malformed `VNEXT`, malformed base/head SHAs, responses with 3,000 or more changed files, content URLs outside the expected repository/head, and unreadable release-note files. `NO_RELEASE_NOTES` or localization-bot authorship exempts the PR; the comment step revalidates head SHA and exemption state, reuses an identical bot comment, and suppresses comment API failures because the verdict is informational.

## Reusable and setup utilities

```mermaid
stateDiagram-v2
direction LR
state "Backport" as BP {
  state BP_Call; state BP_Comment; state BP_Schedule
  state BP_Guard <<choice>>
  [*] --> BP_Comment : 👤 issue comment created
  [*] --> BP_Schedule : ⏰ daily cleanup schedule
  BP_Comment --> BP_Guard : ⚙️ route comment event
  BP_Schedule --> BP_Guard : ⚙️ route scheduled event
  BP_Guard --> BP_Call : ⚙️ body contains /backport to or schedule
  BP_Guard --> [*] : ⚙️ comment does not match
  BP_Call --> [*] : ⚙️ delegated job completes
  note right of BP_Call
    Delegates to dotnet/arcade backport-base.yml
    Excludes docs/release-notes/* and eng/common/*
  end note
}
state "Servicing branch flow" as BM {
  state BM_Call; state BM_Main; state BM_Release
  [*] --> BM_Release : ⚙️ push to release/*
  [*] --> BM_Main : ⚙️ push to main
  BM_Release --> BM_Call : ⚙️ route release push
  BM_Main --> BM_Call : ⚙️ route main push
  BM_Call --> [*] : ⚙️ delegated job completes
  note right of BM_Call
    Delegates to dotnet/arcade inter-branch-merge-base.yml
  end note
}
state "Copilot setup steps" as CSS {
  state CSS_Checkout; state CSS_Compiler; state CSS_Dotnet; state CSS_Tools
  [*] --> CSS_Checkout : 👤 workflow_dispatch, inputs none
  CSS_Checkout --> CSS_Dotnet : ⚙️ checkout repository
  CSS_Dotnet --> CSS_Compiler : ⚙️ setup .NET from global.json
  CSS_Compiler --> CSS_Tools : ⚙️ restore compiler build, tolerate failure
  CSS_Tools --> [*] : ⚙️ restore dotnet tools
}
state "Skill validation" as SV {
  state SV_Checkout; state SV_DispatchEvent; state SV_Download; state SV_PREvent; state SV_PushEvent; state SV_Run
  [*] --> SV_PREvent : 👤 PR changes skills, agents, or workflow
  [*] --> SV_PushEvent : ⚙️ push to main changes matching paths
  [*] --> SV_DispatchEvent : 👤 workflow_dispatch, inputs none
  SV_PREvent --> SV_Checkout : ⚙️ route PR event
  SV_PushEvent --> SV_Checkout : ⚙️ route push event
  SV_DispatchEvent --> SV_Checkout : ⚙️ route manual event
  SV_Checkout --> SV_Download : ⚙️ sparse checkout skills and agents
  SV_Download --> SV_Run : ⚙️ download skill-validator nightly
  SV_Run --> [*] : ⚙️ validate skills and agents, summarize failures
}
```

MSBuild review excludes `.git`, `.dotnet`, `obj`, `bin`, `artifacts`, and `packages`, uses case-insensitive extension matching, and stays within 30 minutes by avoiding a full repository build. Skill validation retries the validator download three times, fails if the binary is absent, independently checks whichever of `.github/skills` and `.github/agents` exist, and caps each failure excerpt in the step summary at 200 lines.

## Explicit exclusions

- `build-failure-analysis.md` and `build-failure-analysis-command.md`: the two callers combine local fetch jobs with a large shared analyst and safe-output postprocessing pipeline, including event-specific deduplication, patch validation, and overlapping output actions. Their triggers, shared safeguards, signatures, and import handover remain documented.
- `labelops-flake-fix.md`: the source permits direct manual dispatch but contains no universal pre-create deduplication gate for its issue and pull-request outputs. Its validated inputs, limits, actions, labels, and upstream maintenance deduplication remain documented without inventing a missing guard.
- `regression-pr-shepherd.md`: the source contains a multi-category, per-PR repair loop with review, conflict, five CI subtypes, cross-issue actions, deduplication, and persistent memory. Its triggers and safe-output contract remain captured in the overview, signatures, labels, and handover map.
- `regression-pr-shepherd.md` safeguards include strict label/title/non-draft/same-repository eligibility, a three-PR cap, skipping unchanged Repo Assist work, test-tree-only diffs, verified builds before pushes, one comment per PR, linked-issue-only comment scope, and compact single-file memory.
- `repo-assist-scheduled.md`: the source selects exactly one of three tasks, each with independent issue/PR loops, memory cursors, immediate safe outputs, and a conditional monthly-summary pipeline. It limits substantive issue work to one item, avoids self-replies and duplicate PR/comments, caps test creation at three build/test cycles, applies the 2024-01-01 Task 1 cutoff, reserves ten minutes for the final summary, and wraps Task 2 after 40 minutes. Its triggers and safe-output contract remain captured elsewhere.

## gh-aw safe-output signatures

Universal defaults suppressed below: `target: "*"`, `noop.report-as-issue: false`, and `draft: false`.

| Workflow | Outputs | Max | Key constraints |
|---|---|---|---|
| `agentic-state-machine.md` | `noop`, `create-pull-request` | PR 1 | title `[Agentic State Machine] `; only `.github/docs/**`; protected files allowed |
| `aw-auto-update.md` | `noop`, `create-agent-session` | session 1 | base `main` |
| `build-failure-analysis-command.md` | `add-comment`, `push-to-pull-request-branch`, `create-pull-request-review-comment`, `noop` | 1, 1, 3, 1 | fixed PR; hidden comments; 25 patch files; 64 KiB patch; no-change error; no PR fallback; protected files blocked; reviews bound to head SHA |
| `build-failure-analysis.md` | same as command variant | 1, 1, 3, 1 | fixed PR; hidden comments; 25 patch files; 64 KiB patch; no-change error; no PR fallback; protected files blocked; reviews bound to head SHA |
| `labelops-flake-fix.md` | `create-pull-request`, `add-comment`, `create-issue` | 1 each | title `[LabelOps Flake] `; PR labels `automation`, `Flaky`, `NO_RELEASE_NOTES`; issue labels `Flaky`, `automation`; protected-file fallback |
| `labelops-pr-maintenance.md` | `noop`, `add-comment`, `push-to-pull-request-branch`, `add-labels`, `dispatch-workflow` | 5, 5, 3, 3 | 10,240-byte patch cap; hidden comments; protected files allowed; unsigned commits; label only `AI-needs-CI-fix-input`; dispatch only flake fix |
| `labelops-pr-security-scan.md` | `add-labels`, `add-comment`, `noop` | 11, 1, default | triggering item; 11 allowed labels; hidden older comments; scheduled staging |
| `msbuild-quality-review.md` | `noop`, `create-issue`, `create-pull-request` | 1 issue, 1 PR | `[msbuild-quality] `; labels `automation`, `Area-ProjectsAndBuild`; PR draft; protected-file fallback |
| `regression-pr-shepherd.md` | `noop`, `add-comment`, `push-to-pull-request-branch`, `remove-labels` | 5, 10, 5 | hidden comments; push title `Add regression test: `; label `AI-Issue-Regression-PR`; only test trees; protected-file fallback; remove only `AI-thinks-issue-fixed` |
| `regression-triage.md` | `noop`, `add-labels` | label 1 | add only `Regression`; requires `Needs-Triage` |
| `repo-assist-scheduled.md` | `noop`, `add-comment`, `create-pull-request`, `push-to-pull-request-branch`, `create-issue`, `update-issue`, `add-labels`, `remove-labels` | 10; 10; 4; 4; 1; 30; 10 | hidden comments; exact `[Repo Assist] ` / `Add regression test: ` titles; fixed labels; reviewers; auto-merge; test-only PRs; protected-file fallback |

## Label index

| Label | Type | Added by | Removed by | Read by | Notes |
|---|---|---|---|---|---|
| `Needs-Triage` | imperative | `add_to_project.yml` | — | `regression-triage.md` | Imperative label uses `GITHUB_TOKEN`; triage requires it. |
| `Bug` | filter (read-only) | — | — | Repo Assist | Task 1 limits investigation to open Bug issues. |
| `Regression` | agent-add | `regression-triage.md` | — | — | Added only after regression evidence. |
| `AI-Auto-Resolve-CI` | filter (read-only) | — | — | `labelops-pr-maintenance.md` | Opts a PR into CI repair. |
| `AI-Auto-Resolve-Conflicts` | filter (read-only) | — | — | `labelops-pr-maintenance.md` | Opts a PR into conflict repair. |
| `AI-needs-CI-fix-input` | agent-add | `labelops-pr-maintenance.md` | — | `labelops-pr-maintenance.md` | Blocks repeated CI repair at the same head. |
| `AI-Issue-Regression-PR` | always-applied | Repo Assist; regression shepherd | — | LabelOps maintenance; regression shepherd | Excludes LabelOps and selects shepherd work. |
| `AI-thinks-issue-fixed` | agent-add + agent-remove | Repo Assist | Repo Assist; regression shepherd | Repo Assist; regression shepherd | Drives regression-test verification. |
| `AI-thinks-windows-only` | agent-add + agent-remove | Repo Assist | Repo Assist | Repo Assist | Revisited by Repo Assist Task 3. |
| `NO_RELEASE_NOTES` | always-applied | Repo Assist; flake fix | — | `check_release_notes.yml` | Exempts generated PRs from release-note requirements. |
| `automation` | always-applied | flake fix; MSBuild review; Repo Assist | — | — | Applied to generated issues or PRs. |
| `Flaky` | always-applied | flake fix | — | — | Applied to flake issue and PR. |
| `Area-ProjectsAndBuild` | always-applied | MSBuild review | — | MSBuild review dedup search | Applied to generated issue and PR. |
| `repo-assist` | always-applied | Repo Assist | — | Repo Assist | Applied to activity/issues created by Repo Assist. |
| `AI-Tooling-Check-Bypassed` | agent-add | tooling security scan | — | tooling security scan | Non-fork bypass result. |
| `AI-Tooling-Check-Scanned-Clean` | agent-add | tooling security scan | — | tooling security scan | Fork scan with no warning category. |
| `⚠️ Affects-*` family | agent-add | tooling security scan | — | tooling security scan | 7 labels: Build-Infra, Restore, Agent-Config, Bootstrap, Compiler-Output, Design-Time, Test-Tooling. |
| `⚠️ Suspicious-Prompting`, `⚠️ Scope-Review-Needed` | agent-add | tooling security scan | — | tooling security scan | Fork warning categories. |

<!-- generator-version: 0a4ffb404f199a1f -->
<!-- source-shas: 082b0ce3,0a4ffb40,1bdcfc4d,1f0cb264,36b2b857,5e9a1344,6a61e437,79bd71e8,7da2da49,8ad46878,98d92f32,ab4fdcd5,acf12bdf,aeced464,b5c04ea8,c1a79db2,c5cd7890,cb8e1630,df4ddd7d,e231aea6,ec5fa486, -->
