---
title: "View recent agent sessions"
---

As a user, I want to see my recent agent sessions and open a session’s project
folder so that I can find the work I am looking for.

### Implementation decisions

- Keep Ctrl+D and Alt+Down available in the session list. Include All Agent Sessions
  in History and show the panel’s current directory there while it shows sessions, so
  the user can return to files.
  Codex session ID 01a214c8-6de9-7aa3-9350-5e9cd9dd2bd6.
- Keep the Home folder and Drive root shortcuts available in the session list.
  Open the destination in the active panel and return focus to files.
  Point Taken #149. Codex session ID `01a25044-90ee-7932-b7f2-6c1d8d6f3345`.
- Use Ctrl+Left or Ctrl+Right on a session to open its project folder in the other
  panel.
  Point Taken #39. Codex session ID `01a20024-3466-7680-b829-784bc0a74a0a`.
- Mark sessions with complete Luna results in the list so users can see which
  sessions already have all calls classified. Show a size that is quick to
  read for each session. Use the short label Claude in the Agent column.
  Point Taken #64. Codex session ID 01a20814-7061-7c11-ba7f-e584674e688b.
- Show transcript sizes in whole KiB with the suffix `K`. Right-align the size values
  so they are easy to compare.
  Point Taken #87. Codex session ID 01a20d43-56bc-7101-ba17-d594796a4a04.
- Use one footer line for session count and the selected session’s user prompts, tool
  calls and model. Separate the footer from the list with a line.
  Point Taken #48 and #97. Codex session IDs `01a207d0-dfad-7c01-89a6-e6ae815ea892` and `01a20ef4-bc33-7d01-ab23-94751e719902`.
- Use Alt+F1 or Alt+F2 to choose the panel source. Mark the current source in the
  chooser, and leave the session list open when Escape is pressed.
  Point Taken #34 and #35. Commit `f04f656`.
- Put Project before Topic. Show the session’s launch directory on hover and
  distinguish agent names by color.
  Point Taken #39. Commit `f04f656`.
- Show relative times for updates within the last 24 hours and the date and time for
  older updates. Let the user sort the session list by its columns.
  Point Taken #36 and #37. Commit `f04f656`.
- Use the local Codex transcript's modification time when a live transcript is
  newer than the update time reported by Codex.
  Point Taken #164. Codex session ID `01a25699-bffa-7022-812c-48a67282a6a1`.
