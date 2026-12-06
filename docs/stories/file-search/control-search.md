---
title: "Control search"
depends_on:
  - find-files
---

As a user, I want to stop a search, revise its query, and reuse earlier queries so that
I can explore step by step without unclear background changes.

### Implementation decisions

- Keep one non-modal search window that does not stay above or block the main window.
  Alt+F7 returns to the existing search window.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 4](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-4).

- Provide separate query histories for the name and content fields, opened with
  Alt+Down. Up/Down and Alt+F / Alt+T switch between the fields.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3).

- Changing query options must not discard existing results. While a search runs, Search
  restarts it with the new settings only when something changed. Enter starts the search
  rather than toggling the focused option.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3).

- After starting a search, move focus to the results. Up from the top result returns to
  the containing-text field, and Down from that field moves to results. Position the
  Search action so it clearly applies to both input fields and all options.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 5](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-5).
