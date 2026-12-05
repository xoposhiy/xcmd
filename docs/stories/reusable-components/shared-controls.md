---
title: "Shared controls"
---

As a developer, I want to compose controls with shared layout, styling, and list
rendering so that I can add workflows without copying presentation mechanics.

### Implementation decisions

- Use the same row navigation and cursor appearance in every list shown in the left
  or right panel. Up and Down move one row. Page Up and Page Down move the current
  row by one visible page and keep it in view. Home and End move to the first and
  last rows. Moving the pointer over a row leaves its appearance and the current
  row unchanged. Use the file panel as the reference for new panel lists.
  Codex session ID 01a1ff87-944f-7732-a1a7-d22762c3e564.

- Use square corners and compact spacing. Keep the inactive panel cursor faint and show
  the active panel with a top indicator rather than a full accent outline. Use
  consistent alignment across corresponding headers and values.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 8](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-8).

- Show Alt access keys by underlining their letters rather than appending shortcut text.
  Give the default confirmation button a distinct color and make it work on Enter; do
  not append `Enter` to its label. Apply the convention across dialogs.
  Sources: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 4](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-4); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 5](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-5).

- Use one design system for list selection and hover states across file panels,
  navigation dialogs and repository file views. A hover state must not look like a
  second active selection.
  Sources: [2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md → Turn 4](../../codex-sessions/2026-11-13T18-38-26-01a1d5fd-3f8e-7402-b55a-278d32e7a21a.md#turn-4); [2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md → Turn 1](../../codex-sessions/2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md#turn-1).

- Use the combined menu/title layout in the main window after trying it in the viewer.
  Keep menus clickable and place feedback actions in the status area.
  Sources: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 4](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-4); [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 5](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-5); [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 6](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-6).
