# RC-20261231-settle-meta-tile-back-corner-radius — Settle reveal meta/unlock tile backs share normal card corner radius

> Status: active
> Title: Settle reveal meta/unlock tile backs share normal card corner radius
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T2
> VerifyMode: manual
> Fixed: 2026-12-31
> Legacy: none
> Tests: ShopSettleModeTests
> LastVerified: 2027-01-01

## Scenario

During settle reveal spread (and fixed-unlock reveal), meta upgrade tiles (`SettleTile_*`) and fixed-unlock tiles (`SettleUnlock_*`) spawned by `ShopSettleMode.SpawnMetaTile` had card-back corner radii 2.5x larger than adjacent normal card backs (`CardPhysObjScript.BuildFlipRoot` `CardBack`) while outer frame size matched. Cause: `Back` sliced size was set to the world-space face bounds (`MeasureFaceWorldSize`) with `Back.localScale = 1` under the wrapper root instead of the face sprite-local size (`6.4 x 9.2`) scaled by the root-to-face factor (`0.8 * 0.5 = 0.4`). Fixed by sizing the sliced back in face-local units and scaling `Back` by `MeasureFaceWorldSize() / MeasureFaceLocalSize()`; collider size, outer world size, sorting and flip behavior stay unchanged.

## Systems

`ShopSettleMode.cs`, `MetaCardFaceView.cs`, `ShopSettleFlipCard.cs`, `MetaCardParent.prefab`, `PhysicalCardParent.prefab`

## Verify

**Step (EditMode):** Refresh Unity compile (`refresh_unity` with `compile: request`), confirm `Assembly-CSharp.dll` mtime is newer than both edited `.cs` files and Console has zero errors; run EditMode `ShopSettleModeTests` (expect > 0 tests, 0 failed).<br>**Step (Play, manual):** In the out-of-run shop, buy packs containing both normal cards and meta upgrade cards (also cover due fixed-unlock tiles in the reveal spread), claim a pack to reach the reveal spread, inspect all face-down backs, click to flip upgrade/unlock tiles and normal cards, press `下一卡包` (or `开始新局` on the last pack) until back in the shop.<br>**Check:** Every face-down back shows the same corner curvature and outer frame size as adjacent normal card backs (no oversized rounded corners on `SettleTile_*` or `SettleUnlock_*`); flipped faces, flip animation, click hit area and sorting match normal cards; advancing to the next pack or starting a new run leaves no residual tiles/dim or new Console errors.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-01 | session=eye-20270101-a | kind=manual | tier=T2 | result=pass | User eye-check in Play Mode: settle reveal meta upgrade / fixed-unlock tile backs show the same corner curvature and frame size as adjacent normal card backs
