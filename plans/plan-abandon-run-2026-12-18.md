# Plan: Pause-Menu Abandon Run — 2026-12-18

> Status: implemented
> Evidence: 06466829 (abandon-run flow, PauseMenu wiring, tests)

原状态: implemented 2026-12-18 (rulings: A - soft shop re-entry for all abandon points; run-unique meta seed + salted settlement ids; Play probe in acceptance). `RunAbandonFlow` (availability, salt helpers) + `PhaseManager.AbandonRunEarly`/`SettleOuterLoopEarlyEnd` (dispatch, reward-only settle) + `PhaseTransitionDriver.SnapToShopPage` (hard cut back to the shop page) + `PauseMenu` abandon confirmation sub-layer.

## Rulings (user, 2026-12-17 to 2026-12-18)

- Turn the disabled `放弃本局` placeholder in the pause menu into a working action.
- Abandoning lands on the single-run settlement screen, not on a fresh run's shop.
- Abandoning is allowed in the shop and during a battle. A mid-battle abandon also lands directly on the same settlement screen.
- Only `放弃本局` is in scope. The `退出游戏` flow stays unchanged.
- An early-ended run has no victory/defeat label. XP and card packs settle from the completed battles only, using the normal run formula. Completed battles keep their already-reported results and MMR; the battle in progress is discarded.
- Only a run that plays every scheduled battle is a completed run and advances game-count progression: the G tier, later battle and win-target schedule, game-count-gated pools, and matching maturity. An early end leaves all of that unchanged; the next run starts at the same tier.
- An early end still closes the run journal as `abandoned`. Earned XP and card packs still commit through the normal meta-progression endpoint at settlement exit.
- The post-combat Result statistics page is skipped. Abandon goes straight to the single-run settlement screen.

Earlier assumptions that this replaces: immediate reset to a fresh shop (`plans/plan-outer-loop-uiux-2026-12-04.md:247-250`, `:631`) and "abandoned runs grant no XP" (`docs/OuterLoop_Design_Of_Record.md:33-39`, `:139`). Those documents are not edited by this plan; see Documentation follow-ups.

## Terms and current flow

- **Result screen** = post-combat `ResultStatsPanel` with `继续` or, after the last scheduled battle, `查看结算` (`ResultAdvanceButton.cs:33`). It is not the run settlement.
- **Settlement screen** = the single-run settlement built by `ShopSettleMode` on the shop page: left-column LV chip and XP bar, card-pack rows/picks when there are picks, the pinned deck/upgrades panels, and the top-left forward button `下一卡包` / `开始新局`. There is one settlement, at run end.
- A normal run ends by fixed battle count (`PhaseManager.Update`, `Assets/Scripts/Managers/PhaseManager.cs:331-340`): `battlesThisRun = sessionNum.value + 1`; when `battlesThisRun >= BattlesForRun()`, `_isRunEnded = true`, `ConcludedRuns++`, and the `_endMessage` is set from wins versus the win target. Hearts are parked; reaching the win target grades XP and never ends the run.
- After that final fight, `PhaseManager` runs the normal finish block (`:367-389`): `ReportMatchResult`, `CombatCompletionGate.MarkCompleted()`, `RunRecorder.RecordCombatEnd`, journal close as `victory`/`defeat`, and `SettleOuterLoopRunEnd()` before the Result screen.
- `SettleOuterLoopRunEnd()` (`PhaseManager.cs:607-640`) calls `MetaSettleService.ApplyRunEnd(..., wins, _runLosses, WinTargetForRun(), ConcludedRuns, ..., autoClaim: !deferToUi)`. With the settlement UI enabled, `ApplyRunEnd` stores the returned picks session in `MetaProgressStore.PendingSettlement` (even with zero granted picks). That pending session is what defers `ResetRun()` on the way to the shop.
- The last combat's `查看结算` calls `PhaseTransitionDriver.RequestResultToShop`; `ResultToShopRoutine` calls `PhaseManager.AdvanceFromResultToShop`, which sees a completed run with a deferred reset, skips `ResetRun()`, enters the shop and activates `ShopSettleMode`.
- `ShopSettleMode.Exit()` (`ShopSettleMode.cs:1388-1420`) is the normal finish: save and commit settlement via `MetaStateClient.CommitSettlement`, clear pending state, call `PhaseManager.ResetRunForNewRun()`, and rebuild the shelf for a fresh run.
- The pause latch (`GamePause.GameplayBlocked`) stops new gameplay input but does not stop animation coroutines already in flight. There is no mid-battle abort path today. `CombatManager.ExitCombat` assumes a resolved fight and finished animation.
- `PhaseManager.cs:96-110`: `BattlesForCurrentRun()` and `GamesForCurrentRun()` subtract 1 from `ConcludedRuns` while `_isRunEnded` is true, because a normal completed run has already incremented it. This assumption matters for an early end.

