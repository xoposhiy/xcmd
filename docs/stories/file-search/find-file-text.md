---
title: "Find file text"
depends_on:
  - find-files
---

As a user, I want to search file contents with literal text or a regular expression so
that I can locate information inside a directory tree.

### Implementation decisions

- Search archives and handle text encodings by default, without requiring the user to
  select technical encoding options first. The exact encoding-detection method and
  search engine remain delegated choices.
  Sources: [2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md → Turn 4](../../codex-sessions/2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md#turn-4); [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 1](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-1).
