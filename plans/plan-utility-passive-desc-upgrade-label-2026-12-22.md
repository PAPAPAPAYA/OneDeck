# Plan: Utility 被动描述改用「被动(升级)」前缀（2026-12-22）

> Status: implemented
> Evidence: 593cc3d1 (18 prefabs + 18 Notion rows + convention doc; ERROR=0)
> Note: Play card-face display check not run.

原状态：2026-12-26 已收尾完成。18 张 prefab、Notion 4.0 card database 18 行、`docs/CardDesc_TagReference_Convention_v2.md` 均已改并逐字验证；一致性快照已刷新（`ERROR=0`，18 张无 desc/tag 漂移）。catalog 不存 `cardDesc`、无需上传；Play 卡面展示验证未做（需单独授权）。详见 §9。

## 1. 裁定

18 张商店 utility 被动卡（`UTILITY_*`）的 `cardDesc` 统一改成「类别前缀 + 效果」：

- 前缀 `被动: ` 改成 `被动(升级): `；删除 `不占用卡位` 及其所在整段——句首句尾两种位置都要处理（18 张中 15 张在句首 `被动: 不占用卡位, …`、3 张在句尾 `…, 不占用卡位`），连同相邻分隔 `, `、紧邻的多余空格与行尾空格一并删除。
- 不补「占用 1 个升级位」之类的解释句；其余字句、数值、`<b>` 加粗与 tag 引用 `[苏醒]` / `[诅咒]` / `[复活]` 原样保留（空格按上一条清理，不无脑保留）。
- 示例只做删词与换前缀，不重写效果。

示例（`UTILITY_INCOME_1` / 增值，句尾位置）：

- Before: `被动: 收入 <b>+4</b>, 不占用卡位`
- After: `被动(升级): 收入 <b>+4</b>`

句首位置示例（`UTILITY_CREATURES_1` / 实体化）：

- Before: `被动: 不占用卡位, <b>25%</b> 概率只掷出实体卡 `（注意原值有行尾空格）
- After: `被动(升级): <b>25%</b> 概率只掷出实体卡`

`被动(升级)` 表示「商店升级栏的被动卡」，与商店升级 panel 的标题「商店升级」及 `IncreaseUpgradeCap`（添龛）的「升级位」用词对齐；它不是「已升级的被动卡」。

## 2. 为什么要改

- 2026-09-14 utility 改成不占**卡组**卡位时，18 张卡的描述加了 `不占用卡位`。
- 2026-09-30 上线独立升级位上限后，每张已拥有的 utility 仍计 1 个升级位：`CardScript.IsUtilityPassive` 识别它们，`UtilityFuncManagerScript.CountUpgradeCards` 每张计 1，`ShopManager.BuyFunc` 在 `CountUpgradeCards(playerDeckRef) >= upgradeCap.value` 时拦截购买（`ShopManager.cs:321`），升级 panel 显示 N/M。
- 所以 `occupiesDeckSlot = 0` 仍为真（不占卡组卡位），但无限定的「不占用卡位」会让玩家理解成两种上限都不占。方案不改机制，只把文案改成不解释的类别前缀。详见 `plans/plan-upgrade-slot-cap-2026-09-30.md`。

## 3. 书写约束

- 前缀精确为 `被动(升级): `：半角 ASCII 括号 `(` `)`、半角冒号 `:` + 一个空格；不加引号或装饰。
- 不要用 `【】` 包前缀：`RobotoCondensed-Regular SDF` 没有 `【】` 字形，TMP 会渲染成空白。
- 不要用 `[ ]` 包前缀：方括号专用于 tag 引用（如 `[苏醒]`），见 `docs/CardDesc_TagReference_Convention_v2.md`。
- `[苏醒]` / `[诅咒]` / `[复活]` 是既有 tag 引用，必须保留。

## 4. 精确目标（18 张）

路径均相对 `Assets/Prefabs/Cards/4.0/`。目标列为改后 `CardScript.cardDesc` 的完整值。

