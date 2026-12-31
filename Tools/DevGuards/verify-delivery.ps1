param(
    [switch]$StrictWorkingTree
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot

function Count-InventoryItemKindSwitchBlocks {
    param([System.IO.FileInfo[]]$CsFiles)
    $total = 0
    foreach ($f in $CsFiles) {
        $raw = [System.IO.File]::ReadAllText($f.FullName)
        if ($raw -notmatch "InventoryItemKind\.") { continue }
        $lines = [System.IO.File]::ReadAllLines($f.FullName)
        for ($i = 0; $i -lt $lines.Length; $i++) {
            $trimmed = $lines[$i].Trim()
            if ($trimmed.StartsWith("//") -or $trimmed.StartsWith("*")) { continue }
            $swMatch = [regex]::Match($lines[$i], "\bswitch\s*(\(|$|\{)")
            if ($swMatch.Success) {
                $depth = 0
                $started = $false
                $hasIikInBody = $false
                for ($j = $i; $j -lt [Math]::Min($lines.Length, $i + 1500); $j++) {
                    $rawLine = if ($j -eq $i) { $lines[$j].Substring($swMatch.Index) } else { $lines[$j] }
                    $t2 = $rawLine.Trim()
                    $isComment = $t2.StartsWith("//") -or $t2.StartsWith("*")
                    if (-not $isComment) {
                        foreach ($ch in $rawLine.ToCharArray()) {
                            if ($ch -eq '{') { $depth++; $started = $true }
                            elseif ($ch -eq '}') { $depth-- }
                        }
                        if ($rawLine -match "InventoryItemKind\.") {
                            $hasIikInBody = $true
                        }
                    }
                    if ($started -and $depth -le 0) { break }
                }
                if ($hasIikInBody) { $total++ }
            }
        }
    }
    return $total
}

try {
    $failed = $false
    Write-Host "[DEVGUARDS] Running delivery verification in repo root..."

    # 1) Frozen fluid files must have 0 diff (DEC-05)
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

    $diffClean = $true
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
                $diffClean = $false
            }
        }
    }

    if ($diffClean) {
        Write-Host "[PASS] Diff hygiene checks passed (0 hardcoded paths, 0 test weakening, 0 Camera.main regressions)."
    }

    # 4) Ratchet baseline verification (monolith line ceilings + coupling counters + new file 800-line cap)
    $ratchetPath = Join-Path $PSScriptRoot "ratchet-baseline.json"
    if (-not (Test-Path $ratchetPath)) {
        Write-Host "[FAIL] Missing ratchet baseline file: Tools/DevGuards/ratchet-baseline.json" -ForegroundColor Red
        $failed = $true
    } else {
        $ratchet = Get-Content $ratchetPath -Raw | ConvertFrom-Json
        $ratchetFailed = $false

        foreach ($prop in $ratchet.fileLineCeilings.PSObject.Properties) {
            $relFile = $prop.Name
            $maxLines = [int]$prop.Value
            $fullFile = Join-Path $repoRoot ($relFile -replace '/', '\')
            if (Test-Path $fullFile) {
                $actualLines = [System.IO.File]::ReadAllLines($fullFile).Count
                if ($actualLines -gt $maxLines) {
                    Write-Host "[FAIL] Ratchet line ceiling exceeded for ${relFile}: ${actualLines} > ${maxLines}" -ForegroundColor Red
                    $failed = $true
                    $ratchetFailed = $true
                }
            } elseif ($maxLines -gt 0) {
                Write-Host "[WARN] Ratchet tracked file not at legacy path (verify if migrated in Faz 1..5): ${relFile}" -ForegroundColor Yellow
            }
        }

        $newFileCap = [int]$ratchet.metrics.NewFileMaxLines
        $exemptNewFiles = @()
        if ($ratchet.newFileLineExemptions) {
            $exemptNewFiles = @($ratchet.newFileLineExemptions)
        }
        $porcelain = @(git status --porcelain -- "Assets/_Stratocraft")
        foreach ($entry in $porcelain) {
            if ($entry.Length -lt 4) { continue }
            $statusFlag = $entry.Substring(0, 2)
            $relCandidate = $entry.Substring(3).Trim() -replace '\\', '/'
            if (($statusFlag -match '\?' -or $statusFlag -match 'A') -and $relCandidate.EndsWith(".cs")) {
                if ($exemptNewFiles -contains $relCandidate) { continue }
                $candFull = Join-Path $repoRoot ($relCandidate -replace '/', '\')
                if (Test-Path $candFull) {
                    $candLines = [System.IO.File]::ReadAllLines($candFull).Count
                    if ($candLines -gt $newFileCap) {
                        Write-Host "[FAIL] New C# file exceeds ${newFileCap}-line ceiling: ${relCandidate} (${candLines} lines)" -ForegroundColor Red
                        $failed = $true
                        $ratchetFailed = $true
                    }
                }
            }
        }

        $allRuntimeCs = @(Get-ChildItem -Path (Join-Path $repoRoot "Assets\_Stratocraft") -Recurse -Filter "*.cs")
        $ppCount = 0
        foreach ($f in $allRuntimeCs) {
            $ppCount += [regex]::Matches([System.IO.File]::ReadAllText($f.FullName), "\bPlayerPrefs\.").Count
        }
        if ($ppCount -gt [int]$ratchet.metrics.PlayerPrefsCallCount) {
            Write-Host "[FAIL] Ratchet PlayerPrefsCallCount exceeded: ${ppCount} > $($ratchet.metrics.PlayerPrefsCallCount)" -ForegroundColor Red
            $failed = $true
            $ratchetFailed = $true
        }

        $gkdCount = @(Select-String -Path $allRuntimeCs.FullName -Pattern "\bInput\.GetKeyDown\b").Count
        if ($gkdCount -gt [int]$ratchet.metrics.InputGetKeyDownCount) {
            Write-Host "[FAIL] Ratchet InputGetKeyDownCount exceeded: ${gkdCount} > $($ratchet.metrics.InputGetKeyDownCount)" -ForegroundColor Red
            $failed = $true
            $ratchetFailed = $true
        }

        $nonRaycasterCs = @($allRuntimeCs | Where-Object { $_.Name -ne "SingleCrosshairRaycaster.cs" })
        $extRayCount = @(Select-String -Path $nonRaycasterCs.FullName -Pattern "\bPhysics\.(Raycast|SphereCast|CapsuleCast|BoxCast|Linecast|Overlap|Check)\w*").Count
        if ($extRayCount -gt [int]$ratchet.metrics.ExternalRaycastCount) {
            Write-Host "[FAIL] Ratchet ExternalRaycastCount exceeded: ${extRayCount} > $($ratchet.metrics.ExternalRaycastCount)" -ForegroundColor Red
            $failed = $true
            $ratchetFailed = $true
        }

        $swCount = Count-InventoryItemKindSwitchBlocks -CsFiles $allRuntimeCs
        if ($swCount -gt [int]$ratchet.metrics.InventoryItemKindSwitchCount) {
            Write-Host "[FAIL] Ratchet InventoryItemKindSwitchCount exceeded: ${swCount} > $($ratchet.metrics.InventoryItemKindSwitchCount)" -ForegroundColor Red
            $failed = $true
            $ratchetFailed = $true
        }

        if (-not $ratchetFailed) {
            Write-Host "[PASS] Ratchet ceilings passed (11 monolith files, Switch=${swCount}/$($ratchet.metrics.InventoryItemKindSwitchCount), PlayerPrefs=${ppCount}/$($ratchet.metrics.PlayerPrefsCallCount), GetKeyDown=${gkdCount}/$($ratchet.metrics.InputGetKeyDownCount), ExtRaycast=${extRayCount}/$($ratchet.metrics.ExternalRaycastCount))."
        }
    }

    # 5) Stratocraft.Contracts asmdef purity check
    $contractsAsmdefPath = Join-Path $repoRoot "Assets\_Stratocraft\Contracts\Stratocraft.Contracts.asmdef"
    if (Test-Path $contractsAsmdefPath) {
        $cJson = Get-Content $contractsAsmdefPath -Raw | ConvertFrom-Json
        if (-not $cJson.noEngineReferences -or ($cJson.references -and $cJson.references.Count -gt 0)) {
            Write-Host "[FAIL] Stratocraft.Contracts.asmdef must set noEngineReferences=true and have 0 references!" -ForegroundColor Red
            $failed = $true
        } else {
            Write-Host "[PASS] Stratocraft.Contracts.asmdef purity verified (noEngineReferences=true, 0 references)."
        }
    }

    # 6) Optional strict check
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
