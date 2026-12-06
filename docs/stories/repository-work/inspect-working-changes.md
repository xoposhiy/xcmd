---
title: "Inspect working changes"
depends_on:
  - browse-history
---

As a user, I want to open a scoped list of staged, working, and untracked changes so
that I can inspect current work as a focused read-only view.

### Implementation decisions

- Use Ctrl+Left or Ctrl+Right on a folder in a Git view to open that folder
  on disk in the other panel. For a file, open its parent folder and select
  the file. Keep focus in the Git panel. Point Taken #114.
  Codex session ID 01a214c8-6de9-7aa3-9350-5e9cd9dd2bd6.

- Show an uncommitted Working tree entry in history when local changes exist. F3 on that
  entry lists changes within the directory or file scope from which history was opened,
  not the whole repository by default.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 3](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-3); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4).

- Keep the Working tree panel and its F3 report consistent about refresh state; do not
  silently show an old panel alongside a fresh report. The user accepted the review
  finding.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 7](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-7); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 8](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-8).
