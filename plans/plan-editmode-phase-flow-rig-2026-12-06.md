# EditMode phase-flow rig（Shop→Combat→Result→Shop）— 方案

> Status: implemented
> Evidence: 5a55f9f0 (PhaseFlowTestFixture and PhaseFlowTests live)

原状态：Step 1-4 + 按店播种修复已实施（2026-12-06）。PhaseFlowTests = 4/4 绿；ShopRngSeedingTests = 2/2 绿；RngDeterminismTests 绿；PlayMode shop-board-replay 探针 PASS（board1 != board0）。

## 1. 背景与目标

- 当前没有任何测试驱动完整 phase flow：104 个 *Test* 文件（含 fixture/silencer）全在 `Assets/Scripts/Editor/Tests/`（EditMode），无 PlayMode 目录/asmdef；全库测试无一处调用 `EnteringShopPhase` / `ExitingShopPhase` / `AdvanceFromResultToShop` / `EnteringCombatPhase`。
- 最接近的覆盖只到单段：`PhaseManagerOutcomeTests` 用反射调 `Update()` 测 Combat→Result 的结算；`PhaseFlightPlannerTests` 测转场纯数学；`ShopBoardPipelineTests` 测货架内部。
- 2026-12-06 查到的 Shop 0/1 RNG 重放（Shop 通道按战斗 re-seed，`sessionNum` 在 Result→Shop 才 +1）是 phase 级问题；已加的 `ShopRngSeedingTests` 已改为红（desired-behavior），只覆盖 seed/stream 层，抓不到「第二家店真实货架」；`PhaseFlowTests` 补上 phase 层。
- 目标：一个可复用的 EditMode rig，直接驱动真实 phase 入口方法，先服务 RNG 重放的回归测试，后续可扩到 payday/baseline/回合结算等 phase 边界。
- 非目标：完整战斗模拟（deck 构建/揭晓/效果链）、动画、UI、网络。PlayMode 不在此列（项目规则：用户明确要求才跑）。

## 2. 现状事实（已逐条代码核实）

| 事实 | 位置 |
|---|---|
| `AdvanceFromResultToShop` public；`EnteringCombatPhase`/`ExitingShopPhase` public；`EnteringShopPhase` private；`Update` private | PhaseManager.cs:298 / 489 / 619 / 576 / 121 |
| `sessionNum` 只在 `AdvanceFromResultToShop` 里 +1 | PhaseManager.cs:301 |
| `ExitingResultPhase` 直接写 `resultInfoDisplay.text`，null 会 NRE | PhaseManager.cs:523 |
| `EnteringShopPhase` 依赖 `playerStatusRef`/`enemyStatusRef`/`currentGamePhaseRef`，并调 `OpponentDeckCache.EnsureStockForSession`、`UsernameRegistrationPanel.RaiseIfNeeded` | PhaseManager.cs:576-617 |
| `EnteringCombatPhase` 调 `RunRecorder.OnCombatStart`、`UploadOutbox.Flush`，再 invoke `onEnterCombatPhase` | PhaseManager.cs:489-501 |
| `ShopManager.Awake` 只设 `me`；EditMode 下 `AddComponent` 不跑 Awake/OnEnable（`PhaseManagerOutcomeTests` 先 AddComponent 再赋字段仍通过） | ShopManager.cs:11；PhaseManagerOutcomeTests.cs:62-84 |
| `ShopManager.EnterShop` 依赖 `purse`/`payCheck`/`currentShopItemDeckRef`/`shopItemAmount`；`playerDeckRef`/`shopPoolRef` 可为 null（0 张），但测试新建组件的 `shopItemAmount` 默认 0，必须显式设 3 | ShopManager.cs:387 / 578 / 452 |
| `ShopChrome.ShowIfActive` / `ShopSectionPanels.ShowIfActive` 对 `_instance == null` 直接返回 | ShopChrome.cs:132；ShopSectionPanels.cs:173 |
| `PhaseTransitionDriver.IsTransitioning` 在 `Me == null` 时为 false；rig 不创建它 | PhaseTransitionDriver.cs:43 |
| `ServerConfig.Active = null` 时 `OpponentDeckCache.EnsureStockForSession` / `UploadOutbox.Flush` / `StatsSnapshotUploader.UploadIfDirty` / `UsernameRegistrationPanel.RaiseIfNeeded` 全部 early return | OpponentDeckCache.cs:78 / 119；UploadOutbox.cs:164-168；StatsSnapshotUploader.cs:37-43；PlayerIdentity.cs:57-63 |
| `RunRecorder.ResetForTests()` 后 `current == null`，所有 journal 方法 early return | RunRecorder.cs:91-129 / 408 |
| `CombatManager.GatherDecks` 的 seed 语句 = `Rng.InitCombat(ComputeCombatSeed(sessionNum))`；rig 只复刻这一句，不建 deck | CombatManager.cs:317-321 |
| 修复前 `Rng.Channel(Shop)` 冷启动 `InitCombat(ComputeCombatSeed(0))`，Combat 0 再 seed 同一值 → 重放根因；修复后冷启动走 `InitShop` | RngService.cs:81-100；ShopRngSeedingTests.cs |

