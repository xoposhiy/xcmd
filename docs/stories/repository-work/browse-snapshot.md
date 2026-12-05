---
title: "Browse a commit snapshot"
depends_on:
  - browse-history
---

As a user, I want to enter the full file tree of a commit so that I can inspect the old
version while current files stay unchanged.

### Implementation decisions

- Keep the full repository tree available, including unchanged files. Display it as a
  file panel with a Git column that shows which files changed. The commit list opens
  the changed files by default.
  [Codex turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4) [Codex turn 6](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-6). Point Taken #131. [Codex turn 1](../../codex-sessions/2026-11-30T22-23-28Z-01a22e8e-511f-7d02-9786-3d44887d7f32.md#turn-1).

- Leave per-file modification dates blank in the snapshot. The commit time describes
  the snapshot, not each file.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 7](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-7); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 8](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-8).

### Rejected Decisions

- Open the entire repository tree on Enter from the commit list. Point Taken #131 made
  the changed-file list the default.
  [Codex turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4). Point Taken #131. [Codex turn 1](../../codex-sessions/2026-11-30T22-23-28Z-01a22e8e-511f-7d02-9786-3d44887d7f32.md#turn-1).
