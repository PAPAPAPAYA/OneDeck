# Settle Page Entry — Segmented XP Bar Rise (Implementation Plan)

> Status: implemented
> Evidence: 5cec8fa6 (settle entry XP animation)
> Regression: 0/1 closed; play-pending: RC-20261227-settle-xp-bar-hold-full-segment

> **For agentic workers:** implement stage by stage; steps use checkbox (`- [ ]`) syntax for tracking. Code changes wait for the user's explicit 「修改代码」. After every `.cs` edit run `refresh_unity` (`compile: request`) before trusting any test result (stale-assembly ruling 2026-09-19).

**Goal:** when a run-end lands in the settle page, the XP bar must NOT show the banked end state immediately. It starts at the PRE-run fill and rises to the banked fill in segments — one segment per threshold crossed — after the Result→Shop transition lands. The claimable pack count follows the bar (the header counter's denominator ticks up per threshold), the pack row is built only after the bar lands with a staggered pop-in, and LV is redefined as **packs claimed** (it never moves during the entry animation; it ticks per claim during the walk, as it already does).

**原状态:** implemented 2026-12-16 — all code stages done. Before the OLM-1d regression fix: targeted EditMode 40/40 passed, full EditMode 1134 passed / 0 failed / 1 pre-existing ignored (1135 total). Live `Resources/PhaseTransitionConfig.asset` resolves `settleEntryXpAnim=True`. Agent Play Mode verification (2026-12-16, unity-playmode-verify): the initial OLM matrix run passed 73/74; OLM-1d failed because `ShopSectionPanels.FitPanel` re-showed the shelf from stale targets after settle hid it. Fixed via the persistent `_shelfVisible` suppression flag (ShopSectionPanels.cs) with a regression test; after the fix targeted EditMode `ShopSectionPanelsTests` 9/9 and `ShopSettleModeTests` + `ShopSectionPanelsTests` 33/33 passed, and the full OLM matrix passed 74/74 with zero errors/warnings (OLM-1d `dim=False shopPanel=False rerollVisible=False board=0`; all OLM-4f shelf restores passed). Targeted T3 ON-path probes passed for five-threshold grants and graduated claims-only LV; parity with toggle OFF matched. Real Result→Shop transition Play verification by the user is still pending. Rulings locked 2026-12-16. Extends `plans/plan-settle-mode-left-column-2026-12-14.md` (R1-R21 unchanged unless restated below); its seams (`TryActivate` / `Active` / `ShouldActivate` / `Exit`) are untouched. **2026-12-27 D3 arrival-ordering revision (user ruling 方案 A, 「经验条不会充满就会开始新的一条」):** bar holds 100% for `holdSec` after header `m` ticks on arrival, then resets to 0 and rises the next segment; `PaintXp` fills full track and hides the 0% stub — see D3 below and `docs/regression/RC-20261227-settle-xp-bar-hold-full-segment.md` (targeted EditMode 60/60, 3 new tests red-before-green verified; real Play visual check still pending).

## Rulings (user, 2026-12-16)

Marked **(default)** = proposed by the agent and accepted; strike to change.

- **E1** The XP bar animates on settle-page entry: start = PRE-run fill, end = banked fill, one segment per threshold crossed, starting only after `PhaseTransitionDriver.IsTransitioning` flips false (the Result→Shop landing). Bypass paths (driver unavailable: batch / headless / config off) start immediately. A ~3s landing-wait timeout guards against a hung transition.
- **E2** The claimable pack count is not shown directly at entry. The header counter's denominator ticks up as the bar crosses each threshold. **Format during the animation: `卡包 1/{m}`** — n stays 1, m ticks 0→granted (user picked the recommended option); the header text is empty while m = 0 (no `卡包 1/0`). After the animation, `RenderPick` renders the normal `卡包 n/m`.
- **E3** **LV = packs claimed** (career claimed count). The LV chip does NOT move during the entry animation (nothing has been claimed yet); it ticks +1 per claimed pack during the walk — which is today's walk-time behavior (`CompletedPicks(session)` = `FirstPickIndex - 1 + CurrentPick`, ShopSettleMode.cs:226) and stays untouched. This retires the earlier idea of pinning walk-time LV to the granted count.
- **E4** The R16 graduated branch flips to claims-only: `ShowNoPack` uses `CompletedPicks(_session)` (countAllPicks **false**), no longer counting unclaimable grants. **This semantic fix is unconditional — it applies whether `settleEntryXpAnim` is ON or OFF (user ruling E9).** Accepted consequence (user-informed): after pool graduation LV sits permanently below the XP bar's granted-based anchor — terminal state, cosmetic only. Supersedes the "LV keeps step with the XP bar" clause of R16.
- **E5** No persisted career-claimed counter. `FirstPickIndex - 1` remains the derivation of "claimed before this session"; it equals the true claimed count unless a prior session dropped unclaimed picks at graduation (terminal state only). Accepted drift; no MetaProgressStore field, no commit DTO change, no server change.
- **E6** The pack row is built AFTER the animation lands, with a **staggered pop-in**: each pack face + label button scales 0 → 1 with OutBack overshoot ~2.2 / ~0.16s (the shop bounce vocabulary, commit `f0a37d5b`), stagger ~0.07s per pack. Panel frame and header are visible from the start; the row appears after the bar lands. (default)
- **E7** Kill switch `settleEntryXpAnim` (bool, default ON) on `PhaseTransitionConfigSO` next to `settleModeEnabled`. OFF = synchronous presentation only: final fill + immediate `RenderPick`, no landing wait / bar animation / pack pop-in. OFF does **not** restore today's granted-counting LV — the E4 claims-only semantics applies in both modes. Play fixtures/probes that poke the page right after `EnterShop` turn `settleEntryXpAnim` off in `Seed` (D6).
- **E8** Everything else in the mode is unchanged: claim flow, flips, forward button gating, exit sequence, session schema, `XpBar01`'s at-rest semantics, `Min(lv, 31)` cap, commit payload.
- **E9 (resolved 2026-12-16, user picked B — 语义统一)** LV = packs claimed is a semantic rule, not part of the entry-animation presentation; `settleEntryXpAnim` gates only the animation / pop-in. `ShowNoPack` and OLM-10c therefore flip to claims-only unconditionally. Toggle-OFF probes see the new LV too; the kill switch is not a full rollback of E4, and E7's "today exactly" wording is retired.

## Verified current behavior (facts this plan builds on)

1. **The grant is banked before the page opens.** `MetaSettleService.ApplyRunEnd` (MetaSettleService.cs:62) does `careerXp += xp` and `picksGranted += granted`, then `BeginSession` (:119) stores the session with `Xp / PicksGranted / FirstPickIndex / Picks[]`. `BeginSession` sets `MetaProgressStore.PendingSettlement` (:143).
2. **Entry renders the end state immediately.** `Activate` → `BuildStage` → `BuildLvRow` → `ApplyXpFill()` (ShopSettleMode.cs:476) fills the bar from `XpBar01(MetaProgressStore.Current, cfg)` (:545-560) — the banked fill. Note the existing mismatch this plan fixes: at entry the BAR already shows the post-run fill while the LV chip shows `FirstPickIndex - 1` (PRE-run) — bar and LV have been inconsistent at entry all along.
3. **Transition timing.** `TryActivate` runs inside `ShopManager.EnterShop` (ShopManager.cs:444), which fires at the START of `ResultToShopRoutine` via `pm.AdvanceFromResultToShop()` (PhaseTransitionDriver.cs:826, ~:846) — the stage is built while the camera is still descending. Landing (`_transitioning = false`, `ShopInputGate.Unblock()`) is the entry-animation start signal. `PhaseTransitionDriver.IsTransitioning` is the pollable seam; bypassed transitions never set it.
4. **Input gating survives the landing.** `ShopInputGate` is reference-counted (ShopInputGate.cs:8-23), so an entry-animation `Block()` is not cancelled by the routine's landing `Unblock()`. The mode already has the `_gateHeld` / `HoldGate()` / `ReleaseGate()` pattern to reuse (ShopSettleMode.cs:946-981).
5. **Threshold math is pure and complete.** `Need(n) = 1 + floor(slope·(n-1))`, `CumNeed(n)`, `PicksCrossed(careerXpAfter, grantedBefore, cfg)` (MetaRollService.cs:54/60/77). `Need` never returns 0 for `slope ≥ 0`, so there is no bar-locks-full terminal state to special-case.
6. **The graduated probe asserts granted-counting LV today.** OLM-10c: `expectedLv = s.firstPickIndex - 1 + s.pickCount` (OuterLoopMatrixProbe.cs:493) on the `Graduated_WithPicks` fixture — this flips under E4, unconditionally in both toggle modes. The R16 unit test (`CompletedPicks_CountsGrantedPicksOnAGraduatedSession`, ShopSettleModeTests.cs:104) flips too.
7. **The LV chip is settle-page-only.** `_lvChip` is built by `ShopSettleMode` itself; no other UI reads it. Ruling E3 cannot leak into the shop HUD.

## Design

### D1 — Pre-state derivation (no storage change)

Computed once at `Activate` from the session already in hand:

```
preCareerXp    = MetaProgressStore.Current.careerXp - _session.Xp
prePicksGranted = MetaProgressStore.Current.picksGranted - _session.PicksGranted
```

`ApplyRunEnd` performs exactly one float addition per field, so the derivation is exact to 1 ulp. Zero-storage subtraction is the chosen source (user ruling 2026-12-16: no runtime snapshot, no schema change). Guard: clamp to the PRE pick's own segment — `preCareerXp = Clamp(preCareerXp, CumNeed(prePicksGranted, cfg), CumNeed(prePicksGranted + 1, cfg))`. `CumNeed(prePicksGranted)` is the segment's lower bound, the next threshold is its upper bound; clamping to `CumNeed(prePicksGranted)` (an earlier draft) would zero every mid-segment pre fill. The lower clamp also absorbs negative 1-ulp drift. `granted = _session.Picks.Count` is the segment count; the final waypoint is `MetaProgressStore.Current.careerXp` (banked).

### D2 — Static planner (pure, EditMode-testable)

Per the "pre-play pure computation → static planner" convention (AGENTS.md Animation System):

```
XpEntryAnimPlan(preCareerXp, finalCareerXp, prePicksGranted, cfg, budgetSec, xpSegmentDur, xpHold, popInSec)
		→ XpEntryAnimPlanResult { waypoints, popScale }
		waypoint = { toXp, crossesThreshold, packsAfter, moveDur, holdSec }
		waypoints = [ {CumNeed(pre+k), true, k} for k = 1..granted ]
												+ [ {finalCareerXp, false, granted} ]   // only if finalCareerXp > CumNeed(pre+granted)
```

- A 0-pick run yields a single leftover waypoint (bar rises once; no counter — the header is hidden in that layout anyway; E4 path).
- Under E3 the planner carries NO lvAfter: LV is claimed-based and is not animated. `packsAfter` is the arrival count; the driver's per-frame header m comes from `crossedSoFar` (D3), never from the in-flight waypoint.
- `popInSec` = `packCount == 0 ? 0 : packPopDur + (packCount − 1) × packPopStagger` (packCount = `row.Count` of the first pick row; 0 on the no-pack path), computed by `Activate` and passed in.
- **`xpAnimBudget` is a TOTAL cap** (user ruling 2026-12-16): from the first waypoint's tween start until the last pop-in completes; the landing wait is excluded. Holds and pop-in are INSIDE the budget.
	- `waypointCount = granted + (finalCareerXp > CumNeed(pre+granted) ? 1 : 0)`, `holdCount = granted`.
	- `naturalBar = waypointCount × xpSegmentDur + holdCount × xpHold`.
	- If `popInSec > budgetSec` (pathological): bar beats are 0 and `popScale = budgetSec / popInSec` (driver multiplies `packPopDur` and `packPopStagger` by it). Total is then exactly `budgetSec`.
	- Else if `naturalBar ≤ budgetSec − popInSec`: authored cadence — `moveDur = xpSegmentDur`, `holdSec = xpHold`, `popScale = 1`.
	- Else: `barBudget = budgetSec − popInSec` (≥ 0); scale ALL bar beats together — `moveDur = xpSegmentDur × barBudget / naturalBar`, `holdSec = xpHold × barBudget / naturalBar`; `popScale = 1`. Movement and holds compress proportionally so a huge grant can never spend more than the budget on the bar.
	- Guarantee: `waypointCount × moveDur + holdCount × holdSec + popInSec × popScale ≤ budgetSec` for every grant size; authored cadence is used in the normal case. Default `xpAnimBudget` raised to ~3.5s (was ~2.2s): covers 6 thresholds at authored cadence with a 3-pack row (6×0.35 + 6×0.12 + 0.16 + 2×0.07 = 3.12s); more only compresses.
- Testable with zero Unity APIs; `cfg` is the only SO input (read-only).

### D3 — Display driver

- One coroutine (or `DOVirtual.Float` chain, `SetLink(_stage.gameObject)`) on `ShopSettleMode` animates `xpAnimated` waypoint by waypoint with the planner's `moveDur` / `holdSec`: ease for `moveDur`, then `holdSec` pause at each threshold waypoint (counter tick; optional `DOPunchScale` on the LV chip is NOT wanted under E3 — the hold is for the counter tick and a subtle bar flash only; bar flash (default): none — strike to add).
- **Arrival ordering (2026-12-27 revised — user ruling 方案 A; supersedes the earlier "evaluate fill with the new count before hold" clause).** `crossedSoFar` = thresholds already reached and drives ONLY the header counter `m`. On reaching threshold k (tween complete): increment `crossedSoFar` to k so the header ticks `卡包 1/k` immediately, **while the bar stays on the segment it just filled** (`barPicksGranted = prePicksGranted + k - 1`, `xpAnimated = CumNeed(pre+k)`) for the whole `holdSec`. Only AFTER `holdSec` elapses does the bar's segment anchor advance to `prePicksGranted + k`, which drops the fill to the empty start of the next segment (`XpBar01(CumNeed(pre+k), pre+k, cfg) = 0`); the next segment's tween (or leftover) then rises from there. Landing exactly on the last threshold (no leftover) therefore fills to 100%, holds `holdSec`, then resets to 0 before completion — no full-frame flash at completion and no early reset. `PaintXp` also paints the full track at `frac == 1` (clamp upper bound `_xpTrackW`, not `_xpTrackW - r`) and hides the fill renderers at `frac == 0` (no residual rounded stub). See `RC-20261227-settle-xp-bar-hold-full-segment.md`.
- Per frame: `m = crossedSoFar`; `header = m ≥ 1 ? HeaderCounterText(1, m) : ""` (empty while m = 0 → E2); bar `fill = XpBar01(xpAnimated, barPicksGranted, cfg)` with `barPicksGranted` advancing only after each threshold's `holdSec`. `packsAfter` on a waypoint is only the arrival target, never the per-frame header.
- **`XpBar01` gains an overload** `XpBar01(float careerXp, int picksGranted, MetaConfigSO cfg)`; the existing `XpBar01(MetaProgress, cfg)` delegates to it. At-rest semantics unchanged (fact 2's store read stays).
- On completion: re-render through the EXISTING at-rest path (`RefreshBar(CompletedPicks(_session))` inside `RenderPick`, which itself calls `ApplyXpFill`) so the animated end state and the toggle-OFF end state are pixel-identical. Terminal picks stay unchanged: the LV label is claims-only; the bar resets to the next segment's 0 after the final `holdSec` hold, before completion (previous bullet; 2026-12-27 ruling).

### D4 — Entry sequencing (the only structural change in `Activate`)

```
Activate:
		BuildStage()                        // unchanged
		if (anim enabled)
						render PRE state                // bar pre-fill via the overload; LV chip = CompletedPicks(_session) (claims)
						HoldGate();                     // _gateHeld pattern; survives the landing Unblock (fact 4)
						wait for !PhaseTransitionDriver.IsTransitioning   // Update poll, 3s timeout; timeout → start playback anyway
						run plan (D3)                   // total moveDur + holdSec, scaled by the planner to fit xpAnimBudget incl. pop-in
						RenderPick()                    // unchanged verdict logic; BuildPacks + stagger pop-in (E6, scaled by popScale)
						wait until the last pack pop-in completes (popInSec × popScale; 0 when no row)
						ReleaseGate()                   // only now — NOT right after RenderPick
		else
						immediate path                  // ApplyXpFill() at build = banked; RenderPick(); no PRE state, no wait, no pop-in
```

- `_entryAnimRunning` guards re-entry: `RenderPick` is also called on every 下一卡包 — the animation must run exactly once, at first entry. `Exit` / `OnDisable` kill the coroutine/tween (existing OnDisable precedent ShopSettleMode.cs:967-974) and MUST also release the held gate (static reference count: a leak freezes shop input for the rest of the session).
- **ReleaseGate is after the pop-in.** Pack roots carry the clickable `PhysButton` / BoxCollider2D and the label buttons are live as soon as `RenderPick` runs; releasing at `RenderPick` would leave packs clickable while still scaling from 0 (and forward/exit live during the pop). The gate stays held through `popInSec × popScale`. No-pack path: `ShowNoPack()` has no pop → release right after it. Any early exit path must release too.
- The deck pin (`SettleDeckPanelTopY`) is computed at `Activate` from `_panelShown` as today — the deck band never moves mid-visit, animation or not.
- The no-pack / graduated path (E4) routes through the same gate: bar rises (segments if grants > 0, single rise otherwise) → then `ShowNoPack()`. The header stays hidden there; the forward button stays disabled until the bar lands.
- During the animation the forward button is already disabled (`SetForward(false)` at `BorrowLeaveButton`) — no new gating needed beyond the input gate.
- No transition active (`!PhaseTransitionDriver.IsTransitioning` on entry — fixtures, or a producer with no driver) → the wait passes immediately and playback starts on the first Update. There is no separate "driver unavailable" branch here: `TryActivate` already returns false when `!PhaseTransitionDriver.Available` / config off, leading to the unchanged pre-settle path.

### D5 — Pack-row stagger pop-in (E6)

After `BuildPacks` in the entry flow only: for each pack i, `face + label button` scale from 0 → 1, `OutBack(overshoot ~2.2)`, ~0.16s, delay `i × ~0.07s`. Values live in `Layout` (play-tunable, same pattern as the rest of the file). Durations and delays are multiplied by the planner's `popScale` (normally 1) so the pop-in fits the total budget. The mid-walk `RenderPick` calls (subsequent packs) do NOT pop — the pop is an entry beat only.

### D6 — Toggle + fixtures (E7)

- `PhaseTransitionConfigSO`: `public bool settleEntryXpAnim = true;` with a Tooltip, in the existing "Shop settle mode" header block (SOScripts/PhaseTransitionConfigSO.cs:53).
- `OuterLoopPlayFixtures` does NOT currently toggle `settleModeEnabled` anywhere (it only reads it in `CanSeed`), and `Seed` enters the shop directly via `shop.EnterShop()` with `PhaseTransitionDriver.IsTransitioning == false`. Add a real toggle: in `Seed`, set `cfg.settleEntryXpAnim = false` before `EnterShop` and restore the previous value in a `finally` (config is the shared SO asset; a leaked edit persists). Probes then stay synchronous (no landing wait, no rise, no pop-in); the claims-only LV of E4/E9 still applies.

## Stages

### Stage 1 — Pure layer (no visual change)

- [x] `XpBar01(float, int, MetaConfigSO)` overload; existing signature delegates to it.
- [x] `XpEntryAnimPlan` static planner (D2) with the clamp guard (D1).
- [x] EditMode tests: 0-pick single leftover waypoint; multi-pick waypoint ordering (thresholds ascending, final last); waypoint values == `CumNeed` values; `packsAfter` sequence 1..granted; budget compression — total including holds and pop-in ≤ `xpAnimBudget` for many-threshold grants, natural cadence untouched while it fits; popScale fallback; clamp bounds `[CumNeed(pre), CumNeed(pre+1)]` keep a mid-segment pre state mid-segment; planner equivalence with `PicksCrossed`; `XpBar01` overload equivalence.
- [x] `refresh_unity` → full EditMode suite green, zero drift vs the current baseline.

### Stage 2 — Entry animation + semantics flip

- [x] `PhaseTransitionConfigSO.settleEntryXpAnim` (E7) + `Layout` tuning fields: `xpSegmentDur` (~0.35s), `xpCrossHold` (~0.12s), `xpAnimBudget` (~3.5s, TOTAL cap incl. holds + pop-in), `packPopDur` (~0.16s), `packPopStagger` (~0.07s), `packPopOvershoot` (2.2).
- [x] `Activate` sequencing (D4): pre-render, landing wait (3s timeout → start playback), plan playback with arrival-tick ordering (D3), `RenderPick`, wait for pop-in, then `ReleaseGate`; `_entryAnimRunning` + tween kill and gate release on `Exit`/`OnDisable`.
- [x] Counter ticking (E2): `卡包 1/{m}`, empty while m = 0; normal `卡包 n/m` after.
- [x] Pack-row pop-in (E6) on entry only.
- [x] `ShowNoPack` → `CompletedPicks(_session)` (E4), unconditional (E9); no-pack path routes through the same gate (bar rise first, then `ShowNoPack`).
- [x] EditMode: flip the R16 case (`CompletedPicks_CountsGrantedPicksOnAGraduatedSession` → claims-only expectation); assert the graduated entry LV is claims-only with the toggle both ON and OFF (OFF path can be synchronous); add an entry-path static test if any helper surfaces. Full suite green.

### Stage 3 — Fixtures / probe + verification

- [x] `OuterLoopPlayFixtures.Seed`: add `settleEntryXpAnim=false` (save/restore around `EnterShop`) — today there is no toggle to follow (D6).
- [x] `OuterLoopMatrixProbe` OLM-10c: `expectedLv = s.firstPickIndex - 1` (drop `+ s.pickCount`) — unconditional, so the existing toggle-OFF probes get the new expectation too (E4/E9).
- [x] Optional probe step (toggle ON path): after landing the row is absent until the bar lands; after landing, final state == toggle-OFF at-rest render (`lvText`, counter, pack count), including the same claims-only LV. Skip if probe timing proves brittle — the toggle-OFF OLM cases already cover the end state. — Done 2026-12-16 via execute_code Play probes: five-threshold run (1→13 XP, 5 crossings, header 1/1→1/5, packs first appear only at animXp 13 while gate held, gate released on done with pack scales back to 1 at peak 1.154×), toggle-OFF at-rest matched final (LV1, 卡包 1/5, 3 faces, fill 0.25); graduated pool (all 113 owned) animated 4→6→9 while LV stayed LV3, no packs, then 开始新局. T3 (direct EnterShop + real ApplyRunEnd seeding, not the real camera transition).
- [ ] Play verification by the user (real Result→Shop transition not yet run; agent T3 ON-path probes cover only the settle-mode hook and at-rest parity): transition lands → bar rises segment by segment → counter ticks → row pops in; toggle OFF → synchronous at-rest render (final fill + immediate `RenderPick`, no pop-in) with the same claims-only LV (E4/E9).

## Files touched

| File | Change |
|---|---|
| `Assets/Scripts/UXPrototype/ShopSettleMode.cs` | Entry controller, `XpBar01` overload usage, planner, pop-in, `ShowNoPack` flip, `Layout` fields — bug-fix sized inside the existing file, seams untouched |
| `Assets/Scripts/SOScripts/PhaseTransitionConfigSO.cs` | 1 bool |
| `Assets/Scripts/Editor/PlayTools/OuterLoopPlayFixtures.cs` | Toggle off in fixtures |
| `Assets/Scripts/Editor/PlayTools/OuterLoopMatrixProbe.cs` | OLM-10c expectation flip |
| `Assets/Scripts/Editor/Tests/ShopSettleModeTests.cs` | R16 case flip + planner/overload tests |
| `Assets/Scripts/UXPrototype/ShopSectionPanels.cs` | OLM-1d follow-up: keep the shelf hidden across later refits while settle owns the visit, restore after exit |
| `Assets/Scripts/Editor/Tests/ShopSectionPanelsTests.cs` | Regression for hidden shelf surviving a shop `FitPanel` refit and returning on `SetShelfVisible(true)` |
| `docs/RegressionChecklist.md` | Row 195 evidence |

No session schema, no `MetaProgressStore` field, no server change, no prefab/scene change.

## Risks / boundaries

- **Walk-time re-entry**: `RenderPick` runs on every pack advance — `_entryAnimRunning` must make the animation strictly entry-only, or LV/bar would re-animate mid-walk.
- **Headless/fixture timing**: with the toggle ON, the row exists only after landing wait (≤3s) plus playback (≤ `xpAnimBudget` ≈ 3.5s). Fixtures that immediately click pack labels must either wait or run toggle-OFF (as `OuterLoopPlayFixtures.Seed` does, D6).
- **Graduated-with-grants entry**: bar animates `granted` segments, then lands in the no-pack layout — the header is hidden the whole time; only the bar moves. Covered by the E4 routing.
- **Terminal LV drift (E5)**: documented, accepted, cosmetic-only; revisit only if a future feature reads LV as data.
- **Process**: `refresh_unity` (`compile: request`) after every `.cs` edit; long-suite runs need `init_timeout` ~180000; save the scene (`EditorSceneManager.SaveOpenScenes`, pre-approved) before any Test Runner run.
