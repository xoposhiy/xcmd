---
title: "Transfer entries"
---

As a user, I want to copy or move selected entries with an editable destination so that
I can place files where I intend.

File copies preserve creation, modification and access times, the Hidden, ReadOnly,
System and Archive attributes, and NTFS alternate data streams. Copies inherit
permissions from the destination folder. If the destination cannot preserve the
streams, the copy fails and any existing destination file is kept.

After a folder is copied successfully, only newly created folders receive the source
folder's times and attributes.

### Implementation decisions

- Use F5 to copy files and directory trees, including empty folders, and F6 to move
  them. For a move across drives, remove a source only after its copy succeeds. The user
  accepted the proposed file-operation batch.
  Sources: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 1](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-1); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 2](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-2).

- Ask for confirmation on F5 and F6. Keep the operation verb visible in the dialog body
  as well as its title. Preserve panel position after the transfer.
  Sources: [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 3](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-3); [2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md → Turn 4](../../codex-sessions/2026-11-10T17-42-56-01a1c657-5941-7960-adcb-f3b2b3198e58.md#turn-4).
