using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Parity pins for HeadlessCombatTestFixture's reveal primitives. The fixture historically
/// mirrored production by hand and drifted: PutRevealedCardToBottom inserted at index 0 while
/// production (and HeadlessCombatRig, fixed 2026-09-20) routes through
/// CombatManager.ResolveGravePlacement, where a life-bearing card bounces to
/// startCardIndex + 1 and consumes one life. These tests fail if the mirror is reintroduced.
/// </summary>
public class HeadlessCombatTestFixtureParityTests : HeadlessCombatTestFixture
{
	[Test]
	public void PutToBottom_LifeCard_BouncesAboveStartCard_AndConsumesOneLife()
	{
		var startCard = CreateStartCard();
		var filler = CreateCard(true, "Filler");
		var lifeCard = CreateCard(true, "LifeCard");
		var lifeScript = lifeCard.GetComponent<CardScript>();
		lifeScript.lifeMax = 2;
		lifeScript.currentLife = 2;

		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Add(filler);
		CombatManager.combinedDeckZone.Add(lifeCard);

		Assert.AreSame(lifeCard.GetComponent<CardScript>(), RevealTopCard(),
			"the top card is the one revealed");
		PutRevealedCardToBottom();

		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(startCard), "the Start Card stays at the bottom");
		Assert.AreEqual(1, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"R2: a card with life left bounces to startCardIndex + 1, not the grave");
		Assert.AreEqual(2, CombatManager.combinedDeckZone.IndexOf(filler));
		Assert.AreEqual(1, lifeScript.currentLife, "the bounce consumes 1 life");
	}

	[Test]
	public void PutToBottom_LifelessCard_GoesToIndex0()
	{
		var startCard = CreateStartCard();
		var filler = CreateCard(true, "Filler");
		var plain = CreateCard(true, "PlainCard");

		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Add(filler);
		CombatManager.combinedDeckZone.Add(plain);

		RevealTopCard();
		PutRevealedCardToBottom();

		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(plain),
			"a card without life goes to the grave (index 0), below the Start Card");
		Assert.AreEqual(0, plain.GetComponent<CardScript>().currentLife);
	}

	[Test]
	public void PutToBottom_ExhaustedLife_GoesToIndex0()
	{
		var startCard = CreateStartCard();
		var lifeCard = CreateCard(true, "LifeCard");
		var lifeScript = lifeCard.GetComponent<CardScript>();
		lifeScript.lifeMax = 1;
		lifeScript.currentLife = 1;
		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Add(lifeCard);

		RevealTopCard();
		PutRevealedCardToBottom();
		Assert.AreEqual(1, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"the first bounce consumes the last life");
		Assert.AreEqual(0, lifeScript.currentLife);

		RevealTopCard();
		PutRevealedCardToBottom();
		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"once currentLife hits 0 the card stops bouncing and goes to the grave");
	}

	[Test]
	public void PutToBottom_NoStartCard_GoesToIndex0_WithoutConsumingLife()
	{
		var filler = CreateCard(true, "Filler");
		var lifeCard = CreateCard(true, "LifeCard");
		var lifeScript = lifeCard.GetComponent<CardScript>();
		lifeScript.lifeMax = 2;
		lifeScript.currentLife = 2;

		CombatManager.combinedDeckZone.Add(filler);
		CombatManager.combinedDeckZone.Add(lifeCard);

		RevealTopCard();
		PutRevealedCardToBottom();

		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"R13: with the Start Card unlocatable the card goes to the grave");
		Assert.AreEqual(2, lifeScript.currentLife,
			"production decrements life only when the bounce actually happens");
	}
}
