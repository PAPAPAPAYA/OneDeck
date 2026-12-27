# 单容器防爆预算（单次揭示级联工作量预算）修复方案

> Status: implemented
> Evidence: 2026-12-27 用户 4 项拍板（m05064：① 授权「修改代码」完成 Steps 4–8 + 全量回归 + dry-run（绝不 `--post`）后 commit & push 到 main；② 阈值先遥测标定再定值；③ 路线 A 独立 `workExplosion` 双轨字段；④ 线上额外手工 flag `deck_id` 40–43）。安全红测 16 项中 5 项按预期失败（含 `deck 40` 真 prefab 在 120 翻开安全护栏下未提前熔断），实现后全绿；最终程序集 26 个 EditMode 测试类 **297/297 passed（0 failed，6.42s）**；Node `combos.test.js` **10/10**、`draws.test.js` **11/11** 全绿。阈值遥测 427 份牌组 / 1,708 局完成，919 局自然结束样本 `PeakCascadeWork` P50=2、P95=9、P99=22、P99.9=88、Max=88（全体未熔断行最大 896），按公式默认阈值维持 `10000`。非阻塞 `StartInteractiveScan` 对 `DeckId 40–43` 实跑 7.1s 完成：40 判 `infinite`（`workExplosionProven=true`、`unbounded=false`，最小核心 3 张 `BLACKSMITH_4.0 + CURSE_THIRST_SHAMAN_4.0 + HEXBLADE`），41–43 判 `clean`（默认两种子下 `peakWork` 仅 229/24/151）；`post_loop_reports.js` dry-run `postable=1`（仅 40），未发送任何 POST。线上 ECS（`i-uf66n1ofpudgn9b6rg7o`）已在先跑 `backup-db.js` 在线备份后对 `deck_id` 40–43 事务更新 `flag=1`（`changedRows=4`，配牌 SQL 复查 `stillServableAmong40to43=[]`，未重启服务，健康检查 `ok:true`）。追加拍板①②（CurseEffect 三种 Times 统一 1×N、`workExplosion` 追加 `Production()` 参数复现门禁并移除临时 `COMBO_EXEMPT_FINGERPRINTS`）：Node **21/21 passed**、EditMode 两批 **136/136 passed**（见 §9，与上文早期线上状态冲突时以 §9 为准）。
> Note: 四层客户端/编辑器防御、路线 A 双轨字段、`forced_reason = "cascadeWork"` 白名单与手工 flag 40–43 均已落地。剩余线上生效动作按用户拍板边界未执行：① ECS 部署新版 `server.js` 并 `pm2 restart`（需用户另行明确确认；未部署前线上不会入库 `workExplosion` 组合，也不会存 `forced_reason='cascadeWork'`，但不影响平局本身与 `decks.flag` 手工拦截）；② 用 `--post` 实发上传 40 的最小爆炸证明以注册进 `combos`（依赖 ① 先完成）；③ 合入后全量 109 份卡组的完整 dry-run 批扫（本次已对核心受害候选 40–43 实测通过，完整批扫可在干净单会话工作区用非阻塞小切片跑）。

## Scope

修复「单层非递归效果循环（不推高 `chainDepth`）在单次翻开内部自激放大，绕过疲劳、L0 翻开数预算与 criterion v2 牌序循环判据，导致客户端卡死/内存爆涨」的盲区。交付物：

1. 核心预算账本：`CombatBudgetGuard` 新增 `CascadeWork` 单次揭示级联工作量预算（确定性原子工作量计量，超额锁存 L0 平局熔断）。
2. 容器与副作用热点接线：事前整批配额 + 熔断短路 + `GiveAttackToXFriendly_BasedOnIntSO` 的 O(N²) 去重与动态读值快照化。
3. 表现层硬上界：`EffectRecorder` 动画请求限流与 `CloseOpenedChain` O(1) 有界日志。
4. Infinity Gate 批扫、最小化、poster 过滤、服务端 `combos` 入库与 `forced_reason` 上报的全链路闭环。
5. EditMode 安全红→绿测试、遥测阈值标定与非阻塞 dry-run 批扫验收。

---

## 1. 事故复盘与根因

### 1.1 涉事卡组与线上暴露面

- 批扫输入：`tools/outputs/decks_current.json` 共 109 份卡组，`gameVersion` 全部标 `0.2.0`。其中只有 4 份同时含 `HEXBLADE` 与 `CURSE_THIRST_SHAMAN_4.0`：`DeckId` 40–43（均为玩家 `#1299` 的第 3–6 局 session）。
- `DeckId=40` 精确卡表（8 张）：
	`BLACKSMITH_4.0` ×2、`ELITE_REVIVER`、`UTILITY_ODDS_1`、`CURSE_THIRST_SHAMAN_4.0`、`RELIC_WHITE_BANNER`、`UTILITY_REROLL_1`、`HEXBLADE`。
- 这不是纯编辑器工具问题。`GameEventListener → CostNEffectContainer → Effect` 跑在真实战斗逻辑路径上，疲劳与 L0 都只在两次揭示之间检查：
	- 当前 Infinity Gate 对这类「跨回合数值正反馈爆炸」全盲（扫描会判 `clean`，服务端 `decks.flag` 不会 flag，`combos` 库也不会收录），若匹配池里有含此组合的 ghost，线上没有任何一道防线能在进程卡死前保护玩家。
	- 普通对局玩家 HP 只有几十，爆炸前期打不到 HP 时容易被「几刀秒了」掩盖；一旦配合护盾、高血、内战互相喂诅咒或特定洗序拖到 20 圈左右，玩家客户端就会在一次翻开内耗尽 CPU/内存崩溃（进程直接死掉，连 L0 平局结算都走不到，还可能丢掉当局结算上报）。

### 1.2 实测 prefab 绑定与自激回路（全部读自 YAML 与源码，非推测）

下表事件名已把 GUID 还原为资产名；容器调用均经 `CostNEffectContainer.InvokeEffectEventVoid`：

| 卡（路径均已核实存在） | 关键序列化值 | 监听事件 | 容器 `effectEvent` 绑定 |
|---|---|---|---|
| `HEXBLADE`（`Assets/Prefabs/Cards/4.0/1_Uncommon/HEXBLADE.prefab`） | `cardType: 1`（Creature），`printedAttack: 0`；同一 `GameEventListener` 下挂两个容器 | `onMeRevealed` | ① `Attack`（`AttackEffect`）② `EnhanceCurseTimes_BasedOnAttack`（`CurseEffect`） |
| `CURSE_THIRST_SHAMAN_4.0`（`Assets/Prefabs/Cards/4.0/1_Uncommon/CURSE_THIRST_SHAMAN_4.0.prefab`） | `cardType: 1`，`printedAttack: 1`；`AttackGiverEffect.ownerIntSO = EnemyCursePowerCount`（资产名，`enemyIntSO = OwnerCursePowerCount`），`statusEffectLayerCount: 1, xFriendlyCount: 0, yFriendlyLayerCount: 1` | `onMeRevealed` | 同一 `GameEventListener` 下依次：① `Attack`（`AttackEffect`）② `GiveAttackToXFriendly_BasedOnIntSO`（`AttackGiverEffect`） |
| `BLACKSMITH_4.0` ×2（`Assets/Prefabs/Cards/4.0/0_Common/BLACKSMITH_4.0.prefab`） | `cardType: 1`，`printedAttack: 2`；`AttackGiverEffect.xFriendlyCount: 1, yFriendlyLayerCount: 1` | `onMeRevealed` | 同一 `GameEventListener` 下依次：① `Attack` ② `GiveAttackToXFriendly` |
| `ELITE_REVIVER`（`Assets/Prefabs/Cards/4.0/0_Common/ELITE_REVIVER.prefab`） | `cardType: 1`；`ReviveEffect` 带 `targetSelector`（`enhancedOnly:1`、`creatureFilter:1`、`excludeSelf:1`、`oncePerRound:1`、`delayedRevive:0`） | `onMeRevealed` ×2（两个 listener） | `Attack` 与 `ReviveMyCards`（`ReviveEffect`） |
| `RELIC_WHITE_BANNER`（`Assets/Prefabs/Cards/4.0/1_Uncommon/RELIC_WHITE_BANNER.prefab`） | `cardType: 0`（None，非生物，不进 `IsCreature` 候选） | `BeforeRoundFinished`（资产名即回合开始点，`Assets/Scripts/Editor/Headless/HeadlessCardBridge.cs:25` 映射为 `beforeRoundStart`） | `StageCardWithMaxAttack`（`StageEffect.cs:137`） |
| `UTILITY_ODDS_1` / `UTILITY_REROLL_1`（`Assets/Prefabs/Cards/4.0/0_Common/`） | 效用被动，无上述 GameEventListener | — | — |

自点火与指数递推（令 `H = HEXBLADE.GetAttack()`，`C = 敌方 JU_ON 的总攻击力`）：

1. `C` 的精确定义：`ValueTrackerManager.UpdateEnemyCursePowerCount`（`Assets/Scripts/Managers/ValueTrackerManager.cs:167-212`）遍历 `combinedDeckZone` + `revealZone` 中 `myStatusRef == enemyPlayerStatusRef && cardTypeID == curseCardTypeId.value`（`JU_ON`）的卡并累加 `GetAttack()`。
2. 自点火无需敌方自带诅咒：`HEXBLADE` 的 `EnhanceCurseTimes_BasedOnAttack`（`Assets/Scripts/Effects/CurseEffect.cs:63-70`）调用 `EnhanceCurse(1)` → `EnhanceEnemyCurseWithConfig`（`Assets/Scripts/Effects/EffectScript.cs:198-216`）用 `FindCardWithTypeID(curseCardTypeID, myCardScript.theirStatusRef)` 找敌方诅咒；找不到且 `cardPrefab` 非空（绑的就是 `JU_ON.prefab`）时调用 `CreateCurseCardForSide`（`EffectScript.cs:246-256`）→ `CombatFuncs.me.AddCard_TargetSpecific` 在敌方侧创建 `JU_ON`（放进 `combinedDeckZone[0]`，`isNewlyCreated = true`），再对这张 `JU_ON` 加 `attackAmount` 点攻击。
3. 起爆过程：
	- 初始 `H = 0` 时 `EnhanceCurseTimes_BasedOnAttack` 循环 0 次；`BLACKSMITH_4.0` 的 `GiveAttackToXFriendly` 每次给随机 1 张友方卡 `+1` 攻（`Assets/Scripts/Effects/StatusEffect/AttackGiverEffect.cs:181-205` → `ApplyAttackCore`），几圈内 `H` 被垫到 `>= 1`。
	- 一旦 `H >= 1`，`HEXBLADE` 翻开即生成/强化敌方 `JU_ON`，使 `C > 0`。
	- `SHAMAN` 翻开时 `GiveAttackToXFriendly_BasedOnIntSO`（`Assets/Scripts/Effects/StatusEffect/AttackGiverEffect.cs:207-251`）用 `GetIntSOForOwner` 取到己方 `ownerIntSO = EnemyCursePowerCount`，循环 `C` 次，每次在 `IsCreature && !IgnoresAttackBuffs` 的 5 张己方候选（`BLACKSMITH_4.0`×2、`ELITE_REVIVER`、`SHAMAN`、`HEXBLADE`）里随机抽 1 张 `+1` 攻 → `H` 每次翻开平均净增 `+C/5`。
	- `HEXBLADE` 每次翻开执行 `H` 次 `EnhanceCurse(1)` → 敌方 `JU_ON` 每次净增 `+H` 攻。
4. 忽略 `ELITE_REVIVER` 置顶与 `RELIC_WHITE_BANNER` Stage（它们只改变曝光顺序、通常进一步提高循环卡曝光率），单圈均值递推近似为：
	- `C_{n+1} = C_n + H_n`，`H_{n+1} ≈ H_n + C_n / 5`
	- 对应矩阵主特征值 `λ = 1 + 1/√5 ≈ 1.447`（每圈约增长 45%）。
	- 从 `C` 的个位数量级起步，到第 26–28 圈 `C` 已达数万量级（此时累计翻开仅约 210–250 次，远低于批扫钳制值 `ScanGuardTotal = 400` 与生产 `maxTotalReveals = 1500`）；第 32–33 圈 `C` 破百万。这与现场 `LAP=27` 打印后永久停住、CPU 单核打满 20 分钟、工作集涨到 2.24 GB 的现象精确吻合。

### 1.3 一次循环内部的真实复合放大（为什么 LAP=27 后 20 分钟无任何输出）

爆点不在抽象「循环多」，而是多层非线性放大叠加：

1. 单层扁平 `for` 循环次数无上限，且上界本身被正反馈推高：
	- `GiveAttackToXFriendly_BasedOnIntSO`（`AttackGiverEffect.cs:207-251`）循环条件写的是 `i < intSO.value`（每轮重读 SO 字段；循环内虽不跑 `UpdateAllTrackers`，但写法本身无快照保护）。
	- `EnhanceCurseTimes_BasedOnAttack`（`CurseEffect.cs:63-70`）虽把 `times` 存了局部变量，但次数等于 `GetAttack()`，本身就被正反馈推高。
2. 每次循环迭代的「对象 + 事件 + recorder」放大：
	- 每次 `ApplyAttackCore`（`EffectScript.cs:149-194`）：`CollectFriendlyCards` 列表分配与 `Rng.Next`，然后发 **4 次 `GameEvent` 广播**（`onAnyCardGainedAttack`、`onMeGainedAttack`（`RaiseSpecific` 内部调用 `target.GetComponentsInChildren<GameEventListener>()`，见 `Assets/Scripts/SOScripts/GameEvent.cs:90`，每次分配新数组）、`onFriendlyCardGainedAttack`、`onEnemyCardGainedAttack`），再 `ModifyAttack`（`Assets/Scripts/Card/CardScript.cs:433-437` `attackGrowth += delta`），最后向当前打开的 `recorder.animationRequests`（`Assets/Scripts/Managers/EffectRecorder.cs:14` 普通 `List`）`Add` 一条 `AnimationRequest`。
	- 每次 `EnhanceCurse(1)` 走 `ApplyAttackToCardWithProjectileCore`（`EffectScript.cs:258-300`）：除了 `ApplyAttackCore` 的 1 条 `AttackChange` 请求 + 4 次广播，还额外发 `onEnemyCurseCardGainedAttack`（`:268`）并**再 `Add` 一条 `PopUp` 或 `MoveToPopUpPosition` 请求**（`:285-298`）。
	- 即每 1 点诅咒加攻 = **至少 2 条 `AnimationRequest` + 5 次 `GameEvent.Raise` + 多次列表/组件查询分配**。`C` 到几万时，一次 `EnhanceCurseTimes_BasedOnAttack` 就能往**同一个尚未关闭的 recorder** 塞进十几万条请求。
