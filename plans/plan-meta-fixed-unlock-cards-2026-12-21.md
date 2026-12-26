# 固定解锁卡片：投放 → 获得（正式计划）

> Status: implemented
> Evidence: 3c7c84b7, 647bb39f, f627a614 (meta fixed unlock cards + claim-gated FTUE pacing)
> Note: Original G-auto-effective clause superseded by claim-gated pacing in plan-ftue-unlock-pacing-2026-12-22.md.

> **2026-12-22 取代声明**：用户 2026-12-22 推翻了本文「固定解锁的数值按 G 自动生效、翻牌只记已获得」的口径。现在到期（G）只决定结算里展示哪些牌，**所有数值 / 卡池判定只读已领取的 `fixedUnlocks`**；结算开始时的快照决定本次已生成的行，翻牌不追溯。本文其余内容（目录、存储、UI 实现）仍有效；新口径、迁移与验收见 `plans/plan-ftue-unlock-pacing-2026-12-22.md` §2。
>
> 下方 §0 / §1.3 等处的「数值收益仍由 G 自动生效」是历史记录，不再代表现行决定。
>
> **2026-12-22 卡面实现更新**：`MetaCardFace.Request/Create` 已替换为 `MetaCardParent.prefab`（`PhysicalCardParent` 变体）+ `MetaCardFaceView.Apply(displayName, caption, effectText, artSprite)`，详见 [plan-meta-card-physical-face-2026-12-22.md](plan-meta-card-physical-face-2026-12-22.md)。旧 `Assets/Scripts/UXPrototype/MetaCardFace.cs` 已删除；下文涉及该 builder 的行均为 2026-12-21 的历史记录，「解锁」Caption、13 张目录与翻牌语义不变。

- 日期：2026-12-21
- 原状态：**已实施并验证**（2026-12-21 目录 / 卡面 / 本地与服务器存储；2026-12-26 领取后生效 + 结算快照 + 5A `PendingSettlement` 本地持久化与续翻，EditMode 全量 1403 通过 / 0 失败 / 1 既有 skipped，Play Mode 走查通过）；「数值按 G 自动生效」口径已由 2026-12-22 方案取代并于 2026-12-26 落地
- 目标：让所有按已结束局数（G）获得的 meta 固定解锁都有可见的「投放 → 翻面 → 记录已获得」过程，并把获得记录保存到本机、同步到服务器
- 直接来源：用户 2026-12-20 的「要补，所有的 meta 固定解锁都需要有投放 → 获得的过程」，以及 2026-12-21 的「整理为正式计划文档」「两项建议确认，更新计划文档」
- 相关快照：`docs/demo/FixedUnlockIconOptions.png`（7 主题 × 3 候选）、`docs/demo/FixedUnlockGoldGlowOptions.png`（金色卡包次轮 6 候选）
- 实施前阅读：`docs/Testing_Realism_Guide.md`；本计划不要求运行 Play Mode 测试，只有用户明确要求时才跑

## 0.1 现行生效口径（2026-12-26 定稿，优先级高于下文历史描述）

以下口径已落地并通过 EditMode 与 Play 走查（完整参数与测试见 `plans/plan-ftue-unlock-pacing-2026-12-22.md`、`docs/OuterLoop_Design_Of_Record.md`）：

1. **领取后才生效（§2 口径已实施）**：G（`concludedRuns`）只决定本次结算**展示**哪些未领取固定解锁牌。卡包行（行宽 / 金卡 / 定向包门槛与概率 / 升级卡包池）读取 `ApplyRunEnd` 一进入就冻结的 `MetaActiveSnapshot`（存入 `MetaSettleSession.ActiveSnapshotIds`），本次结算内翻牌不追溯、不回改已生成行、也不影响本次刷新行；下一次结算才包含新领取的 id。运行时局型与商店槽位/上限（`PhaseManager.RunTier` / `BattlesForRun` / `WinTargetForRun` / `SlotGrantBonus` / `SlotCeilingBonus`）直接读实时已领取集合 `MetaProgressStore.Current.fixedUnlocks`（`BattlesForCurrentRun` 锁存已结束局的战斗数以保持结算页 HUD 不跳变）。`fixed_g10_xp_gain` 在领取时幂等授予 1 级 `xp` 经验增益（`MetaTier("xp") < 1`），从下一次结算的 `RunXp` 起乘 1.5。
2. **旧存档回填已取消（2026-12-26 用户拍板 2，取消 FTUE 方案 §2.4 的回填设计）**：不做 `Games <= concludedRuns` 自动灌入 `fixedUnlocks`。旧档若 G 已到但牌未领取，未领取档位先回到初始形态，下次结算在 `Due(G)` 里一次性展示这些未领取牌供玩家翻牌领取。跨设备云端合并仍走 `fixedUnlocks` 并集（只并入目录已知 id），两台设备「已领取」判定一致；`concludedRuns` 取 MAX 只决定到期展示，不再决定数值。
3. **首局超额经验 1.0（用户拍板 3b）**：`gradeOverflow = 1.0`（代码默认值与 `Assets/SORefs/OuterLoop/MetaConfig.asset` 同步）。首局 4-0 得 4 XP → 跨 1/2/4 三档 = **3 包**；3-1 与 2-2 得 2 包；1-3 及以下 0 包。不设单局卡包上限、不改累计门槛、不采用欠账台账（用户拍板 3c / §0 行 5）。
4. **定向卡包概率（用户拍板 1A 确认新口径）**：`directedChance = .30`、`directedPerTier = .10`、`directedCap = .50`（dir 等级 0/1/2 对应 .30/.40/.50，条件概率语义不变；生效前提为已领取 `fixed_g1_directed_packs` 且在快照中）。
5. **FTUE 匹配（用户拍板 3a：先做，先看数据）**：账号第 1~3 局目标偏移 `-512`（w=0），第 4~6 局按 `w = (r-3)/4` 混合回 `-147 → +35` 曲线，第 7 局起沿用原曲线（`OpponentStrengthPlanner.TargetOffsetForRun` / `TargetRatingForRun`）；r1~3 同时开启 `ftuePreferWeakest`（窗口内按 `EffectiveRating` 选最弱候选，第二槽尽量换上传者，放宽搜索带宽 `ftueBandRelaxation = 99`）。`MetaPacingTelemetry` 写入 `persistentDataPath/meta_pacing_log.jsonl`（`ftue_slate` 与 `ftue_battle_result`）。**供给现状（2026-12-26 线上只读实测）**：服务器 78 副未封禁幽灵牌组全部 `uploader_mmr` 在 1048~1106 之间、band 仅 0~7，因此纯 Elo 期望胜率目前只有约 43%~60%（选最弱幽灵实测 Elo 期望 0.899 的合成池可达标，真实池受最低分幽灵水平限制）；**95% 目标尚未达成、不得对外宣称达标**，先看埋点实测胜率，再由用户拍板供给强化（官方弱基线牌组池等）。失败补偿维持仅记录不实施。
6. **每次结算最多投放 3 张固定解锁牌（2026-12-26 用户拍板新增，已实施并验证）**：`MetaConfigSO.fixedUnlockOfferCap`（默认 `3`，`Assets/SORefs/OuterLoop/MetaConfig.asset` 同为 `3`，`<= 0` 不限）只约束 `MetaSettleService.BeginSession` 写入 `session.FixedUnlockIds` 的条数（取 `Due(G, obtained, cap)` 按目录顺序前 N 个未领取 id）。未投放或漏翻的牌保持未领取，下一次结算的 `Due` 会自然排在最前继续展示，无需额外台账；玩家一次最多面对 3 张固定解锁牌叠加，不会一次铺满 13 张。无 UI 的 `autoClaim` 直领路径保持不设上限。验证：EditMode 全量 1406 通过 / 0 失败 / 1 既有 skipped（3 个上限测试全过）；Play 沙盒 G20（空 `fixedUnlocks`）实测挂载 3 张解锁牌 + 2 张卡包卡，翻牌后恰好只获得这 3 个 id，下一批 `Due` 正确返回随后的 3 个 id（`11/11` 通过，真实存档与场景文件 SHA 不变）。
7. **5A 结算持久化与退出（用户拍板 5A）**：`PendingSettlement`（含所有预生成行、已领标记、`CurrentPick`、`FixedUnlockIds`、冻结快照 `ActiveSnapshotIds`）写入本地 `meta_progress.json` 的 `pendingSettlement` 字段。`ClaimPick` 不再清空 `PendingSettlement`，每次领取/翻固定牌/刷新行/挂载解锁牌都落盘。退出结算的唯一正常路径是玩家点 **开始新局**（`Exit()` 才统一 `CommitSettlement` 上云、`PendingSettlement = null` 并落盘、`ResetRunForNewRun`）；`RenderPick` 永远不会自动 `Exit()`。进程退出 / 重进商店后 `TryActivate` 从 `PendingSettlement` 恢复：未领完卡包则回到当前未领 pick 继续选包（跳过会重播经验的入场动画），卡包领完或没有卡包则进入剩余未领取固定解锁牌翻牌场景（已翻过的牌因已写入 `fixedUnlocks` 不会重发，只挂载尚未获得的牌）。
7. **1A 补充语义（玩家不翻解锁牌时的体验）**：**卡包本身从不被解锁牌卡住**——第 1~N 个卡包行在结算开始时就已全部按快照生成并可自由翻开；固定解锁牌挂在首个卡包摊开右侧（或无卡包时的独立翻牌场景）。只有离开结算的「开始新局」按钮在还有未翻固定解锁牌时需要先翻完才点亮（沿用现有翻完当前摊开的门控），即玩家可以先翻完所有卡包，最后一次性补翻固定解锁牌再走。卡池清空 / 卡包已领完时不存在自动结算退出，玩家一定能手动翻到剩余解锁牌后点「开始新局」离开（兜底上限：零产出重试最多 2 次后落非递归结算页，绝不自动 `Exit()`）。

