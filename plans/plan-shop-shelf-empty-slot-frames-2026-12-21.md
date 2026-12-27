# 商店货架：面板不缩小、不消失 + 常驻空卡位（实施计划）

> Status: implemented
> Evidence: 0bb45934 (shop shelf empty-slot frames)
> Regression: 0/2 closed; editmode-pending: RC-20260910-row91, RC-20261221-row206

- 日期：2026-12-21
- 原状态：**已实施并提交**（commit `0bb45934`，2026-12-21 `feat(shop): persistent shelf empty-slot frames`；2026-12-26 回填状态行，原误写为「已确认，待实施」且称未改运行时代码/资源）
- 直接来源：用户 2026-12-21 的商店阶段反馈——卡片被购买后商店 panel 动态缩小、货架被清空后商店 panel 消失；要求改为不缩小、不消失，空货架显示空卡位（和卡组 panel、商店升级 panel 一样）
- 用户已确认（2026-12-21，提问答复）：
	- 空卡位数量 = **按本轮货架张数**
	- 购买后 = **原地留空**
- 相关计划：`plans/plan-upgrades-panel-empty-slots-2026-12-06.md`、`plans/plan-utility-panel-parity-2026-12-06.md`、`plans/plan-shop-sectionpanels-live-tuning-2026-09-22.md`、`plans/plan-shop-shelf-objperrow-wrap-2026-09-10.md`
- 实施前阅读：`docs/Testing_Realism_Guide.md`、`docs/VisualBugPrevention_Guide.md`；本计划不要求运行 Play Mode 测试，只有用户明确要求时才跑
- 开工条件：用户明确说「修改代码」

## 0. 一句话结论

商店 panel 的取景目标从「还在货架上的卡片」改为「**本轮货架的全部卡位**」：每次进店 / 重掷生成 N 张货架卡时，同时在它们身后放 N 个常驻空卡位（沿用卡组 / 升级 panel 的 `EmptyCardSpace` 外观）。本轮购买只把被买的那张卡从列表里拿走，**不改卡位数**，所以 panel 不会缩；全部买完时 N 个空卡位仍在，panel、标题、重掷按钮仍在。重掷时按新货架张数重新生成卡位。展示层把「固定格位」与「当前列表下标」分开；结算阶段的整架隐藏仍然优先。

## 1. 用户确认的规则与范围

| 项 | 结论 | 性质 |
|---|---|---|
| 购买时 panel | 本轮内买任何一张卡都不缩小、不消失 | 用户要求 |
| 空货架 | 不隐藏商店 panel / 标题 / 重掷按钮；显示空卡位 | 用户要求 |
| 空卡位外观 | 与卡组 panel、商店升级 panel 相同：复用现有 `EmptyCardSpace` 预制体、同卡面尺寸、同层级（在卡片身后） | 用户要求（「和…一样」） |
| 空卡位数量 | **按本轮货架张数**：进店或重掷后实际生成 N 张货架卡，就有 N 个卡位；本轮内购买不改变 N；重掷后按新张数重定（可 4 → 3） | 用户已确认 |
| 购买后其余卡片 | **原地留空**：只有被买的那一格变空，其它卡片不平移、不补位、不换行 | 用户已确认 |
| 重掷 | 旧卡位随旧货架一起换新；张数变化时 panel 合法地适配新边界（panel 宽度随新张数收放，如 4→3 变窄一列）；重掷按钮在空货架时仍可点（付得起就重掷） | 用户已确认（2026-12-21 复核无异议） |
| 不改 | 卡组 panel、升级 panel 的现有行为；商店出牌 / 价格 / 重掷价格逻辑；重复卡共享卡位规则；商店结算（settle）模式与阶段转场；美术资源 | 非目标 |

> 旧的 2026-09-22 记录「an empty shelf hides the Shop panel + header + reroll button entirely」（`plans/plan-shop-sectionpanels-live-tuning-2026-09-22.md:10`）被本计划取代；该文件是历史记录，不回改正文，取代关系记在本节。

## 2. 现状与根因（已核对代码）

### 2.1 panel 收缩 / 消失的直接原因

- `ShopSectionPanels.RefreshLayout()`（`Assets/Scripts/UXPrototype/ShopSectionPanels.cs:216-232`）给三个 panel 喂的取景目标不对称：
	- Shop ← 仅 `SpawnedShopCards`（`:225`）
	- Deck ← `SpawnedPlayerCards` + `SpawnedEmptySlots`（`:226-228`）
	- Upgrades ← `SpawnedUtilityCards` + `SpawnedUtilitySlots`（`:229-231`）
