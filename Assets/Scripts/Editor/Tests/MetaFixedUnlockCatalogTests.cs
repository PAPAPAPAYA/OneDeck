using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The fixed unlock catalog (plan-meta-fixed-unlock-cards-2026-12-21): id integrity, the
/// threshold/step pairing against the live gate constants (the guard that fails when someone adds
/// a game-count gate without a card), and the Due semantics the settle presentation runs on.
/// </summary>
public class MetaFixedUnlockCatalogTests
{
	private MetaConfigSO cfg;
	private PhaseManager phase;
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_catalog_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		phase = new GameObject("MetaFixedUnlockCatalogTestsPhase").AddComponent<PhaseManager>();
	}

	[TearDown]
	public void TearDown()
	{
		if (phase != null) UnityEngine.Object.DestroyImmediate(phase.gameObject);
		UnityEngine.Object.DestroyImmediate(cfg);
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
	}

	[Test]
	public void Catalog_HasSeventeenUniqueSortedEntries()
	{
		Assert.AreEqual(17, MetaFixedUnlockCatalog.All.Count);
		var ids = new HashSet<string>();
		var iconKeys = new HashSet<string>();
		// Cards share an icon by class (caps x4, slots x2, run_shape x2, self_pick x3, the rest x1):
		// the catalog uses all nine approved keys, not one unique key per card (plan §2).
		var approvedIconKeys = new HashSet<string>
		{
			"directed_pack", "gold_pack", "slots", "caps", "run_shape", "row_width", "meta_pool", "xp_gain", "self_pick"
		};
		int lastGames = 0;
		foreach (var def in MetaFixedUnlockCatalog.All)
		{
			Assert.IsTrue(ids.Add(def.Id), "ids are persistence keys - a duplicate breaks the mirror");
			StringAssert.StartsWith("fixed_g", def.Id);
			Assert.GreaterOrEqual(def.Games, lastGames, "All is ordered by threshold, then table order");
			lastGames = def.Games;
			Assert.IsFalse(string.IsNullOrEmpty(def.DisplayName));
			Assert.IsFalse(string.IsNullOrEmpty(def.Effect));
			Assert.IsTrue(approvedIconKeys.Contains(def.IconKey), "unknown icon key: " + def.IconKey);
			iconKeys.Add(def.IconKey);
		}
		CollectionAssert.AreEquivalent(approvedIconKeys, iconKeys, "every approved icon class is used");
		Assert.AreEqual(9, iconKeys.Count, "eight researched classes + the reused xp trophy");
	}

	[Test]
	public void Thresholds_PairWithTheLiveGates()
	{
		var slotGames = new HashSet<int>();
		var ceilingGames = new HashSet<int>();
		var runShapeGames = new HashSet<int>();
		foreach (var def in MetaFixedUnlockCatalog.All)
		{
			if (def.Id.EndsWith("_slots")) slotGames.Add(def.Games);
			if (def.Id.EndsWith("_ceilings")) ceilingGames.Add(def.Games);
			if (def.Id.EndsWith("_run_shape")) runShapeGames.Add(def.Games);
		}
		// Every live gate value must have its card - a new gate without a card is a silent unlock.
		foreach (int g in phase.runTierStartGames)
		{
			Assert.IsTrue(slotGames.Contains(g), "slot grant G" + g + " has no unlock card");
			Assert.IsTrue(runShapeGames.Contains(g), "run-shape G" + g + " has no unlock card");
		}
		foreach (int g in phase.slotCeilingGames)
			Assert.IsTrue(ceilingGames.Contains(g), "ceiling G" + g + " has no unlock card");

		Assert.AreEqual(MetaFixedUnlockCatalog.Resolve("fixed_g1_directed_packs").Games, cfg.directedFromGame);
		Assert.AreEqual(MetaFixedUnlockCatalog.Resolve("fixed_g2_gold_pack").Games, cfg.goldFromGame);
		Assert.AreEqual(MetaFixedUnlockCatalog.Resolve("fixed_g8_row_width").Games, cfg.wideRowFromGame);
		Assert.AreEqual(MetaFixedUnlockCatalog.Resolve("fixed_g11_meta_pool").Games, cfg.metaPoolFromGame + 1,
			"the upgrade pool opens strictly AFTER metaPoolFromGame - the card announces rung 11");
		Assert.AreEqual(MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.XpGainId).Games, MetaFixedUnlockCatalog.XpGainGrantGames,
			"the xp grant constant and the catalog rung must not drift apart");
	}

	[Test]
	public void CatalogThresholds_MatchReferenceConfigMetadata()
	{
		CollectionAssert.AreEqual(new[] { 4, 8 }, phase.runTierStartGames);
		CollectionAssert.AreEqual(new[] { 4, 6, 10, 20 }, phase.slotCeilingGames);
		Assert.AreEqual(1, cfg.directedFromGame);
		Assert.AreEqual(2, cfg.goldFromGame);
		Assert.AreEqual(8, cfg.wideRowFromGame);
		Assert.AreEqual(10, cfg.metaPoolFromGame);
		Assert.AreEqual(11, MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.MetaPoolId).Games);
		Assert.AreEqual(cfg.metaPoolFromGame + 1, MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.MetaPoolId).Games);
		Assert.AreEqual(10, MetaFixedUnlockCatalog.XpGainGrantGames);

		MetaConfigSO assetCfg = AssetDatabase.LoadAssetAtPath<MetaConfigSO>("Assets/SORefs/OuterLoop/MetaConfig.asset");
		Assert.IsNotNull(assetCfg, "production MetaConfig asset loads");
		Assert.AreEqual(1f, assetCfg.gradeOverflow);
		Assert.AreEqual(0.3f, assetCfg.directedChance);
		Assert.AreEqual(0.1f, assetCfg.directedPerTier);
		Assert.AreEqual(0.5f, assetCfg.directedCap);
	}

	[Test]
	public void ObtainedCounters_ReadFixedUnlocksOnly_DistinctAndBounded()
	{
		Assert.AreEqual(0, MetaFixedUnlockCatalog.RunShapeTier(null));
		Assert.AreEqual(0, MetaFixedUnlockCatalog.SlotGrantCount(null));
		Assert.AreEqual(0, MetaFixedUnlockCatalog.SlotCeilingCount(null));
		Assert.IsFalse(MetaFixedUnlockCatalog.IsActive(MetaFixedUnlockCatalog.GoldPackId, null));

		var obtained = new List<string>
		{
			MetaFixedUnlockCatalog.RunShapeG4Id,
			MetaFixedUnlockCatalog.RunShapeG4Id,
			MetaFixedUnlockCatalog.RunShapeG8Id,
			MetaFixedUnlockCatalog.SlotG4Id,
			MetaFixedUnlockCatalog.SlotG8Id,
			MetaFixedUnlockCatalog.CeilingG4Id,
			MetaFixedUnlockCatalog.CeilingG6Id,
			MetaFixedUnlockCatalog.CeilingG10Id,
			MetaFixedUnlockCatalog.CeilingG20Id,
			"not_a_catalog_id"
		};
		Assert.AreEqual(2, MetaFixedUnlockCatalog.RunShapeTier(obtained));
		Assert.AreEqual(2, MetaFixedUnlockCatalog.SlotGrantCount(obtained));
		Assert.AreEqual(4, MetaFixedUnlockCatalog.SlotCeilingCount(obtained));
		Assert.IsTrue(MetaFixedUnlockCatalog.IsActive(MetaFixedUnlockCatalog.RunShapeG4Id, obtained));
		Assert.IsFalse(MetaFixedUnlockCatalog.IsActive("not_a_catalog_id", obtained), "unknown ids never count as active");
	}

	[Test]
	public void Due_FiltersByThresholdAndObtained_InCatalogOrder()
	{
		CollectionAssert.AreEqual(
			new[] { "fixed_g1_directed_packs", "fixed_g2_gold_pack" },
			IdsOf(MetaFixedUnlockCatalog.Due(2, null)), "nothing obtained -> every reached rung");
		Assert.AreEqual(0, MetaFixedUnlockCatalog.Due(0, null).Count, "G0 is below every rung");

		var obtained = new HashSet<string> { "fixed_g1_directed_packs", "fixed_g4_slots" };
		CollectionAssert.AreEqual(
			new[] { "fixed_g2_gold_pack", "fixed_g4_ceilings", "fixed_g4_run_shape" },
			IdsOf(MetaFixedUnlockCatalog.Due(4, obtained)), "obtained ids drop out, order holds");

		var all = new HashSet<string>();
		foreach (var def in MetaFixedUnlockCatalog.All) all.Add(def.Id);
		Assert.AreEqual(0, MetaFixedUnlockCatalog.Due(20, all).Count, "everything obtained -> nothing re-presents");
		Assert.AreEqual(17, MetaFixedUnlockCatalog.Due(21, null).Count, "past the last rung -> the whole catalog");
	}

	[Test]
	public void Due_WithCap_TakesFirstNInCatalogOrder_AndNonPositiveMeansUnlimited()
	{
		CollectionAssert.AreEqual(
			new[] { "fixed_g1_directed_packs", "fixed_g2_gold_pack", "fixed_g4_slots" },
			IdsOf(MetaFixedUnlockCatalog.Due(20, null, 3)));

		var firstBatchObtained = new HashSet<string> { "fixed_g1_directed_packs", "fixed_g2_gold_pack", "fixed_g4_slots" };
		CollectionAssert.AreEqual(
			new[] { "fixed_g4_ceilings", "fixed_g4_run_shape", "fixed_g5_settle_reroll" },
			IdsOf(MetaFixedUnlockCatalog.Due(20, firstBatchObtained, 3)),
			"cap applies after filtering already-obtained ids");

		Assert.AreEqual(17, MetaFixedUnlockCatalog.Due(20, null, 0).Count);
		Assert.AreEqual(17, MetaFixedUnlockCatalog.Due(20, null, -1).Count);
		Assert.AreEqual(1, MetaFixedUnlockCatalog.Due(1, null, 3).Count, "cap never invents below-rung entries");
	}

	[Test]
	public void Resolve_AndIsKnown_RejectUnknowns()
	{
		Assert.NotNull(MetaFixedUnlockCatalog.Resolve("fixed_g1_directed_packs"));
		Assert.IsNull(MetaFixedUnlockCatalog.Resolve("fixed_g30_future"));
		Assert.IsNull(MetaFixedUnlockCatalog.Resolve(null));
		Assert.IsNull(MetaFixedUnlockCatalog.Resolve(""));
		Assert.IsFalse(MetaFixedUnlockCatalog.IsKnown("CARD_STYLE_ID"), "card typeIDs are never catalog keys");
	}

	private static List<string> IdsOf(List<MetaFixedUnlockDef> defs)
	{
		var ids = new List<string>();
		foreach (var def in defs) ids.Add(def.Id);
		return ids;
	}
}
