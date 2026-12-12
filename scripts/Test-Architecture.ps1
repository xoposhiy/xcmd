# @implements quality-checks

<#
.SYNOPSIS
Run Xcmd static checks without running scenarios.

.DESCRIPTION
Builds Xcmd and checks project dependencies, compiler analyzers, C# formatting
and code metrics. To fix C# whitespace, run
dotnet format whitespace Xcmd.slnx --no-restore

.PARAMETER BuildPath
Use this MSBuild artifacts directory. By default, use the projects' bin and obj
directories. Use the same path as the caller when checking an existing build.

.PARAMETER UseExistingBuild
Check binaries from a build that has already completed for the current inputs.
Run-Tests.ps1 -StaticChecks uses this option when it runs static checks alongside scenarios.

.EXAMPLE
./scripts/Test-Architecture.ps1
Build Xcmd and run all static checks.
#>
param(
    [string]$BuildPath,
    [switch]$UseExistingBuild
)

. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
. (Join-Path $PSScriptRoot 'VerificationBuild.ps1')
$lock = if (-not $UseExistingBuild) {
    & (Join-Path $PSScriptRoot 'Enter-XcmdLock.ps1') -Path (Join-Path $projectRoot 'artifacts/verification')
}
Push-Location $projectRoot
try {
    if (-not $UseExistingBuild) { Build-XcmdVerification $BuildPath }
    Write-Output 'CHECK Architecture rules and analyzer fixtures'
    dotnet (Get-XcmdVerificationBinary Xcmd.Architecture $BuildPath) $projectRoot
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Output 'CHECK Production namespace size'
    dotnet (Get-XcmdVerificationBinary UiChecks $BuildPath) --check-namespace-size $projectRoot
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Output 'CHECK Desktop module and feedback identity analyzers'
    dotnet (Get-XcmdVerificationBinary UiChecks $BuildPath) --self-test
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Output 'CHECK C# whitespace formatting'
    if ($BuildPath) {
        # Keep the formatter's design-time build out of the shared build directory.
        dotnet restore Xcmd.slnx -r win-x64 --configfile NuGet.Config --locked-mode -m:1
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    dotnet format whitespace Xcmd.slnx --no-restore --verify-no-changes
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Output 'PASS C# formatting'
    Write-Output 'CHECK Code metrics and duplicate detection'
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Test-Metrics.ps1')
    exit $LASTEXITCODE
}
finally {
    Pop-Location
    if ($lock) {
        $lock.ReleaseMutex()
        $lock.Dispose()
    }
}