- `FitPanel(...)` 用目标中心算包围盒并补边（`ComputeContentBounds`，`:291-305`；空列表返回零包围盒）。可见性判断在 `:449` 附近：
	`bool visible = content.size.sqrMagnitude > 0.0001f && (!reroll || _shelfVisible);`
	商店调用时 `reroll: true`。因此买一张少一个目标 → 包围盒变小 → panel 重算；最后一张买掉 → 包围盒为零 → `_shopPanel`、`_shopHeader`、`_rerollButton` 一起 `SetActive(false)`。`ComputeContentBounds_EmptyList_ReturnsZeroBounds` 和 `FitPanel_ShelfSuppressionPersistsAcrossRefits_AndClearsOnRestore`（`Assets/Scripts/Editor/Tests/ShopSectionPanelsTests.cs`）锁着现状的相关部分。

### 2.2 购买路径与「补位重排」

- `ShopManager.BuyFunc(int itemIndex)`（`Assets/Scripts/Managers/ShopManager.cs:291-386`）：`var cardToBuy = currentShopItemDeckRef.deck[itemIndex];`（`:294`）→ 各购买门槛 → `currentShopItemDeckRef.deck.Remove(cardToBuy);`（`:354`）→ `ShopSectionPanels.RefreshIfActive()`（`:374`）→ `ShopUXManager.Instance?.OnCardPurchased(itemIndex);`（`:381`）。
- `ShopUXManager.OnCardPurchased(int purchasedCardIndex)`（`:1195-1265`）调 `RemoveFromShopCards(...)`，把买到的卡移入 `_spawnedPlayerCards` / `_spawnedUtilityCards` 并清 `shopItemIndex = -1`，最后 `RelayoutPlayerDeckCards()`（其结尾 `ShopSectionPanels.Instance?.RefreshLayout();`，`:603-621`）。
- `ShopUXManager.RemoveFromShopCards(int purchasedCardIndex)`（`:773-806`）当前是主动补位：`_spawnedShopCards.RemoveAt(...)` → 把剩余卡的 `shopItemIndex` 重新赋成 `0..Count-1` → 再把每张剩余卡（或放大 / 悬停中的 `ShopCardView.NotifySlotMoved`）tween 到 `GetShopItemSlotPosition(shopItemIndex)` → `RelayoutDeckBand()`。**这个「重新定位剩余卡片」的循环就是补位行为；`RemoveAt` 与下标重编号本身必须保留（见 2.3）。**

### 2.3 `shopItemIndex` 身兼两职（关键约束）

- 它既是**当前列表下标**：`ShopCardView.TryPurchase()` 调 `ShopManager.me.BuyFunc(_cardPhysObj.shopItemIndex)`（`Assets/Scripts/UXPrototype/ShopCardView.cs:875-881`），而 `BuyFunc` 用它索引 `currentShopItemDeckRef.deck[itemIndex]`（该列表与 `_spawnedShopCards` 同序）。购买后 `RemoveAt` 使剩余卡在逻辑列表中的下标前移，因此 `shopItemIndex` **必须继续重编号成连续列表下标**；否则下一次点购会买到错卡或越界。
- 它又被当作**格位下标**：`RelayoutAll()`（`:653-672`）和 `RemoveFromShopCards()` 用 `GetShopItemSlotPosition(shopItemIndex)` 摆放卡片。
- 结论：不能把 `shopItemIndex` 就地改成固定格位；需要另加一个**仅用于布局的稳定格位下标**。列表下标继续管「买第几张」，格位下标管「画在哪一格」。
- `ShopCardView` 的其它检查（`:142` 的 `isShopItem = shopItemIndex >= 0`、`:869-873` 的结算压暗判定）仍读 `shopItemIndex`，不改语义。`CardPhysObjScript.cs:20` 现有 `public int shopItemIndex = -1;`。
- 前提假设（2026-12-21 评审补充）：`ShopBoardPipeline` 产出的货架不含 null / 无 `CardScript` 的项——两个生成循环遇到这类项会 `continue` 跳过且不入 `_spawnedShopCards`，而 `shopItemIndex` 按 deck 下标 `i` 写；该前提今天成立，一旦破既有的「列表同序」假设先失效，与本计划新增的 `shopSlotIndex` 无关。

### 2.4 卡组纵带的偏移也依赖货架张数

- `ShopUXManager.CurrentDeckPos()`（`:523-535`）用 `Mathf.CeilToInt((float)_spawnedShopCards.Count / perRow)` 算货架占几行，再把 `playerDeckPos` 下移 `(shelfRows - 1) * yOffset`。若不改成卡位数，4 张买成 3 张时虽然第 2 行空卡位还在，卡组纵带却会抬回去压住它们。结算固定位置分支（`SettleDeckPanelTopY.HasValue`）不动。
- 当前池一张货架最多 5 张、`objPerRow = 3`，会出现两行；重掷后张数可变（3 + 加成 / 保底 / 概率追加）。