3. 隐藏的第二个 O(N²) —— `GiveAttackToXFriendly_BasedOnIntSO` 循环末尾去重：
	- `AttackGiverEffect.cs:236-248` 循环结束后遍历 `targetCards`（长度 = 循环次数 `N`），对每个元素执行 `uniqueTargets.IndexOf(...)`。即使候选只有 5 种卡，`targetCards` 列表本身有 `N` 项，`IndexOf` 平均要扫到列表中后部才命中 → 总开销 **O(N²)** 引用比较。`N = 30,000` 时一次调用就是数亿次比较，原生 CPU 单核在 `for` + `IndexOf` 中空转数分钟且没有任何日志输出。
4. 第四层放大：`CloseOpenedChain()` 的无条件 O(N²) 字符串拼接，`TestRunSilence` 挡不住：
	- `Assets/Scripts/Managers/EffectChainManager.cs:252-291`（具体 `:271-281`）：
		`for (int i = 0; i < rec.animationRequests.Count; i++) { reqSummary += "[" + i + "]" + rec.animationRequests[i].type; }`
		并把 `closedChainInfo` 作为实参传给 `TestManager.Log`。
	- C# 参数在调用前**先完整求值**：`TestManager.LogInternal` 里的 `TestRunSilence` 检查（`Assets/Scripts/Managers/TestManager.cs:375`）在字符串已经拼完之后才执行。因此 `TestManagerLogSilencer` 在 `RunBudgetSim` 里开启静音**完全省不掉**这次 O(N²) 拼接（`N = 30 万` 时是 TB 级字符拷贝）。即便动画请求内存能撑住，链一关闭也会死在字符串拼接上。

### 1.4 为什么现有五道防线一道都没拦住

| 现有防线 | 判定机制与检查时机（源码位置） | 对本事故为何失效 |
|---|---|---|
| 疲劳时钟（overtime / reveal fatigue） | 只在两次翻开之间按 `totalCardsRevealed` / 回合数触发（`CombatManager` 揭示流程、`Assets/Scripts/Editor/Headless/RunBudgetSim.cs:234-242`） | 单次翻开内部的 `for` 循环不返回，永远到不了下一次翻牌边界 |
| L0 翻开数预算 `CombatBudgetGuard`（`maxRevealsPerRound=200`、`maxTotalReveals=1500`；批扫 `GuardTotal` 被 `InfinityBatchScan.ScanGuardTotal = 400` 钳到 400，`InfinityBatchScan.cs:65,248`） | `NotifyReveal` 只在每翻开一张牌后调用一次（`CombatBudgetGuard.cs:163-200`；sim 在 `RunBudgetSim.cs:240`）；`RoundForceClearActive` 只在外层 `TriggerRevealedCardEffect`（`CombatManager.cs:1153`）挡下一次翻开 | 爆炸发生在**一次翻开的逻辑体内部**：lap 26–28 累计翻开才 ~230 次，碰不到 400/1500；当前正在跑的循环对 `ConclusionTripped` 一无所知。另注：`RunBudgetSim.Options.LoopDetection()` 本身保留 `GuardTotal = 1500`（`RunBudgetSim.cs:34`），400 是 `InfinityBatchScan.BuildBoundedDetectionOptions` 钳出来的扫描上限 |
| L0 `chainDepth` > 99 阻断 | 统计 `InvokeEffectEvent` 嵌套递归深度（`EffectChainManager.cs:184-214`） | 爆炸循环是**不调用容器的扁平 `for` 循环**，`chainDepth` 全程只有 1–2（这正是「单容器防爆」要补的盲区） |
| L1 `CombatArrangementCycleDetector`（`SuspectedInfinite = ArrangementCycleTripped`） | criterion v2 要求同一回合内牌序周期重复 `TripCycles >= 8` 且 `TripRoundStarved`（`RunBudgetSimTests.cs:46-49` 正样本断言） | 本组合放大周期是**一整圈、跨 Start Card 洗牌回合边界**，单回合翻开数十张且洗牌后牌序变化；按 v2 定义它就不是「回合内饿死型牌序循环」，即使不内存爆炸也不会 trip |
| 动画播放与结算（`RecorderAnimationPlayer` / `CloseOpenedChain`） | 逻辑阶段全部跑完、链关闭后才播放动画（two-phase） | 逻辑阶段的循环与 `AnimationRequest` 捕获就先在内存/GC/字符串拼接里爆炸了，根本走不到播放阶段 |

额外背景：批扫用 `DefaultDummyHp = 100000000`（`Assets/Scripts/Editor/Headless/InfinityAttribution.cs:91`，1 亿血木桩，`DefaultDummySize = 3` 在 `:84`）本意是让「自熄型循环」不能靠打死木桩提前结束。副作用是：这套在普通玩家身上会靠攻击打死对手的牌组，在 1 亿血木桩面前 HP 检查（`RunBudgetSim.cs:232`）永不触发，得以毫无阻拦地把数值滚到百万、千万级，先把宿主进程打死。

### 1.5 为什么现有 Infinity Gate 判据连「降级结果」都会误判成 clean

`InfinityBatchScan.ScanCandidate`（`Assets/Scripts/Editor/Headless/InfinityBatchScan.cs:602-608`）原文逻辑：

```csharp
result.unbounded = trip.SuspectedInfinite;

if (!trip.SuspectedInfinite)
{
	result.status = StatusClean;
	return;
}
```

`BudgetTripReport.SuspectedInfinite` 严格等于 `ArrangementCycleTripped`（`Assets/Scripts/Editor/Headless/BudgetTripReport.cs:72-75`）。这意味着：**只要只给客户端加上熔断而不改扫描判据，`deck 40` 从「卡死进程」变成「L0 强制平局收束」后，批扫会把它判为 `StatusClean` 放行线上**——把一颗定时炸弹盖上「干净」章。所以 Infinity Gate 闭环是本修复不可分割的一部分（§4.5）。

### 1.6 与零攻空挥改动的无关性（排除回归嫌疑）

- 正反馈链的加攻全部走 `ApplyAttackCore` → `ModifyAttack`（直接 `attackGrowth += delta`），加攻对象是**敌方 `JU_ON`（Token，`cardType: 2`）**与**己方 Creature（`cardType: 1`）**，完全不经过 `AttackEffect.Attack()` 的 `GetAttack() <= 0` 空挥分支（零攻空挥改造点）。
- `HEXBLADE`、`SHAMAN`、`BLACKSMITH_4.0` 的 `Attack` 容器在数值膨胀前已按自身 `GetAttack()` 正常结算；即使没有零攻空挥规则，`EnhanceCurse` / `GiveAttackToXFriendly` 的扁平 `for` 循环与 `AnimationRequest` 无上限追加也原样存在（该引擎结构自 4.0 step-5 起就在）。

---

## 2. 目标与非目标

### 2.1 目标

- G1（确定性硬上界）：任何单次揭示级联（generation）内执行的原子副作用循环总工作量有确定上界 `maxCascadeWorkUnitsPerCascade`。计量用**确定性逻辑计数**（原子副作用次数），**不用 wall-clock 秒表**——秒表受 CPU 负载/机型影响，同一 seed 在不同机器上熔断点不同，会破坏 `Rng` 决定论与 `DeterminismDigest` 复现。
- G2（熔断即强制平局，不扣心）：触发预算即锁存 L0 全局熔断（新增 `BudgetCapKind.CascadeWork`），复用 `ConclusionTripped` / `ForceConcludeCombat` / `PhaseManager` `CombatOutcome.DrawForced` 结算：双方 HP 不改、不扣心、自动完成结算，并带独立 `forced_reason = "cascadeWork"`。
- G3（熔断即刹停，零二次爆炸）：熔断锁存后，后续链式反应调进来的容器、加攻、诅咒强化立即短路返回；`EffectRecorder.animationRequests` 有硬上限；`CloseOpenedChain` 日志摘要 O(1) 有界且静音时零字符串分配。
- G4（正常构筑零回归）：阈值高于合法高攻构筑单级联峰值一个数量级（先遥测标定）；不破坏刚落地的零攻空挥、多段攻击、批式反应（`batchContextSource`）、once-per-round 门控循环与 criterion v2 牌序循环判定。
- G5（Infinity Gate 端到端闭环）：触发 `CascadeWork` 熔断的候选卡组绝不落 `StatusClean`；经 ddmin 最小化 + 1-minimal + 多 seed 稳定验证的最小爆炸核心才能进入 `combos` 库封禁线上同类组合，未证明的进入 `StatusUnresolved` 供人工复核。

### 2.2 非目标（明确不动）

- 不改 `BudgetCapKind` 已有枚举值（`None=0, Rounds=1, TotalReveals=2`），不改 `chainDepth` 阈值 99、`MaxIterations` 或 `oncePerRound` 门控。
- 不把普通 `BudgetCapConcluded`（仅 `Rounds` / `TotalReveals` 触发的回合经济超时）改成 `unbounded` / `flag` 判据——保留 2026-09-19 §15/§26 决议对门控循环（如 `GRAVE_HEXER`）的误伤保护（`BudgetTripReport.cs:7-12`、`RunBudgetSimTests.cs:60-76`）。
- 不改 `SuspectedInfinite` 的定义（继续严格等于 `ArrangementCycleTripped`），不改 `DefaultDummyHp` / `DefaultDummySize` 标准测试口径，不改 `DeterminismTracker` 的摘要输出格式（避免 digest golden 测试大面积失败）。
- 不改 Python `tools/scripts/one_deck_damage_sim.py`（Infinity Gate 正式判据只走 C# `RunBudgetSim`）。

---

## 3. 总体设计（四层防御）

- 层 A（核心保险丝 + 源头配额）：`CombatBudgetGuard` 维护单次级联工作量账本。所有由数值驱动的 `for` 循环在循环前调用 `ConsumeCascadeWorkUpTo(requested)` 一次性申请配额，超额时**整批拒绝执行（返回 0）并立即锁存 `CascadeWork` 全局熔断**。
	- 事前整批配额的关键优势：申请 30 万次而预算只剩几千时，**那 30 万次循环一次都不执行**（直接返回 0 并熔断），不像「循环体内每次累加」那样熔断前还要把剩余额度跑完。这让熔断本身耗时 O(1)、零额外内存分配，并让测试在几百毫秒内完成。
- 层 B（熔断后全链刹停）：`CostNEffectContainer.InvokeEffectEvent()` 最开头、`ApplyAttackCore` / `EnhanceEnemyCurseWithConfig` 入口检查 `CascadeWorkTripped` 立即返回，掐断熔断后剩余链式广播的尾部放大。
- 层 C（表现层内存与日志硬上界）：`EffectRecorder.TryAddAnimationRequest` 限制单个 recorder 的纯表现请求数量（带 `onComplete` 回调的请求绝不丢弃）；`EffectChainManager.CloseOpenedChain()` 改用 `StringBuilder` 有界摘要 + `TestRunSilence` 短路。
- 层 D（Infinity Gate 判据闭环）：`BudgetTripReport` 新增 `WorkExplosionTripped` 事实字段（不改 `SuspectedInfinite`），`RunBudgetSim` 透传，`ComboMinimizer` 支持判据委托，`InfinityBatchScan` 对 `WorkExplosion` 走独立最小化与双轨入库判定（具体字段路线由 §7 决策 2 拍板）。

---

## 4. 分文件详细设计

### 4.1 层 A1：`Assets/Scripts/Managers/CombatBudgetGuard.cs`

现有结构（已核实）：

- `enum BudgetCapKind { None = 0, Rounds, TotalReveals }`
- `BudgetCapConclusion.ForcedReason` 按 kind 映射 `"rounds"` / `"totalReveals"`；`DescribeReason()` 输出可读原因。
- `LatchGlobalConclusion(BudgetCapKind kind, int completedRounds, int totalCardsRevealed, int poolSize, int currentRound)`（`:202-225`，`private`）：锁存 `_concluded = true`、`RoundForceClearActive = true`、`ConcludeRequested = true`、`ConclusionTripped = true`、`Conclusion = new BudgetCapConclusion(...)`，并 `PlayModeTrace.Anomaly("budget-global-cap", ...)`。**保留它「不在循环内直接调 `ForceConcludeCombat`、不清空 recorder」的现有设计**（rev.4 ruling 【2】），外部收束仍由 `CombatManager` L0 重试分支完成。

改动项：

1. 枚举与字符串映射（append-only）：
	- `BudgetCapKind` 末尾追加 `CascadeWork = 3`（保持 0/1/2 显式数值不变）。
	- `BudgetCapConclusion.ForcedReason` 映射增加 `"cascadeWork"`；`DescribeReason()` 增加 `"cascade work budget exceeded"` 描述。

2. 新增配置与状态字段：
	```csharp
	[Header("Cascade Work Budget (single-container explosion fuse)")]
	[Tooltip("Max atomic loop work units per reveal cascade before forcing a draw. 0 disables the fuse but still accumulates PeakCascadeWork for calibration.")]
	public int maxCascadeWorkUnitsPerCascade = 10000;

	public int CascadeWorkUsed { get; private set; }
	public int PeakCascadeWork { get; private set; }
	public bool CascadeWorkTripped { get; private set; }
	private int _lastKnownPoolSize;
	private int _lastKnownRound = 1;
	```
	字段生命周期（与 `PeakCascadeDepth` 模式对齐，`PeakCascadeWork` 记整场最大单级联值）：
	- `CascadeWorkUsed`：当前级联已用量，在每次揭示/阶段边界重置。
	- `PeakCascadeWork`：整场战斗内「单级联 `CascadeWorkUsed` 最大值」，跨揭示累积只增不减，只在 `ResetState()`（新一场战斗）清零——这样才能用于遥测标定整场最高峰值。
	- `CascadeWorkTripped`：本局是否已触发过 `CascadeWork` 熔断，只在 `ResetState()` 清零（独立布尔字段，不靠 `Conclusion.kind` 推导，语义最直白）。

