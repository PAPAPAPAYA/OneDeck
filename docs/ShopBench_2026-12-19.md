# Shop & Save Bench — utility 被动与 meta 胜利结算沙盒（2026-12-19）

状态：**已实现**（Editor-only 纯逻辑 bench + 24 个 EditMode 测试）。点击菜单 `Tools/Benches/Shop & Save Bench` 打开。

## 1. 它是什么

Card Bench 只覆盖「战斗内卡牌效果」；本 bench 补上同一类问题的商店侧与局外结算侧盲区：

- **Utility tab**：给 18 张 `UTILITY_*` 商店被动组一副虚构牌组（可加/减/叠加张数），直接调用 `UtilityShopBonus.Compute`、`UtilityShopBonus` 的派生数值公式、`ShopBoardPipeline.GenerateBoard`，看每次改动后的 `Bonus` 各字段、金币/血量/牌组上限/槽位价/刷新价与一块 seed 固定的商店棋盘。
- **Victory & Save tab**：构造一份 `MetaProgress`（按 meta roster 条目的 tier 滑条），给出 `wins / losses / winTarget / games`，调用真实的 `MetaSettleService.ApplyRunEnd`（内部用 `MetaRollService` 算 XP 与跨档），逐步 `ClaimPick` 领卡包/meta 包，并把进度做成一次 JSON 存档的写入—读回—对比（`MetaProgressStore.OverrideFilePathForTests`，不碰玩家真实存档）。

二者都**不创建场景对象、不进 Play Mode、不读写真实存档/网络**；只调用生产纯逻辑 API，因此结果与运行时同一套算法一致（前提是 bench 输入与当前场景调参一致，见 §4）。

## 2. 文件

| 文件 | 作用 |
|------|------|
| `Assets/Scripts/Editor/ShopBench/ShopBenchCatalog.cs` | 扫描 4.0 池里的 utility 被动（18 张）；读取 `ShopPoolRef.asset`、`MetaConfig.asset`、`ShopRarityWeightRef_0.asset`；`BuildMetaPool()`。首次使用自动加载（`EnsureLoaded`），也可 `Refresh()`。 |
| `Assets/Scripts/Editor/ShopBench/ShopBenchSession.cs` | 纯逻辑状态：`ShopBenchUtilityInputs`、`ShopBenchUtilityState`（`Bonus` / `Numbers` / `Board` / `BuildBoardPreview`）、`ShopBenchMetaState`（`ResetSandbox` / `ApplyRunEnd` / `Claim` / `CurrentRow`）、`ShopBenchSaveBench.RoundTrip`、报告文本生成。 |
| `Assets/Scripts/Editor/ShopBench/ShopBenchWindow.cs` | `EditorWindow`：`Tools/Benches/Shop & Save Bench`，两个 tab，显示/操作上述状态并输出可复制报告。 |
| `Assets/Scripts/Editor/Tests/ShopBenchToolTests.cs` | 24 个 EditMode 测试（见 §6）。 |
| `docs/ShopBench_2026-12-19.md` | 本文档。 |

## 3. 怎么用

### Utility tab
- 左侧列出 18 张 `UTILITY_*`：可 `+1` / `-1` / `Clear`；同一张可叠加多份（`INCOME_1` 两份 → `paydayBonus` 8）。
- Inputs：`Seed`、`SessionNum`、`BoardIndex`、`CombatSlots`、`UtilitySlots`、`MixedPool`、`UtilityBoardChancePercent`、`DeckSizeAtCeiling`、`UpgradeCapAtCeiling`、`ForceRare`，以及 `PayCheckBase`、`HpMaxOg`、`DeckSizeOg`、各 growth/step、`SlotPurchases`、`PaidRerollsThisVisit`、`MetaHpBonus`、`MetaIncomeBonus` 等。
- 结果：`ownedUtilityTypeIds`、`Bonus` 全字段（`paydayBonus` / `extraShopOptions` / `freeRerolls` / `hpMaxBonus` / `extraBoardSlots` / `*ChancePercent` / `boardDiscounts` / `reservedSlots` / `rarityWeightMults`）；派生数值 `Payday / HpMax / DeckSize / UpgradeCap / DeckSlotPrice / UpgradeSlotPrice / RerollPrice`；一块 `ShopBoardPipeline.GenerateBoard` 棋盘（`CardTypeIds`、`IsUtilityBoard`、`PityForced`、`RollOutcomes`），以及整段报告文本（可直接复制发回）。

