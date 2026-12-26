---
name: unity-card-infinity-check
last_reviewed: 2026-12-20
description: Design-time triage for candidate infinite loops in OneDeck card drafts. Use before card designs reach a prefab or deck, to list loop hypotheses and route them to the production simulator. This never certifies termination.
---

# Card Infinity Preflight (design-time only)

This skill produces **unverified candidates** for a new card design. Production termination and detection are already implemented; do not recreate their algorithm or thresholds in prose.

## Authority

- `CombatManager` / `CombatBudgetGuard`: L0 is the only hard guarantee that every combat ends.
- `CombatArrangementCycleDetector`: L1 collects arrangement-cycle evidence; attribution and minimization run in the editor only.
- `RunBudgetSim.Options.LoopDetection()` (fatigue off) is the risk verdict. `Production()` is only for harm measurement: fatigue can inject cards and destroy a real loop, so a single "no loop" production seed proves nothing.
- Design, operation and limits: `plans/plan-infinity-detection-2026-09-17.md` §20–§24, especially §24; limits are `ScanGuardTotal=400`, `ScanMinimizerMaxRuns=120`, and scans must be sliced to avoid OOM.

## Workflow

1. Read the draft and, when available, the real serialized prefab/deck bindings — not a fixed list of triggers or card names. Check how reveals, cross-round persistent effects, delayed/deferred events, generated or revived instances, and repeated effect entry points could return all state to a prior arrangement with no progress.
2. Write only testable hypotheses: card(s), repeatable state cycle, resource/position invariant, and why the cycle might never reach a start-card break. Flag designs that copy/reuse instances, grow resources without a cap, or establish persistent triggers; absence from this list is not safety.
3. Route the actual prefab/deck to the production `LoopDetection()` simulator and Infinity Gate evidence path. Keep attacker attribution, minimization and reporting limited to PROVEN evidence. A static checklist, intuition, or a fatigue-on run is never a verdict.
4. Return: candidates with confidence/unknowns, suggested probe scenario, and validation status (`NOT RUN` / `TESTED`). Do not cite old fixed cutoffs, hard-coded example verdicts, or claim an exhaustive finite trigger taxonomy.

## Why the old algorithm was removed

State includes ownership, generation, position, statuses and enabled effect identities; ordinary reveal effects, nested/deferred effects and cross-round triggers behave differently. HP≤0 does not universally end the current arrangement, resources can return, and a no-damage loop can still be infinite. Any recurrence of a missed loop should become a simulator regression test, not more prose here.
