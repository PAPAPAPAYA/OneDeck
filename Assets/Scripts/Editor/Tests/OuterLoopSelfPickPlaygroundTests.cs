using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using OneDeckPlayTools;
using UnityEngine;

namespace OneDeckPlayTools.Tests
{
	/// <summary>
	/// Pure EditMode contract tests for the self-pick Outer Loop Playground presets, OSP pure
	/// predicates, PlayerPrefs snapshot restore and settlement gift pre-roll rules. MetaProgressStore
	/// is redirected to a unique temp directory and the real 4 self-pick PlayerPrefs keys plus the
	/// CompendiumUnlockNotice mirror are snapshotted and restored so no real save/prefs leak.
	/// </summary>
	public class OuterLoopSelfPickPlaygroundTests
	{
		private MetaConfigSO _cfg;
		private MetaProgress _progress;
		private List<MetaCardRef> _metaPool;
		private readonly List<GameObject> _prefabs = new List<GameObject>();
		private string _tempDir;
		private string _previousMetaOverride;
		private SelfPickPrefsSnapshot _realSelfPickPrefs;
		private HashSet<string> _noticeSnapshot;

		[SetUp]
		public void SetUp()
		{
			_previousMetaOverride = MetaProgressStore.OverrideFilePathForTests;
			_realSelfPickPrefs = new SelfPickPrefsSnapshot();
			_realSelfPickPrefs.CaptureFromPlayerPrefs();
			_noticeSnapshot = new HashSet<string>(CompendiumUnlockNotice.Snapshot());

			_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_outer_loop_self_pick_tests_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(_tempDir);
			MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
			MetaProgressStore.ResetForTests();
			CompendiumUnlockNotice.ClearForTests();
			ShopSelfPickService.ClearForTests();

			_cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
			_cfg.fixedUnlockOfferCap = 64;
			_progress = new MetaProgress();
			_metaPool = new List<MetaCardRef>();
			BuildPrefabs();
		}

		[TearDown]
		public void TearDown()
		{
			ShopSelfPickService.ClearForTests();
			_realSelfPickPrefs.ApplyToPlayerPrefs();
			CompendiumUnlockNotice.ClearForTests();
			foreach (string id in _noticeSnapshot) CompendiumUnlockNotice.MarkUnlocked(id);
			MetaProgressStore.OverrideFilePathForTests = _previousMetaOverride;
			MetaProgressStore.ResetForTests();
			MetaProgressStore.Load();

			for (int i = 0; i < _prefabs.Count; i++)
				if (_prefabs[i] != null) UnityEngine.Object.DestroyImmediate(_prefabs[i]);
			_prefabs.Clear();
			UnityEngine.Object.DestroyImmediate(_cfg);
			if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
		}

		private void BuildPrefabs()
		{
			AddPrefab("GAU1", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None);
			AddPrefab("GAU2", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None);
			AddPrefab("GAU3", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None);
			AddPrefab("GAR1", EnumStorage.Rarity.Rare, true, EnumStorage.UtilityKind.None);
			AddPrefab("GBU1", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.HpMax);
			AddPrefab("GBU2", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.Income);
			AddPrefab("GBR1", EnumStorage.Rarity.Rare, true, EnumStorage.UtilityKind.RaritySlotR);
			AddPrefab("GCU1", EnumStorage.Rarity.Uncommon, false, EnumStorage.UtilityKind.None);
		}

		private void AddPrefab(string id, EnumStorage.Rarity rarity, bool passive, EnumStorage.UtilityKind kind)
		{
			GameObject go = new GameObject(id);
			CardScript script = go.AddComponent<CardScript>();
			script.cardTypeID = id;
			script.rarity = rarity;
			script.isPassive = passive;
			script.utilityKind = kind;
			script.occupiesDeckSlot = kind == EnumStorage.UtilityKind.None;
			_prefabs.Add(go);
			_metaPool.Add(new MetaCardRef
			{
				TypeID = id,
				Rarity = rarity,
				Tags = new[] { EnumStorage.Tag.Passive },
				IsCombat = passive && kind == EnumStorage.UtilityKind.None,
				IsUtility = kind != EnumStorage.UtilityKind.None
			});
		}

