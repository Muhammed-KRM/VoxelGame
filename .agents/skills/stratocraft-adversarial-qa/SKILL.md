---
name: stratocraft-adversarial-qa
description: Independent adversarial verification workflow for Stratocraft bug fixes and gameplay mechanics. Activate before claiming any bug fix or feature is done. Enforces legacy conflict scanning, delete-old-path hygiene, fresh-context subagent verification, and Tools/DevGuards/verify-delivery.ps1.
---

# Stratocraft Adversarial QA & Legacy-Cleanup Workflow

Use this skill ONLY when fixing bugs, removing legacy mechanics, or verifying gameplay changes (keeps per-turn token usage near zero when not needed).

## 1. Before Editing Any Mechanic (Conflict Scan)
1. Read `DECISIONS.md` to ensure you do NOT reintroduce a superseded legacy path.
2. Run the zero-token conflict scanner for every key symbol, item, or hotkey you will touch:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/scan-legacy-conflicts.ps1 -Query "<SymbolName>"
   ```
3. If an old conflicting handler exists (e.g. legacy hotbar path, legacy ghost cube, cone fallback, `[F4]` bypass), **delete or reroute the old path** — never stack new code underneath it.

## 2. Independent Adversarial Verifier Subagent (Before Saying "Done")
Never trust the author agent's own summary or self-written helper invocation.
Launch a **fresh-context** subagent (`research` for static diff/conflict audit; `self` when live Unity 6 PlayMode verification is required) with ONLY:
- The user's **exact verbatim requirements** (no softening or rephrasing),
- `DECISIONS.md`,
- The modified file list / `git diff`.

The verifier MUST check:
1. **Real Player Path:** Does the behavior work through the actual game loop (`Update`, real `[E]`/`[RMB]`/`[K]` input, crosshair raycast, both Survival and `[F4]` Creative)? Calling an isolated helper directly does NOT count as a pass.
2. **Legacy Conflict Hunt:** Are there any old competing code paths, duplicate item forms (e.g. brick in hotbar vs brick in two hands), or `[F4]` bypasses still active?
3. **Evidence & Honesty:** Inspect rendered screenshots / raw command outputs. Explicitly list a **"Dogrulayamadigim Noktalar" (Unverified Items)** section instead of claiming 100% coverage.
4. Verdict must be either **`PASS`** or **`FAIL (with exact File:Line & repro)`**.

## 3. Hard Delivery Gate (Mandatory Before Commit/Push)
Run:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1
```
Exit code MUST be `0`. If `1`, fix the reported violation and re-run.
