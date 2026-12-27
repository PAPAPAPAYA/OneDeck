# sim4 引擎对齐欠账清单(2026-12-08 盘点 → 12-13 复核 rev.2 → 12-13 二次核实 rev.3 → 12-13 Step 1 落地 rev.4 → 12-13 A13 探针定案 rev.5 → 12-13 Step 2 落地 rev.6 → 12-14 Step 3 落地 rev.7 → 12-15 Step 3 提交 → 12-15 卡表同步 + A20 rev.8 → 12-15 Step 4 交接稿 rev.9 → 12-16 Step 4 收尾(A22 + A6 补件)rev.10 → 12-17 Step 5 落地 rev.11)

> Status: in_progress
> Evidence: Steps 1-5 committed on main (Step 5 B1-B4/C3/C6 in 902e5c8b on 2026-12-17)
> Note: Step 6 (C5 + C1 + B6) NOT started: tools/outputs/sim4/archive does not exist; Notion snapshot refreshed 2026-12-27 via view-mode notion_query_40db.js to notion_full_snapshot_2026-12-27.json (120 rows; WOKEN_HEX Notion ATK filled to 0 on Notion); SYSTEM_INCREASE_UPGRADE_CAP added to sim4_reconcile_pool.py DEFAULT_CARD_CIDS matching one_deck_damage_sim.py pool exclusion, and prefab_card_table_trial.json re-dumped (112 sim cards) -> sim4_reconcile_pool.py reports 0 FAILs (pool consistent; test_sim40.py 15/15 pass); C5 sim handler comment card-name refresh still open; 10-06 output files not git-mv archived; matches/pairs/regression/reports not re-exported; result_stats_demo_match.json and demo HTML not regenerated.

原状态:rev.11(2026-12-17,**Step 5 的 B1 + B2 + B3 + B4 + C3 + C6 已落地并通过本地验证;改动在工作树,尚未提交;第 6 步未开始**)(§8.17)。
- **改动范围(仅 Step 5)**:`tools/scripts/one_deck_damage_sim.py`、`tools/outputs/_result_stats_replay.py`、新增 `tools/scripts/test_sim40.py`、`docs/Sim4_Approximation_Ledger.md`、本清单。没有改引擎、prefab 或 Unity 测试,没有跑 Unity / Play Mode;工作区其他会话的改动不在本步内,也未触碰。
- **B1 + B4 已落地**:按边、按回合的统计并入主源 `CombatStats`,捕获工具不再有 `PerSideStats` monkey-patch、也不重复订阅 `enhanced`;`run_batch_40` 的每条记录直接带 `stats['rows']`(结算页 10 个指标 × 边 × 回合),捕获工具只保留选场与 JSON 输出。新增测试证明一次强化只记一笔;回放冒烟的 `JU_ON(A).enhRec = 46` 与唯一来源 `RELIC_TALLY(B).enhG = 46` 一致。
- **B2 已落地**:sim 运行时解析 prefab 的 `GameEventListener → CostNEffectContainer` 接线,`CombatStats.triggers[(cid, 边)]` / `r_trig` 计通过费用与链守卫的容器调用数,原始 `reveals` 与 `reveals_by` 保留;费用卡、被动反应、攻次分段、每回合被动及新增 `after_shuffle` 时机均有回归测试。`trig` 与 `rounds.trig` 改读容器计数。全池对照结果与费用卡/反应映射见 §8.17 和 §4 的 B2 注。
- **B3 + C3 + C6 已落地**:回归测试固化「揭晓回底不算被葬、真实埋葬计一次」;删除过期 `apply_static_passives_40`,把过期的 HP 29 断言改为 25,在既有 A9 攻击段回归中补反应触发数断言;清理两处行内 Tab 与 `gen_by` 重复键。
- **验证**:`test_sim40.py` 10/10 OK;`--selftest-40` 五段全绿、18 条 PASS;`--export-matches-40` 冒烟得到 4 个文件 × 8 条 = 32 条记录,行/回合/触发总数校验通过;捕获工具在临时目录冒烟成功(22 行,353 触发数对账相等),没有覆盖入库的 `result_stats_demo_match.json`。完整数字与剩余边界见 §8.17。
- **下一步**:第 6 步 C5 + C1 + B6(归档、快照/reconcile、重导出与演示数据重出)尚未开始;本步没有新增拍板事项。

rev.10 记录(已提交):(2026-12-16,**Step 4 收尾完成,随本文件所在提交一并入库**)。相对 rev.9:**用户 12-16 拍板 A22 爬行人按卡面在引擎侧接 `AttackResolverSource`;随后完成 A6 的实时解析补件,重跑全部验证,并把这两项与 rev.9 的 Step 4 合并为一笔提交**(§8.16)。rev.9 的交接待办全部关闭。
- **本笔提交范围(仅这 6 个文件)**:`tools/scripts/one_deck_damage_sim.py`(卡表同步 + A20 + Step 4 的 A4/A6/A7/A8/A21 + A6 补件 + A22 的 sim 跟随)、`tools/outputs/_result_stats_replay.py`(A4 伤害口径/击杀判定 + 演示候选回合下限)、`Assets/Prefabs/Cards/4.0/1_Uncommon/REANIMATOR.prefab`(根节点挂 `AttackResolverSource`,`source: 7`)、`Assets/Scripts/Editor/Tests/AttackResolverSourceTests.cs`(真实 prefab 两条接线回归)、`docs/Sim4_Approximation_Ledger.md`、本清单。工作区里其他会话的未提交改动不在本笔提交内,也未触碰。
- **A22(已落地)**:`REANIMATOR` 根节点接入 `AttackResolverSource` 的 `RevivedFriendlyThisRoundCount`;sim 的四张解析器卡改由 prefab 运行时读取(人头人 / 招魂者 / 模仿者 / 爬行人),删除 `RULE_ATTACK_UNWIRED_40`。Unity 编译后 `AttackResolverSourceTests` 17/17 通过(新增真实 prefab 的攻值、阵营相对两条断言);`engine_pins.py` 修正旧「没有 resolver」的过期断言后 0 失败。
- **A6 补件(已完成)**:`attack_now_40` —— 任何人读解析器卡都按当前牌面实时求值(不再只在卡自己揭晓时刷新);同一次最外层求值用按 `id(card)` 的结果缓存 + 重入守卫,最多每卡一次,12×模仿者压力不再阶乘爆炸。全量自检 18 条 PASS;独立探针 88,574 次实际读取与独立实时求值 0 不符。
- **最终量级**(§8.16,10v10 HP50,8 批 × 2000 场,两侧独立发牌):B 与「全关」V0 逐场相同;第 4 步整步 B→V6 改判 **1854 场(11.59%)**。分层 = A4 0% / A6 补件+主体 **6.81%** / 爬行人实时读者档 **0.64%** / A8 **3.83%** / A7 **2.66%** / A21 **0.66%**;因 A4 本身不改胜负, V0→V1 也 0。A4 只改账本(基线 1345496 → 1234386,少 8.3%,全是过杀);最终 V6 账本 1229674、终局负血 0。
- **回放工具**:2026-12-16 用户决定放宽演示筛选下限。实测 1400 场回合分布后定为 `4 <= rounds <= 40`(原下限 10),8 场候选,回放功能检查重选一场全过。工具已入库改动;`tools/outputs/result_stats_demo_match.json` 这份 12-07 的旧演示数据仍未重出(见待拍板 14 的收尾注)。
- **验证边界**:sim 自检 / 反向验证 / 独立手算 / 全量对比 / 引擎源码 pin,以及 A22 新增的两条 Unity EditMode 接线测试;仍**没有 Play Mode 实测**,也没有重出演示数据。

rev.8(2026-12-15):**12 张卡的卡表刷新与 A19(最小攻选择器)已提交,sim 已跟上新卡表**(§8.15)。同步时新查出 **A20**(强化友方类效果的池含源卡自身),已落地;「自伤攻击也发友方攻击事件」已由另一会话按用户拍板落进引擎与 sim(`b66eaf40`)。工作区自检重新五段全绿;第 4 步(A4 + A6 + A7 + A8)已开始。
- **卡表提交**(`6da2b3b1`,11 个 prefab,用户「卡表改动提交」):7 张卡从现象改成实体 —— CURSE_THIRST_SHAMAN_4.0 / KINGSLAYER / MASS_SACRIFICE / REVIVE_SUMMONER / RIFT_PRIEST / WAR_TRAINER(各带 1 点攻击)与 WOKEN_HEX(0 攻);4 张改名 —— GRAVE_HEXER / RELIC_WHITE_BANNER / RIFT_REVIVER / SWARM_CURSER。
- **A19 提交**(`60a48b69`,用户「a19提交」):`AttackGiverEffect` / `BuryEffect` 两个最小攻入口、替罪羔羊 prefab 的 `creatureFilter`、sim 的 5 个差异块、两份引擎测试。
- **7 张卡在 sim 里没有多出攻击**:逐张核对了 prefab 的监听器接线 —— 7 张都没有攻击容器(揭晓 → 强化 / 埋葬 / 复活 / 生成),自己的揭晓行为不变;变的是它们从此是「实体」谓词的候选。
- **A20**:引擎里 4.0 池 20 个友方增益块全部 `includeSelf: 0`,sim 的 `verb_enhance` 候选池却含源卡自己。缺口在旧卡表上就存在(骨匠 / 遗赠),刷新后扩大(灯人 / 施洗者 / 落寞小丑单独在场时必定强化自己)。已落地,12-16 随 Step 4 收尾提交。
- **量级**(§8.15,10v10 HP50,8 批 × 2000 场;12-15 晚按两侧独立发牌重测后的值):卡表刷新(两侧都按正确规则)改判 12.9%;A20 在旧卡表上改判 5.0%、在新卡表上改判 10.2%。

rev.7(2026-12-14 落地,2026-12-15 提交):**§7 第 3 步(A15 + A16,外加落地时查出的 A18)已落地、通过验证并提交**(§8.14)。落地后 16000 场:平局 3597 → 14,强制平局 168 → 0,跑飞闸 1 → 0;逐卡胜率回到可读区间(同轴对称批次里都在 50% 附近)。本步有三处更正,都是主会话自己之前的结论:
- **A17 撤回**:所谓「指数环组合」是 sim 的 A18 缺陷造成的假象 —— 血契把诅咒的自伤转成了强化敌方诅咒,谁也死不了。不是引擎问题,不需要走无限门禁。
- **A5 的回合口径错了一轮**:引擎开局第一张翻开的就是起始卡(它在成组牌堆的最上面),它的效果是开局洗牌,所以第一个正式回合的序号是 1。第 2 步把回合上限写成了 `round_num - 1 >= max_rounds`(多放行一整轮),也没把开局那次揭晓计入累计数。已在本步改正并随第 3 步提交(`f356877f` 里是错的);rev.6 里「第 7 回合起」应为「第 6 回合起」。
- **逐卡胜率从本步起才可读**:A15 / A16 / A18 落地之前,所有胜率与平局数字都不能当设计依据;10-06 归因三步与 Step 1 / Step 2 的前后对比数字也不能直接衔接。

12-15 提交第 3 步时的三点补记(第 1、3 条当天稍后即已变化,见 rev.8):
- **提交范围**:sim 里只提交第 3 步的 23 个差异块。工作区的 sim 里另有 5 块「最小攻选择器」改动(12-14 已做,见 A19),连同它配套的引擎 / prefab / 测试改动一起**仍未提交** —— **同日稍后已提交 `60a48b69`**。
- **契约卡面描述已改**(`25f227eb`):「被动:友方攻击敌方时不再造成伤害,而是强化等量敌方诅咒」。「攻击敌方时」与 A18 的引擎规则一致:只有对敌方玩家的攻击被转化,自伤不转化。
- **工作区的自检是红的,与第 3 步无关**:工作区里未提交的卡表刷新(12 张卡:7 张从现象改成实体并带 1 点攻击 —— CURSE_THIRST_SHAMAN_4.0 / KINGSLAYER / MASS_SACRIFICE / REVIVE_SUMMONER / RIFT_PRIEST / WAR_TRAINER / WOKEN_HEX;4 张改名 —— GRAVE_HEXER / RELIC_WHITE_BANNER / RIFT_REVIVER / SWARM_CURSER;加上契约的新描述)让 `selftest_verbs_40` 里写死的卡表数值过期。已提交的 HEAD 版 sim 在同一处同样失败;第 3 步的提交版对着**已提交的** prefab 数据五段全绿。sim 跟上这批卡表改动之前(见 §6 与待拍板 10),工作区里没法用自检验证后续的 sim 改动。**同日稍后已解决**:卡表已提交(`6da2b3b1`),sim 已同步并补了 A20(§8.15)。

rev.6(2026-12-13 落地,12-14 提交 `f356877f`):**§7 第 2 步(A2 + A5 + A9 + A10,外加并入的 A14)已落地、通过验证并提交**(§8.13)。

rev.5(2026-12-13)相对 rev.3:用户已授权「修改代码」;**§7 第 1 步(A1 + A3 + A11 + A12)已落地并通过验证**(§8.11);A2 定为只留引擎三守卫;结算页的分组名已改成「触发」(Unity `6183e74e`,读的仍是 `TriggerCount`,B2 口径不变)。落地时核对了全部埋葬族接线,新增 **A13**(同卡多监听器的先后)和三处顺带修正(记在 A3 的状态段)。

rev.5 相对 rev.4:**A13 已用 Play 探针定案,不是缺口**(§8.12)—— 同一张卡上的多个监听器全部走 `RaiseSpecific`,按组件顺序触发,sim 的卡面顺序就是引擎顺序;圣骸的强化包含自己这次放逐的信徒,不是引擎侧问题。rev.4 里写的「逆序触发」是推断错误,已在 A13 里更正。核对计数器来源时新发现 **A14**(圣骸的强化数读回合累计计数),未做。

## 0. 结论先行

1. **A1 / A2 是引擎级大缺口,优先级高于其余条目。**(✅ 12-13 两步都已落地,12-14 第 2 步已提交。)sim 把「揭晓后回底」当成埋葬(引擎不是),又给所有触发放了引擎没有的「每卡每回合一次」硬门。两者方向相反:**高估遗言轴、低估复活轴**。10-06 归因三步的全部榜单位于这两条物理之上。
2. **A2 核实结论(12-13)**:引擎里带回合次数限制的效果只有一类 —— 复活组件上的 `oncePerRound`,共 14 个组件 / 14 张卡。sim 对这 14 张的限制是单独实现的(`revive_gate_open`),和硬门无关;去掉硬门后实测 2400 场、15,770 次受限复活批次,零越界。去硬门不会让任何一张卡突破它卡面写的次数。
3. 结算页方案 §6 第 8 条记的「转化者虚高」不是单卡问题,是整个埋葬族的共性问题(A3)。
4. **现有 sim 有一个事实上的不终止点**:传教徒 SWARM_QUEEN 在攻击力被诅咒环推大后逐张生成信徒,均匀轴种子 `a8` 第 58 场要求生成 444 万张。(✅ 12-13 Step 2 已落跑飞闸,这类场现在立即停战并整场剔除,见 A5 状态段。)
5. 旧清单「卡池同步无需做」仍成立;补一条:4.0 整池卡名已换命名波,Notion 快照还是 10-06 旧名(C5)。
6. 建议顺序:先修 A 组 → 重导出 → 重跑归因,再谈 P1-P5;B 组与 A 组同批修,导出一次到位。
7. **进度(12-16)**:第 1 步已落地 —— 回底不再是埋葬、埋葬池 = 活跃区、手术费用、衍生物不算现象。每场埋葬事件约降到 1/4,遗言卡每回合伤害约腰斩,挣扎胜率 61% → 38%(§8.11)。第 2 步已落地并提交(`f356877f`)—— 没有每回合硬门、链守卫补齐两条语义、预算守卫三阈值与强制平局、圣骸读回合累计计数;sim 不再有 3000 揭晓的发散点(§8.13)。第 3 步已落地,12-15 提交 —— 判死粒度、生产疲劳、自伤攻击管道,另改正第 2 步的回合口径(§8.14)。12-15 又前进三件:卡表刷新与 A19 提交、sim 跟上新卡表、新查出的 A20 落地(§8.15)。第 4 步(A4 + A6 + A7 + A8 + A21 + A22 + A6 补件)已于 12-16 全部完成并随本文件所在提交入库(§8.16)。
8. **A15 是 Step 2 复核时查出的最大一条**:sim 记的平局几乎全是假的 —— 16000 场里 3629 场「平局」,按引擎规则只有 18 场成立,其余 3611 场改判胜负。(✅ 12-14 第 3 步已落地:同一批 16000 场里平局剩 14 场,A 方胜率占比 49% ~ 52%。)

## 1. 背景

12-06/07 sim 保真度修复①-⑥落地(负攻闸门 / 血契台账 / 埋葬者归因 / 生成者归因 / 生成卡注册触发 / 苏醒归边)。12-08 首次盘点五项。12-08→12-13 结算统计页移植,又查出统计口径与埋葬池问题。12-13 复核出 A1 / A2,同日二次核实 A2 并定 B2 与归档。

卡名说明:本文用 prefab 当前名(12-05 命名波),旧名在需要处用括号标注;台账与 10-06 报告里是旧名。

## 2. 卡池同步现状(2026-12-13 diff)

`CARD_POOL_40` 每次运行直接解析 `Assets/Prefabs/Cards/4.0/`,字段级自动跟随。与 10-06 卡表逐字段对比:

- 池子构成不变:112 张,战斗池 110;handler 89 + ledger 20,覆盖无缺无多。
- 战斗卡 `cardDesc` **零变化** → handler 没有过期的卡面文本依据。
- `display_name` 103 张变化(整池换名),sim 报告自动跟新名。
- `SYSTEM_INCREASE_HP_MAX`(增强):`isPassive` 1 → 0,已是购买时计量卡(见 C3)。
- `RIFT_REVIVER`(监视者)tag 多了 Believer,prefab 已变,sim 自动跟随。
- **12-15 卡表刷新**(已提交 `6da2b3b1`):7 张卡 `cardType` 0 → 1(实体),其中 6 张 `printedAttack` 0 → 1,WOKEN_HEX 保持 0;4 张改名(GRAVE_HEXER 自行移动的箱子、RELIC_WHITE_BANNER 计划制定、RIFT_REVIVER 监视进行中、SWARM_CURSER 唱诗弥漫)。sim 卡表自动跟上。handler 侧逐张核对:7 张都没有攻击容器,揭晓不造成伤害;变成实体后它们进入所有「实体」谓词的候选池(敌我的强化、最小攻 / 最高攻选择器、带实体过滤的埋葬与献祭),并与真正的攻击卡争强化。sim 的对应改动见 A20 与 §8.15。

## 3. A 组:引擎级缺口(按影响排序)

### A1 揭晓回底被当成埋葬

- **现状**:sim 常规流程里,每张卡揭晓并结算完效果后被 `bury_card_40` 送去牌堆底,**并发 `any_buried`**(`one_deck_damage_sim.py:2639`)。引擎的同一动作 `PutRevealedCardToBottom` 只是 `Insert(0, card)`,**不发任何埋葬事件、不记埋葬统计**(`CombatManager.cs:1118-1139`,调用点 `:927`)。引擎里埋葬事件只有两个来源:`BuryEffect.BuryChosenCards`(效果主动埋葬,`BuryEffect.cs:664-675`)与 `DeathrattleTriggerEffect`(「触发遗言」,只补发 `onMeBuried`,`:49/:69`)。
- **影响**:sim 中所有遗言每回合必然触发一次(等于「揭晓时」),「友方被埋葬时」反应对每张友方卡的回底都触发,`buried_*_this_round` 计数器同样被回底灌水(继承者 DECIMATION、水下的异动 RELIC_TALLY 读它)。受影响 handler:遗言 10 张 —— AVENGER_4.0(厉鬼)、LAST_GIFT(遗赠)、SOLDIER_SKELETON_4.0(蘑菇小手)、SPIKE_SKELETON_4.0(金针菇人)、FINAL_ESCORT(蘑菇人)、DEATHBED_PORTER(伞菇人)、FUNERAL_WILL(散发香气的电梯)、REVIVING_STRIKER(蘑菇狂人)、SLIME_4.0(分裂人)、LAST_RITES(真菌城市);被动 2 张 —— RELIC_CHAIN_BURIAL(死亡通知)、DEATHBED_GRANT(挣扎)。
- **量级**(§8.1):每场埋葬事件 106 → 29;遗言卡伤害约腰斩;挣扎胜率 66% → 42%。
- **连带**:台账 E5/E6 与逐卡「精确」标注要改写。「触发遗言」类(真菌城市、真菌爆发 RELIC_DEATH_KNELL)在引擎里是遗言的**额外**触发手段,在 sim 里因遗言本就每回合触发而显得没用 —— 10-06 把它们放进欠模榜,结论要重看。
- **修法**:回底走独立函数(只落位,不发事件、不加计数);`bury_card_40` 只留给主动埋葬。12-06 的修复③只处理了归因(回底 source=None),事件本身没拆。
- **状态(12-13)**:✅ 已落地。新增 `settle_revealed_to_bottom_40`,`run_combat_40` 改走它;`bury_card_40` 只剩主动埋葬一条路,且对牌堆外的卡(揭晓区)静默跳过 —— 与引擎 `_combinedDeck.Contains` 检查一致。

### A2 每卡每时机每回合硬门

- **现状**:sim 给每张卡的每个触发时机(revealed / buried / awaken / enhanced / on_events)放了「每回合一次」硬门(`register_card_triggers_40` 的 `gated`,`:2503-2550`,洗牌时清空 `:716`)。引擎没有这道门:唯一的循环守卫是链守卫(同卡同效果组件每个「链代」一次),而链代在**每次揭晓后重置**(`CombatManager.cs:910/:944` → `EffectChainManager.ResetGenerationGuards`,`:288-301`)。台账 E5 把「每张卡每回合触发一次(除非被打扰)」这句节奏陈述写成了硬门。
- **影响**:被复活/置顶后同一回合二次揭晓的卡,引擎里揭晓效果**再触发一次**,sim 里被吞掉。强化反应同理:引擎在每次揭晓的级联内可触发一次、跨揭晓可重复;sim 每回合只一次(蛊王 SNOWBALL、渴血者 COMBO_STARTER)。
- **量级**(§8.2):去掉揭晓门后,被复活的实体伤害明显上升(招魂者 GRAVE_GIANT 65 → 92、刺人 TWIN_STRIKER 25 → 51;复活轴 雪糕筒人 UNDYING_WARRIOR 88 → 123、带角面具 ELITE_REVIVER 42 → 67)。

**回合次数限制核实(12-13,用户要求)**:

- 引擎侧全量:生产代码里带 "PerRound" 的限制器只有两个 —— `ReviveEffect.oncePerRound`(按**组件实例**计,`:57-83`)和 `CombatBudgetGuard.maxRevealsPerRound`(预算,见 A5)。`ThisRound` 系列都是「本回合」数值修正,不是次数限制。卡面带「每回合 N 次」的正好是下面 14 张,EditMode `ReviveOncePerRoundPrefabTests` 逐张锁死。

