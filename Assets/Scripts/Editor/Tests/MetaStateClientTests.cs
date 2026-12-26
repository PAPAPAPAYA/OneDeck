using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;

/// <summary>
/// E5 (plan C's client half): the meta state's wire format, the monotonic merge and the local
/// mirror. The parse fixtures use the server's EXACT response shape (`meta` is a JSON object, which
/// JsonUtility cannot map - hence the hand-rolled reader).
/// </summary>
public class MetaStateClientTests
{
	private string mirrorPath;

	[TearDown]
	public void TearDown()
	{
		if (mirrorPath != null && File.Exists(mirrorPath)) File.Delete(mirrorPath);
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
	}

	[Test]
	public void ParseState_ReadsTheServerResponseShape()
	{
		const string json = "{\"playerId\":\"p1\",\"xp\":12.5,\"picksGranted\":3,\"legacyMigrated\":true,"
			+ "\"concludedRuns\":7,\"meta\":{\"hp\":2,\"funds\":1},\"unlocks\":[\"CARD_A\",\"CARD_B\"],"
			+ "\"fixedUnlocks\":[\"fixed_g1_directed_packs\",\"fixed_g4_slots\"]}";
		var state = MetaStateJson.ParseState(json);
		Assert.AreEqual(12.5, state.xp, 0.001);
		Assert.AreEqual(3, state.picksGranted);
		Assert.IsTrue(state.legacyMigrated);
		Assert.AreEqual(7, state.concludedRuns);
		Assert.AreEqual(2, state.meta["hp"]);
		Assert.AreEqual(1, state.meta["funds"]);
		CollectionAssert.AreEqual(new[] { "CARD_A", "CARD_B" }, state.unlocks);
		CollectionAssert.AreEqual(new[] { "fixed_g1_directed_packs", "fixed_g4_slots" }, state.fixedUnlocks);
	}

	[Test]
	public void ParseState_OnlyReadsTopLevelMembers()
	{
		// A nested key with the same name must not shadow the top-level one.
		const string json = "{\"meta\":{\"xp\":2},\"xp\":5,\"unlocks\":[]}";
		var state = MetaStateJson.ParseState(json);
		Assert.AreEqual(5, state.xp, 0.001);
	}

	[Test]
	public void ParseState_ToleratesEmptyAndMalformedBodies()
	{
		Assert.AreEqual(0, MetaStateJson.ParseState(null).unlocks.Count);
		Assert.AreEqual(0, MetaStateJson.ParseState("").picksGranted);
		Assert.AreEqual(0, MetaStateJson.ParseState("{\"xp\":\"oops\"}").picksGranted);
		Assert.AreEqual(0, MetaStateJson.ParseState("{not json}").picksGranted);
		// Fixed unlock plan: missing concludedRuns/fixedUnlocks default to 0 / empty (old server body).
		Assert.AreEqual(0, MetaStateJson.ParseState("{}").concludedRuns);
		Assert.AreEqual(0, MetaStateJson.ParseState("{}").fixedUnlocks.Count);
	}

	[Test]
	public void CommitPayload_RoundTripsThroughTheReader()
	{
		var meta = new Dictionary<string, int> { { "hp", 2 }, { "refresh", 1 } };
		string json = MetaStateJson.BuildCommitPayload("player-1", "end-11-6", 42.25, 5,
			7, new[] { "CARD_A", "CARD_B" }, new[] { "fixed_g1_directed_packs" }, meta, "1.0.0", "pack");
		var state = MetaStateJson.ParseState(json);
		Assert.AreEqual(42.25, state.xp, 0.001);
		Assert.AreEqual(5, state.picksGranted);
		Assert.AreEqual(7, state.concludedRuns);
		CollectionAssert.AreEquivalent(new[] { "CARD_A", "CARD_B" }, state.unlocks);
		CollectionAssert.AreEquivalent(new[] { "fixed_g1_directed_packs" }, state.fixedUnlocks);
		Assert.AreEqual(2, state.meta["hp"]);
		Assert.AreEqual(1, state.meta["refresh"]);
		StringAssert.Contains("\"openId\":\"end-11-6\"", json);
		StringAssert.Contains("\"source\":\"pack\"", json);
	}

