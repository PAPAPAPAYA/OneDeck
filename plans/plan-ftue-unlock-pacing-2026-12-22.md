# FTUE 胜率带、固定解锁门控与局外卡包节奏方案

> Status: implemented
> Evidence: 647bb39f, f627a614 (FTUE unlock pacing; Play walkthrough 43/43 checks)
> Regression: 0/3 closed; editmode-pending: RC-20261226-row210, RC-20261226-row212, RC-20261226-row213

- 日期：2026-12-22
- 原状态：**已实施（2026-12-26）**：客户端代码、配置资产、本地持久化与埋点均已落地；2026-12-26 补加**每次结算投放上限 `fixedUnlockOfferCap = 3`**（见 §2.1 第 2 条）。验证：EditMode 全量 **1407 总 = 1406 通过 / 0 失败 / 1 既有 skipped**（含 3 个投放上限新测试全过）；Play Mode 行为走查 43/43 通过，`OuterLoopMatrixProbe` **80/80 通过**、`OuterLoopRevealProbe` **22/22 通过**（`OLR-2d` 期望宽度已对齐 `MetaCardParent` 预制体实测面宽 × 缩放比），Result→Shop T1 按钮回调落店与进结算验证通过，G20 投放上限沙盒 Play 11/11 通过（真实 `meta_progress.json` 与 `GameScene.unity` SHA 全程不变）。仅保留人类真实鼠标点击/滚轮/肉眼观察 T1。**例外与保留项**：§2.4 旧存档回填经用户 2026-12-26 拍板**取消不实现**；§4 的 95% 胜率目标受线上幽灵池供给限制（见 §4.5 实测），先看 `meta_pacing_log.jsonl` 实测胜率再校准供给。失败补偿维持仅记录
- 取代：`plans/plan-meta-fixed-unlock-cards-2026-12-21.md` 中「固定解锁的数值按 G（累计局数）自动生效，翻牌只记已获得」的口径；其余内容仍有效
- 相关：`docs/OuterLoop_Design_Of_Record.md`（局外设计基准与决策日志）
- 范围：账号前 3 局的匹配胜率带、固定解锁的生效时机、定向强化卡包的概率、首局经验与卡包数量

## 0. 决策摘要

| # | 议题 | 结论 | 状态 |
|---|------|------|------|
| 1 | 固定解锁生效时机 | 改为「领取后才生效」：到期（G）只决定结算里展示哪些牌；所有数值与卡池判定只读已领取集合 `fixedUnlocks`。结算内的随机判定用该次结算开始时的快照，翻牌不追溯已生成的行 | **已实施**（2026-12-26；旧档回填已取消） |
| 2 | 定向强化卡包概率 | 基础 .30、每级定向升级 +.10、封顶 .50（即 .30 / .40 / .50）；「金色卡包已生效后按非金卡剩余概率条件抽取」的现有语义不变 | **已实施**（2026-12-26，`.30/.40/.50`） |
| 3 | FTUE 匹配胜率带 | 账号第 1~3 局目标期望胜率 95%；第 4~6 局用 4 局线性退坡回既有难度曲线，第 7 局起完全沿用既有曲线（70% 起逐场降到 45%） | **已实施**（偏移曲线 + 3a 最弱候选策略 + 埋点）；**95% 实际/期望胜率受线上供给限制，待校准** |
| 4 | 首局经验与卡包 | 只改 `gradeOverflow` 2 → 1（超额评分倍率）：首局 4-0 得 4 XP，跨 1 / 2 / 4 三档，给 3 个卡包（6 张）；100% 胜率落在 2~3 包目标内 | **已实施**（`gradeOverflow = 1.0`） |
| 5 | 单局卡包上限 / 溢出欠账 | 不采用单局封顶或欠账台账 | **已拒绝**（2026-12-22） |
| 6 | 失败补偿 | 认可方向，但本期不启用，只记录为备选 | 仅记录，不实施 |

## 1. 现状与问题

### 1.1 结算流程

每局结束后 `PhaseManager.SettleOuterLoopRunEnd` 调用 `MetaSettleService.ApplyRunEnd`：结算经验、累计局数、应得卡包数，并预生成所有卡包行；有结算 UI 时进入 `MetaSettleSession` 由玩家逐张翻牌，自动领取（无 UI / 自动模式）时直接标已领取。

### 1.2 固定解锁现状

`MetaFixedUnlockCatalog.All` 有 13 张固定解锁牌，每张有 `Id` 与 `Games`（到期局数）。`progress.fixedUnlocks` 记录「已经领取」。`MetaFixedUnlockCatalog.Due(games, obtained)` 只返回「到期且未领取」的牌，用于结算展示。

