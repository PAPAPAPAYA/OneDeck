# Plan: Settle Reveal Bottom Confirm Button and Full Shop Dim (2026-12-27)

> Status: implemented
> Evidence: ShopSettleMode.RevealChrome.cs + ShopSettleMode.cs / ShopSettleMode.UnlockReveal.cs; EditMode ShopSettleModeTests 53/53 passed on 2026-12-27 (incl. 5 new tests); OuterLoopMatrixProbe / OuterLoopRevealProbe updated, Play verification pending user run
> Regression: 0/1 closed; play-pending: RC-20261227-settle-reveal-confirm-button

## 1. Background and User Rulings

Screenshot review of the settle reveal (`内心的黑暗` / `人面甲虫` flipped over a partially dimmed shop, bottom red note "还是在这里加一个确认按钮吧，整个shop panel都纳入到dim") led to four user rulings (2026-12-27):

1. Keep the current dynamic forward label (`下一卡包` vs `开始新局`) on the new reveal confirm button; style it like the existing white rounded `PhysButton` face (`GameColorPalette.ButtonFaceColor`, `chromeSprite`, shadow, restShadow/denyShift/hover lift), with the FULL `PhysButton` interaction state machine (disabled dim face + hover deny wiggle before all cards flip, lit white rounded face + press/confirm after the last flip).
2. Forward goes ONLY through the new confirm button during reveal. The borrowed top-left button stays `离开商店` disabled and input-suppressed while the reveal dim is active (including the 0.25s fade-out), so neither click nor hover can trigger forward on it.
3. The pause button (`OptionsButton`, `❚❚`) is NOT dimmed: it stays bright above the dim and clickable throughout the reveal.
4. Dim scope is unified across the shop: chrome chips, HP name plate, top-left button, `ShopSectionPanels` panels/counters/reroll, and underlying deck/sell UI all sit under the reveal dim; ONLY the spread cards/tiles, the bottom confirm button, and `❚❚` stay bright. Exception: `NoPack` run-end (`G1_ZeroPacks`, graduated account with nothing left to unlock, exhausted pool with no pending fixed unlocks) stays unchanged — no dim, top-left `开始新局` enabled immediately.

`ShowFixedUnlockReveal` zero-spawn fallback (`_spreadTotal == 0` in headless/edge sessions) follows rule 4a ("统一走"): it also shows the full dim and lights the bottom confirm `开始新局` instead of leaving top-left lit over no dim.

## 2. Design

- Sorting layers (Default layer, all world sprites/TMP): normal chrome, shelf/panels/counters and background renderers are `sortingOrder 0`; the reveal dim quad keeps `localPosition.z = DimZ` (-0.35) and `UnitSprite` viewport cover but moves to `sortingOrder = 20` (`RevealDimSortingOrder`), so it draws OVER chrome and shelf while staying BELOW spread cards/meta tiles (already boosted by `ux.enlargedSortingOrder` = 50 via `ShopWorldWidgets.AddSortingOrder`) and below the bottom confirm button (also boosted to `ux.enlargedSortingOrder`, minimum `RevealDimSortingOrder + 20` when `ux` is absent). Z-order no longer matters for the chrome because `ShopHudPage` lives at z = -98 (camera-distance sort would beat `DimZ` at equal `sortingOrder`).
- `OptionsButton` brightness: while `_revealDimVisible` is true, `BoostOptionsButtonSorting` shifts every `Renderer` under `ShopChrome.FindOptionsButton()` (including inactive children) by `BrightRevealSortingOrder + 10` (+60 with default `enlargedSortingOrder` 50) so `❚❚` (including shadow/label/press visuals) renders strictly above the dim and above overlapping/flying spread cards. Original per-renderer orders are cached once (`EnsureOptionsSortingSnapshot`) so repeated reveals during a fade-out never double-boost; `RestoreOptionsButtonSorting` restores exact saved values (skipping destroyed renderers) on fade-out completion, `ClearRevealDim`, `BuildStage` teardown, `Exit`, and `OnDisable`. `OptionsButton` is never disabled or input-suppressed, and its normal click toggles pause (`GamePause.GameplayBlocked`), which already blocks card flips (`ShopSettleFlipCard`), pack picks and confirm `PhysButton` presses plus `OnForward`/`OnChoosePack`.
- Bottom confirm button (`ShopSettleMode.RevealChrome.cs` partial, keeps `ShopSettleMode.cs` edits bug-fix sized per Code Placement Guide):
- Pure geometry `ConfirmSlotWorldY(spreadCenterY, spreadScale, confirmHeight, gapBelowSpread, viewportBottomY, bottomMargin)` = `max(spreadCenterY - 0.5 * CardFaceHeightFactor * spreadScale - gapBelowSpread - confirmHeight/2, viewportBottomY + bottomMargin + confirmHeight/2)`; X = camera/viewport center X. Tunables on `ShopSettleMode.Layout` match `ShopHudPage.ExitButton` prefab values: `confirmWidth = 5.3`, `confirmHeight = 1.5`, `confirmFontSize = 10`, `confirmGapBelowSpread = 0.5`, `confirmBottomMargin = 0.5`, `confirmRestShadow = 0.05`, `confirmDenyShift = 0.08`.
- Built via `ShopWorldWidgets.CreateWorldButton` on `_stage` (reused across picks of the same settle entry; destroyed with `_stage`), `label` wired by `CreateWorldButton`, `hoverText = string.Empty` so hover never swaps the dynamic label, `denyShift` from `PhysButton` defaults with rest/hover shadow `confirmRestShadow`, world action `OnForward`. Whole subtree gets `AddSortingOrder` above dim.
- Label source of truth is `ResolveForwardText()` (`_endState ? 开始新局 : ForwardLabel(HasNextPickToWalk(), !IsExhausted())`), matching `OnForward`'s own branch. `SetForward` remains the single entry point and keeps `_forwardReady` semantics unchanged (so auto-settle `NextAutoSettleStep` and existing `_forwardReady` tests keep working); during reveal it enables/disables the bottom confirm and holds top-left `离开商店` disabled + input-suppressed, while outside reveal (NoPack) it hides the confirm and restores top-left label/action/enabled state (`SetInputSuppressed(false)`).
- `FlySpreadAway` hides the confirm immediately on forward and starts `FadeRevealDimOut`; during fade-out `_revealDimVisible` stays true (OLR-4a behavior preserved) so top-left stays suppressed until `EndDimChrome` on fade completion lifts input suppression (in PickWalk top-left remains disabled `离开商店` via `SetForward(false)`).
- `NoPack` path calls `ClearRevealDim(false)` before `SetForward(true, StartNewRunText)`, guaranteeing no dim, hidden confirm and top-left `开始新局` with normal input.

