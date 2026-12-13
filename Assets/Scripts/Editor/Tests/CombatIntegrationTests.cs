using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class CombatIntegrationTests : HeadlessCombatTestFixture
{
	private const string StartCardPrefabPath = "Assets/Prefabs/Cards/System/StartCard.prefab";
	private const string FatiguePrefabPath = "Assets/Prefabs/Cards/System/Fatigue.prefab";

	[Test]
	public void FullRound_RevealTriggerAndPlaceToBottom()
	{
		var playerCard = CreateCard(true, "PlayerCard");
		var enemyCard = CreateCard(false, "EnemyCard");
		var startCard = CreateStartCard();

		CombatManager.playerDeck = CreateDeckSO(new List<GameObject> { playerCard });
		CombatManager.enemyDeck = CreateDeckSO(new List<GameObject> { enemyCard });
		CombatManager.startCardPrefab = startCard;

		CombatManager.GatherDecks();
		Assert.AreEqual(3, CombatManager.combinedDeckZone.Count, "Should have 3 cards after gather");

		var revealed = RevealTopCard();
		Assert.IsNotNull(revealed);
		Assert.IsTrue(revealed.isStartCard, "First reveal should be Start Card");
		Assert.AreEqual(2, CombatManager.combinedDeckZone.Count);

		PutRevealedCardToBottom();
		Assert.IsNull(CombatManager.revealZone);
		Assert.AreEqual(3, CombatManager.combinedDeckZone.Count);
		Assert.IsTrue(CombatManager.combinedDeckZone[0].GetComponent<CardScript>().isStartCard, "Start Card should be at bottom");

		var nextRevealed = RevealTopCard();
		Assert.IsNotNull(nextRevealed);
		Assert.IsFalse(nextRevealed.isStartCard, "Second reveal should be normal card");
		Assert.AreEqual(2, CombatManager.combinedDeckZone.Count);
	}

	/// <summary>
	/// The real Start Card prefab drives the round boundary: serialized container, production
	/// shuffle effect, Rng deck shuffle, round counter reset. The old version of this test
	/// hand-rolled the shuffle and asserted its own operations, so it could never fail.
	/// </summary>
	[Test]
	public void StartCardReveal_RealPrefab_AdvancesRoundAndReshuffles()
	{
		var playerCard = CreateCard(true, "PlayerCard");
		var enemyCard = CreateCard(false, "EnemyCard");
		var startCardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StartCardPrefabPath);
		Assert.IsNotNull(startCardPrefab, "Start Card prefab missing: " + StartCardPrefabPath);

		CombatManager.playerDeck = CreateDeckSO(new List<GameObject> { playerCard });
		CombatManager.enemyDeck = CreateDeckSO(new List<GameObject> { enemyCard });
		CombatManager.startCardPrefab = startCardPrefab;
		CombatManager.roundNumRef.value = 0;
		CombatManager.cardsRevealedThisRound = 0;

		int roundStarts = 0;
		RegisterEventCallback(GameEventStorage.beforeRoundStart, () => roundStarts++);

		CombatManager.GatherDecks();
		BridgeAllCards();

		var revealed = RevealTopCard();
		Assert.IsTrue(revealed.isStartCard, "the Start Card is the first reveal");

		// Production invokes the Start Card's serialized container directly; the shuffle
		// request's onComplete raises the round-start event, which NullVisuals never plays.
		var container = CombatManager.revealZone.GetComponentInChildren<CostNEffectContainer>();
		Assert.IsNotNull(container, "Start Card prefab must carry a CostNEffectContainer");
		var result = container.InvokeEffectEvent();
		Assert.IsTrue(result.success, "the Start Card effect must pass its cost check");
		EffectChainManager.Me.CloseOpenedChain();
		CombatManager.OnStartCardShuffleAnimationComplete();

		Assert.AreEqual(1, CombatManager.roundNumRef.value, "the shuffle increments the round");
		Assert.AreEqual(0, CombatManager.cardsRevealedThisRound, "the shuffle resets the per-round reveal count");
		Assert.AreEqual(3, CombatManager.combinedDeckZone.Count, "all cards stay in the deck after the shuffle");
		Assert.AreEqual(1, roundStarts, "beforeRoundStart fires exactly once after the shuffle");
		Assert.IsTrue(CombatManager.combinedDeckZone[0].GetComponent<CardScript>().isStartCard,
			"AlwaysBottom keeps the Start Card at index 0 (last revealed)");
	}

	/// <summary>
	/// Exercises the production reveal-count fatigue clock (CombatManager.CheckFatigueByRevealCount,
	/// called inside RevealNextCardCore). The old test only counted reveals and never triggered
	/// fatigue at all.
	/// </summary>
	[Test]
	public void Fatigue_RevealThreshold_InjectsOneCardPerSide()
	{
		var fatiguePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FatiguePrefabPath);
		Assert.IsNotNull(fatiguePrefab, "Fatigue prefab missing: " + FatiguePrefabPath);
		CombatManager.cardToAddWhenOvertime = fatiguePrefab;
		CombatManager.fatigueRevealThreshold = 3;
		CombatManager.fatigueAmount = 1;
		CombatManager.overtimeRoundThreshold = 9999; // isolate the reveal-count clock

		for (int i = 0; i < 4; i++)
		{
			CombatManager.combinedDeckZone.Add(CreateCard(true, "Card" + i));
		}

		RevealTopCard();
		RevealTopCard();
		CheckFatigueByRevealCount();
		Assert.AreEqual(0, CountFatigueCards(), "below the threshold nothing is injected");

		RevealTopCard();
		CheckFatigueByRevealCount();
		Assert.AreEqual(2, CountFatigueCards(),
			"threshold hit: one fatigue card per side (fatigueAmount 1 x 2 sides)");
		Assert.AreEqual(3, CombatManager.combinedDeckZone.Count,
			"one un-revealed card plus two injected fatigue cards");

		RevealTopCard();
		CheckFatigueByRevealCount();
		Assert.AreEqual(2, CountFatigueCards(),
			"the reveal-count clock fires only when totalCardsRevealed equals the threshold");
	}

	private int CountFatigueCards()
	{
		int count = 0;
		foreach (var card in CombatManager.combinedDeckZone)
		{
			if (card != null && card.name.Contains("Fatigue")) count++;
		}
		return count;
	}

	[Test]
	public void RevealZone_NullAfterExileIsANoOpForTheNextTrigger()
	{
		var card = CreateCard(true, "ExileCard");
		CombatManager.combinedDeckZone.Add(card);

		RevealTopCard();
		Assert.AreEqual(card, CombatManager.revealZone);

		var exile = CreateEffect<ExileEffect>(card);
		EffectChainManager.MakeANewEffectRecorder(card, exile.gameObject);
		exile.ExileSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.IsNull(CombatManager.revealZone, "revealZone should be null after exiling revealed card");
		Assert.AreEqual(0, CombatManager.combinedDeckZone.Count, "Deck should be empty");

		Assert.DoesNotThrow(() => TriggerRevealedCard(),
			"TriggerRevealedCard with a null revealZone must not crash");
		Assert.AreEqual(0, CombatManager.combinedDeckZone.Count, "the empty deck stays empty");
	}

	[Test]
	public void MultipleReveals_DecrementCombinedDeckCorrectly()
	{
		for (int i = 0; i < 5; i++)
		{
			CombatManager.combinedDeckZone.Add(CreateCard(i % 2 == 0, "Card" + i));
		}

		Assert.AreEqual(5, CombatManager.combinedDeckZone.Count);

		RevealTopCard();
		Assert.AreEqual(4, CombatManager.combinedDeckZone.Count);
		Assert.IsNotNull(CombatManager.revealZone);

		PutRevealedCardToBottom();
		Assert.AreEqual(5, CombatManager.combinedDeckZone.Count);
		Assert.IsNull(CombatManager.revealZone);

		RevealTopCard();
		Assert.AreEqual(4, CombatManager.combinedDeckZone.Count);
	}

	[Test]
	public void DeckOrder_AfterBuryAndReveal_IsCorrect()
	{
		var cardA = CreateCard(true, "A");
		var cardB = CreateCard(true, "B");
		var cardC = CreateCard(true, "C");

		CombatManager.combinedDeckZone.Add(cardA);
		CombatManager.combinedDeckZone.Add(cardB);
		CombatManager.combinedDeckZone.Add(cardC);

		RevealTopCard();
		Assert.AreEqual(cardC, CombatManager.revealZone);
		Assert.AreEqual(2, CombatManager.combinedDeckZone.Count);

		PutRevealedCardToBottom();
		Assert.AreEqual(cardC, CombatManager.combinedDeckZone[0]);
		Assert.AreEqual(cardA, CombatManager.combinedDeckZone[1]);
		Assert.AreEqual(cardB, CombatManager.combinedDeckZone[2]);

		RevealTopCard();
		Assert.AreEqual(cardB, CombatManager.revealZone);
		Assert.AreEqual(2, CombatManager.combinedDeckZone.Count);
		Assert.AreEqual(cardC, CombatManager.combinedDeckZone[0]);
		Assert.AreEqual(cardA, CombatManager.combinedDeckZone[1]);
	}
}
