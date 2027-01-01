# RC-20270101-compendium-selfpick-select-left-button — Compendium self-pick select button fixed to left of focused card

> Status: active
> Title: Compendium self-pick select button fixed to left of focused card
> Plan: none
> Category: visual
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-01
> Legacy: none
> Tests: CompendiumTests.SelfPickFocus_PlacesSelectButtonFixedLeftOfCard_AcrossSourceColumns

## Scenario

In compendium self-pick mode, focusing an unlocked card placed the 选择 confirm button on the side opposite the pinned tag tooltip, decided by querying `CardTagTooltip.TryGetPinnedPanelScreenCenter` inside `OnSelfPickFocusCard`. The hook runs at the end of `FocusCard` while the card's 0.2s fly-to-center tween has only just started, so the pinned tooltip panel still sat beside the clicked grid cell; the stale query flipped the button to the right where it stacked on the tooltip. Fixed behavior: the button is unconditionally placed left of the focused card — offset by `CellWidth * PreviewScale * 0.5f + SelfPickButtonGap` plus the scaled button half-width, vertically centered on the focus target, rendered in front of the card (`focusZ - 1`), and clamped inside the left screen edge on narrow aspects — with an identical offset regardless of the source column; the pinned tag tooltip keeps the right side. `CardTagTooltip` layout and placement are intentionally untouched.

## Systems

`CompendiumPage.SelfPick.cs` (`OnSelfPickFocusCard`), `CompendiumTests.cs` (`SelfPickFocus_PlacesSelectButtonFixedLeftOfCard_AcrossSourceColumns`).

## Verify

**Step:** EditMode: run `CompendiumTests`, `MetaCompendiumTests` and `CardRefTooltipBlocksTests` (all green). Play: enter the pause menu → 图鉴, open a self-pick mode (选择 1 张被动加入卡组), click an unlocked card in a left column, unfocus, then click an unlocked card in the right-most column and compare both placements; confirm the pinned tag tooltip shows on the right of the focused card.<br>**Check:** The 选择 button always appears left of the focused card with a clear gap from the card face, vertically centered and in front of it, at an identical offset from the focus center for left-column and right-column sources; the pinned tag tooltip stays on the right side and neither the button nor the tooltip overlaps the card face or each other; unfocusing hides the button.

## Probe

- Trigger: none

## Play Evidence

<!-- regression-baseline: play=pending last= -->
