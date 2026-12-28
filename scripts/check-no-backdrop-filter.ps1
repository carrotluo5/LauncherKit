[CmdletBinding()]
param(
    [string[]]$Paths = @('ui/src')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$pattern = 'backdrop-blur|backdrop-filter'
$hits = New-Object System.Collections.Generic.List[string]

foreach ($rawPath in $Paths) {
    if ([string]::IsNullOrWhiteSpace($rawPath)) {
        continue
    }
    $target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($rawPath)
    if (-not (Test-Path -LiteralPath $target)) {
        Write-Error "Path not found: $target"
        exit 1
    }

    $files = if (Test-Path -LiteralPath $target -PathType Leaf) {
        @(Get-Item -LiteralPath $target)
    } else {
        @(Get-ChildItem -LiteralPath $target -Recurse -File | Where-Object {
            $_.FullName -notmatch '[\\/](node_modules|dist|bin|obj)[\\/]'
        })
    }

    foreach ($file in $files) {
        $matches = Select-String -LiteralPath $file.FullName -Pattern $pattern -CaseSensitive:$false
        foreach ($m in $matches) {
            $hits.Add("$($file.FullName):$($m.LineNumber): $($m.Line.Trim())")
        }
    }
}

if ($hits.Count -gt 0) {
    Write-Host "FAIL: Found forbidden backdrop-blur / backdrop-filter usage ($($hits.Count) hit(s)):" -ForegroundColor Red
    foreach ($hit in $hits) {
        Write-Host "  $hit" -ForegroundColor Red
    }
    exit 1
}

Write-Host "OK: Zero backdrop-blur / backdrop-filter hits." -ForegroundColor Green
exit 0
