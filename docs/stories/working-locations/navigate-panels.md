---
title: "Navigate panels"
---

As a user, I want to move through two directory panels with the keyboard or mouse so
that I can keep source and destination locations in view.

### Implementation decisions

- Use two file panels without panel tabs in the initial interface.
  Source: [2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md → Turn 2](../../codex-sessions/2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md#turn-2).

- Keep `..` at the top of the list and use `Ctrl+PgUp` to go to the parent. On entering
  a folder, select `..` so that another Enter returns to the parent.
  Sources: [2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md → Turn 4](../../codex-sessions/2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md#turn-4); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7).

- On leaving a folder, select that folder in its parent, even when the folder was opened
  from recent locations. A parent transition followed by Enter must return to the same
  folder.
  Source: [2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md → Turn 7](../../codex-sessions/2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md#turn-7).

- Use `Ctrl+\` for the drive root and `` Ctrl+` `` / `Ctrl+ё` for the home directory
  across keyboard layouts.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3).

- In the main file-manager context, Tab switches the active panel and ordinary typing
  starts command-line input. Focus left on another control must not silently change this
  routing.
  Source: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 9](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-9).

- When selecting a drive, return to its last directory in that panel.
  Point Taken #41. Codex session ID `01a20024-3466-7680-b829-784bc0a74a0a`.

- When the main window loses focus, show the current row in the active panel with the
  same faint cursor as an inactive panel.
  Point Taken #134. [Codex turn 1](../../codex-sessions/2026-12-01T09-50-35Z-01a23103-639c-7d00-a233-0f5d454c2f4a.md#turn-1).
