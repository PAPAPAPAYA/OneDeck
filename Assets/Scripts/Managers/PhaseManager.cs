using System;
using System.Collections.Generic;
using System.Text;
using DefaultNamespace.Managers;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

public class PhaseManager : MonoBehaviour
{
	[Header("Flow Refs")]
	public GamePhaseSO currentGamePhaseRef;
	public IntSO sessionNum;
	public BoolSO combatFinished;
	public IntSO wins; // player needs a certain amount of wins to win the run
	public IntSO winCon;
	public IntSO hearts; // if player has no heart then the player loses the run
	public IntSO heartMax;

	[Header("Run Shape (economy doc 6.3, 2026-12-13)")]
	[Tooltip("Battles per run by run-shape tier: 0 / 1 / 2 obtained run_shape unlocks.")]
	public int[] runBattles = { 4, 7, 10 };
	[Tooltip("Win targets by the same tiers - the graded-XP boundary, never an end condition.")]
	public int[] runWinTargets = { 2, 4, 6 };
	[Tooltip("Reference G rungs paired with run_shape fixed unlocks for the catalog alignment test; runtime tier reads obtained fixedUnlocks.")]
	public int[] runTierStartGames = { 4, 8 };
	[Tooltip("Reference G rungs paired with ceiling fixed unlocks for the catalog alignment test; runtime ceilings read obtained fixedUnlocks.")]
	public int[] slotCeilingGames = { 4, 6, 10, 20 };
	[Tooltip("Concluded runs high-water (G). Gates which fixed-unlock tiles are due for presentation; numeric ladders read obtained fixedUnlocks. resetOnStart must stay OFF.")]
	public IntSO concludedRuns;

	[Tooltip("Outer-loop knobs (docs/OuterLoop_Design_Of_Record.md 4.6/5/6.2/8). Null disables settlement.")]
	public MetaConfigSO metaConfig;

	[Header("Status Refs")]
	public PlayerStatusSO playerStatusRef;
	public PlayerStatusSO enemyStatusRef;

	[Header("Run Reset Refs")]
	public DeckSO playerDeckRef;
	public IntSO purseRef;
	public IntSO playerDeckSizeRef;
	[Tooltip("v2 meter: run-persistent deck-slot purchase counter (slot card escalation + deckSize formula input).")]
	public IntSO deckSlotPurchasesRef;
	public IntSO playerUpgradeCapRef;
	[Tooltip("v2 meter: run-persistent upgrade-slot purchase counter (meter card escalation + upgradeCap formula input).")]
	public IntSO upgradeSlotPurchasesRef;
	[Tooltip("2026-12-05 meter: run-persistent accumulated max-HP bonus from 增强 purchases (hpMax formula input).")]
	public IntSO hpMaxPurchaseBonusRef;

	// Run-ending state
	// Run-scoped loss tally for the outer-loop XP formula (economy doc 6.2). Reset in ResetRun.
	private int _runLosses;
	// Run-scoped draw tally for the outer-loop XP formula (draw plan rev.4 【4】: 0.5 x lossXp per draw).
	private int _runDraws;
	// Funds bonus already added to this run's purse (plan E5): lets a late server merge top it up
	// without double-applying, and ResetRun re-arms it after the purse reset.
	private int _fundsBonusApplied;

	private bool _isRunEnded;
	private int _lastRunBattleCount = -1;
	/// <summary>Pause-menu abandon latched for the current run: rewards settle from completed
	/// battles only, no ConcludedRuns increment, journal closes as abandoned
	/// (plans/plan-abandon-run-2026-12-18.md). Deliberately separate from _isRunEnded - the
	/// tier helpers' -1 compensation assumes a concluded run, which an early end is not.</summary>
	private bool _earlyEnded;
	private string _endMessage = "";

	/// <summary>True while the just-finished combat ended the run (plan S1 reads this).</summary>
	public bool IsRunEnded => _isRunEnded;
	/// <summary>True while the current run was ended early by the confirmed pause-menu abandon
	/// (plan-abandon-run-2026-12-18). Cleared by ResetRun; stays latched through the settlement
	/// visit so the abandon button stays dead until 开始新局 starts the next run.</summary>
	public bool IsEarlyEnded => _earlyEnded;

	public int ConcludedRuns => concludedRuns != null ? concludedRuns.value : 0;

	private int BattlesForTier(int t)
	{
		return runBattles != null && t >= 0 && t < runBattles.Length ? runBattles[t] : 4;
	}
	private int WinTargetForTier(int t)
	{
		return runWinTargets != null && t >= 0 && t < runWinTargets.Length ? runWinTargets[t] : 2;
	}
	/// <summary>Run-shape tier from obtained run_shape cards, never from G: reaching G4 only offers
	/// the tile, claiming it is what changes the next run's shape.</summary>
	public int RunTier()
	{
		return MetaFixedUnlockCatalog.RunShapeTier(MetaProgressStore.Current.fixedUnlocks);
	}
	public int BattlesForRun()
	{
		return BattlesForTier(RunTier());
	}
	public int WinTargetForRun()
	{
		return WinTargetForTier(RunTier());
	}
	/// <summary>Battle count of the run in play. Latches once the run ends so obtaining a run_shape
	/// card mid-settle never changes the ended run's HUD count.</summary>
	public int BattlesForCurrentRun()
	{
		if (!_isRunEnded || _lastRunBattleCount <= 0) _lastRunBattleCount = BattlesForRun();
		return _lastRunBattleCount;
	}
	/// <summary>G of the run in play (steps back one during the settle visit). Slot ladders do not
	/// read this; they read obtained fixedUnlocks via SlotGrantBonus / SlotCeilingBonus.</summary>
	public int GamesForCurrentRun()
	{
		int g = ConcludedRuns;
		if (_isRunEnded && g > 0) g--;
		return g;
	}
	/// <summary>+1 per obtained slot-grant fixed unlock (fixed_g4_slots, fixed_g8_slots).</summary>
	public int SlotGrantBonus()
	{
		return MetaFixedUnlockCatalog.SlotGrantCount(MetaProgressStore.Current.fixedUnlocks);
	}
	/// <summary>+1 per obtained ceiling fixed unlock (fixed_g4/g6/g10/g20 ceiling cards).</summary>
	public int SlotCeilingBonus()
	{
		return MetaFixedUnlockCatalog.SlotCeilingCount(MetaProgressStore.Current.fixedUnlocks);
	}

	#region Enter/Exit Events
	[Header("Phase Enter/Exit Events")]
	public UnityEvent onEnterCombatPhase;
	private void InvokeEnterCombatPhaseEvent()
	{
		onEnterCombatPhase?.Invoke();
	}

	public UnityEvent onExitCombatPhase;
	private void InvokeExitCombatPhaseEvent()
	{
		onExitCombatPhase?.Invoke();
	}

	public UnityEvent onEnterShopPhase;
	private void InvokeEnterShopPhaseEvent()
	{
		onEnterShopPhase?.Invoke();
	}

