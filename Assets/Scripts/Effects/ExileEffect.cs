using System;
using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;

public class ExileEffect : EffectScript
{
	private List<GameObject> _combinedDeck;

		[Header("Based on IntSO")]
	[Tooltip("IntSO used when this card belongs to the owner/player")]
	public IntSO ownerIntSO;
	[Tooltip("IntSO used when this card belongs to the enemy")]
	public IntSO enemyIntSO;

	[Header("Unified Target Selector")]
	[Tooltip("Shared selection config. Entry methods force their legacy zone, side, minion, passive and tag locks at runtime. Exile does not exclude the source card.")]
	public CardSelector targetSelector = new CardSelector();

	public void ExileSelf()
	{
		_combinedDeck = combatManager.combinedDeckZone;
		var cardsToExile = new List<GameObject> { myCard };
		ExileChosenCards(cardsToExile, 1);
	}


	public void ExileMyCards(int amount)
	{
		ExileCardsFromSelector(amount, CardSelector.SelectorSide.Friendly, excludePassive: true, minionOnly: false);
	}

	public void ExileTheirCards(int amount)
	{
		ExileCardsFromSelector(amount, CardSelector.SelectorSide.Enemy, excludePassive: true, minionOnly: false);
	}

	public void ExileRandomCards(int amount)
	{
		ExileCardsFromSelector(amount, CardSelector.SelectorSide.Both, excludePassive: true, minionOnly: false);
	}

	public void ExileMyCardsWithTag(int amount)
	{
		ExileCardsWithTagFromSelector(amount, CardSelector.SelectorSide.Friendly);
	}

	public void ExileTheirCardsWithTag(int amount)
	{
		ExileCardsWithTagFromSelector(amount, CardSelector.SelectorSide.Enemy);
	}

	public void ExileCardsWithTag(int amount)
	{
		ExileCardsWithTagFromSelector(amount, CardSelector.SelectorSide.Both);
	}

	public void ExileMyMinions(int amount)
	{
		ExileCardsFromSelector(amount, CardSelector.SelectorSide.Friendly, excludePassive: false, minionOnly: true);
	}

	public void ExileTheirMinions(int amount)
	{
		ExileCardsFromSelector(amount, CardSelector.SelectorSide.Enemy, excludePassive: false, minionOnly: true);
	}

	public void ExileMyCardsWithTypeID(int amount)
	{
		var spec = BuildExileSpecBase();
		spec.side = CardSelector.SelectorSide.Friendly;
		spec.excludePassive = false;
		spec.tagFilter = null;
		if (string.IsNullOrEmpty(spec.typeIDFilter)) return;
		int startCardIndex;
		_combinedDeck = combatManager.combinedDeckZone;
		ExileChosenCards(CardSelectorSolver.Select(_combinedDeck, myCardScript, spec, out startCardIndex), amount);
	}

	public virtual void ExileMyCards_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		if (intSO.value <= 0) return;

