# SMiner

Collects a pre-labeled dataset of file actions in Claude Code and Codex CLI tool
calls. See the [specification](docs/dataset-collector.md).

## Build

Run the commands below from the Xcmd repository root. SMiner uses the SDK
pinned in [global.json](../../global.json).

```powershell
. ./scripts/BuildEnvironment.ps1
dotnet test tools/sminer/Sminer.slnx -c Release -r win-x64 -p:Platform=x64
```

## Collect

The collector and its hooks use the copy published by `./tools/sminer/build.ps1`
under `tools/sminer/bin`. Stop the collector before you publish this copy again.

```powershell
./tools/sminer/build.ps1
./tools/sminer/collect.ps1
```

The command asks for administrator rights (ETW needs them) and opens the
collector in a new window. The collector writes to `tools/sminer/dataset`.
Press Ctrl+C in that window to stop it, flush the session copies, and remove
the hooks. Git ignores the dataset because it contains local session data.

- Codex skips new hooks until you trust them: run `/hooks` in Codex once.
- Claude Code sessions that were running before the start may need a review of
  the changed hooks in `/hooks`. New sessions use the hooks at once.
- The first change of a settings file leaves a `.sminer-backup` copy next to it.

The collector window prints a legend at the start and a status line every
minute when the status changes, for example:

```text
Claude: 60/142 labeled, 1 dropped, 326/790 in dataset | Codex: 23/51 labeled, 0 dropped, 103/240 in dataset | 1 in progress
```

Counts are tool calls. In `calls/files`, files are the labels of those calls,
and a file in two calls counts twice. `labeled` and `dropped` count the calls
of this run. `in progress` counts the calls that started and are not labeled
or dropped yet. Warnings follow the counts only when ETW delivers file events
late or loses them.

## Benchmark

```powershell
dotnet run --project tools/sminer/src/Sminer -c Release -r win-x64 -- benchmark
```

The benchmark runs the current Xcmd FileActions recognizer on the tool calls in
`tools/sminer/dataset`. It prints coverage, precision, recall, F1, and error
counts for paths, families (Read and Write), and exact actions. The last line
gives the new directory under `tools/sminer/runs` with `summary.json` and
`predictions.jsonl` and `calls.jsonl`. The call file keeps the dataset labels
used by the run. The JSON summary also shows scores by agent and tool and
lists the calls that could not be matched by ID to the saved transcript.

Pass `--snapshot PATH/summary.json` to compare recognizer builds on the same
call rows and the same transcript records. Use `--calls-from PATH/summary.json`
to keep those call rows and use updated transcript copies. This can add results
for calls whose session copies were incomplete when the earlier run started.

### Find differences from the terminal

```powershell
dotnet run --project tools/sminer/src/Sminer -c Release -r win-x64 -- differences --result missed --value Write.Part --limit 0
dotnet run --project tools/sminer/src/Sminer -c Release -r win-x64 -- differences --result missed --value Write.Part --tool Bash --limit 5 --details
```

`differences` uses the latest saved run. Pass `--run DIR` to choose another run
by its full path or directory name. The command uses the recorded dataset
inputs and saved predictions for that run. It lists every matching call by
default, with the calls that have the most matching differences first. Use
`--limit 0` for counts by agent and tool, `--limit N` for a sample, or
`--call ID` to inspect one call. Add `--agent NAME` or `--tool NAME` to
filter further. `--details` adds the working directory, input, and output used
by the recognizer. The input for native tools shows the normalized arguments.

Use `--level path|family|action` and
`--result missed|extra|full-as-part|empty-read` to choose an error category.
The default level is `action`. `--value Read` or `--value Write` selects a
family and `--value Read.Full`, `Read.Part`, `Write.Full`, or `Write.Part`
selects an exact action. With no result filter, the list includes missed,
extra, and Full→Part differences.

## Review

```powershell
dotnet run --project tools/sminer/src/Sminer -c Release -r win-x64 -- review
```

Open http://127.0.0.1:5177/ and use **Run** to select a benchmark by its date
and time. The newest run opens first. Reload refreshes the list. Links keep
the selected run. Use `--runs DIR` to open a different runs directory,
`--predictions FILE` to set the initial predictions, or `--port PORT` to
change the local port. If no run is available, Review opens
`predictions.jsonl` in the dataset directory.

Review uses the saved call labels for each run. For older runs it reads the
dataset snapshot named in the summary. If those labels have changed, Review
shows the saved totals and confusion matrices. Predictions have one row per call.
An empty `files` list records a call with no predicted paths. A call without a
row stays outside the comparison.

```json
{"agent":"Codex","sessionId":"session-id","callId":"call-id","files":[{"path":"C:/repo/docs/help.md","action":"Read.Part"}]}
```

The overview shows precision, recall, and F1 on three levels, as in the
recognizer benchmark: `Path` compares the file paths of a call, `Family`
compares Read and Write for each path, and `Action` compares the full action.
The Scores table splits `Family` into Read and Write, and each of them into
the Full and Part actions. The bottom of the table shows tools with action
scores in the current view. Two confusion matrices show paths by their dataset
and recognizer categories, one by families and one by actions. `None` means
that the side has no such path, and `Path only` means a path without an action.

The filters above Scores apply to the overview and its error links. Select
Claude, Codex, or both. Clear the last selected agent to restore both. Select
Git for tracked and untracked paths, Non-Git for
outside and ignored paths, or select each state on its own. The dataset stores
the state of each labeled file. Predicted paths that the dataset has no label
for get their current state from git.

Dataset, Predicted, and Matched show counts. Missed, Extra, and Full→Part
show whole percentages with counts below them. These three percentages use
the Dataset count (Matched + Missed + Full→Part). Extra can exceed 100%. A
dash shows that the Dataset count is zero. Each confusion cell uses the total
number of paths in its matrix.
Precision, recall, and F1 use a red-to-green scale. In each confusion matrix,
stronger colors mark larger counts within the cells for matches, errors, or
Full→Part.

When the recognizer gives both the Full and the Part action of one family for
a path, the Full action counts.

Two kinds of differences have their own groups:

- `Full→Part`: the dataset has `Read.Full` or `Write.Full`, and the recognizer
  has the `Part` action of the same family. These paths do not count in
  `Missed`, `Extra`, precision, recall, and F1.
- A predicted read of an empty file does not count. The dataset stores the
  file size in each label when a snapshot is available. A read of an empty
  file leaves no lines to label.

Select a missed or extra percentage, a row name, or a matrix cell to open
the errors. The list on the left shows the calls with these errors. The right
side shows the paths of the selected call with the dataset and recognizer
actions, and the call input and output. Select a path to highlight its dataset
evidence and the lines that name the file. Press `j` and `k` to move through
the list and `Esc` to return to the overview. The address of the page links to
the selected call.

## Refresh reference labels

After a change to SMiner's labeling rules, use `relabel` to apply those rules
to the stored candidates, snapshots, and transcripts. Stop the collector first.
The command rewrites the dataset labels in place. Start a new benchmark
afterward so that the run uses the refreshed labels.

```powershell
dotnet run --project tools/sminer/src/Sminer -c Release -r win-x64 -- relabel
```