	public UnityEvent onExitShopPhase;
	private void InvokeExitShopPhaseEvent()
	{
		onExitShopPhase?.Invoke();
	}

	public UnityEvent onEnterResultPhase;
	private void InvokeEnterResultPhaseEvent()
	{
		onEnterResultPhase?.Invoke();
	}

	public UnityEvent onExitResultPhase;
	private void InvokeExitResultPhaseEvent()
	{
		onExitResultPhase?.Invoke();
	}

	public UnityEvent onGameStart;
	private void InvokeOnGameStartEvent()
	{
		onGameStart?.Invoke();
	}
	#endregion

	[Header("UI")]
	public TextMeshProUGUI resultInfoDisplay;
	private string _resultText;

	[Header("Result Stats Panel")]
	[Tooltip("Layout of the full-page chart Result screen (plan-result-stats-port §4). Field name carries the v2 suffix so the removed v1 class's stale scene-serialized values cannot bind. In Play Mode, editing these values rebuilds the panel immediately (OnValidate); a 'Rebuild Stats Panel' context menu entry is also available.")]
	public ResultStatsPanelLayoutV2 resultStatsPanelLayoutV2 = new ResultStatsPanelLayoutV2();
	/// <summary>Outcome resolved at the settlement point, fed to the chart page's hero band (plan §4.2).</summary>
	private CombatOutcome _lastCombatOutcome = CombatOutcome.Loss;
	/// <summary>Victory bounty of the picked slate slot (paid only on a win).</summary>
	private int _lastCombatBounty;
	/// <summary>Picked slate slot (0 favored, 1 challenge); -1 when the select page was bypassed.</summary>
	private int _lastCombatPickSlot = -1;
	/// <summary>The slate's target rating at the pick (0 = no slate/rating); match-report telemetry.</summary>
	private int _lastCombatTargetRating;
	/// <summary>The offered slate's deck ids; match-report telemetry.</summary>
	private List<int> _lastCombatOfferedDeckIds = new List<int>();

	/// <summary>
	/// Fixed-unlock plan §4.2: raise G to the local mirror's high-water mark. MUST run
	/// synchronously at the top of OnEnable - everything below reads the tier (OnRunStarted's
	/// prefetch depth, EnteringShopPhase's slot/ceiling/run-shape ladders) - the async server
	/// merge callback only takes a second Max and can never be the sole restore point.
	/// </summary>
	private void RestoreConcludedRunsHighWater()
	{
		if (concludedRuns == null) return;
		// EditMode without an override must not read the developer's real mirror (the read-side
		// twin of Save()'s guard): tests seed their own IntSO instances and would see real G leak in.
		if (!Application.isPlaying && string.IsNullOrEmpty(MetaProgressStore.OverrideFilePathForTests)) return;
		int mirrored = MetaProgressStore.Current.concludedRuns;
		if (mirrored > concludedRuns.value) concludedRuns.value = mirrored;
	}

	private void OnEnable()
	{
		_isRunEnded = false;
		_lastRunBattleCount = -1;
		_endMessage = "";
		RestoreConcludedRunsHighWater();
		InvokeOnGameStartEvent();
		// Async-PvP: scene start counts as run start - per-run ghost dedup resets + prefetch (plan §2.4);
		// the prefetch depth is the run tier's battle count (plan-pvp-strength-matching-2026-12-13 S0).
		OpponentDeckCache.OnRunStarted(BattlesForRun() - 1);
		UploadOutbox.Flush();
		// Plan E5: the local mirror loads on first access (offline keeps its unlocks); the server
		// state merges over it asynchronously and tops up the run-start funds bonus when it lands.
		MetaStateClient.FetchAndMerge(_ =>
		{
			RestoreConcludedRunsHighWater();
			ApplyRunStartFundsBonus();
		});
		// Async-PvP: open the run journal (recovers any unfinished previous run, plan §2.6)
		RunRecorder.StartRun();
		// Upload gate: every run starts with the gate closed (per-run rule, plan §6)
		ResetRunUploadGate();
		// Async-PvP: first-launch username dialog (plan: plans/plan-username-registration-panel-2026-09-04.md)
		UsernameRegistrationPanel.EnsureCreated();
		UsernameRegistrationPanel.RaiseIfNeeded();
		PauseMenu.EnsureCreated();
		if (TutorialManager.IsTutorialActive)
		{
			// First launch: run the scripted tutorial combat instead of the shop.
			EnteringCombatPhase();
		}
		else
		{
			ExitingCombatPhase();
			ExitingResultPhase();
			// Plan E4: run 1 of the session starts here, before any ResetRun can have run.
			ApplyRunStartFundsBonus();
			EnteringShopPhase();
		}
	}

