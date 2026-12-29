using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The slot-growth rule: deck slots and upgrade slots are isomorphic and BOTH read
/// min(base + obtained slot-grant count + per-step growth + meter purchases,
/// base ceiling + obtained ceiling count). Slot grants and ceilings read obtained fixedUnlocks,
/// never ConcludedRuns alone; the live shop reads them on each shop entry. Pure-helper cases,
/// shop-entry flow on the phase-flow rig, the no-phase negative path, and production pins.
/// </summary>
public class SlotGrowthRuleTests : PhaseFlowTestFixture
{
	private static readonly int[] GrantLadder = { 4, 8 };
	private static readonly int[] CeilingLadder = { 4, 6, 10, 20 };
	private string _metaTempDir;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		_metaTempDir = Path.Combine(Path.GetTempPath(), "onedeck_slot_growth_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_metaTempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_metaTempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
	}

	[TearDown]
	public override void TearDown()
	{
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		base.TearDown();
		if (!string.IsNullOrEmpty(_metaTempDir) && Directory.Exists(_metaTempDir)) Directory.Delete(_metaTempDir, true);
	}

	[Test]
	public void MilestoneBonus_CountsReachedThresholds()
	{
		Assert.AreEqual(0, UtilityShopBonus.MilestoneBonus(0, GrantLadder), "G0: nothing reached");
		Assert.AreEqual(0, UtilityShopBonus.MilestoneBonus(3, GrantLadder), "G3: still below the first threshold");
		Assert.AreEqual(1, UtilityShopBonus.MilestoneBonus(4, GrantLadder), "G4: the first threshold is reached");
		Assert.AreEqual(1, UtilityShopBonus.MilestoneBonus(7, GrantLadder), "G7: still only the first");
		Assert.AreEqual(2, UtilityShopBonus.MilestoneBonus(8, GrantLadder), "G8: both thresholds reached");
		Assert.AreEqual(2, UtilityShopBonus.MilestoneBonus(9, GrantLadder), "G9: the ladder saturates");

		Assert.AreEqual(0, UtilityShopBonus.MilestoneBonus(3, CeilingLadder), "G3: no ceiling step");
		Assert.AreEqual(1, UtilityShopBonus.MilestoneBonus(4, CeilingLadder), "G4: first ceiling step");
		Assert.AreEqual(1, UtilityShopBonus.MilestoneBonus(5, CeilingLadder), "G5: still the first step");
		Assert.AreEqual(2, UtilityShopBonus.MilestoneBonus(6, CeilingLadder), "G6: second step");
		Assert.AreEqual(2, UtilityShopBonus.MilestoneBonus(9, CeilingLadder), "G9: still two steps");
		Assert.AreEqual(3, UtilityShopBonus.MilestoneBonus(10, CeilingLadder), "G10: third step");
		Assert.AreEqual(3, UtilityShopBonus.MilestoneBonus(19, CeilingLadder), "G19: still three steps");
		Assert.AreEqual(4, UtilityShopBonus.MilestoneBonus(20, CeilingLadder), "G20: the whole ladder");

		Assert.AreEqual(0, UtilityShopBonus.MilestoneBonus(9, null), "a null ladder grants nothing");
	}

	[Test]
	public void ComputeDeckSize_AddsTheMilestoneGrant_AndStillClamps()
	{
		Assert.AreEqual(6, UtilityShopBonus.ComputeDeckSize(2, 4, 1, 1, 0, 10, 0),
			"base 2 + four sessions of growth, grant 0");
		Assert.AreEqual(10, UtilityShopBonus.ComputeDeckSize(2, 7, 1, 1, 0, 11, 1),
			"G4: the +1 grant lifts the value and the raised ceiling absorbs it");
		Assert.AreEqual(14, UtilityShopBonus.ComputeDeckSize(2, 10, 1, 1, 0, 14, 2),
			"G8+: grant 2 lands exactly on the raised ceiling");
		Assert.AreEqual(12, UtilityShopBonus.ComputeDeckSize(2, 10, 1, 1, 0, 12, 2),
			"the raw 14 still clamps to the lower ceiling");
		Assert.AreEqual(4, UtilityShopBonus.ComputeDeckSize(3, 1, 1, 1, 0, 12),
			"the legacy 6-argument call keeps compiling and behaves unchanged");
	}

