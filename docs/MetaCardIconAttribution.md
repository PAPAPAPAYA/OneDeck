# Meta Card-Face Icon Attribution

Status: active — source glyphs shipped 2026-12-19 (six upgrade icons) and 2026-12-21
(fixed unlock icons); since 2026-12-22 faces load navy-background composites from
`Assets/Resources/Sprites/MetaCardArt/`. The credits page is not built yet.

This is the source-of-truth attribution record for the monochrome icons on the meta
upgrade cards (6) and the fixed unlock cards (8) revealed during shop settlement
(`ShopSettleMode`). Add the credit block below when the release credits page is created.

## Credit block for the future credits page

> Icons by Lorc, Faithtoken and Delapouite — CC BY 3.0 — https://game-icons.net
>
> 已修改：去除原底色、改色、裁切并重新排版到深色卡面艺术窗。

Link the licence to https://creativecommons.org/licenses/by/3.0/ and keep the source
links below. game-icons.net's suggested credit format is
“Icons made by {author}. Available on https://game-icons.net”.

## Sources

| Card | Runtime sprite | Author | Icon | Source | Licence |
|---|---|---|---|---|---|
| 经验增益 (`xp`) | `xp.png` | Lorc | `trophy` | https://game-icons.net/1x1/lorc/trophy.html | CC BY 3.0 |
| 定向强化 (`dir`) | `dir.png` | Faithtoken | `card-pick` | https://game-icons.net/1x1/faithtoken/card-pick.html | CC BY 3.0 |
| 生命上限 (`hp`) | `hp.png` | Lorc | `shining-heart` | https://game-icons.net/1x1/lorc/shining-heart.html | CC BY 3.0 |
| 起始资金 (`funds`) | `funds.png` | Lorc | `cash` | https://game-icons.net/1x1/lorc/cash.html | CC BY 3.0 |
| 收入增加 (`income`) | `income.png` | Lorc | `profit` | https://game-icons.net/1x1/lorc/profit.html | CC BY 3.0 |
| 卡包刷新 (`refresh`) | `refresh.png` | Lorc | `cycle` | https://game-icons.net/1x1/lorc/cycle.html | CC BY 3.0 |

Source glyphs live in `Assets/Resources/Sprites/MetaIcons/`. Since 2026-12-22 the runtime
faces load the 14 composites in `Assets/Resources/Sprites/MetaCardArt/` (480×480, navy
#121824 art well plus the glyph); the attribution and licence cover both sets. The original
512×512 SVGs are kept locally for provenance in `.tmp/icon-research/game-icons/` (not shipped).

## Fixed unlock icons (shipped 2026-12-21)

Source glyphs: `Assets/Resources/Sprites/FixedUnlockIcons/`, same production pipeline and
licence as the upgrade icons (plan-meta-fixed-unlock-cards-2026-12-21 §4.6). The runtime
composites use the same keys under `Assets/Resources/Sprites/MetaCardArt/`:

| Card | Runtime sprite | Author | Icon | Source | Licence |
|---|---|---|---|---|---|
| 定向卡包 (`directed_pack`) | `directed_pack.png` | Faithtoken | `card-pick` | https://game-icons.net/1x1/faithtoken/card-pick.html | CC BY 3.0 |
| 金色卡包 (`gold_pack`) | `gold_pack.png` | Delapouite | `sparkles` | https://game-icons.net/1x1/delapouite/sparkles.html | CC BY 3.0 |
| 槽位 +1 (`slots`) | `slots.png` | Delapouite | `upgrade` | https://game-icons.net/1x1/delapouite/upgrade.html | CC BY 3.0 |
| 上限 +1 (`caps`) | `caps.png` | Delapouite | `expand` | https://game-icons.net/1x1/delapouite/expand.html | CC BY 3.0 |
| 新局形式 (`run_shape`) | `run_shape.png` | Delapouite | `path-distance` | https://game-icons.net/1x1/delapouite/path-distance.html | CC BY 3.0 |
| 卡包行 +1 (`row_width`) | `row_width.png` | Delapouite | `multiple-targets` | https://game-icons.net/1x1/delapouite/multiple-targets.html | CC BY 3.0 |
| 升级卡包 (`meta_pool`) | `meta_pool.png` | Faithtoken | `card-draw` | https://game-icons.net/1x1/faithtoken/card-draw.html | CC BY 3.0 |
| 经验增益 (`xp_gain`) | `xp_gain.png` | Lorc | `trophy` | https://game-icons.net/1x1/lorc/trophy.html | CC BY 3.0 |

`FixedUnlockIcons/xp_gain.png` is a byte-identical copy of `MetaIcons/xp.png` (same for the
runtime composites `MetaCardArt/xp_gain.png` and `MetaCardArt/xp.png`), so it adds no credit
beyond the `xp` row above.

## Modifications and licence notes

- Each source SVG had its full-canvas background path removed, was rasterized to a
  white transparent-background glyph, and was then composited into the #121824 card-art
  well (`MetaCardArt/*.png`). The old source glyphs were tinted at runtime. These are
  modified versions of the original works.
- game-icons.net publishes its icons under CC BY 3.0 (attribution required), not CC0
  or public domain. The licence applies to Lorc's icons, Faithtoken's `card-pick` /
  `card-draw` and Delapouite's five fixed unlock icons.
- No credits screen or shipped attribution file existed before this record; creating
  the in-game credits page remains a follow-up.
