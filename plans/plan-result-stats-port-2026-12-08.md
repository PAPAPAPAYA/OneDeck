# Plan: Result 统计页 v3.10 引擎移植 (2026-12-08, rev.6)

> Status: implemented
> Evidence: c447ef00 (result stats v3.10 chart engine port), 37cede59 (explicit advance button)

**原状态**: 已实施并提交（2026-12-26 回填状态行，原文末误写为「待启动 Phase 1 / 待修改代码」）—— 全页图表 Result 页、tab/刻度/布局与 v3.10 引擎移植已落地（commit `c447ef00`），D 步骤显式推进按钮已落地（commit `37cede59`，裸点不再推进），并已接入后续外循环终局结算流程。方案 rev.6 历史定稿信息保留：reviewer 审查 (rev.2) + UI 定稿 (rev.3-5) + tab 拆分与宽度统一 (rev.6, 拍板 18-19)；§8 三点已按默认确认；demo 已同步 v3.14。

**Demo 来源**: `docs/demo/ResultStatsDemoV3.html` (v3.10; **rev.3 裁剪以本方案为准, demo 文件未同步 —— 其有用户未提交改动, 避免并行冲突**)

**改造对象**: `Assets/Scripts/UXPrototype/ResultStatsPanel.cs` (现 10 列表格) + `Assets/Scripts/Managers/WriteRead/CombatPerCardStatsTracker.cs` (聚合层)

**文档**: `docs/ResultPerCardStats.md`, demo §04 映射表;审查记录见 §9



## 0. 背景



Demo v3.10 = 图表优先整页重构: 结算头(胜负 + HP 折线) + 4 个 tab 图卡(伤害/坟场/频率/强化), 全部为累计折线图 (x = 回合, y = 累计总量), 我方/敌方左右双栏, 每 metric 组带 同刻度/各自刻度 切换。



引擎现状: `ResultStatsPanel` 是 runtime 构建的 10 列表格面板, 占底部 band。归因口径引擎侧已齐全 (`RecordBury` source `CombatPerCardStatsTracker.cs:263` / `RegisterGeneratedCard` creator `:201` / `RecordRevive` source `:277`); 生产写入全部经 `Add()` (`:289`, 11 处调用, 唯一绕过在测试代码 `:490`)。真缺口: 回合分桶、HP 轨迹 + 图表 UI + **Result 页点击门控 (P0)**。



## 1. 拍板记录



用户拍板 (2026-12-08 第一轮):

1. **整页接管**; 16:9 一等公民 (1920x1080)。

2. **旧 10 列表砍掉**, 无 legacy 开关。

3. **过杀不做** (HP 钳 0, `HPAlterEffect.cs:101`; 终值显示 0)。

4. **TimesRevived 并入坟场图** (第 4 组「被复活 ×N」—— demo 里缺这张图, 方案里不缺)。

5. **四步 step-gate**。



用户拍板 (2026-12-08 第二轮, UI 裁剪定稿, 以截图逐项确认):

6. **hero chips 行整行删除** (揭晓/攻击/苏醒/生成 4 chip)。

7. **hero reason 行删除** (「10 轮 · 击杀敌方(过杀 6)」) —— hero 只剩胜负字形 + HP 折线; §8 原「hero 轮数口径」随之作废。

8. **HP 轨迹上方说明行删除** (「HP 轨迹 · 每回合结束采样 — 我方 — 敌方」); 边读靠线色 (我方 GreyWhite / 敌方 红) + 线尾数值标签; SVG 内 R 刻度保留。

9. **频率主组补标签「揭晓 ×N」** (与其他组同款; 原 label 为空)。

10. **组标签一律去括号注解**: 「生成 ×N(创造者)」→「生成 ×N」, 同理 自伤/埋葬/被葬/被复活/强化/被强化/揭晓 全部「X ×N」。组脚注保留 (用户未裁剪; demo 脚注中的场次特数值如「=247」引擎侧泛化为口径说明)。



用户拍板 (2026-12-08 第三轮):

11. §8 三点按默认确认 (点击门控 / 回合结束窗口 / 中文文案)。

