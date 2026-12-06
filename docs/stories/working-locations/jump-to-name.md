---
title: "Jump to a name"
depends_on:
  - navigate-panels
---

As a user, I want to type part of a visible name and cycle matches so that I can reach
an entry without scrolling through the list.

### Implementation decisions

- Start name search with Alt and a letter. After Alt is released, further letters extend
  the query. Reject a new character when it would leave no match.
  Source: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7).

- Match text anywhere in a name. Prefer the match at the earliest position in the name,
  then the first matching entry in panel order.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 4](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-4).

- Highlight the matching part of the name. While a query is active, use Up and Down to
  visit matching entries. Clear the query on Escape, Tab or another shortcut.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 5](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-5).

### Rejected Decisions

- End name search on any cursor movement. Up and Down now move between matches while
  the query is active.
  [Codex turn 4](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-4) [Codex turn 5](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-5).
