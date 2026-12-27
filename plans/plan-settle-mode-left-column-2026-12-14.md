# Settle Mode — Left-Column Layout + Top-Button Forward Control (Implementation Plan)

> Status: implemented
> Evidence: 1cb062b7 (settle mode left column Stages 1-2 landed 2026-12-15)
> Note: Layout later adjusted by plan-settle-centered-reveal-dim.
> Regression: 0/3 closed; editmode-pending: RC-20261215-row183, RC-20261215-row184, RC-20261215-row185

> **For agentic workers:** implement stage by stage; steps use checkbox (`- [ ]`) syntax for tracking. One step-gate report after each STAGE — stop and wait for the user's Play confirmation before the next stage. Code changes wait for the user's explicit 「修改代码」.

**Goal:** make the outer-loop pack claim (`ShopSettleMode`) read as part of the shop page instead of a modal on top of it. The LV chip + XP bar and the `卡包` panel live in the page's LEFT column above the `卡组` panel, the right column (`商店升级`) does not move, there is no page dim, and the page's only forward control is the top-left button (`离开商店` → `下一卡包` / `开始新局`). The [确认] button is removed.

**Spec:** the user's two mocks (2026-12-14) and the rulings below. The numbers in §Geometry are the mock measured in world units — every one of them is a Play-tunable code default, not a contract.

**原状态:** Stages 1-3 implemented and EditMode-verified; committed 2026-12-15 as `1cb062b7` (settle UI), `914cf766` (settle exit) and `f685f373` (slot rule + panel capacity). The Play check of the whole plan is pending (the user sent the work on to Stage 2 and to Stage 3 without reporting a Play result). The 2026-12-15 Play feedback is implemented too: the section-panel refit, the settle exit as a new-run first shop (R17), the starting-card offer (R18) and the slot-growth rule (R19). Supersedes the PRESENTATION half of `plans/plan-outer-loop-uiux-2026-12-04.md` §S1; its seams, predicates and exit sequence are unchanged.

> **2026-12-16 supersession — reveal window only:** `plans/plan-settle-centered-reveal-dim-2026-12-16.md` rewords **R1** for the reveal: the page itself has no dim, but from a pick until the spread's fade-out a momentary full-viewport world-layer Navy-alpha dim sits behind the centered spread, and the chrome stays bright (an explicitly enlarged preview also draws above it). **R9** is superseded inside that window — claimed cards land in a screen-centered row, not on the pack row's slots; the flip flow is unchanged. **R15** stays in force: card enlarge is still available, because the dim has no collider and adds no input gate. The wheel is locked only while this dim is visible or fading out.

## Rulings (user, 2026-12-14)

Marked **(default)** = proposed by the agent and not struck by the user; strike to change.

- **R1** No page dim. The settle UI is page content in the shop page's left column and shares the left/right edges of the Shop/Deck panels. The right column (`商店升级` panel) does not move.
- **R2** Left column, top to bottom: LV chip + XP bar row (top edge level with the `商店升级` panel's top) → `卡包` panel → `卡组` panel. The Shop shelf panel and the reroll button are hidden.
- **R3** The `卡组` panel moves down to clear the `卡包` panel. Its header row stays on screen; the cards need a wheel scroll (the same mechanism as a wrapped shelf pushing the band down).
- **R4** With nothing to pick (0-pack run-end) the `卡包` panel is not drawn, and the `卡组` panel sits directly under the XP bar (Q2 = option C: no blank area).
- **R5** [确认] is removed. The top-left button is the only forward control (Q1 = option A): disabled while a pick is unclaimed or a card is unflipped; once every card of a reveal is flipped it lights up — `下一卡包` when another pick is queued, `开始新局` on the last pick.
- **R6** While disabled the button keeps reading `离开商店`. The authored label and the LeaveShop action return when the mode exits.
- **R7** `开始新局` IS the mode's exit (ResetRun → new-run shelf in the SAME shop visit → normal shop). There is no second start-next-run control.
- **R8** A pack is a card-back stack that does not take clicks, plus ONE light world button under it carrying the kind name. Hover swaps the label to `选择` (12-13 ruling kept).
- **R9** After a pick the stack's cards fly out INTO the pack panel, onto the pack row's slots, face-down; the player clicks each one to flip it. Panel frame and header stay.
- **R10** Header reads `卡包 n/m` inline (title, then a smaller counter): n = current pick (1-based), m = picks granted by this run-end.
- **R11** Styling per the mock: LV chip = dark translucent chip with a large bold white `LVnn`; XP bar = chip height, dark translucent track, white full-height fill with a FLAT leading edge; header, LV text and pack labels use the shop's bold SDF (the `卡组` / `商店升级` header font).
- **R12 (default)** A 4-slot row (G8+) and the 5-slot run-10 first row (K=4 + the fixed XP offer) keep the column width: pack pitch and size shrink to fit. The panel never reaches the `商店升级` panel.
- **R13 — STRUCK (user)** The 0-pack state shows no hint line: LV row, then the `卡组` panel directly under it.
- **R14 — STRUCK, then resolved (user)** The graduation memorial screen (`毕业 · 全收集纪念`) is removed altogether. After the last pick the mode exits like any other; nothing replaces it for now — the intended follow-up is a ranked mode that opens after graduation, to be designed later.
- **R15 (user)** During the mode the sell (price) buttons on the player's cards are not clickable — the standard disabled refusal (dim, deny wiggle, no action). The `商店升级` panel's passive cards carry the same button class and are locked with it. Card enlarge stays available (user-confirmed).
- **R16 (user)** After graduation the pack panel is never shown: a run-end whose pool has nothing left to unlock lands directly in the no-pack layout with `开始新局` lit — no empty packs to click through. (default) The LV number counts that run-end's granted picks, so LV keeps step with the XP bar exactly as the bypass path's auto-claim would.
- **R17 (user, 2026-12-15)** During the mode both columns keep the CONCLUDED run's slot state (deck `03/07`, upgrade frames at the concluded run's cap) - nothing is re-counted for the next run. `开始新局` must land the whole page where a NORMAL new-run first shop lands: shelf, deck band, slot caps, max HP and the first shop's payday. The payday is paid: before this ruling the landing's payday was wiped by the purse reset and the new run's first shop had none.
- **R18 (user, 2026-12-15)** `开始新局` also makes the new run's starting-card offer (`StartingCardManager.TryGiveStartingCard`), as a normal entry does, and the new run's deck starts from the cards `PlayerDefaultDeckRef` holds.
- **R19 (user, 2026-12-15)** Slot growth is the COMBINED rule, for deck slots and upgrade slots alike: `min( base 2 + milestone grants + per-battle growth + meter purchases , ceiling(G) )`. Milestone grants: +1 at each reached value of `runTierStartGames` (G4, G8). Per-battle growth stays (1 per session). Ceiling: 10, then 11 / 12 / 13 / 14 at G4 / G6 / G10 / G20. During the settle visit the concluded run is graded; the settle exit grades the new run.
- **R20 (user, 2026-12-15)** Meter cards stay purchasable in-run ("计量卡可局内购买"); the design of record now says so.
- **R21 (user, 2026-12-15)** The Upgrades panel must be able to draw every granted slot: `ShopUXManager.utilityPanelMaxSlots` 9 -> 14 (code default + the GameScene value). The deck band has no such cap - it wraps 3 per row and the scroll range follows the content - so 13-14 deck slots are a fifth row and nothing is raised there.

