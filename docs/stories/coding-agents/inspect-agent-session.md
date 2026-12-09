---
title: "Inspect agent session"
depends_on:
  - view-recent-agent-sessions
---

As a user, I want to inspect what an agent did during a session so that I can understand how it spent time and which resources it used.

### Implementation decisions

- Press F3 on a selected agent session to open the default inspector. Build Trace,
  file views, and Tool Calls from the local transcript. Open Legacy Inspector with
  Shift+F3 from the session list or with the title bar button in the default inspector.
  Point Taken #175. Codex session ID 01a20095-f346-7aa1-bffe-b63fc3b3d258.
- Open the Legacy Inspector timeline on API cost. Price each model response once
  with the [configured standard global API rates](../../../src/Xcmd.Desktop/config/session-api-prices.json).
  Show messages without tool calls and mark missing costs.
  See the [API cost timeline specification](../../archive/session-inspector-api-cost.md).
  Codex session ID 01a20e2d-e2e4-7860-96b3-6f75fff6da43.
- Place the Time and API cost controls next to the Session Timeline heading and
  style them as links.
  Point Taken #84. Codex session ID `01a20d11-4e43-7ee0-bc64-0a73729ea0bb`.
- Keep Tasks and Work phases above the agent tracks. On the API cost axis, draw
  each response on all the tracks and resource rows it touches. Join adjacent
  responses by agent and task on each row. Hover to see the same response's
  boundaries in both timelines. Click to see its cost and calls below the
  session timeline. Use whole responses when selecting a cost range.
  Codex session ID 01a20e2d-e2e4-7860-96b3-6f75fff6da43.
- Double-click a task or work phase to zoom to its range. Right-click it to reset the
  zoom.
  Point Taken #112. Codex session ID `01a20faa-fd7c-75e1-a059-002d7e87c8c7`.
- Split the main agent into Source, Tests, Docs and Others. Include documentation,
  agent instructions and tracker work in Docs. Use target tracks for child agents on
  the API cost axis and one track per child agent on the Time axis. Order tracks by
  their first event. Draw a pencil for edits and a play icon for runs inside the
  blocks. Use a stronger version of the target color for edits and runs. Show the tool
  name and all target and action pairs with action icons on hover.
  Point Taken #95. Codex session ID `01a20cd8-9aeb-7db2-896f-4640815be77a`. Codex session ID `01a20e2d-e2e4-7860-96b3-6f75fff6da43`. Codex session ID `01a20faa-fd7c-75e1-a059-002d7e87c8c7`.
- Sort Activity breakdown by API cost in the selected range, highest first.
  Split each response's cost equally among its calls. Split each call's share
  equally among its targets, then among each target's actions.
  Codex session ID 01a20e2d-e2e4-7860-96b3-6f75fff6da43.
- Let the user combine actions into one row per target and sort by tool
  time, API cost or calls. Count each call once per target when
  combining actions. Point Taken #76.
  Codex session ID 01a20cd8-9aeb-7db2-896f-4640815be77a.
- Combine actions by target by default. Label and separate the completed tool
  call count from the API cost. Point Taken #80 and #82.
  Codex session ID 01a20d11-4e43-7ee0-bc64-0a73729ea0bb.
- Filter touched resources by resource type, target and action. Include Other with
  each action choice. Let users select and copy recorded tool call text.
  Point Taken #75 and #77. Codex session ID `01a20cd8-9aeb-7db2-896f-4640815be77a`.
- For a selected span with several calls, show the call count and list each call in
  order with its number and duration. Show the selected call’s tool name, timing,
  response cost and model on the left. Show its summary, actions and resources on the
  right. Show all resource groups directly and wrap comma-separated names. Open
  recorded input and output from the tool name. Use larger monospaced text for
  recorded input and output and show JavaScript as input when the call received
  JavaScript.
  Point Taken #96, #109 and #110. Codex session ID `01a20faa-fd7c-75e1-a059-002d7e87c8c7`.
- Use the same checkbox drop-down for resource type, target and action. Let users
  select several options in each filter.
  Codex session ID 01a20d11-4e43-7ee0-bc64-0a73729ea0bb.
- Use larger handles in the timeline's Range row for the start and end.
  Update the panels below the timeline while the user drags. Point Taken #66.
  Codex session ID 01a208da-a802-7092-8d93-a9bf938c907b.
- Keep each inspector in an independent window. Let users browse other sessions
  while it is open.
  Codex session ID 01a20095-f346-7aa1-bffe-b63fc3b3d258.
- Open the default inspector maximized. Press F5 or click Refresh in the title
  bar to reread the session and Git ignore rules. Keep the selected Trace rows
  and Details tab when the session reloads successfully. Point Taken #167 and #175.