### Victory & Save tab
- `Seed`（1..N）；roster tier 滑条：`xp` 0..2、`dir` 0..2、`hp` 0..3、`funds` 0..3、`income` 0..3、`refresh` 0..1（cap 来自 `MetaConfig.asset`）。
- `Wins` / `Losses` / `WinTarget` / `Games`（默认 5 / 0 / 5 / 10）→ `ApplyRunEnd`：显示 `xp`、`picksGranted`、`careerXp`、`picksGranted`、`OpenId`、`FirstPickIndex`、`RowWidth`、`Picks`/`CurrentPick`、`AllClaimed`、`PendingSettlement`。
- 每行 offer 列出 Kind / DirectedKind / MetaIds / 具体卡 id；点 `Claim` 调 `MetaSettleService.ClaimPick`。
- `Save Round Trip`：用 `MetaProgressStore.OverrideFilePathForTests` 把当前进度写到 `.agent_workspace/shopbench/meta_progress_roundtrip.json`，`MetaProgressStore.Load()` 读回，`ShopBenchSaveBench.Compare` 对比每个字段后**恢复**之前的 override 与 `PendingSettlement`。报告里给 `Json`、`ReloadMatches`、`Differences`。

> 默认存档路径固定为 `.agent_workspace/shopbench/meta_progress_roundtrip.json`，永不指向 `Application.persistentDataPath/meta_progress.json`（有测试断言）。

## 4. 默认值与来源

`ShopBenchUtilityInputs` 的默认值在 2026-12-19 从 `Assets/Scenes/GameScene.unity` 的 ShopManager 组件抄录（bench 不会挂场景，因此不动态读）：

- `PayCheckBase=12`、`IncomeGrowthPerStep=2`、`SessionsPerIncomeStep=1`
- `HpMaxOg=25`（来自 PlayerStatusRef）、`HpMaxGrowthPerStep=2`、`SessionsPerHpMaxStep=1`
- `DeckSizeOg=2`、`DeckSizeGrowthPerStep=1`、`SessionsPerDeckSizeStep=1`、`DeckSizeCeiling=10`
- `DeckSlotBasePrice=4`、`DeckSlotPriceStep=4`；`UpgradeCapOg=2`、`UpgradeCapGrowthPerStep=1`、`SessionsPerUpgradeCapStep=1`、`UpgradeCapCeiling=10`、`UpgradeSlotBasePrice=4`、`UpgradeSlotPriceStep=2`
- `RerollBasePrice=2`、`RerollPriceStep=1`
- `CombatSlots=3`、`UtilitySlots=3`、`MixedPool=true`、`UtilityBoardChancePercent=10`（session 1 的 `sessionUtilityBoardChances[0]`）
- 基础稀有度权重：`ShopRarityWeightRef_0` = Common 90 / Uncommon 9 / Rare 2
- 牌池：`Assets/SORefs/ShopRefs/ShopPoolRef.asset`（113 张，与 `MetaPoolProvider.Build` 同一副池）；meta 配置：`Assets/SORefs/OuterLoop/MetaConfig.asset`

⚠️ 若以后改 GameScene 的 ShopManager 调参，请同步 `ShopBenchUtilityInputs` 默认值（当前只是「抄录」，没有自动读场景）。

## 5. 已由 bench 验证的行为（与生产代码一致）

