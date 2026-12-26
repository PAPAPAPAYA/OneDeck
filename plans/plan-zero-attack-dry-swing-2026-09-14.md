# Plan: 0 攻击力生物空挥（dry swing）

> Status: implemented
> Evidence: 2026-12-26 用户 5 项拍板 + 执行拍板「更新 plan + 直接修改代码实施」。EditMode 红测基线 18 中 13 fail/5 pass 后全绿；EditMode 回归 148/148 passed（AttackEffectTests / AttackBuffConsistencyTests / AttackAttributeConsistencyTests / Step5BatchBEngineTests / ReviveEffectTests / ReviveEffectSelectorTests / ReviveOncePerRoundGateTests / ReviveOncePerRoundPrefabTests / FatigueWildcardReviveTests 等）与追加 60/60 passed；test_sim40.py 15/15 OK、one_deck_damage_sim.py --selftest-40 ALL PASS。
> Note: 代码 / prefab / EditMode / Python sim 已全部落地。Infinity Gate dry-run 批扫于 2026-12-26 在多会话并发脏工作区（Forced-draw rev4 未提交改动）预跑时受阻：旧 Editor PID 38416 扫到 deck 40（含 HEXBLADE，全表 BLACKSMITH_4.0x2 / ELITE_REVIVER / UTILITY_ODDS_1 / CURSE_THIRST_SHAMAN_4.0 / RELIC_WHITE_BANNER / UTILITY_REROLL_1 / HEXBLADE）主线程死循环被强杀；重启后并发会话 DrawReportingGuardrailTests.cs 编译错误令 Unity 进入 Safe Mode，且 deck 40 死循环根因未在干跑上定位。按「合入后跑 Infinity Gate 批扫 dry-run」，待合入 main 且单会话干净工作区重跑 dry-run（只 dry-run、不 post）。

## 定稿拍板（2026-12-26 用户裁决）

| 议题 | 用户拍板 | 落地口径 |
|---|---|---|
| 自伤空挥与友方攻击事件（`self_attack_dry_swing`） | 也空挥，照发友方攻击事件 | `AttackSelfTimes` 0 伤害段走 dry swing（不扣 HP/盾、不发 `onTheirPlayerTookDmg`/`onMyPlayerTookDmg`、不记伤害统计）+ 照常 `RaiseAttackEvents()` |
| 多段攻击遇 0 攻击段数处理（`multi_segment_zero`） | 按原段数挥 N 次 | `AttackTimes` / `AttackSelfTimes` 外层只拦 `myCardScript == null \|\| times <= 0`；循环 `times` 次每段重算 `totalDmg`：`totalDmg > 0` 正常段、`<= 0` dry swing，每段都发攻击事件 |
| GRAVE_ROBBER 无合法复活目标（`grave_robber_miss`） | 落空必定空挥 1 次 | `GraveRobberEffect` 未拿到本次有效复活目标时调用同 GO `AttackEffect.ForceDrySwingOnce()`；容器随后的 `Attack()` 消费一次性标志，固定挥 1 段、当段 `totalDmg = 0`（忽略自身攻击 buff/快照），下一次普通 `Attack()` 恢复正常 |
| 空挥音效 / 震屏 / 动画反馈（`dry_swing_sfx_shake`） | 保留完整音效+震屏 | dry swing 捕获同构 `AnimationRequestType.Attack` 请求（`attackerCard = myCard`、正确 `isAttackingEnemy`、`onHit = null` 不伤 HP 不弹伤害飘字），不跳过动画管线 |
| 连带范围（`companion_scope`，多选） | 同步 Python sim + 补单测；合入后跑 Infinity Gate 批扫 dry-run | 同步改 `tools/scripts/one_deck_damage_sim.py` 与 `tools/scripts/test_sim40.py`；完成后跑 Infinity Gate dry-run 批扫（只读 dry-run，不 post）。3.0 未勾选 -> 3.0 仅做只读排查、不改 prefab |

## 背景与根因

