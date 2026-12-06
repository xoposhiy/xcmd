---
title: "Inspect search scope"
depends_on:
  - find-files
---

As a user, I want to see skipped paths and failures and choose further locations to
search so that I can judge whether the result set is sufficient.

### Implementation decisions

- Explain skipped locations rather than hiding them. Show a count when available and
  show the action to search skipped locations only when there are such locations. Use
  consistent `skipped` terminology across the status, list and action.
  Sources: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 4](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-4).

- Use a compact table for skipped paths: a short reason, the affected path and the
  specific ignore rule source where applicable. Double-clicking a skipped location
  starts a search there.
  Sources: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 4](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-4); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 5](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-5).

- Show search failures as compact rows with a short reason, file path and explanation.
  Avoid raw implementation-limit messages and repeated explanatory text in every row.
  Sources: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 5](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-5).