3. 核心接口：
	```csharp
	public void ResetCascadeWork()
	{
		if (CascadeWorkUsed > PeakCascadeWork) PeakCascadeWork = CascadeWorkUsed;
		CascadeWorkUsed = 0;
	}

	public int ConsumeCascadeWorkUpTo(int requestedIterations)
	{
		if (requestedIterations <= 0) return 0;
		if (_concluded || CascadeWorkTripped) return 0;

		if (maxCascadeWorkUnitsPerCascade <= 0)
		{
			CascadeWorkUsed += requestedIterations;
			if (CascadeWorkUsed > PeakCascadeWork) PeakCascadeWork = CascadeWorkUsed;
			return requestedIterations;
		}

		int remaining = maxCascadeWorkUnitsPerCascade - CascadeWorkUsed;
		if (requestedIterations <= remaining)
		{
			CascadeWorkUsed += requestedIterations;
			if (CascadeWorkUsed > PeakCascadeWork) PeakCascadeWork = CascadeWorkUsed;
			return requestedIterations;
		}

		// Crossing the fuse rejects the whole batch (returns 0) so runaway loops never execute
		// even their leftover allowance, then latches the shared L0 forced-draw conclusion.
		CascadeWorkUsed = maxCascadeWorkUnitsPerCascade;
		if (CascadeWorkUsed > PeakCascadeWork) PeakCascadeWork = CascadeWorkUsed;
		CascadeWorkTripped = true;
		LatchGlobalConclusion(
			BudgetCapKind.CascadeWork,
			Mathf.Max(0, _lastKnownRound - 1),
			GetCurrentTotalRevealsSafe(),
			_lastKnownPoolSize,
			_lastKnownRound);
		return 0;
	}
	```
	- `GetCurrentTotalRevealsSafe()`：私有辅助，返回 `CombatManager.Me != null ? CombatManager.Me.totalCardsRevealed : 0`（判空 `CombatManager.Me`）。注意若 `CombatManager.Me.totalCardsRevealed` 字段在当前版本叫 `totalCardsRevealed`（与 `NotifyReveal` 参数名一致，实施时以 `CombatManager.cs` 字段声明为准）。
	- `_lastKnownPoolSize` 与 `_lastKnownRound`：在 `NotifyReveal(int cardsRevealedThisRound, int totalCardsRevealed, int poolSize, int currentRound)`（`:163`）和 `NotifyRoundStart`（两个重载）里同步缓存 `poolSize` / `currentRound`，保证 `ConsumeCascadeWorkUpTo` 在无头测试或回合间隙触发时也有合法参数且不 NRE。
	- `ResetState()` 中追加：`CascadeWorkUsed = 0; PeakCascadeWork = 0; CascadeWorkTripped = false;`。`LatchGlobalConclusion` 与 `_concluded` 检查双重保证只锁存一次。

4. 级联边界挂钩（零 `CombatManager.cs` 改动，遵守 god file 规则）：
	- 挂钩点：`Assets/Scripts/Managers/EffectChainManager.cs:298` 的 `ResetGenerationGuards()` 方法开头加一行：
		`if (CombatBudgetGuard.Me != null) CombatBudgetGuard.Me.ResetCascadeWork();`
	- 依据：`ResetGenerationGuards()` 已经是全部「单次揭示/阶段生成代结束」边界的公共收口——生产在 `CombatManager.cs:280, 668, 935, 966, 1371`（含 `ForceConcludeCombat` 内的 `:1371`）调用，`RunBudgetSim.cs:277` 在每次揭示循环末尾调用，编辑器测试与 `DrainChains` 也复用同一语义；注释明确写了「Phase/reveal boundary reset ... Mid-cascade chain closes must NOT call this」。挂在它的实现里，不用往 `CombatManager.cs` 加一行代码，且 `RunBudgetSim` 自动获得完全相同的级联重置时机。

### 4.2 层 B：`CostNEffectContainer.InvokeEffectEvent()` 熔断早退

文件：`Assets/Scripts/Card/CostNEffectContainer.cs`（`InvokeEffectEventVoid` 在 `:69-72` 调 `InvokeEffectEvent()`；`InvokeEffectEvent()` 在 `:74-139`）。

在 `InvokeEffectEvent()` 第一行（`:75` 之前，即 `_costNotMetFlag = 0;` 和 `checkCostEvent?.Invoke()` 之前）插入：

```csharp
if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.CascadeWorkTripped)
{
	return CostCheckResult.Success();
}
```

三条红线约束（必须遵守，附理由）：

1. 位置必须早于 `checkCostEvent?.Invoke()` 与 `:117-118` 的 `CheckShouldIStartANewChain` / `MakeANewEffectRecorder`：此处尚未做任何 recorder 压栈/chain 打开/成本消耗，直接 return **不会留下未弹出的 `currentEffectRecorder` 或未配对的 chain**。若错误地放在 `:120` 之后 return，会跳过 `:136` 的 `PopCurrentRecorder()` 导致 recorder 栈永久错位。
2. 返回值用 `CostCheckResult.Success()`（与 `:115`、`:138` 既有返回完全一致），不用 `new CostCheckResult(false)`——后者会伪造「cost 未满足」语义并触发 `cost` 分支的 Shake recorder（`:81-99`）等副作用。
3. **只检查 `CascadeWorkTripped`，绝不改成检查 `RoundForceClearActive` 或 `ConclusionTripped`**：
	- `RoundForceClearActive` 在每回合翻牌上限触发时也会置 true（`CombatBudgetGuard.cs:186`），历史语义只是「剩余翻牌不触发 `onMeRevealed`」，链内反应仍按 rev.4 ruling 【2】跑完。若把它当容器总闸会改变现有 `RoundForceClear` 行为并打破 `CombatBudgetHardStopTests` 金标。
	- 只针对新的 `CascadeWorkTripped` 做严格停链，对旧预算行为零影响。

### 4.3 层 A2/A3：数值循环配额接线清单

统一循环模板（每个接入循环使用）：

```csharp
var guard = CombatBudgetGuard.Me;
int allowed = guard != null ? guard.ConsumeCascadeWorkUpTo(times) : times;
for (int i = 0; i < allowed; i++)
{
	if (guard != null && guard.CascadeWorkTripped) break;
	// ... existing loop body ...
}
```

`guard.CascadeWorkTripped` 检查放在循环内首行的原因：`ConsumeCascadeWorkUpTo` 只保证了「本次循环申请量本身没超预算」，但**循环体内部如果又调用了别的子效果循环（例如某 AoE 循环里触发了诅咒强化循环）并超额熔断**，外层剩余迭代必须立刻停，不能拿着旧配额继续跑。

已核实必改项（精确路径与行号）：

1. `Assets/Scripts/Effects/StatusEffect/AttackGiverEffect.cs:207-251` `GiveAttackToXFriendly_BasedOnIntSO()`（本事故头号爆点）：
	- 保留现有前置校验与候选收集语义不变，进入循环前先把次数快照为局部变量 `int times = intSO.value;`（消除循环条件反复读 SO 字段的隐患），再过 `ConsumeCascadeWorkUpTo(times)`。
	- **同步消除 O(N²) 去重**：将 `:236-248` 的 `targetCards` → `uniqueTargets.IndexOf` 去重改为「`List<CardScript>` 保序 + `HashSet<CardScript>` 判重」（`if (t != null && seen.Add(t)) uniqueTargets.Add(t);`）。首次出现顺序与 `List.IndexOf` 去重结果 **100% 完全一致**，因此未触发熔断的正常构筑行为与显示零变化，复杂度从 O(N²) 降为 O(N)。

2. `Assets/Scripts/Effects/CurseEffect.cs`：
	- `EnhanceCurseTimes_BasedOnAttack()`（`:63-70`）：套模板。
	- `EnhanceCurseTimes_BasedOnIntSO()`（`:52-61`）：套模板（原本已有 `int times = intSO.value` 快照）。
	- `EnhanceCurseTimes_BasedOnTypeIDCount()`（`:72` 起）及本文件内 grep 出的其余按次数 `for` 循环：套模板。

3. `Assets/Scripts/Effects/EffectScript.cs`（熔断后短路闸，零计费、不重复扣点）：
	- `ApplyAttackCore(...)`（`:149` 方法开头）：加 `if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.CascadeWorkTripped) return false;`。
		理由：一次拦截同时关掉加攻、`ModifyAttack`、4 次 `GameEvent.Raise`（含昂贵的 `RaiseSpecific` 数组分配）和 `AttackChange` recorder 追加，防止熔断后的残余监听器调用继续制造连锁。
	- `EnhanceEnemyCurseWithConfig(...)`（`:198` 方法开头）：加 `if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.CascadeWorkTripped) return;`（熔断后不再创建新 `JU_ON` 卡、不再强化诅咒）。
	- **计费唯一性原则**：工作量计数只在 `ConsumeCascadeWorkUpTo` 发生，`ApplyAttackCore` / `EnhanceEnemyCurseWithConfig` 只做布尔短路检查，不做二次扣费（杜绝双重计费导致阈值语义混乱）。

4. `Assets/Scripts/Effects/AttackEffect.cs`：
	- `AttackTimes(int times)`（`:39-68`）与 `AttackSelfTimes(int times)`（`:95-116`）：把入口参数 `times` 过 `ConsumeCascadeWorkUpTo(times)` 得到 `allowed`，外层 `for` 循环用 `allowed` 并在循环首行检查 `CascadeWorkTripped` break。
	- **零攻空挥兼容性论证**：`AttackTimes` 现在的空挥分流在循环内部按段执行（0 攻走空挥分支，正攻走伤害分支），外层套一层 `allowed` 对正常 `times`（1–10 段）原样返回 `allowed == times`，空挥段数与普通多段段数完全不变；只有段数本身被正反馈叠到预算量级时才熔断。

5. 其它副作用循环（Step 2 实施时用 `grep -n "for (" Assets/Scripts/Effects/` 逐文件核对补全）：
	- 重点检查 `Assets/Scripts/Effects/StatusEffect/StatusEffectGiverEffect.cs`（按 `intSO` 加状态层数的循环）、`AttackTimesGiverEffect.cs`、`BuryEffect.cs`、`StageEffect.cs`、`ReviveEffect.cs`、`HPAlterEffect.cs`、`CardManipulationEffect.cs` 中循环上界来自 `intSO.value` / `GetAttack()` / 牌堆 `Count` 的方法，统一套模板（实施前先 `glob` 核实各文件在 `Effects/` 下的确切子目录）。固定 1–2 次的微型循环不改，保持 diff 聚焦。

### 4.4 层 C：动画请求硬上界与 `CloseOpenedChain` O(1) 化

#### 4.4.1 `EffectRecorder` 限流（不改字段类型，保护约 35 处现有测试）

- 文件 `Assets/Scripts/Managers/EffectRecorder.cs`（`namespace DefaultNamespace`，`public class EffectRecorder : MonoBehaviour` 在 `:6`，`public List<AnimationRequest> animationRequests` 在 `:14`）。
- **保留 `animationRequests` 字段原类型不动**（Editor 测试直接 `.Add` / 读 `.Count`），新增方法与计数器：

	```csharp
	public const int MaxRequestsPerRecorder = 2000;
	public int droppedVisualRequests;

	public bool TryAddAnimationRequest(AnimationRequest req)
	{
		if (req == null) return false;
		if (req.onComplete != null)
		{
			// Callback-carrying requests may drive logic sequencing; their count is already
			// bounded by ConsumeCascadeWorkUpTo, so never drop them here.
			animationRequests.Add(req);
			return true;
		}
		if (animationRequests.Count >= MaxRequestsPerRecorder)
		{
			droppedVisualRequests++;
			return false;
		}
		animationRequests.Add(req);
		return true;
	}
	```

- 替换范围：用 grep 枚举 `Assets/Scripts` 下所有生产代码里的 `.animationRequests.Add(`（约 70 处：`EffectScript.cs` ~23、`ConsumeStatusEffect.cs` 8、`BuryEffect.cs` 3、`ReviveEffect.cs` 2、`HPAlterEffect.cs` 2、`AddTempCard.cs` 2、`ExileEffect.cs` 2、`StatusEffectGiverEffect.cs` 3、`AttackEffect.cs`、`CostNEffectContainer.cs:94` cost-fail Shake、`StageEffect.cs`、`StartCardShuffleEffect.cs`、`AttackTimesGiverEffect.cs`、`CardManipulationEffect.cs`、`CombatManager.cs:484,490` 等），全部改为 `TryAddAnimationRequest(...)`（`CostNEffectContainer.cs:94` 处 receiver 是 `recorder` 局部变量，同样改法）。Editor 测试里的 `.animationRequests.Add` 保留原样。

- **为什么丢弃 `onComplete == null` 请求绝对安全（已读源码核实）**：
	1. 逻辑数值在捕获期已结算：例如 `AttackChange` 在捕获时已经执行了 `ModifyAttack`（`EffectScript.cs:177` `attackGrowth += delta`）；播放时 `Assets/Scripts/Managers/RecorderAnimationPlayer.cs:1288-1328` 的 `AttackChange` 分支只调 `targetCardScript.CommitAttackDisplayDelta(request.statusEffectAmount)` 更新显示快照 `_displayAttack`（`CardScript.cs:357-361`：`_displayAttack = (_displayAttack ?? GetAttack()) + delta`）和粒子/提示，不改 `attackGrowth`。
	2. 显示快照会自愈：下一批动画播放前 `CommitDisplayState()`（`CardScript.cs:528-538`）把 `_displayAttack` 清回 `null`，牌面立即回落到真实 `GetAttack()`；不会出现少加一条请求导致牌面永久错位的漂移。
	3. 熔断后本就直接终局：`CascadeWorkTripped` 一旦锁存，战斗立即进入 L0 `DrawForced` 强制平局收束，不存在「带着被截断的中间状态继续打下一回合」。
	4. 带 `onComplete` 的请求永不丢弃：杜绝因截断 `onComplete` 回调而改变动画驱动的逻辑回调或连锁时机；它们的总量已由层 A 的循环配额封顶（单 recorder 带 `onComplete` 的请求数也是 `O(maxCascadeWorkUnitsPerCascade)` 有界量）。

#### 4.4.2 `EffectChainManager.CloseOpenedChain()` 有界日志（`Assets/Scripts/Managers/EffectChainManager.cs:252-291`）

- 把 `:271-281` 附近的 `closedChainInfo += ...` 与内层 `reqSummary += "[" + i + "]" + rec.animationRequests[i].type` 改为 `System.Text.StringBuilder` 构建，并加两条硬上界：
	1. 每个 recorder 最多展开前 **16** 条请求类型（`const int MaxLoggedRequestsPerChain = 16`），超出部分只追加 `"...(+" + (count - MaxLoggedRequestsPerChain) + " more)"` —— 单 recorder 的摘要长度从 O(N) 变成 O(1) 常数。
	2. 整段 `closedChainInfo` 摘要构建包在 `if (!TestManager.TestRunSilence)` 里（`TestManager.TestRunSilence` 是 `public static bool`，`Assets/Scripts/Managers/TestManager.cs:24` 已核实），非静音时才构造并传给 `TestManager.Log`——让 `RunBudgetSim` 静音模式下这里**零字符串分配**。
- **保留原方法其余全部逻辑不动**：打开记录器的关闭、清理与通知一行不删；尤其遵守 `:286-287` 注释：`chainDepth` 与 `generationGuardHistory` **不在** `CloseOpenedChain` 重置（它们只由 `ResetGenerationGuards` 重置）。

### 4.5 层 D：Infinity Gate 判据、最小化与入库闭环

#### 4.5.1 端到端链路事实（已读源码确认，实施前勿凭印象改）

