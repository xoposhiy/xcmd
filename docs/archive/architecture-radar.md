# Architecture radar

## Goal

Xcmd measures and checks code quality in many separate places: PowerShell scripts,
Python report scripts, a Roslyn analyzer, a console tool with self-tests, an
ArchUnitNET test program and compiler metric rules. These places list source files
in different ways, compute the same metrics more than once and keep thresholds in
about eight different files.

The architecture radar replaces all of these places with one C# application. A
developer or a coding agent runs `radar` without arguments and gets a short report
on the quality of the architecture and the code. The report shows hot spots: the
modules where refactoring helps most.

The radar implements these stories:

- [Inspect code health](../stories/reliable-delivery/code-health.md): `radar` is
  the report with hot spots: the places with the lowest code health.
- [Quality checks](../stories/reliable-delivery/quality-checks.md): `radar check`
  shows the same report and also fails if any hot spot is at the critical level.

## Principles

1. **One place.** The radar is the only tool that measures modules and checks
   dependency rules. Thresholds, rules and exceptions live in one configuration file.
2. **No overlap with the compiler.** If a compiler analyzer already checks something
   (for example IDE0130 or banned symbols), the radar does not check it, does not
   show it and does not measure it again.
3. **Generic core, repository-specific configuration.** The radar code knows nothing
   about Xcmd. Everything specific to a repository lives in `architecture-radar.json` in the
   repository root. The radar lives in this repository for now.
4. **One code model.** The radar reads the code with Roslyn. It uses no Python,
   Lizard, Metrics.exe or ArchUnitNET.
5. **No metric analyzers in the build.** The build does not use metric rules such as
   CA1502, CA1505, CA1506 or the SonarAnalyzer rules for cognitive complexity,
   parameters and lines. These rules give only one limit, and the radar needs the
   values of all modules for levels, weights and hot spots. The radar measures all
   metrics, including function metrics.
6. **Plain output for people and agents.** The default output is short plain text.
   It does not use colors or box drawing.

## Report format

1. The report groups hot spots by category. A category is one metric or one rule
   type.
2. For each hot spot the report shows the module, the metric value and its level.
3. Each metric has three levels: **critical**, **poor** and **ok**.
4. The report sorts categories by their worst level. Categories with critical hot
   spots come first.
5. Each category starts with a one-line definition of the metric: what it counts
   and on which modules.
6. The report does not show modules at the ok level.
7. A category in which all modules are ok appears only with `--verbose`.
8. A category shows at most five hot spots, then one line "and N more".
   `--verbose` shows all hot spots.
9. Modules with an exception appear in a separate line in their category, so they
   are visible but do not count as hot spots.

Example of the default output:

```text
Architecture radar: 3 critical, 7 poor (src, tools; 412 files)

CRITICAL  Dependency rules
  Code must not use modules that the rules forbid.
  critical  Xcmd.Desktop.Features.Git -> Xcmd.Desktop.Features.Viewer  (GitPanel.cs:41)

CRITICAL  Function cognitive complexity
  How hard the control flow of one function is to read, with more weight for nesting.
  critical  31  src/Xcmd.Core/Browsing/PanelSession.cs:118 PanelSession.Apply
  poor      22  src/Xcmd.Desktop/Workspace/CommanderWindow.cs:204 CommanderWindow.OnKey
  and 4 more

POOR      Namespace size
  Code lines in the files of one namespace, without child namespaces.
  poor      1320  Xcmd.Desktop.Features.FileOperations
  exception 2690  Xcmd.Desktop.Workspace (allowed 2730: main window connects all workflows)

POOR      Story tangling
  File complexity multiplied by the number of additional stories in the file.
  poor      96  src/Xcmd.Desktop/Workspace/CommanderWindow.Keys.cs (4 stories, complexity 32)
  ...
```

## Command line

