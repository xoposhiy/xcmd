# Architecture radar

Run the `radar` executable from a directory under the repository you want to measure.
It finds the nearest `architecture-radar.json` in the current directory or a parent
directory. Restore the selected projects before running it.

In Xcmd, run `./radar.ps1` from the repository root. The script builds the tool and
runs the same executable. To use the shorter command in a PowerShell session, run
`Set-Alias radar (Resolve-Path ./radar.ps1)` from the repository root.

| Command | Output |
| --- | --- |
| `radar` | Critical and poor findings, with up to five per category. |
| `radar --verbose` | All categories and findings, with all clone examples. |
| `radar check` | The report and exit code 1 if any finding is critical or any problem prevents a valid check. |
| `radar explain <module>` | All readings for a file path, namespace, assembly name or function at `path:line`, including dependency examples for coupling clusters. |
| `radar --json` | All readings, including modules at level ok. Add `--text` for the text report on standard error. |
| `radar --baseline <git-ref>` | New, removed and changed hot spots, using the current policy on both revisions. |
| `radar calibrate` | The median, 95th percentile, 99th percentile, maximum and suggested limits for each metric. |

## SLOC

SLOC means source lines of code. Count each nonblank line with active C# tokens
or a preprocessor directive once. The radar uses this count for `sloc` in exact
namespaces, files and functions. `fileClusterSloc` sums the SLOC of the files in a
coupling cluster.

The file cluster report lists up to three files with the highest SLOC and shows
the number of remaining files and the total. Use `radar explain <file>` to see
all files in a cluster and their dependency examples.

## Policy

- `code.measure` selects projects for all measurements. `code.rulesOnly` selects
  additional projects for dependency rules. Both use repository-relative project
  globs with forward slashes.
- `code.requireStories` selects projects where each source file needs a story tag.
  By default it uses the same projects as `code.measure`. Set it to an empty list
  to skip the missing-story check.
- `storyTag` is the tag at the start of a source header comment. Separate story
  IDs with commas.
- `duplicates.minimumTokens` is the minimum block length. The token comparison
  keeps type names, method names and literals. It treats local variable names as
  equal.
- `levels` gives the highest ok value and the highest poor value for each metric
  and module kind. The error limit for each configured pair is the second value.
  Readings above it are critical.
- `rules` contains `forbid` and `allowOnly` rules. In namespace patterns, `*` matches
  one segment and `**` matches zero or more. An allow-only rule can use `within` to
  limit the target namespaces it controls. It can use `moduleDepth` to group
  child namespaces with their owning module. For example, depth 3 groups
  `App.Ui.Search.Input` under `App.Ui.Search`.
- `exceptions` gives a metric, module, allowed value and reason. Use `kind` when an
  assembly and namespace share a name. The JSON report gives the stable function
  module ID, which can be used in an exception in place of a line number.

The [repository verification process](../../docs/processes/verification.md) describes
the local and CI checks.