- In the default inspector, show user and agent icons and place message numbers
  before the text. Show user text in blue and agent text in white. Replace line
  breaks with spaces in Trace. Let one selected message use up to three lines.
  Drag over Trace rows to select a range. Give failed calls a red row and keep the
  failure status in the tooltip and accessible description.
  Point Taken #153 and #159–#161. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- Show API cost on the right of each message in Trace. Count each response in
  the row where it starts. Show linked agent costs in their own rows. Show known
  amounts in dollars with two decimal places.
  Point Taken #174.
- In the default inspector, open the first two folder levels of the repository
  tree and open single-file folders by default. Place the disclosure triangle
  next to the folder name and indent child names from their parent name. Click
  either the triangle or the folder name to toggle the folder. In Read order,
  use the first edit number for files with no reads. Offer Hide ignored when the
  local project's Git ignore rules match recorded files.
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
- In Read order, append the API tool batch number to the Trace block number.
  Use reply number zero before the first reply and keep the Trace prefix for
  linked agents. Number tool batches within the block where their first tool
  call starts. Keep the same number across later blocks and selections. Use a
  question mark when the log does not identify the API response.
  Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
- In Tool Calls, show the same API tool batch number as in Read order.
  Point Taken #176.
- In Tool Calls, show useful arguments for standard Claude tools, such as a Grep
  pattern and search path or a Read file path. Show the tool name once.
  Point Taken #177.
- In Tool Calls, keep each tool call on one line. Use white text and a red
  background for failed calls. In the Added context column, show action colors
  on a bar and show the number of tokens beside the bar. Split each response's
  new input and output tokens evenly among all its calls, including calls on
  other Trace rows. Mark an equal share with `≈` and a lower bound with `≥`.
  Scale bar widths across the session so small shares remain visible.
  Point Taken #186.
- Open Tool call in a larger dialog on the left side of the default inspector.
  Select Input first and indent recorded JSON input. Point Taken #178.
- Use the recorded command as the caption in Tool Calls and in the Tool call dialog.
  Show the name and useful arguments for other tools. Keep the full input in
  the Input tab. Codex session ID `01a25b90-8da4-7903-a76f-f6baba8d3eb1`.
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
- In Legacy Inspector, open the timeline and saved results immediately. Show the
  session date, agent and recorded model at the top. Open call details from the
  timeline. Start Luna when the user chooses Analyze with Luna.
  Codex session ID 01a20a89-fac7-7b33-abc9-9b1bfa8e7d25.
- Show whole-session duration, API cost and completed calls at the top.
  Show range and agent totals beside the selected range. Point Taken #83.
  Codex session ID 01a20d11-4e43-7ee0-bc64-0a73729ea0bb.
- In the default inspector, place purple selection values next to their totals
  with a thin divider. Use the same text size for selected context and its total.
  Use a decimal point for context and API cost. Round the displayed amount to
  a whole number when it has two or more digits before the decimal point. Use
  up to three significant digits for smaller amounts. In Info and Details, show
  the context number in blue and the API cost number in gold, with white labels.
  In Info, place action totals before their bars and keep the Skills and MCP
  headings. Point Taken #154–#158, #163 and #171.
- In Info, show Startup context as the first bar above Read, Write and Other.
  Count the full recorded input of the first request in each history, including
  setup and the first user prompt. For a fork, count only the input it adds to the
  parent history. Keep startup input in the Context total and show the selected
  amount. Explain each category when the pointer is over its bar or label.
  Point Taken #180. Codex session ID `01a25a5e-5678-7731-8e65-8d0af62e661a`.
- Use the interface's white color for the Startup context bar.
  Point Taken #187. Codex session ID `01a25ba4-3137-7570-9724-b0e25b1a5269`.
- Show an info icon after the Context total. Its tooltip gives a short definition
  of Context. Count the first request after a compaction marker in full as a new
  history. Count a forked agent only from the parent's history size at the spawn.
  Read the parent's records copied into a fork's file only once, and link a Codex
  spawn call to its agent through the spawn event.
  Claude Code session ID `c7d35818-b6e8-46fe-85c3-924d4af231e2`.
- Show the session ID in the top summary with a borderless copy icon. In the
  default inspector, put the ID in small text below elapsed time in the same
  column. Copy the full ID even when the visible text is shortened.
  Point Taken #94. Codex session ID 01a20ef4-bc33-7d01-ab23-94751e719902.
- Save a summary, target and action pairs, and concrete objects for each call. Reuse
  saved classifications when the session grows or the user opens it again.
  Codex session IDs `01a205bb-aa5d-7a91-b342-a1790338950d` and `01a20cf0-8539-7331-a19d-25a416b17d90`.
