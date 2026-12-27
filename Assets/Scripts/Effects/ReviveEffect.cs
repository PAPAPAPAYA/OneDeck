using System.Collections.Generic;
using System.Linq;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;

public class ReviveEffect : EffectScript
{
	private List<GameObject> _combinedDeck;

	[Tooltip("True = land at the Start Card tail (index startCardIndex + 1, R2-bounce slot) instead of the deck top")]
	public bool delayedRevive = false;
	[Header("Unified Target Selector")]
	[Tooltip("Shared selection config. Entry methods hard-patch zone, side and tagFilter; the remaining filters and sort are read from here.")]
	public CardSelector targetSelector = new CardSelector();

	/// <summary>
	/// Runtime typeID override for RiftOverrideAwareReviveEffect (per-instance session value).
	/// </summary>
	public string SelectorTypeIDOverride { get; set; }

	[Header("Once-Per-Round Gate")]
	[Tooltip("0 = unlimited; N = at most N successful revives per round for this component instance (plans/plan-revive-loop-mitigation-2026-09-19.md §8.2, per-round-count extension 2026-09-20). Prefabs gated before the int switch serialize 1, which reads as the single-charge limit. Empty-grave fizzles do not consume charges; the gate reopens at every round start.")]
	public int oncePerRound = 0;

	private int _oncePerRoundSuccesses;
	private int _oncePerRoundRoundStamp = -1;

	private bool OncePerRoundSpent()
	{
		if (oncePerRound <= 0) return false;
		int round = combatManager != null && combatManager.roundNumRef != null ? combatManager.roundNumRef.value : 0;
		if (_oncePerRoundRoundStamp != round)
		{
			_oncePerRoundRoundStamp = round;
			_oncePerRoundSuccesses = 0;
		}
		return _oncePerRoundSuccesses >= oncePerRound;
	}

