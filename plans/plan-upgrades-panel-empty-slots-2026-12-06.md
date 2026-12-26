# 升级 panel 常驻空槽框(卡组同款)— B 方案

> Status: implemented
> Evidence: Merged into Option A and landed in 5df95b20 (2026-12-07)

原状态:已并入 A 方案并已实施提交（2026-12-26 回填状态行，原误写为「空槽帧是 A 的剩余部分…待开工」）。本方案 2026-12-06 并入 A 方案（`plans/plan-utility-panel-parity-2026-12-06.md` §4），3 列/全尺寸与常驻升级空槽帧（recessed slot frames）已随 `5df95b20`（2026-12-07，parity A close-out）落地（A 方案记录 EditMode 921 = 920 过 / 0 失败 / 1 既有跳过；Play 验证状态以 A 方案头为准）。本文档保留作实现细节参考，所有 "2 列 / 默认 6" 读数均已按 **3 列 / 默认 9** 落地，无需再开工。

## 1. 背景与目标

升级 panel 现为纯内容自适应:`FitPanel`(ShopSectionPanels.cs:417-424)在 centers 为空时把面板底 + `商店升级` 头 + N/M 计数器整体 `SetActive(false)`,玩家在购入第一张被动卡前不知道升级区存在。用户要求与卡组 panel 一致常驻。

- A 方案(合成单锚点,~4 行)已否决:面板常驻但只是一块"恰好一格"的底板,不表达容量。
- **B 方案(本文档)**:给升级 panel 配卡组同款的常驻凹陷空槽帧——面板由"已购卡 + 空槽帧"共同自适应,天然常驻,玩家直读"上限几格、还剩几格"。

## 2. 现状事实(已逐条代码核实)

- **空内容隐藏**:`FitPanel` 空列表 → `content.size.sqrMagnitude <= 0.0001f` → panel/header/counter 三件 `SetActive(false)`(ShopSectionPanels.cs:417-424)。
- **卡组常驻的机制**:RefreshLayout(ShopSectionPanels.cs:196-208)的 `deckCenters` = `SpawnedPlayerCards` + `SpawnedEmptySlots` 两个列表的 TargetPosition 合并——空槽帧保证卡组面板永远非空。升级 panel(:208)只吃 `SpawnedUtilityCards`,空则隐身。
- **卡组空槽帧系统**:`emptyCardSpacePrefab`(烘焙凹陷帧,提交 2858ac0;09-25 palette 驱动上色为独立搁置线,不在本计划);`SpawnEmptySlots(fromSlot, count, animate)`(ShopUXManager.cs:1191-1219):位置 = `GetPlayerDeckSlotPosition(...) + (0,0,emptySlotZOffset)`,scale = `physCardSize`,animate = OutBack + `emptySlotSpawnStagger` 逐帧入场。
- **z 层序**:卡 z0 < 空槽 z0.1 < 面板底 z0.5(ShopSectionPanels.cs:31 注释,已验证)。帧画在卡后、露出空位,同序号被卡覆盖。
- **生命周期**:进店 `InstantiatePlayerDeckPhysCards` 尾部按 deckSize 补齐(ShopUXManager.cs:747-750);扩容即时钩子 = `DeckSizeIncreaseEffect.cs:28` 直接调 `SpawnAdditionalEmptySpaces()` + ShopManager.cs:595 入场同步;退出 `ClearSpawnedPlayerCards`(:296-310)级联销毁清列表(实施时核对其尾部对 `_spawnedEmptySlots` 的收口并镜像)。
- **升级位上限系统**(plan-upgrade-slot-cap-2026-09-30):`PlayerUpgradeCapRef` valueOg=**3**、`MaxUpgradeSlotsRef`=**12**;添龛即时 `+cap`(UpgradeCapIncreaseEffect.IncreaseUpgradeCapBy,含 clamp + RefreshIfActive);BuyFunc 硬门(ShopManager.cs:299-302);N/M 计数器已存在。
- **右列网格**(plan-utility-panel-topright-2026-12-05 第 1 步):`GetUtilityPanelSlotPosition` 2 列环绕,`utilityPanelCardScale=0.85`(panel 卡的统一缩放),capable-first 稳定排序(卡占槽 0..n-1)。

## 3. 设计(拍板级,逐点)