- 原逻辑 `AttackEffect.AttackTimes` / `AttackSelfTimes` 在 `GetAttack() <= 0` 时整体 `return`（原 `AttackEffect.cs:41` / `:97`）：0 攻生物被 `Attack()` 驱动时完全不动、无攻击动作、不发 `onAnyCardAttacked` / `onAnyFriendlyCardAttacked`，依赖“攻击动作/友方攻击事件”的卡与表现断链。
- `GRAVE_ROBBER`（食尸鬼，4.0）机制（卡面：复活 1 攻击力最高敌方，攻击力变为该卡攻击力，攻击）：
  - 原实现（2026-09-14 side change）：prefab 给容器补了 `Attack` 调用并挂上 `AttackEffect` 与 `ReviveEffect`，`GraveRobberEffect.ReviveStrongestEnemyAndSnapshot` 复活后写 `attackSnapshotValue`（`CardScript.GetAttack()` 中 `attackSnapshotValue >= 0` 覆盖其他攻击源，字段 `CardScript.cs:137`）。
  - 漏洞 1：墓地无合法敌方生物时 `ReviveTheirCards` 提前返回，`CombatManager.lastCardRevived` 残留旧值，导致食尸鬼误拿上一场复活对象写快照并攻击。
  - 漏洞 2：自身 0 攻未命中时原 `AttackTimes` 因 `GetAttack() <= 0` 静默跳过，整个动作无攻击事件也无表现。

## 改动点（定稿）

1. `Assets/Scripts/Effects/AttackEffect.cs`
   - 外层守卫：`AttackTimes` / `AttackSelfTimes` 仅保留 `myCardScript == null || times <= 0`（通过 `times` 检查后才消费一次性强制空挥标志：将本次 `times` 固定为 1 且本次段 `forceDrySwing = true`）。
   - 每段伤害值统一用 `ComputeTotalDamage()`（`(myCardScript != null ? myCardScript.GetAttack() : 0) + extraDmg`）在每段循环内重算。
   - 每段开启 `BeginAttackSegmentScope` 后：
     - 正常段（非强制空挥且 `totalDmg > 0`）：`AttackTimes` 走原 `BloodPactConvertsDamage() ? EnhanceCurseForBloodPact() : DecreaseTheirHp()`，`AttackSelfTimes` 走 `DecreaseMyHp()`。
     - dry swing 段（`totalDmg <= 0` 或强制空挥）：`CaptureDrySwingAttackRequest(bool isAttackingEnemy)` 用 `EffectChainManager.Me.currentEffectRecorder` 拿 `EffectRecorder` 并添加 `AnimationRequest { type = AnimationRequestType.Attack, attackerCard = myCard, isAttackingEnemy = ..., onHit = null }`（`isAttackingEnemy` 与 `HPAlterEffect` 口径一致：`AttackTimes` 用 `myCardScript.theirStatusRef != combatManager.ownerPlayerStatusRef`，`AttackSelfTimes` 用 `myCardScript.myStatusRef != combatManager.ownerPlayerStatusRef`）；不改 HP/盾、不发伤害事件、不转化血契、不增强敌方诅咒。
     - 每段结尾均调用现有 `RaiseAttackEvents()`（更新 `lastCardAttacked`，按 `myStatusRef == combatManager.ownerPlayerStatusRef` 决定 `RaiseOwner()` / `RaiseOpponent()`，发 `onAnyCardAttacked` 与 `onAnyFriendlyCardAttacked`）并 `EndAttackSegmentScope()`。
   - 公共入口 `public void ForceDrySwingOnce()`：设置 `bool _forceNextDrySwing = true`（幂等；在 `AttackTimes`/`AttackSelfTimes` 通过 `myCardScript == null || times <= 0` 守卫后才消费）。

