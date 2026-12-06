---
title: "Read working file diff"
depends_on:
  - open-viewers
---

As a user, I want to read Git changes in the file viewer so that I can inspect
my work and see what is ready to commit.

### Implementation decisions

- Open working files in the usual view. Use `Show Diff`, `Show Text`, or
  `Ctrl+D` to switch in the same viewer and keep the reading position. Offer the diff
  for tracked text, including files added to the index for the first time.
  Codex session ID 01a1ebfd-4ca2-75a2-b740-45c3c26055f6.

- Show the full file in one diff, with deleted lines in place. Compare HEAD
  to the index and the index to the file on disk, and show both edits when
  they affect the same line. Use green for additions and red for deletions.
  Use a stronger shade for staged changes and give each changed line a hover
  tip with its change and stage state.
  Codex session ID 01a1ebfd-4ca2-75a2-b740-45c3c26055f6.

- When F3 opens a tracked text file from Git history’s Working tree, let the user
  switch between the file text and its working diff in the read-only viewer.
  Point Taken #113. Codex session ID `01a214c8-6de9-7aa3-9350-5e9cd9dd2bd6`.

- Use a stronger red or green background for changes inside paired lines that share
  enough text.
  Feedback ff4d53b. Codex session ID `01a1ef14-4083-7e53-915f-46aed5aab6cd`.

- Keep scrolling responsive while the diff is open, including on large files.
  Feedback 0b9ef40. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.

- Keep syntax colors in the diff. Read the syntax of each row in its
  original Git version so a changed comment or string keeps the right color.
  Codex session ID 01a1ebfd-4ca2-75a2-b740-45c3c26055f6.

- Show the Git state first in the status bar in every F3 mode. Refresh when the
  viewer opens, enters diff, or regains focus. Compare with the old HEAD path
  for a staged rename. For a conflict, show `Conflicted` and compare HEAD
  to the file on disk. Report an empty text diff as `No changes`.
  Codex session ID 01a1ebfd-4ca2-75a2-b740-45c3c26055f6.

- Click the Git status to switch between the diff and the working text when the viewer
  offers a diff.
  Feedback 89cec52. Codex session ID `01a1eee1-a068-74a2-bc82-957994e5e017`.

- Keep visible text searchable and copyable, including deleted and intermediate lines.
  Keep diff markers outside copied text. Provide menu commands and shortcuts to move
  between adjacent change blocks. Stop at the first or last block. Keep the viewer
  read-only.
  Codex session ID 01a1ebfd-4ca2-75a2-b740-45c3c26055f6.