12. demo HTML 同步 rev.3 裁剪 → 文件内版本 v3.11 (chips/reason/HP 说明行删, 频率主组补标签, 组标签去括号, 被复活组上图 —— 其逐回合分布为按全场复活触发节奏折算的示意, 引擎实测分桶后替换)。



用户拍板 (2026-12-08 第四轮):

13. 所有图卡组小标题不带「×N」字眼;伤害主组补「伤害」标签。十个组标签定稿: 伤害/自伤/埋葬/复活触发/被葬/被复活/揭晓/生成/强化/被强化。demo 同步 → v3.12。



用户拍板 (2026-12-08 第五轮):

14. 坟场组「复活触发」改「复活」。

15. 回合数刻度仅数字, 不带「R」前缀 (hero HP 折线与图卡 x 轴同规)。

16. 刻度切换按钮只留一个、影响全部 metric 组, 按钮文字固定「刻度切换」; 位置 = tab 行右端 (主会话裁量, OptionsButton 钉角先例)。

17. 页面按钮统一「弹起式」样式 (face 底 + 硬阴影); 选中/按压态 = 未弹起 (墨底填充、无阴影、位移进阴影位)。demo 同步 → v3.13。



用户拍板 (2026-12-08 第六轮):

18. 坟场 tab 拆为「埋葬」「复活」两 tab —— 五 tab: 伤害/埋葬/复活/频率/强化, 每 tab 恒 2 组 4 图。

19. hero (胜负 + HP 曲线) panel 宽度与下方图卡 panel 统一。demo 同步 → v3.14。



rev.3 连带简化: chips 删除后 **AttackSegments 失去唯一展示消费者 → 整个移出范围** (含 AttackEffect 两处钩点设想; 日后需要攻击段视图时按 rev.2 §2.2 原样加回, 方案存 git 历史)。Phase 1 由此变成零新效果钩点。



## 2. Phase 1 — 数据层 (零新效果钩点)



### 2.1 回合分桶 (在 `Add()` 单点盖章)



- `PerCardStatRecord` 新增稀疏分桶: `Dictionary<CombatStatType, List<RoundBucket>>`, `RoundBucket { int round; float amount; }`。

- **盖章公式**: **展示回合 = `roundNumRef.value` 本身**。依据: 唯一生产递增点在 `StartCardShuffleEffect.cs:26`, 起始卡每回合开局被揭晓并触发 shuffle, 递增发生在该回合任何卡事件之前 —— 第 k 真实回合全程 value==k, 与 sim (`one_deck_damage_sim.py:708/:715`, round_end 先于 round_num+=1) 同口径。

- 同回合重复 stamp **累加进既有桶** (非追加), 保证桶键唯一 (demo `rd.find` 只取首条的静默丢数据陷阱)。

- tracker 记 `maxRoundSeen` = 会话内最大盖章回合 —— 图表 x 轴长度取它, **不依赖 `roundsLastCombat`** (其出场值随击杀落点在 N/N+1 浮动; 现行 `Rounds: roundsLastCombat-1` 显示口径含糊, 保持原样不动, 新页不用它)。

- 空保护: `CombatManager.Me?.roundNumRef` 任一为 null (无头夹具) 时 stamp 回退 1。分桶纯增量, 总量累加行为不变, 既有钩点零改动, 排除规则不变 (`EnsureRecord` 单点)。



### 2.2 HP 轨迹 + 回合结束窗口 (CombatManager 仅两行)



`HpSample { int round; int youHp; int enemyHp; int youMax; int enemyMax; }` (带 hpMax —— 上限虚线与 yMax 由它推导, 不硬编码 50; hpMax 可变, `PhaseManager.cs:34`):



| 样本 | 位置 | 钩点代价 |

|---|---|---|

| 初始 | `BeginSession()` 内部 (tracker 自有) | 零 |

| 每回合边界 | `OnStartCardShuffleAnimationComplete` 的 `onRoundEnd.Raise()` 两侧 (`CombatManager.cs:1159-1160`): `tracker.BeginRoundEndWindow()` / `EndRoundEndWindow()` | 两行 |

| 终局 | `ShowStatsPanel` 读取 (HP 在进商店前不变, 重置在 `EnteringShopPhase` `PhaseManager.cs:581-582`) | 零 |



