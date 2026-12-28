[CmdletBinding()]
param(
    [string]$RepoRoot = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Split-Path -Parent $PSScriptRoot
}
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot)

$pattern = '\b(TalosLauncher|Talos|Cinderella|XelLauncher|SilverPalace|Endfield|Arknights|Skland|Skport|HeSdk)\b'
$roots = @('src', 'ui')
$hits = New-Object System.Collections.Generic.List[string]

foreach ($rel in $roots) {
    $target = Join-Path $RepoRoot $rel
    if (-not (Test-Path -LiteralPath $target -PathType Container)) {
        continue
    }

    $files = Get-ChildItem -LiteralPath $target -Recurse -File | Where-Object {
        $_.FullName -notmatch '[\\/](bin|obj|node_modules)[\\/]'
    }

    foreach ($file in $files) {
        $matches = Select-String -LiteralPath $file.FullName -Pattern $pattern -CaseSensitive:$false
        foreach ($m in $matches) {
            $hits.Add("$($file.FullName):$($m.LineNumber): $($m.Line.Trim())")
        }
    }
}

if ($hits.Count -gt 0) {
    Write-Host "FAIL: Found forbidden domain identifier(s) ($($hits.Count) hit(s)):" -ForegroundColor Red
    foreach ($hit in $hits) {
        Write-Host "  $hit" -ForegroundColor Red
    }
    exit 1
}

Write-Host "OK: Zero domain-leak hits in src/ and ui/." -ForegroundColor Green
exit 0
