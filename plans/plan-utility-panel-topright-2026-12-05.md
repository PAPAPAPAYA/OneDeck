# 商店utility升级panel右上重排 + 发效反馈动效 — 总案(已审)

> Status: implemented
> Evidence: 233a84a2, d2101326 (step 1 Play verified; step 2 EditMode 899 passed / 0 failed / 1 skipped)
> Note: Step 2 Play acceptance (section 8) pending.

原状态:两步均已于 2026-12-06 提交并推送(233a84a2)。第 1 步 Play 已验(左移 -3 已烘焙:prefab 根 x=-2.9 + shopItemPos/playerDeckPos/双起飞 Transform x=-3);第 2 步 EditMode 900=899/0/1 零漂移,Play 待验(验收项见 §8)。第 2 步落地记:reserved 未中分支曾漏记录(测试抓到,已修——miss outcome 在统一记录点落),ReservedSlotFires 退役,回归行 172 = pulse 视觉修复 + 发效反馈,169 = 右列布局。计划文本与落地代码的偏差、已知缺口见 §10;其中 2/3/5 三条审计缺口已于 2026-12-06 修复(用户拍板跳过 EditMode,仅编译通过,Play 待验)。

## 1. 背景与目标

玩家无法感知商店 utility 被动升级卡的概率发效(命中/未中均无反馈)。两个子目标:

(a) 布局改造:升级卡 panel 从"卡组带下方尾随行"迁到页面右上独立 panel(用户 2026-12-05 蓝图:chips/商店panel/卡组panel 整体左移让位,右列放升级 panel,OptionsButton 视口钉死不动),使发效动画在进店/重掷两个播放时刻天然可见;

(b) 发效反馈:命中→战斗同款 emphasize 放大;概率未中→战斗同款 custom shake;错峰播放。

## 2. 现状事实(已逐条代码核实,file:line 为准)

- 战斗发效 emphasize:`RecorderAnimationPlayer.PlayEmphasizeAnimation`(RecorderAnimationPlayer.cs:462-520),scale ×1.2 OutQuad 0.25s 上 + 0.25s 下,无过冲;战斗专用簿记(BeginSpecialAnimation/AnimationStateTracker/big-shadow lift)不移植。
- 战斗发效失败 shake:`CardPhysObjScript.PlayCustomShake`(CardPhysObjScript.cs:1806-1820),Z 轴 ±15°、0.1s 半程 DOTween 序列;时长走 `GetCombatScaledDuration`(:1054-1058)按 phase 门控,商店阶段自动原速——可直接复用。
- 概率检定点共四处,全部在纯函数管道/ShopManager 内,UX 不可见:
	1. creature wave 实体化+spell wave 窥探:`ShopBoardPipeline.ApplyWaveFilters`(ShopBoardPipeline.cs:229-244);creature 先判命中即赢,spell 仅在 creature miss 后才掷(未参与≠失败,不得 shake);混合池模式作用于合并池(:70-74),拆分模式仅战斗板(:85-89)。
	2. 魇市游摊 extraBoardSlots:ShopBoardPipeline.cs:95-100。
	3. 保底槽 ReservedSlotFires:ShopBoardPipeline.cs:283-287,逐卡 spec(OddsUtility 两形态/ReservedTag/RaritySlotU/R,UtilityShopBonus.cs:91-153);候选卡可能为 null(RollReservedCandidate)。
	4. 半价折扣 RollBoardDiscountOffPercent:UtilityShopBonus.cs:209-222,`ShopManager.ApplyBoardDiscount`(ShopManager.cs:699)在进店(:471)与重掷(:609)各掷一次(用户拍板纳入)。