2. `Assets/Scripts/Effects/ReviveEffect.cs`
   - 在 `ReviveChosenCards` 入口（所有 `OncePerRoundSpent()` / `amount == 0` / `revivedCards.Count == 0` 提前 return 之前）加 `if (combatManager != null) combatManager.lastCardRevived = null;`；保留循环内每张成功复活卡 `lastCardRevived = card.GetComponent<CardScript>()` 的原赋值。这样 `ReviveTheirCards`、`ReviveMyCards`、`ReviveSelf` 等所有入口失败都不会泄露陈旧 `lastCardRevived`。

3. `Assets/Scripts/Effects/GraveRobberEffect.cs`
   - 新增可选序列化/懒查找字段 `public AttackEffect attackEffect;`（`GetComponent<AttackEffect>()` 优先、`myCardScript.GetComponentInChildren<AttackEffect>(true)` 兜底，prefab 上与 `reviveEngine` 同在 `'rob the strongest'` GO 上，无需改 `GRAVE_ROBBER.prefab`）。
   - `ReviveStrongestEnemyAndSnapshot`：调 `ResolveReviveEngine()?.ReviveTheirCards(1)`（`reviveEngine` 为 null 时 `GetComponent<ReviveEffect>()` / `GetComponentInChildren<ReviveEffect>(true)` 兜底）；`ReviveChosenCards` 入口已清 `lastCardRevived`。
   - 仅当 `revived != null && revived.gameObject != myCard && revived.myStatusRef != null && revived.myStatusRef != myCardScript.myStatusRef` 判定为本次成功复活敌方卡 -> 写 `attackSnapshotValue = revived.GetAttack()`、清 `attackGrowth` / `attackModThisRound`（沿用原逻辑）。
   - 否则视为落空：不写快照，改调 `ResolveAttackEffect()?.ForceDrySwingOnce()`，由容器链紧随其后的 `Attack()` 消费并恰好空挥 1 次（不双挥、不吃自身 buff）。

4. Prefab 旧攻击残留清理（仅改以下两个 4.0 prefab）
   - 实测结构（已核对 YAML）：
     - `RIFT_ACOLYTE.prefab`：独立子 GO `'attack'` 只挂 `CostNEffectContainer`（调 `Attack`）与 `AttackEffect`；root 上有专用 `GameEventListener` 单独调用该容器（`InvokeEffectEventVoid`）。其余 `'pro 1 rift'`（`AddCardToMe`）和 `'wake pro 2 rift'`（`AddCardToMe`）在各自独立子 GO / 独立 listener 上。
     - `SACRIFICIAL_SPIRIT.prefab`：独立子 GO `'attack'` 只挂 `CostNEffectContainer`（调 `Attack`）与 `AttackEffect`；root 的同一个 `GameEventListener`（`OnMeRevealed`）的 `response` 里有 **3 个持久化调用**，按序指向 `'attack'` 容器、`'bury friendly'`（`BuryMyCards`）、`'enhance curse'`（`EnhanceCurse`）。
   - 清理方式（必须用 `PrefabUtility.LoadPrefabContents` + `SaveAsPrefabAsset`）：
     1. 找到只含 `CostNEffectContainer`（调用 `Attack`）+ `AttackEffect` 的子 GO `'attack'`。
     2. 遍历所有 `GameEventListener.response` 与 `CostNEffectContainer.effectEvent`，用 `UnityEventTools.RemovePersistentListener` 按逆序**只删除 target 属于 `'attack'` GO（或指向 `'attack'` GO 上组件）的那一项调用** —— 对 `SACRIFICIAL_SPIRIT` 必须保留 `BuryMyCards` 与 `EnhanceCurse` 两项。
     3. 删除清理后 `response.GetPersistentEventCount() == 0` 的空 `GameEventListener` 组件（即 `RIFT_ACOLYTE` 的专用 `attack` listener），再删除 `'attack'` 子 GO。
     4. 断言不存在 `GetPersistentTarget(i) == null` 的悬空持久化调用，`SaveAsPrefabAsset` 保存。

