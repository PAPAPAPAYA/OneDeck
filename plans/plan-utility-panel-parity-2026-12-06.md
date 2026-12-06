# 升级 panel 与卡组 panel 完全对齐(3 列 / 全尺寸)— A 方案

状态:用户 2026-12-06 拍板 A;已实施,待 Play 验证。前置:`plan-utility-panel-topright-2026-12-05.md`(右列 panel 首版:2 列 × 0.85 卡)。

## 1. 问题

升级 panel 与卡组 panel 观感不一致,三处叠加:

- 列数:`utilityPanelColumns = 2` vs 卡组 `objPerRow = 3`。
- 卡尺寸:`0.8 × 0.85 = 0.68` vs 卡组 `0.8`;同 pitch 2.9 下卡片间隙 0.66 vs 0.26。
- 面板比例:`FitPanel` 的 padding 对所有 panel 都用 `physCardSize`(半宽 1.32),0.68 的卡四周多出约 0.2 空 → 面板宽 6.64 vs 卡组 9.54,且右缘 10.57 已贴视口(半宽 10.77)。

## 2. 目标

升级 panel 与卡组 panel 同构:3 列、卡 0.8、pitch 2.9 / 4.5、同 padding / header / 计数器;4 行 × 3 列 = 12(升级位天花板)。

## 3. 取值(16:9,ortho 6.06,视口半宽 10.7727;panel 半宽 = 1.65 × 0.8 = 1.32,sidePadding 0.55)

- 左列 L:-3 → **-4.6**(`shopItemPos.x` / `playerDeckPos.x` / `ShopStartPos.x` / `DeckStartPos.x`)。
  - 卡组/货架 panel:[-9.37, 0.17],左边距 1.40,右边距 0.17。
- chrome 根:x -2.9 → **-4.5**(保持相对内容 +0.1);OptionsButton 视口钉死不动,canvas 铭牌锚点由世界坐标反推自动跟随。
- 升级 grid 原点 U:5.8 → **2.9**;`utilityPanelColumns` 2 → **3**;`utilityPanelYOffset` 4.4 → **4.5**;`utilityPanelCardScale` 0.85 → **1.0**。
  - 升级 panel:[1.03, 10.57],右边距 0.20;与卡组 panel 间距 **0.86**(RegressionChecklist 行 106 要求 ≥ 0.7)。
  - 行 y:4.0 / -0.5 / -5.0 / -9.5(4 行 × 3 列 = 12)。
- `ShopUXManager` 字段初始值同步为 2.9 / 3 / 4.5 / 1.0(纯函数测试传参,不受影响)。

## 4. 不做的

- 升级 panel 的 y = 4.0 不动(与 chrome 带的竖向关系维持现状)。
- 空槽帧(`plan-upgrades-panel-empty-slots-2026-12-06.md`)不在本计划;其"默认 6 = 2 列 × 3 行"假设需按 3 列口径改为"可见 9 格"后再实施。

## 5. 文件

- `Assets/Scenes/GameScene.unity`(6 个 ShopUXManager 字段 + ShopStartPos / DeckStartPos x)
- `Assets/Prefabs/ShopHud/ShopHudPage.prefab`(root x;`ShopHudPageV2.prefab` 未接线,不动)
- `Assets/Scripts/UXPrototype/ShopUXManager.cs`(字段初始值)
- `docs/RegressionChecklist.md`(行 169 更新为 3 列口径)

## 6. 验证

- EditMode:`ComputeUtilityPanelSlotPosition` 测试传参调用,不受场景值影响;不强制全套。
- Play:两 panel 宽度/列数/卡尺寸一致;间距 ≥ 0.7;视口右缘不裁;chrome 与 HP 铭牌交接不跳;12 张升级卡滚动可达;转场飞卡含 utility。
