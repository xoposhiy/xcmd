---
title: "Choose a view mode"
depends_on:
  - open-viewers
---

As a user, I want to choose between general views and a view tailored to the file
format so that I can inspect the file in the form I need.

### Implementation decisions

- Use unmodified number keys to switch inspection modes. Show the current mode and
  detected encoding in the status area. Do not switch into a mode that cannot display
  the file.
  Sources: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 3](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-3); [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 4](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-4).

- Use W to toggle word wrap. Put reading progress near the scrollbar on the right of the
  menu area.
  Sources: [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 3](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-3); [2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md → Turn 4](../../codex-sessions/2026-11-10T23-38-04-01a1c79c-7a8f-7272-944d-0fcc34aa854b.md#turn-4).

- Use `4` for the Specialized view. Show images as pictures and JSON or JSONC as
  structured data. Open JSON as source text by default. Use `1` to return to source
  text and keep the reading position.
  Codex session ID 01a1f62d-0874-7502-b876-7ae1605fa773.

- Show SVG images in the file viewer.
  Point Taken #150. Codex session ID 01a2507b-f6ea-7b53-98b2-2556f4fe4783.

- In Structured view, use Alt+Up and Alt+Down for siblings, Alt+Left for the parent,
  Alt+Right for the first child and Space to fold or unfold a container. Parent
  navigation keeps its fold state. Sibling navigation skips descendants and stops at
  the group boundary.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 3](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-3); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 4](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-4); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- Show a folded container on one line with an ellipsis and item count when needed.
  Expanding it shows immediate children. Keep nested fold choices and show the
  structural path. Search covers folded contents and reveals the match. Mouse
  selection and ordinary copy use the underlying text.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 3](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-3); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- For fold layout actions, find peers at the same relative path in the nearest
  containing array. Nested arrays form their own layout groups. Show the layout group
  path.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 4](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-4); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- Use Ctrl+Alt+Up and Ctrl+Alt+Down to visit the same field in neighboring records,
  skipping missing fields and showing the skipped count. Within array layout groups,
  Ctrl+Alt+Left folds peers, Ctrl+Alt+Right unfolds their outer containers, and
  Ctrl+Space applies the current fold layout. Keep the current row and file contents
  intact.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 4](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-4); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- In Structured mode, Ctrl+Alt+Up/Down also visits the same field in records
  stored under object keys. Use source order and show the navigation group path
  when it differs from the layout group path.
  Codex session ID 01a1f62d-0874-7502-b876-7ae1605fa773.

### Rejected Decisions

- Put Structure on `5` and keep Image as its own mode on `4`. The user combined them
  into Specialized view on `4`.
  [Codex turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5). Codex session ID `01a1f62d-0874-7502-b876-7ae1605fa773`.