### 2.5 现成可抄的同类实现

- 卡组空槽：`SpawnEmptySlots(int fromSlot, int count, bool animate)`（`:1364-1395`）——实例化 `emptyCardSpacePrefab`，位置 `GetPlayerDeckSlotPosition(...) + (0, 0, emptySlotZOffset)`，加进 `_spawnedEmptySlots`。
- 升级空槽：`SpawnUtilitySlots(int fromSlot, int count, bool animate)`（`:1413-1448`）——同预制体，位置在升级网格 + `emptySlotZOffset`，缩放 `physCardSize * utilityPanelCardScale`，加进 `_spawnedUtilitySlots`；`SpawnAdditionalUtilitySlots()`（`:1397-1407`）随上限增量补槽。
- 商店卡片：`SpawnShopCardsInternal()`（`:1556-1622`）和 `InstantiateShopPhysCards()`（`:251-319`）用 `GetShopItemSlotPosition(i)`（`:509-514`，row = i / objPerRow、col = i % objPerRow）摆放，设 `physObjScript.shopItemIndex = i`。
- 层级：货架卡 z≈0，空卡位加 `emptySlotZOffset = 0.1f`，panel 在 `PanelZ = 0.5`；所以空卡位应在卡后、panel 前，现有 `TargetsOf(...)` 通过 `CardPhysObjScript.TargetPosition` 读中心（`ShopSectionPanels.cs:427-438`）。

## 3. 设计

### 3.1 两个下标

| 字段 | 含义 | 生命周期 |
|---|---|---|
| `CardPhysObjScript.shopItemIndex`（现有） | 当前 `_spawnedShopCards` 与 `currentShopItemDeckRef.deck` 的**实时列表下标** | 生成时 0..N-1；购买后剩余卡重新编号为 0..Count-1；卡离开货架后 -1（现状不变） |
| `CardPhysObjScript.shopSlotIndex`（新增，`public int shopSlotIndex = -1;`） | **固定格位下标**（0..N-1） | 生成时=该轮格位号，**整轮不再改**（除非重掷重建）；卡被购买后清 -1；与 `shopItemIndex` 互不替代 |

- 摆放（含 `RelayoutAll` 的实时调参重排）读 `shopSlotIndex`。
- 点购 / 售价 / 与 `BuyFunc` 的接口继续读 `shopItemIndex`（连续列表下标）。
- 购买后 `shopItemIndex` 重编号循环保留；`shopSlotIndex` 保持不变。

### 3.2 货架空卡位

- 新字段 `private readonly List<GameObject> _spawnedShopSlots = new();`，公开只读 `public IReadOnlyList<GameObject> SpawnedShopSlots => _spawnedShopSlots;`（镜像现有 `SpawnedEmptySlots` / `SpawnedUtilitySlots` getter 风格）。
- 实例与卡组空槽一致：`emptyCardSpacePrefab`，父节点 `spawnParent`，位置 `GetShopItemSlotPosition(slotIndex) + new Vector3(0f, 0f, emptySlotZOffset)`，目标缩放 `physCardSize`（1× 卡面，不用升级面板的 `utilityPanelCardScale` 计算），设置 `TargetPosition`。入场弹性可沿用 `emptySlotSpawnDuration` / `emptySlotSpawnStagger`，非验收项。
- 建议落点：新 partial 文件 `Assets/Scripts/UXPrototype/ShopUXManager.ShelfSlots.cs`（AGENTS 的 clean-as-you-code：商店展示新功能不写进 `ShopUXManager.cs` 主文件）。`ShopUXManager.cs:7` 的类声明改成 `public partial class ShopUXManager : MonoBehaviour`；主文件只留接线级小改。
	- `public int SpawnedShopSlotCount => _spawnedShopSlots.Count;`
	- `private void RebuildShelfSlots(int count)` / `private void ClearSpawnedShopSlots()`（名称可按实现微调，但语义照下）。
