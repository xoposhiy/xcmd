---
title: "External launch"
---

As a developer, I want to resolve and launch external tools through explicit adapters so
that I can add entry workflows without duplicating Windows process rules.

### Implementation decisions

- Newly launched commands must see current global environment variables even when Xcmd
  was started before those variables changed. The user explicitly requested this
  behavior; the environment-refresh mechanism was delegated.
  Source: [2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md → Turn 3](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-3).