	[Test]
	public void ShopEntry_AppliesGrantsAndTieredCeilings()
	{
		string[] grants = { MetaFixedUnlockCatalog.SlotG4Id, MetaFixedUnlockCatalog.SlotG8Id };
		string[] ceilings =
		{
			MetaFixedUnlockCatalog.CeilingG4Id,
			MetaFixedUnlockCatalog.CeilingG6Id,
			MetaFixedUnlockCatalog.CeilingG10Id,
			MetaFixedUnlockCatalog.CeilingG20Id
		};

		// ConcludedRuns stays far above every old milestone: only obtained fixedUnlocks may grant.
		ConcludedRuns.value = 30;
		int[] caseGrants = { 0, 1, 2, 0, 2, 1 };
		int[] caseCeilings = { 0, 0, 0, 4, 2, 1 };
		for (int c = 0; c < caseGrants.Length; c++)
		{
			MetaProgressStore.Current.fixedUnlocks.Clear();
			for (int i = 0; i < caseGrants[c]; i++) MetaProgressStore.Current.fixedUnlocks.Add(grants[i]);
			for (int i = 0; i < caseCeilings[c]; i++) MetaProgressStore.Current.fixedUnlocks.Add(ceilings[i]);

			int grant = caseGrants[c];
			int ceiling = caseCeilings[c];
			SessionNum.value = 0;
			EnterShop0();

			string label = "case (" + grant + "," + ceiling + "): ";
			Assert.AreEqual(grant, Phase.SlotGrantBonus(), label + "SlotGrantBonus");
			Assert.AreEqual(ceiling, Phase.SlotCeilingBonus(), label + "SlotCeilingBonus");
			Assert.AreEqual(DeckSize.valueOg + grant, DeckSize.value, label + "deck slots carry the obtained grant");
			Assert.AreEqual(Shop.upgradeCap.valueOg + grant, Shop.upgradeCap.value, label + "upgrade slots carry the same grant");
			Assert.AreEqual(Shop.maxDeckSize.valueOg + ceiling, Shop.maxDeckSize.value, label + "the live deck ceiling rises with obtained tiles");
			Assert.AreEqual(Shop.maxUpgradeSlots.valueOg + ceiling, Shop.maxUpgradeSlots.value, label + "the live upgrade ceiling rises with obtained tiles");
		}

		// Deck growth stays per-battle and upgrade growth every two sessions: with fixedUnlocks empty
		// (grant 0), everything above the base comes from session-count growth alone even at G3.
		MetaProgressStore.Current.fixedUnlocks.Clear();
		ConcludedRuns.value = 3;
		SessionNum.value = 4;
		EnterShop0();
		Assert.AreEqual(DeckSize.valueOg + 4, DeckSize.value, "no obtained grant tiles; four sessions add +4");
		Assert.AreEqual(Shop.upgradeCap.valueOg + 2, Shop.upgradeCap.value, "upgrade axis grows +1 per two sessions (four sessions add +2)");
	}

