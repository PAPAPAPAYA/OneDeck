using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Reroll price escalation (plans/plan-reroll-price-escalation-2026-12-06.md): the k-th
/// paid reroll in one shop visit costs base + step*k (user rulings 2026-12-06: reset per
/// visit, step +1, free rerolls never advance the counter, base stays in RerollPriceRef).
/// Unit scope: the pure price helper and the RerollPrice property composition. The full
/// Reroll() flow (board regen, free-first consumption, reset on entry) is covered by the
/// Play acceptance list in plan §7.
/// </summary>
public class RerollPriceEscalationTests
{
	private ShopManager _manager;
	private IntSO _rerollPriceRef;

	[SetUp]
	public void SetUp()
	{
		var go = new GameObject("RerollPriceEscalationTests");
		_manager = go.AddComponent<ShopManager>();
		_rerollPriceRef = ScriptableObject.CreateInstance<IntSO>();
		_rerollPriceRef.value = 2;
		_rerollPriceRef.valueOg = 2;
		_manager.RerollPriceRef = _rerollPriceRef;
	}

	[TearDown]
	public void TearDown()
	{
		if (_manager != null) UnityEngine.Object.DestroyImmediate(_manager.gameObject);
		if (_rerollPriceRef != null) UnityEngine.Object.DestroyImmediate(_rerollPriceRef);
	}

	[Test]
	public void GetRerollPrice_FollowsBasePlusStepTimesPaidCount()
	{
		Assert.AreEqual(2, UtilityShopBonus.GetRerollPrice(2, 1, 0));
		Assert.AreEqual(3, UtilityShopBonus.GetRerollPrice(2, 1, 1), "second paid reroll costs base+step");
		Assert.AreEqual(4, UtilityShopBonus.GetRerollPrice(2, 1, 2));
		Assert.AreEqual(6, UtilityShopBonus.GetRerollPrice(2, 1, 4));
	}

	[Test]
	public void GetRerollPrice_ClampsNegativeStepAndCount()
	{
		Assert.AreEqual(2, UtilityShopBonus.GetRerollPrice(2, -3, 5), "negative step clamps to 0 like GetDeckSlotPrice");
		Assert.AreEqual(2, UtilityShopBonus.GetRerollPrice(2, 1, -2), "negative paid count clamps to 0");
	}

	[Test]
	public void RerollPrice_ComposesBaseStepAndVisitCounter()
	{
		Assert.AreEqual(2, _manager.RerollPrice);
		SetPaidCount(1);
		Assert.AreEqual(3, _manager.RerollPrice, "escalation reads the per-visit paid counter");
		SetPaidCount(3);
		Assert.AreEqual(5, _manager.RerollPrice);
	}

	[Test]
	public void RerollPrice_UnwiredRefStaysZero()
	{
		_manager.RerollPriceRef = null;
		SetPaidCount(4);
		Assert.AreEqual(0, _manager.RerollPrice, "unwired ref keeps the legacy 0 semantics, no step escalation");
	}

	[Test]
	public void PaidRerollsThisVisit_ExposesCounterForStatsAndUi()
	{
		Assert.AreEqual(0, _manager.PaidRerollsThisVisit);
		SetPaidCount(7);
		Assert.AreEqual(7, _manager.PaidRerollsThisVisit);
	}

	private void SetPaidCount(int count)
	{
		FieldInfo field = typeof(ShopManager).GetField("_paidRerollsThisVisit", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.IsNotNull(field, "_paidRerollsThisVisit field must exist for the escalation counter");
		field.SetValue(_manager, count);
	}
}