1. 扫描判定：`InfinityBatchScan.cs:602-608`（见 §1.5），`StatusInfinite` 分支在 `:610-654`：先跑 `ComboMinimizer.Minimize(deck, seeds, dummySize, dummyHp, boundedOptions, limits.MinimizerMaxRuns, minimizerSeconds, shouldStop)`（`:614-615`），随后回填 `oneMinimal` / `truncated` / `multiSeedStable` / `minimizerRuns` / `truncationReason` / `strippedCards`（`:616-625`）并设 `result.status = StatusInfinite`（`:626`），再跑 `Production()` 遥测（`:636-640`），最后构造 `LoopReportBuilder.Build(attribution, minimized, seeds, trip)` 写入 `result.reportJson`（`:653-654`）。实施时核对 `Minimize` 在 `initialLoops == false` 时的返回字段形态，保证未循环分支不被误填成 `StatusInfinite`。
2. 最小化：`ComboMinimizer.Minimize`（`Assets/Scripts/Editor/Headless/ComboMinimizer.cs:88` 起）内部判定全部收敛到 `private static bool LoopsOnAllSeeds(List<GameObject> cards, IList<int> seeds, int dummySize, int dummyHp, RunBudgetSim.Options options, ref int runs, BudgetTracker tracker, ref bool halted, ref string haltReason)`（`:272-310`）——grep 已确认 `LoopsOnAllSeeds` 在 `:115`（初始全池检查）、`:146`（ddmin chunk 删减）、`:187`（utility passive 剥离）、`:232`（`IsOneMinimal` 逐一删卡验证）共 **4 处调用**，唯一的 `RunVsDummy` 判定点是 `:299`（实施时同时检查 `:95-264` 是否有旁路 `RunVsDummy` 用于 `MultiSeedStable`，若有则统一走同一判据）。
3. 报告 JSON：`LoopReportBuilder.Build(InfinityAttributionResult attribution, MinimizeResult minimized, IList<int> seeds, BudgetTripReport tripEvidence)`（`Assets/Scripts/Editor/Headless/LoopReport.cs:107-162`）写 `oneMinimal`（`:126`）、`truncated`（`:127`）、`multiSeedStable`（`:128`）、`mySide`（`:137`）、`unbounded`（`:143` `= tripEvidence.SuspectedInfinite`）、`tripSignal`（`:147-151`）与 `reproSeeds`（`:154-159` 来自 `seeds` 参数）。
4. 本地 poster 过滤（`tools/outputs/post_loop_reports.js:69-81` `postable(report, includeUnproven)`）：
	- 必须 `deck.status === 'infinite'`、`Number(deck.deckId) > 0`、`deck.reportJson` 非空、`deck.unbounded === true`（`:78`；注释 `:76-77` 写明 `--include-unproven` 也不放宽这条）。
	- 默认（不带 `--include-unproven`）还必须 `deck.oneMinimal === true && deck.truncated !== true && deck.multiSeedStable !== false`（`:80`）。
	- 上传 body（`:115-123` `postOne`）把 `deck.reportJson` 原样放进 `payload` 字符串，外加 `seed = parsed.reproSeeds[0]`（`:110`）、`signals = parsed.tripSignal + ' | batch-scan ' + deck.label`（`:111`）等包装字段，POST 到 `/api/loop-reports`。**结论：往 `LoopReport` / `DeckResult` 新增字段不会破坏 poster 的 POST body 字段结构。**
5. 服务端 `combos` 入库闸（`server/onedeck-api/server.js:775-791` `extractProvenCombo(payloadJson)`）：
	- 只解析 `payload` JSON 并检查：`report.mySide` 非空字符串数组（元素长 1–64，`:786`）、`report.oneMinimal === true`（`:781`）、`report.truncated !== true`（`:782`）、`report.multiSeedStable !== false`（`:783`）、**`report.unbounded === true`**（`:784`）。
	- **服务端不检查 `roundStarved` 或 `cycles`**（`roundStarved` 只出现在测试 fixture `server/onedeck-api/tests/combos.test.js:156` 中；拒绝用例见 `:219-223`）。满足上述条件即计算 `deckFingerprint(cards)` 注册进 `combos` 库（containment 规则：任何包含该最小组合的 ghost 都会被拦截）。
	- 服务端是跑在 ECS 上的 Node.js 服务（`server/onedeck-api/server.js`），**不会在服务端重跑 Unity sim**；它信任报告内的证明布尔位 + `mySide` 最小集。因此最小化的真实性与 `multiSeedStable` 的真实性完全由 C# 扫描端保证（§4.5.3 的种子自洽规则正是为此设计）。

#### 4.5.2 为什么 `CascadeWork` 熔断应当成为独立的可封禁危害证明，同时不推翻 §26

- `Rounds`（60 回合）/ `TotalReveals`（1500 次）是**回合经济预算**：一个被 `oncePerRound` 等机制门控的卡组只是打得久、每回合增幅有限，L0 强杀它不等于它有无限自激循环——这正是 §26 不把 `BudgetCapConcluded` 当 `flag` 判据的原因（`BudgetTripReport.cs:7-12`）。
- `CascadeWork` 衡量的是**单次揭示内部的原子副作用迭代总量**，与回合推进无关：在疲劳、费用、回合门控甚至第二次翻牌都没机会介入的一次翻开内部，试图执行超过数万次副作用循环，本身就是「单级联正反馈爆炸」的直接证据。
- 保护不误伤的配套保证（两层）：
	1. 阈值经遥测标定到正常构筑最大峰值的 ≥10 倍（§4.7），正常构筑永远碰不到 `CascadeWork` 熔断。
	2. 进入 `combos` 库的门槛与 criterion v2 完全同级严格：**必须 ddmin 1-minimal + 未截断（`truncated == false`）+ 多 seed 稳定（`multiSeedStable == true`）+ 最小子集本身在所有验证 seed 上复现 `WorkExplosionTripped`**。未通过全部证明的只进 `StatusUnresolved`，绝不进 `combos`。

#### 4.5.3 数据模型、最小化与扫描分支（两条字段路线，由 §7 决策 2 拍板）

公共部分（无论选路线 A 还是路线 C 都要做）：

1. `BudgetTripReport`（`Assets/Scripts/Editor/Headless/BudgetTripReport.cs`）：
	- 新增 `public bool WorkExplosionTripped;` 与 `public int PeakCascadeWork;`。
	- `SuspectedInfinite`（`:72-75`）保持不变（`=> ArrangementCycleTripped`）。
	- `Describe()` / 摘要字符串（`:95-111`）在 `WorkExplosionTripped` 时追加 `WORK-EXPLOSION` 标记并打印 `PeakCascadeWork`。
2. `RunBudgetSim.cs`（`Assets/Scripts/Editor/Headless/RunBudgetSim.cs`）：
	- `Options`（`:28-50`）新增 `public int CascadeWorkPerCascade = -1;`（`-1` = 使用 `CombatBudgetGuard` 组件自身的 `maxCascadeWorkUnitsPerCascade` 字段值；`>= 0` 时覆盖，方便测试与遥测指定阈值而不改场景资产）。
	- 在 `Options.Clone()`（`:80-96` 的对象初始化器）里同步加 `CascadeWorkPerCascade = CascadeWorkPerCascade`（**极易漏掉的一行**：`Clone()` 是手写的 11 字段列表，漏掉会导致克隆后覆盖失效）。
	- 在 `RunVsDummy` 的 `HeadlessCombatRig rig = HeadlessCombatRig.Create(options.GuardPerRound, options.GuardTotal, options.GuardRounds);`（`:144`）之后加：
		`if (options.CascadeWorkPerCascade >= 0) rig.Guard.maxCascadeWorkUnitsPerCascade = options.CascadeWorkPerCascade;`
	- 在 `RunRevealLoop` 尾部 `report.BudgetCapConcluded = guard.ConcludeRequested;`（`:317`）旁加：
		`report.WorkExplosionTripped = guard.CascadeWorkTripped;`
		`report.PeakCascadeWork = guard.PeakCascadeWork;`
3. `ComboMinimizer.cs`：
	- `Minimize` 签名（以 `:88` 现有参数列表为准，尾部当前是 `limits.MinimizerMaxRuns, minimizerSeconds, shouldStop` 对应参数）末尾追加可选参数 `Func<BudgetTripReport, bool> loopPredicate = null`，方法开头归一化 `Func<BudgetTripReport, bool> pred = loopPredicate ?? (r => r.SuspectedInfinite);`。
	- `LoopsOnAllSeeds`（`:272`）签名末尾加 `Func<BudgetTripReport, bool> pred` 参数，`Minimize` 内全部 4 处调用（`:115, 146, 187, 232`）与任何直接跑 `RunVsDummy` 检查 `MultiSeedStable` 的位置统一传 `pred`；`:299` 改为 `if (!pred(RunBudgetSim.RunVsDummy(temp, dummySize, dummyHp, seed, options))) { return false; }`。
	- 效果：默认调用（`loopPredicate == null`）行为与今天**完全一致**；传入 `r => r.WorkExplosionTripped` 时，ddmin 删减、`IsOneMinimal` 验证、utility passive 剥离与多种子稳定性全部使用**同一个故障判据**，不会把「数值爆炸最小化」跑偏成「找一个不相干的牌序循环」。

分支逻辑（`InfinityBatchScan.ScanCandidate`，替换/扩写 `InfinityBatchScan.cs:602-627` 区域）：

- 公共事实记录：`result.unbounded = trip.SuspectedInfinite;`（`:602` 保留）；`result.peakCascadeWork = trip.PeakCascadeWork;`（`DeckResult` 新增 `public int peakCascadeWork;` 与 `public bool workExplosionProven;`）。
- 分支 1：`trip.SuspectedInfinite == true` → **走现有分支完全不变**（criterion v2 优先，零回归）。
- 分支 2：`!trip.SuspectedInfinite && trip.WorkExplosionTripped`（纯 `CascadeWork` 爆炸，未触牌序循环）：
	1. 最小化种子自洽（诚实性保证）：
		- 先试 `seeds`（默认 `InfinityBatchScan.DefaultSeeds = { 4242, 7 }`，见 `InfinityBatchScan.cs:55`）。
		- 因为 `ComboMinimizer` 的 `initialLoops = LoopsOnAllSeeds(all, seeds, ...)` 要求**所有传入种子都触发**才允许开始 ddmin，若 `DeckId=40` 在 `{4242, 7}` 中某一个种子上不触发 `CascadeWork`，`Minimize` 会直接返回未循环结果。
		- 处理规则：先用 `seeds` 跑一次 `Minimize(deck, seeds, ..., pred: r => r.WorkExplosionTripped)`；若全池未在全部 `seeds` 上通过初检（以 `Minimize` 实际的未循环返回形态判定，实施时读 `ComboMinimizer.cs:110-135` 确认字段），则在固定候选种子序列 `1..64` 中**确定性选出前 2 个在 `boundedOptions`（LoopDetection 参数）下触发 `WorkExplosionTripped` 的种子**组成 `effectiveSeeds`，用 `effectiveSeeds` 重新跑 `Minimize`。
		- 若 `1..64` 中也凑不够 2 个稳定触发 `WorkExplosionTripped` 的种子 → 该爆炸不具备稳定可复现最小集，直接 `result.status = StatusUnresolved; result.workExplosionProven = false;` 并 return（绝不报 `StatusClean`，也绝不生成入库 payload）。
		- 若用 `effectiveSeeds` 跑 `Minimize`，后续 `LoopReportBuilder.Build(..., effectiveSeeds, trip)` 的第 3 个参数传 `effectiveSeeds` —— 这样 `LoopReport.reproSeeds` 写的就是这组种子（`LoopReport.cs:154-159`），poster 的 `seed = parsed.reproSeeds[0]`（`post_loop_reports.js:110`）与 `multiSeedStable`（在这组种子上验证）三者严格自洽、真实可复现；并在 `Debug.Log` 与 `tripSignal` 中写明实际使用的种子列表。
	2. 严格证明门槛（本地算 `proven`，与 `IsProven(deck)` `InfinityBatchScan.cs:1051` 同一公式）：
		`bool proven = minimized != null && minimized.Cards != null && minimized.Cards.Count > 0 && minimized.IsOneMinimal && !minimized.Truncated && minimized.MultiSeedStable;`
		并额外做一次独立终验：对 `minimized.Cards` 包成临时 `DeckSO` 用 `effectiveSeeds` 逐个 `RunBudgetSim.RunVsDummy` 确认返回 `WorkExplosionTripped == true`（`Minimize` 内部已验证，终验只是双保险，开销 2 次有界 sim；跑完用 `try/finally` + `Object.DestroyImmediate` 销毁临时 `DeckSO`，复用 `ComboMinimizer.cs:280-309` 的模式防内存泄漏）。
	3. `proven == true` 时：回填 `minimized` 各字段（照 `:616-625`），设 `result.status = StatusInfinite`，照常跑 `:636-640` 的 `Production()` 遥测并生成 `reportJson`；`reportJson` 里的 `unbounded` 与 `workExplosion` 取值及 `result.unbounded` / `result.workExplosionProven` 的赋值按 §7 决策 2 所选路线执行（见下方路线对照表）。
	4. `proven == false` 时（`ddmin` 截断/超时/非 1-minimal/种子不稳）：
		- **统一 `result.status = StatusUnresolved; result.workExplosionProven = false;`**（两条路线一致；`unbounded` 在路线 A/C 下都写 false，因为它是未证明的），可另加 `public bool workExplosionCandidate;` 字段标 `true` 仅供报告 markdown 分组展示，**不进 `IsProven`、不进 poster**。
		- 这样 `result.status` 不是 `'infinite'`，`post_loop_reports.js` 第一道 `deck.status !== 'infinite'` 就会把它刷掉，即使有人手敲 `--include-unproven` 也不会上传它（比单靠 `unbounded` 字段多一道保险）。
- 分支 3：`!trip.SuspectedInfinite && !trip.WorkExplosionTripped` → 走 `:605-607` 原有 `StatusClean` 逻辑完全不变（普通 `Rounds`/`TotalReveals` 预算耗尽继续按 §26 处理）。

路线 A vs 路线 C 字段与文件改动对照表（`proven == true` 且进入 `StatusInfinite` 分支时）：

