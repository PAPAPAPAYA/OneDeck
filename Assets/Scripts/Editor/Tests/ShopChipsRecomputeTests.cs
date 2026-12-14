using System.Collections.Generic;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// S4 (plan 4): the chrome rarity chips must describe the pool the board actually rolls from -
/// sum(rarityWeight x cards of that rarity) over the effective pool. A locked-card filter therefore
/// moves the displayed percentages.
/// </summary>
public class ShopChipsRecomputeTests : HeadlessCombatTestFixture
{
	private readonly List<GameObject> _created = new List<GameObject>();
	private ShopRarityWeightSO weights;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		weights = CreateScriptableObject<ShopRarityWeightSO>();
		MetaProgressStore.ResetForTests();
	}

	[TearDown]
	public void TearDownChips()
	{
		foreach (var go in _created)
		{
			if (go != null) Object.DestroyImmediate(go);
		}
		_created.Clear();
		if (weights != null) Object.DestroyImmediate(weights);
		MetaProgressStore.ResetForTests();
	}

	private void MakeCards(int commons, int uncommons, int rares)
	{
		for (int i = 0; i < commons; i++) _created.Add(MakeCard(EnumStorage.Rarity.Common, "CHIP_C" + i));
		for (int i = 0; i < uncommons; i++) _created.Add(MakeCard(EnumStorage.Rarity.Uncommon, "CHIP_U" + i));
		for (int i = 0; i < rares; i++) _created.Add(MakeCard(EnumStorage.Rarity.Rare, "CHIP_R" + i));
	}

	private GameObject MakeCard(EnumStorage.Rarity rarity, string id)
	{
		var card = CreateCard(true, id, id);
		card.GetComponent<CardScript>().rarity = rarity;
		return card;
	}

	private void SetWeights(float common, float uncommon, float rare)
	{
		weights.entries.Clear();
		weights.entries.Add(new ShopRarityWeightSO.RarityWeightEntry { rarity = EnumStorage.Rarity.Common, weight = common });
		weights.entries.Add(new ShopRarityWeightSO.RarityWeightEntry { rarity = EnumStorage.Rarity.Uncommon, weight = uncommon });
		weights.entries.Add(new ShopRarityWeightSO.RarityWeightEntry { rarity = EnumStorage.Rarity.Rare, weight = rare });
	}

	[Test]
	public void CountsTimesWeights_NormalizeToHundred()
	{
		MakeCards(10, 5, 5);
		SetWeights(1f, 1f, 1f);
		ShopRarityOdds.Compute(_created, weights, out float c, out float u, out float r);
		Assert.AreEqual(50f, c, 0.01f);
		Assert.AreEqual(25f, u, 0.01f);
		Assert.AreEqual(25f, r, 0.01f);
	}

	[Test]
	public void WeightsApplyPerCard_NotPerTierAlone()
	{
		MakeCards(10, 5, 5);
		SetWeights(90f, 9f, 1f);
		// weighted sums: 900 / 45 / 5 -> total 950
		ShopRarityOdds.Compute(_created, weights, out float c, out float u, out float r);
		Assert.AreEqual(900f / 950f * 100f, c, 0.01f);
		Assert.AreEqual(45f / 950f * 100f, u, 0.01f);
		Assert.AreEqual(5f / 950f * 100f, r, 0.01f);
	}

	[Test]
	public void WithoutAWeightTable_CountsDecide()
	{
		MakeCards(2, 1, 1);
		ShopRarityOdds.Compute(_created, null, out float c, out float u, out float r);
		Assert.AreEqual(50f, c, 0.01f);
		Assert.AreEqual(25f, u, 0.01f);
		Assert.AreEqual(25f, r, 0.01f);
	}

	[Test]
	public void EmptyPool_YieldsZeros()
	{
		ShopRarityOdds.Compute(new List<GameObject>(), weights, out float c, out float u, out float r);
		Assert.AreEqual(0f, c);
		Assert.AreEqual(0f, u);
		Assert.AreEqual(0f, r);
	}

	[Test]
	public void FilteringLockedCards_MovesTheDisplayedPercentages()
	{
		MakeCards(10, 10, 10);
		SetWeights(1f, 1f, 1f);
		ShopRarityOdds.Compute(_created, weights, out float c0, out _, out float r0);
		Assert.AreEqual(100f / 3f, c0, 0.01f);
		Assert.AreEqual(100f / 3f, r0, 0.01f);

		// Own every Uncommon; keep the Rares locked (they are filtered out of the pool).
		foreach (var go in _created)
		{
			var script = go.GetComponent<CardScript>();
			if (script.rarity == EnumStorage.Rarity.Uncommon) MetaProgressStore.Current.owned.Add(script.cardTypeID);
		}
		var filtered = PlayerMetaCache.FilterPool(_created);
		ShopRarityOdds.Compute(filtered, weights, out float c1, out float u1, out float r1);

		Assert.AreEqual(50f, c1, 0.01f, "commons still dominate the visible pool");
		Assert.AreEqual(50f, u1, 0.01f);
		Assert.AreEqual(0f, r1, "locked Rares no longer appear in the displayed odds");
	}

	[Test]
	public void OwnedRarityWeightMults_ScaleTheDisplayedOdds()
	{
		MakeCards(10, 5, 5);
		SetWeights(1f, 1f, 1f);
		var mults = new Dictionary<EnumStorage.Rarity, float> { { EnumStorage.Rarity.Rare, 2f } };
		ShopRarityOdds.Compute(_created, weights, mults, out float c, out float u, out float r);
		// weighted sums: 10 / 5 / 10 -> total 25.
		Assert.AreEqual(40f, c, 0.01f);
		Assert.AreEqual(20f, u, 0.01f);
		Assert.AreEqual(40f, r, 0.01f);
	}
}