		[Test]
		public void PresetEnum_AndList_AppendSevenSelfPickEntries_PreservingFirstThirteen()
		{
			string[] expected0to19 =
			{
				"G1_ThreePicks", "G1_LastPick", "G1_ZeroPacks", "G4_Exit", "G8_WideRow",
				"G10_FixedXp5", "Graduated_WithPicks", "G21_MaxSlots", "G5_SettleRerollUnlock",
				"G5_SettleRerollReady", "G5_SettleRerollLockedG4", "G11_SrerollUpgradePack", "G11_SrerollCapped",
				"SelfPickG5_PendingU", "SelfPickG7_BothPending", "SelfPickG7_UpgradeOnlyPending",
				"SelfPickG9_UR_SparseOwned", "SelfPickGiftG5_Due", "SelfPickGiftG7_Due", "SelfPickGiftG9_NoGift"
			};
			Array values = Enum.GetValues(typeof(OuterLoopPreset));
			Assert.AreEqual(20, values.Length);
			for (int i = 0; i < expected0to19.Length; i++)
			{
				Assert.AreEqual(expected0to19[i], ((OuterLoopPreset)i).ToString(), "enum value at index " + i);
				Assert.AreEqual(i, (int)(OuterLoopPreset)Enum.Parse(typeof(OuterLoopPreset), expected0to19[i]));
			}

			OuterLoopPresetInfo[] presets = OuterLoopPlayFixtures.Presets;
			Assert.AreEqual(20, presets.Length);
			HashSet<string> names = new HashSet<string>();
			Dictionary<OuterLoopPreset, int> counts = new Dictionary<OuterLoopPreset, int>();
			for (int i = 0; i < presets.Length; i++)
			{
				Assert.IsNotNull(presets[i], "Presets[" + i + "]");
				Assert.IsFalse(string.IsNullOrEmpty(presets[i].name), "empty preset name at " + i);
				Assert.IsTrue(names.Add(presets[i].name), "duplicate preset name " + presets[i].name);
				Assert.AreEqual((int)presets[i].preset, i, "Presets list order mismatch at " + i);
				counts[presets[i].preset] = counts.TryGetValue(presets[i].preset, out int c) ? c + 1 : 1;
			}
			for (int i = 0; i < values.Length; i++)
			{
				OuterLoopPreset p = (OuterLoopPreset)values.GetValue(i);
				Assert.IsNotNull(OuterLoopPlayFixtures.Info(p), "Info missing for " + p);
				Assert.AreEqual(1, counts.TryGetValue(p, out int c) ? c : 0, "Info occurrence count for " + p);
			}
		}

