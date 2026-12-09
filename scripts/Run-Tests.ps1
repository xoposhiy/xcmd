# @implements headless-verification, integration-verification, try-local-release, code-health, quality-checks, package-inputs

<#
.SYNOPSIS
Run Xcmd scenarios and publish a local build when they pass.

.DESCRIPTION
The script always builds Xcmd and runs the selected scenarios. By default it then
publishes the tested build and installs the launcher. Switches add or remove
actions. At start the script prints every action and whether it runs.

.PARAMETER Filter
Select scenarios by case-insensitive ID fragments. Pass comma-separated text or
a PowerShell array. Pass all to run every scenario. Use Find-Scenarios.ps1 to
find scenario IDs.

.PARAMETER RecentCiFailures
Also run scenarios that failed in the last eight completed Verify runs on main,
including failed attempts of successful retries. Uses cached CI history offline
and reports gaps.

.PARAMETER StaticChecks
Also run the static checks of Test-Architecture.ps1: architecture rules,
analyzers, formatting, code metrics and duplicate detection. They run in
parallel with the scenarios, and both must pass.

.PARAMETER NoPublish
Do not publish the tested build.

.PARAMETER OutputPath
Set the directory for results and logs. By default the script creates a dated
directory under artifacts/probe. Static-check logs are beside results.json.

.PARAMETER DoNotCleanUpTestData
Keep the temporary files that scenarios create, such as sample transcripts,
repositories and settings, so you can inspect them. By default the script deletes
them after each passing scenario.

.EXAMPLE
./scripts/Run-Tests.ps1 -Filter viewer-svg-preview
Run one scenario and publish the tested build.

.EXAMPLE
./scripts/Run-Tests.ps1 -Filter viewer-svg-preview -RecentCiFailures -StaticChecks
Also run recent CI failures and static checks, then publish.

.EXAMPLE
./scripts/Run-Tests.ps1 -Filter all -StaticChecks -NoPublish
Run every scenario and all static checks without publishing.

.NOTES
Rerun the same command after a failure to reuse current build outputs.
Run Test-Architecture.ps1 for static checks only.
Run python scripts/code-health/recent_failures.py to list recent CI scenario failures.
To inspect an existing local build, run
dotnet artifacts/feedback-build/bin/Xcmd.Probe/release_win-x64/Xcmd.Probe.dll --list --filter '<ids>'
#>
param(
    [Parameter(Mandatory)][string[]]$Filter,
    [switch]$RecentCiFailures,
    [switch]$StaticChecks,
    [switch]$NoPublish,
    [string]$OutputPath,
    [switch]$DoNotCleanUpTestData
)

. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
. (Join-Path $PSScriptRoot 'ScenarioFilter.ps1')
. (Join-Path $PSScriptRoot 'VerificationBuild.ps1')
$allScenarios = @($Filter).Count -eq 1 -and $Filter[0] -eq 'all'
$scenarioFilter = if (-not $allScenarios) { Resolve-XcmdScenarioFilter $Filter }
$publish = -not $NoPublish

function Write-Action([bool]$Runs, [string]$Action, [string]$Enable, [string]$Disable) {
    $mark, $hint = if ($Runs) { '[x]', $Disable } else { '[ ]', $Enable }
    Write-Output ('  {0} {1,-30} {2}' -f $mark, $Action, $hint).TrimEnd()
}
Write-Output 'Run-Tests actions:'
Write-Action $true ('Scenarios: ' + $(if ($allScenarios) { 'all' } else { $scenarioFilter })) '' ''
Write-Action $RecentCiFailures 'Recent CI failures' 'add -RecentCiFailures' 'remove -RecentCiFailures'
Write-Action $StaticChecks 'Static checks' 'add -StaticChecks' 'remove -StaticChecks'
Write-Action $publish 'Publish the tested build' 'remove -NoPublish' 'skip with -NoPublish'

