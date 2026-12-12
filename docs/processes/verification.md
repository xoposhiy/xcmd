# Verify changes

The goal is evidence that the changed behavior works, including affected shared
behavior and real integration boundaries. Choose checks by that risk, not by a
fixed number of scenarios. Use [delivery](delivery.md) to distinguish a quick
feedback build from finalization.

## Environment and entry points

Use Windows, PowerShell 7, Python 3.11 or later and the SDK pinned in
[global.json](../../global.json). The NativeAOT launcher also needs Visual Studio
C++ build tools and a Windows SDK. The build scripts share
[BuildEnvironment.ps1](../../scripts/BuildEnvironment.ps1), which pins the SDK on
PATH and adds the Visual Studio Installer folder so `vswhere.exe` resolves even when
`NoDefaultCurrentDirectoryInExePath` is set. Keep locked dependencies and the single
Release / Windows x64 profile. Build defaults live in
[Directory.Build.props](../../Directory.Build.props) and
[Directory.Build.targets](../../Directory.Build.targets).

The PowerShell build scripts can use the pinned SDK from
`%LOCALAPPDATA%\Microsoft\dotnet`. They add that directory to the build session's
path when it contains the pinned version.

Run these commands from the repository root. Start background build/test helpers
hidden with redirected logs, as required by [AGENTS.md](../../AGENTS.md).

Find scenario IDs with `./scripts/Find-Scenarios.ps1 -Story <story-id>`, or run it
without arguments to browse all scenarios. Pass the relevant IDs to `Run-Tests.ps1`
as a comma-separated list; the [delivery loop](../../AGENTS.md#delivery-loop) says
which switches each step uses. For options, run `Get-Help <script> -Full`.

## Startup timing

- Aim for the main window to appear in about a second, but stop startup tuning when
  reaching that target would require aggressive optimizations. The later qualification
  means this is not a hard subsecond release gate.
  Sources: [2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md → Turn 7](../codex-sessions/2026-11-10T09-47-42-01a1c4a4-4449-7cf1-bd8e-99768dcc55f0.md#turn-7); [2026-11-10T14-53-22-01a1c5bc-1a31-7782-8047-528bcf85184b.md → Turn 1](../codex-sessions/2026-11-10T14-53-22-01a1c5bc-1a31-7782-8047-528bcf85184b.md#turn-1).

## Behavioral evidence

Every application feature must be testable without visible windows or human setup.
Exercise the actual controls, handlers and adapters through headless entry points.
Keep fixtures independent of the user's files, settings, repositories and desktop.
Make background work observable and bound waits so failures have useful diagnostics.

Use fast domain checks for rules, headless UI checks for interaction, and real
isolated files, archives, repositories or native adapters where that boundary can
change the result. Keep test infrastructure apart from readable scenario cases.
A recording adapter does not prove that the real external integration works.

Third-party windows and shell-extension appearance may be outside headless coverage.
State that limit; do not replace required integration evidence with a passing mock
or silently turn automated verification into a manual task. Missing permissions or
services are environment failures, not reasons to weaken checks.

Run pre-commit checks in the current working tree. If relevant inputs change
during or after verification, rerun the affected checks before committing.
Report which checks ran, what they cover and any gaps. Keep failure traces,
fixtures and renders useful. Keep successful output concise.

## Static checks and reports

The scripts enforce dependencies, API boundaries, feedback IDs, async rules,
formatting and code metrics. Read the actual policies in
[config](../../config), [CodeMetricsConfig.txt](../../CodeMetricsConfig.txt),
[.editorconfig](../../.editorconfig), [architecture checks](../../tests/Xcmd.Architecture)
and [UI analyzers](../../tools/UiChecks). Do not duplicate their numeric limits in
prose or relax them to make a change pass.

The Desktop compiler analyzer checks module ownership and allowed dependencies.
Find the allowed directions in [DesktopModules.cs](../../tools/UiChecks/DesktopModules.cs).
The architecture test checks project boundaries and cycles between assemblies
and production namespaces. Static checks also enforce namespace size limits.
The compiler runs IDE0130 to check that production namespaces match their folders.

The code-health command prints the generated report path. Inspect measurements
in context: partial classes span files, coupling is not additive, and static
metrics do not establish usability or runtime correctness. CI retains reports
and failure diagnostics in its artifacts.

Documentation-only changes need checks of their links, structure and consistency.
They do not require application scenarios or a new release. Changes to a check or
report tool need its relevant checks, not an unrelated application regression run.

For the story map, run `steller . --check` or `./scripts/Explore-Stories.ps1 -Check`.
Run the parser, HTTP and browser scenarios from Steller when changing the explorer.
