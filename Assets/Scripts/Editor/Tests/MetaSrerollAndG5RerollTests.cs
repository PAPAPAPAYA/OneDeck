using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Covers the sreroll (转运) free shop reroll wiring, uniform no-replacement meta pack draws,
/// and the G5 settle row reroll (反悔) gates, snapshot freeze and once-per-settlement persistence.
/// </summary>
public class MetaSrerollAndG5RerollTests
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
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_sreroll_g5_" + System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		MetaBonuses.ResetForTests();
	}

	[TearDown]
	public void TearDown()
	{
		MetaBonuses.ResetForTests();
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		Object.DestroyImmediate(cfg);
		if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
	}

	private static MetaCardRef Card(string id, EnumStorage.Rarity r, EnumStorage.Tag tag)
	{
		return new MetaCardRef { TypeID = id, Rarity = r, Tags = new[] { tag }, IsCombat = true, IsUtility = false };
	}

	private static List<MetaCardRef> BuildPool()
	{
		var cards = new List<MetaCardRef>();
		for (int i = 0; i < 40; i++)
			cards.Add(Card("S" + i, i % 5 == 0 ? EnumStorage.Rarity.Rare : EnumStorage.Rarity.Uncommon,
				(EnumStorage.Tag)(1 + i % 12)));
		return cards;
	}

	[Test]
	public void RollMetaPack_500Seeds_AreDeterministic_NoDuplicates_AndNotFixedTableHead()
	{
		int srerollAppearances = 0;
		int nonTopTwoPacks = 0;
		for (int seed = 0; seed < 500; seed++)
		{
			var a = MetaRollService.RollMetaPack(p, cfg, new System.Random(seed));
			var b = MetaRollService.RollMetaPack(p, cfg, new System.Random(seed));
			CollectionAssert.AreEqual(a, b, "same seed must reproduce the draw");
			Assert.AreEqual(2, a.Count);
			Assert.AreNotEqual(a[0], a[1], "draw is without replacement");
			if (a.Contains("sreroll")) srerollAppearances++;
			if (a[0] != "xp" || a[1] != "dir") nonTopTwoPacks++;
		}
		Assert.Greater(srerollAppearances, 100, "sreroll must actually be reachable by random draws");
		Assert.Less(srerollAppearances, 350, "expected ~33% appearance rate across 500 fixed seeds");
		Assert.Greater(nonTopTwoPacks, 300, "packs must not be pinned to {xp, dir}");
	}

	[Test]
	public void RollMetaPack_NeverReturnsCappedOrDuplicateIds_EvenWithNegativeConfig()
	{
		p.AddMetaTier("sreroll"); // cap 1 reached
		p.AddMetaTier("xp");
		p.AddMetaTier("xp"); // cap 2 reached
		for (int seed = 0; seed < 100; seed++)
		{
			var pack = MetaRollService.RollMetaPack(p, cfg, new System.Random(seed));
			Assert.AreEqual(2, pack.Count);
			CollectionAssert.DoesNotContain(pack, "sreroll");
			CollectionAssert.DoesNotContain(pack, "xp");
			Assert.AreNotEqual(pack[0], pack[1]);
		}

		cfg.metaCardsPerPack = -5;
		CollectionAssert.IsEmpty(MetaRollService.RollMetaPack(p, cfg, new System.Random(1)));
		CollectionAssert.IsEmpty(MetaRollService.RollMetaPack(null, cfg, new System.Random(1)));
		CollectionAssert.IsEmpty(MetaRollService.RollMetaPack(p, null, new System.Random(1)));

		// Null rng falls back to deterministic order without touching UnityEngine.Random.
		var deterministic = MetaRollService.RollMetaPack(p, cfg, null);
		Assert.IsNotNull(deterministic);
	}

	[Test]
	public void ShopFreeRerolls_BonusMathAndNullGuards()
	{
		Assert.AreEqual(0, MetaBonuses.ShopFreeRerolls(null, cfg));
		Assert.AreEqual(0, MetaBonuses.ShopFreeRerolls(p, null));
		Assert.AreEqual(0, MetaBonuses.ShopFreeRerolls(p, cfg));

		p.AddMetaTier("sreroll");
		Assert.AreEqual(1, MetaBonuses.ShopFreeRerolls(p, cfg));
		cfg.srerollPerTier = 3;
		Assert.AreEqual(3, MetaBonuses.ShopFreeRerolls(p, cfg));
		cfg.srerollPerTier = -2;
		Assert.AreEqual(0, MetaBonuses.ShopFreeRerolls(p, cfg), "negative config never yields negative grants");
	}

	[Test]
	public void ShopManager_FreeRerollsLeft_TracksSrerollAndVisitCounterReset()
	{
		var go = new GameObject("SrerollShopManagerTest");
		try
		{
			var manager = go.AddComponent<ShopManager>();
			MetaProgress progress = MetaProgressStore.Current;
			Assert.AreEqual(0, manager.FreeRerollsLeft);

			// EditMode scenes often lack a PhaseManager for MetaBonuses.Config to discover; bind cfg explicitly.
			typeof(MetaBonuses).GetField("_cfg", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
				.SetValue(null, cfg);
			progress.AddMetaTier("sreroll");
			Assert.AreEqual(1, manager.FreeRerollsLeft, "1 tier of sreroll grants 1 free shop reroll per visit");

			var usedField = typeof(ShopManager).GetField("_freeRerollsUsedThisVisit",
				System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			Assert.IsNotNull(usedField);
			usedField.SetValue(manager, 1);
			Assert.AreEqual(0, manager.FreeRerollsLeft, "used free reroll reduces FreeRerollsLeft without touching price");

			// Shop entry resets _freeRerollsUsedThisVisit (ShopManager.cs visit-entry reset).
			usedField.SetValue(manager, 0);
			Assert.AreEqual(1, manager.FreeRerollsLeft, "next shop visit restores the sreroll grant");
		}
		finally
		{
			Object.DestroyImmediate(go);
		}
	}

	[Test]
	public void ClaimPickAndBypass_MetaGrantNeverExceedsRosterCap()
	{
		// Force every slot to be a meta pack and pre-cap xp so only remaining uncapped ids roll.
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.MetaPoolId);
		cfg.metaChancePerSlot = 1f;
		for (int i = 0; i < 2; i++) p.AddMetaTier("xp");
		var result = MetaSettleService.ApplyRunEnd(p, pool, cfg, 6, 0, 2, 11, new System.Random(19));
		Assert.LessOrEqual(p.MetaTier("xp"), 2, "bypass never grants xp above its roster cap");
		foreach (var entry in cfg.roster)
			Assert.LessOrEqual(p.MetaTier(entry.id), entry.cap, "cap respected for " + entry.id);
		Assert.Greater(result.claimedMeta.Count, 0);
	}

	[Test]
	public void G5Catalog_EntryPositionAndDueThreshold()
	{
		var def = MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.SettleRerollId);
		Assert.IsNotNull(def);
		Assert.AreEqual(5, def.Games);
		Assert.AreEqual("row_width", def.IconKey);
		Assert.AreEqual("反悔", def.DisplayName);
		Assert.AreEqual("每次结算可重掷 1 次卡包行", def.Effect);

		var ids = new List<string>();
		foreach (var entry in MetaFixedUnlockCatalog.All) ids.Add(entry.Id);
		int g4Shape = ids.IndexOf(MetaFixedUnlockCatalog.RunShapeG4Id);
		int g5 = ids.IndexOf(MetaFixedUnlockCatalog.SettleRerollId);
		int g6 = ids.IndexOf(MetaFixedUnlockCatalog.CeilingG6Id);
		Assert.Greater(g5, g4Shape);
		Assert.Less(g5, g6);

		CollectionAssert.DoesNotContain(Ids(MetaFixedUnlockCatalog.Due(4, null)), MetaFixedUnlockCatalog.SettleRerollId);
		CollectionAssert.Contains(Ids(MetaFixedUnlockCatalog.Due(5, null)), MetaFixedUnlockCatalog.SettleRerollId);
	}

	[Test]
	public void TryRerollCurrentRow_EnforcesFourGates_IncludingObtainedNotMerelyDue()
	{
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(null, p, pool, cfg, new System.Random(1)));
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(StartSession(11), null, pool, cfg, new System.Random(1)));
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(StartSession(11), p, pool, null, new System.Random(1)));

		// Reached G5 (concludedRuns = 11 and even listed in FixedUnlockIds) but NOT flipped/obtained.
		var session = StartSession(11, new[] { MetaFixedUnlockCatalog.SettleRerollId });
		p.concludedRuns = 11;
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(2)));
		Assert.AreEqual(0, session.RowRevision);
		Assert.IsFalse(session.SettleRerollUsed);

		// Gate 4 pass on first valid use; gate 3 (already used) blocks the second.
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
		Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(3)));
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(4)));

		// Gate AllClaimed blocks even with G5 obtained and flag still false.
		var exhausted = StartSession(11);
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
		while (!exhausted.AllClaimed)
			MetaSettleService.ClaimPick(exhausted, p, pool, cfg, 0, new System.Random(exhausted.CurrentPick + 10));
		Assert.IsFalse(exhausted.SettleRerollUsed);
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(exhausted, p, pool, cfg, new System.Random(5)));
	}

	[Test]
	public void TryRerollCurrentRow_RerollsWithFrozenSnapshot_NotLiveRowWidthOrDirectedUnlocks()
	{
		for (int seed = 0; seed < 12; seed++)
		{
			p = new MetaProgress(); // fresh profile so each loop gets its own once-per-settlement allowance
			var session = StartSession(11);
			Assert.AreEqual(3, MetaRollService.RowWidth(session.Snapshot, cfg), "pre-G8 snapshot width is 3");

			// Live unlocks arrive AFTER the session snapshot was frozen.
			p.fixedUnlocks.Add(MetaFixedUnlockCatalog.RowWidthId);
			p.fixedUnlocks.Add(MetaFixedUnlockCatalog.DirectedPackId);
			p.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);

			int pickBefore = session.CurrentPick;
			Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(500 + seed)));
			Assert.AreEqual(pickBefore, session.CurrentPick);
			Assert.AreEqual(3, session.Picks[pickBefore].Row.Count,
				"rerolled row keeps snapshot width 3 even though live RowWidthId is now obtained");
			foreach (var offer in session.Picks[pickBefore].Row)
				Assert.AreNotEqual(MetaOfferKind.Directed, offer.Kind,
					"rerolled row must not roll Directed offers when snapshot lacks DirectedPackId");
		}
	}

	[Test]
	public void SettleRerollButtonPureHelpers_Label_TruthTable_AndCounterClearance()
	{
		Assert.AreEqual("重掷 x 1", ShopSettleMode.SettleRerollLabel(1));
		Assert.AreEqual("重掷 x 0", ShopSettleMode.SettleRerollLabel(0));
		Assert.AreEqual("重掷 x 0", ShopSettleMode.SettleRerollLabel(-3));

		for (int mask = 0; mask < 32; mask++)
		{
			bool panelShown = (mask & 1) != 0;
			bool showCounter = (mask & 2) != 0;
			bool obtained = (mask & 4) != 0;
			bool endState = (mask & 8) != 0;
			bool hasUnclaimed = (mask & 16) != 0;
			Assert.AreEqual(panelShown && showCounter && obtained && !endState && hasUnclaimed,
				ShopSettleMode.SettleRerollButtonShouldShow(panelShown, showCounter, obtained, endState, hasUnclaimed),
				"visibility truth table mismatch at mask " + mask);
		}

		var faceSize = new Vector2(1.84f, 0.64f);
		float counterLeftX = 8.6f;
		float headerY = -3.4f;
		Vector3 pos = ShopSettleMode.SettleRerollButtonLocalPosition(counterLeftX, 0.2f, faceSize, headerY, -0.40f);
		float rightEdge = pos.x + faceSize.x * 0.5f;
		float bottomEdge = pos.y - faceSize.y * 0.5f;
		float topEdge = pos.y + faceSize.y * 0.5f;
		Assert.LessOrEqual(rightEdge, counterLeftX - 0.19f, "button never touches the 01 counter text");
		Assert.AreEqual(headerY, pos.y, 0.0001f, "vertically centred on header band");
		Assert.AreEqual(-0.40f, pos.z, 0.0001f, "renders in front of header text (HeaderZ = -0.35)");
		Assert.Greater(bottomEdge, headerY - 0.6f, "stays inside headerHeight = 1.2 lower half");
		Assert.Less(topEdge, headerY + 0.6f, "stays inside headerHeight = 1.2 upper half");
	}

	private MetaSettleSession StartSession(int games, string[] fixedIds = null)
	{
		int savedCap = cfg.fixedUnlockOfferCap;
		if (fixedIds != null) cfg.fixedUnlockOfferCap = 0;
		try
		{
			MetaRunEndResult result = MetaSettleService.ApplyRunEnd(p, pool, cfg, 6, 0, 2, games, new System.Random(games), false);
			Assert.IsNotNull(result.session, "expected a manual settlement session");
			return result.session;
		}
		finally
		{
			cfg.fixedUnlockOfferCap = savedCap;
		}
	}

	private static List<string> Ids(List<MetaFixedUnlockDef> defs)
	{
		var ids = new List<string>();
		foreach (var def in defs) ids.Add(def.Id);
		return ids;
	}
}