| Command | Result |
| --- | --- |
| `radar` | The report described above. Exit code 0. |
| `radar --verbose` | The report with all categories and all hot spots. |
| `radar --json` | The full result as JSON: all modules, all values, levels and rule violations. |
| `radar check` | The same report. Exit code 1 if any hot spot is critical or a configuration problem exists. |
| `radar explain <module>` | All metric values and levels of one module. The module is a file path, a namespace, an assembly name or `path:line` of a function. |
| `radar --baseline <git-ref>` | Compares with the code at `<git-ref>`: new hot spots, removed hot spots and hot spots with changed values. |
| `radar calibrate` | Prints the distribution of each metric and suggested levels for `architecture-radar.json`. Does not change the file. |

Options combine where this makes sense, for example `radar check --json`.

## Modules

The radar measures modules on four levels:

1. **Assembly**: one project.
2. **Namespace**: one namespace. IDE0130 keeps namespaces equal to folders, so the
   radar uses namespaces only.
3. **File**: one C# source file. The radar merges the parts of a partial type for
   type-level dependencies but measures each file separately.
4. **Function**: one method, constructor, accessor, local function or lambda body
   that a metric measures.

Namespace metrics do not include child namespaces. For example, the size of a
namespace counts only the files that declare that exact namespace.

The configuration selects the code that the radar measures. Generated files
(`*.g.cs`, `*.Designer.cs`, `obj`, `bin`) are always excluded.

## Metrics and rules in v1

### Size

| Metric | Levels | Definition |
| --- | --- | --- |
| Code lines | assembly, namespace, file, function | Nonblank lines that are not only a comment. |
| Parameters | function | Number of parameters of one function. |

### Complexity

| Metric | Levels | Definition |
| --- | --- | --- |
| Cognitive complexity | function | How hard the control flow of one function is to read. Each branch, loop, jump and change of boolean operator adds 1. A control structure inside another one adds 1 more for each nesting level. |
| Module complexity | assembly, namespace, file | Sum of the cognitive complexity of the functions in the module. Functions without branches add nothing. |

The radar uses only cognitive complexity. It already counts branches, as
cyclomatic complexity does, and it adds weight for nesting, so a separate nesting
depth metric is not needed. Cognitive complexity also counts a `switch` once and not
once for each case, which matches how hard such code is to read. The radar does not
measure cyclomatic complexity, nesting depth, maintainability index or class
coupling.

### Duplicates

| Metric | Levels | Definition |
| --- | --- | --- |
| Duplicate blocks | file | Blocks of at least N tokens that appear more than once. N is set in the configuration. The radar compares Roslyn tokens and ignores names of local variables. |

### Strong coupling clusters

A cluster is a strongly connected component in a dependency graph: every module in
the cluster depends on every other module through some path.

| Level | Graph | Value |
| --- | --- | --- |
| File | File A depends on file B if a type declared in A uses a type declared in B. | Sum of code lines of the files in the cluster. Small clusters are acceptable. |
| Namespace | Namespace A depends on namespace B if a type in A uses a type in B. | Number of namespaces in the cluster. Any cluster with more than one namespace is at least poor. |
| Assembly | — | The compiler does not allow cycles between projects. The radar does not check this. |

The report shows the members of each cluster and one example dependency for each
edge that closes a cycle.

### Dependency rules

Rules use namespace patterns. `*` matches one namespace segment, `**` matches any
number of segments. A rule has one of two forms:

- **Forbid**: code in `from` must not use code in `to`.
- **Allow only**: each module that `from` matches may use only the modules in
  `allow`, the modules that match `shared`, and itself.

Any violation is critical. The report shows the source location of each
violation. These rules replace the ArchUnitNET rules, the namespace cycle check
and the Desktop module analyzer (XCMDARCH001, XCMDARCH002).

A rule pattern that matches no code is a configuration problem. This replaces the
current checks that the Core, Infrastructure and Desktop assemblies exist.

### Links to user stories

The radar reads story tags in source file headers, for example
`// @implements quality-checks`. The configuration sets the tag name. The radar does
not read the story catalogue. Steller checks that story IDs exist.

