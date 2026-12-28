using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Select-supply tests for OpponentDeckCache: band-cap eviction of oldest unused decks on merge
/// and per-run rollover, stale usedDeckIds cleanup, wider run-start prefetch depth, and the
/// shop-entry targeted fetch anchored to the current battle's targetRating with an in-flight
/// lock separate from the general prefetch. All network traffic goes through GetJsonOverrideForTests
/// so no real HTTP request is ever issued. New production fields are read via reflection in the
/// red-first step so the test assembly compiles before the fields exist.
/// </summary>
public class OpponentDeckCacheSupplyTests
{
	private string tempDir;
	private ServerConfig config;

	private sealed class RecordedGet
	{
		public string path;
		public string query;
		public Action<string> onOk;
		public Action<string, long> onFail;
	}

	[Serializable]
	private class UsedIdsView
	{
		public int[] usedDeckIds;
	}

	[SetUp]
	public void SetUp()
	{
		tempDir = Path.Combine(Path.GetTempPath(), "onedeck_opp_supply_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
		OpponentDeckCache.OverrideDirectoryForTests = tempDir;
		PlayerIdentity.OverrideDirectoryForTests = tempDir;
		File.WriteAllText(Path.Combine(tempDir, "player_identity.json"),
			"{\"playerId\":\"supply_tester\",\"username\":\"SupplyOwner\"}");
		PlayerIdentity.ResetForTests();
		OpponentDeckCache.ResetCacheForTests();
		ResetNewSeams();

		config = ScriptableObject.CreateInstance<ServerConfig>();
		config.enabled = true;
		config.fetchOpponentDecks = true;
		ServerConfig.Active = config;
	}

	[TearDown]
	public void TearDown()
	{
		ResetNewSeams();
		ServerConfig.Active = null;
		OpponentDeckCache.OverrideDirectoryForTests = null;
		OpponentDeckCache.ResetCacheForTests();
		PlayerIdentity.OverrideDirectoryForTests = null;
		PlayerIdentity.ResetForTests();
		if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
		if (config != null) UnityEngine.Object.DestroyImmediate(config);
	}

	private static void ResetNewSeams()
	{
		OpponentDeckCache.RunNumberOverrideForTests = null;
		SetStaticField(typeof(OpponentDeckCache), "GetJsonOverrideForTests", null);
		SetStaticField(typeof(OpponentDeckCache), "BattleCountOverrideForTests", null);
	}

	private static void SetStaticField(Type type, string name, object value)
	{
		FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Static);
		if (field != null) field.SetValue(null, value);
	}

	private static int GetConfigInt(string fieldName, int missingValue)
	{
		OpponentMatchingConfigSO cfg = OpponentMatchingConfigSO.Me;
		Assert.IsNotNull(cfg, "OpponentMatchingConfig asset must load from Resources");
		FieldInfo field = typeof(OpponentMatchingConfigSO).GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
		if (field == null) return missingValue;
		return (int)field.GetValue(cfg);
	}

	private static FieldInfo RequireCacheField(string name)
	{
		FieldInfo field = typeof(OpponentDeckCache).GetField(name, BindingFlags.Public | BindingFlags.Static);
		Assert.IsNotNull(field, "OpponentDeckCache test seam missing: " + name);
		return field;
	}

	private static OpponentDeckEntry MakeDeck(int deckId, int sessionNum, int rating = 1000)
	{
		return new OpponentDeckEntry
		{
			deckId = deckId,
			sessionNum = sessionNum,
			username = "ghost" + deckId,
			cardTypeIDs = new List<string> { "card_" + deckId, "relic_" + deckId },
			hpMax = 30,
			rating = rating
		};
	}