回合结束窗口一并解决 onRoundEnd 归桶偏差 (引擎 `onRoundEnd` 在 value 已自增后 raise, 监听者记数会被盖到下一回合, sim 归当回合; tracker 自挂监听无效 —— Raise 按注册逆序, tracker 最后触发): 窗口内 `Add()` 盖章改用 `value - 1`, 并顺带在窗口内采 HP 边界样本 (标注 = 刚结束的回合 = value-1; 跳过开场那一次 value==1, 与初始样本重复)。

不挂 `ExitCombat` 钩 (场景启动也会跑它, `PhaseManager.cs:115→:508`; 本设计无需)。



### 2.3 图表数据读口: 新纯静态 `Assets/Scripts/Managers/WriteRead/CombatChartPackBuilder.cs`



tab → metric 组 → CombatStatType 映射表 (实现与测试的合同; 标签为 rev.3 定稿):



| Tab | 组标签 | 统计类型 | 归边 | 过滤 |

|---|---|---|---|---|

| 伤害 | 伤害 | DamageDealtToOpponent | record.faction (创造者) | >0 (dealers-only) |

| 伤害 | 自伤 | DamageDealtToSelf | record.faction | >0 |

| 埋葬 | 埋葬 | FriendlyBuried + EnemyBuried (合并一条线) | record.faction | >0 |

| 复活 | 复活 | RevivesTriggered | record.faction | >0 |

| 埋葬 | 被葬 | TimesBuried | record.faction | >0 |

| 复活 | 被复活 | TimesRevived | record.faction | >0 |

| 频率 | 触发 | TriggerCount | record.faction | >0 (全员进图, 不设 top-N) |

| 频率 | 生成 | CardsGenerated | record.faction | >0 |

| 强化 | 强化 | AttackGiven | record.faction | >0 |

| 强化 | 被强化 | AttackReceived | record.faction | >0 |



- PowerGiven/PowerReceived 维持隐藏 (记录, 不进图)。

- 每组输出: 贡献者列表 (名字 / 份数 / 稀疏桶) 降序、cumFill 累计数组 (轴 1..maxRoundSeen)、shared/own 双 yMax、栏头合计、零贡献卡数 (弱化行文案「其余 N 种卡未造成伤害」)、组脚注字符串。

- 会话级聚合仅剩一处消费者: 频率页脚注「全场触发 Σ TriggerCount 次」。

- 份数后缀 "(N)" 逻辑从旧表 `DisplayNameWithCount` 迁入 builder (图例用)。

- UI 状态存活范围: activeTab / 全局刻度模式 = 面板实例字段, Rebuild (实时调参) 保留, Build (新战斗) 重置。



### Phase 1 交付: tracker 扩展 + ChartPackBuilder + EditMode tests; 总量口径与 `GetSessionRows()` 不变; Phase 1-3 之间旧表照常工作。



## 3. Phase 2 — 图表 UI 组件 (新文件, 落 `UXPrototype/`)



| 新文件 | 职责 |

|---|---|

| `ResultLineChartGraphic.cs` | 自定义 `MaskableGraphic`, `OnPopulateMesh` 画累计折线 (段 quad, 粗约 3 参考px) + 零线/上限虚线 (上限取各侧 hpMax); Graphic 只画线, raycastTarget=false |

| `ResultHeroBand.cs` | **仅两部分 (rev.3)**: ① 胜负字形 (胜利=OwnerCardColor / 失败=OpponentCardColor / 平局=中性色, 数据 = CombatOutcome 经 ShowStatsPanel 参数传入, 含 DrawNatural/DrawForced); ② HP 迷你折线 (双线含 hpMax 刻度虚线、线尾数值标签、裸数字回合刻度)。无 reason 行、无 chips、无说明行; panel 宽度与图卡统一 (layout 参数) |

| `ResultChartCard.cs` | 双栏图卡: metric 组标签 (「X」) + 我方/敌方栏 (栏头 = 侧名 + 合计; 图例 wrap 行 = 色点 + 名字 + "(N)" + 数值) + 组脚注; 组内无按钮 |