| Prefab | 显示名 | 目标 cardDesc |
|---|---|---|
| `1_Uncommon/UTILITY_CREATURES_1.prefab` | 实体化 | `被动(升级): <b>25%</b> 概率只掷出实体卡` |
| `0_Common/UTILITY_DISCOUNT_1.prefab` | 碎片整理 | `被动(升级): <b>25%</b> 概率: <b>1</b> 件随机商品半价` |
| `1_Uncommon/UTILITY_HALFPRICE_1.prefab` | 精明 | `被动(升级): 必出 <b>1</b> 件半价商品` |
| `0_Common/UTILITY_INCOME_1.prefab` | 增值 | `被动(升级): 收入 <b>+4</b>` |
| `0_Common/UTILITY_ODDS_1.prefab` | 探索 | `被动(升级): 首个货架必含 <b>1</b> 件商店被动卡` |
| `1_Uncommon/UTILITY_ODDS_2.prefab` | 自审 | `被动(升级): <b>25%</b> 概率多出 <b>1</b> 商店被动卡` |
| `1_Uncommon/UTILITY_OPTION_1.prefab` | 明晰 | `被动(升级): 商店货架 <b>+1</b>` |
| `0_Common/UTILITY_OPTION_P_1.prefab` | 过载 | `被动(升级): <b>25%</b> 概率:货架 <b>+1</b>` |
| `0_Common/UTILITY_REROLL_1.prefab` | 重播 | `被动(升级): 免费重掷次数 <b>+1</b>` |
| `2_Rare/UTILITY_SLOT_R.prefab` | 癫狂 | `被动(升级): <b>25%</b> 概率:多出 <b>1</b> ✦✦✦卡` |
| `0_Common/UTILITY_SLOT_U_1.prefab` | 裂变 | `被动(升级): <b>25%</b> 概率:多出 <b>1</b> 张✦✦卡` |
| `1_Uncommon/UTILITY_SLOT_U_2.prefab` | 升级 | `被动(升级): 每次生成货架必出 <b>1</b> 张✦✦卡` |
| `1_Uncommon/UTILITY_SPELLS_1.prefab` | 窥探 | `被动(升级): <b>25%</b> 概率:只掷出现象卡` |
| `1_Uncommon/UTILITY_TAG_AWAKEN.prefab` | 清醒 | `被动(升级): <b>25%</b> 概率:多出 <b>1</b> 张[苏醒]卡` |
| `1_Uncommon/UTILITY_TAG_CURSE.prefab` | 增生 | `被动(升级): <b>25%</b> 概率:多出 <b>1</b> 张[诅咒]卡` |
| `1_Uncommon/UTILITY_TAG_REVIVE.prefab` | 感染 | `被动(升级): <b>25%</b> 概率:多出 <b>1</b> 张[复活]卡` |
| `1_Uncommon/UTILITY_WEIGHT_R.prefab` | 迭代 | `被动(升级): ✦✦✦卡的出货权重 <b>×2</b>` |
| `0_Common/UTILITY_WEIGHT_U.prefab` | 深入 | `被动(升级): ✦✦卡的出货权重 <b>×2</b>` |

## 5. 实施范围

1. **18 张 prefab**：只改 `CardScript.cardDesc`，逐字落到上表目标值，其余序列化字段不动。prefab YAML 中中文是 `\uXXXX` 转义且长 desc 有折行，应通过解析后的序列化值修改/用 Unity 序列化保存，不要按未转义字面中文 grep/replace；diff 应只有这些 `cardDesc` 值。
2. **Notion 4.0 card database**：同一批 18 个 `CARD_TYPE_ID` 的 `card desc` 改为对应目标去掉 `<b>` / `</b>` 后的可见文字（如 `被动(升级): 收入 +4`）；`tag` 仍是 `["被动"]`，其他列不动。写前重新拉当前表，`tools/outputs/notion_40db_rows.json` 只是缓存，不直接改缓存或历史导出。
3. **约定文档**：在 `docs/CardDesc_TagReference_Convention_v2.md` 的免括号 clause-head 列表补 `被动(升级):`（与 `被动:` 并列），避免后续审计误判。
4. **不改**：运行时脚本、`isPassive` / `utilityKind` / `occupiesDeckSlot`、升级位计数与上限数值、其他 17 张非 utility 被动卡的 `被动: ...`、任何非 UTILITY 卡描述或历史审计/快照文件。

