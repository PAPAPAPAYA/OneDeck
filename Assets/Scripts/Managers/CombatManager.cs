using System;
using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Managers;
using UnityEngine;

[RequireComponent(typeof(CombatInfoDisplayer))]
[RequireComponent(typeof(CombatFuncs))]
[RequireComponent(typeof(CardFactory))]
public class CombatManager : MonoBehaviour
{
	#region SINGLETON

	public static CombatManager Me;

	[Header("VISUALS")]
	[Tooltip("Optional override for ICombatVisuals. Drag a MonoBehaviour implementing ICombatVisuals here to inject a custom visual provider (e.g. NullCombatVisualsBehaviour for headless testing). If null, falls back to CombatUXManager.visuals.")]
	[SerializeField] private MonoBehaviour visualsOverride;

	/// <summary>
	/// Visual system interface. Logic layer should use this instead of CombatUXManager directly.
	/// Supports Inspector injection via visualsOverride; falls back to CombatUXManager.visuals if no override is set.
	/// </summary>
	public ICombatVisuals visuals
	{
		get
		{
			if (_visuals == null)
			{
				if (visualsOverride != null && visualsOverride is ICombatVisuals overrideVisuals)
					_visuals = overrideVisuals;
				else
					_visuals = CombatUXManager.visuals;
			}
			return _visuals;
		}
	}
	private ICombatVisuals _visuals;

	public void SetVisualsOverride(ICombatVisuals visuals)
	{
		_visuals = visuals;
	}

	private void Awake()
	{
		Me = this;
		CombatAnimationPace.ResetToBase(combatAnimationSpeedScale);
		
		if (RecorderAnimationPlayer.me == null)
		{
			var go = new GameObject("RecorderAnimationPlayer");
			go.AddComponent<RecorderAnimationPlayer>();
		}

		if (CombatPerCardStatsTracker.Me == null)
		{
			var go = new GameObject("CombatPerCardStatsTracker");
			go.AddComponent<CombatPerCardStatsTracker>();
		}

		// Ensure the L0 hard-stop budget guard exists (infinity defense,
		// plans/plan-infinity-detection-2026-09-17.md; per-round force-clear + global caps)
		if (GetComponent<CombatBudgetGuard>() == null)
		{
			gameObject.AddComponent<CombatBudgetGuard>();
		}

		// Ensure the L1 arrangement-cycle detector exists (same plan §3, 2026-09-18 ruling:
		// same-arrangement Nth sighting within one round = unbounded recursion)
		if (GetComponent<CombatArrangementCycleDetector>() == null)
		{
			gameObject.AddComponent<CombatArrangementCycleDetector>();
		}
	}

	private void OnValidate()
	{
		CombatAnimationPace.SetBaseScale(combatAnimationSpeedScale);
	}

	#endregion

	[Header("PHASE AND STATE REFS")]
	public GamePhaseSO currentGamePhaseRef;
	public EnumStorage.CombatState currentCombatState;

	[Header("PLAYER STATUS REFS")]
	public PlayerStatusSO ownerPlayerStatusRef;
	public PlayerStatusSO enemyPlayerStatusRef;

	[Header("DECK REFS")]
	public DeckSO playerDeck;
	public DeckSO enemyDeck;
	public GameObject playerDeckParent;
	public GameObject enemyDeckParent;

	[Header("START CARD")]
	public GameObject startCardPrefab;

	[Header("TRIGGER ORDER")]
	[SerializeField][Tooltip("Optional config that fixes the GameEvent trigger order of specific cardTypeIDs by reordering deck instantiation in GatherDecks. Smaller triggerOrder triggers earlier. Null = default deck-order instantiation.")]
	private CardTriggerOrderConfig cardTriggerOrderConfig;

	[Header("ZONES")]
	public List<GameObject> combinedDeckZone;
	public GameObject revealZone;

	[Header("FLOW")]
	public bool awaitingRevealConfirm = true;
	public BoolSO combatFinished;
	public int cardsRevealedThisRound;
	[Tooltip("Block player input when playing Stage/Bury animation")]
	public bool IsInputBlocked { get; private set; }
	private int _inputBlockCount = 0;
	/// <summary>Current input-block reference count. Lets hover logic exclude PopUpCard/SlotInCard
	/// blocks (tracked separately by CombatUXManager.PopUpSlotInInputBlockCount, VISUAL-FIX 2026-07-31).</summary>
	public int InputBlockCount => _inputBlockCount;

	[Header("ANIMATION LOCK")]
	[Tooltip("True while effect recorder animations are playing. Prevents RevealCards from auto-revealing next card too early.")]
	public bool isPlayingEffectAnimations;

	[Header("AUTO REVEAL")]
	[Tooltip("If true, all player confirmations inside combat phase are skipped automatically.")]
	public bool autoReveal;

	[Header("GLOBAL ANIMATION SPEED")]
	[Tooltip("Global speed scale for all Combat-phase card animations. 1 = normal, 2 = double speed.")]
	[SerializeField] private float combatAnimationSpeedScale = 1f;

	/// <summary>
	/// TestManager push point: assigns the serialized value and applies it to the global
	/// CombatAnimationSpeed static immediately, so a runtime push takes effect without an
	/// Inspector edit (Awake/OnValidate remain the legacy writers).
	/// </summary>
	public float CombatAnimationSpeedScale
	{
		get => combatAnimationSpeedScale;
		set
		{
			combatAnimationSpeedScale = value;
			CombatAnimationPace.SetBaseScale(value);
		}
	}

	/// <summary>
	/// Request to block player input. Uses reference counting to handle concurrent animations.
	/// </summary>
	public void BlockInput(object requester)
	{
		_inputBlockCount++;
		IsInputBlocked = true;
	}

	/// <summary>
	/// Request to unblock player input. Reference count must reach zero before input is restored.
	/// </summary>
	public void UnblockInput(object requester)
	{
		_inputBlockCount = Mathf.Max(0, _inputBlockCount - 1);
		if (_inputBlockCount <= 0)
			IsInputBlocked = false;
	}

	/// <summary>
	/// Force reset input block state. Called on combat enter/exit.
	/// </summary>
	public void ResetInputBlock()
	{
		_inputBlockCount = 0;
		IsInputBlocked = false;
		// Keep the popup/slot-in block sub-count in sync (VISUAL-FIX 2026-07-31); without this a
		// stale sub-count could mask real input blocks when the hover gate subtracts it.
		CombatUXManager.me?.ResetPopUpSlotInInputBlockCount();
	}

	[Header("SUPPLEMENT COMPONENTS")]
	private CombatFuncs _combatFuncs;

	[Header("OVERTIME")]
	public IntSO roundNumRef;

	/// <summary>Round count of the last finished combat, captured in ExitCombat before roundNumRef resets (Result screen display).</summary>
	[HideInInspector] public int roundsLastCombat;
	/// <summary>Total reveals of the last finished combat, captured in ExitCombat before totalCardsRevealed resets (draw plan Step 1b; run_combats.reveals).</summary>
	[HideInInspector] public int revealsLastCombat;
	/// <summary>Seed the last combat ran with, captured where GatherDecks computes it (draw plan Step 1b; run_combats.combat_seed, full int32 — Rng.StableHash is signed).</summary>
	[HideInInspector] public int lastCombatSeed;
	/// <summary>The last combat's forced-conclusion record, copied from the guard latch in ExitCombat before ResetState clears it (draw plan Step 1b). Null when the combat ended by HP.</summary>
	public BudgetCapConclusion lastCombatConclusion;
	public int overtimeRoundThreshold;
	public GameObject cardToAddWhenOvertime;
	[Tooltip("Add this amount of fatigue to both players")]
	public int fatigueAmount;
	
	[Header("FATIGUE BY REVEAL COUNT")]
	[Tooltip("Fatigue trigger threshold based on total cards revealed (0 means disabled)")]
	public int fatigueRevealThreshold;
	[Tooltip("Total cards revealed count")]
	public int totalCardsRevealed;

	[Header("STATUS EFFECT EVENT")]
	[Tooltip("Tracks the last card that received any status effect for reaction effects")]
	public CardScript lastCardGotStatusEffect;

