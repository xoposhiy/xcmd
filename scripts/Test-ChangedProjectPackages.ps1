# @implements quality-checks, package-inputs
param([Parameter(Mandatory)][string]$ProjectRoot)

$ErrorActionPreference = 'Stop'
Push-Location $ProjectRoot
try {
    $gitRoot = git rev-parse --show-toplevel 2>$null
    $checkout = $LASTEXITCODE -eq 0 -and [IO.Path]::GetFullPath($gitRoot) -ieq (Get-Location).Path
    if ($checkout) {
        $paths = @('*.csproj', 'Directory.Build.props', 'Directory.Build.targets', 'config/project-packages.json')
        $changed = @(git -c core.quotepath=false diff --name-only --no-renames HEAD -- @paths)
        if ($LASTEXITCODE -ne 0) { throw 'Could not list changed project files.' }
        $changed += @(git -c core.quotepath=false ls-files --others --exclude-standard -- @paths)
        if ($LASTEXITCODE -ne 0) { throw 'Could not list new project files.' }
    }
    $projects = if (-not $checkout -or $changed -match '^(Directory\.Build\.(props|targets)|config/project-packages\.json)$') {
        Get-ChildItem src,tests -Filter '*.csproj' -File -Recurse | ForEach-Object FullName
    } else {
        $changed | Where-Object { $_ -match '^(src|tests)/.*\.csproj$' -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -Unique
    }
    if (-not $projects) { return }

    $policy = Get-Content -Raw -LiteralPath 'config/project-packages.json' | ConvertFrom-Json -AsHashtable
    foreach ($project in $projects) {
        $name = [IO.Path]::GetFileNameWithoutExtension($project)
        if (-not $policy.Contains($name)) { throw "Missing package policy for $project." }
        $json = dotnet msbuild $project -nologo -getItem:PackageReference
        if ($LASTEXITCODE -ne 0) { throw "Could not evaluate packages for $project." }
        $packages = ($json | ConvertFrom-Json).Items.PackageReference
        $actual = @($packages | ForEach-Object Identity | Sort-Object -CaseSensitive)
        $expected = @($policy[$name] | Sort-Object -CaseSensitive)
        if (($actual -join "`n") -cne ($expected -join "`n")) {
            throw "$project declares [$($actual -join ', ')]. Expected [$($expected -join ', ')]. See config/project-packages.json."
        }
        foreach ($package in $packages) {
            if (-not [version]::TryParse($package.Version, [ref]$null)) {
                throw "$project must pin the version of $($package.Identity)."
            }
        }
    }
    Write-Output 'PASS package references for changed projects'
}
finally { Pop-Location }
