# @implements quality-checks
param([switch]$Verify)

. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
. (Join-Path $PSScriptRoot 'VerificationBuild.ps1')

Push-Location $projectRoot
try {
    Restore-XcmdSources
    $before = @{}
    if (-not $Verify) {
        $paths = @(git ls-files --cached --others --exclude-standard -- '*.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Could not list C# source files.' }
        foreach ($path in $paths) {
            if (Test-Path -LiteralPath $path -PathType Leaf) {
                $before[$path] = (Get-FileHash -LiteralPath $path).Hash
            }
        }
    }

    $options = @(if ($Verify) { '--verify-no-changes' })
    foreach ($solution in $formattedSolutions) {
        dotnet format whitespace $solution --no-restore @options
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    if (-not $Verify) {
        $changed = @($before.Keys | Sort-Object | Where-Object { (Get-FileHash -LiteralPath $_).Hash -ne $before[$_] })
        if ($changed.Count -gt 0) { Write-Output ("Formatted C# files: " + ($changed -join ', ')) }
    }
}
finally { Pop-Location }