| `ResultChartTabs.cs` | tab 行 (伤害/埋葬/复活/频率/强化) + 全局「刻度切换」按钮 (行右端, 一键翻转所有组 同刻度/各自刻度), uGUI Button —— EventSystem 通路现成 (VISUAL-FIX 2026-09-04); tab 切换不重播入场动画; 按钮统一样式 = 弹起 (face 底 + 硬阴影), 选中/按压 = 未弹起 (墨底填充无阴影) |



- **raycast 政策 (配合 §4 P0 门控)**: 只有 tab 按钮 / 刻度按钮 / 图卡滚动热区 raycastTarget=true; Body 背景、折线、图例、文本一律 false。

- 旧面板教训带入 (不得随删除丢失): `flexibleHeight = 0` 守卫 (VISUAL-FIX 2026-08-02, HLG flexibleHeight 泄漏); 滚动热区隐形 Image (VISUAL-FIX 2026-09-04); 布局 anchor 后必清 offsetMin/Max。

- 颜色走 palette 单源: `Assets/SORefs/Colors/` 新建 ≥12 个折线 ColorSO (demo HUES 12 色) + 图卡面/弱化行/DRAW 中性色槽, 归 `GameColorPalette` 新组 "Result Chart" (**创建资产属编辑器写入, 届时单独开 `.agent_registry` 认领**; palette 静态属性缺槽回退白色, 资产创建是必做步); 我方/敌方沿用 OwnerCardColor/OpponentCardColor。禁硬编码 hex。

- 文案语言: **中文** (我方/敌方/tab 名/组标签/空态/弱化行/离页提示); 字体沿用现面板 TMP。

- 所有排版参数进新布局类 (hero 高 / tab 行高 / plotH / 默认刻度模式…), OnValidate → Rebuild 实时调参通路沿用。



## 4. Phase 3 — 整页组装 (16:9 一等公民) + P0 点击门控



### 4.1 P0 修复: Result 页推进门控



现状: `PhaseManager.cs:283` `Input.GetMouseButtonDown(0)` 裸输入推进 Result→Shop —— 鼠标在 tab/刻度按钮上**按下**的帧就离页, Button.onClick (抬起触发) 永远到不了。



修法: Result 分支加门控 —— `EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()` 为真时跳过鼠标推进 (Space 与 `DeckTester.me.autoSpace` 不受影响, 自动化验证通路不变; IsPointerOverGameObject 覆盖面板自有 canvas 的 GraphicRaycaster, 通路已核 `GameScene.unity:3458/:3501`)。配合 §3 raycast 政策: 按钮与滚动热区上的点击不推进, 其余空白处点击照常推进; 已知轻微一步指针采样延迟, 实现时回归确认。**这是对「点任意处继续」的行为变更**, 已列入 §8 待确认。



### 4.2 hero band 接管边界



- hero 胜负数据: 不读 `_resultText` 私有字段, 由 `CombatOutcomeResolver.Resolve` 同参重推或 PhaseManager 结算时缓存 outcome 传入。

- 离页提示: hero band 提示槽 (中文)。

- **局终态 (GAME OVER/CONGRATS) 与 Your Wins / Your Hearts 不上图** (rev.3: hero 极简化后不再加副标题; 旧文本块 `ShowResult` `PhaseManager.cs:309-334` 保持原样不动 —— 场景里 resultInfoDisplay m_IsActive=0 大概率未渲染, 死文本无遮挡回归; 动它属外循环结算流另案)。

- ShowStatsPanel 取 canvas 仍经 resultInfoDisplay 的 GetComponentInParent (对 inactive 对象有效), 实现时确认。



### 4.3 布局与组装



- Body 改全屏, 纵向 = hero band → tab 行 → 当前 tab 图卡页 (五 tab: 伤害/埋葬/复活/频率/强化, 每 tab 恒 2 组 4 图); 无 top-N 裁剪后**页内 ScrollView 仍是常态而非兜底** (v3.10 取消 top-3), 滚动热区按 §3 raycast 政策布置。

- 删除旧表格全部代码路径与旧 layout 字段; `GetSessionRows()` 与 tracker 读口保留 (logger/测试用)。

- **场景 stale-serialization 规避**: 换新字段名 `resultStatsPanelLayoutV2` + 新布局类, 删旧字段旧类 (场景 `GameScene.unity:10997-11001` 存了旧默认值会覆盖代码新默认; 布局类引用面已核: 仅 PhaseManager 三处 + 面板自身 + CombatUXManager 一处注释, 无测试引用)。改名使场景变脏 → **跑测试前先 SaveScene** (pre-approved)。