| 卡 | 门限 | 挂载时机 |
|---|---|---|
| 安全检测员 BEAST_REVIVER | 1 | 揭晓 |
| 带角面具 ELITE_REVIVER | 1 | 揭晓 |
| 一盒手指 GRAVE_HEXER | 1 | 揭晓 |
| 牧羊人 RIFT_SHEPHERD | 1 | 揭晓 |
| 活动衣橱 SPIRIT_CALLER | 2 | 揭晓 |
| 窒息 CURSE_SUMMONER | 1 | 揭晓(只有「复活 1 友方」那个组件) |
| 地下室怪物 KINGSLAYER | 1 | 揭晓 |
| 响应复活 RELIC_CURSE_REVIVAL | 3 | 敌方诅咒揭晓时 |
| 见证人 REVIVE_SUMMONER | 1 | 揭晓 |
| 监视者 RIFT_REVIVER | 2 | 揭晓(门同时是容器费用) |
| 小型复活 SOUL_TRADER | 1 | 揭晓 |
| 高等复活 DUO_REVIVER | 1 | 揭晓 |
| 大量复活 MASS_REVIVER | 1 | 揭晓 |
| 多重复活 NECROMANCER | 1 | 揭晓(只有「复活 1 友方」;「苏醒:复活 1 友方」那个组件无门) |

- 无门的复活(引擎里二次揭晓就再复活,这正是 A2 的差异来源):强行开启的门 CURSE_GARDENER、门的邀请 CURSE_REVIVER、窒息的「复活 1 敌方诅咒」、伞菇人 DEATHBED_PORTER(遗言)、内心的黑暗 DOOM_HERALD、蘑菇人 FINAL_ESCORT(回合结束,靠 armed 标志)、狂乱复活 FLURRY_REVIVER、信徒的变形 RIFT_MEDIUM(苏醒)、散发香气的电梯 FUNERAL_WILL(遗言延迟复活)、多重复活的苏醒半;自复活 4 张:蘑菇小手 SOLDIER_SKELETON_4.0、蘑菇狂人 REVIVING_STRIKER、雪糕筒人 UNDYING_WARRIOR、噬咒兽 CURSE_THIRST_BEAST_4.0。
- sim 侧:这 14 张在 `REVIVE_ONCE_PER_ROUND`(`:117-123`)里逐张一致,限制实现在 `verb_revive` 入口的 `revive_gate_open`(`:996-1026`),与硬门 `round_triggered` 完全独立。**去硬门不碰它。**
- 实测(§8.4):同时打上 A1 补丁、去掉揭晓硬门,六个轴各 400 场,合计 15,770 次成功的受限复活批次,单卡单回合超门限的次数为 **0**。
- 去硬门后受限复活卡的二次揭晓:攻击等其它子句照常触发,复活子句落空 —— 与引擎一致(引擎里那个容器仍计一次触发,见 B2)。
- 结论:去硬门对「带回合次数限制的效果」是安全的。需要同批修的只有 A8(门要按组件而不是按卡)。

- **修法**:去掉 `round_triggered` 硬门,改为镜像引擎三道守卫 —— 链守卫(已有)+ 复活门(已有,按 A8 改成按组件)+ A5 的预算守卫;链守卫本身要补 A9 / A10 两条引擎语义。去门后链活动变多:2400 场里 5 场被判为发散(10-06 同口径检查里发散全部是触到 3000 揭晓上限;本次未逐场核对原因;引擎会在 1500 揭晓处判强制平局),所以**必须与 A5 一起落**。
- **状态(12-13)**:✅ 已落地(Step 2,§8.13)。`round_triggered` 与 `gated` 包装删除,handler 直接订阅;「每代一次」由 `EventBus40.fire` 的链守卫负责(键 =(卡 id, handler),最外层分发返回时清零)。触发遗言改走私有事件 `me_buried`,只受链守卫约束。复活门没动(A8 仍在第 3 步)。落地后 8 批 × 2000 场零异常。
- **A2 落地后的一处行为变化**:噬咒兽 CURSE_THIRST_BEAST_4.0 的「自己揭晓时攻击」和「敌方诅咒揭晓时复活自身」是两个挂载。旧门让它们共用一个回合键、互相挤占(同一回合里先触发的把另一个挡掉);现在各走各的,与引擎的两个容器各一份守卫一致。

### A3 埋葬目标池含墓区 + 可埋自己

- **现状**:sim 的 `deck_pool_40`(`:936-941`)= 整副牌(含墓区)+ 揭晓区的源卡。引擎 `BuryEffect` 的所有池入口(legacy 与 CardSelector 两条路径)都只取**起始卡以上的活跃区牌**(`BuryEffect.cs:115/:136/:203/:218/:239/:260/:295`,选择器基类 `:380-389`);池源只有 `combinedDeckZone`,揭晓区的卡不在牌堆里,选不到;`excludeSelf` 默认 true(`:16`),4.0 池内带埋葬接线的 prefab 全部是 1。
- **范围界定**:4.0 池内没有任何一张卡启用 `useTargetSelector`,10-06 的 CardSelector 接入对现有卡零行为变化,sim 只需对 legacy 语义。强化池口径 sim 是对的(引擎 `CollectFriendlyCards` 确实是全牌堆 + 揭晓区含自身,`StatusEffectGiverEffect.cs:88-114`)—— **要拆的是埋葬池,不是整个 `deck_pool_40`**。
- **影响一(选取被浪费)**:池里混入墓区卡,选中后 `bury_card_40` no-op,实际埋葬少于引擎,遗言与「友方被埋葬」反应欠触发。走 `verb_bury_targets` 的 handler 全中:吊饰 GRAVE_FIST、胶带 GRAVE_PUNCH_4.0、电话机 SACRIFICIAL_SPIRIT、洗衣机众 AWAKENED_REAPER、阁楼怪物 GRAVE_TOGETHER_4.0、小型复活 SOUL_TRADER、转角的邀请 EULOGIST、无法安眠的夜晚 GRAVE_PUPPETEER(兜底分支)、手术 RIFT_GUIDE_4.0、沉没 RELIC_CURSE_GRAVE、继承者 DECIMATION、堆积的死亡通知 GRAVE_MILLER。
- **影响二(可埋自己)**:源卡在揭晓区被追加进池,埋己方的调用都能选中自己 —— 上列己方侧调用,加 蜕皮 SACRIFICE_WEAKEST(自身攻 0,几乎总被「最低攻」选中;引擎要求 `GetAttack() > 0` 且选不到揭晓区卡,`:169-175`)与 转化者 MASS_SACRIFICE。
- **影响三(转化者)**:sim 对池内每张无条件生成 1 信徒(`:2427-2432`);引擎先埋完、按 `lastSuccessfulBuryCount` 一次生成(`MassSacrificeEffect.cs:23-27`)。即结算页方案 §6 第 8 条。
- **另**:火刑柱→地下室怪物 KINGSLAYER 的最高攻选择器池同样含墓区(`:1973`),引擎只在活跃区选(`BuryEffect.cs:159-166`)。
- **不受影响**:掘墓人 GRAVE_DREDGER、散发香气的电梯、切割的小丑、额外的关心、死亡通知(BuryNextX 走 `verb_bury_deck_top`,已是活跃区);黑弥撒 RIFT_HATCHERY(BurySelf)。
- **修法**:新增 `live_pool_40`(index > start_card_index,不含揭晓区卡),埋葬族与 min/max 选择器改用;`deck_pool_40` 留给强化族;转化者改成「先埋后按实际数生成」。
- **状态(12-13)**:✅ 已落地,并比原方案多修了五处(都是落地时逐个读 `BuryEffect` / `MassSacrificeEffect` / `AttackGiverEffect` 与 prefab 接线查出来的):
	- 批量埋葬先全部移动、再按列表顺序发事件(`bury_batch_40`,对应 `BuryChosenCards` 第 1 步 → 第 3 步);原实现逐张「移动 + 发事件」,被埋卡的遗言会看到搬了一半的批次。
	- `BuryNextXCards`(埋卡组顶)按引擎行走规则重写:先走完再整批埋;墓区的源不能挖墓;牌堆内的源从自己下方往下走(对局里的调用者都是揭晓区或被动源,等于卡组顶)。
	- **埋葬计数器口径**:水下的异动 RELIC_TALLY 读的是「埋葬方本回合埋了几张友方」(`creaturesBuriedBy*ThisRoundRef`,所有卡型),sim 原来只数生物、还按被埋方记 —— 敌方埋葬会给它 +1、埋现象不给它 +1。继承者 DECIMATION 读的是「本侧本回合被埋几张」(`owner/enemyCardsBuriedCountRef`),口径原是对的,但被回底灌满,等于几乎从不埋。两个字段改名为 `friendly_buried_by_this_round` / `cards_buried_this_round` 并按引擎记。
	- 蜕皮 SACRIFICE_WEAKEST:§6 的未核实项已查清 —— 两个容器两个池(§6)。阁楼怪物 GRAVE_TOGETHER_4.0 的敌方埋葬在 sim 里漏写成 1 张(prefab 是 `BuryTheirCards(2)`),已补。剜心祭 GRAVE_PUNCH_4.0 的容器顺序在 sim 里是「埋葬 → 攻击」,接线是「攻击 → 埋葬」,已对齐(其余多调用卡与接线一致)。
	- 最低 / 最高攻选择器:`BuryCardWithMinAttack` 只在攻击力 > 0 的牌里选、并列随机(原 sim 会选到 0 攻的现象,通常是自己)。

### A4 伤害与 HP 不封顶

- **现状**:sim `state.hp[target] -= total_per_hit` 不封顶(`:797-799`),统计直接累加 `p['total']`。引擎 HP 钳 0,统计记 `actualHpLoss`(护盾吸收与过杀都不计,`HPAlterEffect.cs:530-558`)。
- **影响**:最后一击的伤害与 HP 轨迹终点偏大(演示场 B 侧终值 −6、敌方掉血 56 > 上限 50)。「伤害 / 自伤」两组图和 HP 折线都对不上结算页。
- **修法**:HP 钳 0;伤害统计与 `damage_dealt` 台账都记实际掉血(守恒检查仍然成立)。
- **状态(12-16)**:✅ 已落地并提交(Step 4 收尾,§8.16)。`resolve_attack_40` 每段把 HP 钳在 0,事件多带一个 `actual` 字段(本段实际掉血;血契转化段为 0),`damage_dealt` 与 `CombatStats.dmg` 记 `actual`,`total` 仍是名义值;回放工具 `dmg_by` / `r_dmg` / `r_dmg_self` 同步改读 `actual`。量级:16000 场**零改判**(没有规则读负血);A4 单独把伤害台账从 1345496 降到 1234386,少 8.3%(全是过杀);改之前 16000 场里有 12310 场终局 HP 为负,最低 −952。

### A5 预算、终局口径与 sim 自身的不终止点

- **预算口径**:sim = 总揭晓 3000 上限(超出即 `_trip`,该场标 unhealthy 后**丢弃**)+ 40 回合上限(到了按剩余 HP 高者判胜,`winner_of_40:2801-2815`)+ 无单回合上限。引擎 = 单回合 200 揭晓(超出后本回合跳过揭晓效果)+ 总揭晓 1500 / 60 回合(强制终局,记**强制平局**;`CombatBudgetGuard.cs:83-87`、`CombatManager.cs:1268-1275`)。
- **影响**:sim 把引擎会判平局的场直接丢出样本(uniform 轴约 0.2%,两卡枚举里 7.5%),又把一部分引擎会继续打的场按 HP 判了胜负 → 胜率分母与数值都有偏。
- **sim 自身的不终止点(12-13 新发现)**:传教徒 SWARM_QUEEN「每有 1 攻击力,生成 1 信徒」按攻击力逐张循环生成(`_swarm_queen_reveal:2364-2372`)。攻击力被诅咒环推大后就是事实上的死循环:均匀轴种子 `a8` 第 58 场,第 8 回合双方诅咒攻击力 2170 万 / 945 万,传教徒被揭晓时攻击力 444 万,要求生成 4,443,074 个信徒(§8.8)。**现有 sim、未打任何补丁**即可复现,单核跑满不返回。10-06 的导出没撞上只是种子运气。
- **修法**:(a) 镜像三个阈值与两种处置,`diverged` 只留给 sim 自身异常;(b) 加操作预算:单次生成 / 单次批量数值超过上限(建议 2 万)或单场操作数超限 → `_trip('blowout')` 并立即结束该场,按引擎口径记为强制平局,不参与排行榜。引擎侧这类场由 Infinity Gate 在发牌前拦掉,战斗内没有对应的数量上限,所以 sim 只需要「识别并终止」,不需要模拟到底。**(b) 要排在任何重导出之前。**
- **状态(12-13)**:✅ 已落地(Step 2,§8.13)。
- **A5 · (a) 阈值与处置**:三个阈值与两种处置照引擎:常量 `MAX_REVEALS_PER_ROUND_40 = 200` / `MAX_TOTAL_REVEALS_40 = 1500` / `MAX_ROUNDS_40 = 60`(引擎回合序号 = `round_num`;这一条是 12-14 更正后的口径,见下方)。每回合上限只跳过效果;两个全局上限判**强制平局**(`state.forced_draw` 记原因,`winner_of_40` 返回 None,HP 不动),这类场留在样本里,`run_batch_40` 的 `forced_draws` 单独计数。`diverged` 只剩 sim 自身异常。
- **A5 · (b) 跑飞闸**:`SPAWN_BLOWOUT_40 = 20000`:单次生成超过剩余额度、或累计已到上限 → 停战并置 `divergence`,批量统计里整场剔除。§8.8 记的那一类场现在走这条路 —— Step 2 对比里被停下的那一场见 A17(已撤回:根因是 sim 的 A18 缺陷,不是引擎里的环)。
- **A5 · 复核时改掉两处**(任务书写错,子代理照做):起始卡的揭晓也计入累计数(`RevealNextCardCore:1059-1067` 对每张卡先计数再通知守卫);牌库只剩起始卡时不是「未决」—— 引擎每回合再翻一次起始卡,直到回合上限判强制平局。原来的「按剩余 HP 比大小」回落(`winner_of_40`)在这批 16000 场里一次都没走到,现已不可达。
- **A5 · 落地后量级**:8 批 × 2000 场:强制平局 168 场(诅咒轴 125 场),跑飞闸 1 场(A17 记的那一场,已撤回 —— 根因是 A18);旧版的 16 场 3000 揭晓发散全部消失;最慢一场 10.18 秒 → 0.11 秒。第 3 步落地后同一批:强制平局 0 场,跑飞闸 0 场。
- **A5 · 12-14 更正(第 3 步复核时发现,已随第 3 步改正)**:第 2 步写回合口径时的前提错了 —— 以为第一个正式回合的引擎序号是 0。引擎里 `GatherDecks` 之后起始卡在成组牌堆的**最上面**(`CombatFlowTests`:「Start Card should be at top」),所以战斗的**第一次揭晓就是起始卡**,它的效果是开局洗牌(`roundNumRef` 0 → 1);第一个正式回合的序号是 1,第 k 个正式回合的序号就是 k,与 sim 的 `round_num` 相等(`ForcedConclusionSettleTests`:开局洗牌之后「the next reveal IS the automatic round-start reveal of round 1」)。连带三处:
- 回合上限:引擎在**第 `maxRounds` 个回合的第一次揭晓**就触发(`currentRound >= maxRounds`,默认 60 即打满 59 个回合);sim 原来写 `round_num - 1 >= max_rounds`,多放行一整轮。改为 `round_num >= max_rounds`。
- 开局那次起始卡揭晓计入累计揭晓数(`RevealNextCardCore` 对每次揭晓都先计数);sim 原来没数,累计上限与「正好第 40 次」的疲劳触发都晚一次。改为驱动器开头先计 1 次。
- 回合疲劳的触发公式见 A16。
- 影响面:16000 场里没有一场打到第 60 回合或 1500 次揭晓,所以这一处更正不改变本批任何一场的胜负;它改变的是「真打到上限时谁被判强制平局」和疲劳的时点(后者已计入 A16 的量级)。

### A6 屏蔽攻击卡(旧 3.5,范围已定)

- **现状**:引擎 11-26 起,`IgnoresAttackBuffs` 卡(动态解析器 / 夺攻快照 / 诅咒覆盖)的强化写入是 no-op,成长账本恒 0(`CardScript.cs:300-301`、`:429-439`、`EffectScript.cs:188-192`),因此也进不了「被强化过的」复活池。4.0 池内命中 4 张:人头人 CURSE_EATER、招魂者 GRAVE_GIANT、模仿者 MIMIC_BLADE(挂 `AttackResolverSource`)、邀请的小丑 GRAVE_ROBBER(`GraveRobberEffect.cs:23` 夺攻快照);12-16 A22 接入爬行人 REANIMATOR 后为 5 张。sim 的 `verb_set_attack`(`:1088-1093`)把差值吸进 `enhance_total`,强化照加、`is_enhanced` 可为真。
- **影响**:强化/被强化统计多记(引擎不记 no-op)、再整合 WEAPON_SPIRIT_4.0「友方被强化时」被多余触发、带角面具的复活池构成不同。范围小。
- **修法**:`Card40` 加 masked 标记;masked 时 `give_enhance_40` 不写账本、不发事件。
- **状态(12-16)**:✅ 已完成并提交(Step 4 收尾,§8.16),主体与补件均已落地。
	- `attack_masked_40(state, card)` = `CardScript.IgnoresAttackBuffs`:夺攻快照(`attack_snapshot`)、挂 `AttackResolverSource` 的卡(运行时读 prefab:`ATTACK_RESOLVER_CARDS_40` = 人头人 / 招魂者 / 模仿者 / 爬行人)、被沉没 RELIC_GRAVE_CURSE 覆盖的诅咒。命中后:`give_enhance_40` 直接返回(不写账本、不发事件);`verb_enhance` / 最小攻授予 / 落寞小丑快速路径 /「所有实体本回合 −N」全部跳过。
	- `verb_set_attack`(把差值吸进 `enhance_total`)删除:解析器卡改存 `resolved_atk`(最新一次解析值,不进账本;补件后由 `attack_now_40` 对任何读取者实时求值);邀请的小丑改 `verb_hold_attack_40`(快照 + 清掉成长与本回合两个账本,之后被屏蔽)。
	- 顺带修掉两个顺序错:人头人原来「先攻击、后存值」,打的是上一次揭晓剩下的值;现在读值在攻击之前。
	- 直接读数(16000 场,修之前):271038 次强化里 4736 次落在三张解析器卡上(人头人 2493 / 招魂者 1131 / 模仿者 1112),另有 1899 次落在爬行人、1038 次落在揭晓后的邀请的小丑;「所有实体本回合 −N」落到解析器卡上 3061 次。引擎里这些全是 no-op。
- **补件(12-16 已完成)**:引擎里解析器卡的 `GetAttack()` 对任何读它的卡都是实时的(`AttackResolverSource` 每次调用重算;最高 / 最低攻选择器 `CardScript.FindCardWithExtremeAttack`、复活排序 `ReviveSortBy.MaxAttack`、夺攻快照 `revived.GetAttack()` 全走它)。sim 新增 `attack_now_40(state, card, _resolving=None, _cache=None)`:人头人 = 敌方诅咒攻击力之和,招魂者 = 墓地友方数,模仿者 = 同侧其它卡的最高攻(不含自己),爬行人 = 本回合复活友方数,其余卡 = `Card40.atk`;11 处读取点(四张解析器卡自己的 handler、攻击结算、邀请的小丑的选牌与快照、最高 / 最低攻埋葬动词、送终人 / 报丧人的复活选牌、引魂幡的置顶选牌)全部改读它;模仿者选牌改为纯 max、不消耗随机数。同一次最外层求值内按 `id(card)` 缓存结果,重入时退回该卡普通的 `printed_atk + enhance_total + atk_mod_round` 读法,离开即丢弃缓存,不跨读取复用;最新结果仍写回 `resolved_atk`。这把 12×模仿者的阶乘级展开降为每轮至多每卡一次,压力自检 0.49 秒跑完。`RULE_ATTACK_UNWIRED_40` 已删除,自检断言 `ATTACK_RESOLVER_CARDS_40` 实读 prefab 的四张卡。

### A7 触发顺序(旧 3.4,diff 已做)

- **现状**:`CardTriggerOrderConfig.asset` 只配了 2 张 —— 禁药 RELIC_TRAINER(order 10)、计划者 RELIC_WHITE_BANNER(order 20)。另有常驻规则:`GameEvent.Raise` 按监听器注册的**逆序**触发(后实例化的卡先触发,`CardTriggerOrderManager.cs` 头注释);sim 按注册正序派发(`EventBus40.fire`,`:374-406`)。
- **影响**:只在多张同侧被动/反应卡监听同一事件时顺序不同 → RNG 消耗序列不同。对结果影响小,对严格复刻有影响。
- **修法**:派发前给监听表排序 —— 配置卡按 triggerOrder 升序在前,其余按注册逆序。十几行。
- **状态(12-16)**:✅ 已落地并提交(Step 4 收尾,§8.16),做法与原设想不同(原设想「配置卡在前」不成立):引擎的配置只决定**实例化顺序** —— 未配置的卡按牌组顺序先实例化,配置卡在后、`triggerOrder` 大的先(`CardTriggerOrderManager.cs:66-73`),而 `GameEvent.Raise` 是逆序触发,所以小的 `triggerOrder` 先触发。sim:`register_card_triggers_40` 按「本方 → 对方」、每方按 `engine_instantiation_order_40` 登记并记下登记序号 `reg_seq`;`EventBus40._dispatch_order_40` 每次派发排一次 —— 目标卡自己的 `RaiseSpecific` 条目最先(组件顺序),其次跨卡条目按登记序号新的在前,探针最后。配置卡表运行时读 `CardTriggerOrderConfig.asset`(`TRIGGER_ORDER_40`,现只有禁药 10 / 计划制定 20;GameScene 已接线)。量级:16000 场改判 425 场(2.66%;埋葬轴 5.65%、诅咒轴 5.0%)。

### A8 复活门按卡而不是按组件(接线已查清)

- **现状**:引擎复活门是 **ReviveEffect 组件实例**级(`_oncePerRoundSuccesses` 是实例字段,`ReviveEffect.cs:61-62`);sim 是**卡**级(`REVIVE_ONCE_PER_ROUND:117-123` + `verb_revive:1015`)。两张一卡双复活组件的卡会错:
	- 窒息 CURSE_SUMMONER:两个容器都挂揭晓 —— 「复活 1 友方」(门 1)+「复活 1 敌方诅咒」(无门)。sim 第一个成功后扣掉唯一的卡级充能,第二个直接失效(`_curse_summoner_reveal:2131-2133`)。
	- 多重复活 NECROMANCER:「复活 1 友方」挂揭晓(门 1);「苏醒:复活 1 友方」挂苏醒(无门)。sim 两个时机共用一个 handler 和一个卡级充能(`:1761-1762`),先触发的把后面的挡掉。
