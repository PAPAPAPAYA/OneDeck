using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Username -> playerId registration and persistence (plan §2.1). playerId is the only
/// credential the API needs; there is no password. Identities are stored per server
/// BaseUrl so Editor Play (Local) and packaged builds (Production) can share one
/// persistentDataPath without clobbering each other's account. Legacy flat files
/// ({"playerId","username"}) stay readable as a fallback for environments with no
/// entry of their own. Online features degrade silently until registration succeeds.
/// </summary>
public static class PlayerIdentity
{
	[Serializable]
	private class IdentityEntry
	{
		public string baseUrl;
		public string playerId;
		public string username;
	}

	[Serializable]
	private class IdentityFile
	{
		// Legacy flat identity (pre per-environment schema). Kept intact on disk so another
		// environment can still read it after one environment invalidates its legacy fallback.
		public string playerId;
		public string username;
		public List<IdentityEntry> identities = new List<IdentityEntry>();
		public List<string> legacyInvalidatedBaseUrls = new List<string>();
	}

	/// <summary>Raised when a flow wants to register but the current environment has no valid identity; the UI layer subscribes.</summary>
	public static event Action RegistrationInputNeeded;

	/// <summary>Raised after an identity becomes available again so dependent flows can resume.</summary>
	public static event Action IdentityAvailable;

	private const string FileName = "player_identity.json";
	private static IdentityFile cached;

	/// <summary>Test seam: when set, overrides the persistentDataPath directory.</summary>
	public static string OverrideDirectoryForTests;

	private static string FilePath
	{
		get { return Path.Combine(OverrideDirectoryForTests ?? Application.persistentDataPath, FileName); }
	}

	/// <summary>Normalized active server BaseUrl used as the identity key (no trailing slash).</summary>
	public static string CurrentBaseUrl
	{
		get
		{
			ServerConfig config = ServerConfig.Active;
			return config != null ? NormalizeBaseUrl(config.BaseUrl) : string.Empty;
		}
	}

	/// <summary>Normalizes a BaseUrl for identity lookup (trimmed, no trailing slash).</summary>
	public static string NormalizeBaseUrl(string baseUrl)
	{
		return (baseUrl ?? string.Empty).Trim().TrimEnd('/');
	}

	/// <summary>Human-readable label for the active connection environment (本地服 / 线上服).</summary>
	public static string EnvironmentLabel
	{
		get
		{
			ServerConfig config = ServerConfig.Active;
			return ServerConfig.DisplayNameFor(config != null ? config.environment : ServerEnvironment.Local);
		}
	}

	/// <summary>Test seam: drops the cached identity so the next read reloads from disk.</summary>
	public static void ResetForTests()
	{
		cached = null;
	}

	public static bool HasIdentity
	{
		get
		{
			IdentityEntry entry = ResolveCurrent(Load());
			return entry != null && !string.IsNullOrEmpty(entry.playerId);
		}
	}

	public static string PlayerId
	{
		get
		{
			IdentityEntry entry = ResolveCurrent(Load());
			return entry != null ? entry.playerId : null;
		}
	}

	public static string Username
	{
		get
		{
			IdentityEntry entry = ResolveCurrent(Load());
			return entry != null ? entry.username : null;
		}
	}

	/// <summary>Skippable input falls back to an anonymous name (plan §2.1).</summary>
	public static string RandomFallbackName()
	{
		return "玩家#" + UnityEngine.Random.Range(1000, 10000);
	}

	/// <summary>
	/// Raises RegistrationInputNeeded when online features are enabled but the current
	/// environment has no valid identity; no-op otherwise. Callers: UsernameRegistrationPanel wiring in PhaseManager.
	/// </summary>
	public static void RaiseRegistrationInputNeededIfNeeded()
	{
		ServerConfig config = ServerConfig.Active;
		if (config == null || !config.enabled) return;
		if (HasIdentity) return;
		RegistrationInputNeeded?.Invoke();
	}

	/// <summary>Applies the markAsTest prefix; public for tests, Register applies it automatically.</summary>
	public static string ApplyTestPrefix(string username)
	{
		ServerConfig config = ServerConfig.Active;
		if (config != null && config.markAsTest && !username.StartsWith(ServerConfig.TestUsernamePrefix))
		{
			return ServerConfig.TestUsernamePrefix + username;
		}
		return username;
	}

	/// <summary>
	/// Register desiredUsername. onDone(ok, message): ok=false with "invalid_username"
	/// (local length check), "username_taken" (409, UI should prompt for another name)
	/// or a transport error string. Success persists the identity under the environment
	/// active at call time and resumes dependent flows.
	/// </summary>
	public static void Register(string desiredUsername, Action<bool, string> onDone)
	{
		string username = (desiredUsername ?? string.Empty).Trim();
		// Server counts code points; Length is a safe upper-bound proxy for BMP-only input,
		// and the server remains the authority either way.
		if (username.Length < 2 || username.Length > 16)
		{
			onDone?.Invoke(false, "invalid_username");
			return;
		}
		string targetBaseUrl = CurrentBaseUrl;
		string payload = JsonUtility.ToJson(new RegisterRequest { username = ApplyTestPrefix(username) });
		DeckNetworkClient.Me.PostJson("/api/players/register", payload,
			body =>
			{
				RegisterResponse response = JsonUtility.FromJson<RegisterResponse>(body);
				if (response == null || string.IsNullOrEmpty(response.playerId))
				{
					onDone?.Invoke(false, "bad_response");
					return;
				}
				StoreIdentity(targetBaseUrl, response.playerId, response.username);
				onDone?.Invoke(true, null);
				NotifyIdentityAvailable();
			},
			(error, statusCode) =>
			{
				onDone?.Invoke(false, statusCode == 409 ? "username_taken" : error);
			});
	}

