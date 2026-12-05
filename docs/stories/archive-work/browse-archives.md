---
title: "Browse archives"
---

As a user, I want to enter supported archives and nested members so that I can inspect
their structure before extracting.

### Implementation decisions

- Enter opens a recognized archive as a filesystem. Ctrl+PgDown tries to enter a file as
  an archive regardless of extension, including archive-based Office documents and
  self-extracting executables. Ctrl+Enter followed by Enter remains a way to open the
  archive through Windows Shell.
  Source: [2026-11-11T10-04-57-01a1c9da-6ac4-7363-bb58-482d3573c0d5.md → Turn 3](../../codex-sessions/2026-11-11T10-04-57-01a1c9da-6ac4-7363-bb58-482d3573c0d5.md#turn-3).
