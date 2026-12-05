---
title: "Report control"
---

As a user-developer, I want to select a control and describe the change I need so that I
can give the development agent feedback with a stable target.

### Implementation decisions

- In Point Taken, use the wheel or the Up and Down arrow keys to move from
  the control under the pointer to its parents and back. Show the bounds of
  the selected control and save that control when the user clicks. Point Taken #125.
  Codex session ID 01a22beb-0bf2-7ec1-a07a-b727f691f7a4.

- Include the control's source ID path from the window to the selected control
  in Point Taken reports. Include the Git view type when the target is in a
  Git panel. Point Taken #114.
  Codex session ID 01a214c8-6de9-7aa3-9350-5e9cd9dd2bd6.

- When Point Taken is installed, use its tray or configured shortcut to start a
  report. Xcmd supplies the selected control and its context. The viewer includes
  the selected text and syntax. Start a new pick in an open modal dialog to
  report one of its controls.

- Let the user select an interface element and attach a comment for the agent. Make
  feedback available while a modal dialog is open and keep meaningful labels and other
  visible surfaces selectable.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 6](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-6); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 7](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-7).

- In feedback mode, Alt+click or Ctrl+click uses a control and keeps feedback
  mode active. This lets the user open a menu or list before selecting a
  nested target. Show the interaction path in the comment dialog.
  Feedback 01bd18d. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.

- With Point Taken connected, return the bounds and source ID of the control under the
  pointer, including items in open menus. Point Taken shows the source ID beside the corners. In
  standalone feedback mode, Xcmd draws the yellow outline and clears it
  when the item disappears or the comment dialog opens.
  Feedback a782ed1 and Point Taken #27. Codex session IDs
  01a1ef14-4083-7e53-915f-46aed5aab6cd and 01a1fe06-ec37-78d1-a71c-ef8aa1137e46.

- Let the user select individual items in menus, submenus, and popup lists.
  Keep each item's name in the report and use the control's source ID for
  generated list items.
  Feedback 031532d. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.

- Place Feedback and Notes at the right of the status bar when using the combined
  title/menu layout.
  Source: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 5](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-5).

- A click on a highlighted feedback target should open the comment dialog promptly and
  reliably, without requiring repeated clicks.
  Source: [2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md → Turn 11](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-11).
