---
title: "Queue operations"
depends_on:
  - transfer-entries
---

As a user, I want to submit long file operations and inspect progress and results so
that I can keep using the panels while work runs.

### Implementation decisions

- Run long operations in the background, one operation at a time, and queue later
  requests. Capture the source and destination for each operation so later panel
  navigation cannot redirect it. The user accepted this initial sequential queue design.
  Sources: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 1](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-1); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 2](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-2).

- Show the operations panel only for long-running work. Keep its height stable when long
  paths are displayed.
  Source: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 3](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-3).

- Use progress counts with the same unit: count the work before showing completed/total
  values, and show a progress bar and an ETA rather than mixing selected top-level items
  with recursively completed files.
  Source: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 4](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-4).
