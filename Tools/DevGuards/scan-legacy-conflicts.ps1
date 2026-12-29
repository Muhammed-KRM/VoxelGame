param(
    [Parameter(Mandatory = $true)]
    [string]$Query,
    [int]$MaxMatches = 60,
    [string]$SubPath = "Assets/_Stratocraft"
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$targetRoot = Join-Path $repoRoot $SubPath

if (-not (Test-Path $targetRoot)) {
    Write-Host "[FAIL] Target path not found: $SubPath" -ForegroundColor Red
    exit 1
}

Write-Host "[DEVGUARDS] Scanning '$SubPath' for legacy/conflicting references to: $Query"
$files = Get-ChildItem -Path $targetRoot -Recurse -File -Filter "*.cs"
$matchesFound = Select-String -Path $files.FullName -Pattern $Query | Select-Object -First $MaxMatches

if (-not $matchesFound) {
    Write-Host "[INFO] 0 matches found."
    exit 0
}

$grouped = $matchesFound | Group-Object Path
foreach ($g in $grouped) {
    $relPath = $g.Name.Substring($repoRoot.Length).TrimStart('\', '/')
    Write-Host "`nFILE: $relPath ($($g.Count) match(es))" -ForegroundColor Cyan
    foreach ($m in $g.Group) {
        $trim = $m.Line.Trim()
        if ($trim.Length -gt 130) { $trim = $trim.Substring(0, 127) + "..." }
        Write-Host ("  L{0}: {1}" -f $m.LineNumber, $trim)
    }
}
Write-Host "`n[DEVGUARDS] Total printed: $($matchesFound.Count) (limit: $MaxMatches)"
exit 0