	private void Update()
	{
		// Pause owns Escape and every phase auto-advance. The stamp also swallows the
		// press/release edge on the frame pause opens or closes.
		if (GamePause.GameplayBlocked) return;

		if (currentGamePhaseRef.Value() == EnumStorage.GamePhase.Shop)
		{
			// User ruling 2026-10-02: the Space shortcut is removed — the exit-shop button
			// (ShopHudBinder LeaveShop) is the only player-facing shop->combat trigger, and it
			// is ShopInputGate-gated so an open enlarge preview blocks it. DeckTester.autoSpace
			// still drives this branch for full-run automation.
			if (!DeckTester.me.autoSpace) return;
			// Phase transition driver (plan-phase-transition-world-camera-2026-09-21): when
			// available it wraps the exit/enter calls in the camera travel; false = legacy hard cut.
			// F1 busy guard (plan-phase-transition-audit-fixes-2026-10-02): LOAD-BEARING for
			// autoSpace — during a Result->Shop travel the phase already reads Shop, and an
			// unguarded auto-frame ran the legacy hard cut and double-entered combat mid-flight.
			if (PhaseTransitionDriver.IsTransitioning) return;
			// Select-page branch (plan-opponent-select-page-2026-10-06 4.4/4.5): mirrors the
			// ShopHudBinder button path for the legacy trigger; 0 candidates falls through.
			int selectSession = sessionNum != null ? sessionNum.value : 0;
			System.Collections.Generic.List<OpponentDeckEntry> selectCandidates;
			System.Collections.Generic.List<int> selectBounties;
			if (OpponentSelectPage.TryPeekForSession(selectSession, BattlesForRun(), out selectCandidates, out selectBounties)
				&& PhaseTransitionDriver.RequestShopToSelection(this, selectCandidates, selectBounties))
			{
				return;
			}
			if (PhaseTransitionDriver.RequestShopToCombat(this)) return;
			ExitingShopPhase();
			EnteringCombatPhase();
		}
		else if (currentGamePhaseRef.Value() == EnumStorage.GamePhase.Combat)
		{
			if (_earlyEnded) return; // abandon already settled this run - never double-settle
			if (!combatFinished.value) return;
			// Guard: don't exit combat while effect recorder animations are still playing.
			// Exiting early would Destroy cards/effect recorders that the coroutine is still accessing.
			if (CombatManager.Me != null && CombatManager.Me.isPlayingEffectAnimations)
			{
				TestManager.Log("[PhaseManager] Combat finished but effect animations still playing; waiting before exiting combat phase.");
				return;
			}
			if (TutorialManager.IsTutorialActive)
			{
				// Tutorial combat: scripted outcome. Skip wins/hearts/stats bookkeeping
				// and go straight to the first real shop phase (no Result phase).
				ExitingCombatPhase();
				TutorialManager.Me.EndTutorial();
				EnteringShopPhase();
				return;
			}
			// Draw accounting (plans/plan-forced-draw-reporting-2026-11-26.md Step 0): resolve the
			// outcome exactly once, while the budget guard's conclusion latch is still live
			// (ResetState only runs later inside ExitCombat). Downstream code never re-derives it from HP.
			BudgetCapConclusion forcedConclusion = null;
			bool forcedLatchLive = CombatManager.Me != null && CombatManager.Me.TryGetForcedConclusion(out forcedConclusion);
			CombatOutcome outcome = CombatOutcomeResolver.Resolve(playerStatusRef.hp, enemyStatusRef.hp, forcedLatchLive);
			_lastCombatOutcome = outcome; // cached for the Result chart page's hero band (plan §4.2)
			// Slate payout (plan-pvp-strength-matching-2026-12-13 §3.5): consume the pick's
			// bounty/slot once per combat; only a win pays it (R1).
			_lastCombatBounty = OpponentDeckCache.TakePendingBounty();
			_lastCombatPickSlot = OpponentDeckCache.TakePendingPickSlot();
			_lastCombatTargetRating = OpponentDeckCache.TakePendingTargetRating();
			_lastCombatOfferedDeckIds = OpponentDeckCache.TakePendingOfferedDeckIds();
			if (outcome == CombatOutcome.Abnormal)
			{
				// Both sides alive without the forced-conclusion latch. Local hearts/wins/session/XP/
				// card-win-rate stay untouched; UI shows 异常 (never a stale or misleading 平局/胜利);
				// MatchReport sends won=false, drawKind="abnormal" (server voids it: audit row only,
				// no MMR/placement-games or ghost defense-counter movement).
				_resultText = "ABNORMAL";
				Debug.LogError("[PhaseManager] combat finished with both sides alive and no forced-conclusion latch (Abnormal): local counters unchanged, Result shows 异常, uploaded as void (drawKind=abnormal)");
			}

			if (outcome == CombatOutcome.Loss)
			{
				_resultText = "LOSE";
				hearts.value--;
				_runLosses++;
				DeckTester.me.deckBWins++;
				DeckTester.me.currentSessionAmount++;
				DeckTester.me.deckAHPs.Add(CombatManager.Me.ownerPlayerStatusRef.hp);
				DeckTester.me.deckBHPs.Add(CombatManager.Me.enemyPlayerStatusRef.hp);
				DeckTester.me.CalculateSessionAveDmg();
				TestWriteRead.CardWinRateTracker.Me?.RecordCombatResult(outcome, sessionNum.value);
			}
			else if (outcome == CombatOutcome.Win)
			{
				_resultText = "WIN";
				wins.value++;
				// Victory-only slate bounty (R1): the pick's gold lands before the next shop.
				if (_lastCombatBounty > 0 && purseRef != null) purseRef.value += _lastCombatBounty;
				DeckTester.me.deckAWins++;
				DeckTester.me.currentSessionAmount++;
				DeckTester.me.deckAHPs.Add(CombatManager.Me.ownerPlayerStatusRef.hp);
				DeckTester.me.deckBHPs.Add(CombatManager.Me.enemyPlayerStatusRef.hp);
				DeckTester.me.CalculateSessionAveDmg();
				TestWriteRead.CardWinRateTracker.Me?.RecordCombatResult(outcome, sessionNum.value);
			}
			else if (outcome == CombatOutcome.DrawNatural || outcome == CombatOutcome.DrawForced)
			{
				// Draws (draw plan Step 0): no heart, no win. They still advance the automation
				// session counter and the per-session HP arrays, exactly like the win/lose branches,
				// otherwise an all-draw autoSpace batch never reaches sessionAmountTarget and never
				// terminates. Win/loss counters stay untouched.
				_resultText = "DRAW";
				_runDraws++;
				DeckTester.me.currentSessionAmount++;
				DeckTester.me.deckAHPs.Add(CombatManager.Me.ownerPlayerStatusRef.hp);
				DeckTester.me.deckBHPs.Add(CombatManager.Me.enemyPlayerStatusRef.hp);
				DeckTester.me.CalculateSessionAveDmg();
				TestWriteRead.CardWinRateTracker.Me?.RecordCombatResult(outcome, sessionNum.value);
			}
			// Run end = the FIXED battle count (economy doc 6.3, 2026-12-13). Hearts are PARKED:
			// they still decrement for bookkeeping but no longer end a run, and the win target
			// grades XP - it never ends a run either.
			int battlesThisRun = sessionNum.value + 1;
			if (battlesThisRun >= BattlesForRun())
			{
				_isRunEnded = true;
				_endMessage = wins.value >= WinTargetForRun() ? "CONGRATS" : "RUN COMPLETE";
				if (concludedRuns != null) concludedRuns.value++;
			}

			ExitingCombatPhase();

			// Async-PvP hooks (plan §2.5/§2.6) - AFTER ExitingCombatPhase so
			// roundsLastCombat already holds the finished combat's count, and BEFORE
			// the result phase so hp/hearts are still the combat's values. Reading the
			// post-exit holders (revealsLastCombat / lastCombatConclusion) is safe: ExitCombat
			// copied the guard latch into them before resetting (draw plan Step 1b).
			// FTUE pacing telemetry (plan-ftue-unlock-pacing-2026-12-22 §4.5): expected vs actual win rate by account run; record-only.
			try
			{
				int pacingRunNumber = OpponentDeckCache.TakePendingRunNumber();
				var pacingOpponent = OpponentDeckCache.Current;
				OpponentDeckEntry pacingEntry = pacingOpponent != null ? OpponentDeckCache.FindEntry(pacingOpponent.deckId) : null;
				int pacingBattleIndex = sessionNum != null ? sessionNum.value : 0;
				if (pacingRunNumber > 0 && (pacingOpponent != null || _lastCombatTargetRating > 0))
				{
					string pacingOutcome = outcome == CombatOutcome.Win ? "win"
						: (outcome == CombatOutcome.DrawNatural || outcome == CombatOutcome.DrawForced) ? "draw"
						: outcome == CombatOutcome.Abnormal ? "abnormal" : "loss";
					MetaPacingTelemetry.LogBattleResult(
						pacingRunNumber,
						pacingBattleIndex,
						pacingOutcome,
						_lastCombatBounty,
						_lastCombatTargetRating,
						pacingEntry != null ? OpponentStrengthPlanner.EffectiveRating(pacingEntry, pacingBattleIndex, OpponentMatchingConfigSO.Me) : 0,
						OpponentDeckCache.PlayerRating > 0 ? OpponentDeckCache.PlayerRating : OpponentStrengthPlanner.EntryRating);
				}
			}
			catch { }
			ReportMatchResult(outcome);
			// Upload gate (plans/plan-combat-completion-upload-gate-2026-09-06.md): the one
			// settlement point every real combat reaches (draws included; the tutorial branch
			// returns above). Open this run's gate and commit this combat's staged enemy
			// source before the run bookkeeping below.
			CombatCompletionGate.MarkCompleted();
			OpponentDeckCache.CommitStagedEnemySource();
			RunRecorder.RecordCombatEnd(
				sessionNum: sessionNum.value,
				outcome: outcome,
				heartsLeft: hearts.value,
				rounds: CombatManager.Me != null ? Mathf.Max(0, CombatManager.Me.roundsLastCombat - 1) : 0,
				opponentDeckId: OpponentDeckCache.Current != null ? OpponentDeckCache.Current.deckId : 0,
				ownerHp: playerStatusRef != null ? playerStatusRef.hp : 0,
				enemyHp: enemyStatusRef != null ? enemyStatusRef.hp : 0,
				conclusion: forcedConclusion,
				reveals: CombatManager.Me != null ? CombatManager.Me.revealsLastCombat : 0,
				combatSeed: CombatManager.Me != null ? CombatManager.Me.lastCombatSeed : 0);
			if (_isRunEnded)
			{
				// Async-PvP: run_end - upload the finished run (plan §2.6)
				RunRecorder.CloseRun(
					wins.value >= WinTargetForRun() ? RunRecorder.ResultVictory : RunRecorder.ResultDefeat,
					sessionNum.value, hearts.value, CollectPlayerDeckTypeIDs());
				// Outer-loop settlement: ONCE per RUN, at the run end. It must stay inside this
				// block - RunXp reads the run-cumulative wins/losses, so a per-combat call would
				// re-add XP for every battle and (with the settle mode armed) open the pack screen
				// after the FIRST battle of every run (user report 2026-12-14).
				SettleOuterLoopRunEnd();
			}

			// Shop stats commit moved here from ExitingShopPhase (upload gate): a visit
			// only reaches the lifetime counters and the snapshot upload once its combat
			// actually finished. sessionNum has not incremented yet (that happens on the
			// Result->Shop transition), so bucket ownership is unchanged.
			if (ShopStatsManager.Me != null) ShopStatsManager.Me.CommitStagedVisit();
			// Async-PvP: primary stats snapshot upload - fires right after the legal
			// commit; shop exit keeps the same call as a retry trigger (plan §2.7)
			StatsSnapshotUploader.UploadIfDirty();

			EnteringResultPhase();
		}
		else if (currentGamePhaseRef.Value() == EnumStorage.GamePhase.Result)
		{
			ShowResult();
			// S2: with the driver available the page owns an explicit [继续]/[查看结算] button and a
			// bare click never advances (Space/autoSpace stay for automation). Bypass keeps the legacy
			// gate verbatim - no button is built there (headless/deterministic runs).
			bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
			bool bypass = !PhaseTransitionDriver.Available;
			bool advance = bypass
				? ShouldAdvanceFromResult(Input.GetKeyDown(KeyCode.Space), DeckTester.me.autoSpace, Input.GetMouseButtonDown(0), pointerOverUi)
				: ShouldAdvanceFromResultViaButton(Input.GetKeyDown(KeyCode.Space), DeckTester.me.autoSpace);
			if (!advance) return;
			RequestAdvanceFromResult();
		}
	}

