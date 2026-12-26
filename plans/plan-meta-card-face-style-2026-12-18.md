# Plan: Meta Upgrade Card Face Style and Icons — 2026-12-18

> Status: archived
> Archived: 2026-12-26 — Superseded by plan-meta-card-physical-face-2026-12-22.md (implemented in 3c7c84b7).

- 原状态: **superseded 2026-12-22** by [plan-meta-card-physical-face-2026-12-22.md](plan-meta-card-physical-face-2026-12-22.md): the runtime builder described below was replaced by the MetaCardParent prefab variant. This file is kept as the historical design study (implemented and EditMode-verified 2026-12-19; no Play Mode test was run).
- Visual study: [MetaCardFaceProposal.html](../docs/demo/MetaCardFaceProposal.html) · [full-page PNG](../docs/demo/MetaCardFaceProposal.png) · [stage crop](../docs/demo/MetaCardFaceProposal-board.png) · [icon options considered](../docs/demo/MetaCardFaceProposal-icon-options.png) · [historical Unity-rendered proof](../docs/demo/MetaCardFaceUnityRender.png) · [current prefab-variant proof](../docs/demo/MetaCardFaceVariantUnityRender.png).
- Scope: the 升级 cards revealed during the shop settle flow (`ShopSettleMode`), not the card-pack offer tiles (`BuildPacks`).

## 1. Goal

Make a meta upgrade read as the same physical card family as an in-game card: art window → small right-aligned eyebrow → effect copy → divider → name. The attack slot is removed, not hidden or left empty. All six upgrade types should use one cohesive, bold silhouette family from one collection. Five icons share one author; `dir` uses Faithtoken's `card-pick` because it reads as cards being selectively picked and still sits comfortably beside the Lorc set.

## 2. Recommended icon set

