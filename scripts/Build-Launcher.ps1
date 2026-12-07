# @implements stable-shortcut, package-inputs
param([string]$OutputPath = 'artifacts/launcher/publish')

. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
$lock = & (Join-Path $PSScriptRoot 'Enter-XcmdLock.ps1') -Path (Join-Path $projectRoot 'artifacts/launcher')
$originalPath = $env:PATH
Push-Location $projectRoot
try {
    $separator = [IO.Path]::PathSeparator
    # VsDevCmd runs in cmd.exe, where tool paths from old build directories can exceed the command limit.
    $env:PATH = (($originalPath.Split($separator) | Where-Object {
        $_ -and $_ -notmatch '[\\/]\.dotnet[\\/]\.dotnet[\\/]tools[\\/]?$'
    } | Select-Object -Unique) -join $separator)
    $output = [System.IO.Path]::GetFullPath($OutputPath, $projectRoot)
    $intermediate = Join-Path $projectRoot 'artifacts/launcher/obj/'
    $binary = Join-Path $projectRoot 'artifacts/launcher/bin/'
    $lockFile = Join-Path $projectRoot 'src/Xcmd.Infrastructure/packages.launcher.lock.json'
    dotnet publish src/Xcmd.Infrastructure/Xcmd.Infrastructure.csproj -c Release -r win-x64 --self-contained true --output $output `
        -p:XcmdLauncher=true -p:RestoreLockedMode=true "-p:NuGetLockFilePath=$lockFile" `
        "-p:BaseIntermediateOutputPath=$intermediate" "-p:BaseOutputPath=$binary" `
        -p:UseSharedCompilation=false -m:1 -v minimal
    if ($LASTEXITCODE -ne 0) { throw 'The launcher build failed.' }
    if (-not (Test-Path -LiteralPath (Join-Path $output 'Xcmd.exe') -PathType Leaf)) { throw 'The launcher executable is missing.' }
}
finally {
    Pop-Location
    $lock.ReleaseMutex()
    $lock.Dispose()
    $env:PATH = $originalPath
}