- **数量 = 本轮货架张数**：`count = shopItems.deck.Count`（生成后的实际货架卡数）。不是卡组上限、不是升级上限，不补满一行。
- **重置时机**：
	- 进店：`InstantiateShopPhysCards()` 先 `ClearSpawnedShopCards()`；生成卡片的同一步把卡位重建为 `shopItems.deck.Count` 个（在末尾 `RelayoutDeckBand()` 之前），让同一帧的 `RefreshLayout` 就能看到卡位。0 张时清空且无卡位（结算模式路径）。
	- 重掷（2026-12-21 评审定线）：`SpawnNewShopCardsAfterDelay()`（`:1494-1531`）在 `_spawnedShopCards.Clear()`（`:1518`）之后同段补 `ClearSpawnedShopSlots()`；`SpawnShopCardsInternal()` 在生成循环之后、末尾 `RelayoutDeckBand()`（`:1619`）之前 `RebuildShelfSlots(shopItems.deck.Count)`。进店路径由 `InstantiateShopPhysCards()` 统一负责——两条路径各自恰好重建一次，任一早退分支都不留旧卡位。
	- 清场：`ClearSpawnedShopCards()`（`:337-350`）里同步销毁并清空 `_spawnedShopSlots`。放在 `if (PhaseTransitionDriver.OwnsDeckCards) return;` 之后，与卡片同进同退，避免转场期间空卡位先消失或跨阶段残留。`ClearSpawnedPlayerCards()` 不动（只清卡组 / 升级的空槽）。
- `shopSlotIndex` 写入：`InstantiateShopPhysCards()` 的生成循环、`SpawnShopCardsInternal()` 的生成循环，都同时设 `shopItemIndex = i; shopSlotIndex = i;`。`OnCardPurchased` 各分支把买走卡的 `shopItemIndex = -1` 时一并 `shopSlotIndex = -1`。

### 3.3 摆放 / 重排改动

- **`RemoveFromShopCards(int purchasedCardIndex)`**（`:773-806`）：
	1. 保留 `_spawnedShopCards.RemoveAt(...)`；
	2. 保留剩余卡的 `shopItemIndex = i` 重编号循环；
	3. **删除**把剩余卡重新 tween 到 `GetShopItemSlotPosition(shopItemIndex)` 的循环，以及随之而来的 `NotifySlotMoved` 调用——购买后其余卡片不再移动；
	4. 保留末尾 `RelayoutDeckBand()`（它经 `RelayoutPlayerDeckCards()` → `RefreshLayout`，负责买后重算 panel，开销与现状相同；卡片不移动是因为不再有定位写入）；卡位仍在，数量不变。
- **`RelayoutAll()`**（`:653-672`）：商店卡片循环改为用 `physObj.shopSlotIndex` 取 `GetShopItemSlotPosition(...)`；跳过放大中的卡、悬停中的卡走 `view.NotifySlotMoved(...)` 的既有逻辑保留（实时调参动了格位时仍要同步悬停 / 放大卡的原位）。**循环守卫保持现有 `shopItemIndex < 0`**（语义即「是否在架上」；买走的卡先 `RemoveAt` 再置 -1，列表内剩余卡两个下标恒同号，守卫无需换）。
- **卡位跟随（2026-12-21 评审定线）**：只写进 `RelayoutDeckBand()`（`:679-724`）一处——按 `GetShopItemSlotPosition(i) + (0,0,emptySlotZOffset)` 用 `SetPositionImmediate` 同步 `_spawnedShopSlots[i]`（与升级空位同样即时）。`RelayoutAll()` :671 本就调用 `RelayoutDeckBand`，它是所有重排路径的交集，无需另写。Inspector 实时调 `shopItemPos / xOffset / yOffset` 时，卡片与空卡位一起走，panel 仍由 `RelayoutPlayerDeckCards → RefreshLayout` 适配。
- **`CurrentDeckPos()`**（`:523-535`）：行数改由**卡位数**决定：
	`int shelfSlotCount = Mathf.Max(_spawnedShopSlots.Count, _spawnedShopCards.Count);`
	`int shelfRows = Mathf.CeilToInt((float)shelfSlotCount / perRow);`
	余下公式不变。这样 4→3 的购买不会抬回卡组纵带，空卡位第 2 行仍被覆盖；重掷到 3 张时随新卡位数回到单行。最大值兜底只为卡位尚未重建的瞬时 / 旧测试夹具不重叠，正常路径两者一致（卡位数 ≥ 剩余卡数）。

### 3.4 Panel 取景与可见性

- `ShopSectionPanels.RefreshLayout()`（`:216-232`）的 Shop 目标改为：
	`TargetsOf(ux != null ? ux.SpawnedShopCards : null)` **并追加** `TargetsOf(ux != null ? ux.SpawnedShopSlots : null)`。
	与 Deck（卡 + 卡组空槽）、Upgrades（升级卡 + 升级空槽）完全同构。`SpawnedShopSlots` 为 null / 0 时退化为现状，不破坏现有调用方与测试。
