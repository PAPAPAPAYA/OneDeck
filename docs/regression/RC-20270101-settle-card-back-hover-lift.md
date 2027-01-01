# RC-20270101-settle-card-back-hover-lift — Settle reveal normal card backs hover-lift with pinned big shadow, Rule 1 preserved

> Status: active
> Title: Settle reveal normal card backs hover-lift with pinned big shadow, Rule 1 preserved
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T2
> VerifyMode: manual
> Fixed: 2027-01-01
> Legacy: none
> Tests: SettleCardBackHoverTests
> LastVerified: 2027-01-01

## Scenario

In the settle reveal spread, face-down normal cards (`SettleCard_*`, driven by `CardPhysObjScript`) had no hover response, while the meta tiles next to them lifted on hover. `CardPhysObjScript.OnMouseEnter` must keep Rule 1 (face-down cards never open tooltip/popup hover), so the lift lives in a new `ShopSettleCardHover` component bound in `ShopSettleMode.SpawnCard`: on mouse enter it lifts the card up-left by `ShopUXManager.hoverLift` (0.25) over `hoverLiftDuration` (0.16s, OutBack overshoot 2.2) while pinning the existing `bigShadowRenderer` to the captured rest world position; on mouse exit it eases home with OutQuad over 0.16s and reattaches the shadow. Arm gates skip spawn scale tween, entry flight, blocked input (`ShopInputGate`/`FlightInProgress`), and flip-in-progress; per-frame guards drop the hover if any gate closes or the cursor leaves the rest bounds (the card is never dragged to the cursor, and a foreign position tween steals the pin). `ShopSettleFlipCard.StartFlip` and `ShopSettleMode.FlySpreadAway` call `ResetImmediate` first so flip squash and teardown never fight the lift. Settled face-up cards follow the same lift rule; `CardPhysObjScript` gains only an `IsScaleTweenPlaying` accessor (bug-fix sized), and combat/shop/compendium hover paths are untouched.

## Systems

`CardPhysObjScript.cs`, `ShopSettleCardHover.cs`, `ShopSettleMode.cs`, `ShopSettleFlipCard.cs`, `PhysicalCardParent.prefab`

## Verify

**Step (EditMode):** Refresh Unity compile (`refresh_unity` with `compile: request`), confirm `Assembly-CSharp.dll` mtime is newer than the edited `.cs` files and Console has zero errors; run EditMode `SettleCardBackHoverTests` + `SettleMetaTileBackShadowTests` + `SettleTileFlyAwayTests` (expect 12 passed, 0 failed).<br>**Step (Play, manual):** In the settle reveal spread over a mixed pack (normal cards + meta upgrade tiles + fixed-unlock tiles), hover each face-down normal card, move off, flip it and hover the face-up card, then trigger the pack fly-away and enter the next spread; also hover a card during its spawn flight and while the pause menu is open.<br>**Check:** Every face-down normal card lifts up-left with tile-matching distance/duration/easing; the big shadow stays pinned at rest while lifted and follows the card after drop/flip; face-up cards lift the same way without breaking tooltip/popup; spawn flight, flip squash, pause, and fly-away never leave lifted cards, misplaced shadows, tween residue, or new Console errors; combat, shop shelf, and compendium hover behave exactly as before.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-01 | session=eye-20270101-b | kind=manual | tier=T2 | result=pass | User Play eye-check: mixed settle spread lifts and shadow pinning verified