## 3. Rig 设计

### 3.1 文件

- `Assets/Scripts/Editor/Tests/PhaseFlowTestFixture.cs`（新增，helper，不是测试类）
- `Assets/Scripts/Editor/Tests/PhaseFlowTests.cs`（新增，`[TestFixture]`）
- 生产代码零改动；若发现必须加测试钩子，先在 plan 里补一条再实施。

### 3.2 基类与构建顺序

`PhaseFlowTestFixture : HeadlessCombatTestFixture`，`SetUp` 顺序：

1. `base.SetUp()`（preview scene / CombatManager.Me / OwnerStatus / EnemyStatus / ValueTrackerManager / DeckTester / CardIDRetriever）。
2. 静态隔离：`ServerConfig.Active = null`；`RunRecorder.ResetForTests()`；`PlayerIdentity.ResetForTests()`；`CombatCompletionGate.ResetForTests()`；`StatsSnapshotUploader.Dirty = false`；`ShopStatsManager.Me = null`；确保 `PhaseTransitionDriver.Me == null`。
3. `Rng.NewRun()`；`TestContext.WriteLine("runSeed=" + Rng.RunSeed)`。
4. 建 SO：`sessionNum=0`、`gamePhaseRef=Shop`、`combatFinished=false`、`wins=0`、`winCon=6`、`hearts=1`、`heartMax=1`、`purse=14`、`payCheck=12`、`deckSize(valueOg=3)`、`maxDeckSize=12`、`upgradeCap(valueOg=3)`、`maxUpgradeSlots=12`、`deckSlotPurchases=0`、`upgradeSlotPurchases=0`、`hpMaxPurchaseBonus=0`、`duplicateCopiesShareSlot=false`；`OwnerStatus.hpMaxOg=100`、`EnemyStatus.hpMaxOg=100`（否则 `ResetToDefault` 把 hp 归零）。
5. 建池：`shopPoolRef` 为 `DeckSO`，放 4-6 张合成卡（`CreateCard` + `CardScript.cardTypeID/rarity/cardType`，权重 1）；`currentShopItemDeckRef` 空 `DeckSO`；`playerDeckRef` 空 `DeckSO`（或 3 张起始卡，按测试需要）。
6. 建 `ShopManager`（active GO）：`ShopManager.me = mgr`；赋 §3.2 第 4 步建的全部 SO 与必需 refs（purse/payCheck/currentShopItemDeckRef/shopPoolRef/playerDeckRef/sessionNum/deckSize/maxDeckSize/upgradeCap/maxUpgradeSlots/duplicateCopiesShareSlotRef/三个计量计数器/rarityWeightRef）；`shopItemAmount = 3`；`splitUtilityCombatBoards = false`；`sessionRarityWeights = null`（走 `rarityWeightRef`；也可建测试 SO）。
7. 建 `PhaseManager`（active GO）：赋 flow refs；`resultInfoDisplay = InfoDisplayer.playerStatusDisplay`（fixture 的 shared dummy TMP；不挂 Canvas，`ShowStatsPanel` 的 `GetComponentInParent<Canvas>()` 返回 null）。
8. 先 `new UnityEvent()` 初始化三个事件（测试新建组件不会序列化 UnityEvent，直接 AddListener 会 NRE），再绑：`onEnterShopPhase.AddListener(Shop.EnterShop)`；`onExitShopPhase.AddListener(Shop.ExitShop)`；`onEnterCombatPhase.AddListener(CombatManager.Me.EnterCombat)`；结果/战斗 exit 事件不绑。
9. `TearDown`：销毁创建对象/SO；`ShopManager.me = null`；`ServerConfig.Active = null`；`RunRecorder.ResetForTests()`；`PlayerIdentity.ResetForTests()`；`ShopStatsManager.Me = null`；`Rng.NewRun()` 留干净流。

