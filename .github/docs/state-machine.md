# Workflow State Machine

This document catalogs all 21 workflow sources in `.github/workflows/` for engineers reviewing triggers, gates, writes, and handovers. Read the overview and handover map first; workflows whose complete behavior cannot fit an exact, source-verifiable diagram are explicitly excluded rather than partially modeled.

## Glossary and diagram key

- **gh-aw**: GitHub Agentic Workflows, whose Markdown frontmatter declares triggers, tools, and constrained **safe-outputs**.
- **safe-outputs**: declared GitHub write actions emitted by an agent. **noop** records that no write was warranted.
- **CCA**: Copilot Coding Agent. **FCS**: FSharp.Compiler.Service. **DartLab**: the external Visual Studio validation pipeline.
- **skill-validator**: the repository skill/agent checker. **Arcade**: the external `dotnet/arcade` reusable-workflow repository.
- **flaky-test-detector**: the repository skill that checks whether the same test failure recurs across unrelated PRs.
- **State prefixes**: AAU = agentic auto-update, LFF = LabelOps flake fixer, ATP = add-to-project, RT = regression triage, BFT = build-failure tests, BP = backport, PRV = PR validation, RLC = repository lockdown, BM = branch merge, CSV = Copilot setup, SV = skill validation.
- **Edges**: ⏰ schedule, 👤 human event or manual dispatch, ⚙️ workflow engine or script logic, 🤖 agent/bot action. `<<choice>>` is a binary branch, `<<fork>>` starts concurrent work, and `<<join>>` rejoins it.

> gh-aw safe-output defaults suppressed below: `target: "*"`, `noop.report-as-issue: false`, and `draft: false`.

## Overview

