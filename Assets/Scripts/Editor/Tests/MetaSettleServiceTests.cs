using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// A (plan 4): the run-end settlement seam - XP, granted picks and the bypass auto-claim. The tests
/// use a synthetic pool and the real config defaults; no scene, no server.
/// </summary>
public class MetaSettleServiceTests
{
	private MetaConfigSO cfg;
	private MetaProgress p;
	private List<MetaCardRef> pool;
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		p = new MetaProgress();
		pool = BuildPool();
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_meta_settle_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
	}

	[TearDown]
	public void TearDown()
	{
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		UnityEngine.Object.DestroyImmediate(cfg);
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
	}

	private static MetaCardRef Card(string id, EnumStorage.Rarity r, EnumStorage.Tag tag, bool combat = true, bool utility = false)
	{
		return new MetaCardRef { TypeID = id, Rarity = r, Tags = new[] { tag }, IsCombat = combat, IsUtility = utility };
	}

	private static List<MetaCardRef> BuildPool()
	{
		return new List<MetaCardRef>
		{
			Card("RA_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Revive),
			Card("RA_R", EnumStorage.Rarity.Rare, EnumStorage.Tag.Awaken),
			Card("BE_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Believer),
			Card("CU_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Curse),
			Card("GR_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Bury),
			Card("DR_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.DeathRattle),
			Card("EN_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Enhance),
			Card("ER_R", EnumStorage.Rarity.Rare, EnumStorage.Tag.EnhanceReaction),
			Card("MA_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.MultiAttack),
			Card("PA_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Passive),
			Card("PA_R", EnumStorage.Rarity.Rare, EnumStorage.Tag.Passive),
			Card("UT_U", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Passive, true, true),
			Card("UT_R", EnumStorage.Rarity.Rare, EnumStorage.Tag.Passive, true, true)
		};
	}

	[Test]
	public void RunEnd_GrantsPicks_AndClaimsEachPickOnce()
	{
		// wins 2 / target 2 -> grade 1 -> 2 XP -> thresholds 1 and 2 -> two picks
		var r = MetaSettleService.ApplyRunEnd(p, pool, cfg, 2, 0, 2, 0, new System.Random(21));

		Assert.AreEqual(2f, r.xp, 0.001f);
		Assert.AreEqual(2, r.picksGranted);
		Assert.AreEqual(2, p.picksGranted);
		Assert.Greater(r.claimedCards.Count, 0, "the bypass claims every granted pick");
		Assert.AreEqual(r.claimedCards.Count, p.owned.Count, "every claimed card lands in the owned set");

		var seen = new HashSet<string>();
		foreach (var id in r.claimedCards)
			Assert.IsTrue(seen.Add(id), "a run-end never claims the same card twice");
	}

	[Test]
	public void RunEnd_WithoutCrossingAThreshold_GrantsNothing()
	{
		var r = MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 0, new System.Random(1));

		Assert.AreEqual(0f, r.xp, 0.001f);
		Assert.AreEqual(0, r.picksGranted);
		Assert.AreEqual(0, p.owned.Count);
		Assert.IsEmpty(r.claimedMeta);
	}

	[Test]
	public void MetaPacks_AreClaimedAsTiers_NotCards()
	{
		cfg.metaChancePerSlot = 1f; // every slot is a meta pack
		// Pre-obtain the whole catalog so MetaPoolId is in the pre-settlement snapshot and bypass
		// records no new fixed unlocks (keeping XpGainId's one-time xp grant out of pack-tier math).
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.All) p.fixedUnlocks.Add(def.Id);
		// wins 6 / target 2 -> overflow x1 -> 6 XP -> four picks (thresholds 1, 2, 4, 6)
		var r = MetaSettleService.ApplyRunEnd(p, pool, cfg, 6, 0, 2, 11, new System.Random(3));

		Assert.AreEqual(6f, r.xp, 0.001f);
		Assert.AreEqual(4, r.picksGranted);
		Assert.AreEqual(0, r.claimedCards.Count, "meta packs never claim cards");
		Assert.GreaterOrEqual(r.claimedMeta.Count, r.picksGranted, "four packs of one or two uncapped tiers");
		Assert.LessOrEqual(r.claimedMeta.Count, r.picksGranted * 2);
		int tiers = 0;
		foreach (var kv in p.metaTiers) tiers += kv.Value;
		Assert.AreEqual(r.claimedMeta.Count, tiers, "pack tiers come only from claimed packs (no free xp tier)");
		Assert.AreEqual(0, p.owned.Count);
		Assert.AreEqual(0, r.claimedFixedUnlocks.Count, "already-obtained fixed unlocks are not re-marked");
		Assert.AreEqual(17, p.fixedUnlocks.Count);
	}

	[Test]
	public void ApplyRunEnd_TracksGHighWater_AndXpTierOnlyOnObtain()
	{
		// Tests the G10 rung gate itself; presentation batching is covered separately.
		cfg.fixedUnlockOfferCap = 0;
		MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 5, new System.Random(1));
		Assert.AreEqual(5, p.concludedRuns);
		Assert.AreEqual(0, p.MetaTier("xp"), "below the G10 rung grants nothing");

		MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 4, new System.Random(2));
		Assert.AreEqual(5, p.concludedRuns, "a lower count (an abandoned re-settle) never rolls G back");
		Assert.AreEqual(0, p.MetaTier("xp"));

		var atG10 = MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 10, new System.Random(3), false);
		Assert.AreEqual(10, p.concludedRuns);
		Assert.AreEqual(0, p.MetaTier("xp"), "manual settlement offers XpGainId without granting its tier");
		Assert.IsNotNull(atG10.session);
		Assert.Contains(MetaFixedUnlockCatalog.XpGainId, atG10.session.FixedUnlockIds);
		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(atG10.session, p, MetaFixedUnlockCatalog.XpGainId));
		Assert.AreEqual(1, p.MetaTier("xp"), "manual flip grants the xp tier once");
		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(atG10.session, p, MetaFixedUnlockCatalog.XpGainId));
		Assert.AreEqual(1, p.MetaTier("xp"), "repeat flip never grants a second tier");

		MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 11, new System.Random(4), false);
		Assert.AreEqual(1, p.MetaTier("xp"), "later manual settlements never grant xp tier by G alone");
	}

	[Test]
	public void BypassXpGain_FollowsObtainNotGAndNeverBoostsItsOwnXp()
	{
		// Bypass at G10 on fresh progress records due tiles via ApplyFixedUnlockObtained: xp tier rises
		// AFTER RunXp and row snapshot were captured, so this settlement's XP is still the tier-0 value.
		var g10 = MetaSettleService.ApplyRunEnd(p, pool, cfg, 4, 0, 2, 10, new System.Random(3), true);
		Assert.AreEqual(4f, g10.xp, 0.001f, "tier 0 RunXp is not retroactively boosted by bypass obtain");
		Assert.Contains(MetaFixedUnlockCatalog.XpGainId, g10.claimedFixedUnlocks);
		Assert.IsTrue(p.fixedUnlocks.Contains(MetaFixedUnlockCatalog.XpGainId));
		Assert.AreEqual(1, p.MetaTier("xp"), "bypass obtained XpGainId once");

		var g10Again = MetaSettleService.ApplyRunEnd(p, pool, cfg, 4, 0, 2, 10, new System.Random(3), true);
		Assert.AreEqual(6f, g10Again.xp, 0.001f, "next settlement reads the obtained tier-1 multiplier (1 + 0.5)");
		Assert.IsEmpty(g10Again.claimedFixedUnlocks, "already-obtained XpGainId is not offered or marked again");
		Assert.AreEqual(1, p.MetaTier("xp"), "the xp tier stays capped at 1");
	}

	[Test]
	public void BeginSession_SnapshotsDueFixedUnlocks_AndMarkIsIdempotent()
	{
		// games=1 -> exactly the G1 card is due; the snapshot never writes progress by itself.
		var session = MetaSettleService.BeginSession(p, pool, cfg, 1, new System.Random(7), 1, 0, 0f);
		CollectionAssert.AreEqual(new[] { "fixed_g1_directed_packs" }, new List<string>(session.FixedUnlockIds));
		Assert.AreEqual(0, p.fixedUnlocks.Count, "the snapshot is presentation state only");
		Assert.IsEmpty(session.ActiveSnapshotIds, "ActiveSnapshotIds snapshots obtained unlocks, not due offers");
		Assert.IsFalse(session.FixedUnlocksPresented);

		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(session, p, "fixed_g1_directed_packs"));
		Assert.IsTrue(p.fixedUnlocks.Contains("fixed_g1_directed_packs"));
		Assert.IsEmpty(session.ActiveSnapshotIds, "marking obtained never mutates ActiveSnapshotIds");
		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(session, p, "fixed_g1_directed_packs"), "idempotent");
		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(session, p, "fixed_g2_gold_pack"), "not in THIS session's due FixedUnlockIds");
		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(session, p, "made_up_key"), "unknown ids never record");
		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(null, p, "fixed_g1_directed_packs"), "a dropped session cannot write");

		// The next settlement after the flip no longer re-presents it.
		var next = MetaSettleService.BeginSession(p, pool, cfg, 2, new System.Random(8), 2, 0, 0f);
		CollectionAssert.AreEqual(new[] { "fixed_g2_gold_pack" }, new List<string>(next.FixedUnlockIds));
	}

	[Test]
	public void RunEnd_NeverClaimsCardsOutsideTheUnownedPool()
	{
		// Own everything except two cards.
		for (int i = 0; i < pool.Count - 2; i++) p.owned.Add(pool[i].TypeID);
		var r = MetaSettleService.ApplyRunEnd(p, pool, cfg, 2, 0, 2, 0, new System.Random(5));

		Assert.AreEqual(2, r.picksGranted);
		Assert.AreEqual(2, r.claimedCards.Count, "the pool only holds two unowned cards");
		foreach (var id in r.claimedCards)
			Assert.IsTrue(id == pool[pool.Count - 1].TypeID || id == pool[pool.Count - 2].TypeID);
	}

	[Test]
	public void ConsecutiveRunEnds_GrantAndConsumeEveryPickExactlyOnce()
	{
		// A larger synthetic pool so three run-ends cannot exhaust it.
		var big = new List<MetaCardRef>();
		for (int i = 0; i < 60; i++)
			big.Add(Card("C" + i, i % 5 == 0 ? EnumStorage.Rarity.Rare : EnumStorage.Rarity.Uncommon,
				(EnumStorage.Tag)(1 + i % 12)));

		var claimedAcrossRuns = new HashSet<string>();
		int picks = 0;
		for (int g = 1; g <= 3; g++)
		{
			// wins 5 / target 3 -> overflow grade x1 -> 5.25 XP per run
			var r = MetaSettleService.ApplyRunEnd(p, big, cfg, 5, 1, 3, g, new System.Random(g * 17));
			picks += r.picksGranted;
			foreach (var id in r.claimedCards)
				Assert.IsTrue(claimedAcrossRuns.Add(id), "a card is never claimed twice across runs");
		}

		Assert.AreEqual(picks, p.picksGranted, "every granted pick is accounted for");
		Assert.AreEqual(claimedAcrossRuns.Count, p.owned.Count);
		Assert.AreEqual(6, picks, "15.75 career XP crosses CumNeed 1, 2, 4, 6, 9, 12 (next is 16)");
	}

	[Test]
	public void BypassPolicy_TakesTheFirstOffer()
	{
		var row = new List<MetaOffer>
		{
			new MetaOffer { Kind = MetaOfferKind.Mixed },
			new MetaOffer { Kind = MetaOfferKind.Gold }
		};
		Assert.AreEqual(MetaOfferKind.Mixed, MetaSettleService.ChooseBypassOffer(row).Kind);
		Assert.IsNull(MetaSettleService.ChooseBypassOffer(new List<MetaOffer>()));
		Assert.IsNull(MetaSettleService.ChooseBypassOffer(null));
	}

	[Test]
	public void ApplyRunEnd_Bypass_DueFixedUnlock_EnqueuesCompendiumMetaRevealKey()
	{
		// 5 games crosses the G4 slot threshold with zero XP, so no pick row is rolled; the
		// bypass branch records the unlock without any settle UI and must still enqueue the
		// compendium meta reveal key, exactly like the UI path does.
		MetaRunEndResult result = MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 5, new System.Random(7), true);
		Assert.That(result.claimedFixedUnlocks, Does.Contain(MetaFixedUnlockCatalog.SlotG4Id));
		Assert.IsTrue(CompendiumUnlockNotice.Snapshot().Contains("meta:" + MetaFixedUnlockCatalog.SlotG4Id),
			"bypass grants must enqueue the meta reveal key or the unlock never flips in the compendium");
	}
}