但当前所有数值 / 卡池判定都直接读 `games`（累计已完成局数，`concludedRuns`）与配置里的到期局数比较，**不看 `fixedUnlocks`**。因此：

- 累计局数一到，定向卡包概率、金卡、槽位、上限、行宽、局型、升级卡包、经验增益立刻生效，哪怕对应的固定解锁牌还在结算界面里没翻。
- 首次结算的卡包行就能吃到本局结算才解锁的定向卡包：G1 的定向包在实际体验里等于「第一局结算直接开始出」。
- `MetaFixedUnlockCatalog` 的注释和既有设计基准仍写着「数值照旧自动生效；翻牌只负责展示与记已获得」，与用户 2026-12-22 的决定相反，需要改口径。

### 1.3 定向包概率现状

`MetaRollService.DirectedP(progress, cfg) = min(directedCap, directedChance + directedPerTier * MetaTier("dir"))`，默认 `.75 + .125 * tier`，上限 1.0。升级到 1 / 2 级后分别为 87.5% / 100%。而且它是**条件概率**：金卡包已生效时，先按 13% 抽金卡，未被抽成金卡的槽再以 p 抽定向；金卡抽过后同一行余下槽按原始 p。加上一行 3~4 个槽，改前几乎是「每行至少一个定向包」。

### 1.4 首局经验现状

`MetaRollService.RunXp`：

`xp = 胜场 × winXp × 经验倍率 + 负场 × lossXp`，其中经验倍率 = `1 + xpPerTierBonus × MetaTier("xp")`；胜场 1、负场 0.25；`wins >= target+2` 乘 `gradeOverflow`（默认 2），`wins >= target` 乘 `gradeOnTarget`（1），否则乘 `gradeBelow`（0.5）。

累计门槛 `CumNeed(n)` 由 `Need(n) = 1 + floor(0.5 * (n-1))` 累加：1 / 2 / 4 / 6 / 9 / 12 / 16 / 20 / 25 / 30 …。首局 4 战 / 目标 2 胜，4-0 得 `4 × 2 = 8 XP`，一次跨过 1、2、4、6 四档 → 4 个卡包（8 张），正好是用户说的「第一局解锁太多卡片」。

## 2. 固定解锁：到期（G）只负责展示，领取后才生效

### 2.1 规则

1. `G = progress.concludedRuns` 保留为累计局数与到期表依据，也继续作为 FTUE 的账号局序号来源；但它**不再**作为任何数值门槛。
2. 到期集合 `due(G) = { d | d.Games <= G 且 d.Id 不在 progress.fixedUnlocks }`：只决定本次结算展示哪些可翻的固定解锁牌，以及未领取提示。**每次结算投放上限（2026-12-26 用户拍板新增）**：`BeginSession` 取 `MetaFixedUnlockCatalog.Due(games, obtained, cfg.fixedUnlockOfferCap)`（`MetaConfigSO.fixedUnlockOfferCap` 默认 **3**，代码与 `MetaConfig.asset` 同步，`<= 0` 表示不限），按目录 `All` 顺序先过滤已领取再截取前 N 张。未投放 / 未翻的档位因仍未进入 `fixedUnlocks` 而自动留在下一次结算的 `Due` 前部，**不需要欠账台账**。注意区分：`autoClaim = true` 无 UI 直领路径**不受此上限约束**（仍把全部 `Due` 记为已获得，避免无后续结算可翻导致永久漏领）。
3. 生效集合 `active = progress.fixedUnlocks`（与目录取交集）：**唯一**的数值 / 卡池 / 局型判定依据。
4. 玩家点击翻牌（`MarkFixedUnlockObtained`）后，id 进入 `progress.fixedUnlocks` 并照旧保存 / 同步。理论上领取即生效，但本次结算的卡包行已经在结算开始时全部生成，所以：
	- 本次结算已生成的行（含尚待翻的卡包）不回改；
	- 本次结算内再刷新行时，仍用本次结算开始时的快照；
	- 下一次结算（及下一局运行时的局型 / 槽位 / 上限读取）使用已包含该 id 的集合。
5. 自动领取路径（`autoClaim = true`）必须与手动翻牌语义一致：**先取快照，再把到期牌记为已获得，最后生成卡包行**。现在 `ApplyRunEnd` 的自动路径是先 `fixedUnlocks.Add` 再 `RollRow`，直接沿用会让本局结算仍然提前生效，是实现时最容易踩的点。
6. 未领取但到期的牌在 UI 中只能展示为「待领取」，不能用它预告「下一包概率 / 新局型已生效」；已领取后才显示为生效。