Five primary icons are by **Lorc** and the `dir` icon is by **Faithtoken**, all on [game-icons.net](https://game-icons.net/). They share flat single-colour silhouettes and readable shapes at card size. `card-pick` has slightly finer line weight than the Lorc five, but remains legible at 106 px in the card art window. The effect copy below is what the current config and `MetaEffect` produce; it is illustrative and stays data-driven in code.

| Meta id | Card name | Current effect copy | Icon (author) | Source |
|---|---|---|---|---|
| `xp` | 经验增益 | 胜场经验 +50% | `trophy` (Lorc) | [trophy.html](https://game-icons.net/1x1/lorc/trophy.html) |
| `dir` | 定向强化 | 定向包概率 +12.5% | `card-pick` (Faithtoken) | [card-pick.html](https://game-icons.net/1x1/faithtoken/card-pick.html) |
| `hp` | 生命上限 | 起始生命 +2 | `shining-heart` (Lorc) | [shining-heart.html](https://game-icons.net/1x1/lorc/shining-heart.html) |
| `funds` | 起始资金 | 起始资金 +2 | `cash` (Lorc) | [cash.html](https://game-icons.net/1x1/lorc/cash.html) |
| `income` | 收入增加 | 每店支付 +1 | `profit` (Lorc) | [profit.html](https://game-icons.net/1x1/lorc/profit.html) |
| `refresh` | 卡包刷新 | 重掷当前卡包行 | `cycle` (Lorc) | [cycle.html](https://game-icons.net/1x1/lorc/cycle.html) |

Alternates (all from the same site, not part of the primary set):

| Slot | Alternate | Author | License | Trade-off |
|---|---|---|---|---|
| HP | `heart-plus` | Zeromancer | CC0 PDD | Clearest “life +”; big solid heart with plus cutout. Different author, still visually at home. |
| funds | `shiny-purse` | Lorc | CC BY 3.0 | Stronger focus on the purse; more ornate than `cash`. |
| xp | `laurel-crown` | Lorc | CC BY 3.0 | Quieter, more honorific than the trophy. |
| refresh | `card-exchange` | Delapouite | CC BY 3.0 | More literal card exchange; thinner line weight than Lorc. |
| dir | `poker-hand` | Lorc | CC BY 3.0 | Keeps all six in Lorc; reads as a poker hand rather than a card pack or directed pick. |

For `dir`, the primary icon is **`card-pick` by Faithtoken**: three fanned cards with a magnifying glass. The choice was confirmed by the user (2026-12-18) after rejecting the earlier `archery-target` (too narrowly “aiming”) and `strong` (generic strength did not read as card-pack content). `card-pick` ties both halves together: fanned cards are instantly card-related, while the magnifier adds deliberate selection, matching a directed-pack upgrade. Its source page is live on the original game-icons.net with CC BY 3.0; it is not unique to the Open Game Icons continuation.

Card-pack candidates were compared at the real card size in [MetaCardFaceProposal-icon-options.png](../docs/demo/MetaCardFaceProposal-icon-options.png):

- Icon Pantry `booster-pack` (Solid): the most literal sealed wrapper, but an independent 24 px rounded icon family under a custom free-commercial licence, not CC/public domain. Kept out of the primary set.
- Andy Meneely `deck-top-card-landscape`, `draw-card`, `deck`: from the [Open Game Icons](https://open-game-icons.net/) continuation, CC BY 3.0. Clean stacks and a held deck; the card-pack read is broad rather than a directed pick.
- Faithtoken `card-random`: fanned cards with a question mark; strong pack-opening read, but “random” fights the directed-upgrade meaning.
- Lorc `poker-hand`: keeps all six in Lorc, but reads as poker cards rather than our card pack.
- Faithtoken `card-draw`, `card-pick`: `card-draw` adds an upward arrow but leans “draw a card”; `card-pick` was selected.

## 3. Card face anatomy

The study follows `.card-face.zoom` in [UIKitDemo.html](../docs/demo/UIKitDemo.html): normalize to **202 × 280 px at a 22 px base font**, then apply one authoring scale in the game's world-space card box. Horizontal padding 13 px, vertical padding 12 px, corner radius 14 px. The current world-space tile uses a 3.3 : 4.7 box and a spread/rest scale; the exact aspect ratio is an implementation choice, not a reason to copy the mockup pixel grid verbatim.

| Layer (top to bottom) | Landed treatment |
|---|---|
| Face | Warm light GreyWhite `#D1CDC8`; no white paper change. |
| Art window | Top 56% of card height, corner radius 8 px, dark `#121824`. Icon centered, about 106 px square, single color in the face light grey. No stroke, gradient, glow, or drop shadow. |
| Eyebrow / rarity slot | The in-game card puts rarity stars at the right under the art. Here that slot shows the existing title **升级**, right-aligned, 0.68 em, bold, letter-spacing 0.12 em, dark `#121824`. Do not invent rarity stars or tiers. |
| Effect | Above the divider, bottom of the flexible middle zone, `> ` prefix followed by the effect copy, 0.74 em, line-height 1.35, dark ink `#1A3037`. Keep full text, no truncation. |
| Divider | 1 px ink line at 65% opacity, 3 px vertical margins. |
| Bottom row | Card name left, regular in-game name size (1 em, bold, nowrap), ink. **No attack label and no reserved right-hand attack column.** |

The preview uses the local Roboto Condensed Bold/Regular files from `Assets/TextMesh Pro/Fonts/RobotoCondensed/` for Latin and digits, with a system CJK fallback for the mockup only. Runtime must keep the TMP fonts and fallback chain used by the real card prefab; do not ship the preview's system font.

Palette note: the hex values are project palette values. `MetaCardFace.Request` receives colors from `ShopSettleMode.SpawnTile`; it owns no literals. The new opaque art-window role is `Midnight` (#121824) → `GameColorPalette.metaCardArt` → `GameColorPalette.MetaCardArtColor`, following the palette workflow in `docs/ColorPalette.md`.

## 4. Licence and attribution

- [game-icons.net/about.html](https://game-icons.net/about.html) publishes the icons under **CC BY 3.0**, not public-domain/CC0. You may use, recolor, and commercially use them if you credit the author. The site's own suggested wording is “Icons made by {author}. Available on https://game-icons.net”.
- Suggested credit for the recommended six: `Icons by Lorc and Faithtoken — CC BY 3.0 — https://game-icons.net`. Because the icons are cleaned/recolored, add: `已修改：去除底色、改色并裁切为透明图标`. Keep a link to the licence and the six source pages above in the attribution record. Both authors require CC BY 3.0 attribution; Faithtoken is not a CC0 exception.
- The upstream `license.txt` confirms CC BY 3.0 unless an author is explicitly marked CC0. Only Zeromancer and Viscious Speed are marked CC0 there; Viscious Speed's folder is only abstract marks, so the useful CC0 option for this card set is `heart-plus` (and `heart-minus`). **No single-author CC0 set of six semantic upgrade icons exists on this site.** If strict CC0 is a hard requirement, use `heart-plus` for HP and source/custom-make the other five; otherwise ship the six primary icons with the credit above.
- No existing credits screen or attribution file for shipped game art was found in `Assets/Scripts/` during this study. The release-facing attribution record is kept in `docs/MetaCardIconAttribution.md` (plus project memory for the future credits page); hooking it into an in-game credits screen remains a follow-up.

## 5. Implementation landed 2026-12-19

1. Saved six transparent monochrome derivatives under `Assets/Resources/Sprites/MetaIcons/{xp,dir,hp,funds,income,refresh}.png` (512×512, PPU 512, Full Rect, Single sprite). Exported with the upstream full-canvas background path removed, not painted over. The credit/source manifest is `docs/MetaCardIconAttribution.md`.
2. Added `Assets/Resources/Sprites/MetaCardArtWindow.png` (128×128, PPU 128, 9-sliced border 16, Full Rect) and the `Midnight` ColorSO + `metaCardArt` palette slot for the opaque art well. Palette inventory and wiring doc: `docs/ColorPalette.md`. No prefab or scene asset was edited for the face.
3. Added `Assets/Scripts/UXPrototype/MetaCardFace.cs`: pure layout metrics at the 202×280 reference, a validated `Request` carrying assets/colors/copy, and `Create(parent, request)` returning the `Face` hierarchy (`Bg`, `Art`, `Icon`, `Caption`, `Divider`, `Effect`, `Name`). No `Attack` or old centered `Title` label is created. Long copy is nowrap + overflow, never truncated.
4. `ShopSettleMode.SpawnTile` still owns tile lifecycle, the back sprite, `BoxCollider2D`, `ShopSettleFlipCard.BindTile`, click handling and the spread/rest scale. It now resolves all six meta ids through `MetaCardFace.Request` and `MetaCardFace.Create`; invalid assets log a warning and skip the tile instead of throwing. `MetaEffect` remains the single source of effect copy.
5. `ShopSettleMode.FontOf()` supplies the regular TMP font and `BoldFontOf()` supplies the existing bold TMP fallback chain; labels use the same world-label helper as the rest of the shop chrome. Face/ink/art colors come from `OwnerCardColor`, `OwnerTextColor`, and `MetaCardArtColor`.
6. Verification: force refresh compiled with no new console errors; the targeted EditMode run passed 19/19 (`MetaCardFaceTests` 5, `GameColorPaletteWiringTests` 10, `CardShadowPaletteTests` 4). `docs/demo/MetaCardFaceUnityRender.png` is a Unity-rendered six-card proof using the real builder, fonts, chrome sprite, icons and config copy at the actual settle base size (2.64×3.76) and rest scale (1.875). The proof was rendered in a temporary additive scene and that scene was closed; no Play Mode test was run.

## 6. Resolved decisions

- **Icon:** Faithtoken `card-pick` for `dir`, beside the five Lorc icons; its slightly finer line weight was accepted by the user on 2026-12-18.
- **Licence:** CC BY 3.0 attribution for Lorc and Faithtoken is accepted; the credit is retained for the future credits page.
- **Scope:** The user explicitly authorized code changes and engine implementation on 2026-12-18. This pass changes the meta upgrade tile face only; it does not change card-pack offer tiles, meta roll odds, costs, save data, or any other game flow.