Note on R4: with R13 struck and R14 resolved, the hidden-panel layout exists in exactly two states — the 0-pack run-end and a graduated run-end (R16) — both decided at entry, so the `卡组` panel never moves mid-visit. The Deck pin is set once, when the mode activates.

## Why it looks wrong today

`ShopSettleMode.BuildStage` builds a centered modal: stage root at x = 0, panel width `max(9.4, pack row)`. It ignores the page's two columns, so the panel lands across the column seam and over the `商店升级` panel's empty-slot frames, on top of a full-page dim. The 0-pack branch reuses the same stage — an empty panel with a `卡包` header and a split `0/ 0` counter.

Everything is runtime-built from code defaults (`ShopSettleMode` is created by `Ensure()`; nothing is serialized in the scene or a prefab), so this plan touches no asset.

## Geometry

Anchor: stage root at (`ShopUXManager.playerDeckPos.x`, `ContentTopY`, 0). Stage-local Y is measured DOWN from `ContentTopY`.

- `ContentTopY = shopItemPos.y + FaceAboveHalfHeightFactor × physCardSize.x + panels.topPadding + panels.headerHeight` (today 2.94): the top edge of the hidden Shop panel, level with the `商店升级` panel's top because both rows are authored at y = -0.2. NOT `ShopChrome.BandBottomWorldY()` — that is the clearance limit (3.46), half a unit above the panels.
- Column half-width = `xOffset + FaceHalfWidthFactor × physCardSize.x + panels.sidePadding` (2.9 + 1.32 + 0.45 = 4.67 → 9.34 wide). That is exactly the overhang `ShopSectionPanels.FitPanel` gives a 3-column Shop/Deck panel, so the three left-column panels share both edges for any deck size. With today's scene values the column spans x ∈ [-9.27, 0.07] and stops 0.16 short of the `商店升级` panel (0.23).

| Element | Local top | Height | Notes |
|---|---|---|---|
| LV chip + XP track | 0 | 0.98 | LV chip 2.1 wide at the left edge, 0.17 gap, track runs to the right edge |
| `卡包` panel | -1.09 | 5.42 today | bottom = label bottom − `panels.bottomPadding` (scene: −5.71 − 0.8 = −6.51; fallback 0.5 → 5.12 tall); header centre -0.64 (mirrors `topPadding + headerHeight / 2`); pack row centre -3.2; label buttons centre -5.4 |
| `卡组` panel top — pack panel shown | -6.88 | — | pack panel bottom (-6.51) minus 0.37 |
| `卡组` panel top — pack panel hidden | -1.35 | — | LV row bottom (-0.98) minus 0.37 |

Deck band centre = panel top − (`FaceAboveHalfHeightFactor × physCardSize.x + panels.topPadding + panels.headerHeight`) = top − 3.14. World Y: shown = -7.08 (normal shop: -6.30); hidden = -1.55 (4.75 up). The view spans y ∈ [-6.06, +6.06] at rest: shown, the `卡组` header row is on screen; hidden, the whole first deck row is on screen with its price row.

XP fill = a rounded cap (sliced chrome sprite, width `min(fill, 2r)`) at the track's left + a square body (simple-mode unit sprite) from `r` to the fill's end, `r = sprite.border.x / sprite.pixelsPerUnit`. Two sprites because a sliced fill rounds BOTH ends; the body gives the flat leading edge. Fill width ∈ [`2r`, `trackW − r`].

Pack row: 3 packs at pitch 2.9, size 0.9 × physCardSize (2.38 × 3.38). `RowFit` shrinks wider rows: `fitted = (inner − (n − 1) × gap) / n`, pitch = `fitted + gap` (4 slots → scale 0.79, pitch 2.19; the 5-slot run-10 first row shrinks further).

