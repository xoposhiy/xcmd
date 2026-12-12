# Session file action recognizer

Recognize paths and file actions in one recorded Codex or Claude tool call.
The result depends only on the call. See the
[file actions story](../stories/agent-session-inspection/agent-session-file-actions.md).

## Contract

```text
Recognize(call: ToolCall) -> List<RecognizedFile>

RecognizedFile = { Path: string, Action?: Action }
Action = Read.Full | Read.Part | Write.Full | Write.Part
```

### Tool call sketch

Each call carries its own working directory, tool input, and any available
result. The types below show one possible layout. Choose concrete types for
the tool identity, shell, arguments, file changes, and result metadata during
implementation. For example, Bash and PowerShell can be separate variants or
use a shell field on `ShellCommand`.

```text
ToolCall = {
    WorkingDirectory?: string
    Body: ShellCommand | NativeTool | FileChanges | ...
    Result?: ToolResult
    ...
}

ShellCommand = { Command: string, ... }
ToolResult   = { Output?: string, ... }
```

The adapter normalizes transcript records across agents. Preserve the source
tool name when available, along with facts such as the shell kind, read ranges,
file change kinds, completion status, and output limits or truncation. An absent
status means the outcome is unknown. The API accepts a call before its output
arrives. The adapter can join later Codex polls by process ID and update the
result for the same call.

### Working directory

The adapter sets `WorkingDirectory` from the Codex tool directory or the Claude
tool message `cwd`. Fall back to the recorded turn or session directory.

```text
call.WorkingDirectory = "C:/repo/docs"

"./setup.md"  ->  "C:/repo/docs/setup.md"
```

## Recognition

```text
Recognizer = (call: ToolCall) -> List<RecognizedFile>

recognizers: List<Recognizer> = [RecognizeBash, RecognizePowerShell, RecognizePython, ...] // Example names! Not a requirement!

Recognize(call):
    predictions = []
    for recognize in recognizers:
        predictions.addAll(recognize(call))

    pathsWithActions = {prediction.Path for prediction in predictions if prediction.Action exists}
    return Distinct(
        prediction for prediction in predictions
        if prediction.Action exists or prediction.Path not in pathsWithActions
    )
```

Each recognizer decides which calls or parts of a call it can handle. It finds
paths and actions in the arguments, script text, or output. Add support by
adding a recognizer to the list. The combined result has one prediction per
distinct `(Path, Action)` pair. A path with several actions appears once for
each action. A path with no actions appears once with `Action` absent.

### Rules for individual recognizers

- Use explicit paths, known extensions, local Markdown links, and directory
  listings as path evidence, including in file contents returned by the tool.
- Use `Read.Full` when the command requests the whole file and the result
  supports complete delivery. Use `Read.Part` for other apparent reads. If the
  evidence rules out delivery, return the path alone.
- Use `Write.Full` for creation or replacement of the full contents and
  `Write.Part` for a partial change. A clear write command can supply the action
  before a result arrives. If the call failed, require evidence that the specific
  write took place. Associate result evidence with the operation that produced it.

### Path normalization

| Path evidence | Normalization |
| --- | --- |
| Relative path in a command or listing | Use the operation's effective directory. |
| Relative Markdown link in a known file | Resolve against the containing file's directory. |
| Repository-relative Git path | Use the repository root if the call establishes it. Skip the path if the root is unknown. For paths from `git diff --relative`, use the command's effective working directory. |
| Home-relative path such as `~/notes.txt` | Use an absolute path for the same file if the call provides one. Otherwise, skip the mention. |
| Bare mention with several possible locations, or path with an unknown base | Skip the mention. |

Recognizers use the same path normalization. Return only resolved absolute paths
in the recorded environment. A resolved path can point to an absent file. Git
revisions of the same file use the same path. Xcmd can format these paths for
display, for example as paths relative to the project.

## Examples

The examples use `WorkingDirectory = "C:/repo/docs"`.

| Call or evidence | Result |
| --- | --- |
| `cat a.md` succeeds and returns content with no sign of clipping. | `(C:/repo/docs/a.md, Read.Full)` |
| `cat a.md b.md` returns clipped output, or its output is missing. | `(C:/repo/docs/a.md, Read.Part)`, `(C:/repo/docs/b.md, Read.Part)` |
| `head a.md` returns a fragment, or `rg TODO a.md` returns matches. | `(C:/repo/docs/a.md, Read.Part)` |
| `rg -l TODO` lists `a.md`. | `(C:/repo/docs/a.md, none)` |
| A read pipes output to `Out-Null`, the file is missing, or PowerShell reports a parse error. | `(path, none)` for each identified target path. |
| `git diff` returns a hunk for `docs/help.md` and the call gives no Git root. | No prediction for `docs/help.md` from the diff. |
| `git diff --relative` returns a hunk for `help.md`. | `(C:/repo/docs/help.md, Read.Part)` |
| `git rev-parse --show-toplevel && git show HEAD~1:docs/help.md` returns `C:/repo` and then the full file. | `(C:/repo/docs/help.md, Read.Full)` |
| `cat ~/notes.txt` returns content. The call gives no absolute path for the file. | No prediction for `~/notes.txt`. |
| `C:/repo/docs/setup.md` contains `[Help](help.md)` and `See config.json`. The location of `config.json` is unclear. | `(C:/repo/docs/help.md, none)` |
| `Set-Content a.md 'text'` has no result yet. | `(C:/repo/docs/a.md, Write.Full)` |
| `Set-Content a.md 'text'` reports failure with no evidence of a write. | `(C:/repo/docs/a.md, none)` |
| A call returns the whole file or confirms a full write, then fails on a later step. | Keep that `Read.Full` or `Write.Full`. |
| Read, replace text, and write back to the same file in one pipeline. | The write gets `Write.Part`. |
| A full write, `>` redirection, or add-file patch. | The target gets `Write.Full`. |
| An edit, append with `>>`, or update patch. | The target gets `Write.Part`. |
| A whole-file read and a separate search of `a.md` in one call. | `(C:/repo/docs/a.md, Read.Full)`, `(C:/repo/docs/a.md, Read.Part)` |
| Run `python gen.py` in a separate call after writing the script. | `(C:/repo/docs/gen.py, none)` when the current call supplies only its name. |
| `python -c "open('out.json', 'w').write('{}')"` | `(C:/repo/docs/out.json, Write.Full)` |
| Execute, move, copy, or delete a file. | `(path, none)` for each named path. |
| Read a saved build log that names an output file. | The log gets a read action. The named output file gets `(path, none)`. |

## Benchmark

```text
Path keys   = {(call, path)}
Family keys = {(call, path, Read or Write)}
Action keys = {(call, path, action)}
```

Compare sets at each level and report the three scores separately. A prediction
with `Action` absent contributes only a path key. `Read.Part` against `Read.Full`
matches at the path and family levels. Use synthetic cases in shared tests and
keep private traces outside the shared suite.

Both runs of the previous classifier kept the project base and disabled script
history. Removing learned path facts changed 2 of 2,750 calls across 37 private
traces. Both changes came from the home directory. December read matches went
from 142 to 141 out of 150. The [existing read benchmark](../../tests/SessionFileActions/README.md#measured-source-and-text-reads)
measures the earlier read label. The four action types need their own benchmark.