$releaseId = (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
# A full run without publishing uses the projects' own outputs; every other run shares the local build directory.
$buildPath = if (-not ($allScenarios -and $NoPublish)) { Join-Path $projectRoot 'artifacts/feedback-build' }
if (-not $OutputPath) { $OutputPath = 'artifacts/probe/' + $(if ($publish) { 'feedback-' + $releaseId } else { [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmssfff') }) }
$OutputPath = [IO.Path]::GetFullPath($OutputPath, $projectRoot)
$architecture = Join-Path $PSScriptRoot 'Test-Architecture.ps1'
$lock = & (Join-Path $PSScriptRoot 'Enter-XcmdLock.ps1') -Path (Join-Path $projectRoot 'artifacts/verification')
Push-Location $projectRoot
try {
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    if ($StaticChecks) { Build-XcmdVerification $buildPath }
    else { Build-XcmdScenarios $buildPath }
    $probeArguments = @(Get-XcmdVerificationBinary Xcmd.Probe $buildPath)
    if ($scenarioFilter) {
        $probeArguments += @('--filter', $scenarioFilter)
        $selected = @(dotnet @probeArguments --list)
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        Write-Output "Selected scenarios before CI additions: $($selected.Count)"
    }
    $probeArguments += @('--output', $OutputPath)
    if ($DoNotCleanUpTestData) { $probeArguments += '--do-not-clean-up-test-data' }
    if ($RecentCiFailures) {
        $recent = @(python (Join-Path $PSScriptRoot 'code-health/recent_failures.py') --ids)
        if ($LASTEXITCODE -ne 0) { Write-Warning 'Checking the selected scenarios with no CI history available.' }
        if ($recent.Count -gt 0) {
            Write-Output ("Recent CI scenarios: " + ($recent -join ', '))
            $probeArguments += @('--include-ids', ($recent -join ','))
        }
    }

    $staticRun = $null
    if ($StaticChecks) {
        New-Item -ItemType Directory -Force -Path $OutputPath | Out-Null
        $staticLog = Join-Path $OutputPath 'static-checks.log'
        $staticErrors = Join-Path $OutputPath 'static-checks.err.log'
        Write-Output 'CHECK Start static checks in parallel'
        $staticArguments = @('-NoProfile', '-File', ('"' + $architecture + '"'), '-UseExistingBuild')
        if ($buildPath) { $staticArguments += @('-BuildPath', ('"' + $buildPath + '"')) }
        $staticRun = Start-Process -FilePath (Get-Command pwsh).Source -WindowStyle Hidden -PassThru -ArgumentList $staticArguments `
            -WorkingDirectory $projectRoot -RedirectStandardOutput $staticLog -RedirectStandardError $staticErrors
    }

    try {
        Write-Output 'CHECK Behavioral scenarios'
        dotnet @probeArguments
        $result = $LASTEXITCODE
    }
    finally {
        if ($staticRun) {
            $staticRun.WaitForExit()
            $staticResult = $staticRun.ExitCode
            $staticRun.Dispose()
            Get-Content -LiteralPath $staticLog, $staticErrors | Write-Output
            if ($staticResult -ne 0) { $result = $staticResult }
        }
    }
    $timer.Stop()
    if ($result -ne 0) {
        if ($publish) { Write-Output 'The checks failed. The current release was not changed.' }
        exit $result
    }
    if ($publish) {
        $resultsPath = Join-Path $OutputPath 'results.json'
        $results = Get-Content -Raw -LiteralPath $resultsPath | ConvertFrom-Json
        $full = $allScenarios -and $StaticChecks
        $results | Add-Member -NotePropertyName verificationPhase -NotePropertyValue $(if ($full) { 'full' } else { 'feedback-smoke' })
        $results | Add-Member -NotePropertyName fullVerification -NotePropertyValue $full
        $results | Add-Member -NotePropertyName verificationElapsedSeconds -NotePropertyValue $timer.Elapsed.TotalSeconds
        if (-not $StaticChecks -and $timer.Elapsed.TotalSeconds -gt 60) { Write-Output ('Feedback verification exceeded 60 seconds: ' + $timer.Elapsed.TotalSeconds) }
        & (Join-Path $PSScriptRoot 'Publish-Application.ps1') -ReleaseId $releaseId -Verification $results `
            -BuildOutputPath (Join-Path $buildPath 'bin/Xcmd.Desktop/release_win-x64')
        Write-Output ('Smoke results: ' + $resultsPath)
    }
    exit 0
}
finally {
    Pop-Location
    $lock.ReleaseMutex()
    $lock.Dispose()
}