- 不再改 `FitPanel` 的几何 / 补边 / tween 逻辑。本轮内卡位集合不变 → 目标中心集合与 `ComputeContentBounds` 结果不变 → panel 尺寸、标题、重掷按钮的几何不变（重复 refit 是幂等的）。
- **可见性门保留原样**：`content.size.sqrMagnitude > 0.0001f && (!reroll || _shelfVisible)`。
	- 空货架时卡位让 `content` 非零（`ComputeContentBounds` 非空）；
	- 结算模式仍通过 `ShopSettleMode.cs:220` 的 `ShopSectionPanels.SetShelfVisibleIfActive(false)` 整架隐藏（`_shelfVisible = false`），即使卡位非空、即使之后又发生 refit，也仍隐藏；`:1491` 的恢复逻辑照旧。**不得**把 `visible` 简化成「有内容就显示」而丢掉 `_shelfVisible`。
	- 重掷按钮的可用 / 置灰（`RefreshRerollState`）不变；它不再因「最后一张买掉」而随 panel / header 一起失活。

### 3.5 生命周期一览

| 事件 | `_spawnedShopCards` | `_spawnedShopSlots` | Shop panel / 标题 / 重掷按钮 |
|---|---|---|---|
| 进店 / 重掷后生成 N 张 | N 张，`shopItemIndex = shopSlotIndex = 0..N-1` | N 个，位置 0..N-1 | 按 N 格边界适配一次；有货架即显示（除非 `_shelfVisible=false`） |
| 买掉非最后一张（如 4→3） | 少一张；剩余卡 `shopItemIndex` 重编号为 0..2，`shopSlotIndex` 仍为原格位（如 0、2、3） | 仍 4 个 | 不变（同尺寸同位置）；剩余卡不动，被买格露出空卡位 |
| 买掉最后一张（1→0） | 空 | 仍 1 个 | 仍激活、边界不变；空卡位可见；重掷按钮仍可点（按 `RefreshRerollState`） |
| 重掷后变 M 张（如 4→3） | 旧卡销毁，新 M 张（`shopItemIndex` 重排 0..M-1） | 旧卡位销毁，新 M 个（0..M-1） | 按新边界适配；卡组纵带按新卡位行数移动 |
| 卖出卡组 / 升级卡 | 不变 | 不变 | Shop panel 参数不变；Deck / Upgrades 各自按其目标重算 |
| 结算模式激活 / 离开商店 / 转场 | 按现有流程清空或保留给过场飞行 | 与卡片同步清空（`OwnsDeckCards` 时保留） | 仍由 `SetShelfVisible(false)` / `HideIfActive` 控制，优先级不变 |
| 重新进店 | 全新 N 张 | 按新 N 重建 | 按新边界适配并显示 |

## 4. 施工清单（按文件）

1. `Assets/Scripts/UXPrototype/CardPhysObjScript.cs`（`:20` 附近）：新增 `public int shopSlotIndex = -1;`（英文短注释说明仅布局用、固定格位）。
2. 新建 `Assets/Scripts/UXPrototype/ShopUXManager.ShelfSlots.cs`：`partial class ShopUXManager` 的卡位字段、getter、`RebuildShelfSlots(int count)`（带 `emptyCardSpacePrefab == null` 早退，镜像 `SpawnEmptySlots` :1366，EditMode 夹具不挂 prefab 时安全）、`ClearSpawnedShopSlots()`；含本功能自己的简短英文 `VISUAL-FIX(2026-12-21):` 说明块。
	- 2026-12-21 评审定线：补位删除这一行为变更的**主 VISUAL-FIX 块落在主文件 `RemoveFromShopCards` 编辑点**（§4.3）；其上方 `VISUAL-FIX(2026-09-11)` 旧块保留为历史记录，仅在块尾追加一行 superseded 指针（描述的补位循环已删，指向新块）。
3. `Assets/Scripts/UXPrototype/ShopUXManager.cs`：
	- 类声明 `public partial class ShopUXManager : MonoBehaviour`；
	- `InstantiateShopPhysCards()`：生成循环写入 `shopSlotIndex = i`；在末尾 `RelayoutDeckBand()` 之前按 `shopItems.deck.Count` 重建卡位（早退 0 张路径保持无卡位）；
	- `SpawnShopCardsInternal()`：生成循环写入 `shopSlotIndex = i`；末尾 `RelayoutDeckBand()` 之前 `RebuildShelfSlots(shopItems.deck.Count)`；
	- `SpawnNewShopCardsAfterDelay()`：`_spawnedShopCards.Clear()` 之后补 `ClearSpawnedShopSlots()`；
	- `ClearSpawnedShopCards()`：`ClearSpawnedShopSlots()`（在 `OwnsDeckCards` 早退之后）；
	- `RemoveFromShopCards()`：去掉其余卡定位 tween / `NotifySlotMoved` 循环，保留 `RemoveAt`、`shopItemIndex` 重编号、末尾 `RelayoutDeckBand()`；在编辑点落主 `VISUAL-FIX(2026-12-21):` 块（英文 why-only），旧 `VISUAL-FIX(2026-09-11)` 块尾加 superseded 指针；
	- `RelayoutAll()`：摆卡改用 `shopSlotIndex`（守卫不变，见 §3.3）；`RelayoutDeckBand()`：新增货架卡位 `SetPositionImmediate` 同步（唯一同步点，见 §3.3）；
	- `CurrentDeckPos()`：行数取卡位数（`Mathf.Max(卡位数, 剩余卡数)`）；
	- `OnCardPurchased()`：买走的卡清 `shopSlotIndex = -1`（与现有 `shopItemIndex = -1` 同处）。