	/// <summary>
	/// Result -> Shop advance. Extracted so PhaseTransitionDriver can run the identical sequence
	/// inside its camera-travel coroutine (called at travel start, shop spawns off-screen below).
	/// </summary>
	/// <summary>S1 (plan E): the settle mode defers the inline reset to its exit. Same inputs as
	/// ShopSettleMode.ShouldActivate (12-09 review P1 - keep them equal).</summary>
	public static bool ShouldDeferResetToSettleMode(bool isRunEnded, bool settleModeEnabled, bool driverAvailable)
	{
		return isRunEnded && settleModeEnabled && driverAvailable;
	}

	/// <summary>Public reset entry for the settle mode's exit (plan S1); reset only, no phase re-entry.</summary>
	public void ResetRunForNewRun()
	{
		ResetRun();
	}

	public void AdvanceFromResultToShop()
	{
		ExitingResultPhase();
		sessionNum.value++;
		var settleCfg = PhaseTransitionConfigSO.Me;
		bool deferReset = ShouldDeferResetToSettleMode(_isRunEnded,
			settleCfg != null && settleCfg.settleModeEnabled, PhaseTransitionDriver.Available);
		if (_isRunEnded && !deferReset)
		{
			ResetRun();
		}
		EnteringShopPhase();
	}

	private void ShowResult()
	{
		var sb = new StringBuilder();
		sb.AppendLine(_resultText);
		// roundNumRef is reset by CombatManager.ExitCombat (via onExitCombatPhase) before this phase runs;
		// roundsLastCombat holds the finished combat's count. -1: the start card's combat-opening
		// shuffle increments the counter but is not a real round.
		sb.AppendLine("Rounds: " + Mathf.Max(0, CombatManager.Me.roundsLastCombat - 1));
		sb.AppendLine("Your Wins: " + wins.value + "/" + WinTargetForRun());
		sb.AppendLine("Your Hearts: " + hearts.value + "/" + heartMax.value);

		if (_isRunEnded)
		{
			sb.AppendLine("");
			sb.AppendLine("===== " + _endMessage + " =====");
			sb.AppendLine("");
			sb.AppendLine("TAP / SPACE to start a new run");
		}
		else
		{
			sb.AppendLine("");
			sb.AppendLine("TAP / SPACE to continue");
		}

		resultInfoDisplay.text = sb.ToString();
	}

	/// <summary>
	/// Permanent 起始资金 tiers (plan E4/E5). The purse is run-scoped and never recomputed, so the
	/// bonus is applied as a DELTA: once at scene start (the only run start that bypasses ResetRun),
	/// once after each ResetRun, and once more when a late server merge reveals new tiers.
	/// </summary>
	private void ApplyRunStartFundsBonus()
	{
		if (purseRef == null) return;
		int want = MetaBonuses.FundsBonus();
		if (want <= _fundsBonusApplied) return;
		purseRef.value += want - _fundsBonusApplied;
		_fundsBonusApplied = want;
	}