### 2.2 所有数值门槛改为读已获得

| 数值效果 | 现读取点 | 现判定 | 新判定（全部改读已获得集合） |
|----------|----------|--------|------------------------------|
| 定向强化卡包 | `MetaRollService.RollRow` 内 | `games >= cfg.directedFromGame` | `fixed_g1_directed_packs` 已获得（结算快照） |
| 金色卡包 | `MetaRollService.GoldLive` | `games >= cfg.goldFromGame` | `fixed_g2_gold_pack` 已获得（结算快照） |
| 卡包行宽 3 → 4 | `MetaRollService.RowWidth` | `games >= cfg.wideRowFromGame` | `fixed_g8_row_width` 已获得（结算快照） |
| 升级卡包进入卡池 | `MetaRollService.MetaPoolOpen` | `games > cfg.metaPoolFromGame` | `fixed_g11_meta_pool` 已获得（结算快照） |
| 局型（4 战/目标 2 → 7/4 → 10/6） | `PhaseManager.RunTier / BattlesForRun / WinTargetForRun` | `concludedRuns` 对比 `runTierStartGames` | `fixed_g4_run_shape` / `fixed_g8_run_shape` 已获得 |
| 槽位赠送 | `PhaseManager.SlotGrantBonus` → `UtilityShopBonus.MilestoneBonus` | `GamesForCurrentRun()` 对比 `runTierStartGames` | 已获得的 `fixed_g4_slots` / `fixed_g8_slots` 数量 |
| 牌组 / 升级上限 | `PhaseManager.SlotCeilingBonus` | `GamesForCurrentRun()` 对比 `slotCeilingGames` | 已获得的 `fixed_g4_ceilings` / `fixed_g6_ceilings` / `fixed_g10_ceilings` / `fixed_g20_ceilings` 数量 |
| 胜场经验 +50% | `MetaSettleService.ApplyRunEnd` | `games >= XpGainGrantGames` 即送 `xp` 级 | 获得 `fixed_g10_xp_gain` 时授予 `xp` 级（`MetaTier("xp") < 1` 才加，幂等）；只影响之后的结算经验 |

说明：

- `fixed_g10_xp_gain` 的授予应从 `games >= 10` 守卫挪到「获得该 id」的事件 / 结算后同步；当前局 `RunXp` 已经在结算开始时算完，所以本次经验不会被追溯加成，下一次结算的 `RunXp` 读到 `MetaTier("xp") == 1` 才乘 1.5。
- 配置的 `*FromGame`、`runTierStartGames`、`slotCeilingGames` 可保留为目录 `Games` 的对照元数据 / 测试断言；运行期数值逻辑不再按它们判定。
- `GoldLive` 原有「池内仍有可报价的金卡候选」这一前置条件保留；表中只把局数门槛替换为已获得判定，其余可用性过滤不动。

### 2.3 实现约束（建议形态，实现时可调整命名）

- 在 `MetaFixedUnlockCatalog`（或一个紧邻的纯查询类）提供 `IsActive(id, obtained)`、`ActiveTier(obtained)`、`CountActive(ids, obtained)` 这类无副作用查询；所有读取点共用，不在各 Manager 各写一套 id 字符串判断。
- 结算开始时捕获不可变生效快照，例如 `MetaActiveSnapshot.Capture(progress.fixedUnlocks)`，并让 `RollRow` / `RowWidth` / `GoldLive` / `MetaPoolOpen` / `DirectedP` 都接收它，而不是在行生成循环里读会被翻牌改写的实时集合。`MetaSettleSession` 保存同一份快照，后续「换一换」行（`RowRevision`）也用它。
- 快照时机：`ApplyRunEnd` 一进入就捕获；手动路径存入 `BeginSession`；自动路径在把 `Due` 写入 `progress.fixedUnlocks` 之前捕获。`MarkFixedUnlockObtained` 只改存档集合，不回写快照。
- 运行期读取（局型、槽位、上限、经验倍率）发生在结算结束后的下一次进入，直接读已获得集合即可，不需要另外传快照。

### 2.4 旧存档迁移（**已取消回填**，2026-12-26 用户拍板）

