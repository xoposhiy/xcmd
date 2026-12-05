---
title: "Run headless verification"
---

As a developer, I want to drive application workflows and inspect failures without
visible windows so that I can verify changes without human assistance.

### Implementation decisions

- Make application features independently testable by the agent without visible windows
  or human assistance. The panel prototype must exercise sorting, hotkeys, inline
  renaming and subtle control behavior under that constraint.
  Sources: [2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md → Turn 4](../../codex-sessions/2026-11-09T15-27-39-01a1c0b5-21e4-7f52-b3b2-82ac18ad67bc.md#turn-4); [2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md → Turn 3](../../codex-sessions/2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md#turn-3).

- Builds, release preparation and tests must not flash console windows on the user's
  desktop.
  Source: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 7](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-7).

- Keep the shared headless runner, input and diagnostics separate from test code
  for specific windows and features. Map the shared code to this story and map
  feature drivers and fixtures to the stories whose behavior they exercise.
  Codex session ID `01a1ee1c-f487-78a2-bba9-c3937474ba40`.
