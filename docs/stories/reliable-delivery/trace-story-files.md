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

- Rank stories by their implementation file count or test file count. Rank files
  by the number of distinct stories or epics linked to them. Try a treemap with
  nested directories and files, area based on file size, and color based on a
  mapping metric. Use the reports to find cases worth reviewing.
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

- Show a compact implementation matrix with source files under `src/` in rows
  and all stories in columns. Use green for an implementation link and white
  for an empty cell. Show the file and story on hover. Keep epic reading order
  and source directories as order options. Let the developer group either
  axis by shared links and place files linked to one story after shared files in
  that order. Offer a dependency order that keeps cycles together. Scale file
  row height by file size and show the size in cell details. Show headers with
  hover details for epics and the source directory tree in their respective
  orders. Within each directory, offer orders by fewer color
  transitions, shared stories and file paths. Show the number of color transitions
  between adjacent files within directories so the orders can be compared.
  Leave JSON resources, lock files and licenses outside the matrix. Keep source
  files with no story links visible so missing annotations can be found.
  Codex session ID `01a1f431-c0b8-7ff0-9500-bc489b2a7bce`.

- Before each commit, review story references for changed source files and update the
  catalogue when needed. Historical mappings can help initial annotation, but every
  source file must be reviewed against its actual responsibility.
  Sources: [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 1](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-1); [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 5](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-5).
