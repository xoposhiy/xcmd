---
title: "Command history"
depends_on:
  - run-command
---

As a user, I want to browse matching command history and return to unfinished text so
that I can repeat commands with less typing.

### Implementation decisions

- While the command editor has focus, use Alt+Up and Alt+Down to recall commands. Use
  unmodified Up and Down to return focus to the file panels.
  Source: [2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md → Turn 1](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-1).
