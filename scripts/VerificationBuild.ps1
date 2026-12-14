# @implements package-inputs, quality-checks, headless-verification
$formattedSolutions = @('Xcmd.slnx', 'tools/architecture-radar/ArchitectureRadar.slnx')

function Restore-XcmdSources {
    $config = Join-Path $projectRoot 'NuGet.Config'
    foreach ($solution in ($formattedSolutions + 'tools/sminer/Sminer.slnx')) {
        dotnet restore $solution --configfile $config --locked-mode -p:Configuration=Release -v quiet
        if ($LASTEXITCODE -ne 0) { throw "Locked restore failed for $solution." }
    }
}

# Builds only what scenarios and publishing need, so the feedback loop stays fast.
function Build-XcmdScenarios([string]$BuildPath) {
    if (-not (Test-Path -LiteralPath (Join-Path $projectRoot 'artifacts/launcher/publish/Xcmd.exe') -PathType Leaf)) {
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Build-Launcher.ps1')
        if ($LASTEXITCODE -ne 0) { throw 'The launcher build failed.' }
    }
    $artifacts = @(if ($BuildPath) { '--artifacts-path', $BuildPath })
    Write-Output 'CHECK Build scenarios'
    dotnet build tests/Xcmd.Probe/Xcmd.Probe.csproj -c Release -r win-x64 -p:RestoreLockedMode=true -m:1 -p:UseSharedCompilation=false -v minimal @artifacts
    if ($LASTEXITCODE -ne 0) { throw 'The scenario build failed.' }
}