	/// <summary>
	/// Resets all run-level state so the player can start a fresh run.
	/// CardWinRateTracker and ShopStatsManager data are intentionally preserved.
	/// </summary>
	private void ResetRun()
	{
		// Fresh run seed: the Setup channel (starting card / reward / default enemy pool picks)
		// re-rolls per run; combat seeds derive from it per session
		// (plans/plan-deterministic-rng-seed-2026-09-12.md).
		Rng.NewRun();
		// Run-scoped shop pity reset (plan-shop-rare-pity-2026-12-06); EnterShop(session 0)
		// also clears it as a fresh-scene safety net.
		ShopManager.me?.ResetRunScopedState();

		// Reset core IntSO/BoolSO refs to their original values
		hearts?.ResetToDefault();
		heartMax?.ResetToDefault();
		wins?.ResetToDefault();
		sessionNum?.ResetToDefault();
		purseRef?.ResetToDefault();
		_fundsBonusApplied = 0;
		ApplyRunStartFundsBonus();
		playerDeckSizeRef?.ResetToDefault();
		deckSlotPurchasesRef?.ResetToDefault();
		playerUpgradeCapRef?.ResetToDefault();
		upgradeSlotPurchasesRef?.ResetToDefault();
		hpMaxPurchaseBonusRef?.ResetToDefault();
		combatFinished?.ResetToDefault();

		// Reset player deck back to its default deck
		playerDeckRef?.ResetToDefault();

		// Reset player/enemy status
		playerStatusRef?.ResetToDefault();
		playerStatusRef?.ResetHpMax();
		enemyStatusRef?.ResetToDefault();
		enemyStatusRef?.ResetHpMax();

		// Reset combat manager counters
		if (CombatManager.Me != null)
		{
			CombatManager.Me.roundNumRef?.ResetToDefault();
			CombatManager.Me.totalCardsRevealed = 0;
			CombatManager.Me.cardsRevealedThisRound = 0;
		}

		// Reset effect chain manager session counter
		if (EffectChainManager.Me != null)
		{
			EffectChainManager.Me.sessionNumberRef?.ResetToDefault();
			EffectChainManager.Me.chainNumber = 0;
		}

		// Reset value trackers
		if (ValueTrackerManager.me != null)
		{
			ValueTrackerManager.me.ownerInGraveAmountRef?.ResetToDefault();
			ValueTrackerManager.me.enemyInGraveAmountRef?.ResetToDefault();
			ValueTrackerManager.me.ownerCursePowerCount?.ResetToDefault();
			ValueTrackerManager.me.totalPowerCountInDeckRef?.ResetToDefault();
			ValueTrackerManager.me.ownerCardCountInDeckRef?.ResetToDefault();
			ValueTrackerManager.me.enemyCardCountInDeckRef?.ResetToDefault();
			ValueTrackerManager.me.ownerCardsBuriedCountRef?.ResetToDefault();
			ValueTrackerManager.me.enemyCardsBuriedCountRef?.ResetToDefault();
			ValueTrackerManager.me.stagedOwnerRef?.ResetToDefault();
			ValueTrackerManager.me.stagedEnemyRef?.ResetToDefault();
			ValueTrackerManager.me.lastAppliedStatusEffectAmountRef?.ResetToDefault();
			ValueTrackerManager.me.creatureAttackTimesAuraOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.creatureAttackTimesAuraEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.creaturesBuriedByOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.creaturesBuriedByEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.graveCreatureAuraOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.graveCreatureAuraEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.friendlyExiledByOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.friendlyExiledByEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.curseAttackOverrideOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.curseAttackOverrideEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.bloodPactOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.bloodPactEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.riftOverrideOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.riftOverrideEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.friendlyRevivedByOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.friendlyRevivedByEnemyThisRoundRef?.ResetToDefault();
		}

		// Reset manager flags so starting cards and first-combat rewards can be given again
		var startingCardManager = FindFirstObjectByType<StartingCardManager>(FindObjectsInactive.Include);
		startingCardManager?.ResetForNewRun();

		var combatStartCardGiver = FindFirstObjectByType<CombatStartCardGiver>(FindObjectsInactive.Include);
		combatStartCardGiver?.ResetTriggerState();

		_runLosses = 0;
		_runDraws = 0;
		_isRunEnded = false;
		_lastRunBattleCount = -1;
		_earlyEnded = false;
		_endMessage = "";
		_lastCombatBounty = 0;
		_lastCombatPickSlot = -1;
		_lastCombatTargetRating = 0;
		_lastCombatOfferedDeckIds = new List<int>();

		// Async-PvP: fresh run - per-run ghost dedup resets + prefetch (plan §2.4);
		// run end is also an outbox flush trigger (plan §2.3). The new run's tier sets the depth
		// (plan-pvp-strength-matching-2026-12-13 S0).
		OpponentDeckCache.OnRunStarted(BattlesForRun() - 1);
		UploadOutbox.Flush();
		// Async-PvP: open a new run journal (recovers + uploads any unfinished one, plan §2.6)
		RunRecorder.StartRun();
		// Upload gate: the new run starts with the gate closed (per-run rule, plan §6)
		ResetRunUploadGate();
	}

	/// <summary>
	/// Run-start pairing (scene start / ResetRun): the per-run gate closes and any
	/// deferred opening-deck snapshot from the previous run is dropped with it.
	/// </summary>
	private void ResetRunUploadGate()
	{
		CombatCompletionGate.OnRunStarted();
		if (TestWriteRead.DeckSaver.Me != null) TestWriteRead.DeckSaver.Me.ClearDeferredSnapshot();
	}

	/// <summary>Player deck cardTypeIDs for the run_end final deck snapshot (plan §2.6).</summary>
	/// <summary>
	/// Plan A: settle the concluded run into the outer loop (XP -> picks -> auto-claim). The bypass
	/// policy claims every granted pick because S1's settle mode does not exist yet; S1 will present
	/// the same stored grants instead. Rolls read the NEW concluded-run count (the counter advanced
	/// in the run-end check above).
	/// </summary>
	private void SettleOuterLoopRunEnd()
	{
		// Belt and braces: the settlement is per RUN (RunXp reads run-cumulative wins), so a
		// mid-run call must never bank XP or arm the settle mode.
		if (!_isRunEnded) return;
		if (metaConfig == null) return;
		var shop = ShopManager.me;
		var pool = MetaPoolProvider.Build(shop != null ? shop.shopPoolRef : null);
		if (pool.Count == 0) return;
		Rng.InitMeta(ConcludedRuns);
		// S1 (plan E): with the settle mode armed, the picks are NOT auto-claimed - the stored session
		// is presented instead. The predicate MUST equal the mode's activation predicate (12-09 review
		// P1): a flagged-but-bypassed run-end keeps the inline auto-claim, so no pick is ever stranded.
		var transitionCfg = PhaseTransitionConfigSO.Me;
		bool deferToUi = transitionCfg != null && transitionCfg.settleModeEnabled
			&& PhaseTransitionDriver.Available;
		var result = MetaSettleService.ApplyRunEnd(
			MetaProgressStore.Current, pool, metaConfig,
			wins != null ? wins.value : 0, _runLosses, WinTargetForRun(), ConcludedRuns,
			Rng.Channel(RngChannel.Meta), !deferToUi, _runDraws);
		TestManager.Log("[MetaSettle] G" + ConcludedRuns + " xp=" + result.xp.ToString("0.##")
			+ " picks=" + result.picksGranted + (deferToUi ? " deferred=S1" : " auto-claim")
			+ " cards=" + result.claimedCards.Count
			+ " meta=[" + string.Join(",", result.claimedMeta) + "]"
			+ " active=" + MetaProgressStore.Current.fixedUnlocks.Count
			+ " fixedOffered=[" + (result.session != null ? string.Join(",", result.session.FixedUnlockIds) : string.Join(",", result.claimedFixedUnlocks)) + "]"
			+ " xpTier=" + MetaProgressStore.Current.MetaTier("xp"));
			MetaProgressStore.Save();
			if (!deferToUi)
			{
				// Bypass claimed every pick right here, so this snapshot is final. The deferred path
				// commits at the settle mode's exit instead: burning the openId on a partial post would
				// make the real commit a duplicate and silently drop the claimed cards.
				MetaStateClient.CommitSettlement(null, MetaProgressStore.Current,
					"auto-" + ConcludedRuns + "-" + result.picksGranted);
			}
		}

