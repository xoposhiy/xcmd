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
  with spaces. Let one selected message use up to three lines. Drag over Trace
  rows to select a range.
  Point Taken #153 and #159–#161. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- Show API cost on the right of each message in Trace. Count each response in
  the row where it starts. Show linked agent costs in their own rows. Show known
  amounts in dollars with two decimal places.
  Point Taken #174.