- CanvasScaler 保持 match height, ref (1920,1080): 16:9 下宽度恰 1920 参考px; 非 16:9 优雅降级。

- 入场动画保留; tab/刻度切换不重播; 空态: 零贡献边 → 弱化行, 全空 → 中文单行。

- Phase 3 拆两小步: 3a 接线 (新页上线, 旧方法暂留) 一次用户确认后 3b 删除旧代码 —— 不引入 legacy 开关 (拍板 2), 只控制删除节奏。



## 5. Phase 4 — 验证 (每 Phase 有测试)



- Phase 1: `CombatChartPackBuilderTests` (cumFill / dealers-only / shared-own yMax / 桶累加唯一性), tracker 分桶 (盖章=value / 同回合累加 / 空保护), 回合结束窗口 (窗口内 stamp=value-1 / 边界样本标注 / 开场跳过)。

- Phase 2/3: 预览场景 rig EditMode —— 点 tab 只显对应页; 全局刻度按钮翻转 shared/own (一处按钮影响所有组); 零贡献出弱化行; 空 pack 出单行; hero 字形随 outcome 变色含平局; 推进门控纯逻辑部分 (指针-over 判定函数); 份数后缀; 组标签无括号断言。

- **既有基线按设计变动**: `CombatPerCardStatsTrackerTests.cs:374-493` 的 3 条 ResultStatsPanelTests 断言旧层级/列数/百分比文案 —— 列为改写对象, 新基线在 Phase 3b 落地时记录。

- 判例: `.cs` 编辑后 `refresh_unity (compile: request)` + DLL mtime 核对; 全套 `init_timeout` 180000; 布局改名后先 SaveScene。

- 视觉调参 fix 走 VISUAL-FIX 块 + `docs/RegressionChecklist.md`: **#65/#80 标 Obsolete 划线 (不删行)**。

- Play 验证仅在用户明示时跑; 无新 RNG。

- demo 数字**不当 golden** (demo 自身 chip「生成 259」与 Σ260 不符、traj 12 点刻度错位): 引擎测试只断言内部不变量。



## 6. 风险与注意



1. `CombatStatType`/`CombatOutcome` 皆 append-only, 永不重排。

2. 场景序列化 stale 值 → 字段改名规避; 改名后场景脏 → 测试前 SaveScene。

3. IsPointerOverGameObject 一步采样延迟; 竖窗下双栏变窄 + 图例 wrap 挤压 → 图高下限参数。

4. `roundsLastCombat` 出场值 N/N+1 浮动 —— 新设计全程用 `maxRoundSeen`, 旧显示不动。

5. palette 资产缺槽回退白色 —— 资产创建与接线是 Phase 2 验收项。

6. 新文件 CRLF + Tab (Write 产物 LF 须补); AGENTS.md 余量仅 1011 字节 (<1KB 指引) —— 若动 Result 小节必须净减字节, 细节移 `docs/ResultPerCardStats.md`。

7. demo 视觉 token 是网页语言, 引擎侧映射 palette 新组, 色值 Play 调参定; **rev.3 裁剪与 demo v3.10 现文件有偏差, 实现以本方案 §1/§2.3 为准**。
8. **sim 保真度挂账 (12-08 集体自焚核对)**: sim 的 MASS_SACRIFICE 相对引擎虚高 —— ① `deck_pool_40` 含墓区 (`tools/scripts/one_deck_damage_sim.py:936`, 引擎池有起始卡边界过滤, `BuryEffect.cs` 的 IsCardBelowStartCard/IsCardAtBottom), demo genBy 222 中 +57 来自墓区卡逐轮再生成; ② sim 自焚会埋自己 (reveal-zone append), 引擎 excludeSelf=1 不埋。结论: demo 222 / 埋葬165 / 被葬430 等数字相对引擎实测偏高, 不当 golden (§5)。修 sim = 池过滤成活跃区 + 去自埋 → 改事件流 → RNG 移位 → 旧 JSONL 全失效, 与「重导出待拍板」同批处理。