- 18 张 utility 全部能被 `ShopBenchCatalog` 扫到，按 `utilityKind` 归类正确（`UTILITY_*` 的 value/value2 与覆盖的 `Bonus` 字段，逐张均有断言）。
- `UtilityShopBonus.Compute` 的 18 类贡献都落到 `Bonus` 的正确字段：收入 +4/张、`OPTION_1` +1 option 且商店棋盘槽 +1、`REROLL_1` +1 免费刷新、`SLOT_U_1/U_2` → 必得/25% Uncommon 保留位、`SLOT_R` → 25% Rare、`WEIGHT_U/R` 倍率 2、`TAG_*` → 保留 tag 位（25%）、`CREATURES_1`/`SPELLS_1` → 25% 波次、`DISCOUNT_1` 50% off@25%、`HALFPRICE_1` 50% off@100%、`ODDS_1` 首板必出 utility、`ODDS_2` 25% utility。
- 全 18 张同时持有：`paydayBonus=4`、`extraShopOptions=1`、`freeRerolls=1`、`extraBoardSlots=1@25`、`creatureWave=25`、`spellWave=25`、`boardDiscounts=2`、`reservedSlots=8`、`rarityWeightMults=2`、`ownedUtilityTypeIds=18`，棋盘从 3 槽涨到 8 张。
- 概率结果可复现：同 seed 同输入 → 同一棋盘；`RollOutcomes` 记录带来源的 `attempted/fired`（如 `RaritySlotR UTILITY_SLOT_R attempted=True fired=False` 在 seed 2）；100% 保证不入 RollOutcomes。
- Meta：`ApplyRunEnd(5W0L, target 5, games 10)` → `xp=5`、`picksGranted=3`、`OpenId=end-10-3`、`FirstPickIndex=1`、第一行 4 个普通槽 + 强制 `xp` meta 包（共 5 offers）；`Claim` 逐次推进 `CurrentPick` 并把卡进 `owned`；`ClaimAll` 后 `PendingSettlement` 清空；meta 包提升 tier（`xp` 1/2）；`(0W5L)` → `xp=0.625`、`picksGranted=0`；`games=9` 不出 meta 包，`games=11` 可出；`RowWidth` 在 games≥8 时 4；同 seed 同行。
- Save：`MetaProgress` 的 `careerXp / picksGranted / owned / metaTiers` 经 JSON round-trip 完全一致（`ReloadMatches=true`，`Differences=[]`；`{"careerXp":5.0,"picksGranted":3,"owned":[...],"metaKeys":["xp"],"metaTiers":[1]}` 等）。

## 6. 测试与验证记录（2026-12-19）

- 新测试 `ShopBenchToolTests`：24/24 通过（EditMode，0.42s）。
- 回归 15 组共 198 个测试：**198 passed, 0 failed**（`ShopBenchToolTests`、`ShopBoardPipelineTests`、`UtilityShopBonusTests`、`MetaSettleServiceTests`、`MetaSettleSessionTests`、`MetaRollServiceTests`、`MetaBonusTests`、`MetaRosterTests`、`MetaTestSandboxTests`、`ShopSettleModeTests`、`ShopSettleAutoTests`、`SettleExitShopRefreshTests`、`ForcedConclusionSettleTests`、`ShopRollOutcomeTests`、`ShopRngSeedingTests`）。
- 首轮 24 个新测试里 2 个失败已修：
  - `AllUtilitiesOwned_AggregatesAllBonusFields`：`ShopBenchCatalog.Utilities` 在没先 `Refresh()` 时是空表（NUnit 字母序该测试排第一）。修复：`ShopBenchCatalog` 加 `EnsureLoaded()` 惰性加载，`Utilities` getter 自动加载；测试里也显式 `Refresh()`。
  - `MetaVictory_ApplyRunEnd_StartsSettlementSession`：首行第一档结算带强制 `xp` meta 包，所以首行是 `RowWidth+1=5` 个 offer（不是 4）。修断言。
