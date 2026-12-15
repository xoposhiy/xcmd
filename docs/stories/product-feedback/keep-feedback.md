---
title: "Keep feedback"
---

As a user-developer, I want to save a note immediately and inspect or remove my recorded
notes so that I can track refinement work without depending on the workspace save.

### Implementation decisions

- Use Point Taken to save, inspect, and remove feedback.

### Rejected Decisions

Point Taken replaced the standalone refinement list and its agent launcher.

- In the standalone refinement list, show open feedback separately from closed
  feedback. Put closed items in their own tab.
  Source: [2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md → Turn 3](../../codex-sessions/2026-11-11T15-25-18-01a1caff-b568-7bf3-b0e2-452cad10d2ec.md#turn-3).

- In the standalone refinement list, let the user run Codex or Claude Code in the Xcmd
  repository to work on one related batch. Remember the selected agent.
  Feedback a0d44a8. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.
