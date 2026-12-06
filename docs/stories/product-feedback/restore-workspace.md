---
title: "Restore workspace"
depends_on:
  - try-local-release
---

As a user-developer, I want Xcmd to restore my workspace after an update so that
I can keep working while trying a new local build.

### Implementation decisions

- Use restart with session restoration for local updates. Preserve both panel paths,
  cursors, marks, sorting, history, scroll positions, column widths and window position,
  restoring the main application window.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 5](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-5); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 6](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-6).

- Reopen separate viewer windows after an automatic update. Restore each file or
  document, reading mode, reading position and window placement. Keep the current
  application's focus during a background update. Reset Quick View and return from
  Git Log to its previous panel state. Restore viewer windows only on automatic
  updates.
  Source: Codex session ID 01a1edc9-75d1-75a0-b89d-0ffcc9a25fe1.
