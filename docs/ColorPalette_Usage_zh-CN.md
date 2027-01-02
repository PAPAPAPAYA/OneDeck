# ColorSO 使用位置与合并候选（中文）

> 快照：2026-12-15（本轮 ColorSO 整理之后；A 类死字段与 Black/BlackAlpha、B 类日志专用四色均已于同日晚些时候清理）。2026-12-17 增量：空卡位改用新增的 `Navy Faint` / `emptySlotWell`（现共 29 色：17 通用 + 12 图表线）；下方 12-15 的历史数字保留为当日记录。2027-01-01 增量：空卡位改回 `slotRecess`（`DarkSlate`）并叠加 `cardShadow` 派生底影（图鉴同款内凹槽），`Navy Faint` 退役但资产与枚举保留；下方历史记录不回改。2027-01-02 增量：`tooltipBg`/`chipBg`/`shopPanelBg`/`hpPlateShadow` 改指不透明 `Navy`，新增 `buttonShadow` 承接 UI 按钮/页签/HUD 名牌硬阴影；`cardShadow`（`Midnight Alpha`）只留给实体卡阴影与空位底影 Lerp 基色；`settleDim` 保持 `Navy Alpha`；商店空位底影与图鉴统一为 `GetShadowColor()`（alpha 0.62）。2027-01-02 第二轮增量：`buttonShadow` 改指半透明 `Midnight Alpha`（`Navy Alpha` 与 `Navy` 同 RGB，叠在纯 Navy 面板上合成不出更深色，阴影不可见；Midnight Alpha 叠 Navy 合成 ~#121F28），商店/图鉴/结算/暂停的 pill 按钮阴影恢复可见；`PauseMenu.AddPanelSurface` 不再给面板自身创建 Shadow 子物体（`MainPanel`/`ConfirmPanel`/`AbandonPanel` 只留不透明 `Body`）。2027-01-02 第三轮增量：新增 `hudShadow`（不透明 `Navy`，slot `HudShadow = 21`）专供顶栏 chrome 硬阴影——`离开商店`（`ExitButton.prefab`）与 HP 名牌（`Tpl_HpNamePlate.prefab`）坐在商店浅色背景上，半透明阴影在浅底上发灰，改用不透明纯 Navy；`buttonShadow`（`Midnight Alpha`，slot 20）继续供 Navy 面板上的按钮阴影（重掷/价格/暂停 pill/图鉴按钮）。2027-01-02 第四轮增量：右上 `❚❚` 暂停按钮（`OptionsButton.prefab`）与 `离开商店`/HP 名牌同坐在浅色纸面背景上，其阴影也改指 `hudShadow`（不透明 `Navy`，slot 21）；`Tpl_WorldButton` 本体仍为 slot 20，`重掷`/`$4` 价格按钮等 Navy 面板上的按钮阴影保持 `Midnight Alpha`。阴影选型规则（2027-01-02 拍板）：Navy 面板（如暂停菜单面板）本身不加外阴影；背景是 Navy（面板/深色压暗层）时按钮阴影用 `buttonShadow`（`Midnight Alpha`）；按钮 face 是 Navy 时阴影也用 alpha（约定）；浅色纸面背景上的浅色 face 顶栏控件（`离开商店`、HP 铭牌、右上 `❚❚` 暂停按钮）阴影用 `hudShadow`（不透明 `Navy`，`Slot.HudShadow = 21`）。英文规则与资产总表：`docs/ColorPalette.md`。
> 本文回答两件事：**每个颜色到底用在哪**、**哪些近似色值得考虑合并**。
> 口径：「用在哪里」只统计 `Assets/Scripts` 的运行时消费者；Editor 测试的断言不算使用，只有调色板声明没有消费的单独标「无运行时消费者」。
> 近似度 = CIE Lab 76 ΔE（只算 RGB，不算 alpha；经验上 <5 很难分辨，5–15 要并排细看，>15 明显不同）。透明度不同的颜色另说。

## 先筛：玩家感知不到的颜色（2026-12-15 复核）

判定依据（`Assets/Scenes/GameScene.unity`，2026-12-15 B 类清理前）：`CombatInfoDisplayer` 的 7 个 TMP 对象（Player's Status / Enemy's Status / RevealedCardDisplay / CombatTipsDisplay / EffectResultDispaly / Player's Deck / Enemy's Deck）在场景里**全部 `m_IsActive: 0`**，代码里也没有任何 `SetActive(true)`；`CombatLog.GetRenderedText()` 的唯一读取点是 `CombatInfoDisplayer.effectResultDisplay`（`CombatInfoDisplayer.cs:64`）。另外，卡面 status/life print 自 v1.1 起每帧都被 `SetActive(false)`（`CardPhysObjScript.cs` 注释：not displayed for now, still computed for logging）。→ **当时已确认战斗日志富文本和旧调试文字玩家都看不到；B 类清理随后把整条链路删除（见下）。**