		#region abandon run early (plan-abandon-run-2026-12-18)

		/// <summary>
		/// Confirmed 放弃本局 dispatch. One synchronous call stack: latch, discard the in-flight
		/// fight (if any), close the journal as abandoned, settle completed-battle rewards, then
		/// land on the single-run settlement through the soft shop re-entry (user ruling
		/// 2026-12-18 A: every abandon point rides the normal ExitShop/EnterShop events so
		/// EnterShop's TryActivate arms the settle mode on the pinned deck positions). Returns
		/// false when the guard rejects - e.g. the natural run finish settled while the
		/// confirmation dialog was open (first committed state wins).
		/// </summary>
		public bool AbandonRunEarly()
		{
			if (_earlyEnded || _isRunEnded) return false;
			if (currentGamePhaseRef == null) return false;
			var phase = currentGamePhaseRef.Value();
			bool fromResult = phase == EnumStorage.GamePhase.Result;
			if (phase != EnumStorage.GamePhase.Shop && phase != EnumStorage.GamePhase.Combat && !fromResult) return false;
			if (ShopSettleMode.Active || PhaseTransitionDriver.IsTransitioning) return false;
			if (TutorialManager.IsTutorialActive) return false;
			_earlyEnded = true;

			// Per-source exit first. Shop: the open visit's journal row closes inside
			// ExitingShopPhase and CloseRun below must see it. Combat: force-stop the playback
			// coroutines (a pause-latched abandon can confirm mid-animation) and clear the flag
			// the finish block waits on, because ExitCombat assumes a resolved, quiescent fight;
			// the physical deck stack is cleared by HandleCombatFinished on the normal path,
			// which a discarded fight never reaches, so clear it here.
			if (phase == EnumStorage.GamePhase.Combat)
			{
				var cm = CombatManager.Me;
				if (cm != null)
				{
					cm.StopAllCoroutines();
					cm.isPlayingEffectAnimations = false;
					cm.visuals?.ClearAllPhysicalCards();
				}
				ExitingCombatPhase();
			}
			else if (fromResult)
			{
				ExitingResultPhase();
			}
			else
			{
				ExitingShopPhase();
			}

			// Journal: completed battles only. A Result-screen abandon counts the just-resolved
			// battle - its sessionNum has not incremented yet (that happens at Result->Shop);
			// a battle in progress is discarded and produces no combat entry at all.
			int completedBattles = sessionNum.value + (fromResult ? 1 : 0);
			RunRecorder.CloseRun(RunRecorder.ResultAbandoned, completedBattles, hearts != null ? hearts.value : 0, CollectPlayerDeckTypeIDs());

			if (!SettleOuterLoopEarlyEnd())
			{
				// Non-UI branch (settle mode or driver unavailable, or nothing to settle): the
				// bypass already claimed and committed; fail safe to a fresh run at the same
				// tier instead of stranding the stale run on a plain shop.
				ResetRun();
			}
			EnteringShopPhase();
			// Nobody tweens the rig back - the driver's phase-snap only covers Combat/Result -
			// so cut to the shop page before the settlement presents one screen below.
			PhaseTransitionDriver.SnapToShopPage();
			TestManager.Log("[AbandonRun] run abandoned after " + completedBattles + " completed battle(s); source phase was " + phase);
			return true;
		}

		/// <summary>
		/// Reward-only mirror of SettleOuterLoopRunEnd for an early-ended run: same ApplyRunEnd
		/// formula, but no ConcludedRuns increment ever happened (rolls read the UNCHANGED game
		/// count so game-count-gated pools never advance). The commit id is salted with the run
		/// id (user ruling) because the unchanged count makes the normal "end-{games}-{pick}"
		/// id repeat across consecutive early ends and the server's open_id dedupe would
		/// silently drop the second settlement's XP/picks. The meta seed takes the same salt as
		/// belt-and-braces only - ResetRun re-rolls RunSeed via Rng.NewRun, so the plain
		/// InitMeta(ConcludedRuns) rows already differ per run. Returns true when the settle-UI
		/// session was armed (caller enters the settlement visit); false means bypass/fail-safe
		/// (caller resets to a fresh run).
		/// </summary>
		private bool SettleOuterLoopEarlyEnd()
		{
			if (metaConfig == null) return false;
			var shop = ShopManager.me;
			var pool = MetaPoolProvider.Build(shop != null ? shop.shopPoolRef : null);
			if (pool.Count == 0) return false;
			Rng.InitMeta(ConcludedRuns + RunAbandonFlow.MetaSeedSalt());
			var transitionCfg = PhaseTransitionConfigSO.Me;
			bool deferToUi = transitionCfg != null && transitionCfg.settleModeEnabled
				&& PhaseTransitionDriver.Available;
			var result = MetaSettleService.ApplyRunEnd(
				MetaProgressStore.Current, pool, metaConfig,
				wins != null ? wins.value : 0, _runLosses, WinTargetForRun(), ConcludedRuns,
				Rng.Channel(RngChannel.Meta), !deferToUi, _runDraws);
			if (result.session != null)
			{
				// The stored session carries the salted commit id; RefreshCurrentRow appends its
				// -rN suffix on top of the salted BaseOpenId, same contract as the normal flow.
				RunAbandonFlow.SaltSessionId(result.session);
			}
			TestManager.Log("[MetaSettle] abandon G" + ConcludedRuns + " xp=" + result.xp.ToString("0.##")
				+ " picks=" + result.picksGranted + (deferToUi ? " deferred=S1" : " auto-claim")
				+ " cards=" + result.claimedCards.Count
				+ " meta=[" + string.Join(",", result.claimedMeta) + "]"
				+ " active=" + MetaProgressStore.Current.fixedUnlocks.Count
				+ " fixedOffered=[" + (result.session != null ? string.Join(",", result.session.FixedUnlockIds) : string.Join(",", result.claimedFixedUnlocks)) + "]"
				+ " xpTier=" + MetaProgressStore.Current.MetaTier("xp"));
			MetaProgressStore.Save();
			if (!deferToUi)
			{
				MetaStateClient.CommitSettlement(null, MetaProgressStore.Current,
					RunAbandonFlow.BypassCommitId(ConcludedRuns, result.picksGranted));
				return false;
			}
			return true;
		}

		#endregion