## Functional design

### Entry and confirmation

- `PauseMenu.AbandonButton` is no longer disabled unconditionally. Its interactable state follows the new abandon flow's `CanAbandon` state.
- `CanAbandon` is true only where the pause menu can be opened during an in-progress run and the run can still be ended early: the shop, battle, reveal/effect animations, and a non-terminal Result screen.
- It is disabled when there is no active run, during the tutorial, after the run has naturally ended (final Result screen and terminal transitions), on the settlement screen and during pack picks/claims, or while an abandon is already being processed. It stays disabled after an early end until `开始新局` starts a new run.
- Clicking `放弃本局` opens a confirmation sub-layer in the style of the existing exit confirmation. It does not abandon on the first click.
- Proposed copy (final wording is a UI-tuning detail, not a rule change):
	- Title: `放弃本局？`
	- Body: `将按已完成的战斗结算经验和卡包。未完成的战斗不计成绩；本局不会计入已完成局数，也不推进按局数解锁的分段和卡池。放弃后直接进入本局结算。`
	- Buttons: `取消` / `放弃本局`
- `取消` or Escape closes only the confirmation and returns to pause. Escape semantics for the existing exit confirmation are unchanged. Pause remains latched during confirmation and while the abandon is handled.
- Confirming is one-shot and revalidates state at dispatch. If the final scheduled battle has already resolved through the normal path, that natural run ending wins: the abandon is rejected or the button is already disabled. The two paths are mutually exclusive; only the first committed state is settled.

### What confirm does

1. Latch the run as early-ended so no natural finish can also run. Do not apply the normal completed-run finish block.
2. If a battle is in progress, discard it. Its outcome, hearts won/lost, round stats and animations are not settled: no `ReportMatchResult`, no wins/losses increment, no `sessionNum` increment for it, no `RunRecorder.RecordCombatEnd`, no `CombatCompletionGate.MarkCompleted()`. It produces no Result screen.
3. Keep every battle that already completed. Its per-combat report/MMR is already made at combat settlement and is never rolled back; its run wins/losses and `RunRecorder` combat record stay. Abandoning from a non-terminal Result screen counts that just-resolved battle.
4. Close the run journal as `abandoned` using `RunRecorder.CloseRun(RunRecorder.ResultAbandoned, ...)` with the completed-battle count and current hearts/deck snapshot. Completed combats are already in the journal. A run with zero completed combats is closed locally but is not uploaded (existing `RunRecorder` behavior).
5. Settle rewards from the completed battles only, using the existing run formula:
	- `mult = 1 + WinXpPerTierBonus * MetaTier("xp")`; `raw = wins * WinXp * mult + losses * LossXp`.
	- Grade multiplier: `wins >= target + 2` → `gradeOverflow` (2); `wins >= target` → `gradeOnTarget` (1); otherwise `gradeBelow` (0.5). `target = WinTargetForRun()`.
	- Add `XP * grade` to career XP, count crossed pack thresholds, roll pack offers, and present them on the settlement screen. Current `MetaConfig` values are `winXp = 1`, `lossXp = 0.25`, `gradeBelow = 0.5`, `gradeOnTarget = 1`, `gradeOverflow = 2`. Losses count; draws are completed battles but add neither wins nor losses.
	- Reward rolls use the unchanged completed-game count (`ConcludedRuns` and server `games_played` stay at their pre-run values), so game-count-gated pools do not advance.
	- Do not add `ConcludedRuns`, do not bump `games_played`, and do not change G tier. The next run keeps the same schedule and tier.
