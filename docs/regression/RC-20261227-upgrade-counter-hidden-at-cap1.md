# RC-20261227-upgrade-counter-hidden-at-cap1 — Upgrade panel N/M counter hidden at capacity 1 (single slot shows via its frame alone; N/M returns at 2+)

> Status: active
> Title: Upgrade panel N/M counter hidden at capacity 1 (single slot shows via its frame alone; N/M returns at 2+)
> Plan: plan-upgrade-slot-cap-2026-09-30.md
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-27
> Legacy: none
> LastVerified: 2026-12-28

## Scenario

At the 2026-12-27 baseline (`upgradeCap` starts at 1, grows +1 every 2 battles, ceiling 6), the Upgrades panel holds 1 column at run start. The panel header reads four characters (`商店升级`) and the HP-pill-style N/M counter (`00/01`, `10f`/`5f` split labels riding `counterUsedOffset`/`counterTotalOffset` in `PanelsTuning`) sits on top of the header text in the narrow 1-column header band (see `PanelsTuning` tuning in `ShopUXManager`). Previously `ShopSectionPanels.FitPanel` set `counterUsed`/`counterTotal` active whenever the Upgrades panel had content, regardless of capacity, and an earlier 2026-09-30 ruling assumed the N/M counter was the only at-cap feedback — a premise superseded by persistent recessed empty frames (`SpawnUtilitySlots`, 2026-12-06) that already show whether the single slot is free or occupied. User ruling 2026-12-27: keep the compact counter offsets unchanged (`PanelsTuning.counterUsedOffset`, `PanelsTuning.counterTotalOffset` and `headerRightMargin` untouched in `GameScene.unity`), hide the Upgrades N/M counter while `upgradeCap <= 1`, and show it again once `upgradeCap >= 2`. Fix adds `ShopSectionPanels.ShouldShowUpgradeCounter(int)` (`upgradeCap >= 2`), threads `counterAllowed` into `FitPanel` so suppression persists across refits, and calls `RefreshCounter()` at the end of `RefreshLayout` so unhiding writes fresh strings on the same pass.

## Systems

`Assets/Scripts/UXPrototype/ShopSectionPanels.cs` (`ShouldShowUpgradeCounter`, `RefreshLayout`, `FitPanel` + `VISUAL-FIX(2026-12-27)` block), `Assets/Scripts/Editor/Tests/ShopSectionPanelsTests.cs` (`ShouldShowUpgradeCounter_HidesAtOneOrLess_ShowsAtTwoOrMore`, `FitPanel_UpgradeCounterSuppressionPersistsAcrossRefits_AndClearsOnRestore`, `RefreshLayout_UpgradeCounter_TracksUpgradeCapAndRefreshesTextOnRestore`), `Assets/Scripts/Editor/PlayTools/OuterLoopMatrixProbe.cs` (`OLM-1c` expects counter active iff `ShouldShowUpgradeCounter(s.upgradeCap)`), `Assets/Scripts/Editor/Tests/ShopShelfSlotFramesTests.cs` (reflection `FitPanel` invoke updated to pass 10th arg when present), `plans/plan-upgrade-slot-cap-2026-09-30.md`, `AGENTS.md`. Unchanged: `GameScene.unity` / `PanelsTuning` compact offsets, Deck panel `03/05` counter.

## Verify

**Step:** Start a run at baseline (`upgradeCap = 1`, 1 utility slot frame in the Upgrades row) and enter the Shop; refit the layout (buy/sell a normal card or reroll). Then raise `upgradeCap` to 2 (buy the `IncreaseUpgradeCap` meter card 添龛 if offered, or via baseline growth after 2 battles) and re-enter/refit Shop.<br>**Check:** At `upgradeCap = 1`, the Upgrades translucent panel and `商店升级` header render with no overlap, and neither `UpgradeCounterUsed` nor `UpgradeCounterTotal` is active — including after repeated `RefreshLayout` calls. At `upgradeCap >= 2`, both counter labels are active with fresh `used/` + `total` text (e.g. `00/02`) matching `upgradeCap` and the occupied-upgrade count, positioned at the tuned compact offsets; raising cap to 2 updates the text on the very same `RefreshLayout` pass even before `RefreshIfActive`. Deck counter `N/M` is unaffected. **EditMode (agent):** `ShopSectionPanelsTests` 12/12 passed (3 new cases red before the fix, green after), combined with `ShopSettleModeTests` + `ShopShelfSlotFramesTests` + `UpgradePanelSlotFramesTests` 82/82 passed; Play probe `OLM-1c` assertion updated to match the rule (Play run pending user opt-in).

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-28 | session=eye-20261228-a | kind=manual | tier=T1 | result=pass | User Play eye-check passed (user confirmed in Play with no issues: cap 1 hides Upgrades N/M while panel and header stay visible; N/M returns at cap 2+).
