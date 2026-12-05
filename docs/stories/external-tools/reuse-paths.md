---
title: "Reuse paths"
---

As a user, I want to insert the current name or path into a command or copy the full
path so that I can pass the intended file to another tool accurately.

### Implementation decisions

- Keep Ctrl+Enter and Ctrl+Shift+Enter for inserting the current name and full path into
  the command line. Reassign Ctrl+Shift+C from copying a path to comparing the two panel
  files; path copying remains available through insertion followed by Ctrl+C.
  Sources: [2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md → Turn 1](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-1); [2026-11-17T17-36-47-01a1ea5e-3e16-7541-a79e-cf1f44a6ebc4.md → Turn 2](../../codex-sessions/2026-11-17T17-36-47-01a1ea5e-3e16-7541-a79e-cf1f44a6ebc4.md#turn-2); [2026-11-17T17-36-47-01a1ea5e-3e16-7541-a79e-cf1f44a6ebc4.md → Turn 3](../../codex-sessions/2026-11-17T17-36-47-01a1ea5e-3e16-7541-a79e-cf1f44a6ebc4.md#turn-3).
