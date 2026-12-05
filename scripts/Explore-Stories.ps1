# @implements browse-stories, trace-story-files
param(
    [int]$Port = 8765,
    [switch]$Check,
    [string]$StellerPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$arguments = @($root, '--port', $Port)
if ($Check) { $arguments += '--check' }

$command = if (-not $StellerPath) { (Get-Command steller -CommandType Application -ErrorAction SilentlyContinue).Source }
if (-not $command -and -not $StellerPath -and $env:LOCALAPPDATA) {
    $launcher = Join-Path $env:LOCALAPPDATA 'Programs/Steller/steller.cmd'
    if (Test-Path -LiteralPath $launcher -PathType Leaf) { $command = $launcher }
}
if (-not $command) {
    if (-not $StellerPath) { $StellerPath = Join-Path (Split-Path -Parent $root) 'steller' }
    $entryPoint = Join-Path $StellerPath 'server.py'
    if (-not (Test-Path -LiteralPath $entryPoint -PathType Leaf)) {
        throw "Install Steller or pass the path to its checkout with -StellerPath. Checked '$StellerPath'."
    }
    $command = 'python'
    $arguments = @('-B', $entryPoint) + $arguments
}
& $command @arguments
if ($LASTEXITCODE -ne 0) { throw 'The story explorer could not load the catalogue or source map.' }
