# 定向强化概率修复方案（p 语义 / gold 带宽）

> Status: implemented
> Evidence: 246ad8fb (directed upgrade probability fix)

- 日期：2026-12-20
- 原状态：**已按方案 A 实施（2026-12-20）**（代码/测试/文档已改，实施记录见 §9）
- 背景：ShopBench 巡检 §9.2（`docs/ShopBench_2026-12-19.md`）实测「定向强化第 2 档无效」

## 0. 一句话结论

`MetaRollService.RollRow` 把 `p`（0.75 / 0.875 / 1.0）当成与 gold 共用同一个 `[0,1)` 随机数的**绝对带宽**：
先被 `Mathf.Min(p, 1 - q)` 夹到 0.87（q=.13），又在 gold 用掉后把 gold 的 0.13 带宽算进 directed。
结果：tier1 与 tier2 在 gold live 时分布逐项相同，且 gold 用掉后的槽位多拿 13% 定向。
**推荐方案 A**：按设计文档字面的**条件概率**读法修——先判 gold(q)，未中 gold 的报价里以 p 出 directed，其余 mixed。

## 1. 现状证据（games=5, gold live, 2000 行/档, K=3, meta 关）

| tier | 宣称 p（`DirectedP`） | 实测 Dir / Gold / Mixed | Dir 占比 |
|---|---|---|---|
| 0 | 0.75 | 4572 / 718 / 710 | .762 |
| 1 | 0.875 | 5293 / 707 / **0** | .882 |
| 2 | 1.0 | 5293 / 707 / **0** | .882（与 tier1 逐项相同） |

- 无 gold 时（games=1）：三档 .750 / .881 / 1.000，正常。
- 分槽（games=5, tier0, 3000 行）：slot0 .750 / slot1 .768 / slot2 .769 —— gold 出过后，后续槽 directed 从 .75 涨到 .88。

## 2. 根因（`Assets/Scripts/Managers/MetaRollService.cs` 194-214）

```csharp
double r = rng.NextDouble();
float gold = GoldLive(games, progress, pool, cfg) ? cfg.goldChance : 0f;   // .13，gold 用掉后仍为 .13
if (!goldUsed && gold > 0f && r < gold) { ...Gold...; goldUsed = true; continue; }
float directed = Mathf.Min(DirectedP(progress, cfg), 1f - gold);          // p 被夹到 .87
if (r < gold + directed) { ...Directed... }
row.Add(Mixed);
```

1. **夹断**：`1 - gold = .87`，于是 tier1 的 .875 与 tier2 的 1.0 都变成 .87 → 两档相同（且 .87+.13=1，tier1 起 Mixed 归零）。
2. **带宽泄漏**：`goldUsed` 只挡了 gold 分支，阈值仍是 `gold + directed`；gold 出过后原本 [0,.13) 的 gold 段落到 directed 里 → tier0 整体 .762（应为 .75），分槽 .750→.768→.769。
3. **设计与实现不一致**：设计句（`docs/OuterLoop_Design_Of_Record.md` 89-94）是「gold q，**else** directed p，**else** mixed … p capped at 1.0」——字面是条件概率；卡面（`ShopSettleMode.cs:1343`）与 `DirectedP()` 显示 .75/.875/1.0。抽样用的却是另一种数。

## 3. 推荐方案 A：条件概率（字面语义）

### 3.1 语义

每个 offer：**gold 概率 q；否则（在没中 gold 的报价里）directed 概率 p；否则 pure-mixed**。

- 金卡仍可出（`!goldUsed && GoldLive`）：P(gold)=q；P(dir)=(1−q)p；P(mixed)=(1−q)(1−p)
- 本行金卡已出，或 gold 不 live：P(dir)=p；P(mixed)=1−p
- p 仍 capped at 1.0：tier2 = 除 gold 外全 directed（Mixed 归零）。与文档 "capped at 1.0" 一致。

### 3.2 代码改动（只改 1 个方法）

`Assets/Scripts/Managers/MetaRollService.cs` `RollRow()`（194-214 行），保持每槽 **一次** `NextDouble()` 的调用结构（不改 RNG 消耗序列，除分类边界外同 seed 行为同此前）：

