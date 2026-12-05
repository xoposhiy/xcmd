---
title: "Recover operations"
---

As a user, I want to retry, skip, or cancel work when an item fails so that I can keep
completed work and make the next decision explicitly.

### Implementation decisions

- Support cancellation and make completed, skipped, failed and cancelled results clear
  so that partial work is understandable. The user accepted this as part of the
  file-operation batch.
  Sources: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 1](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-1); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 2](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-2).

- When another process blocks an operation, identify it immediately and show the
  recovery dialog. Apply this to inline rename failures and Recycle Bin failures as well
  as other file operations.
  Sources: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 8](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-8); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 11](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-11); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 12](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-12).

- Include the requested name, the error, and a next step when a rename fails.
  Check for processes using the source or destination when Windows denies access.
  Keep the same dialog open if retrying fails and show the latest error.
  Feedback 677755a. Codex session ID 01a1ef9b-ff1b-7082-83cc-e211650ce3de.

- Show a window-activation link only for applications that have a window. Put the
  process action beside the application instead of requiring radio-button selection. Use
  `Kill` for forced termination; this replaces the earlier Close-only design.
  Sources: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 15](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-15); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 17](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-17).

- List process names and PIDs as plain text within their application row. Keep the
  window-activation link, but remove PID links, the process-details window and Task
  Manager selection through UI Automation. The user rejected that automation as fragile.
  Sources: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 15](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-15); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 17](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-17).

- Retry automatically when the blocking process exits, including when the user closes it
  externally. Aim for a response within about one third of a second. Keep the dialog
  compact: combine the error with `Used by`, mute the full path and omit a permanent
  automatic-retry explanation.
  Sources: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 15](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-15); [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 17](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-17).