- Reuse saved classifications after a prompt change. Show that an update is
  available and refresh outdated results when the user chooses Update with Luna.
  Invalidate saved results when the cache format changes.
  Codex session ID 01a20cf0-8539-7331-a19d-25a416b17d90.
- Ask Luna to write call descriptions in English for sessions in any language.
  Codex session ID 01a20cf0-8539-7331-a19d-25a416b17d90.
- Ask Luna for each call’s touched resources in the same classification request, in
  batches of up to 20 calls with medium reasoning effort. Use those resource lists in
  the inspector.
  Codex session ID 01a207b3-4bb0-7eb1-9472-484dc54f9d5c.
- Show touched resources in an expandable tree. Show files by default and let users
  select other resource types. Switch the session timeline and resource timelines
  together between Time and API cost. In wide windows, size Activity breakdown to fit
  its contents on the left and give Touched resources the remaining width on the
  right. Size the path column to fit its names and give the timeline the remaining
  width. Join single-child directory chains into one path. Draw each action at full
  height.
  Point Taken #65, #72 and #73. Codex session ID `01a20a89-fac7-7b33-abc9-9b1bfa8e7d25`. Codex session ID `01a20e2d-e2e4-7860-96b3-6f75fff6da43`.
- Use compact, even rows for files and folders. Use the session timeline's
  target colors, brighter shades and icons for edits and runs in the resource
  timelines. Point Taken #81.
  Codex session ID 01a20d11-4e43-7ee0-bc64-0a73729ea0bb.
- Within each folder, order files by the start of their first matching call. Order
  folders by the earliest matching file access in each folder tree.
  Codex session ID 01a20d11-4e43-7ee0-bc64-0a73729ea0bb.
- Keep the labelled tool calls in [the test suite](../../../tests/SessionClassification/README.md).
  Run the paid accuracy test against the Xcmd classifier only on explicit request.
  Codex session ID 01a20850-692e-7061-abce-33820fe459e5.
- Provide a separate C# classifier for offline review of recorded file actions by
  agent message block. Count `locate`, `read`, `edit` and `execute`. Count separate
  actions for the same file when they occur. Count creation and deletion as edits,
  and only the entry point file as executed. Use synthetic cases in the shared test
  suite and keep private sessions out of it.
  [Codex turn 2](../../codex-sessions/2026-12-01T20-52-39Z-01a23361-86e2-7142-9b42-eba031ac0daf.md#turn-2) [Codex turn 9](../../codex-sessions/2026-12-01T20-52-39Z-01a23361-86e2-7142-9b42-eba031ac0daf.md#turn-9) [Codex turn 11](../../codex-sessions/2026-12-01T20-52-39Z-01a23361-86e2-7142-9b42-eba031ac0daf.md#turn-11).

### Rejected Decisions

- Use action colors for call captions and show an equal share of API cost in
  Calls. Point Taken #186 moved action colors to a bar that shows added context.
  Point Taken #179. Codex session ID `01a257ff-6c59-7fc0-91e0-94a5fed23e30`.

- Put action names and the total API batch cost on a second line in Calls.
  The user asked for row colors and one line per call.
  Point Taken #179. Codex session ID `01a257ff-6c59-7fc0-91e0-94a5fed23e30`.

- Use estimated tokens as the default timeline axis and the default activity sort
  metric. The approved API cost specification replaced estimated tokens with API cost.
  Point Taken #60, #68 and #76. Codex session ID `01a20e2d-e2e4-7860-96b3-6f75fff6da43`.

- Use file detection rules first and call Luna only for uncertain tool calls in Files
  Coverage. The user later asked for Luna to return resources for each call with its
  classification.
  Codex session IDs `01a20095-f346-7aa1-bffe-b63fc3b3d258` and `01a207b3-4bb0-7eb1-9472-484dc54f9d5c`.

- Draw action icons in a separate row below the timeline blocks. The user moved the
  icons onto the blocks.
  Codex session ID `01a20cd8-9aeb-7db2-896f-4640815be77a`.

- Darken the target color for edits and runs. The user chose a more saturated shade.
  Codex session ID `01a20cd8-9aeb-7db2-896f-4640815be77a`.

- Show a permanent legend beside the session timeline. The user removed the legend.
  Point Taken #85. Codex session ID `01a20d11-4e43-7ee0-bc64-0a73729ea0bb`.

- Show three resources directly and collapse larger lists. The user removed the
  disclosure control and asked for comma-separated groups.
  Point Taken #109 and #110. Codex session ID `01a20faa-fd7c-75e1-a059-002d7e87c8c7`.

- Arrange Activity breakdown and Touched resources vertically in wide windows. The
  user restored the side-by-side layout.
  Codex session ID `01a20a89-fac7-7b33-abc9-9b1bfa8e7d25`.
