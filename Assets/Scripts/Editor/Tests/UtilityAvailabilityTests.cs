using System.Collections.Generic;
using System.Linq;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Pure outer-loop gate: a target-dependent utility is offerable only while the unlocked pool
/// holds enough stable targets for every requirement, with the threshold set on MetaConfigSO.
/// </summary>
public class UtilityAvailabilityTests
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
		Object.DestroyImmediate(cfg);
	}

	private static MetaCardRef Stable(string id, EnumStorage.Rarity rarity, params EnumStorage.Tag[] tags)
	{
		return new MetaCardRef
		{
			TypeID = id,
			Rarity = rarity,
			Tags = tags,
			IsCombat = true,
			IsUtility = false
		};
	}

	private static MetaCardRef Utility(string id, EnumStorage.Rarity rarity, EnumStorage.UtilityKind kind)
	{
		return new MetaCardRef
		{
			TypeID = id,
			Rarity = rarity,
			IsCombat = false,
			IsUtility = true,
			UtilityKind = kind
		};
	}

	private static MetaCardRef WeightUtility(string id, EnumStorage.Rarity rarity, params EnumStorage.Rarity[] weights)
	{
		var card = Utility(id, rarity, EnumStorage.UtilityKind.RarityWeight);
		card.WeightRarities = weights;
		return card;
	}

	private static MetaOffer Mixed()
	{
		return new MetaOffer { Kind = MetaOfferKind.Mixed };
	}

	private static List<string> Pick(MetaOffer offer, MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg, int seed)
	{
		return MetaRollService.Materialize(offer, progress, pool, 1, new System.Random(seed), null, cfg);
	}

	[Test]
	public void MinStableTargets_DefaultsToFive_IsConfigurable_ZeroDisables()
	{
		Assert.AreEqual(5, UtilityAvailability.DefaultMinStableTargets);
		Assert.AreEqual(5, cfg.utilityStableTargetMin);
		Assert.AreEqual(5, UtilityAvailability.MinStableTargets(cfg));
		Assert.AreEqual(5, UtilityAvailability.MinStableTargets(null));

		cfg.utilityStableTargetMin = 7;
		Assert.AreEqual(7, UtilityAvailability.MinStableTargets(cfg));
		cfg.utilityStableTargetMin = -4;
		Assert.AreEqual(0, UtilityAvailability.MinStableTargets(cfg), "Negative configuration behaves as off.");
	}

	[Test]
	public void RequirementsOf_MapsRarity_MultiWeight_AndTag_AndSkipsNonUtilityKinds()
	{
		var slotU = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var slotR = Utility("SLOT_R", EnumStorage.Rarity.Rare, EnumStorage.UtilityKind.RaritySlotR);
		var weight = WeightUtility("WEIGHT", EnumStorage.Rarity.Common,
			EnumStorage.Rarity.Uncommon, EnumStorage.Rarity.Rare, EnumStorage.Rarity.Uncommon, EnumStorage.Rarity.Common);
		var tag = Utility("TAG", EnumStorage.Rarity.Uncommon, EnumStorage.UtilityKind.ReservedTag);
		tag.ReservedTag = EnumStorage.Tag.Curse;
		var income = Utility("INCOME", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.Income);
		var plain = Stable("PLAIN", EnumStorage.Rarity.Common);

		var reqU = UtilityAvailability.RequirementsOf(slotU);
		Assert.AreEqual(1, reqU.Count);
		Assert.AreEqual(UtilityAvailability.RequirementKind.Rarity, reqU[0].Kind);
		Assert.AreEqual(EnumStorage.Rarity.Uncommon, reqU[0].Rarity);

		var reqR = UtilityAvailability.RequirementsOf(slotR);
		Assert.AreEqual(1, reqR.Count);
		Assert.AreEqual(EnumStorage.Rarity.Rare, reqR[0].Rarity);

		var reqW = UtilityAvailability.RequirementsOf(weight);
		CollectionAssert.AreEqual(new[] { EnumStorage.Rarity.Uncommon, EnumStorage.Rarity.Rare, EnumStorage.Rarity.Common },
			reqW.Select(r => r.Rarity).ToArray(), "Each positive weight tier is a requirement, deduplicated.");

		var reqT = UtilityAvailability.RequirementsOf(tag);
		Assert.AreEqual(1, reqT.Count);
		Assert.AreEqual(UtilityAvailability.RequirementKind.Tag, reqT[0].Kind);
		Assert.AreEqual(EnumStorage.Tag.Curse, reqT[0].Tag);

		Assert.IsFalse(UtilityAvailability.IsTargetDependent(income));
		Assert.AreEqual(0, UtilityAvailability.RequirementsOf(income).Count);
		Assert.IsFalse(UtilityAvailability.IsTargetDependent(plain));
		// A utility kind only matters while the card is actually a utility passive.
		Assert.IsFalse(UtilityAvailability.IsTargetDependent(new MetaCardRef
		{
			TypeID = "FAKE", Rarity = EnumStorage.Rarity.Common, IsUtility = false, UtilityKind = EnumStorage.UtilityKind.RaritySlotU
		}));
		Assert.IsTrue(UtilityAvailability.MeetsTargets(income, p, new List<MetaCardRef> { income }, cfg));
	}

	[Test]
	public void CountStableTargets_CountsOnlyUnlocked_NonMeter_NonStart_NonUtility_Cards()
	{
		var u1 = Stable("U1", EnumStorage.Rarity.Uncommon);
		var u2 = Stable("U2", EnumStorage.Rarity.Uncommon);
		var u3 = Stable("U3", EnumStorage.Rarity.Uncommon);
		var lockedU = Stable("U_LOCKED", EnumStorage.Rarity.Uncommon);
		var meter = Stable("U_METER", EnumStorage.Rarity.Uncommon);
		meter.IsStableTarget = false;
		var start = Stable("U_START", EnumStorage.Rarity.Uncommon);
		start.IsStableTarget = false;
		var utility = Utility("U_UTIL", EnumStorage.Rarity.Uncommon, EnumStorage.UtilityKind.Income);
		var pool = new List<MetaCardRef> { u1, u2, u3, lockedU, meter, start, utility };
		foreach (string id in new[] { "U1", "U2", "U3", "U_METER", "U_START", "U_UTIL" }) p.owned.Add(id);
		var req = new UtilityAvailability.Requirement
		{
			Kind = UtilityAvailability.RequirementKind.Rarity, Rarity = EnumStorage.Rarity.Uncommon
		};

		Assert.AreEqual(3, UtilityAvailability.CountStableTargets(req, p, pool),
			"Owned meter/start/utility cards never count as effect targets; an unowned card is locked.");
		Assert.AreEqual(4, UtilityAvailability.CountStableTargets(req, p, pool, new HashSet<string> { "U_LOCKED" }),
			"extraUnlocked lets the pack validator count targets unlocked by the same pack.");

		var curseOwned = Stable("TAG_OWNED", EnumStorage.Rarity.Common, EnumStorage.Tag.Curse);
		var curseLocked = Stable("TAG_LOCKED", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Curse);
		var other = Stable("TAG_OTHER", EnumStorage.Rarity.Uncommon, EnumStorage.Tag.Bury);
		p.owned.Add(curseOwned.TypeID);
		p.owned.Add(other.TypeID);
		var tagReq = new UtilityAvailability.Requirement { Kind = UtilityAvailability.RequirementKind.Tag, Tag = EnumStorage.Tag.Curse };
		Assert.AreEqual(1, UtilityAvailability.CountStableTargets(tagReq, p, new List<MetaCardRef> { curseOwned, curseLocked, other }));
		Assert.AreEqual(2, UtilityAvailability.CountStableTargets(tagReq, p, new List<MetaCardRef> { curseOwned, curseLocked, other },
			new HashSet<string> { "TAG_LOCKED" }));
	}

	[Test]
	public void MeetsTargets_UsesConfiguredThreshold_AndOwnedIsGrandfathered()
	{
		var slot = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var targets = new List<MetaCardRef>
		{
			Stable("U1", EnumStorage.Rarity.Uncommon), Stable("U2", EnumStorage.Rarity.Uncommon),
			Stable("U3", EnumStorage.Rarity.Uncommon), slot
		};
		foreach (string id in new[] { "U1", "U2", "U3" }) p.owned.Add(id);

		Assert.IsFalse(UtilityAvailability.MeetsTargets(slot, p, targets, cfg));
		Assert.IsFalse(UtilityAvailability.IsUnlocked(slot, p, targets, cfg));
		Assert.IsTrue(UtilityAvailability.IsPending(slot, p, targets, cfg));

		cfg.utilityStableTargetMin = 3;
		Assert.IsTrue(UtilityAvailability.MeetsTargets(slot, p, targets, cfg));
		Assert.IsTrue(UtilityAvailability.IsUnlocked(slot, p, targets, cfg));
		Assert.IsFalse(UtilityAvailability.IsPending(slot, p, targets, cfg));
		Assert.IsTrue(UtilityAvailability.CanOffer(slot, p, targets, cfg));

		var fresh = new MetaProgress();
		cfg.utilityStableTargetMin = 0;
		Assert.IsTrue(UtilityAvailability.MeetsTargets(slot, fresh, targets, cfg), "0 turns the gate off.");
		Assert.IsTrue(UtilityAvailability.IsUnlocked(slot, fresh, targets, cfg));
		Assert.IsFalse(UtilityAvailability.IsPending(slot, fresh, targets, cfg));

		cfg.utilityStableTargetMin = 5;
		fresh.owned.Add("SLOT_U");
		Assert.IsTrue(UtilityAvailability.IsUnlocked(slot, fresh, targets, cfg), "An owned card stays unlocked without targets.");
		Assert.IsFalse(UtilityAvailability.IsPending(slot, fresh, targets, cfg));
		Assert.IsFalse(UtilityAvailability.CanOffer(slot, fresh, targets, cfg), "Owned cards are not offered again.");
	}

	[Test]
	public void CanReachWithPack_BoundsSamePackNewTargetsByPackSize()
	{
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var pool = new List<MetaCardRef> { util };
		for (int i = 1; i <= 6; i++) pool.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));

		Assert.IsTrue(UtilityAvailability.CanReachWithPack(util, p, pool, cfg, pool.Skip(1).ToList(), 6),
			"Five fresh Uncommons fit beside the utility in a six-slot pack.");
		Assert.IsFalse(UtilityAvailability.CanReachWithPack(util, p, pool, cfg, pool.Skip(1).ToList(), 5),
			"With four other slots only four of the five needed targets can arrive in the same pack.");

		foreach (string id in new[] { "U1", "U2", "U3", "U4" }) p.owned.Add(id);
		var fresh = pool.Where(c => !p.owned.Contains(c.TypeID)).ToList();
		Assert.IsTrue(UtilityAvailability.CanReachWithPack(util, p, pool, cfg, fresh, 2),
			"At 4/5 live targets the second slot can bring the fifth.");
		Assert.IsFalse(UtilityAvailability.CanReachWithPack(util, p, pool, cfg, fresh, 1));

		var noFresh = new List<MetaCardRef>(pool);
		noFresh.RemoveAll(c => c.TypeID == "U5" || c.TypeID == "U6");
		Assert.IsFalse(UtilityAvailability.CanReachWithPack(util, p, noFresh, cfg, new List<MetaCardRef> { util }, 2),
			"No fresh matching target exists in the remaining pool.");

		cfg.utilityStableTargetMin = 3;
		p.owned.Add("U5");
		Assert.IsTrue(UtilityAvailability.CanReachWithPack(util, p, pool, cfg,
			pool.Where(c => !p.owned.Contains(c.TypeID)).ToList(), 2), "The reach check reads the configured threshold.");
	}

	[Test]
	public void Materialize_ExcludesDormantUtility_WhenNoPackCouldActivateIt()
	{
		cfg.packSizeEarly = 2;
		cfg.earlyPickCount = 50;
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var pool = new List<MetaCardRef> { util };
		for (int i = 1; i <= 6; i++) pool.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));

		for (int seed = 0; seed < 200; seed++)
		{
			var picked = Pick(Mixed(), p, pool, cfg, seed);
			Assert.AreEqual(2, picked.Count);
			Assert.IsFalse(picked.Contains("SLOT_U"), "Only 1 new target fits with the utility but 5 are needed.");
			Assert.IsTrue(picked.All(id => id.StartsWith("U")));
		}
	}

	[Test]
	public void Materialize_OffersUtilityOnlyWhenTheSamePackCompletesItsTargets()
	{
		cfg.packSizeEarly = 2;
		cfg.earlyPickCount = 50;
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var pool = new List<MetaCardRef> { util };
		for (int i = 1; i <= 6; i++) pool.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));
		foreach (string id in new[] { "U1", "U2", "U3", "U4" }) p.owned.Add(id);

		bool sawUtility = false;
		for (int seed = 0; seed < 200; seed++)
		{
			var picked = Pick(Mixed(), p, pool, cfg, seed);
			Assert.AreEqual(2, picked.Count);
			if (!picked.Contains("SLOT_U")) continue;
			sawUtility = true;
			Assert.IsTrue(picked.Any(id => id == "U5" || id == "U6"),
				"At 4/5, only a pack that also carries the fifth Uncommon may keep the utility.");
			var extra = new HashSet<string>(picked);
			Assert.IsTrue(UtilityAvailability.MeetsTargets(util, p, pool, cfg, extra));
		}
		Assert.IsTrue(sawUtility, "Seeds where the utility is drawn beside the fifth target must be reachable.");
	}

	[Test]
	public void Materialize_OnceTargetsAreLive_UtilitySharesNormalPackSlot()
	{
		cfg.packSizeEarly = 2;
		cfg.earlyPickCount = 50;
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var pool = new List<MetaCardRef> { util };
		for (int i = 1; i <= 6; i++) pool.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));
		foreach (string id in new[] { "U1", "U2", "U3", "U4", "U5" }) p.owned.Add(id);

		var picked = Pick(Mixed(), p, pool, cfg, 3);
		CollectionAssert.AreEquivalent(new[] { "SLOT_U", "U6" }, picked,
			"With targets already live the utility is an ordinary candidate, not a same-pack special case.");

		p.owned.Add("U6");
		var onlyUtility = Pick(Mixed(), p, pool, cfg, 4);
		CollectionAssert.AreEqual(new[] { "SLOT_U" }, onlyUtility, "A live utility can remain as the final unowned card.");
	}

	[Test]
	public void HasUnowned_And_AvailableKinds_IgnoreDormantUtility_UntilThresholdIsMet()
	{
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var targets = new List<MetaCardRef>();
		for (int i = 1; i <= 5; i++) targets.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));
		var pool = new List<MetaCardRef> { util };
		pool.AddRange(targets);

		// Only the utility remains unowned, but its target group is empty: it must not keep the outer loop open.
		foreach (var t in targets) p.owned.Add(t.TypeID);
		// Start from a state where no other unowned card exists.
		Assert.IsTrue(UtilityAvailability.CanOffer(util, p, pool, cfg));

		var dormantProgress = new MetaProgress();
		var dormantUtil = Utility("DORMANT", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotR);
		var dormantPool = new List<MetaCardRef> { dormantUtil };
		Assert.IsFalse(UtilityAvailability.CanOffer(dormantUtil, dormantProgress, dormantPool, cfg));
		Assert.IsFalse(MetaRollService.HasUnowned(dormantProgress, dormantPool, cfg));
		Assert.AreEqual(0, MetaRollService.AvailableKinds(dormantProgress, dormantPool, cfg).Count);

		var fullPool = new List<MetaCardRef> { util };
		fullPool.AddRange(targets);
		var ownedProgress = new MetaProgress();
		ownedProgress.owned.Add("U1");
		// Uncommon U1 alone is owned; no live Uncommon group exists yet. The utility must not be offered.
		Assert.IsFalse(UtilityAvailability.CanOffer(util, ownedProgress, fullPool, cfg));

		var emptyProgress = new MetaProgress();
		foreach (var t in targets) emptyProgress.owned.Add(t.TypeID);
		Assert.IsTrue(UtilityAvailability.CanOffer(util, emptyProgress, pool, cfg));
		Assert.IsTrue(MetaRollService.HasUnowned(emptyProgress, pool, cfg));
		CollectionAssert.Contains(MetaRollService.AvailableKinds(emptyProgress, pool, cfg), MetaRollService.KindUtility);

		emptyProgress.owned.Add(util.TypeID);
		Assert.IsFalse(MetaRollService.HasUnowned(emptyProgress, pool, cfg));
		Assert.AreEqual(0, MetaRollService.AvailableKinds(emptyProgress, pool, cfg).Count);
	}

	[Test]
	public void GoldLive_IgnoresRareUtility_UntilItsRareTargetsAreLive()
	{
		var util = Utility("SLOT_R", EnumStorage.Rarity.Rare, EnumStorage.UtilityKind.RaritySlotR);
		var pool = new List<MetaCardRef> { util };
		Assert.IsFalse(MetaRollService.GoldLive(99, p, pool, cfg));
		for (int i = 1; i <= 5; i++)
		{
			var target = Stable("R" + i, EnumStorage.Rarity.Rare);
			pool.Add(target);
			p.owned.Add(target.TypeID);
		}
		Assert.IsTrue(MetaRollService.GoldLive(99, p, pool, cfg));
		Assert.IsTrue(UtilityAvailability.CanOffer(util, p, pool, cfg));
	}

	[Test]
	public void RealPool_InitialState_GatesUnreachableUtilities_AndPackDrawsRespectTheGate()
	{
		MetaPoolProvider.ResetForTests();
		var poolSo = AssetDatabase.LoadAssetAtPath<DeckSO>("Assets/SORefs/ShopRefs/ShopPoolRef.asset");
		var liveCfg = AssetDatabase.LoadAssetAtPath<MetaConfigSO>("Assets/SORefs/OuterLoop/MetaConfig.asset");
		Assert.IsNotNull(poolSo);
		Assert.IsNotNull(liveCfg);
		Assert.AreEqual(5, liveCfg.utilityStableTargetMin);
		var refs = MetaPoolProvider.Build(poolSo);
		var empty = new MetaProgress();
		Assert.AreEqual(30, refs.Count(r => UtilityAvailability.IsUnlocked(r, empty, refs, liveCfg)),
			"Default-open shrinks from 32 to 30 while the two Uncommon-dependent Commons have no targets.");
		Assert.AreEqual(2, refs.Count(r => r.Rarity == EnumStorage.Rarity.Common
			&& UtilityAvailability.IsPending(r, empty, refs, liveCfg)));
		foreach (string id in new[] { "UTILITY_SLOT_U_1", "UTILITY_WEIGHT_U" })
		{
			var card = refs.Single(r => r.TypeID == id);
			Assert.IsTrue(UtilityAvailability.IsPending(card, empty, refs, liveCfg), id);
			Assert.IsFalse(UtilityAvailability.CanOffer(card, empty, refs, liveCfg), id);
		}
		foreach (string id in new[] { "UTILITY_SLOT_U_2", "UTILITY_SLOT_R", "UTILITY_TAG_AWAKEN", "UTILITY_TAG_CURSE", "UTILITY_WEIGHT_R" })
		{
			var card = refs.Single(r => r.TypeID == id);
			Assert.IsFalse(UtilityAvailability.CanOffer(card, empty, refs, liveCfg), id);
		}
		Assert.IsTrue(UtilityAvailability.CanOffer(refs.Single(r => r.TypeID == "UTILITY_TAG_REVIVE"), empty, refs, liveCfg),
			"Revive already has 6 default-open Commons, so its tag utility is live from the start.");
		Assert.IsTrue(UtilityAvailability.CanOffer(refs.Single(r => r.TypeID == "UTILITY_INCOME_1"), empty, refs, liveCfg));

		// These five each need 5 live targets and cannot complete that gap inside a 2- or 3-card pack.
		var unreachable = new HashSet<string>
		{
			"UTILITY_SLOT_U_1", "UTILITY_WEIGHT_U", "UTILITY_SLOT_U_2", "UTILITY_SLOT_R", "UTILITY_WEIGHT_R"
		};
		Assert.AreEqual(5, unreachable.Count);
		for (int seed = 0; seed < 150; seed++)
		{
			foreach (int pickIndex in new[] { 1, 6 })
			{
				var picked = MetaRollService.Materialize(Mixed(), empty, refs, pickIndex, new System.Random(seed), null, liveCfg);
				int expectedSize = pickIndex == 1 ? liveCfg.packSizeEarly : liveCfg.packSizeLate;
				Assert.AreEqual(expectedSize, picked.Count);
				var extra = new HashSet<string>(picked);
				foreach (string id in picked)
				{
					Assert.IsFalse(unreachable.Contains(id), "A dormant target-dependent utility was offered: " + id);
					var card = refs.Single(r => r.TypeID == id);
					if (!UtilityAvailability.IsTargetDependent(card)) continue;
					Assert.IsTrue(UtilityAvailability.MeetsTargets(card, empty, refs, liveCfg, extra),
						"A gated utility in a pack must meet its targets within that pack: " + id);
				}
			}
		}

		foreach (var target in refs.Where(r => r.Rarity == EnumStorage.Rarity.Uncommon && UtilityAvailability.IsStableTarget(r)).Take(5))
			empty.owned.Add(target.TypeID);
		Assert.IsTrue(UtilityAvailability.IsUnlocked(refs.Single(r => r.TypeID == "UTILITY_SLOT_U_1"), empty, refs, liveCfg));
		Assert.IsTrue(UtilityAvailability.IsUnlocked(refs.Single(r => r.TypeID == "UTILITY_WEIGHT_U"), empty, refs, liveCfg));
		Assert.IsFalse(UtilityAvailability.IsPending(refs.Single(r => r.TypeID == "UTILITY_SLOT_U_1"), empty, refs, liveCfg));

		MetaPoolProvider.ResetForTests();
	}
}
