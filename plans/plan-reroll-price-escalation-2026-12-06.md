# 重掷费用递增（每店重置，step+1）— 总案（已实施）

> Status: implemented
> Evidence: 68a52198 (reroll price escalation; RerollPriceEscalationTests 5/5)
> Note: Play verification (section 7 checklist) pending.

原状态：已实施（2026-12-06；EditMode 全量 877 = 876 通过 / 0 失败 / 1 常驻跳过，新增 RerollPriceEscalationTests 5 例全绿；未提交，Play 待验 §7 清单）。

## 1. 背景与动机

重掷价当前全程固定 2（`Assets/SORefs/ShopRefs/Money/RerollPriceRef.asset` value=2），而进店工资线性增长（12 + 2×场次）：第 1 场重掷 ≈ 工资 17%，第 10 场 ≈ 6%，第 20 场 ≈ 4%。后期重掷近乎免费，「刷到货架完美为止」成为无脑策略，金币失去决策意义。引入每店递增价：同一次进店内第 k 次付费重掷比第 k−1 次贵，边际决策永远有价，且自动抗收入膨胀（无需随场次调参）。

## 2. 现状事实（已逐条代码核实，file:line 为准）

- 重掷价唯一读取口：`ShopManager.RerollPrice` 属性（ShopManager.cs:581）= `RerollPriceRef != null ? RerollPriceRef.value : 0`。
- `Reroll()`（ShopManager.cs:583-619）流程：免费优先（:587-598，`FreeRerollsLeft = bonus.freeRerolls − _freeRerollsUsedThisVisit`）→ 可付判定 `purse.value < RerollPriceRef.value`（:589，不够则 early return 只打日志）→ 扣款 `purse.value -= RerollPriceRef.value`（:602）→ **紧接着已调 `ShopChrome.RefreshIfActive()` + `ShopSectionPanels.RefreshIfActive()`（:604-605）** → GenerateShopItems → UX 重掷动画。
- 免费重掷计数 `_freeRerollsUsedThisVisit` 在进店结算清零（ShopManager.cs:683）——递增计数器同点清零即可。
- UI 零改动可行：`ShopSectionPanels.RefreshRerollState`（ShopSectionPanels.cs:514-546）活读 `shop.RerollPrice` 与 `shop.FreeRerollsLeft`；label = 免费剩→「重掷 $0」，否则「重掷 $N」；置灰 = rolling 或 `purse.value < shop.RerollPrice`。递增后标签自动显示下一次价、钱不够自动置灰。
- `HudTextBinding.BindingKey.RerollPrice`（HudTextBinding.cs:27）是预留枚举（源码注释标明 append-only / reserved），ShopHudBinder 未解析该 key——顶栏没有重掷价 chip，无需接线。
- 递增先例（完全同模式可复刻）：卡位/升级位 meter 价 `UtilityShopBonus.GetDeckSlotPrice`（UtilityShopBonus.cs:253-256，`base + Max(0,step)×Max(0,count)`）与 `GetUpgradeSlotPrice`（:270-273，纯别名）；驱动字段是 ShopManager 序列化 int（ShopManager.cs:92/94、108/110，base 4 / step 2），非 SO。
- 经济背景值：PayCheckRef=12、PurseRef=14、卡价 Common 4 / Uncommon 6 / Rare 12（卖价减半）；工资增长 `incomeGrowthPerStep=2`、`sessionsPerIncomeStep=1`（ShopManager.cs:77/80）。
- `RunRecorder.OnReroll()`（RunRecorder.cs:122）无参 journal，不需要改。
- 现存 EditMode 测试无任何 `RerollPrice` / `Reroll()` 引用——新建测试文件，无存量改口。
- `ShopStatsManager.RecordReroll()` 只记次数不记价（遥测口径维持，见 §8）。

## 3. 用户拍板记录（2026-12-06，会话确认）

1. 计价周期：**每店重置**（Balatro 式同店递增）。
2. 步进：**step = +1**（起步值，Inspector 可调）。
3. 免费重掷**不推价**：只有付费重掷推进计数。
4. base 保持 2 不动（`RerollPriceRef` SO 不改值）。

## 4. 设计定案

