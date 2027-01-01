# Color Palette and ColorSO

Status: active - audited 2026-12-15; dead slots and log-only colours pruned 2026-12-15; empty-slot well token added 2026-12-17; physical card shadow split to Midnight Alpha 2026-12-18.

Chinese usage map (per-colour consumers + merge candidates, 2026-12-15): [ColorPalette_Usage_zh-CN.md](ColorPalette_Usage_zh-CN.md).

The palette has two layers. A **ColorSO asset** holds one colour and is named after that colour.
A **GameColorPalette field** is a usage slot that points at the ColorSO. Consumers read the field
(or its static), never an asset path and never a hex literal.

## Rules

- One RGBA value = one ColorSO asset. Slots that need the same colour point at the same asset.
- ColorSO file / m_Name is an English colour word (same-hue numbered variants like `Red 1`,
  `Red 2` are fine). Usage words are not allowed in asset names: `ButtonFace`, `CardFaceDim`,
  `LogFriendly`, `ResultChartLine01` were retired in the 2026-12-15 audit.
- GameColorPalette field names are the semantic layer and may be usage-based
  (`ownerCardColor`, `cardFaceDim`, `buttonFace` ...). Several fields sharing one ColorSO is
  intended: change the asset once and every slot follows.
- Alpha is part of the value. Same RGB with another alpha is another colour
  (`Navy` / `Navy Alpha`).
- Every asset under Assets/SORefs/Colors/ must be wired by a palette field or the
  resultChartLines array. Dead assets are deleted, not kept.
- EditMode guards: GameColorPaletteWiringTests.cs -> ColorAssets_OneAssetPerDistinctValue,
  EveryColorAsset_IsWiredByThePalette, MergedSlots_ShareCanonicalAssets.

## Inventory 2026-12-18

| ColorSO asset | RGBA hex | Palette fields |
|---|---|---|
| `GreyWhite` | #D1CDC8 | `ownerCardColor`, `tooltipText`, `resultPanelText`, `chipText`, `buttonFace`, `hpPlateFacePlayer`, `hpPlateNamePlayer`, `resultChartFace` |
| `GreyWhite 2` | #BFBCB5 | `hpBarPlayer`, `hpNormalEnemy`, `cardFaceDim`, `hpPlateInkEnemy`, `hpPlateNameEnemy` |
| `Cream` | #D9D5CA | `opponentTextColor` |
| `Navy` | #1A3037 | `ownerTextColor`, `startCardTextColor`, `hpNormalPlayer`, `floaterPlayer`, `floaterEnemy`, `floaterShadow`, `resultPanelBg`, `resultChartInk` |
| `Navy Alpha` | #1A3037 @ 0.698 | `tooltipBg`, `shopPanelBg`, `chipBg`, `hpPlateShadow`, `settleDim` |
| `Navy Faint` | #1A3037 @ 0.42 | `emptySlotWell` (retired 2027-01-01, no runtime consumer) |
| `Midnight Alpha` | #0A0E19 @ 0.502 | `cardShadow` |
| `Midnight` | #121824 | `metaCardArt` |
| `Red 1` | #A81D27 | `opponentCardColor`, `hpPlateFaceEnemy` |
| `Red 2` | #801424 | `hpBarEnemy`, `hpLow` |
| `Red` | #FF0000 | `damage` |
| `AmberOrange` | #FF991A | `powerTint` |
| `Gold` | #E49C00 | `startCardColor` |
| `Ochre` | #B5893A | `resultChartLines[4]` |
| `LimeGreen` | #66CC33 | `infectedTint` |
| `SeaGreen` | #2F8A5F | `resultChartLines[2]` |
| `SteelBlue` | #3F6FB5 | `resultChartLines[1]` |
| `Cerulean` | #3A96B5 | `resultChartLines[11]` |
| `Teal` | #2F9C95 | `resultChartLines[5]` |
| `SlateGrey` | #5A6669 | `cardTextSoft`, `resultChartMuted` |
| `DarkSlate` | #24353C | `slotRecess` (username input-field recess + shop/compendium empty-slot wells) |
| `CoolGrey` | #8A8A90 | `hpZeroGray` |
| `Grey` | #808080 | `shield` |
| `SageGrey` | #8B948C | `resultChartDrawNeutral` |
| `Amethyst` | #8A5AA0 | `resultChartLines[3]` |
| `Orchid` | #C26599 | `resultChartLines[6]` |
| `Olive` | #5B6E2F | `resultChartLines[7]` |
| `Rust` | #C05A2E | `resultChartLines[8]` |
| `Indigo` | #4F4A9E | `resultChartLines[9]` |
| `Taupe` | #8B6E4E | `resultChartLines[10]` |
| `BrickRed` | #B8434F | `resultChartLines[0]` |

