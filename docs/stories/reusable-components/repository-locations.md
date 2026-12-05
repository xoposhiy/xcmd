---
title: "Repository locations"
---

As a developer, I want to read scoped logs, trees, changes, and messages through a read-
only filesystem so that I can reuse panel navigation for repository history.

### Implementation decisions

- Render commit trees through the existing virtual-filesystem interface instead of
  building a separate custom file-tree implementation.
  Source: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4).