- 原方案曾设计「首次加载时把 `Games <= concludedRuns` 的 id 一次性回填进 `fixedUnlocks`」，防止老玩家已随 G 生效的档位突然失效。**用户 2026-12-26 拍板取消回填**（测试 `OldSave_BackfillCancelled_FixedUnlocksStayEmpty_AndDueStillListsAllReachedRungs` 专门锁定 `fixedUnlocks` 保持原集合、不被按 G 灌入）。
- 实际表现：老存档里尚未出现在 `fixedUnlocks` 中的到期档位先回到初始数值形态，并在下一次结算的 `Due(G, obtained)` 中作为固定解锁牌**全部列出待领取**（玩家翻牌后重新生效）。已领取过的 `fixedUnlocks` 原样保留。
- 跨设备一致性：云端 `player_fixed_unlocks` 合并仍为**已知 id 并集**（`MetaStateClient.Merge` 忽略未知 id，按 MAX 合并 `concludedRuns`）。由于数值只读 `fixedUnlocks` 而不读 `concludedRuns`，两台设备对已领取集合得到相同数值；未领取牌也只取决于各自本地是否已翻牌领取（任一台领取后上传，另一台拉取并集后即两边同步生效）。

### 2.5 验收

1. 新账号第一局结算：`active` 为空；不出现定向 / 金卡 / 行宽 4 / 升级卡包 / 新局型；结算里只展示 G1 待领取牌。翻牌或自动领取后，本次结算已经生成的行不变；下一次结算才开始有定向卡包概率。
2. `autoClaim = true` 与逐张手动翻牌：相同初始进度、相同种子下，本次结算的行完全一致（证明快照取在标记领取之前）。
3. 数据集测试：`concludedRuns = 20`、`fixedUnlocks = 空` 时，所有数值调用点都给出初始形态（4 战 / 目标 2、无槽位赠送、无上限加成、无金卡、无定向、无升级卡池、无经验倍率）。
4. 老存档回填只执行一次，结果等于「目录中 Games ≤ 旧 concludedRuns」；已有 `fixedUnlocks` 不丢；新账号为空。
- G10 经验牌：本次结算领取只进 `fixedUnlocks` 并幂等授予 `xp` 级（`MetaTier("xp") < 1`）；`RunXp` 在结算开始已算完，故下一次结算 `RunXp` 才乘 1.5；重复领取 `MarkFixedUnlockObtained` 返回 false 且不会叠加 `xp` 级。
6. 门槛对照：`MetaFixedUnlockCatalog.All` 的 `Games` 与旧 `runTierStartGames` / `slotCeilingGames` / `*FromGame` 的对照测试保留，避免目录与配置漂移。

## 3. 定向强化卡包概率

### 3.1 新参数

| 配置 | 旧值 | 新值 |
|------|------|------|
| `directedChance`（基础） | .75 | **.30** |
| `directedPerTier`（每级 `dir` 升级） | .125 | **.10** |
| `directedCap`（封顶） | 1.0 | **.50** |

`p(t) = min(.50, .30 + .10 × t)`，`t = MetaTier("dir")`（当前上限 2 级）：t=0 → .30，t=1 → .40，t=2 → .50。

不变项：定向只有「金色包已生效（已获得 `fixed_g2_gold_pack`）后，对非金卡剩余概率再做条件抽取」这一语义；金卡基础概率 `goldChance = .13`、每行至多 1 个金包、混池兜底、`metaChancePerSlot = .10` 的升级卡包预抽顺序都不动。本方案只在 §2 生效后让定向的可用门槛改为已获得 G1。

### 3.2 实际分布（行宽 3，金卡已生效；未计 G11 之后的升级卡包预抽）

| 定向等级 | p | 每行定向包期望数 | 行内定向槽占比 | 至少 1 个定向包的行 |
|----------|---|------------------|----------------|---------------------|
| 0 | .30 | 0.798 | 26.6% | 60.7% |
| 1 | .40 | 1.063 | 35.5% | 73.5% |
| 2 | .50 | 1.329 | 44.3% | 83.2% |

改前对照（p = .75 / .875 / 1.0）：每行期望 1.994 / 2.326 / 2.659 个定向包；定向槽占比 66.5% / 77.5% / 88.6%；至少 1 个定向的行 96.8% / 99.3% / 100%。「定向槽占比」是按条件抽取与金卡消耗状态逐槽枚举的期望占比，不是单槽的独立抽中概率。

其他形态：

- 金卡尚未生效（刚领 G1 后的首个定向结算，行宽 3）：改后每行期望 .90 / 1.20 / 1.50，至少 1 个定向 65.7% / 78.4% / 87.5%（改前 2.25 / 2.63 / 3.00，98.4% / 99.8% / 100%）。
- 行宽 4（G8 之后且已生效，金卡已生效）：改后每行期望 1.072 / 1.429 / 1.786，至少 1 个定向 71.6% / 83.4% / 91.1%。
- 升级卡包先占槽，且 G11 才存在，因此上表是上限；G11 之后实际定向槽略低。
- 领取 G1 的当次结算不出定向（§2 快照）；首次出现定向包是在之后的结算。首个定向结算时金卡最多刚能领取，故「金卡未生效」那一行正是第 2 局（领完 G1 后）多见的形态。

