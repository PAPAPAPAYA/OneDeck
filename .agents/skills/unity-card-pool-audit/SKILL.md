---
name: unity-card-pool-audit
last_reviewed: 2026-12-20
description: Audit the active OneDeck shop card pool for duplicate or overlapping designs, rarity distribution, axis-link density, and thin trigger support. Use when adding/removing/rebalancing cards or asking for a pool structure audit; not for field sync or loop verdicts.
---

# OneDeck Card Pool Audit

Audit the **shop pool as a set of designs**, not individual field truth. Keep this judgment-heavy audit separate from mechanical checks.

## Sources and denominators

- Pool membership is exactly `Assets/SORefs/ShopRefs/ShopPoolRef.asset` (`deck` GUIDs). Verify it with `check-shop-pool-ref`; do not infer it from directory counts, Notion rows or prefab names. `_Default cards/ZOMBIE` is a baseline, not a shop card.
- Card names/numbers/bindings come from prefabs. Notion “4.0 card database” is the design ledger (状态 / side note / design intent), not the sole truth for config. Pull a fresh snapshot through the Notion plugin or `tools/outputs/notion_query_40db.js`; a local snapshot is dated evidence, not live state.
- Field-level bidirectional comparison belongs to `unity-notion-card-sync`; desc↔listener mismatch belongs to `unity-card-listener-check`; loop safety belongs to production Infinity Gate (`unity-card-infinity-check` is candidates only). Do not duplicate those checks here.
- Never edit `状态` or issue Notion deletes from an audit result. Present findings and get explicit confirmation before writes.

## Audit method

1. Snapshot current active cards with rarity, desc, bindings and design intent. Record snapshot time and denominator (113 active entries at the 2026-12-20 local review: 32/56/25; re-check, never hard-code as a current fact).
2. Find exact/near-duplicate effects and same-rarity dominance candidates. Compare actual trigger + cost + target + outcome; do not trust an old name or desc-only overlap. Show both card IDs and the differing clause, then mark verdict as judgment unless objectively entailed.
3. Report rarity counts/percentages using the same active-pool denominator. There is no automatic pass/fail cap unless an approved current policy is cited; old `C15–17 / U45–52 / R27–31` targets from 2026-08 are historical, not enforced rules. Check thin trigger/status/reward layers and axis-to-axis density as prompts for design review.
4. If a generator/audit script is added, it must read current data and emit evidence (inputs hash/date, counts, candidate reasons); it must not write Notion or turn heuristic overlap into an auto-delete.

## Do not revive stale claims

The 2026-08-28 audit (`docs/4.0_Rarity_Iteration_StS2_2026-08-28.md`) is history. Do not reuse its counts, card examples, “thin layer” verdicts or duplicate pairs without current evidence: many cards were renamed/reworked or removed. Bury/Stage/Delay behavior and rarity policy must be checked in current `Assets/Scripts/Effects/` and current design decisions before drawing conclusions. New recurring structural failures belong in executable checks/tests where possible.
