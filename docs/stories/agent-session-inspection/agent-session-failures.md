---
title: "Find failed tool calls"
depends_on:
  - agent-session-file-actions
---

As a user, I want to see which tool calls failed and why so that I can remove
the causes of failures and retries, such as a broken environment, missing tools
or unclear instructions.

### Implementation decisions

- In Trace, give failed calls a red row and keep the failure status in the
  tooltip and accessible description.
  Point Taken #153 and #159–#161. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- In Tool Calls, use white text and a red background for failed calls.
  Point Taken #186.
- In Trace, show a red robot icon on any row with failed tool calls. Include the
  failure count in the icon's tooltip and accessible name. Keep the user icon
  visible on prompt rows. Point Taken #188.