	[Test]
	public void CommitPayload_EscapesQuotesAndBackslashes()
	{
		var meta = new Dictionary<string, int> { { "we\"ird\\key", 1 } };
		string json = MetaStateJson.BuildCommitPayload("p\"1", "o\\1", 0, 0,
			0, new[] { "A\"B" }, new string[0], meta, "1", "pack");
		var state = MetaStateJson.ParseState(json);
		CollectionAssert.AreEqual(new[] { "A\"B" }, state.unlocks);
		Assert.AreEqual(1, state.meta["we\"ird\\key"]);
	}

	[Test]
	public void Merge_IsMonotonic_AndUnionsUnlocks()
	{
		var local = new MetaProgress { careerXp = 10f, picksGranted = 2 };
		local.owned.Add("LOCAL");
		local.AddMetaTier("hp");

		var server = new MetaStateJson.State { xp = 4, picksGranted = 1 };
		server.unlocks.AddRange(new[] { "LOCAL", "REMOTE" });
		server.meta["hp"] = 0;
		server.meta["funds"] = 2;

		Assert.IsTrue(MetaStateClient.Merge(server, local));
		Assert.AreEqual(10f, local.careerXp, 0.001f, "a lower server xp never rolls the local mirror back");
		Assert.AreEqual(2, local.picksGranted);
		CollectionAssert.AreEquivalent(new[] { "LOCAL", "REMOTE" }, local.owned);
		Assert.AreEqual(1, local.MetaTier("hp"), "tiers keep the max");
		Assert.AreEqual(2, local.MetaTier("funds"));

		Assert.IsFalse(MetaStateClient.Merge(server, local), "merging the same state twice changes nothing");
	}

	[Test]
	public void Merge_PullsForward_WhenTheServerIsAhead()
	{
		var local = new MetaProgress { careerXp = 1f, picksGranted = 0 };
		var server = new MetaStateJson.State { xp = 9, picksGranted = 4 };
		server.meta["xp"] = 1;
		Assert.IsTrue(MetaStateClient.Merge(server, local));
		Assert.AreEqual(9f, local.careerXp, 0.001f);
		Assert.AreEqual(4, local.picksGranted);
		Assert.AreEqual(1, local.MetaTier("xp"));
	}

	[Test]
	public void Merge_FixedUnlocksAreASeparateMonotonicAxis()
	{
		var local = new MetaProgress();
		local.fixedUnlocks.Add(MetaFixedUnlockCatalog.All[0].Id);

		var server = new MetaStateJson.State { xp = 0, picksGranted = 0, concludedRuns = 9 };
		server.fixedUnlocks.AddRange(new[] { MetaFixedUnlockCatalog.All[1].Id, "unknown_future_key", MetaFixedUnlockCatalog.All[0].Id });

		Assert.IsTrue(MetaStateClient.Merge(server, local));
		Assert.AreEqual(9, local.concludedRuns, "G takes the server max");
		CollectionAssert.AreEquivalent(
			new[] { MetaFixedUnlockCatalog.All[0].Id, MetaFixedUnlockCatalog.All[1].Id },
			local.fixedUnlocks, "known ids union, unknown ids are dropped");
		Assert.AreEqual(0, local.owned.Count, "fixed unlock ids never leak into owned / the compendium");

		// Lower server values never regress; re-merging the same state changes nothing.
		var older = new MetaStateJson.State { concludedRuns = 3 };
		older.fixedUnlocks.Add(MetaFixedUnlockCatalog.All[0].Id);
		Assert.IsFalse(MetaStateClient.Merge(older, local));
		Assert.AreEqual(9, local.concludedRuns);
	}

