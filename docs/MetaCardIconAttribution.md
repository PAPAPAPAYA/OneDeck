# Meta Card-Face Icon Attribution

Status: active — runtime icons shipped 2026-12-19. The credits page is not built yet.

This is the source-of-truth attribution record for the six monochrome icons on the
meta upgrade cards revealed during shop settlement (`ShopSettleMode`). Add the credit
block below when the release credits page is created.

## Credit block for the future credits page

> Icons by Lorc and Faithtoken — CC BY 3.0 — https://game-icons.net
>
> 已修改：去除底色、改色并裁切为透明图标。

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

Runtime sprites live in `Assets/Resources/Sprites/MetaIcons/`. The original 512×512
SVGs are kept locally for provenance in `.tmp/icon-research/game-icons/` (not shipped).

## Modifications and licence notes

- Each source SVG had its full-canvas background path removed, was rasterized to a
  white transparent-background glyph, and is tinted by the card-face SpriteRenderer
  at runtime. These are modified versions of the original works.
- game-icons.net publishes its icons under CC BY 3.0 (attribution required), not CC0
  or public domain. The licence applies to both Lorc's five icons and Faithtoken's
  `card-pick`.
- No credits screen or shipped attribution file existed before this record; creating
  the in-game credits page remains a follow-up.
