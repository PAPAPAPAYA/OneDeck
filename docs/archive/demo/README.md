# Archived outer-loop demo prototypes

Both files are **verbatim prototypes** kept for traceability. They model the design as it stood on
**2026-12-06 .. 2026-12-11**, which the 2026-12-13 rulings have since replaced. Do not port numbers
or behaviour from them.

| File | What it was | Why it is stale |
|---|---|---|
| `PackOfferDemo.html` | Settle-mode interaction prototype (offer row, stacked packs, spread-and-flip reveal, meta card, unlock tile) | Meta was ONE face-up card with no flip; the roster was 2 residents (XP + directed); no 2-card meta pack; no K=4 from G8; the post-graduation sink era |
| `OuterLoopEconomyDemo.html` | Economy simulator (XP thresholds, packs per run, graduation distributions, controls) | Modelled only the XP purchases (N=31 slots), i.e. without the directed upgrade and the rest of the 14-slot roster; several knobs have since been settled (q = 0.13, gold label ✦✦✦, escalation shelved) |

## Where the current design lives

- **Design of record (single source):** `docs/OuterLoop_Design_Of_Record.md` - pack rule §4, gold §5,
  progression §6, deck/upgrade curves §7, meta roster §8, simulation caveats §15.
- **Interaction spec:** `plans/plan-outer-loop-uiux-2026-12-04.md` section S1 (settle mode, reveal
  state machine, LV/XP combo, meta pack as a face-down 2-card pack).
- **One-page map:** `docs/demo/OuterLoopUnlockMap.html` (current).
- Historical ruling text: `docs/archive/OuterLoop_MetaProgression_Design_2026-11-28.md`.
