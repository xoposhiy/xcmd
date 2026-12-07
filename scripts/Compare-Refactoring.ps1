# @implements code-health, trace-story-files

<#
.SYNOPSIS
Compare code and story links before and after a refactor.

.DESCRIPTION
Generate an HTML comparison and save the data for both snapshots. The command
measures source code and story links. Run behavioral checks separately or call
Test-Xcmd.ps1 with RefactoringBaseline to compare after successful checks.

.PARAMETER Baseline
Git revision recorded before the refactor. The default is HEAD.

.PARAMETER Target
Git revision to compare with the baseline. By default, use the current worktree,
including new source files.

.PARAMETER Title
Heading for the HTML report.

.PARAMETER OutputPath
Directory for the report and snapshot data. The default is a dated directory
under artifacts/refactoring.

.PARAMETER StellerPath
Path to the Steller archive or source directory for reading the story catalogue.
Omit it to use the installed Steller or the adjacent checkout.

.EXAMPLE
./scripts/Compare-Refactoring.ps1 -Baseline '<baseline-commit>' -Title 'Viewer refactor'
Compare the recorded baseline with the current worktree.
#>
param(
    [string]$Baseline = 'HEAD',
    [string]$Target,
    [string]$Title = 'Refactoring comparison',
    [string]$OutputPath,
    [string]$StellerPath
)

. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
. (Join-Path $PSScriptRoot 'code-health/MetricsRunner.ps1')
if (-not $OutputPath) { $OutputPath = 'artifacts/refactoring/' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') }
$comparisonPath = [System.IO.Path]::GetFullPath($OutputPath, $projectRoot)
$runner = Get-CodeMetricsRunner $projectRoot
$previousRollForward = $env:DOTNET_ROLL_FORWARD
try {
    $env:DOTNET_ROLL_FORWARD = 'LatestMajor'
    $arguments = @((Join-Path $PSScriptRoot 'code-health/compare_refactoring.py'),
        '--root', $projectRoot, '--runner', $runner, '--baseline', $Baseline, '--title', $Title, '--output', $comparisonPath)
    if ($Target) { $arguments += @('--target', $Target) }
    if ($StellerPath) { $arguments += @('--steller-path', $StellerPath) }
    python @arguments
    if ($LASTEXITCODE -ne 0) { throw 'The refactoring comparison could not be generated.' }
}
finally { $env:DOTNET_ROLL_FORWARD = $previousRollForward }