## 0. 一句话结论

固定解锁现在只存在于公式里，代码没有「解锁目录 / 待投放账本 / 已获得账本」，结算模式也只翻已经选中的 `claimed` 内容；因此跨档时没有任何东西可展示，玩家体验是完全静默。本计划补一条独立于卡包随机、pick 抽取和重复卡池的固定解锁卡：**跨档时进入本次结算的待翻列表；第一次卡包翻牌时挂在普通牌右侧；翻一张才记一张「已获得」并立即写本地档；无卡可翻的结算改为单独翻解锁牌；G、已获得记录和图标一并本地/服务器持久化**。数值收益仍由 G 自动生效，不由翻牌决定。

## 1. 设计依据与缺口

### 1.1 设计记录要求（没有取消）

- `docs/OuterLoop_Design_Of_Record.md:159-179`：成长是「固定阶梯 + XP 条」。固定阶梯按已结束局数触发，与胜负无关，所有玩家在相同局数拿到同一批能力。
- `docs/OuterLoop_Design_Of_Record.md:432-433`：Milestone unlock display — an “unlock tile” rides the run-end's first PACK reveal; every rung announces incl. G1 (details: plan S1)。
- `plans/plan-outer-loop-uiux-2026-12-04.md:175-182`：更早的 S1 设计写了「第一次选包的翻牌里出现、不计入卡包张数、必须先翻完才能【确认】、翻完随牌飞走」。其中「只给上限的档位可以隐含」「独立卡背」两点已被本次用户裁决取代：**所有按局数解锁都必须有投放→获得；卡背沿用升级牌同一张背**。
- 12-04 的 S5（`:272-291`）已经把 `MetaRollService`/`RngChannel.Meta` 定位为只负责卡包、pick 与数值；固定解锁公告没有落到任何 E1–E6 施工项。

### 1.2 为什么之前没做（可核对的证据）

- 全仓（`Assets/Scripts` 及测试目录）搜索不到 milestone/unlock tile 的模型、服务方法、结算 UI 或测试；`MetaSettleService.cs` 只有 `claimedCards` / `claimedMeta`，`ShopSettleMode.SpawnTile` 只接受 `MetaOfferKind.Meta` 的 6 个升级 id，标题写死为「升级」（`MetaCardFace.cs:13`）。
- 不是找到过「取消」的提交或决定，而是计划只有一条设计描述，没有对应施工切片；12-13 把升级包接入翻牌时，入口只认识选包后的 `claimed` 内容，固定解锁没有数据模型接上。
- `MetaRollService.RollRow`（`Assets/Scripts/Managers/MetaRollService.cs:193-238`）的定向包分支没有局数门槛：当前 `games = 0` 也会按 `DirectedP` 出定向包，与设计「p = 0.75 from G1」不一致。现有 `MetaRollServiceTests` 甚至以 `games = 0` 期望 Directed，需要随修复改断言。
- 升级卡包池按 `games > metaPoolFromGame`（`MetaPoolFromGame = 10`）才开放，即 G11 起。它是实际存在的按局数解锁，旧 6.1 表格没列，本计划并入。

### 1.3 已由用户确定 / 已确认基线

| 项 | 结论 | 性质 |
|---|---|---|
| 范围 | **所有按局数获得的固定解锁**都要有「投放→获得」 | 用户已定 |
| 数值生效 | 跨档即照旧自动生效；翻牌只负责展示与记「已获得」 | 用户已于 2026-12-21 确认 |
| 卡面粒度 | **13 张合并版**：同档成对变化合一张（二轮拍板后含 G10 经验增益卡） | 用户已于 2026-12-21 确认 |
| 旧进度 | **全量清**：schema gate 清零所有本机档（含生产玩家，G/数值回退 G0 重玩爬回是接受的发布后果）；服务端测试号连 `decks`/`runs`/`run_combats` 一起清（原因见 §4.2） | 用户 2026-12-21 二轮拍板 |
| 持久化 | 本机 `meta_progress.json` 保存；同时进服务器 `/api/meta/commit` 同步 | 用户已定 |
| 卡背 | 与现有「升级」牌同一张背，只改正面眉标为「解锁」 | 用户已定 |
| 卡图 | 沿用升级牌处理链；8 类图标定稿见 §5（`xp_gain` 复用 xp trophy） | 用户已定 |
| G1 门禁 | 并入：真正限制在 G1 起才出定向包 | 用户要求「所有」+ 已选图标，按并入写 |
| G11 | 并入，升级卡包池也出一张解锁卡 | 已选其图标，按并入写 |
| G10 经验增益特惠 | 原 `games == 10` 首行注入（占一次 pick 的购买）改为**白送**：G10 跨档即 xp tier<1 时 tier+1，立第 13 张解锁卡，不占 pick | 用户 2026-12-21 二轮拍板 |
| 旁路（无 UI） | settle 模式关闭 / driver 不可用 / batch / NullVisuals 时固定解锁静默入账、不展示（与卡包现状一致） | 用户 2026-12-21 二轮拍板 |

> 2026-12-21 用户已确认两项建议：**同档合并**与**数值按 G 自动生效、翻牌只展示并记录已获得**。同日二轮拍板四项：旧档全量清（A）、服务端连 decks/runs 清（B）、G10 经验增益白送并立第 13 张卡（C）、旁路静默入账口径（D）。均不再是开工前待确认项，实施按本计划基线执行。

## 2. 固定解锁目录（13 张）

所有卡共用下方 8 类图标之一（`xp_gain` 直接复用现有升级牌 xp 图标的拷贝，见 §4.6）。`Effect` 是卡面 `> ` 后的文案；`Caption` 统一为「解锁」。顺序即同一结算内追加到展开列里的显示顺序。

| # | 稳定 id | 门槛 | 卡名 | 卡面效果 | 实际变化（读取点不变） | iconKey |
|---|---|---|---|---|---|---|
| 1 | `fixed_g1_directed_packs` | G1 | 定向卡包 | 定向卡包上线 | 定向包 10 种，p = 0.75，从 G1/首次结算起可出（修 `RollRow` 门禁） | `directed_pack` |
| 2 | `fixed_g2_gold_pack` | G2 | 金色卡包 | 金色卡包上线 | Gold pack 生效，q = 0.13；达到 G2 的本次结算起可出 | `gold_pack` |
| 3 | `fixed_g4_slots` | G4 | 槽位 +1 | 卡组与升级槽位 +1 | 卡组位、升级位各 +1 | `slots` |
| 4 | `fixed_g4_ceilings` | G4 | 上限 +1 | 卡组与升级上限 +1 | 两类上限 10 → 11 | `caps` |
| 5 | `fixed_g4_run_shape` | G4 | 新局形式 | 7 场战斗 · 目标 4 胜 | 下一局起 7 战 / 目标 4 | `run_shape` |
| 6 | `fixed_g6_ceilings` | G6 | 上限 +1 | 卡组与升级上限 +1 | 两类上限 11 → 12 | `caps` |
| 7 | `fixed_g8_slots` | G8 | 槽位 +1 | 卡组与升级槽位 +1 | 卡组位、升级位各 +1 | `slots` |
| 8 | `fixed_g8_row_width` | G8 | 卡包行 +1 | 商店卡包位 3 变 4 | 卡包行选项 3 → 4（K）；卡面「→」无字形，文案用「变」 | `row_width` |
| 9 | `fixed_g8_run_shape` | G8 | 新局形式 | 10 场战斗 · 目标 6 胜 | 下一局起 10 战 / 目标 6 | `run_shape` |
| 10 | `fixed_g10_ceilings` | G10 | 上限 +1 | 卡组与升级上限 +1 | 两类上限 12 → 13 | `caps` |
| 11 | `fixed_g10_xp_gain` | G10 | 经验增益 | 胜场经验 +50% | xp tier<1 时 tier+1（`RunXp` 乘数立即生效）；取代并删除原 `games == 10` 首行注入，不占 pick | `xp_gain` |
| 12 | `fixed_g11_meta_pool` | G11 | 升级卡包 | 升级卡包加入卡池 | `games > 10` 才进池；门槛记为 11，边界不改 | `meta_pool` |
| 13 | `fixed_g20_ceilings` | G20 | 上限 +1 | 卡组与升级上限 +1 | 两类上限 13 → 14（最后一档） | `caps` |