`myTags` 的 `[被动]` tag 和 hover tooltip 均不变。

## 6. 验收

- 18 张 `UTILITY_*` 的 `cardDesc` 与 §4 全等；每张以 `被动(升级): ` 开头；18 张中 `不占用卡位` 归零。全池只有这 18 张的 cardDesc 改动。
- 18 张 prefab 的 `isPassive = 1`、`utilityKind != None`、`occupiesDeckSlot = 0` 保持；非 utility RELIC 的描述保持原样。
- `tools/check_consistency.bat` 不再报这 18 条的 desc drift（先记录 baseline；只对本次 18 条验收，不吞并无关旧 drift）。Notion 对应 18 行已更新且 `tag` 不变。
- 若随后获准做展示验证：看任一 utility 卡面（如增值）确认 `被动(升级):` 的括号与冒号正常绘制、不出现空白方框，长描述不溢出。仅文案改动，不改字体/布局；不要求 Play Mode 测试。

## 7. 现状证据（2026-12-22 核对）

- `Assets/Prefabs/Cards/4.0` 全池：18/18 `UTILITY_*` prefab 的 cardDesc 含“不占用卡位”，18/18 含 `被动:` 前缀；另有 17 张非 utility 被动卡不含这个词。
- 12-15 缓存的 Notion 4.0 DB：120 行中同样只有 18 行 `UTILITY_*` 含“不占用卡位”，18 行 `tag` 都是 `["被动"]`；显示名与本表一致。
- `ShopManager.cs:321` 的 gate 与 `UtilityFuncManagerScript.CountUpgradeCards` 证实升级位上限已生效；`IncreaseUpgradeCap.prefab` 的购买文案仍为 `购买: 升级位 <b>+1</b>, 放逐自身`，不在改动范围。

## 8. 实施记录（2026-12-22）

- **Prefab（已完成，验证绿）**：Unity 序列化路径（`LoadPrefabContents` → SerializedObject → `SaveAsPrefabAsset`）改 18/18，0 失败；盘上重提取与 §4 目标逐字全等；全 Prefabs 树（含 3.0/System 池）`不占用卡位` 归零且仅这 18 个文件有 diff。
- **预期外的良性 schema 物化**：Unity 按当前 `CardScript` 类结构重序列化，diff 除 cardDesc 外出现两类额外行，均经字段级机器比对证实无损——① 3 张（INCOME_1/ODDS_1/REROLL_1，历史上未随批量重存）`takeUpSpace: 1` → `physicalDeckCard: 1`，值 1→1 经 `CardScript.cs:32` 的 `[FormerlySerializedAs]` 映射保留；② 其余文件补齐新 schema 默认行（`wildcardTypeFilter: 0` ×15、`alwaysShowAttack: 0` ×3，均为类默认值，对 utility 被动语义正确）。其余 15 张 HEAD 时已是新 schema，未触碰的卡（如 IncreaseUpgradeCap）无 diff。
- **Notion（12-22 排队时记录，实际未执行，最终收尾见 §9）**：写前重拉（`notion_40db_rows_20261222_092538.json`，120 行）证实 18 行 desc 与预期 before 值逐字一致、tag 全为字符串 `'["被动"]'`；首次运行触发 SQL 配额触顶（发生在预检读阶段，**未写入任何行**）。按 11-29 判例不密集重试；用户裁定今晚 18:30 再跑，已排单次定时任务（cron 30 18 22 12 *）自动执行更新脚本（SQL 预检 + 写入 + SQL 全量终验 + 幂等续跑），跑完接 `check_consistency.bat` 并释放 claim。
- **工具坑（新增）**：`notion-fetch` 返回的是 JSON 字符串且为**陈旧快照**（"as of" 停在过去日期，实测停在 12-05）——校验必须走 `notion-query-data-sources` SQL 通道，不能 fetch 页面。
- **12-22 当时遗留待办（已于 2026-12-26 处理，见 §9）**：Notion 后台任务完成后跑 `tools/check_consistency.bat` 收尾（catalog 第三侧在下次符合上传条件的运行时会话才会刷新 desc，见 §6 验收的时序依赖）；Play 内任看一张 utility 卡面确认 `被动(升级):` 括号/冒号绘制。

