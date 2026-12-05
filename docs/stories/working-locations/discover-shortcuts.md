---
title: "Discover shortcuts"
---

As a user, I want to see the main shortcuts for the current context so that I can find
the next action without opening a menu.

### Implementation decisions

- Separate shortcut hints clearly. Omit routine navigation hints such as Tab, Enter,
  Escape and cursor keys from persistent help; retain useful commands without filling
  the interface with onboarding text.
  Sources: [2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md → Turn 1](../../codex-sessions/2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md#turn-1); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 4](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-4); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 7](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-7).
- Open keyboard help in the opposite panel with Ctrl+H. Close it with Escape.
  Remove the bottom shortcut strip. Group shortcuts and features by topic and
  use larger descriptions that are easy to read. Point Taken #122.
  Codex session ID 01a22b7e-6476-7531-9625-4d3165fa148e.
- Show the shortcuts in one scrollable list. Focus the search field when help
  opens and filter all sections as the user types. Group related commands into
  sections of about ten entries when that fits the subject. Combine related
  keys, name the Shift selection keys, and omit basic cursor movement and
  menu-only entries. Point Taken #122.
  Codex session ID 01a22b7e-6476-7531-9625-4d3165fa148e.
- From keyboard help, Tab closes help and focuses the panel it covered.
  Escape returns focus to the control that opened help. Point Taken #122.
  Codex session ID 01a22b7e-6476-7531-9625-4d3165fa148e.
