using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for step 1 of plans/plan-utility-panel-topright-2026-12-05.md:
/// the right-column utility panel grid math, the stable capable-first panel feed,
/// and the IsRollFeedbackCapable per-card predicate (12-06 audit mapping included).
/// </summary>
public class UtilityPanelLayoutTests : HeadlessCombatTestFixture
{
	private readonly List<GameObject> _created = new List<GameObject>();

	[TearDown]
	public void TearDownCreatedCards()
	{
		foreach (var go in _created)
		{
			if (go != null)
			{
				Object.DestroyImmediate(go);
			}
		}
		_created.Clear();
	}

	private CardScript MakeCard(EnumStorage.UtilityKind kind, int v = 0, int v2 = 0, bool passive = true)
	{
		var card = CreateCard(true, "panel_" + kind + "_" + _created.Count);
		_created.Add(card);
		var script = card.GetComponent<CardScript>();
		script.isPassive = passive;
		script.utilityKind = kind;
		script.utilityValue = v;
		script.utilityValue2 = v2;
		return script;
	}

	private GameObject MakeCardGO(CardScript script)
	{
		return script.gameObject;
	}

	[Test]
	public void PanelGrid_TwoColumnWrap()
	{
		Vector3 origin = new Vector3(5.8f, 4.0f, 0f);
		Assert.AreEqual(origin, ShopUXManager.ComputeUtilityPanelSlotPosition(origin, 2, 2.9f, 4.4f, 0));
		Assert.AreEqual(origin + new Vector3(2.9f, 0f, 0f), ShopUXManager.ComputeUtilityPanelSlotPosition(origin, 2, 2.9f, 4.4f, 1));
		Assert.AreEqual(origin + new Vector3(0f, -4.4f, 0f), ShopUXManager.ComputeUtilityPanelSlotPosition(origin, 2, 2.9f, 4.4f, 2));
		Assert.AreEqual(origin + new Vector3(2.9f, -8.8f, 0f), ShopUXManager.ComputeUtilityPanelSlotPosition(origin, 2, 2.9f, 4.4f, 5));
	}

	[Test]
	public void PanelGrid_ZeroColumnsClampsToOne()
	{
		Vector3 origin = Vector3.zero;
		// columns <= 1 clamps to a single column: every slot walks straight down
		Assert.AreEqual(origin + new Vector3(0f, -4.4f, 0f), ShopUXManager.ComputeUtilityPanelSlotPosition(origin, 0, 2.9f, 4.4f, 1));
		Assert.AreEqual(origin + new Vector3(0f, -8.8f, 0f), ShopUXManager.ComputeUtilityPanelSlotPosition(origin, 0, 2.9f, 4.4f, 2));
	}

	[Test]
	public void PanelFeed_CapableFirstStable()
	{
		// Feed in mixed order: B(income, rest), C(creature wave, capable), D(hpMax, rest),
		// A(reserved tag 25, capable) -> capable group keeps feed order, then the rest.
		GameObject b = MakeCardGO(MakeCard(EnumStorage.UtilityKind.Income, 2));
		GameObject c = MakeCardGO(MakeCard(EnumStorage.UtilityKind.RerollCreatureWave, 25));
		GameObject d = MakeCardGO(MakeCard(EnumStorage.UtilityKind.HpMax, 2));
		GameObject a = MakeCardGO(MakeCard(EnumStorage.UtilityKind.ReservedTag, v2: 25));

		List<GameObject> feed = new List<GameObject> { b, c, d, a };
		List<GameObject> ordered = ShopUXManager.OrderUtilityCapableFirst(feed);

		Assert.AreEqual(4, ordered.Count);
		Assert.AreSame(c, ordered[0]);
		Assert.AreSame(a, ordered[1]);
		Assert.AreSame(b, ordered[2]);
		Assert.AreSame(d, ordered[3]);
	}

	[Test]
	public void PanelFeed_NullEntriesSkipped()
	{
		GameObject capable = MakeCardGO(MakeCard(EnumStorage.UtilityKind.RerollSpellWave, 25));
		List<GameObject> feed = new List<GameObject> { null, capable, null };
		List<GameObject> ordered = ShopUXManager.OrderUtilityCapableFirst(feed);
		Assert.AreEqual(1, ordered.Count);
		Assert.AreSame(capable, ordered[0]);
	}

	[Test]
	public void Predicate_RaritySlot25Capable_100Not()
	{
		Assert.IsTrue(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RaritySlotU, v2: 25)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RaritySlotU, v2: 100)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RaritySlotR, v2: 100)));
	}

	[Test]
	public void Predicate_OddsUtilityDeepFormNeverAnimates_ChanceFormReadsUtilityValue()
	{
		// Deep form (utilityValue2 > 0): board-0 guaranteed hit, no per-board roll -> false
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.OddsUtility, v: 25, v2: 1)));
		// Chance form reads UTILITY VALUE (12-06 audit): 100 = guaranteed -> false, 25 -> true
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.OddsUtility, v: 100)));
		Assert.IsTrue(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.OddsUtility, v: 25)));
	}

	[Test]
	public void Predicate_ShopOptionChanceRequiresGrantedSlots()
	{
		// Zero granted slots never roll (chanceExtraSlots gate) -> false even with a chance
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.ShopOptionChance, v: 0, v2: 25)));
		Assert.IsTrue(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.ShopOptionChance, v: 1, v2: 25)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.ShopOptionChance, v: 1, v2: 100)));
	}

	[Test]
	public void Predicate_WaveRawValueNoFallback()
	{
		Assert.IsTrue(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RerollCreatureWave, 25)));
		Assert.IsTrue(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RerollSpellWave, 10)));
		// Raw value: 0 and 100 are not genuinely probabilistic
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RerollCreatureWave, 0)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RerollCreatureWave, 100)));
	}

	[Test]
	public void Predicate_DiscountAndReservedTagUseChanceOrPercent()
	{
		// Unconfigured (<= 0) falls back to DefaultReservedChancePercent (25) -> genuinely probabilistic
		Assert.IsTrue(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RerollDiscount, v: 10)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RerollDiscount, v: 10, v2: 100)));
		Assert.IsTrue(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.ReservedTag)));
	}

	[Test]
	public void Predicate_NonPassiveAndDeterministicKindsFalse()
	{
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.Income, 2, passive: false)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.None, 25)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.HpMax, 8)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.FreeReroll, 1)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(MakeCard(EnumStorage.UtilityKind.RarityWeight, 1)));
		Assert.IsFalse(UtilityShopBonus.IsRollFeedbackCapable(null));
	}
}
