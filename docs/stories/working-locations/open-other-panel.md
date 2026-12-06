---
title: "Open other panel"
depends_on:
  - navigate-panels
---

As a user, I want to show the current folder or the selected folder in the other panel
so that I can prepare a destination while my source stays active.

### Implementation decisions

- In a file panel, use `Ctrl+Left` and `Ctrl+Right` to open the folder under the
  cursor in the other panel. If the cursor is on a file, use the current folder.
  Source: [2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md → Turn 2](../../codex-sessions/2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md#turn-2).
