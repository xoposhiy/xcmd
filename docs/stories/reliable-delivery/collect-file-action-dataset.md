---
title: "Collect a file action dataset"
---

As a developer, I want to collect and label real file actions from Codex and
Claude Code tool calls so that I can build a reference dataset for testing file
action recognition.

### Implementation decisions

- Keep SMiner and its live local dataset in the Xcmd workspace. See the
  [collection guide](../../../tools/sminer/README.md#collect).
  Codex session ID `01a266dd-e842-7240-a5bd-ccc8017b0c98`.
