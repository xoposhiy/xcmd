---
title: "Find files that used session context"
depends_on:
  - agent-session-turns-spending
---

As a user, I want to see how much context and API cost the agent spent on each
file and folder in the selected part of the session so that I can find what
went wrong in that part.

### Implementation decisions

- Open a folder by default when its reads account for more than 10% of all
  added context in the current selection. Use the full session when nothing is
  selected. Place the disclosure triangle before the folder icon and
  indent child names from their parent name. Click either the triangle or the
  folder name to toggle the folder. Offer Hide ignored when the local project's
  Git ignore rules match recorded files.
  Point Taken #152, #165, #166 and #201. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- Use added context for the read and write bars in File tree and Read order.
  Start both bars at the center line. Read extends left and Write extends right.
  Split each call's read and write shares evenly among the distinct files for
  that action when the transcript has no token count per file. Sum the file
  shares for each folder and show the token counts on hover. Point Taken #201.
- Use the same fixed scale in File tree and Read order. Increase bar width
  linearly until 10,000 tokens, with a small minimum for visible bars. Above
  10,000 tokens, keep the full width and increase the height toward the row
  height. At 20,000 tokens the bar covers half the gap between its base
  height and the row height. Show token counts in the tooltip. Point Taken #204.
- In File tree, show folders before files at each level. Sort each group by
  name in natural order, as in the main file panels, and omit the trailing
  slash. In Read order, show files by their first read and put write-only files
  after them in first-write order. In both views, use the main panels' font, icon size,
  Windows icons, and file type colors. Apply file type colors to file names.
  Show ignored files in gray. Use a checkbox for Hide ignored.
  Point Taken #169, #170 and #185.
- Order the file filters as Docs, Source, Tests, Other and Hide ignored. In the
  File tree headings, count each visible file once for reads and once for writes
  when it has the corresponding action. Point Taken #172 and #173.
- Keep the filter label colors and show a check in each active filter. Keep
  the labels visible when filters are off.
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

### Rejected Decisions

- Enlarge the bars on a scale based on the selection and mark overflow with
  arrows. Point Taken #204 set a fixed width limit and used height for larger
  amounts.
- Use a logarithmic scale for file bars. Point Taken #204 restored a linear
  scale with slightly longer bars and arrows for overflow.
- Open the first two levels of the repository tree and single-file folders by
  default. Point Taken #201 replaced these rules with the share of context
  from reads. Point Taken #152.
- Put folder names in square brackets and give file names the same colors as
  the file filters. Point Taken #185 replaced the brackets with folder icons
  and adopted the main panels' file type colors. Point Taken #169 and #170.