- DefaultReservedChancePercent = 25(UtilityShopBonus.cs:59)——未配置的 reserved 槽是真实 25% 检定可 miss。
- 现有买入 pulse 是死的(双重原因):① SetTargetScale 第二次调用同步 Kill 第一段 tween(StartScaleTween,CardPhysObjScript.cs:1005-1008),up 半程活不过一帧;② PulsePlayerCard 在 OnCardPurchased 之前调(BuyFunc,ShopManager.cs:420 vs :424),首买时升级行尚无实体,匹配不到目标;且 utility 卡 own-once 出池(ShopBoardPipeline.cs:193)无重复购买路径。→ Section C 必须重写而非调参。
- 布局现状:utility 轨基槽 = ceil(deckSize/objPerRow)×objPerRow(GetUtilityZoneBaseSlot,ShopUXManager.cs:377-385),排在卡组带下方,静止相机下大概率在视口外;StackSlotAssigner 双轨按 occupiesDeckSlot 分流(ShopUXManager.cs:430-478);ComputeDynamicMinY 取 deck+空槽+utility 三者最低点(:816 起);面板背景/头部/计数收口 = ShopSectionPanels.RefreshLayout();视口钉死按钮 = HudViewportPin.cs(OptionsButton 右上、滚轮下卷按钮右下,均不动);chrome 根摆放 = authored prefab transform(ShopChrome)。节奏:进店发牌顺序 scene UnityEvent 链 EnterShop→InstantiatePlayerDeckPhysCards→InstantiateShopPhysCards,故 ShopManager.GenerateShopItems(ShopManager.cs:546,进店/重掷共用)先于 UX 发牌完成;重掷协程 SpawnNewShopCardsAfterDelay(ShopUXManager.cs:1292-1354)翻背→发牌→逐张翻正→Unblock。

## 3. 用户拍板记录(2026-12-05,均已在会话确认)

1. 可见性:采蓝图方案——红框列(chrome+商店+卡组)整体左移,右列新放升级 panel;OptionsButton 不动。
2. 播放时机:重掷=新板翻正落地后(Unblock 之前);进店也播(等 !PhaseTransitionDriver.IsTransitioning,0.6s 仅作 bypass 兜底,字段可调)。
3. 半价折扣纳入(第四检定点)。
4. 溢出先不管保持干净;补丁=会触发动效的 utility 卡稳定排序排前排,永不动画的沉后排。
5. 同时触发的动画错峰,默认 0.1s,可调字段。
6. 全局开关 utilityRollFeedbackEnabled(免回滚)。
7. (12-06 定案)IsRollFeedbackCapable 落 UtilityShopBonus(选项 A)。
8. (12-06 定案)PulsePlayerCard 保签名、内脏重写(选项 B):调用挪到 OnCardPurchased 入列之后,解析器+emphasize 助手与发效反馈共用;PulseMatchingCard 旧内脏删除。

## 4. 第 1 步:右列布局改造

