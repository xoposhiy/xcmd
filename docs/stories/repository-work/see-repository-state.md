---
title: "See Git status"
---

As a user, I want to see the current branch or commit, the local Git status, and
change markers for files and folders so that I can understand the state of my checkout.

### Implementation decisions

- Keep the Git column visible outside a repository too. For a child folder that is a
  repository, show that repository's status in the column.
  Source: [2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md → Turn 1](../../codex-sessions/2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md#turn-1).

- Do not show an ordinary ignored path as untracked. Use a subdued but legible ignored
  marker, and a strong warning for a path that matches ignore rules while already
  tracked or included in the index.
  Sources: [2026-11-13T18-22-08-01a1d5ee-4f2b-77d1-ae0b-fdf502091db3.md → Turn 1](../../codex-sessions/2026-11-13T18-22-08-01a1d5ee-4f2b-77d1-ae0b-fdf502091db3.md#turn-1); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 1](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-1); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 3](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-3).

- Use a gray minus for ignored paths. Use a yellow dot when a folder has
  more than one change type in the same status column.
  Feedback 2e4213d and 3a65f60. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.

- List local branches by the date of their latest commit, newest first. Show the date beside each name.
  Show Git's error if a switch fails. Point Taken #117 and #118.
  Codex session IDs 01a21c45-9e63-7731-8328-f16f9cf3aa48 and 01a21cbb-baea-7440-b09f-1078cbcb722b.

- Show up to four recent local branches above **Other branches…** in the repository actions menu.
  Point Taken #119. Codex session ID 01a21cbf-e56b-7f11-b11a-9104419c700a.

- Keep the branch and change counts inside the repository actions button.
  Point Taken #47 and #63. Codex session ID 01a207d0-dfad-7c01-89a6-e6ae815ea892.