| 位置 | 路线 A（显式 `workExplosion` 双轨，语义最纯，推荐） | 路线 C（复用 `unbounded` 止血，免改 ECS 入库闸） |
|---|---|---|
| `LoopReport` 类（`LoopReport.cs`） | 新增 `public bool workExplosion;` | 新增 `public bool workExplosion;`（相同） |
| `LoopReportBuilder.Build` | 加可选参数 `bool workExplosionProof = false`；`report.workExplosion = workExplosionProof;`；`report.unbounded = tripEvidence.SuspectedInfinite`（`:143` 不改，此处为 false）；`workExplosionProof` 时 `tripSignal` 写 `"cascade-work-budget peakWork=" + tripEvidence.PeakCascadeWork + " reveals=" + tripEvidence.TotalReveals + " seeds=" + string.Join(",", seeds)` | 加可选参数 `bool workExplosionProof = false`；`report.workExplosion = workExplosionProof;`；`:143` 改为 `report.unbounded = tripEvidence.SuspectedInfinite \|\| workExplosionProof;`；`tripSignal` 同样写明 `cascade-work-budget` |
| `DeckResult`（`InfinityBatchScan.cs`） | `result.unbounded = false`（保留 `:602` 值）；`result.workExplosionProven = true` | `result.unbounded = true`；`result.workExplosionProven = true` |
| `tools/outputs/post_loop_reports.js` | `postable` `:78` 改为 `if (deck.unbounded !== true && deck.workExplosionProven !== true) return false;`；`:60-78` 与 `:154-171` 注释/日志同步说明两类已证明最小危害 | `postable` 过滤代码不改（它查 `deck.unbounded === true` 和四件套，自动放行）；仅更新 `:60-78` 注释说明 `unbounded` 涵盖两类已证明来源 |
| `server/onedeck-api/server.js` `extractProvenCombo` | `:784` 改为 `if (report.unbounded !== true && report.workExplosion !== true) return null;`；更新 `:771-774` 注释 | 过滤判断代码不改（`:784` 看到 `report.unbounded === true` 即放行）；仅更新 `:771-774` 注释说明 `unbounded` 涵盖两类证明 |
| 服务端本地测试 `server/onedeck-api/tests/combos.test.js` | 参考现有 `provenPayload`（`:142-223`）新增：① `workExplosion: true`（`unbounded` false/不设）+ 其余证明齐全 → 入库建 combo；② `workExplosion: false` 且 `unbounded: false` → 拒收；③ `workExplosion: true` 但 `oneMinimal: false` / `multiSeedStable: false` / `truncated: true` 逐一 → 拒收 | 新增：`unbounded: true` 且 `workExplosion: true`（`tripSignal` 为 `cascade-work-budget`）+ 其余证明齐全 → 入库建 combo（确认新证据形态可正常入库） |
| 文档/注释同步 | `InfinityBatchScan.cs:138` 注释、`server/onedeck-api/README.md:22,42`、`InfinityBatchScan.cs:1031-1086` Markdown 分组/表头补 `workExplosion` 展示 | 除左列文档外，**额外**更新 `post_loop_reports.js:64` 与 `server/README.md:22,42` 对 `unbounded` 的定义说明（明确其现包含「criterion v2 牌序循环」与「经最小化证明的级联工作量爆炸，见 `workExplosion: true`」两类），消除字段名误导 |
| 线上生效条件（实发 `--post` 均需用户另行下令） | **必须先把新版 `server.js` 部署到 ECS 并重启服务**，否则旧版 `server.js:784` 看到 `report.unbounded !== true` 会拒收（这是安全方向的失败：不会误封，只是暂不登记） | **不需要重新部署 ECS 的 `extractProvenCombo` 就能生效**（现有 ECS 看到 `unbounded: true` 就会收进 `combos`），适合需要立即线上止血、暂不想动 ECS 部署的场景；注释更新可随后随常规部署带上 |

### 4.6 强制结算与 `forced_reason` 服务端遥测闭环

1. 客户端结算路径（已读源码核对）：
	- `CascadeWork` 熔断锁存 `ConclusionTripped = true` 后，`CostNEffectContainer` / `ApplyAttackCore` 立即停止后续逻辑，当前 `InvokeEffectEvent` 快速返回。
	- `CombatManager.cs:1006-1009` 随后走 `StartRecorderAutoPlay()` → `PlayRecorderAnimationsAndWait()`（`CombatManager.cs:775-788`）。此时 recorder 里的请求数已被层 A/C 限在很小的量（甚至 0 条），动画播放很快完成，`isPlayingEffectAnimations` 归 `false`。
	- `CombatManager.cs:812-819`（`RevealCards` 顶部的 L0 forced-conclusion retry，注释标注 draw plan Step 1c）检查 `!combatFinished.value && !isPlayingEffectAnimations && CombatBudgetGuard.Me.ConclusionTripped` → 调 `ForceConcludeCombat(reason)`（`:1364-1373`：`CloseOpenedChain()` + `ResetGenerationGuards()` + `HandleCombatFinished(forced: true)`，`combatFinished` 幂等早退保护）。该分支在 `:920` 的 `revealZone == null` 分支之前，即使玩家手动点揭示/置底也会先命中平局收束而不会继续翻牌。`PhaseManager` 从 `ConclusionTripped` 锁存解析 `CombatOutcome.DrawForced`：双方 HP 不动、不扣心（`CombatBudgetGuard` 最终 `lastCombatConclusion` 在 `ExitCombat` 中 `ResetState` 前拷出）。
	- **自动结算路径核查项（实施 Step 2 必做）**：确认非自动确认（`ShouldAutoConfirm() == false`）下玩家不点击时，`PlayRecorderAnimationsAndWait` 完成回调 / `CombatManager.Update` / `CombatBudgetGuard` 是否会自动触发 L0 重试把 `ForceConcludeCombat` 跑起来（`:807-811` 注释写明 `or without a player click settles on the next RevealCards tick` 由 guard latch 驱动，`ForcedConclusionSettleTests.cs` 有 4 个结算测试可参考）。若现有路径确实在无点击时也由 guard/协程驱动结算，则**不改 `CombatManager.cs` 任何一行**，只补测试证明；若核查发现确实缺少非点击触发点，再在 `PlayRecorderAnimationsAndWait()` 结束处现有的 L0 检查点补最小的 `ConclusionTripped` → `ForceConcludeCombat` 调用（1–3 行 bug-fix 级），并加测试证明自动完成且只结算一次。

2. 服务端 `forced_reason` 白名单（不改会被静默吞掉）：
	- 服务端 `server/onedeck-api/server.js:644` 写的是：
		`const FORCED_REASONS = new Set(['rounds', 'totalReveals']);`
		`normalizeForcedReason(v, drawKind)`（`:651-654`）会把不在集合里的值（包括新的 `"cascadeWork"`）**静默规范化为 `''`**，导致线上统计里看不到新预算熔断率！
	- 修改：
		1. `server/onedeck-api/server.js:644`：`FORCED_REASONS` 增加 `'cascadeWork'`。
		2. `server/onedeck-api/README.md:24,62` 文档中的 `'rounds' / 'totalReveals'` 列表补上 `'cascadeWork'`。
		3. `server/onedeck-api/tests/draws.test.js`（参考 `:255` 的 `uploadRun('run-both', [combat({ won: true, drawKind: 'forced', forcedReason: 'totalReveals' })])` 与 `:260` 断言写法）新增正例：上传 `drawKind: 'forced', forcedReason: 'cascadeWork'`，断言 SQLite `forced_reason` 列存为 `'cascadeWork'`。
		4. `Assets/Scripts/Net/RunRecorder.cs:232` 与 `Assets/Scripts/Managers/LoopEvidenceQueue.cs:211` 已经直接透传 `conclusion.ForcedReason` 字符串，客户端代码无需改动（由 `BudgetCapConclusion.ForcedReason` 返回 `"cascadeWork"` 自动流入）。

### 4.7 遥测标定默认阈值（防误伤合法高攻构筑）

不要在拍脑袋的数字上直接上线默认阈值。用 `ConsumeCascadeWorkUpTo` 内置的遥测模式标定：

1. 遥测模式：`maxCascadeWorkUnitsPerCascade = 0`（`ConsumeCascadeWorkUpTo` 不熔断，只累加 `CascadeWorkUsed` 并更新整场 `PeakCascadeWork`）。**严禁**在遥测模式下跑 `deck 40`（不熔断它照样炸）。
2. 样本集：
	- `tools/outputs/decks_current.json` 中剔除含 `HEXBLADE` 或 `CURSE_THIRST_SHAMAN_4.0` 的全部卡组后的现存卡组（稳妥起见凡带这两个新卡之一的先剔除，避免其它变体在更大数值下也自激）。
	- `Assets/SORefs/Decks/` 下的预设/Default 牌组 + 随机采样的合法牌池构筑 200–500 个（遵守牌池规则），分别对 dummy（`DefaultDummyHp`）和互搏跑 `RunBudgetSim`（`Production()` 与 `LoopDetection()` 各一组），只统计自然 HP 击杀结束（`BudgetCapConcluded == false`）样本的 `PeakCascadeWork` 分布（P50 / P99 / P99.9 / Max）。
	- 采样驱动：用 `execute_code` 内联 C# 或 `%TEMP%` 下的一次性脚本运行并打印统计表（一次性脚本放 `%TEMP%`，按 Tool Status 规则不往 `tools/` 塞一次性脚本）。
3. 推荐阈值规则：`maxCascadeWorkUnitsPerCascade` 默认值 = `max(10000, ceil(W_max * 10 / 1000) * 1000)`（其中 `W_max` 为上述自然结束样本的最大 `PeakCascadeWork`）。
	- 若标定结果 `W_max` 只有几百到几千，默认阈值就落在 `10,000`（本文代码里的占位初值即 `10000`）；若合法样本最大值意外超过 1,000，则按 10 倍规则上调并在 plan `Evidence` 里写明标定数字。
	- 同时验证 `deck 40` 在该默认阈值下的熔断圈数：按解析 λ≈1.447，第 1 个单次循环申请量超过 `10,000` 的时点约在第 25–28 圈（累计翻开 ~220 次 < 400），熔断前 recorder 请求数也在几千条以内（有 2000/recorder 限流），完全在毫秒级/几十 MB 以内安全收束。

---

## 5. 测试计划（遵循 `docs/Testing_Realism_Guide.md`）

### 5.1 铁律与安全要求

- 只跑 EditMode 测试，不跑 Play Mode 测试（AGENTS.md 硬性规定）。
- 每次 `.cs` 修改后必须 `refresh_unity`（`compile: request`；若窗口未聚焦导致刷新排队，用 `AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)` 同步触发编译），确认 `EditorApplication.isCompiling == false`、0 编译错误、且 `Library/ScriptAssemblies/Assembly-CSharp.dll` 与 `Assembly-CSharp-Editor.dll` 的 mtime 均晚于本次修改的最新 `.cs` mtime 后再跑测试。
- 每次 `run_tests` 之前先调 `EditorSceneManager.SaveOpenScenes()`（已获用户预批准），避免「Scene(s) Have Been Modified」模态框卡死 Test Runner；测试固件一律用 preview scene（参考 `Assets/Scripts/Editor/Tests/HeadlessCombatTestFixture.cs` 模式）隔离脏场景。
- 测试真实性：涉及卡牌触发链的测试优先实例化**生产 prefab** 并走 `BridgeCard` / `HeadlessCardBridge.BridgeCard` 重映射监听器，不手搓绕过 `CostNEffectContainer` 的假调用；同时包含接线断言与针对误绿的负向断言。

### 5.2 `CombatBudgetGuard` 与容器单元测试

新建 `Assets/Scripts/Editor/Tests/CascadeWorkBudgetTests.cs`（NUnit，参照 `Assets/Scripts/Editor/Tests/CombatBudgetHardStopTests.cs` / `HeadlessCombatTestFixture.cs` 风格）：

1. `ConsumeCascadeWorkUpTo_WithinBudget_AccumulatesWithoutTripping`
	- 预算设 100；`ConsumeCascadeWorkUpTo(30)` 返回 30，`CascadeWorkUsed == 30`，`CascadeWorkTripped == false`，`ConclusionTripped == false`。
2. `ConsumeCascadeWorkUpTo_ExactBudget_DoesNotTrip_TripHappensOnExcess`
	- 预算设 100；`Consume(60)` + `Consume(40)` 后 `CascadeWorkUsed == 100`、`CascadeWorkTripped == false`；再 `Consume(1)` → 返回 `0`，`CascadeWorkTripped == true`，`ConclusionTripped == true`，`Conclusion.kind == BudgetCapKind.CascadeWork`，`Conclusion.ForcedReason == "cascadeWork"`，`RoundForceClearActive == true`。
3. `ConsumeCascadeWorkUpTo_CrossingBudget_RejectsWholeBatchWithoutRunningRemainder`
	- 预算 100，先用掉 90，再申请 20 → 返回 `0`，`CascadeWorkUsed == 100`（不是 110），`CascadeWorkTripped == true`。
4. `ConsumeCascadeWorkUpTo_DisabledCap_AccumulatesPeakWithoutTripping`
	- `maxCascadeWorkUnitsPerCascade = 0`：连续 `Consume(50000)`、`Consume(20000)` 均原样返回，`CascadeWorkTripped == false`，`CascadeWorkUsed == 70000`，`PeakCascadeWork == 70000`（`ResetCascadeWork()` 后 `CascadeWorkUsed == 0` 但 `PeakCascadeWork` 仍 `70000`）。
5. `ResetGenerationGuards_ResetsCascadeWorkUsed_AndPreservesPeak`
	- 调 `ConsumeCascadeWorkUpTo(50)` 后调 `EffectChainManager.Me.ResetGenerationGuards()`：断言 `guard.CascadeWorkUsed == 0` 且 `guard.PeakCascadeWork == 50`，且 `guard.CascadeWorkTripped` 未触发。
6. `ResetState_ClearsAllCascadeWorkState`
	- 先制造一次 `CascadeWork` 熔断，再 `guard.ResetState()`：断言 `CascadeWorkUsed == 0`、`PeakCascadeWork == 0`、`CascadeWorkTripped == false`、`ConclusionTripped == false`、`RoundForceClearActive == false`。
7. `InvokeEffectEvent_AfterCascadeWorkTrip_ReturnsImmediatelyWithoutTouchingRecorders`
	- 真实容器（含 `checkCostEvent` 计数器）在熔断后调 `InvokeEffectEvent()`：断言返回 `CostCheckResult` 非 null 且成功态、目标 `attackGrowth` 不变、`checkCostEvent` 未执行（计数器为 0，证明早退在 cost 检查之前）、`EffectChainManager.Me.openedEffectRecorders.Count` 与当前 recorder 栈深度与调用前完全一致（验证不污染 recorder 栈配对）。
8. 同步更新 `Assets/Scripts/Editor/Tests/CombatOutcomeTests.cs:61` `BudgetCapConclusion_ForcedReason_MapsTheCapKinds`：加 `BudgetCapKind.CascadeWork` → `"cascadeWork"` 断言。

### 5.3 真凶 prefab 端到端安全红→绿测试（绝不卡死测试编辑器）

警告：未修复代码上**禁止**用默认 `LoopDetection()`（`GuardTotal = 1500`）或批扫默认（`GuardTotal = 400`）直接跑 `DeckId=40` 卡组——那正是本次卡死 PID 15100 二十分钟的条件。

安全红测配方（利用旧 `GuardTotal` 把未修复代码兜在一个绝对安全的小数字上，用「新预算比旧护栏更早熔断」作为红绿分水岭）：