> B 类清理已删除整条日志链路与 4 个纯日志色；若以后重建日志显示，需重新评估配色。

### A. 无消费者（已于 2026-12-15 清理）

| palette 字段 | 曾指向资产 | 处理 |
|---|---|---|
| `hpBarShadow` | BlackAlpha | 已删字段 + 资产（旧 HP bar 阴影遗留，只有测试断言）。 |
| `cardArtBg` | Black | 已删字段 + 资产（无任何消费者）。 |
| `hpPlateInkPlayer` | Navy | 已删字段（只有测试断言；Navy 另有使用者，资产保留）。 |
| `iconNameLabel` | Navy | 已删字段，并退休 `PaletteTint.Slot.IconNameLabel`（slot 8 空缺，不复用；唯一的旧使用者 `Tpl_Avatar.prefab` 本来就是无引用孤儿）。 |

**清理账（2026-12-15 已执行）**：删 4 个 palette 字段后，**只有 `Black`、`BlackAlpha` 变成孤儿资产**（这两个字段是它们的唯一引用），已一并删除。剩余 32 个 ColorSO = 20 个通用 + 12 条图表线。`PaletteTint.Slot` 每个剩余槽位都显式保留原数值（8 空缺不复用）；`GameColorPalette.asset` 已去掉 4 条映射；`GameColorPaletteWiringTests` 已同步移除 4 个字段的断言。

### B. 只有日志 / 停用调试文本消费者（2026-12-15 已清理）

B 类清理（2026-12-15）已删除：`CombatLog.cs`、42 处 `AppendLog` 调用、`CostResultPresenter`（连带 `CostCheckResult.failMessages`）、`CombatInfoDisplayer` 的 7 个旧 TMP 字段与文字写入、`CardPhysObjScript` 的失效 status/life print 数据路径，以及 `AddTextEffect`（4 个废弃 prefab 引用一并移除）。

随后删掉 4 个只有日志消费者的字段与资产：`friendly` SkyBlue、`enemy` Orange、`heal` LightGreen、`highlight` Yellow。ColorSO 32 → 28（16 通用 + 12 图表线）。

`damage` Red 仍然保留：用户名弹窗的提示文字（`UsernameRegistrationPanel.cs:122`）还在用；`CombatPerCardStatsTracker.ColorHex` 也仍读它（该属性目前无调用者）。`shield` Grey 也保留：唯一可见消费者是用户名弹窗按钮底色（`UsernameRegistrationPanel.cs:227`）。两者都不再用于日志。

### B 的补充：除 `CombatLog` 外的「战斗流水」渠道（2026-12-15 扫过）

| 渠道 | 内容 / 去向 | 玩家看得到吗 | 用 ColorSO 吗 |
|---|---|---|---|
| ~~`CombatLog` 富文本~~ **已删除 2026-12-15** | 原为 `CombatLog.Append` → 内存列表；`GetRenderedText()` 只给 inactive `effectResultDisplay`；每场 Clear，不落盘。已删脚本 + 42 处 `AppendLog` + 调用方写入 | — | 原为 SkyBlue / Orange / Red / LightGreen / Grey / Yellow 等；现四色已删、Red/Grey 仅余用户名弹窗消费者 |
| ~~`CombatStatsLogger` CSV 流水~~ **已删除 2026-12-15** | 原为每次揭晓记录 revealIndex / round / 双方 HP / 双方牌库数 + 每卡揭晓次数 → `CombatLogs/CombatLog_YYYYMMDD_HHMMSS.csv`；原本 `exportToCSV: 0`、`printToConsole: 0`，本就不输出。已删：脚本 + GameScene 组件 + TestManager 的 `recordCombatCSV` / `combatStatsLogger` + `CombatManager.RevealNextCard` 调用 + `RngService` 旧注释 + 7 个旧 CSV | — | 否，纯数字 CSV |
| `RunRecorder` 战斗流水 | 每场 `RunCombatEntry`：won / rounds / HP / reveals / combatSeed / perCard + `series`（每次揭晓的 HP、护盾、牌库数、side、cardTypeID；`ServerConfig.includeCombatSeries: 1` 开着）。写 `persistentDataPath/current_run.jsonl` → `/api/runs` → 服务端 `run_combats.series` | 否（上传服务端，无游戏 UI） | 否 |
| `CombatPerCardStatsTracker` 战斗统计 | 逐卡统计 + 回合桶 + HP 轨迹 → Result 页图表（`ResultStatsPanel` / `CombatChartPackBuilder`） | 是（Result 页面） | 是，但只走 Result chart 槽位（`resultChartLines`、`resultChartInk` 等），不用日志四色 |
| `RngService` seed / digest | `CombatLogs/Seed_SessionN_*.txt`、`DeterminismDigest_*.txt` | 否（调试文件） | 否 |
| `TestManager.Log` | `Debug.Log` → Unity Console / 编辑器日志，按分类开关 | 否（编辑器） | 否 |
| `StatsSnapshotUploader` / `ShopStatsManager` / `CardWinRateTracker` | 商店/卡牌胜率累计统计 JSON/CSV + `/api/stats/snapshot` | 否 | 否 |