	/// <summary>
	/// Invalidates only the current environment's identity. Other environments' entries and the
	/// legacy flat source stay intact; when the current environment was reading the legacy
	/// fallback only that environment's binding is invalidated.
	/// </summary>
	public static void InvalidateCurrentEnvironment()
	{
		IdentityFile file = Load();
		string baseUrl = CurrentBaseUrl;
		if (file.identities == null) file.identities = new List<IdentityEntry>();
		int removed = file.identities.RemoveAll(e => e != null && NormalizeBaseUrl(e.baseUrl) == baseUrl);
		if (file.legacyInvalidatedBaseUrls == null) file.legacyInvalidatedBaseUrls = new List<string>();
		bool legacyBound = !string.IsNullOrEmpty(file.playerId) && !file.legacyInvalidatedBaseUrls.Contains(baseUrl);
		if (legacyBound) file.legacyInvalidatedBaseUrls.Add(baseUrl);
		if (removed > 0 || legacyBound) WriteCache();
	}

	/// <summary>
	/// Resumes work that was waiting for an identity (outbox replay, opponent prefetch, meta
	/// state). Called after Register succeeds; public so tests can exercise the recovery path.
	/// </summary>
	public static void NotifyIdentityAvailable()
	{
		try { IdentityAvailable?.Invoke(); }
		catch (Exception e) { Debug.LogWarning("[PlayerIdentity] identity listener failed: " + e.Message); }
		try { UploadOutbox.Flush(); }
		catch (Exception e) { Debug.LogWarning("[PlayerIdentity] outbox resume failed: " + e.Message); }
		try { OpponentDeckCache.Prefetch(); }
		catch (Exception e) { Debug.LogWarning("[PlayerIdentity] opponent prefetch resume failed: " + e.Message); }
		try { MetaStateClient.FetchAndMerge(); }
		catch (Exception e) { Debug.LogWarning("[PlayerIdentity] meta state resume failed: " + e.Message); }
	}

	private static void StoreIdentity(string baseUrl, string playerId, string username)
	{
		IdentityFile file = Load();
		if (file.identities == null) file.identities = new List<IdentityEntry>();
		IdentityEntry entry = file.identities.Find(e => e != null && NormalizeBaseUrl(e.baseUrl) == baseUrl);
		if (entry == null)
		{
			entry = new IdentityEntry { baseUrl = baseUrl };
			file.identities.Add(entry);
		}
		entry.playerId = playerId;
		entry.username = username;
		if (file.legacyInvalidatedBaseUrls != null) file.legacyInvalidatedBaseUrls.Remove(baseUrl);
		WriteCache();
	}

	private static IdentityEntry ResolveCurrent(IdentityFile file)
	{
		if (file == null) return null;
		string baseUrl = CurrentBaseUrl;
		if (file.identities != null)
		{
			foreach (IdentityEntry entry in file.identities)
			{
				if (entry != null && NormalizeBaseUrl(entry.baseUrl) == baseUrl && !string.IsNullOrEmpty(entry.playerId))
					return entry;
			}
		}
		if (!string.IsNullOrEmpty(file.playerId)
			&& (file.legacyInvalidatedBaseUrls == null || !file.legacyInvalidatedBaseUrls.Contains(baseUrl)))
		{
			return new IdentityEntry { baseUrl = baseUrl, playerId = file.playerId, username = file.username };
		}
		return null;
	}

	private static IdentityFile Load()
	{
		if (cached != null) return cached;
		try
		{
			if (File.Exists(FilePath))
			{
				cached = JsonUtility.FromJson<IdentityFile>(File.ReadAllText(FilePath, Encoding.UTF8));
			}
		}
		catch (Exception e)
		{
			Debug.LogWarning("[PlayerIdentity] identity file unreadable: " + e.Message);
		}
		if (cached == null) cached = new IdentityFile();
		if (cached.identities == null) cached.identities = new List<IdentityEntry>();
		if (cached.legacyInvalidatedBaseUrls == null) cached.legacyInvalidatedBaseUrls = new List<string>();
		return cached;
	}

	private static void WriteCache()
	{
		try
		{
			File.WriteAllText(FilePath, JsonUtility.ToJson(cached), new UTF8Encoding(false));
		}
		catch (IOException e)
		{
			Debug.LogWarning("[PlayerIdentity] identity save failed: " + e.Message);
		}
	}
}
