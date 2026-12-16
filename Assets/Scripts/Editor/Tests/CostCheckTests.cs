using NUnit.Framework;
using UnityEngine;

public class CostCheckTests : HeadlessCombatTestFixture
{

	[Test]
	public void IndexBeforeStartCard_Met_WhenCardIsBeforeStartCard()
	{
		var startCard = CreateStartCard();
		var testCard = CreateCard(true, "TestCard");

		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Insert(0, testCard);

		var cnt = CreateCostContainer(testCard);
		cnt.checkCostEvent.AddListener(() => cnt.CheckCost_IndexBeforeStartCard());

		var result = cnt.InvokeEffectEvent();

		Assert.IsTrue(result.success, "Cost should be met when card is before Start Card");
	}

	[Test]
	public void IndexBeforeStartCard_NotMet_WhenCardIsAfterStartCard()
	{
		var startCard = CreateStartCard();
		var testCard = CreateCard(true, "TestCard");

		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Add(testCard);

		var cnt = CreateCostContainer(testCard);
		cnt.checkCostEvent.AddListener(() => cnt.CheckCost_IndexBeforeStartCard());

		var result = cnt.InvokeEffectEvent();

		Assert.IsFalse(result.success, "Cost should not be met when card is after Start Card");
	}

	[Test]
	public void CounterCost_Met_WhenEnoughCounterStacks()
	{
		var card = CreateCard(true, "CounterCard");
		card.GetComponent<CardScript>().myStatusEffects.Add(EnumStorage.StatusEffect.Counter);
		card.GetComponent<CardScript>().myStatusEffects.Add(EnumStorage.StatusEffect.Counter);

		var cnt = CreateCostContainer(card);
		cnt.checkCostEvent.AddListener(() => cnt.CheckCost_Counter(2));

		var result = cnt.InvokeEffectEvent();

		Assert.IsTrue(result.success, "Counter cost should be met with 2 Counter stacks");
	}

	[Test]
	public void CounterCost_NotMet_WhenInsufficientCounter()
	{
		var card = CreateCard(true, "CounterCard");
		card.GetComponent<CardScript>().myStatusEffects.Add(EnumStorage.StatusEffect.Counter);

		var cnt = CreateCostContainer(card);
		cnt.checkCostEvent.AddListener(() => cnt.CheckCost_Counter(2));

		var result = cnt.InvokeEffectEvent();

		Assert.IsFalse(result.success, "Counter cost should not be met with only 1 Counter stack");
	}
}
