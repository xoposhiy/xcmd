---
title: "Repository documents"
depends_on:
  - reusable-file-viewer
---

As a developer, I want to present repository contents and changes in the existing viewer
so that I can reuse inspection workflows while preserving their origin and read-only
state.

### Implementation decisions

- Preserve the source path, commit identity and read-only state when showing historical
  files in the viewer. Keep external-editor/copy messages and command availability
  consistent with that state. The user accepted these corrections from the Git review.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 7](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-7); [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 8](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-8).
