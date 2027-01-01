# RC-20270101-settle-meta-tile-back-shadow-hover-lift — Settle reveal meta/unlock tile backs get pinned big shadow + hover lift

> Status: active
> Title: Settle reveal meta/unlock tile backs get pinned big shadow + hover lift
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T2
> VerifyMode: manual
> Fixed: 2027-01-01
> Legacy: none
> Tests: SettleMetaTileBackShadowTests
> LastVerified: 2027-01-01

## Scenario

During the settle reveal spread, face-down meta upgrade tiles (`SettleTile_*`) and fixed-unlock tiles (`SettleUnlock_*`) spawned by `ShopSettleMode.SpawnMetaTile` had no card-back shadow and no hover response, unlike adjacent normal card backs which render a big shadow and (now) lift on hover. Fix: `SpawnMetaTile` clones the prefab big-shadow node at runtime (`ShopSettleMode.CreateBackShadow` — sprite/color/scale read straight from the `PhysicalCardBigShadow` prefab node, offset = prefab node spacing times the actual localScale chain) and binds `ShopSettleTileHover`, which lifts the tile up-left by `ShopUXManager.hoverLift` (0.25) over `hoverLiftDuration` (0.16s, OutBack overshoot 2.2) while pinning the back shadow to the captured rest world position; un-hover eases back with OutQuad over 0.16s and reattaches the shadow. Flip start releases the hover and conceals the back shadow at the flip midpoint (`ShopSettleFlipCard.StartFlip` → `ResetImmediate`/`ConcealBackShadow`); `FlySpreadAway` resets the hover before the fly tween so no lift/shadow residue survives the spread teardown.

## Systems

`ShopSettleMode.cs`, `ShopSettleTileHover.cs`, `ShopSettleFlipCard.cs`, `MetaCardParent.prefab`, `PhysicalCardParent.prefab`

## Verify

**Step (EditMode):** Refresh Unity compile (`refresh_unity` with `compile: request`), confirm `Assembly-CSharp.dll` mtime is newer than the edited `.cs` files and Console has zero errors; run EditMode `SettleMetaTileBackShadowTests` (expect 4 passed, 0 failed).<br>**Step (Play, manual):** In the settle reveal spread over a pack containing meta upgrade / fixed-unlock tiles, hover each face-down tile, move off, then flip it; hover neighboring face-down normal cards too; finish the pack with `下一卡包` (or `开始新局`) and re-enter another spread.<br>**Check:** Face-down tiles lift up-left with the same distance/duration/easing as adjacent normal card backs; the big shadow stays pinned at the rest position while lifted and follows the card again after drop/flip; no duplicate or leftover shadows (flipped tiles show only the prefab shadow); fly-away/exit leaves no lifted cards, stray pinned shadows, or new Console errors.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-01 | session=eye-20270101-b | kind=manual | tier=T2 | result=pass | User Play eye-check: mixed settle spread lifts and shadow pinning verified