### 3.3 Rig API

| 方法 | 实现 | 用途 |
|---|---|---|
| `EnterShop0()` | 反射 `typeof(PhaseManager).GetMethod("EnteringShopPhase", NonPublic \| Instance).Invoke(pm, null)` | 进入第 0 家店（不经过 Result→Shop，避免 sessionNum 先 +1） |
| `RecordBoardIds()` | `currentShopItemDeckRef.deck` 逐张 `GetComponent<CardScript>().cardTypeID` | 记录货架 |
| `SimulateCombatSeed()` | `Rng.InitCombat(Rng.ComputeCombatSeed(sessionNum.value))` | 复刻 `GatherDecks` 的 seed 语句；不建 deck |
| `ExitShopAndEnterCombat()` | `pm.ExitingShopPhase(); pm.EnteringCombatPhase();` | 走真实 Shop→Combat 入口；断言 phase/事件 |
| `AdvanceToNextShop()` | `pm.AdvanceFromResultToShop()` | 走真实 Result→Shop；`sessionNum++` + `EnteringShopPhase` + 绑定的 `EnterShop` |
| `BoardSnapshot()` | 返回 `(int session, GamePhase phase, string[] ids, int purse, int deckSize)` | 断言用 |

### 3.4 为什么可以跳过完整战斗

`CombatManager.GatherDecks` 对 Shop 通道的唯一影响就是 `Rng.InitCombat(ComputeCombatSeed(sessionNum))`（CombatManager.cs:317-321）；deck 构建、揭晓、效果链已由 `CombatFlowTests` / `CombatIntegrationTests` / `HeadlessCombatRig` 覆盖。rig 的定位是 phase 边界，不是第二套战斗测试。计划里把这条写成显式假设；如果未来 `GatherDecks` 增加其它 Shop 通道消费，rig 需要同步。

## 4. 测试用例

| ID | 名称 | 断言 | 当前预期 |
|---|---|---|---|
| T1 | `ShopFlow_EnterShop0_AppliesPaydayAndBaseline` | `sessionNum=0`；phase=Shop；货架 3 张；`purse=26`（14+12）；`deckSize=3`；`currentShopItemDeck` 无 null | 绿 |
| T2 | `ShopFlow_AdvanceFromResultToShop_IncrementsSessionAndReentersShop` | `sessionNum=1`；phase=Shop；货架 3 张；`purse=40`（26+14）；`deckSize=4` | 绿 |
| T3 | `ShopFlow_TwoVisits_BoardSequenceMustDiffer` | `RecordBoardIds(0)` 与 `RecordBoardIds(1)` 不相等 | **绿**（按店播种修复后；修复前红，保持红到修复落地） |
| T4 | `ShopFlow_ExitShopAndEnterCombat_SetsPhaseAndRunsListeners` | `ExitingShopPhase` 后 `onExitShopPhase` 计数 +1；`EnteringCombatPhase` 后 phase=Combat、`combatFinished=false`、`onEnterCombatPhase` 计数 +1 | 绿 |

补充（可选，不在第一批）：

- `ShopFlow_TwoVisits_PaydayGrowsByIncomeStep`（session 1 的 payday 14）。
- `ShopFlow_RunEnded_ResetsRun`（需要设置私有 `_isRunEnded`；建议单独拍板，不在本 rig 首批）。
- 用 `PhaseManager.Update()` 驱动 Combat→Result 的完整分支（需要 HP 组合、`resultInfoDisplay`、`CombatManager` 的 rounds/reveals/seed 字段；见 §8）。

## 5. 风险与规避

