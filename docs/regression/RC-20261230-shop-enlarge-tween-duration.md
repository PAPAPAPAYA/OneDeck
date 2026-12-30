# RC-20261230-shop-enlarge-tween-duration — Shop click enlarge/restore matches compendium 0.2s OutCubic timing with no post-dismiss cooldown

> Status: active
> Title: Shop click enlarge/restore matches compendium 0.2s OutCubic timing with no post-dismiss cooldown
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-30
> Legacy: none
> Tests: ShopCardViewEnlargeTests.EnlargeAndRestore_UseCompendiumDurationAndOutCubicEase, ShopCardViewEnlargeTests.ImmediateReEnlargeAfterRestore_IsNotBlockedByCooldown
> LastVerified: 2026-12-30

## Scenario

Shop card click enlarge and restore used the default `CardPhysObjScript` tween settings (0.4s OutQuad, further stretched by combat speed scaling via `GetCombatScaledDuration`), feeling sluggish next to the Compendium page's 0.2s OutCubic focus flight. In addition, dismissing an enlarged shop card armed a 0.5s `_enlargeCooldown` that blocked immediate re-enlarge and hover lift after restore. Per user ruling 2026-12-30 (option B), shop click enlarge/restore must use the exact Compendium timing/ease and have no post-dismiss cooldown.

## Systems

`ShopCardView.cs` (EnlargeCard, RestoreCard, HandleClickToRestore, TryArmHoverLift, Update), `CompendiumPage.cs` (`FocusTweenDuration` made public as the shared source of truth), `ShopCardViewEnlargeTests.cs`. `OpponentSelectPage` key-card faces also share `ShopCardView` and inherit the same timing.

## Verify

**Step:** In Shop, click a shelf card to enlarge it, click anywhere to restore, and immediately click it again right after restore (also try hovering a card right after restore). Compare against Pause -> 图鉴 card click focus/unfocus flights.<br>**Check:** Enlarge and restore flights both finish in ~0.2s with the crisp OutCubic ease matching Compendium focus; clicking again immediately after restore re-enlarges without a 0.5s dead window, and hover lift arms as soon as the card settles. Enlarged card still sorts above chrome, shadow and price pin behave as before, and no input gate leaks on reroll/phase change while enlarged.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-30 | session=user-play-20261230-shop-enlarge | kind=manual | tier=T1 | result=pass | Human Play eye-check confirmed shop enlarge/restore match Compendium 0.2s OutCubic and immediate re-enlarge works