- 复跑：`run_tests`（EditMode，`group_names`）两次 → 24/24，然后 15 组 198/198。
- 编译：`refresh_unity`（force/all/compile）+ 等 `ready_for_tools` 后 `Assembly-CSharp-Editor.dll` 时间戳晚于新源文件。

## 7. 边界与未覆盖

- **不覆盖**真实 `ShopManager` 流程（进入商店/购买/出售/刷新/离开/阶段推进/价格扣款/`ShopSettleMode` UI/tween）；本 bench 只调纯逻辑函数，用 `ShopBenchUtilityInputs` 里的数去驱动。
- **不覆盖** `PhaseManager.SettleOuterLoopRunEnd` 的整条链路（它调用 `ApplyRunEnd` 的入参、`RunRecorder`、`MetaStateClient.CommitSettlement` 上传等）；bench 只验 `MetaSettleService` 的纯逻辑段。
- **不覆盖** `MetaCardFaceView`（当时为 `MetaCardFace`）/ 弹窗 / 逐 pick UI、`MetaTestSandbox` 的 sandbox 重定向。
- **不写**网络：不调 `MetaStateClient`，不 commit 服务器；不做真实 `meta_progress.json` 的写盘（只写 `.agent_workspace/shopbench/` 下的 round-trip 文件）。
- 牌池固定为 `ShopPoolRef.asset`（不走 `useUnlockedPool` 的解锁过滤），也不模拟「已购 utility 在商店 offer 里被排除」的完整生成路径（`ShopBoardPipeline` 里 `ownedUtilityTypeIds` 过滤存在但 bench 只把 `Bonus` 送进 `GenerateBoard`，`GenerateBoard` 的 `ownedUtilityTypeIds` 过滤已经生效——这是 bench 未单独断言的点，可后续补）。
- `ShopRarityWeights` 只取 base `ShopRarityWeightRef_0`，不模拟各 session / meta 的 rarity 权重。
- 不是 Play Mode 测试，不验证场景/生命周期、不验证反射之外的 Unity 行为。

## 8. 后续可选

1. 把 `ShopBenchUtilityInputs` 默认值改成从 GameScene 的 ShopManager 实时读（避免抄录漂移）。
2. 加 `ShopSettleMode` 状态机的 Play-mode 冒烟（真的进商店结算 UI，验证 `PendingSettlement` 的展示与 `ClaimPick` 的按钮路径）。
3. 加一张「已拥有 utility → 商店 offer 过滤」断言（`ShopBoardPipeline` 的 `ownedUtilityTypeIds` 过滤分支）。
4. 若要模拟整条 `PhaseManager.SettleOuterLoopRunEnd`：只缺 `RunRecorder`/`MetaStateClient` 的替身，纯逻辑部分本 bench 已可直接复用。

## 9. 首次巡检：用 bench 跑一遍 utility / meta 胜利卡（2026-12-19 晚）

bench 落地后，用同一套 `ShopBenchUtilityState` / `ShopBenchMetaState` API 写了批量巡检脚本（全部在 `.agent_workspace/shopbench/`）：

- `sweep_utility_effect.cs` → `sweep_utility_effect_out.txt`：18 张 utility × 4 种模式（`mixed0`、`splitCombat0`、`splitUtil0`、`mixed1`）× 100 seeds。
- `sweep_meta_effect.cs` → `sweep_meta_effect_out.txt`：XP 三档 × 4 组胜负、跨档 picks、HP / funds / income 三档、定向三档 2000 行分布、refresh 链、单包满级。
- `probe_meta_extra.cs` → `probe_meta_extra_out.txt`：定向概率分槽、强制 XP 包、G12 meta 包占比。
- `probe_utility_extra.cs` → `probe_utility_extra_out.txt`：WEIGHT_U / WEIGHT_R 各 2000 板稀有度分布。

