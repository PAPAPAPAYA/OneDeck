using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// A (plan 4): the pure roll/XP layer of the outer loop. Every test fixes the config and the RNG so
/// the assertions are deterministic - no Unity scene, no progress side effects.
/// </summary>
public class MetaRollServiceTests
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

	private static void OwnAll(MetaProgress progress, List<MetaCardRef> cards)
	{
		foreach (var c in cards) progress.owned.Add(c.TypeID);
	}

	// ------------------------------------------------------------------ XP

	[Test]
	public void Need_And_CumNeed_AtSlopeHalf()
	{
		Assert.AreEqual(1, MetaRollService.Need(1, cfg));
		Assert.AreEqual(1, MetaRollService.Need(2, cfg));
		Assert.AreEqual(2, MetaRollService.Need(3, cfg));
		Assert.AreEqual(2, MetaRollService.Need(4, cfg));
		Assert.AreEqual(3, MetaRollService.Need(5, cfg));
		Assert.AreEqual(1, MetaRollService.CumNeed(1, cfg));
		Assert.AreEqual(2, MetaRollService.CumNeed(2, cfg));
		Assert.AreEqual(4, MetaRollService.CumNeed(3, cfg));
		Assert.AreEqual(6, MetaRollService.CumNeed(4, cfg));
	}

	[Test]
	public void RunXp_IsGraded_AndTheUpgradeMultipliesWinsOnly()
	{
		// overflow (wins >= target + 2) x1 (1.0 grade overflow tuning)
		Assert.AreEqual(4f, MetaRollService.RunXp(4, 0, 2, p, cfg), 0.001f);
		// on target x1
		Assert.AreEqual(2f, MetaRollService.RunXp(2, 0, 2, p, cfg), 0.001f);
		// below x0.5
		Assert.AreEqual(0.5f, MetaRollService.RunXp(1, 0, 2, p, cfg), 0.001f);
		// loss XP is NOT multiplied by the upgrade (only win XP is)
		p.AddMetaTier("xp");
		// on target (wins == target): grade 1; win XP x1.5, loss XP unscaled
		Assert.AreEqual(1f * 1.5f + 1f * 0.25f, MetaRollService.RunXp(1, 1, 1, p, cfg), 0.001f);
	}

	[Test]
	public void PicksCrossed_CountsEveryThreshold()
	{
		Assert.AreEqual(0, MetaRollService.PicksCrossed(0, 0, cfg));
		Assert.AreEqual(1, MetaRollService.PicksCrossed(1, 0, cfg));
		// thresholds 1, 2, 4: 4 XP crosses three pick thresholds
		Assert.AreEqual(3, MetaRollService.PicksCrossed(4, 0, cfg));
		Assert.AreEqual(0, MetaRollService.PicksCrossed(5, 3, cfg), "CumNeed(4) is 6 - 5 XP has not crossed it");
		Assert.AreEqual(1, MetaRollService.PicksCrossed(6, 3, cfg));
		Assert.AreEqual(1, MetaRollService.PicksCrossed(7, 3, cfg));
	}

	// ------------------------------------------------------------------ row grammar

	[Test]
	public void RowWidth_IsThree_WithoutCard_AndFourWithRowWidthCard()
	{
		Assert.AreEqual(3, MetaRollService.RowWidth(MetaActiveSnapshot.Capture(null), cfg));
		Assert.AreEqual(3, MetaRollService.RowWidth(MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.GoldPackId }), cfg));
		Assert.AreEqual(4, MetaRollService.RowWidth(MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.RowWidthId }), cfg));
	}

	[Test]
	public void DirectedP_StartsAtBase_AndTheUpgradeCaps()
	{
		Assert.AreEqual(0.3f, MetaRollService.DirectedP(p, cfg), 0.0001f);
		p.AddMetaTier("dir");
		Assert.AreEqual(0.4f, MetaRollService.DirectedP(p, cfg), 0.0001f);
		p.AddMetaTier("dir");
		Assert.AreEqual(0.5f, MetaRollService.DirectedP(p, cfg), 0.0001f);
		p.AddMetaTier("dir");
		Assert.AreEqual(0.5f, MetaRollService.DirectedP(p, cfg), 0.0001f);
	}

	[Test]
	public void DirectedUpgrade_RaisesTheRolledShare_OnEveryTier_WhenGoldIsLive()
	{
		cfg.metaChancePerSlot = 0f;
		MetaActiveSnapshot active = MetaActiveSnapshot.Capture(new List<string>
		{
			MetaFixedUnlockCatalog.DirectedPackId,
			MetaFixedUnlockCatalog.GoldPackId
		});
		double[] expectedDirected = { 0.266, 0.354, 0.443 };
		double[] expectedMixed = { 0.620, 0.532, 0.443 };
		double previous = 0.0;
		for (int tier = 0; tier < 3; tier++)
		{
			var shares = RowKindShares(p, pool, active, cfg, 4000);
			Assert.AreEqual(expectedDirected[tier], shares[0], 0.03, "tier " + tier + " directed share");
			Assert.AreEqual(0.114, shares[1], 0.03, "gold keeps its one-per-row share");
			Assert.AreEqual(expectedMixed[tier], shares[2], 0.03, "mixed is the remainder");
			Assert.Greater(shares[0], previous + 0.05, "every directed upgrade must raise the real directed share");
			previous = shares[0];
			p.AddMetaTier("dir");
		}
	}

	[Test]
	public void DirectedUpgrade_MatchesP_WhenGoldIsNotLive()
	{
		cfg.metaChancePerSlot = 0f;
		MetaActiveSnapshot active = MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.DirectedPackId });
		double[] expected = { 0.3, 0.4, 0.5 };
		for (int tier = 0; tier < 3; tier++)
		{
			var shares = RowKindShares(p, pool, active, cfg, 4000);
			Assert.AreEqual(expected[tier], shares[0], 0.03, "tier " + tier + " directed share without gold");
			Assert.AreEqual(0.0, shares[1], 0.0, "gold is not live without the gold pack card");
			p.AddMetaTier("dir");
		}
	}

	private static double[] RowKindShares(MetaProgress progress, List<MetaCardRef> pool, MetaActiveSnapshot active, MetaConfigSO config, int seeds)
	{
		int directed = 0, gold = 0, mixed = 0;
		for (int seed = 1; seed <= seeds; seed++)
		{
			var rng = new System.Random(seed);
			foreach (var offer in MetaRollService.RollRow(progress, pool, active, rng, config))
			{
				if (offer.Kind == MetaOfferKind.Directed) directed++;
				else if (offer.Kind == MetaOfferKind.Gold) gold++;
				else if (offer.Kind == MetaOfferKind.Mixed) mixed++;
			}
		}
		double total = directed + gold + mixed;
		return new[] { directed / total, gold / total, mixed / total };
	}

	[Test]
	public void Gold_IsNotLiveWithoutGoldCard_NorWithoutUnownedRares_AndOncePerRow()
	{
		cfg.goldChance = 1f;
		var rng = new System.Random(7);
		MetaActiveSnapshot noGoldSnap = MetaActiveSnapshot.Capture(null);
		MetaActiveSnapshot goldSnap = MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.GoldPackId });
		for (int i = 0; i < 5; i++)
			foreach (var offer in MetaRollService.RollRow(p, pool, noGoldSnap, rng, cfg))
				Assert.AreNotEqual(MetaOfferKind.Gold, offer.Kind, "gold must not be live without obtained GoldPackId");

		// Card obtained, but every Rare owned -> no gold
		OwnAll(p, pool);
		for (int i = 0; i < 5; i++)
			foreach (var offer in MetaRollService.RollRow(p, pool, goldSnap, rng, cfg))
				Assert.AreNotEqual(MetaOfferKind.Gold, offer.Kind, "gold retires with the last Rare");

		// Card obtained + unowned Rares -> exactly one gold per row (the same-kind rule)
		p.owned.Clear();
		for (int i = 0; i < 5; i++)
		{
			int gold = 0;
			foreach (var offer in MetaRollService.RollRow(p, pool, goldSnap, rng, cfg))
				if (offer.Kind == MetaOfferKind.Gold) gold++;
			Assert.AreEqual(1, gold);
		}
	}

	[Test]
	public void MetaPool_OpensOnlyWithMetaPoolCard_AsTwoCardPacks()
	{
		cfg.metaChancePerSlot = 1f;
		var rng = new System.Random(11);
		MetaActiveSnapshot closedSnap = MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.RowWidthId });
		foreach (var offer in MetaRollService.RollRow(p, pool, closedSnap, rng, cfg))
			Assert.AreNotEqual(MetaOfferKind.Meta, offer.Kind, "meta pool is closed without obtained MetaPoolId");

		MetaActiveSnapshot openSnap = MetaActiveSnapshot.Capture(new List<string>
		{
			MetaFixedUnlockCatalog.MetaPoolId,
			MetaFixedUnlockCatalog.RowWidthId
		});
		var openRow = MetaRollService.RollRow(p, pool, openSnap, rng, cfg);
		Assert.AreEqual(4, openRow.Count, "row width reads RowWidthId in the snapshot");
		foreach (var offer in openRow)
		{
			Assert.AreEqual(MetaOfferKind.Meta, offer.Kind);
			Assert.AreEqual(2, offer.MetaIds.Count, "a meta offer is a pack of two");
		}
	}

	[Test]
	public void DirectedKinds_AreUniquePerRow_AndExhaustedKindsFallBackToMixed()
	{
		cfg.directedCap = 1f;
		cfg.directedChance = 1f;
		cfg.goldChance = 0f;
		cfg.metaChancePerSlot = 0f;
		var rng = new System.Random(3);
		MetaActiveSnapshot closedSnap = MetaActiveSnapshot.Capture(null);
		foreach (var offer in MetaRollService.RollRow(p, pool, closedSnap, rng, cfg))
			Assert.AreNotEqual(MetaOfferKind.Directed, offer.Kind, "no directed packs without obtained DirectedPackId even at p = 1");

		MetaActiveSnapshot directedSnap = MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.DirectedPackId });
		var row = MetaRollService.RollRow(p, pool, directedSnap, rng, cfg);
		var kinds = new HashSet<int>();
		foreach (var offer in row)
		{
			Assert.AreEqual(MetaOfferKind.Directed, offer.Kind);
			Assert.IsTrue(kinds.Add(offer.DirectedKind), "at most one pack per kind per row");
		}

		OwnAll(p, pool);
		foreach (var offer in MetaRollService.RollRow(p, pool, directedSnap, rng, cfg))
			Assert.AreEqual(MetaOfferKind.Mixed, offer.Kind, "an exhausted pool never rolls a directed pack");
	}

	[Test]
	public void PackSize_IsTwoForTheFirstFivePicks_ThenThree()
	{
		Assert.AreEqual(2, MetaRollService.PackSize(5, cfg));
		Assert.AreEqual(3, MetaRollService.PackSize(6, cfg));
	}

	// ------------------------------------------------------------------ packs

	[Test]
	public void HasRemainingPackRewards_TracksTheWholePool_NotJustTheDirectedKinds()
	{
		Assert.IsTrue(MetaRollService.HasRemainingPackRewards(p, pool));
		Assert.IsFalse(MetaRollService.HasRemainingPackRewards(p, null), "a missing pool graduates (nothing to unlock)");
		Assert.IsFalse(MetaRollService.HasRemainingPackRewards(null, pool));

		// Every pool card matching a directed kind is owned, but one kindless card is not:
		// AvailableKinds would report graduation, the pool check must not (R16's exact filter).
		var kindless = new MetaCardRef { TypeID = "KL_U", Rarity = EnumStorage.Rarity.Uncommon, Tags = System.Array.Empty<EnumStorage.Tag>() };
		OwnAll(p, pool);
		var kindlessPool = new List<MetaCardRef>(pool) { kindless };
		Assert.AreEqual(0, MetaRollService.AvailableKinds(p, kindlessPool).Count, "precondition: no directed kind holds an unowned card");
		Assert.IsTrue(MetaRollService.HasRemainingPackRewards(p, kindlessPool));

		p.owned.Add(kindless.TypeID);
		Assert.IsFalse(MetaRollService.HasRemainingPackRewards(p, kindlessPool));
	}

	[Test]
	public void Packs_DoNotRepeatWithinOneRunEnd()
	{
		cfg.goldChance = 0f;
		cfg.directedChance = 1f;
		var rng = new System.Random(5);
		var claimed = new HashSet<string>();
		var offer = new MetaOffer { Kind = MetaOfferKind.Mixed };
		for (int pick = 1; pick <= 6; pick++)
		{
			var picked = MetaRollService.Materialize(offer, p, pool, pick, rng, claimed, cfg);
			foreach (var id in picked)
			{
				Assert.IsFalse(claimed.Contains(id), "a run-end never shares a card across picks");
				claimed.Add(id);
			}
			foreach (var id in picked) p.owned.Add(id);
		}
	}

	[Test]
	public void GoldPack_DirectedSlotIsARare()
	{
		var rng = new System.Random(9);
		var picked = MetaRollService.Materialize(new MetaOffer { Kind = MetaOfferKind.Gold }, p, pool, 6, rng, null, cfg);
		Assert.AreEqual(3, picked.Count);
		var first = pool.Find(c => c.TypeID == picked[0]);
		Assert.AreEqual(EnumStorage.Rarity.Rare, first.Rarity);
	}

	[Test]
	public void DirectedPack_DirectedSlotMatchesTheKind()
	{
		var rng = new System.Random(13);
		var picked = MetaRollService.Materialize(
			new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindGrave },
			p, pool, 1, rng, null, cfg);
		Assert.AreEqual("GR_U", picked[0], "the directed slot comes from the kind's own pool");
	}

	[Test]
	public void MetaOffer_ClaimsNoCards()
	{
		var offer = new MetaOffer { Kind = MetaOfferKind.Meta };
		offer.MetaIds.Add("xp");
		var picked = MetaRollService.Materialize(offer, p, pool, 1, new System.Random(1), null, cfg);
		CollectionAssert.AreEqual(new[] { "xp" }, picked);
	}
}
