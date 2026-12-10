---
title: "See an agent session overview"
depends_on:
  - view-recent-agent-sessions
---

As a user, I want a short overview of an agent session so that I can decide
whether the session needs a closer look.

### Implementation decisions

- Press F3 on a selected agent session to open the inspector. Build Trace,
  file views, and Tool Calls from the local transcript.
  Point Taken #175. Codex session ID 01a20095-f346-7aa1-bffe-b63fc3b3d258.
- Keep each inspector in an independent window. Let users browse other sessions
  while it is open.
  Codex session ID 01a20095-f346-7aa1-bffe-b63fc3b3d258.
- Open the inspector maximized. Press F5 or click Refresh in the title
  bar to reread the session and Git ignore rules. Keep the selected Trace rows
  and Details tab when the session reloads successfully. Point Taken #167 and #175.
- Price each model response once with the
  [configured standard global API rates](../../../src/Xcmd.Desktop/config/session-api-prices.json).
  Mark missing costs.
  Codex session ID 01a20e2d-e2e4-7860-96b3-6f75fff6da43.
- Show whole-session duration, API cost and completed calls at the top.
  Point Taken #83. Codex session ID 01a20d11-4e43-7ee0-bc64-0a73729ea0bb.
- Place purple selection values next to their totals with a thin divider. Use
  the same text size for selected context and its total. Use a decimal point
  for context and API cost. Round the displayed amount to a whole number when
  it has two or more digits before the decimal point. Use up to three
  significant digits for smaller amounts. In Info, show the context total in
  blue and the API cost total in gold, with white labels. Show selected API cost
  beside the total. Show the summary only in Info. Place action totals before
  their bars and keep the Skills and MCP headings.
  Point Taken #154–#158, #163, #171, #196 and #199.
- In Info, show Startup context as the first bar above Read, Write and Other.
  Count the full recorded input of the first request in each history, including
  setup and the first user prompt. For a fork, count only the input it adds to the
  parent history. Keep startup input in the Context total and show the selected
  amount. Explain each category when the pointer is over its bar or label.
  Point Taken #180. Codex session ID `01a25a5e-5678-7731-8e65-8d0af62e661a`.
- Use the interface's white color for the Startup context bar.
  Point Taken #187. Codex session ID `01a25ba4-3137-7570-9724-b0e25b1a5269`.
- Put a short definition of Context in the tooltip on its total. Point Taken #195.
  Count the first request after a compaction marker in full as a new
  history. Count a forked agent only from the parent's history size at the spawn.
  Read the parent's records copied into a fork's file only once, and link a Codex
  spawn call to its agent through the spawn event.
  Claude Code session ID `c7d35818-b6e8-46fe-85c3-924d4af231e2`.
- Show the session ID in the top summary with a borderless copy icon. Put the
  ID in small text below elapsed time in the same column. Copy the full ID even
  when the visible text is shortened.
  Point Taken #94. Codex session ID 01a20ef4-bc33-7d01-ab23-94751e719902.

### Rejected Decisions

- Put a separate info icon beside the Context total. Point Taken #195 removed
  the icon because the total already has a tooltip. Claude Code session ID
  `c7d35818-b6e8-46fe-85c3-924d4af231e2`.
- Repeat context and API cost in the Details summary. Point Taken #196 removed
  this summary in favor of the selection values in Info. Point Taken #154–#158.