**结论**：`CombatLog` 富文本与 `CombatStatsLogger` CSV 都于 2026-12-15 删除；其余结构化的「战斗流水」中，最接近的是 `RunRecorder` 的 `series`（每次揭晓的 HP/护盾/牌库曲线 + 揭晓序列），它确实在采集并上传。**这些渠道全是纯数据，不消费任何 ColorSO、没有玩家界面**。真正产生玩家可见颜色文字的是 `CombatPerCardStatsTracker` → Result 页图表，它走 ResultChart 专用槽位。

**处理状态**：A 类的 4 个死字段已于 2026-12-15 清理（瘦掉 2 个资产，ColorSO 34 → 32）；B 类日志链路与 4 个纯日志色同日清理（32 → 28，16 通用 + 12 图表线）。其余合并候选未执行，等用户裁定。

## 战斗流水渠道筛查（2026-12-15，按「先删不必要的渠道」）

| 渠道 | 首次引入 | 现状 | 筛选建议 |
|---|---|---|---|
| ~~`CombatStatsLogger`（逐揭晓 CSV）~~ | 2026-03-17 | **已删除 2026-12-15（用户确认）**。原貌：GameScene 上挂载、`CombatManager.RevealNextCard` 每次揭晓调用 `OnCardRevealed`；`TestManager.recordCombatCSV: 0` → `exportToCSV: 0`，`printToConsole: 0`；`PrintCombatResults` 只剩空循环；内容只有 revealIndex / round / HP / 双方牌库数 / 每卡揭晓次数（没有 shield、side、cardTypeID、seed、perCard）。已删：`CombatStatsLogger.cs` + meta、GameScene 组件、`TestManager` 的 `recordCombatCSV`/`combatStatsLogger` 字段与开关、`CombatManager` 的 `OnCardRevealed` 调用、`BuildConfigValidator` 检查、`RngService` 旧注释、7 个旧 CSV | ~~建议整条删除~~ **已删** |
| ~~`CombatLog` 富文本（`AppendLog`）~~ **已删除 2026-12-15** | 2026-05-02 | 原 42 处 `AppendLog(` 调用、12 个效果文件；唯一出口 `effectResultDisplay` 在场景里 inactive；只存内存，每场 Clear，不落盘；2026-09-19 用户已裁定「战斗内日志不显示给玩家了，已经淘汰」 | **已删**：`CombatLog.cs` + 42 处 `AppendLog` + `CombatManager`/`CostResultPresenter` 写入；4 个纯日志色一并删除 |
| ~~`CombatInfoDisplayer` 的 7 个旧文字 TMP（Status/EnemyStatus/RevealedCard/CombatTips/EffectResult/Deck…）~~ **已删除 2026-12-15** | 2026-01-02（最老） | 原 7 个对象全部 `m_IsActive: 0`；HP 数字冻结/提交逻辑保留 | **已删 7 个旧 TMP 字段、文字写入与 `ProcessStatusEffectInfo`；同批清掉 `CombatManager` 的 `_infoDisplayer` 文字调用与 `CardPhysObjScript` 失效 status/life print 路径** |
| `RunRecorder` 的战斗流水 `series` | 2026-09-04 | 活跃：`CombatManager.RevealNextCard` → `RunRecorder.OnCombatCardRevealed` → `current_run.jsonl` → `/api/runs` → 服务端 `run_combats.series`（`includeCombatSeries: 1`）。字段见上一节 | **保留**（现行服务端分析用） |
| `RngService` 的 Seed / DeterminismDigest | 2026-09-16 | 活跃：`CombatLogs/Seed_*.txt`、`DeterminismDigest_*.txt`，用于复现/确定性 | 保留（调试必需） |
| `CombatPerCardStatsTracker` | 2026-07-24 | 活跃；Result 页图表数据 + 回合桶/HP 轨迹 | 保留（玩家可见） |
| `TestManager.Log` → Console | 最早 | 活跃；按分类开关写 Unity Console | 保留 |
| `StatsSnapshotUploader` / `ShopStatsManager` / `CardWinRateTracker` | 活跃 | 统计上传 / 本地 JSON、CSV | 保留（与战斗日志无关） |

