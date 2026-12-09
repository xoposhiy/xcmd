---
title: "Follow how the agent explored the repository"
depends_on:
  - agent-session-overview
---

As a user, I want to follow the order in which the agent explored the
repository so that I can see what it missed, read twice or found late, improve
the project's documentation and instructions, and learn to find my way in the
project myself.

### Implementation decisions

- In Read order, use the first edit number for files with no reads.
  Point Taken #152. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- In Read order, append the API tool batch number to the Trace block number.
  Use reply number zero before the first reply and keep the Trace prefix for
  linked agents. Number tool batches within the block where their first tool
  call starts. Keep the same number across later blocks and selections. Use a
  question mark when the log does not identify the API response.
  Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
