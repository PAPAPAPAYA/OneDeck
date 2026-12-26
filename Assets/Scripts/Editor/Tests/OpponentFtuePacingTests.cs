using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode tests for FTUE target curve, weakest-candidate preference (3a ruling), widened band
/// window, legacy runNumber &lt;= 0 compatibility and FTUE pacing JSONL telemetry
/// (plan-ftue-unlock-pacing-2026-12-22 §4). No network, no scene dependency.
/// </summary>
public class OpponentFtuePacingTests
{
	[Serializable]
	private class SlateLineDto
	{
		public string @event;
		public int runNumber;
		public int battleIndex;
		public int battleCount;
		public int playerRating;
		public int targetOffset;
		public int targetRating;
		public float targetExpectedWinRate;
		public int candidateCount;
		public int minCandidateEffectiveRating;
		public bool preferWeakest;
		public List<int> chosenDeckIds;
		public List<int> chosenEffectiveRatings;
		public List<float> chosenExpectedWinRates;
		public List<int> bounties;
	}

	[Serializable]
	private class ResultLineDto
	{
		public string @event;
		public int runNumber;
		public int battleIndex;
		public string outcome;
		public int bounty;
		public int targetRating;
		public int opponentEffectiveRating;
		public int playerRating;
		public float actualExpectedWinRate;
	}

	private string tempDir;
	private string telemetryDir;
	private ServerConfig config;
	private OpponentMatchingConfigSO matchConfig;

