---
title: "Run command"
---

As a user, I want to run commands or change directories from the active panel so that I
can start work without re-entering its directory context.

### Implementation decisions

- Use a compact command line for quick program launch through Windows ShellExecute.
  Run programs in the active panel directory and have `cd` change that panel. To open
  a terminal in the panel directory, launch a program such as `cmd`.
  Source: [2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md → Turn 1](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-1).

- Accept either path separator in `cd` and an extra slash before the drive letter. For
  a file, open its folder and place the cursor on the file. For a missing path, open
  the deepest existing parent and report the missing part in the status bar.
  Point Taken #123. [Codex turn 1](../../codex-sessions/2026-11-30T09-16-24Z-01a22bbd-b9bf-7171-be97-fbf3caead3f3.md#turn-1).

- Left/Right moves focus to the command line; Up/Down returns it to the file panels.
  Escape clears the command and returns focus to the panels.
  Sources: [2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md → Turn 1](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-1); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 3](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-3).

- Ctrl+C with no selected command text copies the whole command. Preserve the useful
  right end of a long working-directory prompt and keep launch errors short.
  Source: [2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md → Turn 1](../../codex-sessions/2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md#turn-1).

### Rejected Decisions

- Use an embedded terminal with a shell selector. The user ended the experiment and
  chose the Windows Shell quick-launch line.
  [Codex turn 1](../../codex-sessions/2026-11-10T10-19-47-01a1c4c1-a412-77e3-82ee-5b443669ac35.md#turn-1) [Codex turn 1](../../codex-sessions/2026-11-10T10-33-24-01a1c4ce-1b81-7100-ac29-1fb6be310a0c.md#turn-1).