### 3.3 验收

- 配置读取 / 默认值测试：`.30 / .10 / .50`，以及等级 0/1/2 的 `DirectedP` 为 .30/.40/.50。
- 固定种子分布测试：金卡已生效、行宽 3 时，各等级「至少 1 个定向包的行占比」接近 60.7% / 73.5% / 83.2%，且不再出现改前 97%+ 的几乎必出。
- 回归：金卡、行宽、meta 卡包、混池的抽取顺序不变；`goldChance`、`metaChancePerSlot` 未改。

## 4. FTUE 匹配胜率带

### 4.1 口径

- FTUE 定义为**账号第 1~3 局**（以已完成局数 `concludedRuns` 计，当前局序号 `r = concludedRuns + 1`，提前放弃不推进序号）。
- 「胜率」指单场开战前由 Elo 推得的**期望胜率**：`1 / (1 + 10^((对手分 − 我方分) / 400))`。目标分 = 我方分 + 偏移 `x`，故期望胜率 = `1 / (1 + 10^(x / 400))`。偏移 −512 ≈ 95.0%，−147 = 70.0%，+35 = 45.0%。这不是硬保底，实际仍由对手池供给决定。
- 现有普通难度曲线为每局内线性：`TargetOffset(i, N) = curveStartOffset + (curveEndOffset − curveStartOffset) × i / (N − 1)`（i 从 0 起），默认 −147 → +35；`ExpectedWinRate(self, opp)` 已在 `OpponentStrengthPlanner` 中实现。

### 4.2 规则

在 `OpponentMatchingConfigSO` 增加（建议名）`ftueRuns = 3`、`ftueRampRuns = 4`、`ftueStartOffset = −512`（由 95% 目标换算并取整；如需其他 90%~100% 的值改这一个字段即可）。

`w = clamp01((r − 3) / 4)`：

- r = 1~3：w = 0，所有场次偏移 −512 → 期望 95.0%。
- r = 4~6：w = .25 / .50 / .75，逐场在 FTUE 偏移与既有曲线之间线性混合：`effectiveOffset(r, i) = round((1 − w) × ftueStartOffset + w × TargetOffset(i, N, cfg))`。
- r ≥ 7：w = 1，完全回到既有曲线。

| 账号局 r | w | 该局偏移（首场 → 末场） | 该局期望胜率（首场 → 末场） |
|----------|---|---------------------------|-------------------------------|
| 1~3 | 0 | −512 → −512 | 95.0% → 95.0% |
| 4 | .25 | −421 → −375 | 91.9% → 89.6% |
| 5 | .50 | −330 → −238 | 87.0% → 79.7% |
| 6 | .75 | −238 → −102 | 79.7% → 64.3% |
| 7 及以后 | 1 | −147 → +35 | 70.0% → 45.0% |

局型**跟随已领取的局型固定解锁牌**（§2 生效后：未领 `fixed_g4_run_shape` 前始终 4 战 / 目标 2 胜；领 G4 局型牌后 7 战 / 目标 4 胜；领 G8 局型牌后 10 战 / 目标 6 胜）。玩家若一直不翻 G4 局型牌，r5 仍会是 4 战局型，但偏移混合只按账号局序号 `r = concludedRuns + 1` 与 `BattlesForRun()` 计算，两套维度互不耦合。

**2026-12-26 实现补充（用户拍板 3a「先做、先看数据」：偏移曲线 + 最弱候选策略同时上）**：
- 配置新增 `ftuePreferWeakest = true`、`ftueBandRelaxation = 99`（`OpponentMatchingConfigSO` 与 `Assets/Resources/OpponentMatchingConfig.asset` 同步，`ftueRuns = 0` 可整体关闭 FTUE）。
- r1~3 且 `ftuePreferWeakest` 时：`PeekSlate` 搜索窗口按 `max(bandRelaxation, ftueBandRelaxation)` 放宽；`SelectSlate` 第一槽直接选窗口内 `EffectiveRating` 最低者，第二槽选次低且优先不同 `username`（候选过少时退回同上传者次低）；不再按 `target + challengeGap` 选挑战位。
- 新号 `playerRating <= 0` 时不走旧的 `sessionNum` 精确 band 兜底，而是用 `EntryRating = 1000` 代入 FTUE 选人逻辑（`PeekSlate` 的 `runNumber` 参数为 1..`ftueRuns` 时生效）；`ConsumeCandidate` 对 FTUE 局同步放宽 band 半径校验，确保放宽窗口选出的牌组能被正常消费。`PhaseTransitionDriver` 显示的 `targetRating` / 悬赏审计与 `TargetRatingForRun` 使用同一混合偏移。

