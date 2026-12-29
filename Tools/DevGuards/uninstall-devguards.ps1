$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path

$targets = @(
    (Join-Path $repoRoot ".agents\skills\stratocraft-adversarial-qa"),
    (Join-Path $repoRoot "DECISIONS.md")
)

foreach ($t in $targets) {
    if (Test-Path $t) {
        Remove-Item -Path $t -Recurse -Force
        Write-Host "[REMOVED] $t"
    } else {
        Write-Host "[SKIP] Not present: $t"
    }
}

Write-Host ""
Write-Host "[NOTE] To finish removing Tools/DevGuards itself, run from repo root:"
Write-Host "  Remove-Item -Recurse -Force Tools\DevGuards"
Write-Host "[NOTE] Also remove Rules 8-10 manually from .agents/rules/GEMINI.md if you no longer want them."
exit 0
