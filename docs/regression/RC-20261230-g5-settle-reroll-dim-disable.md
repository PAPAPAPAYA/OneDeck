# RC-20261230-g5-settle-reroll-dim-disable — G5 settle row-reroll button is disabled under the reveal dim and re-enables on return to the pick screen

> Status: active
> Title: G5 settle row-reroll button is disabled under the reveal dim and re-enables on return to the pick screen
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T2
> VerifyMode: auto
> Fixed: 2026-12-30
> Legacy: none
> Tests: ShopSettleModeTests.EndDimChrome_RestoresG5SettleRerollButton_AfterRevealDimDisabledIt, MetaSrerollAndG5RerollTests, OuterLoopSrerollPlaygroundTests (EditMode 13 classes, 200/200 passed)
> LastVerified: 2026-12-31

## Scenario

After obtaining the G5 fixed unlock `fixed_g5_settle_reroll` (反悔), the settlement header shows a `重掷 x 1` world button left of the `01/03` counter. Clicking a pack opens the reveal dim and reveals cards. Before the `VISUAL-FIX(2026-12-30)` refresh in `ShopSettleMode.ShowRevealDim`, `_revealDimVisible` flipped to true without re-calling `RefreshSettleRerollButton`, so the button kept its enabled face tint while the dim covered the chrome. The same refresh still left the button disabled after returning to the pick screen when `RenderPick` ran while the fade-out was still in flight; `EndDimChrome` now calls `RefreshSettleRerollButton` once `_revealDimVisible` has become false.

## Systems

`ShopSettleMode.cs` (`ShowRevealDim`, `ApplyPackHeader`, `Exit`), `ShopSettleMode.RevealChrome.cs` (`EndDimChrome`), `ShopSettleMode.Reroll.cs` (`RefreshSettleRerollButton`, `OnSettleReroll`), `PhysButton.cs` (`SetDisabled` / `IsDisabled`)

## Verify

**Step:** Seed `G5_SettleRerollReady` in Play (Tools/Play/Outer Loop Playground or `OuterLoopSrerollProbe` OLG5-3b..3d). Click a pack to open the reveal dim and spread cards. Press `重掷` under the dim, then flip and confirm back to the pick screen.<br>**Check:** Under the dim `revealDimVisible == true`, the `重掷` button is active and `IsDisabled == true`; clicking it leaves `RowRevision` and `OpenId` unchanged. After flip + confirm returns to the pick screen (`currentPick` advances, `revealDimVisible == false`), the fade-out completes and `EndDimChrome` calls `RefreshSettleRerollButton`, so the button is active, enabled (`!IsDisabled`), and labelled `重掷 x 1`; `OuterLoopSrerollProbe` reports `OLG5-1d`, `OLG5-3b`..`OLG5-3d`, and `OLG5-4c`..`OLG5-4e` PASS.

## Probe

- Trigger: settle.reveal_dim
- Window: 2.0
- Pre: `G5_SettleRerollReady` preset active with `settleRerollButtonPresent == true` and `settleRerollButtonDisabled == false`
- Stim: Click a pack PhysButton to open reveal dim; click reroll button while dim is up
- Obs: `revealDimVisible`, reroll button `settleRerollButtonDisabled`, `offerRowOpenId`, `rowRevision`, `currentPick`
- Sig: Button `settleRerollButtonDisabled == true` during dim and `rowRevision` unchanged on click under dim
- Neg: Clicking reroll under dim does not call `TryRerollCurrentRow` (`RowRevision` stays 0); pre-dim state has `revealDimVisible == false`
- Cost: OLG5-3b..3d subcases only; all progress/session writes stay inside `OuterLoopPlayFixtures` temp sandbox
- Assert: frame_count_advances
- Assert: settle_dim_consistent

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-31 | session=outerloop-sreroll-20261231-085118 | kind=auto | tier=T2 | result=pass | OLSR/OLG5 Play probe pass=29 fail=0 skip=0 (tier=T3(seed)+T2(driver/snapshot))
