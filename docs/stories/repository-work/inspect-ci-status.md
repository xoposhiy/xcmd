---
title: "Inspect CI status"
depends_on:
  - see-repository-state
---

As a user, I want to see the CI status so that I know whether the checks have passed.

### Implementation decisions

- Show CI status beside the repository actions button. Point Taken #47 and #63.
  Codex session ID 01a207d0-dfad-7c01-89a6-e6ae815ea892.

- Open the GitHub Actions run in the browser when the user clicks a CI status
  that has a run. Point Taken #108. Codex session ID 01a2119b-2123-7ae0-9960-7c2cdd4e3ad0.

- Show workflow results when the remote repository has GitHub Actions workflows. Use
  the result for the current upstream commit and show unknown if the upstream commit
  changed and has no result yet.
  Point Taken #33 and #44. Codex session IDs `01a20024-3466-7680-b829-784bc0a74a0a` and
  `01a200b8-2ada-7f61-8661-d15858359800`.
