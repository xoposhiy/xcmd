---
title: "Read large files"
depends_on:
  - open-viewers
---

As a user, I want to read and navigate large files without exhausting memory so that I
can inspect their content while continuing other work.

### Implementation decisions

- Make the actual end of the file reachable rather than silently presenting a truncated
  prefix as the whole file. Show how much of the file is at or above the current reading
  position.
  Source: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 3](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-3).
