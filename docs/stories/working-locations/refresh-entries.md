---
title: "Refresh entries"
depends_on:
  - navigate-panels
---

As a user, I want to refresh directory contents while keeping cursor, marks, and edits
stable so that I can work with files also changed by other programs.

### Implementation decisions

- Refresh directory contents automatically during normal use; users should not need a
  manual refresh for ordinary filesystem changes.
  Source: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7).
