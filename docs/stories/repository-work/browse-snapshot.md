---
title: "Browse a commit snapshot"
depends_on:
  - browse-history
---

As a user, I want to enter the full file tree of a commit so that I can inspect the old
version while current files stay unchanged.

### Implementation decisions

- Keep the full repository tree available, including unchanged files. Retain a
  Git column showing what changed, and use the same row, cursor, hover and header
  behavior as ordinary folders.
  Source: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4).

- Do not present the commit timestamp as the last-modified time of every file. Leave
  per-file dates unknown or label a shown timestamp explicitly as the snapshot date. The
  user accepted the review correction without choosing between those two
  representations.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 7](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-7); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 8](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-8).
