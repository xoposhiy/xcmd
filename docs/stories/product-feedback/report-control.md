---
title: "Report control"
---

As a user-developer, I want to select a control and describe the change I need so that I
can give the development agent feedback with a stable target.

### Implementation decisions

- In Point Taken, use the wheel or Up and Down to move between the control under the
  pointer and its ancestors. Save the selected control when the user confirms the
  report target.
  Point Taken #125. [Codex turn 1](../../codex-sessions/2026-11-30T10-05-54Z-01a22beb-0bf2-7ec1-a07a-b727f691f7a4.md#turn-1).

- Include the control's source ID path from the window to the selected control
  in Point Taken reports. Include the Git view type when the target is in a
  Git panel. Point Taken #114.
  Codex session ID 01a214c8-6de9-7aa3-9350-5e9cd9dd2bd6.

- Use Point Taken as the shared tracker. Start the report from
  its tray or configured shortcut, and let Xcmd supply the selected control and
  context.
  Point Taken #114 and #125. [Codex turn 1](../../codex-sessions/2026-11-30T10-05-54Z-01a22beb-0bf2-7ec1-a07a-b727f691f7a4.md#turn-1). Integration commit `ce24881`.

- Let the user select an interface element and attach a comment for the agent. Make
  feedback available while a modal dialog is open and keep meaningful labels and other
  visible surfaces selectable.
  Sources: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 6](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-6); [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 7](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-7).

- While picking a feedback target, use Alt+click or Ctrl+click to activate a control
  and continue picking inside the opened menu or list.
  Feedback 01bd18d. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.

- Point Taken highlights the hovered menu item while picking. Xcmd provides the
  bounds of the current target.
  Feedback a782ed1. Codex session ID `01a1ef14-4083-7e53-915f-46aed5aab6cd`.

- Let the user pick individual items in menus, submenus and popup lists.
  Feedback 031532d. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.

### Rejected Decisions

- Point Taken replaced the standalone feedback controls. Put Feedback and Notes at the right of the main
  status bar.
  Source: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 5](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-5).

- Point Taken replaced the standalone comment dialog. Open the dialog on the first
  click of a highlighted target.
  [Codex turn 11](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-11).