	/// <summary>
	/// Public read for container-level cost checks (gate-mirror): true when this component
	/// instance's per-round charges are spent. Read-only; never consumes a charge.
	/// </summary>
	public bool IsGateSpent()
	{
		return OncePerRoundSpent();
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

	public void ReviveSelf()
	{
		_combinedDeck = combatManager.combinedDeckZone;
		int startCardIndex = GetStartCardIndex();
		if (startCardIndex < 0) return;
		int idx = _combinedDeck.IndexOf(myCard);
		if (idx < 0 || idx >= startCardIndex) return;
		ReviveChosenCards(new List<GameObject> { myCard }, 1);
	}

	public void ReviveMyCards(int amount)
	{
		ReviveChosenCards(ResolvePool(true, false), amount);
	}

	public void ReviveMyCardsWithTag(int amount)
	{
		ReviveChosenCards(ResolvePool(true, true), amount);
	}

	public void ReviveTheirCards(int amount)
	{
		ReviveChosenCards(ResolvePool(false, false), amount);
	}

	public void ReviveTheirCardsWithTag(int amount)
	{
		ReviveChosenCards(ResolvePool(false, true), amount);
	}

	private List<GameObject> ResolvePool(bool friendly, bool useTags)
	{
		int startCardIndex;
		return CardSelectorSolver.Select(combatManager != null ? combatManager.combinedDeckZone : null,
			myCardScript, BuildSelectorSpec(friendly, useTags), out startCardIndex);
	}

	/// <summary>
	/// Revive always draws from the pre-start-card grave side and excludes neutral, passive,
	/// minion, revealed and slot-boundary cards. Side is per entry; only *WithTag passes the
	/// serialized tag filter through.
	/// </summary>
	private CardSelector BuildSelectorSpec(bool friendly, bool useTags)
	{
		var spec = targetSelector != null ? targetSelector.Clone() : new CardSelector();
		spec.zone = CardSelector.SelectorZone.GraveSide;
		spec.side = friendly ? CardSelector.SelectorSide.Friendly : CardSelector.SelectorSide.Enemy;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludeNeutral = true;
		spec.excludePassive = true;
		spec.includeRevealZone = false;
		spec.excludeBottomSlot = false;
		spec.excludeTopSlot = false;
		if (!useTags) spec.tagFilter = null;
		else spec.requireTagMatch = true;
		if (!string.IsNullOrEmpty(SelectorTypeIDOverride)) spec.typeIDFilter = SelectorTypeIDOverride;
		spec.allowWildcardTypeBypass = true;
		return spec;
	}

	[Header("Round-End Arm Gate")]
	[Tooltip("4.0 round-end pattern (FINAL_ESCORT): armed by the deathrattle via ArmRoundEndRevive, consumed once per pre-shuffle round-end boundary by ReviveMyCardsIfArmed")]
	[HideInInspector]
	public bool roundEndReviveArmed;

	/// <summary>
	/// Deathrattle-side arm: the buried card sets the flag; the actual revive waits for the
	/// pre-shuffle round-end boundary (BeforeStartCardReveal) so the revived creature reveals
	/// before the start card and attacks once more this round.
	/// </summary>
	public void ArmRoundEndRevive()
	{
		roundEndReviveArmed = true;
	}

	public void ReviveMyCardsIfArmed()
	{
		if (!roundEndReviveArmed) return;
		roundEndReviveArmed = false;
		ReviveMyCards(1);
	}

	private void ReviveChosenCards(List<GameObject> cardsToRevive, int amount)
	{
		if (combatManager != null) combatManager.lastCardRevived = null;
		if (OncePerRoundSpent())
		{
			TestManager.Log("[ReviveEffect] oncePerRound gate spent, revive fizzles for " + (myCard != null ? myCard.name : "?"));
			return;
		}
		_combinedDeck = combatManager.combinedDeckZone;
		amount = Mathf.Clamp(amount, 0, cardsToRevive.Count);
		if (amount == 0) return;

		// 1. First modify logical list, and collect successfully moved cards
		var revivedCards = new List<GameObject>();
		for (var i = 0; i < amount; i++)
		{
			var targetCard = cardsToRevive[i];
			var targetCardScript = targetCard.GetComponent<CardScript>();

			if (!_combinedDeck.Contains(targetCard)) continue;
			if (targetCard == combatManager.revealZone) continue; // defensive re-check at move time

			if (delayedRevive)
			{
				// Land at the Start Card tail (index startCardIndex + 1); no-op when the
				// Start Card is absent (shuffle window) — the card then stays where it is.
				combatManager.MoveCardToThroneZone(targetCard);
			}
			else
			{
				_combinedDeck.Remove(targetCard);
				_combinedDeck.Add(targetCard);
			}
			revivedCards.Add(targetCard);

			if (ValueTrackerManager.me != null)
			{
				if (targetCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
				{
					if (ValueTrackerManager.me.ownerRevivedCountRef != null)
						ValueTrackerManager.me.ownerRevivedCountRef.value++;
					if (ValueTrackerManager.me.ownerRevivedCountThisRoundRef != null)
						ValueTrackerManager.me.ownerRevivedCountThisRoundRef.value++;
				}
				else
				{
					if (ValueTrackerManager.me.enemyRevivedCountRef != null)
						ValueTrackerManager.me.enemyRevivedCountRef.value++;
					if (ValueTrackerManager.me.enemyRevivedCountThisRoundRef != null)
						ValueTrackerManager.me.enemyRevivedCountThisRoundRef.value++;
				}

				// REANIMATOR reads successful revives of the causer's own side, not the target's side.
				// Reviving an enemy card never feeds the causer's counter.
				if (myCardScript != null && myCardScript.myStatusRef != null
					&& targetCardScript != null && targetCardScript.myStatusRef == myCardScript.myStatusRef)
				{
					if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
					{
						if (ValueTrackerManager.me.friendlyRevivedByOwnerThisRoundRef != null)
							ValueTrackerManager.me.friendlyRevivedByOwnerThisRoundRef.value++;
					}
					else if (myCardScript.myStatusRef == combatManager.enemyPlayerStatusRef)
					{
						if (ValueTrackerManager.me.friendlyRevivedByEnemyThisRoundRef != null)
							ValueTrackerManager.me.friendlyRevivedByEnemyThisRoundRef.value++;
					}
				}
			}

			CombatPerCardStatsTracker.Me?.RecordRevive(myCardScript, targetCardScript);
		}
		if (revivedCards.Count == 0) return;
		if (oncePerRound > 0) _oncePerRoundSuccesses++; // charge spent only on an actual revive; empty-grave fizzles keep it

		// 2. Snapshot post-move indices BEFORE raising awaken events: reactive chains
		// (awaken -> effects) may modify deck order before animation playback.
		// Physical reordering stays deferred to RecorderAnimationPlayer.ApplyAnimationResult
		// (same invariant as BuryEffect/StageEffect).
		var revivedTargetIndices = new List<int>();
		foreach (var card in revivedCards)
		{
			int idx = _combinedDeck.IndexOf(card);
			revivedTargetIndices.Add(idx >= 0 ? idx : _combinedDeck.Count - 1);
		}

		// 3. Capture animation requests BEFORE raising events: reactions to onMeRevived may
		//    close the current recorder before our requests are written (BuryEffect lesson).
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		string reqInfo = "ReviveBatch cards=" + revivedCards.Count + " indices=" + string.Join(",", revivedTargetIndices) + " deckSize=" + _combinedDeck.Count;
		TestManager.Log("[ReviveEffect] Capture request to recorder=" + (recorder != null ? "chain#" + recorder.chainID + "[" + recorder.cardObject.name + "]" : "null") + " " + reqInfo);
		if (recorder != null)
		{
			if (delayedRevive)
			{
				// Per-card MoveToIndex (BuryEffect bounce shape): the Start Card tail is not
				// the deck top, so the pop-up-peak batch helper does not apply.
				for (int i = 0; i < revivedCards.Count; i++)
				{
					recorder.TryAddAnimationRequest(new AnimationRequest {
						type = AnimationRequestType.MoveToIndex,
						targetCard = revivedCards[i],
						targetIndex = revivedTargetIndices[i],
						duration = CombatUXManager.me != null ? CombatUXManager.me.deckMoveArcDuration : 0.5f,
						useArc = true
					});
				}
			}
			else
			{
				recorder.TryAddAnimationRequest(new AnimationRequest {
					type = AnimationRequestType.MoveToTopPopUpBatch,
					targetCards = new List<GameObject>(revivedCards),
					targetIndices = revivedTargetIndices,
					snapshotDeckSize = _combinedDeck.Count,
					duration = CombatUXManager.me != null ? CombatUXManager.me.deckMoveArcDuration : 0.5f,
					useArc = true
				});
			}
		}

		// 4. Raise awaken events in logic phase. onMeRevived is raised ONLY from this path:
		//    Stage / bounce / R2 placement never fire the awaken family.
		foreach (var card in revivedCards)
		{
			combatManager.lastCardRevived = card.GetComponent<CardScript>();
			GameEventStorage.me.onMeRevived.RaiseSpecific(card);
			GameEventStorage.me.onAnyCardRevived.Raise();
			var cardScript = card.GetComponent<CardScript>();
			if (GameEventStorage.me.onFriendlyCardRevived != null)
			{
				if (cardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
				{
					GameEventStorage.me.onFriendlyCardRevived.RaiseOwner();
				}
				else
				{
					GameEventStorage.me.onFriendlyCardRevived.RaiseOpponent();
				}
			}
		}
	}
}
