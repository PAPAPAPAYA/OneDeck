using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;

public class BuryEffect : EffectScript
{
	private List<GameObject> _combinedDeck;

	[Header("Based on IntSO")]
	[Tooltip("IntSO used when this card belongs to the owner/player")]
	public IntSO ownerIntSO;
	[Tooltip("IntSO used when this card belongs to the enemy")]
	public IntSO enemyIntSO;

	[Header("Start Card Boundary")]
	[Tooltip("If true, BuryNextXCards ignores the Start Card boundary: the Start Card itself and cards below it become valid targets")]
	// TEST-ONLY: ignoreStartCardBoundary is a test affordance for Start Card burial
	// in BuryNextXCards - not a production feature. Revisit/remove once the test concludes.
	public bool ignoreStartCardBoundary = false;

	[Header("Unified Target Selector")]
	[Tooltip("Shared selection config. Entry methods force their historical zone, side, filter and sort locks at runtime. BuryNextXCards is a positional walk.")]
	public CardSelector targetSelector = new CardSelector();

	[HideInInspector]
	public int lastSuccessfulBuryCount;

	private int GetCardIndexInCombinedDeck(GameObject card)
	{
		_combinedDeck = combatManager.combinedDeckZone;
		return _combinedDeck.IndexOf(card);
	}

	private bool IsCardAtBottom(GameObject card)
	{
		return GetCardIndexInCombinedDeck(card) == 0;
	}

	private int GetStartCardIndex()
	{
		_combinedDeck = combatManager.combinedDeckZone;
		for (int i = 0; i < _combinedDeck.Count; i++)
		{
			var cardScript = _combinedDeck[i].GetComponent<CardScript>();
			if (cardScript != null && cardScript.isStartCard)
				return i;
		}
		return -1;
	}

	private bool IsCardBelowStartCard(GameObject card)
	{
		int startCardIndex = GetStartCardIndex();
		if (startCardIndex < 0) return false;
		return GetCardIndexInCombinedDeck(card) < startCardIndex;
	}

	public void BurySelf()
	{
		_combinedDeck = combatManager.combinedDeckZone;
		var cardToBury = transform.parent.gameObject;
		if (IsCardAtBottom(cardToBury)) return;
		if (IsCardBelowStartCard(cardToBury)) return;
		BuryChosenCards(new List<GameObject> { cardToBury }, 1);
	}

	public void BuryCardsWithTag(int amount)
	{
		BuryCardsWithTagViaSelector(amount);
	}

	public void BuryMyCards(int amount)
	{
		BuryMyCardsViaSelector(amount);
	}

	public void BuryNextXCards_BasedOnAttack()
	{
		BuryNextXCards(myCardScript != null ? myCardScript.GetAttack() : 0);
	}

	public void BuryCardWithMaxAttack()
	{
		BuryCardWithAttackViaSelector(max: true);
	}

	public void BuryCardWithMinAttack()
	{
		BuryCardWithAttackViaSelector(max: false);
	}

	public void BuryMyCards_CountBasedOnFriendlyBuried(int baseCount)
	{
		int buriedThisRound = 0;
		if (ValueTrackerManager.me != null && myCardScript != null && combatManager != null)
		{
			IntSO counter = myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef
				? ValueTrackerManager.me.ownerCardsBuriedCountRef
				: ValueTrackerManager.me.enemyCardsBuriedCountRef;
			buriedThisRound = counter != null ? counter.value : 0;
		}
		BuryMyCards(baseCount - buriedThisRound);
	}

	public void BuryMyCardsWithTag(int amount)
	{
		BuryMyCardsWithTagViaSelector(amount);
	}

	public void BuryTheirCards(int amount)
	{
		BuryTheirCardsViaSelector(amount);
	}

	public void BuryTheirCardsWithTag(int amount)
	{
		BuryTheirCardsWithTagViaSelector(amount);
	}