6. Go directly to the single-run settlement screen, without the combat Result page. It is the normal settlement UI and data: LV/XP reveal, picks when present, deck/upgrades from the abandoned run, and top-left `开始新局`. There is no special abandoned layout or banner.
7. `开始新局` uses the normal settlement exit: commit meta progress through `MetaStateClient.CommitSettlement`, save, clear pending settlement, reset the run (`PhaseManager.ResetRunForNewRun()`), rebuild the shelf, and start a fresh run at the same G tier. Before this exit the run-scoped state must remain for the settlement display; no reset at confirm.
8. If the XP/pick result is zero, still enter the settlement screen in its existing no-pack layout and require `开始新局`. An early end must not drop through to a fresh shop directly.

### Accounting matrix

| Item | Early end (not all scheduled battles played) | Completed run (all scheduled battles played) |
|---|---|---|
| Run outcome | No victory/defeat label; incomplete | `victory` or `defeat` as today |
| Battles used | Completed battles only; battle in progress discarded | All scheduled battles; draws count as played |
| XP | Normal formula and grade multiplier from completed wins/losses | Same formula from the full run |
| Card packs / picks | Thresholds crossed by that XP; normal claim flow | Normal |
| `ConcludedRuns`, G tier, later battle/win targets | Unchanged | `+1`, advances as today |
| Game-count-gated pools, matching maturity | Unchanged | Uses the incremented count |
| Run journal | `abandoned` at confirm | `victory` / `defeat` |
| Server `games_played` | Not bumped (`abandoned` is already excluded) | `+1` |
| Landing | Single-run settlement directly; no Result page | Result page, then `查看结算` → settlement |
| Reset to a new run | On settlement `开始新局` | Same |

### Edge cases

- **Zero completed battles**: 0 XP, no packs, no completed-run increment, no upload; still enters the zero-pack settlement screen and exits through `开始新局`.
- **Win target reached early**: still no victory label. The grade calculation still uses its normal target tiers on the completed wins.
- **Abandon from a non-terminal Result screen**: the resolved battle counts; the remaining scheduled battles do not.
- **Final battle already resolved/settled normally**: natural completion takes precedence; the abandon guard rejects it, no second settlement.
- **Abandon after early end**: disabled on settlement; after `开始新局`, the new run is in progress and may be abandoned normally.
- **Draws**: count as completed battles toward the scheduled count; contribution to wins/losses (and therefore XP) is zero.
- **Exit game**: untouched by this plan.

## Implementation notes and risks

