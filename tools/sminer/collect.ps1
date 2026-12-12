# @implements collect-file-action-dataset
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../scripts/BuildEnvironment.ps1')
& (Join-Path $PSScriptRoot 'bin/sminer.exe') collect