## 9. 收尾记录（2026-12-26）

- **Notion（已完成）**：§8 所述 12-22 18:30 单次定时任务实际从未执行（调度器中无该任务，线上 18 行一直保持旧值，疑似排在原宿主进程内的 cron 随进程结束而丢失）。2026-12-26 改用 DSH Notion 插件（`notion-update-page`）直接更新 18 行 `card desc`，未使用 `notion_update_40db_utility_passive_desc_20261222.js`（避免逐行 SQL 预检与本地 `.kimi-code` token 依赖），未触碰 `tag` 或其他列。写前实时 SQL 核对旧值 18/18 吻合，写后 SQL 终验 18/18 等于 §4 去 `<b>` 文本且 `tag` 全为 `["被动"]`。
- **Prefabs 与约定文档核对**：按 YAML 折行规则解析盘上 18 个 prefab，真实 `cardDesc` 与 §4 逐字全等 18/18；`isPassive=1`、`utilityKind!=0`、`occupiesDeckSlot=0`、`myTags`（Passive）均未变；全 `Assets/Prefabs` 树无 `不占用卡位`，其余 17 张非 utility `被动:` 卡未动。约定文档已含 `被动(升级):` 且 diff 仅含本计划这一条改动。`TagDesc_Passive`（“在场期间持续生效的效果”）无卡位表述，不冲突。
- **提取工具折行 bug 修复**：`tools/outputs/extract_unity_cards_40.py` 的 `dec()` 原先把 YAML 双引号字符串折行 `\n\s*` 直接删成空串，导致旧快照里 55 张卡的 `cardDesc` 在折行处丢空格（仅影响提取 JSON，不影响 Unity 内真实值，`check_consistency.py` 的 `norm_desc` 去全部空白故也不报错）。已改为按 YAML 规则展开（单个换行+缩进→一个空格，N 个连续换行→N-1 个换行），与 PyYAML 解析全池 114 张卡 `cardDesc` 对比 0 差异。
- **快照与一致性检查**：已刷新 `unity_cards_40_current.json`、`notion_40db_rows.json` 及各自 dated twin。相对 HEAD：`unity_cards_40_current.json` 仅 55 行 `cardDesc` 变化（18 张 UTILITY 新文案 + 37 张非 UTILITY 还原折行处被误删的空格，0 其他字段变化）；`notion_40db_rows.json` 仅 18 行 UTILITY 的 `card desc` 变化（0 新增/删除行，0 其他字段变化）。运行 `python tools/check_consistency.py`（未加 `--refresh`，避免 `dump_catalog.py` 用本地空库覆盖 `catalog_current.tsv`）：`unity=114 notion=120(active 114) catalog=114 | ERROR=0 WARN=56 INFO=0`（exit 0），56 条 WARN 全部为既有的 `catalog.stale`（prefab 最后提交日晚于 12-15 catalog 上传日），18 张 UTILITY 无 desc/tag 等任何字段漂移。报告：`tools/outputs/consistency_report_2026-12-26.html`。注：本次提交后这 18 张 prefab 的最后提交日变为提交当日，`catalog.stale` WARN 计数会随之上升（仅 WARN 级“未重传”提示，与文案无关）。
- **catalog 无需上传（纠正 §8 判断）**：服务器 `card_catalog` 只上传/存储 `cardTypeID, name, tags, rarity, cost`（`Assets/Scripts/Net/CardCatalogUploader.cs` `AppendFrom`、`server/onedeck-api/server.js`、`tools/check_consistency.py:312` 注释），不含 `cardDesc`；本次 `myTags` 也未变，因此 catalog 侧零影响，不存在“下次符合上传条件的运行时会话刷新 desc”一说。
- **未做项**：Play 模式卡面展示验证（未获 Play 授权）。风险评估为低：18 条新文案均比旧文案短，新增字符仅为半角 `(` `)` `:` 与空格（RobotoCondensed SDF 均有字形），不含 `【】` 或全角标点。