`resultChartLines` order (index 0-11): BrickRed, SteelBlue, SeaGreen, Amethyst, Ochre, Teal, Orchid, Olive, Rust, Indigo, Taupe, Cerulean.

The 31 assets above are the complete set after the 2026-12-15 dead-slot and log-only cleanup, the 2026-12-17 empty-slot refresh (`Navy Faint` / `emptySlotWell`), the 2026-12-18 card-shadow split (`Midnight Alpha` / `cardShadow`) and the 2026-12-19 meta card art window (`Midnight` / `metaCardArt`). The 2027-01-01 change below moved shop empty wells to `slotRecess` and retired `Navy Faint` from runtime use without removing any asset.

## 2027-01-01 shop empty-slot compendium style

- Shop empty slots (`EmptyCardSpace.prefab`, nested in `EmptyCardSpaceParent.prefab`) now visually match the compendium's locked slots: a `cardShadow`-derived drop shadow under an opaque `slotRecess` (`DarkSlate`) well body with the 0.04 left/top inset rim. The shop bakes the heavier `GetShopShadowColor()` (@ alpha 0.9) because its panels are translucent Navy Alpha over the light topo sheet — at 0.62 the shadow composites lighter than the well and the rim stops reading as recessed. The compendium sits on dark navy and keeps `GetShadowColor()` (@ 0.62). Both pieces come from the shared `RecessedSlotWellStyle` also used by `CompendiumCardView`, so the two surfaces cannot drift apart.
- `Navy Faint` / `emptySlotWell` lost their last runtime consumer (the well tint moved to `PaletteTint.Slot.SlotRecess`). The ColorSO, the palette field and append-only enum value 19 are all kept; only the docs note the retirement.
- Guards: `EmptyCardSlotStyleTests` (prefab geometry/colours, wrapper wiring, retired-token presence) and `CompendiumTests` (compendium parity). Plan: `plans/plan-shop-empty-slot-compendium-style-2027-01-01.md`.

## 2026-12-19 meta upgrade card art window (historical; face moved to prefab 2026-12-22)

