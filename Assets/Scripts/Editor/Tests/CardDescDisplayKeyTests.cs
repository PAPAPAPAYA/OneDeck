using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for CardScript.GetCardDescDisplayKey — the change-detection key that lets
/// CardPhysObjScript skip the per-frame (allocating) GetCardDescForDisplay() whenever the
/// rendered description cannot have changed. A key that misses an input would freeze a stale
/// card face, so every input of the dynamic description gets a change case here.
/// </summary>
public class CardDescDisplayKeyTests : HeadlessCombatTestFixture
{
	[Test]
	public void Key_IsStableWhenNothingChanges()
	{
		var card = CreateCard(true, "Card");
		var cs = card.GetComponent<CardScript>();
		cs.cardDesc = "Deal <dmg> damage";

		int first = cs.GetCardDescDisplayKey();
		int second = cs.GetCardDescDisplayKey();

		Assert.AreEqual(first, second, "Unchanged inputs must produce an identical key (the per-frame fast path)");
	}

	[Test]
	public void Key_ChangesWhenStatusEffectsChange()
	{
		var card = CreateCard(true, "Card");
		var cs = card.GetComponent<CardScript>();
		cs.cardDesc = "Deal <dmg> damage";
		int before = cs.GetCardDescDisplayKey();

		cs.myStatusEffects.Add(EnumStorage.StatusEffect.Power);

		Assert.AreNotEqual(before, cs.GetCardDescDisplayKey(), "Power changes the resolved <dmg> value");
	}

	[Test]
	public void Key_ChangesWhenDisplaySnapshotStartsAndCommits()
	{
		var card = CreateCard(true, "Card");
		var cs = card.GetComponent<CardScript>();
		cs.cardDesc = "Deal <dmg> damage";
		int live = cs.GetCardDescDisplayKey();

		cs.SnapshotDisplayState();
		int snapshot = cs.GetCardDescDisplayKey();
		Assert.AreNotEqual(live, snapshot, "Entering the display snapshot swaps the source list/description");

		cs.CommitDisplayState();
		Assert.AreNotEqual(snapshot, cs.GetCardDescDisplayKey(), "Committing the snapshot returns to the live description");
	}

	[Test]
	public void Key_ChangesWhenCardDescIsReplaced()
	{
		var card = CreateCard(true, "Card");
		var cs = card.GetComponent<CardScript>();
		cs.cardDesc = "Deal 1 damage";
		int before = cs.GetCardDescDisplayKey();

		cs.cardDesc = "Deal 2 damage";

		Assert.AreNotEqual(before, cs.GetCardDescDisplayKey(), "A different description string must invalidate the key");
	}

	[Test]
	public void Key_ChangesWhenHpAlterBaseDamageChanges()
	{
		var card = CreateCard(true, "Card");
		var cs = card.GetComponent<CardScript>();
		cs.cardDesc = "Deal <dmg> damage";

		var effectObj = CreateGameObject("HPAlterEffect");
		effectObj.transform.SetParent(card.transform);
		var hpAlter = effectObj.AddComponent<HPAlterEffect>();
		hpAlter.baseDmg = CreateScriptableObject<IntSO>();
		hpAlter.baseDmg.value = 3;

		int before = cs.GetCardDescDisplayKey();
		hpAlter.baseDmg.value = 5;

		Assert.AreNotEqual(before, cs.GetCardDescDisplayKey(), "The resolved <dmg> number is part of the rendered text");
	}

	[Test]
	public void Key_ChangesWhenDynamicDeckCounterChanges()
	{
		var card = CreateCard(true, "Card");
		var cs = card.GetComponent<CardScript>();
		cs.cardDesc = "Deal <dmg> damage";

		ValueTrackerManager.totalPowerCountInDeckRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.totalPowerCountInDeckRef.value = 1;
		int before = cs.GetCardDescDisplayKey();

		ValueTrackerManager.totalPowerCountInDeckRef.value = 2;

		Assert.AreNotEqual(before, cs.GetCardDescDisplayKey(), "The dynamic suffix reads live deck counters");
	}
}