```csharp
double r = rng.NextDouble();
bool goldLive = !goldUsed && GoldLive(games, progress, pool, cfg);
float gold = goldLive ? cfg.goldChance : 0f;
if (goldLive && r < gold)
{
    row.Add(new MetaOffer { Kind = MetaOfferKind.Gold });
    goldUsed = true;
    continue;
}
// 4.6 grammar is conditional: gold with q, ELSE directed with p of the non-gold remainder.
double u = gold > 0f ? (r - gold) / (1.0 - gold) : r;
if (u < Mathf.Clamp01(DirectedP(progress, cfg)))
{
    ... // 原 directed 分支（kinds / usedKinds / Directed offer）不变
}
row.Add(new MetaOffer { Kind = MetaOfferKind.Mixed });
```

- 同时更新 174 行 XML 注释（"directed (p) after gold"）。
- 可选：`DirectedP` 返回值套 `Mathf.Clamp01(...)`，防 asset 填 > 1。
- **不改**：`MetaConfigSO` 字段、`MetaConfig.asset`、`ShopSettleMode.cs:1343` 的「+12.5%」文案（现在它如实描述条件 p）。
- 可选文案澄清：把升级说明改成「定向包概率 +12.5%（非金卡）」。

### 3.3 修后预期（K=3, q=.13, meta 关）

| tier | p | 修前 Dir / Gold / Mixed | 修后 Dir / Gold / Mixed |
|---|---|---|---|
| 0 | .75 | .762 / .120 / .118 | **.665 / .114 / .222** |
| 1 | .875 | .882 / .118 / 0 | **.775 / .114 / .111** |
| 2 | 1.0 | .882 / .118 / 0 | **.886 / .114 / 0** |
| 无 gold（games=1） | .75/.875/1.0 | .750/.881/1.000 | 不变 |

- 单槽理论值 P(dir)=(1−q)p = .6525 / .7613 / .87；行内 gold 只一次后的重分配把整体抬到上表（.665/.775/.886）。
- 每档真实增量约 +11pt（原来 +12pt / 0）。

### 3.4 平衡影响（需知悉）

- tier0 / tier1 的定向占比各降 ~10pp，mixed 从 .118→.222、0→.111。
- gold live 是 G2 之后的大多数对局 → 定向包获得速度明显变慢；这也是移除「泄漏」后的真实值。
- 建议实施后重跑一次毕业/经济模拟（35/26/20 等数字基于旧 grammar）；若不能接受变慢 → 走方案 B。
- 存盘兼容：无 schema 变化；`metaTiers` 值不变。

## 4. 备选方案 B：绝对份额（保 75% 基线，改 cap + 档位）

- `MetaConfigSO.cs:37-38` + `MetaConfig.asset:27-28`：
	`directedPerTier` .125 → **.06**；`directedCap` 1 → **.87**（= 1−q）。
- `RollRow`（gold 仍优先占 [0,q)）：
	- gold 尚可出：阈值 = `gold + min(p, 1−q)`；mixed 剩余。
	- gold 已出（goldUsed）：把 directed 归一为 `p/(1−q)`（否则 gold 的 13% 空洞无主）。
	参考实现：
  ```csharp
  bool goldLive = !goldUsed && GoldLive(games, progress, pool, cfg);
  float gold = goldLive ? cfg.goldChance : 0f;
  if (goldLive && r < gold) {...gold...}
  float directed = Mathf.Min(DirectedP(progress, cfg), 1f - cfg.goldChance);
  if (goldUsed && cfg.goldChance < 1f && cfg.goldChance > 0f) directed /= 1f - cfg.goldChance;
  if (r < gold + directed) {...directed...}
  ```
- 预期（K=3, q=.13）：tier0 **.764**/.114/.122（≈现状 .762）、tier1 **.825**/.114/.061、tier2 **.886**/.114/0；games=1 → .75/.81/.87。
- 同步改动：`MetaCardFaceTests.cs:117,201` 文案 →「+6%」；`MetaRollServiceTests.cs:114-121` 期望 → .75/.81/.87；同文件设 `directedChance = 1f` 的合成配置（约 169、218 行）要显式 `directedCap = 1f` 才能保持全定向；`docs/OuterLoop_Design_Of_Record.md:94,215` 的 "capped at 1.0 / +0.125" 改写。
- 优点：tier0 体验基本不变。缺点：卡面「+12.5%」得改「+6%」；改 3 个配置/管线点。

## 5. 为什么不选「只修 cap」

只把 `1 - gold` 换成 `goldUsed ? 1 : 1 - gold` 不够：在 .125 步长下 tier1=.875 与 tier2=1.0 仍都被夹到 .87（cap 仍是 1−q）→ 两档依旧相同。
必须二选一：**改语义（A）** 或 **改数值 cap（B）**。

## 6. 测试与验证