- 测试 `Deck40SignaturePrefabs_CascadeWorkTripsBeforeTotalRevealGuard_OnAllReproSeeds`（放 `CascadeWorkBudgetTests.cs` 内）：
	- 用 `AssetDatabase.LoadAssetAtPath<GameObject>` 加载 8 个**真实 prefab**（路径见 §1.2 表，已逐个验证存在）组装 `DeckSO`（按 `DeckId=40` 精确多重集：`BLACKSMITH_4.0`×2、`ELITE_REVIVER`、`UTILITY_ODDS_1`、`CURSE_THIRST_SHAMAN_4.0`、`RELIC_WHITE_BANNER`、`UTILITY_REROLL_1`、`HEXBLADE`），作为 `RunBudgetSim.RunVsDummy` 的 `deckA` 传入。
	- `var opt = RunBudgetSim.Options.LoopDetection();` 然后覆盖：
		- `opt.GuardTotal = 120;`（旧总翻开护栏故意压低到 120 次：约第 12 圈触发，此时 `C` 仅几十到两百量级，未修复代码在 1 秒内轻松跑完，内存增长几十 MB，**绝无卡死风险**）
		- `opt.GuardPerRound = 200;`（保持每回合护栏高于 `GuardTotal`，保证旧护栏里只可能由 `TotalReveals` 触发，不受每回合清场干扰）
		- `opt.GuardRounds = 50;`（回合护栏拉高，确保只有 `TotalReveals` 能触发旧熔断）
		- `opt.CascadeWorkPerCascade = 300;`（新预算测试值 300，低到前几圈内必触发 `CascadeWork`）
	- 对 seed `4242` 与 `7` 分别跑 `RunBudgetSim.RunVsDummy(deck, InfinityAttribution.DefaultDummySize, InfinityAttribution.DefaultDummyHp, seed, opt)`，断言：
		1. `report.TotalReveals < 120`（**红绿分水岭**：未接循环配额时，代码只能跑到 `TotalReveals == 120` 由旧护栏停住 → 断言失败（红）；接好新配额后几圈内就熔断，`TotalReveals` 远小于 120 → 通过（绿））。
		2. `report.WorkExplosionTripped` 为 true。
		3. `report.BudgetCapConcluded` 为 true 且 `!report.EnemyDied && !report.OwnerDied`（强制平局收束，非 HP 击杀结束）。
		4. `report.ArrangementCycleTripped == false`（证明它不是 criterion v2 牌序循环，过去在 Infinity Gate 里确实会漏判）。
	- 红测阶段说明：为了让红测在**编译通过**的前提下失败（标准测试先行，不靠编译错误冒充红测），Step 1 先落地 `CombatBudgetGuard` 字段/属性/方法骨架（`ConsumeCascadeWorkUpTo` 在骨架阶段先原样返回 `requestedIterations`、不熔断）+ `Options.CascadeWorkPerCascade` 与 `Clone` 透传 + `BudgetTripReport.WorkExplosionTripped` 字段填充，再跑上述测试拿到 `TotalReveals` 断言失败的**预期红测证据**（记录失败测试名与断言文本）。Step 2 补全熔断与循环接线后同一测试转绿。红测里旧 `GuardTotal = 120` 保证未修复代码安全退出。

补充生产默认阈值断言（Step 2 绿阶段才加入跑，绝不放红测阶段跑）：
- `Deck40SignaturePrefabs_DefaultThresholdStillUnderGuardTotal`
	- 用 `RunBudgetSim.Options.LoopDetection().Clone()` 设 `GuardTotal = InfinityBatchScan.ScanGuardTotal`（400，与线上批扫一致）、`CascadeWorkPerCascade = -1`（使用 `CombatBudgetGuard` 组件默认阈值，验证默认值本身有效）跑 `deck 40`，对 seed `4242` 和 `7` 断言 `TotalReveals < 400 && report.WorkExplosionTripped`。同时断言测试前后进程内存增量很小（例如请求数受 2000/recorder 上限封顶）。

### 5.4 动画限流与 `CloseOpenedChain` 测试

1. `TryAddAnimationRequest_DropsOnlyCallbackFreeOverflow`
	- 向 `EffectRecorder` 塞 `MaxRequestsPerRecorder` 条 `onComplete == null` 的 `AttackChange`：全部返回 true，`animationRequests.Count == MaxRequestsPerRecorder`。
	- 再塞 1 条 `onComplete == null`：返回 false，`animationRequests.Count` 不变，`droppedVisualRequests == 1`。
	- 再塞 1 条带 `onComplete` 回调的请求：返回 true，`animationRequests.Count == MaxRequestsPerRecorder + 1`（回调请求不被丢弃）。
2. `CloseOpenedChain_LargeAnimationList_CompletesAndCleansStateInSilenceAndVerboseModes`
	- 构造 recorder 含 `MaxRequestsPerRecorder` 条请求，分别在 `TestManager.TestRunSilence = true` 与 `false` 下调用 `EffectChainManager.Me.CloseOpenedChain()`：断言 `openedEffectRecorders.Count == 0`、方法正常返回无异常、后续再开新 chain 正常（证明链状态机未被摘要逻辑影响）。测试在 `try/finally` 里恢复原 `TestRunSilence` 值。

### 5.5 强制平局结算测试（扩展 `ForcedConclusionSettleTests.cs`）

- 参考 `Assets/Scripts/Editor/Tests/ForcedConclusionSettleTests.cs` 现有 4 个测试的搭建方式新增测试：触发 `CascadeWork` 熔断后走 L0 结算路径（按 §4.6 核查到的真实驱动方式），验证：
	- 结算完成且只结算一次（`combatFinished` / 结算计数幂等）；
	- 双方 HP 与结算前一致（不掉血），结算结果解析为 `DrawForced`；
	- `TryGetForcedConclusion` 或 `lastCombatConclusion` 的 `kind == BudgetCapKind.CascadeWork`、`ForcedReason == "cascadeWork"`。

### 5.6 全量回归套件（必须 0 失败）

跑下列 EditMode 测试（含刚新增的测试类）：

- L0 预算 / 平局 / 循环判据 / 队列上报：
	`CombatBudgetHardStopTests`、`ForcedConclusionSettleTests`、`CombatOutcomeTests`、`DrawReportingGuardrailTests`、`RunRecorderTests`、`InfiniteDeckTerminationTests`、`RunBudgetSimTests`（重点核 `:26-57` `TEST_LOOP_HUB x2` 仍 `SuspectedInfinite` 且 criterion v2 字段不变，以及 `:60-76` `NonLethalSample_NoLongerLoops_AndTerminatesNaturally` 仍 `IsFalse(SuspectedInfinite)` 和 `IsFalse(BudgetCapConcluded)`）。
- 零攻空挥与攻击/复活回归：
	`AttackEffectTests`（含全部 DrySwing 测试）、`AttackBuffConsistencyTests`、`AttackAttributeConsistencyTests`、`Step5BatchBEngineTests` 及 `Revive` 相关测试类。
- 门控与小数值行为不变专测：确认门控循环相关测试（如 `GRAVE_HEXER` 所在测试类）全绿；`GiveAttackToXFriendly_BasedOnIntSO` 在小数值（如 `intSO.value = 10`）固定 seed 下捕获的批量目标顺序与改造前一致（首次出现顺序保持）。

### 5.7 Infinity Gate 与 Node 服务端测试

1. `ComboMinimizer` 判据隔离测试（EditMode）：
	- 用现有 criterion v2 正样本（`TEST_LOOP_HUB`）跑默认 `ComboMinimizer.Minimize`（不传 `loopPredicate`），断言结果仍收敛到 criterion v2 最小集（证明默认分支无回归）；同时验证传 `r => r.WorkExplosionTripped` 时普通牌序循环卡组 `initialLoops` 不会把牌序循环误判为爆炸（`pred` 隔离生效）。
2. `InfinityBatchScan` 分类闭环验证：
	- 对 `deck 40` 在较小 `ScanGuardTotal`/`CascadeWorkPerCascade` 测试预算下验证 `ScanCandidate` 分类（若 `ScanCandidate` 为 private，查看程序集是否有 `InternalsVisibleTo` 或现有扫描测试如何调用，避免为此扩大生产可见性）：断言 `result.status != StatusClean`；`proven` 时 `reportJson` 包含预期证明字段且 `reproSeeds` 与实际验证种子一致；未 `proven` 时 `status == StatusUnresolved` 且 `workExplosionProven == false`。
3. Node 服务端与 poster 测试（本地跑，不碰 ECS）：
	- `node --test server/onedeck-api/tests/combos.test.js`（含新增用例）。
	- `node --test server/onedeck-api/tests/draws.test.js`（含新增 `cascadeWork` 用例）。
	- `post_loop_reports.js`：先读文件末尾看 `postable` 是否已通过 `module.exports` 导出（或文件是否只在 `main()` 中执行）；若已导出就直接写 `node:test` 纯函数断言，否则用 CLI dry-run（**不带 `--post`**，先读 `main()` `:139-165` 确认默认 dry-run 不发请求）喂构造的 report JSON，断言 `postable` 计数与 `WITHHELD` 列表精确符合预期（临时文件放 `%TEMP%`）。

---

## 6. 实施步骤顺序（严格串行）

前置约定：用户已拍板 §7 三项决策并明确说「修改代码」后才进入本节。

- Step 0（准备与安全检查）：
	- 读 `docs/Testing_Realism_Guide.md`；`claim_acquire` 申请全部涉及 `.cs`、测试 `.cs`、`server.js`、两个测试 `.js`、`README.md`、`post_loop_reports.js`、本 plan、`docs/PlanIndex.md` 与 `editor: ["execute_code"]`。
	- `git status` 确认工作区无他人未提交改动；确认 Unity Editor 无 Safe Mode、无未编译脚本错误。
	- `glob` 验证所有将编辑文件的真实路径；`grep` 核实 `AttackGiverEffect.cs`、`CurseEffect.cs`、`EffectScript.cs`、`StatusEffectGiverEffect.cs` 等所有目标 `for` 循环的实际行号、`ComboMinimizer.cs` 的 `MultiSeedStable` 计算点与未循环返回形态，以及 `post_loop_reports.js` 的 `main()` dry-run 分支与 `module.exports`。
- Step 1（可编译骨架 + 安全红测）：
	- 落 `BudgetCapKind.CascadeWork`、`ForcedReason` / `DescribeReason`、字段与属性骨架（`ConsumeCascadeWorkUpTo` 暂原样返回 `requestedIterations` 不熔断），`ResetState` / `ResetGenerationGuards` 挂钩、`RunBudgetSim.Options.CascadeWorkPerCascade` 与 `Clone` 透传、`BudgetTripReport.WorkExplosionTripped` 字段。
	- 写 `CascadeWorkBudgetTests.cs`（§5.2、§5.3 安全红测，**红测配置只用 `GuardTotal=120` 的安全参数**），刷新编译、核对 DLL mtime、保存场景，跑 `CascadeWorkBudgetTests` + `CombatOutcomeTests` 拿到**预期失败的红测报告**（记录测试名与失败断言）。
- Step 2（层 A/B 实现与转绿）：
	- 实现 `ConsumeCascadeWorkUpTo` 完整熔断；接 `CostNEffectContainer.InvokeEffectEvent()` 早退、`ApplyAttackCore` / `EnhanceEnemyCurseWithConfig` 短路、`AttackGiverEffect.cs`（含 `HashSet` 去重与次数快照）与 `CurseEffect.cs` 等循环配额。
	- 核查非自动确认下的自动平局路径（§4.6 第 1 条），补齐 `ForcedConclusionSettleTests` 用例。
	- 刷新编译并核对 DLL mtime → `SaveOpenScenes()` → 跑 `CascadeWorkBudgetTests` 转绿 + `Deck40SignaturePrefabs_DefaultThresholdStillUnderGuardTotal` + §5.6 中 L0 相关测试全绿。
- Step 3（层 C + `forced_reason` 服务端）：
	- 落 `EffectRecorder.TryAddAnimationRequest` + 生产调用点替换 + `CloseOpenedChain` `StringBuilder` 有界摘要与 `TestRunSilence` 守卫。
	- 改 `server.js` `FORCED_REASONS` + `README.md` + `draws.test.js`。
	- 跑 §5.4 测试、§5.6 攻击/空挥全回归与 `node --test` draws 测试。
- Step 4（遥测标定阈值）：
	- 按 §4.7 方法用遥测模式统计合法卡组 `PeakCascadeWork` 分布（严禁把 `HEXBLADE` / `CURSE_THIRST_SHAMAN_4.0` 放进遥测池）；按公式定最终默认 `maxCascadeWorkUnitsPerCascade`（若与 `10000` 不同则更新字段初值），重跑 Step 2 的默认阈值 prefab 测试确认依然绿。
- Step 5（层 D Infinity Gate 闭环 + Node 测试）：
	- 实现 `ComboMinimizer` `loopPredicate`、`InfinityBatchScan` 分支（按拍板的路线 A 或 C 落字段）与种子自洽、`LoopReport` / `LoopReportBuilder`、`post_loop_reports.js`（按路线）、`server.js` `extractProvenCombo`（按路线）与 `combos.test.js` 新用例。
	- 跑 §5.7 全部测试。
- Step 6（全量回归汇总）：
	- 跑 §5.6 全列表 + §5.2–5.5 所有新增测试，要求 **0 failed、非零测试数、测试名在运行结果中逐一匹配预期**（防 0-test 假绿与 stale assembly 假绿）；确认 `git status` 没有意外改动的场景/SO 文件。
- Step 7（文档与 PlanIndex 更新）：
	- 本 plan `Status` 改为 `implemented`，`Evidence` 填写红→绿证据（红测失败断言与测试数、绿测通过数）、阈值标定数字（P99/Max/选定默认值）与 Infinity Gate 新判定测试结论。
	- 运行 `python tools/scripts/build_plan_index.py` 与 `python tools/scripts/build_plan_index.py --check`，确保 `docs/PlanIndex.md` 里只包含同批提交的计划行（AGENTS.md 硬性规则：绝不手改 `PlanIndex.md`）。
