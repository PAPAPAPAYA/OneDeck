# RC-20270101-shop-empty-slot-compendium-style — Shop empty slots match compendium recessed-well style

> Status: active
> Title: Shop empty slots match compendium recessed-well style
> Plan: plan-shop-empty-slot-compendium-style-2027-01-01.md
> Category: visual
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: auto
> Fixed: 2027-01-01
> Legacy: none

## Scenario

Shop empty card slots (shelf / deck / upgrade panels) must render the compendium locked-slot look: a `cardShadow`-derived drop shadow under an opaque `slotRecess` (`DarkSlate`) well with a 0.04 left/top inset rim and flush right/bottom edges, at the real card footprint, with no stars, no TMP text and no colliders. Regression risk: the prefabs drifting back to the retired flat `Navy Faint` well, or losing the wrapper `CardPhysObjScript` wiring (`cardFace`/`cardNamePrint`/`cardDescPrint` null) that keeps `BuildFlipRoot`/`ApplyColor` from touching the empty slot (RC-20260724-row57 NRE class).

## Systems

- Assets/Scripts/UXPrototype/RecessedSlotWellStyle.cs
- Assets/Scripts/UXPrototype/CompendiumCardView.cs
- Assets/Prefabs/UXPrototype/EmptyCardSpace.prefab
- Assets/Prefabs/UXPrototype/EmptyCardSpaceParent.prefab
- Assets/Scripts/Editor/Tests/EmptyCardSlotStyleTests.cs
- docs/UIUX_Guidelines.md (3.5), docs/ColorPalette.md, docs/ColorPalette_Usage_zh-CN.md

## Verify

**Step:** Enter the shop; inspect the empty slots in the shelf, deck and upgrade panels; buy one shelf card to expose another empty slot; compare with a locked compendium slot.<br>**Check:** every empty slot shows the recessed well with a visible left/top dark rim and drop shadow matching the locked compendium slots; no text or stars inside; click/hover leaves the slot inert; shop -> combat -> shop flow unaffected.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: frame_count_advances
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