- 公式：`第 k 次付费重掷价 = RerollPriceRef.value + rerollPriceStep × k`（k = 本店已付费重掷次数，从 0 起）。默认序列 2→3→4→5→6…。
- 免费重掷：优先消耗、不推进 k、显示「重掷 $0」不变。
- 重置：进店结算处与 `_freeRerollsUsedThisVisit = 0` 同点清零（ShopManager.cs:683）。
- 不封顶：工资有限，价格曲线本身即封顶；step=1 压不住再调 2（纯 Inspector 改值）。
- unwired 兜底：`RerollPriceRef == null` 时 `RerollPrice` 恒 0（维持现语义，不叠加 step×k）。

## 5. 实施步骤（待「修改代码」）

1. `UtilityShopBonus`：新增 `public static int GetRerollPrice(int basePrice, int priceStep, int paidThisVisit)` —— 与 `GetDeckSlotPrice` 同款（含 `Mathf.Max(0, …)` 防御），英文注释。
2. `ShopManager`：
	- `RerollPriceRef` 声明（:63）附近加 `[Tooltip("Each paid reroll in one shop visit adds this much to the next reroll price. Resets on shop entry.")] public int rerollPriceStep = 1;`
	- `RerollPrice` 属性改为 `RerollPriceRef != null ? UtilityShopBonus.GetRerollPrice(RerollPriceRef.value, rerollPriceStep, _paidRerollsThisVisit) : 0`。
	- 加 `private int _paidRerollsThisVisit;` + 公开只读 `public int PaidRerollsThisVisit => _paidRerollsThisVisit;`（测试与后续遥测读口）。
	- `Reroll()`：:589 可付判定与 :602 扣款改用 `RerollPrice`；付费分支内 `_paidRerollsThisVisit++`（判定通过后与扣款同点）；:586 DIAG 日志补打 `PaidRerollsThisVisit`。
	- 进店清零点（:683）旁加 `_paidRerollsThisVisit = 0;`。
3. 文档：`docs/ShopSystems.md` 补一句递增规则（英文）。AGENTS.md 不动（32KB 压力，机制细节在本 plan）。
4. UI / prefab / SO 资产：零改动。

## 6. 测试计划（EditMode）

新文件 `Assets/Scripts/Editor/Tests/RerollPriceEscalationTests.cs`：

- 纯函数：`GetRerollPrice(2,1,0)=2`、`(2,1,1)=3`、`(2,1,4)=6`、负 step / 负 k 防御（对齐 GetDeckSlotPrice 语义）。
- 属性组合：反射置 `_paidRerollsThisVisit` 后断言 `RerollPrice` 序列；`RerollPriceRef` 置 null → 恒 0。rig 参考 ShopStatsManagerTests（裸 GameObject + AddComponent + DestroyImmediate 清理；IntSO 用 `ScriptableObject.CreateInstance` 造临时实例）。
- 免费不推价 / 进店清零 / Reroll() 全链扣款计数：依赖 GenerateShopItems 全链与场景接线，EditMode rig 过重，留给 Play 验收（§7）+ 现有回归兜底。
- 判例照旧：改 `.cs` 后 `refresh_unity(compile:request)` + 核对 dll mtime 再 run_tests；跑前 `EditorSceneManager.SaveOpenScenes()`（预批准）；init_timeout 提到 ~180000。

## 7. 验收口径（Play）

- 按钮价逐次 2→3→4 上走；进店回落 2。
- 有免费重掷时显示「重掷 $0」，免费用完后首个付费仍 2。
- 钱不够时按钮置灰且标签显示下一次价（静默 early return 现状不变，可读性由标签承担）。
- 免费重掷 utility 卡行为不变。

## 8. 范围外 / 后续钩子

- `RecordReroll` 不加价参数（遥测后续想要再加，不扩本案范围）。
- 全程累积轴 / 「进店清零重掷价」utility 卡钩子：本案不做，留作 B 轴备选。
- 半价折扣、卡价、工资曲线均不动。

## 9. 并行会话重叠

- 活跃 claim `20261206-144506-step1-shop-right-column-layout` 写 `UtilityShopBonus.cs`（IsRollFeedbackCapable）+ `ShopSectionPanels.cs` + run_tests。本案实施写 `UtilityShopBonus.cs`（纯新增 static，无行冲突但同文件）+ `ShopManager.cs` + 新测试文件；**ShopSectionPanels 本案零改动**。实施须等该 claim 收口或与其会话协调；EditMode 基线计数会随两案新测试共同上移，零漂移口径按收口先后各自对齐。
