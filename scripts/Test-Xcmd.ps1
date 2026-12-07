# @implements headless-verification, integration-verification, try-local-release, code-health, quality-checks

<#
.SYNOPSIS
Run Xcmd verification or publish a local feedback build.

.DESCRIPTION
A filtered local run publishes a feedback build by default. Add CheckOnly for
pre-commit verification. An unfiltered run executes the full gate. Run the full
gate locally only when requested. CI runs the full gate automatically.

.PARAMETER Filter
Select scenarios by case-insensitive ID fragments. Pass comma-separated text or
a PowerShell array. Use Find-Scenarios.ps1 to find scenario IDs before building.

.PARAMETER CheckOnly
Verify without publishing. A filtered local run includes failures from the last
eight completed Verify runs on main, including failed attempts of successful
retries. It uses cached CI history offline and reports gaps. Static checks and
scenarios run in parallel, and both must pass.

.PARAMETER OutputPath
Set the directory for results and logs. By default the script creates a dated
directory under artifacts/probe. In a local CheckOnly run, static-check logs are
beside results.json.

.PARAMETER KeepFixtures
Keep scenario fixtures for inspection, including fixtures from passing scenarios.

.PARAMETER RefactoringBaseline
Compare the verified worktree with this Git revision after all checks pass.
Use with Filter and CheckOnly. When OutputPath is set, the report goes in its
comparison subdirectory.

.EXAMPLE
./scripts/Test-Xcmd.ps1 -Filter viewer-svg-preview -CheckOnly
Verify a specific scenario before committing.

.EXAMPLE
./scripts/Test-Xcmd.ps1 -Filter viewer-svg-preview
Smoke-check and publish a local feedback build.

.NOTES
Rerun the same local command after a failure to reuse current build outputs.
Run Test-Architecture.ps1 for static checks only.
Run Report-CodeHealth.ps1 -SkipVerification for a report without behavioral checks.
Run python scripts/code-health/recent_failures.py to list recent CI scenario failures.
To inspect an existing local build, run
dotnet artifacts/feedback-build/bin/Xcmd.Probe/release_win-x64/Xcmd.Probe.dll --list --filter '<ids>'
or use the same command without --list to run those scenarios directly.
#>
param(
    [string[]]$Filter,
    [string]$OutputPath,
    [switch]$KeepFixtures,
    [switch]$CheckOnly,
    [string]$RefactoringBaseline
)

. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
. (Join-Path $PSScriptRoot 'ScenarioFilter.ps1')
. (Join-Path $PSScriptRoot 'VerificationBuild.ps1')
$scenarioFilter = if ($PSBoundParameters.ContainsKey('Filter')) { Resolve-XcmdScenarioFilter $Filter }
if ($RefactoringBaseline -and (-not $scenarioFilter -or -not $CheckOnly)) {
    throw 'Use -RefactoringBaseline with a filtered -CheckOnly run.'
}
if ($scenarioFilter -and -not $CheckOnly -and -not $env:CI) {
    & (Join-Path $PSScriptRoot 'Publish-Feedback.ps1') -Filter $scenarioFilter -OutputPath $OutputPath -KeepFixtures:$KeepFixtures
    exit 0
}

$localCheck = $scenarioFilter -and $CheckOnly -and -not $env:CI
$buildPath = if ($localCheck) { Join-Path $projectRoot 'artifacts/feedback-build' }
$comparisonOutput = if ($OutputPath -and $RefactoringBaseline) {
    Join-Path ([IO.Path]::GetFullPath($OutputPath, $projectRoot)) 'comparison'
}
if (-not $OutputPath) { $OutputPath = 'artifacts/probe/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmssfff') }
$OutputPath = [IO.Path]::GetFullPath($OutputPath, $projectRoot)
$architecture = Join-Path $PSScriptRoot 'Test-Architecture.ps1'
$lock = & (Join-Path $PSScriptRoot 'Enter-XcmdLock.ps1') -Path (Join-Path $projectRoot 'artifacts/verification')
Push-Location $projectRoot
try {
    Build-XcmdVerification $buildPath
    $probeArguments = @(Get-XcmdVerificationBinary Xcmd.Probe $buildPath)
    if ($scenarioFilter) {
        $probeArguments += @('--filter', $scenarioFilter)
        $selected = @(dotnet @probeArguments --list)
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        Write-Output "Selected scenarios before CI additions: $($selected.Count)"
    }
    $probeArguments += @('--output', $OutputPath)
    if ($KeepFixtures) { $probeArguments += '--keep-fixtures' }
    if ($localCheck) {
        $recent = @(python (Join-Path $PSScriptRoot 'code-health/recent_failures.py') --ids)
        if ($LASTEXITCODE -ne 0) { Write-Warning 'Checking affected scenarios with no CI history available.' }
        if ($recent.Count -gt 0) {
            Write-Output ("Recent CI scenarios: " + ($recent -join ', '))
            $probeArguments += @('--include-ids', ($recent -join ','))
        }
    }

    $staticChecks = $null
    if ($localCheck) {
        New-Item -ItemType Directory -Force -Path $OutputPath | Out-Null
        $staticLog = Join-Path $OutputPath 'static-checks.log'
        $staticErrors = Join-Path $OutputPath 'static-checks.err.log'
        Write-Output 'CHECK Start static checks in parallel'
        $staticChecks = Start-Process -FilePath (Get-Command pwsh).Source -WindowStyle Hidden -PassThru `
            -ArgumentList @('-NoProfile', '-File', ('"' + $architecture + '"'), '-UseExistingBuild', '-BuildPath', ('"' + $buildPath + '"')) `
            -WorkingDirectory $projectRoot -RedirectStandardOutput $staticLog -RedirectStandardError $staticErrors
    } else {
        & pwsh -NoProfile -File $architecture -UseExistingBuild
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    try {
        Write-Output 'CHECK Behavioral scenarios'
        dotnet @probeArguments
        $result = $LASTEXITCODE
    }
    finally {
        if ($staticChecks) {
            $staticChecks.WaitForExit()
            $staticResult = $staticChecks.ExitCode
            $staticChecks.Dispose()
            Get-Content -LiteralPath $staticLog, $staticErrors | Write-Output
            if ($staticResult -ne 0) { $result = $staticResult }
        }
    }
    if ($result -eq 0 -and $RefactoringBaseline) {
        $comparisonArguments = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Compare-Refactoring.ps1'), '-Baseline', $RefactoringBaseline)
        if ($comparisonOutput) { $comparisonArguments += @('-OutputPath', $comparisonOutput) }
        & pwsh @comparisonArguments
        $result = $LASTEXITCODE
    }
    exit $result
}
finally {
    Pop-Location
    $lock.ReleaseMutex()
    $lock.Dispose()
}
