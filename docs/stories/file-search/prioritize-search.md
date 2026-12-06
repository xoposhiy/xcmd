---
title: "Prioritize search"
depends_on:
  - find-files
---

As a user, I want to search ordinary files first and understand the search scope so that
I can get useful answers before scanning caches and large archives.

### Implementation decisions

- Search likely useful locations before dependency, cache and Git-ignored paths. Avoid
  letting `node_modules` delay ordinary results. Binary contents should not take
  priority in text search. The user supplied scheduling goals and left the exact
  algorithm to the agent.
  Sources: [2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md → Turn 4](../../codex-sessions/2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md#turn-4); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 1](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-1).
