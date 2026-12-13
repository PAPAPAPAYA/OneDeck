using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// A (plan 4): the 14-slot meta roster as tunable data - pack size, priority order, caps and the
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
	public void Pack_IsTwoCards_InPriorityOrder()
	{
		var pack = MetaRollService.RollMetaPack(p, cfg);
		CollectionAssert.AreEqual(new[] { "xp", "dir" }, pack);
	}

	[Test]
	public void CappedKinds_AreSkipped_AndTheNextKindFillsThePack()
	{
		p.AddMetaTier("xp");
		p.AddMetaTier("xp"); // xp capped at 2
		var pack = MetaRollService.RollMetaPack(p, cfg);
		CollectionAssert.AreEqual(new[] { "dir", "hp" }, pack);
	}

	[Test]
	public void LoneRemainder_IsAOneCardPack()
	{
		// Everything capped except the single refresh slot.
		p.AddMetaTier("xp"); p.AddMetaTier("xp");
		p.AddMetaTier("dir"); p.AddMetaTier("dir");
		for (int i = 0; i < 3; i++) { p.AddMetaTier("hp"); p.AddMetaTier("funds"); p.AddMetaTier("income"); }
		var pack = MetaRollService.RollMetaPack(p, cfg);
		CollectionAssert.AreEqual(new[] { "refresh" }, pack, "a lone remaining purchase is a 1-card pack");
	}

	[Test]
	public void FullyCappedRoster_RollsNoMetaPack()
	{
		foreach (var entry in cfg.roster)
			for (int i = 0; i < entry.cap; i++) p.AddMetaTier(entry.id);
		CollectionAssert.IsEmpty(MetaRollService.RollMetaPack(p, cfg));
	}

	[Test]
	public void CapsAreConfigDriven_NotHardcoded()
	{
		cfg.roster[0].cap = 1; // xp capped at 1 instead of 2
		p.AddMetaTier("xp");
		var pack = MetaRollService.RollMetaPack(p, cfg);
		CollectionAssert.AreEqual(new[] { "dir", "hp" }, pack);
	}

	[Test]
	public void MetaCardsPerPack_IsConfigDriven()
	{
		cfg.metaCardsPerPack = 1;
		var pack = MetaRollService.RollMetaPack(p, cfg);
		CollectionAssert.AreEqual(new[] { "xp" }, pack);
	}
}
