# @implements headless-verification, quality-checks, trace-story-files
#Requires -Version 7.4

<#
.SYNOPSIS
List registered Xcmd scenarios from the current source checkout.

.DESCRIPTION
Lists each scenario's ID, description and source line without building Xcmd.
Use these results to choose scenario IDs for Test-Xcmd.ps1.
Requires PowerShell 7.4 or newer.

.PARAMETER Story
Match any of the supplied story IDs against the file's @tests annotation.
Pass multiple IDs as a comma-separated string or a PowerShell array.
The annotation applies to the whole file, so review each candidate's description.

.PARAMETER Search
Narrow the list by a case-insensitive substring in the scenario ID or description.
Combine this with Story to search within the matching files.

.PARAMETER Json
Write a JSON array with id, description, file, line and stories for each result.
The stories field contains the file's @tests IDs. No matches produce an empty array.

.EXAMPLE
./scripts/Find-Scenarios.ps1
List all registered scenarios.

.EXAMPLE
./scripts/Find-Scenarios.ps1 -Story image-decoding -Search svg -Json
Find SVG candidates in files mapped to image-decoding and return structured results.
#>
[CmdletBinding()]
param(
    [string[]]$Story,
    [string]$Search,
    [switch]$Json
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Read-CSharpSource([string]$Path) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path)).GetRoot()
}

function Get-ScenarioCollection($Declaration, [string]$Path) {
    foreach ($member in $Declaration.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $member.Identifier.ValueText -eq 'All') {
            return $member.Initializer.Value
        }
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            foreach ($variable in $member.Declaration.Variables) {
                if ($variable.Identifier.ValueText -eq 'All') { return $variable.Initializer.Value }
            }
        }
    }
    throw "Registered scenario group has no All member in $Path."
}

function Get-ScenarioRows {
    $probe = Join-Path $root 'tests/Xcmd.Probe'
    $program = Read-CSharpSource (Join-Path $probe 'Program.cs')
    $groups = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($node in $program.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
            $node.Name.Identifier.ValueText -eq 'All' -and
            $node.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) {
            [void]$groups.Add($node.Expression.Identifier.ValueText)
        }
    }
    if ($groups.Count -eq 0) { throw 'No registered scenario groups were found in Xcmd.Probe/Program.cs.' }

    $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $probe 'Scenarios') -Filter '*.cs' -File -Recurse) {
        $relativePath = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
        $source = Read-CSharpSource $file.FullName
        $stories = @(
            foreach ($trivia in $source.GetLeadingTrivia()) {
                if ($trivia.ToString() -match '^//\s*@tests\s+(.+)$') {
                    $Matches[1] -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ }
                }
            }
        )
        foreach ($node in $source.DescendantNodes()) {
            if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                -not $groups.Remove($node.Identifier.ValueText)) { continue }
            $collection = Get-ScenarioCollection $node $relativePath
            if ($collection -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.CollectionExpressionSyntax]) {
                throw "Cannot read the registered All expression in $relativePath as a scenario collection."
            }
            foreach ($element in $collection.Elements) {
                $entry = $element.Expression
                $line = $element.GetLocation().GetLineSpan().StartLinePosition.Line + 1
                if ($entry -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.BaseObjectCreationExpressionSyntax] -or
                    $entry.ArgumentList.Arguments.Count -lt 2) {
                    throw "Expected a scenario with an ID and description at ${relativePath}:$line."
                }
                $id = $entry.ArgumentList.Arguments[0].Expression.Token.Value
                $description = $entry.ArgumentList.Arguments[1].Expression.Token.Value
                if ($id -isnot [string] -or $description -isnot [string] -or -not $ids.Add($id)) {
                    throw "Expected a unique literal scenario ID and a literal description at ${relativePath}:$line."
                }
                [pscustomobject]@{ id = $id; description = $description; file = $relativePath; line = $line; stories = $stories }
            }
        }
    }
    if ($groups.Count -gt 0) { throw "Could not locate registered scenario groups: $($groups -join ', ')." }
}

Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$storyIds = @($Story -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$rows = @(Get-ScenarioRows | Where-Object {
    (-not $storyIds -or ($_.stories | Where-Object { $_ -in $storyIds })) -and
    (-not $Search -or $_.id.Contains($Search, [StringComparison]::OrdinalIgnoreCase) -or
        $_.description.Contains($Search, [StringComparison]::OrdinalIgnoreCase))
} | Sort-Object id)
if ($Json) {
    ConvertTo-Json -InputObject $rows -Depth 3
} elseif ($rows.Count -eq 0) {
    'No matching scenarios.'
} else {
    foreach ($row in $rows) {
        "$($row.id): $($row.description) [$($row.file):$($row.line)]"
    }
}
