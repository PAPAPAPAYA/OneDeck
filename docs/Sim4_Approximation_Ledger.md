# Sim4 近似台账(Approximation Ledger)

- 日期:2026-09-09
- 范围:4.0 Common 试样(30 张)+ JU_ON 诅咒 token
- 语义基准:`docs/4.0_Glossary.md`(2026-08-28,含 2026-09-05 攻击每段触发裁定)
- 配套引擎:`tools/scripts/one_deck_damage_sim.py`(`--selftest-40` 为验收入口)
- 精度口径:**精确**=按 glossary 裁定与 prefab 序列化值直接建模;**近似**=语义正确但某细节未逐条核对 Unity;**未建模**=有效果但不进模拟

## 一、引擎级近似(影响全卡,逐卡不重复)

| # | 项 | 建模 | 精度 |
|---|---|------|------|
| E1 | 攻击目标 | 恒为对方玩家(本作无阻断/嘲讽位) | 精确 |
| E2 | 目标选取 | 省略谓词=随机(裁定:战斗中无玩家选择点) | 精确 |
| E3 | 强化 / 埋葬目标池 | **两个池**(2026-12-13 Step 1 拆开):强化池=全牌堆(含墓地)+ 揭晓区卡,**不含源卡自身**(2026-12-15,清单 A20:4.0 池 20 个友方增益块全部 `includeSelf: 0`,`StatusEffectGiverEffect.CollectFriendlyCards` 跳过 `myCard`),锚定 `CollectFriendlyCards`;**埋葬池=起始卡以上的活跃区**,不含墓区卡、揭晓区卡、被动与源卡自身(`BuryEffect` 各入口 + 4.0 池 `excludeSelf` 全为 1) | 精确(埋葬池 12-13 逐入口核对;强化池不含自身 12-15 逐块扫描 prefab) |
| E4 | 复活目标池 | 墓地侧(裁定:复活来源区),落牌顶并触发苏醒 | 精确 |
| E5 | 触发门控 | **没有每回合硬门**(2026-12-13 Step 2,清单 A2 / A5 / A9 / A10 / A14):同一(卡, handler)每次揭晓一代只触发一次,揭晓边界清零(`EffectChainManager.EffectCanBeInvoked`);攻击每一段结束时解除本段内触发的反应,下一段可再触发(`EndAttackSegmentScope`);`batchContextSource` 容器按不同的上下文卡各触发一次;链深度上限 99。复活组件的每回合计次(`ReviveEffect.oncePerRound`,**按组件实例**计 —— 2026-12-15 Step 4,清单 A8:组件表运行时读 prefab(`REVIVE_COMPONENTS_40`,27 张卡带复活组件、14 张带门),门键 = 卡 + 组件槽;窒息与多重复活各有一个带门、一个不带门的组件)与预算守卫照引擎:每回合第 200 次揭晓起本轮跳过效果;累计 1500 次揭晓(含开局那次起始卡揭晓)或引擎回合序号到 60(= sim `round_num`;第 60 回合的第一次揭晓就触发)→ 强制平局,不改 HP、无胜者。**判死(2026-12-14 Step 3,清单 A15)**:每次揭晓结算完就查双方 HP(`CombatManager.cs:917-921`),有一方 ≤ 0 即结束;同一次揭晓后双方都 ≤ 0 = 自然平局 | 精确(链守卫两条语义与三阈值逐条对过源码;回合序号的口径 12-14 更正过一次,见二·十六;疲劳见 E13) |
| E6 | 墓地语义 | 循环等待区(下轮洗回,非死区);放逐=唯一永久离场且回弹卡不进墓地不可复活。**揭晓后回底不是埋葬**(2026-12-13):只落位,不发 `onMeBuried` / `onAnyCardBuried` / `onFriendlyCardBuried`,不记埋葬计数与统计;遗言只在被效果埋葬(或「触发遗言」)时发动 | 精确 |
| E7 | 被动卡 | 每次洗牌强制置于起始卡下方墓地侧,永不被揭晓、不可被移动/复活/埋葬 | 精确(裁定级) |
| E8 | 信徒 token | RIFT,生成位置=**墓地侧**(源码实锤:CurseEffect 生成卡读回 combinedDeckZone[0]=牌堆底;要等下轮洗牌才会揭晓,本轮不进场)。节奏(用户确认 09-09):侍僧稳态 **+1/轮**(揭晓生成);被复活触发苏醒时**再 +1**。无硬上限,但当前伤害水平 2-4 轮终局,增殖不构成问题,暂不设护栏(12-13 补:sim 自有一道跑飞闸 `SPAWN_BLOWOUT_40`,用来让批量统计跑得完 —— 引擎战斗内没有数量上限;被闸拦下的场**不等于**引擎会卡死的场,见二·十五 / 二·十六) | 精确 |
| E9 | 诅咒 | (用户确认 09-09)JU_ON **非组内原生**:每卡组至多 1 张,只能由「强化敌方诅咒」效果生成(无则生成入敌方墓地侧、有则原地强化,放逐后可再生成);base ATK=0(prefab 实测),揭晓时攻击自身侧,靠强化成长;**自伤攻击**(2026-12-14,清单 A18;2026-12-15 用户拍板改规则):引擎里诅咒的自伤不经过血契转化;自伤也发 `onAnyFriendlyCardAttacked`(与普通攻击一样按攻击者阵营、每段一次,以血布道 / 饲咒 / 额外的关心三张被动都触发;`AttackEffect.RaiseAttackEvents()` 不再以 `isSelf` 排除),sim 照镜像(开关 `SELF_ATTACK_COUNTS_AS_FRIENDLY_40 = True`)。**咒速(2026-12-15,清单 A21)**:恶化 RELIC_CURSE_HASTE 的「敌方诅咒攻击次数 +1」挂在 `onEnemyCurseCardRevealed` 上,晚于诅咒自己的自伤 —— 触发它的那一下不吃加成;加成永久,同一张诅咒以后每次被揭晓都再加 1(每张恶化各一次) | 精确 |
| E10 | 苏醒 | 仅复活/延迟复活引发;回响回弹、置顶不触发(裁定);延迟复活落起始卡前一格 | 精确 |
| E11 | 不建模项 | 疲劳 / overtime 原记在这里,**2026-12-14 已建模**(清单 A16,见 E13)。仍未建模:护盾/Rest/Counter(3.0 遗留状态)、商店环境、回合结束触发与嵌套挂起(范围内无用例,框架已备 once 监听)。预算守卫已建模(见 E5) | 未建模(仅余上述几项) |
| E12 | 数值来源 | 多 term 攻击入口已备(self_atk/fixed);计数器型来源(攻击力=信徒数等)Common 未用 | 精确(范围内) |
| E13 | 疲劳 / overtime | (2026-12-14 Step 3,清单 A16)照生产参数(`fatigueRevealThreshold` 40 / `overtimeRoundThreshold` 5 / `fatigueAmount` 1):**累计揭晓正好第 40 次**时(含开局那次起始卡揭晓)、之后**每个回合开始前只要引擎回合序号 > 5**(即第 6 回合起),双方各在牌堆底(起始卡下方)插入 1 张坏兆 `SYSTEM_FATIGUE`;先插本场玩家的一侧,再插对面;都先于洗牌,所以要等之后的回合才会翻开(`CombatManager.cs:428-475`、`StartCardShuffleEffect.cs:26-34`)。疲劳卡不走生成卡登记,不发 `onFriendlyMinionAdded`。sim 常量 `FATIGUE_REVEAL_THRESHOLD_40` / `OVERTIME_ROUND_THRESHOLD_40` / `FATIGUE_AMOUNT_40`(0 = 关,是 sim 自己的约定;引擎里按回合的那条没有关闭值) | 精确(两条判定、插入位置、伤害对过源码与 prefab;没有 Play 实测。疲劳卡不被「强化 N 友方实体」选中已查证:引擎按实体过滤;sim 侧对应的最小攻选择器修复 12-15 已提交 `60a48b69`,见二·十六 / 二·十七) |

## 二、逐卡台账

### 攻击/遗言/苏醒系(精确建模)

| CID | 中文名 | desc | 精度 | 说明 |
|-----|--------|------|------|------|
| TWIN_STRIKER | 连体人 | 攻击x2 | 精确 | attack_times=2 来自 prefab extraAttackTimes |
| AVENGER_4.0 | 厉鬼 | 攻击x2;遗言:强化自身1 | 精确 | 遗言强化落墓地卡身,复活保留 |
| SPIKE_SKELETON_4.0 | 带刺的标本 | 攻击;遗言:攻击x2 | 精确 | 遗言攻击从墓地直接结算,卡留墓地 |
| SOLDIER_SKELETON_4.0 | 骸骨哨兵 | 攻击;遗言:复活自身 | 精确 | 遗言只受链守卫约束(每次揭晓一代一次),没有每回合限制(12-13 Step 2 去掉了 E5 的回合硬门) |
| WOKEN_BLADE | 尸变 | 攻击;苏醒:攻击x2 | 精确 | 苏醒攻击为独立一次 x2 结算 |
| WAKING_FIGHTER | 回魂尸 | 攻击;苏醒:强化自身1 | 精确 | |
| LAST_GIFT | 遗赠 | 攻击;遗言:强化2友方生物 | 精确 | 强化N=数值+随机1目标(E2);遗言的强化池不含自身(2026-12-15,清单 A20) |
| GRAVE_DREDGER | 掘墓人 | 攻击;埋葬卡组顶3卡 | 精确 | 埋卡组顶不触发揭晓 |
| GRAVE_FIST | 血祭 | 埋葬1友方;攻击 | 精确 | 埋葬池=活跃区友方,不含自身(12-13,prefab `excludeSelf=1`) |
| GRAVE_PUNCH_4.0 | 剜心祭 | 埋葬1友方;攻击x2 | 精确 | 同上;容器顺序按接线=先攻击后埋葬(12-13) |

### 复活系(精确)