	[Test]
	public void Mirror_RoundTripsThroughDisk()
	{
		mirrorPath = Path.Combine(Path.GetTempPath(), "onedeck_meta_" + System.Guid.NewGuid().ToString("N") + ".json");
		MetaProgressStore.OverrideFilePathForTests = mirrorPath;
		var progress = new MetaProgress { careerXp = 7.5f, picksGranted = 2 };
		progress.owned.Add("CARD_A");
		progress.AddMetaTier("hp");
		progress.AddMetaTier("hp");
		progress.concludedRuns = 9;
		progress.fixedUnlocks.Add(MetaFixedUnlockCatalog.All[0].Id);
		MetaProgressStore.Replace(progress);
		MetaProgressStore.Save();
		Assert.IsTrue(File.Exists(mirrorPath));

		// Re-arming the override drops the cache, so this reads the file back.
		MetaProgressStore.OverrideFilePathForTests = mirrorPath;
		var loaded = MetaProgressStore.Current;
		Assert.AreEqual(7.5f, loaded.careerXp, 0.001f);
		Assert.AreEqual(2, loaded.picksGranted);
		CollectionAssert.Contains(loaded.owned, "CARD_A");
		Assert.AreEqual(2, loaded.MetaTier("hp"));
		Assert.AreEqual(9, loaded.concludedRuns, "G survives the restart");
		CollectionAssert.Contains(loaded.fixedUnlocks, MetaFixedUnlockCatalog.All[0].Id);
	}

	[Test]
	public void Mirror_MissingFileIsEmptyProgress()
	{
		mirrorPath = Path.Combine(Path.GetTempPath(), "onedeck_meta_missing_" + System.Guid.NewGuid().ToString("N") + ".json");
		MetaProgressStore.OverrideFilePathForTests = mirrorPath;
		var loaded = MetaProgressStore.Current;
		Assert.AreEqual(0f, loaded.careerXp, 0.001f);
		Assert.AreEqual(0, loaded.owned.Count);
	}

	[Test]
	public void Mirror_PreSchemaFileIsWipedWhole()
	{
		mirrorPath = Path.Combine(Path.GetTempPath(), "onedeck_meta_preschema_" + System.Guid.NewGuid().ToString("N") + ".json");
		MetaProgressStore.OverrideFilePathForTests = mirrorPath;
		// A pre-plan mirror has no schema marker: the user ruling wipes it whole (no xp migration).
		File.WriteAllText(mirrorPath, "{\"careerXp\":120.5,\"picksGranted\":28,"
			+ "\"owned\":[\"CARD_A\"],\"metaKeys\":[\"hp\"],\"metaTiers\":[2]}");
		var loaded = MetaProgressStore.Current;
		Assert.AreEqual(0f, loaded.careerXp, "pre-schema xp is NOT migrated");
		Assert.AreEqual(0, loaded.picksGranted);
		Assert.AreEqual(0, loaded.owned.Count);
		Assert.AreEqual(0, loaded.concludedRuns);
		Assert.AreEqual(0, loaded.fixedUnlocks.Count);
	}

	[Test]
	public void Mirror_DropsUnknownFixedIds_AndNegativeCounts()
	{
		mirrorPath = Path.Combine(Path.GetTempPath(), "onedeck_meta_fixed_" + System.Guid.NewGuid().ToString("N") + ".json");
		MetaProgressStore.OverrideFilePathForTests = mirrorPath;
		File.WriteAllText(mirrorPath, "{\"schema\":1,\"careerXp\":1,\"picksGranted\":0,"
			+ "\"concludedRuns\":-5,\"fixedUnlocks\":[\"fixed_g1_directed_packs\",\"not_a_real_key\"]}");
		var loaded = MetaProgressStore.Current;
		Assert.AreEqual(0, loaded.concludedRuns, "a negative count clamps to 0");
		CollectionAssert.AreEqual(new[] { MetaFixedUnlockCatalog.All[0].Id }, new List<string>(loaded.fixedUnlocks),
			"unknown catalog ids are dropped at load");
	}

	[Test]
	public void MetaCommit_UsesTheDedicatedEndpoint()
	{
		Assert.AreEqual("/api/meta/commit", UploadOutbox.EndpointFor(NetUploadKind.MetaCommit));
	}
}
