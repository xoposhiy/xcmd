---
title: "Readable panels"
depends_on:
  - navigate-panels
---

As a user, I want to adjust file columns and keep file names readable as the panel narrows
so that I can see the information that fits.

### Implementation decisions

- When the user drags a column boundary, change the width of the one column being
  resized. Give columns readable default widths and give Name more room for long
  names.
  Feedback 1b88afc. Codex session ID 01a1ef9b-ff1b-7082-83cc-e211650ce3de.

- When the panel width changes, let Name fill the remaining space and keep a readable
  minimum width. Keep the metadata widths and hide Modified, Type, Git and Size in that
  order as space runs out. Restore the columns as space returns. Apply the same rule
  when returning from search results or Git history after a resize.
  Feedback 198cc26. Codex session ID 01a1f599-4068-7150-8dc9-cc1f13460692.

- Center cell and header text vertically and keep headers readable.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md → Turn 1](../../codex-sessions/2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md#turn-1).

- Keep current-row and marked-row geometry stable. Moving the cursor or marking an entry
  must not shift text or create a horizontal scrollbar.
  Source: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 6](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-6).
