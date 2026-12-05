# @implements BrowseStories, TraceStoryFiles
param(
    [int]$Port = 8765,
    [switch]$Check,
    [string]$StellerPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $StellerPath) { $StellerPath = Join-Path (Split-Path -Parent $root) 'steller' }
$entryPoint = Join-Path $StellerPath 'server.py'
if (-not (Test-Path -LiteralPath $entryPoint -PathType Leaf)) {
    throw "Steller was not found at '$StellerPath'. Place it beside Xcmd or pass -StellerPath."
}
$arguments = @('-B', $entryPoint, '--root', $root, '--port', $Port)
if ($Check) { $arguments += '--check' }
& python @arguments
if ($LASTEXITCODE -ne 0) { throw 'The story explorer could not load the catalogue or source map.' }