- 红框列左移:chrome prefab 根 transform X + ShopSectionPanels 面板对齐常数;左移量做成 ShopUXManager 可调字段,Play 量定。→ 落地为烘焙常数(见 §10-1)。
- 右列 panel:RefreshLayout 加右列矩形(常量/可调字段);panel 顶部从 Options 角区下方起。→ 未建矩形:FitPanel 从卡中心内容自适应,见 §10-1。
- 发位:StackSlotAssigner 的 utility 轨位置函数换成右列独立 2 列环绕函数;GetUtilityZoneBaseSlot 退役;主循环(loop order 占格→utility)不动。
- capable 优先稳定排序:RelayoutPlayerDeckCards 的 utility 循环按「IsRollFeedbackCapable 优先、其余按原顺序」的排序视图发位,不改 _spawnedUtilityCards 列表本身(顺序被堆叠插入/计数使用);已有卡仅在 capable 组增减时平移一格,走现有 RetargetDeckCard tween。
- IsRollFeedbackCapable(CardScript) 单一静态谓词,落 UtilityShopBonus(12-06 定案 A):按卡判不按 kind 判——同 kind 存在概率不同的卡(UTILITY_SLOT_U_1=25% 可动,UTILITY_SLOT_U_2=100% 必中不动)。判据 = IsUtilityPassive(Compute :91-92 本就跳非 passive)且 kind 参与检定 且 有效概率 ∈ (0,100);per-kind 参数映射以 Compute 实际消费为准:wave 取 utilityValue;ShopOptionChance 取 utilityValue2 经 ChanceOrPercent 且要求 utilityValue > 0(0 张不掷,ShopBoardPipeline.cs:96);OddsUtility 的 deep 形态以 utilityValue2 > 0 判定(UtilityShopBonus.cs:126)、**chance 形态概率参数是 utilityValue 非 utilityValue2**(:142);ReservedTag/RaritySlotU/R/RerollDiscount 取 utilityValue2 经 ChanceOrPercent。已知近似:wave/游摊是按卡求和钳 100 的单掷,同 kind 双卡 60+60 时检定必中不记录而两卡仍排 capable——接受,写入谓词注释。三处共用:panel 排序/流水线记录/播放映射。
- ComputeDynamicMinY:utility 列表项保留兜底(panel 若向下溢出时仍正确),正常情况右列 y 高于卡组带不撑界。
- 容量旋钮:蓝框比例(~5.8 宽 × ~9.4 高世界单位)现卡尺寸约 2 列 × 3 行 ≈ 6 张;升级位天花板 12。panel 内卡缩放做成可调字段,Play 量定;溢出本次不处理。→ 缩放只在 spawn 时生效,本店买入卡不重算(§10-3)。
- 转场拾取:utility 卡是 physicalDeckCard,PhaseTransitionDriver 飞卡列表按物体收集,Play 时确认起飞/落点即可。
- 测试:右列发位函数 EditMode(2 列环绕/排序稳定/capable 优先);现有全套零漂移预期。

## 5. 第 2 步:发效反馈

### A 管道输出
- BoardResult 加 rollOutcomes(List<{utilityKind, sourceCardTypeID, attempted, fired}>)。记录规则:只记真实掷出的概率检定(有效概率 ∈ (0,100));board0 跳掷的必中形态不记;钳到 100 的不记;0% 不记;掷点照跑,只是不记录——不得跳过任何 rng.NextDouble 调用(digest 不变)。
- reserved 与半价折扣逐卡 spec 挂 sourceCardTypeID(Compute 处 cardTypeID 在作用域,UtilityShopBonus 加字段):折扣 RollBoardDiscountOffPercent 是 foreach 逐 spec 掷(UtilityShopBonus.cs:213-220),**非按 kind 求和**(12-06 快审更正);wave/游摊为按 kind 求和单掷,per-kind 正确。
- reserved 的 fired = 掷中 且 候选卡非 null(在调用点记,ReservedSlotFires 是谓词无 result 访问)。
- 半价折扣 outcomes 在 ApplyBoardDiscount 处 append 到同一列表。
- ShopManager.GenerateShopItems 存 LastRollOutcomes 字段(进店 :471 与重掷 :608 两调用方共用);ApplyBoardDiscount 补 append。

### B 播放
- ShopUXManager.PlayUtilityRollFeedback——outcome→playerDeckRef 按 utilityKind(+reserved/折扣按 sourceCardTypeID)找 owned 卡→panel 实体按 cardImRepresenting 匹配;命中→emphasize(战斗同款 1.2× OutQuad 0.25+0.25,裸 DOTween Sequence 打 transform,不碰 TargetScale);attempted&&!fired→phys.PlayCustomShake() 原样复用;未 attempt 不动;无 owned/无实体 no-op;IsEnlarged 的卡跳过。解析器契约 = **倒序扫取最后匹配**(bought/新入列实体恒为尾追加;同板重复购买同一 utility 时正序扫会命中旧卡,12-06 快审 P3)——pulse 与发效播放共用同一契约。