- Added `Midnight` (#121824) -> `metaCardArt`, the opaque recessed art window that the old runtime-built `MetaCardFace` faces used. Since 2026-12-22 the faces are `MetaCardParent.prefab` variants of `PhysicalCardParent` and `MetaCardFaceView` only binds copy plus art; #121824 is baked into the 14 `Assets/Resources/Sprites/MetaCardArt/*.png` composites. No runtime code reads `MetaCardArtColor` now; the palette slot and the `Midnight` ColorSO stay palette-wired as the source token for that art background.
- It matches the in-combat card art well (`--card-art` = #121824) but is deliberately not merged with `Midnight Alpha` (different RGB and alpha) or `DarkSlate` (`slotRecess`, #24353C).
- Guards: `MetaCardFaceTests` (prefab variant, art loading, ownership colour binding) and `GameColorPaletteWiringTests`.

## 2026-12-18 physical card shadow

- `Navy Alpha` was doing two unrelated jobs: translucent navy panel/wash fills and the hard shadow under paper and buttons. `cardShadow` now points at `Midnight Alpha` (#0A0E19 @ 0.50), a darker translucent ink that reads on both navy and paper. `Navy Alpha` keeps the overlays (`tooltipBg`, `shopPanelBg`, `chipBg`, `hpPlateShadow`, `settleDim`).
- `PaletteTint.Slot.CardShadow` resolves the new token. `PhysicalCardParent.prefab` and `StartCardParent.prefab` carry `PaletteTint` on their active `PhysicalCardBigShadow` / `PhysicalCardShadow` renderers. `PhysicalCard.prefab` (and nested `MinionPhysicalCardParent.prefab`) sets `PaletteTint.tintMaterialColor = true`: `Mat_CardShadow` receives the ink through a `MaterialPropertyBlock` (`_BaseColor` + `_Color`) while `SpriteRenderer.color` stays white. World-space shop buttons, compendium buttons, result/chart shadows and other `CardShadowColor` readers all follow `cardShadow`; inactive legacy shadows are untouched.
- Rationale: the old `cardShadow` was opaque navy on a navy page, so button shadows vanished there. One token now keeps card paper, shop buttons, compendium buttons and chart chrome on the same hard-shadow colour.
- Guards: `CardShadowPaletteTests` (token identity, active card shadow renderers, material-property-block minion path, shop world-button wiring) and `GameColorPaletteWiringTests`.

## 2026-12-17 empty-slot refresh

- Added `Navy Faint` (#1A3037 @ 0.42) -> `emptySlotWell`. `EmptyCardSpace.prefab` and the nested instance in `EmptyCardSpaceParent.prefab` then used it on `PhysicalCardFace` via `PaletteTint.Slot.EmptySlotWell` (value 19, append-only). It is deliberately not merged with `Navy Alpha` (same RGB, lower alpha) or `DarkSlate` (different RGB, opaque). Superseded 2027-01-01: the prefabs no longer reference this slot (see above); the asset, field and enum value stay.
- `slotRecess` (`DarkSlate`) then only coloured the username registration input-field recess; the 2026-12-17 refresh had removed it (and the old inset strips) from shop empty slots. Shop empty slots rejoined `slotRecess` on 2027-01-01 (see above).

## 2026-12-15 audit

Exact duplicate assets removed (one RGBA value, one ColorSO):

| Old duplicate | Kept canonical | Palette slots rewired |
|---|---|---|
| ButtonFace, ChipText, TooltipText, ResultPanelText | `GreyWhite` | (slots already pointed at GreyWhite) |
| CardFaceDim | `GreyWhite 2` (same RGBA) | `cardFaceDim` |
| ResultChartFace (ECECE8, demo --face) | `GreyWhite` (canonical light face) | `resultChartFace` |

Near-identical colours collapsed by user ruling:

| Slot | Was | Now |
|---|---|---|
| `hpLow` | opponent-era leftover #851523 | `Red 2` #801424 |
| `resultChartInk` | ResultChartInk #1C1E1C (demo --ink) | `Navy` #1A3037 |
| `resultChartMuted` | ResultChartMuted #5A5E58 (demo --ink-soft) | `SlateGrey` #5A6669 |

Deleted 22 dead ColorSO assets (no palette reference): ButtonFace, CardFaceDim, ChipBg, ChipText,
FloaterEnemy, FloaterPlayer, FloaterShadow, OpponentCardColor, OpponentCardColor 2,
OpponentCardEdgeColor, OwnerCardEdgeColor, Red (old #851523), ResultPanelBg, ResultPanelText,
ShopPanelBg, StartCardTextColor, TooltipBg, TooltipText, UIShadow, ResultChartFace,
ResultChartInk, ResultChartMuted.

Dead-slot cleanup (2026-12-15, same day): deleted the four palette fields with no runtime consumer -
`hpBarShadow` (`BlackAlpha`), `cardArtBg` (`Black`), `hpPlateInkPlayer` (`Navy`) and
`iconNameLabel` (`Navy`) - plus their wiring-test asserts. `Black` and `BlackAlpha` were then
unreferenced and deleted (34 -> 32 assets). `PaletteTint.Slot.IconNameLabel` (serialized value 8)
is retired: the enum now pins explicit numeric values for every remaining slot so no serialized
slot can shift (the orphan `Tpl_Avatar.prefab` was its only user). `GameColorPalette.asset` lost
the four mapping lines; no runtime code read any of them.

Log-only cleanup (2026-12-15, same day, B class): `CombatLog` and its 42 `AppendLog` call sites were
deleted, together with `CostResultPresenter` and the inactive `CombatInfoDisplayer` text pipeline.
The four palette fields with no remaining consumer were removed: `friendly` (`SkyBlue`),
`enemy` (`Orange`), `heal` (`LightGreen`) and `highlight` (`Yellow`). Their assets were then
unreferenced and deleted (32 -> 28 assets). `damage` (`Red`) and `shield` (`Grey`) remain: both still
have visible consumers in `UsernameRegistrationPanel` / `CombatPerCardStatsTracker`.

Renamed to colour descriptions (GUID unchanged): LogFriendly -> SkyBlue, LogEnemy -> Orange,
LogDamage -> Red, LogHeal -> LightGreen, LogShield -> Grey, LogHighlight -> Yellow,
OpponentTextColor -> Cream, StartCardColor -> Gold, InfectedTint -> LimeGreen,
PowerTint -> AmberOrange, Shadow -> BlackAlpha, HPZeroGray -> CoolGrey, CardTextSoft -> SlateGrey,
SlotRecess -> DarkSlate, ResultChartDrawNeutral -> SageGrey, ResultChartLine01-12 -> BrickRed,
SteelBlue, SeaGreen, Amethyst, Ochre, Teal, Orchid, Olive, Rust, Indigo, Taupe, Cerulean.

## Runtime Consumers & Rich Text (consolidated from AGENTS.md 2026-12-28)

- Remaining rich-text consumers use `GameColorPalette` fields (`damage` = Red, `shield` = Grey); never hardcode hex (`CombatLog` and log-only palette fields `friendly`/`enemy`/`heal`/`highlight` were removed 2026-12-15).
- `CardPhysObjScript` reads palette statics at runtime (serialized ColorSO fields removed 2026-08-17).
- HUD components read `GameColorPalette.<Name>Color` statics (fields grouped under the palette's "HP Bar / Numeric" and "Damage Floater" groups); Edit Mode previews live-update.
