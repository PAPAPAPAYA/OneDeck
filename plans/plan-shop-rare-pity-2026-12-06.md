# 稀有保底（Rare Pity）— 修改方案

> Status: implemented
> Evidence: 5a55f9f0 (RarePityCounter + forceRare in ShopBoardPipeline; targeted and shop tests green)

原状态：已实施（2026-12-06）。权重 2/4/5 已改（资产）；保底 = **自适应 N**（base 8 + 2×rareOfferBoards）、替换最后通用槽、无 board 0 保底、双保险重置、无 UI。目标组 57/57 绿；周边商店回归 34/34（合计 91/91）。

## 1. 背景与已落地权重

- `ShopRarityWeightRef_0/1/2` 的 Rare 权重已从 1/3/5 改为 **2/4/5**（C/U 不变：90/9、75/22、60/35）。
- 按实际池（32 Common + 56 Uncommon + 25 Rare，3 张计量卡 ×1.5 权重）折算每槽：
	- S0-1：C 84.5% / U 14.1% / **R 1.40%**
	- S2-3：C 65.4% / U 32.0% / **R 2.60%**
	- S4+：C 49.1% / U 47.9% / **R 3.05%**
- 一局 6 店 × 3 板 × 3 槽的基线：**E≈1.25 张 rare，P(整局 0 张)≈28%**（重掷会增加板数，E 更高）。
- 权重解决「平均供给」，但解决不了「连续 10 板一张没有」的尾部；保底是 floor，不是主供给。

## 2. 目标与非目标

- 目标：run 内连续 N 个货架代（board generation）没有 rare offer 时，强制下一板出 1 张 rare；N 随 rare offer 递增（自适应），避免一局总量过高；不增加板子总张数；不改变 rare 价格/权重。
- 非目标：按玩家已有轴定向出「桥」卡（那是 bridge 通道，另案）；UI 保底提示；修改癫狂/迭代的机制；PlayMode UI 动效。

## 3. 现状事实（已核，2026-12-06 按店播种后）

- 货架生成唯一入口：`ShopManager.GenerateShopItems()`（`ShopManager.cs:452`），`EnterShop()`（:387）与 `Reroll()` 都调用它；`_boardsGeneratedThisVisit` 是**每店**计数，`ResetVisitCounters()`（:620）在进店清零。
- 管线：`ShopBoardPipeline.GenerateBoard(...)`（`ShopBoardPipeline.cs:60`）先跑通用槽（:128-132，`RollWeighted`），再追加 reserved slots（:141-189）；`BoardResult.cards` 最终包含两类。
- 权重：`ShopManager.WeightOf`（:462-471）= 会话表 × `shopRollWeightMultiplier` × utility mult；reserved 的 `RollReservedCandidate`（:353）绕过权重、在候选里均匀抽。
- Shop RNG 已按店播种（`Rng.InitShop` / `ShopSeedForSession`），reroll 继续同一流；保底判定是**确定性 run 状态**，不消耗 RNG 决策。
- `PhaseManager.ResetRun()`（:340）是 run 结束/重开的重置点；`ShopManager.me` 在该点可用（场景单例）。

## 4. 设计

### 4.1 计数器（自适应 N）

- 单位：**board generation**（进店首板 + 每次重掷各算一代），不是单槽。
- 作用域：**run 内持久**（跨店）；`ResetRun` 清零。
- 两个 run 状态：`_consecutiveBoardsWithoutRare`（连续无 rare 的板数）与 `_rareOfferBoardsThisRun`（出现过 rare 的板数，每板最多 +1；natural/reserved/forced 都算）。
- 有效阈值：`effectiveN = rarePityAfterBoards + rarePityEscalationPerRareOffer × _rareOfferBoardsThisRun`。
- 触发：生成下一板前若 `_consecutiveBoardsWithoutRare >= effectiveN`，本板强制 1 张 rare；该板若仍没有 rare（池里没有候选），计数继续累加，下一板再试，不增加 escalation（玩家没拿到 rare）。
- 清除/升级：本板任意来源出现 rare（通用槽或 reserved）→ `_consecutiveBoardsWithoutRare = 0` 且 `_rareOfferBoardsThisRun++`。购买不算，offer 即计数；同板双 rare 只算 1 次 offer。
- 默认值：`rarePityAfterBoards = 8`；`rarePityEscalationPerRareOffer = 2`（0 = 固定 N）；两者 Inspector 可调，无上限。
- 语义：连续 8 板无 rare 后第 9 板强制；之后每出现 1 板 rare，阈值 +2（8 → 10 → 12 …）。零 rare 的 run 仍会在第 9 板拿到第一张；幸运 run 的保底自动后移，不会一局堆太多。