- **量级**(§8.6):现有 sim、诅咒轴 600 场,窒息作为复活来源:友方 1383 次、敌方诅咒 29 次;同样写「复活 1 敌方诅咒」且只有一个组件的 门的邀请 / 强行开启的门 是 557 / 767 次。窒息的敌方诅咒复活只有在友方复活落空(空坟)时才轮得到,约为应有量的一成以下。
- **修法**:门键从 cid 改成 (卡, 组件槽);`oncePerRound` 按 prefab 组件读取,不再维护手写表。
- **状态(12-16)**:✅ 已落地并提交(Step 4 收尾,§8.16)。`REVIVE_COMPONENTS_40[cid] = {子物体名: oncePerRound}` 运行时读三个稀有度目录的 prefab(27 张卡带复活组件,14 张带门;同一子物体下有两个复活组件会直接报错);`verb_revive(..., slot=)` 用子物体名指明组件,单组件卡自动推断,写错槽名或歧义卡会 `_trip` 而不是静默开门;窒息与多重复活各自拆成两个 handler。手写表 `REVIVE_ONCE_PER_ROUND` 删除(14 张卡的值与 prefab 一致)。量级:16000 场改判 612 场(3.83%;苏醒轴 9.4%、复活轴 6.15%、诅咒轴 8.65%);B→V6 窒息作为复活来源:友方 6419 → 5952、敌方诅咒 48 → 2651(改之前敌方诅咒复活几乎只在友方复活落空时才轮到);多重复活苏醒侧 10638 → 13287。

### A9 攻击分段作用域未镜像(12-13 新增)

- **现状**:引擎每一段攻击开自己的链作用域,段结束时把这一段里触发的反应从守卫历史里摘掉,下一段可以再次触发(`EffectChainManager.BeginAttackSegmentScope / EndAttackSegmentScope`,`:316-358`,含 `RemoveGenerationGuardEntry`)。sim 的 `resolve_attack_40` 每段发一次 `attack` 事件,但都在同一个 root 派发树里,链守卫从第二段起把反应拦掉。sim 自检只断言「攻击事件每段发一次」(`selftest_triggers_40` 第 7 项),没有断言反应每段触发;handler 注释写的「每段触发」在实际对局里不成立。
- **影响**:监听「友方攻击时」的 3 张被动 —— 以血布道 RELIC_HIVE、饲咒 RELIC_ATTACK_HEX、额外的关心 RELIC_ATTACK_BURIAL —— 对 xN 攻击只触发一次。隔离探针(§8.5):x2 攻击下以血布道生成 1 个信徒(引擎 2),饲咒强化 1 次(引擎 2),x4 攻击下仍只 1 次。
- **量级**(§8.5):6000 场/轴,三张被动都在噪声内(额外的关心在遗言轴 / 苏醒轴 +3 / +6 个百分点,约 1-2 个标准误,均匀轴持平)。修正的必要性在于正确性,不在于量级。
- **修法**:`EventBus40.fire` 对 `attack` 事件镜像段作用域 —— 派发结束后把本次派发期间加入的守卫键移除。
- **状态(12-13)**:✅ 已落地(Step 2)。`attack` 事件分发前记下守卫快照,返回后 `chain_guard &= 快照`;嵌套的攻击事件各记各的快照,所以不会误删外层已有的条目。`selftest_triggers_40` 第 9 节断言反应每段各触发一次(把 HEAD 的 `fire` 装回去,该节失败,报「每段信徒数:1」)。

### A10 按目标批量上下文未镜像(12-13 新增)

- **现状**:引擎有 4 个容器带 `batchContextSource`,守卫按「不同的上下文卡」放行,即一次批量里每张不同的被埋/被复活/被强化/被放逐的卡各触发一次(`EffectChainManager.EffectCanBeInvoked`,`:152-203`;prefab:`batchContextSource: 1-4`):挣扎 DEATHBED_GRANT(被埋葬)、真菌爆发 RELIC_DEATH_KNELL(被复活)、再整合 WEAPON_SPIRIT_4.0(被强化)、火人 EXILE_BERSERKER(被放逐)。sim 这 4 张都是普通 `passive_events`,链守卫键只有 (卡, handler),一个 root 内只触发一次。
- **影响**:一次批量涉及 ≥2 张不同卡时 sim 少触发。挣扎最典型:继承者埋 4 张友方实体,引擎每张各攻击一次,sim 只有第一张攻击。
- **量级**(§8.5):6000 场/轴,挣扎 +5 / +6 / +9 个百分点(三轴同向,约 2-3.5 个标准误);其余三张在噪声内(火人在引擎里也只是靠这个容器计数,sim 用状态计数器,行为等价,只影响 B2 的触发数)。
- **修法**:这 4 个条目的守卫键加上下文卡(`payload['card']`)。
- **状态(12-13)**:✅ 已落地(Step 2)。`_TriggerEntry` / `subscribe_trigger` 加 `per_target`,守卫键多带 `payload['card'].id`。挣扎(被埋葬)、真菌爆发(被复活)、再整合(被强化)三个条目按此注册;火人仍走状态计数器,行为等价,没有改。

### A11 手术的费用没有镜像(12-13 新增)

- **现状**:手术 RIFT_GUIDE_4.0 的容器带费用 `CheckCost_HasOwnCardOfType(1)`(`:354-380`):牌堆里没有己方信徒时**整个容器不执行**,放逐和埋葬都不发生,也不计触发。sim 的 `_rift_guide_reveal`(`:2076-2082`)没有信徒时照常埋 2 张(`_rift_reviver_reveal` 倒是镜像了)。
- **修法**:无信徒 → 整个 handler 返回;B2 的计数同步。
- **状态(12-13)**:✅ 已落地。没有己方信徒时整个 handler 返回,放逐与埋葬都不发生。

### A12 衍生物被当成「现象」(12-13 新增)

- **现状**:引擎里信徒 RIFT 和诅咒 JU_ON 都是 `CardType.Token`,是实体、现象之外的第三类;「现象」过滤 = `cardType == None`,不含衍生物(`ReviveEffect.cs:124-131`、`BuryEffect.PassesCreatureFilter:146-152`)。sim 里 RIFT 被造成 `card_type=0`(`build_card40:475-476`),JU_ON 是 2;`pred_non_creature` 的定义是 `card_type != 实体`(`:918-919`),两种衍生物都通过。09-14 的实体/现象拆分在 sim 里只改了措辞。
- **影响**:4 张 handler —— 活动衣橱 SPIRIT_CALLER(复活 1 友方现象)、监视者 RIFT_REVIVER(复活 2 友方现象)、伞菇人 DEATHBED_PORTER(遗言:复活 1 友方现象)在 sim 里可以把信徒当现象复活;手术(埋 2 敌方现象)在 sim 里可以埋敌方的诅咒。引擎都不行。
- **量级**(§8.7):3000 场/轴,直接影响几个百分点、方向不一(复活轴 伞菇人 +8、侍徒 −6;均匀轴 信徒的变形 −9);信徒轴整体变化不大。
- **修法**:RIFT 的 `card_type` 改 2;`pred_non_creature` 改成 `card_type == 0`;核对 4 个 handler。
- **状态(12-13)**:✅ 已落地。`CARD_TYPE_TOKEN = 2`,RIFT / JU_ON 都按 Token 建;`pred_non_creature` 更名 `pred_phenomenon`(`card_type == 0`);4 个 handler 核对无误。另:`pred_curse` 改为按 `JU_ON` 身份判断(三个「复活 1 敌方诅咒」的 prefab 都是 `typeIDFilter: JU_ON`)。

### A13 同一张卡上多个监听器的先后(12-13 Step 1 新增;同日 Play 探针定案:不是缺口)

- **现状**:4.0 池有 16 张卡把两个容器挂成同一张卡上的两个 `GameEventListener` 组件(同一个事件),而不是用一个监听器串行调用:收蛊人 CURSE_REVIVER、带角面具 ELITE_REVIVER、一盒手指 GRAVE_HEXER、信仰增殖 RIFT_ACOLYTE、强行开启的门 CURSE_GARDENER、窒息 CURSE_SUMMONER、伞菇人 DEATHBED_PORTER(遗言上两个)、地下室怪物 KINGSLAYER、蜕皮 SACRIFICE_WEAKEST、继承者 DECIMATION、切割的小丑 MILLBLADE、圣骸 RIFT_REAPER、唱诗班 SWARM_CURSER、传教徒 SWARM_QUEEN、COMBO_GRANTER、HEXBLADE。rev.4 写的是 14 张,漏了最后两张(探针当天全量重扫 117 个 prefab 补上)。16 张全部挂在 `OnMeRevealed`(15 张)或 `OnMeBuried`(伞菇人)上;全池没有任何卡把两个监听器挂在同一个 `Raise()` 类事件上。
- **定案(12-13 Play 探针,§8.12)**:引擎有两条触发路径。`Raise()` / `RaiseOwner()` / `RaiseOpponent()` 逆着注册顺序触发(`GameEvent.cs:58-86`);`RaiseSpecific(target)` 按 `GetComponentsInChildren` 的正序触发(`GameEvent.cs:88-98`)。`OnMeRevealed` / `OnMeBuried` / `OnMeRevived` 全部走 `RaiseSpecific`(`CombatManager.cs:1092`、`BuryEffect.cs:664`、`ReviveEffect.cs:387`),所以**同一张卡上的多个监听器按组件顺序触发,先挂的先触发**。
- **对 sim 的影响**:没有。16 张卡的组件顺序与卡面文字顺序一致,sim 的 handler 也按卡面顺序写(逐张对照表见 §8.12),不需要改任何 handler。
- **圣骸不是引擎侧的问题**:探针里 3 个信徒 + 1 个友方实体,揭晓后信徒全部放逐、计数 0 → 3、实体攻击 1 → 4 —— 先放逐后强化,强化数等于自己这次放逐的信徒数,与卡面一致。rev.4 里「逆序触发 → 强化不含自己放逐的信徒」是我按 `Raise()` 的逆序规则推的,推错了:漏看了 `OnMeRevealed` 走的是 `RaiseSpecific`。Step 1 没有按那个推断改过任何 handler,代码无需回退;sim 里指向本条的三处注释已改成定案后的说法(只改注释)。
- **仍然要修的是另一件事**:圣骸的强化次数读的是回合累计计数,不是「自己这次放逐了几个」,见 A14。

### A14 圣骸的强化数读回合累计计数(12-13 A13 探针当天核对计数器来源时新增)

- **现状**:引擎里圣骸 RIFT_REAPER 的「按放逐数强化」调用 `AttackGiverEffect.GiveAttackToXFriendly_BasedOnIntSO()`(`:213`),强化次数 = `FriendlyExiledBy{Owner,Enemy}ThisRoundRef.value`。这个计数在 `ExileEffect.ExileChosenCards`(`:328-440`,自放逐计数在 `:383` / `:389`)里对**每一张被己方放逐的己方卡**加 1,而 `ExileSelf`(`:42`)走的是同一个方法 —— 信徒自己揭晓时的「放逐自身」、别的卡的自放逐都算进去;回合开始时清零(`CombatManager.HandleNewRoundStart`,`CombatManager.cs:1223`)。所以圣骸的强化次数 = 本回合至今己方自放逐的总数(含在它之前自放逐的信徒)+ 它自己这次放逐的全部信徒。
- **sim 的做法**:`_rift_reaper_reveal`(`:2592`)只按「这次放逐了几个信徒」强化,逐个「放逐 → 强化 1」交错。同一回合里圣骸之前已经有信徒自放逐时,sim 少强化。
- **量级**:未测。与出牌顺序强相关(圣骸在一回合里越靠后被揭晓越强),预计信徒轴上的圣骸被低估。
- **修法**:sim 已有同一个计数器 `state.exiled_friendly_this_round`(`exile_card_40` 对每次放逐加 1,回合开始清零,狂信徒已在读)。圣骸改成「先放逐全部信徒,再按这个计数器的当前值强化 N 次友方实体」,不再逐个交错。
- **状态(12-13)**:✅ 已落地(并入 Step 2)。`_rift_reaper_reveal` 先放逐全部信徒,再读 `state.exiled_friendly_this_round[owner]` 的当前值,强化 N 次友方实体。`selftest_verbs_40` 加了两节:同回合此前已有 2 张友方卡自放逐时,圣骸放逐 3 个信徒 → 强化 5 次;没有信徒时也按此前计数强化 2 次。依据仍是源码,「此前已有自放逐」的情形没有做 Play 实测。

### A15 判死粒度:sim 等整轮打完才查 HP(12-13 Step 2 复核时新增;12-14 拍板先做)

- **现状**:`run_combat_40` 只在一整轮(整副牌翻完)结束时查一次 HP(`:3255`)。引擎在**每次揭晓之后、翻下一张之前**查(`CombatManager.RevealCards` 的确认分支,`:917-921`):有一方 ≤ 0 就结束战斗,不再翻后面的牌;双方同时 ≤ 0 才是自然平局(`CombatOutcomeResolver.Resolve`)。引擎自己的无头夹具也是每翻一张查一次(`RunBudgetSim.cs:208`)。
- **影响**:一方先死之后 sim 还把本轮剩下的牌翻完。后果有三:另一方在同一轮里也死了 → 假平局;死的一方在这一轮余下部分里照样触发效果 → 揭晓数、触发数、伤害统计多记;平局不进任何一方的胜率 → 胜率分母与数值都有偏。牌组越对称、伤害越高,假平局越多。
- **量级**(§8.13):Step 2 的工作区,10v10 HP50,8 批 × 2000 场,同一批对局用两种查法各跑一遍。16000 场里 **3611 场(22.6%)胜负改变**:sim 记的 3629 场平局按引擎规则只剩 18 场自然平局,其余 3611 场改判(1880 场 B 胜、1731 场 A 胜)。分轴平局数(改前 → 改后):均匀 401 → 2、复活 377 → 0、遗言 544 → 2、信徒 413 → 0、埋葬 288 → 13、诅咒 388 → 0、强化 696 → 1、苏醒 522 → 0。强化轴 35% 的对局是假平局。
- **修法**:把 HP 检查挪进内层循环 —— 每次揭晓落位(`settle_revealed_to_bottom_40`)之后查;有一方 ≤ 0 立即结束,双方都 ≤ 0 记自然平局。回合边界那次检查保留(没有卡时等于空操作)。补自检:一方在轮中死亡后,本轮余下的牌不再翻开。十几行。
- **边角**:引擎的检查点在「确认」上。回合开始事件造成致命伤害时,引擎仍会翻开新回合的第一张,到下一次确认才结束。当前池里挂在回合开始的三个 handler(黑弥撒生成、禁药强化、引魂幡置顶)都不改 HP,所以暂时没有差别;加新卡时要记得。
- **注意**:改完后所有胜率榜的数值都会明显变化(平局基本消失;双方同池的批次里,双方胜率合计回到接近 100%),10-06 归因三步与 Step 1 / Step 2 的前后对比数字都不能直接衔接。
- **状态(12-14)**:✅ 已落地(Step 3,§8.14)。`run_combat_40` 在每次揭晓落位之后查 HP。引擎是在「确认」时查,那一刻刚结算的卡还在揭晓区(`CombatManager.cs:917` 的检查先于 `:929` 的落底)—— 没有任何监听器观察得到这个差别,所以 sim 先落底再查。同一批 16000 场的平局从 3629 降到 11(不开疲劳)/ 14(开疲劳)。

### A16 生产疲劳未建模(12-13 Step 2 复核时新增;12-14 拍板先做;同日落地)

- **现状**:台账 E11 把疲劳记成「未建模(范围内无用例)」,但它是按计数触发的引擎规则,生产场景是开着的(`GameScene`:`fatigueRevealThreshold: 40`、`overtimeRoundThreshold: 5`、`fatigueAmount: 1`):
- **A16 · 按揭晓数**:累计揭晓数**正好到 40** 的那一次(`CheckFatigueByRevealCount`):双方各插入 1 张疲劳卡。每次揭晓都计数,**包括开局那次起始卡揭晓**(见 A5 的 12-14 更正)。
- **A16 · 按回合**:每次起始卡触发时回合序号先 +1,新序号 > 5 就再各插 1 张(`StartCardShuffleEffect:26-34`,在洗牌之前)—— 即**第 6 个正式回合起**每回合一次。(rev.6 写的「第 7 回合起」错了:当时按「第一个正式回合序号是 0」推的。)
- **A16 · 插入位置**:牌堆底(`AddCardInTheMiddleOfCombat` → `SpawnCardForPlayer(deckIndex: 0)`),在起始卡下方,所以当回合不再翻开 —— 第 40 次揭晓时插入的那张也要等下一次洗牌。
- **A16 · 疲劳卡** = `Assets/Prefabs/Cards/System/Fatigue.prefab`,`SYSTEM_FATIGUE` 坏兆:衍生物,`printedAttack: 1`,挂 `OnMeRevealed` → `AttackEffect.AttackSelf` → 对己方造成等于自身攻击力的伤害(攻击力 ≤ 0 时空操作);自伤攻击发 `onAnyCardAttacked`(12-15 拍板后也发 `onAnyFriendlyCardAttacked`,见 A18 的 12-15 注),不过 4.0 池里没有任何卡监听前者。
- **影响**(§8.13,落地前的只读计数):10v10 HP50 下 86.8% 的对局越过 40 次揭晓;3.9% 的对局打到回合序号 6 以后。落地后的实测影响比这个估计大得多:同一批对局开 / 关疲劳,**12.0% 的胜负改变**(§8.14)—— 判死改成每次揭晓之后,对局常常只差一两点伤害。
- **修法**:洗牌时按新回合序号插入疲劳卡;揭晓计数到 40 时插入;`SYSTEM_FATIGUE` 建 handler(自伤攻击,走攻击管道、发 `attack` 事件)。RNG 消耗序列会变,旧 digest 不可比。
- **状态(12-14)**:✅ 已落地(Step 3,§8.14)。常量 `FATIGUE_REVEAL_THRESHOLD_40 = 40` / `OVERTIME_ROUND_THRESHOLD_40 = 5` / `FATIGUE_AMOUNT_40 = 1`(0 = 关闭,是 sim 自己的约定;引擎里按回合的那条没有关闭值)。状态上多了三个阈值字段与 `fatigue_added` 计数;`_fatigue_cards_40` / `check_fatigue_by_reveals_40` 两个函数;触发点三处(每次揭晓计数之后、每个回合末的起始卡计数之后、洗牌之前);handler `_fatigue_reveal`。疲劳卡不走 `spawn_to_graveyard_40`:引擎的 `AddFatigueCards` 不调 `RegisterGeneratedCard`,也不发 `onFriendlyMinionAdded`(`isMinion: 0`),所以没有 `card_generated` 事件、不计入 `spawned_total`。回合上限打满时,引擎还会在最后一个回合之后做一次起始卡洗牌并再加一轮疲劳,但那些卡在下一回合的第一次揭晓前不会被翻开 —— sim 的驱动器不模拟这最后一次插入,只影响 `fatigue_added` 这个计数,不影响胜负。
- **疲劳卡会不会被强化类选中 —— 12-15 已查证并修改**(用户告知;改动在引擎与 sim 两侧,12-15 已提交 `60a48b69`,细目见 A19):「强化 N 友方实体」一类的卡按实体过滤,疲劳卡是衍生物,不在池内。原来会选中它的是两个「攻击力最低」入口(`AttackGiverEffect.GiveFriendlyCardWithMinAttack` 的 `GetAttack() > 0`、`BuryEffect` 的最小攻埋葬)—— 疲劳卡攻击力 1,是场上常常最低的那张。两处已改成实体过滤并允许 0 攻实体。实测(已提交的卡表数据,8 批 × 1000 场):只含第 3 步时疲劳伤害比疲劳揭晓多 4.2%(195 场对不上),加上这处修复后两者相等。
- **仍未核实**:`AddCardInTheMiddleOfCombat` 的 `triggerMinionEvent: belongsToSessionOwner` 只对本地玩家的疲劳卡为真 —— 是不是有意为之要问引擎侧。全部是静态读代码与 prefab,没有做 Play 实测。

### A17 「指数环组合」—— 已撤回(12-13 记为引擎侧问题,12-14 查明是 sim 的 A18 缺陷造成的假象)

- **撤回说明**:12-13 把 Step 2 对比里诅咒轴第 537 场(种子 `142329043`)的跑飞闸读成了「一个真的指数环,引擎会卡死」。这个结论错了,根因在 sim 自己身上。血契 `RELIC_BLOOD_PACT` 只把「对敌方玩家的攻击」转成强化敌方诅咒(`AttackEffect.AttackTimes`);诅咒 JU_ON 的自伤走 `AttackSelfTimes` → `DecreaseMyHp`,不经过转化(见 A18)。sim 却把自伤也转了 —— 诅咒越强,双方越死不了,数值在「生物攻击力 ↔ 诅咒攻击力」之间来回放大。按引擎规则,诅咒揭晓时烧的是它自己的持有者,这一场第 3 个回合就分出胜负。
- **定量证据**(§8.14):同一批 16000 场只修 A18(不改判死粒度、不加疲劳),HEAD 的 168 场强制平局降到 2 场,跑飞闸 1 场降到 0;诅咒轴平均回合 6.2 → 2.9,单场最多揭晓 1473 → 231,最慢一场 0.13 秒 → 0.01 秒。
- **当时记录的现场(留作记录,结论已作废)**:双方都带契约;B 方落寞小丑 CURSE_THIRST_SHAMAN_4.0 让友方生物 += 敌方诅咒攻击力,诅咒加深 DETERIORATION_4.0 让诅咒 +2 再 +攻击力/3;第 5 回合第 280 次揭晓,传教徒请求生成 12,582,332 个信徒,双方 HP 都还是满的 50。旧版(`92abaeab`)同一副牌组、同一个种子:7 回合 3001 次揭晓后撞 3000 上限。
- **§8.8 的现场**(均匀轴种子 `a8` 第 58 场)同样是双方带契约,**很可能同因**;那一场没有在修正后的 sim 里单独复现,不能断言。
- **对 sim 的意义**:A18 已落地(§8.14),这一类场不再出现 —— 16000 场零跑飞。
- **对引擎的意义**:没有证据表明引擎里存在会让客户端卡死的环;之前的「会卡死」是从 sim 的错误行为推出来的。要不要对这组牌(契约 × 落寞小丑 × 诅咒加深 × 蛊王 / 传教徒)另做一次引擎侧的无限判定,由用户决定;本清单不再把它列为待办。
- **状态(12-14)**:已撤回。同日上午「只留文档,由用户单独处理」是在撤回之前拍的板,作废。

### A18 自伤攻击走了普通攻击的管道(12-14 设计 A16 时新增;同日落地)

> **12-15 最终拍板：自伤也发。** 用户决定让三张攻击反应被动一起吃到自伤触发,引擎与 sim 均已改;下面 12-14 的「现状 / 修法 / 待拍板」保留为当时的推理记录。