	[Header("POWER EVENT")]
	[Tooltip("Tracks the last card that received Power status effect for reaction effects")]
	public CardScript lastCardGotPower;

	[Header("ATTACK ATTRIBUTE EVENT")]
	[Tooltip("Tracks the last card that gained permanent attack for reaction effects (attack-attribute redesign)")]
	public CardScript lastCardGainedAttack;
	[Tooltip("Amount of attack gained by lastCardGainedAttack in the most recent gain (for amplify reactions)")]
	public int lastAttackGainedAmount;
	[Tooltip("Tracks the last card that performed an attack action (set once per action, not per segment; self-attacks included)")]
	public CardScript lastCardAttacked;

	[Header("BURY EVENT")]
	[Tooltip("Tracks the last card buried (set per buried card right before the bury events raise; DEATHBED_GRANT reads it for the buried-creature attack reaction)")]
	public CardScript lastCardBuried;

	[Header("REVIVE EVENT")]
	[Tooltip("Tracks the last card revived (set by ReviveEffect right before the awaken events raise; RELIC_DEATH_KNELL and GRAVE_ROBBER read it)")]
	public CardScript lastCardRevived;

	[Header("EXILE EVENT")]
	[Tooltip("Tracks the last card exiled (set by ExileEffect right before the friendly-exile events raise; EXILE_BERSERKER batch guard reads it)")]
	public CardScript lastCardExiled;

	[Header("SHUFFLE EVENT TIMING")]
	[Tooltip("Delay afterShuffle event until the first card is revealed after shuffle")]
	private bool _raiseAfterShuffleOnNextReveal;
	private bool _pendingRoundBoundaryAfterShuffle;

	#region Enter and exit funcs

	public void EnterCombat()
	{
		currentCombatState = EnumStorage.CombatState.GatherDeckLists;
		combatFinished.value = false;
		_pendingRoundBoundaryAfterShuffle = false;
		CombatAnimationPace.ResetToBase(combatAnimationSpeedScale);
		ResetInputBlock();
	}

	public void ExitCombat()
	{
		ResetInputBlock();
		_pendingRoundBoundaryAfterShuffle = false;
		
		visuals?.StopAllAnimations();
		
		CombatInfoDisplayer.me?.ClearHpDisplayLocks();
		foreach (var cardInstance in combinedDeckZone)
		{
			Destroy(cardInstance);
		}

		combinedDeckZone.Clear();
		Destroy(revealZone);
		revealZone = null;
		
		var startCard = FindStartCardInstance();
		if (startCard != null)
			Destroy(startCard);
		
		// clean up tracking stats (capture the finished combat's round count for the Result screen first)
		roundsLastCombat = roundNumRef.value;
		// Draw plan Step 1b: copy the conclusion + reveal facts out of the guard BEFORE ResetState
		// clears the latch, so PhaseManager's post-exit ReportMatchResult/RecordCombatEnd still
		// read them (the scene binds onExitCombatPhase to this method).
		revealsLastCombat = totalCardsRevealed;
		lastCombatConclusion = CombatBudgetGuard.Me != null ? CombatBudgetGuard.Me.Conclusion : null;
		roundNumRef.value = 0;
		CombatAnimationPace.ResetToBase(combatAnimationSpeedScale);
		cardsRevealedThisRound = 0;
		totalCardsRevealed = 0;
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.ResetGenerationGuards();
		EffectChainManager.Me.chainNumber = 0;
		if (CombatBudgetGuard.Me != null) CombatBudgetGuard.Me.ResetState();
		if (CombatArrangementCycleDetector.Me != null) CombatArrangementCycleDetector.Me.ResetState();
		
		if (EffectChainManager.Me != null)
		{
			for (int i = EffectChainManager.Me.transform.childCount - 1; i >= 0; i--)
			{
				var child = EffectChainManager.Me.transform.GetChild(i).gameObject;
				if (child.GetComponent<EffectRecorder>() != null)
				{
					Destroy(child);
				}
			}
			EffectChainManager.Me.closedEffectRecorders.Clear();
		}
	}

	#endregion

	private void OnEnable()
	{
		_combatFuncs = GetComponent<CombatFuncs>();
	}

	private void Update()
	{
		if (currentGamePhaseRef.Value() != EnumStorage.GamePhase.Combat) return;
		if (GamePause.GameplayBlocked) return;
		if (_pendingRoundBoundaryAfterShuffle)
		{
			_pendingRoundBoundaryAfterShuffle = false;
			ExecuteRoundBoundaryAfterShuffle();
			return;
		}
		CheckDebugOvertimeShortcut();
		switch (currentCombatState)
		{
			case EnumStorage.CombatState.GatherDeckLists:
				GatherDecks();
				break;
			case EnumStorage.CombatState.Reveal:
				RevealCards();
				break;
		}
	}

	public void GatherDecks()
	{
		combinedDeckZone.Clear();

		// Deterministic combat RNG: non-zero override seed wins (bug reproduction), otherwise
		// the combat seed derives from the run seed + session number. Deck/Target re-seed here
		// every combat; Shop is per-visit (Rng.InitShop from ShopManager.EnterShop, 2026-12-06),
		// so a shop never replays the previous visit's stream
		// (plans/plan-deterministic-rng-seed-2026-09-12.md).
		int sessionNum = TestWriteRead.DeckSaver.Me != null && TestWriteRead.DeckSaver.Me.sessionNumber != null ? TestWriteRead.DeckSaver.Me.sessionNumber.value : 0;
		int overrideSeed = TestManager.Me != null ? TestManager.Me.overrideCombatSeed : 0;
		int combatSeed = overrideSeed != 0 ? overrideSeed : Rng.ComputeCombatSeed(sessionNum);
		lastCombatSeed = combatSeed;
		Rng.InitCombat(combatSeed);
		PlayModeTrace.CombatStarted(sessionNum, combatSeed, overrideSeed != 0,
			playerDeck != null ? playerDeck.name : null,
			playerDeck != null && playerDeck.deck != null ? playerDeck.deck.Count : 0,
			enemyDeck != null ? enemyDeck.name : null,
			enemyDeck != null && enemyDeck.deck != null ? enemyDeck.deck.Count : 0,
			Rng.RunSeed);
		DeterminismTracker.BeginCombat(combatSeed, sessionNum,
			playerDeck != null ? playerDeck.name : "null",
			enemyDeck != null ? enemyDeck.name : "null");
		TestManager.Log("[Seed] combat=" + sessionNum + " seed=" + combatSeed + (overrideSeed != 0 ? " (override)" : "")
			+ " playerDeck=" + (playerDeck != null ? playerDeck.name : "null")
			+ " enemyDeck=" + (enemyDeck != null ? enemyDeck.name : "null"));

		var factory = CardFactory.me;
		if (factory == null)
		{
			return;
		}

		InstantiateDeckSide(factory, playerDeck.deck, ownerPlayerStatusRef, enemyPlayerStatusRef, playerDeckParent.transform);
		InstantiateDeckSide(factory, enemyDeck.deck, enemyPlayerStatusRef, ownerPlayerStatusRef, enemyDeckParent.transform);

		var startCardInstance = factory.CreateStartCard(startCardPrefab, playerDeckParent.transform);
		if (startCardInstance != null)
			combinedDeckZone.Add(startCardInstance);

		// VISUAL-FIX(2026-09-11): round-start effects fired pre-shuffle at combat start
		//   Cause:    GatherDecks raised beforeRoundStart right after assembling the deck, but the
		//             opening shuffle only runs when the revealed Start Card's effect executes —
		//             every later round raises the same event in HandleNewRoundStart AFTER the
		//             shuffle completes. RELIC_WHITE_BANNER therefore staged pre-shuffle (its staged
		//             card got shuffled away immediately) and all beforeRoundStart listeners
		//             (WHITE_BANNER / RELIC_TRAINER / RIFT_HATCHERY) fired twice at combat start.
		//   Fix:      Remove the GatherDecks raise; the first round start is the post-shuffle
		//             HandleNewRoundStart, identical to every later round.
		//   Affects:  CombatManager.GatherDecks
		//   Regress:  Enter combat with WHITE_BANNER / RELIC_TRAINER / RIFT_HATCHERY in the deck:
		//             no trigger before the opening shuffle; each fires exactly once after it.
		//   Related:  round-start recorder flush in RevealCards (same date).

		// Record deck snapshots (for win rate stats) - query directly from decks, no need to wait for instantiation.
		// Skipped during the tutorial combat so the tutorial deck does not leak into win-rate records.
		if (!TutorialManager.IsTutorialActive)
		{
			TestWriteRead.CardWinRateTracker.Me?.RecordPlayerDeckSnapshot(playerDeck.deck);
			TestWriteRead.CardWinRateTracker.Me?.RecordEnemyDeckSnapshot(enemyDeck.deck);
		}

		CombatPerCardStatsTracker.Me?.BeginSession();
		CombatPerCardStatsTracker.Me?.RegisterDeckComposition(combinedDeckZone);

		currentCombatState = EnumStorage.CombatState.Reveal;
	}

