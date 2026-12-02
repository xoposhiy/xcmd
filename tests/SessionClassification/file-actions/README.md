# Classify file actions in a session

From the repository root, build the probe and pass it a Codex or Claude JSONL transcript.

```powershell
. ./scripts/BuildEnvironment.ps1
dotnet build tests/Xcmd.Probe/Xcmd.Probe.csproj -c Release -r win-x64
dotnet tests/Xcmd.Probe/bin/Release/net10.0/win-x64/Xcmd.Probe.dll --file-actions "C:/traces/session.jsonl"
```

The classifier runs offline in .NET. Each JSON output line represents a message block. `boundary` is the 1-based transcript line where the block starts, or zero for calls before the first message. `files` maps each path to its observed actions.

| Action | Evidence |
| --- | --- |
| `locate` | A tool identified the file, for example in a directory listing. |
| `read` | The tool returned content from the file. |
| `edit` | The agent created, changed, moved or deleted the file. |
| `execute` | The agent ran the file as an entry point. |

A read, edit or execution also counts as a locate. `created_then_read` lists files in the block for which the session shows that the agent created the file instance and later read its contents. An overwrite alone does not establish creation.

Paths under the recorded project root are project-relative. Pass `--home PATH` or `--git-root PATH` when you know those directories. To evaluate part of a transcript, use `--through-line N` to stop at a physical line and `--calls N,N,...` to select calls by line. Earlier unselected calls still contribute to session state.

## Extend and test

`FileActionTranscript` in Infrastructure reads tool requests, results and message boundaries. In Core, `FileActionSession` handles native tools, `CommandOperands` handles shell arguments, and `ShellOutput` handles command results. `RecordedPaths` and `GitFileEvidence` resolve paths. `FileLifetimes` tracks creation, removal, moves and read order across blocks.

Add a synthetic case in `tests/Xcmd.Probe/Scenarios/FileActionScenarios.cs`. Run `./scripts/Test-Xcmd.ps1 -Filter session-file-actions -CheckOnly` to verify it.

## Measured source and text reads

Each observation is one file in one labeled block. The scores exclude independently reviewed files that the agent created and later read. These are repeat measurements on previously examined cohorts.

| Cohort | Matched / predicted / reference | Precision | Recall |
| --- | ---: | ---: | ---: |
| Five December sessions | 142 / 142 / 150 | 100.0% | 94.7% |
| Four of those sessions outside classifier development | 104 / 104 / 111 | 100.0% | 93.7% |
| Original control | 67 / 67 / 68 | 100.0% | 98.5% |
| Replication test | 15 / 17 / 15 | 88.2% | 100.0% |
| Follow-up test | 4 / 4 / 5 | 100.0% | 80.0% |
