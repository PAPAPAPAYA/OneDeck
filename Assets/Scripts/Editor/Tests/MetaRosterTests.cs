using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// A (plan 4): the 14-slot meta roster as tunable data - pack size, random draw order, caps and the
/// lone-remainder degradation. Pure: no scene, no progress side effects.
/// </summary>
public class MetaRosterTests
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
	public void Roster_HasFourteenSlots_InSixKinds()
	{
		int total = 0;
		foreach (var entry in cfg.roster) total += entry.cap;
		Assert.AreEqual(6, cfg.roster.Length);
		Assert.AreEqual(14, total);
	}

	[Test]
	public void Pack_DrawsTwoDistinctUncappedIds_AtRandomWithoutReplacement()
	{
		var pack = MetaRollService.RollMetaPack(p, cfg, new System.Random(42));
		Assert.AreEqual(2, pack.Count);
		Assert.AreNotEqual(pack[0], pack[1], "without replacement never draws the same id twice in one pack");
		foreach (string id in pack) Assert.Greater(cfg.RosterCap(id), 0, "only roster ids are drawn");

		CollectionAssert.AreEqual(pack, MetaRollService.RollMetaPack(p, cfg, new System.Random(42)),
			"same seed reproduces the exact draw");

		bool sawNonTopTwoCombo = false;
		for (int seed = 0; seed < 50 && !sawNonTopTwoCombo; seed++)
		{
			var other = MetaRollService.RollMetaPack(p, cfg, new System.Random(seed));
			if (other[0] != "xp" || other[1] != "dir") sawNonTopTwoCombo = true;
		}
		Assert.IsTrue(sawNonTopTwoCombo, "pack contents are random, not fixed table-order {xp, dir}");
	}

	[Test]
	public void CappedKinds_AreSkipped_AndTheNextKindFillsThePack()
	{
		p.AddMetaTier("xp");
		p.AddMetaTier("xp"); // xp capped at 2
		for (int seed = 0; seed < 30; seed++)
		{
			var pack = MetaRollService.RollMetaPack(p, cfg, new System.Random(seed));
			Assert.AreEqual(2, pack.Count);
			CollectionAssert.DoesNotContain(pack, "xp", "capped kinds never enter the pack");
		}
	}

	[Test]
	public void LoneRemainder_IsAOneCardPack()
	{
		// Everything capped except the single sreroll slot.
		p.AddMetaTier("xp"); p.AddMetaTier("xp");
		p.AddMetaTier("dir"); p.AddMetaTier("dir");
		for (int i = 0; i < 3; i++) { p.AddMetaTier("hp"); p.AddMetaTier("funds"); p.AddMetaTier("income"); }
		var pack = MetaRollService.RollMetaPack(p, cfg, new System.Random(9));
		CollectionAssert.AreEqual(new[] { "sreroll" }, pack, "a lone remaining purchase is a 1-card pack");
	}

	[Test]
	public void FullyCappedRoster_RollsNoMetaPack()
	{
		foreach (var entry in cfg.roster)
			for (int i = 0; i < entry.cap; i++) p.AddMetaTier(entry.id);
		CollectionAssert.IsEmpty(MetaRollService.RollMetaPack(p, cfg, new System.Random(5)));
	}

	[Test]
	public void CapsAreConfigDriven_NotHardcoded()
	{
		cfg.roster[0].cap = 1; // xp capped at 1 instead of 2
		p.AddMetaTier("xp");
		for (int seed = 0; seed < 20; seed++)
		{
			var pack = MetaRollService.RollMetaPack(p, cfg, new System.Random(seed));
			Assert.AreEqual(2, pack.Count);
			CollectionAssert.DoesNotContain(pack, "xp", "config cap 1 caps xp after one tier");
		}
	}

	[Test]
	public void MetaCardsPerPack_IsConfigDriven()
	{
		cfg.metaCardsPerPack = 1;
		var pack = MetaRollService.RollMetaPack(p, cfg, new System.Random(11));
		Assert.AreEqual(1, pack.Count);
		Assert.Greater(cfg.RosterCap(pack[0]), 0);
	}
}