补充：

- G 是已结束局数（`ConcludedRuns`），跨过门槛的判断使用结算时的新 G；一局只推进一格。中途放弃本局走 `SettleOuterLoopEarlyEnd` 时 G 不增加，不因放弃而发新档；之前已到门槛但未翻过的卡仍可在那次结算补投。
- G4 的「槽位 / 上限 / 新局形式」是 3 张；G8 的「槽位 / 卡包行 / 新局形式」是 3 张；G10 的「上限 / 经验增益」是 2 张。不要把同档合并成一张总卡，否则展开列会拥挤。
- 卡 #11 的效果文案「胜场经验 +50%」按 `MetaConfigSO.xpPerTierBonus` 格式化（与升级牌 `MetaEffect("xp")` 同源），目录只存 key、不写死数字。白送的数值授予与翻牌解耦：`ApplyRunEnd` 跨 G10 即授予（幂等：tier<1 守卫 + 服务端 MAX 合并），翻牌只记已获得——与 §1.3「数值按 G 自动生效」基线一致。
- 多端 G 跳变不再丢供给：G 从 9 跳到 12 时 `Due(12)` 会把未获得的补投（含 #11），白送授予在 `games >= 10` 处幂等触发。
- G4/G8 的槽位与 G4/G6/G10/G20 的上限在代码里同时作用于卡组与升级两轴（`PhaseManager.SlotGrantBonus` / `SlotCeilingBonus`，`ShopManager.ApplyBaselineGrowth:670-700`），不是只改卡组。

## 3. 现状证据与接入点

### 3.1 数值门槛在哪里

| 内容 | 位置 |
|---|---|
| 卡组长度/目标胜场 | `PhaseManager.cs:23,25` — `runBattles = { 4, 7, 10 }`, `runWinTargets = { 2, 4, 6 }`（采用 `RunTier()` 的 0/1/2） |
| 槽位门槛 | `PhaseManager.cs:27` — `runTierStartGames = { 4, 8 }`；`SlotGrantBonus` (`:121`) |
| 上限门槛 | `PhaseManager.cs:29` — `slotCeilingGames = { 4, 6, 10, 20 }`；`SlotCeilingBonus` (`:126`)；`ShopManager.ApplyBaselineGrowth:670-700` 给卡组和升级两轴同时加 |
| 宽行 K = 4 | `MetaConfigSO` `wideRowFromGame = 8` → `MetaRollService.RowWidth` |
| 金色卡包 | `MetaConfigSO` `goldFromGame = 2`, `goldChance = .13` → `MetaRollService.GoldLive` |
| 升级卡包池 | `MetaConfigSO` `metaPoolFromGame = 10` → `MetaPoolOpen = games > metaPoolFromGame`，首次 G11 |
| 定向包概率 | `MetaRollService.DirectedP`（无 G 参数）；`RollRow` 目前不判断 G → 需新增门禁 |
| G10 经验增益特惠（现状） | `MetaSettleService.cs:135` `games == 10 && MetaTier("xp") < 1` 向首行注入第 K+1 槽（占一次 pick 的购买，设计见 Design of Record :193-197/:254）→ 本计划删除注入、改白送立卡（§2 #11）。已知缺口：仅首行出现、G10 结算 grants=0 时静默消失、多端跳变错过——立卡后三者全部消除 |
| G 的读写 | `PhaseManager.concludedRuns`（`IntSO` `ConcludedRunsRef`，`resetOnStart:0`），`PhaseManager.cs:349` 正常结算 +1；`SettleOuterLoopRunEnd:618-651` 传入本次结算；`SettleOuterLoopEarlyEnd:734-766` 不增 G |

注意：`PhaseManager.GamesForCurrentRun` 在 `_isRunEnded` 时会把 G 回退一格，槽位上/上限是给**下一次进商店**应用的；结算界面自己的新档公告必须直接用 `ConcludedRuns`（本次 `games` 参数），不能拿 `GamesForCurrentRun` 判断固定解锁，否则会永远迟一档。

### 3.2 结算/翻牌现状

- `MetaSettleService.ApplyRunEnd`（`MetaSettleService.cs:62-113`）：加 XP → `PicksCrossed` → 正常路径 `BeginSession`；零 pick 也会 `BeginSession`（`:77-82` 的注释已解释，用于让 `ResetRun` 延迟到结算模式退出），所以零 pick 结算有 session，但当前 UI 不展示任何东西。
- `MetaSettleSession`（`:29-43`）目前只有 pick 行与 pick 状态；没有任何固定解锁字段。
- `ShopSettleMode.RenderPick` / `Activate` 当前 `_panelShown = PackPanelShown(pickCount, !exhausted)`；无 pick 或卡池抽干时走 `ShowNoPack`（`ShopSettleMode.cs:1462`）直接把前进按钮设为「开始新局」并退出。
- `OnChoosePack:1132-1149` 选包 → `ClaimPick` → `RevealClaimed:1161-1191`，它只循环 `claimed` 的 id；`MetaOfferKind.Meta` 的 id 走 `SpawnTile:1303-1351`，其它走 `SpawnCard:1274`。`_spreadTotal` 只统计成功创建的牌面，`OnCardFlipped:1386` 累加 `_flipped`，全翻完才放行 `OnForward:1537-1550`。新增解锁牌必须进入同一套 `_spreadFlips`/`_spreadTotal` 统计，否则玩家能跳过它。
- `Exit:1473-1505` 目前才 `MetaProgressStore.Save()` 和 `MetaStateClient.CommitSettlement(_session, ...)`，然后 `ResetRunForNewRun` + 重建货架并把 `PendingSettlement = null`。固定解锁若只在 Exit 才 Save，翻后闪退会丢「已获得」，所以必须翻一张就 Save。
- `ShopSettleMode.SpawnTile` 目前通过 `MetaName/MetaEffect`（只认 `xp/dir/hp/funds/income/refresh`）解析 6 个升级 id；`Request` 没有 Caption 字段，`MetaCardFace.Create` 直接使用常量 `CaptionText = "升级"`（`MetaCardFace.cs:13,176-180`）。
- `MetaSettleSession` / `PendingSettlement` 是内存态，不落盘（`MetaProgressStore.cs:81` 只是静态属性）。本计划沿用该现状，不扩展「中断恢复结算 session」。

### 3.3 持久化现状

- `MetaProgress`（`Assets/Scripts/Managers/MetaProgress.cs:12-29`）只有 `careerXp / picksGranted / metaTiers / owned`；`MirrorDto`（`:39-46`）和 `meta_progress.json` 同理。没有 G，没有固定解锁记录。
- `MetaStateClient.FetchAndMerge`（`Assets/Scripts/Net/MetaStateClient.cs:18-56`）启动异步拉取 → `Merge` → `Save`；`Merge` (`:85-110`) 只对 xp/picks/meta 取 MAX、对 `owned` 并集（并调用图鉴 `CompendiumUnlockNotice`）。`CommitSettlement` (`:63-79`) 发累计快照，出站队列幂等。
- `MetaStateJson.State` / `ParseState` / `BuildCommitPayload`（`Assets/Scripts/Net/MetaStateJson.cs:17-88`）只有 xp/picks/meta/unlocks。
- 服务端 `server/onedeck-api/server.js:298-324` 现有 `player_unlocks`（卡牌 typeID）、`player_meta`、`player_xp`（只有 xp/picks_granted/legacy_migrated）、`pack_opens`。`metaStateOf:1362-1376` 返回 `{xp,picksGranted,legacyMigrated,meta,unlocks}`；`/api/meta/state:1409-1415`、`/api/meta/commit:1417-1462` 也完全没有 G 或固定解锁。
- `PhaseManager.OnEnable:194-227` 调 `MetaStateClient.FetchAndMerge`，但 `ConcludedRuns` 不会被当前本地/远端 meta 状态回填。**要让「已获得」跨重启仍然有效，G 必须一起持久化，否则重启回到 G0，所有门槛又未到。**

