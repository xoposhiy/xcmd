---
title: "Check recognized file actions"
role: developer
depends_on:
  - agent-session-turns-spending
---

As a developer, I want to compare each recorded tool call with the file actions
the inspector found in it so that I can trust the file views and fix the cases
the inspector gets wrong.

### Implementation decisions

- In Tool Calls, show the same API tool batch number as in Read order.
  Point Taken #176.
- In Tool Calls, show useful arguments for standard Claude tools, such as a Grep
  pattern and search path or a Read file path. Show the tool name once.
  Point Taken #177.
- In Tool Calls, keep each tool call on one line. Place the Added context
  chart to its left. Use the Trace chart with a blue read bar, an orange
  write bar, and a white circle for other actions. The chart area shows the
  new input tokens from the call's result. Show the amounts on hover. Use
  the request that received the result, split its new input evenly across
  results received together, and mark each share with `≈` in the tooltip.
  Keep input that cannot be linked to results and model output in the
  request total. Use the same chart scale across the session.
  Point Taken #186, #192 and #202.
- Open Tool call in a larger dialog on the left side of the inspector.
  Select Input first and indent recorded JSON input. Point Taken #178.
- In the Files tab, show paths and any full or partial read and write actions
  for the selected call. Use the same recognition rules for Codex and Claude.
  Resolve paths using facts recorded in that call and its working directory.
  See the [recognizer specification](../../archive/session-file-action-recognizer.md).
  Codex session ID `01a26220-eb27-7de2-945f-976160284131`.
- In Tool call, show the full token usage of the API response that issued the
  call. Show total input, uncached input, cache reads and writes, total output,
  and reasoning tokens when recorded. Point Taken #189.
- Use the recorded command as the caption in Tool Calls and in the Tool call dialog.
  Show the name and useful arguments for other tools. Keep the full input in
  the Input tab. Codex session ID `01a25b90-8da4-7903-a76f-f6baba8d3eb1`.
- Count effects reported by the command that produced them. Reading a saved
  build log does not edit the files listed in it. Point Taken #194.
- Record no file actions when PowerShell fails to parse a command. A
  diagnostic-only result does not prove a read. Keep read evidence from
  commands that return file content before a later failure. Point Taken #205.
- Use the same recognizer in the inspector and the
  [offline benchmark](../reliable-delivery/benchmark-file-action-recognition.md).
- Keep Codex and Claude Code tool formats separate from shared file action
  rules. Group shared rules by the evidence they use and keep one recognition
  entry point. Codex session ID `01a267f2-1401-7291-847a-b642179da404`.

### Rejected Decisions

- In Tool call, show read, edit and execute actions with their paths. Point
  Taken #184. Codex session ID `01a25c4a-1894-71f1-bd46-ad2a884074c4`.
  The recognizer specification replaced these labels with full and partial
  reads and writes, and path mentions.
- In the offline classifier, group actions by message block and count locate,
  read, edit and execute. Count creation and deletion as edits and only the
  entry point file as executed. The recognizer specification now defines
  predictions and benchmark scores per tool call.
  [Codex turn 2](../../codex-sessions/2026-12-01T20-52-39Z-01a23361-86e2-7142-9b42-eba031ac0daf.md#turn-2) [Codex turn 9](../../codex-sessions/2026-12-01T20-52-39Z-01a23361-86e2-7142-9b42-eba031ac0daf.md#turn-9) [Codex turn 11](../../codex-sessions/2026-12-01T20-52-39Z-01a23361-86e2-7142-9b42-eba031ac0daf.md#turn-11).

- Show a bar on the right of each call with separate colors for execute and
  other actions and a visible token count. Point Taken #202 replaced the bar
  with the Trace chart and moved the token count to the tooltip.
  Point Taken #186 and #192.
- Split the issuing response's new input and output evenly across its calls.
  Point Taken #192 moved the result tokens to the calls that returned them.
  Point Taken #186.
- Use action colors for call captions and show an equal share of API cost in
  Calls. Point Taken #186 moved action colors to a bar that shows added context.
  Point Taken #179. Codex session ID `01a257ff-6c59-7fc0-91e0-94a5fed23e30`.

- Put action names and the total API batch cost on a second line in Calls.
  The user asked for row colors and one line per call.
  Point Taken #179. Codex session ID `01a257ff-6c59-7fc0-91e0-94a5fed23e30`.
