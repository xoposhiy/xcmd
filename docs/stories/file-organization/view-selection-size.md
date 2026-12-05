---
title: "View selection size"
depends_on:
  - mark-entries
---

As a user, I want to see the total size of the selected files and folders so that I
can judge how much data I am about to process.

The panel footer shows the selection count and adds the sizes of selected files and
the measured sizes of selected folders. If any selected folder has no measurement or
its measurement is incomplete, the footer shows the total as a lower bound with `≥`.

### Implementation decisions

- Show the selection count and total size only while at least one entry has a check mark.
  Moving the cursor alone leaves the item count visible.
  Source: Point Taken #30, Codex session ID 01a20024-3466-7680-b829-784bc0a74a0a.

- Use `≥` for an incomplete total and omit a separate incomplete label.
  Point Taken #24. Commit `13a28be`.
