# RC-20261231-settle-spread-fit-scale — Settle reveal spread shrinks card scale and keeps fixed gap when the row exceeds viewport fit width

> Status: active
> Title: Settle reveal spread shrinks card scale and keeps fixed gap when the row exceeds viewport fit width
> Plan: none
> Category: visual
> EditMode: pass
> Tests: ShopSettleModeTests.SpreadFitFor_KeepsBaseScaleAndPreferredGap_WhenRowFits, ShopSettleModeTests.SpreadFitFor_ShrinksScaleAndPitchTogether_WhenFiveOrMoreItems, ShopSettleModeTests.SpreadFitFor_NarrowAndExtremeViewports_NeverOverlapOrProduceNegativeScale, ShopSettleModeTests.PositionRevealConfirmButton_UsesFittedRevealSpreadScale
> Play: pending
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-31
> Legacy: none

## Scenario

In the shop settle reveal (`RevealClaimed` pack spread + fixed unlock tiles + self-pick gift cards, and `ShowFixedUnlockReveal` no-pack fixed-unlock + gift spread), rows with five or more mixed items previously kept `spreadScale = physCardEnlargeSize` (1.5) while `SpreadPitchFor` compressed only the slot pitch below card width (4.95), causing cards and tiles to overlap and touch both screen edges. `SpreadFitFor` now fits `fittedScale` and `fittedPitch` together against the current camera viewport width minus `2 * layout.spreadSideMargin` (default 0.5): rows that fit keep the base enlarge scale and `CardFaceWidthFactor * baseScale + spreadGap` pitch, and wider rows shrink card scale and pitch together so `pitch = CardFaceWidthFactor * fittedScale + spreadGap` (never below card width) with left/right side margins. The bottom reveal confirm button positions from the fitted `_revealSpreadScale`.

## Systems

- `Assets/Scripts/UXPrototype/ShopSettleMode.cs` (`Layout.spreadSideMargin`, `SpreadFitFor`, `RevealClaimed`, `_revealSpreadScale`)
- `Assets/Scripts/UXPrototype/ShopSettleMode.UnlockReveal.cs` (`ShowFixedUnlockReveal`)
- `Assets/Scripts/UXPrototype/ShopSettleMode.RevealChrome.cs` (`_revealSpreadScale`, `PositionRevealConfirmButton`)
- `Assets/Scripts/Editor/Tests/ShopSettleModeTests.cs` (`SpreadFitFor_*`, `PositionRevealConfirmButton_UsesFittedRevealSpreadScale`)

## Verify

**Step:** Enter Outer Loop Playground preset producing a wide settle reveal (mixed pack picks + fixed unlock tiles + self-pick gifts totaling 5 and 8 items, plus a 3-item and 4-item 16:9 reveal and a no-pack fixed-unlock reveal), claim packs / advance to reveal.<br>**Check:** 1-3 items at 16:9 keep `physCardEnlargeSize` and preferred 5.21 world pitch; 4-8 item rows never overlap (`pitch >= cardWidth`), never extend past left/right screen margins, stay centered around the camera, and leave the bottom confirm button inside the viewport and below the cards. No pack/flip-count/claim-gate regression.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
