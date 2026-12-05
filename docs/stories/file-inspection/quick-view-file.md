---
title: "Quick view file"
---

As a user, I want to see the contents of the current file in the other panel so that
I can inspect files while moving through the list.

### Implementation decisions

- Use `Ctrl+Q` to show a quick view of the current file in the other panel.
  Codex session ID 01a1ebe8-bedb-74f3-9cfc-bc539aa090d0.

- Embed the same reader used by `F3`. Keep its modes, syntax highlighting, reading
  progress, and position controls. Use the file list to change files and omit the
  reader's previous and next file commands from the quick view.
  Codex session ID 01a1ebe8-bedb-74f3-9cfc-bc539aa090d0.

- Keep focus in the file list when the quick view opens. Use `Ctrl+Tab` to move
  focus between the list and the reader.
  Codex session ID 01a1ebe8-bedb-74f3-9cfc-bc539aa090d0.

- Use the same Git status and diff commands as F3. Apply `Ctrl+D` to the
  diff when the reader has focus and to Favorites when the file list has
  focus.
  Codex session ID 01a1ebfd-4ca2-75a2-b740-45c3c26055f6.