**结论**：
1. ~~`CombatStatsLogger`~~ **已删（2026-12-15 用户确认）**：早期遗留、输出开关全关、`PrintCombatResults` 已经是空实现，数据完全被 `RunRecorder.series` 覆盖。
2. ~~`CombatLog` 富文本 + `CombatInfoDisplayer` 的 inactive 文字显示~~ **已删（2026-12-15）**：删了 `CombatLog.cs`、42 处 `AppendLog`、`CostResultPresenter`、7 个旧 TMP 字段与文字写入、`AddTextEffect`，并清掉 B 类 4 个纯日志色（SkyBlue、Orange、LightGreen、Yellow）。
3. 其余（`RunRecorder.series`、RNG seed/digest、`TestManager.Log`、`CombatPerCardStatsTracker`）都是现役，保留。

## 合并候选速览

### 你点名的几组

| 候选 | 数值 / 距离 | 现在分别用在哪 | 判断 |
|---|---|---|---|
| **Cream ↔ GreyWhite** | #D9D5CA ↔ #D1CDC8；ΔE 4.1 | Cream 只有 `opponentTextColor`（敌方卡面文字，`CardPhysObjScript.cs:1672`）；GreyWhite 是 8 个槽（玩家卡面/按钮面/提示/HP 名牌/图表卡面…） | **低风险候选**：只改 `opponentTextColor` 一个槽。敌方卡面文字反差 4.99→4.63（仍 >4.5 AA），手机上也基本看不出。 |
| **Navy ↔ Navy Alpha** | 同 RGB #1A3037；α 1.0 ↔ 0.698 | Navy：文字墨色、玩家 HP 数字、Result 页底、图表墨、商店/tooltip/chip 底、HP 名牌影、顶栏 chrome 阴影（`hudShadow`，2027-01-02 第三轮起）等 13 槽；Navy Alpha：仅 `settleDim`（结算揭晓全屏遮罩） | **不是近似色，是同一 RGB 的透明度两档，不建议合**。合到实心 → 面板盖死背景；合到半透明 → 文字和深色底发灰。硬阴影自 2027-01-02 第二轮起：UI 按钮/页签走 `buttonShadow` → `Midnight Alpha`（半透明，叠纯 Navy 面板合成 ~#121F28），实体卡阴影走 `cardShadow` → `Midnight Alpha`。 |
| **Black ↔ BlackAlpha** | 同 RGB #0A0E19；α 1.0 ↔ 0.6 | 两者原本**都没有运行时消费者**：`cardArtBg`（Black）、`hpBarShadow`（BlackAlpha）只在 `GameColorPaletteWiringTests` 里被断言 | **已处理（2026-12-15）**：这是死槽问题，已删掉这两个 palette 字段 + `Black`/`BlackAlpha` 两个资产。 |
| **Black ↔ Navy** | #0A0E19 ↔ #1A3037；ΔE 16.3 | Black 及其唯一槽已删；Navy 见上 | 仅留档：Black 已随死槽于 2026-12-15 删除，无需再为它改 Navy。 |
| **Navy ↔ DarkSlate** | #1A3037 ↔ #24353C；ΔE 3.1 | Navy 见上；DarkSlate = `slotRecess`：用户名弹窗输入框底 + 空卡位井体（2027-01-01 起图鉴同款内凹槽用回它；2026-12-17~12-31 期间空卡位曾用 `Navy Faint` @0.42） | **空卡位 2027-01-01 起与输入框共用 DarkSlate**：若合并会同时影响这两处。 |
| **AmberOrange ↔ Gold** | #FF991A ↔ #E49C00；ΔE 13.5 | 同上 | 不建议，Power 染色与起始卡是两种语义。 |

> Orange 及其 `enemy` 字段已于 2026-12-15 B 类清理中删除，原先的 Orange 对照行（↔ Red / AmberOrange / Gold）作废。

