---
title: "Browse history"
---

As a user, I want to open a repository, directory, or file log in a panel so that I can
find relevant commits without changing the checkout.

### Implementation decisions

- Open history in the adjacent panel. For a selected file or directory, include only
  commits that changed that path. Use Ctrl+Alt+L for Log instead of the initial
  Ctrl+Alt+H.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 1](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-1); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 2](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-2); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 3](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-3).

- Keep the log as a dedicated commit list without file icons or Type, Size and Modified
  columns. Remove redundant Back, Diff and Close Log buttons. File-tree views inside a
  commit should use the ordinary panel appearance.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 6](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-6).

- Preserve a usable return location when copying a Git location to the other panel, so
  Escape can still leave it. Do not let a sort shortcut in the log silently alter a
  later snapshot's sort. Empty logs and their status area must describe commits rather
  than meaningless file sizes. These corrections were listed in the review and
  explicitly accepted for repair.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 7](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-7); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 8](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-8).