## 4. 详细方案

### 4.1 固定解锁目录与门槛守卫

新增 `Assets/Scripts/Managers/MetaFixedUnlockCatalog.cs`（纯静态、无场景依赖）：

- `MetaFixedUnlockDef`：`id`、`games`、`displayName`、`effect`、`iconKey`；不要叫 `owned/unlocks`，避免与卡牌解锁混淆。
- `All`：上表 13 条，按门槛、再按上表顺序排序；id 永不复用/改名（它是持久化键）。
- `Resolve(id)` / `Due(int games, ICollection<string> obtained)`：`games >= def.games && !obtained.Contains(def.id)`；`Due` 按 `All` 的顺序输出。
- `IconResourceRoot = "Sprites/FixedUnlockIcons/"`；卡面文案只从目录拿，不复制到 UI 或服务端。
- 门槛不复制成另一套：与现有 gate 常量的对照测试见 §7.1；`MetaConfigSO` 新增 `directedFromGame`（默认 1），`MetaRollService.RollRow` 先用它做门禁，再从 G1 起按现有 `p` 与 gold 条件概率分支（不改变 12-20 已修的 gold→directed 顺序/分布，只增加 G 前置条件）。
- 10 种定向包名单仍由 `DirectiveService`/卡池定义负责，目录只声明「定向卡包上线」这一张卡，不复制 10 种列表。
- 卡 #11（`fixed_g10_xp_gain`）是 13 张里唯一「数值授予」型：授予动作在 `ApplyRunEnd`（`games >= 10 && progress.MetaTier("xp") < 1` → `AddMetaTier("xp")`），与翻牌解耦；`BeginSession` 里原 `games == 10` 首行注入整段删除，升级池 #2 的供给语义（G11 起、cap 2）不变。

### 4.2 本地进度与 G 持久化

- `MetaProgress` 增加：
- `public int concludedRuns;`（高水位；只增不减）
- `public readonly HashSet<string> fixedUnlocks = new HashSet<string>();`（**已获得**的固定解锁 id；只认 `MetaFixedUnlockCatalog` 已知 id）
- `MetaProgressStore.MirrorDto` 增加 `concludedRuns`、`fixedUnlocks`，Load/Save 双向读写；继续用现有 `JsonUtility` 与 `persistentDataPath/meta_progress.json`。
- 旧档按用户裁决**全量**清零：为 mirror 增加 schema 标记（或等价的一票否决）；读到没有新 schema 的旧 `meta_progress.json` 时不读旧字段，直接空 `MetaProgress`，下次 Save 覆盖。**不做旧 XP/pick/卡牌池补迁移。**schema gate 作用于所有本机档（含生产玩家）：生产账号的服务器数据保留，xp/picks/tiers/owned 经 `FetchAndMerge` 合回来，但 G 归零——槽位/上限/局形式/金包/定向包/升级池回退 G0，需重玩爬回（用户 2026-12-21 接受）。服务端旧测试号要在首次验证前连数据一起清：`player_xp/player_unlocks/player_meta/pack_opens`、新表 `player_fixed_unlocks`，**以及 `decks`/`runs`/`run_combats`**——`ensureMetaMigrated` 以 decks/runs 计数触发（`server.js:545-546`/`:1383-1407`），只清 meta 四表会在下次 GET state 时重灌全图鉴，包池立刻抽干（`IsExhausted()` 恒真），G1 定向包验收做不了。连 decks/runs 清的代价：该号 run 历史、ghost 池贡献、deck 行上的 infinity `flag` 随删（`combos` 库不动）。这是部署/测试数据操作，不在运行时代码里写 destructive SQL。
- 让 G 与本地档闭环：
- `MetaSettleService.ApplyRunEnd` 得到 `games` 后先做 `progress.concludedRuns = Mathf.Max(progress.concludedRuns, games)`（abandon 也走同一入口，传当前 G；不增 G 的语义不变）。
- `PhaseManager.OnEnable` **最前面**（必须早于 `OpponentDeckCache.OnRunStarted(BattlesForRun() - 1)`（:201，prefetch 深度读 tier）和 `EnteringShopPhase`（:219-226，商店生成读 `SlotGrantBonus`/`SlotCeilingBonus`/`RunTier`））同步从本地 mirror 把 `ConcludedRuns.value` 抬到 `Mathf.Max(ConcludedRuns.value, MetaProgressStore.Current.concludedRuns)`；`FetchAndMerge` 是异步回调，只允许在回调里做第二次 max，不能作为唯一恢复点——否则重启后第一屏商店按 G0 生成、prefetch 深度按旧 tier。只上调，不因旧服务器值回退。`Next` 之后的 `ApplyRunEnd` 从同一个 G 继续递增。
- 结果：重启后 G 恢复；已获得集合恢复；两者都在同一个 `meta_progress.json` 里。
- 现有调用 `MetaProgressStore.ResetForTests()`（`MetaProgress.cs:148`）要清新增字段；`MetaTestSandbox` / 测试夹具若复制或重置进度，也要带上 G/fixedUnlocks，否则测试会受上一次运行遗留的 G 污染。

### 4.3 投放：写入本次结算的待翻列表

- `MetaSettleSession` 增加：
- `public readonly List<string> FixedUnlockIds = new List<string>();` — 本次**投放**快照
- `public bool FixedUnlocksPresented;` — 是否已经挂入第一次翻牌；防止后续 pick/刷新重复展示
- `MetaSettleService.BeginSession`（`MetaSettleService.cs:119-145`）在 `progress.concludedRuns` 已更新后，把 `MetaFixedUnlockCatalog.Due(games, progress.fixedUnlocks)` 填进 `session.FixedUnlockIds`。这个 snapshot 只用于本次 UI；是否已获得仍看 `progress.fixedUnlocks`。
- 自动结算/旁路（`autoClaim=true`）：同一个 `ApplyRunEnd` 里，在返回前把所有 due id 直接加入 `progress.fixedUnlocks`（不翻牌，没有 UI）；`MetaRunEndResult` 加一个列表（如 `claimedFixedUnlocks`）供日志/测试。旁路**不只是测试路径**：settle 模式未启用（`settleModeEnabled` 关）、`PhaseTransitionDriver` 不可用、batch、NullVisuals bypass 时，生产同样走 `!deferToUi`（`PhaseManager.cs:631-637`/`:741-747`）——固定解锁在该路径静默入账、无展示，与卡包现状一致（用户 2026-12-21 拍板接受）；settle 模式启用时正常玩家永远走翻牌。不要在旁路把 id 加进 `claimedCards` 或 `progress.owned`。
- `MetaSettleService.MarkFixedUnlockObtained(session, progress, id) -> bool`：幂等；仅当 `session.FixedUnlockIds.Contains(id)` 且尚未有该 id 时加入 `progress.fixedUnlocks`，随后**立即 `MetaProgressStore.Save()`**。不调用 `CompendiumUnlockNotice`，不改 `owned/unlocks`，不发元升级 tier。
- 一局结算只投放一次：同一 session 的第一次翻牌挂完整 due 列表；之后的 pick 不再出现。刷新/重新选包不会重复；重投只发生在下一局结算（或本局提前结束）。这由 `obtained` 集合 + `FixedUnlocksPresented` 共同保证。

### 4.4 获得：结算 UI 的挂载与无包兜底

#### 4.4.1 第一次翻牌右端追加