5. Python sim 同步（`tools/scripts/one_deck_damage_sim.py` + `tools/scripts/test_sim40.py`）
   - `resolve_attack_40(state, attacker, target_state_owner=None, terms=None, times=None, force_dry_swing=False)`：
     - `attacker.exiled` 或 `times <= 0` 返回 0；`times`/`terms` 缺省处理不变；非法 term 形状在循环前 `_trip` 一次并返回 0。
     - `force_dry_swing=True` 时固定 1 段、`total_per_hit = 0`；否则循环 `range(times)`，每段重算 `card_atk_total` / `total_per_hit`（含 `attack_now_40`、`grave_lord` 光环、诅咒 override 与 `fixed` 加项，逻辑与原单次计算一致）。
     - 每段当 `total_per_hit <= 0` 为 dry swing：`actual = 0`、不改 `state.hp`、不触发 `blood_pact` 转化、不累计 `damage_dealt` 与 `total` 返回值，照常 `bus.fire('attack', ...)`（payload `total: 0, actual: 0, self: is_self, segment, segments`）。
     - 当 `total_per_hit > 0`：保持原血契转化（`verb_enhance_enemy_curse(state, attacker, total_per_hit)`，`actual = 0`）或正常扣血（`state.hp` 下限 0、`damage_dealt[target] += actual`、`total += total_per_hit`），并照常 `bus.fire('attack', ...)`。
   - `_grave_robber_reveal`：miss（`target` 为空）分支改为调用 `resolve_attack_40(state, card, force_dry_swing=True)`，不再调用 `verb_attack`（避免双挥）；命中分支不变（`revive_card_40` -> 读 `attack_now_40` 写 `verb_hold_attack_40` -> `verb_attack(state, card)`）。
   - `CombatStats._on_attack`（`one_deck_damage_sim.py:4662`）不改：dry swing 会让 `attack_events` +1、`dropped_nogate` +1 并提前 return（不进 `attacks_by`/`dmg` 账本），单测断言这一行为。
   - `test_sim40.py`：
     - 修预存失败 `test_pool_container_distribution`：prefab 清理前实测 `sum(container_counts) = 162`、分布 `[0]*18 + [1]*36 + [2]*48 + [3]*10`（112 张）。清理掉 `RIFT_ACOLYTE` 与 `SACRIFICIAL_SPIRIT` 各自的 `'attack'` 容器（各在 `OnMeRevealed` 上 1 个容器）后预期 `sum == 160`、分布 `[0]*18 + [1]*36 + [2]*50 + [3]*8`、`RIFT_ACOLYTE` `containers_by_event == {'OnMeRevealed': 1, 'OnMeRevived': 1}`、`SACRIFICIAL_SPIRIT` `{'OnMeRevealed': 2}` —— 实施后用 Python 实测核对零误差。
     - 新增 sim 测试：0 攻单段空挥发 `attack` 事件且 0 伤害；多段全 0 按 `times` 发 N 次 `attack` 事件；段间攻击降为 0（在 `attack` 回调里削弱）时每段重算（第 1 段掉血、后续 0 伤害）；`AttackSelf`（`target_state_owner = card.owner`）0 攻空挥发友方 `attack` 事件且 `self=True`；`blood_pact` 下空挥不增强敌方诅咒而正攻段仍转化；`GRAVE_ROBBER` miss 强制空挥恰好 1 次（即使食尸鬼被强化了攻击也不掉血），命中路径照旧。
     - 自检 `python tools/scripts/one_deck_damage_sim.py`（内置自测断言）与 `test_sim40.py` 全部通过。