## 3. Files Touched

- `Assets/Scripts/UXPrototype/ShopSettleMode.RevealChrome.cs` (new partial: confirm button build/layout/state, dim sorting + `OptionsButton` boost/restore, `BeginDimChrome`/`EndDimChrome`/`HideRevealConfirmButton`, `ResolveForwardText`, `ConfirmSlotWorldY`, fallback sprite/font resolution for headless tests).
- `Assets/Scripts/UXPrototype/ShopSettleMode.cs` (`Layout` confirm tunables, `BuildStage`/`ShowRevealDim`/`FadeRevealDimOut`/`ClearRevealDim`/`FlySpreadAway`/`ShowNoPack`/`Exit`/`SetForward`/`RestoreLeaveButton`/`OnDisable` wiring, class XML doc, `VISUAL-FIX(2026-12-20)` Regress note).
- `Assets/Scripts/UXPrototype/ShopSettleMode.UnlockReveal.cs` (`ShowFixedUnlockReveal` calls `ShowRevealDim` before the `_spreadTotal == 0` check so zero-spawn fallback shares dim + bottom confirm; doc comment updated).
- `Assets/Scripts/Editor/Tests/ShopSettleModeTests.cs` (5 new tests covering confirm Y placement/clamping, reveal confirm disabled->enabled & label & top-left suppression & `OnForward` next-pick, fixed-unlock headless fallback unified dim + `开始新局` confirm, `ShowNoPack` undimmed + top-left `开始新局` + confirm hidden, `OptionsButton` sorting boost idempotency/exact restore/destroyed-renderer safety; `NoPack` regression assertions added to two existing tests).
- Play probes (updated to match new control ownership; NOT executed in this session): `OuterLoopMatrixProbe.cs`, `OuterLoopRevealProbe.cs`, `OuterLoopUiSnapshot.cs`.

## 4. Verification Plan

- Compile: `AssetDatabase.Refresh(ForceSynchronousImport)` while unfocused; verify `isCompiling == false` and both `Assembly-CSharp.dll` and `Assembly-CSharp-Editor.dll` mtimes newer than the edited `.cs` files; console error count 0.
- EditMode: `ShopSettleModeTests` full fixture via Test Runner after `EditorSceneManager.SaveOpenScenes()`.
- Play probes (for a future user-authorized Play run): `OuterLoopMatrixProbe` (OLM-2e/OLM-4/OLM-9e click confirm and assert top-left stays `离开商店` disabled; OLM-5 NoPack and OLM-8/10 PickWalk/deny checks unchanged) and `OuterLoopRevealProbe` (OLR-1..7 confirm button enabled/labels, `RevealSortOrderOk` checks dim sortingOrder between 0 and spread/confirm, `OptionsButton` above dim during reveal and order restored after exit, plus `leaveButtonInputSuppressed`).

## Regression Linkage

- New regression entry: `RC-20261227-settle-reveal-confirm-button` (`> Plan: plan-settle-reveal-confirm-2026-12-27.md`).
- Superseding notes appended to `RC-20261215-row185`, `RC-20261216-row193`, `RC-20261220-row205` for the clauses this ruling replaces (top-left-only forward inside reveal, chrome/enlarge staying bright during reveal, reveal dim staying behind chrome).