### 4.3 预期效果

- 按 95% 单场独立估算，4 战取 2 胜以上的概率 = `1 − .05^4 − 4 × .95 × .05^3` ≈ 99.95%（90% 时 ≈ 99.63%），前 3 局基本都能达标。
- 配合 §5 的 `gradeOverflow = 1`，模拟（单场按上表目标胜率独立、计入败场经验）：
	- 新参数（FTUE 95% + 1.0）：首局期望 2.81 包，前三局累计期望 5.54 包。
	- 改前 FTUE：首局 3.63 包，前三局累计 7.44 包。
	- 非 FTUE 普通玩家首局：1.81 → 1.70 包（首局经验改动对普通曲线影响很小）。
- 以上是设计估算，不是实测保证。上线前/灰度必须用埋点按账号局序号验证实际胜率与各局完成率。

### 4.4 实现点

- `OpponentStrengthPlanner` 增加纯函数（如 `TargetOffsetForRun(runNumber, i, N, cfg)`）计算 FTUE 混合偏移，再供 `TargetRating` 使用；`SelectSlate`、`PeekSlate` 需要接收当前局序号（用户 / 对手选择页从 `PhaseManager` 当前局的 `concludedRuns + 1` 传入，不要用已完成数直接当 r）。
- `OpponentDeckCache.PeekSlate` 的候选折扣 / 挑战目标都应基于混合后的目标分；`OpponentSelectPage` 传入同一 runNumber。
- `PhaseTransitionDriver` 上显示的对手目标分 / 悬赏由 `OpponentStrengthPlanner.TargetRating(...)` 计算处，也必须改用同一混合函数，避免「界面显示 70% 难度，实际按 95% 选人」。
- 新增 `OpponentStrengthPlannerTests` / 对手缓存测试：r1~3 全为 −512；r4/5/6 端点与上表一致；r7 w=1 等于旧 `TargetOffset`；另约定配置关闭开关（`ftueRuns = 0` 时 w 恒为 1，等价于关闭 FTUE）。另测 `RunXp` / 卡包数与 §5。

### 4.5 风险与校准（上线门槛）

Elo 偏移只是「向这个分段的候选池要人」，不保证真有对手。`SelectSlate` 取最接近目标分的候选；实际期望胜率 = 候选池可选出对手的分布所决定。新账号又受 `sessionNum` 带宽 / 上传者局数过滤等候选资格限制，低分候选可能稀少或没有，实际胜率可能达不到 95%。

上线前必须验证并准备供给手段（按顺序）：

1. 埋点看账号局 1~3 的实际单场胜率、局达标率；目标区间为 90%~100%，同时看 r4~6 是否按表单调下降、r7 起回到标准曲线的既有水平。若前 3 局低于 90%，不要直接宣布达标。**已实现埋点**：`Assets/Scripts/Managers/MetaPacingTelemetry.cs` 写 `persistentDataPath/meta_pacing_log.jsonl`（测试可通过 `OverrideDirectoryForTests` 隔离，EditMode 无 override 不写文件）：
	 - `ftue_slate`（每次 `PeekSlate`）：`runNumber`、`battleIndex`、`battleCount`、`playerRating`（有效分，新号为 1000）、`targetOffset`、`targetRating`、`expectedWinRateTarget`、`candidateCount`、`minCandidateEffectiveRating`、`preferWeakest`、`chosenDeckIds`、`chosenEffectiveRatings`、`chosenExpectedWinRates`、`bounties`。
	 - `ftue_battle_result`（每场战斗结算结果上报处，`PhaseManager`）：`runNumber`、`battleIndex`、`outcome`、`bounty`、`targetRating`、`opponentEffectiveRating`、`playerRating`。**注意**：该文件是本机客户端埋点日志，不是服务端聚合报表；看数据需在 Play/灰度设备上读取此 jsonl 做聚合，或后续接入服务端事件接口。

	 **2026-12-26 线上供给只读实测（必须先看的数据）**：
	 - 线上库（`i-uf66n1ofpudgn9b6rg7o` `/var/www/onedeck/data/onedeck.db`）共 81 副 `0.2.0` 牌组，其中 **78 副未封禁（`flag=0`）**，3 副 `flag=1`；未封禁牌按 `session_num` 分布为 `0:14, 1:14, 2:12, 3:12, 4:10, 5:9, 6:8, 7:2`（band 8~9 为 0 副）。
	 - **所有 band 的 `uploader_mmr` 最小值都是 1048，最高 1106，平均约 1078~1082**。也就是说服务器上根本不存在接近目标分 `1000 - 512 = 488` 的幽灵。
	 - 用 `3a` 最弱策略实测选人（`playerRating=1000`、`depthStepPerBand=40`、选到 band 0 最低分 1048 的幽灵）算 `EffectiveRating` 与 Elo 期望胜率：首场 `1048` → **43.1%**，第 2 场 `1008` → **49.9%**，第 3 场 `968` → **54.6%**，第 4 场 `928` → **60.2%**（均未考虑非 FTUE 对手曲线下滑前的 r4+）。
	 - EditMode 侧已用 `OpponentFtuePacingTests`（`SelectSlate_FtueWeakest_*`、`PeekSlate_RunNumber0_StaysLegacy_WhileRun1WidensBandAndHandlesZeroPlayerRating` 等 11 项）证明算法本身按设计选到池内最弱者（例如合成池最低有效分 120 时选出的 Elo 期望胜率为 99.37%）；Play 走查也验证了 `PeekSlate` 在最弱供给合成池上确实挑出最小 `EffectiveRating`。**结论：约束不在算法，而在候选池最低 MMR 地板。**
