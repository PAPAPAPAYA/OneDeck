# RC-20270102-shop-slot-frame-hover-visibility — Occupied shop slot frames hide the recessed-well chrome so hover lifts do not reveal a pinned dark slot

> Status: active
> Title: Occupied shop slot frames hide the recessed-well chrome so hover lifts do not reveal a pinned dark slot
> Plan: plan-shop-empty-slot-compendium-style-2027-01-01.md
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: auto
> Fixed: 2027-01-02
> Legacy: none
> Tests: ShopSlotFrameVisibilityTests (9), ShopShelfSlotFramesTests, UpgradePanelSlotFramesTests, EmptyCardSlotStyleTests
> LastVerified: 2027-01-02

## Scenario

Since the 2027-01-01 compendium-style empty-slot restyle, every shelf / deck / upgrade card slot carries a persistent `EmptyCardSpaceParent` frame (`LockedWell` + `LockedShadow`) behind its card. When a card lifts off its slot (shop hover lift, card enlarge, purchase flight, settle deck-utility hover), the dark recess underneath stayed rendered and read to the player as a pinned shadow behind the lifted card. Fix (plan A, 2027-01-02): the slot frame belongs to genuinely empty slots only. While a slot is occupied (shelf: a card with `shopItemIndex >= 0` and `shopSlotIndex == slot`; deck/utility: the slot index assigned by `StackSlotAssigner.Assign` inside `RelayoutPlayerDeckCards`), the frame's `LockedWell` and `LockedShadow` `SpriteRenderer.enabled` are false; the frame root, `CardPhysObjScript`, `TargetPosition` and the slot list entries stay untouched so `ShopSectionPanels.RefreshLayout` panel sizing and the `deckSize - SpawnedEmptySlots.Count` counters are unchanged. Vacating a slot (buy / sell / remove) re-enables its chrome; reroll rebuilds and growth spawns (`SpawnAdditionalEmptySpaces` / `SpawnAdditionalUtilitySlots`) apply the current occupancy. Self-pick pending slot 0 is an empty slot and stays visible. Regression risk: hiding the frame root / destroying the frame / filtering targets, or leaving occupied chrome enabled again so hover lifts show the dark recess.

## Systems

- Assets/Scripts/UXPrototype/ShopUXManager.cs
- Assets/Scripts/UXPrototype/ShopUXManager.SlotFrameVisibility.cs
- Assets/Scripts/UXPrototype/ShopUXManager.ShelfSlots.cs
- Assets/Scripts/Editor/Tests/ShopSlotFrameVisibilityTests.cs

## Verify

**Step (EditMode):** Refresh Unity compile (`refresh_unity` with `compile: request`), confirm `Assembly-CSharp.dll` mtime is newer than the edited `.cs` files, Console has zero errors; run EditMode `ShopSlotFrameVisibilityTests` + `ShopShelfSlotFramesTests` + `UpgradePanelSlotFramesTests` + `EmptyCardSlotStyleTests` and the wider Shop/Slot suite.<br>**Check:** shelf entry hides chrome on every occupied slot while the frame root stays active with the same `TargetPosition` / scale / count and unchanged Shop panel bounds; hover lift simulation leaves the recess disabled; buying reveals only the vacated slot frame; reroll rebuilds disabled chrome; deck/utility entry hides occupied chrome and keeps empty frames enabled; buy/sell re-slot and reveal vacated frames; growth spawns new frames in the right state; self-pick pending slot 0 stays visible with cards starting at slot 1.<br>**Step (Play, manual eye-check):** Enter the shop; hover each shelf card and the deck/upgrade cards so they lift; buy a card to expose an empty slot; trigger a reroll; hover settle reveal deck/utility cards; check a self-pick run with a pending slot 0.<br>**Check:** no dark recessed well or shadow stays visible under a lifted/hovered/flown card in the shelf, deck or upgrade panel; stationary cards look unchanged; vacated slots and genuinely empty slots show the recessed-well style; panel sizes and slot counts do not shift.

## Probe

- Trigger: shop.hover_card
- Window: 1.0
- Assert: frame_count_advances
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-02 | session=user-play-20270102 | kind=manual | tier=T1 | result=pass | User Play eye-check passed 2027-01-02: shelf/deck/upgrade hover lifts expose no recessed slot; buy reveals empty slot frame; self-pick pending slot visible
