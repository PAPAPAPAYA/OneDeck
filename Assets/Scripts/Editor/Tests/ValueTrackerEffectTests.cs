using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Effects;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEngine;

public class ValueTrackerEffectTests : HeadlessCombatTestFixture
{
	#region Bury Count Tracking

	[Test]
	public void BuryMyCards_IncrementsOwnerBuriedCount()
	{
		var buryCaster = CreateCard(true, "BuryCaster");
		var padding = CreateCard(true, "Padding");
		var friendly1 = CreateCard(true, "Friendly1");
		var friendly2 = CreateCard(true, "Friendly2");
		CombatManager.combinedDeckZone.Add(padding);
		CombatManager.combinedDeckZone.Add(friendly1);
		CombatManager.combinedDeckZone.Add(friendly2);

		var buryEffect = CreateEffect<BuryEffect>(buryCaster);

		EffectChainManager.MakeANewEffectRecorder(buryCaster, buryEffect.gameObject);
		buryEffect.BuryMyCards(2);
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(2, ValueTrackerManager.ownerCardsBuriedCountRef.value, "Burying 2 friendly cards should increment ownerCardsBuriedCountRef by 2");
		Assert.AreEqual(0, ValueTrackerManager.enemyCardsBuriedCountRef.value, "Enemy buried count should remain 0");
	}

	[Test]
	public void BuryTheirCards_IncrementsEnemyBuriedCount()
	{
		var buryCaster = CreateCard(true, "BuryCaster");
		var padding = CreateCard(false, "Padding");
		var enemy1 = CreateCard(false, "Enemy1");
		var enemy2 = CreateCard(false, "Enemy2");
		CombatManager.combinedDeckZone.Add(padding);
		CombatManager.combinedDeckZone.Add(enemy1);
		CombatManager.combinedDeckZone.Add(enemy2);

		var buryEffect = CreateEffect<BuryEffect>(buryCaster);

		EffectChainManager.MakeANewEffectRecorder(buryCaster, buryEffect.gameObject);
		buryEffect.BuryTheirCards(2);
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(0, ValueTrackerManager.ownerCardsBuriedCountRef.value, "Owner buried count should remain 0");
		Assert.AreEqual(2, ValueTrackerManager.enemyCardsBuriedCountRef.value, "Burying 2 enemy cards should increment enemyCardsBuriedCountRef by 2");
	}

	[Test]
	public void BuryMixedCards_IncrementsBothCounts()
	{
		var buryCaster = CreateCard(true, "BuryCaster");
		var padding = CreateCard(true, "Padding");
		var friendly = CreateCard(true, "Friendly");
		var enemy = CreateCard(false, "Enemy");
		CombatManager.combinedDeckZone.Add(padding);
		CombatManager.combinedDeckZone.Add(friendly);
		CombatManager.combinedDeckZone.Add(enemy);

		var buryEffect = CreateEffect<BuryEffect>(buryCaster);

		EffectChainManager.MakeANewEffectRecorder(buryCaster, buryEffect.gameObject);
		buryEffect.BuryMyCards(1);
		EffectChainManager.Me.CloseOpenedChain();

		EffectChainManager.MakeANewEffectRecorder(buryCaster, buryEffect.gameObject);
		buryEffect.BuryTheirCards(1);
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ValueTrackerManager.ownerCardsBuriedCountRef.value);
		Assert.AreEqual(1, ValueTrackerManager.enemyCardsBuriedCountRef.value);
	}

	#endregion

}