	[Test]
	public void FreshSandbox_FirstShop_HasNoInheritedMilestoneGrants()
	{
		ConcludedRuns.value = 8;
		SessionNum.value = 0;

		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, null, null, null, ConcludedRuns));
		try
		{
			Assert.AreEqual(0, ConcludedRuns.value, "Fresh resets G before the first shop grades the run");
			Assert.AreEqual(0, Phase.RunTier());
			Assert.AreEqual(4, Phase.BattlesForRun());
			Assert.AreEqual(0, MetaProgressStore.Current.fixedUnlocks.Count, "Fresh owns no fixed unlocks");
			Assert.AreEqual(0, Phase.SlotGrantBonus());
			Assert.AreEqual(0, Phase.SlotCeilingBonus());

			EnterShop0();

			Assert.AreEqual(DeckSize.valueOg, DeckSize.value,
				"empty fixedUnlocks adds no grant on top of the base deck slots");
			Assert.AreEqual(Shop.upgradeCap.valueOg, Shop.upgradeCap.value,
				"the upgrade cap starts at its base with no inherited grant");
			Assert.AreEqual(Shop.maxDeckSize.valueOg, Shop.maxDeckSize.value,
				"the live deck ceiling ignores G without obtained ceiling tiles");
			Assert.AreEqual(Shop.maxUpgradeSlots.valueOg, Shop.maxUpgradeSlots.value,
				"the live upgrade ceiling ignores G without obtained ceiling tiles");
		}
		finally
		{
			MetaTestSandbox.Restore();
		}

		Assert.AreEqual(8, ConcludedRuns.value, "exiting the sandbox returns the editor's real counter");
	}

	[Test]
	public void SettleVisit_SlotBonusesFollowObtainedTiles_NotConcludedRuns()
	{
		StartingCardManager.Me = null;
		typeof(CombatBudgetGuard)
			.GetProperty("Me", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			?.SetValue(null, null);
		// The outcome branches append to these; the base fixture never pre-creates them
		// (same SetUp duty RunShapeTests / PhaseManagerOutcomeTests carry).
		DeckTester.deckAHPs = new System.Collections.Generic.List<int>();
		DeckTester.deckBHPs = new System.Collections.Generic.List<int>();

		ConcludedRuns.value = 5;
		SessionNum.value = 3;
		ConcludeTheRunWithAWin();
		Assert.IsTrue(Phase.IsRunEnded, "the run ends on its battle count");
		Assert.AreEqual(6, ConcludedRuns.value, "ConcludedRuns has crossed every slot milestone without obtaining a tile");
		Assert.AreEqual(0, Phase.SlotGrantBonus(), "ConcludedRuns >= 4 grants no slot bonus while fixed_g4_slots is unclaimed");
		Assert.AreEqual(0, Phase.SlotCeilingBonus(), "ConcludedRuns >= 4 grants no ceiling bonus while ceiling tiles are unclaimed");

		// Obtaining unrelated tiles during the settle visit still grants no slot bonus.
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.GoldPackId);
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.DirectedPackId);
		Assert.AreEqual(0, Phase.SlotGrantBonus(), "unrelated obtained tiles do not grant slots");

		SessionNum.value = 0;
		EnterShop0();
		Assert.AreEqual(DeckSize.valueOg, DeckSize.value, "settle visit shop entry applies no unclaimed slot grant");
		Assert.AreEqual(Shop.upgradeCap.valueOg, Shop.upgradeCap.value, "upgrade cap likewise stays at base + 0");
		Assert.AreEqual(Shop.maxDeckSize.valueOg, Shop.maxDeckSize.value, "deck ceiling stays at asset base");
		Assert.AreEqual(Shop.maxUpgradeSlots.valueOg, Shop.maxUpgradeSlots.value, "upgrade ceiling stays at asset base");

		Phase.ResetRunForNewRun();
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SlotG4Id);
		Assert.AreEqual(1, Phase.SlotGrantBonus(), "obtaining fixed_g4_slots immediately raises SlotGrantBonus");
		SessionNum.value = 0;
		Shop.RebuildShelfAfterSettle();
		Assert.AreEqual(DeckSize.valueOg + 1, DeckSize.value, "next shop entry applies the obtained slot grant");
		Assert.AreEqual(Shop.upgradeCap.valueOg + 1, Shop.upgradeCap.value, "upgrade cap mirrors the obtained grant");
		Assert.AreEqual(Shop.maxDeckSize.valueOg, Shop.maxDeckSize.value, "ceiling is still base until a ceiling tile is obtained");

		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.CeilingG4Id);
		Assert.AreEqual(1, Phase.SlotCeilingBonus(), "obtaining fixed_g4_ceiling raises SlotCeilingBonus");
		SessionNum.value = 0;
		Shop.RebuildShelfAfterSettle();
		Assert.AreEqual(Shop.maxDeckSize.valueOg + 1, Shop.maxDeckSize.value, "obtained ceiling tile raises live deck ceiling");
		Assert.AreEqual(Shop.maxUpgradeSlots.valueOg + 1, Shop.maxUpgradeSlots.value, "and live upgrade ceiling");
	}

	/// <summary>RunShapeTests' win helper, replicated: owner alive, enemy dead, then the real
	/// PhaseManager.Update resolves the outcome (EditMode does not pump Update).</summary>
	private void ConcludeTheRunWithAWin()
	{
		Phase.combatFinished.value = true;
		PhaseRef.currentGamePhase = EnumStorage.GamePhase.Combat;
		OwnerStatus.hp = 5;
		EnemyStatus.hp = 0;
		typeof(PhaseManager)
			.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(Phase, null);
	}

	[Test]
	public void ShopEntry_WithoutAPhaseManager_KeepsTheLegacyFormula()
	{
		Shop.phaseManager = null;
		ConcludedRuns.value = 4;
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SlotG4Id);
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.CeilingG4Id);
		SessionNum.value = 2;
		EnterShop0();

		Assert.AreEqual(DeckSize.valueOg + 2, DeckSize.value, "legacy formula: base + per-session growth, no grant");
		Assert.AreEqual(Shop.upgradeCap.valueOg + 1, Shop.upgradeCap.value, "legacy formula on the upgrade axis: two sessions add +1");
		Assert.AreEqual(Shop.maxDeckSize.valueOg, Shop.maxDeckSize.value, "the deck ceiling is never written");
		Assert.AreEqual(Shop.maxUpgradeSlots.valueOg, Shop.maxUpgradeSlots.value, "the upgrade ceiling is never written");
	}

	[Test]
	public void ProductionAssets_CarryTheRuledBases()
	{
		Assert.AreEqual(2, LoadOg("Assets/SORefs/ShopRefs/DeckSize/PlayerDeckSizeRef.asset"),
			"PlayerDeckSizeRef: granted slots start at 2");
		Assert.AreEqual(1, LoadOg("Assets/SORefs/ShopRefs/UpgradeSize/PlayerUpgradeCapRef.asset"),
			"PlayerUpgradeCapRef: granted upgrade slots start at 1");
		Assert.AreEqual(10, LoadOg("Assets/SORefs/ShopRefs/DeckSize/MaxDeckSizeRef.asset"),
			"MaxDeckSizeRef: the ceiling base is 10");
		Assert.AreEqual(6, LoadOg("Assets/SORefs/ShopRefs/UpgradeSize/MaxUpgradeSlotsRef.asset"),
			"MaxUpgradeSlotsRef: the ceiling base is 6");
	}

	/// <summary>The granted base and the starter deck move together: a default deck larger than a
	/// fresh account's slots would open the first shop over capacity (nothing to buy, counter over
	/// its max). Pins the pair, so one half never lands without the other.</summary>
	[Test]
	public void Production_DefaultDeckFitsTheSlotsAFreshAccountIsGranted()
	{
		DeckSO defaultDeck = AssetDatabase.LoadAssetAtPath<DeckSO>("Assets/SORefs/PlayerRefs/PlayerDefaultDeckRef.asset");
		Assert.IsNotNull(defaultDeck, "the production default deck asset must load");
		Assert.IsNotNull(defaultDeck.deck, "the production default deck must carry a card list");
		Assert.AreEqual(1, defaultDeck.deck.Count,
			"PlayerDefaultDeckRef holds one template card; StarterDeckFiller expands it to the slot limit");

		int granted = LoadOg("Assets/SORefs/ShopRefs/DeckSize/PlayerDeckSizeRef.asset");
		Assert.LessOrEqual(defaultDeck.deck.Count, granted,
			"PlayerDefaultDeckRef holds more cards than a fresh account is granted");
	}

	/// <summary>The Upgrades panel must be able to draw every slot the ceiling ladder can grant:
	/// frames are min(upgradeCap, utilityPanelMaxSlots), so a lower cap hides granted slots behind
	/// the N/M counter. Both the code default and GameScene's own serialized value are pinned.</summary>
	[Test]
	public void UpgradePanel_CanDrawEverySlotTheCeilingAllows()
	{
		int highestCeiling = LoadOg("Assets/SORefs/ShopRefs/UpgradeSize/MaxUpgradeSlotsRef.asset")
			+ UtilityShopBonus.MilestoneBonus(int.MaxValue, CeilingLadder);

		ShopUXManager previous = ShopUXManager.Instance;
		try
		{
			ShopUXManager fresh = CreateGameObject("FreshShopUxPanelCapacity").AddComponent<ShopUXManager>();
			Assert.GreaterOrEqual(fresh.utilityPanelMaxSlots, highestCeiling,
				"the code default of utilityPanelMaxSlots must cover the highest ceiling");
		}
		finally
		{
			ShopUXManager.Instance = previous;
		}

		string uxBlock = ReadGameSceneComponentBlock("Assets/Scripts/UXPrototype/ShopUXManager.cs");
		Match sceneCap = Regex.Match(uxBlock, @"^  utilityPanelMaxSlots: (\d+)\r?$", RegexOptions.Multiline);
		Assert.IsTrue(sceneCap.Success, "GameScene's ShopUXManager must serialize utilityPanelMaxSlots");
		Assert.GreaterOrEqual(int.Parse(sceneCap.Groups[1].Value), highestCeiling,
			"GameScene's utilityPanelMaxSlots must cover the highest ceiling");
	}

	private static int LoadOg(string assetPath)
	{
		IntSO asset = AssetDatabase.LoadAssetAtPath<IntSO>(assetPath);
		Assert.IsNotNull(asset, assetPath + " must load as an IntSO");
		return asset.valueOg;
	}

	[Test]
	public void Scene_KeepsPerBattleGrowth_AndTheGrantThresholds()
	{
		string shopBlock = ReadGameSceneComponentBlock("Assets/Scripts/Managers/ShopManager.cs");
		Assert.IsTrue(Regex.IsMatch(shopBlock, @"^  deckSizeGrowthPerStep: 1\r?$", RegexOptions.Multiline),
			"the scene keeps deckSizeGrowthPerStep 1");
		Assert.IsTrue(Regex.IsMatch(shopBlock, @"^  sessionsPerDeckSizeStep: 1\r?$", RegexOptions.Multiline),
			"the scene keeps sessionsPerDeckSizeStep 1");
		Assert.IsTrue(Regex.IsMatch(shopBlock, @"^  upgradeCapGrowthPerStep: 1\r?$", RegexOptions.Multiline),
			"the scene keeps upgradeCapGrowthPerStep 1");
		Assert.IsTrue(Regex.IsMatch(shopBlock, @"^  sessionsPerUpgradeCapStep: 2\r?$", RegexOptions.Multiline),
			"the scene keeps sessionsPerUpgradeCapStep 2");

		string phaseBlock = ReadGameSceneComponentBlock("Assets/Scripts/Managers/PhaseManager.cs");
		Assert.IsTrue(Regex.IsMatch(phaseBlock, @"^  runTierStartGames: 0400000008000000\r?$", RegexOptions.Multiline),
			"the scene keeps the run-shape grant ladder {4, 8}");

		// The scene carries the ladder explicitly once any save ran after the field landed (Unity
		// writes the initializer value as little-endian hex, 8 digits per int), or not at all;
		// either way it must read {4, 6, 10, 20}.
		Match sceneLadder = Regex.Match(phaseBlock, @"^  slotCeilingGames: ([0-9a-f]*)\r?$", RegexOptions.Multiline);
		if (sceneLadder.Success && sceneLadder.Groups[1].Value.Length > 0)
		{
			string hex = sceneLadder.Groups[1].Value;
			var decoded = new System.Collections.Generic.List<int>();
			for (int i = 0; i + 8 <= hex.Length; i += 8)
			{
				int value = 0;
				for (int byteIndex = 3; byteIndex >= 0; byteIndex--)
				{
					value = (value << 8) | int.Parse(hex.Substring(i + byteIndex * 2, 2), System.Globalization.NumberStyles.HexNumber);
				}
				decoded.Add(value);
			}
			CollectionAssert.AreEqual(new[] { 4, 6, 10, 20 }, decoded, "GameScene's slotCeilingGames must stay the ruled ceiling ladder");
		}

		// A freshly added component takes the field initializer.
		PhaseManager fresh = CreateGameObject("FreshPhaseManagerSlotCeilings").AddComponent<PhaseManager>();
		CollectionAssert.AreEqual(new[] { 4, 6, 10, 20 }, fresh.slotCeilingGames,
			"a fresh PhaseManager defaults slotCeilingGames to {4, 6, 10, 20}");
	}

	private static string ReadGameSceneComponentBlock(string scriptPath)
	{
		const string scenePath = "Assets/Scenes/GameScene.unity";
		string guid = AssetDatabase.AssetPathToGUID(scriptPath);
		Assert.IsNotEmpty(guid, "missing imported GUID for " + scriptPath);
		string scene = File.ReadAllText(scenePath);
		string marker = "m_Script: {fileID: 11500000, guid: " + guid + ",";
		int scriptIndex = scene.IndexOf(marker, System.StringComparison.Ordinal);
		Assert.GreaterOrEqual(scriptIndex, 0,
			"GameScene has no component for " + scriptPath + " (guid " + guid + ")");
		int blockStart = scene.LastIndexOf("--- !u!", scriptIndex, System.StringComparison.Ordinal);
		int blockEnd = scene.IndexOf("\n--- !u!", scriptIndex, System.StringComparison.Ordinal);
		if (blockEnd < 0) blockEnd = scene.Length;
		return scene.Substring(blockStart, blockEnd - blockStart);
	}
}
