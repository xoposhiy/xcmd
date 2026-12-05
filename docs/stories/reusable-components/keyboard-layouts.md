---
title: "Keyboard layouts"
---

As a developer, I want to translate physical strokes and text through installed Windows
layouts so that I can add layout-aware typing features without duplicating native input
handling.

### Implementation decisions

- Interpret Alt name-search input through the installed keyboard layouts, so a physical
  sequence such as `еуые` can match `test`.
  Source: [2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md → Turn 7](../../codex-sessions/2026-11-09T19-49-39-01a1c1a4-fdf2-7172-84c8-c549a746618d.md#turn-7).

- When a launch fails because the command was typed in the wrong keyboard layout,
  retry with the corresponding command in the correct layout.
  Feedback c211d54. [Codex turn 11](../../codex-sessions/2026-11-16T09-54-18-01a1e390-7589-7560-87d3-1720ccec7f13.md#turn-11).
