# 商店空卡位对齐图鉴内凹样式（方案 A，全无星标）

> Status: implemented
> Evidence: Commit: 0d716e80. Shop shadow ink 0.62 -> 0.9 (GetShopShadowColor) after first Play feedback (shop panels are translucent Navy Alpha over the light topo sheet, so 0.62 composites lighter than the well and inverts the rim); EditMode 53/53 green; user Play eye-check passed 2027-01-01 (recess depth confirmed). Round-2 screenshots: .agent_workspace/rc20270101_shop_round2_initial.png / rc20270101_shop_round2_after_buy.png
> Regression: 0/2 closed; play-pending: RC-20270101-shop-empty-slot-compendium-style, RC-20270102-shop-slot-frame-hover-visibility

## 背景与裁决
- 2026-12-17 的空卡位刷新给了商店一个平面暗格（`Navy Faint` @0.42），与图鉴未解锁槽位的「内凹深槽」观感分叉。用户 2027-01-01 裁决采用方案 A：商店三处 section panel（货架/卡组/升级）的空卡位改为图鉴同款内凹槽，且不放任何星标/TMP 文字。
- 硬约束：商店运行时生成/动画代码零改动（`ShopUXManager.cs` / `ShopUXManager.ShelfSlots.cs` 不动）；`EmptyCardSpaceParent.prefab` 根 GameObject fileID 2875936279184479118 保留；`GameScene.unity` 引用不改。

## 设计
- 新建共享样式类 `Assets/Scripts/UXPrototype/RecessedSlotWellStyle.cs`，唯一定义两件套的几何与颜色：
	- `LockedShadow`：世界尺寸 2.56×3.68，中心偏移 (0,0,+0.02)，颜色 `GetShadowColor()` = `Lerp(cardShadow, black, 0.55)` @ alpha 0.62；
	- `LockedWell`：世界尺寸 2.52×3.64（左/上各露 0.04 内凹边，右/下与阴影对齐），偏移 (+0.02,-0.02,0)，颜色 `GetWellColor()` = `GameColorPalette.SlotRecessColor`（`DarkSlate`，不透明）。
	- 两件均为 RoundedCorner「9-Sliced」子精灵 + Sliced drawMode + sortingOrder 0，不设 layer（与图鉴原 `CreateLockedPiece` 行为一致）。
- 缩放换算：商店 wrapper 运行态缩放 0.8（`physCardSize`）× piece localScale 0.5 = 图鉴 pieceScale 0.4，9-slice 圆角逐像素一致；`renderer.size` 用常量 `worldSize / PieceScale`。
- `CompendiumCardView.BuildLockedPresentation` 改为委托 `RecessedSlotWellStyle.CreatePiece`；`LockedScale`/`LockedBorder` 常量与 sprite 缓存移入样式类；`LockedStars` 星标逻辑原样保留。

## Prefab 改动（仅 base 层）
- `EmptyCardSpace.prefab`：原 `PhysicalCardFace` 原地改名 `LockedWell`（PaletteTint `EmptySlotWell` 19 → `SlotRecess` 10、size 6.3×9.1、localPos (0.025,-0.025)、localScale (0.5,0.5,1)），新增 `LockedShadow` 子物体（size 6.4×9.2、z 0.025、烘焙色 == `GetShadowColor()`）；根 `CardPhysObjScript` 的 cardFace/cardNamePrint/cardDescPrint 全部置 null（`BuildFlipRoot` 提前返回、`ApplyColor` 不覆盖，避开 RC-20260724-row57 NRE）。0 TMP、0 Collider。
- `EmptyCardSpaceParent.prefab`：不动（嵌套 localScale 覆盖 1 已就位，根 fileID 天然保留）。

## 不改动 / 保留
- `ShopUXManager*.cs`、`ShopSectionPanels.cs`、`PaletteTint.cs` 枚举（`SlotRecess=10`、`EmptySlotWell=19` append-only）、`GameColorPalette.emptySlotWell` 字段与 `Navy Faint` 资产（退役但保留）、`GameScene.unity`。

## 验证
- EditMode 53/53 全绿：EmptyCardSlotStyleTests 3/3（重写：prefab 结构/几何/颜色/场景接线/退役 token）、CompendiumTests 19/19（图鉴零回归）、MetaCompendiumTests 11/11、ShopSectionPanelsTests 12/12、ShopShelfSlotFramesTests 6/6、UpgradePanelSlotFramesTests 4/4。
- 编译 0 错误，`Assembly-CSharp(-Editor).dll` mtime 晚于源码；prefab YAML 逐项回读核验（fileID/精灵/颜色/尺寸/枚举）。
- 文档：`docs/UIUX_Guidelines.md` §3.5、`docs/ColorPalette.md`（含 2027-01-01 小节）、`docs/ColorPalette_Usage_zh-CN.md` 增量说明。
- 二次调整（用户眼检反馈「内凹边不够深」）：图鉴底为深色 Navy，0.62 半透明影叠出比井体更深的近黑边；商店面板是 Navy Alpha 叠浅色拓扑纸，同层影叠成比井体更浅的中灰边，内凹线索反转。新增 `RecessedSlotWellStyle.GetShopShadowColor()`（alpha 0.62 → 0.9 浓墨）仅烘焙进商店 prefab，图鉴保持 0.62（`CompendiumTests` 钉死）。重烘后 53/53 全绿，二次 Play 截图内凹边清晰。
- Play 眼睛验收：待用户确认（见工作会话最终报告）。

## Out of scope
- 星标/文字（用户明确「全无星标」）；图鉴 `LockedStars`；商店交互逻辑；`PaletteTint` 枚举与 `Navy Faint` 资产清理（仅退役标注）。