## 7. 预估规模



| Phase | 内容 | 量级 |

|---|---|---|

| 1 | tracker +200 行, ChartPackBuilder +260 行, tests +300 行 | 纯增量, 旧表照常, **零新效果钩点** |

| 2 | 4 个新 UI 文件 ~700 行 + 13+ ColorSO 资产 | 全新 |

| 3 | P0 门控 ~10 行; ResultStatsPanel 重构 (3a 接线 → 3b 删除) ~300 行 delta; PhaseManager 接线 ~30 行 | 重构 + 删除 |

| 4 | 全套件回归 (基线按 §5 变动记录) + 调参 | — |



## 8. 确认记录 (2026-12-08 用户: 三点均按默认确认)



1. **点击继续行为 (P0 必然结果)**: 按钮/图卡滚动区上点击不再推进页面; 空白区域点击与空格照常推进, autoSpace 自动化不受影响。默认: 接受。

2. **回合结束窗口**: `CombatManager.cs:1159-1160` onRoundEnd 两侧加两行 tracker 调用 (顺带修 onRoundEnd 记数归桶偏差)。默认: 接受 (god 文件内两行, bug-fix 尺度)。

3. **文案语言**: 中文 (随 demo)。默认: 接受。

(原 5 点中「局终态放置」已按 rev.3 极简 hero 改为不上图并落入 §4.2; 「hero 轮数口径」随 reason 行删除作废。)



## 9. 审查与修订记录



- 2026-12-08 glm-reviewer (GLM-5.4, 只读): verdict REQUEST_CHANGES; P0 点击门控缺失 (PhaseManager.cs:283)、P1 盖章公式错位一格、P2×7、P3×5。主会话逐项独立复核: P0/P1/攻击段/揭晓 chip/CombatOutcomeResolver/递增点唯一性全部实证成立, 已折入 rev.2; 断言行号清单经复核吻合。

- 2026-12-08 用户 UI 裁剪第二轮 (截图逐项): chips 行删 / hero reason 删 / HP 说明行删 / 频率主组补「揭晓 ×N」/ 组标签去括号 / 被复活确认在案 (拍板 4)。rev.3 连带: AttackSegments 移出范围, Phase 1 零新效果钩点。

- 2026-12-08 demo HTML 同步 v3.11 (rev.3 裁剪 + 被复活组);被复活逐回合分布在 demo 中为示意, 引擎接入后以实测分桶替换。

- 2026-12-08 第四轮拍板: 组小标题去 ×N + 伤害主组补「伤害」→ demo v3.12 / 方案 rev.4。

- 2026-12-08 第五轮拍板: 复活标签 / 刻度裸数字 / 全局刻度切换按钮 (tab 行右端) / 弹起式按钮样式 (选中=未弹起) → demo v3.13 / 方案 rev.5。