6. EditMode 单测（集中在 `Assets/Scripts/Editor/Tests/AttackEffectTests.cs`）
   - 改写原 3 条 0 攻不挥断言为 dry swing 断言（改名 + 新断言，不删测试）。
   - 新增覆盖：多段全 0 按原段数挥 N 次；每段重算（第 1 段正攻、攻击事件回调降攻后第 2/3 段 dry swing）；负数 `ComputeTotalDamage()` 走 dry swing 不治疗敌人；`times <= 0` 仍不挥；自伤 0 攻不掉血不掉盾、按攻击方阵营发友方攻击事件、不发伤害事件；0 攻 dry swing 不触发血契转化；`extraDmg` 把 0 攻抬成正伤时正常伤害；`ReviveChosenCards` 空手清空 `lastCardRevived` 且正常复活仍写回；`GRAVE_ROBBER` 真实 prefab 容器链空墓地恰好 1 次 dry swing（无视自身 `attackGrowth` 与预污染的 `lastCardRevived`，不写快照），直调路径下一次正常攻击不受残留强制标记影响；有合法敌方墓地卡时正确选 `MaxAttack`、写快照并造成对应伤害；`RIFT_ACOLYTE` / `SACRIFICIAL_SPIRIT` prefab 无残留 `AttackEffect` 与悬空持久化调用且保留 `AddCardToMe` / `BuryMyCards` / `EnhanceCurse` 绑定；`GRAVE_ROBBER` prefab 审计通过。
   - 红绿顺序：先写测试并 `refresh_unity(compile: "request")` + 验证程序集新鲜度，跑红确认新用例在旧实现下失败，再改实现跑绿。

## 行为影响面与 3.0 排查（只读）

- 4.0 当前 `printedAttack == 0` 且挂 `AttackEffect` 的卡共 **12 张**：4 张带 `AttackResolverSource`（`CURSE_EATER`、`GRAVE_GIANT`、`MIMIC_BLADE`、`REANIMATOR`）+ 8 张无 resolver（`CURSE_REVIVER`、`DOOM_HERALD`、`GRAVE_ROBBER`、`HEXBLADE`、`HEXER`、`RIFT_ACOLYTE`、`SACRIFICIAL_SPIRIT`、`UNFINISHED_ROBOT_4.0`）。
- `RIFT_ACOLYTE` 与 `SACRIFICIAL_SPIRIT` 清理多余 `AttackEffect` 后不产生本体空挥；其余 10 张在自身/解析器攻击为 0 且被驱动攻击时从“静默跳过”变为“空挥 + 发攻击事件 + 播放攻击动作表现”。
- `AttackSelf` 0 攻同样空挥并发攻击事件（友方攻击事件监听器如 `RELIC_HIVE`、`RELIC_ATTACK_HEX`、`RELIC_ATTACK_BURIAL` 会响应 0 攻自伤空挥，这是拍板 1 的直接后果）。
- 3.0 只读排查（`Assets/Prefabs/Cards/3.0 no cost (current)` 排除 `_DONT INCLUDE` 与 `-1_Test`）：**0 张** `printedAttack == 0` 且挂 `AttackEffect` 的活动卡，3.0 prefab 一律不改。

## 验收与 Infinity Gate

- EditMode：`AttackEffectTests` 全绿，并回归 `ReviveEffectTests`、`ReviveOncePerRoundGateTests`、`ReviveEffectSelectorTests`、`ReviveOncePerRoundPrefabTests`、`FatigueWildcardReviveTests`、`CardSelectorHardeningTests`、`Step5BatchBEngineTests`、`AttackBuffConsistencyTests`、`AttackAttributeConsistencyTests` 及血契/攻击反应相关测试（先检索类名再跑）。如有失败必须逐条归因（本次改动 vs 预存基线），不得静默放过。
- Python：`python tools/scripts/one_deck_damage_sim.py` 自检通过 + `test_sim40.py` 全绿。
- Infinity Gate：先读 `plans/plan-infinity-detection-2026-09-17.md` §24 操作手册，按其规定方式做只读 dry-run 分片批扫（遵守 `ScanGuardTotal=400` 等成本上限，不执行 `post_loop_reports.js` 发帖），记录扫描口径、覆盖牌组数与 proven 循环数。
- Plan 状态：全部验收通过后把顶部 `Status` 改为 `implemented` 并运行 `python tools/scripts/build_plan_index.py` 重建 `docs/PlanIndex.md`。