2. 优先检查候选池：FTUE 期间是否真的能选到 −512 附近的对手。可选供给杠杆：新号专用弱幽灵 / 官方基线牌组池；放宽候选带宽；FTUE 期间直接选最弱候选（配合防守胜率记录作次级排序）；或由服务端对 FTUE 账号开放专用池。任何硬保底或暗改结算都不在首选。
3. 先小流量灰度再全量；若实际胜率偏高（>100% 不可能，但可能对手过弱）或波动过大，用 `ftueStartOffset` 在 90%~100% 对应偏移之间校准；退坡宽度 `ftueRampRuns` 可单独调。
4. 失败补偿：见 §7，本期不启用。

## 5. 首局经验与卡包

### 5.1 改动

只改 `MetaConfigSO.gradeOverflow`：**2 → 1.0**（即超额完成不再翻倍，与达标同为 1×；未达标仍 0.5×）。不改 `slope`、门槛、`winXp = 1`、`lossXp = 0.25`、`gradeOnTarget = 1`、`gradeBelow = 0.5`，不加任何单局封顶或欠账。

这样首局（4 战 / 目标 2 胜）的结果是：

| 战绩 | XP 计算 | XP | 跨过累计门槛 | 卡包 |
|------|---------|----|--------------|------|
| 4-0 | (4×1 + 0×.25) × 1.0 | 4.00 | 1, 2, 4 | **3 包（6 张）** |
| 3-1 | (3×1 + 1×.25) × 1.0 | 3.25 | 1, 2 | 2 包（4 张） |
| 2-2 | (2×1 + 2×.25) × 1.0 | 2.50 | 1, 2 | 2 包（4 张） |
| 1-3 | (1×1 + 3×.25) × 0.5 | 0.875 | — | 0 包 |
| 0-4 | (0×1 + 4×.25) × 0.5 | 0.50 | — | 0 包 |

所以首局 100% 胜率（4-0）从改前的 4 包变为 3 包，正好落在「只给 2~3 个卡包」的目标；在 FTUE 95% 下单场胜率波动导致 3-1 / 2-2 时也只拿 2 包，1-3 及以下 0 包。95% 时首局 99.95% 落在 2~3 包；期望 2.81 包（改前 3.63）。90% 时首局期望约 2.65 包。

### 5.2 备选与取舍

- `gradeOverflow = 1.25`（未采用，2026-12-26 用户拍板 3b 选 1.0）：4-0 为 5 XP，同样 3 包、3-1 与 2-2 不变（首局期望仍 2.81）；后续曲线比 1.0 略宽松（FTUE 前三局累计 5.91 vs 5.54 包）。若要保留「超额还是比达标多一点」可选用 1.25，默认推荐 1.0 的简单口径。
- 若要把 4-0 的**上限**也压到 2 包：在 1.0 基础上再把第三个累计门槛从 4 提到 5（`Need(3)` 2 → 3，后续累计门槛整体顺延 1 XP），则 4-0 只跨 1、2 两档 = 2 包。属于更紧的变体，本方案默认不改门槛。
- 不采用「赛季 / 账号单局卡包封顶 + 欠账台账」：用户 2026-12-22 已拒绝。减少前期经验已能达到目标。
- 不改 `winXp` 等全局产出，避免连非 FTUE 的整条曲线一起变慢（首局普通玩家期望只从 1.81 → 1.70 包）。

