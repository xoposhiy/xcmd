---
title: "Resolve conflicts"
depends_on:
  - transfer-entries
---

As a user, I want to resolve destination conflicts during a transfer so that I can
finish the useful parts of a copy or move.

### Implementation decisions

- Show source and destination details and offer Skip, Rename and Replace, with an
  explicit apply-to-all choice. Merge directory contents. Skip an existing item without
  prompting when its contents and other relevant properties are identical.
  Sources: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 1](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-1); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 2](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-2); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 4](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-4).

- Make Replace all and its apply-to-all choice easy to invoke from the keyboard. Apply
  the same shortcut conventions to comparable operation dialogs.
  Source: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 17](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-17).
