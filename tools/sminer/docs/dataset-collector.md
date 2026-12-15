# File action dataset collector

The collector builds a pre-labeled dataset for the
[session file action recognizer](../../../docs/archive/session-file-action-recognizer.md).
It watches Codex CLI and Claude Code tool calls while they run and labels the
files of each call.

This project does not build the recognizer. The collector does not repeat the
recognizer rules. It uses what only a live observer can see: the real file
accesses of the processes and the file contents at the time of the call. The
labels can be coarse. The goal is tens or hundreds of thousands of labeled
calls without manual review.

## Label meaning

A label describes what reached the agent or what the agent did. A file access
alone is not a label. For example, `rg -l TODO` opens many files, but the agent
sees only the names of the files that match.

```text
Label = { Path: string, Action?: Action }
Action = Read.Full | Read.Part | Write.Full | Write.Part
```

`Path` is an absolute path to an existing file in the recorded environment.

## Collection

```text
sminer collect     start the collector (needs administrator rights)
sminer hook ...    called by the agent hooks, sends one hook event to the collector
```

1. `collect` installs `PreToolUse` and `PostToolUse` hooks into the user
   settings of Claude Code (`~/.claude/settings.json`) and Codex CLI
   (`~/.codex/hooks.json`). `collect` removes the hooks when it stops.
2. The hook command sends the hook payload to the collector through a named
   pipe and waits for the reply. If the collector does not run, the hook exits
   at once and does nothing.
3. The collector watches file accesses with ETW (kernel file I/O and process
   events).
4. On `PreToolUse`, the collector opens a call window. The window belongs to the
   agent process that started the hook. The collector attributes a file access
   to the window when the accessing process is the agent process or one of its
   descendants and the access happens between `PreToolUse` and `PostToolUse`.
   Overlapping windows of one agent process share the accesses. The content
   check decides the labels.
5. On `PostToolUse`, the collector closes the window, collects candidates, and
   takes a snapshot of each candidate before the hook returns. The next call
   cannot change the files before the snapshot. Before it closes the window,
   the collector waits until ETW delivers the events that happened before
   `PostToolUse`: it creates a marker file in `dataset/.barrier` and waits for
   the event of that file. ETW keeps one buffer for each processor and hands
   the buffers of one flush over in any order, so the first marker can come
   before older events of other processors. The collector waits for a second
   marker, because the buffers of the second flush come after all buffers of
   the first one. A short Claude Code `Write` or `Edit` call writes the file a
   few milliseconds before `PostToolUse`, so its write is often in such an
   older buffer. The status line warns about file events that come after the end of
   their call.
6. The collector waits until the session transcript contains the records of the
   call, then labels the call against those records and drops the snapshot. A
   call without `PostToolUse` for one hour, or without transcript records
   10 minutes after `PostToolUse`, is dropped. A denied or interrupted tool gets
   no `PostToolUse`. The wait is long because a tool can wait for the user
   approval.

Codex asks the user to trust new hooks once with `/hooks`. The installed hook
entry is always the same, so the trust stays valid between runs.

## Candidates

A candidate is a file that can get a label. Candidates come from two sources:

- **File access:** a file that the call window accessed in any way.
- **Mention:** a path or file name in the call input or output that resolves to
  an existing file. Relative paths resolve against the call working directory.
  A relative path also names a file from ETW if it matches the end of the full
  path at a directory boundary. The match ignores case and treats both slash
  styles as the same separator. The relative path names a file only when it
  matches one accessed file. A file name such as `README.md` often matches
  many files that a runtime or a build opens, and then it names none of them.
  A file that the call only opened, for example in a directory listing, gives
  way to the one matching file that the call read, wrote, mapped, or created.

Snapshots skip files that are too large or binary. The collector ignores its own
file accesses and the marker files in `dataset/.barrier`. It also ignores the
accesses to the files that an agent harness writes for itself, such as the
output files of Claude Code background commands in `%TEMP%\claude`. The agent
does not write these files, so they are not actions of the call. A mention of
such a file is still a candidate, so a call that reads the file can get a label.

### Access kinds

| Access kind | Meaning |
| --- | --- |
| `open`, `read`, `write`, `delete`, `rename`, `map` | ETW file events of the call processes. |
| `replace` | An open that created the file or cut it to zero length, for example `>` or `Set-Content`. |
| `read-before-write` | A read before any write of the call to the same file. |
| `modified` | A mentioned file changed during the call, and the call renamed a written file in the same directory. Editors that save through a temporary file give no write events for the target itself. |

## Labeling

The collector compares snapshots with the call text from the transcript, not
from the hook payload. The transcript is the input of the recognizer.

- **Call input** is the text of the tool call: arguments, script, patch.
- **Call output** is the result text that the agent sees.

Text labels use file contents, file accesses, and path mentions. For a Claude
`Read` with no range, a successful result that contains base64 image data
labels the requested file as `Read.Full`. The image result is the evidence
for this label, including when the file has no text snapshot.

### Lines and runs

