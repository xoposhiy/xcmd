---
title: "Read a Git diff"
---

As a user, I want to view a text diff against HEAD or a commit parent so that I can
understand how content changed.

### Implementation decisions

- Open the diff on F3 for a changed text file in a commit. Let the user switch between
  the diff and the file text. Show the parent version as text for a deleted file.
  Point Taken #131. [Codex turn 1](../../codex-sessions/2026-11-30T22-23-28Z-01a22e8e-511f-7d02-9786-3d44887d7f32.md#turn-1).

- Compare the commit with its parent. For a merge commit, use the first parent.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 1](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-1); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 2](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-2).

### Rejected Decisions

- Start with a simple text diff as a placeholder for a dedicated file viewer. The F3
  viewer now has a diff mode.
  [Codex turn 1](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-1) [Codex turn 2](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-2). Point Taken #131. [Codex turn 1](../../codex-sessions/2026-11-30T22-23-28Z-01a22e8e-511f-7d02-9786-3d44887d7f32.md#turn-1).
