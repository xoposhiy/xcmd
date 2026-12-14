---
title: "Quality checks"
---

As a developer, I want automated checks of code boundaries and quality limits so that I
can catch violations before delivering a change.

### Implementation decisions

- Use the same C# whitespace rules in the editor, local checks and CI. Expand
  single-line blocks and put separate statements on separate lines. Check all
  three solutions, including the repository tools.
  Codex session ID `01a273bb-6f11-7311-bd31-0bf1a1356666`.

- Keep Core, Infrastructure and Desktop as the three production projects. Clarify their
  responsibilities and simplify complex areas within those boundaries instead of
  migrating to a fourth Application project.
  Sources: [2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md → Turn 2](../../codex-sessions/2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md#turn-2); [2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md → Turn 4](../../codex-sessions/2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md#turn-4).

- Implement useful architecture checks and repair the violations they find. Keep
  refactoring near complexity limits behavior-preserving and within the existing three
  projects.
  Sources: [2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md → Turn 1](../../codex-sessions/2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md#turn-1); [2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md → Turn 4](../../codex-sessions/2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md#turn-4).

- Organize Desktop into Workspace, feature modules, and Shared. Keep the main window
  responsible for connecting workflows. Allow direct feature dependencies only where
  the module rules allow them, such as using a panel in Quick View. Keep the
  module dependency graph acyclic.
  Codex session ID `01a1f5e2-3079-76e0-a7c6-63d59f6ad70e`.

- Use `radar check` for module dependencies, cycles, and size. Apply SLOC limits
  to exact namespaces, files, and functions. Track existing violations as
  individual exceptions and remove each exception when the value fits the general limit.
  Keep the compiler's namespace and folder check enabled.
  Codex session IDs `01a26c13-0bc7-73c3-a8f3-5a34f0cffe8a` and
  `01a27185-a0ab-7402-b12f-d42341bd353f`.
  [Architecture radar specification](../../archive/architecture-radar.md).

- Before committing code, run affected scenarios, recent CI failures and static checks.
  Keep static checks out of the feedback run. CI runs the full suite; run it locally
  only on explicit request. Claude Code session ID `c7d35818-b6e8-46fe-85c3-924d4af231e2`.
  Sources: [2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md → Turn 4](../../codex-sessions/2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md#turn-4); [2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md → Turn 7](../../codex-sessions/2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md#turn-7).

- Check scenario filters and changed package references early. Share local build
  outputs so MSBuild can reuse them. Run static checks alongside the selected
  scenarios once the build is ready, and require both groups to pass.
  Codex session ID 01a2507b-f6ea-7b53-98b2-2556f4fe4783.

- List registered scenarios from the current source checkout before building.
  Use the file's `@tests` story IDs to find candidates and choose specific IDs
  for the verification filter.
  Codex session ID 01a2507b-f6ea-7b53-98b2-2556f4fe4783.

- Use only `main`. Requested background regression work may use a separate copy or
  detached worktree, but verified fixes return to the same main branch rather than a
  repair branch.
  Sources: [2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md → Turn 4](../../codex-sessions/2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md#turn-4); [2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md → Turn 5](../../codex-sessions/2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md#turn-5).

- Include scenarios that failed in recent CI runs alongside the affected scenarios
  before committing. Speed up individual scenarios by reducing repeated setup
  and choosing representative combinations around known failure boundaries.
  Codex session ID `01a1f28d-c98f-77c1-aeea-7a954ef09674`.

- Show failed test names, failed lint checks and their error messages on the GitHub Actions run page.
  Codex session ID 01a1f101-c467-7ae3-9de5-9761d16b1998.

- Run the complete test suite and automated checks in GitHub Actions.
  Source: [2026-11-14T15-17-19-01a1da6b-7ba6-70f2-9ed5-363f862fab59.md → Turn 2](../../codex-sessions/2026-11-14T15-17-19-01a1da6b-7ba6-70f2-9ed5-363f862fab59.md#turn-2).

- After a requested commit succeeds, remove temporary artifacts created for the
  task. Clear shared artifacts when the agent can confirm exclusive use and the
  remaining files are disposable.
  Source: Codex session ID 01a1ef26-c2a5-7c51-bcb2-a708c6a978a3.

### Rejected Decisions

- Check Desktop module ownership and dependencies during compilation. The
  architecture radar now checks dependencies, and IDE0130 checks namespace and
  folder matches. Codex session ID `01a1f5e2-3079-76e0-a7c6-63d59f6ad70e`.

- Run the full local test suite before every commit. The user later limited routine
  local checks to affected scenarios and static checks.
  [Codex turn 7](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-7) [Codex turn 4](../../codex-sessions/2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md#turn-4) [Codex turn 7](../../codex-sessions/2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md#turn-7).