### 其他 ΔE<15 的相邻对（全量扫描，不重列上表）

| 候选对 | ΔE | 分别用在哪 | 判断 |
|---|---|---|---|
| CoolGrey ↔ Grey | 5.3 | CoolGrey = HP 归零数字/分隔线（`HPNumericDisplay`）；Grey = `shield` → 用户名弹窗按钮底色（`UsernameRegistrationPanel.cs:227`） | **低风险候选**；连同 SageGrey 可考虑三灰合一，但 Grey 实际只染一处按钮底。 |
| Grey ↔ SageGrey | 8.9 | Grey = 用户名弹窗按钮底色；SageGrey = Result 平局「平局」字形 | 低风险候选。 |
| CoolGrey ↔ SageGrey | 9.1 | 同上 | 低风险候选。 |
| GreyWhite ↔ GreyWhite 2 | 6.4 | GreyWhite 8 槽（卡面/文字/按钮…）；GreyWhite 2 = 全页世界背景、敌方 HP 数字、禁用面、敌方名牌 | **不建议（用户 2026-12-15：这类灰白近似对不合并）**：GreyWhite 2 是整页背景 + 敌方 HP 数字/名牌 + 禁用面，提亮它等于提亮全局。 |
| GreyWhite 2 ↔ Cream | 9.2 | Cream 仅敌方卡面文字；GreyWhite 2 见上 | **不建议**：会把敌方文字反差从 4.99 拉到 3.86（低于 4.5 AA）。 |
| SlateGrey ↔ Grey | 12.4 | SlateGrey = 卡面弱文字 / Result 图表脚注与刻度（浅底上的次要文字）；Grey = 用户名弹窗按钮底色 | **不建议**：SlateGrey 是给浅底用的深灰文字，提亮成 Grey 会掉对比度。 |

> 其他较远的红系对照：Red 1 ↔ Red 2 是 17.3（比着看能看出，各自是敌方卡面 / 敌方背景与低血脉冲，**中等候选，不建议默认合**）；Red 1 ↔ BrickRed 16.9、Red 2 ↔ BrickRed 18.3（BrickRed 是图表第 1 条线，不建议混入语义色）；图表 12 线彼此最小 19.3（Amethyst ↔ Indigo），它们本来就要求可区分，**不建议合并**，见文末。

## 顺手发现：没有运行时消费者的 palette 字段（已于 2026-12-15 删除）

以下 4 个字段原本只被测试断言或死预制体引用，不影响任何合并判断，都已在 A 类清理中删除：
`hpBarShadow` (BlackAlpha)、`cardArtBg` (Black)、`hpPlateInkPlayer` (Navy)、`iconNameLabel` (Navy)。
前两个字段的资产 `Black` / `BlackAlpha` 也随之删除；`Navy` 仍是核心深色、资产保留。
`PaletteTint.Slot.IconNameLabel`（数值 8）同步退休并保留为空号。

## 按界面 / 系统反查