Comparison works on lines. A line counts as evidence when it is long enough to
be specific. The comparison ignores whitespace differences and the usual
decorations: line number prefixes such as `12\t` or `12→`, grep prefixes such
as `a.md:12:`, and diff markers.

A **run** is a sequence of evidence lines that the file and the call text have
in the same order. Lines that are not evidence, such as blank lines and lone
braces, do not break a run.

### Reads: which file gave the output

Many files share common lines, such as `using` lists, license headers, or
`return true;`. A process can also read files that the agent never sees, for
example the modules of a script runtime. So a shared line alone does not show
a read.

The collector explains the output with files. Each output line goes to at most
one file, and each file line gives at most one output line.

1. Only mentioned files and files that the call read (`read` or `map`) can give
   output lines.
2. First, every file can take runs of at least 3 lines. The file that takes the
   most free output lines goes first. A file that only shares common lines with
   the real source finds its lines taken.
3. Then mentioned files can also take shorter runs, down to single lines, such
   as grep results.
4. A file that took lines gets a read action: `Read.Full` when its lines show
   almost all evidence lines of the file, otherwise `Read.Part`.

When two files give the same lines, a mentioned file goes before a file that
is not mentioned, and a read file goes before a file that was only opened.

### Writes

Claude Code records a structured result when a native `Edit` or `Write`
succeeds. The result names the target and confirms the edit or replacement.
When the target matches the request, the collector labels `Edit` as
`Write.Part` and `Write` as `Write.Full`. This also works when ETW misses the
save through a temporary file.

Otherwise, a write action needs a written file (`write`, `replace`, or
`modified`) that the call text mentions.

| Condition | Label |
| --- | --- |
| One run in the call input shows almost all evidence lines of the new content. | `Write.Full` |
| The call input shows some lines of the new content. | `Write.Part` |
| The input shows no new lines, and the content is the same as a file that the call read. | No write action: a copy. |
| The input shows no new lines, and the call read the file before the write. | `Write.Part`: the call changed the file. |
| The input shows no new lines, and the call replaced the content without a read. | `Write.Full`, for example `>` or a log file of a started process. |
| The input shows no new lines, and the call wrote without a replace or a read. | `Write.Part`, for example `>>`. |

A patch that shows almost every line of the new content still gives
`Write.Part`, because removed lines and hunk headers break the run.

### Other labels

| Condition | Label |
| --- | --- |
| The file is a mention and has no action. | `(path, none)` |
| The file is only a file access and has no action. | No label. The agent did not see the file. |

A file can get a read action and a write action in one call. A file that the
call both reads and writes is compared in the state after the call. This can
give wrong labels, and the dataset accepts this.

Each label records its basis. `content` records lines in the call text,
`accesses` records a write based on access kinds, and `mention` records a
path without an action. `toolresult` records an image delivery or a confirmed
write when the other evidence does not establish the action.

## Dataset

The dataset lives in the `dataset/` directory of this repository and is not
committed.

```text
dataset/
  sessions/claude/...   copies of Claude Code transcripts, with subagent files
  sessions/codex/...    copies of Codex rollout files
  calls/YYYY-MM-DD.jsonl  one labeled call per line
  snapshots/xx/HASH.txt   file contents of relevant candidates, by SHA-256
  dropped.jsonl         dropped calls with the reason
```

The dataset keeps whole session files, not extracts. The recognizer input is
built from them later, either from the JSONL or through the agent APIs, which
read the same files. The collector copies a session file again when the
session grows.

A labeled call refers to its session file and has:

- the agent, session ID, call ID, tool name, and working directory;
- the labels;
- short evidence for each label: the access kinds, the basis, the share of
  matched lines, a few matched lines, and the matched lines of the call text;
- the size of each labeled file snapshot in UTF-8 bytes. A size of zero marks
  an empty file: a read of it leaves no lines in the call text, so the label
  has no action;
- the git state of each labeled file at the time of the call: `tracked`,
  `untracked` (in a repository, not in its index, and not ignored),
  `ignored`, or `outside` (no repository contains the file). The field is
  missing when git fails. `sminer relabel` keeps the stored state;
- the relevant candidates: mentioned files, files that share a line with the
  call text, and read files that a written file can be a copy of. Each
  candidate has its access kinds and the hash of its snapshot.

The relevant candidates give the same labels as all candidates under the rules
used to collect them. [Refreshing the reference labels](../README.md#refresh-reference-labels)
applies the current rules to the saved transcript and candidates. It finds
the mentions of the saved ETW candidates again in the transcript text, so it
can add or remove a path match for such a candidate. It also drops the saved
accesses to agent harness files.

### Call ID

For Claude Code, the hook `tool_use_id` is the `tool_use.id` in the
transcript. For Codex, the collector finds the records that contain the hook
`tool_use_id`. If a call has no such records, the collector drops the call.

## Review

The [review app](../README.md#review) compares the dataset labels with
recognizer predictions. Select a difference to see the call input, output,
and label evidence.