4. `Assets/Scripts/UXPrototype/ShopSectionPanels.cs`（`:225` 一带）：Shop 目标追加 `TargetsOf(ux.SpawnedShopSlots)`（保持空值容错）。不动可见性表达式与几何。
5. 测试：新增 / 扩展 EditMode 测试（见 §6）。
6. 文档：
	- `docs/ShopSystems.md`：在 Shop panels / layout 段落补一条货架常驻空卡位规则（数量=本轮张数、原地留空、重掷重定、panel/header/reroll 不因空货架隐藏、结算隐藏仍优先）。
	- `docs/RegressionChecklist.md`：新增一行本行为；对第 91、92 行中「shelf reflows, no holes」「tweens up to row 0 (no holes)」「shifts cards left/up with no holes」等**购买补位**旧断言按仓库规则加删除线并标 `(Obsolete 2026-12-21)`（不删行）；两行的其它断言（wrap 屏内、卡组纵带、滚轮、放大恢复等）保留并改写为原地留空下的对应表述。
	- 可在 `plans/plan-shop-sectionpanels-live-tuning-2026-09-22.md` 顶部加一行「空货架隐藏条款已被 plan-shop-shelf-empty-slot-frames-2026-12-21 取代」的注记（历史正文不改）。
	- 实施完成后在本计划追加「执行记录」：改动文件、编译新鲜度、测试结果、未验证的 Play 项。

## 5. 规范与风险

- 这是商店展示层的行为变更（非纯内部重构）。`RemoveFromShopCards` 去掉补位、`ShopSectionPanels` 取景列表变更等视觉路径按 `docs/VisualBugPrevention_Guide.md` 写 `VISUAL-FIX(2026-12-21):` 块（英文、why-only），并在 `docs/RegressionChecklist.md` 留新行。注释 / 文档英文政策遵守；本计划中文沿用仓库计划文档惯例。
- **别把 `shopItemIndex` 改成稳定槽位**：`BuyFunc` / `ShopCardView.TryPurchase` 依赖连续列表下标。只新增 `shopSlotIndex` 给布局。
- **别丢 `_shelfVisible` 门**：卡位使空货架也「非空」，若丢掉该门，结算模式的整架隐藏会回归。
- **别只改 `RemoveFromShopCards` 不改 `CurrentDeckPos`**：4→3 时卡组纵带会抬起压住第二行空卡位。
- **别漏实时调参重排**：`RelayoutAll()` 是 Inspector 改值后的重排通道，必须让卡片读 `shopSlotIndex` 且让卡位随 `GetShopItemSlotPosition` 移动；否则拖动 `shopItemPos/xOffset/yOffset` 后卡与空卡位错位。
- **卡位生命周期与 `PhaseTransitionDriver.OwnsDeckCards`**：沿用 `ClearSpawnedShopCards()` 的早退保护，卡位与卡片同清同留，防止转场飞行期间空位提前消失或回到商店残留。
- 不修改商店生成概率、`ShopBoardPipeline`、`ShopManager.BuyFunc` 的移除顺序 / 下标参数含义、`Reroll` 的扣费与状态机、重复卡共享格规则。
- 所有 `.cs` 改完必须 `refresh_unity(compile: request)`，不能只信 `isCompiling == false`；需核对运行时 DLL 晚于所有改动的生产源码、测试 DLL 晚于测试源码（见 AGENTS 的 Stale-assembly 规则与 `docs/Testing_Realism_Guide.md`）。

## 6. 验证计划

### 6.1 EditMode 自动化（新增 `ShopShelfSlotFramesTests.cs`，模板参考 `UpgradePanelSlotFramesTests.cs`）