	/// <summary>
	/// Clean-quit journal hook (draw plan rev.4 【3】; called by RunRecorder's Application.quitting
	/// handler and by EditorPlayTelemetryIsolation before Play mode teardown). Closes any open
	/// run journal as abandoned using completed battles only. Unlike AbandonRunEarly it never
	/// touches meta progression, G/concludedRuns or XP, and is idempotent via IsCurrentRunEnded.
	/// </summary>
	public void CloseOpenRunJournalForQuit()
	{
		if (_earlyEnded || _isRunEnded || RunRecorder.IsCurrentRunEnded) return;
		bool inResult = currentGamePhaseRef != null && currentGamePhaseRef.Value() == EnumStorage.GamePhase.Result;
		int completedBattles = sessionNum != null ? Mathf.Max(0, sessionNum.value + (inResult ? 1 : 0)) : 0;
		RunRecorder.CloseRun(RunRecorder.ResultAbandoned, completedBattles,
			hearts != null ? hearts.value : 0, CollectPlayerDeckTypeIDs());
	}

	private List<string> CollectPlayerDeckTypeIDs()
	{
		var ids = new List<string>();
		if (playerDeckRef == null) return ids;
		foreach (var cardPrefab in playerDeckRef.deck)
		{
			if (cardPrefab == null) continue;
			var cardScript = cardPrefab.GetComponent<CardScript>();
			if (cardScript == null) continue;
			string typeID = !string.IsNullOrEmpty(cardScript.cardTypeID) ? cardScript.cardTypeID : cardScript.name;
			if (!string.IsNullOrEmpty(typeID)) ids.Add(typeID);
		}
		return ids;
	}

	/// <summary>
	/// Async-PvP: report the combat result against the ghost deck that supplied the
	/// enemy side (plan §2.5). No-op outside ghost matches; the outbox absorbs failures.
	/// Draw accounting (2026-11-26 draw plan Step 2): draws carry drawKind natural/forced and
	/// the settlement HP; won is only true on CombatOutcome.Win (per the D2 ruling the server
	/// no longer counts a draw as a defense win or loss either).
	/// </summary>
	private void ReportMatchResult(CombatOutcome outcome)
	{
		var opponent = OpponentDeckCache.Current;
		if (opponent == null) return;
		if (!PlayerIdentity.HasIdentity) return;
		// includeSelf test mode: the server rejects reports against the player's own deck
		// (400 own_deck), and a stuck outbox head would stall every later upload.
		if (opponent.username == PlayerIdentity.Username) return;

		UploadOutbox.Enqueue(NetUploadKind.MatchReport, new MatchReportRequest
		{
			playerId = PlayerIdentity.PlayerId,
			reportId = Guid.NewGuid().ToString("N"),
			opponentDeckId = opponent.deckId,
			won = outcome == CombatOutcome.Win,
			drawKind = CombatOutcomeResolver.DrawKind(outcome),
			ownerHp = playerStatusRef != null ? playerStatusRef.hp : 0,
			enemyHp = enemyStatusRef != null ? enemyStatusRef.hp : 0,
			// The player-win MMR margin needs the max HP; a ghost win uses the deck's stored hp_max.
			ownerHpMax = playerStatusRef != null ? playerStatusRef.hpMax : 0,
			bounty = _lastCombatBounty,
			pickSlot = _lastCombatPickSlot,
			targetRating = _lastCombatTargetRating,
			offeredDeckIds = _lastCombatOfferedDeckIds,
			sessionNum = sessionNum.value,
			gameVersion = DeckNetworkClient.GameVersion
		});
		UploadOutbox.Flush();
	}

	#region entering and exiting funcs
	#region combat phase
	public void EnteringCombatPhase()
	{
		// DIAG-LOG(2026-08-08): tracing why the shop Exit button may appear dead
		TestManager.Log("[ShopButton] PhaseManager.EnteringCombatPhase() invoked. phase=" + (currentGamePhaseRef != null ? currentGamePhaseRef.Value().ToString() : "null"));
		// Async-PvP: fresh per-combat series boundary (RunRecorder)
		RunRecorder.OnCombatStart();
		InvokeEnterCombatPhaseEvent();
		currentGamePhaseRef.currentGamePhase = EnumStorage.GamePhase.Combat;
		PlayModeTrace.PhaseEntered(EnumStorage.GamePhase.Combat, sessionNum != null ? sessionNum.value : -1);
		// Async-PvP: deck snapshots enqueue in the event above (the shop-exit flush at
		// ExitingShopPhase runs earlier); flush here so deferred + current decks leave
		// at this shop exit instead of waiting for the next flush trigger.
		UploadOutbox.Flush();
	}

	private void ExitingCombatPhase()
	{
		InvokeExitCombatPhaseEvent();
		CardIDRetriever.Me.ResetCardID();
	}
	#endregion
	#region result phase
	private void EnteringResultPhase()
	{
		InvokeEnterResultPhaseEvent();

		// Build the per-card combat stats panel once on phase entry (never per frame)
		ShowStatsPanel();

		// S2 (plan D1): the explicit advance control. Bypass builds nothing and keeps the legacy
		// gate, so headless/deterministic runs never depend on a click.
		if (_statsPanel != null && PhaseTransitionDriver.Available)
			_advanceButton = _statsPanel.BuildAdvanceButton(resultStatsPanelLayoutV2, _isRunEnded, RequestAdvanceFromResult);

		// RS-01 rides the result page's first real presentation (outcome glyph + panel up),
		// once per combat; the cue guard eats repeats and headless runs have no listener.
		Sfx.Play(SfxCue.RS01);

		PlayModeTrace.CombatResult(_lastCombatOutcome, _resultText);
		currentGamePhaseRef.currentGamePhase = EnumStorage.GamePhase.Result;
		PlayModeTrace.PhaseEntered(EnumStorage.GamePhase.Result, sessionNum != null ? sessionNum.value : -1);
	}

	private void ExitingResultPhase()
	{
		InvokeExitResultPhaseEvent();
		resultInfoDisplay.text = "";
		_advanceButton = null; // the panel Clear() destroys the page root, button included
		if (_statsPanel != null)
		{
			_statsPanel.Clear();
		}
	}

	private ResultAdvanceButton _advanceButton;

	private ResultStatsPanel _statsPanel;

	private void ShowStatsPanel()
	{
		if (resultInfoDisplay == null) return;
		var canvas = resultInfoDisplay.GetComponentInParent<Canvas>();
		if (canvas == null) return;

		if (_statsPanel == null)
		{
			var go = new GameObject("ResultStatsPanel");
			_statsPanel = go.AddComponent<ResultStatsPanel>();
		}

		var rows = CombatPerCardStatsTracker.Me != null
			? CombatPerCardStatsTracker.Me.GetSessionRows()
			: null;
		// Final HP sample for the chart trajectory; HP stays stable until the shop-phase
		// reset, and the tracker's captured flag makes rebuilds idempotent.
		CombatPerCardStatsTracker.Me?.CaptureFinalHpSample();
		var pack = CombatChartPackBuilder.Build(rows, CombatPerCardStatsTracker.Me != null ? CombatPerCardStatsTracker.Me.HpTrajectory : null,
			CombatPerCardStatsTracker.Me != null ? CombatPerCardStatsTracker.Me.MaxRoundSeen : 0);
		_statsPanel.BuildChartPage(canvas, pack, _lastCombatOutcome, resultStatsPanelLayoutV2);
	}