### 4.2 放置方式

- 已定（2026-12-06）：替换最后一个通用槽；board 0 不额外保 1 张 rare。

- **替换最后一个通用槽**，不追加。reserved slot 的「追加不挤占」是付费 utility 的权益；全局保底若追加，等于每次触发白送第 4 张，整店价值被抬高。
- 通用槽数 = 0 的退化配置：跳过（保持计数），不追加；正常配置 3 槽。
- 若本板前面的通用槽已经出了 rare：不强制；最后一个槽按正常权重 roll。
- reserved 在通用槽之后追加；若 forced rare + reserved rare 同板出现两张，接受（罕见），计数归零。

### 4.3 候选

- 从**已过 wave filter 的通用池**里筛 `CardScript.rarity == Rare`，均匀抽一张（`rng.Next(count)`），绕过权重；与 reserved 的语义一致。
- 该池没有 rare（例如生物潮里没有 rare 生物）→ 本板不强制，最后一个槽回退正常 `RollWeighted`，计数保留。
- 候选包含 utility rare（癫狂）与所有普通 rare；不做「排除已拥有」的特判（rare 不是 own-once）。

### 4.4 RNG 与确定性

- 触发是确定性状态判定，不抽 RNG；触发时最后一个槽的 `RollWeighted`（一次 `NextDouble`）被替换为候选抽取（一次 `rng.Next(count)`）。
- 因此触发板的 Shop 流与未触发板不同；同一店后续 reroll 会位移。按店播种已把影响限制在该店；`-odseed` 复盘同样确定性。
- 旧 digest / 商店快照与新版本不可比（与按店播种同一条边界）。

### 4.5 配置与重置

- `ShopManager.rarePityAfterBoards`（int，默认 8，0=off）。
- `ShopManager.rarePityEscalationPerRareOffer`（int，默认 2；0 = 固定 N）。
- `ShopManager.ResetRunScopedState()`：清零两个计数；`PhaseManager.ResetRun()` 调用 `ShopManager.me?.ResetRunScopedState()`。
- 兜底：`EnterShop()` 在 `GetSessionNum() == 0` 时也清零（双保险，用户裁决 2026-12-06）。

## 5. 数值预期（2/4/5 + 保底）

按 6 店 × 3 板 × 3 槽、无额外重掷的基线模拟（重掷会增加板数，实际触发更早）。自适应策略 = **任意一板出现 rare 即 escalation**（natural/reserved/forced 都算）：

| 方案 | E（张/局） | P0 | 备注 |
|---|---|---|---|
| 仅权重 2/4/5 | 1.25 | 28% | 无保底 |
| 固定 N=8（step 0） | 2.37 | 0% | 每局多为 2-3 张 |
| 自适应 base8 + step1 | 2.03 | 0% | 轻度递增 |
| **自适应 base8 + step2（建议）** | **1.98** | **0%** | 1/2/3/4 张分布 ≈ 32/44/18/4% |
| 自适应 base8 + step4 | 1.92 | 0% | 边际收益小 |

- 递增放在「任意 rare offer」而不是「仅触发后」：natural rare 也说明本局不缺 rare，保底应自动后移；仅按触发递增时 step2 的 E≈2.06，控制力更弱。
- 第一张强制仍落在约第 2-3 家店（8 板）；前期供给靠权重 1.40%/槽。
- board 0 不额外保底（用户裁决）；若以后要「第 1-2 家店一定有」，再加首板 one-shot，不要靠降低 base N。
- 建议 **base 8 + step 2**：零 rare 尾部压到 0，同时把一局期望从固定 N=8 的 2.37 降到 ~1.98。

