param(
    [switch]$StrictWorkingTree
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot

try {
    $failed = $false
    Write-Host "[DEVGUARDS] Running delivery verification in repo root..."

    # 1) Frozen fluid files must have 0 diff
    $frozenFiles = @(
        "Assets/_Stratocraft/Physics/Data/FluidCell16.cs",
        "Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs",
        "Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs",
        "Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs",
        "Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs",
        "Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader"
    )
    $frozenDiff = git diff --name-only -- $frozenFiles
    $frozenStaged = git diff --cached --name-only -- $frozenFiles
    if ($frozenDiff -or $frozenStaged) {
        Write-Host "[FAIL] Frozen fluid file(s) modified!" -ForegroundColor Red
        if ($frozenDiff) { Write-Host $frozenDiff }
        if ($frozenStaged) { Write-Host $frozenStaged }
        $failed = $true
    } else {
        Write-Host "[PASS] Frozen fluid files: 0 diff."
    }

    # 2) Assets/Screenshots leak guard
    if (Test-Path (Join-Path $repoRoot "Assets\Screenshots")) {
        Write-Host "[FAIL] Assets/Screenshots directory exists! Move screenshots outside Assets/." -ForegroundColor Red
        $failed = $true
    } else {
        Write-Host "[PASS] Assets/Screenshots: absent."
    }

    # 3) Diff scan for added lines only (unstaged + staged)
    $diffLines = @(git diff -U0 -- . ":(exclude)DECISIONS.md" ":(exclude)Tools/DevGuards/*" ":(exclude)docs/*" ":(exclude)DURUM_VE_DEVIR.md")
    $diffLines += @(git diff --cached -U0 -- . ":(exclude)DECISIONS.md" ":(exclude)Tools/DevGuards/*" ":(exclude)docs/*" ":(exclude)DURUM_VE_DEVIR.md")

    $badPatterns = @(
        @{ Name = "Hardcoded path (D:\\oyun)"; Regex = '^\+.*([Dd]:\\oyun|[Cc]:\\Users\\)' },
        @{ Name = "Test weakening ([Ignore)"; Regex = '^\+.*\[Ignore\b' },
        @{ Name = "Fake test (Assert.IsTrue(true))"; Regex = '^\+.*Assert\.IsTrue\(\s*true\s*\)' },
        @{ Name = "Fake test (Assert.Pass)"; Regex = '^\+.*Assert\.Pass\(' },
        @{ Name = "Lint suppression (nolint)"; Regex = '^\+.*//\s*nolint' },
        @{ Name = "Banned Camera.main in Stage1"; Regex = '^\+.*UnityEngine\.Camera\.main' }
    )

    $currentFile = ""
    foreach ($line in $diffLines) {
        if ($line -match '^\+\+\+\s+b/(.+)$') {
            $currentFile = $Matches[1]
            continue
        }
        if ($line -notmatch '^\+[^+]') { continue }
        foreach ($bp in $badPatterns) {
            if ($line -match $bp.Regex) {
                Write-Host "[FAIL] $($bp.Name) in ${currentFile}: $line" -ForegroundColor Red
                $failed = $true
            }
        }
    }

    if (-not $failed) {
        Write-Host "[PASS] Diff hygiene checks passed (0 hardcoded paths, 0 test weakening, 0 Camera.main regressions)."
    }

    # 4) Optional strict check
    if ($StrictWorkingTree) {
        $status = git status -s
        if ($status) {
            Write-Host "[WARN] Uncommitted changes present:" -ForegroundColor Yellow
            Write-Host $status
        }
    }

    if ($failed) {
        Write-Host "[DEVGUARDS] RESULT: FAIL" -ForegroundColor Red
        exit 1
    }
    Write-Host "[DEVGUARDS] RESULT: PASS" -ForegroundColor Green
    exit 0
}
finally {
    Pop-Location
}
