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

From the repository root, run `./radar.ps1` for the short architecture report or
`./radar.ps1 check` to fail on critical findings and configuration problems.
After checkout, run `./scripts/Format-CSharp.ps1 -Verify` to restore the
solutions and check whitespace. The radar reads the design-time project model
without a full application build.

- Use `--verbose` to see all findings and `--json` to see all measured values.
- Use `explain <module>` with a file path, namespace, assembly name or
  `path:line` for a function to see its measurements.
- Use `--baseline <git-ref>` to compare hot spots with a Git revision under the
  current policy. The radar restores the revision in a temporary directory.
- Use `calibrate` to see the current distribution and suggested limits. Review
  the limits, rules and exceptions in [architecture-radar.json](../../architecture-radar.json).

The compiler enforces folder and namespace matches (IDE0130), banned APIs,
async rules and feedback IDs. Run `dotnet test tests/UiChecks.Tests/UiChecks.Tests.csproj -c Release`
when an analyzer or its policy changes. Run
`dotnet test tools/architecture-radar/ArchitectureRadar.slnx -c Release` after
changing the radar.

`Run-Tests.ps1 -StaticChecks` applies C# whitespace formatting before the
build, lists changed files, and runs the radar gate alongside the scenarios.
CI checks whitespace and keeps the full radar JSON and scenario diagnostics
in the `code-health` artifact.

Documentation-only changes need checks of their links, structure and consistency.
They do not require application scenarios or a new release. Changes to a check or
report tool need its relevant checks, not an unrelated application regression run.

For the story map, run `steller . --check` or `./scripts/Explore-Stories.ps1 -Check`.
Run the parser, HTTP and browser scenarios from Steller when changing the explorer.
