using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

/// <summary>
/// Environment isolation EditMode tests: per-BaseUrl player identity, 401 unknown_player
/// classification, outbox replay, and per-environment opponent cache files.
/// </summary>
public class EnvironmentIsolationTests
{
	private string tempDir;
	private ServerConfig config;

	[SetUp]
	public void SetUp()
	{
		tempDir = Path.Combine(Path.GetTempPath(), "onedeck_env_iso_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
		config = ScriptableObject.CreateInstance<ServerConfig>();
		config.enabled = true;
		ServerConfig.Active = config;

		PlayerIdentity.OverrideDirectoryForTests = tempDir;
		PlayerIdentity.ResetForTests();
		OpponentDeckCache.OverrideDirectoryForTests = tempDir;
		OpponentDeckCache.ResetCacheForTests();
		UploadOutbox.OverrideFilePathForTests = Path.Combine(tempDir, "outbox.json");
		UploadOutbox.ResetCacheForTests();
		UploadOutbox.SendOverrideForTests = null;
		DeckNetworkClient.RequestOverrideForTests = null;
	}

	[TearDown]
	public void TearDown()
	{
		DeckNetworkClient.RequestOverrideForTests = null;
		UploadOutbox.SendOverrideForTests = null;
		UploadOutbox.DiscardAll();
		UploadOutbox.OverrideFilePathForTests = null;
		UploadOutbox.ResetCacheForTests();
		OpponentDeckCache.OverrideDirectoryForTests = null;
		OpponentDeckCache.ResetCacheForTests();
		PlayerIdentity.OverrideDirectoryForTests = null;
		PlayerIdentity.ResetForTests();
		ServerConfig.Active = null;
		if (config != null) UnityEngine.Object.DestroyImmediate(config);
		GameObject host = GameObject.Find("EnvIsoNetHost");
		if (host != null) UnityEngine.Object.DestroyImmediate(host);
		if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
	}

	private void WriteIdentityFile(string json)
	{
		File.WriteAllText(Path.Combine(tempDir, "player_identity.json"), json, new UTF8Encoding(false));
		PlayerIdentity.ResetForTests();
	}

	private static OpponentDeckEntry MakeDeck(int deckId, int sessionNum)
	{
		return new OpponentDeckEntry
		{
			deckId = deckId,
			sessionNum = sessionNum,
			username = "ghost" + deckId,
			cardTypeIDs = new List<string> { "card_" + deckId },
			hpMax = 25
		};
	}

	[Test]
	public void Identity_CoexistsPerEnvironment_AndSwitchesWithoutReset()
	{
		string localUrl = config.BaseUrl;
		config.environment = ServerEnvironment.Production;
		string prodUrl = config.BaseUrl;
		config.environment = ServerEnvironment.Local;
		WriteIdentityFile("{\"identities\":[{\"baseUrl\":\"" + localUrl + "\",\"playerId\":\"pid-local\",\"username\":\"loc\"},"
			+ "{\"baseUrl\":\"" + prodUrl + "\",\"playerId\":\"pid-prod\",\"username\":\"prod\"}]}");

		Assert.IsTrue(PlayerIdentity.HasIdentity);
		Assert.AreEqual("pid-local", PlayerIdentity.PlayerId);
		Assert.AreEqual("loc", PlayerIdentity.Username);

		config.environment = ServerEnvironment.Production;
		Assert.IsTrue(PlayerIdentity.HasIdentity);
		Assert.AreEqual("pid-prod", PlayerIdentity.PlayerId);
		Assert.AreEqual("prod", PlayerIdentity.Username);

		config.environment = ServerEnvironment.Local;
		Assert.AreEqual("pid-local", PlayerIdentity.PlayerId);
		string raw = File.ReadAllText(Path.Combine(tempDir, "player_identity.json"));
		StringAssert.Contains("pid-local", raw);
		StringAssert.Contains("pid-prod", raw);
	}

	[Test]
	public void Identity_LegacyFlatFile_InvalidatedOnlyForOneEnvironment()
	{
		WriteIdentityFile("{\"playerId\":\"pid-legacy\",\"username\":\"legacyuser\"}");
		int raised = 0;
		Action handler = () => raised++;
		PlayerIdentity.RegistrationInputNeeded += handler;
		try
		{
			Assert.IsTrue(PlayerIdentity.HasIdentity);
			Assert.AreEqual("pid-legacy", PlayerIdentity.PlayerId);

			LogAssert.Expect(LogType.Warning, new Regex("\\[DeckNetworkClient\\] HTTP 401 unknown_player.*pid-legacy"));
			string error = DeckNetworkClient.ResolveFailureError(401, "{\"error\":\"unknown_player\"}",
				"HTTP/1.1 401 Unauthorized", "pid-legacy");
			Assert.AreEqual(DeckNetworkClient.UnknownPlayerError, error);
			Assert.IsFalse(PlayerIdentity.HasIdentity, "Local binding of the legacy identity is invalidated");
			Assert.AreEqual(1, raised, "RegistrationInputNeeded fires once");

			LogAssert.Expect(LogType.Warning, new Regex("\\[DeckNetworkClient\\] HTTP 401 unknown_player.*pid-legacy"));
			DeckNetworkClient.ResolveFailureError(401, "{\"error\":\"unknown_player\"}",
				"HTTP/1.1 401 Unauthorized", "pid-legacy");
			Assert.AreEqual(1, raised, "repeated 401 for the same invalidated identity does not re-raise");

			config.environment = ServerEnvironment.Production;
			Assert.IsTrue(PlayerIdentity.HasIdentity, "the other environment still reads the legacy identity");
			Assert.AreEqual("pid-legacy", PlayerIdentity.PlayerId);
			PlayerIdentity.RaiseRegistrationInputNeededIfNeeded();
			Assert.AreEqual(1, raised, "no registration prompt when the current environment is valid");

			string raw = File.ReadAllText(Path.Combine(tempDir, "player_identity.json"));
			StringAssert.Contains("\"playerId\":\"pid-legacy\"", raw, "the legacy source is never deleted");
		}
		finally
		{
			PlayerIdentity.RegistrationInputNeeded -= handler;
		}
	}

	[Test]
	public void Identity_InvalidateCurrentEnvironment_RemovesOnlyThatEnvironmentEntry()
	{
		string localUrl = config.BaseUrl;
		config.environment = ServerEnvironment.Production;
		string prodUrl = config.BaseUrl;
		config.environment = ServerEnvironment.Local;
		WriteIdentityFile("{\"identities\":[{\"baseUrl\":\"" + localUrl + "\",\"playerId\":\"pid-local\",\"username\":\"loc\"},"
			+ "{\"baseUrl\":\"" + prodUrl + "\",\"playerId\":\"pid-prod\",\"username\":\"prod\"}]}");

		PlayerIdentity.InvalidateCurrentEnvironment();
		Assert.IsFalse(PlayerIdentity.HasIdentity);

		config.environment = ServerEnvironment.Production;
		Assert.IsTrue(PlayerIdentity.HasIdentity);
		Assert.AreEqual("pid-prod", PlayerIdentity.PlayerId);

		config.environment = ServerEnvironment.Local;
		Assert.IsFalse(PlayerIdentity.HasIdentity, "the Local entry stays invalidated");
	}

	[Test]
	public void Register_WritesCallingEnvironmentEntry_FiresResumeAndFetches()
	{
		GameObject host = new GameObject("EnvIsoNetHost");
		host.AddComponent<DeckNetworkClient>();
		var requests = new List<string>();
		int availableCount = 0;
		Action onAvailable = () => availableCount++;
		PlayerIdentity.IdentityAvailable += onAvailable;
		try
		{
			DeckNetworkClient.RequestOverrideForTests = (path, payloadOrQuery, isPost, onOk, onFail) =>
			{
				requests.Add((isPost ? "POST " : "GET ") + path + " " + payloadOrQuery);
				if (path == "/api/players/register")
				{
					string id = config.environment == ServerEnvironment.Local ? "pid-reg-local" : "pid-reg-prod";
					onOk("{\"playerId\":\"" + id + "\",\"username\":\"reguser\"}");
				}
				else
				{
					onFail("simulated_offline", 0);
				}
			};

			LogAssert.Expect(LogType.Warning, new Regex("\\[MetaState\\] state fetch failed"));
			bool done = false;
			bool ok = false;
			string message = null;
			PlayerIdentity.Register("reguser", (o, m) => { ok = o; message = m; done = true; });
			Assert.IsTrue(done);
			Assert.IsTrue(ok, message);
			Assert.AreEqual("pid-reg-local", PlayerIdentity.PlayerId);
			Assert.AreEqual(1, availableCount, "IdentityAvailable fires after registration");

			config.environment = ServerEnvironment.Production;
			Assert.IsFalse(PlayerIdentity.HasIdentity, "Production has no identity yet");

			LogAssert.Expect(LogType.Warning, new Regex("\\[MetaState\\] state fetch failed"));
			done = false;
			ok = false;
			message = null;
			PlayerIdentity.Register("produser", (o, m) => { ok = o; message = m; done = true; });
			Assert.IsTrue(done);
			Assert.IsTrue(ok, message);
			Assert.AreEqual("pid-reg-prod", PlayerIdentity.PlayerId);
			Assert.AreEqual(2, availableCount);

			config.environment = ServerEnvironment.Local;
			Assert.AreEqual("pid-reg-local", PlayerIdentity.PlayerId);
			config.environment = ServerEnvironment.Production;
			Assert.AreEqual("pid-reg-prod", PlayerIdentity.PlayerId);

			Assert.IsTrue(requests.Exists(r => r.StartsWith("GET /api/decks/opponents")
				&& r.Contains("playerId=pid-reg-local")), "registration resumes opponent prefetch for Local");
			Assert.IsTrue(requests.Exists(r => r.StartsWith("GET /api/meta/state")
				&& r.Contains("playerId=pid-reg-local")), "registration resumes meta state for Local");
			Assert.IsTrue(requests.Exists(r => r.StartsWith("GET /api/decks/opponents")
				&& r.Contains("playerId=pid-reg-prod")), "registration resumes opponent prefetch for Production");
			Assert.IsTrue(requests.Exists(r => r.StartsWith("GET /api/meta/state")
				&& r.Contains("playerId=pid-reg-prod")), "registration resumes meta state for Production");
		}
		finally
		{
			PlayerIdentity.IdentityAvailable -= onAvailable;
		}
	}

	[Test]
	public void UnknownPlayer401_StalePlayerId_DoesNotInvalidateCurrentIdentity()
	{
		string localUrl = config.BaseUrl;
		WriteIdentityFile("{\"identities\":[{\"baseUrl\":\"" + localUrl + "\",\"playerId\":\"pid-current\",\"username\":\"cur\"}]}");
		int raised = 0;
		Action handler = () => raised++;
		PlayerIdentity.RegistrationInputNeeded += handler;
		try
		{
			LogAssert.Expect(LogType.Warning, new Regex("\\[DeckNetworkClient\\] HTTP 401 unknown_player"));
			string error = DeckNetworkClient.ResolveFailureError(401, "{\"error\":\"unknown_player\"}",
				"HTTP/1.1 401 Unauthorized", "pid-old");
			Assert.AreEqual(DeckNetworkClient.UnknownPlayerError, error, "error name is still reported for old payloads");
			Assert.AreEqual("pid-current", PlayerIdentity.PlayerId, "a stale playerId must not invalidate the current identity");
			Assert.AreEqual(0, raised);

			string other = DeckNetworkClient.ResolveFailureError(401, "{\"error\":\"other_error\"}",
				"HTTP/1.1 401 Unauthorized", "pid-current");
			Assert.AreNotEqual(DeckNetworkClient.UnknownPlayerError, other);
			Assert.AreEqual("pid-current", PlayerIdentity.PlayerId);
		}
		finally
		{
			PlayerIdentity.RegistrationInputNeeded -= handler;
		}
	}

	[Test]
	public void DeckNetworkClient_ClassifiesUnknownPlayerAndRewritesTopLevelPlayerIdOnly()
	{
		Assert.IsTrue(DeckNetworkClient.IsUnknownPlayerResponse("{\"error\":\"unknown_player\"}"));
		Assert.IsFalse(DeckNetworkClient.IsUnknownPlayerResponse("{\"error\":\"own_deck\"}"));
		Assert.IsFalse(DeckNetworkClient.IsUnknownPlayerResponse(string.Empty));
		Assert.AreEqual("top", DeckNetworkClient.ExtractPlayerIdFromQuery("a=1&playerId=top&b=2"));
		Assert.IsNull(DeckNetworkClient.ExtractPlayerIdFromQuery("a=1&b=2"));

		string payload = "{\"run\":{\"playerId\":\"nested\"},\"playerId\":\"old\",\"runId\":\"r-1\"}";
		Assert.AreEqual("old", DeckNetworkClient.ExtractPlayerIdFromJson(payload));
		string rewritten = DeckNetworkClient.RewritePlayerIdInJson(payload, "new\"id");
		StringAssert.Contains("\"run\":{\"playerId\":\"nested\"}", rewritten, "nested playerId stays untouched");
		StringAssert.Contains("\"playerId\":\"new\\\"id\"", rewritten);
		StringAssert.Contains("\"runId\":\"r-1\"", rewritten);
		Assert.AreEqual("new\"id", DeckNetworkClient.ExtractPlayerIdFromJson(rewritten));
	}

	[Test]
	public void Cache_LocalAndProduction_AreIsolated()
	{
		WriteIdentityFile("{\"playerId\":\"pid-cache\",\"username\":\"cacheuser\"}");
		OpponentDeckCache.InjectForTests(MakeDeck(11, 3));
		OpponentDeckCache.RecordEnemySource(OpponentDeckCache.SourceServer);
		Assert.AreEqual(1, OpponentDeckCache.SourceCounters.server);
		string localCachePath = OpponentDeckCache.CurrentCacheFilePath;
		string localCountersPath = OpponentDeckCache.CurrentCountersFilePath;
		Assert.IsTrue(File.Exists(localCachePath));
		Assert.IsTrue(File.Exists(localCountersPath));

		config.environment = ServerEnvironment.Production;
		string prodCachePath = OpponentDeckCache.CurrentCacheFilePath;
		string prodCountersPath = OpponentDeckCache.CurrentCountersFilePath;
		Assert.AreNotEqual(localCachePath, prodCachePath);
		Assert.AreNotEqual(localCountersPath, prodCountersPath);

		Assert.IsNull(OpponentDeckCache.FindEntry(11), "Production must not read the Local cache");
		Assert.AreEqual(0, OpponentDeckCache.SourceCounters.server, "Production counters start empty");
		OpponentDeckCache.InjectForTests(MakeDeck(22, 3));
		OpponentDeckCache.RecordEnemySource(OpponentDeckCache.SourcePool);
		Assert.IsNull(OpponentDeckCache.FindEntry(11));
		Assert.IsNotNull(OpponentDeckCache.FindEntry(22));
		Assert.AreEqual(1, OpponentDeckCache.SourceCounters.pool);

		config.environment = ServerEnvironment.Local;
		Assert.IsNotNull(OpponentDeckCache.FindEntry(11), "Local cache survives a Production write");
		Assert.IsNull(OpponentDeckCache.FindEntry(22), "Production entry must not leak into Local");
		Assert.AreEqual(1, OpponentDeckCache.SourceCounters.server);
		Assert.AreEqual(0, OpponentDeckCache.SourceCounters.pool);
	}

	[Test]
	public void Cache_LegacyUnmarkedFiles_AreIgnoredByProduction()
	{
		WriteIdentityFile("{\"playerId\":\"pid-cache\",\"username\":\"cacheuser\"}");
		config.environment = ServerEnvironment.Production;
		File.WriteAllText(Path.Combine(tempDir, "opponent_cache.json"),
			"{\"gameVersion\":\"" + DeckNetworkClient.GameVersion + "\",\"decks\":[{\"deckId\":30,\"sessionNum\":3,\"username\":\"legacyGhost\",\"cardTypeIDs\":[\"wolf\"],\"hpMax\":25}],\"usedDeckIds\":[30],\"playerRating\":1234}");
		File.WriteAllText(Path.Combine(tempDir, "enemy_source_counters.json"),
			"{\"server\":9,\"local\":8,\"pool\":7}");

		LogAssert.Expect(LogType.Warning, new Regex("\\[OpponentDeckCache\\] ignoring legacy unmarked cache"));
		LogAssert.Expect(LogType.Warning, new Regex("\\[OpponentDeckCache\\] ignoring legacy unmarked counters"));

		Assert.IsNull(OpponentDeckCache.FindEntry(30), "unmarked legacy cache must never be used by Production");
		Assert.AreEqual(0, OpponentDeckCache.PlayerRating);
		Assert.AreEqual(0, OpponentDeckCache.SourceCounters.server);
		Assert.AreEqual(0, OpponentDeckCache.SourceCounters.pool);
	}

	[Test]
	public void Cache_BaseUrlMismatchInCurrentFile_IsReset()
	{
		config.environment = ServerEnvironment.Production;
		string prodPath = OpponentDeckCache.CurrentCacheFilePath;
		File.WriteAllText(prodPath,
			"{\"baseUrl\":\"http://127.0.0.1:3000\",\"gameVersion\":\"" + DeckNetworkClient.GameVersion
			+ "\",\"decks\":[{\"deckId\":30,\"sessionNum\":3,\"username\":\"legacyGhost\",\"cardTypeIDs\":[\"wolf\"],\"hpMax\":25}],\"usedDeckIds\":[30],\"playerRating\":1234}");

		Assert.IsNull(OpponentDeckCache.FindEntry(30));
		Assert.AreEqual(0, OpponentDeckCache.PlayerRating);
		StringAssert.DoesNotContain("legacyGhost", File.ReadAllText(prodPath));
		StringAssert.Contains(config.BaseUrl, File.ReadAllText(prodPath));
	}

	[Test]
	public void RegistrationPanel_ShowsActiveEnvironmentLabel()
	{
		Assert.AreEqual("本地服", ServerConfig.DisplayNameFor(ServerEnvironment.Local));
		Assert.AreEqual("线上服", ServerConfig.DisplayNameFor(ServerEnvironment.Production));
		Assert.AreEqual("连接环境：本地服", UsernameRegistrationPanel.EnvironmentHintText());

		config.environment = ServerEnvironment.Production;
		Assert.AreEqual("连接环境：线上服", UsernameRegistrationPanel.EnvironmentHintText());

		GameObject panelGo = new GameObject("EnvironmentIsolationPanelTest");
		var preEventSystems = new HashSet<GameObject>();
		foreach (EventSystem es in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
			preEventSystems.Add(es.gameObject);
		try
		{
			UsernameRegistrationPanel panel = panelGo.AddComponent<UsernameRegistrationPanel>();
			MethodInfo buildMi = typeof(UsernameRegistrationPanel).GetMethod("BuildUi",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.IsNotNull(buildMi);
			buildMi.Invoke(panel, null);
			FieldInfo envField = typeof(UsernameRegistrationPanel).GetField("environmentText",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.IsNotNull(envField);
			TextMeshProUGUI envText = envField.GetValue(panel) as TextMeshProUGUI;
			Assert.IsNotNull(envText);
			Assert.AreEqual("连接环境：线上服", envText.text);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(panelGo);
			foreach (EventSystem es in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
			{
				if (!preEventSystems.Contains(es.gameObject)) UnityEngine.Object.DestroyImmediate(es.gameObject);
			}
		}
	}
}
