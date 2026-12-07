# @implements package-inputs, quality-checks, headless-verification
function Get-XcmdVerificationBinary([string]$Name, [string]$BuildPath) {
    if ($BuildPath) { return Join-Path $BuildPath "bin/$Name/release_win-x64/$Name.dll" }
    $group = if ($Name -eq 'UiChecks') { 'tools' } else { 'tests' }
    Join-Path $projectRoot "$group/$Name/bin/Release/net10.0/win-x64/$Name.dll"
}

function Build-XcmdVerification([string]$BuildPath) {
    Write-Output 'CHECK Package references for changed projects'
    & (Join-Path $PSScriptRoot 'Test-ChangedProjectPackages.ps1') -ProjectRoot $projectRoot
    Write-Output 'CHECK Build the launcher'
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Build-Launcher.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'The launcher build failed.' }

    $project = 'tests/Xcmd.Architecture/Xcmd.Architecture.csproj'
    $artifacts = @(if ($BuildPath) { "-p:ArtifactsPath=$BuildPath" })
    Write-Output 'CHECK Restore locked packages'
    dotnet restore $project -r win-x64 -p:Configuration=Release --configfile NuGet.Config --locked-mode --disable-parallel -m:1 -p:BuildInParallel=false @artifacts
    if ($LASTEXITCODE -ne 0) { throw 'Locked restore failed.' }
    Write-Output 'CHECK Build and run compiler analyzers'
    dotnet build $project -c Release -r win-x64 --no-restore -m:1 -p:UseSharedCompilation=false -v minimal @artifacts
    if ($LASTEXITCODE -ne 0) { throw 'Verification build failed.' }
}