		[Test]
		public void Session0SelfPickClassifier_AndMetadata_MatchPlanTable()
		{
			for (int i = 0; i < 20; i++)
			{
				OuterLoopPreset p = (OuterLoopPreset)i;
				bool expectedSession0 = i >= 13 && i <= 16;
				Assert.AreEqual(expectedSession0, OuterLoopPlayFixtures.IsSession0SelfPickPreset(p), "IsSession0SelfPickPreset " + p);
			}

			OuterLoopPresetInfo i13 = OuterLoopPlayFixtures.Info(OuterLoopPreset.SelfPickG5_PendingU);
			OuterLoopPresetInfo i14 = OuterLoopPlayFixtures.Info(OuterLoopPreset.SelfPickG7_BothPending);
			OuterLoopPresetInfo i15 = OuterLoopPlayFixtures.Info(OuterLoopPreset.SelfPickG7_UpgradeOnlyPending);
			OuterLoopPresetInfo i16 = OuterLoopPlayFixtures.Info(OuterLoopPreset.SelfPickG9_UR_SparseOwned);
			Assert.AreEqual(5, i13.games); Assert.AreEqual(0, i13.granted); Assert.AreEqual(0, i13.purchases);
			Assert.AreEqual(7, i14.games); Assert.AreEqual(0, i14.granted); Assert.AreEqual(0, i14.purchases);
			Assert.AreEqual(7, i15.games); Assert.AreEqual(0, i15.granted); Assert.AreEqual(0, i15.purchases);
			Assert.AreEqual(9, i16.games); Assert.AreEqual(0, i16.granted); Assert.AreEqual(0, i16.purchases);

			OuterLoopPresetInfo g5 = OuterLoopPlayFixtures.Info(OuterLoopPreset.SelfPickGiftG5_Due);
			OuterLoopPresetInfo g7 = OuterLoopPlayFixtures.Info(OuterLoopPreset.SelfPickGiftG7_Due);
			OuterLoopPresetInfo g9 = OuterLoopPlayFixtures.Info(OuterLoopPreset.SelfPickGiftG9_NoGift);
			Assert.AreEqual(5, g5.games); Assert.AreEqual(3, g5.granted);
			Assert.AreEqual(7, g7.games); Assert.AreEqual(2, g7.granted);
			Assert.AreEqual(9, g9.games); Assert.AreEqual(1, g9.granted);

			Assert.AreEqual(4, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.SelfPickGiftG5_Due, g5.games));
			Assert.AreEqual(6, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.SelfPickGiftG7_Due, g7.games));
			Assert.AreEqual(8, OuterLoopPlayFixtures.PreobtainThroughGame(OuterLoopPreset.SelfPickGiftG9_NoGift, g9.games));
			for (int i = 0; i <= 16; i++)
			{
				OuterLoopPreset p = (OuterLoopPreset)i;
				int games = OuterLoopPlayFixtures.Info(p).games;
				if (p == OuterLoopPreset.G5_SettleRerollUnlock) continue; // existing fixture keeps its 4-game pre-obtain
				Assert.AreEqual(games, OuterLoopPlayFixtures.PreobtainThroughGame(p, games), "PreobtainThroughGame default for " + p);
			}
		}

		[Test]
		public void RunStateFactory_SelfPickUnlockSets_ProduceExpectedTracksAndRareScope()
		{
			ShopSelfPickRunState g5 = ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickDeckG5Id });
			Assert.AreEqual(ShopSelfPickTrackState.Pending, g5.GetState(ShopSelfPickTrack.Deck));
			Assert.AreEqual(ShopSelfPickTrackState.Inactive, g5.GetState(ShopSelfPickTrack.Upgrade));
			Assert.IsFalse(g5.DeckIncludesRare);

			string[] both = { MetaFixedUnlockCatalog.SelfPickDeckG5Id, MetaFixedUnlockCatalog.SelfPickUpgradeG7Id };
			ShopSelfPickRunState s14 = ShopSelfPickRunState.CreateForRun(both);
			Assert.AreEqual(ShopSelfPickTrackState.Pending, s14.GetState(ShopSelfPickTrack.Deck));
			Assert.AreEqual(ShopSelfPickTrackState.Pending, s14.GetState(ShopSelfPickTrack.Upgrade));
			Assert.IsFalse(s14.DeckIncludesRare);

			ShopSelfPickRunState s15 = s14.Clone();
			s15.SetState(ShopSelfPickTrack.Deck, ShopSelfPickTrackState.Completed);
			Assert.AreEqual(ShopSelfPickTrackState.Completed, s15.GetState(ShopSelfPickTrack.Deck));
			Assert.AreEqual(ShopSelfPickTrackState.Pending, s15.GetState(ShopSelfPickTrack.Upgrade));

			string[] g9Unlocks =
			{
				MetaFixedUnlockCatalog.SelfPickDeckG5Id, MetaFixedUnlockCatalog.SelfPickUpgradeG7Id,
				MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id
			};
			ShopSelfPickRunState s16 = ShopSelfPickRunState.CreateForRun(g9Unlocks);
			s16.SetState(ShopSelfPickTrack.Upgrade, ShopSelfPickTrackState.Completed);
			Assert.AreEqual(ShopSelfPickTrackState.Pending, s16.GetState(ShopSelfPickTrack.Deck));
			Assert.IsTrue(s16.DeckIncludesRare);
			Assert.AreEqual(ShopSelfPickTrackState.Completed, s16.GetState(ShopSelfPickTrack.Upgrade));

			// G9 unlock implies both the Deck slot and its Rare scope even without G5 explicitly listed.
			ShopSelfPickRunState g9Only = ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id });
			Assert.AreEqual(ShopSelfPickTrackState.Pending, g9Only.GetState(ShopSelfPickTrack.Deck));
			Assert.IsTrue(g9Only.DeckIncludesRare);
			Assert.AreEqual(ShopSelfPickTrackState.Inactive, g9Only.GetState(ShopSelfPickTrack.Upgrade));
		}

		[Test]
		public void GiftPreRoll_G5G7G9_DeriveStrictPoolsIndependentlyOfBoardRng()
		{
			MetaSettleSession s5a = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 5, new System.Random(123), 0, 3, 0f, _prefabs);
			Assert.That(s5a.FixedUnlockIds, Does.Contain(MetaFixedUnlockCatalog.SelfPickDeckG5Id));
			Assert.That(new[] { "GAU1", "GAU2", "GAU3" }, Does.Contain(s5a.SelfPickDeckGiftId));
			Assert.IsTrue(string.IsNullOrEmpty(s5a.SelfPickUpgradeGiftId));
			List<ShopSelfPickPendingGift> pending5 = ShopSelfPickService.PendingGifts(s5a);
			Assert.AreEqual(1, pending5.Count);
			Assert.AreEqual(s5a.SelfPickDeckGiftId, pending5[0].TypeID);
			Assert.AreEqual(ShopSelfPickTrack.Deck, pending5[0].Track);

			MetaSettleSession s5b = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 5, new System.Random(999), 0, 3, 0f, _prefabs);
			Assert.AreEqual(s5a.SelfPickDeckGiftId, s5b.SelfPickDeckGiftId, "gift draw must not depend on board Random seed");
			Assert.IsTrue(ShopSelfPickService.IsDeckCandidate(FindPrefab(s5a.SelfPickDeckGiftId).GetComponent<CardScript>(), false));

			// Pre-obtain G5 (mirrors preset PreobtainThroughGame=6) so the G7 session is the sole self-pick gift rung.
			_progress.fixedUnlocks.Add(MetaFixedUnlockCatalog.SelfPickDeckG5Id);
			MetaSettleSession s7 = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 7, new System.Random(7), 0, 2, 0f, _prefabs);
			Assert.IsTrue(string.IsNullOrEmpty(s7.SelfPickDeckGiftId), "pre-obtained G5 must not draw a second Deck gift");
			Assert.That(s7.FixedUnlockIds, Does.Contain(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id));
			Assert.That(new[] { "GBU1", "GBU2" }, Does.Contain(s7.SelfPickUpgradeGiftId));
			Assert.IsTrue(ShopSelfPickService.IsUpgradeCandidate(FindPrefab(s7.SelfPickUpgradeGiftId).GetComponent<CardScript>()));
			List<ShopSelfPickPendingGift> pending7 = ShopSelfPickService.PendingGifts(s7);
			Assert.AreEqual(1, pending7.Count);
			Assert.AreEqual(ShopSelfPickTrack.Upgrade, pending7[0].Track);
			Assert.AreEqual(s7.SelfPickUpgradeGiftId, pending7[0].TypeID);

			_progress.fixedUnlocks.Add(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id);
			MetaSettleSession s9 = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 9, new System.Random(9), 0, 1, 0f, _prefabs);
			Assert.That(s9.FixedUnlockIds, Does.Contain(MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id));
			Assert.IsTrue(string.IsNullOrEmpty(s9.SelfPickDeckGiftId), "G9 gives no Deck self-pick gift");
			Assert.IsTrue(string.IsNullOrEmpty(s9.SelfPickUpgradeGiftId), "G9 gives no Upgrade self-pick gift");
			Assert.AreEqual(0, ShopSelfPickService.PendingGifts(s9).Count);
		}

		[Test]
		public void GiftPreRoll_StrictUnownedFilter_ExhaustedPoolYieldsEmptyWithoutThrow()
		{
			_progress.owned.Add("GAU1");
			_progress.owned.Add("GAU2");
			MetaSettleSession almostOwned = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 5, new System.Random(31), 0, 3, 0f, _prefabs);
			Assert.AreEqual("GAU3", almostOwned.SelfPickDeckGiftId, "only unowned A-class U passive may be drawn");

			_progress.owned.Add("GAU3");
			MetaSettleSession exhausted = null;
			Assert.DoesNotThrow(() =>
				exhausted = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 5, new System.Random(32), 0, 3, 0f, _prefabs));
			Assert.IsNotNull(exhausted);
			Assert.IsTrue(string.IsNullOrEmpty(exhausted.SelfPickDeckGiftId), "exhausted pool draws no gift");
			Assert.AreEqual(0, ShopSelfPickService.PendingGifts(exhausted).Count);
		}

		private GameObject FindPrefab(string id)
		{
			for (int i = 0; i < _prefabs.Count; i++)
				if (_prefabs[i].name == id) return _prefabs[i];
			return null;
		}

		[Test]
		public void SelfPickPrefsSnapshot_RestoresExistingAndDeletesOriginallyMissingKeys()
		{
			string suffix = Guid.NewGuid().ToString("N");
			string[] keys =
			{
				"OneDeck.Test.SelfPick." + suffix + ".Deck",
				"OneDeck.Test.SelfPick." + suffix + ".Upgrade",
				"OneDeck.Test.SelfPick." + suffix + ".Rare",
				"OneDeck.Test.SelfPick." + suffix + ".Init"
			};
			string unrelated = "OneDeck.Test.SelfPick." + suffix + ".Unrelated";
			try
			{
				PlayerPrefs.SetInt(keys[0], 2);
				PlayerPrefs.SetInt(keys[1], 3);
				PlayerPrefs.SetInt(keys[2], 1);
				PlayerPrefs.SetInt(keys[3], 0);
				PlayerPrefs.SetInt(unrelated, 777);
				ShopSelfPickService.ClearForTests(); // proves ClearForTests only touches the default 4 keys
				Assert.AreEqual(2, PlayerPrefs.GetInt(keys[0], -1), "ClearForTests touched custom keys");

				// Capture 4 custom keys: first two present, last two originally absent.
				PlayerPrefs.DeleteKey(keys[2]);
				PlayerPrefs.DeleteKey(keys[3]);
				Dictionary<string, int> fake = new Dictionary<string, int>
				{
					{ keys[0], PlayerPrefs.GetInt(keys[0]) },
					{ keys[1], PlayerPrefs.GetInt(keys[1]) }
				};
				int saveCalls = 0;
				SelfPickPrefsSnapshot snapshot = new SelfPickPrefsSnapshot(keys[0], keys[1], keys[2], keys[3]);
				snapshot.Capture(fake.ContainsKey, k => fake.TryGetValue(k, out int v) ? v : -99);
				Assert.IsTrue(snapshot.HadDeck && snapshot.HadUpgrade);
				Assert.IsFalse(snapshot.HadRare && snapshot.HadInitialized);

				fake[keys[0]] = 99; fake[keys[1]] = 99; fake[keys[2]] = 5; fake[keys[3]] = 6;
				snapshot.Apply((k, v) => fake[k] = v, k => fake.Remove(k), () => saveCalls++);
				Assert.AreEqual(2, fake[keys[0]]);
				Assert.AreEqual(3, fake[keys[1]]);
				Assert.IsFalse(fake.ContainsKey(keys[2]));
				Assert.IsFalse(fake.ContainsKey(keys[3]));
				Assert.AreEqual(1, saveCalls);

				// Real PlayerPrefs delegates on the same custom keys.
				SelfPickPrefsSnapshot realSnap = new SelfPickPrefsSnapshot(keys[0], keys[1], keys[2], keys[3]);
				realSnap.Capture(PlayerPrefs.HasKey, k => PlayerPrefs.GetInt(k, 0));
				PlayerPrefs.SetInt(keys[0], 55);
				PlayerPrefs.SetInt(keys[2], 66);
				PlayerPrefs.SetInt(keys[3], 77);
				realSnap.ApplyToPlayerPrefs();
				Assert.AreEqual(2, PlayerPrefs.GetInt(keys[0], -1));
				Assert.AreEqual(3, PlayerPrefs.GetInt(keys[1], -1));
				Assert.IsFalse(PlayerPrefs.HasKey(keys[2]), "originally-absent key must be deleted");
				Assert.IsFalse(PlayerPrefs.HasKey(keys[3]), "originally-absent key must be deleted");
				Assert.AreEqual(777, PlayerPrefs.GetInt(unrelated, -1), "unrelated PlayerPrefs key must be untouched");
			}
			finally
			{
				foreach (string k in keys) PlayerPrefs.DeleteKey(k);
				PlayerPrefs.DeleteKey(unrelated);
				PlayerPrefs.Save();
			}
		}

		[Test]
		public void PureProbePredicates_OppositeTooltipAndConvergingFlight_Tables()
		{
			Assert.IsTrue(OuterLoopSelfPickProbe.IsOppositeSideOfTooltip(100f, 50f, 150f));
			Assert.IsTrue(OuterLoopSelfPickProbe.IsOppositeSideOfTooltip(100f, 150f, 50f));
			Assert.IsFalse(OuterLoopSelfPickProbe.IsOppositeSideOfTooltip(100f, 120f, 150f), "same side rejected");
			Assert.IsFalse(OuterLoopSelfPickProbe.IsOppositeSideOfTooltip(100f, 100f, 150f), "coincident select rejected");
			Assert.IsFalse(OuterLoopSelfPickProbe.IsOppositeSideOfTooltip(100f, 120f, 100f), "coincident tooltip rejected");
			Assert.IsFalse(OuterLoopSelfPickProbe.IsOppositeSideOfTooltip(float.NaN, 50f, 150f));
			Assert.IsFalse(OuterLoopSelfPickProbe.IsOppositeSideOfTooltip(100f, float.PositiveInfinity, 150f));

			Assert.IsTrue(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[] { 10f, 7f, 4f, 1.5f, 0.2f }, 0.8f));
			Assert.IsTrue(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[] { 10f, 10.3f, 5f, 0.1f }, 0.8f), "small frame jitter within 5% allowed");
			Assert.IsFalse(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[] { 10f, 11f, 5f, 0.1f }, 0.8f), "backslide above 5% rejected");
			Assert.IsFalse(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[] { 10f, 1.5f, 0f }, 0.8f), "large single-frame snap rejected");
			Assert.IsFalse(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[] { 10f, 9f, 10.5f }, 0.8f), "ends larger than start rejected");
			Assert.IsFalse(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[] { 1f }, 0.8f), "single sample proves nothing");
			Assert.IsFalse(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[0], 0.8f));
			Assert.IsFalse(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(null, 0.8f));
			Assert.IsFalse(OuterLoopSelfPickProbe.FlightConvergesWithoutSnap(new float[] { 10f, float.NaN, 1f }, 0.8f));
		}
	}
}