### 9.1 结论

- **Utility 18/18 生效，卡面、`Bonus`、派生数值、棋盘结果一致**；无 error / exception（18 张都 `rollW=1`、不占卡位）。
  - 数值类：`INCOME_1` +4（payday 14→18）；`OPTION_1` 货架 +1（3→4）；`OPTION_P_1` 25% 货架 +1；`REROLL_1` 免费重掷 +1；`SLOT_U_1` 25% 多 1 张 Uncommon / `SLOT_U_2` 必出（100%）；`SLOT_R` 25% Rare；`TAG_AWAKEN/CURSE/REVIVE` 25% 对应 tag 保留位；`CREATURES_1` / `SPELLS_1` 25% 只掷实体 / 现象；`DISCOUNT_1`（25% 概率 1 件半价：1000 次 249 命中，50% off）、`HALFPRICE_1`（必出：1000/1000）；`ODDS_1` 首板必出 1 张 utility、`ODDS_2` 25% 多 1 张 utility；`WEIGHT_U` / `WEIGHT_R` 倍率 2。
  - 权重实测（各 2000 板 = 6000 张）：baseline C .845 / U .141 / R .014；WEIGHT_U .736 / .252 / .013；WEIGHT_R .836 / .138 / .027；两张同时 .730 / .246 / .024 —— 与 90/9/2 乘倍率后的理论占比一致（U≈9→18、R≈2→4）。
  - 全 18 张同持：8 槽（3 + 1 `extraShopOptions` + 25% `extraBoardSlots`）、payday +4、8 个 reserved、2 个 boardDiscount、权重 ×2，与 §5 一致。
  - 附注：split 模式（`splitUtilityCombatBoards=true`，**不是 GameScene 当前默认 false**）下保留位落空会回退为任意 utility（`ShopBoardPipeline.cs:195-201` 已有注释的既有设计），所以 `SLOT_R` 在 `splitUtil0` 强制 utility 板可能落成 Common/Uncommon；默认 mixed 模式下保留位 100% 命中。不是 bug，只是提醒。
- **Meta 胜利升级 6 类 × 14 档按卡面生效**（`MetaSettleService` / `MetaRollService` 纯逻辑段）：
  - XP：tier0/1/2 → 5W0L xp 5 / 7.5 / 10（+50% / 档）；3W2L 1.75 / 2.5 / 3.25；败场不吃倍率（0W5L 恒 0.625），与「胜场经验 +50%」一致。
  - 跨档：5W0L tier0 → 3 picks、tier1 → 4、tier2 → 5；`CumNeed` 1,2,4,6,9,12,16,20。
  - 生命 +2/档 → `ComputeHpMax` 27 / 29 / 31 / 33；起始资金 +2/档（delta 语义：purse 2 / 4 / 6）；收入 +1/档 → payday 14→15/16/17（带 `INCOME_1` 时 18→19/20/21）。
  - 卡包刷新：claim 含 `refresh` 的 meta 包后 `OpenId` `end-11-5` → `end-11-5-r1`、`RowRevision=1`、当前行重掷；claim 完 `AllClaimed=true`、`PendingSettlement=null`。
  - 强制 XP 包：仅 `games==10 && xp tier<1` 时首行多 1 个 `Meta[xp]` 包（首行 5 offers；xp tier≥1 或 games=11 时回到 4）✓。
  - meta 包：G12 的 8000 个 offer 里 Meta 798 个（≈10%/槽，`metaChancePerSlot=0.10`）✓；`RollMetaPack` 按 roster 配置顺序取未满 cap 的前 2 个（xp → dir → …）✓；全部满 cap → 空包。
  - `MetaPoolOpen`：games=9 无 meta 包、games=11 有 ✓。

### 9.2 「定向强化」概率偏差（已修 2026-12-20，方案 A 条件概率）