	public void BuryTheirCards_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		BuryTheirCards(intSO.value);
	}

	public void BuryMyCards_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		BuryMyCards(intSO.value);
	}

	public void BuryAllMyCards()
	{
		BuryAllMyCardsViaSelector();
	}

	public void BuryNextXCards(int amount)
	{
		// Entry log BEFORE the amount guard: an amount<=0 silent return must be visible here.
		TestManager.Log("[BuryEffect] BuryNextXCards ENTER amount=" + amount + " myCard=" + (myCard != null ? myCard.name : "null"));
		if (amount <= 0) return;
		BuryNextXCardsViaSelector(amount);
	}
	#region CardSelector path (Step 3, plan §3.3)

	/// <summary>
	/// Base spec for Bury pool entries: live-deck reach — DeckSide excludes the grave side and
	/// excludeBottomSlot mirrors IsCardAtBottom. Entry helpers patch the parity-specific parts;
	/// the legacy exclusion-set drift across entries is preserved verbatim (appendix A.2).
	/// </summary>
	private CardSelector BuildBurySpecBase()
	{
		var spec = targetSelector != null ? targetSelector.Clone() : new CardSelector();
		spec.zone = CardSelector.SelectorZone.DeckSide;
		spec.excludeBottomSlot = true;
		spec.excludeTopSlot = false;
		spec.includeRevealZone = false;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		return spec;
	}

	private List<GameObject> SelectBuryPool(CardSelector spec)
	{
		int startCardIndex;
		_combinedDeck = combatManager.combinedDeckZone;
		return CardSelectorSolver.Select(_combinedDeck, myCardScript, spec, out startCardIndex);
	}

	private void BuryMyCardsViaSelector(int amount)
	{
		var spec = BuildBurySpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.excludePassive = false; // legacy parity: BuryMyCards does not exclude passives
		spec.tagFilter = null;
		BuryChosenCards(SelectBuryPool(spec), amount); // creatureFilter + excludeSelf from the serialized spec
	}

	private void BuryTheirCardsViaSelector(int amount)
	{
		var spec = BuildBurySpecBase();
		spec.side = CardSelector.SelectorSide.Enemy;
		spec.excludePassive = false; // legacy parity
		spec.tagFilter = null;
		BuryChosenCards(SelectBuryPool(spec), amount);
	}

	private void BuryCardsWithTagViaSelector(int amount)
	{
		var spec = BuildBurySpecBase();
		spec.side = CardSelector.SelectorSide.Both;
		spec.excludePassive = false;                              // legacy parity
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity: tag entries skip creatureFilter
		spec.requireTagMatch = true;
		BuryChosenCards(SelectBuryPool(spec), amount);            // tagFilter + excludeSelf from the serialized spec
	}

	private void BuryMyCardsWithTagViaSelector(int amount)
	{
		var spec = BuildBurySpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.excludePassive = false;                              // legacy parity
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity
		spec.requireTagMatch = true;
		BuryChosenCards(SelectBuryPool(spec), amount);
	}

	private void BuryTheirCardsWithTagViaSelector(int amount)
	{
		var spec = BuildBurySpecBase();
		spec.side = CardSelector.SelectorSide.Enemy;
		spec.excludePassive = false;                              // legacy parity
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity
		spec.requireTagMatch = true;
		BuryChosenCards(SelectBuryPool(spec), amount);
	}

	private void BuryAllMyCardsViaSelector()
	{
		var spec = BuildBurySpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.excludePassive = true;                                 // legacy parity: BuryAllMyCards DOES exclude passives
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity
		spec.tagFilter = null;
		spec.sort = CardSelector.SelectorSort.KeepOrder;            // legacy parity: no shuffle
		var pool = SelectBuryPool(spec);
		BuryChosenCards(pool, pool.Count);
	}

	private void BuryCardWithAttackViaSelector(bool max)
	{
		// A new bury attempt invalidates the previous "last buried" card: if this attempt finds
		// no target, follow-up effects (SACRIFICE_WEAKEST's "enhance THAT card") must not reach
		// back to an earlier bury. BuryChosenCards sets it again before raising the bury events.
		combatManager.lastCardBuried = null;
		var spec = BuildBurySpecBase();
		spec.excludePassive = true;     // legacy parity: IsBuryable excludes passives
		spec.tagFilter = null;
		spec.sort = max ? CardSelector.SelectorSort.MaxAttack : CardSelector.SelectorSort.MinAttack;
		var pool = SelectBuryPool(spec); // side + creatureFilter from the serialized spec
		if (pool.Count <= 0) return;
		BuryChosenCards(new List<GameObject> { pool[0] }, 1);
		// Note: includeRevealZone stays off on purpose. Legacy passes revealZone to the
		// FindCardWith* helpers, but IsBuryable rejects the revealed card via
		// IsCardBelowStartCard (IndexOf == -1 < startCardIndex) whenever a Start Card exists,
		// and in the no-Start-Card window the reveal card is only ever the neutral Start Card
		// (ShouldSkip) — so the reveal candidate is observationally always rejected.
	}

	private void BuryNextXCardsViaSelector(int amount)
	{
		// Positional walk (appendix A.5 #5): a selection strategy, not a predicate pool —
		// fixed shape, no serialized config. The TEST-ONLY ignoreStartCardBoundary maps to
		// excludeNeutral=false + lowerBound=0 (plan ruling, Step 3 note).
		var spec = new CardSelector
		{
			excludeNeutral = !ignoreStartCardBoundary,
			excludePassive = true,
			minionMode = CardSelector.SelectorMinion.Exclude,
			excludeBottomSlot = true
		};
		int lowerBound = ignoreStartCardBoundary ? 0 : Mathf.Max(GetStartCardIndex(), 0);
		_combinedDeck = combatManager.combinedDeckZone;
		var cardsToBury = CardSelectorSolver.WalkFromSource(_combinedDeck, myCardScript, spec, amount, lowerBound, passiveSourceStartsFromTop: true);
		if (cardsToBury.Count > 0)
		{
			TestManager.Log("[BuryEffect] BuryNextXCards[selector] found cardsToBury=" + cardsToBury.Count + " cards=" + string.Join(",", cardsToBury.ConvertAll(c => c.name)));
			BuryChosenCards(cardsToBury, cardsToBury.Count);
		}
		else
		{
			TestManager.Log("[BuryEffect] BuryNextXCards[selector] found NO cards to bury");
		}
	}

	#endregion

	private void BuryChosenCards(List<GameObject> cardsToBury, int amount)
	{
		amount = Mathf.Clamp(amount, 0, cardsToBury.Count);
		if (amount == 0) { lastSuccessfulBuryCount = 0; return; }

		// 1. First modify logical list, and collect successfully moved cards
		var buriedCards = new List<GameObject>();
		for (var i = 0; i < amount; i++)
		{
			var targetCard = cardsToBury[i];
			var targetCardScript = targetCard.GetComponent<CardScript>();

			if (_combinedDeck.Contains(targetCard))
			{
				_combinedDeck.Remove(targetCard);
				_combinedDeck.Insert(0, targetCard);
				buriedCards.Add(targetCard);
				
				if (ValueTrackerManager.me != null)
				{
					if (targetCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
					{
						if (ValueTrackerManager.me.ownerCardsBuriedCountRef != null)
							ValueTrackerManager.me.ownerCardsBuriedCountRef.value++;
					}
					else
					{
						if (ValueTrackerManager.me.enemyCardsBuriedCountRef != null)
							ValueTrackerManager.me.enemyCardsBuriedCountRef.value++;
					}

					// 4.0 E4: causer-based per-round friendly-burial counters (RELIC_TALLY).
					// The victim-side counters above count cards buried OF a side regardless of
					// burier; these count burials CAUSED by each side of FRIENDLY cards only -
					// the buried card must share the burier's faction, and ALL friendly card
					// types count (burying a friendly curse/token feeds the counter; enemy
					// cards buried by me do not). Neutral sources are skipped.
					if (myCardScript != null && myCardScript.myStatusRef != null
						&& targetCardScript.myStatusRef == myCardScript.myStatusRef)
					{
						if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
						{
							if (ValueTrackerManager.me.creaturesBuriedByOwnerThisRoundRef != null)
								ValueTrackerManager.me.creaturesBuriedByOwnerThisRoundRef.value++;
						}
						else
						{
							if (ValueTrackerManager.me.creaturesBuriedByEnemyThisRoundRef != null)
								ValueTrackerManager.me.creaturesBuriedByEnemyThisRoundRef.value++;
						}
					}
				}

				CombatPerCardStatsTracker.Me?.RecordBury(myCardScript, targetCardScript);
			}
		}
		lastSuccessfulBuryCount = buriedCards.Count;
		
		// VISUAL-FIX(2026-06-13): Remove logic-phase deck sync in Bury to keep animation indices consistent
		//   Cause:    SyncPhysicalCardsWithCombinedDeck in logic phase pre-moves physical cards to final
		//             positions, corrupting snapshot indices for a preceding consume effect's SlotInBatch
		//             and causing distance-zero tweens for the bury animation itself.
		//   Fix:      Physical deck reordering is deferred to RecorderAnimationPlayer via ApplyAnimationResult.
		//   Affects:  BuryEffect, ApplyAnimationResult, RecorderAnimationPlayer
		//   Regress:  StoneShell / grave_punch: verify PopUpBatch + MoveToBottomBatch animate with visible movement.
		//   Related:  PRD stage-sync-removal-ju-on-slot-in-2026-06-13

		// VISUAL-FIX(2026-05-15): Bury-then-Stage reactive chain causes wrong animation target index
		//   Cause:    onMeBuried -> StageSelf modifies deck order AFTER bury logic but BEFORE
		//             animation playback; without snapshot the animation uses stale indices
		//   Affects:  BuryEffect, StageEffect, reactive chains, ApplyAnimationResult
		//   Regress:  Reveal StoneShell (BuryNext2Cards) then reveal RisingFlame (StageSelf on bury)
		//   Related:  Card_StoneShell, Card_RisingFlame
		// R2 (PRD 4.5): bounce candidates — buried cards with life left will return to the
		// queue tail instead of resting in the grave. Life is consumed AFTER reactive
		// resolution below (a staged/exiled/destroyed card does not bounce and keeps its life).
		var bounceCandidates = new List<GameObject>();
		var bounceRequests = new List<AnimationRequest>();
		foreach (var card in buriedCards)
		{
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript != null && cardScript.currentLife > 0)
				bounceCandidates.Add(card);
		}

		var buriedTargetIndices = new List<int>();
		foreach (var card in buriedCards)
		{
			int idx = _combinedDeck.IndexOf(card);
			buriedTargetIndices.Add(idx >= 0 ? idx : 0);
		}

		// VISUAL-FIX(2026-06-10): Bury animation not played when buried card triggers reactive effects
		//   Cause:    BuryChosenCards captured AnimationRequests AFTER raising onMeBuried, but
		//             reactive effects (e.g. counter -> add a copy) called CloseOpenedChain,
		//             destroying the current recorder before requests were written.
		//   Affects:  BuryEffect, EffectChainManager, RecorderAnimationPlayer
		//   Regress:  Deck: grave_punch, slime, start card. Reveal grave_punch (BuryNextXCards).
		//             Verify slime plays PopUp + MoveToBottomBatch animation visibly.
		//   Related:  grave_punch, slime
		// 2. Capture animation requests BEFORE raising events, because reactive effects
		// (e.g. onMeBuried -> counter -> add a copy) may call CloseOpenedChain and destroy
		// the current recorder before we get a chance to write our requests.
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		string recorderInfo = recorder != null ? "chain#" + recorder.chainID + "[" + recorder.cardObject.name + "]" : "null";
		string reqInfo = "BuryBatch cards=" + buriedCards.Count + " indices=" + string.Join(",", buriedTargetIndices) + " deckSize=" + _combinedDeck.Count;
		TestManager.Log("[BuryEffect] Capture request to recorder=" + recorderInfo + " " + reqInfo);
		if (recorder != null)
		{
			recorder.TryAddAnimationRequest(new AnimationRequest {
				type = AnimationRequestType.PopUpBatch,
				targetCards = new List<GameObject>(buriedCards)
			});

			// Bounce candidates skip MoveToBottomBatch: they fly to the queue tail instead
			// (single MoveToIndex requests, played sequentially after the batch).
			var nonBounceCards = new List<GameObject>();
			var nonBounceIndices = new List<int>();
			for (int i = 0; i < buriedCards.Count; i++)
			{
				if (bounceCandidates.Contains(buriedCards[i])) continue;
				nonBounceCards.Add(buriedCards[i]);
				nonBounceIndices.Add(buriedTargetIndices[i]);
			}
			if (nonBounceCards.Count > 0)
			{
				recorder.TryAddAnimationRequest(new AnimationRequest {
					type = AnimationRequestType.MoveToBottomBatch,
					targetCards = nonBounceCards,
					targetIndices = nonBounceIndices,
					snapshotDeckSize = _combinedDeck.Count,
					duration = CombatUXManager.me != null ? CombatUXManager.me.deckMoveArcDuration : 0.5f,
					useArc = true
				});
			}

			// targetIndex is a placeholder here: the final queue-tail index is patched after
			// reactive resolution (4.5) so the animation matches the post-reaction deck state.
			foreach (var card in bounceCandidates)
			{
				var bounceRequest = new AnimationRequest {
					type = AnimationRequestType.MoveToIndex,
					targetCard = card,
					targetIndex = 0,
					duration = CombatUXManager.me != null ? CombatUXManager.me.deckMoveArcDuration : 0.5f,
					useArc = true
				};
				recorder.TryAddAnimationRequest(bounceRequest);
				bounceRequests.Add(bounceRequest);
			}
		}

		// 3. Raise events in logic phase
		foreach (var buriedCard in buriedCards)
		{
			// Last-buried context (DEATHBED_GRANT reaction): must be set BEFORE the raises
			// so every bury event sees the card it fires for.
			combatManager.lastCardBuried = buriedCard.GetComponent<CardScript>();

			GameEventStorage.me.onMeBuried.RaiseSpecific(buriedCard);
			GameEventStorage.me.onAnyCardBuried.Raise();
			var buriedCardScript = buriedCard.GetComponent<CardScript>();
			if (buriedCardScript != null && GameEventStorage.me.onFriendlyCardBuried != null)
			{
				if (buriedCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
				{
					GameEventStorage.me.onFriendlyCardBuried.RaiseOwner();
				}
				else
				{
					GameEventStorage.me.onFriendlyCardBuried.RaiseOpponent();
				}
			}
		}

		// 4. R2 bounce (PRD 4.5): applied AFTER reactive resolution — only when the card is
		// still in the grave (not staged, exiled, or destroyed by reactions). The buried card
		// stays at index 0 while its events resolve, so CheckCost_IndexBeforeStartCard and
		// Linger semantics are unaffected. Bounced cards stack at the queue tail LIFO.
		if (bounceCandidates.Count > 0)
		{
			_combinedDeck = combatManager.combinedDeckZone; // reactions may have reassigned the list
			int startCardIndex = GetStartCardIndex();
			if (startCardIndex >= 0)
			{
				foreach (var card in bounceCandidates)
				{
					int idx = GetCardIndexInCombinedDeck(card);
					if (idx < 0 || idx >= startCardIndex) continue;
					var cardScript = card.GetComponent<CardScript>();
					if (cardScript == null) continue;
					cardScript.currentLife--;
					_combinedDeck.RemoveAt(idx);
					_combinedDeck.Insert(startCardIndex + 1, card); // inserts above the Start Card don't move it
					foreach (var req in bounceRequests)
					{
						if (req.targetCard == card)
							req.targetIndex = _combinedDeck.IndexOf(card);
					}
				}
			}
		}
	}
}
