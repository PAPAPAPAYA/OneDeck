using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for the HP-max meter card (2026-12-05): each purchase adds its amount to the
/// run-persistent purchase-bonus counter AND the live hpMax; the shop-entry formula reproduces
/// the live value on the next recompute (same contract as the deck-slot / upgrade-slot meters).
/// </summary>
public class HpMaxMeterTests : HeadlessCombatTestFixture
{
	private IntSO _bonus;
	private HpMaxIncreaseEffect _effect;
	private GameObject _card;

	[SetUp]
	public void SetUpHpMaxMeter()
	{
		OwnerStatus.hpMaxOg = 20;
		OwnerStatus.hpMax = 20;
		OwnerStatus.hp = 20;

		_bonus = CreateScriptableObject<IntSO>();
		_card = CreateCard(true, "HpMaxMeterCard", "SYSTEM_INCREASE_HP_MAX");
		var effectGo = CreateGameObject("HpMaxMeterEffect");
		effectGo.transform.SetParent(_card.transform);
		_effect = effectGo.AddComponent<HpMaxIncreaseEffect>();
		_effect.hpMaxPurchaseBonusRef = _bonus;
	}

	[Test]
	public void Increase_BumpsBonusAndLiveHpMax()
	{
		_effect.IncreaseHpMaxBy(8);
		Assert.AreEqual(28, OwnerStatus.hpMax);
		Assert.AreEqual(28, OwnerStatus.hp, "shop invariant: purchase leaves the player at full HP");
		Assert.AreEqual(8, _bonus.value);
	}

	[Test]
	public void Increase_Twice_Accumulates()
	{
		_effect.IncreaseHpMaxBy(8);
		_effect.IncreaseHpMaxBy(8);
		Assert.AreEqual(36, OwnerStatus.hpMax);
		Assert.AreEqual(16, _bonus.value);
	}

	[Test]
	public void NullCounter_LegacyBehavior_StillAppliesLive()
	{
		_effect.hpMaxPurchaseBonusRef = null;
		Assert.DoesNotThrow(() => _effect.IncreaseHpMaxBy(8));
		Assert.AreEqual(28, OwnerStatus.hpMax);
	}

	[Test]
	public void NullStatusRef_CounterStillAdvances()
	{
		_card.GetComponent<CardScript>().myStatusRef = null;
		Assert.DoesNotThrow(() => _effect.IncreaseHpMaxBy(8));
		Assert.AreEqual(8, _bonus.value);
	}

	[Test]
	public void ShopEntryFormula_ReproducesLiveHpMax()
	{
		_effect.IncreaseHpMaxBy(8);
		_effect.IncreaseHpMaxBy(8);
		int recomputed = UtilityShopBonus.ComputeHpMax(20, 0, 2, 1, null, _bonus.value);
		Assert.AreEqual(OwnerStatus.hpMax, recomputed);
	}

	[Test]
	public void PurchaseBonus_AddsOnTopOfDeckPassivesAndBaseline()
	{
		var bonus = new UtilityShopBonus.Bonus { hpMaxBonus = 4 };
		Assert.AreEqual(20 + 2 * 2 + 4 + 8, UtilityShopBonus.ComputeHpMax(20, 2, 2, 1, bonus, 8));
	}
}
