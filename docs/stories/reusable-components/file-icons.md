---
title: "File icons"
---

As a developer, I want to resolve system icons with bounded caching and correct native
ownership so that I can show recognizable files without blocking list rendering.

### Implementation decisions

- Use system file and folder icons at their correct native display size. Avoid scaling
  them to a blurry intermediate size; adjust row and font size when needed.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3).

- Keep directory icons stable during navigation and refresh; do not briefly remove and
  recreate an unchanged icon.
  Source: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 8](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-8).