1. **卡位生成**：N=4 的货架生成 4 个 `SpawnedShopSlots`；第 i 个在 `GetShopItemSlotPosition(i) + (0,0,emptySlotZOffset)`，缩放 `physCardSize`；z 在卡片与 panel 之间（0 < 0.1 < 0.5 的层级约定）。
2. **买中间 → 原地留空**：4 张生成后模拟移除 index 1：卡位仍 4、剩余卡 `shopSlotIndex` 仍 {0,2,3} 且位置不变、`shopItemIndex` 重编号 {0,1,2} 并与 deck 列表顺序一致；panel 目标集合 / `ComputeContentBounds` 与买前相同。
3. **买最后一张 → 空货架不消失**：0 张卡 + N 个卡位时调用 `ShopSectionPanels` 的取景（或 `ComputeContentBounds` 喂卡位中心）→ 非零 → panel / header / reroll 仍 active。用生产路径的 `RefreshLayout` 验证而非只测纯数学（见 `docs/Testing_Realism_Guide.md`）。
4. **结算门仍生效**：有卡位且 `_shelfVisible = false` → `FitPanel` / 刷新后仍隐藏；恢复 true 后再显示。
5. **重掷换张数**：4 个卡位 → 重建为 3 张 → 3 个卡位（0..2）；`CurrentDeckPos` 从两行变回单行；反向 3→4 恢复两行。
6. **纵带用卡位数**：4 张时买一张剩 3 卡 + 4 卡位 → `CurrentDeckPos` 与买前相同；不能按剩余卡数抬回。
7. **实时调参**：改 `shopItemPos` / `xOffset` / `yOffset` 后 `RelayoutAll()` → 卡（按 `shopSlotIndex`）与卡位同步移动；悬停 / 放大卡收到 `NotifySlotMoved`；panel refit。
8. **回归现有**：`ShopSectionPanelsTests`、`UpgradePanelSlotFramesTests`、`ShopSettleModeTests` 相关用例保持绿；若测试夹具需要给新 getter 提供空 / 默认数据，保持 null 容错。

### 6.2 用户 Play 验收（实施后供用户跑；本计划不主动跑 Play Mode）

- 进店有 4+ 张（如持有初魇的 3+1 保底）：先买第一行中间一张 → 该格原地变空卡位，其它卡一动不动，panel / 标题 / 重掷按钮尺寸位置不变；再买第二行一张 → 同理。
- 把货架逐张买空 → 空货架显示 N 个空卡位，商店 panel / 标题 / 重掷按钮仍在；按钮按价格正常可用 / 置灰；点重掷（付得起时）→ 新货架出现，张数变化时 panel 与卡组纵带按新张数适配。
- 连续购买被隔开的格位（如格 0、2、1…）时每次买到的都是所点的那张卡、价格正确；重复卡共享卡位、utility 被动卡购买 / 出售正常。
- 放大 / 悬停某张卡再买别的卡 → 原卡仍在自己的格位，放下后回原位；Inspector 实时调 panel / 货架参数时空卡位与卡片一起动。
- 结算模式翻开 / 离开商店 → 商店 panel 仍按现有流程隐藏，不出现空卡位残留；进入战斗 / 再进商店干净重建。

### 6.3 编译 / 测试新鲜度

- `.cs` 改动后 `refresh_unity(compile: request)`；读取 Console 0 error / 0 新 warning；比较 Assembly-CSharp.dll 与所有改动生产源码、测试 DLL 与测试源码的 mtime；运行定向 EditMode（`ShopShelfSlotFramesTests` + `ShopSectionPanelsTests` + `UpgradePanelSlotFramesTests` + `ShopSettleModeTests`），必要时全量（`init_timeout: 180000`）。

## 7. 验收标准（DoD）

- [ ] 本轮购买任意一张 / 多张 / 全部卡：商店 panel 的尺寸与位置不变，标题与重掷按钮不消失，货架不会因买卡而缩小。
- [ ] 空货架显示 N 个空卡位（与卡组 / 升级面板同预制体、同卡面尺寸、在卡后），panel / 标题 / 重掷按钮仍激活；重掷可用性只由现有价格逻辑决定。
- [ ] 买卡后其它卡片零位移（无补位 / 换行 / 重排 tween）；被买格直接成为空卡位。
- [ ] 重掷后卡位数 = 新货架张数；panel 与新卡位边界一致；卡组纵带行数跟新卡位数走；重掷回 3 张时回到单行。
- [ ] 空货架下连续点购不会错买（`shopItemIndex` 仍是连续列表下标；点到的格位与 `BuyFunc` 买到的卡一致）。
- [ ] 结算模式的整架隐藏仍优先；离开 / 进入商店、转场后没有卡位残留或丢失。
- [ ] 实时调参（`RelayoutAll`）时卡片与卡位同步移动；放大 / 悬停恢复原位；重复卡、出售、升级 / 卡组面板无回归。
- [ ] 新增 EditMode 测试与相关旧测试全绿（经强制刷新编译、DLL 新鲜度核实）；`docs/ShopSystems.md`、`docs/RegressionChecklist.md` 已更新（旧 91/92 的补位断言标 Obsolete，不删行）。
- [ ] 未改商店生成 / 扣费 / 阶段转换逻辑；未新增美术资源。