## 6. 代码改动清单

	- 新增 `Assets/Scripts/Managers/RarePityCounter.cs`（纯类，无 MonoBehaviour）：`ShouldForce(int baseThreshold, int escalationPerOffer)` + `Observe(bool hasRare)` + `Reset()`；内部维护 `_since` 与 `_rareOfferBoards`；便于 EditMode 单测。
- `ShopBoardPipeline.cs`：
	- `GenerateBoard(..., bool upgradeCapAtCeiling = false, bool forceRare = false)` 追加尾参（保持所有旧 positional 调用可编译）。
	- 通用槽循环：最后一个槽且 `forceRare` 且前面无 rare → `RollRareCandidate(genericPool, rng)`；无候选回退 `RollWeighted`。
	- `BoardResult` 增 `public bool pityForced;`（测试/日志用）。
	- 新增 `RollRareCandidate`（筛 `rarity == Rare`，均匀 `rng.Next`）。
- `ShopManager.cs`：
	- `public int rarePityAfterBoards = 8;` + `public int rarePityEscalationPerRareOffer = 2;` + `private readonly RarePityCounter _rarePity = new RarePityCounter();`
	- `GenerateShopItems`：`bool forceRare = _rarePity.ShouldForce(rarePityAfterBoards, rarePityEscalationPerRareOffer);` 传给管线；生成后 `_rarePity.Observe(board.cards.Any(rare))`。
	- `ResetRunScopedState()`；`EnterShop` session 0 清零；`PhaseManager.ResetRun` 调用。
	- 日志：`[ShopPity] force=... since=... board=[...]`（`TestManager.Log`，已登记 ShopFlow 路由）。
- `PhaseManager.cs`：`ResetRun` 加 `ShopManager.me?.ResetRunScopedState();`（空安全）。
- 测试：
	- `ShopBoardPipelineTests`：force 替换最后一个通用槽 / 无候选跳过 / 前面已有 rare 不强制 / wave 过滤后无 rare 跳过 / 板子张数不变。
	- 新 `RarePityCounterTests`：自适应阈值、清零、0=off、同板双 rare 只 +1。
	- `PhaseFlowTests`（可选）：用 fixture 直接 `EnterShop` + 反射调 `GenerateShopItems` 8 次，第 9 次 `pityForced`；或用 PlayMode probe。
- 文档：`docs/GameRules.md §Guaranteed Slots` 增「Rare pity」小节；`docs/ShopSystems.md` 管线段落把「no cadence/pity」改成「reserved 无 pity；global rare pity 见 plan」；本 plan 状态。

## 7. 测试用例（明细）

| ID | 用例 | 断言 |
|---|---|---|
| P1 | `Pity_ForceRare_ReplacesLastGenericSlot` | `forceRare=true`，通用槽 3，池含 rare；cards.Count 仍 3；最后一张 `rarity==Rare`；`pityForced==true` |
| P2 | `Pity_NoRareCandidate_Skips` | 池无 rare，`forceRare=true`；cards.Count 3；`pityForced==false`；无异常 |
| P3 | `Pity_BoardAlreadyHasRare_NoForce` | 池全是 rare 或种子使前面的槽出 rare；`pityForced==false`；cards.Count 3 |
| P4 | `Pity_WaveFilteredPool_NoRare` | 生物潮 + 池里 rare 全是现象；强制槽回退正常 roll；`pityForced==false` |
| P5 | `Counter_AdaptiveThreshold` | base8/step2：8 次 `Observe(false)` → force；`Observe(true)` 后阈值 10；再 10 次 false → force；`Reset()` 回 base；base 0 恒 false |
| P5b | `Observe_FailedForceDoesNotEscalate` | 8 次 no-rare → force；forced 失败 `Observe(false)` → since 9、offers 0、下次仍 force；同板双 rare 由 ShopManager 每板一次 `Observe` 保证 |
| P6 | `ShopFlow_PityFiresAfterNBoards`（可选） | fixture 连续生成 9 板；第 9 板 `pityForced`；中间出 rare 则 since 归零且 escalation +1 |

## 8. 风险与规避

