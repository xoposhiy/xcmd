---
title: "View recent agent sessions"
---

As a user, I want to see my recent agent sessions and open a session’s project
folder so that I can find the work I am looking for.

### Implementation decisions

- Keep Ctrl+D and Alt+Down available in the session list. Show All Agent Sessions
  in the Alt+Down list. Show the panel's current directory there while the
  session list is open, so the user can return to files. Point Taken #115.
  Codex session ID 01a214c8-6de9-7aa3-9350-5e9cd9dd2bd6.
- Open the selected session's project folder in the other panel. Keep the session
  selected so the user can continue browsing the list.
  Codex session ID 01a20024-3466-7680-b829-784bc0a74a0a.
- Mark sessions with complete Luna results in the list so users can see which
  sessions already have all calls classified. Show a size that is quick to
  read for each session. Use the short label Claude in the Agent column.
  Point Taken #64. Codex session ID 01a20814-7061-7c11-ba7f-e584674e688b.
- Show transcript sizes in whole KiB with the suffix `K`. Right-align the
  heading and values for comparison. Keep the exact byte count in the tooltip.
  Point Taken #87. Codex session ID 01a20d43-56bc-7101-ba17-d594796a4a04.
- Use one footer line for the session count and the selected session's user
  prompts, tool calls and model. Separate the footer from the list with a line.
  Keep exact token counts in the tooltip. Point Taken #48 and #97.
  Codex session IDs 01a207d0-dfad-7c01-89a6-e6ae815ea892 and
  01a20ef4-bc33-7d01-ab23-94751e719902.