### C 错峰与买入 pulse 重写
- 错峰:utilityFeedbackStagger = 0.1f 可调;播放队列按 panel 槽位空间顺序(左→右上→下),协程逐张 stagger;两个播放点共用。
- 买入 pulse 重写(12-06 定案 B):PulsePlayerCard(CardScript) 签名保留、唯一调用点 ShopManager.cs:420 挪到 OnCardPurchased 入列之后,对刚买入实例(倒序解析器命中尾追加实体)用同一 emphasize 裸 DOTween Sequence;PulseMatchingCard 旧内脏删除。按 AGENTS.md 视觉修复规约,落地时带 VISUAL-FIX 块(两死因:CardPhysObjScript.cs:1005-1008 同步 Kill + 调用早于入列)与 RegressionChecklist 行。

### D 挂点
- 重掷=SpawnNewShopCardsAfterDelay 内 FlipSpawnedCardsFaceUpStaggered 返回后、ShopInputGate.Unblock() 前(ShopUXManager.cs:1328-1330),动画不额外 gate input。
- 进店=PlayUtilityRollFeedbackEntry,等 !PhaseTransitionDriver.IsTransitioning,兜底 utilityRollFeedbackEntryDelay=0.6f 可调。→ 落地语义与本节相反:0.6s 是硬上限且短于 transDur 0.8s,bypass 路径完全不等待(§10-2)。
- 列表在挂点时刻捕获,每次新调用取消未决播放(防 bypass 路径窗口期重掷覆盖脏状态);PlayCustomShake 自带防重入。

### E 全局开关
- utilityRollFeedbackEnabled(ShopUXManager 序列化 bool,默认 true)。

## 6. Reviewer 审计决议(2026-12-05,glm-reviewer APPROVE-WITH-FIXES,主会话逐条复核属实)

- P1-1 升级行视口外 → 第 1 步右列 panel 根治。
- P1-2 utilityKind 非唯一键(reserved 逐卡掷,双 25% 保 tag 37.5% 混合结果)→ sourceCardTypeID 逐卡挂源;wave/游摊/折扣按 kind 求和单掷 per-kind 仍正确。
- P1-3 半价折扣第四检定点遗漏 → 拍板纳入。
- P1-4 买入 pulse 双重死因(同步 Kill + 调用早于入列 + own-once 无重复路径)→ 裸 Sequence 重写打刚买实例。
- P1-5 测试缺口 → 见第 7 节测试计划。
- P2 fired=掷中且候选非空 → 采纳(调用点记录)。
- P2 零概率边界 → 有效概率 (0,100) 才记录,测试钉死。
- P2 进店 magic number + bypass 脏状态 → IsTransitioning 等待 + 挂点捕获 + 取消未决。
- P2 enlarge 冲突 → IsEnlarged 跳过 + 裸序列不碰 TargetScale。
- P2 回归行/文档 → docs/RegressionChecklist.md 加行(前置=滚到右列可见,验命中/未中/未参与三种);细节写 docs/ShopSystems.md;AGENTS.md 不动(余量仅 ~1KB)。
- P3 开关 → 第 5.E;ShopUXManager 非 partial → 静态助手而非 partial 文件。
- 勘误:实体 0 缩放真位置 ShopUXManager.cs:729-730;GenerateShopItems 两调用方 :471/:608。

### 12-06 快审(两定案 spot-check,APPROVE-WITH-FIXES,主会话已复核属实并回写)
- P2 OddsUtility chance 形态概率参数是 utilityValue 非 utilityValue2(UtilityShopBonus.cs:126/:142;UTILITY_ODDS_2=25/0 恰好两口径同值而掩盖)→ §4 谓词已更正 + 测试补 case。
- P3 同板可重复购买同一 utility(通用槽有放回重抽 ShopBoardPipeline.cs:105-109;BuyFunc 无已购守卫)→ 解析器契约改倒序取尾匹配,补回归用例。
- P3 三小口径:ShopOptionChance 需 utilityValue > 0;求和钳 100 的逐卡近似注明;谓词加 IsUtilityPassive 门 → §4 已收。
- P3 pulse 重写须带 VISUAL-FIX 块 + 回归行 → §5.C 已收。
- 顺带更正:折扣是逐 spec 掷、非按 kind 求和 → §5.A 已收(与 reserved 同族挂 sourceCardTypeID)。
- 复核无误项:谓词零新增数据依赖;PulsePlayerCard 全库唯一调用点;OnCardPurchased 两个早退(:1006-1010/:1021-1028)均无实体可脉冲、no-op 正确;utility 的 Insert 分支对 utility 是死代码(FindLastPlayerCardIndexOfType 只扫 _spawnedPlayerCards);买入实体=货架原物、cardImRepresenting 仅 spawn 时赋值;根 scale 仅 SetScaleImmediate 与 DOScale 两个写者、买入时刻 enlarge 为模态不可能;三文件 CRLF/Tab 合规。

