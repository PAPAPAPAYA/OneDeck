using System.Collections.Generic;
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

	[SetUp]
	public void SetUp()
	{
		cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		p = new MetaProgress();
		pool = BuildPool();
	}

	[TearDown]
	public void TearDown()
	{
		UnityEngine.Object.DestroyImmediate(cfg);
		MetaProgressStore.PendingSettlement = null;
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
		// wins 6 / target 2 -> overflow x2 -> 12 XP -> six picks (thresholds 1..6 hit exactly)
		var r = MetaSettleService.ApplyRunEnd(p, pool, cfg, 6, 0, 2, 11, new System.Random(3));

		Assert.AreEqual(12f, r.xp, 0.001f);
		Assert.AreEqual(6, r.picksGranted);
		Assert.AreEqual(0, r.claimedCards.Count, "meta packs never claim cards");
		Assert.AreEqual(12, r.claimedMeta.Count, "six packs of two tiers");
		int tiers = 0;
		foreach (var kv in p.metaTiers) tiers += kv.Value;
		// 12-21 plan: the free G10 xp grant (fixed_g10_xp_gain) lands BEFORE the packs roll, so the
		// sum is pack tiers + 1 and the xp kind carries one tier no pack took.
		Assert.AreEqual(r.claimedMeta.Count + 1, tiers);
		Assert.AreEqual(0, p.owned.Count);
		Assert.AreEqual(12, p.fixedUnlocks.Count, "the bypass records every due fixed unlock at G11 (all rungs but G20)");
	}

	[Test]
	public void ApplyRunEnd_TracksGHighWater_AndGrantsXpTierAtG10()
	{
		MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 5, new System.Random(1));
		Assert.AreEqual(5, p.concludedRuns);
		Assert.AreEqual(0, p.MetaTier("xp"), "below the G10 rung grants nothing");

		MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 4, new System.Random(2));
		Assert.AreEqual(5, p.concludedRuns, "a lower count (an abandoned re-settle) never rolls G back");
		Assert.AreEqual(0, p.MetaTier("xp"));

		MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 10, new System.Random(3));
		Assert.AreEqual(10, p.concludedRuns);
		Assert.AreEqual(1, p.MetaTier("xp"), "the G10 xp supply is a FREE grant now (fixed_g10_xp_gain)");

		MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 11, new System.Random(4));
		Assert.AreEqual(1, p.MetaTier("xp"), "the grant is idempotent - no second tier");
	}

	[Test]
	public void BeginSession_SnapshotsDueFixedUnlocks_AndMarkIsIdempotent()
	{
		// games=1 -> exactly the G1 card is due; the snapshot never writes progress by itself.
		var session = MetaSettleService.BeginSession(p, pool, cfg, 1, new System.Random(7), 1, 0, 0f);
		CollectionAssert.AreEqual(new[] { "fixed_g1_directed_packs" }, new List<string>(session.FixedUnlockIds));
		Assert.AreEqual(0, p.fixedUnlocks.Count, "the snapshot is presentation state only");
		Assert.IsFalse(session.FixedUnlocksPresented);

		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(session, p, "fixed_g1_directed_packs"));
		CollectionAssert.Contains(p.fixedUnlocks, "fixed_g1_directed_packs");
		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(session, p, "fixed_g1_directed_packs"), "idempotent");
		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(session, p, "fixed_g2_gold_pack"), "not in THIS session's snapshot");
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
			// wins 5 / target 3 -> overflow grade x2 -> 10.5 XP per run
			var r = MetaSettleService.ApplyRunEnd(p, big, cfg, 5, 1, 3, g, new System.Random(g * 17));
			picks += r.picksGranted;
			foreach (var id in r.claimedCards)
				Assert.IsTrue(claimedAcrossRuns.Add(id), "a card is never claimed twice across runs");
		}

		Assert.AreEqual(picks, p.picksGranted, "every granted pick is accounted for");
		Assert.AreEqual(claimedAcrossRuns.Count, p.owned.Count);
		Assert.Greater(picks, 8, "three settled overflow runs cross several thresholds");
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
}
