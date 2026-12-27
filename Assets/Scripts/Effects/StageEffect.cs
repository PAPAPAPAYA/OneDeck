using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;

public class StageEffect : EffectScript
{
	private List<GameObject> _combinedDeck;

	[Header("Status Effect Stage Configuration")]
	public EnumStorage.StatusEffect statusEffectToCheck;

	[Header("Unified Target Selector")]
	[Tooltip("Shared selection config. Entry methods force their historical side, filter and sort locks at runtime. StageCardWithMostStatusEffect layers the status-count picker on top of the same pool.")]
	public CardSelector targetSelector = new CardSelector();

	[Header("Based on IntSO")]
	[Tooltip("IntSO used when this card belongs to the owner/player")]
	public IntSO ownerIntSO;
	[Tooltip("IntSO used when this card belongs to the enemy")]
	public IntSO enemyIntSO;

	private int GetCardIndexInCombinedDeck(GameObject card)
	{
		_combinedDeck = combatManager.combinedDeckZone;
		return _combinedDeck.IndexOf(card);
	}

	private bool IsCardAtTop(GameObject card)
	{
		int index = GetCardIndexInCombinedDeck(card);
		return index >= 0 && index == _combinedDeck.Count - 1;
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

	public void StageSelf()
	{
		_combinedDeck = combatManager.combinedDeckZone;
		if (IsCardAtTop(myCard)) return;
		StageChosenCards(new List<GameObject> { myCard }, 1);
	}

	public void StageCardsWithTag(int amount)
	{
		StageCardsWithTagViaSelector(amount);
	}

	public void StageMyCards(int amount)
	{
		StageMyCardsViaSelector(amount);
	}

	public void StageMyTokens(int amount)
	{
		StageMyTokensViaSelector(amount);
	}

	public void StageMyCardsWithTag(int amount)
	{
		StageMyCardsWithTagViaSelector(amount);
	}

	public void StageTheirCardsWithTag(int amount)
	{
		StageTheirCardsWithTagViaSelector(amount);
	}

	public void StageAllFriendlyMinion(string targetCardTypeID)
	{
		StageAllFriendlyMinionViaSelector(targetCardTypeID);
	}

	public void StageMyCards_BasedOnIntSO()
	{
		IntSO intSO = myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef
			? ownerIntSO
			: enemyIntSO;

		if (intSO == null) return;
		StageMyCards(intSO.value);
	}

	public void StageTheirSpecificCard(string targetCardTypeID)
	{
		StageTheirSpecificCardViaSelector(targetCardTypeID);
	}

	public void StageCardWithMostStatusEffect()
	{
		var spec = BuildStageSpecBase();
		spec.zone = CardSelector.SelectorZone.DeckSide;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludePassive = true;
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any;
		spec.tagFilter = null;
		var eligibleCards = SelectStagePool(spec);
		if (eligibleCards.Count == 0) return;

		int maxCount = -1;
		foreach (var card in eligibleCards)
		{
			var cardScript = card.GetComponent<CardScript>();
			int count = EnumStorage.GetStatusEffectCount(cardScript.myStatusEffects, statusEffectToCheck);
			if (count > maxCount) maxCount = count;
		}

		var topCards = new List<GameObject>();
		foreach (var card in eligibleCards)
		{
			var cardScript = card.GetComponent<CardScript>();
			if (EnumStorage.GetStatusEffectCount(cardScript.myStatusEffects, statusEffectToCheck) == maxCount)
				topCards.Add(card);
		}
		topCards = UtilityFuncManagerScript.ShuffleList(topCards);
		StageChosenCards(topCards, 1);
	}

	public void StageCardWithMaxAttack()
	{
		StageCardWithMaxAttackViaSelector();
	}
	#region CardSelector path (Step 3, plan §3.3)

	/// <summary>
	/// Base spec for Stage pool entries. zone stays Anywhere ON PURPOSE: legacy stage pools do
	/// NOT pre-filter the grave side — the StageChosenCards choke (RemoveAll below Start Card)
	/// drops those candidates after selection, and pre-filtering here would change how many
	/// cards survive to the amount clamp. Only StageCardWithMaxAttack pre-filters (its legacy
	/// loop excludes below-Start-Card cards before picking), so it overrides to DeckSide.
	/// excludeTopSlot mirrors IsCardAtTop, present on every legacy pool entry.
	/// </summary>
	private CardSelector BuildStageSpecBase()
	{
		var spec = targetSelector != null ? targetSelector.Clone() : new CardSelector();
		spec.zone = CardSelector.SelectorZone.Anywhere;
		spec.excludeTopSlot = true;
		spec.excludeBottomSlot = false;
		spec.includeRevealZone = false;
		return spec;
	}

	private List<GameObject> SelectStagePool(CardSelector spec)
	{
		int startCardIndex;
		_combinedDeck = combatManager.combinedDeckZone;
		return CardSelectorSolver.Select(_combinedDeck, myCardScript, spec, out startCardIndex);
	}

	private void StageMyCardsViaSelector(int amount)
	{
		var spec = BuildStageSpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludePassive = true;
		spec.tagFilter = null;
		StageChosenCards(SelectStagePool(spec), amount);
	}

	private void StageMyTokensViaSelector(int amount)
	{
		var spec = BuildStageSpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.minionMode = CardSelector.SelectorMinion.Only; // legacy parity: isMinion as a positive predicate
		spec.excludePassive = true;
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity: no creatureFilter here
		spec.tagFilter = null;
		StageChosenCards(SelectStagePool(spec), amount); // excludeSelf from the serialized spec
	}

	private void StageMyCardsWithTagViaSelector(int amount)
	{
		var spec = BuildStageSpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludePassive = true;
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity: no creatureFilter here
		spec.requireTagMatch = true;
		StageChosenCards(SelectStagePool(spec), amount); // tagFilter + excludeSelf from the serialized spec
	}

	private void StageCardsWithTagViaSelector(int amount)
	{
		var spec = BuildStageSpecBase();
		spec.side = CardSelector.SelectorSide.Both;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludePassive = true;
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity
		spec.requireTagMatch = true;
		StageChosenCards(SelectStagePool(spec), amount);
	}

	private void StageTheirCardsWithTagViaSelector(int amount)
	{
		var spec = BuildStageSpecBase();
		spec.side = CardSelector.SelectorSide.Enemy;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludePassive = true;
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity
		spec.requireTagMatch = true;
		StageChosenCards(SelectStagePool(spec), amount);
	}

	private void StageAllFriendlyMinionViaSelector(string targetCardTypeID)
	{
		var spec = BuildStageSpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.minionMode = CardSelector.SelectorMinion.Only;
		spec.excludePassive = true;
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity
		spec.tagFilter = null;
		spec.sort = CardSelector.SelectorSort.KeepOrder;            // legacy parity: no shuffle
		spec.typeIDFilter = string.IsNullOrEmpty(targetCardTypeID) ? "" : targetCardTypeID; // method param overrides
		var pool = SelectStagePool(spec);
		StageChosenCards(pool, pool.Count);
	}

	private void StageTheirSpecificCardViaSelector(string targetCardTypeID)
	{
		if (string.IsNullOrEmpty(targetCardTypeID))
		{
			// Legacy parity: an empty param matches no cardTypeID at all → the failure path.
			return;
		}
		var spec = BuildStageSpecBase();
		spec.side = CardSelector.SelectorSide.Enemy;
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludePassive = true;
		spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; // legacy parity
		spec.tagFilter = null;
		spec.typeIDFilter = targetCardTypeID; // method param overrides
		var pool = SelectStagePool(spec);
		if (pool.Count == 0)
		{
			return;
		}
		StageChosenCards(pool, 1);
	}

	private void StageCardWithMaxAttackViaSelector()
	{
		var spec = BuildStageSpecBase();
		spec.zone = CardSelector.SelectorZone.DeckSide; // legacy parity: this picker pre-filters the grave side
		spec.minionMode = CardSelector.SelectorMinion.Exclude;
		spec.excludePassive = true;
		spec.tagFilter = null;
		spec.sort = CardSelector.SelectorSort.MaxAttack;
		var pool = SelectStagePool(spec); // side + creatureFilter from the serialized spec
		if (pool.Count <= 0) return;
		StageChosenCards(new List<GameObject> { pool[0] }, 1); // excludeSelf from the serialized spec
	}

	#endregion

	private void StageChosenCards(List<GameObject> cardsToStage, int amount)
	{
		// Grave-side exclusion: single choke point for every stage path
		// (pools, StageSelf, future methods). Cards below the Start Card — including
		// cards not in the deck at all (reveal zone / exiled, IndexOf == -1) — are out
		// of reach; revive remains the only grave-side channel. The max-picking pools
		// pre-filter as well so "best eligible" is chosen among stage-able cards.
		cardsToStage.RemoveAll(IsCardBelowStartCard);
		amount = Mathf.Clamp(amount, 0, cardsToStage.Count);
		if (amount == 0) return;

		// 1. First modify logical list, and collect successfully moved cards
		var stagedCards = new List<GameObject>();
		for (var i = 0; i < amount; i++)
		{
			var targetCard = cardsToStage[i];
			var targetCardScript = targetCard.GetComponent<CardScript>();

			if (_combinedDeck.Contains(targetCard))
			{
				_combinedDeck.Remove(targetCard);
				_combinedDeck.Add(targetCard);
				stagedCards.Add(targetCard);

				if (ValueTrackerManager.me != null)
				{
					if (targetCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
					{
						if (ValueTrackerManager.me.stagedOwnerRef != null)
							ValueTrackerManager.me.stagedOwnerRef.value++;
					}
					else
					{
						if (ValueTrackerManager.me.stagedEnemyRef != null)
							ValueTrackerManager.me.stagedEnemyRef.value++;
					}
				}

			}
		}
		
		// VISUAL-FIX(2026-06-13): Remove logic-phase deck sync in Stage to fix SlotIn index corruption
		//   Cause:    SyncPhysicalCardsWithCombinedDeck in logic phase pre-moves physical cards to final
		//             positions, so a preceding consume effect's SlotInBatch queries the wrong top index.
		//             Example: PREMATURE consumes JU_ON's curse Power, then Stage moves JU_ON to top;
		//             SlotInBatch would land on the already-staged position instead of the original one.
		//   Fix:      Physical deck reordering is deferred to RecorderAnimationPlayer via ApplyAnimationResult.
		//   Affects:  StageEffect, ApplyAnimationResult, RecorderAnimationPlayer
		//   Regress:  PREMATURE + JU_ON: verify PopUp/Projectile/SlotIn/Stage arc sequence is correct.
		//   Related:  PRD stage-sync-removal-ju-on-slot-in-2026-06-13
		string deckBefore = "";
		for (int i = 0; i < _combinedDeck.Count; i++)
		{
			var cs = _combinedDeck[i].GetComponent<CardScript>();
			deckBefore += "[" + i + "]" + (cs != null ? cs.gameObject.name : "null") + " ";
		}
		TestManager.Log("[StageEffect] StageChosenCards combinedDeck AFTER logic move: " + deckBefore + " | revealZone=" + (combatManager.revealZone != null ? combatManager.revealZone.name : "null") + " staged=" + stagedCards.Count);

		// VISUAL-FIX(2026-05-15): Stage reactive chain causes wrong animation target index
		//   Cause:    Reactive effects (e.g. onMeStaged -> BurySelf) may modify deck order after stage logic
		//             but before animation playback; snapshot preserves correct post-stage indices
		//   Affects:  StageEffect, reactive chains, ApplyAnimationResult
		//   Regress:  Reveal a card that stages another card which has onMeStaged -> BurySelf
		//   Related:  Card_RisingFlame, any card with reactive Stage/Bury
		var stagedTargetIndices = new List<int>();
		foreach (var card in stagedCards)
		{
			int idx = _combinedDeck.IndexOf(card);
			stagedTargetIndices.Add(idx >= 0 ? idx : _combinedDeck.Count - 1);
		}

		// 2. Trigger card staged event (already in logic phase)
		foreach (var card in stagedCards)
		{
			GameEventStorage.me.onMeStaged.RaiseSpecific(card);
		}

		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		string recorderInfo = recorder != null ? "chain#" + recorder.chainID + "[" + recorder.cardObject.name + "]" : "null";
		string reqInfo = "StagePopUpSlotIn cards=" + stagedCards.Count + " indices=" + string.Join(",", stagedTargetIndices) + " deckSize=" + _combinedDeck.Count;
		TestManager.Log("[StageEffect] Capture request to recorder=" + recorderInfo + " " + reqInfo);
		if (recorder != null)
		{
			recorder.TryAddAnimationRequest(new AnimationRequest {
				type = AnimationRequestType.MoveToTopPopUpBatch,
				targetCards = stagedCards,
				targetIndices = stagedTargetIndices,
				snapshotDeckSize = _combinedDeck.Count,
				duration = CombatUXManager.me != null ? CombatUXManager.me.deckMoveArcDuration : 0.5f,
				useArc = true
			});
		}
	}
}
