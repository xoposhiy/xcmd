---
title: "Open other panel"
---

As a user, I want to show the current folder or the selected folder in the other panel
so that I can prepare a destination while my source stays active.

### Implementation decisions

- Use `Ctrl+Left` and `Ctrl+Right` to open the folder under the cursor in the other
  panel. If the cursor is on a file, use the current folder instead. The user selected
  this option explicitly.
  Source: [2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md → Turn 2](../../codex-sessions/2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md#turn-2).