1. **「定向强化」第 2 档（p=1.0）在 gold 生效后与第 1 档完全等价。**
   `Assets/Scripts/Managers/MetaRollService.cs:195-203`：
   - `float gold = GoldLive(...) ? cfg.goldChance : 0f;`（0.13）
   - `float directed = Mathf.Min(DirectedP(progress, cfg), 1f - gold);`
   - `if (r < gold + directed)`
   因为 `1f - gold = 0.87` 把 p 夹住：tier1 的 p=0.875 和 tier2 的 p=1.0 都变成 0.87。`games=5` 各 2000 行实测：tier1 `Dir 5293 / Gold 707 / Mixed 0`，tier2 **完全相同**（tier0 为 4572 / 718 / 710）。而设计（`docs/OuterLoop_Design_Of_Record.md` §4.6 第 7 条）写 "p … capped at 1.0"，卡面写「定向包概率 +12.5%」→ 第 2 档在 gold 还 live 时没有收益。
   作为对照：无 gold（`games=1`）时三档占比 .750 / .881 / 1.000，正常。
   可能修法（供参考）：把 gold 与 directed 做独立判定（先 gold，未中再 `rand < p`）；或把 cap 改成 `goldUsed ? 1f : 1f - gold`；同时把 `DirectedP` 的 cap 与卡面文案对齐（0.87 或 1.0）。
2. **gold 用掉后，剩余槽的 gold 概率带被算进 directed。**
   同一处 `r < gold + directed` 始终用 `cfg.goldChance`（gold 已出后也一样）→ 首槽 directed 概率 .750、之后约 .77（分槽 3000 行：slot0 .750 / slot1 .768 / slot2 .769；整体 .762，理论设计值 .75）。影响轻微（定向 +1.2pp、mixed −1.2pp），但与「每个 offer：gold 概率 q，否则 directed 概率 p，否则 mixed」的写法有出入；和上一条同源，修法同上。

**修复（2026-12-20，方案 A「条件概率」，见 `plans/plan-directed-upgrade-probability-fix-2026-12-20.md`）**：
`MetaRollService.RollRow` 改为「先判 gold(q)，未中 gold 的余量里以 p 判 directed，其余 mixed」——
`goldLive`/`gold` 只在 gold 尚可出时生效，并取 `u = (r − gold) / (1 − gold)` 对非 gold 余量归一；
`DirectedP` 仍 .75 / .875 / 1.0。实测（games=5 各 2000 行）：tier0 `Dir 3983 / Gold 682 / Mixed 1335`（.664 / .114 / .222）、
tier1 `4618 / 723 / 659`（.770 / .120 / .110）、tier2 `5293 / 707 / 0`（.882 / .118 / 0）；games=1 仍 .750 / .881 / 1.000；
tier0 分槽 .652 / .666 / .678（0.75→0.77 的 gold 段泄漏消失）。
新增 `MetaRollServiceTests.DirectedUpgrade_RaisesTheRolledShare_OnEveryTier_WhenGoldIsLive` 与
`DirectedUpgrade_MatchesP_WhenGoldIsNotLive`：`MetaRollServiceTests` 16/16、16 组回归 205/205 通过。
代价：tier0 / tier1 的定向占比各降约 10pp、mixed 相应上升 → 经济/毕业模拟需在新分布下重测（上面的实测是修前基线）。

### 9.3 未覆盖 / 备注

- 以上是纯逻辑段（`UtilityShopBonus` / `ShopBoardPipeline` / `MetaRollService` / `MetaSettleService`）的 bench 结果；`ShopManager` 实际 `ApplyBoardDiscount` 选中的具体商品、商店/结算 UI、整条 `PhaseManager.SettleOuterLoopRunEnd` 仍不在 bench 范围（见 §7）。
- 巡检脚本是临时 `execute_code` C# 文本，只写在 `.agent_workspace/shopbench/`；本轮没有改任何生产代码、测试或 prefab。（2026-12-20 的定向概率修复见 §9.2。）
