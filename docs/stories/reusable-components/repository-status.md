---
title: "Repository status"
---

As a developer, I want to read repository and child-repository status without Git write
side effects so that I can expose repository context through stable models.

### Implementation decisions

- Carry ignored-state knowledge into an ignored child directory so entries start gray
  rather than flashing through an ordinary state. Respect a nested repository boundary
  and correct the provisional state when status is resolved.
  Source: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 7](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-7).