- **现状**:只有两张卡对自己攻击 —— 诅咒 JU_ON 和疲劳卡,都挂 `AttackEffect.AttackSelf`。引擎里 `AttackSelfTimes` 直接调 `DecreaseMyHp()`,并且 `RaiseAttackEvents(isSelf: true)` 只发 `onAnyCardAttacked`,**不发** `onAnyFriendlyCardAttacked`。sim 的 `resolve_attack_40` 对自伤和普通攻击一视同仁,所以有两处错:
- 血契把诅咒的自伤也转成了「强化敌方诅咒」(源码注释 `AttackEffect.cs:50-53`:「self-damage (AttackSelfTimes -> DecreaseMyHp) is untouched」)。后果就是 A17 那一场:双方都不掉血,对局打不完。诅咒轴 32.4% 的对局因此改判。
- 自伤攻击照常发 `attack` 事件,监听「友方卡攻击时」的三张被动(以血布道 RELIC_HIVE、饲咒 RELIC_ATTACK_HEX、额外的关心 RELIC_ATTACK_BURIAL)对它也触发。引擎的规则是有意的(注释:「a friendly [attacker] attacking does not include self-damage, e.g. JU_ON burning itself」;EditMode `AttackEffectTests` 断言「Self-attack never raises onAnyFriendlyCardAttacked」,战旗不得被自伤触发)。**这段是 12-14 的旧规则;12-15 用户拍板改为也触发,见上方 12-15 注。**
- **修法**:`resolve_attack_40` 里标出 `is_self`,血契分支加 `and not is_self`,`attack` 事件载荷带 `self`;三张被动对 `self` 事件直接返回;`CombatStats._on_attack` 的血契跳过只针对非自伤(自伤是真伤害,要进伤害账本);`tools/outputs/_result_stats_replay.py` 的按边伤害监听同样处理。
- **量级**(§8.14):只修这一条就改判 10.1% 的对局(诅咒轴 32.4%、均匀轴 11.3%、信徒轴 10.9%),强制平局 168 → 2,跑飞闸 1 → 0。契约 RELIC_BLOOD_PACT 的胜率因此回落(诅咒轴 59.9% → 47.6%)—— 它原来的高分有一部分是 sim 替它挡掉的自伤。
- **待拍板 —— 引擎规则本身**:用户 12-14 问「自伤攻击应该也发友方卡攻击时的事件才合理对吧」。这是设计问题,不是配置错误:引擎现状是有意规则。实测把规则反过来(自伤也发)的影响:饲咒 RELIC_ATTACK_HEX 均匀轴 +3.3、诅咒轴 +3.7 个百分点(显著),以血布道 +1.6,额外的关心在均匀 / 复活 / 信徒轴分别 +1.5 / −1.9 / −1.5,其余在噪声内;批次胜负每 2000 场变动不超过 8 场。主会话的建议是保持现状:收益很小,而代价是惩罚(诅咒自伤)变成资源(白拿信徒和强化),还会重新引入「战旗被自伤触发」的问题。用户若决定改引擎,需要另行授权「修改代码」,改点是 `AttackEffect.RaiseAttackEvents` 去掉 `if (!isSelf)` 并同步那条 EditMode 断言;sim 侧把 `SELF_ATTACK_COUNTS_AS_FRIENDLY_40` 改为 `True` 即可,自检会自动切到新口径。
- **卡面描述(12-15)**:契约的描述已改为「被动:友方攻击敌方时不再造成伤害,而是强化等量敌方诅咒」(`25f227eb`,prefab / Notion / 文档已同步)。sim 的卡面文本是运行时读 prefab 的,不需要改。
- **状态(12-15 更新)**:✅ 已落地(Step 3,§8.14),12-15 提交。**同日用户拍板改为「自伤也发」**:`AttackEffect.RaiseAttackEvents()` 不再区分 `isSelf`(仍按攻击者阵营派发、每段一次);三张监听被动 RELIC_HIVE / RELIC_ATTACK_HEX / RELIC_ATTACK_BURIAL 全部吃到;`AttackEffectTests` 自伤断言改为「每段发两种事件 + 只到攻击者阵营」,并补三张真实 prefab 的接线回归;sim 开关 `SELF_ATTACK_COUNTS_AS_FRIENDLY_40 = True`,`selftest_triggers_40` 新增 9d/9e。血契的转化范围不变(自伤仍不被转化)。本轮未跑 Unity EditMode/Play(并行会话持有 editor claim);Python 新用例单独通过,整包 `--selftest-40` 仍被未提交卡表刷新导致的旧数值断言挡住(见二·十六)。同日卡表提交、sim 同步后五段全绿(rev.8,§8.15)。

### A19 两个「攻击力最低」入口会选中疲劳卡、排除 0 攻实体(12-14 已改,12-15 提交 `60a48b69`)

- **现状(改之前)**:`AttackGiverEffect.GiveFriendlyCardWithMinAttack`(禁药 / 替罪羔羊的强化半边)的池是 `GetAttack() > 0` 的友方卡;`BuryEffect` 的最小攻埋葬(替罪羔羊的埋葬半边)同样要求 `> 0`。两个问题:① 疲劳卡(衍生物,攻击力 1)会被强化半边选中,越强化越疼;② 攻击力 0 的实体(例如被弱化到 0、或本身 0 攻的实体)与卡面「攻击力最低友方实体」不符地被排除。
- **改法(引擎 + sim)**:`GiveFriendlyCardWithMinAttack` 的 `c.GetAttack() > 0` → `c.IsCreature`(保留 `!IgnoresAttackBuffs`);`BuryEffect` 两个入口去掉 `> 0`(选择器路径删 `spec.positiveAttackOnly`);`SACRIFICE_WEAKEST.prefab` 的 `creatureFilter`(顶层与嵌套两处)0 → 1。sim:`verb_bury_extreme_attack_40` 加 `creature_only`(只有替罪羔羊传 True);`verb_give_min_attack_40` 改成只选实体、不再要求 `atk > 0`;`_relic_trainer_round_start`(禁药)改调同一个动词 —— 引擎里禁药与替罪羔羊共用 `GiveFriendlyCardWithMinAttack`,池是整副牌堆加揭晓区卡(含墓区),原来的 handler 只在活跃区里选;自检加 0 攻实体的断言。
- **量级**(已提交的卡表数据,10v10 HP50,8 批 × 1000 场,同种子同牌组,只含第 3 步 → 加上本条):疲劳伤害 / 疲劳揭晓 1.042 → 1.000(对不上的场 195 → 0);胜负改动 297 场(3.7%)—— 强化轴 10.9%、埋葬轴 7.6%,其余各轴 0.9% ~ 2.7%。
- **状态(12-15)**:✅ 已提交 `60a48b69`(用户「a19提交」):`AttackGiverEffect.cs`、`BuryEffect.cs`、替罪羔羊 `SACRIFICE_WEAKEST.prefab`、sim 的 5 个差异块、`BuryStageSelectorTests.cs` 与 `Step5BatchBEngineTests.cs`。提交前离线编译 `Assembly-CSharp-Editor.csproj` 0 错;EditMode 全量没有由本会话重跑(另一会话记录 1120 绿);sim 在已提交的卡表数据上五段全绿。

### A20 强化友方类效果的池含源卡自身(12-15 卡表同步时新增;同日落地,12-16 随 Step 4 收尾提交)

- **现状(改之前)**:sim 的 `verb_enhance` 从 `deck_pool_40`(全牌堆 + 揭晓区卡)取候选,没有把源卡自己排除。引擎里 4.0 三池全部 20 个友方增益效果块(脚本名含 `Giver` / `Enhance` / `Reaction` / `AttackGain`,验证脚本逐块扫描)序列化的都是 `includeSelf: 0`;`StatusEffectGiverEffect.CollectFriendlyCards` 在这个旗标下跳过 `myCard`,揭晓区的卡只在 `includeSelf || revealZone != myCard` 时才加入 —— **源卡自己在哪个区都不会成为目标**。
- **为什么现在才要紧**:12-15 之前池里真正会踩到的只有骨匠 BLACKSMITH_4.0(实体 + 强化 1 友方实体)和遗赠 LAST_GIFT(遗言:强化 2 友方),源卡自己满足谓词时有概率把强化花在自己身上。卡表刷新把灯人 WAR_TRAINER(强化 2 友方实体)、施洗者 RIFT_PRIEST(生成 1 信徒 + 给 1 友方 +1 攻击)、落寞小丑 CURSE_THIRST_SHAMAN_4.0(友方实体攻击力 += 敌方诅咒攻击力)也变成了实体 —— 三张都自己满足自己的谓词,**单独在场时必定强化自己**。其余入口逐个查过,不受影响:COMBO_GRANTER 走 `alive_cards`(不含源)、战旗 BATTLE_HORN 的源是现象、`verb_give_min_attack_40` 已排除源、攻次授予只写自身。
- **改法**:`verb_enhance` 的候选池去掉 `source`;handler 不变。
- **自检**:`selftest_verbs_40` 里写死的卡表数值改成读卡表(`base_atk`;SPIRIT_CALLER 接替灯人充当 0 攻现象);新增一节 —— 灯人单独被揭晓:不强化任何人、HP 不动、不发攻击事件(源卡是唯一候选,结果不依赖随机数);再加一张连体人作为唯一的其它候选:连体人 +2、灯人仍是 1。反向验证:把含自身的旧池在内存里装回去,这一节在「单独」断言上失败;把「灯人揭晓时攻击」装回去,在「无攻击容器」断言上失败。两条反向检查最初都不敏感(断言依赖随机抽签 / 补丁打在模块属性上而注册表持有原函数对象),改成上面的写法后才生效。
- **量级**(§8.15,10v10 HP50,8 批 × 2000 场,同种子同牌组;12-15 晚按两侧独立发牌重测):旧卡表上改判 5.0%(强化轴 14.1%、遗言轴 7.9%);新卡表上改判 10.2%(强化轴 22.6%)。强化轴 2000 场里,旧池把强化落在源卡自己身上的比例:旧卡表 4.6%(骨匠 896 次、遗赠 269 次),新卡表 14.6%(落寞小丑 1544、施洗者 830、灯人 721、骨匠 677、遗赠 220)。
- **状态(12-16)**:已落地并提交(与 sim 的卡表同步、台账、本清单一起并入 Step 4 收尾这一笔)。

### A21 恶化的咒速加成时点(12-15 Step 4 落地时新查出;同日落地,12-16 随 Step 4 收尾提交)

- **现状(改之前)**:sim 把恶化 RELIC_CURSE_HASTE 写成「敌方诅咒攻击次数 +1」的常驻光环,从诅咒第一次被揭晓起就生效。
- **引擎**:`AttackTimesGiverEffect.GiveRevealedCurseAttackTimes(1)` 挂在 `onEnemyCurseCardRevealed` 上,而 `CombatManager.TriggerRevealedCardEffect` 的顺序是 `onAnyCardRevealed` → 卡自己的 `OnMeRevealed`(诅咒在这里自伤)→ `onEnemyCurseCardRevealed`(`CombatManager.cs:1091-1104`)。所以:触发这次加成的那一下**不吃加成**;加成是永久的(`CardScript.ModifyAttackTimes`),同一张诅咒以后每次被揭晓都再加 1 —— 它每轮打 1、2、3 …下,敌方每张恶化各加一次。
- **改法**:`reveal_top_40` 在 `revealed` 事件之后调 `_grant_curse_haste_40`(只对 JU_ON:敌方每张恶化给 `attack_times_base` +1);`resolve_attack_40` 里的光环删除。
- **量级**:16000 场改判 106 场(0.66%;诅咒轴 2.85%)。
- **状态(12-16)**:✅ 已落地并提交。

### A22 爬行人 REANIMATOR:引擎接解析器(12-15 新查出;12-16 用户拍板并落地)

- **原状**:`REANIMATOR.prefab`(爬行人,卡面「攻击;攻击力=本回合复活友方数」)上没有 `AttackResolverSource`,只有一个容器调 `AttackEffect.Attack`;引擎里它是一张 0 攻的普通实体,揭晓时的攻击落空(攻击力 ≤ 0 不出手)。引擎备好了 `AttackResolverSource.Source.RevivedFriendlyThisRoundCount`(`AttackResolverSource.cs:36` / `:118`),只是这张卡没用上。
- **12-16 用户拍板**:按卡面在引擎侧接上,不改卡面迁就旧接线。改动是 `REANIMATOR.prefab` 根节点新增 `AttackResolverSource`(脚本 guid `8f0a3c2b9d1e4f5a6b7c8d9e0f1a2b3c`,唯一 term `source: 7`);`Assets/Scripts/Editor/Tests/AttackResolverSourceTests.cs` 新增两条真实 prefab 用例 —— 带组件、有攻击属性、忽略强化;攻值随已复活友方数变化且按持有者读本方计数器(不为敌方计数器改动而变)。Unity 编译后该测试类 17/17 通过。
- **sim 跟随**:先前临时用 `RULE_ATTACK_UNWIRED_40 = {'REANIMATOR'}` 按卡面建模的集合已删除;现在四张解析器卡(人头人 / 招魂者 / 模仿者 / 爬行人)统一由 prefab 运行时读入 `ATTACK_RESOLVER_CARDS_40`。补件的 `attack_now_40` 让爬行人对任何读者实时解析且被强化屏蔽。
- **量级**:在 A6 已开启的基线上,爬行人实时读者档(V2→V3)16000 场改判 **103 场(0.64%)**;复活轴 2.65%。B→V6 合并口径爬行人胜率 45.8 → 47.6(+1.8σ)。此前「0.5% / 复活轴 1.6%」的旧数字作废。

## 4. B 组:统计口径(结算统计页移植期间查出)

Unity 侧的合同是 `CombatPerCardStatsTracker` + `CombatChartPackBuilder`,sim 侧是 `CombatStats` + 捕获工具 `tools/outputs/_result_stats_replay.py`。

- **B1 捕获工具把「强化 / 被强化」记了两遍**(✅ 12-17 已修,见 §8.17):`_on_enh_all` 被订阅两次(`:98`、`:127`),每次强化事件 `enhG` / `enhRec` 各加两份。数据自证:JU_ON(B) 的 `enhRec=14`,而唯一来源 GRAVE_HEXER 的 `curseEnh=7`。演示页「强化 / 被强化」两组图全部翻倍(信徒 A 实收 4 记成 8)。Unity 页不受影响,只影响 sim 出的演示数据。
- **B2「揭晓」改为容器触发数(12-13 拍板:做;✅ 12-17 已落地,见 §8.17)**。
	- 口径:结算页「揭晓 ×N」读 `TriggerCount` = 通过费用检查、通过链守卫的效果容器调用次数(`CombatChartPackBuilder.cs:161`;`CostNEffectContainer.cs:134`)。sim 现在记的是揭晓次数(`CombatStats:2728`、捕获工具 `:371`)。
	- 引擎计数规则(按代码):效果落空也计(空坟复活、门已用完的复活);费用不成立不计(手术、监视者);被链守卫拦下不计;被动卡的反应容器每次反应各计一次。
	- 接线事实(12-13 扫描 4.0 三池,§8.9):157 个效果容器,95 张卡带监听器,每个容器恰好接在一个 (卡, 事件) 上。每卡容器数 0/1/2/3 = 18/40/48/7 张。挂在「揭晓」上的 112 个容器分布在 74 张卡上(1 个 40 张、2 个 30 张、3 个 4 张)—— 这 34 张卡的「揭晓」会是真揭晓次数的 2-3 倍。非揭晓时机多容器的只有伞菇人(遗言上 2 个)。带费用的容器 2 个(A11、监视者)。衍生物:JU_ON 1 个容器、RIFT 2 个。
	- 做法:(1) `_load_card_pool_40` 解析每个 prefab 的「监听器 → 容器」接线,落 `containers_by_event`;(2) `register_card_triggers_40` 按 (事件 → 容器数) 登记计数触发器,与效果 handler 解耦 —— handler 有没有产生效果不影响计数,谓词 / 费用 / 守卫规则跟引擎容器一致;(3) `CombatStats` 新增 `triggers[(cid, 边)]` 供结算页口径使用,`reveals` 保留(报告里的揭晓次数仍是真揭晓数);导出行与捕获工具的 `trig` 改读它;(4) 事件名映射表:OnMeRevealed / OnMeBuried / OnMeRevived / OnMeGainedAttack → 自身的 revealed / any_buried / awaken / enhanced;OnHostileCurseRevealed、OnFriendlyCardBuried、OnFriendlyCardRevived、OnFriendlyCardGainedAttack、onAnyFriendlyCardAttacked、OnFriendlyCardExiled → 对应事件加阵营谓词;BeforeRoundFinished → round_start;BeforeStartCardReveal → round_end;AfterShuffle → 新增 after_shuffle 时机;OnMeBought → 商店(战斗外)。
	- 读法提醒(Unity 侧,按代码推断、未在结算页目视确认):按这个口径,挂在 AfterShuffle 上的 4 张被动(契约、骷髅诅咒、骨孩、伪信徒)每回合各 +1,蘑菇人的「回合结束」容器每回合结束各 +1(是否 armed 的判断在效果内部),它们都会以一条每回合 +1 的线出现在「揭晓」图里。这是结算页现有行为,sim 照镜像;若不想要,改的是引擎侧。
- **B3「被葬」口径**(✅ 12-17 已核实并补回归,见 §8.17):引擎 `TimesBuried` 只在 `BuryEffect.cs:552` 记;sim 的 `burials` 对每个 `any_buried` 计数,含回底(演示场「被葬 430」≈ 揭晓 445)。随 A1 一并解决。
- **B4 按边统计层留在 monkey-patch 里**(✅ 12-17 已修,见 §8.17):`PerSideStats` 只存在于捕获工具(`:61`);`--export-matches-40` 的行仍是按 cid 全局合并(`run_batch_40:2852-2864`,且 `gen_by` 键写了两遍,`:2857-2858`)。应把按边、按回合分桶并入 sim 主源的 `CombatStats`,导出行直接带结算页 10 个指标 × 边 × 回合,捕获工具退化成「选场 + 出 JSON」。
- **B5 其余对齐点**。已对齐、不用动:回合盖章(sim `round_num` 与 `roundNumRef.value` 同口径,回合结束事件都在自增前发)。要对齐:(a) 零值行 —— 引擎为牌组里每张非被动卡预建全零行(`RegisterDeckComposition`),sim 只出非零行,可由 deck_a / deck_b 推出;(b) 生成卡归边 —— 引擎 12-12 裁决按**进入的牌组**归边、生成功劳记创造者(`CombatPerCardStatsTracker.cs:252-259`),sim 捕获层已是这个口径;(c) hpMax —— 引擎按侧可变(基础 25 + 增强每张 +8),sim 由配置定死,捕获工具输出里 `hp_max` 硬编码 50(`:406`);HP50 档约等于买了 3 张增强。
- **B6 演示数据要重出**:A 组修完后 `result_stats_demo_match.json` 与 demo HTML 数据块都要重出;现在这份(埋葬 165 / 被葬 430 / 生成 222 / 强化翻倍)不能再当任何参照。

## 5. C 组:旧五项现状

- **C1 重导出(旧 3.1)+ 归档(12-13 拍板:归档,不覆盖)**:现状不变 —— `matches/` `pairs/` `regression/` 与四份报告全是 10-06 旧物理。改为等 A 组修完再导,否则要导两遍。归档做法(§8.10):14 个已入库文件 `git mv` 到 `tools/outputs/sim4/archive/2026-10-06_attribution/`,附一份 README 写明产出时的物理(修复①-⑥ 之前、A1-A12 之前)与旧命名波;文件名自带日期的 Notion 快照与 `prefab_card_table_common.json` 留在原地;库外只有文档提到这些路径,没有代码依赖。`result_stats_demo_match.json`(12-07)是另一条线,按 B6 重出时移入 `archive/2026-12-07_result-stats-demo/`。
- **C2 归因 P1-P5 重验(旧 3.2)**:不变,但理由更强 —— 蛊噬自乘环 1.24e51 与超模/欠模榜都建立在 A1 / A2 的物理上;遗言轴(金针菇人 +12.4、伞菇人 +13.9 进超模;真菌城市、真菌爆发进欠模)直接受 A1 影响,复活轴受 A2 / A12 影响。
- **C3 自检与一键入口(旧 3.3)**(✅ 12-17 已修,见 §8.17):`selftest_40` 仍在 `:847` 挂(StopIteration)。补查两处同类残留:`apply_static_passives_40`(`:2611-2618`,增强每张 +4 HP)是死代码且口径过期 —— 增强已是购买时 +8、不进战斗池;`selftest_combat_40:2664-2665` 的 `hp == 29` 把过期口径固化成了断言。连带:`run_sim4.bat` 菜单 1 先跑 `--selftest-40`,失败即 `goto fail`,所以**一键报表入口现在也是坏的**。修的时候三处一起改,并补一条 A9 的反应断言。12-13 实测:verbs / triggers / combat / sanity 四段全绿。
- **C4 文档同步**:台账 `docs/Sim4_Approximation_Ledger.md` 的 E3 / E6(Step 1)、E5 / E11(Step 2)、E5 / E8 / E9 / E11 / E13(Step 3)、E3 / E13 与逐卡表 + 二·十七(12-15 卡表同步 + A20)+ E5 / E9 / R6 与二·十八(12-15 Step 4)已改写,逐卡表里骸骨哨兵一行已更新。**剩**:其余逐卡「精确」标注按 A 组结论全量复核;`docs/Sim4_Handoff_2026-09-16.md` 加指针与归档路径(第 23 行还写着旧的回合硬门,已过期)。
- **C5 卡名与快照**:`notion_full_snapshot_2026-10-06.json` 仍是旧命名波,需重拉 Notion 快照并跑 `sim4_reconcile_pool.py`;10-06 的报告、归因页、演示 JSON 里也都是旧名。补一条(12-13):sim 源里 handler 上方引用的卡名与 cardDesc 也是旧命名波的旧文案(如 RIFT_REAPER 注释写「血飨」,prefab 现名圣骸),重拉快照时一并刷新;对照接线时以 cid 和 prefab 为准。
- **C6 小清理**(✅ 12-17 已修,见 §8.17):RELIC_CURSE_GRAVE / RELIC_CURSE_REVIVAL 两个 handler 的 if 条件行里混入了行内 Tab(`:2252`、`:2263`);B4 提到的重复键。

## 6. 未核实项