- Step 8（Infinity Gate dry-run 重扫验证 —— 只 dry-run，绝不 `--post`）：
	- 时机与前置：必须在合入 `main`、单会话干净工作区、无并发会话改代码（吸取上次多会话并发把 Editor 拖进 Safe Mode 的教训）的条件下跑。
	- 方式：使用**非阻塞** `InfinityBatchScan.StartInteractiveScan`（已核实签名 `StartInteractiveScan(List<Candidate> candidates, int[] seeds, RunBudgetSim.Options options, bool includeFlagged, ScanLimits limits)`，见 `InfinityBatchScan.cs:719-779`，内部 `StartIndex` / `MaxCandidates` 在 `:734-739` 对去重后的 `allSimWork` 队列切片）：
		- `options` 传 `RunBudgetSim.Options.LoopDetection()`（`StartInteractiveScan` 内部/调用方需确保 options 经过与现有扫描一致的 `BuildBoundedDetectionOptions` 或受控 `GuardTotal` —— 实施时先读 `StartInteractiveScan` 是否自动调 `BuildBoundedDetectionOptions`，若没有则显式构造有界 options 传入）。
		- `ScanLimits` 小切片（`MaxCandidates` 每次 10–20、`MaxSeconds` 120、`MinimizerMaxRuns = 120`、`MinimizerMaxSecondsPerCandidate = 30`、`WritePartialReport = true`、`WriteReportOnComplete = true`）。
		- 先单独把 `LoadDefaultCandidates` 中 `DeckId` 为 40–43 的候选作为 `candidates` 列表传入跑一小片（或直接按 `StartIndex` 切到它们在 `allSimWork` 中的位置，但注意 `StartIndex` 是**去重后队列索引**而非原始候选序号——直接传这 4 个 `Candidate` 组成的列表最稳妥，`StartIndex = 0`），通过轮询观察 `session.Active` / `session.CompletedSimCandidates` / `session.Report`（公共字段名已在 `InfinityBatchScan.cs:741-755` 核实），不在同步 `execute_code` 里死等。
		- 随后对其余候选按 `MaxCandidates` 小切片分批续跑（传切好片的 `List<Candidate>` 子列表并设 `limits.StartIndex = 0` 最直观，避免跨切片去重偏移）。也可菜单 `Tools/Infinity/Cancel Active Scan`（`PumpInteractiveScan` 内检查 `session.CancelRequested`）中止。
	- 验收点：
		1. `DeckId=40..43` 从卡死 20+ 分钟变为秒级完成模拟 + 分钟级内完成最小化；若 `proven` 则 `status == "infinite"` 且带正确的路线字段与 `reportJson`，若未达 `proven` 则如实为 `unresolved`（绝不 `clean`）。
		2. 其余非爆炸卡组 dry-run：核对原本 criterion v2 `infinite` 正样本不丢、普通门控循环不出现新增 `workExplosion` 误报。
		3. 对生成的报告 JSON 运行 `node tools/outputs/post_loop_reports.js <report.json>`（**不加 `--post`**，先核实 `main()` 默认 dry-run 后才执行）：核对新证明的组合在 `postable` 列表里，`unresolved` 与未证明项不在。
	- 后续线上动作（**全部留给用户另行拍板，本 plan 不自动执行**）：
		- 若选路线 A：需先将新版 `server.js` 部署到 ECS 并重启服务，之后才能用 `post_loop_reports.js --post` 上传 `workExplosion` 证明（旧版 ECS 会安全拒收）。`forced_reason` 的 `'cascadeWork'` 白名单同理，部署后线上遥测才完整记录。
		- 实发 `node tools/outputs/post_loop_reports.js <report.json> --post --player-id <_scan_reporter.txt 中的 id>` 把最小爆炸组合写入线上 `combos` 库。
		- 线上生效后，服务端 `combos` containment 会自动拦截任何**包含该最小爆炸组合**的 ghost 卡组，无需手工逐条改 `decks.flag`（§7 决策 3）。

---

## 7. 需用户拍板的 3 项决策（附推荐）

### 决策 1：默认 `maxCascadeWorkUnitsPerCascade` 阈值如何定？

- 选项 A（推荐，先遥测后定值）：Step 1–3 先落代码并默认 `10000` 跑通测试，Step 4 用遥测模式（不熔断）统计非爆炸现存卡组与合法随机构筑的单级联峰值分布，默认阈值取 `max(10000, ceil(W_max * 10 / 1000) * 1000)` 并写入 `Evidence`。
- 选项 B（免遥测直接定值）：直接用固定默认 `10000` 上线（`deck 40` 在第一次申请超 10,000 时整批拒绝并熔断，约第 25–28 圈触发，余量充足；风险是若存在未知的高频但合法构筑单级联超 10,000 次会被判平局）。

### 决策 2：`CascadeWork` 爆炸组合写入线上 `combos` 库的字段路线（决定线上止血速度与字段语义）

- 路线 A（推荐，语义纯净 `workExplosion` 双轨）：`unbounded` 严格保留 criterion v2 含义不变，新增 `workExplosion`（`reportJson` 内字段）/ `workExplosionProven`（`DeckResult` 字段）贯穿 `LoopReport`、`InfinityBatchScan`、`post_loop_reports.js`、`server.js` `extractProvenCombo`，并改服务端注释、README 与 `combos.test.js`。
	- 优点：不篡改 §26 的 `unbounded` 语义，审计清晰；旧版 ECS 收到只带 `workExplosion` 的上传会**安全拒收**（绝不误封）。
	- 代价：线上 `combos` 自动拦截要生效，**必须先把新版 `server.js` 部署到 ECS 并重启服务**，然后才能 `--post` 上传。
- 路线 C（快速线上止血，复用 `unbounded`）：`LoopReport.unbounded` 在 `CascadeWork` 爆炸被证明时同样写 `true`（同时额外输出 `workExplosion` 布尔字段、`DeckResult.workExplosionProven` 和 `tripSignal = "cascade-work-budget ..."` 供审计区分），不改 `post_loop_reports.js` 过滤和 `server.js` `extractProvenCombo` 的代码（仅同步注释/README 说明）。
	- 优点：`post_loop_reports.js` 现有的 `unbounded === true` 过滤和现有 ECS `/api/loop-reports` 入库闸（`server.js:784` 只看 `unbounded === true`）**原样就能接收**——不重新部署 ECS 入库代码也能让线上 `combos` 库拦截该组合（实发 `--post` 本身仍需您下令）。
	- 代价：`unbounded` 字段字面含义变宽（不再狭义等于 criterion v2 牌序循环），需要靠同步更新的注释 + `workExplosion` 字段区分两类证据。
- 说明：无论选 A 还是 C，`forced_reason = "cascadeWork"` 都需要给 `server.js` 的 `FORCED_REASONS` 白名单加值；ECS 未部署该白名单前，线上只会在平局上报里把 `forced_reason` 归一成 `''`（不影响对局平局结果本身，部署后新发生的平局自动带上）。

### 决策 3：线上已存在的 `DeckId 40–43` 及同类卡组的处置边界

- 选项 A（推荐，交给 `combos` containment 自动拦截，不手工改数据库）：证明入库后由 `combos` 最小子集包含规则自动拦截所有含该组合的 ghost（包括 `40–43` 以及玩家以后组出的任何含同组合的卡组），不手工改 `decks.flag`、不动玩家数据；玩家若自己当局组出碰到，则由客户端新预算保证「卡而不死、自动平局不扣心」。
- 选项 B（额外人工 flag 这 4 份 deckId）：除 A 之外，再额外在服务端把这 4 个具体 `DeckId`（`40, 41, 42, 43`）标记 flag（只覆盖这 4 行记录，其它包含同组合的牌组仍只靠 `combos` 拦截，且需要操作线上数据库）。默认推荐 A 足够。

**2026-12-27 用户拍板结果（m05064，权威记录）**：决策 1 = `先遥测标定再定值`；决策 2 = `路线 A：独立 workExplosion 字段`；决策 3 = `额外手工 flag 40–43`（同时保留后续 `combos` containment 作为其它包含同核心组合的牌组的防线，但本次拍板不做 ECS 服务重启、不实发 `--post`）；执行授权 = `继续修改代码并跑完验证与提交`（Steps 4–8 + 全量回归 + dry-run（绝不 `--post`）后 commit & push 到 `main`）。早前一轮（seq 3958）用户亦确认过 A/A/A 推荐项，后于 m05064 最终确定为上述组合（其中决策 3 以最终拍板的「额外手工 flag 40–43」为准，该裁决本身仍要求后续 `combos` containment 链路在代码层面就绪）。

## 8. 实施与验证记录（2026-12-27）

### 8.1 红 → 绿证据

- 红测（Step 1 骨架阶段，`ConsumeCascadeWorkUpTo` 仅原样返回不熔断，运行参数全部使用安全护栏 `GuardTotal=120`）：16 个测试 **5 failed / 11 passed（0.50s）**：
	- `ConsumeCascadeWorkUpTo_CrossingBudget_RejectsWholeBatchWithoutRunningRemainder`：`Expected: 0 But was: 20`
	- `ConsumeCascadeWorkUpTo_ExactBudget_DoesNotTrip_TripHappensOnExcess`：`Expected: 0 But was: 1`
	- `Deck40SignaturePrefabs_CascadeWorkTripsBeforeTotalRevealGuard_OnAllReproSeeds`：seed 4242 `Expected: less than 120 But was: 120`（旧代码跑到安全上限 120 由 `TotalReveals` 停住，`cascadePeak=2`）
	- `InvokeEffectEvent_AfterCascadeWorkTrip_ReturnsImmediatelyWithoutTouchingRecorders`：熔断前置断言失败
	- `ResetState_ClearsAllCascadeWorkState`：熔断前置断言失败
- 实现后转绿：目标测试 `CascadeWorkBudgetTests`（13）+ `CascadeWorkInfinityTests`（5）**18/18 passed（2.81s）**。
	- 真 prefab `deck 40` 在安全测试阈值下：seed 4242 `reveals=100 rounds=10 peakWork=200`、seed 7 `reveals=117 rounds=12 peakWork=200` 提前熔断，均早于 120 翻开安全护栏，且 `ArrangementCycleTripped == false`（证实不是 criterion v2 牌序循环）。
	- 默认阈值（`CascadeWorkPerCascade = -1`，走 `CombatBudgetGuard` 字段默认 `10,000`，`GuardTotal = 400` 与批扫一致）：**0.52s 通过**，翻开数 `< 400`。
	- 批扫分支测试：`BatchScan_Deck40WorkExplosion_PromotesToProvenInfiniteWithRouteAFields` 通过（ddmin `minimizerRuns=26`，远低于上限 120；`truncated=false`、`oneMinimal=true`、`multiSeedStable=true`、`status=infinite`、`workExplosionProven=true`、`unbounded=false`）；截断 ddmin（`maxRuns=1`）测试验证结果落 `unresolved` 而非 `clean`/`infinite`；非爆炸普通卡组保持 `clean`。

### 8.2 阈值遥测标定（§4.7）

- 样本构成（去重后 **427** 份，剔除含 `HEXBLADE` 或 `CURSE_THIRST_SHAMAN_4.0` 的牌组）：现存非爆炸录制卡组、仓库内 `Assets/SORefs/Decks` 下的 `DeckSO`、以及从 91 张非效用/非中立且占槽 4.0 卡池用固定种子 `20261227` 采样的 8 卡构筑（同种卡最多 2 张）组成并集。
- 每份样本跑 `Production()` 与 `LoopDetection()` × seeds `{4242, 7}` 共 4 局，`CascadeWorkPerCascade = 0`（纯遥测不熔断，只累计 `PeakCascadeWork`），`GuardTotal=1500`、`MaxIterations=3000`：共 **1,708 局全部完成**（约 582s，无卡死）。
- 自然结束且非循环判定样本（`budgetConcluded=False, suspectedInfinite=False, workTripped=False, iterations<3000`，共 **919** 局）`PeakCascadeWork` 分布：**P50=2、P95=9、P99=22、P99.9=88、Max=88**（最高自然样本为 `FLURRY_REVIVER;WAKING_FIGHTER;RIFT_REAPER;TWIN_STRIKER;MIMIC_BLADE;RIFT_MEDIUM;NECROMANCER;SWARM_QUEEN`，单级联峰值 88）。非随机采样的录制/`DeckSO` 自然结束子集（490 局）最大值为 **46**。即使把 1,708 局里所有非熔断局（含跑满 60 回合/1500 翻开的回合预算局）都算进去，`PeakCascadeWork` 最大也只有 **896**。
- 公式 `max(10000, ceil(W_max * 10 / 1000) * 1000)` 代入 `W_max = 88` 得 `max(10000, 1000) = 10000` → **最终默认阈值维持 `maxCascadeWorkUnitsPerCascade = 10000`**（高于自然结束峰值约 113 倍；`GameScene.unity` 上 `CombatBudgetGuard` 组件已序列化 `maxCascadeWorkUnitsPerCascade: 10000`，其它未显式序列化的场景/prefab 由 C# 字段初值自动取 10000）。

### 8.3 全量 EditMode 与 Node 测试

- 26 个 EditMode 测试类（含新增的 `CascadeWorkBudgetTests`、`CascadeWorkInfinityTests`，以及 `CombatBudgetHardStopTests`、`ForcedConclusionSettleTests`、`CombatOutcomeTests`、`DrawReportingGuardrailTests`、`RunRecorderTests`、`InfiniteDeckTerminationTests`、`RunBudgetSimTests`、`ArrangementCycleDetectorTests`、`InfinityBatchScanTests`、攻击/空挥/复活全系列与 `CurseSummonerPrefabSmokeTests`）：运行前 `SaveOpenScenes()`、确认 `Assembly-CSharp-Editor.dll` mtime 晚于最新 `.cs` 修改且无编译错误后执行，结果 **297 passed / 0 failed / 0 skipped（6.42s）**。
- `node --test server/onedeck-api/tests/combos.test.js` → **10 pass / 0 fail**（含 `workExplosion: true` 入库正例及 `unbounded:false, workExplosion:false`、`oneMinimal:false`、`multiSeedStable:false`、`truncated:true` 拒收用例）。
- `node --test server/onedeck-api/tests/draws.test.js` → **11 pass / 0 fail**（含 `drawKind:'forced', forcedReason:'cascadeWork'` 正确落库用例）。
- `python tools/scripts/build_tool_index.py --check` → OK；`python tools/scripts/build_plan_index.py` + `--check` 已随本 plan 状态更新运行。

### 8.4 Infinity Gate dry-run 验证（只 dry-run，未发送任何 `--post`）

使用非阻塞 `InfinityBatchScan.StartInteractiveScan`（`LoopDetection()`，经内部 `BuildBoundedDetectionOptions` 钳制为 `GuardTotal<=400`、`GuardRounds<=60` 等，`includeFlagged=true` 确保本地已标记候选也实测，`WritePartialReport/WriteReportOnComplete=false` 不在 `tools/outputs/` 留下未跟踪 `.md`），对 `DeckId 40–43` 四个真实候选（`targets` 列表直接切片，`StartIndex=0, MaxCandidates=4, MinimizerMaxRuns=120, MinimizerMaxSecondsPerCandidate=30`）：

- **4/4 完成，`session.Report.elapsedSeconds = 7.1s`**（此前旧编辑器在 `DeckId=40` 单份上卡死 20+ 分钟并需强杀）：
	- `DeckId=40`：`status=infinite`、`workExplosionProven=true`、`unbounded=false`、`oneMinimal=true`、`truncated=false`、`multiSeedStable=true`、`minimizerRuns=26`、`peakCascadeWork=10000`。`reportJson` 证明最小组合 `mySide = ["BLACKSMITH_4.0", "CURSE_THIRST_SHAMAN_4.0", "HEXBLADE"]`（8 张最小化到 3 张），`tripSignal = "cascade-work-budget peakWork=10000 reveals=152 seeds=4242,7"`，`reproSeeds=[4242,7]`，`workExplosion=true`、`unbounded=false`。
	- `DeckId=41 / 42 / 43`：在默认 seeds `{4242, 7}` 和 `GuardTotal=400` 下未触发工作量爆炸也未触发 criterion v2，判 `status=clean`，`peakCascadeWork` 分别为 **229 / 24 / 151**（41–43 虽然卡表包含 40 的三卡核心，但在该种子/预算窗口内未发生爆炸——这是扫描按种子采样的事实结果；它们已被本次手工 `decks.flag` 在 DB 层全部封禁，而未来若有其它含三卡核心的新牌组在对应种子触发爆炸则仍会被批扫与 `combos` containment 拦截）。
