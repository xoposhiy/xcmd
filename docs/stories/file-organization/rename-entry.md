---
title: "Rename entry"
---

As a user, I want to rename an entry in the file list so that I can change its name
without losing context.

### Implementation decisions

- Use Shift+F6 for inline renaming. While the editor is open, Right clears the text
  selection and places the caret at its end; arrow keys must stay in the editor rather
  than moving the panel cursor.
  Sources: [2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md → Turn 2](../../codex-sessions/2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md#turn-2); [2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md → Turn 4](../../codex-sessions/2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md#turn-4).