Spread slots = the pack row's slots at the shop-card scale (`physCardSize`), so the cards land where the packs stood.

## Flow

| State | Left column | Top-left button |
|---|---|---|
| Pick — a row is shown | LV row, pack panel (stacks + label buttons), Deck panel | `离开商店`, disabled |
| Reveal — cards landing or unflipped | LV row, pack panel (face-down spread, then flipped cards), Deck panel | `离开商店`, disabled |
| Ready — picks remain, something left to unlock | as Reveal, all flipped | `下一卡包`, enabled → cards fly to ❚❚, next row |
| Ready — last pick, or nothing left to unlock | as Reveal, all flipped | `开始新局`, enabled → cards fly to ❚❚, then exit |
| No-pack / graduated | LV row, Deck panel moved up | `开始新局`, enabled → exit |

LV = completed picks (unchanged). XP bar = `XpBar01` (unchanged). `MetaSettleService.RollRow` always fills a row, so `Picks.Count > 0` always means there is something to pick.

## Changes by file

### `Assets/Scripts/UXPrototype/ShopSettleMode.cs` — the bulk

- **Layout**: replace the stage-relative fields with the column model (§Tunables). Still `[Serializable]` public fields read on every build.
- **BuildStage**: drop `BuildDim` / `DimZ`. Anchor on the column. Build LV chip, XP track + fill, pack panel, header. Delete the body label and the confirm button (`CreateConfirm`, `ConfirmZ`, `UpdateConfirm`).
- **Header**: one left-pivoted label, `HeaderCounterText(n, m)` → `卡包 <size=72%>n/m</size>`. Replaces `CounterUsed` / `CounterTotal` / `CounterUsedText`.
- **LV chip**: `ShopWorldWidgets.CreateChip(..., darkPanel: true)` + `SetText` only. Never `Setup()` — it repaints the panel light.
- **BuildPacks**: per offer a face stack (new recipe, §ShopWorldWidgets) + the existing `BuildStack` cascade + a label button from `CreateWorldButton` (`hoverText = 选择`). The `Update()` rest-label loop now rewrites the label buttons. The label rect is `min(preferred text width + 0.3, pitch − 0.15)` with TMP auto-size capped at `labelFontSize`, and the face follows the label (never below `labelWidth`): kind names run 2-4 CJK characters (`强化反应`, `多次攻击`) and a fitted 4-pack row has only 2.19 of pitch. Measure with `GetPreferredValues` BEFORE the final `SetText` rewrite (11-25 gotcha: the probe string clobbers TMP's text array).
- **RevealClaimed**: slots = the pack row slots, scale `physCardSize`. `FlySpreadAway` unchanged.
- **Forward control**: `BorrowLeaveButton()` (save the label text, swap the action), `SetForward(ready, text)`, restore in `Exit()`. `OnCardFlipped` lights the button when `_flipped >= _spreadTotal`; the old `OnConfirm` body becomes the borrowed action. After a reveal the button reads `下一卡包` only while picks remain AND something is still left to unlock; otherwise `开始新局`, and that click exits without walking the leftover picks (R16).
- **Activate**: decide ONCE whether the pack panel shows — `Picks.Count > 0 && MetaRollService.HasUnowned(...)` — and pin the Deck panel to match (shown / hidden position) before the first `RenderPick`.
- **RenderPick**: 0 picks, or nothing left to unlock (R16) → `ShowNoPack()`: pack panel off, forward button lit, no text; a graduated session's LV counts its granted picks (`CompletedPicks(session, countAllPicks: true)`). Otherwise the pick row. `ShowGraduation` and `TiersOf` go with the memorial (R14) and `HasUnownedCards` is replaced by the exact pool check — none is referenced by a test.
- **ScheduleExit**: hold `ShopInputGate`, `FlySpreadAway`, `Exit()` after the 0.32 s flight (today `Exit` destroys the cards mid-flight).
- **Exit**: clear the deck pin, restore the button; the rest unchanged.
- **OnDisable**: clear the deck pin — the pin must not outlive the component (a scene change without `Exit` would pin the next shop's deck band).
- `VISUAL-FIX(2026-12-14)` block at `BuildStage` + checklist row (§Stage 3).

### `Assets/Scripts/UXPrototype/ShopUXManager.cs` — small

- `public static float? SettleDeckPanelTopY` — the Deck panel's pinned top edge while the mode runs.
- `CurrentDeckPos()`: when pinned, `y = DeckBandCenterYForPanelTop(...)` instead of the shelf-push formula. Every consumer follows for free: slot math (cards + empty-slot frames), `RelayoutDeckBand`, `ComputeDynamicMinY` — so the wheel bound already covers the moved band and needs no change.
- `public static float DeckBandCenterYForPanelTop(float panelTop, float cardScale, float topPadding, float headerHeight)` — the exact inverse of FitPanel's top edge (`content.max.y + topPadding + headerHeight`).
- No relayout is needed at entry: the scene's `onEnterShopPhase` runs `ShopManager.EnterShop` (which calls `TryActivate`) BEFORE `ShopUXManager.InstantiatePlayerDeckPhysCards`, so the band is born on the pinned position. `Exit` clears the pin before `RebuildShelfAfterSettle` respawns.

### `Assets/Scripts/Managers/MetaRollService.cs` — small (R16)

- `public static bool HasUnowned(MetaProgress progress, List<MetaCardRef> pool)` — any pool card not in `progress.owned`, the SAME filter `Materialize` uses to fill mixed packs. The retired graduation check (`AvailableKinds(...).Count > 0`) only sees the 10 directed kinds, so a card matching no kind is invisible to it.

### `Assets/Scripts/UXPrototype/ShopCardView.cs` — small (R15)

- `public static bool SellButtonDisabled(bool isShopItem, bool affordable, bool settleActive)` → `!affordable || (!isShopItem && settleActive)`.
- `UpdatePriceDisplay()` (polled every frame by `Update()`): `priceButton.SetDisabled(SellButtonDisabled(isShopItem, affordable, ShopSettleMode.Active))`. The card-face dim stays keyed to `!affordable` alone, so deck cards do not dim.
- `TrySell()`: the same predicate as a guard, so the action and the button cannot drift apart.
- No start/stop wiring: the deck band spawns after `TryActivate` (already locked) and is respawned by the exit (already released).

### `Assets/Scripts/UXPrototype/ShopChrome.cs` — small

- `BindDefaultLeaveShopAction()`: re-wires the `HudActionBinding` (key `LeaveShop`) button to `binder.Execute(key)` — the line `Collect()` runs — for a mode that borrowed the button.

### `Assets/Scripts/UXPrototype/ShopWorldWidgets.cs` — small

- `CreateWorldFace(parent, name, sprite, faceColor, localPosition, size, restShadow, out face)`: `Root / Shadow (z +0.04, lower-right by restShadow) / Visual / Face (z +0.02)` — `CreateWorldButton`'s invariant minus collider, PhysButton and label. `CreateWorldButton` itself is untouched.

### `Assets/Scripts/Managers/ShopManager.cs` — settle exit (2026-12-15 Play feedback, R17-R19)

- `RebuildShelfAfterSettle`: `StartingCardManager.Me?.TryGiveStartingCard()` first (R18), seed the per-visit Shop stream, `ApplyBaselineGrowth`, pay the first shop's payday (with `RunRecorder.OnShopEnter` / `OnPayday`), then the board as before.
- `InitShopStreamForThisVisit`: the seeding line `EnterShop` used inline, shared by both paths.
- `phaseManager` field with an `Awake` fallback lookup; `ApplyBaselineGrowth` writes the tiered ceilings on the live `maxDeckSize` / `maxUpgradeSlots` IntSOs and adds the milestone grant to both caps (R19). A null `phaseManager` keeps the legacy formula.

### Slot-growth rule (R19, 2026-12-15)

- `UtilityShopBonus.MilestoneBonus(concludedRuns, ladder)`; `ComputeDeckSize` / `ComputeUpgradeCap` take a trailing `milestoneBonus` (default 0, so the old 6-argument callers are unchanged).
- `PhaseManager`: `slotCeilingGames = {4, 6, 10, 20}`, `GamesForCurrentRun()` (steps back one run while `_isRunEnded`), `SlotGrantBonus()`, `SlotCeilingBonus()`.
- Assets: `PlayerDeckSizeRef` / `PlayerUpgradeCapRef` 3 -> 2; `MaxDeckSizeRef` / `MaxUpgradeSlotsRef` 12 -> 10 (the tiered ceilings are written on top at every shop entry).
- `StartingCardManager.Me`: scene-instance pointer for the settle exit (R18).
- `docs/OuterLoop_Design_Of_Record.md` §7 + decision log; `AGENTS.md` ceiling phrase.
- No scene or prefab edit by hand. The first scene save after the new fields landed wrote two default lines into `GameScene.unity` (`phaseManager: {fileID: 0}`, `slotCeilingGames: {4, 6, 10, 20}`); they equal the code defaults, and any later save would write them again.
- `PlayerDefaultDeckRef` is at 2 cards through the user's own uncommitted edit (09:46). It has to land in the same commit as the slot assets: a 3-card default deck on a base of 2 opens the first shop over capacity.

## Tunables (`ShopSettleMode.Layout`, code defaults)

| Field | Default | Meaning |
|---|---|---|
| `topInset` | 0 | extra drop below the content top |
| `lvRowHeight` | 0.98 | LV chip + XP track height |
| `lvChipWidth` | 2.1 | |
| `lvChipGap` | 0.17 | chip → track |
| `lvFontSize` | 5.0 | |
| `panelTopGap` | 0.11 | LV row bottom → pack panel top |
| shared `panels.bottomPadding` | 0.8 scene / 0.5 fallback | no duplicated `panelHeight`: pack panel bottom = label bottom − this padding |
| `panelSidePad` | 0.45 | |
| `headerCounterScale` | 0.72 | `n/m` as a fraction of the header size |
| `packRel` | -3.2 | pack row centre below the panel top |
| `packScaleFactor` | 0.9 | × `physCardSize` |
| `packPitch` | 2.9 | base pitch; `RowFit` may shrink it |
| `packGap` | 0.3 | min gap in a fitted row |
| `packRestShadow` | 0.1 | |
| `labelRel` | -5.4 | label button centre below the panel top |
| `labelWidth` / `labelHeight` | 1.25 / 0.62 | |
| `labelFontSize` | 4.0 | |
| `spreadScaleFactor` | 1.0 | × `physCardSize` |
| `deckGap` | 0.37 | pack panel bottom → Deck panel top |
| `hiddenDeckGap` | 0.37 | LV row bottom → Deck panel top (pack panel hidden) |
| `exitFlight` | 0.32 | fly-away time before `Exit` |

Header font size, top padding, header height and bottom padding are READ from `ShopUXManager.panels`, not duplicated, so the `卡包` panel cannot drift from `卡组` / `商店升级`.

## Tests (EditMode)

`ShopSettleModeTests` — replace the two that encode the old model, add the new pure helpers:

- [x] `CounterAndLv_…`: counter assert → `HeaderCounterText(3, 4)`.
- [x] Replace `PanelWidth_GrowsWithTheWideRow`: `ColumnHalfWidth(2.9, 0.8, 0.45) == 4.67`; `RowFit` — 3 packs keep pitch 2.9 / scale 1; 4 packs shrink and the span equals the inner width.
- [x] `ContentTopY` equals the Upgrades panel's top for today's values (-0.2, 0.8, 0.02, 1.24 → 2.94).
- [x] `DeckPanelTop_BelowThePackPanel_OrUnderTheBarWhenHidden`.
- [x] `ForwardLabel_LastPickOrExhaustedPoolReadsStartNewRun_OtherwiseNextPack`.
- [x] `CompletedPicks` with `countAllPicks` — a graduated session's LV includes its granted picks.
- [x] `PackPanelShown_NeedsPicksAndSomethingToUnlock` — false for zero picks, false for an exhausted pool, true otherwise.
- [x] `MetaRollService.HasUnowned` — false once every pool card is owned; true with an unowned card that matches no directed kind (the case `AvailableKinds` misses).
- [x] `SellLock_FollowsTheMode_AndNeverTouchesShelfCards` — the `ShopCardView.SellButtonDisabled` truth table.
- [x] `ShopUXManager.DeckBandCenterYForPanelTop` is FitPanel's inverse — round-trips several band Ys.
- [x] `SettleExitShopRefreshTests` (2026-12-15): the settle exit pays the first-shop payday, recomputes max HP from the new deck, and lands the same purse / slots / HP / board / Shop stream as a normal new-run entry; it also starts the new run on `PlayerDefaultDeckRef`'s cards, offers the starting card, and pins the scene's listener order (6 tests).
- [x] `SlotGrowthRuleTests` (2026-12-15, R19): the milestone helper, the grant inside the capped formula, shop-entry grants + tiered ceilings per G, the settle visit grading the concluded run while the exit grades the new run, the no-`phaseManager` legacy path, the production asset bases, the default deck fitting the granted slots, and the scene wiring (8 tests).

Unchanged: both predicates, `OfferLabel`, `PackDepth`, `XpBar01`, `CompletedPicks`.

Evidence rule: targeted runs filter by `group_names` (a `test_names` filter that matches 0 tests is a false green), then the full suite with `init_timeout` raised — zero drift against the pre-change count. `refresh_unity (compile: request)` after every `.cs` edit and the assembly-mtime check before believing a run; `EditorSceneManager.SaveOpenScenes()` immediately before every `run_tests`.

## Stages

### Stage 1 — Geometry, visuals, sell lock, end-state exit

- [x] `ShopUXManager`: pin + `DeckBandCenterYForPanelTop`, read in `CurrentDeckPos`.
- [x] `MetaRollService.HasUnowned` + the entry rule: panel iff picks AND something to unlock (R16), otherwise the no-pack layout (panel off, Deck panel up, LV counting the grants).
- [x] `ShopWorldWidgets.CreateWorldFace`.
- [x] `BuildStage` rewrite: no dim, column anchor, LV row, panel, header; no body label.
- [x] `BuildPacks`: stacks + label buttons + `RowFit`; in-place spread slots.
- [x] `ShopCardView` sell lock (R15).
- [x] Top-left button borrowed for the END state only: 0-pack / graduated lands with `开始新局` lit → exit (`BorrowLeaveButton` / `SetForward` / restore, `ShopChrome.BindDefaultLeaveShopAction`). The pick and reveal states keep it disabled as `离开商店`.
- [x] The memorial path is removed here (R14): after the last pick's [确认] the mode exits.
- [x] [确认] stays for the pick / reveal states only, re-homed to the label row inside the panel.
- [x] Tests: everything in §Tests except `ForwardLabel_…`.

Step-gate report, then the user's Play check (matrix rows 1, 5, 6, 7, 9; row 10 only with a seeded progress).

### Stage 2 — Forward control for the reveal

- [x] Light the button when a reveal completes: `下一卡包` while picks remain AND something is left to unlock, else `开始新局`; forward rule + direct exit on an exhausted pool (R16).
- [x] Delete [确认]; `ScheduleExit`.
- [x] `ForwardLabel_…` test.

Step-gate report, then the user's Play check (matrix rows 2, 3, 4, 8).

### Stage 3 — Docs and cleanup

- [x] `docs/RegressionChecklist.md`: re-word rows 180 / 181 where the check says [确认] (the fixes stand; the control is now the top-left button), append one row for the whole settle layout change (183 = the panel refit and 184 = the panel capacity are already in). Done 2026-12-15: rows 180 / 181 re-worded, row 185 appended; the 添龛 typo in row 184 fixed.
- [x] One pointer line in `plans/plan-outer-loop-uiux-2026-12-04.md` §S1, noting that the graduation memorial is retired and that the post-graduation step is a later ranked-mode plan. Done 2026-12-15 as a "superseded in part" note under the S1 heading; it also lists the settle-exit additions.
- [x] Remove dead fields / constants (`stageY`, `panelTopRel`, `panelBottomRel`, `barRel`, `confirm*`, `dimAlpha`, `PanelWidthFor`, `XpToNext`, `_body`). Done 2026-12-15: every listed name was already gone with the Stage 2 [确认] removal (0 references repo-wide); a whole-file scan found one dead member left, the duplicate predicate `ShopSettleMode.ShouldDeferReset`, which is removed too (the live one is `PhaseManager.ShouldDeferResetToSettleMode`; the class header now points there).
- [x] `ShopSettleFlipCard.cs` header comment still says "left the confirm dark": re-word it to the borrowed top-left button (comment only).
- [x] Full EditMode suite. 2026-12-15: 1138 = 1137 passed / 0 failed / 1 skipped (see Stage 3 status).

`AGENTS.md` was edited on 2026-12-15 for the ceiling phrase (29,907 bytes, 2.8 KB under the hard limit); Stage 3 adds nothing to it.

Commit on the user's word, straight to `main`, path-scoped to the files above — the tree carries unrelated uncommitted work.

## Stage 1 status (2026-12-14)

Implemented (flash-implementer dispatch, then a main-session review). EditMode evidence from the main session's own run after the review: targeted `ShopSettleModeTests` + `MetaRollServiceTests` 28/28; full suite 1112 = 1111 passed / 0 failed / 1 skipped (baseline 1100 = 1099 / 0 / 1, a figure taken by the sub-agent before its edits and not re-run by the main session; net +7 from this stage = `ShopSettleModeTests` 8 -> 14 and `MetaRollServiceTests` 13 -> 14, counted in the files at HEAD vs the working tree; +4 from a concurrent session's `ShopHudChipTests`; the last +1 is not attributed; the skipped set is unchanged). Play check: the user sent the work on to Stage 2 on 2026-12-14 without reporting a Play result.

- Review fixes: the Deck pin now includes `topInset` (it moved the stage but not the pin); the VISUAL-FIX Regress lines name the Play steps instead of matrix rows.
- Accepted deviation: `IsExhausted()` also treats a missing or empty pool as nothing-to-unlock, so the panel stays hidden — with no pool nothing can be presented anyway.
- Known edge: a top-left button that was already disabled before the mode is lit by the end state and left enabled after the exit.

## Stage 2 status (2026-12-14)

Implemented (flash-implementer dispatch, then a main-session review of every changed region — no review fix was needed). EditMode evidence from the main session's own runs after the review: targeted `ShopSettleModeTests` + `MetaRollServiceTests` 29/29; full suite 1113 = 1112 passed / 0 failed / 1 skipped (the Stage 1 run was 1112 = 1111 / 0 / 1; the only delta is this stage's `ForwardLabel_…` test). Assembly freshness checked before the runs: Assembly-CSharp 22:40:13 > `ShopSettleMode.cs` 22:39:56; Assembly-CSharp-Editor 22:58:23 > `ShopSettleModeTests.cs` 22:58:19. The input gate is balanced after the runs (block count 0). Play check pending (matrix rows 2, 3, 4, 8).