- ~~蜕皮 SACRIFICE_WEAKEST 的「强化 1」目标~~(12-13 已查清:两个独立容器、两个池,见 A3 状态段与 A13)。
- ~~A13 的方向~~(12-13 Play 探针已定案:按组件顺序正序触发,见 A13 与 §8.12)。
- 89 个 handler 没有逐个对照 prefab。12-13 二次核实覆盖了:全部复活组件(门限、挂载时机、过滤)、带费用的容器、带批量上下文的容器、监听事件全表、带实体/现象过滤的组件。12-13 Step 1 又覆盖了:全部带埋葬的卡(入口方法、过滤字段、调用顺序)、监听器 → 容器的调用表(含调用参数)。未覆盖:攻击次数授予、IntSO 计数器来源(血账 / 继承者以外的;圣骸 12-13 已查,见 A14)、生成数量、置顶/放逐入口、状态设置。12-15 卡表同步又覆盖了改成实体的 7 张卡(监听器接线逐张对过:都没有攻击容器,见 §8.15)。**建议**:B2 解析接线时顺手做一遍「handler vs 调用表」的全量对照 —— 这次只在埋葬族里就查出一个漏写数量(阁楼怪物)和一个顺序写反(剜心祭)。
- B2 读法提醒里 AfterShuffle 被动与蘑菇人在结算页上的实际显示,未在 Play 里目视确认。
- §8 的量化除 §8.11 / §8.13 / §8.14 外都是内存补丁、单因素隔离;§8.11 / §8.13 / §8.14 是各步落地后的整体前后对比(§8.13 里 A15 的数字是同一批对局换一种查法再跑一遍,A16 的数字只是只读计数),其余缺口仍未修。数字只用于判断量级与方向。
- A15 / A16 / A18 已落地(12-14),但只有 sim 自检、反向验证与批量对比,没有引擎侧实测(Play);引擎规则按源码与引擎测试里的注释读,逐条出处见 §8.14。
- ~~A17 的环只在 sim 里追踪过,没有在引擎里复现~~(12-14 撤回:是 sim 的 A18 缺陷造成的假象,见 A17)。
- ~~疲劳卡(A16)会不会被友方增益改写~~(12-15 已查证并修改:两个「攻击力最低」入口改实体过滤,见 A16 与 A19)。仍未核实:疲劳卡的伤害口径(攻击力 1)、`triggerMinionEvent` 只对本地玩家为真,都是静态读 prefab 与代码,没有做 Play。
- ~~**工作区的 sim 自检是红的(12-15 提交第 3 步时发现,与第 3 步无关)**~~(12-15 当天已解决:卡表已提交 `6da2b3b1`,sim 已同步,五段全绿,见 §8.15。下面是当时的诊断):工作区里未提交的卡表刷新(7 张卡从现象改成实体并带 1 点攻击、4 张改名,清单见状态段的补记)让 `selftest_verbs_40` 写死的卡表数值过期 —— 第一个失败点是 `selftest_verbs_40` 开头「强化 1 友方实体」那条写死的期望(`BLACKSMITH_4.0` 2 / 其余 1 + 1):LAST_GIFT 遗赠的攻击力在已提交的数据里就是 2(期望值一直写错,只是种子 340 原先抽到 BEAST_REVIVER,没抽到它);开刃 WAR_TRAINER 改成实体后候选池多了一张,同一颗种子抽到遗赠才暴露。往后还有多少条要等卡表定稿后逐段跑。已提交的 HEAD 版 sim 在同一处同样失败;第 3 步的提交版对着已提交的 prefab 数据五段全绿。这 7 张卡在 sim 里的 handler 也要跟着卡面重新对(变成实体后多了攻击),属于卡池同步。**12-15 核对结果:7 张卡都没有攻击容器,变成实体后揭晓并不多出攻击;handler 的行为不用改,要改的是强化池(A20)。**
- A14「同回合此前已有自放逐」的情形没有 Play 实测;Step 2 的全部改动都只有 sim 自检与批量对比,没有引擎侧实测。
- 方法备忘:prefab 里 `targetSelector` 嵌套块带一份同名字段,解析必须只取顶层(2 空格缩进)的生效值;复活门按**批次**计费,验证时要数批次而不是被复活的卡数。两条本轮都踩到并已修正,rev.2 没有依赖错误读法的结论。
- **Step 4(12-16 收尾版)没有 Play 实测**:证据是 sim 自检(18 条 PASS)、反向验证(13 条旧行为装回去全部被检出,0 不敏感、0 崩溃)、独立手算(1200 场:每一次攻击事件都正好对应一次钳过的 HP 写入、屏蔽卡零账本、22.05 万次派发保持引擎顺序、诅咒第 r 次揭晓攻次 = 1 + H×(r−1))、实时读取探针(88,574 次观测读取 0 不符)、批量对比(§8.16)、引擎源码 pin(27 条通过,0 失败;A22 的旧「无 resolver」断言已按新事实改为「有」,脚本在 `%TEMP%\sim4audit\s4\tools\engine_pins.py`)与 A22 两条 Unity EditMode prefab 接线测试(17/17)。
- **A7 的「合并派发」是近似**:引擎每个时机分三趟(先 `RaiseSpecific`,再 `Raise` / `RaiseOwner` / `RaiseOpponent`),sim 合成一次派发(同一代链守卫)。两者只在「目标卡自己的效果嵌套触发了事件、而那个事件又被跨卡监听器看到」这类极端嵌套里可能不同,没有构造用例。
- **邀请的小丑的引擎怪癖(没有动,也没有镜像)**:`CombatManager.lastCardRevived` 从不清空,所以复活落空时 `GraveRobberEffect` 会拿**上一张**被复活的卡做快照(`GraveRobberEffect.cs:20-23`;`lastCardRevived` 只在 `ReviveEffect.cs:386` 被赋值)。sim 只在真的复活了才存快照。
- **结算页对账的已知缺口**:疲劳卡不走 `card_generated`,回放工具不给它建行,所以工具输出的行加总比 HP 掉血少「疲劳卡打的那部分」(§8.16 的回放检查里每场 2 ~ 5 点,恰好等于疲劳卡的账)。引擎结算页是否给疲劳卡建行没有核对(`CombatPerCardStatsTracker.EnsureRecord`)。

## 7. 建议顺序与拍板点

顺序(每步停下汇报):

1. ~~A1 + A3 + A11 + A12~~(✅ 12-13 已落地,证据见 §8.11)—— 埋葬语义与目标池谓词一次改完(回底不发事件 / 活跃区池 / 不埋自己 / 转化者按实际数生成 / 手术费用 / 现象谓词)+ 台账 E3 / E6 改写。
2. ~~A2 + A5 + A9 + A10 + A14~~(✅ 12-13 已落地,12-14 提交 `f356877f`,证据见 §8.13;回合口径的一处错误 12-14 在第 3 步里改正,见 A5)—— 去硬门 + 镜像守卫(链守卫两条语义、预算三阈值、sim 自身不终止点)+ 圣骸读回合累计计数 + 台账 E5 / E11 改写;sim 仍然终止(最慢一场 0.11 秒)。
3. ~~A15 + A16~~(✅ 12-14 已落地,12-15 提交,证据见 §8.14;同车并入 A18 与 A5 的回合口径更正)—— 判死粒度 + 生产疲劳 + 自伤攻击管道。落地后 16000 场平局 14、强制平局 0、跑飞 0,A 方胜率占比 49% ~ 52%。提交范围不含 A19(最小攻选择器)—— 它与引擎两侧配套,12-15 已单独提交(`60a48b69`);同日卡表刷新也已提交(`6da2b3b1`)。
3′. ~~卡表同步 + A20~~(✅ 12-15 已落地;12-16 与 Step 4 收尾一并提交,证据见 §8.15)。sim 跟上 12-15 的卡表刷新,强化池去掉源卡自身;它是第 4 步前后对比的基线。
4. ~~A4 + A6 + A7 + A8~~ —— **✅ 2026-12-16 已完成并提交,证据见 §8.16**。小项一批(A13 已定案,不是缺口;A14 已并入第 2 步),同车并入 A21(咒速时点)、A22 爬行人引擎接 `AttackResolverSource` 与 A6 的实时解析补件。
5. ~~B1 + B2 + B3 + B4 + C3 + C6~~ —— **✅ 2026-12-17 已落地并通过本地验证,尚未提交,证据见 §8.17**。统计层并入主源、揭晓改容器触发数、导出带按边按回合指标、自检与一键入口修好。
6. C5 + C1 + B6 —— 归档 10-06 数据、重拉快照、reconcile、重导出、演示数据重出。
7. C2 —— 归因三步重跑,再看 P1-P5。

拍板记录:

- 2026-12-13:10-06 导出数据**归档**(不覆盖)。
- 2026-12-13:「揭晓」**改容器触发数**(B2 做)。
- 2026-12-13:A2 要求先核实回合次数限制 —— 已核实,见 A2 的核实段。
- 2026-12-13:授权「修改代码」(`tools/scripts/one_deck_damage_sim.py` + `tools/outputs/_result_stats_replay.py`);归档的 `git mv` 留到归档那一步。
- 2026-12-13:A2 的度 —— 去掉每回合硬门,只留引擎那三道守卫(链守卫 / 复活门 / 预算)。
- 2026-12-13:B2 读法提醒(AfterShuffle 被动与蘑菇人每回合 +1)—— 接受,sim 照镜像;结算页分组名同日改为「触发」(`6183e74e`)。
- 2026-12-13:A13 的 Play 探针 —— 用户明确要求做。结论:同卡多监听器按组件顺序触发,sim 现状即引擎顺序,不改 handler;圣骸不是引擎侧问题,另记 A14。
- 2026-12-13:第 2 步开始,A14 并入第 2 步;代码修改由子代理执行(用户提议 GLM-5.3-Flash,实际走 `flash-implementer`,分三段串行),主会话逐段复核并做反向验证。
- 2026-12-13(主会话自纠,属 A5 范围):复核时发现任务书两处写错 —— 起始卡的揭晓在引擎里计入累计数;牌库只剩起始卡时引擎判回合上限强制平局而不是「未决」。两处已改正并补了自检,不涉及新的范围决定。
- 2026-12-14:Step 2 提交。
- 2026-12-14:A15 + A16 插在其余条目之前,成为第 3 步;原第 3-6 步顺延为第 4-7 步。
- 2026-12-14:A17(指数环组合)只留文档,由用户单独处理。
- 2026-12-14:Step 3(A15 + A16)落地,同车并入 A18(自伤攻击管道)。**同日主会话自纠两处**:① A17 撤回 —— 是 sim 的 A18 缺陷造成的假象,上一条拍板作废;② A5 的回合口径错了一轮(开局起始卡先揭晓,第一个正式回合序号是 1)—— 已改正,rev.6 的「第 7 回合起」应为「第 6 回合起」。两处都不涉及新的范围决定,证据见 §8.14。
- 2026-12-15:Step 3 提交(用户「step 3提交」)。同日用户告知:契约的卡面描述已改(`25f227eb`);疲劳卡会不会被「强化友方卡」选中已查证并修改(引擎 + sim,当天稍后提交 `60a48b69`,记为 A19)。
- 2026-12-15(稍后):卡表改动提交 `6da2b3b1`、A19 提交 `60a48b69`(用户「卡表改动提交,a19提交」);用户告知自伤攻击已改为发「友方卡攻击时」事件(引擎 + sim + 测试,`b66eaf40`);用户「开始第四步」—— 卡表同步作为前置小步先做(原待拍板 10),同步时新查出 A20。
- 2026-12-15(晚):第 4 步落地(A4 + A6 + A7 + A8,外加 A21;A22 记为待拍板)。主会话自纠两处:① §8.15 的均匀轴是镜像对局,重测后更正;② 回放工具的击杀判定在 HP 钳 0 后会筛掉所有对局,改了一行(`min(hp) >= 0` → `> 0`)。随后做 A6 补件时健全性段卡死,用户「暂停,将当前进度更新到文档,我让新会话接手」—— 工作区恢复成已验证状态,补件草稿另存。
- 2026-12-16:用户拍板 A22 爬行人按卡面在引擎侧接 `AttackResolverSource`(授权改 prefab 并补测试);指示「先接 A22 → 完成 A6 实时解析补件 → 全量重验 → 合成一笔提交,先不要开第 5 步」。并遵循 12-15「Step 4 及先前 sim 卡表同步 / A20 改动不拆 hunk,同笔提交」的口径;12-16 实际完成并验证。
- 2026-12-16:回放演示候选下限放宽 —— 用户「回放演示筛选的下限放宽吧,你看看实际分布看多少回合合适」。实测 1400 场:回合 1~9 的分布 42/447/418/290/115/46/22/11/4,12 回合 1 场;下限 4 得 8 个候选(下限 1~3 有 10 个,上限仍为 40)。据此把 sim 捕获工具的 `_result_stats_replay.py` 筛选改成 `4 <= rounds <= 40`;入库的 12-07 演示 JSON 没有重出(属于后续演示数据更新)。
- 2026-12-17:用户「继续」恢复第 5 步,授权按原清单修改代码;主会话完成 B1 + B2 + B3 + B4 + C3 + C6 并验证,证据见 §8.17。未新增范围拍板;第 6 步尚未开始。

待拍板:

1. ~~A13 的 Play 探针要不要做~~(12-13 已做:不是缺口,圣骸也不是引擎侧问题;查出了 A14)。
2. ~~第 2 步(A2 + A5 + A9 + A10)是否现在开始。A14 归在第 3 步,要不要提前并入第 2 步~~(12-13:已开始,A14 已并入,均已落地)。
3. ~~Step 2 是否提交(sim、`_result_stats_replay.py` 包装器、台账、本清单)~~(12-14:已提交 `f356877f`)。
4. ~~A15(判死粒度)是否作为下一步先做,以及 A16(疲劳)是否与它同批~~(12-14:拍板先做,成为第 3 步,已落地)。
5. ~~A17(指数环组合)是否转给无限门禁流程(`unity-card-infinity-check`)判定~~(12-14:撤回,见 A17;是否仍要对这组牌做一次引擎侧判定由用户定)。
6. ~~Step 3 是否提交(sim、`_result_stats_replay.py`、台账、本清单)~~(12-15:已提交)。
7. ~~**自伤攻击要不要也发「友方卡攻击时」事件**(引擎规则;主会话建议保持现状,详见 A18)。~~ **2026-12-15 用户拍板：改,三张被动一起吃到自伤触发。** 已落引擎 + sim + 测试,见 A18 的 12-15 注。契约的卡面描述 12-15 已改成「友方攻击敌方时 …」,只说明血契的转化范围,不涉及这一条。
8. ~~下一步是否开始第 4 步(A4 + A6 + A7 + A8)~~(12-15:用户拍板开始;当晚已落地;12-16 收尾并提交)。
9. ~~**A19(最小攻选择器:引擎 + sim + 替罪羔羊 prefab + 测试)是否提交。** 两侧要一起提交。建议在第 4 步之前提交。~~(12-15:已提交 `60a48b69`)。
10. ~~**卡表刷新(12 张卡)的 sim 同步放在哪一步。**~~(12-15:卡表已提交 `6da2b3b1`;sim 同步 + 新查出的 A20 作为前置小步已落地;12-16 与 Step 4 收尾同笔提交,见 §8.15)。
11. ~~**sim 的卡表同步 + A20 + 台账 + 本清单是否单独提交**,还是并入第 4 步一起提交。~~(12-16 已定:不拆,与 Step 4 收尾同笔提交,避免 hunk 级拆分。)
12. ~~**第 4 步是否提交(`tools/scripts/one_deck_damage_sim.py`、`tools/outputs/_result_stats_replay.py`、台账、本清单)。**~~(12-16 已提交:在上述 4 文件之外,加上 A22 的 `REANIMATOR.prefab` 与 `AttackResolverSourceTests.cs`,共 6 个文件同笔入库;其他会话的未提交改动未纳入。)
13. ~~**A6 的补件(解析器卡攻击力对所有读者实时解析)要不要继续做。**~~(12-16 用户指示接在 A22 后完成;已落地并随本笔提交,见 §8.16。)
14. ~~**回放工具 `_result_stats_replay.py` 的演示筛选(10 ~ 40 回合的击杀)要不要放宽**,以及入库的 `tools/outputs/result_stats_demo_match.json`(12-07 的旧数据)要不要重出。~~(12-16 用户定下限放宽,实测后采用 `4 <= rounds <= 40`,8 候选且回放检查通过;旧演示 JSON 仍未重出,留给 B6 / 演示数据更新。)
15. ~~**A22:爬行人 REANIMATOR 在引擎侧要不要接 `AttackResolverSource`。**~~(12-16 用户拍板接上并已落地:引擎 prefab + 测试 + sim 运行时读 prefab;`RULE_ATTACK_UNWIRED_40` 已删除。)

## 8. 证据附录

### 8.1 A1 量级(10v10 HP50 uniform,各 1000 场)

内存补丁:回底只落位、不发 `any_buried`、不加计数。每场埋葬事件 106 → 29;平均回合 4.10 → 4.57。

| cid | 每回合伤害 现状 → 补丁 | 胜率 现状 → 补丁 |
|---|---|---|
| SPIKE_SKELETON_4.0 | 103.9 → 52.1 | 60.0% → 46.7% |
| SLIME_4.0 | 98.0 → 50.8 | 61.1% → 46.9% |
| AVENGER_4.0 | 80.5 → 40.9 | 51.0% → 48.1% |
| DEATHBED_PORTER | 60.1 → 46.5 | 48.3% → 51.6% |
| REVIVING_STRIKER | 50.2 → 34.6 | 43.4% → 48.7% |
| SOLDIER_SKELETON_4.0 | 37.9 → 34.0 | 48.5% → 46.2% |
| DEATHBED_GRANT(被动) | — | 66.0% → 42.2% |
| TWIN_STRIKER(对照,无遗言) | 34.4 → 30.1 | 43.1% → 39.5% |

### 8.2 A2 量级(10v10 HP50,各 1500 场)

三组:A 现状 / B 只做 A1 补丁 / C = B 再去掉揭晓门。B → C 即 A2 的单因素效应。

| 轴 | 平均回合 A/B/C | diverged A/B/C | cid(每回合伤害 B → C) |
|---|---|---|---|
| uniform | 4.23 / 4.76 / 3.92 | 3 / 1 / 5 | GRAVE_GIANT 64.7 → 91.6;TWIN_STRIKER 25.4 → 50.9;WOKEN_BLADE 40.7 → 56.1;RIFT_STRIKER 32.1 → 45.9 |
| revive | 4.68 / 4.99 / 3.34 | 1 / 1 / 11 | UNDYING_WARRIOR 87.9 → 123.2;GRAVE_GIANT 40.2 → 75.0;ELITE_REVIVER 41.7 → 66.6;WOKEN_BLADE 28.0 → 37.1 |

耗时取决于种子的尾部场次:种子 `x1` 的 C 组 2-3 秒 → 41 秒;种子 `gate2` 的 400 场每轴 0-10 秒。

### 8.3 复核方法

- 引擎埋葬事件触发点:`grep -rn "onMeBuried.*Raise\|onAnyCardBuried.*Raise" Assets/Scripts`(生产代码只有 `BuryEffect.cs:664-675` 与 `DeathrattleTriggerEffect.cs:49/:69`)。
- 引擎守卫重置点:`CombatManager.cs:910/:944`(`RevealNextCard()` 之后紧跟 `CloseOpenedChain()` + `ResetGenerationGuards()`,`PutRevealedCardToBottom()` 在 `:927`,两动作相邻且后者不发事件)。
- prefab 接线扫描:4.0 三池逐文件解析 `GameEventListener`(事件资产 → 调用)与 `CostNEffectContainer`(费用 / 效果调用),组件块按 `m_Script` guid 归类;321 条调用全部解析到组件与方法名。
- 卡表漂移:现跑 `_load_card_pool_40()` 对 `tools/outputs/sim4/prefab_card_table_trial.json`(10-06)逐字段 diff。
- 自检:五段逐个调用;`selftest_40` 第 847 行 StopIteration,其余四段 PASS。
- 关联:结算页方案 `plans/plan-result-stats-port-2026-12-08.md` §6 第 8 条;台账 `docs/Sim4_Approximation_Ledger.md`;引擎事实 memory `combat-mechanics-verified-facts`(2026-08-13 已记「回底不发 onMeBuried」,sim 当时起就与之相悖)。

### 8.4 A2 核实实验:去硬门后复活门(10v10 HP50,每轴 400 场)

补丁:A1(回底不发事件)+ 去掉 `revealed` 时机的硬门。统计口径:一张卡在一个回合内**成功的复活批次**数(一批复活多张只算一批,与引擎计费单位一致)。

| 轴 | 健康 / 发散 | 成功的受限复活批次 | 超门限 |
|---|---|---|---|
| uniform | 400 / 0 | 2233 | 0 |
| revive | 400 / 0 | 5906 | 0 |
| deathrattle | 400 / 0 | 1086 | 0 |
| curse | 396 / 4 | 3893 | 0 |
| bury | 399 / 1 | 1688 | 0 |
| enhance | 400 / 0 | 964 | 0 |

### 8.5 A9 / A10 量级(10v10 HP50,每轴每 variant 6000 场)

两组都带 A1 补丁;右列再加两条守卫语义(攻击分段作用域 + 按目标批量上下文)。两组使用相同种子,但首个受影响场次之后 RNG 流移位,所以不是配对样本。n 约 1000-1150/卡(uniform)或 500-600(另两轴),两组差值的标准误约 2-3 个百分点(均匀轴)、约 3 个百分点(另两轴);真菌爆发在遗言轴 n 约 6000。

| cid | uniform | deathrattle | awaken |
|---|---|---|---|
| DEATHBED_GRANT | 40.3% → 45.4% | 35.4% → 41.0% | 30.6% → 39.7% |
| RELIC_ATTACK_BURIAL | 38.6% → 37.8% | 26.6% → 29.7% | 32.0% → 37.6% |
| RELIC_HIVE | 40.3% → 40.5% | 37.2% → 40.2% | 40.7% → 40.2% |
| RELIC_ATTACK_HEX | 52.8% → 52.9% | 58.5% → 62.2% | 56.0% → 58.5% |
| RELIC_DEATH_KNELL | 37.9% → 37.3% | 32.2% → 32.3% | 33.6% → 34.4% |
| WEAPON_SPIRIT_4.0 | 35.0% → 32.9% | 32.2% → 31.1% | 31.9% → 28.6% |
| EXILE_BERSERKER | 39.2% → 41.0% | 38.4% → 34.5% | 37.2% → 37.5% |

隔离探针(x2 攻击者 + 单张被动,一场):以血布道 生成 1 → 2,饲咒 强化 1 → 2(现状 → 补丁)。

### 8.6 A8 量级(现有 sim,10v10 HP50,每轴 600 场)

窒息作为复活来源的次数:友方 / 敌方诅咒侧,对照两张单组件的「复活 1 敌方诅咒」卡。

| 轴 | 窒息在场 | 窒息:友方 | 窒息:敌方诅咒 | 门的邀请:敌方诅咒 | 强行开启的门:敌方诅咒 |
|---|---|---|---|---|---|
| curse | 319 | 1383 | 29 | 557 | 767 |
| revive | 286 | 950 | 3 | 370 | 685 |
| uniform | 116 | 319 | 8 | 146 | 238 |

### 8.7 A12 量级(10v10 HP50,每轴每 variant 3000 场)

两组都带 A1 补丁;右列把 RIFT 造成 Token 类型且「现象」谓词改为仅 `cardType == None`。

| cid | uniform | revive | believer |
|---|---|---|---|
| DEATHBED_PORTER | 45.2% → 44.1% | 41.2% → 49.6% | 41.3% → 46.5% |
| RIFT_GUIDE_4.0 | 33.7% → 38.2% | 37.5% → 41.3% | 38.7% → 36.9% |
| SPIRIT_CALLER | 40.0% → 38.6% | 37.9% → 38.0% | 39.5% → 42.4% |
| RIFT_REVIVER | 34.4% → 35.7% | 39.3% → 40.0% | 38.4% → 38.9% |
| RIFT_ACOLYTE | 36.2% → 38.4% | 44.9% → 39.3% | 40.1% → 38.8% |
| RIFT_INSECT_4.0 | 40.7% → 44.3% | 42.6% → 36.7% | 45.8% → 44.8% |
| RIFT_MEDIUM | 42.9% → 33.6% | 41.7% → 38.8% | 41.6% → 39.9% |