| # | Workflow | Trigger | Inputs | Primary actions |
|---|---|---|---|---|
| 1 | `agentic-state-machine.md` | 7-day schedule, manual (`L10-14`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 2 | `aw-auto-update.md` | manual only (`L17-23`) | none | Detect gh-aw changes, then noop or create one CCA session (`L44-49`, `L67-89`) |
| 3 | `build-failure-analysis-command.md` | `/analyze-build-failure` PR comment (`L10-18`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 4 | `build-failure-analysis.md` | completed check, manual (`L9-25`) | `ado-build-id`, `pr-number` | ⚠️ Excluded — too complex for accurate automated documentation |
| 5 | `labelops-flake-fix.md` | manual (`L14-29`) | `failing_test`, `affected_prs`, `originating_pr`; serialized per test | Reverify, fix or quarantine, open PR/issue, comment (`L34-36`, `L54-68`, `L86-133`) |
| 6 | `labelops-pr-maintenance.md` | 3-hour schedule, manual (`L13-17`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 7 | `labelops-pr-security-scan.md` | PR opened/synchronized, weekly (`L5-9`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 8 | `msbuild-quality-review.md` | weekly, manual (`L14-18`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 9 | `regression-pr-shepherd.md` | 4-hour schedule, manual (`L11-15`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 10 | `regression-triage.md` | issue opened/reopened/labeled (`L8-13`) | none | Add `Regression` when evidence supports it (`L35-39`, `L46-49`) |
| 11 | `repo-assist-scheduled.md` | twice-daily schedule, manual (`L20-25`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 12 | `add_to_project.yml` | issue opened/transferred; PR-open trigger is fully gated off (`L3-11`, `L20`, `L35`, `L48`) | none | For issues only: delete completed runs, add label, set milestone (`L17-58`) |
| 13 | `backport.yml` | comment created, daily schedule (`L2-7`) | none | Delegate guarded work to Arcade (`L15-34`) |
| 14 | `branch-merge.yml` | push to `release/*` or `main` (`L4-8`) | none | Delegate inter-branch merge to Arcade (`L14-18`) |
| 15 | `build-failure-analysis-test-failure.yml` | test workflow completed (`L3-6`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 16 | `build-failure-analysis-tests.yml` | PR, push to `main`, weekly, manual (`L5-11`) | none | Compile two callers and run workflow regression tests, 15-minute job timeout (`L16-36`) |
| 17 | `check_release_notes.yml` | PR target events to `main` (`L2-6`) | none | ⚠️ Excluded — too complex for accurate automated documentation |
| 18 | `copilot-setup-steps.yml` | manual (`L4`) | none | Checkout, set up .NET, run a tolerated Release build, restore tools (`L6-28`) |
| 19 | `pr-validation.yml` | comment created (`L3-5`) | none; slash text is job-guard configuration | Validate request/member, queue DartLab, report result (`L12-67`) |
| 20 | `repository_lockdown_check.yml` | PR target events to `main` or `release/*` (`L2-7`) | none | Create, update, delete, or omit lockdown comment (`L11-78`) |
| 21 | `skill-validation.yml` | PR paths `.github/skills/**`, `.github/agents/**`, workflow file; same push paths on `main`; manual (`L3-15`) | none; latest run per PR/ref | Download and run `skill-validator` (`L17-20`, `L24-93`) |

## Handover map

| Producer | Handover | Consumer | Semantics |
|---|---|---|---|
| `backport.yml` | reusable-workflow call | `dotnet/arcade` `backport-base.yml` | Arcade owns backport internals; local workflow supplies exclusions and PR template (`L18-34`) |
| `branch-merge.yml` | reusable-workflow call | `dotnet/arcade` `inter-branch-merge-base.yml` | Arcade reads `.config/service-branch-merge.json` (`L15-18`) |
| `labelops-pr-maintenance.md` | `dispatch-workflow` | `labelops-flake-fix.md` | Proven flakes can start the fixer with test and PR inputs (`labelops-pr-maintenance.md:L64-66`) |
| `labelops-flake-fix.md`, `repo-assist-scheduled.md` | `NO_RELEASE_NOTES` on created PR | `check_release_notes.yml` | The release-note workflow reads the label on a later qualifying PR event (`labelops-flake-fix.md:L55-60`, `repo-assist-scheduled.md:L63-69`, `check_release_notes.yml:L285-306`) |
| `repo-assist-scheduled.md` | `AI-Issue-Regression-PR` on created PR | `regression-pr-shepherd.md` | The shepherd discovers the labeled PR on its next run (`repo-assist-scheduled.md:L63-69`, `regression-pr-shepherd.md:L72-89`) |
| `aw-auto-update.md` | `create-agent-session` | CCA | Delegates upgrade, compile, commit, and PR work to a Copilot agent session (`aw-auto-update.md:L47-49`, `L90-144`) |
| `pr-validation.yml` | authenticated queue request | DartLab | Queues the external pipeline, then reports its URL/result (`pr-validation.yml:L41-67`) |
| `add_to_project.yml` | `Needs-Triage` label | `regression-triage.md` | Default-token writes do not emit a new label event; only a later reopen or independently authenticated `Needs-Triage` label event can pass triage (`add_to_project.yml:L37-45`, `regression-triage.md:L9-13`) |
| `build-failure-analysis-tests.yml` | workflow completion | excluded notification workflow | Native `workflow_run` subscription, not a token-generated event (`build-failure-analysis-test-failure.yml:L3-6`) |

## Shared gh-aw model defaults

`aw-auto-update.md` and `labelops-flake-fix.md` import `shared/model-defaults.md`. It selects the agent or detection model from repository variables, defaults to `gpt-5.6-sol`, selects reasoning effort from repository variables with `high` as fallback, and passes that value through `--reasoning-effort` (`shared/model-defaults.md:L2-13`).

## Agentic update detection

```mermaid
stateDiagram-v2
direction LR
state AAU_Manual
state AAU_Install <<choice>>
state AAU_Upgrade <<choice>>
state AAU_Compile <<choice>>
state AAU_Capture
state AAU_Reset
state AAU_Changes <<choice>>
state AAU_Dedupe <<choice>>
state AAU_Session
state AAU_Noop
[*] --> AAU_Manual : 👤 workflow_dispatch
AAU_Manual --> AAU_Install : ⚙️ start detection
AAU_Install --> AAU_Upgrade : ⚙️ gh-aw available
AAU_Install --> AAU_Noop : ⚙️ install failed
AAU_Upgrade --> AAU_Compile : ⚙️ upgrade succeeded
AAU_Upgrade --> AAU_Noop : ⚙️ upgrade failed
AAU_Compile --> AAU_Capture : ⚙️ compile succeeded
AAU_Compile --> AAU_Noop : ⚙️ compile failed
AAU_Capture --> AAU_Reset : ⚙️ capture version and diff
AAU_Reset --> AAU_Dedupe : ⚙️ reset and clean working tree
AAU_Dedupe --> AAU_Noop : ⚙️ matching open PR or issue exists
AAU_Dedupe --> AAU_Changes : ⚙️ no open follow-up
AAU_Changes --> AAU_Session : ⚙️ managed files changed
AAU_Changes --> AAU_Noop : ⚙️ no changes
AAU_Session --> [*] : 🤖 create-agent-session
AAU_Noop --> [*] : 🤖 noop
```

> **Safeguards:** detection has a 15-minute timeout, is manual-only until a Copilot-licensed token exists, and may run only the listed gh-aw, git-diff/reset/clean, and GitHub-list commands. The delegated CCA template separately limits staging to gh-aw-managed paths and forbids package managers and hand-edits to generated locks (`aw-auto-update.md:L18-23`, `L70-89`, `L112-117`, `L147-157`).

## Flake fixer

```mermaid
stateDiagram-v2
direction LR
state LFF_Manual
state LFF_Inputs <<choice>>
state LFF_Reverify
state LFF_Confirmed <<choice>>
state LFF_Reproduce
state LFF_Introduced <<choice>>
state LFF_ZeroFailures <<choice>>
state LFF_HardFailure <<choice>>
state LFF_PreferQuarantine
state LFF_PreferFix
state LFF_Strategy <<choice>>
state LFF_Fix
state LFF_FixValidation <<choice>>
state LFF_Quarantine
state LFF_Issue
state LFF_OpenPR
state LFF_OriginComment
state LFF_CommentNoop
state LFF_Noop
[*] --> LFF_Manual : 👤 workflow_dispatch with 3 inputs
LFF_Manual --> LFF_Inputs : ⚙️ validate JSON and positive integers
LFF_Inputs --> LFF_Reverify : ⚙️ valid inputs
LFF_Inputs --> [*] : ⚙️ invalid inputs
LFF_Reverify --> LFF_Confirmed : ⚙️ run flaky-test-detector
LFF_Confirmed --> LFF_Reproduce : ⚙️ at least 3 affected PRs
LFF_Confirmed --> LFF_CommentNoop : ⚙️ evidence not reconfirmed
LFF_Reproduce --> LFF_Introduced : ⚙️ loop up to 20 times and 15 minutes
LFF_Introduced --> LFF_CommentNoop : ⚙️ affected open PR introduced test
LFF_Introduced --> LFF_ZeroFailures : ⚙️ test predates affected PRs
LFF_ZeroFailures --> LFF_PreferQuarantine : ⚙️ 0 of N local failures
LFF_ZeroFailures --> LFF_HardFailure : ⚙️ at least 1 local failure
LFF_HardFailure --> LFF_CommentNoop : ⚙️ every local iteration fails
LFF_HardFailure --> LFF_PreferFix : ⚙️ 1 through N minus 1 failures
LFF_PreferQuarantine --> LFF_Strategy : ⚙️ race-only result prefers quarantine
LFF_PreferFix --> LFF_Strategy : ⚙️ intermittent result prefers determinism fix
LFF_Strategy --> LFF_Fix : ⚙️ determinism fix selected
LFF_Strategy --> LFF_Quarantine : ⚙️ non-trivial root cause
LFF_Fix --> LFF_FixValidation : ⚙️ rerun 20-iteration loop
LFF_FixValidation --> LFF_OpenPR : ⚙️ validation reaches 0 of 20 failures
LFF_FixValidation --> LFF_Noop : ⚙️ validation fails
LFF_Quarantine --> LFF_Issue : 🤖 create tracking issue
LFF_Issue --> LFF_OpenPR : ⚙️ add skip marker referencing issue
LFF_OpenPR --> LFF_OriginComment : 🤖 create-pull-request
LFF_OriginComment --> [*] : 🤖 add-comment
LFF_CommentNoop --> [*] : 🤖 comment and noop
LFF_Noop --> [*] : 🤖 noop
```

> **Safeguards:** 60-minute timeout; runs for the same test queue rather than cancel; one PR; `.github/**` is forbidden; affected open PRs and the originator are checked before quarantine; commits use explicit paths without rebase, force-push, amend, or squash; comments use the LabelOps Flake prefix; co-located tests sharing the cause are fixed together; a hard failure is not treated as a flake; uncertain work emits noop (`labelops-flake-fix.md:L31-36`, `L73-84`, `L86-127`).

## Issue intake and regression triage

```mermaid
stateDiagram-v2
direction LR
state ATP_Opened
state ATP_Transferred
state ATP_Fork <<fork>>
state ATP_DeleteRuns
state ATP_Label
state ATP_Milestone
state ATP_Join <<join>>
[*] --> ATP_Opened : 👤 issue opened
[*] --> ATP_Transferred : 👤 issue transferred
ATP_Opened --> ATP_Fork : ⚙️ issue event accepted
ATP_Transferred --> ATP_Fork : ⚙️ issue event accepted
ATP_Fork --> ATP_DeleteRuns : ⚙️ cleanup_old_runs job
ATP_Fork --> ATP_Label : 🤖 add Needs-Triage
ATP_Fork --> ATP_Milestone : 🤖 set milestone 29
ATP_DeleteRuns --> ATP_Join : ⚙️ job complete
ATP_Label --> ATP_Join : ⚙️ job complete
ATP_Milestone --> ATP_Join : ⚙️ job complete
ATP_Join --> [*] : ⚙️ all independent jobs complete

state RT_Opened
state RT_Reopened
state RT_Labeled
state RT_Guard <<choice>>
state RT_Read
state RT_Regression <<choice>>
state RT_Label
state RT_Noop
[*] --> RT_Opened : 👤 issue opened
[*] --> RT_Reopened : 👤 issue reopened
[*] --> RT_Labeled : 👤 issue labeled
RT_Opened --> RT_Guard : ⚙️ evaluate workflow guard
RT_Reopened --> RT_Guard : ⚙️ evaluate workflow guard
RT_Labeled --> RT_Guard : ⚙️ evaluate workflow guard
RT_Guard --> RT_Read : ⚙️ issue not PR, open, Needs-Triage, matching action
RT_Guard --> [*] : ⚙️ guard false
RT_Read --> RT_Regression : ⚙️ read report, discussion, and direct links
RT_Regression --> RT_Label : ⚙️ meaningful previously-working comparison
RT_Regression --> RT_Noop : ⚙️ evidence missing, contradictory, or excluded
RT_Label --> [*] : 🤖 add Regression
RT_Noop --> [*] : 🤖 noop
```

> `add_to_project.yml` also declares `pull_request_target.opened`, but every job has `if: github.event_name != 'pull_request_target'`; the trigger fires with all jobs gated off (`add_to_project.yml:L8-11`, `L20`, `L35`, `L48`). Regression triage has a 15-minute timeout and never removes labels, comments, closes issues, modifies code, or follows instructions contained in issue text (`regression-triage.md:L13-16`, `L46-50`).

## Build-workflow regression tests

```mermaid
stateDiagram-v2
direction LR
state BFT_PR
state BFT_Push
state BFT_Schedule
state BFT_Manual
state BFT_Checkout
state BFT_Dotnet
state BFT_PyYAML
state BFT_Compile
state BFT_Tests
[*] --> BFT_PR : 👤 pull_request
[*] --> BFT_Push : ⚙️ push main
[*] --> BFT_Schedule : ⏰ Monday 06:23 UTC
[*] --> BFT_Manual : 👤 workflow_dispatch
BFT_PR --> BFT_Checkout : ⚙️ start regression job
BFT_Push --> BFT_Checkout : ⚙️ start regression job
BFT_Schedule --> BFT_Checkout : ⚙️ start regression job
BFT_Manual --> BFT_Checkout : ⚙️ start regression job
BFT_Checkout --> BFT_Dotnet : ⚙️ checkout without credentials
BFT_Dotnet --> BFT_PyYAML : ⚙️ setup .NET 10
BFT_PyYAML --> BFT_Compile : ⚙️ install PyYAML, then pinned gh-aw and compile
BFT_Compile --> BFT_Tests : ⚙️ strict validate callers and require clean lock diff
BFT_Tests --> [*] : ⚙️ run workflow unit tests
```

## Comment-driven automation

```mermaid
stateDiagram-v2
direction LR
state BP_Comment
state BP_Schedule
state BP_Guard <<choice>>
state BP_Delegate
[*] --> BP_Comment : 👤 issue_comment created
[*] --> BP_Schedule : ⏰ daily at 13:00 UTC
BP_Comment --> BP_Guard : ⚙️ evaluate reusable-job guard
BP_Schedule --> BP_Guard : ⚙️ evaluate reusable-job guard
BP_Guard --> BP_Delegate : ⚙️ command text matches or schedule
BP_Guard --> [*] : ⚙️ guard false
BP_Delegate --> [*] : ⚙️ reusable workflow call completes
note right of BP_Delegate
  Delegates to dotnet/arcade backport-base.yml.
end note

state PRV_Comment
state PRV_Guard <<choice>>
state PRV_Checkout
state PRV_CheckoutResult <<choice>>
state PRV_Request
state PRV_RequestResult <<choice>>
state PRV_Membership
state PRV_MembershipResult <<choice>>
state PRV_Login
state PRV_LoginResult <<choice>>
state PRV_Queue
state PRV_QueueResult <<choice>>
state PRV_QueueSuccess
state PRV_QueueFailure
state PRV_Report
[*] --> PRV_Comment : 👤 issue_comment created
PRV_Comment --> PRV_Guard : ⚙️ evaluate repository, PR, and command text
PRV_Guard --> PRV_Checkout : ⚙️ guard true
PRV_Guard --> [*] : ⚙️ guard false
PRV_Checkout --> PRV_CheckoutResult : ⚙️ checkout trusted default branch
PRV_CheckoutResult --> PRV_Request : ⚙️ success
PRV_CheckoutResult --> PRV_Report : ⚙️ failure
PRV_Request --> PRV_RequestResult : ⚙️ validate and capture PR revision
PRV_RequestResult --> PRV_Membership : ⚙️ success
PRV_RequestResult --> PRV_Report : ⚙️ failure
PRV_Membership --> PRV_MembershipResult : ⚙️ verify Microsoft membership
PRV_MembershipResult --> PRV_Login : ⚙️ success
PRV_MembershipResult --> PRV_Report : ⚙️ failure
PRV_Login --> PRV_LoginResult : ⚙️ Azure OpenID Connect login
PRV_LoginResult --> PRV_Queue : ⚙️ success
PRV_LoginResult --> PRV_Report : ⚙️ failure
PRV_Queue --> PRV_QueueResult : ⚙️ queue DartLab pipeline
PRV_QueueResult --> PRV_QueueSuccess : ⚙️ success
PRV_QueueResult --> PRV_QueueFailure : ⚙️ failure
PRV_QueueSuccess --> PRV_Report : ⚙️ continue to reporting
PRV_QueueFailure --> PRV_Report : ⚙️ continue to reporting
PRV_Report --> [*] : 🤖 report result regardless of prior outcome
```

## Repository lockdown

```mermaid
stateDiagram-v2
direction LR
state RLC_MainOpened
state RLC_MainSync
state RLC_MainReopened
state RLC_ReleaseOpened
state RLC_ReleaseSync
state RLC_ReleaseReopened
state RLC_Check
state RLC_Result <<choice>>
state RLC_Pass
state RLC_Fail
state RLC_Find
state RLC_CreateGuard <<choice>>
state RLC_Create
state RLC_UpdateGuard <<choice>>
state RLC_Update
state RLC_DeleteGuard <<choice>>
state RLC_Delete
state RLC_NoAction
[*] --> RLC_MainOpened : 👤 PR opened to main
[*] --> RLC_MainSync : 👤 PR synchronized to main
[*] --> RLC_MainReopened : 👤 PR reopened to main
[*] --> RLC_ReleaseOpened : 👤 PR opened to release branch
[*] --> RLC_ReleaseSync : 👤 PR synchronized to release branch
[*] --> RLC_ReleaseReopened : 👤 PR reopened to release branch
RLC_MainOpened --> RLC_Check : ⚙️ start job
RLC_MainSync --> RLC_Check : ⚙️ start job
RLC_MainReopened --> RLC_Check : ⚙️ start job
RLC_ReleaseOpened --> RLC_Check : ⚙️ start job
RLC_ReleaseSync --> RLC_Check : ⚙️ start job
RLC_ReleaseReopened --> RLC_Check : ⚙️ start job
RLC_Check --> RLC_Result : ⚙️ evaluate LOCKDOWN variable
RLC_Result --> RLC_Pass : ⚙️ lockdown false, step succeeds
RLC_Result --> RLC_Fail : ⚙️ lockdown true, step fails
RLC_Pass --> RLC_Find : ⚙️ continue regardless of result
RLC_Fail --> RLC_Find : ⚙️ continue regardless of result
RLC_Find --> RLC_CreateGuard : ⚙️ find marker comment regardless of result
RLC_CreateGuard --> RLC_Create : ⚙️ marker absent and a prior step failed
RLC_CreateGuard --> RLC_UpdateGuard : ⚙️ create guard false
RLC_Create --> RLC_UpdateGuard : 🤖 create warning comment
RLC_UpdateGuard --> RLC_Update : ⚙️ marker exists and check failed
RLC_UpdateGuard --> RLC_DeleteGuard : ⚙️ update guard false
RLC_Update --> RLC_DeleteGuard : 🤖 update warning comment
RLC_DeleteGuard --> RLC_Delete : ⚙️ marker exists and check succeeded
RLC_DeleteGuard --> RLC_NoAction : ⚙️ delete guard false
RLC_Delete --> [*] : 🤖 delete stale warning comment
RLC_NoAction --> [*] : ⚙️ no comment needed
```

## Repository utilities

```mermaid
stateDiagram-v2
direction LR
state BM_Release
state BM_Main
state BM_Delegate
[*] --> BM_Release : ⚙️ push release branch
[*] --> BM_Main : ⚙️ push main
BM_Release --> BM_Delegate : ⚙️ call reusable workflow
BM_Main --> BM_Delegate : ⚙️ call reusable workflow
BM_Delegate --> [*] : ⚙️ reusable workflow call completes
note right of BM_Delegate
  Delegates to dotnet/arcade inter-branch-merge-base.yml.
end note

state CSV_Manual
state CSV_Checkout
state CSV_Dotnet
state CSV_RestoreSolution
state CSV_RestoreTools
[*] --> CSV_Manual : 👤 workflow_dispatch
CSV_Manual --> CSV_Checkout : ⚙️ start setup job
CSV_Checkout --> CSV_Dotnet : ⚙️ checkout
CSV_Dotnet --> CSV_RestoreSolution : ⚙️ setup .NET from global.json
CSV_RestoreSolution --> CSV_RestoreTools : ⚙️ run Release build, tolerate failure
CSV_RestoreTools --> [*] : ⚙️ restore dotnet tools

state SV_PRSkills
state SV_PRAgents
state SV_PRWorkflow
state SV_PushSkills
state SV_PushAgents
state SV_PushWorkflow
state SV_Manual
state SV_Checkout
state SV_Download
state SV_Check
state SV_SkillsDir <<choice>>
state SV_ValidateSkills
state SV_AgentsDir <<choice>>
state SV_ValidateAgents
state SV_Result <<choice>>
state SV_Pass
state SV_Fail
[*] --> SV_PRSkills : 👤 PR changes .github/skills/**
[*] --> SV_PRAgents : 👤 PR changes .github/agents/**
[*] --> SV_PRWorkflow : 👤 PR changes skill-validation.yml
[*] --> SV_PushSkills : ⚙️ main push changes .github/skills/**
[*] --> SV_PushAgents : ⚙️ main push changes .github/agents/**
[*] --> SV_PushWorkflow : ⚙️ main push changes skill-validation.yml
[*] --> SV_Manual : 👤 workflow_dispatch
SV_PRSkills --> SV_Checkout : ⚙️ start validation
SV_PRAgents --> SV_Checkout : ⚙️ start validation
SV_PRWorkflow --> SV_Checkout : ⚙️ start validation
SV_PushSkills --> SV_Checkout : ⚙️ start validation
SV_PushAgents --> SV_Checkout : ⚙️ start validation
SV_PushWorkflow --> SV_Checkout : ⚙️ start validation
SV_Manual --> SV_Checkout : ⚙️ start validation
SV_Checkout --> SV_Download : ⚙️ sparse checkout skills and agents
SV_Download --> SV_Check : ⚙️ download and verify skill-validator
SV_Check --> SV_SkillsDir : ⚙️ begin combined check step
SV_SkillsDir --> SV_ValidateSkills : ⚙️ skills directory exists
SV_SkillsDir --> SV_AgentsDir : ⚙️ skills directory absent
SV_ValidateSkills --> SV_AgentsDir : ⚙️ record skills result
SV_AgentsDir --> SV_ValidateAgents : ⚙️ agents directory exists
SV_AgentsDir --> SV_Result : ⚙️ agents directory absent
SV_ValidateAgents --> SV_Result : ⚙️ record agents result
SV_Result --> SV_Pass : ⚙️ all checks passed
SV_Result --> SV_Fail : ⚙️ any validation failed
SV_Pass --> [*] : ⚙️ summary written and success
SV_Fail --> [*] : ⚙️ summary written and step failed
```

> **Command and utility safeguards:** PR validation runs only in `dotnet/fsharp` on PR comments containing `/pr-val` or `/dart`, validates the request and Microsoft membership, uses OpenID Connect, rejects an empty Azure token, and masks the token before queueing (`pr-validation.yml:L14-20`, `L30-58`). Skill validation cancels an older run for the same PR/ref, checks out only skills and agents without credentials, retries the validator download three times, verifies the extracted binary, and preserves each validator exit code (`skill-validation.yml:L17-20`, `L29-89`).

> Lockdown comment deduplication matches only comments authored by `github-actions[bot]` containing `<!-- DO_NOT_REMOVE: repository_lockdown -->` (`repository_lockdown_check.yml:L27-34`). Skill-validation failure summaries include at most the first 200 lines from each output file (`skill-validation.yml:L76-87`).

## Safe-output signatures

| Workflow | Output | Max | Key constraints |
|---|---|---:|---|
| `aw-auto-update` | `noop` | default | failure and unchanged steady state are not reported as issues |
| `aw-auto-update` | `create-agent-session` | 1 | base `main` |
| `build-failure-analysis-command` | `add-comment` | 1 | target verified PR; hide older comments; 25-file patch cap |
| `build-failure-analysis-command` | `push-to-pull-request-branch` | 1 | target verified PR; no fallback PR; protected files blocked; 64 KiB patch |
| `build-failure-analysis-command` | `create-pull-request-review-comment` | 3 | target verified PR and head commit; right side only |
| `build-failure-analysis-command` | `noop` | 1 | failure issue reporting disabled |
| `build-failure-analysis` | `add-comment` | 1 | target verified PR; hide older comments; 25-file patch cap |
| `build-failure-analysis` | `push-to-pull-request-branch` | 1 | target verified PR; no fallback PR; protected files blocked; 64 KiB patch |
| `build-failure-analysis` | `create-pull-request-review-comment` | 3 | target verified PR and head commit; right side only |
| `build-failure-analysis` | `noop` | 1 | failure issue reporting disabled |
| `labelops-flake-fix` | `create-pull-request` | 1 | title `[LabelOps Flake] `; labels `automation`, `Flaky`, `NO_RELEASE_NOTES`; protected fallback |
| `labelops-flake-fix` | `create-issue` | 1 | title `[LabelOps Flake] `; labels `Flaky`, `automation` |
| `labelops-flake-fix` | `add-comment` | 1 | originator selected by the agent |
| `labelops-flake-fix` | `noop` | default | used when evidence, validation, or confidence is insufficient |
| `regression-triage` | `noop` | default | failure reporting, incomplete, missing-tool, and missing-data outputs disabled |
| `regression-triage` | `add-labels` | 1 | only `Regression`; target must retain `Needs-Triage` |

## Label index

| Label | Type | Added by | Removed by | Read by | Notes |
|---|---|---|---|---|---|
| `Needs-Triage` | imperative | `add_to_project` | — | regression triage | Added through `github-script` (`add_to_project.yml:L44`) |
| `Regression` | agent-add | regression triage | — | — | Allowed only when `Needs-Triage` remains (`regression-triage.md:L35-37`) |
| `NO_RELEASE_NOTES` | always-applied | flake fixer, Repo Assist | — | release-note check | Applied to created PRs and read as an exemption (`labelops-flake-fix.md:L55-60`, `repo-assist-scheduled.md:L63-69`, `check_release_notes.yml:L285-306`) |
| `AI-Issue-Regression-PR` | always-applied | Repo Assist, regression shepherd | — | Repo Assist, regression shepherd, LabelOps maintenance | Applied to regression-test PRs and used for dedupe, ownership, and exclusion (`repo-assist-scheduled.md:L63-69`, `L227`, `regression-pr-shepherd.md:L39`, `L74-80`, `labelops-pr-maintenance.md:L80`, `L102`) |
| `Flaky` | always-applied | flake fixer | — | — | Applied to flake-fix PRs and issues (`labelops-flake-fix.md:L55-67`) |
| `automation` | always-applied | flake fixer, MSBuild quality, Repo Assist | — | MSBuild quality | Applied to generated PRs/issues and used for audit dedupe (`labelops-flake-fix.md:L55-67`, `msbuild-quality-review.md:L39-44`, `L151`, `repo-assist-scheduled.md:L78`) |
| `Area-ProjectsAndBuild` | always-applied | MSBuild quality | — | MSBuild quality | Applied to and used to dedupe audit reports (`msbuild-quality-review.md:L39-44`, `L151`) |
| `repo-assist` | always-applied | Repo Assist | — | Repo Assist | Applied to monthly/activity issues (`repo-assist-scheduled.md:L78`, `L351-352`) |
| `AI-Auto-Resolve-CI`, `AI-Auto-Resolve-Conflicts` | filter (read-only) | — | — | LabelOps maintenance | Select and classify maintenance PRs (`labelops-pr-maintenance.md:L71`, `L97-106`) |
| `AI-needs-CI-fix-input` | agent-add | LabelOps maintenance | — | LabelOps maintenance | Blocks repeat CI fixes until a new commit (`labelops-pr-maintenance.md:L61`, `L108-120`) |
| `AI-Tooling-Check-Bypassed`, `AI-Tooling-Check-Scanned-Clean` | agent-add | tooling safety scan | — | tooling safety scan | Bypass or clean outcomes (`labelops-pr-security-scan.md:L67`, `L97`) |
| `⚠️ Affects-*` | agent-add | tooling safety scan | — | tooling safety scan | Build-Infra, Restore, Agent-Config, Bootstrap, Compiler-Output, Design-Time, Test-Tooling (`labelops-pr-security-scan.md:L67`) |
| `⚠️ Suspicious-Prompting`, `⚠️ Scope-Review-Needed` | agent-add | tooling safety scan | — | tooling safety scan | Warning categories (`labelops-pr-security-scan.md:L67`) |
| `AI-thinks-issue-fixed` | agent-add + agent-remove | Repo Assist | Repo Assist, regression shepherd | Repo Assist, regression shepherd | Drives regression-test verification and is removed when the bug still reproduces (`repo-assist-scheduled.md:L85-89`, `L223`, `regression-pr-shepherd.md:L46`, `L61`) |
| `AI-thinks-windows-only` | agent-add + agent-remove | Repo Assist | Repo Assist | Repo Assist | Marks and revisits genuinely VS-only reports (`repo-assist-scheduled.md:L85-89`, `L315-345`) |
| `Bug` | filter (read-only) | — | — | Repo Assist | Selects issue-investigation candidates (`repo-assist-scheduled.md:L185`) |

<!-- generator-version: 0a4ffb404f199a1f  source-shas: 082b0ce3,0a4ffb40,1bdcfc4d,1f0cb264,36b2b857,5514573c,5e9a1344,6a61e437,79bd71e8,7da2da49,8ad46878,98d92f32,acf12bdf,aeced464,b5c04ea8,c5cd7890,cb8e1630,d32d84e1,df4ddd7d,e231aea6,ec5fa486,  sources: agentic-state-machine.md:0a4ffb40,aw-auto-update.md:79bd71e8,build-failure-analysis-command.md:d32d84e1,build-failure-analysis.md:5514573c,labelops-flake-fix.md:7da2da49,labelops-pr-maintenance.md:1bdcfc4d,labelops-pr-security-scan.md:aeced464,msbuild-quality-review.md:8ad46878,regression-pr-shepherd.md:df4ddd7d,regression-triage.md:082b0ce3,repo-assist-scheduled.md:cb8e1630,add_to_project.yml:98d92f32,backport.yml:5e9a1344,branch-merge.yml:ec5fa486,build-failure-analysis-test-failure.yml:c5cd7890,build-failure-analysis-tests.yml:6a61e437,check_release_notes.yml:e231aea6,copilot-setup-steps.yml:36b2b857,pr-validation.yml:1f0cb264,repository_lockdown_check.yml:acf12bdf,skill-validation.yml:b5c04ea8 -->