| CID | 中文名 | desc | 精度 | 说明 |
|-----|--------|------|------|------|
| BEAST_REVIVER | 马戏团的地下室 | 攻击;复活1生物友方 | 精确 | |
| SPIRIT_CALLER | 降灵会 | 攻击;复活1友方现象 | 精确 | 「现象」=`cardType == None`,衍生物(RIFT / JU_ON)不算(12-13,`creatureFilter=Phenomenon`) |
| ELITE_REVIVER | 镀金圣髑 | 攻击;复活1被强化过的友方生物 | 精确 | 【被强化】=enhance_total>0 永久标记 |
| RIFT_SHEPHERD | 牧羊人 | 攻击;复活1张tag为[信徒]的友方卡 | 精确 | 谓词=信徒 tag 或 token 身份 |
| CURSE_REVIVER | 收蛊人 | 攻击;复活1敌方诅咒 | 近似 | 敌方无诅咒时失效;依赖 E9 组牌配比 |
| GRAVE_HEXER | 自行移动的箱子(旧名 降头师) | 复活1友方;强化1敌方诅咒 | 精确 | 非生物无攻击(09-08 重设计后);省略谓词=随机友方;诅咒生成同 E9 |

### 诅咒强化/信徒系(精确)

| CID | 中文名 | desc | 精度 | 说明 |
|-----|--------|------|------|------|
| HEXER | 蛊婆 | 攻击;强化2敌方诅咒 | 精确 | 专用动词:无诅咒则生成+强化(E9);诅咒在墓地则原地强化 |
| RIFT_ACOLYTE | 侍僧 | 攻击;生成1信徒;苏醒:生成1信徒 | 精确 | 生成入墓地侧(E8);稳态+1/轮、苏醒再+1(用户确认) |
| RIFT_INSECT_4.0 | 新皈依者 | 攻击;生成1信徒 | 精确 | 生成入墓地侧(E8) |
| SACRIFICIAL_SPIRIT | 活殉 | 埋葬1友方;强化4敌方诅咒 | 精确 | 非生物无攻击(09-08 重设计后);埋葬池=活跃区友方不含自身(12-13);诅咒生成同 E9 |
| BLACKSMITH_4.0 | 骨匠 | 攻击;强化1友方生物 | 精确 | 强化池不含自身(2026-12-15,清单 A20) |
| WAR_TRAINER | 灯人(旧名 开刃) | 强化2友方实体 | 精确 | 2026-12-15 卡表刷新起是**实体**(攻击 1);没有攻击容器,被正常揭晓时不造成伤害;可被「实体」类效果选中;强化池不含自身(A20) |

### 系统/商店卡(按机制建模)

| CID | 中文名 | desc | 精度 | 说明 |
|-----|--------|------|------|------|
| SYSTEM_INCREASE_HP_MAX | 沉魇 | 被动:生命值上限+4 | 精确 | 静态 hook,战斗 setup 时生效;仅 HP cap 模式有意义 |
| SYSTEM_INCREASE_DECK_SIZE_LITE | 长夜 | 卡位+1,放逐自身 | 精确 | takeUpSpace=0,战斗不实例化(AGENTS 规则) |
| UTILITY_INCOME_1 | 冥币 | 被动:收入+2 | 精确 | 商店被动,战斗零效果;占卡位稀释(E7 墓地侧常驻) |
| UTILITY_DISCOUNT_1 | 魇市赊账 | 被动:每重掷4次,随机商品降价2 | 精确 | 同上 |
| UTILITY_ODDS_1 | 魇市深处 | 被动:首个货架必为奇物架 | 精确 | 同上 |
| UTILITY_OPTION_1 | 魇市新摊 | 被动:商店货架+1 | 精确 | 同上 |
| UTILITY_REROLL_1 | 噩梦重播 | 被动:免费重掷次数+1 | 精确 | 同上 |
| UTILITY_SLOT_U_1 | 初魇 | 被动:首个货架必出1张✦✦卡 | 精确 | 同上 |

### Token

| CID | 说明 | 精度 |
|-----|------|------|
| JU_ON | 诅咒 token(用户确认 09-09):非组内原生,每卡组至多 1 张,仅由「强化敌方诅咒」生成(墓地侧入口,源码 CurseEffect combinedDeckZone[0] 实锤);揭晓时攻击自身侧;base ATK=0(prefab 实测),靠强化成长 | 精确 |
| RIFT | 信徒 token;无自体效果,墓地侧生成、循环占位;可被复活系/强化系按谓词命中 | 精确(E8) |
| SYSTEM_FATIGUE | 坏兆(疲劳 token;引擎生成,不进卡池;`Assets/Prefabs/Cards/System/Fatigue.prefab`):衍生物,攻击力 1,揭晓时对己方造成等量伤害(自伤攻击,见 E9);由 E13 的两条规则插入 | 精确(E13) |

## 二·五、机制理解确认(2026-09-09,用户逐条拍板,附源码定论)