- ~~**战斗日志富文本**~~（`AddTempCard` / `CurseEffect` / `EffectScript` / `HPAlterEffect` / `ShieldAlterEffect` / `TransferStatusEffectEffect` / `CombatInfoDisplayer` / `CombatManager`；**2026-12-15 B 类清理已删**）：原 `friendly` SkyBlue 我方、`enemy` Orange 敌方、`heal` LightGreen 治疗数字、`highlight` Yellow 数值强调；`damage` Red 与 `shield` Grey 现在只剩用户名弹窗的可见消费者（`UsernameRegistrationPanel`）。
- **物理卡牌**（`CardPhysObjScript`）：我方卡面/卡背 GreyWhite；敌方卡面/卡背 Red 1；起始卡 Gold；我方/起始卡文字 Navy；敌方文字 Cream；被压制/禁用面 GreyWhite 2、文字 SlateGrey；Infected 染色 LimeGreen；Power 染色 AmberOrange。
- **血条 / HP HUD**（`HPNumericDisplay`、`HPNumericDisplayHorizontal`、`WorldTopoBackground`、`HPNumericDisplayHorizontal` shadow）：玩家数字 Navy、敌方数字 GreyWhite 2；玩家名牌面 GreyWhite、敌方名牌面 Red 1；玩家名字 GreyWhite、敌方名字 GreyWhite 2；玩家数字低血脉冲 Red 2、归零 CoolGrey（只有 `HPNumericDisplay` 读，`HPNumericDisplayHorizontal` 没有读）；全页世界背景「玩家区」GreyWhite 2、「敌方区」Red 2；HP 名牌影 `hudShadow`→不透明 `Navy`（2027-01-02 第三轮起改指；商店镜像名牌 `Tpl_HpNamePlate` 坐在浅色背景上，半透明阴影会发灰，第二轮曾短暂改指 `buttonShadow`）。
- **伤害飘字**（`DamageFloaterPresenter`）：玩家侧数字 Navy（`floaterPlayer`）、敌方侧数字 Navy（`floaterEnemy`，2026-12-27 起与 `floaterPlayer` 共享同一 `Navy.asset`）、阴影 Navy（`floaterShadow`）。
- **商店 chrome / 面板**（`ShopChrome` prefab 链、`ShopSectionPanels`、`ShopWorldWidgets`、`ShopSettleMode`）：面板/chip 底 Navy（不透明，2027-01-02 起）；标题、label、按钮字 GreyWhite；按钮面 ButtonFace→GreyWhite；硬阴影：顶栏 `离开商店` 按钮、HP 名牌影与右上 `❚❚` 暂停按钮（`OptionsButton`）影 `hudShadow`→不透明 `Navy`（2027-01-02 第三/四轮起，浅色背景上的顶栏 chrome），其余面板按钮阴影 `buttonShadow`→`Midnight Alpha`（半透明，2027-01-02 第二轮起改指；实体卡阴影同为 `cardShadow`→`Midnight Alpha` @0.50）；空卡位井体 `slotRecess`→`DarkSlate`（图鉴同款内凹槽：左/上 0.04 内凹边 + `cardShadow` 派生底影，2027-01-02 起与图鉴统一 alpha 0.62，无字、无描边；2026-12-17~12-31 曾用 `Navy Faint` 平面暗格）；禁用面 GreyWhite 2 / 禁用文字 SlateGrey；结算 XP 条填充 GreyWhite、轨道 Navy Alpha；结算揭晓期间的全屏世界层遮罩读 `settleDim`（Navy Alpha，位于 chrome 与摊开的卡牌之后）；结算卡包面/叠层 GreyWhite（OwnerCardColor）；升级 tile 字 Navy、面 GreyWhite、效果字 SlateGrey。
- **图鉴**（`CompendiumPage`、`CompendiumCardView`、`CompendiumWorldButton`）：世界相机底色与面板 ResultPanelBg→Navy；真实实体卡 prefab；按钮面选中 `startCardColor`→Gold、未选中 `buttonFace`→GreyWhite，按钮字 `ownerTextColor`→Navy；按钮硬阴影 `buttonShadow`→`Midnight Alpha`（半透明，2027-01-02 第二轮起）；锁定卡位底影 `cardShadow` Lerp→alpha 0.62。
- **Result 页**（`ResultStatsPanel`、`ResultHeroBand`、`ResultChartCard`、`ResultChartTabs`）：整页底 Navy @0.85（`resultPanelBg` 读到的 Navy，代码覆盖 alpha）、hero band 面 Navy @0.78；图表卡面 GreyWhite；图表墨 Navy；脚注/刻度 SlateGrey；未选中 tab 面 GreyWhite、字 Navy；选中 tab 面 Gold（`StartCardColor`）、字 Navy（`StartCardTextColor`）；胜利字形/玩家 HP 折线 GreyWhite；失败字形/敌方 HP 折线 Red 1；平局字形 SageGrey；12 条折线见文末。
- **用户名弹窗**（`UsernameRegistrationPanel`，反射改读 palette 字段）：弹窗底 `tooltipBg`→Navy（不透明，2027-01-02 起）；文字 `resultPanelText`→GreyWhite；错误提示 `damage`→Red；输入框底 `slotRecess`→DarkSlate；按钮底 `shield`→Grey。

## 非图表颜色使用位置（18 个）

