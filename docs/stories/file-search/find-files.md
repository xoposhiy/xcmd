---
title: "Find files"
---

As a user, I want to search below a location using a name fragment, whole name, or mask
so that I can find files whose exact locations I do not know.

### Implementation decisions

- Keep the initial search focused on names and contents. Support both a name fragment
  and a whole-name pattern; place the whole-name control next to the file-name field.
  Defer advanced date and size filters.
  Sources: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 1](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-1); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 4](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-4); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 5](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-5).