| 风险 | 规避 |
|---|---|
| `ExitingResultPhase` 对 null `resultInfoDisplay` NRE（PhaseManager.cs:523） | rig 复用 fixture 的 `InfoDisplayer.playerStatusDisplay`（shared dummy TMP）赋给 `resultInfoDisplay`；不挂 Canvas，`ShowStatsPanel` 直接 return |
| EditMode 下 `AddComponent` 不跑 Awake/OnEnable | 手动 `ShopManager.me = mgr`；事件手动 `AddListener`；不要依赖 OnEnable 的 run-start 副作用 |
| 静态单例污染 | TearDown 清 `ShopManager.me` / `ShopStatsManager.Me` / `ServerConfig.Active` / `RunRecorder` / `PlayerIdentity` / `Rng.NewRun`；不创建 `PhaseTransitionDriver` / `ShopChrome` / `ShopSectionPanels` |
| `PhaseTransitionDriver` 配置资产存在时 `Available` 可能为 true | rig 不调 `Request*`；`IsTransitioning` 在 `Me==null` 时 false；`ShopChrome.HideIfActive` 的 `IsTransitioning` 分支不会触发 |
| `ShopManager.shopItemAmount` 在测试新建组件里默认 0 | 显式设 3 |
| `ShopManager.EnterShop` 的 payday/baseline 依赖 | 按 §3.2 建齐 SO；`ApplyHpMaxFromDeck` 用 `CombatManager.Me.ownerPlayerStatusRef`（fixture 已给） |
| `RunRecorder` / `UploadOutbox` / `OpponentDeckCache` / Username 面板副作用 | `ServerConfig.Active=null` + `RunRecorder.ResetForTests()`；`StatsSnapshotUploader.Dirty=false` |
| 随机 run seed 导致复现困难 | 断言全部相对（board 相等/不等、purse 差值）；失败信息带 `Rng.RunSeed` + `sessionNum` |
| T3 修复前红 | 保持红（用户裁决）；按店播种修复后转绿（2026-12-06） |

## 6. 实施步骤（每步一停）

1. 新增 `PhaseFlowTestFixture.cs` + T1；跑 `run_tests` EditMode group `PhaseFlowTests`，确认 total=1 绿。
2. 加 T2 + T4；跑 group，确认 total=3 绿。
3. 加 T3（不做 Ignore）；修复前跑 group 确认 1 failed（bug repro），修复后转绿。
4. 更新 `ShopRngSeedingTests.cs` 的注释，指向 `PhaseFlowTests` 的 T3（seed 层 → phase 层），两 group 一起跑。
5. 若用户同时拍板修 seed：修 `Rng`/`CombatManager` 的 Shop re-seed 语义，去掉 T3 的 Ignore，更新 digest/sim4 基线；该步单独 plan/commit。

## 7. 验收

- EditMode `PhaseFlowTests`：4 total = 4 passed（T3 已随按店播种修复转绿）。
- `ShopRngSeedingTests`：2 total = 2 passed（per-visit 差异 + InitCombat 不重置 Shop）。
- 运行前后 `EditorSceneManager.GetActiveScene().isDirty == false`（rig 用 `NewPreviewScene`）。
- 不跑 PlayMode。
- T3 修复后已绿；失败信息带两家店 cardTypeID 序列 + runSeed。

## 8. 待拍板

1. 首批范围：只做 Shop↔Combat↔Result 的入口/出口（建议），还是把 `PhaseManager.Update()` 的 Combat→Result 结算也纳入（需要 HP/outcome/rounds 字段，成本 +1 步）。
2. T3 的形态：已裁决为红、不做 Ignore；按店播种落地后已转绿（2026-12-06）。
3. 是否加 `Rng.SetRunSeedForTests(int)` 钩子：建议不加；`Rng.NewRun` + 相对断言足够，失败时打印 RunSeed 即可。
4. 修 seed 的排期：已实施（2026-12-06，按店播种）：`Rng.InitShop` / `ShopSeedForSession`，`InitCombat` 不再碰 Shop，`ShopManager.EnterShop` 按店重播。

## 9. 修复落地（2026-12-06）

- `Rng.InitShop(int shopSeed)`：按店重播 Shop；reroll 继续同一流。
- `Rng.ShopSeedForSession(int sessionNumber, int seedOverride)`：override != 0 用 `hash(override, session)`，否则 `ComputeCombatSeed(session)`；`-odseed` 复盘保留逐店差异。
- `Rng.InitCombat` 只重播 Deck/Target；`NewRun` 丢弃上一局 Shop 流；`Channel(Shop)` 冷启动走 `InitShop(ComputeCombatSeed(0))`。
- `ShopManager.EnterShop` 首行 `Rng.InitShop(Rng.ShopSeedForSession(GetSessionNum(), override))`。
- 测试：`ShopRngSeedingTests` 2/2、`PhaseFlowTests` 4/4、`RngDeterminismTests` 绿；PlayMode `shop-board-replay-probe` PASS。
- PlayMode reference: `.agents/skills/unity-playmode-verify/references/shop-board-replay-probe.cs`（T1(bypass)；选敌页需 bypass 或 auto-pick）。
