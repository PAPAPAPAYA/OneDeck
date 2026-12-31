using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using OneDeckPlayTools;
using UnityEngine;

/// <summary>
/// EditMode coverage for the Playground adaptation of Plan A sreroll (转运) and G5 反悔
/// (fixed_g5_settle_reroll): preset registry append-only invariants, pure preset helper logic,
/// the sandbox restore ordering that protects the real save, snapshot spacing math, and the pure
/// predicates the Play probes share. Play behavior itself stays in OuterLoopSrerollProbe.
/// </summary>
public class OuterLoopSrerollPlaygroundTests
{
	private MetaConfigSO _cfg;
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		_cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_playground_sreroll_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
	}

	[TearDown]
	public void TearDown()
	{
		if (_cfg != null) UnityEngine.Object.DestroyImmediate(_cfg);
		if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
	}

	// ------------------------------------------------------------------ registry

	[Test]
	public void PresetEnum_AppendsSrerollAndSelfPickAfterG21_FirstThirteenUnchanged()
	{
		Assert.AreEqual(0, (int)OuterLoopPreset.G1_ThreePicks);
		Assert.AreEqual(1, (int)OuterLoopPreset.G1_LastPick);
		Assert.AreEqual(2, (int)OuterLoopPreset.G1_ZeroPacks);
		Assert.AreEqual(3, (int)OuterLoopPreset.G4_Exit);
		Assert.AreEqual(4, (int)OuterLoopPreset.G8_WideRow);
		Assert.AreEqual(5, (int)OuterLoopPreset.G10_FixedXp5);
		Assert.AreEqual(6, (int)OuterLoopPreset.Graduated_WithPicks);
		Assert.AreEqual(7, (int)OuterLoopPreset.G21_MaxSlots);
		Assert.AreEqual(8, (int)OuterLoopPreset.G5_SettleRerollUnlock);
		Assert.AreEqual(9, (int)OuterLoopPreset.G5_SettleRerollReady);
		Assert.AreEqual(10, (int)OuterLoopPreset.G5_SettleRerollLockedG4);
		Assert.AreEqual(11, (int)OuterLoopPreset.G11_SrerollUpgradePack);
		Assert.AreEqual(12, (int)OuterLoopPreset.G11_SrerollCapped);
		Assert.AreEqual(13, (int)OuterLoopPreset.SelfPickG5_PendingU);
		Assert.AreEqual(14, (int)OuterLoopPreset.SelfPickG7_BothPending);
		Assert.AreEqual(15, (int)OuterLoopPreset.SelfPickG7_UpgradeOnlyPending);
		Assert.AreEqual(16, (int)OuterLoopPreset.SelfPickG9_UR_SparseOwned);
		Assert.AreEqual(17, (int)OuterLoopPreset.SelfPickGiftG5_Due);
		Assert.AreEqual(18, (int)OuterLoopPreset.SelfPickGiftG7_Due);
		Assert.AreEqual(19, (int)OuterLoopPreset.SelfPickGiftG9_NoGift);
		Assert.AreEqual(20, Enum.GetValues(typeof(OuterLoopPreset)).Length);
	}

	[Test]
	public void Presets_ListCoversAllTwenty_InfoResolvesEveryPreset()
	{
		OuterLoopPresetInfo[] presets = OuterLoopPlayFixtures.Presets;
		Assert.AreEqual(20, presets.Length);
		Assert.AreEqual(20, Enum.GetValues(typeof(OuterLoopPreset)).Length);
		var names = new HashSet<string>();
		foreach (OuterLoopPreset preset in Enum.GetValues(typeof(OuterLoopPreset)))
		{
			OuterLoopPresetInfo info = OuterLoopPlayFixtures.Info(preset);
			Assert.IsNotNull(info, "Info missing for " + preset);
			Assert.AreEqual(preset, info.preset);
			Assert.IsFalse(string.IsNullOrEmpty(info.name));
			Assert.IsTrue(names.Add(info.name), "duplicate name " + info.name);
			bool inList = false;
			foreach (OuterLoopPresetInfo listed in presets) inList |= listed.preset == preset;
			Assert.IsTrue(inList, preset + " missing from Presets list");
		}
	}

	[Test]
	public void NewPresets_CarryExpectedSeedMetadata()
	{
		AssertPreset(OuterLoopPreset.G5_SettleRerollUnlock, 5, 3);
		AssertPreset(OuterLoopPreset.G5_SettleRerollReady, 5, 3);
		AssertPreset(OuterLoopPreset.G5_SettleRerollLockedG4, 4, 3);
		AssertPreset(OuterLoopPreset.G11_SrerollUpgradePack, 11, 2);
		AssertPreset(OuterLoopPreset.G11_SrerollCapped, 11, 2);
	}

	private static void AssertPreset(OuterLoopPreset preset, int games, int granted)
	{
		OuterLoopPresetInfo info = OuterLoopPlayFixtures.Info(preset);
		Assert.AreEqual(games, info.games, preset + " games");
		Assert.AreEqual(granted, info.granted, preset + " granted");
		Assert.AreEqual(0, info.purchases, preset + " purchases");
		Assert.IsFalse(info.allOwned, preset + " allOwned");
		Assert.IsFalse(info.searchLongLabel, preset + " searchLongLabel");
	}

	// ------------------------------------------------------------------ preset helper logic

	[Test]
	public void PreobtainThroughGame_OnlyUnlockPresetStopsAtFour()
	{
		Assert.AreEqual(4, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.G5_SettleRerollUnlock, 5));
		Assert.AreEqual(5, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.G5_SettleRerollReady, 5));
		Assert.AreEqual(4, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.G5_SettleRerollLockedG4, 4));
		Assert.AreEqual(11, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.G11_SrerollUpgradePack, 11));
		Assert.AreEqual(11, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.G11_SrerollCapped, 11));
		Assert.AreEqual(1, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.G1_ThreePicks, 1));
		Assert.AreEqual(8, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.G8_WideRow, 8));
	}

	[Test]
	public void G5Rung_IsDueAtFiveOnly_NotObtainedOrDueAtFour()
	{
		string id = MetaFixedUnlockCatalog.SettleRerollId;
		var obtained4 = new List<string>();
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(4, new List<string>())) obtained4.Add(def.Id);
		Assert.IsFalse(obtained4.Contains(id));
		Assert.IsFalse(MetaFixedUnlockCatalog.IsActive(id, obtained4));
		Assert.IsFalse(ContainsId(MetaFixedUnlockCatalog.Due(4, obtained4), id));

		bool dueAtFive = false;
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(5, obtained4))
			if (def.Id == id) dueAtFive = true;
		Assert.IsTrue(dueAtFive, "G5 must be due when games=5 and G1..G4 are obtained");

		// G5_SettleRerollReady / G11 presets pre-obtain Through games, so G5 is an active unlock.
		var obtained5 = new List<string>(obtained4) { id };
		Assert.IsTrue(MetaFixedUnlockCatalog.IsActive(id, obtained5));
		Assert.IsFalse(ContainsId(MetaFixedUnlockCatalog.Due(5, obtained5), id));
	}

	private static bool ContainsId(List<MetaFixedUnlockDef> defs, string id)
	{
		for (int i = 0; i < defs.Count; i++) if (defs[i].Id == id) return true;
		return false;
	}

	[Test]
	public void ApplyPresetProgress_CappedPresetStartsAtRosterCap_UpgradePackStartsAtZero()
	{
		var capped = new MetaProgress();
		int cap = _cfg.RosterCap("sreroll");
		Assert.Greater(cap, 0, "default roster must declare sreroll");
		OuterLoopPlayFixtures.ApplyPresetProgress(OuterLoopPreset.G11_SrerollCapped, capped, _cfg);
		Assert.AreEqual(cap, capped.MetaTier("sreroll"));

		var upgrade = new MetaProgress();
		OuterLoopPlayFixtures.ApplyPresetProgress(OuterLoopPreset.G11_SrerollUpgradePack, upgrade, _cfg);
		Assert.AreEqual(0, upgrade.MetaTier("sreroll"));

		var unlock = new MetaProgress();
		OuterLoopPlayFixtures.ApplyPresetProgress(OuterLoopPreset.G5_SettleRerollUnlock, unlock, _cfg);
		Assert.AreEqual(0, unlock.MetaTier("sreroll"), "unlock preset starts with sreroll ungranted");
		Assert.AreEqual(0, unlock.MetaTier("xp"), "ApplyPresetProgress itself only touches the capped preset");
	}

	[Test]
	public void UncappedNonSrerollIds_SkipsCappedAndSreroll_PreservesRosterOrder()
	{
		var progress = new MetaProgress();
		int xpCap = _cfg.RosterCap("xp");
		progress.metaTiers["xp"] = xpCap;
		List<string> ids = OuterLoopPlayFixtures.UncappedNonSrerollIds(progress, _cfg, 2);
		Assert.AreEqual(2, ids.Count);
		Assert.AreNotEqual("sreroll", ids[0]);
		Assert.AreNotEqual("sreroll", ids[1]);
		Assert.AreNotEqual("xp", ids[0], "capped xp must be skipped");
		Assert.AreNotEqual(ids[0], ids[1], "ids must be distinct");

		// Walk the roster: returned ids are the first two entries that are neither sreroll nor at cap.
		var expected = new List<string>();
		foreach (MetaRosterEntry entry in _cfg.roster)
		{
			if (entry.id == "sreroll") continue;
			if (progress.MetaTier(entry.id) >= entry.cap) continue;
			expected.Add(entry.id);
			if (expected.Count == 2) break;
		}
		CollectionAssert.AreEqual(expected, ids);

		progress.metaTiers["sreroll"] = _cfg.RosterCap("sreroll");
		List<string> again = OuterLoopPlayFixtures.UncappedNonSrerollIds(progress, _cfg, 2);
		CollectionAssert.AreEqual(expected, again);
	}

	// ------------------------------------------------------------------ sandbox restore ordering

	[Test]
	public void RestoreMetaProgressStoreAfterSandbox_ReloadsRealSaveAndDropsSandboxState()
	{
		string originalOverride = MetaProgressStore.OverrideFilePathForTests;
		string realPath = Path.Combine(_tempDir, "real_meta_progress.json");
		string sandboxPath = Path.Combine(_tempDir, "sandbox_meta_progress.json");
		const string realJson = "{\"schema\":1,\"careerXp\":12.5,\"picksGranted\":3,\"concludedRuns\":2,"
			+ "\"owned\":[\"card_real\"],\"metaKeys\":[\"sreroll\"],\"metaTiers\":[1],"
			+ "\"fixedUnlocks\":[\"fixed_g5_settle_reroll\"]}";
		File.WriteAllText(realPath, realJson);
		try
		{
			// Mirror the production order: the real save is loaded, then the sandbox switches every
			// touched path to the temp folder and seeds fake progress + a pending session there.
			MetaProgressStore.OverrideFilePathForTests = realPath;
			Assert.IsTrue(MetaProgressStore.Current.owned.Contains("card_real"));
			MetaProgressStore.OverrideFilePathForTests = sandboxPath;
			MetaProgress fake = MetaProgressStore.Current;
			fake.owned.Add("sandbox_card");
			fake.fixedUnlocks.Add("fixed_g5_settle_reroll");
			fake.AddMetaTier("sreroll");
			fake.AddMetaTier("sreroll");
			MetaProgressStore.PendingSettlement = new MetaSettleSession();
			Assert.IsTrue(File.Exists(sandboxPath), "sandbox save must land on the sandbox path");
			Assert.AreEqual(realJson, File.ReadAllText(realPath), "sandbox save must not touch the real file");

			OuterLoopPlayFixtures.RestoreMetaProgressStoreAfterSandbox(realPath);

			Assert.AreEqual(realPath, MetaProgressStore.OverrideFilePathForTests);
			MetaProgress restored = MetaProgressStore.Current;
			Assert.IsTrue(restored.owned.Contains("card_real"));
			Assert.IsFalse(restored.owned.Contains("sandbox_card"), "sandbox progress leaked into memory");
			Assert.IsTrue(restored.fixedUnlocks.Contains("fixed_g5_settle_reroll"));
			Assert.AreEqual(1, restored.MetaTier("sreroll"), "restored tiers come from the real save");
			Assert.AreEqual(12.5f, restored.careerXp);
			Assert.AreEqual(3, restored.picksGranted);
			Assert.AreEqual(2, restored.concludedRuns);
			Assert.IsNull(MetaProgressStore.PendingSettlement, "sandbox pending session leaked into memory");
			Assert.AreEqual(realJson, File.ReadAllText(realPath), "restore must never write the real file");
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = originalOverride;
			if (originalOverride != null) MetaProgressStore.Load();
		}
	}

	// ------------------------------------------------------------------ snapshot spacing math

	[Test]
	public void SettleRerollRightToCounterLeft_PositiveWhenClear_NegativeWhenOverlapping()
	{
		// Button face occupies [-0.5, +0.5] around x=0; counter sits at x=2.0 with width 1 -> left edge 1.0.
		float clear = OuterLoopUiSnapshotReader.SettleRerollRightToCounterLeft(
			new Vector3(0f, 0f, 0f), new Vector2(1f, 0.5f), new Vector3(2f, 0f, 0f), 1f);
		Assert.AreEqual(0.5f, clear, 1e-4f);
		// Counter left edge at 0.2 overlaps the button's right edge at 0.5.
		float overlap = OuterLoopUiSnapshotReader.SettleRerollRightToCounterLeft(
			new Vector3(0f, 0f, 0f), new Vector2(1f, 0.5f), new Vector3(1.2f, 0f, 0f), 1f);
		Assert.Less(overlap, -0.01f);
		// A non-positive rendered width is clamped to 0.5 so absurd inputs cannot claim giant gaps.
		float clamped = OuterLoopUiSnapshotReader.SettleRerollRightToCounterLeft(
			new Vector3(1f, 0f, 0f), new Vector2(1f, 0.5f), new Vector3(0f, 0f, 0f), 0f);
		Assert.AreEqual(-2f, clamped, 1e-4f);
	}

	// ------------------------------------------------------------------ probe pure predicates

	[Test]
	public void RerollPreservedPickAndAdvancedRevision_TrueOnlyWhenRevisionMovesAndPickStays()
	{
		Assert.IsTrue(OuterLoopSrerollProbe.RerollPreservedPickAndAdvancedRevision(0, 0, 3, 3, 0, 1, "base", "base-r1"));
		Assert.IsFalse(OuterLoopSrerollProbe.RerollPreservedPickAndAdvancedRevision(0, 1, 3, 3, 0, 1, "base", "base-r1"), "pick advanced");
		Assert.IsFalse(OuterLoopSrerollProbe.RerollPreservedPickAndAdvancedRevision(0, 0, 3, 2, 0, 1, "base", "base-r1"), "granted changed");
		Assert.IsFalse(OuterLoopSrerollProbe.RerollPreservedPickAndAdvancedRevision(0, 0, 3, 3, 0, 2, "base", "base-r2"), "revision jumped by 2");
		Assert.IsFalse(OuterLoopSrerollProbe.RerollPreservedPickAndAdvancedRevision(0, 0, 3, 3, 0, 0, "base", "base"), "revision didn't move");
		Assert.IsFalse(OuterLoopSrerollProbe.RerollPreservedPickAndAdvancedRevision(0, 0, 3, 3, 0, 1, "base", "base"), "openId unchanged");
		Assert.IsFalse(OuterLoopSrerollProbe.RerollPreservedPickAndAdvancedRevision(0, 0, 3, 3, 0, 1, "base", ""), "empty openId");
	}

	[Test]
	public void OpenIdFollowsRevision_MatchesBasePlusRevSuffix()
	{
		Assert.IsTrue(OuterLoopSrerollProbe.OpenIdFollowsRevision("end-5", 1, "end-5-r1"));
		Assert.IsTrue(OuterLoopSrerollProbe.OpenIdFollowsRevision("end-5", 2, "end-5-r2"));
		Assert.IsFalse(OuterLoopSrerollProbe.OpenIdFollowsRevision("end-5", 1, "end-5-r2"));
		Assert.IsFalse(OuterLoopSrerollProbe.OpenIdFollowsRevision("", 1, "end-5-r1"));
	}

	[Test]
	public void FreeRerollConsumedWithoutPayment_RequiresFreeDeltaAndUntouchedPaidAndPurse()
	{
		Assert.IsTrue(OuterLoopSrerollProbe.FreeRerollConsumedWithoutPayment(1, 0, 0, 0, 50, 50));
		Assert.IsFalse(OuterLoopSrerollProbe.FreeRerollConsumedWithoutPayment(1, 1, 0, 0, 50, 50), "free not consumed");
		Assert.IsFalse(OuterLoopSrerollProbe.FreeRerollConsumedWithoutPayment(1, 0, 0, 1, 50, 50), "paid reroll consumed");
		Assert.IsFalse(OuterLoopSrerollProbe.FreeRerollConsumedWithoutPayment(1, 0, 0, 0, 50, 48), "purse charged");
		Assert.IsFalse(OuterLoopSrerollProbe.FreeRerollConsumedWithoutPayment(0, -1, 0, 0, 50, 50), "negative free count");
	}

	[Test]
	public void ClaimRespectsRosterCap_GrantRaisesOne_UnGrantedHolds_NeverExceedsCap()
	{
		Assert.IsTrue(OuterLoopSrerollProbe.ClaimRespectsRosterCap(0, 1, 1, true));
		Assert.IsTrue(OuterLoopSrerollProbe.ClaimRespectsRosterCap(0, 0, 1, false), "capped id grant is a no-op");
		Assert.IsTrue(OuterLoopSrerollProbe.ClaimRespectsRosterCap(1, 1, 1, false), "already at cap, held");
		Assert.IsFalse(OuterLoopSrerollProbe.ClaimRespectsRosterCap(1, 2, 1, true), "tier passed cap");
		Assert.IsFalse(OuterLoopSrerollProbe.ClaimRespectsRosterCap(0, 0, 1, true), "grant without tier move");
		Assert.IsFalse(OuterLoopSrerollProbe.ClaimRespectsRosterCap(0, 1, 0, true), "unknown id cap 0");
	}
}