| ColorSO | 色值 | 调色板槽位 | 实际用在哪里 |
|---|---|---|---|
| `GreyWhite` | #D1CDC8 | `ownerCardColor`, `tooltipText`, `resultPanelText`, `chipText`, `buttonFace`, `hpPlateFacePlayer`, `hpPlateNamePlayer`, `resultChartFace` | 我方卡面/卡背（`CardPhysObjScript`；结算卡包面与叠层 `ShopSettleMode`）；tooltip 文字、chip 字、商店面板标题/计数；Result 页胜利字形/玩家 HP 折线/图表卡面；按钮面（`Tpl_WorldButton` 的 ButtonFace、Result tab 未选中态、`ShopWorldWidgets`、结算升级 tile）；玩家 HP 名牌面与名字；结算 XP 条填充；Result 无数据空行。 |
| `GreyWhite 2` | #BFBCB5 | `hpBarPlayer`, `hpNormalEnemy`, `cardFaceDim`, `hpPlateInkEnemy`, `hpPlateNameEnemy` | 全页世界背景的玩家区（`WorldTopoBackground.cs:196` 的 `_BgColor`）；敌方 HP 数字（两个 `HPNumericDisplay*`）；禁用面（`CardPhysObjScript.cs:1661`、`PhysButton.cs:351`、PaletteTint `CardFaceDim`）；敌方 HP 名牌数字墨/名字（`HPNumericDisplayHorizontal` 的 `NameColorValue`、PaletteTint slot 17/18，`OpponentSelectPanel`/`SelectButton`）。 |
| `Cream` | #D9D5CA | `opponentTextColor` | 敌方卡面文字（`CardPhysObjScript.cs:1672`）。只有这一处。 |
| `Navy` | #1A3037 | `ownerTextColor`, `startCardTextColor`, `hpNormalPlayer`, `floaterPlayer`, `floaterEnemy`, `floaterShadow`, `resultPanelBg`, `resultChartInk`, `shopPanelBg`, `tooltipBg`, `chipBg`, `hpPlateShadow`, `hudShadow` | 我方卡文字、起始卡文字；玩家 HP 数字；双方伤害飘字数字与飘字阴影；商店标题/按钮 label/结算升级 tile 文字；Result 整页底与 hero band 面（2027-01-02 起全不透明）；Result 图表墨与 tab 选中/未选中 label；tooltip 底/注册弹窗底、商店面板/结算面板/XP 轨道底、chip 底、HP 名牌影（均 2027-01-02 起改指 Navy）；顶栏 chrome 硬阴影（`离开商店` 按钮/HP 名牌影/右上 `❚❚` 暂停按钮，`hudShadow`，2027-01-02 第三/四轮起）。 |
| `Navy Alpha` | #1A3037 @ 0.698 | `settleDim` | 仅结算揭晓期间的全屏世界层遮罩（`ShopSettleMode.ShowRevealDim`）。实际叠加色随底层背景变化。 |
| `Navy Faint` | #1A3037 @ 0.42 | `emptySlotWell` | 空卡位底板（`EmptyCardSpace.prefab` 的 `PhysicalCardFace` 及 `EmptyCardSpaceParent.prefab` 内嵌实例）；PaletteTint `EmptySlotWell`（枚举 19）。Navy 42% 叠在 Navy Alpha 面板上，形成无字、无描边、无阴影的平面圆角暗格（历史形态）。**2027-01-01 退役**：空卡位改回 `slotRecess`，此处已无运行时消费者；资产与枚举 19 保留。 |
| `Midnight Alpha` | #0A0E19 @ 0.50 | `cardShadow`, `buttonShadow` | 实体卡阴影（`PhysicalCardParent`/`StartCardParent` 的激活双层影，`PhysicalCard` 的嵌套小怪影经 `PaletteTint.tintMaterialColor` + MaterialPropertyBlock）、空卡位底影 Lerp 基色（`RecessedSlotWellStyle`，alpha 0.62），以及 UI 按钮/页签硬阴影（`buttonShadow`，2027-01-02 第二轮起也指向本资产：`Tpl_WorldButton`（及其 `RerollButton`/`PriceButton` 变体）的 `PaletteTint.Slot.ButtonShadow`，及 `ShopWorldWidgets`/`CompendiumWorldButton`/`PauseMenu` pill 按钮/`ResultChartTabs`/`ResultChartCard`/`ResultHeroBand` 等 `ButtonShadowColor` 读取者；半透明叠纯 Navy 合成 ~#121F28，`Navy`/`Navy Alpha` 因同 RGB 做不到）。2027-01-02 第三/四轮起 `Tpl_HpNamePlate`、`ExitButton` 与 `OptionsButton`（右上 `❚❚` 暂停按钮）的顶栏 chrome 阴影改指 `hudShadow`（不透明 `Navy`；它们坐在商店浅色背景上，半透明阴影会发灰），不再属于本资产的直接消费者。2026-12-18 从 Navy Alpha 拆出。 |
| `Red 1` | #A81D27 | `opponentCardColor`, `hpPlateFaceEnemy` | 敌方卡面/卡背（`CardPhysObjScript.cs:1474,1600`）；敌方 HP 名牌面（`HPNumericDisplayHorizontal.cs:979`、PaletteTint slot 16）；Result 失败字形/敌方 HP 折线/敌方线尾数字（`ResultHeroBand` 用 `OpponentCardColor`）。 |
| `Red 2` | #801424 | `hpBarEnemy`, `hpLow` | 全页世界背景的敌方区（`WorldTopoBackground.cs:193`）；HP 低血脉冲（`HPNumericDisplay.cs:933`）。 |
| `Red` | #FF0000 | `damage` | 用户名弹窗提示文字（`UsernameRegistrationPanel.cs:122`）；`CombatPerCardStatsTracker.cs:72-73` 的 `ColorHex` 也读它（属性暂无调用者）。 |
| `AmberOrange` | #FF991A | `powerTint` | 卡牌 Power 状态染色（`CardPhysObjScript.cs:1647`，强度 `powerTintIntensity`）；`CombatPerCardStatsTracker.cs:64-79` 的旧 `ColorHex` 也返回它，但该属性没有调用者。 |
| `Gold` | #E49C00 | `startCardColor` | 起始卡 face/back（`CardPhysObjScript.cs:1467,1592`）；Result 统计 tab 选中面（`ResultChartTabs.cs` `ResultPillButton.SetPressed` 读 `StartCardColor`）。 |
| `LimeGreen` | #66CC33 | `infectedTint` | 卡牌 Infected 状态染色（`CardPhysObjScript.cs:1643`）。 |
| `SlateGrey` | #5A6669 | `cardTextSoft`, `resultChartMuted` | 卡面被压制的次要文字（`CardPhysObjScript.cs:1673`）；重掷按钮禁用 label（`ShopSectionPanels.cs:547`）；结算升级 tile 效果文字（`ShopSettleMode.cs:730`）；PaletteTint `CardTextSoft`（重掷 label 运行时切换）；Result 图表脚注/轴刻度/弱化值（`ResultChartCard.cs:98`、`ResultHeroBand.cs:136,171`）。 |
| `DarkSlate` | #24353C | `slotRecess` | 用户名弹窗输入框底（`UsernameRegistrationPanel.cs:188`）；2027-01-01 起空卡位井体再次使用它（图鉴同款内凹槽，`RecessedSlotWellStyle`；2026-12-17 起曾一度退出）。 |
| `CoolGrey` | #8A8A90 | `hpZeroGray` | `HPNumericDisplay` 的 HP 归零状态数字/分隔线（`:719,873,876,939`）；`HPNumericDisplayHorizontal` 没有读它。 |
| `Grey` | #808080 | `shield` | 用户名弹窗按钮底（`UsernameRegistrationPanel.cs:227`）。 |
| `SageGrey` | #8B948C | `resultChartDrawNeutral` | Result 页平局「平局」字形（`ResultHeroBand.cs:40`）。 |

