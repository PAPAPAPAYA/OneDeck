using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// E4 (plan S6): the meta roster's permanent run power. hp / funds / income must be additive
/// inputs (never one-shot writes) so a shop recompute cannot erase them; every amount is config data.
/// </summary>
public class MetaBonusTests
{
	private MetaConfigSO cfg;
	private MetaProgress p;

	[SetUp]
	public void SetUp()
	{
		cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		p = new MetaProgress();
	}

	[TearDown]
	public void TearDown()
	{
		UnityEngine.Object.DestroyImmediate(cfg);
	}

	[Test]
	public void TierAmounts_ScaleWithTheConfig()
	{
		Assert.AreEqual(0, MetaBonuses.HpBonus(p, cfg));
		Assert.AreEqual(0, MetaBonuses.FundsBonus(p, cfg));
		Assert.AreEqual(0, MetaBonuses.IncomeBonus(p, cfg));

		p.AddMetaTier("hp");
		p.AddMetaTier("funds");
		p.AddMetaTier("income");
		Assert.AreEqual(2, MetaBonuses.HpBonus(p, cfg));
		Assert.AreEqual(2, MetaBonuses.FundsBonus(p, cfg));
		Assert.AreEqual(1, MetaBonuses.IncomeBonus(p, cfg));

		cfg.hpPerTier = 3;
		p.AddMetaTier("hp");
		Assert.AreEqual(6, MetaBonuses.HpBonus(p, cfg), "amount x tier, both config-driven");
	}

	[Test]
	public void HpBonus_IsAnInputToEveryHpMaxRecompute()
	{
		p.AddMetaTier("hp");
		Assert.AreEqual(30, UtilityShopBonus.ComputeHpMax(30, 0, 0, 1, null, 0, 0));
		int withMeta = UtilityShopBonus.ComputeHpMax(30, 0, 0, 1, null, 0, MetaBonuses.HpBonus(p, cfg));
		Assert.AreEqual(32, withMeta);
		// The shop re-runs this at entry / buy / sell: identical inputs must land on the same value.
		Assert.AreEqual(withMeta, UtilityShopBonus.ComputeHpMax(30, 0, 0, 1, null, 0, MetaBonuses.HpBonus(p, cfg)));
	}

	[Test]
	public void IncomeBonus_LandsOnEveryPayday()
	{
		for (int i = 0; i < 3; i++) p.AddMetaTier("income");
		Assert.AreEqual(3, MetaBonuses.IncomeBonus(p, cfg));
		Assert.AreEqual(10, UtilityShopBonus.ComputePayday(10, 0, 0, 1, null, 0));
		Assert.AreEqual(13, UtilityShopBonus.ComputePayday(10, 0, 0, 1, null, MetaBonuses.IncomeBonus(p, cfg)));
	}

	[Test]
	public void FundsBonus_IsPerTier()
	{
		Assert.AreEqual(0, MetaBonuses.FundsBonus(p, cfg));
		p.AddMetaTier("funds");
		Assert.AreEqual(2, MetaBonuses.FundsBonus(p, cfg));
		p.AddMetaTier("funds");
		p.AddMetaTier("funds");
		Assert.AreEqual(6, MetaBonuses.FundsBonus(p, cfg));
	}

	[Test]
	public void XpMultiplier_ReadsTheConfigToo()
	{
		Assert.AreEqual(3f, MetaRollService.RunXp(3, 0, 2, new MetaProgress(), cfg), 0.001f);
		p.AddMetaTier("xp");
		Assert.AreEqual(4.5f, MetaRollService.RunXp(3, 0, 2, p, cfg), 0.001f, "tier 1 = 1 + 0.5");
		cfg.xpPerTierBonus = 1f;
		Assert.AreEqual(6f, MetaRollService.RunXp(3, 0, 2, p, cfg), 0.001f, "tier 1 = 1 + 1");
	}
}