- 将真实 `session.Report` 导出为 JSON 后跑 `node tools/outputs/post_loop_reports.js <json>`（**不带 `--post`**）：输出 `entries: infinite=1 clean=3`、`postable ... : 1`（仅 `deck 40`），加 `--include-unproven` 结果相同，末尾打印 `DRY RUN — nothing was sent.`

### 8.5 线上 DB 手工 flag 40–43（已按拍板执行，未重启服务）

- 目标 ECS 实例 `i-uf66n1ofpudgn9b6rg7o`（公网 `http://8.153.150.197`），DB `/var/www/onedeck/data/onedeck.db`。执行前先跑只读核查：`deck_id` 40–43 均为 `game_version='0.2.0'`、同一玩家、4 个 `fingerprint` 无重复兄弟行、`flag=0`。
- 通过 `scripts/backup-db.js` 完成 WAL-safe 在线备份（生成 `/var/www/onedeck/data/onedeck.db.bak-2026-12-27T04-45-16-305.db`）。
- 单事务 `UPDATE decks SET flag = 1, flag_reason = 'manual: cascade-work explosion (approved 2026-12-27)', flagged_at = '2026-12-27T04:45:16.691Z' WHERE deck_id = ? AND flag = 0`：`changedRows=4`；复查四行全部 `flag=1`，套用 `server.js:453/456` 线上配牌 SQL 条件（`WHERE game_version = ? AND session_num = ? AND flag = 0 AND COALESCE(pool_eligible, 1) = 1`）查询对应 session 3–6，40–43 均不再出现（`stillServableAmong40to43=[]`）。`decks.flag` 由 prepared statement 实时读 SQLite，**无需重启 pm2 即刻生效**；`curl /api/health` 返回 `{"ok":true,...}`（服务 uptime 未中断）。
- 未触碰其它 `deck_id`、未改 `combos` 表、未部署 `server.js`、未执行 `pm2 restart`、未发送任何 `/api/loop-reports` POST。

### 8.6 后续需用户另行下令的线上动作（本次刻意未做）

1. **部署新版 `server.js` 到 ECS 并 `pm2 restart onedeck-api`**（按 `server/onedeck-api/README.md:104-158` 流程：在线备份 DB → 备份 `server.js` → 上传新 `server.js` 校验语法 → 替换并 `pm2 restart`）。
	- 收益：`extractProvenCombo` 开始接受 `report.workExplosion === true`（`combos` 库自动拦截所有包含证明最小核心组合的 ghost）；`FORCED_REASONS` 白名单开始接受 `'cascadeWork'`，平局遥测 `forced_reason` 不再被归一成 `''`。
	- 风险与回滚：属服务重启（有秒级中断），`server.js` 改动仅为白名单/字段判据增量，回滚可用 `server.js.prev-<stamp>` 还原后重启（plan 记录中已说明 DB 无 schema 变更）。
2. **实发上传 `deck 40` 证明到线上 `combos`**（必须在 ① 完成之后，否则旧版 ECS 会安全拒收 `workExplosion` 报告）：
	- 用非阻塞扫描对 `deck 40` 生成完整报告文件（含 `generatedUtc` 等顶层字段），运行 `node tools/outputs/post_loop_reports.js <report.json> --post --player-id <tools/outputs/_scan_reporter.txt 中的操作员 id>`；上传后最小核心 `{BLACKSMITH_4.0, CURSE_THIRST_SHAMAN_4.0, HEXBLADE}` 进入 `combos` containment，线上任何包含这三张卡的 ghost 组合都会被拦截（不再依赖单局种子是否触发爆炸）。
	- 同时完整客户端防爆预算的线上保护（`CombatBudgetGuard` 熔断 + 容器/循环刹停）随下一次 Unity 客户端版本打包发布后，对局内实时组出该组合的真人玩家也能自动平局不卡死。
3. **合入后全量 109 份批扫 dry-run（可选复核）**：在干净 `main` 单会话环境下用非阻塞 `StartInteractiveScan` 小切片（`MaxCandidates` 10–20/片）跑完整 `LoadDefaultCandidates` 队列，复核除 40 外其它历史牌组没有新增的已证明 `workExplosion` 最小组合；仍只 dry-run，实发上传需另行确认。

## 9. 2026-12-27 后续拍板与修订（CurseEffect `1×N` 统一 + `workExplosion` 生产参数复现门禁）

本节记录 §8 之后发生的线上动作与用户新拍板；与上文早期口径冲突时以本节为准。

### 9.1 线上封禁状态演进（40–43 与 65–67 全部解封，`combos` 现为空）

- 全量 109 份候选非阻塞 `StartInteractiveScan` dry-run 结果：criterion v2 `SuspectedInfinite` = **0** 例；`workExplosion` 在 `LoopDetection`（疲劳关闭、1 亿血木桩、预算 10,000）下触发的只有 `DeckId 40`（60 种子 `60/60` 触发，`41` 为 `0/60`（maxPeakW 6,219）、`42` 为 `0/60`（maxPeakW 7,775）、`43` 为 `0/60`（maxPeakW 4,827））；`65–67` 在 Sept 20 `bdbc7d87` 每回合复活门控与 `3919a102` once-per-round 门控后也不再循环（三卡核心 `CURSE_GARDENER + RELIC_CURSE_REVIVAL` 在 60 种子下 0 爆炸、0 criterion v2）。
- 按用户「不循环的全部解封」（`m05735`）与「真实环境下不会导致卡死的卡组应该放出来」的拍板：
	- 先在 ECS 解封 `65–67`（`decks.flag=0`、清 `flagged_fingerprints`、退休仅剩的 active combo `d6b03a5bf736e819` `CURSE_GARDENER+RELIC_CURSE_REVIVAL`），并临时在 `server.js` 加了针对 `41–43` 指纹的 `COMBO_EXEMPT_FINGERPRINTS`（已部署 ECS）。
	- 随后证实 `deck 40` 在真实 `Production()` 参数下同样不会卡死客户端：`Production()` 对 1 亿血木桩 seeds `1..60` 为 `0/60` 爆炸、全部在第 9 圈左右（翻开 `138–158` 次）被疲劳时钟杀死，`peakCascadeWork` 最大仅 **749**（阈值 10,000）；作为 ghost 与真实卡组（41/65/66/40）互搏 20 局（5 种子 × 4 对手），战斗全部在第 2–3 回合（24–86 次翻开）正常分胜负，`peakCascadeWork` 最大仅 **6**。
	- 据此进一步在 ECS 解封 `deck 40`（清 `flag` 与 `flagged_fingerprints`）并退休三卡核心 combo `2be6ba7fb23c5d61`（HTTP 302，`combos` active 归零，`flagged_fingerprints` 0 行，81 份 `flag=0` 牌组全部可正常匹配；60 次线上 `/api/decks/opponents` 探针覆盖全部 81 个不同 `deckId`，其中 `40` 出现 18 次）。

### 9.2 ① `CurseEffect` 三种 `EnhanceCurseTimes_*` 统一为单次 `EnhanceCurse(times)`（`1×N`）

- 用户拍板（`m06159`）：「①②都改，EnhanceCurseTimes_BasedOnIntSO和EnhanceCurseTimes_BasedOnTypeIDCount也统一我理解是最好的」。
- 改动（`Assets/Scripts/Effects/CurseEffect.cs`）：`EnhanceCurseTimes_BasedOnIntSO`、`EnhanceCurseTimes_BasedOnAttack`、`EnhanceCurseTimes_BasedOnTypeIDCount` 三个方法不再按次数 `for` 循环 `EnhanceCurse(1)`（也不再消耗 `ConsumeCascadeWorkUpTo` 循环配额），统一为 `if (times <= 0) return; EnhanceCurse(times);`（保留 `TypeIDCount` 原有的友方 `countTypeID` 计数逻辑）。
- 效果：`HEXBLADE`（香烟）等卡的 `cardDesc`「每有 1 攻击力,强化 1 敌方诅咒」得到的**最终诅咒攻击力不变**（总加攻都是 `times`），但由「N 次独立的 +1（N 组事件 + N 组 PopUp/AttackChange 动画请求）」变成「1 次 +N（与 `RELIC_BLOOD_PACT` 的单次强化同构）」，根除诅咒强化本身的 N 次请求/事件放大与 N 步动画播放卡顿。已核实全卡池没有任何 prefab 监听 `onEnemyCurseCardGainedAttack` / `onAnyCardGainedAttack` / `onEnemyCardGainedAttack`，`onFriendlyCardGainedAttack` 监听器只关心己方卡，改动不改变任何卡牌联动。本方法是 O(1) 单次调用，因此熔断配额只保留在真正做逐次迭代的循环（如 `AttackGiverEffect` / `AttackEffect.AttackTimes`）中。
- 测试断言同步：`Step5BatchBEngineTests`（`3 attack`）、`RoundEndAndBurialCountersTests`（`count = 3`）保留 `attackGrowth == 3` 断言并更新消息为单次强化语义。

### 9.3 ② `workExplosion` 入库追加「生产参数复现」门禁，并清理临时指纹豁免代码

- 判据分工（用户 2026-12-27 拍板）：
	- `unbounded`（criterion v2 牌序循环）：维持原判据不变，`unbounded: true` 单独即可入库。
	- `workExplosion`：只有在 `LoopDetection`（疲劳关闭）下爆炸**且** ddmin 最小化后的核心在 **`Production()` 参数**（疲劳开启、正常 HP、同一 `CascadeWorkPerCascade` 阈值）下于**每个 `reproSeed`** 都触发 `WorkExplosionTripped` 时，才允许进入 `StatusInfinite` / `workExplosionProven = true` / `combos` 库；否则一律落 `StatusUnresolved`（`workExplosionCandidate = true`、`workExplosionProven = false`、`reportJson` 为空、`truncationReason` 写明未通过的 `Production()` seed）。这类只在「疲劳关闭 + 1 亿血木桩」下才爆炸的牌组不会在真实对局中卡死玩家，不应靠封禁处理（其真实兜底由客户端 `CascadeWork` 熔断的强制平局承担）。
- 代码与字段落地：
	- `Assets/Scripts/Editor/Headless/InfinityBatchScan.cs`：`ScanWorkExplosionBranch` 在 `minimalDeck` 上做原 `boundedOptions` 复核的同时用 `RunBudgetSim.Options.Production()`（继承同一 `CascadeWorkPerCascade`）对每个 `proofSeed` 验证，全部通过才设 `result.productionWorkExplosion = true` 与 `workExplosionProven = true`，并把 `productionWorkExplosionProof: true` 传给 `LoopReportBuilder.Build`；`IsProven` 复用 `workExplosionProven` 自动与新门槛保持一致。
	- `Assets/Scripts/Editor/Headless/LoopReport.cs`：`LoopReport` 新增 `productionWorkExplosion` 字段，`LoopReportBuilder.Build` 新增可选参数 `productionWorkExplosionProof = false`（旧 5 参调用兼容、默认 false）。
	- `server/onedeck-api/server.js`：`extractProvenCombo` 入库条件改为 `hasCriterionV2 (report.unbounded === true) || hasProductionWorkExplosion (report.workExplosion === true && report.productionWorkExplosion === true)`；未满足时照旧返回 `null`（HTTP 201 存证据但 `comboKey: ''`，不会 4xx 触发客户端重试毒丸）。同时移除临时 `COMBO_EXEMPT_FINGERPRINTS` 与 `comboWithholdsDeck`，恢复标准 `findContainedCombo(...) !== ''` 过滤（`41–43` 和 `40` 的线上解封由数据库 `flag=0` + `combos` 无 active 记录自然保证，不再依赖代码豁免表）。
	- 同步更新 `tools/outputs/post_loop_reports.js` 注释与 `server/onedeck-api/README.md` 说明。

### 9.4 ①② 测试验证结果

- Node 服务端测试（本地 `node --test`）：`combos.test.js`（新增 `productionWorkExplosion` 缺失 / `false` / 字符串 `'true'` 均拒入 `combos` 用例，并删除 `COMBO_EXEMPT_FINGERPRINTS` 测试）+ `draws.test.js` 合计 **21/21 passed**。
- Unity EditMode（同步 `AssetDatabase.Refresh(ForceSynchronousImport)` 后确认 DLL mtime 晚于 `.cs` mtime、`isCompiling=false`、0 编译错误、`SaveOpenScenes` 后运行）：
	- 批次 1（`CascadeWorkBudgetTests`、`CascadeWorkInfinityTests`（含新测试 `BatchScan_Deck40IsolationOnlyWorkExplosion_StaysUnresolvedUnderProductionGate` 与正向测试 `BatchScan_ProductionReproducibleWorkExplosion_PromotesToProvenInfiniteWithRouteAFields`）、`Step5BatchBEngineTests`、`RoundEndAndBurialCountersTests`、`CombatBudgetHardStopTests`、`RunBudgetSimTests`）：**71/71 passed（0 failed）**。
	- 批次 2（`AttackEffectTests`、`AttackBuffConsistencyTests`、`AttackAttributeConsistencyTests`、`ForcedConclusionSettleTests`、`CombatOutcomeTests`、`InfiniteDeckTerminationTests`）：**65/65 passed（0 failed）**。两批合计 **136/136 passed**。
- **线上部署已完成（2026-12-27 15:28，用户指令「部署」）**：按 README Update deploy 流程部署 commit `fba49e30` 的 `server/onedeck-api/server.js` 到 ECS `i-uf66n1ofpudgn9b6rg7o`（`/var/www/onedeck/server/server.js`）：先在线备份 DB `/var/www/onedeck/data/onedeck.db.bak-2026-12-27T07-27-58-111.db`（1542 pages）并备份旧代码 `/var/www/onedeck/server/server.js.prev-20261227-152758`；远端 `node --check` 通过、`require` 依赖零差异（未跑 `npm install`）、远端 `sha256sum` `0a506afe2cf7446bc102ccb7d076d5809b5174359a65270b68502b84ca9ec8cc` 与本地一致；`pm2 restart onedeck-api` 完成（pid 759762、status online、`pm2-error.log` 0 字节、启动日志干净），内外网 `/api/health` 均返回 `200 {"ok":true,...}`，`POST /api/loop-reports {}` 返回 `401 {"error":"unknown_player"}`。`inspect-db.js` 全 `ok`：`decks=81 (flagged=0), active_combos=0, flagged_fingerprints=0`。线上进程已确认：无 `COMBO_EXEMPT_FINGERPRINTS`，`FORCED_REASONS` 含 `cascadeWork`，`extractProvenCombo` 执行 `unbounded === true` 或 `workExplosion === true && productionWorkExplosion === true` 双轨门禁。回滚方式：`cp /var/www/onedeck/server/server.js.prev-20261227-152758 /var/www/onedeck/server/server.js && pm2 restart onedeck-api`。① 的 `CurseEffect 1×N` 与客户端熔断随下一次客户端打包生效。