## 7. 测试计划(Editor/Tests 新增 + 回归)

- 计数 Random 子类(NextDouble/Next 均 virtual)断言每板抽牌次数与不加记录时一致(RNG 流零移位)。
- pipeline outcome 纯函数:种子 rng 断言 attempted/fired 组合;creature 命中→spell 未记录;有效概率 0/100 不记录;空池(:231 早退);bonus==null;混合 vs 拆分;firstBoardOnly board>0;同 kind 双 spec;候选 null → fired=false。
- 折扣:ApplyBoardDiscount outcomes append 断言。
- 排序:capable 优先稳定排序视图;右列 2 列环绕发位。
- IsRollFeedbackCapable:SLOT_U_1 true / SLOT_U_2 false / 窥天深表 false 等逐卡用例;OddsUtility chance 形态 utilityValue=100 → false(12-06 快审 P2);ShopOptionChance utilityValue=0 → false;非 passive → false。
- 同板重复买入同一 utility:pulse/发效解析命中最新实例(倒序契约,12-06 快审 P3)。
- 全套 EditMode 回归零漂移预期(当前基线见最近提交;comment-audit 后为 857=856/0/1)。

## 8. 验收口径

- EditMode 全绿零漂移 + 新增用例全绿;refresh_unity 后 DLL mtime > 源 mtime 方为有效绿(AGENTS.md 判例)。
- Play 验证项:右列位置/左移量;进店(含 PhaseTransition 正常与 bypass 两路)与重掷的命中 emphasize、未中 shake、错峰节奏;买入新 pulse 可见;半价折扣划线价与 emphasize 在同一播放窗口内先后可见(折扣在 GenerateShopItems 内结算,不可能同帧);转场飞卡含 utility 卡;RegressionChecklist 行随提交。

## 9. 文件清单

- Assets/Scripts/Managers/ShopBoardPipeline.cs(BoardResult+记录)
- Assets/Scripts/Managers/ShopManager.cs(LastRollOutcomes+折扣 append)
- Assets/Scripts/Managers/UtilityShopBonus.cs(ReservedSlotSpec.sourceCardTypeID+IsRollFeedbackCapable)
- Assets/Scripts/UXPrototype/ShopUXManager.cs(右列发位/排序/反馈播放/挂点/开关/pulse 重写)
- ~~Assets/Scripts/UXPrototype/ShopSectionPanels.cs(右列矩形)~~(未实施:FitPanel 内容自适应已覆盖,见 §10-1)
- chrome prefab 根 X + Assets/Scenes/GameScene.unity(左移烘焙 + utilityPanel* 字段序列化)
- Assets/Scripts/Editor/Tests/UtilityPanelLayoutTests.cs、ShopRollOutcomeTests.cs(新测试)
- docs/RegressionChecklist.md(行 169/172)、docs/ShopSystems.md(2026-12-06 补右列/发效段)
- 实施顺序:第 1 步→第 2 步;每步停点汇报等确认(step-gate 惯例)。

## 10. 落地偏差与已知缺口(2026-12-06 收口)

本文档 §2-§5 保留立项时的设计原文;实施以提交 233a84a2 为准。以下逐条记录偏差与已知缺口,动代码前先读本节。

