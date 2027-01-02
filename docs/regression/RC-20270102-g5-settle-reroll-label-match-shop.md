# RC-20270102-g5-settle-reroll-label-match-shop — G5 settle reroll label inherits RerollButton.prefab style and compact 重掷 xN copy

> Status: active
> Title: G5 settle reroll label inherits RerollButton.prefab style and compact 重掷 xN copy
> Plan: none
> Category: ui
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-02
> Legacy: none
> Tests: ShopSettleModeTests; MetaSrerollAndG5RerollTests
> LastVerified: 2027-01-02

## Scenario

The G5 settle-phase reroll button borrowed `RerollButton.prefab` but then overrode its TMP label at runtime (auto-sizing 2..5 plus a narrower rect), shrinking the font from the prefab's fixed 5 to about 4.1 — visibly smaller than the shop panel reroll button that instantiates the same prefab without touching the label. The copy also used the spaced form `重掷 x N`, diverging from the shop's compact `重掷 $2` pattern.

Fixed behavior:

- The prefab branch of `ShopSettleMode.EnsureSettleRerollButton` no longer writes any label TMP property; the instance fully inherits `RerollButton.prefab` (fixed fontSize 5, label rect 1.55x0.52, NoWrap + Overflow, Midline alignment). Only the label / PaletteTint references are cached.
- Label copy is compact: `重掷 x1` while available, `重掷 x0` after the reroll is spent (one space after 重掷, no space between `x` and the digit), matching `ShopSectionPanels.CreateRerollButton`'s `重掷 $<price>` spacing rule.
- The no-prefab fallback button aligns to the unified world-button standard (fontSize 5 / restShadow 0.075 / denyShift 0.1628) while keeping its 2.3x0.8 face.

## Systems

- ShopSettleMode.Reroll.cs
- ShopSettleModeTests.cs
- MetaSrerollAndG5RerollTests.cs
- ShopSectionPanels.cs
- RerollButton.prefab
- Tpl_WorldButton.prefab

## Verify

**Step:** finish a run into the G5 settle pick screen with the settle reroll unlocked. Compare the settle reroll button against the shop panel reroll button (same prefab): label font size, label rect and alignment must look identical, copy reads `重掷 x1` with no space before the digit. Use the reroll, reveal the new row, and re-check the button.

**Check:** settle reroll label is the same visual size as the shop reroll label (fontSize 5, not shrunk); copy shows `重掷 x1` before use and `重掷 x0` after; the spent button is disabled and stays non-interactive; hover never swaps the label text. EditMode guard: `ShopSettleModeTests.SettleRerollButton_PrefabLabel_InheritsShopPrefabStyle` asserts the inherited prefab style on the runtime instance.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-02 | session=eye-20270102-user | kind=manual | tier=T1 | result=pass | User Play eye-check: settle reroll button matches the shop reroll size/style with compact 重掷 x1/x0 copy and disables after use
