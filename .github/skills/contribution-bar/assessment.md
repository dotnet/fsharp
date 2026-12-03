# Assessing an issue or PR

This page is for maintainers and their review agents. It uses the decision tree in [SKILL.md](https://github.com/dotnet/fsharp/blob/main/.github/skills/contribution-bar/SKILL.md).

Give three parts: the merit result, the description result, and notes for code review. Look for links in the title, the description, the linked issues, and the release notes.

### Merit result

Select the first result that applies. Give the reason in one sentence, with the step of the tree.

| Result | When |
|---|---|
| Belongs in another repository | All of the change belongs to another owner (step 1). |
| Needs a language suggestion | Step 4 applies, and the PR links no approved suggestion that covers the change. |
| Needs an RFC or RFC amendment | Step 4 applies and the PR links a suggestion, but no RFC or amendment, draft or approved, covers the change. |
| Needs a design discussion | Step 5 applies, and the PR shows no design issue and no maintainer agreement. |
| Benefit does not justify the change | The change itself does not justify its risk or cost (step 3 or step 6). For example, a large style change without agreement, or a complex fix with no known affected users and no discussion. |
| Needs a language version check | A language change (step 4), or a fix that gives a new error on existing code (step 3), is not behind a language version check. Or a fix that gives a new warning on existing code is neither behind a language version check nor opt-in. |
| Needs to be split | The change is worth doing, but the PR mixes unrelated changes, or it is much larger than the benefit needs. |
| Needs more evidence | Required evidence from step 6 is missing. Or a change to long-standing behavior (step 3) has no maintainer decision. |
| Needs tests | A change in how the compiler treats user code, or in what FSharp.Core returns, has no test, and none of the exceptions in the Tests check applies. |
| Needs a different target branch | The PR targets a release or servicing branch, but it does not meet the Target branch check. |
| Ready for code review | None of the above. |

Do not select a result because of a fact that you cannot verify, such as the approval status of a linked suggestion. Report it in the notes for code review.

### Description result

| Result | When |
|---|---|
| Needs a clearer description | The description and its links do not state the problem. Or the description goes through the changed files, functions, or line numbers. Or most of it explains internal mechanics instead of the problem and the visible behavior. |
| Clear | None of the above. A short description is not a defect. Short test results are not a defect. |

### Notes for code review

List items for the code reviewer: an RFC that is still a draft, a trade-off between two costs, missing release notes, a breaking change that the release notes do not record, a breaking change to a public compiler service signature (it needs an overload or a maintainer decision before merge), tests that do not show the change, and facts that you could not verify. These items do not change the merit result. The code review starts after "Ready for code review", for example with the [expert-reviewer agent](https://github.com/dotnet/fsharp/blob/main/.github/agents/expert-reviewer.md).