| # | 项 | 结论 |
|---|-----|------|
| R1 | 强化反应 vs 被强化 | 「被强化:」触发词**无使用**;唯一被强化相关谓词=ELITE_REVIVER「被强化过的」;其余一律写「强化反应:」=该卡自身被强化时触发(自指)。观察者视角(如 WEAPON_SPIRIT「友方生物触发强化反应时」)按 desc 原文 |
| R2 | 延迟复活 | 触发苏醒(复活变体) |
| R3 | 回响X | **废弃不实现**:CURSE_ECHO 为备用卡,不在引擎池 |
| R4 | 生成卡落点 | 一切生成(信徒/诅咒/**复制自身**)均进墓地侧,统一 spawn_to_graveyard_40 |
| R5 | 「本回合」限定 | desc 带「本回合」→ 回合边界清一次(如 EXILE_BERSERKER 攻击次数、WEAKENING_FIELD 弱化);**无限定 → 永续**(如 COMBO_STARTER 强化反应:攻击次数+1 永久叠加)。判据=desc 原文,Unity 侧实现为 attackModThisRound/attackTimesModThisRound 槽位 |
| R6 | attackGrowth(源码定论) | =**永久攻击力变化累计账本**(CardScript.ModifyAttack:强化/弱化/转移/虹吸,stackable,combat 内不清);GetAttack=printedAttack+attackGrowth+attackModThisRound+墓地光环;attackModThisRound=本回合槽位,Unity 注释「cleared at each round start」;ELITE_REVIVER 的「被强化过的」谓词在 Unity 侧=attackGrowth>0(ReviveEffect:113),与 sim 的 enhance_total>0 同构。**注意**:弱化走同一账本可为负,U 批若引入弱化,【被强化】谓词需改带符号判断。**2026-11-26 分歧注记**:屏蔽攻击卡(IgnoresAttackBuffs:动态 resolver/夺攻快照/诅咒覆盖,plan-attack-buff-consistency-2026-11-26)在 Unity 侧 growth 账本恒 0(写口门+夺攻清账),强化对其为「免疫 no-op」;sim 的 verb_set_attack 是账本吸收差值、无此概念——涉屏蔽卡的 enhance_total 轨迹与 ELITE_REVIVER 池构成在两侧可分歧,复算需按 Unity 新语义。**2026-12-15 已对齐(Step 4,清单 A6)**:`verb_set_attack` 删除;解析器卡(人头人 / 招魂者 / 模仿者 / 爬行人)存 `resolved_atk`(不进账本),邀请的小丑的夺攻快照存 `attack_snapshot` 并清掉两个账本;屏蔽卡(`attack_masked_40`)不收强化、不被「所有实体本回合 −N」改写、不进友方给予池。伤害入账口径同日对齐(清单 A4):HP 钳 0,台账与统计记实际掉血。**2026-12-16 补件已对齐(清单 A6)**:四张解析器卡改由 prefab 运行时读入,`attack_now_40` 每次求值重算且按卡 id 缓存、重入回到持值;别的卡(人头人、模仿者抄最高攻、邀请的小丑的选牌与快照、最高 / 最低攻选择器)读到的都是实时攻击力,不再用上一次揭晓的旧值。1200 场独立探针 88574 次调用零不符,详见清单 A6。 |
| R7 | 攻击转化每段 | 源码测试实证:3 段攻击→3 次独立+1 强化(每次一段一个转化),与 09-05 每段触发裁定同构 |

## 二·六、R1-R7 全池 DB 验证(2026-09-09,全稀有度扫描)

**逐条验证结果**:
- R1 ✅:「被强化」全池仅 ELITE_REVIVER(谓词形态「被强化过的」);强化反应系=UNDYING_WARRIOR/COMBO_STARTER/SNOWBALL(自指)+WEAPON_SPIRIT(观察者「友方生物触发强化反应时」),零例外
- R5 ✅:EXILE_BERSERKER desc 已更新为双「本回合」(每放逐1友方计数、攻击次数均限本回合);COMBO_STARTER 无「本回合」=永续;BATTLE_HORN/COMBO_GRANTER/WEAKENING_FIELD 均带「本回合」;REVIVING_STRIKER 遗言「攻击次数+1」无「本回合」=永续成长,判据=desc 原文成立。⚠️ glossary「攻击次数+N」词条仍无条件写「本回合」,与实际口径不符,待维护
- R3 ✅ 扩大:CURSE_ECHO(回响)、**DELAYER(延后)、SOUL_SWAPPER(交换)均=备用** → U 批动词清单再删「延后/交换」两项
- 遗言触发两次/给予遗言永久化:RELIC_REQUIEM/RELIC_UNDYING_WILL **行已不存在**,全池零使用 → 仅框架备忘,不实现
- 相邻时(RELIC_TAINT)=备用 → 相邻检查不实现
- 延迟复活活跃使用仅 FUNERAL_WILL 一张(MASS_SACRIFICE 已改版为埋葬所有友方+生成信徒)
- JU_ON desc=「对自身造成[攻击力]点伤害」=攻击自身侧,与引擎模型一致 ✓

**数据修复**:REVIVING_STRIKER 生物列空缺(ATK=1+desc 有攻击,违反 生物⟺ATK非空)→ 已补「生物」

**U 批动词清单(收缩后)**:置顶(DEATHBED_PORTER)/复制自身(SLIME)/攻击力翻倍(UNFINISHED_ROBOT)/攻击力=X 六卡(GRAVE_GIANT/MIMIC_BLADE/CURSE_EATER/GRAVE_ROBBER/REANIMATOR/RELIC_GRAVE_CURSE 动态光环)/攻击次数+N 六卡/触发X的遗言(LAST_RITES/RELIC_DEATH_KNELL)/让墓地友方攻击(GRAVE_PUPPETEER/DEATHBED_GRANT)/延迟复活(FUNERAL_WILL)。RELIC 扩展写法保留:BLOOD_PACT(每段转化,源码已实证)/RIFT_OVERRIDE(效果改写)/GRAVE_LORD(墓地光环)/DEATH_KNELL(苏醒触发遗言)/TAINT 系(已废弃)

- DECIMATION 读法确认(09-09 用户拍板):埋葬数 = 6 − 本回合已埋葬友方数(防滚雪球上限);R 批建模按此

## 二·七、U 层扩批执行结果(2026-09-09)

- 范围:TRIAL_RARITY_DIRS += 1_Uncommon;卡表 78 张(36 生物/42 非生物);对数 normal+uncommon 全绿(78=78)
- **同步修复 7 处**:COMBO_STARTER DB rarity rare→uncommon(唯一 prefab 在 U 目录,rarity=1);EXILE_BERSERKER prefab desc 补第二「本回合」;MIMIC_BLADE prefab 补 MultiAttack tag;百怪入梦/窥魇镜/连魇/死寂的梦/魇影幢幢 5 张 desc 补「被动:」前缀 + DB tag [被动](前缀⟺tag 成对)
- **新发现并修正**:RIFT 信徒 desc=「复活 1 友方,去除自身」=纯复活器(此前 Common 批误建模为死重量)——「去除自身」按放逐建模;RELIC_RIFT_OVERRIDE(R 批)的「效果变为」改写对象即此
- **引擎重构**:Card40 攻击力账本三槽位(printed_atk/enhance_total 永久带符号/atk_mod_round 本回合)+ attack_times 双槽位;回合开始清本回合槽+计数器;【被强化】=enhance_total>0(带符号,弱化可打穿);新增 on_enhanced/on_round_start/on_events(门控自定义时机)与 passive_events(无每回合一门)注册路径;PASSIVE_PRESENCE_DEF 旗标机制(血契转化/信徒改写/提前发作/白骨王座光环/积尸气 set-aura 钩子就绪,R 批填卡)
- 新动词:攻击力=X(账本吸收差值)/翻倍(计为强化)/攻击次数+N(本回合/永续)/全体弱化(本回合槽)/复制自身(新基卡入墓地)/触发X的遗言(消耗每回合门)/让墓地X攻击/最高最低选择器;延迟复活/置顶已有原语
- 新计数器:本回合放逐友方数(狂信徒)、本回合埋葬生物数(血账)、本回合复活友方数(百鬼夜行)
- 台账 40 张 U handler + 5 张 utility 入 LEDGERED;覆盖 67 handler cid 全过 12×12 压力;守恒 30/30
- **修了三个真 bug**:verb_bury_deck_top 循环前一次性评估活区数,活区见底后 pop 到起始卡(埋了 START);GRAVE_ROBBER 敌方墓地池未滤被动;exile 不容忍揭晓区卡(信徒去除自身崩)
- R 层 backlog:2_Rare 32 张 + 稀有 utility;PASSIVE_PRESENCE_DEF 待填卡

## 二·八、卡片效果同步(2026-09-16,09-14/15 设计波落地)

漂移方向判定:DB 已是用户最新设计,落后方=prefab 残留字段+sim handler。同步内容:

- **攻击xN 削减波**(双例试 desc 均为普通「攻击」,prefab `extraAttackTimes` 残留 1):TWIN_STRIKER/AVENGER/GRAVE_PUNCH/RIFT_STRIKER/SNOWBALL/MIMIC_BLADE 共 6 张,sim 用 `EXTRA_ATTACK_TIMES_OVERRIDE` 显式归零并启动告警——**待用户在 Unity 侧把 6 张字段清零后移除覆盖表**(2026-10-06 拍板:清零方向作废,改路线 B 保留字段值,sim 删覆盖表,见二·十)
- **措辞波**:生物→实体、非生物→现象,谓词实现不变(cardType 判定),handler 无需改
- **机制变更**:侍僧=非生物无攻击(纯生成);降灵会=无攻击(纯复活现象);抬棺人遗言=攻击+复活1友方现象(原置顶删除);冥约「复活1友方到末尾」=延迟复活语义(落起始卡前一格,原语复用);狂信徒=每放逐过3友方+ATK 2→1;食尸鬼尾部加攻击;血账明确「每埋葬1友方」(owner 侧,与实现一致)
- **沉魇购买化**:「购买: 生命值上限+8, 放逐自身」——不再是战斗被动,physicalDeckCard=0 自动出战斗池,静态+4 钩子失效删除;长夜同波
- **6 张 R 卡下放 U,已建 handler**:蛊噬(强化2+每3攻再强化1,bonus 按初始强化后诅咒攻算,近似已注记)/报丧人(强化3,原4)/咒刃(每1攻强化1敌方诅咒,注意是强化非埋葬)/勾魂簿(敌方诅咒揭晓→埋1敌)/耳语唤尸(敌方诅咒揭晓→复活1友)/积尸气(旗标型,覆盖率检查已认)
- **出池**:战号/墓园空了升 R(prefab 移 2_Rare),handler 移除待 R 批重建;7 张 utility 进 LEDGERED
- 卡表 88 张(normal+uncommon 全量对数 88=88 全绿);覆盖 70 handler cid 压力全过;守恒 30/30
- 报告后台重跑中(无上限配置 40 轮×被动链,耗时显著上升)

- 同步过程中修了三个性能病态:①verb_bury_deck_top 一次性 range 活区见底 pop 到起始卡(正确性);②噬咒萨满逐点强化扇出(敌方诅咒攻被叠到数十万时单场 186s)→ n>200 改按比例分配+随机余数(近似,台账记);③咒刃逐点强化敌方诅咒(萨满互馈下 172M 次调用)→ 同目标纯 +N 精确折叠为单次 amount=n(O(1) 等价,非近似)。修后 10 场无上限战斗 224s→0.05s

## 二·九、R 层补齐 + 血量档改版(2026-09-16)

- TRIAL_RARITY_DIRS += 2_Rare;卡表 112 张全池,对数 112=112 全绿
- **同步修复**:QUAD_STRIKER prefab 补 MultiAttack tag(MCP 宕机,直改 YAML+Unity 聚焦自刷);BATTLE_HORN/MASS_REVIVER 确认升 R(DB rarity=rare),handler 迁移重建;什一抽杀 desc 改「埋葬4友方+攻击」且 ATK 3→2,extra=2 残留进覆盖表归零;百臂巨人 desc 掉「x4」但字段 extra=3+双侧 tag 多次攻击 → **保留 prefab 值**(与 6 张 xN 削减方向相反,字段为准;desc 待用户修);妖刀 desc 简化「友方被强化时:强化1该友方」
- 新 handler 17 张:什一抽杀(埋葬数=4−本回合已埋友方,新计数器 buried_friendly)/无头武生(遗言=永续攻次+1+自复活)/史莱姆(复制自身)/血肉磨坊/诅咒唱诗班(同目标+N 折叠)/黑圣母(生成信徒×ATK,字面)/血飨(放逐信徒×强化)/凌迟(埋卡组顶×ATK)/缝合人(翻倍)/安魂弥撒(触发墓地友方遗言)/阴婚(✦✦谓词)/集体自焚(埋全部友方逐张生成信徒)/以血布道/饲咒(友方攻击每段触发)/丧钟(苏醒触发遗言)/妖刀(被强化+1,链守卫防自激)/深魇入台账
- 旗标机制激活 5 张:提前发作/血契/伪经/白骨王座/积尸气(钩子 U 批已备,R 批零新码)
- **血量档改版(用户拍板)**:去掉无上限配置,改 HP25/HP50 双档;报告文件名 report_{6v6,6v6_hp50,10v10_hp25,10v10_hp50}.md;Win% 四配置全部有效
- **性能两坑修复**(无上限局残留问题在 HP 局复现概率低但已根治):噬咒萨满逐点强化扇出 → n>200 按比例分配+随机余数(近似);咒刃逐点强化敌方诅咒 → 同目标 +N 精确折叠 O(1)。10 场无上限战斗 224s→0.05s
- **归因级设计信号(数据实证)**:HP50 诅咒轴批次,收蛊人(攻=敌方诅咒攻)单场强化总量达 10^18 量级——咒刃×萨满×蛊婆互馈环把诅咒攻推上天后吞蛊人一刀即秒杀;归因/回归必须截尾或稳健统计

## 二·十、09-16→10-06 Unity 漂移同步(2026-10-06,路线 B 拍板)

背景:09-16 交接后 Unity 侧继续演进(每回合复活门禁 09-20/21、RIFT_GUIDE/WEAPON_SPIRIT 改名 *_4.0 09-19、无头武生遗言攻次 09-17、desc 规范 10-06 拍板「desc 一律裸写攻击,段数收引擎侧/ATK 角标唯一载体」)。以 prefab 实际接线为准逐项核对,sim 侧同步:

- **xN 覆盖表删除(路线 B)**:TWIN_STRIKER/AVENGER_4.0/GRAVE_PUNCH_4.0/RIFT_STRIKER/SNOWBALL/MIMIC_BLADE prefab `extraAttackTimes` 实测仍=1 且 10-06 desc 审计判合规 → 二·八的「削减卡清零」方向作废,6 张按 ×2 段模拟(sim 删 `EXTRA_ATTACK_TIMES_OVERRIDE`);二·九「什一抽杀 extra=2 归零」同步作废——DECIMATION 一直未被覆盖,sim 保留 x3
- **每回合复活门禁精确镜像**(Unity ReviveEffect.oncePerRound,09-20/21):`REVIVE_ONCE_PER_ROUND` 14 卡(SPIRIT_CALLER=2/RIFT_REVIVER=2/RELIC_CURSE_REVIVAL=3,其余 11 张=1);verb_revive 前置门检(门耗尽整批 fizzle),成功批次耗 1 充能(Unity ReviveChosenCards 按批计费),空坟不耗,round_num 懒重置;RIFT_REVIVER 同步 Unity CheckCost_ReviveGateOpen:门耗尽或无可放逐信徒时整个容器不触发(原 sim 无信徒仍复活,已修正)
- **池子口径**:装载器精确排除 SYSTEM_INCREASE_UPGRADE_CAP(添龛商店计量卡,战斗实例无效果;SYSTEM_INCREASE_HP_MAX/_DECK_SIZE_LITE 有战斗钩子,保留),池子维持 112
- **cid 改名**:RIFT_GUIDE→RIFT_GUIDE_4.0、WEAPON_SPIRIT→WEAPON_SPIRIT_4.0(4.0 段注释+注册 4 处;3.0 段同名卡、LINGER_CIDS、旧报告文本不动);NECROMANCER 稀有度 Uncommon→Rare 随卡表重导自动修正
- **快照/验证**:notion_full_snapshot_2026-10-06.json 重拉(119 行,按 rarity 分段查询规避 Notion SQL 分页截断);reconcile ZOMBIE(默认卡,在 _Default cards/,不入 sim 三个稀有度目录)加 DEFAULT_CARD_CIDS 豁免后仅剩 1 项 FAIL:**AVENGER_4.0 多次攻击 tag prefab 缺失**(DB 于 09-16 之后新增,prefab myTags 仍 [遗言,强化],其余 7 张 xN 卡双侧一致——Unity 侧待补,唯一未决漂移);六段自测全绿;四配置报告 200 sessions 重跑(6v6: uniform 199/200,漂移战斗 4→1)
- **新设计信号**:模仿犯 ×2(复制友方最高攻 + 双段攻击)在 6v6 裸强度表冲到 15.95 Dmg/Round,远超第二名——路线 B 数值面最大变化,归因时重点核查

## 二·十一、归因 Step2 两卡组合枚举(2026-10-06)

- **工具**:`--pairs-40 --seeds N`(run_pairs_40/flag_match_40/write_pairs_summary):6328 组合 × 3 种子 × 2 配置 = 36630 场,镜像对卡组(双方各持同两卡对半混编);每行落 `tools/outputs/sim4/pairs/pairs_<config>.jsonl` 含 flags;汇总 `pairs_summary.md`
- **非终止核对(用户预期:门禁后无无限组合)成立**:diverged 全部 2741 场同因 `max_reveals exceeded (3000)`(L0 揭晓预算兜底,典型 = 勾魂人+集体自焚级埋葬/复活洪水),无其他 divergence;round_cap 14454 场为镜像对卡组的对称僵局(设计使然,非死锁)
- **校准**:纯对(咒刃×萨满)探针=平局(环缺第三方种子卡,自举不了);三卡镜像(咒刃+萨满+蛊婆)点火(10v10 dmg 370/刀 38)但有界;Step1 诅咒轴实战数据 10^10~10^22 全部被 curse_blowout+dmg_blowout 抓住、小额(≤300)不误报——flag 灵敏度合格
- **设计信号 No.1:蛊噬 DETERIORATION_4.0 自镜像 = 1.24e+51**(10v10_hp50;6v6 亦 1.27e+31),且 blowout Top10 全部含蛊噬(×妖刀/报丧人/蛊婆/养蛊人/咒茧/降头师/战号/收蛊人 8 张任意第二诅咒强化卡)——「强化2+每3攻再强化1」对诅咒攻自乘正反馈,2 卡即爆,取代 09-16 三卡环成为最强超模信号,直通用户 §五.3(互馈环上限)拍板
- **设计信号 No.2**:厉鬼+血契(AVENGER_4.0+RELIC_BLOOD_PACT)curse_blowout+dmg_blowout 常客;遗赠+血契单刀 104(≥4×HP)one_hit_blowout ×2——血契「攻击转化强化」系搭配永续成长攻击者 = 通用放大器
- 已知局限:镜像对卡组是 sim 重构(真实商店两卡密度更低),超模组合的真实可达性需结合轴条件概率判读;§六.3 特征回归(重尾截尾+批次协变量)待开工

## 二·十二、归因 Step3 特征回归(2026-10-06,§六三步收官)

- **工具**:`--regress-40`(run_regress_40,纯 Python 稀疏 OLS,无 numpy 依赖;高斯消元经无噪合成数据精确复原校验);报告 `tools/outputs/sim4/regression/regression_report.md`
- **伤害模型**(行=对局×cid,y=p99=56 截尾,R²=0.465,n=85k):实体 +7.6/多段 +7.5/攻力每点 +2.1 直伤;复活 -1.75/诅咒 -1.34(支援轴直伤低);截尾前 top 1% 行占原始总伤害 ~100%(重尾实证=诅咒环场,未截尾结论会被极端场主导)
- **胜率模型**(行=侧,y=胜负线性概率,平局剔除,R²=0.269,n=10.8k):对手强化轴每卡 **-7.8pp** = 最强胜率威胁(HP50 诅咒环的回归面印证);己方多段 +9.2pp/强化 +6.4pp;**utility 被动 -7.5pp**(占卡位稀释代价再量化,呼应 09-16 的 28-33% win%);**rarity_rare -3.2pp**(Rare 池偏支援/现象,胜率贡献为负——池构成信号非单卡问题,注意共线)
- **超模榜**(残差 t):伪经 +34.8(中位 0 尾部爆发型)、骸骨巨人 +24.5(中位 20,墓地规模成长)、食尸鬼 +18.2、**模仿犯 +15.9(中位 24,全场最高中位——路线 B ×2 的常 规局兑现)**、抬棺人 +13.9、带刺标本 +12.4
- **欠模榜**(对照解读:支援型 0 伤卡≠弱卡):丧钟/安魂弥撒(引擎支援位)、**连体人 -15.6(与模仿犯同为 ATK1×2,固定攻力版显著弱于复制攻力版——同位对比设计信号)**、扶灵人 -21.1、咒刃 -13.0(攻击转化强化本就不出直伤)
- 归因三步(§六)至此全部收官;后续设计拍板输入:蛊噬自乘环上限(Step2 No.1)、血契放大器、连体人 vs 模仿犯同位差、Rare 池胜率构成

## 二·十三、引擎对齐 Step 1:埋葬语义与目标池(2026-12-13)

依据 `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` §7 第 1 步(A1 / A3 / A11 / A12),用户 12-13 授权「修改代码」。以引擎源码与 prefab 接线为准:

- **A1 揭晓回底不是埋葬**:常规流程改走 `settle_revealed_to_bottom_40`(只落位);`any_buried` 只在主动埋葬(`BuryEffect`)时发。遗言、「友方被埋葬时」反应、埋葬计数与「被葬」统计从此只认主动埋葬 —— 遗言轴要有埋葬配合才会发动。
- **A3 埋葬池 = 活跃区**(`bury_pool_40`):起始卡以上的牌,不含墓区卡、揭晓区卡(源卡)、被动。批量埋葬改为 `bury_batch_40`:先全部移动、再按列表顺序发事件(`BuryChosenCards` 第 1 步 → 第 3 步)。最低 / 最高攻选择器只在活跃区选,最低攻要求攻击力 > 0。`BuryNextXCards`(埋卡组顶)先走完再整批埋,墓区的源不能挖墓,牌堆内的源从自己下方往下走。
- **埋葬计数器口径**(原 `buried_creatures` / `buried_friendly` 两个字段替换):`cards_buried_this_round` = 按**被埋方**计、所有卡型、不限埋葬者(引擎 `owner/enemyCardsBuriedCountRef`,继承者读它;原字段口径本就如此,但被回底灌满);`friendly_buried_by_this_round` = 按**埋葬方**计、只数友方、所有卡型(`creaturesBuriedBy*ThisRoundRef`,水下的异动读它;原字段只数生物、且按被埋方记)。
- **A11 手术 RIFT_GUIDE_4.0**:没有己方信徒时整个容器不执行(放逐、埋葬都不发生)。
- **A12 衍生物不算现象**:RIFT 的 `card_type` 改为 2(Token);`pred_non_creature` → `pred_phenomenon`(`card_type == 0`),活动衣橱 / 监视者 / 伞菇人 / 手术 4 个 handler 不再把衍生物当现象;诅咒谓词改为按 `JU_ON` 身份(引擎 `typeIDFilter`)。
- **核对接线时一并修正**:蜕皮 SACRIFICE_WEAKEST 是两个独立容器两个池(埋葬 = 活跃区最低正攻友方;强化 = 全牌堆 + 揭晓区最低正攻友方,不含自身),不再是「强化被埋的那张」;地下室怪物 KINGSLAYER 的最高攻池去掉墓区;阁楼怪物 GRAVE_TOGETHER_4.0 的敌方埋葬补上数量 2(原漏写成 1);剜心祭 GRAVE_PUNCH_4.0 的容器顺序改为接线顺序(先攻击后埋葬);集体自焚 MASS_SACRIFICE 改为「先埋完、按实际移动数一次生成」。
- **A13 已定案(12-13 Play 探针,清单 §8.12),不是缺口**:同一张卡的多个监听器全部挂在 `OnMeRevealed` / `OnMeBuried` 上,引擎走 `RaiseSpecific`,按组件顺序触发;handler 的卡面顺序就是引擎顺序。见二·十四。
- **没有做**:圣骸 RIFT_REAPER 的强化次数(清单 A14;当天 Step 2 已做,见二·十五);`apply_static_passives_40`(+4 HP 静态,二·八记了「失效删除」但代码还在)与 `selftest_combat_40` 的 `hp == 29` 断言,留给清单 C3。
- **自检**:`selftest_40` 恢复通过(被动夹具换成真被动卡);依赖「回底 = 埋葬」的断言改为真实埋葬;`selftest_verbs_40` 新增埋葬对齐断言(池 / 计数器 / 批量先移后发 / 卡组顶行走规则 / 转化者 / 手术费用 / 衍生物谓词);`selftest_combat_40` 的诅咒断言不再假定某张卡一定被揭晓;五段全绿。
- **量级**(10v10 HP50,HEAD 与工作区同种子同牌组,7 批 × 2000 场,细表见清单 §8.11):每场埋葬事件约降到原来的 1/4;平均回合 +0.3 ~ +1.0;遗言卡每回合伤害约腰斩;挣扎 DEATHBED_GRANT 胜率 61% → 38%(均匀轴);两版均零异常。

## 二·十四、同卡多监听器的先后(A13,2026-12-13 Play 探针定案)

依据 `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` A13 / §8.12。用户明确要求后进 Play 实测,两轮结果一致。

- **引擎规则**:`Raise()` / `RaiseOwner()` / `RaiseOpponent()` 逆着注册顺序触发;`RaiseSpecific(target)` 按 `GetComponentsInChildren` 的正序触发。`OnMeRevealed` / `OnMeBuried` / `OnMeRevived` 全部走 `RaiseSpecific`,所以同一张卡上的多个监听器**先挂的先触发**。
- **覆盖面**:4.0 池 16 张卡把两个容器挂成同卡同事件的两个监听器(15 张在 `OnMeRevealed` 上,伞菇人 DEATHBED_PORTER 在 `OnMeBuried` 上),全部按组件顺序(14 张进了 Play 实测;COMBO_GRANTER / HEXBLADE 是之后静态扫描补上的,未进 Play);没有任何卡把两个监听器挂在同一个 `Raise()` 类事件上。
- **sim**:16 张的 handler 顺序与组件顺序逐张一致,不做改动(清单 §8.12 有对照表)。圣骸 RIFT_REAPER 的强化包含自己这次放逐的信徒(实测 3 个信徒 → 友方实体攻击 +3),引擎与卡面一致。
- **A14 已做(同日 Step 2,见二·十五)**:圣骸改读回合累计的「己方自放逐」计数 `state.exiled_friendly_this_round` —— 与引擎 `FriendlyExiledBy{Owner,Enemy}ThisRoundRef` 同口径(信徒自己揭晓时的放逐自身也计入),先放逐完全部信徒,再按计数器的当前值强化 N 次。没有做 Play 实测,依据是源码。

## 二·十五、引擎对齐 Step 2:去回合硬门、链守卫两条语义、预算守卫、圣骸计数(2026-12-13)

依据 `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` §7 第 2 步(A2 / A5 / A9 / A10,外加并入的 A14)。用户 12-13 授权「修改代码」;代码由子代理按任务书改,主会话逐行复核并独立验证,12-14 提交。

- **A2 去掉每回合硬门**:handler 不再按(卡, 时机)每回合约一次,`register_card_triggers_40` 直接订阅;「每代一次」全靠总线上的链守卫(键 =(卡 id, handler),最外层事件分发返回时清零)。触发遗言(`DeathrattleTriggerEffect`)改走私有事件 `me_buried`,和引擎一样只受链守卫约束。
- **A2 的一处行为变化**:噬咒兽 CURSE_THIRST_BEAST_4.0 同时有「自己揭晓」和「敌方诅咒揭晓时」两个挂载。旧门让两者共用一个回合键、互相挤占;现在各走各的(引擎是两个容器各一份守卫)。
- **A9 攻击分段作用域**:`attack` 事件分发期间新增的守卫条目在分发返回时移除(对应 `EndAttackSegmentScope`),攻击xN 的每一段都能重新触发反应;分发前已有的条目保留。
- **A10 批量上下文**:`_TriggerEntry.per_target` → 守卫键多带一张上下文卡(对应 `ResolveBatchContextTarget`)。挣扎 DEATHBED_GRANT(被埋葬)、真菌爆发 RELIC_DEATH_KNELL(被复活)、再整合 WEAPON_SPIRIT_4.0(被强化)按此注册;火人 EXILE_BERSERKER 仍走状态计数器,行为等价。
- **A14 圣骸 RIFT_REAPER**:见二·十四。
- **A5 预算守卫**(`CombatBudgetGuard`):常量 `MAX_REVEALS_PER_ROUND_40 = 200`、`MAX_TOTAL_REVEALS_40 = 1500`、`MAX_ROUNDS_40 = 60`(引擎回合序号 = `round_num`;此处原写 `round_num - 1`,12-14 更正,见二·十六)。
- **A5 · 每回合上限**:每回合第 200 次揭晓起(含),卡照常翻开落底但效果跳过,回合边界解除。
- **A5 · 全局上限**:累计 1500 次揭晓或回合序号到 60:当次揭晓不触发效果,战斗按**强制平局**收尾(`state.forced_draw` 记原因,`winner_of_40` 返回 None,HP 不动)。两道上限同一次揭晓一起触发时记「回合上限」,与引擎一致。
- **A5 · 起始卡**:起始卡的揭晓计入累计数(`RevealNextCardCore` 对每张卡都先计数再通知守卫)。回合打满没分胜负的一律是回合上限强制平局,不再按剩余 HP 比大小。
- **A5 · 复核时改掉的两处**(任务书写错,子代理照做):起始卡揭晓原本没计数;牌库只剩起始卡时原本判「未决」并回落到 HP 比较 —— 引擎里是每回合再翻一次起始卡,直到回合上限。
- **生成跑飞闸**(`SPAWN_BLOWOUT_40 = 20000`,sim 自有,不是引擎行为):单次要生成的信徒数超过剩余额度时停战,同时置 `divergence`;批量统计里整场剔除,计入 `forced_draws['blowout']`。引擎战斗内没有数量上限,真出现这样的场对应的是客户端卡死(12-14 补:第 3 步之后同一批 16000 场里没有再出现)。
- **自检**:`selftest_verbs_40` 加圣骸计数;`selftest_triggers_40` 加四节(批量上下文 / 分段作用域 / 无回合门 / 触发遗言走链守卫);`selftest_sanity_40` 加五节(每回合上限 / 总上限 / 起始卡计入总数 / 回合上限 / 跑飞闸),「空牌库保持未决」改成「回合上限强制平局」。每一项都做过反向验证 —— 把旧行为在内存里装回去,对应用例失败。五段全绿。
- **量级**(10v10 HP50,HEAD `92abaeab` 与工作区同种子同牌组,8 批 × 2000 场,细表见清单 §8.13):旧版 16 场撞 3000 揭晓上限被剔掉,新版零异常、零发散;新版强制平局共 168 场(诅咒轴 125 场最多),另有 1 场跑飞闸;平均回合下降 0.3 ~ 1.8(诅咒轴持平);最慢一场 10.18 秒 → 0.11 秒。
- **胜率数字暂时不能用来下平衡结论**:复核时查出判死粒度不对(清单 A15)。sim 等整轮打完才查 HP,引擎每次揭晓后就查(`CombatManager.cs:917`)。同一批 16000 场里有 3611 场(22.6%)胜负会变 —— sim 记的 3629 场「平局」里,3611 场其实是一方先死、sim 继续把本轮打完造成的;按引擎规则只剩 18 场自然平局。这一步的前后对比里几乎全部卡的胜率下行(−4 ~ −9),主要就是假平局变多(18% → 21% ~ 35%)。A15 与 A16 于 12-14 拍板先做,同日落地(见二·十六)。**本条只适用于 Step 2 版(`f356877f`)的数字。**
- **新发现两件**(详见清单 A16 / A17;两条的后续见二·十六):
- **「指数环」—— 12-14 撤回**。12-13 把下面这一场读成「一个真的指数环,引擎会卡死」,这个结论错了:它是 sim 自己的缺陷造成的 —— 血契把诅咒的自伤也转成了强化(见 E9 / 二·十六),引擎里没有这个环。按引擎规则重跑,这一场第 3 回合就分出胜负(54 次揭晓)。当时的记录保留如下:诅咒轴第 537 场是一个真的指数环:双方带血契 RELIC_BLOOD_PACT(攻击不造成伤害,改为等额强化敌方诅咒),B 方的落寞小丑(友方生物 += 敌方诅咒攻击力)、诅咒加深(诅咒 +2 再 +攻击力/3)把数值在「生物攻击力 ↔ 诅咒攻击力」之间来回放大,爬行人 / 蛊王 / 传教徒的攻击再经血契灌回诅咒。指数阶段约每 10 次揭晓翻一倍(诅咒攻击力 9.5 万 → 40 万 → 170 万 → 1757 万);5 回合 280 次揭晓后传教徒单次要生成 12,582,332 个信徒,双方 HP 都还是满的。旧版同一场也是这个环,只是被回合硬门压慢:3001 次揭晓、牌堆里 17,700 个信徒、单次最大生成请求 16,430,最后撞 3000 揭晓上限。引擎战斗内没有生成数量上限,这种对局会卡死客户端 —— 建议评估是否进无限门禁的组合库(清单 A17)。
- **生产疲劳**。生产疲劳参数是开着的,sim 当时没有建模(清单 A16);12-14 已建模,见 E13 / 二·十六。
- **连带改动**:`tools/outputs/_result_stats_replay.py` 的包装器不再写死 40 回合 / 3000 揭晓,改为转发 sim 的默认值。`docs/Sim4_Handoff_2026-09-16.md` 第 23 行还写着旧的回合硬门,没改。

## 二·十六、引擎对齐 Step 3:判死粒度、生产疲劳、自伤攻击(2026-12-14)

依据 `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` §7 第 3 步(A15 / A16,落地时查出 A18 一并做了,另改正 Step 2 的回合口径)。代码由子代理按任务书改,主会话逐行复核并独立验证;**2026-12-15 提交**(sim 只提交第 3 步的差异块)。引擎规则全部是静态读源码与引擎测试,没有做 Play 实测。

- **A15 判死粒度**:每次揭晓结算完就查双方 HP(`CombatManager.cs:917-921`),不再等整轮打完。有一方 ≤ 0 即结束,后面的牌不再翻开;同一次揭晓后双方都 ≤ 0 = 自然平局。
- **A18 自伤攻击**:诅咒 JU_ON 与疲劳卡对自己造成的伤害,在引擎里不经过血契转化(`AttackEffect.cs`:血契只转化对敌攻击;`AttackSelfTimes` 直接 `DecreaseMyHp`)。**2026-12-15 用户拍板：自伤也发 `onAnyFriendlyCardAttacked`,三张被动一起吃到**(`AttackEffect.RaiseAttackEvents()` 去掉 `isSelf` 排除;仍按攻击者阵营派发、每段一次)。sim 的 `resolve_attack_40` 仍标出 `is_self` 给血契跳过用,`attack` 事件载荷带 `self`;开关 `SELF_ATTACK_COUNTS_AS_FRIENDLY_40 = True`。12-14 的旧规则(自伤不发、开关默认关、待拍板 7)已被 12-15 决定取代;`selftest_triggers_40` 9d/9e 补了饲咒 / 额外的关心自伤用例。
- **A16 生产疲劳**:见 E13。
- **A5 回合口径更正**(与 Step 2 已提交的两处同源):引擎开局翻的第一张就是起始卡(它在成组牌堆的最上面,`CombatManager.cs:357-359`),这次揭晓计入累计数,它的效果是开局洗牌(回合序号 0 → 1)。所以**引擎回合序号 = sim `round_num`**(二·十五 原写 `round_num - 1`):回合上限在第 60 回合的第一次揭晓就触发(原来多放行一整轮);开局那次揭晓计入 1500 上限与疲劳的 40 次计数(原来都晚一次)。本批 16000 场没有一场打到上限,所以这处更正不改变本批胜负。
- **自检**:`selftest_sanity_40` 加四节(轮中一方死亡 / 同一级联双方死亡 / 揭晓计数触发疲劳 / 回合触发疲劳),预算用例按更正后的回合口径更新(空牌库 4 次起始卡揭晓、总上限 5 次里翻 3 张、回合上限在第 2 回合的第一次揭晓触发、开局那次揭晓计入总数);`selftest_verbs_40` 加 A16 / A18 一节(疲劳卡自伤 / 血契不转化自伤 / 普通攻击仍被转化 / 自伤触发以血布道,12-15 起)。
- **反向验证**:七项 —— 把旧行为在内存里装回去,对应用例失败(轮末查血、血契转化自伤、关揭晓计数触发、关回合触发、疲劳卡无效果、回合上限回到 `round_num - 1`、不数开局起始卡)。
- **量级**(10v10 HP50,已提交的 `f356877f` 与工作区同种子同牌组,8 批 × 2000 场,细表见清单 §8.14):平局 3597 → 14,强制平局 168 → 0,跑飞闸 1 → 0,两版都没有异常;平均回合每轴降 0.1 ~ 3.4(诅咒轴 6.2 → 2.8 最多);单场最多揭晓从 1452 ~ 1487(强化轴 776)降到 132 ~ 835。逐层叠加:只修 A18 改判 10.1%(诅咒轴 32.4%),再加 A15 改判 23.6%,再加 A16 改判 12.0%;相对 HEAD 合计 32.1%。疲劳的触发面:76.1% 的对局拿到疲劳卡,每场 1.70 张、1.44 次疲劳揭晓、1.50 点疲劳伤害;回合疲劳在 5.6% 的对局里触发(埋葬轴 22.9%)。
- **受影响的卡**:平局消失后同轴批次里几乎每张卡都向 50% 回归(+8 ~ +20),只有相对位置有意义。真正掉下去的是契约 RELIC_BLOOD_PACT(诅咒轴 59.9 → 47.6、信徒轴 68.3 → 52.7、均匀轴 57.5 → 51.8)—— 原来的高分有一部分是 sim 替它挡掉的自伤;内心的黑暗 DOOM_HERALD 在诅咒 / 复活轴都是最高(63.5 / 71.1)。
- **A17 撤回**:二·十五记的「指数环」是 A18 这条 sim 缺陷造成的假象,引擎里没有这个环(清单 A17)。
- **连带改动**:`tools/outputs/_result_stats_replay.py` 的按边伤害监听同车对齐(血契的跳过只针对非自伤)。
- **12-15 · 疲劳卡与强化类 —— 已查证并修改**(用户告知)。原来会选中疲劳卡的是两个「攻击力最低」入口:禁药 / 替罪羔羊的强化半边(`AttackGiverEffect.GiveFriendlyCardWithMinAttack`,池是 `GetAttack() > 0`)与替罪羔羊的埋葬半边(`BuryEffect` 的最小攻埋葬)。已改成实体过滤、允许 0 攻实体(引擎 + sim + 替罪羔羊 prefab 的 `creatureFilter` + 测试,清单 A19;同日已提交 `60a48b69`)。实测(已提交的卡表数据,8 批 × 1000 场):只含第 3 步时疲劳伤害 / 疲劳揭晓 = 1.042(195 场对不上),加上修复后 = 1.000;胜负改动 3.7%(强化轴 10.9%、埋葬轴 7.6%)。
- **12-15 · 契约卡面描述**(`25f227eb`):「被动:友方攻击敌方时不再造成伤害,而是强化等量敌方诅咒」—— 只有对敌方玩家的攻击被转化,与 A18 一致。
- **12-15 · 最小攻选择器(清单 A19)没有随第 3 步提交**:sim 里是 5 个差异块,留在工作区,和引擎两侧配套一起提交 —— 同日稍后已提交 `60a48b69`。在它提交之前,已提交的 sim 里替罪羔羊 / 禁药仍可能选中疲劳卡。
- **12-15 · 工作区自检变红,与第 3 步无关**:工作区里未提交的卡表刷新(7 张卡从现象改成实体并带 1 点攻击 —— CURSE_THIRST_SHAMAN_4.0 / KINGSLAYER / MASS_SACRIFICE / REVIVE_SUMMONER / RIFT_PRIEST / WAR_TRAINER / WOKEN_HEX;另有 4 张改名)让 `selftest_verbs_40` 写死的卡表数值过期。已提交的 HEAD 版 sim 在同一处同样失败;第 3 步的提交版对着已提交的 prefab 数据五段全绿。sim 同步这批卡表(7 张卡的 handler 加自检期望)之前,工作区里不能用自检验证后续改动 —— 同日稍后卡表已提交(`6da2b3b1`)、sim 已同步,见二·十七。
- **仍未核实**(静态读代码,没有 Play):`AddCardInTheMiddleOfCombat` 的 `triggerMinionEvent: belongsToSessionOwner` 只对本地玩家的疲劳卡为真,是不是有意要问引擎侧;打满回合上限时引擎在最后一个回合之后还会再插一轮疲劳卡,sim 不模拟,只影响 `fatigue_added` 计数,不影响胜负。
- **没有做的验证**:全部是 sim 自检、反向验证与批量对比,没有进 Play;结算页对账(`_result_stats_replay.py`)只做了功能检查,没有整批重跑。

## 二·十七、卡表同步与强化池不含自身(2026-12-15)

依据 `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` §8.15。卡表刷新(7 张卡改成实体、4 张改名)由另一会话完成并于 12-15 提交(`6da2b3b1`);sim 的卡表运行时读 prefab,自动跟上。本节记 sim 侧的跟随与同步时新查出的 **A20**。主会话自己改、自己验证;全部是静态读 prefab 与源码,没有做 Play 实测。

- **7 张改成实体的卡**:灯人 WAR_TRAINER(攻击 1,强化 2 友方实体)、施洗者 RIFT_PRIEST(攻击 1,生成 1 信徒 + 给 1 友方 +1 攻击)、落寞小丑 CURSE_THIRST_SHAMAN_4.0(攻击 1,友方实体攻击力 += 敌方诅咒攻击力)、地下室怪物 KINGSLAYER(攻击 1,埋葬最强敌方 + 复活 1 友方)、见证人 REVIVE_SUMMONER(攻击 1,复活 1 友方 + 生成 1 信徒)、螳螂人 WOKEN_HEX(攻击 0,蛊 1 / 苏醒:蛊 2)、转化者 MASS_SACRIFICE(攻击 1,献祭 + 生成)。逐张核对 prefab 的监听器接线:**7 张都没有攻击容器**,变成实体后自己被揭晓时不多出攻击,sim 的 handler 行为不变。变的是它们从此进入「实体」谓词的候选池 —— 敌我的强化、最小攻 / 最高攻选择器、带实体过滤的埋葬与献祭。
- **A20 · 引擎规则**:`StatusEffectGiverEffect.includeSelf` 默认 0;`CollectFriendlyCards` 在这个旗标下跳过 `myCard`,揭晓区的卡只在 `includeSelf || revealZone != myCard` 时才加入,所以源卡自己在哪个区都不会成为目标。4.0 三池 20 个友方增益块(脚本名含 `Giver` / `Enhance` / `Reaction` / `AttackGain`)全部序列化 `includeSelf: 0`。
- **A20 · sim 原来的做法**:`verb_enhance` 从 `deck_pool_40`(全牌堆 + 揭晓区卡)取候选,不排除源卡。旧卡表上只有骨匠 BLACKSMITH_4.0 与遗赠 LAST_GIFT 真会踩到(源卡满足谓词时有概率把强化花在自己身上);刷新后灯人 / 施洗者 / 落寞小丑也自己满足自己的谓词,单独在场时**必定**强化自己。其余入口逐个查过不受影响:COMBO_GRANTER 走 `alive_cards`、战旗 BATTLE_HORN 的源是现象、`verb_give_min_attack_40` 已排除源、攻次授予只写自身。
- **A20 · 改法**:`verb_enhance` 的候选池去掉 `source`;见 E3。
- **自检**:`selftest_verbs_40` 里写死的卡表数值改成读卡表;0 攻现象的样例从灯人换成降灵会 SPIRIT_CALLER;新增一节 —— 灯人单独被揭晓时不强化任何人、HP 不动、不发攻击事件;旁边有连体人作为唯一其它候选时连体人 +2。
- **反向验证**:两条。把含源卡的旧池在内存里装回去 → 「单独」断言失败;把「灯人揭晓时攻击」装进 handler 注册表 → 「无攻击容器」断言失败。两条最初都不敏感(断言依赖随机抽签;补丁打在模块属性上而注册表持有原函数),改成确定性写法后才生效。
- **量级**(10v10 HP50,8 批 × 2000 场,细表见清单 §8.15;**12-15 晚更正**:原跑法的均匀轴是镜像对局,这里是两侧独立发牌的重测值):卡表刷新(两侧都按正确规则)改判 12.9%(强化轴 24.8%、信徒轴 15.9%);A20 在旧卡表上改判 5.0%,在新卡表上改判 10.2%(强化轴 22.6%)。强化轴 2000 场里旧池把强化落在源卡自己身上的比例:旧卡表 4.6%,新卡表 14.6%。三张改成实体的强化类卡胜率下降:施洗者 57.1 → 54.0、灯人 56.3 → 53.4、落寞小丑 48.7 → 46.8(各超过 2 个标准误);原因没有单独量,推断是被敌方实体类效果选中、并与真正的攻击卡分摊友方强化。
- **4 张改名**(卡面文本与 handler 无关,sim 自动跟新名):GRAVE_HEXER 自行移动的箱子、RELIC_WHITE_BANNER 计划制定、RIFT_REVIVER 监视进行中、SWARM_CURSER 唱诗弥漫。
- **状态**:已落地,12-16 随 Step 4 收尾一起提交(原清单待拍板 11 已解决)。

## 二·十八、Step 4:伤害口径、强化屏蔽、触发顺序、组件级复活门(2026-12-15 主体 → 12-16 A22 + A6 补件收尾,12-17 A22 口径修正)

依据 `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` §8.16(rev.10 是最终证据,rev.9 是交接稿)。主会话自己改、自己验证;12-16 用户拍板 A22 引擎接线后,补齐 A6 补件并重跑全部验证,与 Step 4 合并成一笔提交。引擎侧只动 `REANIMATOR.prefab` 与 `AttackResolverSourceTests.cs`;其余在 sim、回放包装、本台账与计划。全部是静态读源码 / prefab、sim 自检与 A22 的 Unity EditMode prefab 接线测试,**没有做引擎侧 Play Mode 实测**。

- **A4 · 伤害口径**:`HPAlterEffect.ProcessDamage` 把 HP 钳在 `[0, hpMax]`,`DecreaseTheirHp` / `DecreaseMyHp` 的 `actualHpLoss` 与全场仅两处 `RecordDamage` 记实际掉血;伤害事件与战斗日志仍用名义值。sim:每段攻击 `state.hp[target] = max(0, before - total)`,事件多一个 `actual` 字段(本段实际掉血;血契转化段为 0 —— 转化不调用 `DecreaseTheirHp`,引擎走不到 `RecordDamage`),`damage_dealt` 与 `CombatStats.dmg` 记 `actual`。守恒检查照旧成立。回放工具同步改读 `actual`,击杀判定从「有负血」改成「败方正好 0」。量级:16000 场零改判;台账 1345496 → 1234386(−8.3%,全是过杀);改之前 12310 场终局 HP 为负,最低 −952,改后为 0 场。
- **A6 · 强化屏蔽**:`CardScript.IgnoresAttackBuffs` = 夺攻快照 ∨ 挂了 `AttackResolverSource` ∨ 诅咒覆盖;命中后 `ModifyAttack` / `ModifyAttackThisRound` / `ApplyAttackCore` 全是 no-op,友方给予池预排除。sim:`attack_masked_40` —— 快照 `attack_snapshot`、解析器卡(`ATTACK_RESOLVER_CARDS_40`,运行时读 prefab,补件后含爬行人共四张)、被沉没覆盖的诅咒;`give_enhance_40` 直接返回,`verb_enhance` / 最小攻授予 / 落寞小丑快速路径 /「所有实体本回合 −N」跳过屏蔽卡;见 R6。顺带修掉人头人「先攻击后存值」的顺序错(打的是上一次揭晓剩下的值)。直接读数(修之前,16000 场):271038 次强化里 4736 次落在解析器卡上,「所有实体本回合 −N」落到解析器卡上 3061 次 —— 引擎里全是 no-op。
- **A6 · 实时解析补件(12-16 完成)**:四张解析器卡(人头人 / 招魂者 / 模仿者 / 爬行人)的读者改为调用 `attack_now_40(state, card, _resolving=None, _cache=None)`:在 prefab 运行时读入的 parser 上按当前状态求值,按卡实例 `id` 缓存本代结果,重入保护防同卡循环(模仿者抄模仿者),算出后写 `resolved_atk` 并按 id 回填缓存。`verb_attack` 走实时值,不再使用卡面 / 上次揭晓的持值;`verb_set_attack` 与手写 `REVIVE_ONCE_PER_ROUND` 类静态表已删。12-16 对 11 个读取点逐一核对,原先「模仿者约 5% / 邀请的小丑约 4% 揭晓读错」的缺口关闭;由 12 张模仿者同场引发的阶乘展开也改为缓存后的线性求值(压力段 90 个 handler cid 全稳)。量级(12-16 全量重跑):A6 层 V1→V2 改判 1089 场(6.81%),其中含补件;爬行人实时读数另见 A22。
- **A7 · 触发顺序**:引擎的 `CardTriggerOrderConfig` 只决定实例化顺序(未配置的卡按牌组顺序先实例化,配置卡在后、`triggerOrder` 大的先,`CardTriggerOrderManager`),`GatherDecks` 先本方后对方,`GameEvent.Raise` / `RaiseOwner` / `RaiseOpponent` 逆序触发,`RaiseSpecific` 正序。sim:登记按「本方 → 对方、每方按引擎实例化顺序」,每次派发排一次 —— 目标卡自己的 `RaiseSpecific` 条目最先,跨卡条目按登记序号新的在前,探针最后(引擎是三趟分开 raise,sim 合成一次派发 = 一代链守卫,是近似)。配置表现只有禁药 10 / 计划制定 20。12-16 最终量级:A7 层 V4→V5 改判 425 场(2.66%);独立手算 220502 次派发(83168 条跨卡)全部满足引擎顺序。
- **A8 · 组件级复活门**:`ReviveEffect.oncePerRound` 与 `_oncePerRoundSuccesses` 是组件实例字段,一批复活成功才扣一次。sim:`REVIVE_COMPONENTS_40[cid] = {子物体名: oncePerRound}`,`verb_revive(..., slot=)`;窒息(复活 1 友方 = 门 1;复活 1 敌方诅咒 = 无门)与多重复活(揭晓复活 = 门 1;苏醒复活 = 无门)原来共用一个卡级充能,先触发的把后面的挡掉。手写 `REVIVE_ONCE_PER_ROUND` 删除(14 张卡的值与 prefab 一致)。最终量级:A8 层 V3→V4 改判 612 场(3.83%);由 B → 最终,窒息作为复活来源友方 6419 → 5952、敌方诅咒 48 → 2651,多重复活友方 10638 → 13287。
- **A21 · 咒速时点**:见 E9。sim 原来是从第一次揭晓起就生效的常驻光环。最终量级:A21 层 V5→V6 改判 106 场(0.66%)。
- **A22 · 爬行人接入解析器(12-16 已落地;12-17 口径修正)**:`REANIMATOR.prefab` 根节点接入 `AttackResolverSource`(唯一 term `source: 7` = `RevivedFriendlyThisRoundCount`,本回合本方成功复活的次数);sim 删掉 `RULE_ATTACK_UNWIRED_40` 的按卡面例外,四张解析器卡统一走 prefab 运行时读入。真实 prefab 的 Unity EditMode 测试新增两条:组件 / source 7 / 攻击属性 / 忽略强化,以及按持有者读本方计数(敌方计数变化不影响);`AttackResolverSourceTests` 17/17 通过。最终量级:爬行人实时读数层 V2→V3 改判 103 场(0.64%,交互中它自己的胜率 45.8 → 47.6)。**12-17 修正**:原接线用 `AttackResolverSource.RevivedFriendlyCount()` 读旧的 `ownerRevivedCountThisRoundRef` / `enemyRevivedCountThisRoundRef`,而旧字段按被复活卡牌归属计数:敌方 `DOOM_HERALD` 复活我方卡会虚增我方爬行人攻击,我方 `CURSE_REVIVER` 复活敌方诅咒也不计我方友方复活。现旧四条字段及累计口径保持不变,另加施动方口径的 `friendlyRevivedByOwnerThisRoundRef` / `friendlyRevivedByEnemyThisRoundRef`(资产接线 `GameScene` 与 headless fixtures):`ReviveEffect` 取 `myCardScript.myStatusRef`,仅施动方与成功复活目标同阵营才在苏醒 Raise 前给己方新计数 +1;`AttackResolverSource` 按持有者阵营只读对应新字段;回合开始与离开战斗/进入商店时清零。sim 的 `if t.owner == source.owner` 原本就是此口径,基线不改。补真实 prefab 链与四象限/批量/门耗尽/旧字段隔离回归测试。
- **总账量级**(10v10 HP50,8 批 × 2000 场,两侧独立发牌,同牌组同种子,起始种子 `20261213`;细表见 §8.16):整步 B→最终改判 **1854 场(11.59%)** = A6 补件+主体 1089(6.81%)+ 爬行人实时读数 103(0.64%)+ A8 612(3.83%)+ A7 425(2.66%)+ A21 106(0.66%)+ A4 0。对比基线 B 与全关 V0 总计一致、逐场无差。超过 1.5 个标准误的卡(B→最终):窒息 47.2 → 52.0、人头人 47.3 → 50.9、响应复活 45.7 → 47.6、爬行人 45.8 → 47.6、落寞小丑 46.8 → 45.3、墓地诅咒 41.6 → 40.0、末日先驱 64.2 → 62.3。旧 rev.9 的 10.9% / 6.1% /「窒息 52.4、人头人 50.3」等数字全部作废。
- **验证**:`--selftest-40` 五段全绿 **18 条 PASS**;反向验证 `verify_step4.py` 13 条旧行为逐条装回全部被检出(0 不敏感、0 崩溃);独立手算 1200 场:39495 次攻击事件都对应一次钳在 [0, 初始 HP] 内的 HP 写入,名义伤害 105928 / 实扣 92526(过杀 12.7%),18298 次强化没有一次落在屏蔽卡上、回合末 2170 张屏蔽卡账本全 0,20706 张卡登记顺序零场不符,220502 次派发(83168 条跨卡)全部满足引擎顺序,274 次带恶化的诅咒揭晓攻次全对,`HAND CHECKS DONE, fails = 0`。独立实时读取探针 `resolver_reader_probe_final.py`(1200 场):`GRAVE_ROBBER` 揭晓 517 次、选到目标 466 次,持值与快照 466/466 与实时值一致(旧静态 `card.atk` 会错 1071 次);四张解析器实际被读 1347 / 979 / 941 / 1699 次,`attack_now_40` 最外层 77176 次、含重入 88574 次,与独立实时值不符 **0** 次(PASS)。`engine_pins.py` 27 条 PASS、0 失败;三份非 Unity 文本文件 CRLF+Tab+UTF-8 格式检查 OK。日志均在 §8.16 指名的 `_final.log`。
- **回放工具**:第 4 步已改两处 —— `dmg_by` / `r_dmg` / `r_dmg_self` 读 `actual`;击杀判定从「`min(hp) >= 0` 淘汰」改成 `> 0`(HP 钳 0 后败方正好 0,旧判定会筛掉所有对局)。12-16 实测 1400 场击杀分布,回合下限从 10 放宽到 **4**(上限 40 不变)后有 **8 个候选**(下限 10 时 0 个);`replay_check_final.py` 选出 pick 0 的 8 项核对全过(败方 HP 正好 0,A 侧 50 掉血 = 账本敌方 33 + 自伤 17,其中 5 点来自无行的 `SYSTEM_FATIGUE`;B 侧 44 = 44 + 0;曲线加总等于行合计)。入库的 `result_stats_demo_match.json` 还是 12-07 的旧数据,本笔没有重出;疲劳卡无行、`meta.hp_max` 写死 50 等批量回放遗留仍留给后续演示工作。
- **状态**:✅ 12-16 收尾已落地并提交(含初版 A22 + A6 补件;原「未提交」与 A6 遗留均已关闭)。**12-17**:A22 施动方复活计数口径修正已落地并完成 targeted 79/79 与相关回归验证,尚在工作树未提交;未重跑 sim 基线(口径原本正确)。没有做引擎侧 Play Mode 实测,也没有重出演示 JSON。

## 二·十九、Step 5:统计层并入主源、容器触发数、按边按回合导出(2026-12-17 工作树,未提交)

依据 `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` §8.17。本步仅改 `tools/scripts/one_deck_damage_sim.py`、`tools/outputs/_result_stats_replay.py`、新增 `tools/scripts/test_sim40.py`、本台账与清单;没有引擎 / prefab / Unity 测试改动,也没有 Play 实测。**状态:B1 + B2 + B3 + B4 + C3 + C6 已落地并通过本地验证;第 6 步(C5 + C1 + B6)未开始。**

- **B1(强化双计)**:捕获工具的 `PerSideStats` 已删除,统计唯一归主源 `CombatStats`;捕获工具不再重复订阅 `enhanced`。一次强化事件只记一笔 `enhG` / `enhRec`:冒烟样本 `JU_ON(A).enhRec = 46` 等于唯一来源 `RELIC_TALLY(B).enhG = 46`(旧双计会是 92)。旧 12-07 演示数据仍未重出。
- **B4(按边按回合归主源)**:原捕获工具的按边 / 按回合桶(`reveals_by`、`dmg_by`、`attacks_by`、`awakens_by`、`revive_sources`、`burials_by`、`generated_by`、`enh_by`、`enh_giv_by`、`enh_rec_by`、`gen_src_by`、`max_hit`、`r_dmg/r_dmg_self/r_buried/r_rev/r_gen/r_enh`)现在由 `CombatStats` 直接维护;`settlement_rows_40` 生成结算页 10 项指标 × 边 × 回合的标准行。`run_batch_40` 每条 sink 记录带 `stats['rows']`,导出行同源;`_result_stats_replay.py` 只剩 HP 轨迹、选场、计分与 JSON 输出(448→236 行)。sink/导出/回放冒烟核对了行 `trig`、回合 `trig` 与主源计数一致。
- **B2(「揭晓」→ 容器触发数)**:sim 运行时解析 4.0 prefab 的 `GameEventListener → CostNEffectContainer` 接线,`CARD_POOL_40[cid]['containers_by_event']` 给出每卡每事件容器数。运行时 4.0 池 112 张(与 `CARD_POOL_40` 一致,排除 `SYSTEM_INCREASE_UPGRADE_CAP`;旧 §8.9 的 113 张含它)的容器数分布为 0/1/2/3 = 18/39/48/7、总 156,94 张至少有一个容器;另加 token `JU_ON` 1 个、`RIFT` 2 个,合计 159。代表性多容器:`DOOM_HERALD` / `GRAVE_MILLER` / `GRAVE_TOGETHER_4.0` 各 3 个揭晓容器、`GRAVE_DREDGER` 2 个;`DEATHBED_PORTER` 是 `OnMeRevealed:1 + OnMeBuried:2`。`CombatStats.triggers[(cid,边)]`、`r_trig` 与导出行 `trig` 只计通过费用检查与链守卫的容器调用;效果落空也计,原始 `reveals` / `reveals_by` 仍保留为真揭晓次数。费用与阵营谓词按引擎接线:`RIFT_GUIDE_4.0` 无信徒不计、有 `RIFT` 计 1;`RIFT_REVIVER` 门耗尽不计;敌方诅咒只计入对应阵营;三张友方攻击反应被动每段计一次;新增 `after_shuffle` 时机让 4 张 AfterShuffle 被动每回合各计 1;`RELIC_CURSE_HASTE` 与 `EXILE_BERSERKER` 的额外容器单独计数。AfterShuffle 被动与蘑菇人在 Unity 结算页上的显示仍未做 Play 目视确认。
- **B3 / C3 / C6**:`burials_by` 只来自真实 `any_buried`;新回归验证回底不计数、`bury_card_40` 只让被葬卡 +1。删除过期死函数 `apply_static_passives_40` 及其调用;`hp == 29` 旧断言改为当前卡表的 25;既有 A9 攻击分段用例外加三张被动的 `trigger_counts == 2` 断言;清掉两个 handler 条件行的内嵌 Tab 与 `gen_by` 重复键。
- **验证**:`python -X utf8 tools/scripts/test_sim40.py` → **10/10 OK**;`python -X utf8 tools/scripts/one_deck_damage_sim.py --selftest-40` → 退出 0、**18 条 PASS**、五段全绿(含 90 handler 压力段);`export_matches_40(<临时目录>, sessions=1)` → 4 个 jsonl × 8 条 = 32 条,行与回合、触发总数对账通过;捕获工具临时目录冒烟 → 7 批 × 200 = 1400 场、**2 个候选**,选 0 号(`bury`,5 回合,胜者 B,总揭晓 177),输出 22 行、行 `trig` 与回合 `trig` 合计均 353。旧 rev.10 的 8 个候选是在 `enhG/enhRec` 翻倍口径下得到,修正后同冒烟为 2 个候选。未写库内演示 JSON;没有跑 Unity。
- **状态**:工作树改动已可用、尚未提交;下一步是第 6 步 C5 + C1 + B6(归档 10-06 数据、重拉快照/reconcile、重导出、演示数据重出)。sim 自检与回归是本地 Python 验证,没有引擎侧 Play 验证;这是统计口径修正,不改变自检所覆盖的既有模拟规则。

## 三、验收

- 覆盖:30/30 + JU_ON 全部「有 handler 或台账条目」,零静默跳过(`coverage_report_40` 强制)
- 入口:`python one_deck_damage_sim.py --selftest-40`(引擎 / 动词 / 触发 / 战斗 / 健全性五段;2026-12-13 Step 1 / Step 2、12-14 Step 3 后五段全绿。12-15 注:sim 的卡表是运行时读 prefab 的,卡表刷新提交后 sim 已同步,工作区里五段重新全绿,见二·十七。12-15 晚:Step 4 落地后 18 条 PASS;12-16 A22 + A6 补件收尾后重跑 18 条 PASS、反向 13 条全检出、独立手算 fails=0,见二·十八与 §8.16)
- 用户已拍板(09-09):JU_ON 无原生配比、每卡组至多 1 张、由强化敌方诅咒生成;侍僧稳态 +1/轮、苏醒再 +1。信徒增殖暂不设护栏(E8)
- Step 6 前剩余:无(可直接进校准与报告)
- **2026-12-14 Step 3 后**:会成批改判胜负的三项(判死粒度 A15、生产疲劳 A16、自伤攻击 A18)已对齐,**逐卡胜率从这一步起才可读**;此前产出的胜率与平局数字(10-06 四配置报告、归因三步、Step 1 / Step 2 的前后对比)都带着假平局,不能直接衔接。仍未对齐的细项见清单 §7 第 5 ~ 7 步(第 4 步 12-15 主体落地,12-16 A22 + A6 补件收尾后重跑全量并已提交,见二·十八与 §8.16;A19 最小攻选择器与卡表刷新 12-15 已提交,sim 已同步并补了 A20,见二·十七);引擎侧没有做 Play 实测,结算页对账(`_result_stats_replay.py` 整批重跑)还没做。
- **2026-12-17 Step 5 后**:B1 + B2 + B3 + B4 + C3 + C6 已在工作树落地并验证(`test_sim40.py` 10/10、`--selftest-40` 18 条 PASS、导出与回放冒烟通过),详见二·十九与清单 §8.17;尚未提交,第 6 步未开始,仍未做引擎 Play 实测。