1. **布局:右列矩形未建,左移为烘焙常数。** `ShopSectionPanels` 未被修改——`FitPanel` 从卡中心内容自适应,卡挪到右列后面板自动跟,不需要独立矩形(§4"红框列左移"与"右列 panel"两条的矩形部分因此作废)。左移没有做成 ShopUXManager 可调字段,而是烘焙进资产:prefab 根 x=-2.9、`shopItemPos`/`playerDeckPos`/双起飞 Transform x=-3、场景序列化 `utilityPanelPos` / `Columns` / `XOffset` / `YOffset` / `CardScale`(首版 5.8/2/2.9/4.4/0.85;2026-12-06 A 方案改为 2.9/3/2.9/4.5/1.0,左列 -4.6、chrome 根 -4.5,见 `plan-utility-panel-parity-2026-12-06.md`)。
2. **进店挂点语义已修(2026-12-06,EditMode 未跑,Play 待验)。** 原实现 `while (PhaseTransitionDriver.IsTransitioning && waited < 0.6f)`(`PhaseTransitionConfigSO.transDur = 0.8` 时)在落地前 0.2s 起播,bypass 路径完全不等待,反馈与发牌同帧——此刻 panel 卡刚 `SetScaleImmediate(0)`,`PlayEmphasize` 以 scale=0 为基准。现改为:至少等 `utilityRollFeedbackEntryDelay`(bypass settle),再等 `!IsTransitioning`,安全上限 +3s(`EntryTransitionSafetyCap`),不再可能撞上 spawn 的 0 缩放帧。
3. **panel 缩放已修(2026-12-06,EditMode 未跑,Play 待验)。** `utilityPanelCardScale` 原本只在 `SpawnDeckCardInstance` 内乘一次(`ShopUXManager.cs:776-783`),本店从货架买入的卡走 `OnCardPurchased` → `RelayoutPlayerDeckCards` → `RetargetDeckCard` 只写 position(`:545-561`)→ 保留货架 `physCardSize`(场景 0.8),与进店卡的 0.8×0.85=0.68 不一致。现 `OnCardPurchased` 在插入前对 `!occupiesDeckSlot` 卡 `SetScaleImmediate(physCardSize * utilityPanelCardScale)`,买入当场与 panel 一致。
4. **RollOutcome.attempted 恒 true。** 记录规则只收有效概率 ∈ (0,100) 的真实掷点,六个构造点全部 `attempted=true`;§5.B"未 attempt 不动"与播放里的 `!attempted` 分支(`ShopUXManager.cs:1501`)不可达。字段保留作为播放契约(已知冗余);若要表达"creature 命中 → spell 未参与",需另记 un-attempted 条目。
5. **播放取消面已修(2026-12-06,EditMode 未跑,Play 待验)。** 票号只停协程、不停已启动的 DOTween;卖卡/清卡不 bump 票号时,stagger 循环与排序对已销毁对象调 `GetComponent` 会抛 `MissingReferenceException`(fired 分支被 `PlayEmphasize` 的 `== null` 兜住,miss 分支没有)。现:播放前 `RemoveAll` 掉已销毁卡、循环内逐张 null 守卫,`ClearSpawnedPlayerCards` 首行 bump 票号。
6. **开关耦合。** `PulsePlayerCard` 同样受 `utilityRollFeedbackEnabled` 门控(`ShopUXManager.cs:1417`)→ 关闭发效反馈回滚时买入 pulse 一并关闭;§5.E 只把它定义为发效开关。
7. **口径更正。** §8 原文"半价折扣划线价与 emphasize 同帧"不成立:折扣在 `GenerateShopItems→ApplyBoardDiscount` 内结算(`ShopManager.cs:409-410/549-550`),emphasize 在发牌落地或转场结束后才播;已改为"同一播放窗口内先后可见"。
8. **落地测试与文档。** 新测试实际为 `UtilityPanelLayoutTests`(10)+`ShopRollOutcomeTests`(11,StubRandom 手算 draw 数钉 RNG 序);回归行 169(右列布局)、172(pulse+发效反馈);`docs/ShopSystems.md` 于 2026-12-06 补 "Utility Panel (Right Column) & Roll Feedback" 段。
