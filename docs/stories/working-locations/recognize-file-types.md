---
title: "Recognize file types"
depends_on:
  - navigate-panels
---

As a user, I want to recognize file types by color so that I can scan the file list quickly.

### Implementation decisions

- Keep file-type categories and their color mapping in configuration. Distinguish text,
  source code and executables. Treat `.sh` and `.ps1` scripts as source code.
  Source: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 8](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-8).

- Apply file-type colors to the Type column. Keep ordinary file names neutral and use
  gray for Git-ignored names in unselected, unmarked rows.
  Sources: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 4](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-4); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 5](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-5); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 6](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-6).

### Rejected Decisions

- Color file names by file type. Move the type color to the Type column and use
  neutral file names.
  [Codex turn 4](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-4) [Codex turn 5](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-5) [Codex turn 6](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-6).
