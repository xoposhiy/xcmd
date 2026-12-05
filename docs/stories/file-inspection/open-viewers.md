---
title: "Open file viewers"
---

As a user, I want to open one or more viewers and move through the displayed file list
so that I can read files while the panels remain usable.

### Implementation decisions

- Keep viewers non-modal and allow several files to be open at once while the main file
  panels remain usable.
  Source: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 4](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-4).

- Make file contents the main surface. Put less frequent actions in menus and shortcuts
  instead of permanent toolbars and onboarding text. Merge the menu with the title bar,
  remove the accent border around content and separate the status bar lightly from the
  text.
  Sources: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 2](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-2); [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 4](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-4); [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 6](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-6).

- Let users move the caret and select text in the read-only viewer. Ctrl+C copies
  the selection. Home and End move within the current line. Ctrl+Home and Ctrl+End
  go to the file boundaries.
  Feedback f727b48. Codex session ID 01a1ef9b-ff1b-7082-83cc-e211650ce3de.