### 8.8 sim 不终止现场(现有 sim,均匀轴,种子 `a8`)

栈转储(单场 45 秒后):`run_combat_40:2631 → reveal_top_40:597 → fire:396 → _swarm_queen_reveal:2369 → verb_spawn_believer:1057 → spawn_to_graveyard_40:1044`。

第 58 场,第 8 回合,已揭晓 347 张:传教徒要求生成 4,443,074 个信徒;诅咒攻击力 A 侧 21,708,664、B 侧 9,451,264;场上最大攻击 鸡人 4,443,079。A 牌组:继承者、诅咒加深、狂乱复活、堆积的死亡通知、JU_ON、真菌城市、模仿者、契约、恶化、计划者、电锯人;B 牌组:落寞小丑(给己方实体加攻击力的那张)、内心的黑暗、阁楼怪物、契约 ×2、以血布道、禁药、圣骸、鸡人、JU_ON、信徒 ×4,以及揭晓中的传教徒。600 场里只有这一场触发。

### 8.9 B2 接线统计(4.0 三池 113 张,12-13)

- 监听器 → 容器的连线 157 条;容器 157 个,每个恰好接在一个 (卡, 事件) 上,没有未接线的容器。
- 每卡容器数:0 个 18 张(utility 被动 + 3 张 SYSTEM)、1 个 40 张、2 个 48 张、3 个 7 张。
- 揭晓(OnMeRevealed)上的容器 112 个,分布在 74 张卡上:1 个 40 张、2 个 30 张、3 个 4 张。
- 监听事件全表(卡数):OnMeRevealed 74、OnMeBuried 10、OnMeRevived 7、OnHostileCurseRevealed 4、AfterShuffle 4、OnMeGainedAttack 3、onAnyFriendlyCardAttacked 3、BeforeRoundFinished 3、OnMeBought 3、OnFriendlyCardBuried 2、BeforeStartCardReveal 2、其余三个各 1。
- 带费用的容器:手术(信徒)、监视者(信徒 + 复活门镜像)。带批量上下文的容器:挣扎、真菌爆发、再整合、火人。

### 8.10 归档清单(已入库,最后一次提交 2026-10-08 `16a249f2`)

移入 `tools/outputs/sim4/archive/2026-10-06_attribution/` 的 14 个文件:`matches/` 4 个(约 8.2 MB)、`pairs/` 3 个(约 17.7 MB)、`regression/regression_report.md`、`report_{6v6,6v6_hp50,10v10_hp25,10v10_hp50}.md`、`attribution_report.html`、`prefab_card_table_trial.json`。留在原地:`notion_*_snapshot_*.json` 4 个、`prefab_card_table_common.json`。引用这些路径的只有台账、交接文档、旧计划与日总结里的文字描述。

### 8.11 Step 1 落地证据(2026-12-13,改前 vs 改后)

设置:10v10 HP50;每批 2000 场;两版用同一条种子流生成**完全相同的牌组**,逐场同一颗战斗种子。改前 = 提交 `03b9579d` 时的 sim,改后 = 落地后的工作区。对比脚本在内存里给 `verb_spawn_believer` 加闸(单场生成 > 2 万判跑飞并弃场),sim 源里的闸属于 A5。

| 批次 | 健康 / 发散 / 跑飞 / 异常(改前 → 改后) | 平均回合 | 每场埋葬事件 |
|---|---|---|---|
| uniform | 1995/5/0/0 → 1995/5/0/0 | 4.2 → 4.7 | 91.7 → 27.0 |
| revive | 2000/0/0/0 → 2000/0/0/0 | 4.7 → 5.2 | 127.5 → 23.1 |
| deathrattle | 1998/2/0/0 → 1999/1/0/0 | 3.0 → 4.0 | 75.9 → 17.8 |
| believer | 1996/4/0/0 → 1997/3/0/0 | 4.4 → 4.8 | 191.2 → 62.5 |
| bury | 1996/4/0/0 → 1999/1/0/0 | 4.8 → 5.4 | 120.6 → 61.0 |
| curse | 1979/20/1/0 → 1994/6/0/0 | 5.5 → 6.0 | 107.1 → 22.4 |
| enhance | 2000/0/0/0 → 2000/0/0/0 | 3.1 → 3.5 | 60.7 → 12.1 |
| awaken | 1999/1/0/0 → 2000/0/0/0 | 4.1 → 4.4 | 98.1 → 14.9 |

- 两版各 14,000 场,异常 0 / 0。发散全部是 `max_reveals exceeded (3000)`,36 → 17 场;改后的发散原因里没有 sim 自身异常。跑飞 1 → 0 是种子运气,A5 没有做。
- 「每场埋葬事件」改前把每次回底都算进去,降幅主要反映 A1。与 §8.1 的单因素估计吻合(每场埋葬 106 → 29、平均回合 +0.47)。
- 自检:`--selftest-40` 五段全绿(改前 `selftest_40` 挂在第 847 行)。

逐卡(改前 → 改后;胜率为出场加权,标准误约 1.1 ~ 2.7 个百分点):

| 卡 | 批次 | 胜率 | 每回合伤害 |
|---|---|---|---|
| 挣扎 DEATHBED_GRANT(被动) | uniform | 61.4% → 38.6% | — |
| 挣扎 DEATHBED_GRANT(被动) | bury | 65.0% → 51.9% | — |
| 金针菇人 SPIKE_SKELETON_4.0 | uniform | 57.3% → 50.1% | — |
| 金针菇人 SPIKE_SKELETON_4.0 | deathrattle | 45.2% → 43.2% | 10.71 → 5.21 |
| 分裂人 SLIME_4.0 | uniform | 56.4% → 50.4% | — |
| 分裂人 SLIME_4.0 | deathrattle | 35.5% → 40.5% | 10.81 → 5.04 |
| 厉鬼 AVENGER_4.0 | deathrattle | 34.5% → 40.5% | 6.98 → 4.57 |
| 伞菇人 DEATHBED_PORTER | uniform | 50.3% → 45.1% | — |
| 伞菇人 DEATHBED_PORTER | deathrattle | 34.2% → 39.3% | 7.23 → 4.16 |
| 遗赠 LAST_GIFT | deathrattle | 38.9% → 42.4% | 4.07 → 3.37 |
| 蘑菇小手 SOLDIER_SKELETON_4.0 | deathrattle | 29.5% → 39.0% | 4.09 → 3.89 |
| 真菌城市 LAST_RITES | uniform | 36.5% → 43.7% | — |
| 蜕皮 SACRIFICE_WEAKEST | uniform | 36.9% → 42.4% | — |
| 电话机 SACRIFICIAL_SPIRIT | uniform | 46.5% → 53.2% | — |
| 模仿者 MIMIC_BLADE(无埋葬,对照) | uniform | 59.8% → 65.7% | — |
| 继承者 DECIMATION | bury | 52.2% → 54.1% | 5.99 → 5.30 |
| 水下的异动 RELIC_TALLY(被动) | bury / curse | 52.2% → 53.0% / 37.7% → 34.4% | — |
| 转化者 MASS_SACRIFICE | believer / bury | 29.4% → 30.1% / 29.7% → 29.9% | — |
| 手术 RIFT_GUIDE_4.0 | bury | 37.6% → 35.6% | — |
| 活动衣橱 SPIRIT_CALLER | revive | 39.7% → 41.0% | — |

读法:

- 遗言轴批次里双方各有一半遗言卡,回底不再触发遗言后对轰变少、平局变少,所以遗言卡的胜率反而上升(侧 A 获胜占比 32% → 37%)。看遗言卡的强弱要看每回合伤害(约腰斩)或均匀轴(金针菇人 −7、分裂人 −6、伞菇人 −5 个百分点)。
- 挣扎跌幅最大,与 §8.1 一致:它原来对每张友方卡的回底都攻击一次。
- A3 / A11 / A12 直接影响的卡(继承者、转化者、手术、水下的异动、活动衣橱、监视者、地下室怪物)都在 1-2 个标准误内 —— 与 §8.7 的判断相同:修的是正确性,不是量级。
- RNG 消耗序列随池子大小改变,逐场结果与 10-06 导出不可比。

### 8.12 A13 Play 探针(2026-12-13)

用户明确要求后进 Play 实测:在商店阶段起测,`Application.runInBackground = true`(实测帧在走:进 Play 后 4 → 615 帧),效果段全部在**同一帧内**同步跑完,跑完恢复 HP / hpMax / 计数器 / 牌堆 / 揭晓区并销毁全部临时对象。跑了两轮,结论一致;第二轮起探针宿主逐例清理(第一轮的宿主跨用例累加,事件序列里出现重复计数,是探针的问题,不是引擎重复触发)、hpMax 同步设为 100。探针期间 Console 零报错;退出 Play 后场景未脏,没有产生任何文件。

- **机制段**(临时对象:Src1 上按 R1、S1、R2、S2、R3、S3 的顺序挂 6 个监听器;之后激活的 Src2 上挂 R4):
	- 注册顺序 = 激活时的组件顺序:`evRaise._listeners = [Src1#1, Src1#3, Src1#5, Src2#1]`。
	- `Raise()` → `R4 R3 R2 R1`(逆注册序:后激活的对象先,同一对象上后挂的先)。
	- `RaiseSpecific(Src1)` → `S1 S2 S3`(正组件序)。
	- 同一批监听器改用 `Raise()` → `S3 S2 S1`。
- **真实卡注册位置**:探针实例化了当时清单上的 14 张卡,监听器在各自事件列表里的位置都是 `#1 @pos=0`、`#2 @pos=1`(信仰增殖的 `OnMeRevived` 是另一个事件上的单独一个),即按组件顺序注册。COMBO_GRANTER、HEXBLADE 是探针之后全量静态扫描(117 个 prefab)补上的,没有进 Play 实测;它们同样挂在 `OnMeRevealed` 上,按同一机制适用。
- **端到端段**(走 `CombatManager.TriggerRevealedCardEffect`,探针监听挂在对应的全局事件上):

| 卡 | 牌堆设置(底 → 顶) | 探针事件序列 | 结果 |
|---|---|---|---|
| 圣骸 RIFT_REAPER | 刺人 TWIN_STRIKER ×1 + 信徒 RIFT ×3 | — | 刺人攻击 1 → 4;信徒剩 0;`FriendlyExiledByOwnerThisRound` 0 → 3 |
| 地下室怪物 KINGSLAYER | 刺人(友,墓区)、起始卡、刺人 ×2(敌) | `BURY REVIVE` | 敌方刺人 1 张入墓区;友方刺人复活到顶 |
| 唱诗班 SWARM_CURSER | 诅咒 JU_ON(敌)、信徒 ×2 | — | 诅咒攻击 0 → 3;牌堆里信徒 2 → 3 |
| 蜕皮 SACRIFICE_WEAKEST | 起始卡、刺人 ×2(友) | `BURY BOOST` | 入墓区的那张攻击 1 → 2 |
| 继承者 DECIMATION | 起始卡、刺人 ×3(友) | `BURY BURY BURY ATTACK ATTACK ATTACK` | 敌方 HP 100 → 94(攻击 2 × 3) |
| 伞菇人 DEATHBED_PORTER(移到墓区后直接调 `onMeBuried.RaiseSpecific`) | 蜕皮 ×1(友,墓区)、起始卡、伞菇人 | `ATTACK REVIVE` | 敌方 HP 100 → 98;蜕皮复活到顶 |
| 传教徒 SWARM_QUEEN | 刺人(友,墓区)、起始卡、刺人(敌) | `ATTACK` | 敌方 HP 100 → 98;生成信徒 2 个(攻击 2) |
| 切割的小丑 MILLBLADE | 起始卡、刺人 ×2(敌) | `ATTACK` | 敌方 HP 100 → 98;敌方 2 张全部埋葬 |

- **16 张卡的组件顺序 vs sim handler 顺序**(prefab 的 `m_Component` 顺序对照 `_handler40` 注册的 handler,全部一致):

| 卡 | 组件顺序 | sim handler |
|---|---|---|
| 收蛊人 CURSE_REVIVER | attack → revive enemy curse | `verb_attack` → `verb_revive`(敌方诅咒) |
| 带角面具 ELITE_REVIVER | attack → revive enhanced | `verb_attack` → `verb_revive`(被强化) |
| 一盒手指 GRAVE_HEXER | revive 1 friend → hex | `verb_revive` → `verb_enhance_enemy_curse` |
| 信仰增殖 RIFT_ACOLYTE | attack(攻击力 0,空操作)→ pro 1 rift;苏醒 wake pro 2 rift(实际数量 1) | 生成 1;苏醒生成 1 |
| 强行开启的门 CURSE_GARDENER | hex 1 → revive enemy curse | `verb_enhance_enemy_curse` → `verb_revive` |
| 窒息 CURSE_SUMMONER | revive 1 friend → revive enemy curse | `verb_revive` → `verb_revive` |
| 伞菇人 DEATHBED_PORTER | 揭晓 attack;遗言 deathrattle attack → porter revive phenomenon | 揭晓 `verb_attack`;遗言 `verb_attack` → `verb_revive` |
| 地下室怪物 KINGSLAYER | bury strongest enemy → revive 1 friend | `verb_bury_extreme_attack_40` → `verb_revive` |
| 蜕皮 SACRIFICE_WEAKEST | bury weakest → boost it | `verb_bury_extreme_attack_40` → `verb_give_min_attack_40` |
| 继承者 DECIMATION | decimate → attack x3 | `verb_bury_targets` → `verb_attack` |
| 切割的小丑 MILLBLADE | attack → mill per atk | `verb_attack` → `verb_bury_deck_top` |
| 圣骸 RIFT_REAPER | exile all rifts → boost per exiled | 逐个 `verb_exile` → `verb_enhance`(先后一致,数量口径见 A14) |
| 唱诗班 SWARM_CURSER | pro 1 rift → curse per rift | `verb_spawn_believer` → `verb_enhance_enemy_curse` |
| 传教徒 SWARM_QUEEN | attack → pro per atk | `verb_attack` → `verb_spawn_believer` |
| COMBO_GRANTER | attack → grant times 1 | `verb_attack` → 攻击次数 +1 |
| HEXBLADE | attack → curse per atk | `verb_attack` → `verb_enhance_enemy_curse` |

- **探针写法上的坑**(脚本留在会话临时目录 `%TEMP%\sim4audit\tools\a13_probe.cs`,不入库):监听器宿主要先建成非激活、配好 `@event` 再激活(激活中的对象上 `AddComponent` 会立刻跑 `OnEnable`,那时 `@event` 还是空的,之后不会再注册);挂在阵营事件(`RaiseOwner` / `RaiseOpponent`)上的探针宿主必须带 `CardScript`,否则引擎在 `GetComponent<CardScript>().myStatusRef` 处空引用;`onAnyCardAttacked` / `onAnyCardGainedAttack` 的触发点带 `?.`,grep 触发点时不能写死 `.Raise`;伤害会被钳在 hpMax 上,探针要连 hpMax 一起设。

### 8.13 Step 2 落地证据(2026-12-13,改前 vs 改后)

**方法**。与 §8.11 同一套对比脚本:已提交的 sim(`92abaeab` 的 blob)和工作区当两个模块加载,共用同一份卡池表(本步没有改卡池);同一串种子生成牌组(带替换的随机 10 张,轴批次有一半来自该轴),两边用同一个战斗种子各跑一遍;两边装同一个生成计数探针(一次调用要生成超过 2 万个信徒就中止并计为跑飞)。8 批 × 2000 场,10v10,HP 50,起始种子 `20261213`。脚本与日志在会话临时目录 `%TEMP%\sim4audit`,不入库。

**批次健康**。

| 轴 | 改前 有效 / 发散 | 改后 有效 / 发散 / 跑飞 | 平均回合 改前 → 改后 | 平局 改前 → 改后 | 强制平局(改后) | 单场最多揭晓 改前 → 改后 | 最慢一场(秒)改前 → 改后 |
|---|---|---|---|---|---|---|---|
| 均匀 | 1995 / 5 | 2000 / 0 / 0 | 4.7 → 4.0 | 360 → 419 | 18(回合 8、总揭晓 10) | 2321 → 1475 | 0.73 → 0.06 |
| 复活 | 2000 / 0 | 2000 / 0 / 0 | 5.2 → 3.4 | 284 → 382 | 5(回合 3、总揭晓 2) | 1467 → 1471 | 0.06 → 0.04 |
| 遗言 | 1999 / 1 | 2000 / 0 / 0 | 4.0 → 3.6 | 539 → 548 | 4(总揭晓 3、回合 1) | 939 → 1452 | 0.24 → 0.04 |
| 信徒 | 1997 / 3 | 2000 / 0 / 0 | 4.8 → 3.3 | 259 → 417 | 4(总揭晓 4) | 2132 → 1487 | 0.69 → 0.07 |
| 埋葬 | 1999 / 1 | 2000 / 0 / 0 | 5.4 → 4.8 | 302 → 292 | 4(回合 2、总揭晓 2) | 2872 → 1476 | 0.23 → 0.06 |
| 诅咒 | 1994 / 6 | 1999 / 0 / 1 | 6.0 → 6.2 | 405 → 513 | 125(回合 87、总揭晓 38) | 2910 → 1473 | 10.18 → 0.11 |
| 强化 | 2000 / 0 | 2000 / 0 / 0 | 3.5 → 3.1 | 597 → 699 | 3(回合) | 515 → 776 | 0.01 → 0.01 |
| 苏醒 | 2000 / 0 | 2000 / 0 / 0 | 4.4 → 3.5 | 444 → 527 | 5(回合 1、总揭晓 4) | 1922 → 1469 | 0.05 → 0.04 |

- 两版都没有异常。改前的 16 场发散全部是「超过 3000 次揭晓」;改后这一类消失,换成 168 场强制平局(留在样本里)和 1 场跑飞(A17)。
- 「单场最多揭晓」不含起始卡,改后都停在 1500 以下。耗时是 Python 单进程的墙钟时间。
- **读法**:表里的「平局」含假平局(A15),而且改后假平局更多,所以平均回合下降、几乎全部卡的胜率下行,主要是口径造成的,不能读成「去门让卡变弱」。逐卡胜率在 A15 落地之前不列榜。

**改动最大的一些卡**(胜率 改前 → 改后,括号内为标准误;伤害栏是每回合伤害):

| 轴 | 卡 | 胜率 | 伤害 / 回合 | 备注 |
|---|---|---|---|---|
| 复活 | 邀请的小丑 GRAVE_ROBBER | 50.1 → 39.0(1.6) | 3.5 → 11.1 | |
| 复活 | 雪糕筒人 UNDYING_WARRIOR | 47.3 → 39.0(1.6) | 2.5 → 3.8 | |
| 复活 | 蘑菇人 FINAL_ESCORT | 42.8 → 36.0(1.6) | 1.5 → 2.0 | |
| 信徒 | 唱诗班 SWARM_CURSER | 61.0 → 54.0(1.3) | — | |
| 埋葬 | 挣扎 DEATHBED_GRANT | 51.9 → 61.2(1.5) | — | A10:批量埋葬每张各攻击一次 |
| 埋葬 | 转化者 MASS_SACRIFICE | 29.9 → 35.1(1.5) | — | |
| 诅咒 | 电话机 SACRIFICIAL_SPIRIT | 46.7 → 39.3(1.6) | — | |
| 苏醒 | 鸡人 WOKEN_BLADE | 45.2 → 38.7(1.0) | 5.9 → 7.7 | |
| 均匀 | 模仿者 MIMIC_BLADE | 65.7 → 58.0(2.6) | 每场伤害 29.9 → 39.5 | |
| 均匀 | 以血布道 RELIC_HIVE | 37.3 → 43.9(2.6) | — | A9:攻击xN 每段都生成信徒 |

**A15 的量级**(同一批对局,用引擎的查法 —— 每次揭晓后查 HP —— 在内存里再跑一遍):

| 轴 | 改判场数 / 2000 | 自然平局 现状 → 每次揭晓查 |
|---|---|---|
| 均匀 | 399 | 401 → 2 |
| 复活 | 377 | 377 → 0 |
| 遗言 | 542 | 544 → 2 |
| 信徒 | 413 | 413 → 0 |
| 埋葬 | 275 | 288 → 13 |
| 诅咒 | 388 | 388 → 0 |
| 强化 | 695 | 696 → 1 |
| 苏醒 | 522 | 522 → 0 |
| 合计 | 3611(22.6%) | 3629 → 18 |

- 3611 场全部是「平局 → 分出胜负」(B 胜 1880、A 胜 1731),没有「胜负互换」,也没有「胜负 → 平局」。
- 没有一场以「双方都活着、比剩余 HP」收尾。
- 上表是在修正起始卡计数之前量的;在最终文件上重跑,改判场数与平局数完全相同。重跑多出 5 场(复活 1、诅咒 4)只是强制平局的原因标签从「总揭晓」变成「回合」—— 对比脚本里那种查法没有计入起始卡的揭晓,不是真实差异。

**A16 的触发面**(改后 sim,只读计数):越过 40 次揭晓的对局 —— 均匀 86.1%、复活 96.2%、遗言 94.0%、信徒 97.8%、埋葬 68.7%、诅咒 73.8%、强化 79.8%、苏醒 98.2%,合计 86.8%;打到回合序号 6 以后的 —— 合计 3.9%(埋葬 12.2%、诅咒 7.8% 最高);平均每边疲劳卡数 1.41 张,诅咒轴 3.80 张。(12-14:这是 A15 / A18 落地之前量的,对局普遍更长;落地后的触发面与实测影响见 §8.14。)

**A17 现场**(诅咒轴第 537 场,种子 `142329043`)—— **12-14 更正:这一场是 sim 的 A18 缺陷造成的,引擎里没有这个环**(见 A17 与 §8.14);以下记录保留。

- 牌组 A:模仿者、人头人、契约、天鹅、沉没、内心的黑暗、电锯人、门的邀请、窒息、苍蝇人。牌组 B:多重复活、蛊王、响应复活、契约、诅咒加深、恶化、骷髅诅咒、传教徒、爬行人、落寞小丑。
- 改后:第 5 回合第 280 次揭晓,传教徒(攻击力 12,582,332)请求生成 12,582,332 个信徒 → 跑飞闸;此前累计只生成 146 个信徒,HP 50 / 50。
- 诅咒攻击力的检查点(诅咒加深出手前):第 147 次揭晓 9.5 万、第 155 次 17.0 万、第 165 次 40.2 万、第 174 次 71.5 万、第 194 次 169.6 万、第 221 次 1758 万。
- 改前(`92abaeab`):同一副牌组、同一个种子,7 回合 3001 次揭晓后撞 3000 上限;牌堆里 17,700 个信徒,累计生成 14,951 个,单次最大生成请求 16,430;耗时 8.5 秒。

**自检与反向验证**。

