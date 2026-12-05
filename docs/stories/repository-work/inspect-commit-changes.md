---
title: "Inspect commit changes"
depends_on:
  - browse-history
---

As a user, I want to open the changed-file list and read deleted content so that I can
inspect what a commit actually changed.

### Implementation decisions

- Enter on a commit lists its added, modified and deleted files.
  Point Taken #131. [Codex turn 1](../../codex-sessions/2026-11-30T22-23-28Z-01a22e8e-511f-7d02-9786-3d44887d7f32.md#turn-1).

- F3 on the `..` entry in the full snapshot opens the changed-file list. Keep deleted
  entries accessible for comparison.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 7](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-7); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 8](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-8).