- Decisions taken in the dispatch brief (implementation detail under R5 / R6 / R7 / R16): `Exit()` is idempotent (`if (!Active) return;`) so a late or double call never resets the run twice; a scheduled exit is cancelled by `OnDisable`; the borrowed button keeps its label, dimmed, through the exit flight; the empty-reveal guard in `RevealClaimed` stays, because with [确认] gone nothing else ends a pick.
- Sub-agent incidents with no effect on the final content: an MCP bridge outage mid-run (about 22:44-22:57); to force a recompile it appended one trailing blank line to the test file and reverted it (the file ends `}` `}` with CRLF, `w/crlf`); one probe run went out without the immediately preceding scene save (the scene was clean); one `test_names`-only probe matched 0 tests and was discarded.

## Play feedback (2026-12-15)

- **Fixed - the section panels did not follow the pin.** User screenshot: the 卡组 panel stayed where it was and overlapped the 卡包 panel; the 商店升级 panel was not drawn at all. Cause: the only `ShopSectionPanels.RefreshLayout()` after the deck band spawns rides the shelf spawn's trailing `RelayoutDeckBand()` (`InstantiateShopPhysCards` returns on the empty board before reaching it). The Stage 1 claim that every consumer follows the pin for free was wrong for the panels. Fix: `ShopUXManager.InstantiatePlayerDeckPhysCards` ends with `RelayoutDeckBand()` while `SettleDeckPanelTopY` is set (VISUAL-FIX(2026-12-15), checklist row 183). Evidence: compile clean (Assembly-CSharp 09:02:57 > source 09:02:47); targeted `ShopSettleModeTests` + `ShopSectionPanelsTests` + `UpgradePanelSlotFramesTests` + `MetaRollServiceTests` 41/41; full suite 1119 = 1118 passed / 0 failed / 1 skipped (up from 1113 through other sessions' uncommitted tests, not through this fix). No EditMode test for the trigger: its effect is a panel tween. Play check pending.
- **Ruled - the right column shows the concluded run's upgrade slots.** User: "all empty slots, even ones the player has not unlocked". The settle page shows the CONCLUDED run's slot state (the S1 design: `ResetRun` is deferred), and the engine still carries the legacy per-battle growth (`upgradeCapGrowthPerStep` 1 / `sessionsPerUpgradeCapStep` 1, base 3), so the cap after 4 battles reads 6; the deck counter (`03/07`) comes from the same mechanism. The growth itself was re-ruled the same day (R19): the per-battle growth stays, on a base of 2 with grants at G4 / G8. User ruling 2026-12-15: keep it as it is during the mode (R17); the page must become the new run's shop page on `开始新局`.
- **Fixed - the settle exit did not land where a normal new-run entry lands.** `ShopManager.RebuildShelfAfterSettle` now runs the state steps `EnterShop` runs after a reset: the per-visit Shop stream seed (shared `InitShopStreamForThisVisit`), `ApplyBaselineGrowth` (slot caps + the hpMax recompute with the deck's HP passive and the permanent HP bonus) and the first shop's payday with its run-journal snapshots. Before: hpMax stayed at the raw `hpMaxOg` until the next `EnterShop`, so the first combat of every run after a settle visit was fought without the HP bonus; the purse held the start funds only; the Shop stream cold-started from the run seed and ignored the `-odseed` override. Tests `SettleExitShopRefreshTests` (3) were written first and ran red on the old code (purse 14 vs 26; hpMax 100 vs 105; board + Shop stream different from a normal entry), then green. Evidence after: targeted `SettleExitShopRefreshTests` + `PhaseFlowTests` + `ShopRngSeedingTests` + `ShopSettleModeTests` 25/25; full suite 1122 = 1121 passed / 0 failed / 1 skipped.
- **Fixed - the starting card.** User: "起始卡还是要补一下，读PlayerDefaultDeckRef". A normal entry offers the new run's starting card through the scene's shop-enter event (`StartingCardManager.TryGiveStartingCard`); the settle exit bypasses that event, so `RebuildShelfAfterSettle` now makes the offer itself, first. It reaches the scene instance through a new static pointer (`StartingCardManager.Me`), and the new run's deck starts from the cards `PlayerDefaultDeckRef` holds. Tests added to `SettleExitShopRefreshTests` (6 in all; the parity test now reads the production `PlayerDefaultDeckRef`): `Exit_OffersTheNewRunsStartingCard` ran red on the old code ("Missing <FLOW_STARTING_CARD>"), then green; `Scene_RunsTheStartingCardOfferAheadOfEnterShop` pins the scene's listener order. Evidence: targeted `SettleExitShopRefreshTests` + `PhaseFlowTests` 11/11. The full suite runs again together with the slot rule (R19).
- **Implemented - the slot-growth rule (R19).** User: "卡位成长的规则结合一下：按场成长+基础2+G4/G8各+1", then the ruling "两种卡位，上限也分档". Implemented by a flash-implementer dispatch, then a main-session review of every changed region (no review fix was needed). RED is the sub-agent's run on the unwired engine (helpers in, `ApplyBaselineGrowth` not reading them, old assets): `SlotGrowthRuleTests` 7 = 4 passed / 3 failed - `ShopEntry_AppliesGrantsAndTieredCeilings` ("G4: deck slots carry the milestone grant / Expected: 4 / But was: 3"), `SettleVisit_GradesTheConcludedRun_TheExitGradesTheNewRun`, `ProductionAssets_CarryTheRuledBases` ("Expected: 2 / But was: 3"); the main session did not re-run the red. Main-session additions after the review: `Production_DefaultDeckFitsTheSlotsAFreshAccountIsGranted` (the base-2 rule needs the 2-card default deck) and a scene pin of `slotCeilingGames`. That pin first failed on the main session's own full run through a decode bug in the test (Unity writes int arrays as little-endian hex; the test read big-endian and got 67108864 for 4) - fixed, product code untouched. Evidence, main session's own runs after the fix: compile clean (Assembly-CSharp 10:12:54 > `ShopManager.cs` 10:12:12; Assembly-CSharp-Editor 10:23:06.042 > `SlotGrowthRuleTests.cs` 10:23:05.305); targeted 11 groups 82/82; `SlotGrowthRuleTests` 8/8; full suite 1133 = 1132 passed / 0 failed / 1 skipped (1125 before the rule = 1124 / 0 / 1, + 8; the skip is the pre-existing `RecorderAnimationPlayerTests.PlayRecordersCoroutine_…`). Play check pending.
- **Implemented - the Upgrades panel capacity (R21) and the meter-card ruling (R20).** User: "升级面板和卡组面板的空位最大上限我理解都要调大？计量卡可局内购买，更新文档". Facts first: the deck band has no frame cap (cards + empty frames = `deckSize`, 3 per row, the scroll range follows the content), so only the Upgrades panel carries one (`utilityPanelMaxSlots`, 9 in the code default and in the scene). `SlotGrowthRuleTests.UpgradePanel_CanDrawEverySlotTheCeilingAllows` was written first and ran red ("the code default of utilityPanelMaxSlots must cover the highest ceiling / Expected: >= 14 / But was: 9"); then the default and the scene value went 9 -> 14 (VISUAL-FIX(2026-12-15), checklist row 184). The design of record now states that meter cards stay purchasable in-run (§7, the Do-NOT amendment, the decision log). Evidence: compile clean (Assembly-CSharp 18:13:22 > `ShopUXManager.cs` 18:13:20); targeted 4 groups 34/34; full suite 1134 = 1133 passed / 0 failed / 1 skipped. Play check pending. Incident, main session: a script meant to append row 184 opened the checklist with `'wb'` before its content expression failed and truncated the file to 0 bytes. It was rebuilt from HEAD (as CRLF) plus row 183, which matches the pre-truncation size byte for byte (228,393), then row 184 was added; `git diff` shows exactly rows 183 and 184. No effect in production until `StartingDeckTestPoolRef.deck` holds cards.
- **Fixed - the pack panel's empty footer band.** User Play screenshot 2026-12-15: after the planned footer buttons were removed the 卡包 panel still reserved a 6.0-tall body, leaving 1.38 below the label row vs the shared section-panel `bottomPadding` (0.8 in GameScene). `Layout.panelHeight` is gone; `PackPanelBottomFor(layout, panels.bottomPadding)` now derives the panel bottom from the label row and the SAME shared tuning `ShopSectionPanels` reads, `BuildStage` sizes the panel from it, and `DeckPanelTopFor(..., bottomPadding)` moves the pinned 卡组 panel up with it (height 5.42; 卡组 top -6.88 local / band centre Y -7.08, 0.58 up). No-pack branch untouched. Evidence: compile clean (Assembly-CSharp 21:15:46 / Assembly-CSharp-Editor 21:15:47 > both sources 21:14:36); targeted `ShopSettleModeTests` 16/16 including new `PackPanelBottom_LeavesOnlyTheSharedBottomPaddingBelowTheLabelRow`; full EditMode 1139 = 1138 passed / 0 failed / 1 skipped (the pre-existing `RecorderAnimationPlayerTests.PlayRecordersCoroutine_SameSourceMultipleRecorders_PopsUpOnce`). Play check pending.

## Stage 3 status (2026-12-15)

Implemented in the main session (the user sent the work on with "执行第三段", without reporting a Play result). Nothing in this stage changes behaviour: one dead public static (`ShopSettleMode.ShouldDeferReset`, a duplicate of `PhaseManager.ShouldDeferResetToSettleMode` with no caller since E2a), two comments, two documents. Evidence: compile clean (Assembly-CSharp 20:26:46 > `ShopSettleMode.cs` / `ShopSettleFlipCard.cs` 20:25:47); targeted 7 groups 61/61; full suite 1138 = 1137 passed / 0 failed / 1 skipped. The skip is the pre-existing `RecorderAnimationPlayerTests.PlayRecordersCoroutine_…`. The count is +4 against the 18:17 run (1134): this stage adds no test; the other session's commits since then add 6 `[Test]` attributes, and the remaining 2 were not chased (not this plan's files). The scene save before the runs persisted nothing.

