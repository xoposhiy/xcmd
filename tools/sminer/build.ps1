# @implements collect-file-action-dataset, benchmark-file-action-recognition
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../scripts/BuildEnvironment.ps1')
dotnet publish (Join-Path $PSScriptRoot 'src/Sminer/Sminer.csproj') -c Release -r win-x64 -o (Join-Path $PSScriptRoot 'bin')
if ($LASTEXITCODE -ne 0) { throw 'SMiner build failed.' }
