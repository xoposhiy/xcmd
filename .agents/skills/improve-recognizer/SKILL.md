---
name: improve-recognizer
description: Improve the Xcmd FileActions recognizer with the live SMiner dataset.
---

# Goal

Improve the Xcmd FileActions recognizer while preserving its architecture. Each
prediction depends only on the evidence in one recorded tool call.

## Resources

- [FileActions recognizer](../../../src/Xcmd.Core/SessionFileActions/FileActionRecognizer.cs)
  and its [contract](../../../tests/SessionFileActions/README.md).
- [SMiner](../../../tools/sminer/README.md) records real Codex and Claude tool
  calls and labels their file actions automatically. The live dataset is in
  `tools/sminer/dataset`.
- The [C# benchmark and web review](../../../tools/sminer/README.md#benchmark)
  report precision and recall for paths, Read and Write, and Full and Part.
  SMiner's Differences view shows the tool input and output for each disagreement.

## Expected result

Show which cases the recognizer now handles and how the benchmark scores changed
on the same calls. Start the SMiner review server with the final predictions and
open it for the user.
