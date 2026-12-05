---
title: "Syntax spans"
---

As a developer, I want to produce portable syntax spans and render them with readable
colors so that I can extend highlighting without rewriting the viewer.

### Implementation decisions

- Keep the highlighting design ready for future copying of colored code and copying as
  an image. Those export commands were explicitly deferred; the user did not require
  them in the initial highlighting implementation.
  Source: [2026-11-15T17-36-05-01a1e010-e1ad-7291-8f35-6502613da725.md → Turn 1](../../codex-sessions/2026-11-15T17-36-05-01a1e010-e1ad-7291-8f35-6502613da725.md#turn-1).
