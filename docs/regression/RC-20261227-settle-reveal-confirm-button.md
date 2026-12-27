# Settle reveal forwards via bottom white rounded confirm button and full shop dims except spread, confirm and pause button

> Status: active
> Title: Settle reveal forwards via bottom white rounded confirm button and full shop dims except spread, confirm and pause button
> Plan: plan-settle-reveal-confirm-2026-12-27.md
> Category: visual
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-27
> Legacy: none
> Tests: ShopSettleModeTests.ConfirmSlotWorldY_SitsBelowSpreadInsideViewport_AndClampsToBottomMargin, ShopSettleModeTests.ShowRevealDim_DimsAboveChrome_KeepsLeaveSuppressed_AndLightsBottomConfirmOnlyWhenFlipped, ShopSettleModeTests.ShowFixedUnlockReveal_HeadlessFallback_UsesUnifiedDimAndBottomConfirmStartNewRun, ShopSettleModeTests.ShowNoPack_KeepsUndimmed_HidesConfirm_AndEnablesTopLeftStartNewRun, ShopSettleModeTests.OptionsSortingBoost_IsIdempotent_RestoresExactOrders_AndSurvivesDestroyedRenderers

## Scenario

User ruling (2026-12-27, superseding R5-R7 inside the settle reveal only): while a settle pack reveal or fixed-unlock reveal (and its zero-spawn fallback) is active, the reveal dim covers the WHOLE shop (top bar chips, HP name plate, borrowed top-left button, 卡包/卡组/商店升级 panels and counters, deck cards and sell UI). Only three things stay bright above the dim: the spread cards/meta tiles, the new bottom confirm button (existing white rounded `PhysButton` face + shadow, full disabled/deny/hover/press interaction, dynamic label `下一卡包` or `开始新局`), and the pause button (`❚❚` OptionsButton). Forward during reveal runs ONLY through the bottom confirm button; the top-left button reads `离开商店` and is disabled + input-suppressed until the dim fade-out finishes. `NoPack` run-end (`G1_ZeroPacks`, graduated with no pending unlocks, exhausted pool without pending fixed unlocks) stays unchanged: no dim, no confirm button, top-left `开始新局` lit and clickable. Pause (`❚❚`) during reveal blocks flips and confirm presses; unpausing resumes reveal.

## Systems

`ShopSettleMode.cs` (`ShowRevealDim`, `FadeRevealDimOut`, `ClearRevealDim`, `FlySpreadAway`, `ShowNoPack`, `SetForward`, `RestoreLeaveButton`, `Exit`, `OnDisable`, `Layout` confirm tunables, `VISUAL-FIX(2026-12-20)`), `ShopSettleMode.RevealChrome.cs` (`EnsureRevealConfirmButton`, `ApplyRevealConfirmState`, `ConfirmSlotWorldY`, `BoostOptionsButtonSorting` / `RestoreOptionsButtonSorting`, `BeginDimChrome` / `EndDimChrome` / `HideRevealConfirmButton`, `ResolveForwardText`), `ShopSettleMode.UnlockReveal.cs` (`ShowFixedUnlockReveal`), `ShopWorldWidgets.cs` (`CreateWorldButton`, `AddSortingOrder`), `PhysButton.cs` (`SetDisabled`, `SetInputSuppressed`), `ShopChrome.cs` (`FindOptionsButton`), `ShopSettleModeTests.cs`, `OuterLoopMatrixProbe.cs`, `OuterLoopRevealProbe.cs`, `OuterLoopUiSnapshot.cs`

## Verify

**Step:** end a run with >= 2 picks and claim a pack (and separately test a fixed-unlock reveal and a `NoPack` account). During the reveal: check dim covers the entire viewport ABOVE the shop chrome/HP plate/top-left button/deck panels/cards (they look greyed out under the Navy-alpha dim), spread cards are bright above the dim, `❚❚` is bright and clickable above the dim, top-left button reads `离开商店` and neither lights `下一卡包` nor responds to click/hover (no deny/press action on it), and the bottom confirm button sits below the spread row inside the screen with white rounded face + shadow. **Check:** before all cards flip, bottom confirm has the disabled dim face (`CardFaceDimColor`) and hover plays the deny wiggle without forwarding; after the last card flips it lights the white face (`ButtonFaceColor`), reads `下一卡包` (non-last pick with picks remaining and unlocks available) or `开始新局` (last pick, `_endState`, or fixed-unlock reveal), and clicking it alone flies cards out, fades the dim over 0.25s (confirm hides immediately during fade-out, top-left stays `离开商店` disabled until fade-out ends) and either rebuilds the next pack row or exits to a fresh first shop. Clicking `❚❚` during reveal opens pause with pause menu above everything, stops card flips and confirm presses, and resuming lets reveal finish normally; after dim ends (or settle exits), `❚❚` returns to its original sortingOrder with no leftover boost. Zero-spawn fixed-unlock fallback shows dim + lit bottom confirm `开始新局` (top-left still `离开商店` disabled). `NoPack` run-end (`G1_ZeroPacks` / `Graduated_WithPicks` with no pending fixed unlocks) shows NO dim and NO bottom confirm, with top-left `开始新局` lit, hoverable and clickable immediately, and deck/hover/wheel behavior identical to before. EditMode: `ShopSettleModeTests` (confirm placement/clamp, disabled->enabled reveal confirm + top-left suppression + `OnForward`, unified-dim fixed-unlock fallback, undimmed `NoPack` + top-left `开始新局`, `OptionsButton` sorting boost idempotency & exact restoration).

## Probe

- Trigger: settle.reveal_dim
- Window: 1.5

## Related

- Supersedes in-reveal portions of `RC-20261215-row185` (top-left-only forward), `RC-20261216-row193` (chrome/name plate/top-left staying bright and enlarged deck preview above reveal dim), and `RC-20261220-row205` (reveal dim staying behind chrome at sortingOrder 0).
- Plan: `plans/plan-settle-reveal-confirm-2026-12-27.md`.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