1. 新增分布回归测试（防再犯）：`Assets/Scripts/Editor/Tests/MetaRollServiceTests.cs`
	 - `DirectedUpgrade_RaisesTheRolledShare_OnEveryTier`：tier 0/1/2、games=8（gold live）、seeds 1..4000、`cfg`=生产 MetaConfig；断言 share ≈ .665/.775/.886（±.03），且 `tier2 - tier1 > .05`；games=1（gold 不 live）→ .75/.875/1.0 (±.03)。
2. 现有测试核对（A 下应全过）：`DirectedP_StartsAtBase_AndTheUpgradeCaps` 不变；`Gold_IsNotLiveBeforeG2...`（goldChance=1 合成）仍恰好 1 gold/行；`DirectedKinds_AreUniquePerRow...`（directedChance=1, goldChance=0）p=1 → 全 directed；`MetaPool_OpensStrictlyAfterRun10`、`Packs_DoNotRepeat...` 不受影响。
3. Seed 敏感测试：`ShopBenchToolTests`（seed1 行内容 / Claim(0) 卡数）、`MetaSettleSessionTests` —— A 会改部分 seed 的行种类，若固定值断言失败，**重新 pin seed**，不放宽断言。
4. 回归组（上一轮 15 组）：MetaRollServiceTests, MetaSettleSessionTests, MetaSettleServiceTests, MetaCardFaceTests, ShopBenchToolTests, MetaBonusTests, MetaRosterTests, MetaTestSandboxTests, ShopSettleModeTests, ShopSettleAutoTests, SettleExitShopRefreshTests, ForcedConclusionSettleTests, ShopRollOutcomeTests, ShopRngSeedingTests（另可加 RoundEndAndBurialCountersTests）。
5. 验证顺序：改代码 → `refresh_unity` → 跑测试 → 重跑 `.agent_workspace/shopbench/probe_meta_extra.cs`（预期见 §3.3）→ 更新 `docs/ShopBench_2026-12-19.md` §9.2 与 `docs/OuterLoop_Design_Of_Record.md` §4.6。

## 7. 文档改动清单

- `docs/OuterLoop_Design_Of_Record.md`：89-94 行写明 p 的条件概率读法（"p is conditional on the offer not being gold: P(directed)=(1−q)p"）；96-97 的旧测量注明待重测；215 行升级表（A 数值不变）。
- `docs/ShopBench_2026-12-19.md` §9.2（115-127）：记录根因 + 修复后数字。
- （B）另需改 94 / 215 的 cap 与步长文案。

## 8. 风险 / 备注

- gold 边际 share 实测 ~.114（q=.13 + 一行最多一个的副作用）——本次不动。
- 不动「meta 10% gate 先抽」「同 kind 一行一次」等逻辑。
- 回滚：A 只动 `MetaRollService.RollRow` 一段。

## 9. 实施记录（2026-12-20）

- `Assets/Scripts/Managers/MetaRollService.cs` `RollRow` 按 §3.2 修改（`goldLive` + 条件归一 `u = (r - gold) / (1 - gold)` + `Mathf.Clamp01(DirectedP)`）；`MetaConfigSO` / asset / 文案未动。
- `Assets/Scripts/Editor/Tests/MetaRollServiceTests.cs`：新增 `DirectedUpgrade_RaisesTheRolledShare_OnEveryTier_WhenGoldIsLive`（期望 .665/.775/.886；4000 seeds 实测 .664/.770/.882）与 `DirectedUpgrade_MatchesP_WhenGoldIsNotLive`（.750/.875/1.000）。
- 测试：`MetaRollServiceTests` 16/16 通过；16 组回归（原 15 组 + `MetaCardFaceTests`）205/205 通过（2.19s）；seed 敏感测试（`ShopBenchToolTests` 24、`MetaSettleSessionTests` 10、`MetaSettleServiceTests` 6、`ShopSettleModeTests` 30、`MetaCardFaceTests` 5）无需改断言；另跑 `CompendiumTests`（经 `MetaSettleService` 走 RollRow）9/9 通过。
- `probe_meta_extra` 重跑（games=5，2000 行/档）：tier0 `.664/.114/.222`、tier1 `.770/.120/.110`、tier2 `.882/.118/0`；games=1 不变 `.750/.881/1.000`；G12 `.603/.098/.201/.099`；FIXEDXP 4 行不变。
- 文档：`docs/OuterLoop_Design_Of_Record.md` §4.6 写明条件概率读法；`docs/ShopBench_2026-12-19.md` §9.2 标已修并记修后数字。
- 待办：经济/毕业模拟在新分布下重测（旧 35/26/20 等数字未复测）。
