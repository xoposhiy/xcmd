---
title: "Find a saved location"
depends_on:
  - favorite-locations
  - recent-locations
---

As a user, I want to search location names and paths and see when a location is missing
so that I can choose a usable destination without guessing.

### Implementation decisions

- Mark saved directories that no longer exist. Opening one should navigate to its
  nearest existing parent.
  Source: [2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md → Turn 1](../../codex-sessions/2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md#turn-1).

- Use the same cursor and keyboard behavior as the main panels: PageUp and PageDown move
  the current entry rather than only scrolling. Use the shared blue current-row style
  without a second hover selection.
  Source: [2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md → Turn 1](../../codex-sessions/2026-11-15T16-14-58-01a1dfc6-9e68-7f83-bd85-71b26d1b9f78.md#turn-1).
