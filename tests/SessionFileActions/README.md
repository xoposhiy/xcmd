# Recognize file actions in a session

From the repository root, build the probe and pass it a Codex or Claude JSONL transcript.

```powershell
. ./scripts/BuildEnvironment.ps1
dotnet build tests/Xcmd.Probe/Xcmd.Probe.csproj -c Release -r win-x64
dotnet tests/Xcmd.Probe/bin/Release/net10.0/win-x64/Xcmd.Probe.dll --file-actions "C:/traces/session.jsonl"
```

The recognizer uses the tool call and its recorded working directory. Each JSON
output line contains one call and its recognized absolute file paths. The call
ID is the 1-based transcript line with the request. When several calls share a
line, the second and later calls get a suffix such as `.2`.

```json
{"call":"7","files":[{"path":"C:/repo/docs/help.md","action":"ReadPart"},{"path":"C:/repo/docs/setup.md","action":null}]}
```

| Action | Meaning |
| --- | --- |
| `ReadFull` | The tool delivered the full contents. |
| `ReadPart` | The tool delivered a fragment or the evidence leaves the extent of the read uncertain. |
| `WriteFull` | The tool created or replaced the full contents. |
| `WritePart` | The tool changed part of the contents. |
| `null` | The tool identified a path. |

Use `--through-line N` to read through a physical line, or `--calls N,N,...`
to select requests by line after joining their results. A call can appear
before its result arrives. Later Codex polls update the original call.

## Benchmark

The [SMiner benchmark](../../tools/sminer/README.md#benchmark) runs the same
recognizer against the local dataset of automatically labeled tool calls.

Pass `--reference PATH` with a JSONL file in the same format as the output.
The probe compares distinct keys and reports matched, predicted and reference
counts, precision and recall at three levels.

- Path uses the call and path.
- Family also uses Read or Write. A path-only prediction has no family key.
- Action uses the exact action.

For example, `ReadPart` and `ReadFull` for the same path in the same call
match on path and family. Keep private reference files and transcripts outside
the shared suite.

## Extend and test

`RecordedToolCall` normalizes tool input and result metadata in Infrastructure.
`FileActionRecognizer` combines predictions in Core. Add a recognizer to its
list to handle more tool or output formats. Add a synthetic case in
`tests/Xcmd.Probe/Scenarios/FileActionScenarios.cs` and run
`./scripts/Run-Tests.ps1 -Filter session-file-actions -NoPublish`.

## Measured source and text reads

The earlier classifier measured one file in one labeled block. The scores exclude independently reviewed files that the agent created and later read. These are repeat measurements on previously examined cohorts.

| Cohort | Matched / predicted / reference | Precision | Recall |
| --- | ---: | ---: | ---: |
| Five December sessions | 142 / 142 / 150 | 100.0% | 94.7% |
| Four of those sessions outside classifier development | 104 / 104 / 111 | 100.0% | 93.7% |
| Original control | 67 / 67 / 68 | 100.0% | 98.5% |
| Replication test | 15 / 17 / 15 | 88.2% | 100.0% |
| Follow-up test | 4 / 4 / 5 | 100.0% | 80.0% |
