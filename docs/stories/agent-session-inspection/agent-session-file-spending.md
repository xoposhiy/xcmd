---
title: "Find files that used session context"
depends_on:
  - agent-session-turns-spending
---

As a user, I want to see how much context and API cost the agent spent on each
file and folder in the selected part of the session so that I can find what
went wrong in that part.

### Implementation decisions

- Open the first two folder levels of the repository tree and open single-file
  folders by default. Place the disclosure triangle next to the folder name and
  indent child names from their parent name. Click either the triangle or the
  folder name to toggle the folder. Offer Hide ignored when the local project's
  Git ignore rules match recorded files.
  Point Taken #152, #165 and #166. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- In File tree, show folders before files at each level. Put folder names in
  square brackets and omit the trailing slash. In both file views, use the
  inspector's target colors for source, test and documentation files. Show
  ignored files in gray. Use a checkbox for Hide ignored.
  Point Taken #169 and #170.
- Order the file filters as Docs, Source, Tests, Other and Hide ignored. In the
  File tree headings, count each visible file once for reads and once for writes
  when it has the corresponding action. Point Taken #172 and #173.
- Use the same color for each file type filter label and its file names.
  Show a check in each active filter and keep the labels visible when filters
  are off.
- Use F3 or Open in the file menu to view an available file in the standard
  viewer. Use Ctrl+Left, Ctrl+Right or the matching menu item to select the file
  and focus that file panel.
  Point Taken #162. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- When a recorded file is unavailable, show the full recorded path and place a
  bordered error message right after it in File tree or Read order. Wrap the
  path and move the message to the next line if needed. Close the message when
  the user interacts with Details or changes the selection, or after five seconds.
  Point Taken #182. Codex session IDs `01a25b81-345d-77b3-999d-79c87e66874b`
  and `01a25b90-8da4-7903-a76f-f6baba8d3eb1`.
