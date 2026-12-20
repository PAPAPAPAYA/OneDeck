using System.Collections.Generic;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// B (plan 4): the in-run shop pool is `ShopPoolRef INTERSECT unlocked` - default-open Commons plus
/// whatever the outer loop owns. The filter lives at the ShopManager call site; these tests cover the
/// query API and prove a board rolled from the filtered pool can never contain a locked card.
/// </summary>
public class ShopUnlockFilterTests : HeadlessCombatTestFixture
{
	private readonly List<GameObject> _created = new List<GameObject>();

	[TearDown]
	public void TearDownCreatedCards()
	{
		foreach (var go in _created)
		{
			if (go != null) Object.DestroyImmediate(go);
		}
		_created.Clear();
		MetaProgressStore.ResetForTests();
	}

	private CardScript MakeCard(string typeID, EnumStorage.Rarity rarity)
	{
		var card = CreateCard(true, "unlock_" + _created.Count, typeID);
		_created.Add(card);
		var script = card.GetComponent<CardScript>();
		script.rarity = rarity;
		return script;
	}

	[Test]
	public void DefaultOpenCommonsPass_LockedNonCommonsDoNot()
	{
		MetaProgressStore.ResetForTests();
		var common = MakeCard("UNLOCK_C1", EnumStorage.Rarity.Common);
		var ownedU = MakeCard("UNLOCK_U1", EnumStorage.Rarity.Uncommon);
		var lockedU = MakeCard("UNLOCK_U2", EnumStorage.Rarity.Uncommon);
		var ownedR = MakeCard("UNLOCK_R1", EnumStorage.Rarity.Rare);
		var lockedR = MakeCard("UNLOCK_R2", EnumStorage.Rarity.Rare);
		MetaProgressStore.Current.owned.Add("UNLOCK_U1");
		MetaProgressStore.Current.owned.Add("UNLOCK_R1");

		var filtered = PlayerMetaCache.FilterPool(new List<GameObject>
		{
			common.gameObject, ownedU.gameObject, lockedU.gameObject, ownedR.gameObject, lockedR.gameObject
		});

		CollectionAssert.AreEquivalent(
			new[] { common.gameObject, ownedU.gameObject, ownedR.gameObject }, filtered);
	}

	[Test]
	public void BoardRolledFromTheFilteredPool_NeverContainsALockedCard()
	{
		MetaProgressStore.ResetForTests();
		var pool = new List<GameObject>();
		for (int i = 0; i < 4; i++) pool.Add(MakeCard("UNLOCK_C" + i, EnumStorage.Rarity.Common).gameObject);
		pool.Add(MakeCard("UNLOCK_U_OWNED", EnumStorage.Rarity.Uncommon).gameObject);
		pool.Add(MakeCard("UNLOCK_U_LOCKED", EnumStorage.Rarity.Uncommon).gameObject);
		pool.Add(MakeCard("UNLOCK_R_OWNED", EnumStorage.Rarity.Rare).gameObject);
		pool.Add(MakeCard("UNLOCK_R_LOCKED", EnumStorage.Rarity.Rare).gameObject);
		MetaProgressStore.Current.owned.Add("UNLOCK_U_OWNED");
		MetaProgressStore.Current.owned.Add("UNLOCK_R_OWNED");

		var filtered = PlayerMetaCache.FilterPool(pool);
		Assert.AreEqual(6, filtered.Count, "4 commons + 2 owned");

		for (int seed = 0; seed < 20; seed++)
		{
			var board = ShopBoardPipeline.GenerateBoard(filtered, s => 1f, null, 0, 0f, 6, 0, true, false, new System.Random(seed));
			foreach (var go in board.cards)
			{
				var script = go.GetComponent<CardScript>();
				bool allowed = script.rarity == EnumStorage.Rarity.Common
					|| MetaProgressStore.Current.owned.Contains(script.cardTypeID);
				Assert.IsTrue(allowed, "a locked card reached the board: " + script.cardTypeID);
			}
		}
	}

	[Test]
	public void FilterKeepsObjectsWithoutACardScript()
	{
		var plain = CreateGameObject("unlock_plain");
		_created.Add(plain);
		var filtered = PlayerMetaCache.FilterPool(new List<GameObject> { plain });
		CollectionAssert.AreEqual(new[] { plain }, filtered);
	}

	[Test]
	public void TargetDependentCommonUtility_FilteredUntilFiveStableUncommonsAreOwned()
	{
		MetaProgressStore.ResetForTests();
		MetaBonuses.ResetForTests();
		var slot = MakeCard("UNLOCK_UTIL_SLOT_U", EnumStorage.Rarity.Common);
		slot.utilityKind = EnumStorage.UtilityKind.RaritySlotU;
		slot.isPassive = true;
		var income = MakeCard("UNLOCK_UTIL_INCOME", EnumStorage.Rarity.Common);
		income.utilityKind = EnumStorage.UtilityKind.Income;
		income.isPassive = true;
		var pool = new List<GameObject> { slot.gameObject, income.gameObject };
		for (int i = 0; i < 6; i++)
		{
			var target = MakeCard("UNLOCK_TARGET_U" + i, EnumStorage.Rarity.Uncommon);
			pool.Add(target.gameObject);
		}

		var zero = PlayerMetaCache.FilterPool(pool);
		CollectionAssert.AreEqual(new[] { income.gameObject }, zero,
			"Only the non-target-dependent Common utility is default-open at zero meta progress.");

		for (int i = 0; i < 4; i++) MetaProgressStore.Current.owned.Add("UNLOCK_TARGET_U" + i);
		var four = PlayerMetaCache.FilterPool(pool);
		CollectionAssert.DoesNotContain(four, slot.gameObject, "4/5 stable targets is still below the default threshold.");
		Assert.AreEqual(5, four.Count, "4 owned Uncommons + the always-open income utility.");

		MetaProgressStore.Current.owned.Add("UNLOCK_TARGET_U4");
		var five = PlayerMetaCache.FilterPool(pool);
		CollectionAssert.Contains(five, slot.gameObject, "5/5 stable targets unlocks the Common utility.");
		Assert.AreEqual(7, five.Count, "5 owned targets + the Common utility + the income utility.");
		CollectionAssert.DoesNotContain(five, pool[7], "The sixth Uncommon is still locked.");
	}
}