1. 新列表 `_spawnedUtilitySlots`(帧),与 `_spawnedEmptySlots` 完全同构,仅属升级区。
2. **帧数 = `min(upgradeCap.value, utilityPanelMaxSlots)`**。新可调字段 `utilityPanelMaxSlots`(默认 6,即当前 2 列 × 3 行可视容量)——**不直接跟 cap 到 12**:12 帧 × 2 列 = 6 行 × 4.4 pitch ≈ 26 世界单位,面板向下溢出视口是视觉灾难;可视容量内的帧保常驻表达,溢出的升级位不画帧(N/M 计数器仍读真实 cap,信息不丢)。
3. 位置 = `GetUtilityPanelSlotPosition(i) + (0,0,emptySlotZOffset)`;scale = `physCardSize * utilityPanelCardScale`(必须与 panel 卡同乘,卡组帧是全尺寸、此处不同)。
4. 新方法镜像一对:`SpawnUtilitySlots(fromSlot, count, animate)` + `SpawnAdditionalUtilitySlots()`(补齐 `min(cap, maxSlots) - 已有帧数`)。
5. 挂点三处:
	 - 进店:`InstantiatePlayerDeckPhysCards` 尾部(utility 卡两段化之后;z 分层保证帧在卡后,spawn 顺序不影响遮挡);
	 - 扩容即时:`UpgradeCapIncreaseEffect.IncreaseUpgradeCapBy` 尾部调 `ShopUXManager.Instance?.SpawnAdditionalUtilitySlots()`(镜像 DeckSizeIncreaseEffect.cs:28);
	 - 入场同步:ShopManager.cs:595 邻域与 `SpawnAdditionalEmptySpaces()` 并排补一行。
6. 退出:并入 `ClearSpawnedPlayerCards` 级联(销毁 + 清列表),实施时核对其尾部镜像。
7. **RefreshLayout :208 一行**:utilityCenters = `SpawnedUtilityCards` + `SpawnedUtilitySlots` 合并 → 面板包住全部帧,常驻达成;0 卡时 = 全帧 → 常驻。
8. 与 capable-first 排序交互:帧位置由 cap/min-cap 决定(槽 0..N-1),卡排序重排只动卡;已购卡按同序号盖帧(z 分层验证过)。
9. `ComputeDynamicMinY`:帧在页面顶部高 y 区,不撑下界;帧列表**不必**加入 Min 集合(保持现状)。
10. 入场动画与卡组同参数(OutBack + emptySlotSpawnStagger);添龛购买瞬间新帧逐张弹入,扩容即时可见。

## 4. 不做 / 边界

- 升级位 cap > utilityPanelMaxSlots 的溢出帧不画(计数器兜底);若将来要全量可见,另行拍板(候选:panel 内滚动 / 三列收窄 / 帧缩小)。
- palette 驱动凹陷帧上色(09-25 搁置线)不在本计划。
- 方案 A(合成单锚)废弃。

## 5. 文件清单

1. `Assets/Scripts/UXPrototype/ShopUXManager.cs` — 字段 utilityPanelMaxSlots;`_spawnedUtilitySlots` 列表;`SpawnUtilitySlots` / `SpawnAdditionalUtilitySlots`;进店尾挂点;清理级联。
2. `Assets/Scripts/UXPrototype/ShopSectionPanels.cs` — RefreshLayout :208 centers 合并(一行)。
3. `Assets/Scripts/Effects/shop/UpgradeCapIncreaseEffect.cs` — IncreaseUpgradeCapBy 尾部钩子(一行)。
4. `Assets/Scripts/Managers/ShopManager.cs` — 入场同步一行(:595 邻域)。
5. `Assets/Scripts/Editor/Tests/UpgradePanelSlotFramesTests.cs`(新)— 见 §6。
6. `docs/RegressionChecklist.md` — 新回归行(顺位 173,提交时按并行批实际顺位改号)。

## 6. 测试计划(Editor/Tests 新增)

- 帧数 = min(upgradeCap, utilityPanelMaxSlots):cap=3 → 3 帧;cap=4(添龛后)→ 4;cap=12 → 6(默认 maxSlots)。
- 帧位置 = `ComputeUtilityPanelSlotPosition` + z 偏移;帧 scale = `physCardSize × utilityPanelCardScale`。
- SpawnAdditionalUtilitySlots 只补差额(重复调用幂等)。
- 退出清理后列表空、再进店重建。
- RefreshLayout centers 合并(布局层面:空卡 + N 帧 → 面板非隐藏的 visible 判定成立;EditMode 直接调 ComputeContentBounds 断言)。
- 全量回归零漂移(当前基线 900,合并并行批后按实际)。

## 7. Play 验收(回归行检查项草案)

- 0 卡进店:右上 3 个凹陷帧常驻 + 商店升级 0/3;
- 买一张被动卡:卡落在 0 号帧上(z 盖住),面板不跳;
- 买添龛:新帧弹入(stagger),N/M 分母 +1;
- cap 推到 > 6:帧封顶 6,计数器仍真实;
- 滚动下界不变;重掷/买卖 reflow 面板平滑;帧不遮卡、卡不遮头。

## 8. 开放项

- utilityPanelMaxSlots 默认 6 是否合适(Play 量定);
- 若将来 cap 常态 > 6,再议 panel 内滚动 / 三列收窄;
- 凹陷帧 palette 上色跟随 09-25 搁置线。
