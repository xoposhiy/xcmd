---
title: "Trace story files"
depends_on:
  - browse-stories
---

As a developer, I want to see the files that implement or test a user story so that
I can locate related code and review how responsibilities are spread across files.

### Implementation decisions

- Store file-level links in comments at the start of source files, with separate
  `implements` and `tests` relations. Infrastructure files should map to their own
  developer stories rather than inheriting every product story that uses them.
  Sources: [2026-11-15T21-30-25-01a1e0e7-6a7f-7412-a459-a2b907ba6881.md → Turn 1](../../codex-sessions/2026-11-15T21-30-25-01a1e0e7-6a7f-7412-a459-a2b907ba6881.md#turn-1); [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 1](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-1); [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 4](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-4); [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 5](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-5).

- Rank stories by implementation or test file count. Rank files by the number of
  distinct stories or epics they serve. Show a treemap with nested folders and files,
  sized by file size.
  Codex session ID `01a1ee05-92a1-7883-94d6-647f83318fc3`.

- Outline the full directory rectangle when the pointer is over its treemap label,
  including for nested directories.
  Codex session ID `01a1ee05-92a1-7883-94d6-647f83318fc3`.

- Show named subfolders inside larger folders in the treemap overview. Let the
  developer open a folder to see the individual files it contains.
  Codex session ID `01a1ee05-92a1-7883-94d6-647f83318fc3`.

- Show individual files inside their folders in the treemap. Label folders and show
  small file names where the full name fits. Give each file tile a tooltip with its
  full path. Use file size for area and story or epic links per KiB for color.
  Codex session ID `01a1ee1c-f487-78a2-bba9-c3937474ba40`.

- Prefer wider file tiles and use regular-weight file names so more names fit. Lay
  out siblings from darker to lighter, starting at the top left. Within the same
  color band, place larger tiles first.
  Codex session ID `01a1ee1c-f487-78a2-bba9-c3937474ba40`.

- Show a compact implementation matrix with production source files in rows and
  stories in columns. Use green for implementation links and white for empty cells.
  Show the file and story on hover and scale row height by file size. Keep eligible
  files with missing story links visible. Leave out JSON and similar files that
  cannot carry a source comment.
  Codex session ID `01a1f431-c0b8-7ff0-9500-bc489b2a7bce`.

- Group stories by epic using the catalogue order, or group stories with shared
  files together. Group files by source directory or by shared stories. In the shared
  story order, place files linked to one story after the shared files. Offer
  dependency order where file dependency data is available, and keep cycles together.
  In directory order, show nested directories and offer several orders within each
  directory. Show the number of color changes between adjacent files.
  Codex session ID `01a1f431-c0b8-7ff0-9500-bc489b2a7bce`. [Codex turn 9](../../codex-sessions/2026-12-05T11-23-50Z-01a245f2-33e8-7e10-9c92-8cecece1ab0d.md#turn-9) [Codex turn 10](../../codex-sessions/2026-12-05T11-23-50Z-01a245f2-33e8-7e10-9c92-8cecece1ab0d.md#turn-10).

- Before each commit, review story references for changed source files and update the
  catalogue when needed. Historical mappings can help initial annotation, but every
  source file must be reviewed against its actual responsibility.
  Sources: [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 1](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-1); [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 5](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-5).

### Rejected Decisions

- Use the file relationship graph in Story Explorer to show files that share stories,
  with node color by directory and size by file size. The user removed the graph view
  after reviewing it.
  Codex session ID `01a1f431-c0b8-7ff0-9500-bc489b2a7bce`.
