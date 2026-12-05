---
title: "Recent locations"
---

As a user, I want to choose a recent or frequently used directory so that I can return
to work without typing its path again.

### Implementation decisions

- Use one navigation dialog with recent locations, frequent suggestions and favorites.
  Alt+Down opens it; Left and Right switch lists, and Tab / Shift+Tab visit the controls
  in order. Only the active list shows an active selection.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 8](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-8).

- Show directories visited in either panel in the History list. Open the selected
  directory in the panel that opened the list.
  Point Taken #135. Codex session ID 01a236aa-efad-78e0-9b67-54d72e2876b0.

- Frequent suggestions should favor useful recent destinations rather than raw visit
  totals. Drive roots must not dominate the list. The user left the exact ranking method
  to the agent.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 8](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-8).
