---
title: "Choose a view mode"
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

- Use `4` for the Specialized view. Choose the viewer for the file format: show
  images as pictures and JSON or JSONC as structured data. Keep source text as the
  default for JSON. Use `1` to return to source text and keep the reading position.
  Codex session ID 01a1f62d-0874-7502-b876-7ae1605fa773.

- Keep the interaction rules for [Structured JSON](../../archive/structured-json-viewer.md).
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 2](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-2); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 3](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-3); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- For that structured mode, use Alt+Up/Down for siblings, Alt+Left for the parent,
  Alt+Right for the first child and Space to fold or unfold the current container.
  Parent navigation does not fold it, sibling navigation skips expanded descendants, and
  movement stops at a boundary.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 3](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-3); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 4](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-4); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- In the accepted structured design, a compact container occupies one line, with an
  explicit ellipsis and hidden-item count when needed. Expanding shows immediate
  children while nested containers start compact. Keep the current line stable on
  screen, retain nested fold choices, show the current structural path, and allow mouse
  text selection and copying. Search includes folded contents and reveals a matching
  path; UI ellipses must not replace source data on ordinary copy.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 3](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-3); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- For structured layout actions, define peers by the nearest containing array and
  the same relative path inside its elements. Nested arrays form their own groups.
  Show the layout group path.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 4](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-4); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- In the structured design, Ctrl+Alt+Up/Down visits the same field in the previous/next
  peer, skipping missing fields and reporting the skipped count. Ctrl+Alt+Left folds
  peer containers; Ctrl+Alt+Right unfolds them without recursively unfolding their
  contents. Ctrl+Space copies the current container's nested fold layout to its peers.
  Group layout actions keep the cursor in place and change neither data nor field order.
  Sources: [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 4](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-4); [2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md → Turn 5](../../codex-sessions/2026-11-17T11-39-42-01a1e917-525a-7c12-b895-6a749ace604b.md#turn-5).

- In Structured mode, Ctrl+Alt+Up/Down also visits the same field in records
  stored under object keys. Use source order and show the navigation group path
  when it differs from the layout group path.
  Codex session ID 01a1f62d-0874-7502-b876-7ae1605fa773.