## 图表线专用（12 个，只被 `resultChartLines` 用）

`ResultChartCard.cs:332,352` 通过 `GameColorPalette.ResultChartLineColor(i)` 按贡献者顺序循环取色；索引固定如下（改顺序会改每条线的颜色归属）：

| index | ColorSO | 色值 |
|---|---|---|
| 0 | `BrickRed` | #B8434F |
| 1 | `SteelBlue` | #3F6FB5 |
| 2 | `SeaGreen` | #2F8A5F |
| 3 | `Amethyst` | #8A5AA0 |
| 4 | `Ochre` | #B5893A |
| 5 | `Teal` | #2F9C95 |
| 6 | `Orchid` | #C26599 |
| 7 | `Olive` | #5B6E2F |
| 8 | `Rust` | #C05A2E |
| 9 | `Indigo` | #4F4A9E |
| 10 | `Taupe` | #8B6E4E |
| 11 | `Cerulean` | #3A96B5 |

这 12 个彼此最小 ΔE 也有 19.3（Amethyst ↔ Indigo），是为了「12 条线可区分」而存在的一组；`BrickRed` 虽然接近 Red 1（16.9）/Red 2（18.3），但并进语义红会让图表少一色、也会让图表线和 UI 语义混在一起，**不建议**动它们。

## 本轮审计后已经合并（供对照，不需要再议）

- `resultChartFace` #ECECE8 → `GreyWhite`（Result 图表卡面）
- `resultChartInk` #1C1E1C → `Navy`
- `resultChartMuted` #5A5E58 → `SlateGrey`
- `hpLow` #851523 → `Red 2`
- `cardFaceDim`（原 CardFaceDim #BFBCB5）→ `GreyWhite 2`
