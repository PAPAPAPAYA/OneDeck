# Plan: Empty Card-Slot Refresh — 2026-12-17

> Status: implemented
> Evidence: 80d859ce (empty card slot refresh)

原状态: implemented 2026-12-17.

## Ruling (user, 2026-12-17)

Refresh the shop empty card slots so they sit with the current UI: one textless rounded dark
well, same footprint as a real card face. The user picked the rounded recess direction and then
asked to remove all wording from inside the slot ("去掉文字版", no "空位" and no "+"). Code
changes were explicitly authorised.

## Final design

- One `PhysicalCardFace` renderer per slot, using the real card face's `RoundedCorner` 9-slice
	sprite: draw mode Sliced, border 64 px, rect 6.4 x 9.2 at face scale 0.5. The wrapper rest
	scale 0.8 gives a 3.2 x 4.6 face footprint (2.56 x 3.68 world units), identical to a real card;
	filling a slot does not jump the outline.
- Flat well: Navy RGB at 42% alpha, layered over the Navy Alpha section panel (composite roughly
	#3A4B4F), no outline, no inner strips, no drop shadow. Flat keeps it clearly non-interactive
	and avoids reviving the retired 09-17 notch-style inset shading.
- Textless and input-free: both TMP labels, the disabled edge and the four inset strips are
	removed from the base prefab; no collider. It remains a pure background object behind cards.
- Dedicated palette token: new ColorSO `Navy Faint` (#1A3037 @ 0.42) -> new
	`GameColorPalette.emptySlotWell` -> static `EmptySlotWellColor` -> `PaletteTint.Slot.EmptySlotWell`
	(append-only value 19). `slotRecess` / `DarkSlate` stays only for the username input field.

## Prefab wiring

- Base `Assets/Prefabs/UXPrototype/EmptyCardSpace.prefab`: transform count 2 (root +
	`PhysicalCardFace`); root scale 0.8; face local scale (0.5, 0.5, 2), Sliced SR size 6.4 x 9.2,
	`Sprites-Default`, baked colour = `EmptySlotWellColor`, palette slot `EmptySlotWell`; root
	`CardPhysObjScript.cardFace` points at that SR, `cardNamePrint` / `cardDescPrint` null.
- `Assets/Prefabs/UXPrototype/EmptyCardSpaceParent.prefab` is the production wrapper used by
	`GameScene.unity` (`ShopUXManager.emptyCardSpacePrefab`): wrapper root scale 1, its own
	`CardPhysObjScript` with null `cardFace` and null TMP refs; nested base instance keeps its
	child-root scale at 1 (runtime wrapper scales 0.8) and its transform count is 3 overall.
	Stale prefab-instance overrides and stripped TMP/component blocks were pruned so no removed
	child is referenced. `EmptyCardSpaceParent` stays a regular prefab holding a nested prefab
	instance (not a variant); its entry GameObject and prefab IDs are unchanged.
- Runtime spawn flow is unchanged: `ShopUXManager.SpawnEmptySlots` / `SpawnAdditionalEmptySpaces`
	/ `SpawnUtilitySlots`; deck and upgrades bands share the same prefab.

## Changes

- `Assets/SORefs/Colors/Navy Faint.asset` (+ `.meta`) new; `Assets/Resources/GameColorPalette.asset`
	gains `emptySlotWell`.
- `Assets/Scripts/SOScripts/GameColorPalette.cs`: field + static; `slotRecess` comment now scoped
	to the registration input field.
- `Assets/Scripts/UXPrototype/PaletteTint.cs`: enum value 19 + resolve case.
- Both empty-slot prefabs (base and production wrapper) rebuilt as above.
- New EditMode guard `Assets/Scripts/Editor/Tests/EmptyCardSlotStyleTests.cs`: base prefab,
	production wrapper, runtime footprint vs `PhysicalCardParent`, palette token scope.
- Docs: `docs/UIUX_Guidelines.md`, `docs/ColorPalette.md`,
	`docs/ColorPalette_Usage_zh-CN.md`.

## Verification

- Refresh Unity after the script edits; no compile errors, editor ready.
- New `EmptyCardSlotStyleTests` EditMode: 3/3 passed (also re-run palette wiring guards).
- Prefab render check (EditMode PreviewRenderUtility; not a Play Mode screenshot): `tools/outputs/empty-slot-proposal-2026-12-17/empty_slot_actual_preview.png` (single well) and `empty_slot_actual_pair.png` (real card beside the wrapper on a Navy Alpha composite background; the preview utility does not draw TMP text). Concept sheet approved by the user: `tools/outputs/empty-slot-proposal-2026-12-17/empty_slot_b_plain.png`.
- No Play Mode run (not requested).

## Out of scope

- No layout, spawn-count, scale API, z-order, interaction or collider changes: slots stay
	non-clickable; hover, highlight and "click to add" affordances are intentionally absent.
- No edit to `docs/RegressionChecklist.md` (style refresh, not a visual bug fix).
