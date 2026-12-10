---
title: "Compare spending across session turns"
depends_on:
  - agent-session-overview
---

As a user, I want to see how much context and API cost each part of the
conversation with the agent used so that I can choose which part of the
session to look at closely.

### Implementation decisions

- In Trace, show user and agent icons and place message numbers before the
  text. Show user text in blue and agent text in white. Replace line breaks
  with spaces in the row, and show the full text with its line breaks in the
  tooltip. Let one selected message use up to three lines. Drag over Trace
  rows to select a range.
  Point Taken #153, #159–#161 and #197. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- Show API cost on the right of each message in Trace. Count each response in
  the row where it starts. Show linked agent costs in their own rows. Show known
  amounts in dollars with two decimal places.
  Point Taken #174.
- In Trace, show a context chart on rows with tool calls or added context. Use
  the same area per added context token across those rows. Show reads in the left bar, writes
  in the right bar, and all other context in one solid white circle. Other
  includes runs, startup, prompts, replies, reasoning, and other tool activity.
  For a row without tool calls, put all added context in the white circle,
  including reply text and reasoning. Use a minimum visible size for the white
  circle. If a reply has text and its token count is unavailable, show a small
  white dot and explain the missing count on hover. Point Taken #203.
  Show Read, Other, and Write in one legend row, with Other aligned to the
  circle. The red robot on a Trace row marks failed tool calls. Point Taken #188.

### Rejected Decisions

- Leave the chart column empty on every Trace row without tool calls.
  Point Taken #203 added a circle for rows that add context. Point Taken #188.
- Stack Run, Fail, and Other in the center of the legend. Point Taken #188
  restored Other as the only center label because the red robot shows failures.
  Point Taken #198.
- Use separate red, purple, and white areas in the circle for failed runs,
  successful runs, and other context. Point Taken #188 was reopened to use
  one white circle and show failures on the robot icon.