	/// <summary>
	/// Pure decision core of the Result-page advance gate (plan §4.1). Space/autoSpace always
	/// advance; a mouse press advances only when the pointer is NOT over an interactive UI
	/// surface (tab/scale pills and the chart scroll hotzone raycast-block on purpose — plan §3
	/// raycast policy — everything else on the page is raycast-off). IsPointerOverGameObject
	/// reads engine state and stays at the call site; this static part is unit-testable.
	/// </summary>
	/// <summary>Button path (S2): automation still advances; bare clicks never do.</summary>
	public static bool ShouldAdvanceFromResultViaButton(bool spacePressed, bool autoSpace)
	{
		return spacePressed || autoSpace;
	}

	/// <summary>Shared advance: the [继续]/[查看结算] press and the keyboard path both land here.</summary>
	private void RequestAdvanceFromResult()
	{
		if (GamePause.GameplayBlocked) return;
		if (PhaseTransitionDriver.IsTransitioning) return;
		if (PhaseTransitionDriver.RequestResultToShop(this)) return;
		AdvanceFromResultToShop();
	}

	public static bool ShouldAdvanceFromResult(bool spacePressed, bool autoSpace, bool mousePressed, bool pointerOverUi)
	{
		if (spacePressed || autoSpace) return true;
		return mousePressed && !pointerOverUi;
	}

	private void RebuildStatsPanel()
	{
		if (_statsPanel == null) return;
		if (currentGamePhaseRef == null || currentGamePhaseRef.Value() != EnumStorage.GamePhase.Result) return;
		_advanceButton = null; // ShowStatsPanel's Clear() destroys the old button with the page root
		ShowStatsPanel();
		if (_statsPanel != null && PhaseTransitionDriver.Available)
			_advanceButton = _statsPanel.BuildAdvanceButton(resultStatsPanelLayoutV2, _isRunEnded, RequestAdvanceFromResult);
	}

	// Right-click the component header in the Inspector to rebuild the stats panel manually.
	[ContextMenu("Rebuild Stats Panel")]
	private void RebuildStatsPanelContextMenu()
	{
		RebuildStatsPanel();
	}

#if UNITY_EDITOR
	// Live layout tuning: any Inspector edit to resultStatsPanelLayoutV2 during Play Mode
	// rebuilds the panel immediately. (Keyboard-based rebuild was dropped: Input.GetKeyDown
	// only fires while the Game view has focus, which it never has while editing the Inspector.)
	private void OnValidate()
	{
		if (!Application.isPlaying) return;
		RebuildStatsPanel();
	}
#endif
	#endregion
	#region shop phase
	private void EnteringShopPhase()
	{
		playerStatusRef.ResetToDefault();
		enemyStatusRef.ResetToDefault();

		// Reset combat-scoped value trackers so stale values do not leak into the shop phase.
		if (ValueTrackerManager.me != null)
		{
			ValueTrackerManager.me.ownerInGraveAmountRef?.ResetToDefault();
			ValueTrackerManager.me.enemyInGraveAmountRef?.ResetToDefault();
			ValueTrackerManager.me.ownerCursePowerCount?.ResetToDefault();
			ValueTrackerManager.me.enemyCursePowerCount?.ResetToDefault();
			ValueTrackerManager.me.totalPowerCountInDeckRef?.ResetToDefault();
			ValueTrackerManager.me.ownerCardCountInDeckRef?.ResetToDefault();
			ValueTrackerManager.me.enemyCardCountInDeckRef?.ResetToDefault();
			ValueTrackerManager.me.ownerCardsBuriedCountRef?.ResetToDefault();
			ValueTrackerManager.me.enemyCardsBuriedCountRef?.ResetToDefault();
			ValueTrackerManager.me.stagedOwnerRef?.ResetToDefault();
			ValueTrackerManager.me.stagedEnemyRef?.ResetToDefault();
			ValueTrackerManager.me.lastAppliedStatusEffectAmountRef?.ResetToDefault();
			ValueTrackerManager.me.creatureAttackTimesAuraOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.creatureAttackTimesAuraEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.creaturesBuriedByOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.creaturesBuriedByEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.graveCreatureAuraOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.graveCreatureAuraEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.friendlyExiledByOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.friendlyExiledByEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.curseAttackOverrideOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.curseAttackOverrideEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.bloodPactOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.bloodPactEnemyThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.riftOverrideOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.riftOverrideEnemyThisRoundRef?.ResetToDefault();
			if (ValueTrackerManager.me.lastAppliedStatusEffectRef != null)
				ValueTrackerManager.me.lastAppliedStatusEffectRef.value = ValueTrackerManager.me.lastAppliedStatusEffectRef.valueOg;
			ValueTrackerManager.me.friendlyRevivedByOwnerThisRoundRef?.ResetToDefault();
			ValueTrackerManager.me.friendlyRevivedByEnemyThisRoundRef?.ResetToDefault();
		}

		InvokeEnterShopPhaseEvent();
		// Async-PvP: top up ghost candidates for the upcoming combat session and the one after (plan §2.4)
		OpponentDeckCache.EnsureStockForSession(sessionNum.value);
		// Async-PvP: retry username registration if the player deferred the first prompt (plan: plans/plan-username-registration-panel-2026-09-04.md)
		UsernameRegistrationPanel.RaiseIfNeeded();
		
		currentGamePhaseRef.currentGamePhase = EnumStorage.GamePhase.Shop;
		PlayModeTrace.PhaseEntered(EnumStorage.GamePhase.Shop, sessionNum != null ? sessionNum.value : -1);
	}

	public void ExitingShopPhase()
	{
		// DIAG-LOG(2026-08-08): tracing why the shop Exit button may appear dead
		TestManager.Log("[ShopButton] PhaseManager.ExitingShopPhase() invoked. phase=" + (currentGamePhaseRef != null ? currentGamePhaseRef.Value().ToString() : "null"));
		// Async-PvP: stats snapshot upload retry trigger - the primary upload and the
		// staged-visit commit both fire at the combat settlement point now, so a visit
		// whose combat never finishes contributes nothing (upload gate plan)
		StatsSnapshotUploader.UploadIfDirty();
		// Async-PvP: shop exit is an outbox flush trigger (plan §2.3) - deck snapshots leave here
		UploadOutbox.Flush();
		// Async-PvP: close this visit's run-journal shop_visit record (plan §2.6)
		// hpMax is read at exit so it includes this visit's baseline/utility recompute.
		RunRecorder.CloseShopVisit(purseRef != null ? purseRef.value : 0, sessionNum.value,
			playerStatusRef != null ? playerStatusRef.hpMax : 0);
		InvokeExitShopPhaseEvent();
	}
	#endregion
	#endregion
}