- The plan's dead-name list (`stageY`, `panelTopRel`, `panelBottomRel`, `barRel`, `confirm*`, `dimAlpha`, `PanelWidthFor`, `XpToNext`, `_body`) was already empty: all of them went with the Stage 2 [确认] removal.
- Checklist: rows 180 / 181 now describe the top-left forward button; row 185 is the whole-change row and carries the condensed Play matrix; row 184's card name had a wrong character (添龋 -> 添龛).
- `plans/plan-outer-loop-uiux-2026-12-04.md` §S1 opens with a "superseded in part" note pointing here.

## Verification matrix (Play)

Settle sessions come from the E6 probe injection (checklist row 180).

| # | Step | Check |
|---|---|---|
| 1 | Run-end with ≥ 1 pick | Left column stacks LV row / `卡包` panel / `卡组`, the `卡组` header band below the pack panel; `商店升级` on the right with its panel, header and N/M drawn around the frames; no dim; no Shop panel, no reroll; top-left button reads `离开商店`, dimmed |
| 2 | Hover a pack's label, click it | Label reads `选择` on hover; cards land on the pack row face-down; click each to flip; the button lights when the last one is flipped |
| 3 | `下一卡包` | Cards fly to ❚❚; next row; header n/m steps; the button dims back to `离开商店` |
| 4 | `开始新局` | Cards fly, then the new run's shop page: shelf + deck respawn; deck slots and upgrade frames at the new run's start (base 2 + the G grants: 02 / 02 below G4, 03 / 03 at G4-7, 04 / 04 from G8; the Upgrades panel draws one frame per granted slot); HP max as a normal new-run first shop (with the permanent HP bonus); purse = start funds + first-shop payday; panels back on the shelf layout; the button reads `离开商店`, enabled; LV row gone |
| 5 | 0-pack run-end | No `卡包` panel and no text; `卡组` panel directly under the XP bar; `开始新局` lit at once |
| 6 | 4-slot row (G8+) and the 5-slot run-10 first row (K=4 + fixed XP) with long kind names | Fits the column; nothing over `商店升级`; every label sits inside its button |
| 7 | Wheel down / up in the pick state | Deck cards reachable and back |
| 8 | Hover the disabled button | Deny wiggle, no action |
| 9 | Hover / click a Deck card's sell button and an Upgrades passive's sell button during the mode | Both dimmed, deny wiggle, no sale; after `开始新局` the respawned cards' buttons work again |
| 10 | Graduated account (every pool card owned), run-end that grants picks | No `卡包` panel; LV row with the `卡组` panel under the XP bar; `开始新局` lit at once; LV counts this run-end's grants. Needs a seeded progress (probe or debug seed); EditMode-covered otherwise |

