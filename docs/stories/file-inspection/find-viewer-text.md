---
title: "Find viewer text"
depends_on:
  - open-viewers
---

As a user, I want to find literal text and move to the next or previous match so that I
can reach relevant content beyond the visible page.

### Implementation decisions

- Start incremental viewer search with Alt and letters. Ordinary typing leaves the
  viewer in reading mode.
  Source: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 3](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-3).

- Reuse the last search text across files so F3 can continue the same search in another
  viewer. Select that text when opening Find so typing replaces it immediately.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3).

### Rejected Decisions

- Start searching as soon as the user types an unmodified letter. The user chose Alt
  plus a letter instead.
  [Codex turn 1](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-1) [Codex turn 3](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-3).
