# @implements code-health, quality-checks
. (Join-Path $PSScriptRoot 'scripts/BuildEnvironment.ps1')

$radarRoot = Join-Path $PSScriptRoot 'tools/architecture-radar'
$tool = Join-Path $radarRoot 'ArchitectureRadar.Cli'
$project = Join-Path $tool 'ArchitectureRadar.Cli.csproj'
$nuget = Join-Path $PSScriptRoot 'NuGet.Config'
$options = @($project, '-c', 'Release', '-r', 'win-x64', '--nologo', '-v', 'quiet')
$missingAssets = @('Core', 'Infrastructure', 'Cli').Where({
    -not (Test-Path -LiteralPath (Join-Path $radarRoot "ArchitectureRadar.$_/obj/project.assets.json"))
})
$build = if ($missingAssets.Count -eq 0) { @(dotnet build @options --no-restore) }
    else { @(dotnet build @options --configfile $nuget -p:RestoreLockedMode=true) }
if ($LASTEXITCODE -ne 0) {
    $build | ForEach-Object { [Console]::Error.WriteLine($_) }
    exit $LASTEXITCODE
}
dotnet (Join-Path $tool 'bin/Release/net10.0/win-x64/radar.dll') @args
exit $LASTEXITCODE
