[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$SubmodulePath = 'shared/launcher-kit',
    [string]$LocalKitPath = '',
    [switch]$SkipFetch,
    [switch]$FailOnBehind
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = (Get-Location).Path
}
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot)
$fullSubmodulePath = if ([System.IO.Path]::IsPathRooted($SubmodulePath)) {
    [System.IO.Path]::GetFullPath($SubmodulePath)
} else {
    [System.IO.Path]::GetFullPath((Join-Path $RepoRoot $SubmodulePath))
}

if (-not (Test-Path -LiteralPath $fullSubmodulePath -PathType Container)) {
    Write-Error "Submodule directory not found: $fullSubmodulePath. Run 'git submodule update --init --recursive'."
    exit 1
}

$insideOutput = & git -C $fullSubmodulePath rev-parse --is-inside-work-tree 2>$null
if ($LASTEXITCODE -ne 0 -or ($insideOutput -join '').Trim() -ne 'true') {
    Write-Error "Submodule is not initialized at $fullSubmodulePath. Run 'git submodule update --init --recursive'."
    exit 1
}

$dirtyOutput = & git -C $fullSubmodulePath status --porcelain 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to query git status for ${fullSubmodulePath}: $($dirtyOutput -join [Environment]::NewLine)"
    exit 1
}
if (-not [string]::IsNullOrWhiteSpace(($dirtyOutput -join '').Trim())) {
    Write-Host "ERROR: '$SubmodulePath' is read-only; make base changes in E:\Agent项目\LauncherKit instead." -ForegroundColor Red
    Write-Host ($dirtyOutput -join [Environment]::NewLine) -ForegroundColor Red
    exit 1
}

# Detect local sibling LauncherKit repo for uncommitted/unpushed warnings.
$resolvedLocalKit = ''
if (-not [string]::IsNullOrWhiteSpace($LocalKitPath)) {
    $resolvedLocalKit = [System.IO.Path]::GetFullPath($LocalKitPath)
} else {
    $parentDir = Split-Path -Parent $RepoRoot
    if (-not [string]::IsNullOrWhiteSpace($parentDir)) {
        $candidate = Join-Path $parentDir 'LauncherKit'
        if (Test-Path -LiteralPath $candidate -PathType Container) {
            $resolvedLocalKit = [System.IO.Path]::GetFullPath($candidate)
        }
    }
}

if (-not [string]::IsNullOrWhiteSpace($resolvedLocalKit) -and (Test-Path -LiteralPath $resolvedLocalKit -PathType Container)) {
    $localInside = & git -C $resolvedLocalKit rev-parse --is-inside-work-tree 2>$null
    if ($LASTEXITCODE -eq 0 -and ($localInside -join '').Trim() -eq 'true') {
        $localDirty = & git -C $resolvedLocalKit status --porcelain 2>$null
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace(($localDirty -join '').Trim())) {
            Write-Host "WARNING: Local base repo '$resolvedLocalKit' has uncommitted changes:" -ForegroundColor Yellow
            Write-Host ($localDirty -join [Environment]::NewLine) -ForegroundColor Yellow
        }

        $upstream = & git -C $resolvedLocalKit rev-parse --abbrev-ref --symbolic-full-name '@{u}' 2>$null
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace(($upstream -join '').Trim())) {
            $unpushed = & git -C $resolvedLocalKit log --oneline '@{u}..HEAD' 2>$null
            if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace(($unpushed -join '').Trim())) {
                Write-Host "WARNING: Local base repo '$resolvedLocalKit' has unpushed commits:" -ForegroundColor Yellow
                Write-Host ($unpushed -join [Environment]::NewLine) -ForegroundColor Yellow
            }
        }
    }
}

if (-not $SkipFetch) {
    $fetchErr = & git -C $fullSubmodulePath fetch origin --quiet 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host "WARNING: Could not fetch origin for '$SubmodulePath' (offline or unreachable): $($fetchErr -join ' ')" -ForegroundColor Yellow
        exit 0
    }

    $hasOriginMain = & git -C $fullSubmodulePath rev-parse --verify --quiet origin/main 2>$null
    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace(($hasOriginMain -join '').Trim())) {
        $behindCommits = @(& git -C $fullSubmodulePath log --oneline 'HEAD..origin/main' 2>$null)
        if ($LASTEXITCODE -eq 0 -and $behindCommits.Count -gt 0) {
            Write-Host "INFO: '$SubmodulePath' is behind origin/main by $($behindCommits.Count) commit(s):" -ForegroundColor Cyan
            foreach ($line in $behindCommits) {
                if ($line -match '\bBREAKING\b') {
                    Write-Host "  [BREAKING] $line" -ForegroundColor Red
                } else {
                    Write-Host "  $line" -ForegroundColor Cyan
                }
            }
            if ($FailOnBehind) {
                exit 1
            }
        }
    }
}

Write-Host "OK: '$SubmodulePath' is clean and verified." -ForegroundColor Green
exit 0