- `ShopSettleMode.RevealClaimed`（`:1161-1191`）：在第一次选包揭开 `claimed` 前若 `session.FixedUnlockIds.Count > 0 && !session.FixedUnlocksPresented`：
- 对每个 id 调新的 `SpawnFixedUnlockTile(id, slot, spreadScale, index)`（复制 `SpawnTile` 的建根/背牌/正面/Bind 生命周期，但解析用 `MetaFixedUnlockCatalog`；不要塞进 `MetaEffect` 的 meta id switch）。
- 追加到本次已生成的 spread **最右端**，按 `claimed.Count + 解锁牌数` 的总数重算居中/间距——注意现有实现是在 spawn 循环里逐张 `SpreadSlotX(i, n, ...)`（`ShopSettleMode.cs:1177-1185`），要先定总数再摆位，不是事后平移；`_autoSettleRevealAt` 的 stagger 也按总牌数（含解锁牌）计（现用 `n-1`，`:1189`）。用现有 spread 的同一个几何算法，不另造坐标系。`FixedUnlocksPresented = true`。
- 它们不是 `claimed` 的一部分，不吃 `ClaimPick`、不占 `MetaOffer.Row`、不改 `Picks`/`Stack count/pack size`/pick 序号、不进 RNG。卡包本体内容仍严格等于 `claimed`。
- 每一张解锁牌必须加入 `_spreadFlips` 并计入 `_spreadTotal`（与普通牌、Meta 升级 tile 相同），这样 `_flipped >= _spreadTotal` 之前 `OnCardFlipped` 不会放开【确认】。`_flipped` 计数包含解锁牌；不要计入 `claimed.Count` 的显示/日志。
- 新方法用现有 `ShopSettleFlipCard.BindTile` + `SpawnTile` 同一 restScale、排序、`ShopWorldWidgets.CreateSliced` 背牌（`OwnerCardColor`，与升级牌同背，按用户裁决）。正面：统一「解锁」caption，标题/效果来自目录，art window/字体/palette 沿用。
- 翻面回调：先走原有卡牌/升级的完成效果，再调 `MarkFixedUnlockObtained(session, progress, id)`；回调需要捕获 unlock id。重复回调/重复点击因服务幂等无副作用。翻一张就写盘一张；`_flipped` 仍走原有动画完成，不提前开【确认】。
- 如果第一次选包是升级包（Meta offer，2 张升级牌），同样追加解锁牌；升级牌仍走 `SpawnTile`，各自 `_spreadTotal` 一并统计。
- 如果 `RevealClaimed` 得到 `claimed.Count == 0`（异常/无效索引），不要把 due 列表吞掉：走单独解锁翻牌兜底（4.4.2），或在有效重试时再展示；总之未翻之前不能 Exit。

#### 4.4.2 没有 pick / 卡池抽干：单独解锁场

现状 `Activate`/`RenderPick` 里 `_panelShown=false` 会把前进按钮改成「开始新局」并退出，这是第二条必须改的路。要求：

- 进入结算时若 `session.FixedUnlockIds.Count > 0` 且本局没有任何可展示 pick（`PicksGranted == 0`）或 `MetaRollService.HasRemainingPackRewards` 已 false（卡池抽干），**不得直接 `ShowNoPack`/`Exit`**。走新的 `ShowFixedUnlockReveal`（或等效独立入口）：清空 pack 行/隐藏 pack 面板，居中展示这批 `SpawnFixedUnlockTile`，按现有翻转手势翻完所有解锁牌；全部翻完后前进按钮才可用（文案沿用现有「开始新局」/退出文义即可），点击进入 `Exit`。
- 若本局有 pick，但卡池在第一次展示前已抽干（例如升级包只贡献已拥有的卡导致 claimed 0 的异常分支），同理先补解锁翻牌再退出。不能用 `Exit` 的 `PendingSettlement=null` 把未展示的 unlock 静默清掉。
- 第三条静默退出路径也要知道：`Activate` 里 `_stageOk == false`（缺 chrome sprite/font，建不了 stage）会直接 `Exit`（`ShopSettleMode.cs:239`）。同样无害——未翻不算、下次重投——但它属于「所有结算都有投放」的边界，验收清单要含它。
- 解锁牌同样走 `_spreadFlips` / `_spreadTotal` / `OnCardFlipped`，自动模式（autoSettle）由现有 `NextAutoSettleStep` 自动调用所有 `_spreadFlips` 的 `RequestReveal`；仍经过 `MarkFixedUnlockObtained` + Save。不能让 `NextAutoSettleStep` 在 `flipped < spreadTotal` 时前进。
- 无包兜底不需要新场景、新 prefab 或新输入系统：使用现有结算 world-space 相机、spread 桶、`ShopSettleFlipCard`。建议把「挂载/布局/状态」放独立 `ShopSettleUnlockPresenter` 或 `FixedUnlockReveal` 小助手，`ShopSettleMode` 只做最小挂点（与 AGENTS「大文件不长大」一致）。

### 4.5 持久化与同步（本机 + 服务器）

#### 4.5.1 本机

- 每张翻完 `Save()`（§4.3）。`Exit` 仍然先 `Save()` 再 `CommitSettlement`。翻完但立即强杀：本地已有，服务端待下次 commit/出站；重进 `FetchAndMerge` 的服务端旧值不能把本地新值抹掉。
- `Load` 时把 `fixedUnlocks` 里未知于目录的 id 丢弃；`concludedRuns` 取非负；`owned/unlocks` 的图鉴语义不变。

#### 4.5.2 API 线格式

- `MetaStateJson.State` 加 `int concludedRuns`、`List<string> fixedUnlocks`；`ParseState` 缺字段时默认 0 / 空数组（旧服务器/旧 JSON 文档不崩）。
- `BuildCommitPayload` 增加这两个参数并写入顶层：`"concludedRuns":N,"fixedUnlocks":[...]`。保持 `unlocks` 为卡牌 `typeID` 不动。
- `MetaStateClient.Merge` 增加：`concludedRuns` 取 MAX、`fixedUnlocks` 并集（仅已知目录 id；不标 `CompendiumUnlockNotice`）。`changed` 仅在真的增长时置位。`CommitSettlement` 传这两个新参数。新的 fetch 合并后同步 `ConcludedRuns` 高水位（§4.2）。
- `MetaStateClientTests` / `MetaStateJson` 的手写 JSON 解析必须对缺字段和有效字段都测。

#### 4.5.3 服务端

- `server/onedeck-api/server.js` 的 `player_xp` 加列 `concluded_runs INTEGER NOT NULL DEFAULT 0`；现有数据库启动时要检测/`ALTER TABLE`（`CREATE TABLE IF NOT EXISTS` 不会改旧表）。
- 新增表：

```sql
CREATE TABLE IF NOT EXISTS player_fixed_unlocks (
	player_id TEXT NOT NULL,
	unlock_key TEXT NOT NULL,
	obtained_at TEXT NOT NULL,
	PRIMARY KEY (player_id, unlock_key)
);
```

- `metaStateOf` 增加 `concludedRuns`（来自 `player_xp`）与 `fixedUnlocks`（`player_fixed_unlocks` 的 key 列表，排序稳定）。`GET /api/meta/state` 返回它们。
- `POST /api/meta/commit` 校验 `concludedRuns` 为有限非负整数（有上界），缺省按 0；校验 `fixedUnlocks` 是限量字符串数组（缺省 `[]`）；服务端不知道客户端目录，只做长度/键格式限制，客户端 Merge 再过滤已知 id。
- commit 事务内：xp/picks/tiers 照旧 MAX；`concluded_runs = MAX(existing, incoming)`；每个 key `INSERT OR IGNORE` 进 `player_fixed_unlocks`；`pack_opens.payload` 的摘要可加 `fixedUnlocks: N`。`open_id` 去重和 `duplicate` 返回保持原样。
- commit 返回的 `metaStateOf` 带新字段；旧客户端忽略多余字段，新客户端缺字段取空。**先部署服务端，再发客户端**；回滚客户端不会破坏旧字段。
- `server/onedeck-api/README.md` 的 state/commit 字段与表说明同步更新；管理页不强制新 UI。

#### 4.5.4 不变量

- `fixedUnlocks ⊆ MetaFixedUnlockCatalog.All.id`；`owned` 只放卡牌 typeID；两者绝不混用。
- G 与固定解锁都是单调：`concludedRuns` MAX，`fixedUnlocks` union；重放、重复 commit、离线补传都不会重复扣/重复发。
- `meta_progress.json` 与服务器快照是一致性累计；本地先写，网络后到，服务端旧值不能撤销本地。

### 4.6 卡面、卡图与资源

