---
title: "Read commit message"
depends_on:
  - browse-history
---

As a user, I want to read the selected commit message beside its files or log entry so
that I can understand the reason for a change.

### Implementation decisions

- Show the full message below the currently selected log entry. Keep that message area
  when entering a commit so its identity remains visible while browsing files.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 5](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-5); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 6](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-6).

- F3 on a commit shows its message and changed-file list. Viewer navigation such as
  PageDown must not move the selected commit behind the viewer.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 1](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-1); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 2](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-2); [2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md → Turn 1](../../codex-sessions/2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md#turn-1).