	private static void MergeDecks(List<OpponentDeckEntry> decks, int playerRating = 1000, List<int> flaggedIds = null)
	{
		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = decks,
			playerRating = playerRating,
			flaggedDeckIds = flaggedIds
		});
	}

	private List<int> ReadDiskUsedIds()
	{
		string raw = File.ReadAllText(Path.Combine(tempDir, "opponent_cache.json"));
		UsedIdsView view = JsonUtility.FromJson<UsedIdsView>(raw);
		return view != null && view.usedDeckIds != null ? new List<int>(view.usedDeckIds) : new List<int>();
	}

	[Test]
	public void ConfigAsset_WiresSupplyDefaults()
	{
		Assert.AreEqual(160, GetConfigInt("supplyMmrSpread", -1), "supplyMmrSpread asset value");
		Assert.AreEqual(6, GetConfigInt("supplyPrefetchPerSession", -1), "supplyPrefetchPerSession asset value");
		Assert.AreEqual(8, GetConfigInt("supplyTargetedPerSession", -1), "supplyTargetedPerSession asset value");
		Assert.AreEqual(12, GetConfigInt("supplyMaxUnusedPerBand", -1), "supplyMaxUnusedPerBand asset value");
	}

	[Test]
	public void MergeResponse_CapsUnusedPerBand_EvictsOldestUnusedKeepingNewest()
	{
		int cap = GetConfigInt("supplyMaxUnusedPerBand", -1);
		Assert.AreEqual(12, cap, "band cap config must be present and set to 12");

		var batch = new List<OpponentDeckEntry>();
		for (int i = 0; i < 20; i++) batch.Add(MakeDeck(101 + i, 3));
		MergeDecks(batch);

		List<OpponentDeckEntry> peeked = OpponentDeckCache.PeekCandidates(3, 50);
		Assert.AreEqual(12, peeked.Count, "per-band unused stock is capped on merge");
		var keptIds = new List<int>();
		foreach (OpponentDeckEntry e in peeked) keptIds.Add(e.deckId);
		for (int id = 101; id <= 108; id++)
		{
			Assert.IsFalse(keptIds.Contains(id), "oldest unused deck " + id + " should have been evicted");
			Assert.IsNull(OpponentDeckCache.FindEntry(id), "evicted deck " + id + " removed from cache entries");
		}
		for (int id = 109; id <= 120; id++)
		{
			Assert.IsTrue(keptIds.Contains(id), "newest unused deck " + id + " must be kept");
		}
	}

	[Test]
	public void MergeResponse_PruningKeepsUsedAndOtherBands_AndCleansStaleUsedIdsOnDisk()
	{
		var initial = new List<OpponentDeckEntry>();
		for (int id = 201; id <= 210; id++) initial.Add(MakeDeck(id, 3));
		for (int id = 301; id <= 305; id++) initial.Add(MakeDeck(id, 4));
		MergeDecks(initial);

		// Flag-purge removes a deck from cache.decks while its usedDeckIds entry stays behind.
		MergeDecks(new List<OpponentDeckEntry> { MakeDeck(250, 3) });
		OpponentDeckEntry takenForPurge = null;
		var takenIds = new List<int>();
		for (int i = 0; i < 4; i++)
		{
			OpponentDeckEntry t = OpponentDeckCache.TakeCandidate(3);
			takenIds.Add(t.deckId);
			if (i == 0) takenForPurge = t;
		}
		MergeDecks(new List<OpponentDeckEntry>(), 1000, new List<int> { takenForPurge.deckId });
		Assert.IsNull(OpponentDeckCache.FindEntry(takenForPurge.deckId), "flagged deck removed from cache");
		Assert.IsTrue(ReadDiskUsedIds().Contains(takenForPurge.deckId), "precondition: stale usedDeckId exists before next merge");

		var more = new List<OpponentDeckEntry>();
		for (int id = 211; id <= 230; id++) more.Add(MakeDeck(id, 3));
		MergeDecks(more);

		Assert.AreEqual(12, OpponentDeckCache.PeekCandidates(3, 50).Count, "unused count capped in band 3");
		Assert.AreEqual(5, OpponentDeckCache.PeekCandidates(4, 50).Count, "band 4 stock untouched");
		foreach (int tid in takenIds)
		{
			if (tid == takenForPurge.deckId) continue;
			Assert.IsNotNull(OpponentDeckCache.FindEntry(tid),
				"used deck " + tid + " stays available for Current-refill lookups (FindEntry)");
		}
		List<int> diskUsed = ReadDiskUsedIds();
		Assert.IsFalse(diskUsed.Contains(takenForPurge.deckId), "usedDeckIds drops ids no longer in cache.decks");
		foreach (int id in diskUsed)
		{
			Assert.IsNotNull(OpponentDeckCache.FindEntry(id), "every usedDeckIds entry resolves to a cached deck");
		}
	}

	[Test]
	public void OnRunStarted_AfterPerRunDedupReset_CapsAccumulatedUnusedPerBand()
	{
		config.enabled = false; // keep OnRunStarted's general prefetch offline
		for (int id = 501; id <= 525; id++) OpponentDeckCache.InjectForTests(MakeDeck(id, 2));
		for (int i = 0; i < 8; i++) OpponentDeckCache.TakeCandidate(2);
		Assert.AreEqual(17, OpponentDeckCache.PeekCandidates(2, 50).Count, "precondition: 17 unused before run rollover");

		OpponentDeckCache.OnRunStarted();

		Assert.AreEqual(12, OpponentDeckCache.PeekCandidates(2, 50).Count,
			"run rollover clears dedup and prunes back to the per-band cap instead of accumulating stale stock");
	}

	[Test]
	public void EnsureStockForSession_TargetedFetchFiresDuringRunStartPrefetch_WithBattleTargetWindow()
	{
		FieldInfo getSeam = RequireCacheField("GetJsonOverrideForTests");
		FieldInfo battleCountSeam = RequireCacheField("BattleCountOverrideForTests");
		battleCountSeam.SetValue(null, (Func<int>)(() => 10));
		OpponentDeckCache.RunNumberOverrideForTests = () => 0; // authored curve, no FTUE offset

		var gets = new List<RecordedGet>();
		getSeam.SetValue(null, (Func<string, string, Action<string>, Action<string, long>, bool>)((path, query, onOk, onFail) =>
		{
			gets.Add(new RecordedGet { path = path, query = query, onOk = onOk, onFail = onFail });
			return true; // hold every request in-flight
		}));

		MergeDecks(new List<OpponentDeckEntry>(), 1000); // establishes cached playerRating = 1000
		for (int id = 601; id <= 605; id++) OpponentDeckCache.InjectForTests(MakeDeck(id, 4));
		OpponentDeckCache.OnRunStarted(); // kicks run-start prefetch; band 4 already has >=3 unused

		Assert.AreEqual(1, gets.Count, "run-start prefetch fires once");
		StringAssert.Contains("perSession=6", gets[0].query, "run-start prefetch widened to 6 per band");

		OpponentDeckCache.EnsureStockForSession(4);

		Assert.AreEqual(2, gets.Count,
			"shop-entry targeted fetch must fire even while run-start prefetch is still in flight and stock is not low");
		Assert.AreEqual("/api/decks/opponents", gets[1].path);

		OpponentMatchingConfigSO cfg = OpponentMatchingConfigSO.Me;
		int expectedTarget = OpponentStrengthPlanner.TargetRating(1000, 4, 10, cfg);
		int radius = Mathf.Max(0, cfg.bandRelaxation);
		string q = gets[1].query;
		StringAssert.Contains("perSession=8", q, "targeted fetch requests 8 per band");
		StringAssert.Contains("targetRating=" + expectedTarget, q, "targetRating matches the select slate formula");
		StringAssert.Contains("battleIndex=4", q);
		StringAssert.Contains("mmrSpread=160", q);
		StringAssert.Contains("depthStepPerBand=" + cfg.depthStepPerBand, q);
		StringAssert.Contains("minSession=" + Mathf.Max(0, 4 - radius), q);
		StringAssert.Contains("maxSession=" + Mathf.Min(30, Mathf.Min(OpponentDeckCache.PrefetchMaxSession, 4 + radius)), q);
		StringAssert.Contains("playerId=" + PlayerIdentity.PlayerId, q);
	}

	[Test]
	public void EnsureStockForSession_TargetedFetchSingleFlight_AndMergesWithoutBreakingPrefetch()
	{
		FieldInfo getSeam = RequireCacheField("GetJsonOverrideForTests");
		FieldInfo battleCountSeam = RequireCacheField("BattleCountOverrideForTests");
		battleCountSeam.SetValue(null, (Func<int>)(() => 10));
		OpponentDeckCache.RunNumberOverrideForTests = () => 0;

		var gets = new List<RecordedGet>();
		getSeam.SetValue(null, (Func<string, string, Action<string>, Action<string, long>, bool>)((path, query, onOk, onFail) =>
		{
			gets.Add(new RecordedGet { path = path, query = query, onOk = onOk, onFail = onFail });
			return true;
		}));

		MergeDecks(new List<OpponentDeckEntry>(), 1000);
		for (int id = 701; id <= 705; id++) OpponentDeckCache.InjectForTests(MakeDeck(id, 2));
		OpponentDeckCache.OnRunStarted();
		Assert.AreEqual(1, gets.Count);

		OpponentDeckCache.EnsureStockForSession(2);
		Assert.AreEqual(2, gets.Count, "targeted fetch #1 fired");

		// Re-entering the shop check while the targeted response is still pending must not pile on requests.
		OpponentDeckCache.EnsureStockForSession(2);
		Assert.AreEqual(2, gets.Count, "targeted fetch is single-flight");

		// Targeted response arrives first: new decks merge and refresh playerRating; prefetch still in flight.
		var targetedDecks = new List<OpponentDeckEntry>();
		for (int id = 720; id <= 727; id++) targetedDecks.Add(MakeDeck(id, 2, 1050));
		gets[1].onOk(JsonUtility.ToJson(new OpponentDecksResponse { decks = targetedDecks, playerRating = 1015 }));

		Assert.AreEqual(1015, OpponentDeckCache.PlayerRating, "targeted merge refreshes cached playerRating");
		List<OpponentDeckEntry> afterTargeted = OpponentDeckCache.PeekCandidates(2, 50);
		Assert.IsTrue(afterTargeted.Exists(d => d.deckId == 720 && d.rating == 1050), "targeted decks merged into cache");

		// Run-start prefetch finishes later: its decks also merge, targeted decks are not clobbered.
		gets[0].onOk(JsonUtility.ToJson(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry> { MakeDeck(750, 2, 980), MakeDeck(751, 1, 990) },
			playerRating = 1015
		}));
		Assert.IsNotNull(OpponentDeckCache.FindEntry(720), "targeted deck still present after prefetch merge");
		Assert.IsNotNull(OpponentDeckCache.FindEntry(750), "run-start prefetch deck merged after targeted fetch");
	}

	[Test]
	public void EnsureStockForSession_TargetedFetchRespectsMasterSwitchesMaxSessionAndFtueCurve()
	{
		FieldInfo getSeam = RequireCacheField("GetJsonOverrideForTests");
		FieldInfo battleCountSeam = RequireCacheField("BattleCountOverrideForTests");
		battleCountSeam.SetValue(null, (Func<int>)(() => 10));
		OpponentDeckCache.RunNumberOverrideForTests = () => 0;

		var gets = new List<RecordedGet>();
		getSeam.SetValue(null, (Func<string, string, Action<string>, Action<string, long>, bool>)((path, query, onOk, onFail) =>
		{
			gets.Add(new RecordedGet { path = path, query = query, onOk = onOk, onFail = onFail });
			// Complete immediately so single-flight clears for the next check.
			onOk(JsonUtility.ToJson(new OpponentDecksResponse { decks = new List<OpponentDeckEntry>(), playerRating = 1000 }));
			return true;
		}));

		config.enabled = false;
		OpponentDeckCache.EnsureStockForSession(2);
		Assert.AreEqual(0, gets.Count, "master switch off: no targeted fetch");

		config.enabled = true;
		config.fetchOpponentDecks = false;
		OpponentDeckCache.EnsureStockForSession(2);
		Assert.AreEqual(0, gets.Count, "fetchOpponentDecks off: no targeted fetch");

		config.fetchOpponentDecks = true;
		OpponentDeckCache.OnRunStarted(3); // run reaches only bands 0..3; the general prefetch adds 1 GET
		gets.Clear();
		OpponentDeckCache.EnsureStockForSession(8);
		Assert.AreEqual(0, gets.Count, "session beyond prefetchMaxSession does not trigger targeted fetch");

		// FTUE run: target follows TargetRatingForRun and window uses ftueBandRelaxation (99).
		OpponentDeckCache.RunNumberOverrideForTests = () => 1;
		OpponentDeckCache.EnsureStockForSession(2);
		List<RecordedGet> targetedGets = gets.FindAll(g => g.query.Contains("targetRating="));
		Assert.AreEqual(1, targetedGets.Count,
			"FTUE battle triggers exactly one targeted fetch (independent of any concurrent low-stock general refill)");
		OpponentMatchingConfigSO cfg = OpponentMatchingConfigSO.Me;
		int expectedFtueTarget = OpponentStrengthPlanner.TargetRatingForRun(1000, 1, 2, 10, cfg);
		StringAssert.Contains("targetRating=" + expectedFtueTarget, targetedGets[0].query, "FTUE target curve used when runNumber > 0");
		StringAssert.Contains("minSession=0", targetedGets[0].query, "FTUE weakest widens lower band bound to 0");
		StringAssert.Contains("maxSession=3", targetedGets[0].query, "FTUE upper band clamped to run's prefetchMaxSession");
	}
}
