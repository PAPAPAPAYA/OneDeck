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
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(slot, p, targets, cfg),
			"A default-open Common is already unlocked, so it is not a pack reward.");

		var fresh = new MetaProgress();
		cfg.utilityStableTargetMin = 0;
		Assert.IsTrue(UtilityAvailability.MeetsTargets(slot, fresh, targets, cfg), "0 turns the gate off.");
		Assert.IsTrue(UtilityAvailability.IsUnlocked(slot, fresh, targets, cfg));
		Assert.IsFalse(UtilityAvailability.IsPending(slot, fresh, targets, cfg));

		cfg.utilityStableTargetMin = 5;
		fresh.owned.Add("SLOT_U");
		Assert.IsTrue(UtilityAvailability.IsUnlocked(slot, fresh, targets, cfg), "An owned card stays unlocked without targets.");
		Assert.IsFalse(UtilityAvailability.IsPending(slot, fresh, targets, cfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(slot, fresh, targets, cfg), "Owned cards are not offered again.");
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
		var util = Utility("SLOT_U", EnumStorage.Rarity.Uncommon, EnumStorage.UtilityKind.RaritySlotU);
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
	public void Materialize_DoesNotOfferDefaultOpenUtilityAsAPackReward()
	{
		cfg.packSizeEarly = 2;
		cfg.earlyPickCount = 50;
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var pool = new List<MetaCardRef> { util };
		for (int i = 1; i <= 6; i++) pool.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));
		foreach (string id in new[] { "U1", "U2", "U3", "U4", "U5" }) p.owned.Add(id);

		var picked = Pick(Mixed(), p, pool, cfg, 3);
		CollectionAssert.AreEqual(new[] { "U6" }, picked,
			"Targets are live, so the Common utility is already unlocked and must not consume or fill a pack slot.");
		Assert.IsTrue(UtilityAvailability.IsUnlocked(util, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(util, p, pool, cfg));
	}

	[Test]
	public void Materialize_NeverIncludesACommonUtility_EvenWhenTheSamePackCouldCompleteIt()
	{
		cfg.utilityStableTargetMin = 2;
		cfg.packSizeEarly = 3;
		cfg.packSizeLate = 3;
		cfg.earlyPickCount = 50;
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var pool = new List<MetaCardRef> { util };
		for (int i = 1; i <= 5; i++) pool.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));

		Assert.IsTrue(UtilityAvailability.CanReachWithPack(util, p, pool, cfg, pool, 3),
			"Precondition: a 3-card pack can clear the configured threshold with two new targets.");
		Assert.IsTrue(UtilityAvailability.MeetsTargets(util, p, pool, cfg, new HashSet<string> { "U1", "U2" }));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(util, p, pool, cfg,
			new HashSet<string> { "U1", "U2" }), "A Common utility auto-opens and is never a pack reward.");

		for (int seed = 0; seed < 200; seed++)
		{
			var picked = Pick(Mixed(), p, pool, cfg, seed);
			Assert.AreEqual(3, picked.Count);
			CollectionAssert.DoesNotContain(picked, "SLOT_U");
		}
	}

	[Test]
	public void HasRemainingPackRewards_And_AvailableKinds_IgnoreDormantAndDefaultOpenUtilities()
	{
		var util = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var targets = new List<MetaCardRef>();
		for (int i = 1; i <= 5; i++) targets.Add(Stable("U" + i, EnumStorage.Rarity.Uncommon));
		var pool = new List<MetaCardRef> { util };
		pool.AddRange(targets);

		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(util, p, pool, cfg),
			"A dormant Common utility is not a reward candidate.");
		Assert.IsTrue(MetaRollService.HasRemainingPackRewards(p, pool, cfg),
			"The five locked Uncommon targets are still pack rewards.");

		var dormantProgress = new MetaProgress();
		var dormantUtil = Utility("DORMANT", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotR);
		var dormantPool = new List<MetaCardRef> { dormantUtil };
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(dormantUtil, dormantProgress, dormantPool, cfg));
		Assert.IsFalse(MetaRollService.HasRemainingPackRewards(dormantProgress, dormantPool, cfg));
		Assert.AreEqual(0, MetaRollService.AvailableKinds(dormantProgress, dormantPool, cfg).Count);

		// Every target is owned, so the utility is automatically unlocked. It must not keep
		// the outer loop open merely because it never entered owned.
		foreach (var t in targets) p.owned.Add(t.TypeID);
		Assert.IsTrue(UtilityAvailability.IsUnlocked(util, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(util, p, pool, cfg));
		Assert.IsFalse(MetaRollService.HasRemainingPackRewards(p, pool, cfg));
		Assert.AreEqual(0, MetaRollService.AvailableKinds(p, pool, cfg).Count);

		// A non-Common utility is not default-open: it stays a reward while its targets are live,
		// and retirement still follows its own owned flag.
		var rareUtil = Utility("SLOT_R", EnumStorage.Rarity.Rare, EnumStorage.UtilityKind.RaritySlotR);
		var rarePool = new List<MetaCardRef> { rareUtil };
		var rareProgress = new MetaProgress();
		for (int i = 1; i <= 5; i++)
		{
			var rare = Stable("R" + i, EnumStorage.Rarity.Rare);
			rarePool.Add(rare);
		}
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(rareUtil, rareProgress, rarePool, cfg),
			"No Rare targets are live yet.");
		foreach (var card in rarePool)
			if (card != rareUtil) rareProgress.owned.Add(card.TypeID);
		Assert.IsTrue(UtilityAvailability.IsPackRewardCandidate(rareUtil, rareProgress, rarePool, cfg),
			"A locked non-Common utility with live targets is still a pack reward.");
		Assert.IsTrue(MetaRollService.HasRemainingPackRewards(rareProgress, rarePool, cfg));
		CollectionAssert.Contains(MetaRollService.AvailableKinds(rareProgress, rarePool, cfg), MetaRollService.KindUtility);

		rareProgress.owned.Add(rareUtil.TypeID);
		Assert.IsFalse(MetaRollService.HasRemainingPackRewards(rareProgress, rarePool, cfg));
		Assert.AreEqual(0, MetaRollService.AvailableKinds(rareProgress, rarePool, cfg).Count);
	}

	[Test]
	public void IsPackRewardCandidate_ExcludesEveryCommon_ButKeepsLockedNonCommons()
	{
		var commonCombat = Stable("C_COMBAT", EnumStorage.Rarity.Common);
		var commonIncome = Utility("INCOME", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.Income);
		var commonPending = Utility("SLOT_U", EnumStorage.Rarity.Common, EnumStorage.UtilityKind.RaritySlotU);
		var uncommonTarget = Stable("U1", EnumStorage.Rarity.Uncommon);
		var uncommonUtility = Utility("SLOT_R", EnumStorage.Rarity.Uncommon, EnumStorage.UtilityKind.RaritySlotR);
		var pool = new List<MetaCardRef> { commonCombat, commonIncome, commonPending, uncommonTarget, uncommonUtility };

		Assert.IsTrue(UtilityAvailability.IsUnlocked(commonCombat, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(commonCombat, p, pool, cfg));
		Assert.IsTrue(UtilityAvailability.IsUnlocked(commonIncome, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(commonIncome, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsUnlocked(commonPending, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(commonPending, p, pool, cfg));

		Assert.IsFalse(UtilityAvailability.IsUnlocked(uncommonTarget, p, pool, cfg));
		Assert.IsTrue(UtilityAvailability.IsPackRewardCandidate(uncommonTarget, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsUnlocked(uncommonUtility, p, pool, cfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(uncommonUtility, p, pool, cfg),
			"Its Rare target group is still empty.");
	}

	[Test]
	public void GoldLive_IgnoresRareUtility_UntilItsRareTargetsAreLive()
	{
		var util = Utility("SLOT_R", EnumStorage.Rarity.Rare, EnumStorage.UtilityKind.RaritySlotR);
		var pool = new List<MetaCardRef> { util };
		var goldSnap = MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.GoldPackId });
		Assert.IsFalse(MetaRollService.GoldLive(goldSnap, p, pool, cfg));
		for (int i = 1; i <= 5; i++)
		{
			var target = Stable("R" + i, EnumStorage.Rarity.Rare);
			pool.Add(target);
			p.owned.Add(target.TypeID);
		}
		Assert.IsTrue(MetaRollService.GoldLive(goldSnap, p, pool, cfg));
		Assert.IsTrue(UtilityAvailability.IsPackRewardCandidate(util, p, pool, cfg));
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
			Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(card, empty, refs, liveCfg), id);
		}
		foreach (string id in new[] { "UTILITY_SLOT_U_2", "UTILITY_SLOT_R", "UTILITY_TAG_AWAKEN", "UTILITY_TAG_CURSE", "UTILITY_WEIGHT_R" })
		{
			var card = refs.Single(r => r.TypeID == id);
			Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(card, empty, refs, liveCfg), id);
		}
		var reviveUtility = refs.Single(r => r.TypeID == "UTILITY_TAG_REVIVE");
		Assert.IsTrue(UtilityAvailability.IsPackRewardCandidate(reviveUtility, empty, refs, liveCfg),
			"Revive has 6 default-open Commons, so its Uncommon tag utility is live and a pack reward from the start.");
		Assert.IsFalse(UtilityAvailability.IsUnlocked(reviveUtility, empty, refs, liveCfg),
			"The Uncommon tag utility is not unlocked until drawn.");
		Assert.IsFalse(UtilityAvailability.IsPending(reviveUtility, empty, refs, liveCfg));
		var incomeUtility = refs.Single(r => r.TypeID == "UTILITY_INCOME_1");
		Assert.IsTrue(UtilityAvailability.IsUnlocked(incomeUtility, empty, refs, liveCfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(incomeUtility, empty, refs, liveCfg));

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
					Assert.AreNotEqual(EnumStorage.Rarity.Common, card.Rarity,
						"A Common was offered as a pack reward: " + id);
					Assert.IsFalse(UtilityAvailability.IsUnlocked(card, empty, refs, liveCfg),
						"An already unlocked card was offered as a pack reward: " + id);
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
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(refs.Single(r => r.TypeID == "UTILITY_SLOT_U_1"), empty, refs, liveCfg));
		Assert.IsFalse(UtilityAvailability.IsPackRewardCandidate(refs.Single(r => r.TypeID == "UTILITY_WEIGHT_U"), empty, refs, liveCfg));

		// Once every non-Common card is owned, all 32 Commons are unlocked by rule and no pack
		// reward remains. owned stays at 81; graduation must not wait for Commons to enter owned.
		var complete = new MetaProgress();
		foreach (var card in refs)
			if (card.Rarity != EnumStorage.Rarity.Common) complete.owned.Add(card.TypeID);
		Assert.AreEqual(81, complete.owned.Count);
		Assert.AreEqual(refs.Count, refs.Count(r => UtilityAvailability.IsUnlocked(r, complete, refs, liveCfg)),
			"Every card is unlocked once the 81-card pull pool is owned.");
		Assert.IsFalse(MetaRollService.HasRemainingPackRewards(complete, refs, liveCfg),
			"Default-open Commons never enter owned, so graduation must not count them as remaining rewards.");
		Assert.AreEqual(0, MetaRollService.AvailableKinds(complete, refs, liveCfg).Count);

		MetaPoolProvider.ResetForTests();
	}
}