	// Instantiates one side's deck. Instantiation sequence follows cardTriggerOrderConfig
	// (GameEvent listeners register on instantiate and Raise iterates backwards, so later
	// instantiation triggers earlier), while combinedDeckZone keeps the original deck order.
	private void InstantiateDeckSide(CardFactory factory, List<GameObject> deck, PlayerStatusSO ownerStatus,
		PlayerStatusSO theirStatus, Transform parent)
	{
		int[] instantiationOrder = CardTriggerOrderManager.BuildInstantiationOrder(deck, cardTriggerOrderConfig);
		var instances = new GameObject[deck.Count];
		foreach (var deckIndex in instantiationOrder)
		{
			var card = deck[deckIndex];
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript != null && !cardScript.physicalDeckCard) continue;

			instances[deckIndex] = factory.CreateLogicalCard(card, ownerStatus, theirStatus, parent);
		}

		foreach (var instance in instances)
		{
			if (instance != null)
				combinedDeckZone.Add(instance);
		}
	}

	private void CheckDebugOvertimeShortcut()
	{
		// Test shortcut: Ctrl+Shift+O during Combat phase triggers overtime fatigue immediately.
		// Only fires when input is not blocked (i.e. no animation playback / confirm pending).
		if (!Input.GetKeyDown(KeyCode.O)) return;
		if (!Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl)) return;
		if (!Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift)) return;
		if (IsInputBlocked || isPlayingEffectAnimations) return;

		AddFatigueCards();
	}

	public void CheckFatigueNAddFatigue()
	{
		// Fatigue check based on round number (called before Start Card shuffle)
		if (roundNumRef.value <= overtimeRoundThreshold) return;
		
		AddFatigueCards();
	}
	
	private void CheckFatigueByRevealCount()
	{
		if (fatigueRevealThreshold <= 0) return;
		if (totalCardsRevealed < fatigueRevealThreshold) return;
		if (totalCardsRevealed != fatigueRevealThreshold) return;
		
		AddFatigueCards();
	}
	
	private void AddFatigueCards()
	{
		// VISUAL-FIX(2026-06-21): Overtime fatigue cards now play popup + slot-in animation
		//   Cause:    AddFatigueCards inserted cards directly into combinedDeckZone without capturing
		//             animation requests, so fatigue cards appeared instantly instead of flying in.
		//   Fix:      Capture MoveToPopUpPosition + SlotIn AnimationRequests into the current
		//             EffectRecorder (Start Card Shuffle recorder) so RecorderAnimationPlayer
		//             plays them with the same timing as AddTempCard.
		//   Affects:  CombatManager.AddFatigueCards, StartCardShuffleEffect, RecorderAnimationPlayer
		//   Regress:  Enter Overtime (round > overtimeRoundThreshold). Verify fatigue cards fly
		//             from popup position into the deck before the Start Card shuffle animation.
		//   Related:  Plan discussed 2026-06-21
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;

		for (var i = 0; i < fatigueAmount; i++)
		{
			var newCard = _combatFuncs.AddCardInTheMiddleOfCombat(cardToAddWhenOvertime, true);
			CaptureFatigueCardAnimation(newCard, recorder);
		}

		for (var i = 0; i < fatigueAmount; i++)
		{
			var newCard = _combatFuncs.AddCardInTheMiddleOfCombat(cardToAddWhenOvertime, false);
			CaptureFatigueCardAnimation(newCard, recorder);
		}
	}

	private void CaptureFatigueCardAnimation(GameObject card, EffectRecorder recorder)
	{
		if (card == null || recorder == null) return;

		int deckIndex = combinedDeckZone.IndexOf(card);
		if (deckIndex < 0) deckIndex = 0;

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.MoveToPopUpPosition,
			targetCard = card,
			targetIndex = deckIndex
		});
		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.SlotIn,
			targetCard = card
		});
	}


	public void SetRaiseAfterShuffleOnNextReveal(bool value) => _raiseAfterShuffleOnNextReveal = value;
	public void ResetShuffleTrackersPublic() => ResetShuffleTrackers();

	private void ResetShuffleTrackers()
	{
		if (ValueTrackerManager.me == null) return;
		if (ValueTrackerManager.me.ownerCardsBuriedCountRef != null)
			ValueTrackerManager.me.ownerCardsBuriedCountRef.value = 0;
		if (ValueTrackerManager.me.enemyCardsBuriedCountRef != null)
			ValueTrackerManager.me.enemyCardsBuriedCountRef.value = 0;
		if (ValueTrackerManager.me.stagedOwnerRef != null)
			ValueTrackerManager.me.stagedOwnerRef.value = 0;
		if (ValueTrackerManager.me.stagedEnemyRef != null)
			ValueTrackerManager.me.stagedEnemyRef.value = 0;
	}

	public int GetCurrentDeckSize()
	{
		return combinedDeckZone.Count;
	}

	/// <summary>
	/// Check if card should be skipped by effects (Start Card and other neutral cards)
	/// Unified entry point for easy extension of other neutral card types
	/// </summary>
	public static bool ShouldSkipEffectProcessing(CardScript card)
	{
		if (card == null) return true;
		return card.IsNeutralCard;
	}

	/// <summary>
	/// Find Start Card instance in combinedDeckZone (or revealZone) by isStartCard flag.
	/// </summary>
	public GameObject FindStartCardInstance()
	{
		if (revealZone != null)
		{
			var cs = revealZone.GetComponent<CardScript>();
			if (cs != null && cs.isStartCard)
				return revealZone;
		}
		foreach (var card in combinedDeckZone)
		{
			if (card == null) continue;
			var cs = card.GetComponent<CardScript>();
			if (cs != null && cs.isStartCard)
				return card;
		}
		return null;
	}

	#region Throne Zone (Start Card 前 N 张)

	/// <summary>
	/// Index of the Start Card in combinedDeckZone (-1 when absent). The throne zone is the
	/// N cards directly above it: indices startCardIndex+1 .. startCardIndex+N — the deck
	/// tail revealed last, the late-game scheduling zone .
	/// </summary>
	public int GetStartCardIndex()
	{
		var startCard = FindStartCardInstance();
		if (startCard == null) return -1;
		return combinedDeckZone.IndexOf(startCard);
	}

	public List<GameObject> GetThroneZoneCards(int count)
	{
		var result = new List<GameObject>();
		int startCardIndex = GetStartCardIndex();
		if (startCardIndex < 0 || count <= 0) return result;
		for (int i = startCardIndex + 1; i < combinedDeckZone.Count && result.Count < count; i++)
		{
			result.Add(combinedDeckZone[i]);
		}
		return result;
	}

	public bool IsCardInThroneZone(GameObject card, int count)
	{
		if (card == null) return false;
		return GetThroneZoneCards(count).Contains(card);
	}

	/// <summary>
	/// Move a card into the throne zone: insert it directly above the Start Card
	/// (index startCardIndex + 1). No-op when the card is already in place or the
	/// Start Card is absent. Logical move only — animation is the caller's concern.
	/// </summary>
	public void MoveCardToThroneZone(GameObject card)
	{
		if (card == null) return;
		int startCardIndex = GetStartCardIndex();
		if (startCardIndex < 0) return;

		int insertIndex = startCardIndex + 1;
		int currentIndex = combinedDeckZone.IndexOf(card);
		if (currentIndex == insertIndex) return; // already in place

		combinedDeckZone.Remove(card);
		// Removal shifts the insert position down by 1 when the card sat below it.
		if (currentIndex >= 0 && currentIndex < insertIndex)
		{
			insertIndex--;
		}
		combinedDeckZone.Insert(Mathf.Clamp(insertIndex, 0, combinedDeckZone.Count), card);
	}

	#endregion

	/// <summary>Get the count of cards that actually participate in effect calculation in the deck (excluding Start Card).</summary>
	public int GetEffectiveDeckSize()
	{
		int count = 0;
		foreach (var card in combinedDeckZone)
		{
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript != null && !cardScript.IsNeutralCard)
			{
				count++;
			}
		}
		return count;
	}

	public void ResetCardsRevealedCount()
	{
		cardsRevealedThisRound = 0;
	}

	private System.Collections.IEnumerator WaitForAttackAnimationsBeforeNextReveal()
	{
		while (visuals != null && visuals.HasPendingAnimations())
		{
			yield return null;
		}
	}

	private System.Collections.IEnumerator PlayRecorderAnimationsAndWait()
	{
		while (GamePause.GameplayBlocked) yield return null;
		isPlayingEffectAnimations = true;
		TestManager.Log("[CombatManager] PlayRecorderAnimationsAndWait STARTED");

		while (AnimationStateTracker.me != null && AnimationStateTracker.me.HasActiveBatch)
		{
			if (this == null || gameObject == null)
			{
				TestManager.Log("[CombatManager] PlayRecorderAnimationsAndWait aborted during HasActiveBatch wait: object destroyed.");
				yield break;
			}
			TestManager.Log("[CombatManager] PlayRecorderAnimationsAndWait waiting for HasActiveBatch. Pending=" + AnimationStateTracker.me.PendingAnimations);
			yield return null;
		}

		// Extra guard: abort if this instance or the combat phase is no longer valid.
		if (this == null || gameObject == null || currentGamePhaseRef.Value() != EnumStorage.GamePhase.Combat)
		{
			TestManager.Log("[CombatManager] PlayRecorderAnimationsAndWait aborted after wait: object destroyed or not in Combat phase.");
			isPlayingEffectAnimations = false;
			yield break;
		}

		// If pause opened while the previous batch was finishing, hold the next playback
		// segment (and its newly picked speed) until the player resumes.
		while (GamePause.GameplayBlocked) yield return null;
		CombatAnimationPace.CommitUserSpeedPreference();

		// 2. Close the chain (playback boundary = chain-generation boundary: guards/depth reset here)
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.ResetGenerationGuards();

		try
		{
			if (RecorderAnimationPlayer.me != null)
			{
				var roots = new List<GameObject>();
				if (EffectChainManager.Me != null && EffectChainManager.Me.closedEffectRecorders != null)
				{
					foreach (var rec in EffectChainManager.Me.closedEffectRecorders)
					{
						if (rec == null) continue;
						var recorder = rec.GetComponent<EffectRecorder>();
						bool isRoot = rec.transform.parent == EffectChainManager.Me.transform;
						TestManager.Log("[CombatManager] Collecting recorder chainID=" + (recorder != null ? recorder.chainID.ToString() : "null")
							+ " card=" + (recorder != null && recorder.cardObject != null ? recorder.cardObject.name : "null")
							+ " animationPlayed=" + (recorder != null ? recorder.animationPlayed.ToString() : "null")
							+ " isRoot=" + isRoot
							+ " reqCount=" + (recorder != null ? recorder.animationRequests.Count.ToString() : "null"));
						if (recorder != null && !recorder.animationPlayed && rec.transform.parent == EffectChainManager.Me.transform)
						{
							roots.Add(rec);
						}
					}
				}

				if (roots.Count > 0)
				{
					TestManager.Log("[CombatManager] Playing " + roots.Count + " root recorder(s).");
					yield return RecorderAnimationPlayer.me.PlayRecordersCoroutine(roots);
				}
				else
				{
					TestManager.Log("[CombatManager] No root recorders to play.");
				}
			}
		}
		finally
		{
			TestManager.Log("[CombatManager] PlayRecorderAnimationsAndWait finally block.");
			// Mark all recorders in closedEffectRecorders as played to prevent replay on exception
			if (EffectChainManager.Me != null && EffectChainManager.Me.closedEffectRecorders != null)
			{
				foreach (var recObj in EffectChainManager.Me.closedEffectRecorders)
				{
					if (recObj == null) continue;
					var recorder = recObj.GetComponent<EffectRecorder>();
					if (recorder != null)
					{
						TestManager.Log("[CombatManager] finally marking animationPlayed=true for chainID=" + recorder.chainID + " card=" + (recorder.cardObject != null ? recorder.cardObject.name : "null"));
						recorder.animationPlayed = true;
					}
				}
			}

			ResetInputBlock();
			// NOTE: isPlayingEffectAnimations is reset AFTER UpdateAllPhysicalCardTargets below
		}

		if (this == null || gameObject == null || currentGamePhaseRef.Value() != EnumStorage.GamePhase.Combat)
		{
			TestManager.Log("[CombatManager] PlayRecorderAnimationsAndWait aborted before final layout: object destroyed or not in Combat phase.");
			isPlayingEffectAnimations = false;
			yield break;
		}

		yield return WaitForAttackAnimationsBeforeNextReveal();

		if (visuals != null)
		{
			visuals.UpdateAllPhysicalCardTargets();
		}

		isPlayingEffectAnimations = false;

		TestManager.Log("[CombatManager] PlayRecorderAnimationsAndWait COMPLETE");
		if (visuals != null)
		{
			string deckList = "";
			var ux = visuals as CombatUXManager;
			if (ux != null)
			{
				for (int i = 0; i < ux.physicalCardsInDeck.Count; i++)
				{
					var card = ux.physicalCardsInDeck[i];
					deckList += "[" + i + "]" + card.name + " pos=" + card.transform.position + " ";
				}
			}
		}
	}

	/// <summary>
	/// Test seam: when set, the auto-play enumerator is captured in <see cref="pendingRecorderAutoPlay"/>
	/// instead of being started as a coroutine, so EditMode tests can drive it frame-by-frame themselves
	/// (StartCoroutine is not pumped reliably in headless EditMode runs).
	/// </summary>
	public bool captureRecorderAutoPlayForTesting;
	public System.Collections.IEnumerator pendingRecorderAutoPlay;

	/// <summary>
	/// Test seam: when set, the Start Card pre-shuffle reveal boundary enumerator is captured in
	/// <see cref="pendingStartCardRevealRoutine"/> instead of being started as a coroutine, so EditMode
	/// tests can drive it themselves (StartCoroutine is not pumped reliably in headless EditMode runs).
	/// </summary>
	public bool captureStartCardRevealRoutineForTesting;
	public System.Collections.IEnumerator pendingStartCardRevealRoutine;

	private void StartRecorderAutoPlay()
	{
		if (GamePause.GameplayBlocked) return;
		var e = PlayRecorderAnimationsAndWait();
		if (captureRecorderAutoPlayForTesting)
		{
			e.MoveNext(); // run synchronously up to the first yield, same as StartCoroutine
			pendingRecorderAutoPlay = e;
		}
		else
		{
			StartCoroutine(e);
		}
	}

	private System.Collections.IEnumerator InvokeRevealMoveCallbackAfterPause(Action callback)
	{
		while (GamePause.GameplayBlocked) yield return null;
		if (combatFinished != null && combatFinished.value) yield break;
		callback?.Invoke();
	}

	private void RevealCards()
	{
		if (combatFinished.value || GamePause.GameplayBlocked) return;
		if (IsInputBlocked) return;

		if (visuals != null && visuals.IsPlayingAttackAnimation())
		{
			return;
		}

		// L0 forced-conclusion retry (draw plan Step 1c): the guard latch drives settlement
		// instead of the play-mode-only call in NotifyReveal, so a trip that landed while effect
		// animations were still playing (the automatic round-start reveal, draw plan §2.2) or
		// without a player click settles on the next RevealCards tick. The forced path is
		// idempotent (combatFinished early return), so a repeat call is safe.
		if (!combatFinished.value && !isPlayingEffectAnimations
			&& CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.ConclusionTripped)
		{
			string reason = CombatBudgetGuard.Me.Conclusion != null
				? "[CombatManager] budget cap latch retry: " + CombatBudgetGuard.Me.Conclusion.DescribeReason()
				: "[CombatManager] budget cap latch retry (conclusion record lost)";
			ForceConcludeCombat(reason);
			return;
		}

		// Rev.4 ruling 【2】: once a global cap is latched and animations are still playing, no new
		// card is revealed and afterShuffle must not fire — wait for the next unlatched-animation tick.
		if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.ConclusionTripped) return;

		if (revealZone == null && cardsRevealedThisRound == 0)
		{
			if (isPlayingEffectAnimations)
			{
				return;
			}

			// VISUAL-FIX(2026-09-11): round-start stage animation yanked the already-revealed card back to the deck front
			//   Cause:    HandleNewRoundStart raises beforeRoundStart inside the shuffle's onComplete, so
			//             round-start stage effects (RELIC_WHITE_BANNER) captured their MoveToTopPopUpBatch
			//             while nothing flushed the recorders; playback only happened at the post-reveal
			//             afterShuffle autoplay — after the staged top card had already flown to the reveal
			//             zone. The deferred stage re-inserted the reveal-zone physical into
			//             physicalCardsInDeck (physicalCardInRevealZone left set), and the follow-up
			//             MoveRevealedCardToIndex blind Insert duplicated the entry, whose higher index
			//             then won UpdateAllPhysicalCardTargets and parked the card at the deck front
			//             for the rest of the round.
			//   Fix:      With round-start recorders still open, flush them first (instantiate physicals,
			//             play the stage arc while the staged card is still in the deck), then re-enter
			//             RevealCards to reveal normally.
			//   Affects:  CombatManager.RevealCards round-start path, RoundStartFlushThenRevealRoutine
			//   Regress:  WHITE_BANNER deck: trigger the opening shuffle; the banner's stage animation
			//             completes before the staged creature is revealed, and the creature returns to
			//             its bottom slot — no physical card stays parked at the deck front.
			//   Related:  GatherDecks beforeRoundStart removal (same date); CombatUXManager
			//             MoveRevealedCardToIndex / ApplyAnimationResult double-tracking hardening.
			if (EffectChainManager.Me != null && EffectChainManager.Me.openedEffectRecorders.Count > 0)
			{
				StartCoroutine(RoundStartFlushThenRevealRoutine());
				return;
			}

			visuals.InstantiateAllPhysicalCards();
			
			if (combinedDeckZone.Count > 0)
			{
				// If afterShuffle is pending, wait for reveal-zone movement to finish before raising it.
				// This prevents BOOSTER's emphasize/Stage animation from starting while the card is still
				// mid-flight from the deck to the reveal zone.
				if (_raiseAfterShuffleOnNextReveal)
				{
					isPlayingEffectAnimations = true;
					RevealNextCard(() =>
					{
						if (combatFinished.value || (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.ConclusionTripped))
						{
							isPlayingEffectAnimations = false;
							return;
						}
						_raiseAfterShuffleOnNextReveal = false;
						GameEventStorage.me.afterShuffle.Raise();
						
						// VISUAL-FIX(2026-06-09): afterShuffle effect animations now play immediately via EffectRecorder flow
						//   Cause:    afterShuffle was raised synchronously in Round Start path but PlayRecorderAnimationsAndWait
						//             was never called, so captured animations sat unplayed until next player click.
						//   Affects:  CombatManager.RevealCards Round Start path, EffectChainManager, RecorderAnimationPlayer
						//   Regress:  Start Card shuffle → reveal BOOSTER (afterShuffle→Stage); verify Stage animation plays
						//             automatically without requiring a player click.
						//   Related:  PRD prd-aftershuffle-reveal-timing-fix-2026-06-08.md
						//
						// VISUAL-FIX(2026-06-09): BOOSTER overlaps deck cards because afterShuffle starts before reveal-zone move finishes
						//   Cause:    RevealNextCard starts a 0.3s DOTween to reveal zone, but afterShuffle.Raise fired immediately,
						//             so BOOSTER's emphasize + Stage animations started while BOOSTER was mid-flight.
						//   Fix:      RevealNextCard now accepts an onComplete callback via ICombatVisuals.MoveCardToRevealZone.
						//             Round Start path waits for the movement to finish before raising afterShuffle.
						//   Affects:  ICombatVisuals, CombatUXManager, CardPhysObjScript, CombatManager
						//   Regress:  Start Card shuffle → reveal BOOSTER; verify BOOSTER fully reaches reveal zone before
						//             emphasize/Stage animation starts and ends at the correct reveal-zone position.
						StartRecorderAutoPlay();
					});
				}
				else
				{
					RevealNextCard();
				}
				awaitingRevealConfirm = false;
			}
			else if (_raiseAfterShuffleOnNextReveal)
			{
				_raiseAfterShuffleOnNextReveal = false;
				GameEventStorage.me.afterShuffle.Raise();
				StartRecorderAutoPlay();
			}

			return;
		}

		if (awaitingRevealConfirm)
		{
			if (isPlayingEffectAnimations)
			{
				return;
			}

			if (revealZone == null && combinedDeckZone.Count > 0)
			{
				RevealNextCard();
				if (combatFinished.value || (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.ConclusionTripped)) return;
				awaitingRevealConfirm = false;

				// 3. Trigger delayed afterShuffle event if pending
				// Moved here from RevealNextCard to ensure Start Card coroutine finishes first
				if (_raiseAfterShuffleOnNextReveal)
				{
					_raiseAfterShuffleOnNextReveal = false;
					GameEventStorage.me.afterShuffle.Raise();
				}

				EffectChainManager.Me.CloseOpenedChain();
				EffectChainManager.Me.ResetGenerationGuards();
				if (CombatArrangementCycleDetector.Me != null) CombatArrangementCycleDetector.Me.NotifyRevealBoundary();
				return;
			}

			if (ownerPlayerStatusRef.hp <= 0 || enemyPlayerStatusRef.hp <= 0)
			{
				HandleCombatFinished();
				return;
			}

			visuals.InstantiateAllPhysicalCards();
			if (!ShouldAutoConfirm()) return;

			PutRevealedCardToBottom();

			if (combinedDeckZone.Count > 0)
			{
				RevealNextCard();
				awaitingRevealConfirm = false;
			}

			// 3. Trigger delayed afterShuffle event if pending
			// Moved here from RevealNextCard to ensure Start Card coroutine finishes first
			if (_raiseAfterShuffleOnNextReveal)
			{
				_raiseAfterShuffleOnNextReveal = false;
				GameEventStorage.me.afterShuffle.Raise();
			}

			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			if (CombatArrangementCycleDetector.Me != null) CombatArrangementCycleDetector.Me.NotifyRevealBoundary();
		}
		// ========== Phase 2: Wait to trigger current card effect ==========
		else
		{
			// VISUAL-FIX(2026-06-09): Prevent player from triggering next effect while afterShuffle animations play
			//   Cause:    Round Start path now calls PlayRecorderAnimationsAndWait after afterShuffle.Raise.
			//             Without this guard, a player click could start a second coroutine and race CloseOpenedChain.
			//   Affects:  CombatManager.RevealCards Phase 2
			//   Regress:  Start Card shuffle → reveal BOOSTER (afterShuffle→Stage); spam-click during Stage animation.
			//             Verify no duplicate effect trigger or chain corruption.
			//   Related:  PRD prd-aftershuffle-reveal-timing-fix-2026-06-08.md
			// Guard: don't trigger effect while recorder animations are playing
			if (isPlayingEffectAnimations)
			{
				return;
			}

			if (revealZone == null)
			{
				awaitingRevealConfirm = true;
				return;
			}

			if (!ShouldAutoConfirm()) return;

			if (IsRevealedCardStartCard())
			{
				// Start Card does NOT trigger onMeRevealed/onAnyCardRevealed/onHostileCardRevealed.
				// It goes through CostNEffectContainer to create an EffectRecorder,
				// but skips the normal reveal-event broadcast.
				var container = revealZone.GetComponentInChildren<CostNEffectContainer>();
				container?.InvokeEffectEvent();
			}
			else
			{
				TriggerRevealedCardEffect();
			}
			
			awaitingRevealConfirm = true;

			
			StartRecorderAutoPlay();
		}
	}

	/// <summary>
	/// VISUAL-FIX(2026-09-11) helper: flush the recorders captured by round-start effects
	/// (HandleNewRoundStart raises beforeRoundStart inside the shuffle's onComplete) while
	/// the staged card is still in the deck, then re-enter RevealCards so the reveal only
	/// starts after the stage arc has played. Nested yield keeps the wait inside one
	/// coroutine chain so input stays blocked until playback completes.
	/// </summary>
	private System.Collections.IEnumerator RoundStartFlushThenRevealRoutine()
	{
		visuals.InstantiateAllPhysicalCards();
		yield return PlayRecorderAnimationsAndWait();
		// A pause can open during playback. Keep the gameplay gate closed while this
		// coroutine owns the round-start continuation so Update cannot start another one
		// before the coroutine resumes.
		if (GamePause.GameplayBlocked)
		{
			isPlayingEffectAnimations = true;
			while (GamePause.GameplayBlocked) yield return null;
			isPlayingEffectAnimations = false;
		}
		if (combatFinished.value || (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.ConclusionTripped))
		{
			isPlayingEffectAnimations = false;
			yield break;
		}
		RevealCards();
	}


	private void RevealNextCard(Action onMoveToRevealZoneComplete = null)
	{
		if (combatFinished.value || GamePause.GameplayBlocked) return;
		// Round-end pre-shuffle boundary: when the start card is the next reveal, fire
		// beforeStartCardReveal first so armed effects (FINAL_ESCORT grave revive) can land
		// cards on the deck top; flush their animations, then reveal whatever is on top now
		// (the revived creature, or the start card when nothing came up).
		if (IsStartCardOnDeckTop())
		{
			var routine = RevealAfterBeforeStartCardRevealRoutine(onMoveToRevealZoneComplete);
			if (captureStartCardRevealRoutineForTesting)
			{
				routine.MoveNext(); // run synchronously up to the first yield, same as StartCoroutine
				pendingStartCardRevealRoutine = routine;
			}
			else
			{
				StartCoroutine(routine);
			}
			return;
		}
		RevealNextCardCore(onMoveToRevealZoneComplete);
	}

	private bool IsStartCardOnDeckTop()
	{
		if (combinedDeckZone == null || combinedDeckZone.Count == 0) return false;
		var topScript = combinedDeckZone[^1].GetComponent<CardScript>();
		return topScript != null && topScript.isStartCard;
	}

	private System.Collections.IEnumerator RevealAfterBeforeStartCardRevealRoutine(Action onMoveToRevealZoneComplete)
	{
		if (combatFinished.value) yield break;
		GameEventStorage.me?.beforeStartCardReveal?.Raise();
		// The raise ran the logic phase (AnimationRequests captured); flush the recorder
		// animations before continuing so the revived creature is settled on the deck top.
		yield return PlayRecorderAnimationsAndWait();
		// beforeStartCardReveal has already fired. Hold Update off until this coroutine
		// resumes, otherwise the same boundary would fire a second time after unpausing.
		if (GamePause.GameplayBlocked)
		{
			isPlayingEffectAnimations = true;
			while (GamePause.GameplayBlocked) yield return null;
			isPlayingEffectAnimations = false;
		}
		if (combatFinished.value) yield break;
		RevealNextCardCore(onMoveToRevealZoneComplete);
	}

	private void RevealNextCardCore(Action onMoveToRevealZoneComplete = null)
	{
		if (GamePause.GameplayBlocked) return;
		if (combatFinished.value) return;
		if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.ConclusionTripped) return;
		if (combinedDeckZone == null || combinedDeckZone.Count == 0) return;
		CombatAnimationPace.CommitUserSpeedPreference();
		var cardRevealed = combinedDeckZone[^1].GetComponent<CardScript>();
		revealZone = combinedDeckZone[^1];
		combinedDeckZone.RemoveAt(combinedDeckZone.Count - 1);

		// Determinism ledger: fold the reveal sequence (card + ownership) into the combat digest
		DeterminismTracker.RecordReveal(cardRevealed.cardTypeID, cardRevealed.myStatusRef == ownerPlayerStatusRef);

		if (onMoveToRevealZoneComplete == null)
		{
			visuals.MoveCardToRevealZone(cardRevealed.gameObject, null);
		}
		else
		{
			visuals.MoveCardToRevealZone(cardRevealed.gameObject, () =>
			{
				if (combatFinished.value) return;
				if (GamePause.GameplayBlocked) StartCoroutine(InvokeRevealMoveCallbackAfterPause(onMoveToRevealZoneComplete));
				else onMoveToRevealZoneComplete();
			});
		}

		cardsRevealedThisRound++;
		totalCardsRevealed++;
		
		CheckFatigueByRevealCount();

		// L0 hard stop (2026-09-17): per-round / global fuses + passive budget telemetry
		CombatBudgetGuard.Me?.NotifyReveal(cardsRevealedThisRound, totalCardsRevealed, combinedDeckZone.Count, roundNumRef.value);
		if (combatFinished.value) return;

		RunRecorder.OnCombatCardRevealed(cardRevealed);
		PlayModeTrace.Reveal(
			cardRevealed.gameObject.name,
			cardRevealed.gameObject.GetInstanceID(),
			cardRevealed.cardTypeID,
			cardRevealed.myStatusRef == ownerPlayerStatusRef,
			cardRevealed.myStatusRef == enemyPlayerStatusRef,
			roundNumRef.value,
			cardsRevealedThisRound,
			totalCardsRevealed,
			combinedDeckZone.Count);

	}

	private void TriggerRevealedCardEffect()
	{
		if (revealZone == null) return;
		
		var cardScript = revealZone.GetComponent<CardScript>();
		if (cardScript == null) return;

		// L0 hard stop (2026-09-17): past the per-round reveal cap the rest of the round
		// flips cards without effect processing; the Start Card shuffle must still fire
		// so the round boundary survives.
		if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.RoundForceClearActive && !cardScript.isStartCard)
		{
			TestManager.Log("[CombatManager] Round force-clear active: skipping reveal effects for [" + cardScript.name + "]");
			return;
		}

		GameEventStorage.me.onAnyCardRevealed.Raise();
		GameEventStorage.me.onMeRevealed.RaiseSpecific(revealZone);
		
		if (GameEventStorage.me.curseCardTypeID != null &&
			    !string.IsNullOrEmpty(GameEventStorage.me.curseCardTypeID.value) &&
		    cardScript.cardTypeID == GameEventStorage.me.curseCardTypeID.value)
		{
			if (cardScript.myStatusRef == enemyPlayerStatusRef)
			{
				GameEventStorage.me.onEnemyCurseCardRevealed.RaiseOwner();
			}
			else
			{
				GameEventStorage.me.onEnemyCurseCardRevealed.RaiseOpponent();
			}
		}

		if (cardScript.myStatusRef == enemyPlayerStatusRef)
		{
			GameEventStorage.me.onHostileCardRevealed.RaiseOwner();
		}
		else
		{
			GameEventStorage.me.onHostileCardRevealed.RaiseOpponent();
		}
	}

	private void PutRevealedCardToBottom()
	{
		if (revealZone == null) return;

		var cardToBottom = revealZone;
		revealZone = null;

		// R2: cards with life left bounce to the queue tail (just above the Start Card)
		// and will be revealed again this round.
		var cardScript = cardToBottom.GetComponent<CardScript>();
		int destIndex = cardScript != null ? ResolveGravePlacement(cardScript) : 0;
		TestManager.Log("[CombatManager][ReturnYDiag] PutRevealedCardToBottom card=" + cardToBottom.name + " destIndex=" + destIndex + " currentLife=" + (cardScript != null ? cardScript.currentLife : -1) + " deckCount=" + combinedDeckZone.Count);
		if (destIndex > 0)
		{
			combinedDeckZone.Insert(destIndex, cardToBottom);
			visuals.MoveRevealedCardToIndex(cardToBottom, destIndex);
			return;
		}

		combinedDeckZone.Insert(0, cardToBottom);
		visuals.MoveRevealedCardToBottom(cardToBottom);
	}

	/// <summary>
	/// R2/R3: Determine the destination index for a card entering the grave.
	/// A card with life left (lifeMax > 0, currentLife > 0) bounces to the queue tail
	/// (startCardIndex + 1) and consumes 1 life, so it will be revealed again this round.
	/// Everything else goes to index 0 (grave) unchanged.
	/// Returns 0 (grave) when the Start Card cannot be located (R13: shuffle window).
	/// </summary>
	public int ResolveGravePlacement(CardScript card)
	{
		if (card != null && card.currentLife > 0)
		{
			var startCard = FindStartCardInstance();
			int startIdx = startCard != null ? combinedDeckZone.IndexOf(startCard) : -1;
			if (startIdx >= 0)
			{
				card.currentLife--;
				return startIdx + 1;
			}
		}
		return 0;
	}

	/// <summary>
	/// Called by RecorderAnimationPlayer via AnimationRequest.onComplete
	/// after Start Card shuffle animation finishes.
	/// </summary>
	public void OnStartCardShuffleAnimationComplete()
	{
		// Shuffle DOTween keeps running while paused. The round-end window and the
		// following round-start reset must stay an atomic unpaused step: queuing only
		// onRoundEnd would let HandleNewRoundStart clear its counters before it raises.
		if (GamePause.GameplayBlocked)
		{
			_pendingRoundBoundaryAfterShuffle = true;
			return;
		}
		ExecuteRoundBoundaryAfterShuffle();
	}

	private void ExecuteRoundBoundaryAfterShuffle()
	{
		// 4.0 E3: round-end timepoint — raised after the shuffle animation settles and BEFORE
		// HandleNewRoundStart's per-round resets, so round-end effects read the completed round
		// (RELIC_TALLY counts this round's burials) and act on the fresh deck order
		// (FINAL_ESCORT's staged card lands on the top revealed first next round).
		// Result stats round-end window: onRoundEnd listeners run after the round counter has
		// already advanced (the start-card shuffle increments it), so records made inside the
		// window must stamp the round that just ENDED; the window also captures the
		// round-boundary HP sample for the Result hero HP line.
		CombatPerCardStatsTracker.Me?.BeginRoundEndWindow();
		GameEventStorage.me?.onRoundEnd?.Raise();
		CombatPerCardStatsTracker.Me?.EndRoundEndWindow();
		HandleNewRoundStart();
	}

	private void HandleNewRoundStart()
	{
		// L0 hard stop (2026-09-17): fresh per-round reveal budget
		if (CombatBudgetGuard.Me != null)
		{
			// Rev.4 ruling 【2】: roundNumRef.value was incremented by StartCardShuffleEffect; its
			// value here is the round ABOUT TO START, so NotifyRoundStart trips only after maxRounds
			// full rounds have played, and round 61's beforeRoundStart is skipped once tripped.
			int nextRoundNumber = roundNumRef != null ? Mathf.Max(1, roundNumRef.value) : 1;
			CombatBudgetGuard.Me.NotifyRoundStart(nextRoundNumber, totalCardsRevealed,
				combinedDeckZone != null ? combinedDeckZone.Count : 0);
			if (CombatBudgetGuard.Me.ConclusionTripped)
			{
				TestManager.Log("[CombatManager] L0 round cap latched after " + CombatBudgetGuard.Me.Conclusion.round
					+ " completed rounds; skipping next round-start boundary");
				return;
			}
		}
		if (CombatArrangementCycleDetector.Me != null) CombatArrangementCycleDetector.Me.NotifyRoundStart();
		// cardsRevealedThisRound is per-round by name (the never-called ResetCardsRevealedCount
		// API confirms the intent); it previously only reset at combat cleanup, which made the
		// L0 per-round reveal cap cumulative across rounds (2026-09-18).
		cardsRevealedThisRound = 0;

		visuals.ReviveAllPhysicalCards();

		// R4: life resets at the start of every round
		foreach (var card in combinedDeckZone)
		{
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript != null)
			{
				cardScript.currentLife = cardScript.lifeMax;
				cardScript.ResetRoundAttackModifiers();
			}
		}

		// 4.0 revive engine: per-round revive counters reset at every round start
		if (ValueTrackerManager.me != null)
		{
			if (ValueTrackerManager.me.ownerRevivedCountThisRoundRef != null) ValueTrackerManager.me.ownerRevivedCountThisRoundRef.value = 0;
			if (ValueTrackerManager.me.enemyRevivedCountThisRoundRef != null) ValueTrackerManager.me.enemyRevivedCountThisRoundRef.value = 0;
			if (ValueTrackerManager.me.friendlyRevivedByOwnerThisRoundRef != null) ValueTrackerManager.me.friendlyRevivedByOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.friendlyRevivedByEnemyThisRoundRef != null) ValueTrackerManager.me.friendlyRevivedByEnemyThisRoundRef.value = 0;
			// 4.0 E7: faction creature attack-times aura is a per-round modifier
			if (ValueTrackerManager.me.creatureAttackTimesAuraOwnerThisRoundRef != null) ValueTrackerManager.me.creatureAttackTimesAuraOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.creatureAttackTimesAuraEnemyThisRoundRef != null) ValueTrackerManager.me.creatureAttackTimesAuraEnemyThisRoundRef.value = 0;
			// 4.0 E4: causer-based per-round creature-burial counters
			if (ValueTrackerManager.me.creaturesBuriedByOwnerThisRoundRef != null) ValueTrackerManager.me.creaturesBuriedByOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.creaturesBuriedByEnemyThisRoundRef != null) ValueTrackerManager.me.creaturesBuriedByEnemyThisRoundRef.value = 0;
			// 4.0 step-5: per-round grave-creature aura + self-exile counters
			if (ValueTrackerManager.me.graveCreatureAuraOwnerThisRoundRef != null) ValueTrackerManager.me.graveCreatureAuraOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.graveCreatureAuraEnemyThisRoundRef != null) ValueTrackerManager.me.graveCreatureAuraEnemyThisRoundRef.value = 0;
			if (ValueTrackerManager.me.friendlyExiledByOwnerThisRoundRef != null) ValueTrackerManager.me.friendlyExiledByOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.friendlyExiledByEnemyThisRoundRef != null) ValueTrackerManager.me.friendlyExiledByEnemyThisRoundRef.value = 0;
			// 4.0 step-5: curse-attack override flags are re-armed by RELIC_GRAVE_CURSE after each shuffle
			if (ValueTrackerManager.me.curseAttackOverrideOwnerThisRoundRef != null) ValueTrackerManager.me.curseAttackOverrideOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.curseAttackOverrideEnemyThisRoundRef != null) ValueTrackerManager.me.curseAttackOverrideEnemyThisRoundRef.value = 0;
			// 4.0 step-5: blood pact flags are re-armed by RELIC_BLOOD_PACT after each shuffle
			if (ValueTrackerManager.me.bloodPactOwnerThisRoundRef != null) ValueTrackerManager.me.bloodPactOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.bloodPactEnemyThisRoundRef != null) ValueTrackerManager.me.bloodPactEnemyThisRoundRef.value = 0;
			// 4.0 step-5: rift-override flags are re-armed by RELIC_RIFT_OVERRIDE after each shuffle
			if (ValueTrackerManager.me.riftOverrideOwnerThisRoundRef != null) ValueTrackerManager.me.riftOverrideOwnerThisRoundRef.value = 0;
			if (ValueTrackerManager.me.riftOverrideEnemyThisRoundRef != null) ValueTrackerManager.me.riftOverrideEnemyThisRoundRef.value = 0;
		}

		GameEventStorage.me.beforeRoundStart.Raise();
	}

	/// <summary>
	/// True when either side's displayed HP (the queue-frozen value the player currently
	/// sees) has reached zero. Becomes true only after the lethal hit's animation lands
	/// (CommitHpDisplay), so RecorderAnimationPlayer can finish the killing blow and then
	/// cut the rest of the queued animations. Falls back to logic HP when no display
	/// layer exists (headless).
	/// </summary>
	public bool IsDeathVisuallyLanded
	{
		get
		{
			if (CombatInfoDisplayer.me != null)
			{
				return CombatInfoDisplayer.me.GetDisplayedOwnerHp() <= 0
					|| CombatInfoDisplayer.me.GetDisplayedEnemyHp() <= 0;
			}
			return (ownerPlayerStatusRef != null && ownerPlayerStatusRef.hp <= 0)
				|| (enemyPlayerStatusRef != null && enemyPlayerStatusRef.hp <= 0);
		}
	}

	/// <summary>
	/// L0 forced conclusion (2026-09-17): invoked by CombatBudgetGuard when a global budget
	/// cap trips, and re-driven by the RevealCards latch retry (draw plan Step 1c). The outcome
	/// is a DRAW (plans/plan-forced-draw-reporting-2026-11-26.md; replaces the §7.7 HP-ratio
	/// placeholder): no HP is touched and no heart is lost — PhaseManager resolves
	/// DrawForced from the guard latch. Fully automatic (Step 1d): settlement skips the
	/// ShouldAutoConfirm click gate. Drains any open chain first so nothing keeps cascading;
	/// safe to call repeatedly (combatFinished early return; CloseOpenedChain and
	/// ResetGenerationGuards no-op when clean).
	/// </summary>
	public void ForceConcludeCombat(string reason)
	{
		if (GamePause.GameplayBlocked) return;
		if (combatFinished.value) return;
		PlayModeTrace.ForceConclude(reason);
		TestManager.Log("[CombatManager] FORCE CONCLUDE COMBAT: " + reason);
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.ResetGenerationGuards();
		HandleCombatFinished(forced: true);
	}

	/// <summary>
	/// Draw plan Step 0: read the live forced-conclusion latch for settlement. True exactly
	/// when CombatBudgetGuard has a tripped conclusion; the guard's latch is the single source
	/// of truth (there is no pending-conclusion copy here). PhaseManager resolves the outcome
	/// while the latch is still live — ResetState only runs later inside ExitCombat, which
	/// first copies the record into <see cref="lastCombatConclusion"/>.
	/// </summary>
	public bool TryGetForcedConclusion(out BudgetCapConclusion conclusion)
	{
		if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.ConclusionTripped)
		{
			conclusion = CombatBudgetGuard.Me.Conclusion;
			return conclusion != null;
		}
		conclusion = null;
		return false;
	}

	/// <summary>
	/// Marks the combat finished. The effect-animation gate stays (PhaseManager would Destroy
	/// cards the coroutine is still using); <paramref name="forced"/> skips the ShouldAutoConfirm
	/// click gate so a forced conclusion settles with no player input (draw plan Step 1d).
	/// </summary>
	private void HandleCombatFinished(bool forced = false)
	{
		if (combatFinished.value) return;

		// Guard: don't mark combat as finished while effect recorder animations are still playing.
		// Otherwise PhaseManager may call ExitCombat() and Destroy cards that the animation coroutine is using.
		if (isPlayingEffectAnimations)
		{
			TestManager.Log("[CombatManager] HandleCombatFinished blocked: effect animations still playing.");
			return;
		}

		// A forced conclusion is fully automatic (draw plan Step 1d): never show the
		// "TAP / SPACE to continue" prompt it would settle through. The HP path keeps it.
		if (!forced)
		{
			if (!ShouldAutoConfirm()) return;
		}

		combatFinished.value = true;
		PlayModeTrace.CombatFinished(forced, roundNumRef != null ? roundNumRef.value : -1, totalCardsRevealed);
		// Draw plan Step 1f: the settled line pairs the FORCE CONCLUDE COMBAT request line, so
		// logs stop over-counting trips that were swallowed by the animation/click gates.
		if (forced) TestManager.Log("[CombatManager] FORCE CONCLUDE COMBAT settled");
		// Rev.4 ruling 【3】: every forced draw leaves durable, self-contained loop evidence (and
		// immediate non-flagging server evidence) before physical visuals/decks are torn down.
		if (forced)
		{
			LoopEvidenceQueue.CaptureL0FromCombat(this,
				CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.Conclusion != null ? CombatBudgetGuard.Me.Conclusion : lastCombatConclusion);
		}
		// Determinism ledger: write the combat digest (reveal sequence + per-card damage)
		DeterminismTracker.EndCombat();
		visuals.ClearAllPhysicalCards();
	}

	private bool ShouldAutoConfirm()
	{
		return Input.GetKeyDown(KeyCode.Space)
		       || Input.GetMouseButtonDown(0)
		       || autoReveal
		       || (DeckTester.me != null && DeckTester.me.autoSpace);
	}

	private bool IsRevealedCardStartCard()
	{
		if (revealZone == null) return false;
		var cardScript = revealZone.GetComponent<CardScript>();
		return cardScript != null && cardScript.isStartCard;
	}

	#region Custom Shuffle Order (Test Only)

	/// <summary>
	/// Apply custom deck order after shuffle for testing purposes.
	/// prefabOrder defines reveal order from top (first revealed) to bottom (last revealed).
	/// Cards not in the list stay at the bottom preserving original relative order.
	/// Start Card can be included in the list.
	/// </summary>
	public List<GameObject> ApplyCustomShuffleOrder(List<GameObject> currentDeck, List<GameObject> prefabOrder)
	{
		var matchedInRevealOrder = new List<GameObject>();
		var usedInstances = new HashSet<GameObject>();

		foreach (var prefab in prefabOrder)
		{
			if (prefab == null) continue;
			var prefabCs = prefab.GetComponent<CardScript>();
			if (prefabCs == null) continue;

			GameObject matchedInstance = null;
			foreach (var instance in currentDeck)
			{
				if (usedInstances.Contains(instance)) continue;
				var instanceCs = instance.GetComponent<CardScript>();
				if (instanceCs == null) continue;

				if (CardMatchesPrefab(prefabCs, instanceCs, prefab, instance))
				{
					matchedInstance = instance;
					break;
				}
			}

			if (matchedInstance != null)
			{
				matchedInRevealOrder.Add(matchedInstance);
				usedInstances.Add(matchedInstance);
			}
		}

		var unmatched = new List<GameObject>();
		foreach (var card in currentDeck)
		{
			if (!usedInstances.Contains(card))
				unmatched.Add(card);
		}

		var matchedInDeckOrder = new List<GameObject>(matchedInRevealOrder);
		matchedInDeckOrder.Reverse();

		var result = new List<GameObject>();
		result.AddRange(unmatched);
		result.AddRange(matchedInDeckOrder);

		return result;
	}

	/// <summary>
	/// Check if an instantiated card matches a prefab for shuffle override purposes.
	/// </summary>
	private bool CardMatchesPrefab(CardScript prefabCs, CardScript instanceCs, GameObject prefab, GameObject instance)
	{
		if (prefabCs.isStartCard && instanceCs.isStartCard)
			return true;

		if (!string.IsNullOrEmpty(prefabCs.cardTypeID) && !string.IsNullOrEmpty(instanceCs.cardTypeID))
			return prefabCs.cardTypeID == instanceCs.cardTypeID;

		string prefabName = !string.IsNullOrEmpty(prefabCs.displayName) ? prefabCs.displayName : prefab.name;
		string instanceName = !string.IsNullOrEmpty(instanceCs.displayName) ? instanceCs.displayName : instance.name;

		return prefabName == instanceName || instanceName.StartsWith(prefabName + " (");
	}

	#endregion
}