- `MetaCardFace.Request` 增加 `Caption`（默认值给「升级」保持旧调用兼容）；`MetaCardFace.Create` 的 Caption 文本从 `request.Caption` 取，不再直接写常量。`request.Caption = "解锁"` 用于固定解锁牌。
- 固定解锁的卡名/效果来自目录，不能用 `MetaEffect`/`MetaName` 的六升级 id switch；用 `MetaFixedUnlockCatalog.Resolve` 或按 id 直接向目录取。
- 新目录 `Assets/Resources/Sprites/FixedUnlockIcons/<iconKey>.png`，8 个 PNG：`directed_pack.png`、`gold_pack.png`、`slots.png`、`caps.png`、`run_shape.png`、`row_width.png`、`meta_pool.png`、`xp_gain.png`（最后这个直接拷贝现有 `Sprites/MetaIcons/xp.png`——Lorc 的 trophy，署名已在 attribution 文档里，不新增研究/署名行）。
- 与现有 `Assets/Resources/Sprites/MetaIcons/` 同样的制作/导入：512×512、透明背景、白色单色剪影（不烘焙底色/描边/渐变/发光滤镜），Sprite 导入 PPU 512 / Full Rect / Single；运行期由 `MetaCardFace` 缩放 106、按 `FaceColor` 染色。`MetaCardArtWindow`、202×280 布局、暗色 art window、字体/颜色均复用，不改布局数值。
- 卡背：直接复用 `ShopSettleMode.SpawnTile` 的 `ShopWorldWidgets.CreateSliced(..., "Back", sprite, GameColorPalette.OwnerCardColor, ...)` 逻辑（与升级牌同背，符合用户 12-20 裁决）；**不要**为解锁牌另造金背/特殊背。
- 图标定稿（均为 game-icons.net，CC BY 3.0；作者名与源 URL 按现有 `docs/MetaCardIconAttribution.md` 格式记录）：

| iconKey | 定稿候选（页面编号） | 源图标 | 作者 |
|---|---|---|---|
| `directed_pack` | 01 扇形牌 + 放大镜 | `card-pick` | Faithtoken |
| `gold_pack` | 22 散落星芒 | `sparkles` | Delapouite |
| `slots` | 08 三层上升 V 形 | `upgrade` | Delapouite |
| `caps` | 11 四角展开 | `expand` | Delapouite |
| `run_shape` | 13 路径 + 坐标点 | `path-distance` | Delapouite |
| `row_width` | 16 四个准星目标 | `multiple-targets` | Delapouite |
| `meta_pool` | 20 牌堆 + 向上箭头 | `card-draw` | Faithtoken |

- `docs/MetaCardIconAttribution.md`：把总署名从 “Lorc and Faithtoken” 扩为含 Delapouite，增加 7 行（`xp_gain` 复用已有 xp 行的 Lorc trophy，不重复署名；bundle 的每类卡片可共用同一 runtime sprite），注明修改为去底、白色透明、运行期染色；上线前 credits 页仍为后续项。源 SVG 的保留路径沿用现有 `.tmp/icon-research/game-icons/`（不入库）。
- 图标只决定美术，不改变 §2 门槛或数值。

## 5. 建议代码改动清单（预计；本次未动）

| 文件 | 改动 |
|---|---|
| `Assets/Scripts/Managers/MetaFixedUnlockCatalog.cs`（新） | `MetaFixedUnlockDef`/`All`/`Due`/`Resolve` + 图标 key；13 条目录 |
| `Assets/Scripts/Managers/MetaProgress.cs` | `concludedRuns`、`fixedUnlocks`；MirrorDto 读写；旧 schema 清零；测试 reset |
| `Assets/Scripts/Managers/MetaSettleService.cs` | `MetaSettleSession.FixedUnlockIds/FixedUnlocksPresented`；`ApplyRunEnd` 同步 G + 自动旁路记已获得 + xp tier 白送（`games>=10 && tier<1`）；`BeginSession` 投放并**删除** `games == 10` 首行注入（:135-140）；`MarkFixedUnlockObtained` |
| `Assets/Scripts/Managers/MetaRollService.cs` | 定向包 G1 门禁（`games >= cfg.directedFromGame`，默认 1）；不改 p/gold 条件概率 |
| `Assets/Scripts/Managers/MetaConfigSO.cs` | 增加 `directedFromGame = 1`（或等价门槛常量，供目录/测试共用） |
| `Assets/Scripts/Managers/PhaseManager.cs` | 启动/远端合并后恢复 G 高水位；`ApplyRunEnd` 已写回 progress；确认 abandon 仍不增 G |
| `Assets/Scripts/Net/MetaStateJson.cs` | `State` 新字段、解析、commit payload |
| `Assets/Scripts/Net/MetaStateClient.cs` | Merge MAX/union（忽略 `CompendiumUnlockNotice`）；Commit 传新字段；合并后抬 G |
| `Assets/Scripts/UXPrototype/MetaCardFace.cs` | `Request.Caption`（默认「升级」）、Create 用参数而非常量 |
| `Assets/Scripts/UXPrototype/ShopSettleMode.cs` | 抽出/调用 unlock tile 生成、追加第一次 spread、单独解锁场、翻牌回调记已获得；最小改动，新增逻辑优先新 helper |
| `Assets/Scripts/UXPrototype/ShopSettleUnlockPresenter.cs`（新，可选名） | 解锁牌挂载/布局/无包模式的独立 presenter 或纯 helper |
| `Assets/Resources/Sprites/FixedUnlockIcons/*.png`（新 8） | 定稿图标；`xp_gain.png` 拷贝自 MetaIcons/xp.png；`.meta` 与 MetaIcons 同设置 |
| `server/onedeck-api/server.js` + `README.md` | `concluded_runs` 列、`player_fixed_unlocks` 表、state/commit 新字段与合并 |
| 测试（§7） | 新增 `MetaFixedUnlockCatalogTests.cs`；`MetaStateJsonTests` 不再单开——JSON 解析/往返测试并入既有的 `MetaStateClientTests`（历史宿主），扩展已有 MetaRoll/Settle/MetaCardFace 测试 |
| `docs/OuterLoop_Design_Of_Record.md`、`plans/plan-outer-loop-uiux-2026-12-04.md`、`docs/MetaCardIconAttribution.md` | 补充 G11 行、13 张固定解锁、翻牌/无包/同背/图标；economy doc 8 的 #1 供给从「run-10 购买（:193-197/:254）」改写为「G10 白送解锁卡」；注明旧「ceiling-only implicit / 独立卡背」被取代 |

说明：`ShopSettleMode.cs` 已有 1661 行，避免把挂载/布局大段塞进它。可复用现有工具，不引入通用 UI 框架。

## 6. 关键流程（验收走查）

### 6.1 正常有 pick

1. 第 1 局正常结束：`CloseRun` 使 G 0→1；`phase.settle` 调 `ApplyRunEnd(... games=1 ...)`，`progress.concludedRuns=1`；`Due(1, fixedUnlocks)` = [`fixed_g1_directed_packs`]；`BeginSession` 的 `RollRow(games=1)` 已能出定向包。
2. 结算模式进入，选第一包 → `ClaimPick` 得到该包 `claimed`；`RevealClaimed` 生成普通牌，再追加 1 张「解锁」牌到最右；`_spreadTotal = claimed.Count + 1`。
3. 玩家/autoSettle 逐张翻；解锁牌翻完成回调：`progress.fixedUnlocks.Add("fixed_g1_directed_packs")` → `Save()`（本地 JSON 立即包含）→ `_flipped` 到总数。
4. 全部翻完才【确认】；`OnForward` 若有下个 pick 走 `FlySpreadAway + RenderPick`（下个 pick 不再附解锁牌）；无下个 pick 走 `ScheduleExit`→`Exit`。Exit 再 Save + `CommitSettlement`（payload 带 G=1、fixedUnlocks、xp/picks/owned/meta）。
5. 重启：`meta_progress.json` 恢复 G=1 与 fixedUnlocks；`FetchAndMerge` 将服务端 G=1/fixedUnlocks 并回；下一次结算 `Due(2,...)` 为空，不重复。

### 6.2 无 pick / 卡池抽干

1. `ApplyRunEnd(autoClaim=false)` 仍 `BeginSession`（`granted=0`）并写入 `FixedUnlockIds`。
2. `Activate` / `RenderPick` 不能因 `_panelShown=false` 直接 `ShowNoPack`→`Exit`；进入单独解锁翻牌（居中同类解锁牌），背朝上；原有前进按钮在全部翻完前不可用。
3. 全翻完 → `OnForward` → `Exit`：先 Save + Commit → ResetRun → 重建货架。不能先清 `_session` 或 `PendingSettlement` 再展示。
4. 若本局后来因升级包/重复卡池导致 claimed 0 的异常分支，也不得静默 `Exit`。

### 6.3 失败/重放/跨端

