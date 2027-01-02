# RC-20270101-settle-meta-tiles-fly-to-options — 结算局外卡飞向暂停按钮

> Status: active
> Title: 结算局外卡飞向暂停按钮
> Plan: none
> Category: visual
> EditMode: pass
> Tests: SettleTileFlyAwayTests.FlySpreadAway_TilesTweenToFlyTargetAndZeroScale_In03s, SettleTileFlyAwayTests.FlySpreadAway_NoTiles_DoesNotThrow
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-01
> Legacy: none
> LastVerified: 2027-01-02

## Scenario

结算页揭示的局外卡（固定解锁 SettleUnlock_*、升级包 SettleTile_*、自选礼物）原先只做
原地 `DOScale(0)` 缩小，不像普通卡那样飞向暂停按钮；本条固化它们与普通卡一致的飞离行为。

## Systems

- `Assets/Scripts/UXPrototype/ShopSettleMode.cs` `FlySpreadAway()`
- `Assets/Scripts/UXPrototype/ShopSettleMode.UnlockReveal.cs` `SpawnMetaTile()`

## Verify

**Step:** 打完一局进入结算，揭示任意局外卡后点击确认。<br>**Check:** 所有局外卡与普通卡一起以 0.3s InCubic 位移+缩放飞向 ❚❚（暂停/选项）按钮位置并消失，无原地缩小残留。

## Probe

- Trigger: settle.enter
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-02 | session=user-play-20270102 | kind=manual | tier=T1 | result=pass | User Play eye-check passed 2027-01-02: settle out-of-run cards (SettleUnlock fixed unlocks, SettleTile upgrade packs, self-pick gift) fly to the pause/options button together with normal cards on confirm, no in-place shrink residue