		ExileMyCards(intSO.value);
	}

	public virtual void ExileTheirCards_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		if (intSO.value <= 0) return;

		ExileTheirCards(intSO.value);
	}

	#region Selector-backed exile methods

	private CardSelector BuildExileSpecBase()
	{
		var spec = targetSelector != null ? targetSelector.Clone() : new CardSelector();
		spec.zone = CardSelector.SelectorZone.Anywhere;
		spec.excludeSelf = false;
		spec.minionMode = CardSelector.SelectorMinion.Any;
		spec.excludeBottomSlot = false;
		spec.excludeTopSlot = false;
		spec.includeRevealZone = false;
		return spec;
	}

	private void ExileCardsFromSelector(int amount, CardSelector.SelectorSide side, bool excludePassive, bool minionOnly)
	{
		var spec = BuildExileSpecBase();
		spec.side = side;
		spec.excludePassive = excludePassive;
		spec.minionMode = minionOnly ? CardSelector.SelectorMinion.Only : CardSelector.SelectorMinion.Any;
		spec.tagFilter = null;
		int startCardIndex;
		_combinedDeck = combatManager.combinedDeckZone;
		ExileChosenCards(CardSelectorSolver.Select(_combinedDeck, myCardScript, spec, out startCardIndex), amount);
	}

	private void ExileCardsWithTagFromSelector(int amount, CardSelector.SelectorSide side)
	{
		var spec = BuildExileSpecBase();
		spec.side = side;
		spec.excludePassive = true;
		spec.requireTagMatch = true;
		int startCardIndex;
		_combinedDeck = combatManager.combinedDeckZone;
		ExileChosenCards(CardSelectorSolver.Select(_combinedDeck, myCardScript, spec, out startCardIndex), amount);
	}

	#endregion


	private void ExileChosenCards(List<GameObject> cardsToExile, int amount)
	{
		amount = Mathf.Clamp(amount, 0, cardsToExile.Count);
		if (amount == 0) return;

		var exiledCards = new List<GameObject>();

		for (var i = 0; i < amount; i++)
		{
			var targetCard = cardsToExile[i];
			if (targetCard == null) continue;

			var targetCardScript = targetCard.GetComponent<CardScript>();
			if (targetCardScript == null) continue;

			// Clear reveal zone references if exiling the currently revealed card
			// (prevents the card from being put back into the deck on next click)
			if (combatManager.revealZone == targetCard)
			{
				combatManager.revealZone = null;
			}

			// Remove from combined deck in logic phase so SyncPhysicalCards sees correct state
			if (combatManager.combinedDeckZone.Contains(targetCard))
			{
				combatManager.combinedDeckZone.Remove(targetCard);
			}

			exiledCards.Add(targetCard);
		}

		// Trigger onFriendlyCardExiled event (check if friendly card was exiled)
		// Note the semantics: this fires only for SELF-SIDE exile (exiled card belongs to the
		// exiling side) and is delivered to that side — enemy-caused exile of my cards never
		// reaches my listeners, so self-exile fuel builds (EXILE_BERSERKER) bind this directly.
		foreach (var card in exiledCards)
		{
			var cardScript = card.GetComponent<CardScript>();
			bool isMyCard = cardScript.myStatusRef == myCardScript.myStatusRef;
			if (isMyCard)
			{
				// Last-exiled context (EXILE_BERSERKER batch guard): must be set BEFORE the
				// raises so every exile event sees the card it fires for.
				combatManager.lastCardExiled = cardScript;

				if (ValueTrackerManager.me != null)
				{
					if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
					{
						if (ValueTrackerManager.me.friendlyExiledByOwnerThisRoundRef != null)
							ValueTrackerManager.me.friendlyExiledByOwnerThisRoundRef.value++;
					}
					else
					{
						if (ValueTrackerManager.me.friendlyExiledByEnemyThisRoundRef != null)
							ValueTrackerManager.me.friendlyExiledByEnemyThisRoundRef.value++;
					}
				}

				if (GameEventStorage.me.onFriendlyCardExiled != null)
				{
					if (cardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
					{
						GameEventStorage.me.onFriendlyCardExiled.RaiseOwner();
					}
					else
					{
						GameEventStorage.me.onFriendlyCardExiled.RaiseOpponent();
					}
				}
			}
		}

		// VISUAL-FIX(2026-06-19): Remove logic-phase deck sync in Exile to align with Bury/Stage refactor
		//   Cause:    SyncPhysicalCardsWithCombinedDeck in logic phase rebuilds physicalCardsInDeck to
		//             match the post-exile logical deck, prematurely applying the final deck order and
		//             removing intermediate state needed by chained animations.
		//   Fix:      Physical deck removal is deferred to RecorderAnimationPlayer via
		//             ApplyAnimationResult(Destroy) during the animation phase.
		//   Affects:  ExileEffect, RecorderAnimationPlayer, ApplyAnimationResult
		//   Regress:  Reveal any Exile card; exile the currently revealed card; chain
		//             GiveStatusEffect -> Exile on the same target.
		//   Related:  PRD exile-effect-sync-removal-2026-06-19

		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder != null && exiledCards.Count > 0)
		{
			for (int i = 0; i < exiledCards.Count; i++)
			{
				bool isLast = (i == exiledCards.Count - 1);

				recorder.TryAddAnimationRequest(new AnimationRequest
				{
					type = AnimationRequestType.PopUp,
					targetCard = exiledCards[i]
				});

				recorder.TryAddAnimationRequest(new AnimationRequest
				{
					type = AnimationRequestType.Destroy,
					targetCard = exiledCards[i],
					onComplete = isLast ? (Action)(() => combatManager.visuals.UpdateAllPhysicalCardTargets()) : null
				});
			}
		}
	}
}