## Out of scope (known debts)

- Card enlarge during the mode stays available — only the sell buttons are locked.
- The top-left button is the mode's ONLY forward control (R5). If `ShopChrome.FindLeaveShopButton()` returns null (chrome not bootstrapped, binding missing) the mode has no in-page way forward. Not reachable in production (the chrome bootstraps at scene start); relevant to headless rigs only.
- With R13 struck the 0-pack state shows no XP numbers (`获得 +X XP`, `距下一卡包`) anywhere; there is no XP-bar tooltip.
- What happens after graduation is an open design slot: the user's plan is a ranked mode that opens there, to be designed later. Until then R16 applies — no panel, `开始新局` lit, LV and the XP bar keep moving with the grants.
- `docs/demo/OuterLoopSettleDemo.html` still shows the centred combo and [确认] — stale after this plan.
- `ShopSettleMode.Active` / `Me` are statics cleared only by `Exit`; a scene change mid-mode leaves them set (pre-existing).
- Upgrade frames: resolved by R21 (`utilityPanelMaxSlots` 14); the panel sprite auto-fits around the frames, so 14 frames are 5 rows in the right column.
- A starting card from a non-empty starting pool lands on top of the default deck with no capacity check (`StartingCardManager.TryGiveStartingCard`), which would put a fresh account's first shop over its 2 granted slots. No effect today - the pool is empty.
- The scene's `ShopManager` does not reference its `PhaseManager` (`phaseManager: {fileID: 0}`); the link comes from the `Awake` lookup. Works; an explicit scene reference would be the more usual wiring here.

## Rollback

Revert the commit. There is no asset or scene state to restore: the stage is runtime-built from code defaults.
