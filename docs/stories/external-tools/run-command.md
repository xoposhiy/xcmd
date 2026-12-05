---
title: "Run command"
---

As a user, I want to run commands or change directories from the active panel so that I
can start work without re-entering its directory context.

### Implementation decisions

- Use a compact command line for quick program launch through Windows ShellExecute, with
  the active panel directory as the working directory. Handle `cd` by changing the
  active panel. Remove the embedded-terminal experiment and shell-selection UI; typing a
  command such as `cmd` opens a terminal in the current directory.
  Source: [2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md → Turn 1](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-1).

- Accept either path separator in `cd` and an extra slash before the drive letter.
  For a file, open its folder and place the cursor on the file. For a missing path,
  open the deepest existing parent folder and show the missing part in the status bar.
  Point Taken #123. Codex session ID 01a22bbd-b9bf-7171-be97-fbf3caead3f3.

- Left/Right moves focus to the command line; Up/Down returns it to the file panels.
  Escape clears the command and returns focus to the panels.
  Sources: [2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md → Turn 1](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-1); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 3](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-3).

- Ctrl+C with no selected command text copies the whole command. Preserve the useful
  right end of a long working-directory prompt and keep launch errors short.
  Source: [2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md → Turn 1](../../codex-sessions/2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md#turn-1).