- **Separate reward settlement from completed-run bookkeeping.** The normal end block increments `ConcludedRuns` before calling `ApplyRunEnd`; early end must award XP/picks without that increment or any of the match-report, gate and journal work for an unfinished fight. Do not call the normal complete-run block as-is or simply set `_isRunEnded = true` with no increment; the tier helpers noted above would misread the tier. Use a distinct early-settled state or an explicit immutable run snapshot, and share the reward-only logic.
- **Unique settlement id.** `MetaSettleService.BeginSession` currently makes `OpenId = "end-" + games + "-" + (firstPickIndex + granted - 1)`. With early ends leaving the game count unchanged, consecutive early settlements can generate the same id; the server dedupes `open_id` and would silently ignore the later XP/picks. Early-end settlement must use an id unique to the run (for example its run id plus a nonce or a separate prefix), while preserving normal-flow ids and refresh suffixes. Normal commit path stays the same.
- **Direct settlement arrival.** Normal settlement entry is coupled to the final combat's Result → `ResultToShopRoutine` path. Early end needs its own entry from the confirmed abandon state into the same `ShopSettleMode` presentation with the same session/exit semantics. `ShopSettleMode.Active` is static and only cleared in `Exit()`, so abort/failure cleanup must also clear flow state; do not reload the scene mid-settlement.
- **Mid-battle teardown is the main new code.** The abandon flow must clear the in-flight fight (pending effects, animations, input blocks, pause latch) and present the shop settlement without letting a normal combat finish callback run later. `ExitCombat` currently expects a resolved fight and finished animations; an explicit abort/cancel path is required. Keep `PauseMenu` presentation-only and put orchestration in a new child component/service on the phase side (for example `RunAbandonFlow`) with narrow hooks into `PhaseManager`; do not add feature-sized code to god files.
- **Settlement UI disabled or transition driver unavailable**: no screen can exist in that configuration. Use the existing non-UI branch (auto-claim/commit with a unique early-end id, then reset to a new run) or otherwise fail safe; do not leave a pending settlement stuck. This is not the production player path.
- **Server**: no schema or endpoint change is required. `/api/runs` already accepts `abandoned`, stores completed combats/visits, and skips `games_played` (`server/onedeck-api/server.js:1305`). `/api/meta/commit` commits the granted XP/picks normally and dedupes by `open_id`.
- **Placeholder tests** in `Assets/Scripts/Editor/Tests/PauseMenuTests.cs` (`:67`, `:70`, `Abandon_IsStillVisualPlaceholder` at `:197-206`) assert the disabled placeholder and must change when this is implemented.

## Verification plan (not run for this document)

- EditMode checks for availability: active run in shop/battle/non-terminal Result is allowed; tutorial, natural ended run, settlement/claim and in-flight abandon are disabled; natural finish winning the confirm race.
- Confirm `取消`/Escape returns to pause; confirm is one-shot; no state is mutated before confirm.
- Completed-only accounting: mid-battle abandon discards the in-progress fight; resolved battles count; draws count as battles but not wins/losses; target reached early is not labelled victory but grades XP normally; reward formula and pack thresholds match the normal formula for the completed stat line.
- Progression stays fixed: `ConcludedRuns`, G tier, battle count/win target, game-gated pools and server `games_played` do not change on early end. Full-run regression still increments and advances.
- Settlement flows: 0 battles / 0 XP enters the no-pack settlement screen and blocks the fresh shop until `开始新局`; XP/picks are claimable; consecutive early ends with the same completed-game count produce distinct settlement ids and both commits are accepted; first commit after `开始新局` resets deck/economy and starts at the same G tier; zero-combat journal is not uploaded and abandoned journal carries completed combats.
- Play Mode/manual checks only if separately requested: abandon from shop and from mid-combat, no Result stats flash, clean shop settlement, no late combat callbacks/animation remnants, pack claiming and `开始新局`.

## Out of scope

- No change to `退出游戏` or its confirmation copy.
- No post-combat Result statistics for the discarded fight.
- No dedicated abandoned-run settlement banner or copy beyond the normal settlement UI.
- No MMR penalty change or new per-combat MMR rules.
- No code or tests in this design-document task.

## Documentation follow-ups when implemented

- `docs/OuterLoop_Design_Of_Record.md:33-39` and `:139`: abandoned runs granting nothing now applies only to quit/disconnect outside the in-game abandon action; a player-triggered early end follows the XP rule in this plan. Update the design-of-record at implementation time.
- `plans/plan-outer-loop-uiux-2026-12-04.md:247-250` and `:631`: old "abandon → fresh shop" assumption is superseded by direct settlement landing.
- `plans/plan-pause-menu-2026-12-17.md`: placeholder scope statement and the corresponding pause-menu tests.
- Archive design docs remain historical and are not edited.
