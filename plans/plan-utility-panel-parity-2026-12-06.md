# 升级 panel 与卡组 panel 完全对齐(3 列 / 全尺寸)— A 方案

> Status: implemented
> Evidence: 5df95b20 (utility panel parity A close-out: 3-column full-size + recessed frames), b9736a97
> Note: Play verification pending.

原状态:用户 2026-12-06 拍板 A;3 列 / 全尺寸 + 常驻空槽帧已实施(EditMode 921 = 920/0/1,预存在 Ignore),待 Play 验证。前置:`plan-utility-panel-topright-2026-12-05.md`(右列 panel 首版:2 列 × 0.85 卡)。

## 1. 问题

升级 panel 与卡组 panel 观感不一致,三处叠加:

- 列数:`utilityPanelColumns = 2` vs 卡组 `objPerRow = 3`。
- 卡尺寸:`0.8 × 0.85 = 0.68` vs 卡组 `0.8`;同 pitch 2.9 下卡片间隙 0.66 vs 0.26。
- 面板比例:`FitPanel` 的 padding 对所有 panel 都用 `physCardSize`(半宽 1.32),0.68 的卡四周多出约 0.2 空 → 面板宽 6.64 vs 卡组 9.54,且右缘 10.57 已贴视口(半宽 10.77)。

## 2. 目标

升级 panel 与卡组 panel 同构:3 列、卡 0.8、pitch 2.9 / 4.5、同 padding / header / 计数器、**常驻空槽帧**(0 张升级卡也显示,同卡组 panel 的凹陷帧);4 行 × 3 列 = 12(升级位天花板)。

## 3. 取值(16:9,ortho 6.06,视口半宽 10.7727;panel 半宽 = 1.65 × 0.8 = 1.32,sidePadding 0.55)

- 左列 L:-3 → **-4.6**(`shopItemPos.x` / `playerDeckPos.x` / `ShopStartPos.x` / `DeckStartPos.x`)。
	- 卡组/货架 panel:[-9.37, 0.17],左边距 1.40,右边距 0.17。
- chrome 根:x -2.9 → **-4.5**(保持相对内容 +0.1);OptionsButton 视口钉死不动,canvas 铭牌锚点由世界坐标反推自动跟随。
- 升级 grid 原点 U:(5.8, 4.0) → **(2.9, -0.2)**;`utilityPanelColumns` 2 → **3**;`utilityPanelYOffset` 4.4 → **4.5**;`utilityPanelCardScale` 0.85 → **1.0**。
	- 升级 panel:[1.03, 10.57],右边距 0.20;与卡组 panel 间距 **0.86**(RegressionChecklist 行 106 要求 ≥ 0.7)。
	- 行 y:-0.2 / -4.7 / -9.2 / -13.7(4 行 × 3 列 = 12);row 0 与商店 panel 同高,两 panel 顶边同为 **3.23**(首版 4.0 会把标题/计数器顶出视口)。
	- 帧也加入 `ComputeDynamicMinY` 的下界:cap 高时 4 行帧必须滚得到。
- `ShopUXManager` 字段初始值同步为 2.9 / -0.2 / 3 / 4.5 / 1.0(纯函数测试传参,不受影响)。

## 4. 范围更正(2026-12-06 用户澄清)

- **A = 视觉完全同构,包含常驻空槽帧**。此前口头把"只对齐卡尺寸"称为 B,与 `plan-upgrades-panel-empty-slots-2026-12-06.md` 的 B 方案(空槽帧)重名;后者实为 A 的实现细节,不是另一个选项。
- 空槽帧并入本计划:帧数 = `min(upgradeCap, utilityPanelMaxSlots)`,默认 `utilityPanelMaxSlots` = **9**(3 列 × 3 行;原计划 6 = 2 × 3 作废);帧位置 = `ComputeUtilityPanelSlotPosition(i) + (0,0,emptySlotZOffset)`,帧 scale = `physCardSize × utilityPanelCardScale`(= 0.8);`RefreshLayout` 升级 centers 合并帧列表;添龛购买即时补帧;退出清理与 `_spawnedEmptySlots` 同构。
- 升级 panel 的 y 从 4.0 下调到 **-0.2**:首版 y=4.0 是 2 列有卡时的取值,0 卡只剩一行帧时会连标题/计数器一起顶出视口(2026-12-06 Play 反馈"位置不对")。现 row 0 与商店 panel 对齐,顶边 3.23,与 chrome 带保持 0.23 间隙。
- 实施细节沿用 `plan-upgrades-panel-empty-slots-2026-12-06.md` §2-§3,数值按本节更新。

## 5. 文件

- `Assets/Scenes/GameScene.unity`(6 个 ShopUXManager 字段 + ShopStartPos / DeckStartPos x)
- `Assets/Prefabs/ShopHud/ShopHudPage.prefab`(root x;`ShopHudPageV2.prefab` 未接线,不动)
- `Assets/Scripts/UXPrototype/ShopUXManager.cs`(字段初始值;`_spawnedUtilitySlots`、`SpawnUtilitySlots` / `SpawnAdditionalUtilitySlots`、进店/清理挂点)
- `Assets/Scripts/UXPrototype/ShopSectionPanels.cs`(RefreshLayout 升级 centers 合并帧)
- `Assets/Scripts/Effects/shop/UpgradeCapIncreaseEffect.cs`(添龛购买即时补帧)
- `Assets/Scripts/Editor/Tests/UpgradePanelSlotFramesTests.cs`(新)
- `docs/RegressionChecklist.md`(行 169 更新为 3 列 + 常驻帧口径)

注:`ShopManager` 无需改动——入场时 `ApplyBaselineGrowth` 先重算 `upgradeCap`,随后 `InstantiatePlayerDeckPhysCards` 按新 cap 统一发帧;期中变化由 `UpgradeCapIncreaseEffect` 钩子覆盖。

## 6. 验证

- EditMode 实跑(2026-12-08):新测试 `UpgradePanelSlotFramesTests` 4/4(帧数 3→5→9、封顶幂等、位置/scale、仅帧也 visible、**实时调参时帧跟随 `RelayoutAll`**);全套 **921 = 920/0/1**(0 failed,1 预存在 Ignore),零漂移。
- 实时调参:PIE 下改 `utilityPanelPos.x`(或 columns/offsets)经 `OnValidate → _layoutDirty → RelayoutAll` 下一帧生效;帧在 `RelayoutDeckBand` 里按当前格点 snap,与卡/panel 一起动(`utilityPanelCardScale` 仍只在 spawn/买入时应用,缩放调参需重新进店)。
- Play:0 张升级卡进店 → 右上 3 个凹陷帧 + `0/3` 常驻,与卡组 panel 同构;两 panel 宽度/列数/卡尺寸一致;间距 ≥ 0.7;视口右缘不裁;买添龛 → 新帧逐张弹入、分母 +1;cap > 9 时帧封顶 9、计数器仍真实;12 张升级卡滚动可达;chrome 与 HP 铭牌交接不跳;转场飞卡含 utility。
