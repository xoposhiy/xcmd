---
title: "Inspect code health"
depends_on:
  - headless-verification
  - quality-checks
---

As a developer, I want to inspect code measurements and their verification evidence so
that I can choose where to investigate or refactor.

### Implementation decisions

- Use `radar` to show critical and poor readings by category. Developers can
  inspect a module, export the full report, or compare hot spots with a Git
  revision. A file cluster summary lists up to three files with the highest
  SLOC and shows the remaining and total file counts. Use `explain` to see all
  cluster members and their dependency examples.
  Codex session ID `01a27185-a0ab-7402-b12f-d42341bd353f`.
  [Architecture radar specification](../../archive/architecture-radar.md).

- Report check outcomes and metric values at project, folder and file levels so the user
  can inspect where complexity and other concerns are concentrated.
  Source: [2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md → Turn 3](../../codex-sessions/2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md#turn-3).