| 风险 | 规避 |
|---|---|
| 触发时 RNG 流位移 | 按店播种已隔离到该店；测试/digest 按「新基线」；`-odseed` 同样确定性 |
| reserved + forced 双 rare | 罕见；接受并计数归零；若不允许，可在 reserved 生成后判定并撤掉 forced（复杂，不建议） |
| 池里没有 rare（wave 过滤/池耗尽） | 跳过本板、保留计数；下一板再试 |
| 阈值 0 被误当「每板必出」 | 0 = 关闭；Inspector tooltip 写清 |
| `ShopBoardPipeline` 旧 positional 调用 | 尾参默认 false；所有旧调用不变 |
| 文档仍写「no pity」 | 同提交更新 GameRules / ShopSystems |
| 与癫狂 25% R 槽叠加 | 两者都算 rare offer；癫狂命中会清零计数，不会额外加保底 |
| 自适应在高 rare 局把阈值推高 | 接受：natural rare 已满足供给；v1 不封顶；若担心可另案加 `maxGap` |
| forced 失败（池无 rare）被误算 escalation | `Observe` 只看 board 是否有 rare；失败不加 offer |
| 同板双 rare 重复 escalation | `_rareOfferBoards` 每板最多 +1 |

## 9. 实施步骤（每步一停）

1. 新增 `RarePityCounter.cs` + `RarePityCounterTests.cs`；跑 EditMode 该组。
2. `ShopBoardPipeline` 加 `forceRare` + `RollRareCandidate` + `BoardResult.pityForced`；加 P1-P4；跑 `ShopBoardPipelineTests`。
3. `ShopManager` 接计数器 + `rarePityAfterBoards` + `ResetRunScopedState`；`PhaseManager.ResetRun` 接线；跑 `PhaseFlowTests`（或新增 P6）。
4. 文档 + 日志；跑目标组 + `RngDeterminismTests`（确认不碰 Deck/Target）。
5. 可选 PlayMode：连续 reroll/进店观察第 9 板强制；用 `unity-playmode-verify` 的 shop 域探针。
6. 生产代码改动只在用户说「修改代码」后开始；本 plan 当前只含权重已改。

## 10. 已定 / 待定

已定（2026-12-06 用户裁决）：

1. N 自适应：base 8 + 2 × rareOfferBoards；任意 rare offer 递增；没有上限。
2. 替换最后一个通用槽，不追加。
3. board 0 不额外保底。
4. 重置双保险：`PhaseManager.ResetRun` + `EnterShop(session 0)`。
5. v1 不做保底提示。

待定/可调：

1. `rarePityEscalationPerRareOffer` 默认 2；嫌后期保底太稀可调 1，嫌一局太多可调 3-4（Inspector 值，不改代码）。
2. 是否加 `maxGap` 上限——建议 v1 不加，先看实际体感。

## 11. 实施记录（2026-12-06）

- 新增 `Assets/Scripts/Managers/RarePityCounter.cs`：`ShouldForce(base, step)` / `Observe(hasRare)` / `Reset()`。
- `ShopBoardPipeline.GenerateBoard(..., forceRare=false)`：最后一个通用槽替换为均匀 rare（`RollRareCandidate`，走 wave 过滤后的池）；`BoardResult.pityForced`；无候选回退正常 roll。
- `ShopManager`：`rarePityAfterBoards=8`、`rarePityEscalationPerRareOffer=2`、`_rarePity`；`GenerateShopItems` 决策/观察/`[ShopPity]` 日志；`ResetRunScopedState`；`EnterShop(session 0)` 兜底。
- `PhaseManager.ResetRun` 调 `ShopManager.me?.ResetRunScopedState()`。
- 测试：`RarePityCounterTests` 6/6、`ShopBoardPipelineTests` 44/44（含 P1-P4）、`PhaseFlowTests` 5/5（含 P6）、`ShopRngSeedingTests` 2/2；合并 57/57。
- 周边商店回归：`RerollPriceEscalationTests` / `ShopRollOutcomeTests` / `ShopStatsManagerTests` / `DeckSlotMeterTests` / `UpgradeCapMeterTests` / `HpMaxMeterTests` 34/34。
- 文档：GameRules `Rare Pity` 节、ShopSystems pipeline 条目。