Tangling and scattering are weighted by module complexity (see
[Complexity](#complexity)). Many stories in a small, simple file cost little. Many
stories in a large, complex file cost much, because a change for one story needs
an understanding of the code of the other stories. In the same way, a story spread
over simple files costs less than a story spread over complex files.

| Metric | Levels | Definition |
| --- | --- | --- |
| Story tangling | file, namespace | For a file: module complexity × (number of stories − 1). A file with one story has the value 0. For a namespace: the sum of the values of its files. |
| Story scattering | story | Sum of the module complexity of the files that implement the story, without the most complex of these files. A story in one file has the value 0. The most complex file is the main place of the story; the other files are the scattering. |
| Files without a story | file | A production file without a story tag. Each such file is a hot spot. |

The hot spot line also shows the unweighted values: the number of stories of a
file, and the number of files of a story.

The tangling weight is the same as in the current refactoring comparison
(`compare_refactoring.py`). The current comparison weights scattering by source
characters; the radar uses module complexity for both metrics, so that one weight
describes both.

## Levels and calibration

For each metric and module level, the configuration gives two limits: the largest
value that is ok and the largest value that is poor. A larger value is critical.

The initial limits are:

- The critical limit equals the current hard limit, where one exists: the Lizard
  limits for cognitive complexity, function code lines and parameters in
  `config/metrics.json`, and the namespace size limit.
- The ok limits come from the distribution on Xcmd: about 95% of modules are ok
  and about 5% are poor or critical.
- For metrics without a current limit (module complexity, cluster size, tangling,
  scattering), `radar calibrate` prints the distribution and suggests limits. The
  developer decides the values.

The radar measures values in a slightly different way than Lizard and Metrics.exe.
The limits are calibrated once when the radar replaces these tools.

## Exceptions

An exception allows one module to exceed a limit. It has these fields:

- module;
- metric;
- allowed value;
- reason (required).

If the module value is no longer above the general critical limit, the exception
is stale. A stale exception is a configuration problem, and `radar check` fails.
This matches the current behavior for `Xcmd.Desktop.Workspace`.

## Configuration

`architecture-radar.json` in the repository root. Example for Xcmd (values are placeholders until
calibration):

```json
{
  "code": {
    "measure": ["src/**/*.csproj", "tools/**/*.csproj"],
    "rulesOnly": ["tests/**/*.csproj"]
  },
  "storyTag": "@implements",
  "duplicates": { "minimumTokens": 70 },
  "levels": {
    "codeLines":           { "function": [60, 100], "file": [400, 600], "namespace": [1000, 1500] },
    "parameters":          { "function": [5, 8] },
    "cognitive":           { "function": [15, 25] },
    "moduleComplexity":    { "file": [80, 120], "namespace": [300, 500] },
    "fileClusterLines":    { "file": [300, 600] },
    "namespaceClusterSize":{ "namespace": [1, 3] },
    "storyTangling":       { "file": [60, 120], "namespace": [200, 400] },
    "storyScattering":     { "story": [100, 200] }
  },
  "rules": [
    { "forbid": { "from": "Xcmd.Core.**", "to": ["Xcmd.Desktop.**", "Xcmd.Infrastructure.**", "Avalonia.**", "Microsoft.Win32.**"] } },
    { "forbid": { "from": "Xcmd.Infrastructure.**", "to": ["Xcmd.Desktop.**", "Avalonia.**"] } },
    { "forbid": { "from": "Xcmd.Probe.Infrastructure.**", "to": ["Xcmd.Probe.Scenarios.**"] } },
    { "allowOnly": {
        "from": "Xcmd.Desktop.Features.*",
        "shared": ["Xcmd.Desktop.Shared.**"],
        "allow": {
          "Xcmd.Desktop.Features.FileOperations": ["Xcmd.Desktop.Features.Panels", "Xcmd.Desktop.Features.Feedback"],
          "Xcmd.Desktop.Features.Git": ["Xcmd.Desktop.Features.Panels"]
        } } }
  ],
  "exceptions": [
    { "module": "Xcmd.Desktop.Workspace", "metric": "codeLines", "allowed": 2730,
      "reason": "The main window connects all workflows until the namespace is split." }
  ]
}
```

The exact schema is part of the implementation. The radar reports unknown keys
and invalid values as configuration problems.

## Structure

The architecture radar lives in `tools/architecture-radar/` with its own
`ArchitectureRadar.slnx`. The projects use the full name, so that the name shows
what the tool measures. The command line tool is `radar`, because people and
agents type it often.

| Project | Owns |
| --- | --- |
| `ArchitectureRadar.Core` | Module model, dependency graph, metric definitions, levels, rules, exceptions, report model, baseline comparison. No I/O. |
| `ArchitectureRadar.Infrastructure` | Loading the solution with Roslyn `MSBuildWorkspace`, reading `architecture-radar.json`, reading a git revision for `--baseline`. |
| `ArchitectureRadar.Cli` | Command line parsing, text and JSON output, exit codes. The first frontend. |
| `ArchitectureRadar.Tests` | Tests of metrics and rules on small sample sources, and of the text output. |

The radar measures its own code and SMiner's code, because the Xcmd configuration
includes `tools`.

The radar loads projects with a semantic model. It needs a restore but not a full
build. Target: a default run on Xcmd takes less than 30 seconds.

## Integration

- `Run-Tests.ps1 -StaticChecks` runs `radar check` instead of `Test-Architecture.ps1`.
- CI runs `radar check --json`, prints the text report in the log and keeps the
  JSON in the artifacts.
- `docs/processes/verification.md` describes the radar instead of the removed tools.

## Removed tools

| Removed | Replaced by |
| --- | --- |
| `scripts/Test-Metrics.ps1`, `config/metrics.json`, `scripts/requirements-lint.txt`, `artifacts/lint-venv` | Function metrics and duplicates in the radar |
| `CodeMetricsConfig.txt`, CA1502/CA1505/CA1506 in `.editorconfig` | Cognitive complexity in the radar. Maintainability index and class coupling are not measured. |
| `tools/UiChecks/NamespaceSize.cs` and its checks, `--check-namespace-size` | Namespace code lines in the radar |
| `tools/UiChecks/DesktopArchitectureAnalyzer.cs`, `DesktopModules.cs` and their checks | IDE0130 (namespace matches folder) and an allow-only rule in `architecture-radar.json` |
| `tests/Xcmd.Architecture` (ArchUnitNET rules, namespace cycles, project inspection, analyzer checks) | Dependency rules and clusters in the radar. Project references stay in `.csproj` files. Analyzer checks become UiChecks unit tests. |
| `scripts/Test-Architecture.ps1` | `radar check` |
| `scripts/code-health/` (`collect.py`, `roslyn_metrics.py`, `compare_refactoring.py`, `story_catalogue.py`, `ci_summary.py`, HTML templates, Python tests), `scripts/Report-CodeHealth.ps1`, `scripts/Compare-Refactoring.ps1`, `scripts/code-health/MetricsRunner.ps1` | `radar`, `radar --json` and `radar --baseline` |

`scripts/code-health/recent_failures.py` stays. It finds failed scenarios in CI and
is not a quality measurement. It can move to PowerShell later.

## Related changes outside the radar

These changes remove other overlapping checks. Each change is a separate commit.

1. **Package policy.** Replace `config/project-packages.json` and
   `scripts/Test-ChangedProjectPackages.ps1` with Central Package Management
   (`Directory.Packages.props`) and the existing lock files.
2. **Analyzer self-tests.** The deliberate-violation checks of UiChecks
   (`--self-test`) and of `AnalyzerChecks.cs` become normal unit tests. They run when
   an analyzer or `.editorconfig` changes, not on every `-StaticChecks` run.
   After the removals above, UiChecks keeps only the feedback ID analyzer
   (XCMDUI001–XCMDUI003).
3. **Formatting.** Formatting is an action, not a check.
   - `Run-Tests.ps1 -StaticChecks` runs `dotnet format whitespace` first and applies
     the changes. If files change, it prints one line with the changed files, so
     that the agent sees them in the diff before the commit. Nobody fixes
     formatting by hand.
   - CI keeps `dotnet format whitespace --verify-no-changes` as a safety check for
     commits that skipped `-StaticChecks`.

## Story changes

The [quality checks](../stories/reliable-delivery/quality-checks.md) story says:
"Check module ownership and dependencies during compilation." With the radar, the
Desktop module rules move from the compiler to `radar check`. This implementation
decision must be reworded, with approval, before the commit that removes the
Desktop module analyzer.

## Implementation plan

1. **Prototype the dependency graph.** Build the type dependency graph of Xcmd with
   Roslyn and compare edges and run time with ArchUnitNET. If Roslyn misses
   important edges or is much slower, decide again about ArchUnitNET.
2. **Core and CLI with size and complexity.** Module model, function metrics, module
   metrics, levels, exceptions, text and JSON output, `explain`, `calibrate`.
3. **Dependency rules and clusters.** Forbid and allow-only rules, file and
   namespace clusters. Port the Xcmd rules to `architecture-radar.json`.
4. **Duplicates and story links.**
5. **Switch the gate.** Calibrate the limits, connect `radar check` to
   `-StaticChecks` and CI, remove the replaced tools, update the verification
   process and the stories.
6. **Baseline comparison.** `--baseline <git-ref>`.
7. **Related changes** from the section above, in separate commits.

Before step 5, run the old tools and the radar on the same commit. Every current
violation must appear in the radar output, or the spec must explain why it does not.

## Acceptance

- `radar` without arguments on Xcmd prints the report in less than 30 seconds.
- `radar check` fails on each kind of violation that the removed tools caught: a
  function above a limit, a large namespace, a namespace cycle, a forbidden layer
  dependency, a forbidden Desktop feature dependency, a duplicate block.
- `radar check` fails on a stale exception and on a rule pattern that matches no code.
- No source file outside `tools/architecture-radar` contains Xcmd-independent radar logic, and
  `tools/architecture-radar` contains no Xcmd-specific names.
- The removed tools and their configuration files no longer exist, and no script or
  document refers to them.

## Later versions

- **Deep modules.** Compare the size of a module's public surface (public members,
  parameters, signature length) with its internal complexity.
- **Code locality from agent sessions.** Use SMiner and the file action recognizer
  to measure how much other code an agent reads before it changes a file.
- **Contract clarity with an LLM.** Give a model only a call, only a declaration or
  only a file, ask it to describe the contract, and compare the answer with the
  real behavior.
- **Configuration in client terms.** Check that configuration uses terms of the
  user's task, not terms of the implementation.
- **Other frontends**, for example an HTML view built from `radar --json`.

## Implementation and migration

The [verification process](../processes/verification.md) describes the current
commands. The [repository policy](../../architecture-radar.json) owns the final
limits, dependency rules and exceptions.

The legacy production architecture and metric checks found no blocking code
violations on the migration inputs. The radar keeps the previous hard limits
for function size, parameters, cognitive complexity and namespace size.
Roslyn measures lambda bodies and compares token blocks across file boundaries.
This surfaced a native callback with nine parameters and matching COM
declarations in two files. The wider tool scope also exposed an existing
namespace cycle in SMiner. The policy records individual allowances for these
findings and for functions that exceed the previous cognitive limit under
Roslyn. The namespace size exception remains within its previous allowance.
The compiler still enforces the Win32 API restriction in Core.

Initial ok limits use the Xcmd distribution. New critical limits for code and
module size, file coupling, tangling and scattering leave room for the existing
high readings while making larger values visible in the gate. Compiler
diagnostic fixtures now run as ordinary unit tests. Central package versions
and the NuGet lock files keep the restored versions reproducible.