### 5.3 验收

- `gradeOverflow = 1.0` 后，首局 4-0 的累计卡包数 = 3；3-1 / 2-2 = 2；1-3 / 0-4 = 0；门槛序列不变。
- 新号首局没有定向 / 金卡等（§2 生效后）；前三局 FTUE 局型继续按 PhaseManager。
- `RunXp` 单测覆盖上表五行；`PicksCrossed` 覆盖恰好踩线（4 XP 跨到第 3 档）。
- 观察项：首局固定解锁牌（G1 定向卡包）另发 1 张解锁牌，不算卡包。

## 6. 实施顺序与验收清单（建议）

1. 固定解锁口径改造：`MetaFixedUnlockCatalog` 查询 helper → 结算快照 → 所有门槛读取点 → `ApplyRunEnd` 自动路径 / 经验牌授予 → 旧存档回填 → 单测（§2.5）。
2. 配置改动：`directedChance .30`、`directedPerTier .10`、`directedCap .50`；`gradeOverflow 1.0`。核对实际资产覆盖值（以 `MetaConfigSO` 代码默认值与实际 asset 为准）。
3. FTUE 匹配：配置字段 → `OpponentStrengthPlanner` 纯函数 → `PeekSlate` / `SelectSlate` / `OpponentSelectPage` / `PhaseTransitionDriver` 显示 → 单测（§4.4）。
4. 埋点与灰度校验（§4.5）：账号局维度的期望 / 实际胜率、局完成率、每局卡包数、定向包占比、领取后生效日志。
5. 全部验收通过前，不要对外声明「FTUE 90~100% 已达成」；实际胜率取决于对手池。

本方案是文档阶段的行为契约。实现时如需改动上述 id、字段名可调整，但 §0 的数字与生效时机不变；若实现发现与现有旧 plan 冲突，以本方案 §2 取代旧 plan 的「按 G 自动生效」口径。

## 7. 已记录但本期不启用：失败补偿

- 用户 2026-12-22 认可「FTUE 万一意外输了给补偿」的方向，但明确先不用，只记录。
- 记录的想法：FTUE 中意外输掉一场时，下一场换更弱候选（或给一次性经验补偿），避免新手连败；具体触发条件、补偿形式与数值都未定。
- 明确不做的暗示：不据此新增「必赢」保底，也不与 §4 的胜率带一起启用。本期不改代码。

## 8. 被取代 / 被拒绝

| 内容 | 处置 |
|------|------|
| 旧 `plan-meta-fixed-unlock-cards-2026-12-21.md` 的「数值按 G 自动生效；翻牌只记已获得」 | **被本方案 §2 取代**（2026-12-22）。该 plan 的目录、存储、UI 实现仍有效，顶部已加取代说明 |
| 单局卡包上限 / 超出记欠账 | 2026-12-22 **拒绝**，不实现，不复活 |
| 失败补偿 | 仅记录（§7），不实现 |
| 只降 `winXp` 或抬高全部门槛来压首局 | 未采用；问题集中在超额评分倍率，改 `gradeOverflow` 对普通曲线扰动最小 |

## 9. 待确认 / 待验证（2026-12-26 更新）

1. **【开放，需用户拍板供给方向】FTUE 前 3 局能否达到 90%~100% 实际胜率**：算法与埋点已上线，但线上候选池最低 `uploader_mmr` 为 1048（目标分 488），纯 Elo 期望胜率只有 43%~60%（§4.5 实测数据）。下一步选项：
	 - a) 先跑一批真实对局，用 `meta_pacing_log.jsonl` 看 1048~1080 分段幽灵的**实际战斗胜率**（Elo 期望只反映玩家历史匹配分，不等价于新手牌组的实际战力）是否已够高；
	 - b) 若实际胜率不足，再补供给杠杆：向卡池注入官方弱基线幽灵牌组（低分 `uploader_mmr`）、放宽 `/api/match/candidates` 候选抽取对低分的偏向，或由服务端对 FTUE 账号开放专用低分池。在此之前**不对外宣称「FTUE 90~100% 已达成」**。
2. ~~`gradeOverflow` 取 1.0 还是 1.25~~：**已定 1.0 并实施**（用户拍板 3b）。单局卡包上限 / 更紧的「4-0 最多 2 包」门槛变体：**不采用**（用户拍板 3c）。
3. ~~旧存档是否回填~~：**已取消回填**（用户拍板 2），靠未领取 `Due(G)` 卡在下一次结算补领。
4. 失败补偿：维持 §7 仅记录，不实施。
