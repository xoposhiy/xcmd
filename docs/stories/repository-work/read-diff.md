---
title: "Read a Git diff"
---

As a user, I want to view a text diff against HEAD or a commit parent so that I can
understand how content changed.

### Implementation decisions

- F3 on a changed text file in a commit opens the diff. The viewer can switch
  between the diff and the file text. For a deletion, show the parent version
  in text mode. Point Taken #131. Codex session ID 01a22e8e-511f-7d02-9786-3d44887d7f32.

- Compare a changed working file against HEAD, and a file in a commit against that
  commit's parent. For merge commits, use the first parent. Start with a simple text
  diff; a full diff viewer is a separate task. The user accepted these assumptions while
  correcting history filtering.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 1](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-1); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 2](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-2).