	[SetUp]
	public void SetUp()
	{
		tempDir = Path.Combine(Path.GetTempPath(), "onedeck_ftue_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
		telemetryDir = Path.Combine(tempDir, "telemetry");
		Directory.CreateDirectory(telemetryDir);

		OpponentDeckCache.OverrideDirectoryForTests = tempDir;
		PlayerIdentity.OverrideDirectoryForTests = tempDir;
		File.WriteAllText(Path.Combine(tempDir, "player_identity.json"),
			"{\"playerId\":\"ftue_test_player\",\"username\":\"FtueTestOwner\"}");
		PlayerIdentity.ResetForTests();
		OpponentDeckCache.ResetCacheForTests();
		OpponentDeckCache.RunNumberOverrideForTests = null;

		MetaPacingTelemetry.ResetForTests();
		MetaPacingTelemetry.OverrideDirectoryForTests = telemetryDir;

		config = ScriptableObject.CreateInstance<ServerConfig>();
		config.enabled = false;
		config.fetchOpponentDecks = false;
		ServerConfig.Active = config;
		matchConfig = ScriptableObject.CreateInstance<OpponentMatchingConfigSO>();
	}

	[TearDown]
	public void TearDown()
	{
		ServerConfig.Active = null;
		MetaPacingTelemetry.ResetForTests();
		OpponentDeckCache.RunNumberOverrideForTests = null;
		OpponentDeckCache.OverrideDirectoryForTests = null;
		OpponentDeckCache.ResetCacheForTests();
		PlayerIdentity.OverrideDirectoryForTests = null;
		PlayerIdentity.ResetForTests();
		if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
		if (config != null) UnityEngine.Object.DestroyImmediate(config);
		if (matchConfig != null) UnityEngine.Object.DestroyImmediate(matchConfig);
	}

	[Test]
	public void FtueBlendWeight_MatchesSpecAcrossRunsAndDisable()
	{
		Assert.AreEqual(1f, OpponentStrengthPlanner.FtueBlendWeight(0, matchConfig), 1e-6f, "runNumber <= 0 stays on authored curve");
		Assert.AreEqual(1f, OpponentStrengthPlanner.FtueBlendWeight(-2, matchConfig), 1e-6f);
		Assert.AreEqual(0f, OpponentStrengthPlanner.FtueBlendWeight(1, matchConfig), 1e-6f);
		Assert.AreEqual(0f, OpponentStrengthPlanner.FtueBlendWeight(2, matchConfig), 1e-6f);
		Assert.AreEqual(0f, OpponentStrengthPlanner.FtueBlendWeight(3, matchConfig), 1e-6f);
		Assert.AreEqual(0.25f, OpponentStrengthPlanner.FtueBlendWeight(4, matchConfig), 1e-6f);
		Assert.AreEqual(0.50f, OpponentStrengthPlanner.FtueBlendWeight(5, matchConfig), 1e-6f);
		Assert.AreEqual(0.75f, OpponentStrengthPlanner.FtueBlendWeight(6, matchConfig), 1e-6f);
		Assert.AreEqual(1f, OpponentStrengthPlanner.FtueBlendWeight(7, matchConfig), 1e-6f);
		Assert.AreEqual(1f, OpponentStrengthPlanner.FtueBlendWeight(20, matchConfig), 1e-6f);

		Assert.IsTrue(OpponentStrengthPlanner.IsFtueRun(1, matchConfig));
		Assert.IsTrue(OpponentStrengthPlanner.IsFtueRun(3, matchConfig));
		Assert.IsFalse(OpponentStrengthPlanner.IsFtueRun(0, matchConfig));
		Assert.IsFalse(OpponentStrengthPlanner.IsFtueRun(4, matchConfig));
		Assert.IsTrue(OpponentStrengthPlanner.IsFtueWeakestActive(1, matchConfig));
		Assert.IsFalse(OpponentStrengthPlanner.IsFtueWeakestActive(4, matchConfig));

		matchConfig.ftueRuns = 0;
		int[] runs = { 0, 1, 2, 3, 4, 5, 7, 20 };
		for (int i = 0; i < runs.Length; i++)
		{
			Assert.AreEqual(1f, OpponentStrengthPlanner.FtueBlendWeight(runs[i], matchConfig), 1e-6f,
				"ftueRuns = 0 disables FTUE blend for run " + runs[i]);
			Assert.IsFalse(OpponentStrengthPlanner.IsFtueRun(runs[i], matchConfig));
			Assert.IsFalse(OpponentStrengthPlanner.IsFtueWeakestActive(runs[i], matchConfig));
			Assert.AreEqual(OpponentStrengthPlanner.TargetOffset(0, 4, matchConfig),
				OpponentStrengthPlanner.TargetOffsetForRun(runs[i], 0, 4, matchConfig));
		}
	}

	[Test]
	public void TargetOffsetForRun_MatchesSpecTableAndExpectedWinRates()
	{
		int[,] endpoints =
		{
			{ 1, -512, -512 },
			{ 2, -512, -512 },
			{ 3, -512, -512 },
			{ 4, -421, -375 },
			{ 5, -330, -238 },
			{ 6, -238, -102 },
			{ 7, -147, 35 },
			{ 9, -147, 35 }
		};
		for (int row = 0; row < endpoints.GetLength(0); row++)
		{
			int r = endpoints[row, 0];
			Assert.AreEqual(endpoints[row, 1], OpponentStrengthPlanner.TargetOffsetForRun(r, 0, 4, matchConfig),
				"battle 0 offset for run " + r);
			Assert.AreEqual(endpoints[row, 2], OpponentStrengthPlanner.TargetOffsetForRun(r, 3, 4, matchConfig),
				"battle 3 offset for run " + r);
			Assert.AreEqual(1000 + endpoints[row, 1], OpponentStrengthPlanner.TargetRatingForRun(1000, r, 0, 4, matchConfig));
		}

		float ftueExpected = OpponentStrengthPlanner.ExpectedWinRate(1000, 1000 + (-512));
		Assert.Greater(ftueExpected, 0.949f, "-512 Elo should be ~95.0% expected win rate");
		Assert.Less(ftueExpected, 0.951f);

		for (int r = 1; r <= 7; r++)
		{
			int prev = OpponentStrengthPlanner.TargetOffsetForRun(r, 0, 7, matchConfig);
			for (int i = 1; i < 7; i++)
			{
				int cur = OpponentStrengthPlanner.TargetOffsetForRun(r, i, 7, matchConfig);
				Assert.GreaterOrEqual(cur, prev, "offset must be non-decreasing across battle index (run " + r + ")");
				prev = cur;
			}
		}
		Assert.AreEqual(-512, OpponentStrengthPlanner.TargetOffsetForRun(1, 6, 7, matchConfig));
		Assert.AreEqual(-147, OpponentStrengthPlanner.TargetOffsetForRun(7, 0, 7, matchConfig));
		Assert.AreEqual(35, OpponentStrengthPlanner.TargetOffsetForRun(7, 6, 7, matchConfig));

		matchConfig.ftueStartOffset = -350;
		Assert.AreEqual(-350, OpponentStrengthPlanner.TargetOffsetForRun(1, 0, 4, matchConfig),
			"config ftueStartOffset override must flow through");
		// 1 / (1 + 10^(-350/400)) = 0.88235 (88.2% Elo win probability, formula ground truth).
		float overrideWr = OpponentStrengthPlanner.ExpectedWinRate(1000, 1000 - 350);
		Assert.AreEqual(1f / (1f + Mathf.Pow(10f, -350f / 400f)), overrideWr, 1e-5f);
		Assert.Greater(overrideWr, 0.881f);
		Assert.Less(overrideWr, 0.884f);

		matchConfig.ftueRuns = 0;
		for (int i = 0; i < 4; i++)
		{
			Assert.AreEqual(OpponentStrengthPlanner.TargetOffset(i, 4, matchConfig),
				OpponentStrengthPlanner.TargetOffsetForRun(1, i, 4, matchConfig),
				"ftueRuns = 0 leaves TargetOffsetForRun on authored TargetOffset");
		}
	}

	[Test]
	public void SelectSlate_FtueWeakest_PicksTwoWeakestCandidatesByEffectiveRating_NotTargetPlusGap()
	{
		// battleIndex = 1, playerRating = 1000 -> target = 488. The 488 ghost is exact-target bait that
		// legacy target-nearest selection would favor over the low-strength ghosts.
		var pool = new List<OpponentDeckEntry>
		{
			MakeRatedDeck(14, 3, 900, "dave"),   // eff = 980
			MakeRatedDeck(13, 1, 488, "carol"),  // eff = 488 (exact target decoy)
			MakeRatedDeck(12, 1, 150, "bob"),    // eff = 150 (2nd weakest)
			MakeRatedDeck(11, 0, 100, "alice")   // eff = 60 (weakest, band -1 relative to battle 1)
		};

		var bounties = new List<int>();
		List<OpponentDeckEntry> slate = OpponentStrengthPlanner.SelectSlate(
			pool, 1000, 1, 4, 2, matchConfig, bounties, runNumber: 1);

		Assert.IsNotNull(slate);
		Assert.AreEqual(2, slate.Count);
		Assert.AreEqual(11, slate[0].deckId, "first slot = lowest EffectiveRating");
		Assert.AreEqual(12, slate[1].deckId, "second slot = second-lowest EffectiveRating, not target decoy or target+gap");
		Assert.AreEqual(2, bounties.Count, "bounties stay parallel to slate");
		Assert.AreEqual(OpponentStrengthPlanner.Bounty(60, 488, matchConfig), bounties[0]);
		Assert.AreEqual(OpponentStrengthPlanner.Bounty(150, 488, matchConfig), bounties[1]);

		List<OpponentDeckEntry> single = OpponentStrengthPlanner.SelectSlate(
			pool, 1000, 1, 4, 1, matchConfig, bounties, runNumber: 1);
		Assert.AreEqual(1, single.Count, "count = 1 returns only favored weakest");
		Assert.AreEqual(11, single[0].deckId);
		Assert.AreEqual(1, bounties.Count);
	}

	[Test]
	public void SelectSlate_FtueWeakest_SecondSlotPrefersDifferentUploaderAndFallsBackWhenThin()
	{
		// d1 (eff 0) and d2 (eff 50) share uploader; d3 (eff 190) is weakest of a different uploader.
		var pool = new List<OpponentDeckEntry>
		{
			MakeRatedDeck(1, 0, 40, "sameUser"),   // eff 0
			MakeRatedDeck(2, 0, 90, "sameUser"),   // eff 50 (same uploader as d1)
			MakeRatedDeck(3, 2, 150, "otherUser"), // eff 190
			MakeRatedDeck(4, 1, 488, "targetUser") // eff 488
		};
		var bounties = new List<int>();
		List<OpponentDeckEntry> slate = OpponentStrengthPlanner.SelectSlate(
			pool, 1000, 1, 4, 2, matchConfig, bounties, runNumber: 1);
		Assert.AreEqual(2, slate.Count);
		Assert.AreEqual(1, slate[0].deckId);
		Assert.AreEqual(3, slate[1].deckId, "second slot prefers a different uploader over a lower same-uploader ghost");

		// Thin pool where every remaining candidate shares favored's uploader falls back to overall next-weakest.
		pool.RemoveAll(d => d.username != "sameUser");
		slate = OpponentStrengthPlanner.SelectSlate(pool, 1000, 1, 4, 2, matchConfig, bounties, runNumber: 1);
		Assert.AreEqual(2, slate.Count);
		Assert.AreEqual(1, slate[0].deckId);
		Assert.AreEqual(2, slate[1].deckId, "fallback to lowest remaining when no different uploader exists");
	}

	[Test]
	public void SelectSlate_FtueWeakest_DisabledOrNonFtue_UsesTargetNearestLogic()
	{
		var disabledPool = new List<OpponentDeckEntry>
		{
			MakeRatedDeck(4, 1, 100, "uLow"),
			MakeRatedDeck(1, 1, 300, "uA"),
			MakeRatedDeck(2, 1, 480, "uB"),
			MakeRatedDeck(3, 1, 600, "uC"),
			MakeRatedDeck(5, 1, 588, "uD")
		};
		matchConfig.ftuePreferWeakest = false;
		var bounties = new List<int>();
		// runNumber = 1 with ftuePreferWeakest = false: FTUE curve still applies (target 488), selection is target-nearest.
		List<OpponentDeckEntry> disabledSlate = OpponentStrengthPlanner.SelectSlate(
			disabledPool, 1000, 1, 4, 2, matchConfig, bounties, runNumber: 1);
		Assert.AreEqual(2, disabledSlate.Count);
		Assert.AreEqual(2, disabledSlate[0].deckId, "favored = nearest to FTUE target 488 (rating 480), not weakest (100)");
		Assert.AreEqual(5, disabledSlate[1].deckId, "challenge = nearest to target + gap (488 + 100 = 588)");

		// Non-FTUE run 7 with ftuePreferWeakest = true: authored curve + challenge at target + gap.
		var nonFtuePool = new List<OpponentDeckEntry>
		{
			MakeRatedDeck(1, 1, 100, "u1"),
			MakeRatedDeck(2, 1, 914, "u2"),  // nearest to authored target 1000 + (-86) = 914
			MakeRatedDeck(3, 1, 1014, "u3"), // challenge nearest to 914 + 100 = 1014
			MakeRatedDeck(4, 1, 500, "u4")
		};
		List<OpponentDeckEntry> run7Slate = OpponentStrengthPlanner.SelectSlate(
			nonFtuePool, 1000, 1, 4, 2, matchConfig, bounties, runNumber: 7);
		Assert.AreEqual(2, run7Slate.Count);
		Assert.AreEqual(2, run7Slate[0].deckId, "run 7 ignores ftuePreferWeakest and picks nearest to authored target");
		Assert.AreEqual(3, run7Slate[1].deckId);

		List<OpponentDeckEntry> run0Slate = OpponentStrengthPlanner.SelectSlate(
			nonFtuePool, 1000, 1, 4, 2, matchConfig, bounties, runNumber: 0);
		Assert.AreEqual(2, run0Slate.Count);
		Assert.AreEqual(run0Slate[0].deckId, run7Slate[0].deckId);
		Assert.AreEqual(run0Slate[1].deckId, run7Slate[1].deckId);
	}

	[Test]
	public void PeekSlate_RunNumber0_StaysLegacy_WhileRun1WidensBandAndHandlesZeroPlayerRating()
	{
		matchConfig.bandRelaxation = 1;
		matchConfig.ftuePreferWeakest = true;
		matchConfig.ftueBandRelaxation = 99;
		OpponentDeckCache.InjectForTests(MakeRatedDeck(100, 0, 800, "u100"));
		OpponentDeckCache.InjectForTests(MakeRatedDeck(101, 0, 700, "u101"));
		OpponentDeckCache.InjectForTests(MakeRatedDeck(201, 1, 400, "u201"));
		OpponentDeckCache.InjectForTests(MakeRatedDeck(301, 3, 100, "u301")); // eff = 100 + 40*3 = 220
		OpponentDeckCache.InjectForTests(MakeRatedDeck(401, 5, 50, "u401"));  // eff = 50 + 40*5 = 250
		OpponentDeckCache.InjectForTests(MakeRatedDeck(501, 4, 120, "u501")); // eff = 120 + 40*4 = 280

		Assert.AreEqual(0, OpponentDeckCache.PlayerRating, "fresh cache has no MMR yet");
		Assert.IsFalse(File.Exists(MetaPacingTelemetry.LogFilePath));

		try
		{
			List<int> legacyBounties;
			List<OpponentDeckEntry> legacy = OpponentDeckCache.PeekSlate(0, 4, 2, matchConfig, out legacyBounties, runNumber: 0);
			Assert.IsNotNull(legacy, "runNumber 0 with playerRating <= 0 uses legacy exact-band fallback");
			Assert.AreEqual(2, legacy.Count);
			Assert.AreEqual(0, legacy[0].sessionNum);
			Assert.AreEqual(0, legacy[1].sessionNum);
			Assert.AreEqual(2, legacyBounties.Count);
			Assert.AreEqual(matchConfig.bountyBase, legacyBounties[0]);
			Assert.IsFalse(File.Exists(MetaPacingTelemetry.LogFilePath), "runNumber <= 0 emits no telemetry");

			// Also legacy runNumber 0 with playerRating > 0 keeps bandRelaxation window (1) and authored target.
			SetPlayerRating(1000);
			List<int> legacyRatedBounties;
			List<OpponentDeckEntry> legacyRated = OpponentDeckCache.PeekSlate(0, 4, 2, matchConfig, out legacyRatedBounties, runNumber: 0);
			Assert.IsNotNull(legacyRated);
			for (int i = 0; i < legacyRated.Count; i++)
			{
				Assert.LessOrEqual(Mathf.Abs(legacyRated[i].sessionNum - 0), 1, "runNumber 0 rated path stays inside bandRelaxation");
			}
			Assert.IsFalse(File.Exists(MetaPacingTelemetry.LogFilePath));

			// Zero-MMR FTUE path reloads decks from disk, where Load() restores playerRating too; zero the persisted rating only.
			string cacheFile = Path.Combine(tempDir, "opponent_cache.json");
			File.WriteAllText(cacheFile, File.ReadAllText(cacheFile).Replace("\"playerRating\":1000", "\"playerRating\":0"));
			OpponentDeckCache.ResetCacheForTests();
			Assert.AreEqual(0, OpponentDeckCache.PlayerRating);

			OpponentDeckCache.RunNumberOverrideForTests = () => 1;
			Assert.AreEqual(1, OpponentDeckCache.ResolveRunNumber());

			List<int> ftueBounties;
			List<OpponentDeckEntry> ftue = OpponentDeckCache.PeekSlate(0, 4, 2, matchConfig, out ftueBounties,
				runNumber: OpponentDeckCache.ResolveRunNumber());
			Assert.IsNotNull(ftue, "FTUE run 1 with playerRating = 0 must still produce a slate, not exact-band null");
			Assert.AreEqual(2, ftue.Count);
			Assert.AreEqual(301, ftue[0].deckId, "lowest EffectiveRating (220) comes from band 3 outside bandRelaxation=1");
			Assert.AreEqual(401, ftue[1].deckId, "second lowest EffectiveRating (250) comes from band 5 outside bandRelaxation=1");
			Assert.AreEqual(2, ftueBounties.Count);

			Assert.IsTrue(File.Exists(MetaPacingTelemetry.LogFilePath), "runNumber > 0 writes ftue_slate telemetry");
			string[] lines = File.ReadAllLines(MetaPacingTelemetry.LogFilePath);
			Assert.AreEqual(1, lines.Length);
			StringAssert.Contains("\"event\":\"ftue_slate\"", lines[0]);
			StringAssert.Contains("\"runNumber\":1", lines[0]);
		}
		finally
		{
			OpponentDeckCache.RunNumberOverrideForTests = null;
		}
	}

	[Test]
	public void ConsumeCandidate_FtueRunNumberAcceptsWidenedBand_WhileRunNumber0KeepsExactGuard()
	{
		OpponentDeckCache.InjectForTests(MakeRatedDeck(42, 4, 500, "u42"));
		Assert.IsNotNull(OpponentMatchingConfigSO.Me, "Resources OpponentMatchingConfig asset must load");
		Assert.IsTrue(OpponentMatchingConfigSO.Me.ftuePreferWeakest, "asset enables ftuePreferWeakest by default");

		try
		{
			// runNumber = 0: bandRelaxation = 0 rejects sessionNum = 4 at battleIndex = 0.
			OpponentDeckCache.ConsumeCandidate(0, 42, 0, 0, -1, 0, null, runNumber: 0);
			Assert.IsFalse(OpponentDeckCache.HasReservedEntry, "runNumber 0 keeps exact bandRelaxation guard");
			Assert.IsTrue(ContainsDeckId(OpponentDeckCache.PeekCandidates(4, 10), 42), "rejected pick must not mark deck used");

			// runNumber = 1 with FTUE weakest active: ftueBandRelaxation widens acceptance to reach sessionNum = 4.
			OpponentDeckCache.ConsumeCandidate(0, 42, 0, 5, 0, 488, null, runNumber: 1);
			Assert.IsTrue(OpponentDeckCache.HasReservedEntry, "FTUE runNumber accepts widened-band pick");
			Assert.IsFalse(ContainsDeckId(OpponentDeckCache.PeekCandidates(4, 10), 42), "consumed deck is marked used");
			Assert.AreEqual(1, OpponentDeckCache.TakePendingRunNumber());
			Assert.AreEqual(0, OpponentDeckCache.TakePendingRunNumber(), "TakePendingRunNumber clears on read");

			// Reserved entry is keyed by battleIndex (0), not the deck's sessionNum (4).
			OpponentDeckEntry reserved = OpponentDeckCache.TakeReservedEntry(0);
			Assert.IsNotNull(reserved);
			Assert.AreEqual(42, reserved.deckId);
			Assert.IsFalse(OpponentDeckCache.HasReservedEntry);
		}
		finally
		{
			OpponentDeckCache.ResetCacheForTests();
		}
	}

	[Test]
	public void OpponentMatchingConfigAsset_HasFtueDefaults()
	{
		OpponentMatchingConfigSO asset = AssetDatabase.LoadAssetAtPath<OpponentMatchingConfigSO>(
			"Assets/Resources/OpponentMatchingConfig.asset");
		Assert.IsNotNull(asset, "OpponentMatchingConfig.asset must exist");
		Assert.AreEqual(3, asset.ftueRuns);
		Assert.AreEqual(4, asset.ftueRampRuns);
		Assert.AreEqual(-512, asset.ftueStartOffset);
		Assert.IsTrue(asset.ftuePreferWeakest);
		Assert.AreEqual(99, asset.ftueBandRelaxation);

		OpponentMatchingConfigSO created = ScriptableObject.CreateInstance<OpponentMatchingConfigSO>();
		try
		{
			Assert.AreEqual(3, created.ftueRuns);
			Assert.AreEqual(4, created.ftueRampRuns);
			Assert.AreEqual(-512, created.ftueStartOffset);
			Assert.IsTrue(created.ftuePreferWeakest);
			Assert.AreEqual(99, created.ftueBandRelaxation);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(created);
		}
	}

	[Test]
	public void MetaPacingTelemetry_WritesValidJsonLinesAndNeverTouchesRealPathInEditModeWithoutOverride()
	{
		string realPath = Path.Combine(Application.persistentDataPath, MetaPacingTelemetry.LogFileName);
		bool existedBefore = File.Exists(realPath);
		DateTime mtimeBefore = existedBefore ? File.GetLastWriteTimeUtc(realPath) : DateTime.MinValue;
		long lengthBefore = existedBefore ? new FileInfo(realPath).Length : 0L;

		var window = new List<OpponentDeckEntry>
		{
			MakeRatedDeck(11, 0, 220, "w1"),
			MakeRatedDeck(12, 0, 480, "w2"),
			MakeRatedDeck(13, 0, 600, "w3")
		};
		var chosen = new List<OpponentDeckEntry> { window[0], window[1] };
		var bounties = new List<int> { 2, 3 };

		MetaPacingTelemetry.LogSlate(1, 0, 4, 1000, -512, 488, window, chosen, bounties, true, matchConfig);
		MetaPacingTelemetry.LogBattleResult(1, 0, "win", 4, 488, 220, 1000);

		string overridePath = Path.Combine(telemetryDir, MetaPacingTelemetry.LogFileName);
		Assert.IsTrue(File.Exists(overridePath));
		string[] rawLines = File.ReadAllLines(overridePath);
		var lines = new List<string>();
		for (int i = 0; i < rawLines.Length; i++)
		{
			if (!string.IsNullOrWhiteSpace(rawLines[i])) lines.Add(rawLines[i]);
		}
		Assert.AreEqual(2, lines.Count, "exactly two non-empty JSONL lines");

		SlateLineDto slateLine = JsonUtility.FromJson<SlateLineDto>(lines[0]);
		Assert.IsNotNull(slateLine);
		Assert.AreEqual("ftue_slate", slateLine.@event);
		Assert.AreEqual(1, slateLine.runNumber);
		Assert.AreEqual(0, slateLine.battleIndex);
		Assert.AreEqual(4, slateLine.battleCount);
		Assert.AreEqual(1000, slateLine.playerRating);
		Assert.AreEqual(-512, slateLine.targetOffset);
		Assert.AreEqual(488, slateLine.targetRating);
		Assert.Greater(slateLine.targetExpectedWinRate, 0.949f);
		Assert.Less(slateLine.targetExpectedWinRate, 0.951f);
		Assert.AreEqual(3, slateLine.candidateCount);
		Assert.AreEqual(220, slateLine.minCandidateEffectiveRating);
		Assert.IsTrue(slateLine.preferWeakest);
		CollectionAssert.AreEqual(new[] { 11, 12 }, slateLine.chosenDeckIds);
		CollectionAssert.AreEqual(new[] { 220, 480 }, slateLine.chosenEffectiveRatings);
		Assert.AreEqual(2, slateLine.bounties.Count);

		ResultLineDto resultLine = JsonUtility.FromJson<ResultLineDto>(lines[1]);
		Assert.IsNotNull(resultLine);
		Assert.AreEqual("ftue_battle_result", resultLine.@event);
		Assert.AreEqual(1, resultLine.runNumber);
		Assert.AreEqual(0, resultLine.battleIndex);
		Assert.AreEqual("win", resultLine.outcome);
		Assert.AreEqual(4, resultLine.bounty);
		Assert.AreEqual(488, resultLine.targetRating);
		Assert.AreEqual(220, resultLine.opponentEffectiveRating);
		Assert.AreEqual(1000, resultLine.playerRating);
		Assert.AreEqual(OpponentStrengthPlanner.ExpectedWinRate(1000, 220), resultLine.actualExpectedWinRate, 1e-4f);

		// Without OverrideDirectoryForTests in EditMode, nothing may touch Application.persistentDataPath.
		MetaPacingTelemetry.OverrideDirectoryForTests = null;
		MetaPacingTelemetry.LogBattleResult(2, 0, "Loss", 0, 488, 300, 1000);
		MetaPacingTelemetry.LogSlate(2, 0, 4, 1000, -512, 488, window, chosen, bounties, true, matchConfig);

		Assert.AreEqual(existedBefore, File.Exists(realPath), "real persistentDataPath log existence unchanged");
		if (existedBefore)
		{
			Assert.AreEqual(mtimeBefore, File.GetLastWriteTimeUtc(realPath), "real log mtime unchanged");
			Assert.AreEqual(lengthBefore, new FileInfo(realPath).Length, "real log length unchanged");
		}
	}

	[Test]
	public void ResolveRunNumber_UsesOverrideAndGuardsExceptions()
	{
		try
		{
			OpponentDeckCache.RunNumberOverrideForTests = () => 4;
			Assert.AreEqual(4, OpponentDeckCache.ResolveRunNumber());

			OpponentDeckCache.RunNumberOverrideForTests = () => { throw new InvalidOperationException("boom"); };
			Assert.AreEqual(1, OpponentDeckCache.ResolveRunNumber(), "exception in override falls back to 1 without throwing");

			OpponentDeckCache.RunNumberOverrideForTests = () => 5;
			OpponentDeckCache.ResetCacheForTests();
			Assert.IsNull(OpponentDeckCache.RunNumberOverrideForTests, "ResetCacheForTests clears run-number test override");
		}
		finally
		{
			OpponentDeckCache.RunNumberOverrideForTests = null;
		}
	}

	private static OpponentDeckEntry MakeRatedDeck(int deckId, int sessionNum, int rating, string username)
	{
		return new OpponentDeckEntry
		{
			deckId = deckId,
			sessionNum = sessionNum,
			username = username,
			cardTypeIDs = new List<string> { "wolf", "shrine" },
			hpMax = 25,
			rating = rating
		};
	}

	private void SetPlayerRating(int rating)
	{
		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry>(),
			playerRating = rating,
		});
	}

	private static bool ContainsDeckId(List<OpponentDeckEntry> decks, int deckId)
	{
		if (decks == null) return false;
		for (int i = 0; i < decks.Count; i++)
		{
			if (decks[i] != null && decks[i].deckId == deckId) return true;
		}
		return false;
	}
}