- 2026-12-08 第六轮拍板: 坟场拆埋葬/复活两 tab (五 tab 恒 4 图) / hero panel 宽度与图卡统一 → demo v3.14 / 方案 rev.6。
- 2026-12-08 主会话核对引擎批量语义 (用户问 集体自焚生成222 机制): 引擎 MassSacrificeEffect 按 lastSuccessfulBuryCount 生成, 起始卡边界即墓区守卫 (用户纠正, 撤回主会话 重埋必成功 误判); 由此发现 sim 保真度缺口, 记 §6 挂账第 8 条。
- 2026-12-12 实施收官: Phase 1-3a 全落地 + Play 迭代多轮 (Y 轴 y-up 翻转 / 图例几何重写 (测宽流式换行 + dot-label 邻接 + catcher 全覆盖) / pill 弹起位移样式 / tab 重排 伤害-强化-埋葬-复活-频率 / 自适应刻度 / 圆角面板 / 12-12 生成卡归边裁决)。EditMode 947 = 946/0/1 全绿后进入 3b。
- 2026-12-12 图表高度裁决落地 (12-12 ruling 补收口): 图例换行时图表高度恒定 (此前 chartH 随行数收缩至 50px 地板才长页面, 违反「挤占则纵向增加、下方推移」拍板), 块高随行数线性增长 (+28/行), 游标累加推移后续组, 卡片/页面随之生长; 单行数值零漂移。删残留死常量 NaturalBlockFloor。EditMode chart 13/13 + Play 截图取证。
- 2026-12-12 Phase 3b 旧表退役: 删 ResultStatsPanel v1 全链 (ResultStatsPanelLayout 类 / Build / Rebuild / BuildHalf / BuildRowCells / AdaptiveAnchorMax / CreateCell / CreateText / FactionLabel / FactionColor / FormatStatValue / DisplayNameWithCount / HalvesInset 常量 / _parentCanvas/_rows/_layout 字段) + PhaseManager v1 字段 (resultStatsPanelLayout) + 旧 smoke 测试 3 个; 新增 1 个 chart 页脚手架契约 smoke (root canvas 镜像 donor renderMode/worldCamera + Clear 销毁, 承接 2026-09-09 VISUAL-FIX 回归面); CombatUXManager 注释与 V2 文档同步。grep 零残留; 全量 945 = 944/0/1-skip (唯一 skip = 既有 ignore 的嵌套协程测试)。
- 2026-12-12 图表刻度带二次修复 (用户 Play 截图: 第一组刻度压「自伤」标题 + 最后一组刻度跌出卡面): 真因是 chartTop 把列原点已有的 columnsTop 又加了一次 — 图表 + 轴标签整体下移一个标签高, 而 usedBlock 只按单份 columnsTop 记账, 因此单行图例也稳定越界, 与图例行数无关; 这也证明 361 条引用的 20:54 截图来自 20:49 修复编译前的运行版本 (Assembly-CSharp.dll 21:03:47 才落盘)。修: chartTop 改列内坐标 (不含 columnsTop), usedBlock 补 columnsTop 并纳入 TickTopGap/TickLabelHeight 预留带 (TicksHeight=28), 首末刻度 pivot 向内, 滚动 content 顶部锚点; 新增 2 个几何 EditMode 断言 (ResultChartUITests 15/15 绿) + Play RLAYOUT 探针 (card-local: group0 刻度距下一组标题 +4.00, 最后一组刻度距卡面底 +38.00, 卡顶=viewport 顶, 换行卡片 UsedHeight 710.4>626.4) 与截图 result_chart_layout_fix_1212-1.png。
- 2026-12-12 用户追加裁决 (不要求整卡可见, 但不得截断): 图表页 viewport 原为固定 cardH 高, 换行卡片 (710.4) 在距屏幕底 ~48px 的内线上被裁, 露出截断条 + 直切口; 现 pageRect 高度改为 pageH - pageTop (直达画布底), 卡片下部直接出屏, 滚动范围相应缩小 47.6, 点击/滚动热点策略不变。EditMode 增 page-bottom 断言; Play 复验见 result_chart_layout_fix_1212-2.png。
- 2026-12-13 激活 tab 样式对齐商店 disabled 按钮 (用户: 激活 tab 被缩小): 原 SetPressed(true) 用 ink 按压态 (面片落回 0 位 + shadow 组件关闭), 可见轮廓比未选中少 3px 阴影, 读作变小。改为 PhysButton disabled 同款: CardFaceDim 面 + CardTextSoft 标签 + shadow α=0 (Image 保持 enabled, 保住 root raycast/点击门控) + 面片保持 (-3,+3) rest 位; EditMode 断言覆盖颜色/标签/面片 offset/shadow α; Play 截图复验。
- 2026-12-13 复审改回 ink 反底 (用户问「选中应该怎样展示」后拍板方案 A): disabled 风的语义是「不可操作」, 拿来当选中会让当前 tab 变成整排最弱的一个; 最终 = ink 面 + paper 字 + 与未选中完全相同的 rest 位/尺寸/阴影 (selection is a highlight, not a press); hover 仍忽略, shadow 保持 enabled 以保住 raycast/点击门控。EditMode + Play 复验, 见 result_tab_selected_ink_1213.png。
- 2026-12-13 用户裁定 (语义收紧): 结算页频率 tab 主组标签「揭晓」→「触发」(每张翻开的卡都是"触发", 比"揭晓"更准确)。引擎 CombatChartPackBuilder 标签 + EditMode 断言/fixture 节点名同步; demo v3.14 标签与页脚文案同步。
