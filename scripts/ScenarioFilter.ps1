# @implements headless-verification
function Resolve-XcmdScenarioFilter([string[]]$Filters) {
    $parts = @($Filters -split ',' | ForEach-Object { $_.Trim() })
    if (-not $parts -or ($parts | Where-Object { $_ -notmatch '^[a-z0-9-]+$' })) {
        throw 'Use scenario IDs or parts of IDs separated by commas.'
    }
    $parts -join ','
}
