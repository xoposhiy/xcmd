---
title: "Try a local release"
---

As a user-developer, I want to switch to a ready local build when the application is
idle so that I can test improvements during normal use.

### Implementation decisions

- Deliver a built, ready-to-run application for feedback, without a demonstration
  directory or a script that requires the user to build first.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 2](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-2); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 4](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-4).

- During active development, smoke-check the changed workflow and return a
  ready-to-run build for feedback. Aim to keep feedback verification under a minute.
  Sources: [2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md → Turn 3](../../codex-sessions/2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md#turn-3); [2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md → Turn 4](../../codex-sessions/2026-11-13T16-48-41-01a1d598-c5c9-74b3-81b1-2d8998f63598.md#turn-4); [2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md → Turn 7](../../codex-sessions/2026-11-13T17-28-34-01a1d5bd-4601-7fb0-a4f5-3574d19f78e3.md#turn-7).

- Publish the tested build automatically when the normal local short check passes,
  including during an unfinished task. The agent has no separate publish step.
  Source: Codex session ID 01a1edc9-75d1-75a0-b89d-0ffcc9a25fe1.

- Use one test script that publishes the tested build by default. Require a
  scenario filter, with `all` for every scenario. Name each switch by the action it
  adds or removes, and print the actions before the run starts.
  Claude Code session ID `c7d35818-b6e8-46fe-85c3-924d4af231e2`.

### Rejected Decisions

- Run a separate feedback publishing step after the short local check. The user asked
  for a successful check to publish the tested build automatically.
  [Codex turn 3](../../codex-sessions/2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md#turn-3). Codex session ID `01a1edc9-75d1-75a0-b89d-0ffcc9a25fe1`.
