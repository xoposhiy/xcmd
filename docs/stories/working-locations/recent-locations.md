---
title: "Recent locations"
---

As a user, I want to choose a recent or frequently used directory so that I can return
to work without typing its path again.

### Implementation decisions

- Use one dialog for History and Favorites. Alt+Down opens History from the file
  panel. Left and Right switch lists and Tab and Shift+Tab move between controls. Show
  a selection only in the active list.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 8](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-8).

- Share the History list between both panels. Open a selected directory in the panel
  that opened the dialog.
  Point Taken #135. [Codex turn 1](../../codex-sessions/2026-12-02T12-11-42Z-01a236aa-efad-78e0-9b67-54d72e2876b0.md#turn-1).

- Show frequent suggestions in Favorites. Favor useful recent destinations and keep
  drive roots from dominating the suggestions.
  Feedback cd93d0b. [Codex turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7) [Codex turn 8](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-8).

- Add directories to History after an action with their contents, such as moving the
  cursor, marking an entry or opening a viewer. Skip directories that the user only
  passes through.
  Point Taken #138. [Codex turn 1](../../codex-sessions/2026-12-03T06-10-12Z-01a23a86-5838-79b0-8bec-f3a11188e155.md#turn-1).

### Rejected Decisions

- Keep a separate History list for each panel. Point Taken #135 replaced the
  panel-local list with shared history.
  Feedback cd93d0b. Point Taken #135. [Codex turn 1](../../codex-sessions/2026-12-02T12-11-42Z-01a236aa-efad-78e0-9b67-54d72e2876b0.md#turn-1).

- Add each directory to the History list as soon as it opens. Point Taken #138
  replaced this with recording work in a directory.
  Point Taken #135 and #138. [Codex turn 1](../../codex-sessions/2026-12-02T12-11-42Z-01a236aa-efad-78e0-9b67-54d72e2876b0.md#turn-1) [Codex turn 1](../../codex-sessions/2026-12-03T06-10-12Z-01a23a86-5838-79b0-8bec-f3a11188e155.md#turn-1).