## 8. 待确认 / 明确不做

- 无待确认项：空卡位数量（按本轮张数）与购买后布局（原地留空）已由用户确认。
- 明确不做：把卡位改成固定上限铺满、把卡位扩成整行、给空卡位加文字 / 新贴图、改变重掷价格或商店概率、改升级 / 卡组空位实现、改结算模式。
- 本文件落成后**尚未改任何运行时代码**；用户说「修改代码」后按 §4 → §6.3 → §7 顺序实施与验证。

## 9. 执行记录（2026-12-21 已实施）

- 状态：**已实施，EditMode 全绿；Play 验收待用户**。实施前按 §8 评审结论补了 6 处勘误（RelayoutAll 守卫定线、VISUAL-FIX 落点定线、重掷重建接线定线、deck 空项前提声明、RebuildShelfSlots null 守卫、:9→:10 引用修正；拍板项「重掷 panel 边界随新张数收放」用户 2026-12-21 无异议确认）。
- 改动文件：
	- `Assets/Scripts/UXPrototype/CardPhysObjScript.cs`：新增 `shopSlotIndex` 字段（§4.1）。
	- `Assets/Scripts/UXPrototype/ShopUXManager.ShelfSlots.cs`：新建 partial（`_spawnedShopSlots` / `SpawnedShopSlots` / `SpawnedShopSlotCount` / `RebuildShelfSlots` / `ClearSpawnedShopSlots`，含本功能 VISUAL-FIX 块；CRLF + Tab 已核）。
	- `Assets/Scripts/UXPrototype/ShopUXManager.cs`：类声明改 partial；`InstantiateShopPhysCards` / `SpawnShopCardsInternal` 写 `shopSlotIndex = i` 并在末尾 `RelayoutDeckBand` 前重建卡位；`SpawnNewShopCardsAfterDelay` 清卡后清卡位；`ClearSpawnedShopCards` 同步清卡位（`OwnsDeckCards` 早退之后）；`RemoveFromShopCards` 删补位循环（主 VISUAL-FIX(2026-12-21) 块落于此，旧 09-11 块尾加 superseded 指针）；`RelayoutAll` 摆卡改读 `shopSlotIndex`（守卫保持 `shopItemIndex < 0`）；`RelayoutDeckBand` 新增卡位 `SetPositionImmediate` 同步（唯一同步点）；`CurrentDeckPos` 行数改 `max(卡位数, 剩余卡数)`；`OnCardPurchased` 两个 `-1` 分支同清 `shopSlotIndex`。
	- `Assets/Scripts/UXPrototype/ShopSectionPanels.cs`：`RefreshLayout` Shop 目标追加 `TargetsOf(SpawnedShopSlots)`（§3.4，不动可见性表达式与几何）。
	- 测试：新建 `Assets/Scripts/Editor/Tests/ShopShelfSlotFramesTests.cs`（6 用例，对应 §6.1.1-§6.1.7；hover/放大 `NotifySlotMoved` 子项不在 EditMode 模拟，归 §6.2 Play 验收）。
	- 文档：`docs/ShopSystems.md` 新增「Shelf Persistent Empty Slot Frames (2026-12-21)」节；`docs/RegressionChecklist.md` 新增 row 206，rows 91/92 的补位断言按规则加删除线标 `(Obsolete 2026-12-21)` 未删行。
- 编译与新鲜度：两轮 `refresh_unity(compile: request)`（实现后 + 测试断言修正后），Console 0 error（唯一 warning = TutorialManager 旧项）；两轮均核验 `Assembly-CSharp.dll` / `Assembly-CSharp-Editor.dll` mtime 晚于全部改动源码。
- 测试结果：
	- 定向四套件（存场景后跑）：首跑 50/51 —— 唯一失败为**测试自身**的下标映射写错（`beforeCardPositions[i+1]`，应为 `i<1?i:i+1`），生产行为正确；修正后 `ShopShelfSlotFramesTests` 6/6，四套件合计 51/51 绿。
	- 全量 EditMode：**1340 = 1339 / 0 / 1**（唯一 skip = 既有 `RecorderAnimationPlayerTests` Ignore 项），零漂移，新增 6 用例全绿。
- 未验证（待用户 Play，§6.2 全部）：原地留空观感、空货架 panel/header/reroll 存活、重掷张数收放与纵带适配、连续隔格点购正确性、放大/悬停回原格位、Inspector 实时调参卡位随动、结算隐藏无残留、转场进出干净重建。
- 未提交（等用户指示）；legacy claim `.agent_registry/*shelf-empty-slot-frames-impl.md` 已随完成释放。
