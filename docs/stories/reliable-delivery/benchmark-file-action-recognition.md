---
title: "Benchmark file action recognition"
depends_on:
  - collect-file-action-dataset
---

As a developer, I want to compare file action recognition against the same
labeled tool calls across runs so that I can measure changes in accuracy and
find the calls the recognizer gets wrong.

### Implementation decisions

- Use the same recognizer in the inspector and the offline benchmark. Measure
  path, read or write family, and exact action matches separately. Use synthetic
  cases in shared tests and keep private sessions outside the suite. See the
  [file action recognizer guide](../../../tests/SessionFileActions/README.md).
- Keep the C# benchmark in the Xcmd workspace. Use SMiner Review to inspect
  benchmark results. See the [benchmark guide](../../../tools/sminer/README.md#benchmark).
  Codex session ID `01a266dd-e842-7240-a5bd-ccc8017b0c98`.
- In SMiner Scores, filter by agent and Git state. Select both agents again
  when the last agent is cleared. Show tools with action scores in the current
  view. Show counts in Dataset, Predicted, and Matched. Use Dataset as the
  base for the Missed, Extra, and Full→Part percentages. Use color scales for
  precision, recall, F1, and the confusion matrices.
  Codex session ID `01a266ff-8915-7912-b1f4-9a77c73c1e4f`.
- Save benchmark runs with their date, scores, predictions, and call labels.
  Let developers select a saved run by date in SMiner Review.
  Codex session ID `01a266ff-8915-7912-b1f4-9a77c73c1e4f`.