| 场景 | 期望 |
|---|---|
| 翻到一半杀进程 | 已翻的 id 已 Save；未翻的 id 仍在 `Due`，下一次结算重投仍只一张/一 id；G 已持久化（如果 G 写回已发生） |
| 重放同一 payload / 重复 commit 同 `openId` | 服务端 `duplicate`，fixedUnlocks union 不再增；xp/picks/tiers MAX 不倒退 |
| 离线 | 本地 Save 成功；出站队列下次 flush 补发；`FetchAndMerge` 旧服务端值不能抹掉本地固定解锁 |
| 多端登录 | 服务端返回更高 G 与 union 的 fixedUnlocks；本地 Merge 取 MAX/并集，不弹图鉴通知 |
| 放弃本局 | `SettleOuterLoopEarlyEnd` 不增 G；走同一 `ApplyRunEnd` 所以之前已到门槛而未获得的仍可补投；不新发放弃局这一档 |
| 旧进度 | 按用户裁决清空，不补发；清完后新进度 G 从 0 开始，第一局才发 G1 |
| 重复每日/重进同一 session | `FixedUnlocksPresented` + `obtained` 去重；不重复发牌，不重复计数 |

## 7. 测试与验证（实施时；不要求 Play Mode）

先读 `docs/Testing_Realism_Guide.md`。优先纯逻辑 + 真实资源（生产读取点）测试，不 mock 出假绿；不要新增/运行 Play Mode 除非用户明确要求；测试用的本机 mirror 一律 `MetaProgressStore.OverrideFilePathForTests` 临时路径。

### 7.1 目录/门槛

- 新 `MetaFixedUnlockCatalogTests`：13 条 id 唯一、门槛正确、顺序；`Due` 只发 `games >= threshold && !obtained`；重复调用不重复；未知 id 不进入。
- 守门断言：`PhaseManager.runTierStartGames` 每个值有槽位卡；`slotCeilingGames` 每个值有上限卡；`MetaConfigSO.directedFromGame` / `goldFromGame` / `wideRowFromGame` / `metaPoolFromGame + 1` 与目录一致；若以后新增按局数门槛而没目录，测试失败。
- 负向断言：`BeginSession` 不再注入 G10 特惠槽（`games == 10` 时首行长度仍等于 `RollRow` 宽度）；`ApplyRunEnd(games=10)` 后 `MetaTier("xp")` 为 1（且重复 settle 不再 +1）；`ApplyRunEnd(games=9)` 不授予。
- `MetaRollServiceTests`：在 `games=0`，即使 p=.75 也不应出现 directed；G1（`games=1`）有 directed；分布断言使用精确阈值与足够 seeds（沿用文件已有方法）。现有在 games=0 期望 Directed 的断言改为期望无 Directed，并在注释注明是 12-21 修复。
- 查看 `RunShapeTests` / `SlotGrowthRuleTests`：G 读取与 `GamesForCurrentRun` 回退不变。

### 7.2 服务/持久化/同步

- `MetaSettleSessionTests` / `MetaSettleServiceTests`：新进度 G1 结算（autoClaim=false）得到 `FixedUnlockIds=[fixed_g1_directed_packs]`、`progress.fixedUnlocks` 仍空；`MarkFixedUnlockObtained` 后加入并 true，重复调用 false；下一局 `BeginSession` 不再含它；autoClaim=true 会旁路记 obtained 且不进 claimedCards；granted=0 仍返回带 fixed 的 session；abandon 不增 G。
- 本地档 roundtrip：`Save`→`Load` 保留 G/fixedUnlocks；无字段/旧 schema 得到清零档（按最终实现的 schema）；未知 id 过滤。
- `MetaStateClientTests`（JSON 解析/往返测试的历史宿主，不再另开 `MetaStateJsonTests` 文件）：新 state/commit 字段；旧 JSON 缺字段默认；merge 更高 G/固定解锁并集；低值不倒退；`owned`/图鉴通知不被 fixed id 污染；payload 包含新字段。
- 服务端：按其现有测试/自测方式验 GET/POST；先建旧 schema 的临时 db 验 `ALTER`/新表；重复 `openId` duplicate、MAX/union 幂等、缺字段默认；用临时 db，不碰真实数据。

### 7.3 结算 UI 逻辑

- 生产路径的 `ShopSettleModeTests` 覆盖新增接缝：有 pick 时首次 `RevealClaimed` 的 `_spreadTotal = claimed.Count + fixedIds`，第二次不含；翻完所有才 forward；无 pick（granted=0）与 pool 抽干不直接退出，而是单独解锁翻牌；meta 升级包为首包也附解锁牌；`SpawnFixedUnlockTile` / `MetaCardFace.Request.Caption=="解锁"` 的效果与失败缺资源 skip 行为。
- 卡图/Caption：`MetaCardFaceTests` 断言默认 Request 仍是「升级」、传「解锁」显示正确；真实加载 7 个新 Resources 图标（不空、尺寸）；旧升级 6 图标/face 没回归。
- 如果现有 harness 无法覆盖某 UI 分支，补纯状态机测试 + 真实资源装载；不把「等动画/手动点 UI」当自动测试断言。

### 7.4 建议验证顺序

1. 改脚本后 `refresh_unity`（compile request），确认 `EditorApplication.isCompiling == false` 且 assembly mtime > source mtime，再跑测试（AGENTS 旧坑）。
2. 测试组至少：MetaFixedUnlockCatalogTests、MetaRollServiceTests、MetaSettleSessionTests、MetaSettleServiceTests、MetaCardFaceTests、MetaStateClientTests、MetaStateJsonTests、ShopSettleModeTests、ShopSettleAutoTests、RunShapeTests、SlotGrowthRuleTests、MetaTestSandboxTests；加上新建的 state JSON server 检查。
3. 任何失败先当成真实回归修，不静默改宽；G1 分布变化属预期，改的是旧断言而不是产品值。

## 8. 实施顺序与 DoD

1. 准备：清理测试服旧 meta 数据——meta 四表 + `player_fixed_unlocks` + `decks`/`runs`/`run_combats`（范围与原因见 §4.2；原因不查就会验收翻车）。两项基线（同档合并、自动生效）与二轮四项拍板均已于 2026-12-21 确认，不再等待定稿。
2. 目录/门槛（G1 修复、`directedFromGame`、目录守卫测试）。
3. 本地模型（G/fixedUnlocks/旧 schema 清零）+ 状态 JSON/合并/服务端。
4. 服务层投放/翻牌记账/旁路 + xp tier 白送；再 UI 首次追加和无包兜底；卡面 Caption + 8 张图标 + attribution。
5. 文档修订 + 跑 §7 测试 + 更新 plan 状态为已实施。

**DoD：**

- 13 条固定解锁在相应 G 的**每次**结算可靠投放；G1 的首次结算既出定向包，也出「定向卡包」解锁牌；G2/G4/G6/G8/G10（两张）/G11/G20 同理。
- 第一次翻牌/无包场都只能在全翻完后【确认】；卡包张数、offer 行、pick 数、随机序列都不因解锁牌改变。
- 翻一张立即记 `fixedUnlocks` 并写 `meta_progress.json`；重启保留；重复结算不重复。
- G10 白送：跨 G10 的结算后 `MetaTier("xp") == 1`（未买过时），不再出现第 K+1 特惠槽；升级池 #2 照旧 G11 起。
- G 与已获得集合同步到 `/api/meta/commit`，启动合并取 MAX/并集；离线/重复/多端不回退。
- 升级牌观感不变；解锁牌一眼是同一套牌框，仅「解锁」眉标/卡名/效果/图标不同；同款卡背。7 图标有署名记录。
- 旧档按裁决清零，无残留旧 G 触发的海量补发（或按测试数据清空验证）；无 Play Mode 测试被擅自运行。
- 以上测试全过；计划状态、design of record、UI plan、attribution、server README 与代码一致。

## 9. 风险与备注