- `--selftest-40` 五段全绿(改动后 5879 行,全 CRLF,无行首空格)。
- 每一项新断言都做过反向验证 —— 把旧行为在内存里装回去再跑,确认会失败:A14(圣骸按「这次放逐了几个」强化)、A10(去掉 `per_target`)、A9(用 `92abaeab` 的 `fire`)、A5(一次只关一道 —— 每回合上限 / 总上限 / 回合上限 / 跑飞闸,其余照旧兜底;另查标记归因与双上限同触发的顺序)、A2(装回旧的回合门包装)、A5 复核修正(装回「起始卡不计数」或「牌库排空判未决」)。
- 验证脚本不能一次关掉全部上限:去门之后预算上限是 sim 唯一的终止保证,全关会在互相复活的卡组上死循环。旧的 `verify_1b.py` 就是这么挂住的(它写在去门之前),已换成上面这种一次只关一道的写法。
- 子代理落地后的三处主会话修正:链守卫的上下文键从 `id(payload['card'])` 改成 `payload['card'].id`(`id()` 取的是对象地址,牌被放逐重建后可能复用);双上限同一次揭晓触发时先判回合上限(与引擎 `BudgetCapConclusion` 一致);一处注释残句。

**没有做的验证**:全部改动只有 sim 自检与批量对比,没有引擎侧实测(Play)。

### 8.14 Step 3 落地证据(2026-12-14,改前 vs 改后)

**范围**。§7 第 3 步:A15(每次揭晓后判死)、A16(生产疲劳)、A18(自伤攻击管道),外加 A5 的回合口径更正。代码由子代理(`flash-implementer`)按任务书落地,主会话逐行复核、独立验证并做批量对比;回放工具 `tools/outputs/_result_stats_replay.py` 的按边伤害监听同车对齐(血契的跳过只针对非自伤)。

**引擎规则的出处**(全部静态读源码,没有做 Play):

- 判死:`CombatManager.cs:917-921`(`RevealCards` 的确认分支,先于 `:929` 的落底);无头夹具每次揭晓后查(`RunBudgetSim.cs:208`)。
- 回合序号:`GatherDecks` 把起始卡接在成组牌堆末位(`:357-359`),即最上面;`CombatFlowTests`「Start Card should be at top (last index)」;`ForcedConclusionSettleTests`「the next reveal IS the automatic round-start reveal of round 1」;`CombatPerCardStatsTrackerTests`「value == 1 means no completed round yet」。开局这次揭晓计入 `totalCardsRevealed`(`RevealNextCardCore:1059-1060`),预算守卫在 `:1067` 读 `roundNumRef.value`。
- 疲劳:`CombatManager.cs:428-447`(两条触发的判定)、`:449-475`(先己方后敌方)、`StartCardShuffleEffect.cs:26-34`(先 +1、再判疲劳、再洗牌)、`CombatFuncs.cs:25-35` 与 `CardFactory.cs:142-167`(插到 index 0);`Assets/Prefabs/Cards/System/Fatigue.prefab`。
- 自伤攻击:`AttackEffect.cs:39-68`(血契只转化 `AttackTimes`;`:50-53` 的注释)、`:95-116`(`AttackSelfTimes` 直接 `DecreaseMyHp`)、`:167-191`(`RaiseAttackEvents` 的 `isSelf`)。行号按 12-15 的 HEAD 核对;`25f227eb` 改过 `AttackEffect.cs`,后两个函数各前移了 2 行,其余出处未受之后的提交影响。

**方法**。与 §8.13 同一套对比脚本:已提交的 sim(`f356877f` 的 blob)和工作区当两个模块加载,共用同一份卡池表;同一串种子生成牌组,两边同一个战斗种子各跑一遍;两边装同一个生成计数探针(单场要生成超过 2 万个信徒就中止并计为跑飞)。8 批 × 2000 场,10v10,HP 50,起始种子 `20261213`。另做一份**四档归因**:同一批牌组与种子逐层叠加 —— V0 = HEAD;V1 = 只修 A18(关闭疲劳、沿用 HEAD 的驱动器);V2 = 再加 A15;V3 = 再加 A16(即工作区)。脚本与日志在会话临时目录 `%TEMP%\sim4audit`,不入库。对比脚本输出里的「A%」与「bur」两列原来贴反了(本步复核时发现,已修);此前文档引用过的数字都不在这两列里。

**批次健康**。

| 轴 | 改前 有效 / 发散 / 跑飞 | 改后 有效 / 发散 / 跑飞 | 平均回合 改前 → 改后 | 平局 改前 → 改后 | 强制平局(改后) | 单场最多揭晓 改前 → 改后 | 最慢一场(秒)改前 → 改后 |
|---|---|---|---|---|---|---|---|
| 均匀 | 2000 / 0 / 0 | 2000 / 0 / 0 | 4.0 → 3.7 | 419 → 1 | 0 | 1475 → 246 | 0.06 → 0.01 |
| 复活 | 2000 / 0 / 0 | 2000 / 0 / 0 | 3.4 → 3.3 | 382 → 0 | 0 | 1471 → 389 | 0.04 → 0.01 |
| 遗言 | 2000 / 0 / 0 | 2000 / 0 / 0 | 3.6 → 3.5 | 548 → 3 | 0 | 1452 → 249 | 0.04 → 0.01 |
| 信徒 | 2000 / 0 / 0 | 2000 / 0 / 0 | 3.3 → 3.2 | 417 → 0 | 0 | 1487 → 835 | 0.08 → 0.03 |
| 埋葬 | 2000 / 0 / 0 | 2000 / 0 / 0 | 4.8 → 4.6 | 292 → 8 | 0 | 1476 → 255 | 0.06 → 0.01 |
| 诅咒 | 1999 / 0 / 1 | 2000 / 0 / 0 | 6.2 → 2.8 | 513 → 0 | 0 | 1473 → 147 | 0.13 → 0.01 |
| 强化 | 2000 / 0 / 0 | 2000 / 0 / 0 | 3.1 → 3.0 | 699 → 1 | 0 | 776 → 132 | 0.01 → 0.01 |
| 苏醒 | 2000 / 0 / 0 | 2000 / 0 / 0 | 3.5 → 3.3 | 527 → 1 | 0 | 1469 → 279 | 0.04 → 0.01 |

- 两版都没有异常。改前的 168 场强制平局与 1 场跑飞全部消失;平局合计 3597 → 14。
- 改后 A 方胜率占比 48.9% ~ 52.0%(每轴 2000 场里 A 胜 977 / 1013 / 1030 / 1031 / 986 / 1039 / 1015 / 989 场),同分布的双方接近对半。对称性探针(均匀轴 2000 场,另一条种子流,在工作区版本上跑):同一批牌组把双方身份互换后 A 胜 50.5%(不互换 48.9%);先手(第一张翻开的真卡是谁的)占优约 3 ~ 8 个百分点(先手是 A 时 A 51.5% 对 48.4%,先手是 B 时 B 53.9% 对 46.1%)。
- 「单场最多揭晓」不含起始卡。耗时是 Python 单进程的墙钟时间,单场数字受机器负载影响。

**三层归因**(16000 场,同牌组同种子;「改判」= 相对上一档胜负不同的场数)。

| 档 | A / B / 平局 | 强制平局 | 跑飞 | 相对上一档改判 | 平均回合 | 每场揭晓 |
|---|---|---|---|---|---|---|
| V0 HEAD(`f356877f`) | 6210 / 5992 / 3629 | 168 | 1 | — | 3.99 | 80.9 |
| V1 +A18 | 6201 / 6018 / 3779 | 2 | 0 | 1619(10.1%) | 3.46 | 69.2 |
| V2 +A15 | 8040 / 7947 / 11 | 2 | 0 | 3768(23.6%) | 3.46 | 56.2 |
| V3 +A16(工作区) | 8080 / 7906 / 14 | 0 | 0 | 1923(12.0%) | 3.44 | 56.3 |

- A18 单独的效果按轴:诅咒 32.4%、均匀 11.3%、信徒 10.9%、埋葬 8.9%、苏醒 6.7%、复活 5.6%、强化 3.1%、遗言 2.1%。它不改判死口径,平局反而略多(3629 → 3779)—— 推测是诅咒自伤变成真伤害后,同一轮里双方都死的场更多(这一句没有单独量,是推断);但强制平局 168 → 2、跑飞 1 → 0,诅咒轴平均回合 6.2 → 2.9、单场最多揭晓 1473 → 231。这就是 A17 撤回的依据。
- A15 再改判 23.6%(强化轴 34.5%、遗言轴 27.2%、苏醒轴 26.5%),平局 3779 → 11。
- A16 再改判 12.0%(苏醒轴 17.6%、信徒轴 15.2%),远大于落地前「每场少 1 点自伤」的估计 —— 判死改到每次揭晓之后,对局常常只差一两点伤害。触发面:76.1% 的对局拿到疲劳卡;每场 1.70 张(双方合计)、1.44 次疲劳揭晓、1.50 点疲劳伤害;回合疲劳在 5.6% 的对局里触发(埋葬轴 22.9%)。
- V3 相对 HEAD 合计改判 5133 场(32.1%)。
- A5 回合口径更正本身不改变这 16000 场里的任何一场(没有一场打到第 60 回合或 1500 次揭晓);它改变的是疲劳的时点(已含在 A16 一档里)。

**受影响的卡**(胜率 HEAD → 工作区,出场加权、双方合计,括号内为标准误)。平局消失会让同轴批次里几乎每张卡的胜率向 50% 回归(普遍 +8 ~ +20),所以只看相对关系:

| 轴 | 卡 | 胜率 | 备注 |
|---|---|---|---|
| 诅咒 | 契约 RELIC_BLOOD_PACT | 59.9 → 47.6(1.5) | A18:己方诅咒的自伤不再被血契吃掉;原来在诅咒轴排第一 |
| 信徒 | 契约 RELIC_BLOOD_PACT | 68.3 → 52.7(3.9) | 同上 |
| 均匀 | 契约 RELIC_BLOOD_PACT | 57.5 → 51.8(2.6) | 同上 |
| 诅咒 | 内心的黑暗 DOOM_HERALD | 42.9 → 63.5(1.5) | 该轴最高 |
| 复活 | 内心的黑暗 DOOM_HERALD | 57.4 → 71.1(1.6) | 该轴最高;每回合伤害 1.00 → 0.27 |
| 诅咒 | 饲咒 RELIC_ATTACK_HEX | 40.2 → 55.2(1.6) | 平局消失的回归幅度 |
| 诅咒 | 诅咒加深 DETERIORATION_4.0 | 42.6 → 57.7(1.6) | 同上 |
| 遗言 | 金针菇人 SPIKE_SKELETON_4.0 | 41.9 → 58.2(1.1) | 同上;每回合伤害 5.88 → 5.13 |
| 信徒 | 唱诗班 SWARM_CURSER | 54.0 → 68.9(1.3) | 同上 |
| 均匀 | 模仿者 MIMIC_BLADE | 58.0 → 73.9(2.6) | 每场伤害 39.5 → 26.0(对局变短) |
| 信徒 | 转化者 MASS_SACRIFICE | 28.3 → 35.6(1.3) | 仍是该轴最低 |

**自检与反向验证**。

- `--selftest-40` 五段全绿。新增:`selftest_sanity_40` 第 9 ~ 12 节(轮中一方死亡 / 同一级联双方死亡 / 揭晓计数触发 / 回合触发),`selftest_verbs_40` 的 A16 / A18 一节(疲劳卡自伤 / 血契不转化自伤 / 普通攻击仍被转化 / 自伤不触发以血布道)。预算用例按更正后的回合口径更新:空牌库 4 次起始卡揭晓(开局 1 次 + 3 个回合末)、总上限 5 次揭晓里只翻 3 张、回合上限在第 2 回合的第一次揭晓触发(只翻 12 张)、开局那次揭晓计入总数(上限 1 在第一次洗牌前触发)。
- 反向验证 —— 每项把旧行为在内存里装回去,对应用例失败:轮末查血(第 9 节:翻开 3 张)、血契转化自伤(HP 25 / 25)、关闭揭晓计数触发、关闭回合触发、疲劳卡无效果、回合上限回到 `round_num - 1`(每回合上限用例:第 3 回合末 40 次揭晓)、不数开局起始卡(空牌库:3 次)。恢复后五段仍全绿。
- 独立手算:回合疲劳在 5 / 6 / 7 / 8 回合上限下分别插入 0 / 1 / 2 / 3 张、翻开 0 / 0 / 2 / 6 次;空牌库 + 阈值 3 的揭晓触发在第 2 回合末命中;开关 `SELF_ATTACK_COUNTS_AS_FRIENDLY_40` 两种取值下三张被动的反应;18 场真实对局的 HP 守恒与疲劳卡数量守恒。

**任务书里的错误(主会话写的,子代理执行)**。一共错了 5 处:测试 9 的胜者方向写反;测试 11 的索引差值漏算了上一张卡的落底(+3 不是 +2);测试 13d 的诅咒攻击力为 0 时整段是空测;测试 12 的 HP 期望算错;**回合疲劳公式** —— 任务书原本是对的(`round_num + 1 > 阈值`),主会话中途「更正」成了错的(`round_num > 阈值`),复核时回读引擎测试才发现。前四处子代理自己提出并在落地前改正;第五处连同 A5 的回合口径由主会话在复核时改正。

**没有做的验证**:全部改动只有 sim 自检、反向验证与批量对比,没有引擎侧实测(Play)。

**12-15 提交补记**。

- **提交范围**:sim 按差异块拆开,只提交第 3 步的 23 块(`tools/outputs/_result_stats_replay.py`、台账、本清单整文件提交);工作区的 sim 里另一个会话的 5 块「最小攻选择器」改动留在工作区(A19)。
- **提交版单独验证**:把暂存区的 sim 取出来,对着**已提交的** prefab 数据跑 `--selftest-40`,五段全绿。对着工作区的 prefab 数据则红 —— 原因是工作区里未提交的卡表刷新(§6);HEAD 版 sim 在同一处同样红,与第 3 步无关。
- **疲劳卡与强化类(A16 的未核实项,12-15 结案)**:用户告知已查证并修改。两个「攻击力最低」入口原来会选中疲劳卡,已改成实体过滤(引擎 + sim,未提交,A19)。实测(已提交的卡表数据,8 批 × 1000 场,10v10 HP50,起始种子 `20261213`):只含第 3 步 —— 拿到疲劳卡的对局 75.7%,疲劳揭晓 11323 次、疲劳伤害 11798 点(比值 1.042,195 场对不上);加上修复 —— 疲劳揭晓 11432 次、疲劳伤害 11432 点(对不上的场 0)。胜负改动 297 场(3.71%):均匀 27、复活 15、遗言 9、信徒 19、埋葬 76、诅咒 16、强化 109、苏醒 26(每轴 1000 场)。两版都没有强制平局与跑飞。
- **契约卡面描述**(`25f227eb`):「被动:友方攻击敌方时不再造成伤害,而是强化等量敌方诅咒」,与 A18 的引擎规则一致(只有对敌方玩家的攻击被转化)。

### 8.15 卡表同步 + A20 落地证据(2026-12-15)

**范围**。sim 跟上 12-15 提交的卡表(`6da2b3b1`),同步时新查出 A20(强化池含源卡自身)并一起落地。主会话自己改、自己验证,没有派子代理;引擎侧没有改任何东西。

**7 张卡的接线核对**(prefab 监听器 → 容器,逐张;结论:sim 的 handler 都不用改)。

| 卡 | 卡表改动 | 揭晓 / 苏醒时接的效果 | 有没有攻击容器 |
|---|---|---|---|
| 灯人 WAR_TRAINER | 实体,攻击 1 | 强化 2 友方实体 | 没有 |
| 施洗者 RIFT_PRIEST | 实体,攻击 1 | 生成 1 信徒 + 给 1 友方 +1 攻击 | 没有 |
| 落寞小丑 CURSE_THIRST_SHAMAN_4.0 | 实体,攻击 1 | 友方实体的攻击力 += 敌方诅咒的攻击力 | 没有 |
| 地下室怪物 KINGSLAYER | 实体,攻击 1 | 埋葬最强敌方 + 复活 1 友方 | 没有 |
| 见证人 REVIVE_SUMMONER | 实体,攻击 1 | 复活 1 友方 + 生成 1 信徒 | 没有 |
| 螳螂人 WOKEN_HEX | 实体,攻击 0 | 蛊 1;苏醒:蛊 2 | 没有 |
| 转化者 MASS_SACRIFICE | 实体,攻击 1 | 献祭 + 生成 | 没有 |

sim 的卡表是运行时读 prefab 的,类型与攻击力自动跟上;变成实体后这 7 张自己揭晓时不多出攻击(独立检查:7 张各自单独被揭晓,HP 不动、不发攻击事件)。

**A20 的事实**:`StatusEffectGiverEffect.includeSelf` 默认 0;`CollectFriendlyCards` 在这个旗标下跳过 `myCard`,揭晓区的卡只在 `includeSelf || revealZone != myCard` 时才加入。4.0 三池里脚本名含 `Giver` / `Enhance` / `Reaction` / `AttackGain` 的友方增益块共 20 个,全部序列化 `includeSelf: 0`(验证脚本逐块扫描并断言)。sim 的 `verb_enhance` 原来从 `deck_pool_40`(全牌堆 + 揭晓区卡)取候选,不排除源卡。

**方法**。与 §8.13 / §8.14 同一套对比脚本,四个档:V0 = 已提交的 sim(`60a48b69`)+ 刷新前的 prefab 树;V0A = V0 + A20;V1 = 已提交的 sim + 刷新后的 prefab 树;V2 = V1 + A20(= 工作区)。同一串种子生成牌组,各档同一个战斗种子。8 批 × 2000 场,10v10,HP 50,起始种子 `20261213`。刷新前的 prefab 树取自 `a60695a0` 一档的归档(`git archive`)。脚本与日志在 `%TEMP%\sim4audit\s4`,不入库。
**口径更正(同日晚,主会话自纠)**:这一节的原始跑法在均匀轴上给双方发了同一颗字符串种子,那 2000 场全是**镜像对局**(双方牌组完全相同,容易拖成鏖战)。下面的四档表、改判表、受影响卡表都已换成两侧独立发牌的重测值(三个工具各复制一份、只改发牌那一行:`card_refresh_impact_fair.py` / `card_refresh_impact_clean_fair.py` / `a20_old_table_fair.py`;「V0 → V1 刷新在旧强化规则下」这一格没有重测)。强化轴的直接读数与自落比例不涉及均匀轴,不变。结论不变:刷新约改判 13%,A20 在新牌表上约改判 10%。

**四档合计**(16000 场)。

| 档 | 牌表 | 强化池 | A / B / 平局 | 不健康 |
|---|---|---|---|---|
| V0 | 刷新前 | 含源卡 | 8110 / 7879 / 11 | 0 |
| V0A | 刷新前 | 不含源卡 | 8101 / 7889 / 10 | 0 |
| V1 | 刷新后 | 含源卡 | 8048 / 7943 / 9 | 1 |
| V2 | 刷新后 | 不含源卡 | 8018 / 7975 / 7 | 1 |

**改判场数**(相对前一档,每轴 2000 场)。

| 轴 | 卡表刷新(两侧都按正确规则,V0A → V2) | A20,旧牌表(V0 → V0A) | A20,新牌表(V1 → V2) |
|---|---|---|---|
| 均匀 | 210 | 84 | 169 |
| 复活 | 220 | 52 | 126 |
| 遗言 | 133 | 158 | 186 |
| 信徒 | 318 | 48 | 220 |
| 埋葬 | 237 | 59 | 110 |
| 诅咒 | 203 | 53 | 241 |
| 强化 | 496 | 281 | 451 |
| 苏醒 | 247 | 58 | 131 |
| 合计 | 2064(12.9%) | 793(5.0%) | 1634(10.2%) |

- 卡表刷新若在旧的(含源卡的)强化规则下量,原跑法是 2388 场(14.9%),独立发牌后没有重测;两个效应混在一起,所以表里用的是 V0A → V2。
- A20 的直接读数(强化轴 2000 场,把旧池装回去数强化落点):旧牌表 25105 次强化里 1165 次落在源卡自己身上(4.6%:骨匠 896、遗赠 269);新牌表 27356 次里 3992 次(14.6%:落寞小丑 1544、施洗者 830、灯人 721、骨匠 677、遗赠 220)。刷新让三张强化类卡变成实体,缺口从「偶发」变成「常态」。
- 不健康 = 强制平局或发散,四档各 3 ~ 4 场;没有跑飞。

**受影响的卡**(V0A → V2,出场加权、双方合计,括号内为标准误;只列变动超过 1.5 个标准误的)。

| 卡 | 胜率 | 备注 |
|---|---|---|
| 施洗者 RIFT_PRIEST | 57.1 → 54.0(0.7) | 改成实体 |
| 灯人 WAR_TRAINER | 56.3 → 53.4(0.9) | 改成实体 |
| 落寞小丑 CURSE_THIRST_SHAMAN_4.0 | 48.7 → 46.8(0.8) | 改成实体 |
| 吊饰 GRAVE_FIST | 55.1 → 53.2(1.0) | |
| 响应复活 RELIC_CURSE_REVIVAL | 47.4 → 45.7(0.9) | |
| 大量复活 MASS_REVIVER | 49.3 → 47.7(1.0) | |
| 禁药 RELIC_TRAINER | 54.1 → 52.7(0.9) | |
| 监视进行中 RIFT_REVIVER | 46.3 → 45.0(0.8) | 改名 |
| 恶魔 SNOWBALL | 54.1 → 55.7(0.9) | |
| 爬行人 REANIMATOR | 44.0 → 45.8(1.0) | |
| 模仿者 MIMIC_BLADE | 70.0 → 72.3(1.1) | |

- 三张改成实体的强化类卡胜率都降了 1.9 ~ 3.1 个百分点,施洗者与灯人超过 3 个标准误、落寞小丑 2.4 个。原因没有单独量,推断是两条:它们从此会被敌方的「实体」类效果(蛊、带实体过滤的献祭与埋葬)选中;它们也和真正的攻击卡一起分摊友方的强化。
- 另外 4 张(KINGSLAYER / REVIVE_SUMMONER / WOKEN_HEX / MASS_SACRIFICE)与另外 3 张改名的卡都在噪声内(±1.7 以内)。超过 1.5 个标准误的只有表里这 11 张(全量过滤,不是只看头尾)。
- A20 单独的影响(新牌表上把含源卡的旧池装回去、相对修好之后):电锯人 UNFINISHED_ROBOT_4.0 +2.2、增生 UTILITY_TAG_CURSE −2.1、灯人 −2.0、落寞小丑 −1.8、精明 UTILITY_HALFPRICE_1 −1.5、爬行人 −1.3;旧牌表上各卡都在 ±1.1 以内。

**自检与反向验证**。

