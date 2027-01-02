# OneDeck - AI Agent Documentation

Unity roguelike card game. Both decks are merged, shuffled, and cards are revealed one by one to trigger effects.

## Development Standards

| Item | Requirement |
|------|-------------|
| **Line Endings** | `\r\n` (CRLF) |
| **Indentation** | Tab (`\t`), spaces forbidden |
| **Command Separator** | PowerShell uses `;` instead of `&&` |
| **Comments & Docs** | English only; why-only rule: docs/CommentPolicy.md |
| **Encoding** | UTF-8 only |
| **AGENTS.md Size** | Hard 32,768 bytes; check byte length after edits; keep ≥ 4 KB headroom |

## Agent Behavior
- **Code Changes**: Do not execute code modifications except adding logs, unless the user explicitly says "修改代码". Otherwise, provide plans and solutions only.
- **Verify before invoking**: Never pass a path, symbol, Unity API, or tool argument from memory — resolve via `glob`, `grep`, Unity reflection/docs or live tool schema. Two same-kind failures: stop guessing, enumerate or report blocked. Details: `docs/EvidenceFirst.md`.
- **Play Mode Tests**: Do not run Play Mode tests unless the user explicitly requests them (Strategy B / `unity-card-playmode-test`).
- **Test Realism**: read `docs/Testing_Realism_Guide.md` before writing or reviewing tests — production-path prefab tests, wiring assertions, false-green audit checklist.
- **No same-model subagent**: if a subagent type's pinned `model` (`.zcode/agents/*.md`) equals this session's model, work inline instead. Unpinned types (Explore/general-purpose) unaffected.
- **SaveScene is pre-approved** (2026-09-19): `EditorSceneManager.SaveScene`/`SaveOpenScenes` need no asking (other rules apply); call `SaveOpenScenes()` right before `run_tests` to avoid the modal block.
- **Commit straight to `main`**: no feature branches/PRs (user ruling 2026-09-19). Full policy: `docs/CommitPolicy.md` — follow before any `git add`/`commit`/`push`. Workspace cleanup + test/probe-drift baseline: `docs/CommitPolicy.md` §8.
- **Auto-commit + push own changes after verification (default, 2026-12-27)**: once user-authorized changes pass fresh compile + targeted tests, commit/push `main` without re-asking. Stage ONLY this task's files/hunks (never `git add -A`/`-a`, `PlayerDeckRef.asset`, `ServerConfig` `enabled` flips, `GameScene.unity` drift, or others' WIP). Root/lead only runs git mutations (subagents read-only git). Ask first if Play eye-check pending or verification red. Never `stash`/`reset --hard`/`checkout --`/`--autostash`/`--force` on dirty tree. Rules: `docs/CommitPolicy.md`.
- **Document Format (2026-12-28)**: Non-Unity text files use UTF-8 (no BOM), CRLF, Tab leading indent for new code blocks (`.editorconfig`/`.gitattributes` defaults; `.sh` LF). Edit incrementally via `edit`/`apply_patch` — never rewrite whole files via Python/PowerShell EOL/indent conversion (legacy LF normalization only in a dedicated format-only commit).
- **Editing AGENTS.md**: Condense or move detail into `plans/`/`docs/` and reference it. Never finish an edit over the 32 KB limit — size check is part of the edit.
- **Plan vs execution — `start_work_session` (user ruling 2026-12-28)**: Once the user approves a non-trivial plan (multi-file edits, Unity compile/tests), call `start_work_session` with a self-contained brief and reply with a short handoff summary (`session_id` + summary) instead of implementing in the planning chat. Skip for simple Q&A, read-only checks, or one-line edits. **Release all `claim_acquire` file/editor claims before calling `start_work_session`** so the new session never blocks on you (execution sessions claim their own scope).
- **Feedback triage — where to raise problems (ruling 2027-01-01)**: Execution slip within the approved brief's scope → give feedback in the **work session** (keeps loaded context). Design flaw, wrong approach, or new/cross-module scope → return to the **planning session** for a revised brief and fresh `start_work_session`; never pile new feature scope onto an old work session. Details: `docs/TokenEfficiencyOptimization.md`.
- **Parallel handoff dependency**: Never run work sessions in parallel when session B depends on session A's code changes (or shares mutable files/claims); start B only after A commits to `main`. Parallelize only when files and code dependencies are disjoint.
- **Planning session claim/implementation discipline**: A planning chat must not implement multi-file features inline or hold large claims while fixing execution bugs (no entering broker `park` queues for code edits — hand off via `start_work_session` instead). Prefer `claim_acquire` on exact `.cs` files over broad `Managers`/`UXPrototype` directories.
- **Construction brief template (施工卡)** — required structure inside `brief` (≥ 200 chars, self-contained; the new session sees NONE of the planning chat):
	1. **Goal** — concrete outcome and scope boundary (1–3 sentences).
	2. **Scope** — exact files to create/modify (also pass them as `writable_paths` unless cross-cutting) and read-only reference files (`docs/`, `plans/` paths instead of pasting chat history).
	3. **Constraints & Non-goals** — relevant AGENTS.md rules, do-not-touch list, git rules (explicit paths only, never sweep others' WIP).
	4. **Acceptance criteria** — observable pass/fail conditions.
	5. **Verification & handoff** — `refresh_unity` + DLL mtime check, targeted `run_tests` filter (`SaveOpenScenes()` first), Play eye-check items if needed (never auto-commit while eye-check pending; ask in the work session), final report (files + verification + commit hash).
- **Work-session bundle**: `start_work_session` + guards: `tools/dsh-session-handoff` (`writable_paths`: `[]` = read-only, omit = permissive; no delegation; cooperative for pwsh). Per-clone install once: `plugin_manager(action: "install_bundle", target: "link:<repo>/tools/dsh-session-handoff")` (remove legacy `local-dsh-session-handoff` first). Details: `tools/dsh-session-handoff/docs/DETAIL.md`.
- **Status queries are read-only**: For "状态/进度/卡在哪/汇报一下", only read and report; no edits, write claims, or new work unless asked.
- **Token-saving tool habits**:
	- Prefer `edit`/`apply_patch` over Python/PowerShell for file edits (preserves CRLF/Tab, passes the claim guard).
	- Use `grep`/`glob` tools instead of PowerShell `Select-String -Recurse` / `Get-ChildItem -Recurse`; `glob` pattern `Assets/**/FileName.cs` (never bare `**/FileName.cs`).
	- `grep` exit code 1 = "no matches", not an error — do not retry the identical query.
	- `claim_acquire` `task` ≤ 120 chars; `claim_release` promptly when done.
	- Do not switch `model` or `reasoning_effort` mid-session (breaks the prompt cache). Do not dispatch same-model subagents when inline work is equally cheap.

## Parallel Session Coordination (claim broker)
- Before editing files or using Unity Editor tools, `claim_acquire` (`onedeck-dsh-claim-broker`, `tools/dsh-claim-broker/`) for full task scope (`editor` labels claim Unity Editor slot; dir covers subtree). Never hand-write `.agent_registry/*.md`.
- Conflict: `wait: {mode:"block", timeoutSeconds:...}` (max 600) or root-only `park` (end turn; on followup call `claim_accept`). `HOLDING_CLAIM` → `claim_release` then re-acquire combined scope. Never bypass via pwsh/run_code. After `GRANTED` re-read files; `claim_release` on completion/abort.
- Guard covers DSH write/edit/apply_patch + configured Unity MCP tools (cooperative: not pwsh/run_code). Spec: `docs/AgentRegistry.md`, `docs/ClaimBroker.md`.

## Core Loop

`Shop` -> `Combat` -> `Result` -> `Shop`

## Project Structure

```
Assets/
├── Scripts/
│   ├── Managers/       # Combat/Shop/Phase managers, effects chain, recorder/RAP, RNG, write-read stats (see Key Files)
│   ├── Effects/        # EffectScript, HPAlterEffect, ShieldAlterEffect, StageEffect, BuryEffect, ExileEffect, CurseEffect, AddTempCard, CardManipulationEffect, ChangeCardTarget, ChangeHpAlterAmountEffect, PrintEffect, TransferStatusEffectEffect, StartCardShuffleEffect, shop/DeckSizeIncreaseEffect, StatusEffect/
│   ├── Card/           # CardScript, CostNEffectContainer
│   ├── SOScripts/      # GameEvent, PlayerStatusSO, StatusEffectSO, DeckSO, BoolSO, CostCheckResult, GamePhaseSO, IntSO, ShopRarityWeightSO, StringSO
│   └── UXPrototype/    # CombatUXManager, ShopUXManager, CardPhysObjScript, views, HP strip/numeric, result/floater presenters, layout math
├── Prefabs/Cards/      # 3.0 no cost (current), System/, StatusEffectResolvers/
└── docs/
server/onedeck-api/     # Async-PvP backend (Express + better-sqlite3, single file). Runs on ECS, not Unity. See its README.md
```

## Code Placement Guide

Route new work by capability domain; god files (`CombatManager` / `RecorderAnimationPlayer` / `CombatUXManager`) are under managed split (`plans/plan-manager-split-combatmanager-rap-cux-2026-09-16.md`):

| New work | Where it goes |
|---|---|
| Card behavior / new effects | `Effects/` + `GameEventListener` bindings; pure math → static helpers, not managers |
| Combat orchestration (zones / fatigue / throne / input block) | Child component on the CombatManager GameObject behind the `CombatManager.Me` facade — do not grow `CombatManager.cs` |
| Combat presentation / visuals | Own component or `CombatUXManager.<Area>.cs` partial — never the `CombatUXManager.cs` main file |
| Animation playback | `RecorderAnimationPlayer` per-request-type coroutines / partials; pre-play pure computation → static planner class |
| Shop generation | `ShopBoardPipeline` (pure, injected Random); shop state → `ShopManager`; shop interaction/presentation → `ShopUXManager.<Area>.cs` partial or standalone component (e.g. `PhysButton` binding component, `ShopSectionPanels`-style new file) — never the `ShopUXManager.cs` main file |

Clean-as-You-Code rule: edits inside the three god files stay bug-fix sized; feature-sized additions must land in a new/partial file or child component, wiring through the existing facade singletons.

## External References

- **Obsidian Vault**: `C:/Users/damen/Documents/Obsidian Vault/OneDeck`

## Core Architecture

- **Singletons**: `CombatManager.Me`, `ShopManager.me`, `GameEventStorage.me`, `ValueTrackerManager.me`, `EffectChainManager.Me`, `CombatFuncs.me`, `CardFactory.me`, `CardIDRetriever.Me`, `AnimationStateTracker.me`, `CombatInfoDisplayer.me`, `RecorderAnimationPlayer.me`, `CombatPerCardStatsTracker.Me`
- **Event-driven**: `GameEvent` SO + `GameEventListener`
- **Component-based Cards**: `CardScript` + `EffectContainers` + `Effects`
- **Visual Abstraction**: `ICombatVisuals` interface. `CombatManager.visuals` falls back to `CombatUXManager.visuals`, or inject via `visualsOverride` (e.g. `NullCombatVisualsBehaviour` for headless tests).

## Combat System

### Flow
1. **GatherDecks**: Merge both decks, add Start Card to bottom.
2. **Reveal**: Reveal cards one by one.
3. **Start Card**: Triggers shuffle effect → captures `AnimationRequestType.Shuffle`. Skips `onMeRevealed` / `onAnyCardRevealed`.

### Zones
- `combinedDeckZone` - Merged deck (index 0 = bottom, index Count-1 = top)
- `revealZone` - Currently revealed card

### Trigger Order Config
- Global/faction `GameEvent.Raise` fires listeners in **reverse instantiation order** (`GameEventListener` registers in `OnEnable`).
- `CardTriggerOrderConfig` SO (`Assets/SORefs/CardTriggerOrderConfig.asset`, wired on `CombatManager`) + `CardTriggerOrderManager` reorder deck instantiation in `GatherDecks`: smaller `triggerOrder` = earlier trigger, applied per side; configured cards fire before unconfigured ones; mid-combat spawned cards always fire first (not configurable).

### Deck Index & Direction
- `index 0` = bottom = **last revealed** = furthest back in visual stack.
- `index Count-1` = top = **first revealed** = frontmost in visual stack.
- Reveal flow always pops `combinedDeckZone[^1]` (the top card).
- **"Next" / "before this card" in deck order** means lower indices (closer to bottom, revealed later) — not "before" in time/reveal order. This is the direction `BuryNextXCards` travels.
- **Bury** sends cards to `index 0` (bottom, last revealed).
- **Stage** sends cards to `index Count-1` (top, first revealed).
- **Delay** moves a card toward `index 0` by 1 slot (later reveal).

### Physical Deck Layout (Cascade / Arc Loop / Float Stack)
Selector `deckLayoutMode` {Linear, Cascade, ArcLoop, FloatStack}; positions via `DeckPositionCalculator.CalculatePositionAtIndex(...)`, scale via `GetDeckScaleAtIndex`. Goldens: `DeckCascadeLayoutTests` / `DeckArcLoopLayoutTests` / `DeckFloatStackLayoutTests` (EditMode). All mode rules (Cascade curve, peel focus, dynamic arc midpoint, ArcLoop, FloatStack `BigShadowFollower` enable/disable-only, shadow follow, coverage): `docs/DeckLayouts.md`.

### Controls
- First click: Reveal next card.
- Second click: Trigger effect and place card at bottom.

### Auto Reveal
`CombatManager.autoReveal` (bool) skips all combat-phase player confirmations:
- Reveal, trigger effects, continue after combat.
It does **not** affect shop/result phase transitions. `TestManager.autoSpace` → `DeckTester.autoSpace` (global auto-confirm).

### Input Blocking
`CombatManager.IsInputBlocked` uses reference counting via `BlockInput(requester)` / `UnblockInput(requester)`.

### Fatigue / Overtime
- `fatigueRevealThreshold` + `totalCardsRevealed` - Fatigue after N reveals.
- `overtimeRoundThreshold` + `fatigueAmount` - Fatigue after N rounds.

## Infinity Gate (LIVE in production)

An opponent deck that loops forever would hang the victim, so a serving gate withholds such decks; it is live (per-content `decks.flag` + the `combos` library, which blocks any ghost CONTAINING a proven combo). L0 `CombatBudgetGuard` remains the only hard "every combat ends" guarantee; L1 `CombatArrangementCycleDetector` queues evidence, and attribution/minimization run **in the editor only**. Ops manual: `docs/InfinityBatchScan.md`; design: `plans/plan-infinity-detection-2026-09-17.md` §24 (**read §24 first**).

- **Judge a loop WITHOUT the fatigue clock**: `RunBudgetSim.Options.LoopDetection()` (fatigue off). Production parameters mask real loops — fatigue injects cards that break the arrangement, which produced false "single-seed" verdicts (§23.5). `Production()` stays for harm measurement, per §16.3's split.
- **Verdict sources**: editor attribution, and the P5 back-scan (`tools/outputs/dump_decks.py --prod` → menu `Tools/Infinity/Batch Scan` → dry-run, then post with `tools/outputs/post_loop_reports.js`). The poster posts only PROVEN entries and needs `--player-id` from `tools/outputs/_scan_reporter.txt` (gitignored — the operator's own account gets `own_deck`).
- **Cost bounds are load-bearing**: `ScanGuardTotal=400`, `ScanMinimizerMaxRuns=120`, and run scans in slices — an unbounded scan crashed the editor with "System out of memory" (§23.5).

## Card Data Consistency

- `tools/check_consistency.bat` - three-way drift report (prefabs / Notion / server catalog); manual: `docs/ConsistencyTool.md`.

## Effect System

### Trigger Flow
`CostNEffectContainer.InvokeEffectEvent()` returns `CostCheckResult`.
Flow: Check cost -> `preEffectEvent` -> Check effect chain -> Execute effect.

### Effect Chain Manager
- **Chain creation**: Starts when no chains open, or same card triggers a *different* effect object.
- **Loop guard**: Same card instance + same effect component instance cannot be invoked twice within a chain generation (GameObject reference, not effectID string). History persists across mid-cascade closes (2026-09-17, starves the 09-13 bury-recursion); `EndAttackSegmentScope` re-arms per attack segment.
- **Depth limit**: `chainDepth` > 99 blocks effects (per-cascade backstop — limit is 99, never 12).
- **Chain closing**: `CloseOpenedChain()` finalizes recorders only; guard history + `chainDepth` reset via `ResetGenerationGuards()` at CombatManager phase/reveal boundaries.

### Cost Types
Cost checks are `CheckCost_*` methods on `CostNEffectContainer`: `Mana`, `Rested`, `Revive`, `Infected`, `Power`, `Counter`, `InGrave`, `HasEnemyCardInCombinedDeck`, `HasOwnCardOfType`, `IndexBeforeStartCard`, `EnemyCursedCardHasPower`. Failures set `_costNotMetFlag`; there is no failure text or presenter.

### Status Effects
```csharp
enum StatusEffect { None, Infected, Mana, HeartChanged, Power, Rest, Revive, Counter }
```
| Effect | Description |
|--------|-------------|
| `Power` | Damage +1 |
| `HeartChanged` | Ownership change |
| `Rest` | Skip trigger |
| `Counter` | Counter-attack / block |

### Tags
```csharp
enum Tag { None, Linger, ManaX, DeathRattle }
```

#### Tag Display Name & Tooltip
- `TagTooltipDatabaseSO` (`Assets/Resources/TagTooltipDatabase.asset`, `Me`) maps tags to `displayName`/`description` StringSOs (`Assets/SORefs/Strings/TagNames/` & `TagTooltips/`, `reset = false`). Single source: `GetTagDisplayName(tag)` for in-card print, tooltip title, and `<tag:EnumName>` — rename only `TagName_*.asset`.
- **cardDesc tag-ref v2**: `<tag:X>` via `ComputeDynamicCardDesc`; tag refs `tag为[<tag:X>]的…卡`; `[ ]` for tag phrases only, card refs bare; no `【】` (missing glyph). Docs: `docs/CardDesc_TagReference_Convention_v2.md`.
- Hover tooltip (`CardTagTooltip`, `CombatUXManager.hoverPopUpDelay` default 0.1s gates `PopUpCard`): blocks = card type (`CardTypeTooltipDatabaseSO`; Token/Start none) + each tag + bare-named DB card refs (`CardTooltipDatabaseSO`).

## Events

### Card-Specific
`onMeRevealed`, `onMeBought`, `onMeStaged`, `onMeBuried`, `onMeGotPower`, `onMeGotStatusEffect`, `onThisTagResolverAttached`

### Global (use `Raise()`)
`onAnyCardRevealed`, `onHostileCardRevealed`, `afterShuffle`, `beforeRoundStart`, `onAnyCardBuried`, `onAnyCardGotPower`

### Faction-Specific (use `RaiseOwner()` / `RaiseOpponent()`)
`onTheirPlayerTookDmg`, `onMyPlayerTookDmg`, `onTheirPlayerHealed`, `onMyPlayerHealed`, `onMyPlayerShieldUpped`, `onTheirPlayerShieldUpped`, `onFriendlyMinionAdded`, `onFriendlyCardExiled`, `onFriendlyFlyExiled`, `onFriendlyCardBuried`, `onEnemyCurseCardRevealed`, `onEnemyCurseCardGotPower`, `onFriendlyCardGotPower`, `onEnemyCardGotPower`

### Target-Specific (use `RaiseSpecific()`)
`RaiseSpecific(GameObject target)` raises event only on target and its children listeners.

## Key Files

Under `Assets/Scripts/` by role: `Managers/` CombatManager, CombatFuncs, GameEventStorage, ValueTrackerManager, EnumStorage, AnimationStateTracker, RecorderAnimationPlayer, CardFactory, ICombatVisuals, WriteRead/CombatPerCardStatsTracker; `Effects/` HPAlterEffect, StatusEffect/StatusEffectGiverEffect, StartCardShuffleEffect; `Card/` CardScript, CostNEffectContainer; `UXPrototype/` CombatUXManager, HpStripPresenter, DeckCascadeLayout, DeckArcLoopLayout, DeckFloatStackLayout, DeckPositionCalculator, BigShadowFollower, ResultStatsPanel. Rules: `docs/GameRules.md`; UI/UX: `docs/UIUX_Guidelines.md`.

## Result Screen Per-Card Stats

Store `CombatPerCardStatsTracker.Me` (session-scoped, rows keyed `(cardTypeID, creatorSide)` = the card's CREATOR); neutral/start cards and utility passives excluded (`EnsureRecord`). Damage = actual HP lost, creator-relative. Details: `docs/ResultPerCardStats.md`; EditMode tests `CombatPerCardStatsTrackerTests.cs`.

## Shop Systems

Full rules, plan links, and invariants: `docs/ShopSystems.md`. Key facts:
- **Duplicate slot**: `ShopManager.duplicateCopiesShareSlotRef` (default OFF) — same-`cardTypeID` copies share 1 slot/stack; empty slots are persistent background objects, never consumed by buy/sell.
- **Utility passives**: `CardScript.utilityKind` + `IsUtilityPassive`, slot-free (`occupiesDeckSlot` false) but physical (`physicalDeckCard`); bonuses recomputed from deck by `UtilityShopBonus` (no accumulating listeners); board gen `ShopBoardPipeline.GenerateBoard` (pure static). Shop phase always full HP.
- **Slot caps**: deck base 2 (+1/battle), upgrade base 1 (+1/2 battles) + meta grants; meter cards `DeckSizeIncreaseEffect` (`maxDeckSize` = base 10 + `slotCeilingGames` rungs G4/G6/G10/G20) and `IncreaseUpgradeCap` (`upgradeCap` vs `maxUpgradeSlots`, `CountUpgradeCards`).
- **World-only chrome & HUD**: all interactive shop chrome is world-space `PhysButton` gated by `ShopInputGate` (no uGUI input). Top bar = authored `Assets/Prefabs/ShopHud/ShopHudPage.prefab` loaded via `ShopChrome.Bootstrap` (`BandBottomWorldY` captured once). HP mirror `Tpl_HpNamePlate` via `HPNumericDisplayHorizontal` (`CombatIconPresenter` deleted). Reroll button is in `ShopSectionPanels` Shop panel header, NOT chrome. Shelf below chrome (`ShopChrome.CheckShelfClearance`).
- **Phase transition**: `PhaseTransitionDriver` world-camera wrap around `PhaseManager` (combat one screen above shop; avatar+HP visible in Result; bypassed by config off / batch / `overrideCombatSeed` / `NullVisuals`). Docs: `docs/PhaseTransition.md`.

## Animation System

**Two-phase**: logic executes synchronously and captures `AnimationRequest`s into `EffectRecorder`s; after chain close, `CombatManager.PlayRecorderAnimationsAndWait()` plays them via `RecorderAnimationPlayer` (auto-created in `CombatManager.Awake()`).
Invariants: snapshot `targetIndices` before raising reactive events; `ApplyAnimationResult` advances `physicalCardsInDeck` **before** each deck-move; source pop-up/slot-in scoped per card; `isPlayingEffectAnimations` blocks input during playback; `CombatAnimationSpeed.SpeedScale` scales Combat durations only; never-cover rule — a card once shown stays face-up until exiled or shuffled (`isFaceUp`/`everRevealed`/`SetFaceUp`). Full capture table & face-down rules: `docs/AnimationSystem.md`, `docs/FaceDownFlipSystem.md`.

## Critical Rules

- **HPAlterEffect**: Automatically adds `baseDmg.value`; set `baseDmg` to 0 when passing a specific value.
- **CardType**: `CardScript.cardType` (`EnumStorage.CardType` {None, Creature, Token}, append-only; replaced `isCreature`; Token serialized value = 2). Creature = attack-bearing 实体 (ATK non-empty; desc predicate 实体/现象). Token = 衍生物 (信徒 RIFT + 诅咒 JU_ON) — outside all creature predicates and creature-only auras (BATTLE_HORN, RELIC_GRAVE_LORD), no special-cases. "Damaging card" = `IsCreature || HasAttackAttribute` (damage capability, not type); attack face shown if Creature, else `HasAttackAttribute` or `alwaysShowAttack` (JU_ON). Plans: `plans/plan-card-type-status-2026-09-02.md`, `plans/plan-cardtype-shiti-xianxiang-2026-09-14.md`.
- **cardTypeID**: Used for saving / statistics / card-type filtering (not instance ID).
- **Anti-loop**: Do not attach multiple looping effect instances to the same card.
- **GameEvent.Raise**: Use `Raise()` only for non-faction-specific events. For owner/opponent events, use `RaiseOwner()` / `RaiseOpponent()` based on the trigger object's faction. Direct `Raise()` on faction events is prohibited.
- **Neutral Cards**: `isStartCard == true` cards are neutral and skipped by `ShouldSkipEffectProcessing()`.
- **CardScript Cost Fields**: removed in the 3.0 no-cost redesign (no `buryCost`/`delayCost`/`exposeCost`/`minionCost*` fields).
- **CardScript Properties**: `displayName` (falls back to GameObject name via `GetDisplayName()`), `shopRollWeightMultiplier`, `IsNeutralCard`, `CanBeAffectedByEffects`, `takeUpSpace` (`false` cards stay in DeckSO but are not instantiated in shop/combat and cannot be sold).
- **Card Face Template v1.1**: zones = art → rarity `✦` right-aligned under art bottom-right → `> `-prefixed desc (multi-line, never truncated, bottom-anchored above divider) → `cardDivider` line → bottom row (name left, attack right & larger, shared baseline). Tag row & status/life print hidden (tags in desc `<tag:X>` + tooltip). `✦` glyph only from `Assets/Fonts/NotoSansSymbols2 SDF.asset` (static atlas, self-typeface, fallback on both RobotoCondensed SDFs); fullwidth punctuation (`：`、`，`) lacks glyphs — cardDesc uses halfwidth only. Port & TMP pitfalls: `plans/plan-card-template-v1.1-port-2026-09-05.md`.
- **Graveyard Removed**: Graveyard deprecated; legacy `CardManipulationEffect.Revive*` removed. Revive engine = `Effects/ReviveEffect` (plan in `plans/`); `StatusEffect.Revive` enum slot kept deprecated (implicit values, never renumber).
- **Input Block Reference Counting**: `BlockInput`/`UnblockInput` use reference counting; always pair them.
- **Visual Bug Comments**: When fixing a visual/presentation bug in `Effects/`, `UXPrototype/`, or `Managers/Animation*.cs`, use the `VISUAL-FIX(YYYY-MM-DD):` block format defined in `docs/VisualBugPrevention_Guide.md`. Search existing `VISUAL-FIX` comments before editing.
- **Regression Checklist**: Truth = `docs/regression/RC-*.md` (`docs/RegressionChecklist.md` generated). Visual fixes add/edit via `build_regression_index.py --new` + `> Plan:`; retire via `Status: obsolete/superseded`, never delete. Rules: `docs/RegressionTracking.md`.
- **Deterministic RNG**: all logic-path randomness (combat/shop/setup) reads the `Rng` service (`RngChannel.Deck/Target/Shop/Setup`, `Assets/Scripts/Managers/RngService.cs`); never add `UnityEngine.Random` in logic paths (visual jitter/stagger only). Repro: `TestManager.overrideCombatSeed` / cmdline `-odseed N`; per-combat `Seed_*.txt` + `DeterminismDigest_*.txt` land in `CombatLogs/`. Docs: `docs/RngDeterminism.md`.
- **Plan Status**: Truth = top `> Status:` block (proposed/in_progress/implemented/archived + Evidence) in `plans/*.md`. After plan/`> Plan:` edits run `python tools/scripts/build_plan_index.py` (+ `--check`); commit `docs/PlanIndex.md` (`> Regression:` & index never hand-edit); no uncommitted rows for committed plans — in shared worktrees stage only own index hunks (`docs/CommitPolicy.md`).
- **Tool Status**: Source of truth = top `# Status:` (`//`/`rem`) block (`active`/`reference`/`deprecated`/`archived` + `Evidence`/`Superseded-By`/`Note`) per git-tracked script (stage new scripts before rebuilding); `docs/ToolIndex.md` is built by `python tools/scripts/build_tool_index.py` (never hand-edit; `--check` validates). Dated twins (`_YYYYMMDD_HHMMSS`) are abolished: recurring tools overwrite fixed paths only (git history archives); one-off scratch goes in `.agent_workspace/` or `%TEMP%`, not `tools/`.

## Color Tags & Palette

All colors live in `ColorSO` assets (`Assets/SORefs/Colors/`, one RGBA = one colour-word asset) aggregated by `GameColorPalette` (`<Name>Color` fields); never hardcode hex. Rich-text consumers use `GameColorPalette.damage` / `shield` (combat-log color tags removed 2026-12-15). `CardPhysObjScript` and HUD read palette statics (HUD previews live-update). Rules + inventory: `docs/ColorPalette.md`.

---

## Unity MCP `execute_code`

Roslyn installed: `compiler: "auto"` = C# 12+ (`codedom` is C# 6 fallback only — avoid modern syntax if forced). `GameEventListener` is namespaced: use `typeof(DefaultNamespace.GameEventListener)`, not `Type.GetType("GameEventListener, Assembly-CSharp")` (returns null).

---

## Agent Post-Mortem Notes

- Trace full flow independently; PRDs can miss branches. Watch for sentinel conditions (`return`/`else`/`continue`). After moving code, do a reachability check. Read the full method body — earlier branches may be the real path. **Glob**: Use `Assets/**/FileName.cs` instead of `**/FileName.cs`
- Pixelation shaders: toggle `PixelationEffectController.me`; canvases SSC. Plan: `plans/plan-pixelation-shader-2026-08-05.md`.
- **Test Runner & stale assembly traps (user ruling: 改完文件一定要 refresh)**: call `EditorSceneManager.SaveOpenScenes()` (pre-approved) right before every `run_tests` (modal blocks tests; hung job → `clear_stuck: true`, never click modal). After every `.cs` edit run `refresh_unity` (`compile: request`) and verify `isCompiling == false` AND DLL mtime > source mtime before trusting tests (unfocused: `AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)`, never force focus/GUI; reject 0-test fake passes; full suite `init_timeout` ~180000).
- **Play-mode traps**: unfocused editor freezes player loop (`Application.runInBackground` default false) — set `Application.runInBackground = true` per session and assert `Time.frameCount` climbs. Use Unity MCP tools, not hand-rolled HTTP; long scans: `StartInteractiveScan` (`docs/InfinityBatchScan.md`). Details: `docs/Testing_Realism_Guide.md`.