- **最大风险是 G 没持久化**：只加 `fixedUnlocks` 而不把 `concludedRuns` 存进本地/服务端，重启 G 归 0，已获得集合虽然还在但门槛不再达成，或者旧进度错乱；§4.2 与 §4.5 必须一起做。
- **本地/服务端类型混用**会把固定解锁卡写进 `owned`，污染图鉴和卡池过滤（`PlayerMetaCache`/`CompendiumCatalog`）；保持独立字段/表，任何测试要断言 `owned` 未变。
- **无包路径是硬性验收**：`BeginSession` 对 granted=0 本来就会创建 session（`MetaSettleService.cs:77-82`），而 `ShopSettleMode` 现在在 `_panelShown=false` 直接退出；不修这条，「所有结算都有投放」就仍是假成立。
- **翻牌即写盘，confirm 是第二道门**：只要翻完就算获得，不要求等到 Exit；反之未翻不算。因此 Exit 的 `Save`/Commit 不能替代每翻一张的 Save。
- **旁路 autoClaim 不展示**：settle 模式关闭 / driver 不可用 / batch / NullVisuals 的生产路径也直接把 due 记为已获得（用户 2026-12-21 拍板接受，与卡包现状一致），避免下次 UI 时补发旧档；这是有意的「无 UI 快进」，不改变 settle 模式启用时的翻牌获得。
- **会话中断**：本计划不打算持久化 `PendingSettlement` 的未选包；杀进程会丢这次未展示的选包（既有行为），固定解锁未翻的会下次重投、已翻的已持久化。若将来要恢复选包是另一个计划。
- **分布/RNG**：G1 门禁会把此前 G0 的定向包压掉，更新相关期望即可；不改 `gold`/`directed` 条件概率本身（12-20 的修复保持）。
- **服务端部署顺序**：先服务端后客户端；新增列要 `ALTER` 旧库，新增表用 IF NOT EXISTS；旧数据清理不要写进普通迁移。若发布后回滚客户端，旧客户端仍可读写原有字段，新列/表被忽略。
- **自愈护栏**：这套设计的不变量是「未翻不算获得 + `Due` 每次结算即时重算」——所有 fail-safe 路径（`_stageOk` 失败、缺图标 skip、翻到一半杀进程）都自动自愈（下次结算重投）。后续改动者不要在 Exit/失败路径上补「补发」逻辑，让它保持自愈。
- 卡面文案「7 场战斗 · 目标 4 胜」的 `·`（U+00B7）实施时先探字形（卡面字体链有【】全角无字形的前科）；没有就换 `/`。
- 多端 G 跳变的旧风险（`games == 10` 特惠永久错过）已随 #11 立卡消除：`Due` 补投 + 白送幂等。
- 不新增音效要求；继续沿用现有翻牌音效/动画（若有）和结算相机，新增独立解锁音效非本计划范围。

## 10. 参考索引

- 设计：`docs/OuterLoop_Design_Of_Record.md:159-179`（G 阶梯）、`:193-197`/`:254`（economy doc 8——#1 供给改写处）、`:238` 起（升级包池）、`:324-342`（状态/存档）、`:434-436`（milestone unlock tile，初稿误写 :432-433）
- UI 计划：`plans/plan-outer-loop-uiux-2026-12-04.md:175-182`（原 tile 描述）、`:272-291`（S5 roll 接缝）
- 升级牌样式：`plans/plan-meta-card-face-style-2026-12-18.md`（历史设计）；现行实体卡变体实现：`plans/plan-meta-card-physical-face-2026-12-22.md`、`Assets/Prefabs/UXPrototype/MetaCardParent.prefab`、`Assets/Scripts/UXPrototype/MetaCardFaceView.cs`
- 图标研究：`docs/demo/FixedUnlockIconOptions.html`、`docs/demo/FixedUnlockGoldGlowOptions.html`（含候选图片/许可证；源 SVG 不入库）
- 现有状态：`Assets/Scripts/Managers/MetaProgress.cs`、`MetaSettleService.cs`、`MetaRollService.cs`、`MetaConfigSO.cs`、`PhaseManager.cs`、`Assets/Scripts/UXPrototype/ShopSettleMode.cs`、`Assets/Scripts/Net/MetaStateClient.cs`、`MetaStateJson.cs`、`server/onedeck-api/server.js`

## 11. 决策记录

- 2026-12-21：正式计划初稿建立；用户确认两项建议——**同档合并成 12 张固定解锁卡**，**数值按 G 自动生效、翻牌只负责展示与记录已获得**。状态由「待评审」更新为「已确认，待实施」。
- 2026-12-21（二轮评审拍板）：**A** 旧档全量清（schema gate 作用于所有本机档，生产玩家 G 回退接受）；**B** 服务端测试号连 `decks`/`runs`/`run_combats` 一起清（`ensureMetaMigrated` 以 decks/runs 计数触发，只清 meta 表会被重灌全图鉴 → 包池抽干）；**C** G10 经验增益从「`games == 10` 首行注入购买（占一次 pick）」改为**白送**并立第 13 张卡 `fixed_g10_xp_gain`（原实现有三个静默丢失口子：仅首行出现 / grants=0 时消失 / 多端跳变错过）；**D** 旁路静默入账口径如实写入（生产在 settle 模式关闭时同样旁路）。目录随之 12→13 张、图标 7→8（`xp_gain` 复用 xp trophy）。
- 2026-12-21（评审修正随拍板并入）：G 恢复必须在 `OnEnable` 最前同步做（早于 prefetch 深度与首屏商店生成）；`MetaStateJsonTests` 为新建；`_stageOk` 静默退出路径入验收清单；spread 追加需先定总数再摆位；DoD/测试清单/引用行号同步。
- 2026-12-21（实施落地）：全部 §5 清单按拍板执行完毕——13 张目录、G1 定向门禁（`MetaConfigSO.directedFromGame`）、`concludedRuns`/`fixedUnlocks` 持久化+schema 清零、服务端 `concluded_runs` 列 + `player_fixed_unlocks` 表、xp 白送取代 `games == 10` 注入、`ShopSettleMode.UnlockReveal.cs` partial（首次追加 + 无包解锁场）、`MetaCardFace.Request.Caption`、8 张图标（`xp_gain` 拷贝 xp trophy；`3 → 4` 文案因无字形落成「3 变 4」）、`MetaStateJsonTests` 并入 `MetaStateClientTests`。UI 粘合层（追加/无包场）按 §7.3 兜底以状态机测试+真实资源装载覆盖，Play 走查待验。
- 2026-12-21（EditMode 验证）：全量 EditMode **1351 = 1350 通过 / 0 失败 / 1 skipped**（`RecorderAnimationPlayerTests.PlayRecordersCoroutine_SameSourceMultipleRecorders_PopsUpOnce`，既有跳过）。首次 11 个相关类 124 = 120 通过 / 4 失败，4 条均为按新契约过时的旧断言，非产品回归：`MetaCardFaceTests.FixedUnlockIcons_LoadFromResources_WithUniqueKeys` 与 `MetaFixedUnlockCatalogTests.Catalog_HasThirteenUniqueSortedEntries` 误设 13 张牌各需不同图标（实际 13 张复用 8 个图标：3 档上限共用 `caps`、2 档槽位共用 `slots`、2 档 run_shape 共用 `run_shape`，另有 directed_pack/gold_pack/row_width/xp_gain/meta_pool）；`MetaSettleSessionTests.DeferredSettlement_RollsOneRowPerPick_AndClaimsNothing` 与 `Run10FirstRow_CarriesTheFixedXpOffer` 仍期待旧的 `games==10` 第 5 个特惠槽（G10 XP 改白送后首行恒为 K 列）；`ShopBenchToolTests` 3 处仍断言旧固定特惠购买/5 列行，一并改为新契约（tier 自动生效、无注入槽、固定解锁翻牌、结算面板语义）。改后 23 个相关/相邻类 **224 = 224/0/0**；未改产品逻辑迁就断言。UI 粘合（追加/无包解锁场）只有状态机+真实资源装载覆盖，Play 走查待验。
- 2026-12-21（服务端验证）：`server/onedeck-api/tests/meta.test.js` 增 4 条（round-trip、重复 `openId` 不动 `concludedRuns`/`fixedUnlocks`、跨端 MAX/并集、非法 key 被过滤且 `fixedUnlocks` 非数组 → 400 `invalid_fixed_unlocks`），并补旧 payload 缺字段默认 `0`/`[]` 断言；`node --test tests/meta.test.js` 12/12，`npm test` **53/53**。用临时旧 schema db（无 `concluded_runs` 列、无 `player_fixed_unlocks` 表、旧 `player_xp` 行）实测启动迁移：列被 `ALTER` 追加、新表建立、旧行 xp/picks/legacy 保留且 `concludedRuns=0`，随后 GET/POST 往返 10 + 2 keys 正常；临时 db 已删，未触碰真实数据。
- 2026-12-21（文档同步）：`docs/OuterLoop_Design_Of_Record.md` §6.2「Meta purchases consume picks」改写（XP #1 为 G10 白送固定解锁卡，非购买、不占 pick、无额外槽）；`plans/plan-outer-loop-uiux-2026-12-04.md` 的 settle 卡包面板、picks、EXCEPTION、S5 roster、E1/S5 证据行就地标注 REVISED/SUPERSEDED 2026-12-21，并在末尾追加 Revision 2026-12-21 记录（历史修订记录未改）。**遗留**：`plans/plan-outer-loop-play-matrix-tooling-2026-12-15.md` 与 `Assets/Scripts/Editor/PlayTools/OuterLoopMatrixProbe.cs` / `OuterLoopRevealProbe.cs` 的 Play 探针仍按旧 `G10_FixedXp5` 5 列 / G10 升级包假设，本轮未运行也未适配 Play 探针，待后续 Play 走查时处理。