- `--selftest-40` 五段全绿(16 条 PASS)。`selftest_verbs_40` 的改动:写死的卡表数值改成读卡表(`base_atk`);灯人不再是 0 攻现象的样例,换成降灵会 SPIRIT_CALLER;7 张卡的谓词断言改为实体;新增一节(A20 + 无攻击容器)。
- 反向验证(把旧行为在内存里装回去,对应用例必须失败):含源卡的旧池 → 失败在「单独:强化类不强化自己」;灯人揭晓时攻击 → 失败在「无攻击容器:揭晓不造成伤害」。恢复后五段仍全绿,注册表里的 handler 指回原函数。
- 独立手算(不经过自检):卡表事实(7 张实体、攻击力 1 / 1 / 1 / 1 / 1 / 0 / 1、攻次 0);7 张各自单独被揭晓不掉血;灯人 / 施洗者 / 骨匠单独 → 不强化任何人,旁边放一张连体人 → 连体人拿到全部数值(2 / 1 / 1);落寞小丑的敌方诅咒加成全部落在另一张实体上(字面路径 5 点、快速路径 250 点);遗赠在墓区时强化不选自己;引擎侧 20 个增益块全部 `includeSelf: 0`。
- 两条反向检查最初**不敏感**(把旧行为装回去后自检仍绿):一条是断言依赖随机抽签(源卡只是候选之一),另一条是补丁打在模块属性上、而 handler 注册表持有的是原函数对象。改成「源卡是唯一候选」的确定性断言、补丁改打注册表之后才生效。这是本步唯一一次验证返工。

**没有做的验证**:全部是 sim 自检、反向验证与批量对比,没有引擎侧实测(Play);卡表刷新本身是另一会话做的,本会话只核对了接线与 sim 的跟随。

### 8.16 Step 4 落地证据(2026-12-15 主体 → 12-16 A22 + A6 补件收尾,已提交)

**范围**。A4(HP 钳 0 + 实际掉血入账)、A6(强化屏蔽 + 解析器实时读取补件)、A7(触发顺序)、A8(组件级复活门)、A21(咒速时点)与 A22(爬行人引擎侧接 `AttackResolverSource`)。12-16 用户拍板 A22 后,先落引擎 prefab 与测试、再完成 A6 补件,重跑全部验证,与 rev.9 的 Step 4 合并成一笔提交。引擎改动只有 `REANIMATOR.prefab` 与 `AttackResolverSourceTests.cs` 两处;并行会话的未提交改动没有纳入。

**引擎出处**(12-16 在当前工作区重跑 `engine_pins.py`:27 条 PASS、0 失败;行号随并行会话清理会平移,这里锁符号)。A4:`HPAlterEffect.ProcessDamage` 的 HP 钳制、`DecreaseTheirHp` / `DecreaseMyHp` 的 `actualHpLoss`、全场仅两处 `RecordDamage`。A6:`CardScript.IgnoresAttackBuffs` 与 `ModifyAttack` / `ModifyAttackThisRound` / `ApplyAttackCore` 的 no-op 写口、`EffectScript.ApplyAttackCore` 的早返、`AttackGiverEffect` 各池预排除、`GraveRobberEffect` 的快照与清账、`AttackResolverSource` 的绑定 / 重算读数。A7:`GameEvent.Raise` / `RaiseSpecific`、`CombatManager.GatherDecks` 与 `TriggerRevealedCardEffect`、`CardTriggerOrderManager`、`BuryEffect` / `ReviveEffect` 的派发顺序。A8:`ReviveEffect.oncePerRound` / `_oncePerRoundSuccesses` 实例字段、gate 判定与每成功批一次扣费。A21:`RELIC_CURSE_HASTE.prefab` 的 `OnHostileCurseRevealed` → `AttackTimesGiverEffect.GiveRevealedCurseAttackTimes(1)`。A22:`REANIMATOR.prefab` 根节点现挂 `AttackResolverSource`(guid `8f0a3c2b9d1e4f5a6b7c8d9e0f1a2b3c`,唯一 term `source: 7`);引擎项 `AttackResolverSource.Source.RevivedFriendlyThisRoundCount` 与 `ReviveEffect` 的本回合复活计数。

**方法**。对比脚本 `step4_impact_final.py`(临时目录,基于 `step4_impact.py`):每一档都是最终源码现读、在内存里逐项关掉修正(累加,相邻两档只差一条)。B = 第 4 步之前的快照 `sim_sync_snapshot.py`;V0 = 全关(必须逐场等于 B);V1 = +A4;V2 = +A6 主体与实时解析补件(实时解析是 A6 语义的一部分,补件后 V2 已含);V3 = 再开爬行人实时读数(在 A22 落地后此档度量真实爬行人读者的影响);V4 = +A8;V5 = +A7;V6 = +A21 = 最终源码。8 批 × 2000 场,10v10,HP 50,起始种子 `20261213`,两侧独立发牌,同牌组同种子。日志 `step4_impact_final.log`。**基线成立:B 与 V0 所有总计一致、逐层改判 0 场,V0→V1 也 0 场。**
- **对比脚本自纠**:第一次 16k 跑的 V0 出现负血爆炸。根因是旧 handler 编进 `dict(mod.__dict__)` 的拷贝 namespace,后续把 `mod.attack_now_40` 换回旧函数不生效(旧 handler 的全局名字仍指向最终函数),不是 sim 真实退化。`old_handlers`、`stale_reanimator` 与重编函数现在都用 `exec(compile(...), mod.__dict__)` 直接查真实模块全局;调试确认 B / V0 无写值差后重跑全量。那次失败跑的数字已作废,日志已覆盖。

**合计**(16000 场)。

| 档 | A / B / 平局 / 不健康 | 伤害台账 | 终局 HP 为负的场数 | 最低 HP |
|---|---|---|---|---|
| B / V0 | 8018 / 7975 / 7 / 1 | 1345496 | 12310 | −952 |
| V1(+A4) | 8018 / 7975 / 7 / 1 | 1234386 | 0 | 0 |
| V2(+A6 主体+补件) | 8031 / 7960 / 9 / 1 | 1232977 | 0 | 0 |
| V3(+爬行人实时读数) | 8038 / 7953 / 9 / 1 | 1233444 | 0 | 0 |
| V4(+A8) | 8057 / 7933 / 10 / 1 | 1232139 | 0 | 0 |
| V5(+A7) | 8022 / 7967 / 11 / 1 | 1231615 | 0 | 0 |
| V6(+A21)=最终 | 8028 / 7961 / 11 / 1 | 1229674 | 0 | 0 |

**逐层改判**(相邻两档,每轴 2000 场;旧 rev.9 表的数字全部作废)。

| 层 | 均匀 | 复活 | 遗言 | 信徒 | 埋葬 | 诅咒 | 强化 | 苏醒 | 合计 |
|---|---|---|---|---|---|---|---|---|---|
| A4(V0→V1) | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0(0%) |
| A6 补件+主体(V1→V2) | 162 | 159 | 80 | 79 | 89 | 268 | 165 | 87 | 1089(6.81%) |
| 爬行人实时读数(V2→V3) | 16 | 53 | 4 | 16 | 6 | 0 | 3 | 5 | 103(0.64%) |
| A8(V3→V4) | 46 | 123 | 21 | 32 | 15 | 173 | 14 | 188 | 612(3.83%) |
| A7(V4→V5) | 58 | 33 | 35 | 28 | 113 | 100 | 49 | 9 | 425(2.66%) |
| A21(V5→V6) | 17 | 7 | 1 | 5 | 10 | 57 | 1 | 8 | 106(0.66%) |
| 整步 B→V6 | | | | | | | | | 1854(11.59%) |

- A4 零改判:sim 里没有规则读负血;A4 单独只改账本(少 8.3%,全是过杀),不改胜负。整步从 10.9% 重算为 11.59%,主因是 A6 档现在包含实时解析后由 969 场扩大到 1089 场。
- 每档不健康都是 1 场(总揭晓上限强制平局);基线 B/V0 的 7 场平局不变。

**复活来源**(awaken 事件,按来源卡 / 被复活卡是否同侧;B 与 V0、V1 相同,此处列 B→V6)。

| 来源 | B | V6 |
|---|---|---|
| 窒息 CURSE_SUMMONER · 友方 | 6419 | 5952 |
| 窒息 CURSE_SUMMONER · 敌方诅咒 | 48 | 2651 |
| 多重复活 NECROMANCER · 友方 | 10638 | 13287 |

**受影响的卡**(B→V6,出场加权、双方合计;超过 1.5 个标准误的 7 张,括号内为 se / σ / 出场 n)。

| 卡 | 胜率 | 备注 |
|---|---|---|
| 窒息 CURSE_SUMMONER | 47.2 → 52.0(0.9 / +5.5σ / 3230) | 敌方诅咒复活不再被友方复活用掉的那次门挡住 |
| 人头人 CURSE_EATER | 47.3 → 50.9(1.0 / +3.7σ / 2557) | 读值在攻击之前 + 实时读数 |
| 响应复活 RELIC_CURSE_REVIVAL | 45.7 → 47.6(0.9 / +2.1σ / 3335) | 复活来源变化 |
| 爬行人 REANIMATOR | 45.8 → 47.6(1.0 / +1.8σ / 2406) | A22 接入解析器并实时读数 |
| 落寞小丑 CURSE_THIRST_SHAMAN_4.0 | 46.8 → 45.3(0.8 / −1.8σ / 3950) | |
| 墓地诅咒 RELIC_GRAVE_CURSE | 41.6 → 40.0(1.0 / −1.7σ / 2521) | |
| 末日先驱 DOOM_HERALD | 64.2 → 62.3(0.8 / −2.3σ / 3257) | |

其余受关注卡的 B→V6 值:招魂者 68.4 → 69.3、模仿者 72.3 → 71.5、邀请的小丑 48.3 → 47.5、多重复活 47.9 → 48.6、恶化 50.6 → 49.6、武器灵 48.4 → 47.9、计划制定 50.9 → 52.4。后几张的原因没有单独量。

**自检、反向验证、独立手算、读取探针**。

- `--selftest-40` 五段全绿,18 条 PASS(`selftest_official_final.log`)。新增 A4 / A6 / A7 / A8 / A21 用例外,A6 的三条解析器用例覆盖:人头人在自己揭晓之外被攻击时读当前值;模仿者抄招魂者的实时值(缓存 1、实时 5);邀请的小丑按实时值选中并抄到 2。健全性段「12×X 牌组压力」对全部 90 个 handler cid 稳定通过(12 张模仿者同场不再展开阶乘路径;补件草稿单独跑 0.49 秒结束)。
- 反向验证 `verify_step4.py`:13 条旧行为分别装回去,对应用例全部失败,**0 条不敏感、0 条崩溃**,恢复后自检仍绿(`verify_step4_final2.log`)。补件后原先的两条反向检查(人头人先存后攻、爬行人先攻后读)会被新的实时读者逻辑盖住而变成不敏感;已改为关闭 `attack_now_40` 的实时求值(退回 `card.atk` / 关闭对应读者的安装),再次确认 13 条全部被检出。
- 独立手算 `handcheck_step4.py`(1200 场,不经自检;`handcheck_final.log`):独立再解析 prefab,27 张复活组件、四张解析器卡(含 REANIMATOR)与触发顺序配置和 sim 运行时读完一致。39495 次攻击事件都对应一次钳在 [0, 初始 HP] 内的 HP 写入,`actual` = 写入前后差;名义伤害 105928 / 实扣 92526(过杀 12.7%)。18298 次强化没有一次落在屏蔽卡上,回合末 2170 张屏蔽卡账本全 0。登记顺序 20706 张卡 0 场不符;220502 次派发(83168 条跨卡)全部满足引擎顺序。274 次带恶化的诅咒揭晓,攻次 = 1 + H×(r−1)。手算场景:5 ×3 打 HP 12 → 5 / 5 / 2;窒息三次 (友方, 诅咒) = (1,1) (1,2) (1,2);多重复活 [苏醒, 苏醒, 揭晓, 揭晓, 苏醒] = [1, 2, 3, 3, 4];爬行人打 [2, 3] 且作为唯一实体拿不到强化;人头人打 [3, 5]。`HAND CHECKS DONE, fails = 0`。
- 实时读取探针 `resolver_reader_probe_final.py`(1200 场,独立按 prefab 再算实时攻击力;`resolver_reader_probe_final.log`):`GRAVE_ROBBER` 揭晓 517 次、选到目标 466 次,最终 `attack_snapshot` 与独立实时值 466/466 一致,持值也 466/466 一致;同侧无敌人可抄 51 次;若退回旧的静态 `card.atk` 会有 1071 次不符。各解析器实际被读次数:人头人 1347、招魂者 979、模仿者 941、爬行人 1699。`attack_now_40` 最外层读 77176 次、连带重入总调用 88574 次,与独立实时值不符 **0** 次,`RESOLVER READER FINAL PROBE: PASS`。
- 引擎侧:Unity 强制编译成功(Assembly-CSharp-Editor.dll 新于源文件、`isCompiling=False`),EditMode `AttackResolverSourceTests` **17/17 通过**;新增真实 prefab 两条用例覆盖 `REANIMATOR` 的组件 / source 7 / 攻击属性 / 忽略强化,以及按持有者读取本方计数(敌方计数变化不影响)。`engine_pins.py` 27 PASS、0 失败;`fmtcheck.py` 对三个非 Unity 文本文件(sim、replay 包装、测试)CRLF+Tab+UTF8 全 OK(Unity YAML prefab 不在此规范内)。

**回放工具**(`_result_stats_replay.py`)。

- 第 4 步改了两处:`dmg_by` / `r_dmg` / `r_dmg_self` 读 `actual`;击杀判定从 `min(hp) >= 0 就淘汰` 改成 `> 0`(HP 钳 0 之后败方正好是 0,原判定筛掉所有对局)。
- 12-16 用户拍板放宽候选回合下限。实测 `replay_distribution_final.log`(1400 场有胜者的击杀):回合 1~9 的场次 = 42 / 447 / 418 / 290 / 115 / 46 / 22 / 11 / 4,12 回合 1 场;下限 10 得 0 个。把下限改为 **4**(上限 40 不变)后区间内 8 个候选(下限 1~3 为 10 个),`replay_check_final.py` 选出 pick 0 通过全部 8 项:败方 HP 正好 0(A 0 / B 6)。A 侧掉血 50 = 整本账敌方 33 + 自伤 17;有行卡只有 33 + 12,缺的 5 点是 `SYSTEM_FATIGUE@A->A` 无行卡,行 + 无行卡 = 50。B 侧掉血 44 = 敌方 44 + 自伤 0,有行合计也正好 44。无 tripwire 丢弃、无异常、逐回合曲线加总等于行合计。日志 `replay_check_final.log` 的 `REPLAY CHECK DONE, fails = 0`。
- 仍未重出 `tools/outputs/result_stats_demo_match.json`(12-07 旧数据保持不变);已知缺口仍记录:疲劳卡没有行(`SYSTEM_FATIGUE` 不走 `card_generated`),回放核对时要把它的伤害单列补齐;`meta.hp_max` 仍写死 50;批量行 tripwire 的非零来自血契转化。这些是后续 B / 回放演示工作,不在本笔。

**没有做的验证**:全部是 sim 自检、反向验证、独立手算、实时读取探针、批量对比与源码 pin,加上 A22 的两条 Unity EditMode prefab 接线测试(17/17);**没有引擎侧 Play Mode 实测**,也没有重出演示 JSON。

### 8.17 Step 5 落地证据(2026-12-17,工作树)

**状态**:B1 + B2 + B3 + B4 + C3 + C6 已在工作树完成并通过本地验证;尚未提交。改动仅 `tools/scripts/one_deck_damage_sim.py`、`tools/outputs/_result_stats_replay.py`、新增 `tools/scripts/test_sim40.py`、`docs/Sim4_Approximation_Ledger.md`、本清单。未改引擎 / prefab / Unity 测试,未跑 Unity 或 Play Mode。

**B1 + B4 · 统计层并入主源**。`CombatStats` 现在直接维护原先只在捕获工具里的按边、按回合桶:`reveals_by`、`dmg_by`、`attacks_by`、`awakens_by`、`revive_sources`、`burials_by`、`generated_by`、`enh_by`、`enh_giv_by`、`enh_rec_by`、`gen_src_by`、`max_hit`、`drop` 计数及 `r_dmg/r_dmg_self/r_buried/r_rev/r_gen/r_enh`;另加 `triggers` / `r_trig`。`settlement_rows_40(stats, deck_a, deck_b)` 统一生成 10 个结算指标 × 边 × 回合的行,`run_batch_40` 每条 sink 记录的 `stats['rows']` 直接可用;`_result_stats_replay.py` 从 448 行降到 236 行,只保留 HP 轨迹探针、选场、计分与 JSON 输出,不再有 `PerSideStats`、重复的 `enhanced` 订阅或自带桶。一次强化只记一笔:冒烟样本 `JU_ON(A).enhRec = 46` 等于唯一来源 `RELIC_TALLY(B).enhG = 46`,旧的双计会得到 92。因统计值纠正,旧 rev.10 记录的「8 个候选」是用翻倍口径算的;按新口径同一冒烟扫描得到 **2 个候选**,pick 0 仍通过并成功输出 JSON。

**B2 · 容器触发数**。`_load_container_wiring_40` 运行时解析 prefab 的 `GameEventListener → CostNEffectContainer` 接线;`CARD_POOL_40[cid]['containers_by_event']` 保存每卡每事件容器数,`CONTAINER_WIRING_40` 保存事件、费用方法、`gateSource`/`batchContextSource` 等元数据。口径与计划一致:原始 `reveals` / `reveals_by` 保留;`triggers[(cid,边)]`、`r_trig[(cid,边,回合)]`、`triggers` 行字段只计通过费用和链守卫的容器调用,效果落空仍计。`EventBus40` 新增 `after_shuffle` 时机,在 `shuffle_round_40` 的 `round_end`/`round_start` 边界之后派发;`shuffle_round_40` 已将新 per-round 计数归零并重新触发。

- **接线对照**:运行时 `CARD_POOL_40` 有 112 张(排除 `SYSTEM_INCREASE_UPGRADE_CAP`,它是旧 §8.9 的 113 张中多出的那张)。112 张的容器数分布 **0/1/2/3 = 18/39/48/7**,总容器数 **156**,其中 94 张至少有 1 个容器;另有 token `JU_ON` 1 个、`RIFT` 2 个,合计 159 个。`DOOM_HERALD`、`GRAVE_MILLER`、`GRAVE_TOGETHER_4.0` 各 3 个揭晓容器;`GRAVE_DREDGER` 等 2 个;`DEATHBED_PORTER` 为 `OnMeRevealed:1` + `OnMeBuried:2`。逐 handler 对照确认多出的容器均为已知多容器卡、`FINAL_ESCORT` 的嵌套 `BeforeStartCardReveal`、`SYSTEM_INCREASE_*` 的商店购买,或 token;没有未解释的事件缺失。
- **事件与阵营**:`OnMeRevealed/OnMeBuried/OnMeRevived/OnMeGainedAttack` → revealed/any_buried/awaken/enhanced;`OnHostileCurseRevealed`、`OnFriendlyCardBuried`、`OnFriendlyCardRevived`、`OnFriendlyCardGainedAttack`、`onAnyFriendlyCardAttacked`、`OnFriendlyCardExiled` → 对应事件 + 引擎同款阵营谓词;`BeforeRoundFinished` → round_start,`BeforeStartCardReveal` → round_end;`AfterShuffle` → after_shuffle;`OnMeBought` 属战斗外。被动反应沿用 `EventBus40` 的 `per_target`/守卫;`RELIC_GRAVE_CURSE`、`RELIC_BLOOD_PACT`、`RELIC_GRAVE_LORD`、`RELIC_RIFT_OVERRIDE` 是只计数、无 handler 的 4 张 AfterShuffle 被动;`RELIC_CURSE_HASTE` 与 `EXILE_BERSERKER` 的额外事件由专门计数器补上。
- **费用与守卫**:`RIFT_GUIDE_4.0` 无信徒不计数,有 `RIFT` 时计 1 并放逐信徒;`RIFT_REVIVER` 门耗尽不计,开放时计 1;未知费用方法会抛错而不是静默漏计。反应计数在 `EventBus40` 接受调用后、实际 handler 执行前完成,不改变 handler 是否产生效果。
- **测试值**:`DOOM_HERALD` 单次揭晓 `reveals=1`、`triggers=3`、行 `trig=3`、`rounds.trig=[(1,3)]`;`GRAVE_DREDGER` 的容器分布为 2;`TWIN_STRIKER` 三段攻击(每段 3 段伤害)下三张攻击反应被动各计数 3;敌方诅咒揭晓时 `CURSE_THIRST_BEAST_4.0` 与 `RELIC_CURSE_HASTE` 各 1;一轮结束后 4 张 AfterShuffle 被动与 `RELIC_TALLY`/`RELIC_TRAINER`/`RELIC_WHITE_BANNER`/`RIFT_HATCHERY` 各计数 1。
- **边界**:AfterShuffle 被动与蘑菇人在 Unity 结算页上的实际显示仍未做 Play 目视确认(计划 §6 保留);本步只验证 sim 镜像与引擎接线/源码规则一致。

**B3 + C3 + C6**。既有 `CombatStats` 只在真实 `any_buried` 记 `burials_by`;新回归用 `BATTLE_HORN` 回底后再 `bury_card_40(HEXER)`:回底不给 `burials_by` / `r_buried` 加数,真实埋葬只让 HEXER +1。删除 `apply_static_passives_40` 及其调用;过期的 `hp == 29` 断言改为当前已提交卡表的 25;在既有 A9 攻击分段回归的三个被动上各加 `trigger_counts == 2`(并断言 `bus.fired['attack']==2`);清掉两个 handler 条件行的内嵌 Tab;重复的 `gen_by` 键随统一记录生成消失。`git diff --check` 对三个 Python 文件干净,全部 CRLF。

**终验输出**:

- `python -X utf8 tools/scripts/test_sim40.py` → **10 tests, OK**(日志 `%TEMP%\sim4_step5_tests_final.log`)。覆盖:运行时 prefab 接线分布;多容器触发数 vs 原始揭晓;回底非埋葬/真实埋葬;十张被动/反应与阵营;AfterShuffle;带费用容器;一次强化单账本;真实批量 sink 的行/回合/触发一致性。
- `python -X utf8 tools/scripts/one_deck_damage_sim.py --selftest-40` → 退出 0,**18 条 PASS**,五段全绿(日志 `%TEMP%\sim4_step5_selftest_final.log`),含新增 A9 反应断言和 90 个 handler 压力段。
- `export_matches_40(<临时目录>, sessions=1)` → 0.08 秒生成 4 个 jsonl 各 8 条共 **32 条记录**;每条 `stats['rows']` 都存在,行 `trig` 总和等于 `sum(stats['triggers'].values())`;行仍含 `rounds` 的 10 个键(`dmg,dmgSelf,trig,buried,rev,bury,gen,enhG,enhRec,genBy`)。
- `_result_stats_replay` 冒烟(把 `rp.HERE` 指向临时目录,未写入库 JSON):3.3 秒,7 批 × 200 场 = 1400 场,**2 个候选**,选 0 号(`bury`,5 回合,胜者 B,总揭晓 177);输出 22 行,行 `trig` 合计 **353** 与回合 `trig` 合计一致,meta 仍为 `B / 5 / 177`,`enh_recv_by_side={'A':46,'B':0}`。入库的旧 `tools/outputs/result_stats_demo_match.json` 和 demo HTML 未重出(归 B6)。

**未做**:Unity 编译 / EditMode / Play(本步没有引擎改动);`run_sim4.bat` 本身没有另外执行(其菜单 1 调用的 `--selftest-40` 已绿);归档、快照/reconcile、重导出、演示数据重出(第 6 步)。当前无提交。
