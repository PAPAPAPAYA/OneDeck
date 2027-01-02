using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>
/// Client-side cache of ghost decks fetched from the server (plan §2.4).
/// Disk-cached so a network-less start still has opponents to fall back on; decks
/// already matched during the current run are never reused (per-run dedup).
/// Candidates are validated by the consumer (DeckSaver): any unknown cardTypeID
/// discards the whole deck and the local fallback chain takes over.
/// Every failure is silent - the game must stay playable offline.
/// </summary>
public static class OpponentDeckCache
{
	/// <summary>The ghost deck injected into the current combat; null when fighting local decks.</summary>
	[Serializable]
	public class CurrentOpponent
	{
		public int deckId;
		public string username;
		/// <summary>The battle index this opponent was picked for; the leg2 repeat-populate guard.</summary>
		public int battleIndex;
	}

	/// <summary>Lifetime counters of which source supplied the enemy deck (plan §0.1 telemetry; batch C uploads).</summary>
	[Serializable]
	public class EnemySourceCounters
	{
		public int server;
		public int local;
		public int pool;
	}

	/// <summary>Fallback prefetch depth when no run supplied its battle count (band 9 = the last battle of a 10-battle run).</summary>
	public const int DefaultPrefetchMaxSession = 9;
	/// <summary>Low-stock threshold per band that triggers a general refill in EnsureStockForSession (decoupled from fetch batch size).</summary>
	public const int PrefetchPerSession = 3;

	/// <summary>
	/// Highest band the CURRENT run can reach (BattlesForRun - 1). Fetching bands above the run's
	/// tier would only fill the disk cache with bands this player never fights.
	/// </summary>
	private static int prefetchMaxSession = DefaultPrefetchMaxSession;

	public static int PrefetchMaxSession { get { return prefetchMaxSession; } }

	public const string SourceServer = "server";
	public const string SourceLocal = "local";
	public const string SourcePool = "pool";

	/// <summary>Test seam: when set, overrides the persistentDataPath directory for cache files.</summary>
	public static string OverrideDirectoryForTests;

	/// <summary>Test seam: when non-null, overrides ResolveRunNumber() without a scene PhaseManager.</summary>
	public static Func<int> RunNumberOverrideForTests;

	/// <summary>Test seam: when non-empty, overrides Application.version for cache version isolation.</summary>
	public static string GameVersionOverrideForTests;

	/// <summary>Test seam: when non-null, overrides BattlesForRun() used by the shop-entry targeted fetch.</summary>
	public static Func<int> BattleCountOverrideForTests;

	/// <summary>Test seam: when non-null and returning true, consumes the GET without calling DeckNetworkClient.</summary>
	public static Func<string, string, Action<string>, Action<string, long>, bool> GetJsonOverrideForTests;

	/// <summary>The game version bound to this cache; other versions' files are discarded on load.</summary>
	public static string CurrentGameVersion
	{
		get { return string.IsNullOrEmpty(GameVersionOverrideForTests) ? DeckNetworkClient.GameVersion : GameVersionOverrideForTests; }
	}

	/// <summary>
	/// Test toggle (pushed by TestManager.fightOwnGhostsOnly): takes are restricted to the
	/// player's own decks; a session without own decks returns null (cache-dry, DeckSaver
	/// then clears the enemy deck instead of letting a foreign candidate through).
	/// </summary>
	public static bool OnlyOwnDecks;

	private const string CacheFileNamePrefix = "opponent_cache_";
	private const string CountersFileNamePrefix = "enemy_source_counters_";
	private const string LegacyCacheFileName = "opponent_cache.json";
	private const string LegacyCountersFileName = "enemy_source_counters.json";

	[Serializable]
	private class CacheFile
	{
		/// <summary>BaseUrl this cache belongs to; unmarked legacy files are ignored.</summary>
		public string baseUrl;
		public string gameVersion;
		public List<OpponentDeckEntry> decks = new List<OpponentDeckEntry>();
		public List<int> usedDeckIds = new List<int>();
		/// <summary>The requester's rating from the last prefetch; 0 = unknown (old cache/offline).</summary>
		public int playerRating;
	}

	[Serializable]
	private class CountersFile
	{
		public string baseUrl;
		public int server;
		public int local;
		public int pool;
	}

	private static CacheFile cache;
	private static string loadedCacheBaseUrl;
	private static EnemySourceCounters counters;
	private static string loadedCountersBaseUrl;
	private static CurrentOpponent opponent;
	private static bool prefetchInFlight;
	private static bool targetedFetchInFlight;
	// Gold/slot/target/offers won by the current pick, paid and reported at the combat settlement
	// (memory-only).
	private static int pendingBounty;
	private static int pendingPickSlot = -1;
	private static int pendingTargetRating;
	private static int pendingRunNumber;
	private static List<int> pendingOfferedDeckIds = new List<int>();

	public static CurrentOpponent Current { get { return opponent; } }

	/// <summary>The requester's version rating from the last prefetch; 0 when unknown.</summary>
	public static int PlayerRating
	{
		get
		{
			Load();
			return cache.playerRating > 0 ? cache.playerRating : 0;
		}
	}

	/// <summary>Settlement read: returns the picked slot's bounty and clears it (never paid twice).</summary>
	public static int TakePendingBounty()
	{
		int value = pendingBounty;
		pendingBounty = 0;
		return value;
	}

	/// <summary>Settlement read: returns the picked slot index (0 favored, 1 challenge) and clears it.</summary>
	public static int TakePendingPickSlot()
	{
		int value = pendingPickSlot;
		pendingPickSlot = -1;
		return value;
	}

	/// <summary>Settlement read: returns the slate's target rating (0 = none) and clears it.</summary>
	public static int TakePendingTargetRating()
	{
		int value = pendingTargetRating;
		pendingTargetRating = 0;
		return value;
	}

	/// <summary>
	/// Settlement read: returns the account run number recorded when the pick was consumed
	/// (0 = legacy/no pick) and clears it. Recorded at pick time because ConcludedRuns advances
	/// before the last battle's settlement report runs.
	/// </summary>
	public static int TakePendingRunNumber()
	{
		int value = pendingRunNumber;
		pendingRunNumber = 0;
		return value;
	}

	/// <summary>
	/// Account run index r = ConcludedRuns + 1 for select-page slates; falls back to 1 with no scene PhaseManager.
	/// </summary>
	public static int ResolveRunNumber()
	{
		try
		{
			if (RunNumberOverrideForTests != null) return RunNumberOverrideForTests();
			PhaseManager pm = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
			return pm != null ? pm.ConcludedRuns + 1 : 1;
		}
		catch
		{
			return 1;
		}
	}

	/// <summary>Settlement read: returns a copy of the offered slate's deck ids and clears them.</summary>
	public static List<int> TakePendingOfferedDeckIds()
	{
		List<int> value = pendingOfferedDeckIds;
		pendingOfferedDeckIds = new List<int>();
		return value;
	}

	/// <summary>Drops a pick that produced no fight (failed reservation / cache-dry fallback).</summary>
	public static void ClearPendingPick()
	{
		pendingBounty = 0;
		pendingPickSlot = -1;
		pendingTargetRating = 0;
		pendingRunNumber = 0;
		pendingOfferedDeckIds = new List<int>();
	}

	private static string CurrentBaseUrl
	{
		get
		{
			ServerConfig config = ServerConfig.Active;
			return config != null ? PlayerIdentity.NormalizeBaseUrl(config.BaseUrl) : string.Empty;
		}
	}

	private static string EnvironmentFileSuffix()
	{
		string baseUrl = CurrentBaseUrl;
		if (string.IsNullOrEmpty(baseUrl)) return "default";
		StringBuilder sb = new StringBuilder(baseUrl.Length);
		foreach (char c in baseUrl)
		{
			if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
			else sb.Append('_');
		}
		return sb.ToString();
	}

	private static string BaseDirectory
	{
		get { return OverrideDirectoryForTests ?? Application.persistentDataPath; }
	}

	/// <summary>Absolute path of the opponent cache file for the active environment (test/diagnostic seam).</summary>
	public static string CurrentCacheFilePath
	{
		get { return Path.Combine(BaseDirectory, CacheFileNamePrefix + EnvironmentFileSuffix() + ".json"); }
	}

	/// <summary>Absolute path of the enemy-source counters file for the active environment (test/diagnostic seam).</summary>
	public static string CurrentCountersFilePath
	{
		get { return Path.Combine(BaseDirectory, CountersFileNamePrefix + EnvironmentFileSuffix() + ".json"); }
	}

	private static string CacheFilePath
	{
		get { return CurrentCacheFilePath; }
	}

	private static string CountersFilePath
	{
		get { return CurrentCountersFilePath; }
	}

	private static string LegacyCacheFilePath
	{
		get { return Path.Combine(BaseDirectory, LegacyCacheFileName); }
	}

	private static string LegacyCountersFilePath
	{
		get { return Path.Combine(BaseDirectory, LegacyCountersFileName); }
	}

	/// <summary>True when ghost fetching is switched on (injection also consults this, plan §3.1).</summary>
	public static bool FetchEnabled
	{
		get
		{
			ServerConfig config = ServerConfig.Active;
			return config != null && config.enabled && config.fetchOpponentDecks;
		}
	}

	/// <summary>Test toggle: the opponents fetch also returns the requesting player's own decks.</summary>
	private static bool IncludeSelf
	{
		get
		{
			ServerConfig config = ServerConfig.Active;
			return config != null && config.opponentsIncludeSelf;
		}
	}


	/// <summary>
	/// Call at scene start / new run: per-run dedup resets and a batch prefetch kicks off.
	/// </summary>
	public static void OnRunStarted(int maxSessionBand = -1)
	{
		// The run's tier fixes its battle count, so the prefetch depth is per-run (the default
		// keeps offline/test callers on the widest range).
		prefetchMaxSession = maxSessionBand >= 0 ? maxSessionBand : DefaultPrefetchMaxSession;
		Load();
		cache.usedDeckIds.Clear();
		opponent = null;
		reservedEntry = null;
		reservedBattleIndex = -1;
		ClearPendingPick();
		PruneUnusedPerBand();
		Save();
		Prefetch();
	}

	/// <summary>
	/// Call when entering the shop: make sure upcoming sessions have candidates.
	/// sessionNum is the session the NEXT combat will fight (it is incremented before
	/// the shop phase opens), so this tops up that session and the one after.
	/// </summary>
	public static void EnsureStockForSession(int sessionNum)
	{
		if (FetchEnabled && PlayerIdentity.HasIdentity && !prefetchInFlight && sessionNum <= prefetchMaxSession)
		{
			Load();
			// The last battle of a run has no next band: without this guard it would prefetch on
			// every shop visit and never fill the band it keeps checking.
			bool nextBandInRange = sessionNum + 1 <= prefetchMaxSession;
			if (UnusedCountForSession(sessionNum) < PrefetchPerSession
				|| (nextBandInRange && UnusedCountForSession(sessionNum + 1) < PrefetchPerSession))
			{
				Prefetch();
			}
		}
		// Separate single-flight from the general prefetch: shop entry right after run start must
		// still pull a target-window slate while the run-start batch request is in flight.
		EnsureTargetedSupplyForBattle(sessionNum);
	}

	/// <summary>Fire-and-forget batch fetch; merges new deckIds into the disk cache.</summary>
	public static void Prefetch()
	{
		if (!FetchEnabled || !PlayerIdentity.HasIdentity || prefetchInFlight) return;
		prefetchInFlight = true;
		string query = "playerId=" + PlayerIdentity.PlayerId
			+ "&gameVersion=" + DeckNetworkClient.GameVersion
			+ "&maxSession=" + PrefetchMaxSession
			+ "&perSession=" + SupplyPrefetchPerSession(OpponentMatchingConfigSO.Me)
			+ (IncludeSelf ? "&includeSelf=1" : "");
		SendGet("/api/decks/opponents", query,
			body =>
			{
				prefetchInFlight = false;
				OpponentDecksResponse response = JsonUtility.FromJson<OpponentDecksResponse>(body);
				if (response == null || response.decks == null) return;
				MergeResponse(response);
			},
			(error, statusCode) => { prefetchInFlight = false; });
	}

	/// <summary>
	/// Shop-entry targeted fetch: pulls candidates around the upcoming battle's targetRating into
	/// the local cache without blocking the select page. PeekSlate stays a pure local read and
	/// simply uses whatever has already merged when the page opens.
	/// </summary>
	public static void EnsureTargetedSupplyForBattle(int sessionNum)
	{
		if (!FetchEnabled || !PlayerIdentity.HasIdentity || targetedFetchInFlight) return;
		if (sessionNum < 0 || sessionNum > prefetchMaxSession) return;
		Load();

		OpponentMatchingConfigSO cfg = OpponentMatchingConfigSO.Me;
		int runNumber = ResolveRunNumber();
		int effectivePlayerRating = cache.playerRating > 0 ? cache.playerRating : OpponentStrengthPlanner.EntryRating;
		int battleCount = ResolveBattleCount();
		int target = runNumber > 0
			? OpponentStrengthPlanner.TargetRatingForRun(effectivePlayerRating, runNumber, sessionNum, battleCount, cfg)
			: OpponentStrengthPlanner.TargetRating(effectivePlayerRating, sessionNum, battleCount, cfg);
		// Server treats targetRating outside [100, 4000] as "no target" (legacy random serving).
		target = Mathf.Clamp(target, 100, 4000);

		bool weakest = runNumber > 0 && OpponentStrengthPlanner.IsFtueWeakestActive(runNumber, cfg);
		int radius = cfg != null ? Mathf.Max(0, cfg.bandRelaxation) : 2;
		if (weakest) radius = Mathf.Max(radius, Mathf.Max(0, cfg.ftueBandRelaxation));
		int minSession = Mathf.Clamp(sessionNum - radius, 0, 30);
		int maxSession = Mathf.Clamp(Mathf.Min(prefetchMaxSession, sessionNum + radius), 0, 30);

		targetedFetchInFlight = true;
		string query = "playerId=" + PlayerIdentity.PlayerId
			+ "&gameVersion=" + DeckNetworkClient.GameVersion
			+ "&minSession=" + minSession
			+ "&maxSession=" + maxSession
			+ "&perSession=" + SupplyTargetedPerSession(cfg)
			+ "&targetRating=" + target
			+ "&battleIndex=" + sessionNum
			+ "&mmrSpread=" + SupplyMmrSpread(cfg)
			+ "&depthStepPerBand=" + (cfg != null ? cfg.depthStepPerBand : 40)
			+ (IncludeSelf ? "&includeSelf=1" : "");
		SendGet("/api/decks/opponents", query,
			body =>
			{
				targetedFetchInFlight = false;
				OpponentDecksResponse response = JsonUtility.FromJson<OpponentDecksResponse>(body);
				if (response == null || response.decks == null) return;
				MergeResponse(response);
			},
			(error, statusCode) => { targetedFetchInFlight = false; });
	}

	private static void SendGet(string path, string query, Action<string> onOk, Action<string, long> onFail)
	{
		if (GetJsonOverrideForTests != null && GetJsonOverrideForTests(path, query, onOk, onFail)) return;
		DeckNetworkClient.Me.GetJson(path, query, onOk, onFail);
	}

	private static int ResolveBattleCount()
	{
		try
		{
			if (BattleCountOverrideForTests != null) return Mathf.Max(0, BattleCountOverrideForTests());
			PhaseManager pm = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
			return pm != null ? pm.BattlesForRun() : 0;
		}
		catch
		{
			return 0;
		}
	}

	private static int SupplyMmrSpread(OpponentMatchingConfigSO cfg) { return cfg != null ? Mathf.Max(0, cfg.supplyMmrSpread) : 160; }
	private static int SupplyPrefetchPerSession(OpponentMatchingConfigSO cfg) { return cfg != null ? Mathf.Clamp(cfg.supplyPrefetchPerSession, 1, 10) : 6; }
	private static int SupplyTargetedPerSession(OpponentMatchingConfigSO cfg) { return cfg != null ? Mathf.Clamp(cfg.supplyTargetedPerSession, 1, 10) : 8; }
	private static int SupplyMaxUnusedPerBand(OpponentMatchingConfigSO cfg) { return cfg != null ? Mathf.Max(3, cfg.supplyMaxUnusedPerBand) : 12; }

	/// <summary>
	/// Merge a fetched response into the disk cache (Prefetch callback body; public so tests
	/// can exercise the merge without a network call). While includeSelf is off, own decks
	/// must never sit in the opponent pool: legacy entries that predate the server-side
	/// exclusion are dropped, and any the response still carries are refused, so the filter
	/// self-heals on every successful prefetch.
	/// </summary>
	public static void MergeResponse(OpponentDecksResponse response)
	{
		bool excludeSelf = !IncludeSelf;
		string selfName = excludeSelf ? PlayerIdentity.Username : null;
		Load();
		// A missing field (older server, offline merge) must not overwrite a known rating with 0.
		if (response.playerRating > 0) cache.playerRating = response.playerRating;
		if (excludeSelf && !string.IsNullOrEmpty(selfName))
		{
			int purged = cache.decks.RemoveAll(d => d != null && d.username == selfName);
			if (purged > 0) Debug.Log("[OpponentDeckCache] ownership filter: purged " + purged + " own-deck entries from the cache");
		}
		foreach (OpponentDeckEntry deck in response.decks)
		{
			if (deck == null || deck.cardTypeIDs == null || deck.cardTypeIDs.Count == 0) continue;
			if (excludeSelf && !string.IsNullOrEmpty(selfName) && deck.username == selfName) continue;
			OpponentDeckEntry existing = cache.decks.Find(d => d != null && d.deckId == deck.deckId);
			if (existing != null)
			{
				// Ratings move between prefetches (defense results, backfill); a cached deck must
				// use the fresh values without losing its place or the per-run used flag. A 0
				// rating means an older server's response (field absent) - never overwrite with it.
				if (deck.rating > 0) existing.rating = deck.rating;
				existing.ratingGames = deck.ratingGames;
				existing.fingerprint = deck.fingerprint;
				continue;
			}
			deck.gameVersion = CurrentGameVersion;
			cache.decks.Add(deck);
		}
		// Infinity gate (plan §20.3): decks flagged since this cache was filled must not be
		// fightable. Removal — not just a take-time skip — so the file, the session stock and
		// usedDeckIds stay consistent; the next prefetch tops the stock back up if needed.
		if (response.flaggedDeckIds != null && response.flaggedDeckIds.Count > 0)
		{
			int purgedFlagged = cache.decks.RemoveAll(d => d != null && response.flaggedDeckIds.Contains(d.deckId));
			if (purgedFlagged > 0)
			{
				Debug.Log("[OpponentDeckCache] infinity gate: dropped " + purgedFlagged
					+ " flagged deck(s) from the cache");
			}
		}
		// §21: same idea for the combo library — a deck CONTAINING a proven combo is withheld by
		// the server, so a copy cached before the combo was registered has to go as well.
		if (response.blockedCombos != null && response.blockedCombos.Count > 0)
		{
			int purgedCombos = cache.decks.RemoveAll(d => d != null && ContainsBlockedCombo(d.cardTypeIDs, response.blockedCombos));
			if (purgedCombos > 0)
			{
				Debug.Log("[OpponentDeckCache] combo gate: dropped " + purgedCombos
					+ " cached deck(s) containing a blocked combo");
			}
		}
		PruneUnusedPerBand();
		Save();
	}

	// Per-band unused stock cap: keeps the newest arrivals (MergeResponse appends to cache.decks).
	// Used entries and the current reservation/opponent are never evicted because
	// DeckSaver TryFillFromCurrentIfSameBattle resolves them via FindEntry.
	private static void PruneUnusedPerBand()
	{
		if (cache == null) return;
		int maxUnused = SupplyMaxUnusedPerBand(OpponentMatchingConfigSO.Me);
		int reservedId = reservedEntry != null ? reservedEntry.deckId : -1;
		int currentId = opponent != null ? opponent.deckId : -1;

		var bands = new HashSet<int>();
		foreach (OpponentDeckEntry d in cache.decks) if (d != null) bands.Add(d.sessionNum);

		var toRemove = new HashSet<OpponentDeckEntry>();
		foreach (int band in bands)
		{
			var unused = new List<OpponentDeckEntry>();
			foreach (OpponentDeckEntry d in cache.decks)
			{
				if (d == null || d.sessionNum != band) continue;
				if (cache.usedDeckIds.Contains(d.deckId)) continue;
				if (d.deckId == reservedId || d.deckId == currentId) continue;
				unused.Add(d);
			}
			if (unused.Count <= maxUnused) continue;
			for (int i = 0; i < unused.Count - maxUnused; i++) toRemove.Add(unused[i]);
		}
		if (toRemove.Count == 0) return;

		cache.decks.RemoveAll(d => d == null || toRemove.Contains(d));
		// Flag/combo purges remove from decks without touching usedDeckIds; once eviction runs
		// drop orphaned ids too so usedDeckIds never references decks absent from disk.
		var survivingIds = new HashSet<int>();
		foreach (OpponentDeckEntry d in cache.decks) survivingIds.Add(d.deckId);
		cache.usedDeckIds.RemoveAll(id => !survivingIds.Contains(id));
	}


	/// <summary>
	/// Take an unused candidate for the session and mark it used. Null when the cache
	/// is dry for that session (caller falls back to the local chain).
	/// Selection is random among the unused same-session candidates so cache insertion
	/// order never decides priority. With OnlyOwnDecks (fightOwnGhostsOnly) the pool is
	/// restricted to the player's own decks first; a session without own decks returns null.
	/// </summary>
	public static OpponentDeckEntry TakeCandidate(int sessionNum)
	{
		Load();
		List<OpponentDeckEntry> candidates = cache.decks.FindAll(d =>
			d != null && d.sessionNum == sessionNum && !cache.usedDeckIds.Contains(d.deckId));
		if (OnlyOwnDecks)
		{
			string selfName = PlayerIdentity.Username;
			candidates = candidates.FindAll(d => d.username == selfName);
		}
		if (candidates.Count == 0) return null;
		OpponentDeckEntry candidate = candidates[Rng.Next(RngChannel.Setup, candidates.Count)];
		cache.usedDeckIds.Add(candidate.deckId);
		Save();
		return candidate;
	}

	/// <summary>Whole-deck discard for a candidate the consumer could not resolve.</summary>
	public static void DiscardCandidate(int deckId)
	{
		Load();
		cache.decks.RemoveAll(d => d != null && d.deckId == deckId);
		Save();
	}

	/// <summary>Stash the ghost deck now fighting; null clears it (local-deck combats). battleIndex is the battle the pick belongs to (leg2 refill guard).</summary>
	public static void SetCurrentOpponent(OpponentDeckEntry deck, int battleIndex = -1)
	{
		opponent = deck == null
			? null
			: new CurrentOpponent { deckId = deck.deckId, username = deck.username, battleIndex = battleIndex };
	}


	/// <summary>
	/// Select-page pick reservation: ConsumeCandidate stashes the full entry so DeckSaver
	/// can populate from it without re-randomizing (plan §4.2). Memory-only like
	/// stagedSource — a crash between pick and inject leaves the deckId marked used, the
	/// same acceptable state as an app exit mid-select; cleared by OnRunStarted.
	/// </summary>
	private static OpponentDeckEntry reservedEntry;
	/// <summary>The battle index the reservation was picked for (a relaxed-band pick differs from the deck's sessionNum).</summary>
	private static int reservedBattleIndex = -1;

	/// <summary>True while a select-page pick waits for its populate (tests / diagnostics).</summary>
	public static bool HasReservedEntry { get { return reservedEntry != null; } }

	/// <summary>
	/// Unused same-session candidates for the select page, up to n, random order. Same
	/// filter as TakeCandidate (OnlyOwnDecks included) and NOT marked used — picking is
	/// the separate ConsumeCandidate step. Pure read: nothing is saved.
	/// </summary>
	public static List<OpponentDeckEntry> PeekCandidates(int sessionNum, int n)
	{
		Load();
		List<OpponentDeckEntry> candidates = cache.decks.FindAll(d =>
			d != null && d.sessionNum == sessionNum && !cache.usedDeckIds.Contains(d.deckId));
		if (OnlyOwnDecks)
		{
			string selfName = PlayerIdentity.Username;
			candidates = candidates.FindAll(d => d.username == selfName);
		}
		Rng.Shuffle(RngChannel.Setup, candidates);
		if (candidates.Count > n) candidates.RemoveRange(n, candidates.Count - n);
		return candidates;
	}

	/// <summary>
	/// The select page's slate (plan-pvp-strength-matching-2026-12-13 §3.4): unused candidates
	/// within bandRelaxation bands of the battle, ranked by OpponentStrengthPlanner. bounties is
	/// parallel to the returned list. Without a player rating (old cache / offline) it degrades
	/// to the exact band with the base bounty; an empty exact band returns null (page skipped).
	/// runNumber &lt;= 0 keeps the legacy path (no FTUE curve, no telemetry); runNumber &gt; 0 applies the
	/// account-run curve and FTUE weakest policy and records ftue_slate telemetry.
	/// Pure read: nothing is marked used.
	/// </summary>
	public static List<OpponentDeckEntry> PeekSlate(int battleIndex, int battleCount, int count,
		OpponentMatchingConfigSO cfg, out List<int> bounties, int runNumber = 0)
	{
		bounties = new List<int>();
		Load();
		List<OpponentDeckEntry> pool = cache.decks.FindAll(d =>
			d != null && !cache.usedDeckIds.Contains(d.deckId));
		if (OnlyOwnDecks)
		{
			string selfName = PlayerIdentity.Username;
			pool = pool.FindAll(d => d.username == selfName);
		}
		if (pool.Count == 0) return null;

		bool weakest = runNumber > 0 && OpponentStrengthPlanner.IsFtueWeakestActive(runNumber, cfg);
		if (cfg == null || !cfg.enabled || (cache.playerRating <= 0 && runNumber <= 0))
		{
			List<OpponentDeckEntry> exact = pool.FindAll(d => d.sessionNum == battleIndex);
			if (exact.Count == 0) return null;
			Rng.Shuffle(RngChannel.Setup, exact);
			if (exact.Count > count) exact.RemoveRange(count, exact.Count - count);
			int baseBounty = cfg != null ? cfg.bountyBase : 0;
			for (int i = 0; i < exact.Count; i++) bounties.Add(baseBounty);
			return exact;
		}

		int radius = Mathf.Max(0, cfg.bandRelaxation);
		if (weakest) radius = Mathf.Max(radius, Mathf.Max(0, cfg.ftueBandRelaxation));
		List<OpponentDeckEntry> window = pool.FindAll(d => Mathf.Abs(d.sessionNum - battleIndex) <= radius);
		if (window.Count == 0) return null;
		// One row per content fingerprint: the same deck re-uploaded at several shops would
		// otherwise occupy both panels. Unfingerprinted legacy rows pass through.
		if (window.Count > 1)
		{
			var seenFingerprints = new HashSet<string>();
			window.RemoveAll(d => !string.IsNullOrEmpty(d.fingerprint) && !seenFingerprints.Add(d.fingerprint));
		}
		Rng.Shuffle(RngChannel.Setup, window);
		if (runNumber <= 0)
		{
			return OpponentStrengthPlanner.SelectSlate(window, cache.playerRating, battleIndex, battleCount, count, cfg, bounties);
		}

		// Entry rating keeps FTUE target offsets meaningful before the first prefetch supplies an MMR.
		int effectivePlayerRating = cache.playerRating > 0 ? cache.playerRating : OpponentStrengthPlanner.EntryRating;
		List<OpponentDeckEntry> slate = OpponentStrengthPlanner.SelectSlate(
			window, effectivePlayerRating, battleIndex, battleCount, count, cfg, bounties, runNumber);
		try
		{
			MetaPacingTelemetry.LogSlate(runNumber, battleIndex, battleCount, effectivePlayerRating,
				OpponentStrengthPlanner.TargetOffsetForRun(runNumber, battleIndex, battleCount, cfg),
				OpponentStrengthPlanner.TargetRatingForRun(effectivePlayerRating, runNumber, battleIndex, battleCount, cfg),
				window, slate, bounties, weakest, cfg);
		}
		catch { }
		return slate;
	}

	/// <summary>
	/// Select-page pick: mark used + set Current + reserve the full entry for the DeckSaver
	/// reservation branch. bandRelaxation accepts a relaxed-band pick (the driver passes the
	/// matching config radius; 0 keeps the legacy exact-band guard). bounty/pickSlot/targetRating
	/// and offeredDeckIds are the slate's audit values, reported at settlement. Re-consuming the
	/// same deckId (double tap) is an idempotent no-op; an out-of-range deckId is ignored.
	/// </summary>
	public static void ConsumeCandidate(int battleIndex, int deckId, int bandRelaxation = 0,
		int bounty = 0, int pickSlot = -1, int targetRating = 0, List<int> offeredDeckIds = null,
		int runNumber = 0)
	{
		Load();
		if (reservedEntry != null && reservedEntry.deckId == deckId) return;
		int radius = Mathf.Max(0, bandRelaxation);
		OpponentMatchingConfigSO matchCfg = OpponentMatchingConfigSO.Me;
		if (OpponentStrengthPlanner.IsFtueWeakestActive(runNumber, matchCfg))
		{
			radius = Mathf.Max(radius, Mathf.Max(0, matchCfg.ftueBandRelaxation));
		}
		OpponentDeckEntry entry = cache.decks.Find(d =>
			d != null && d.deckId == deckId && Mathf.Abs(d.sessionNum - battleIndex) <= radius);
		if (entry == null) return;
		if (!cache.usedDeckIds.Contains(deckId))
		{
			cache.usedDeckIds.Add(deckId);
			Save();
		}
		reservedEntry = entry;
		reservedBattleIndex = battleIndex;
		pendingBounty = Mathf.Max(0, bounty);
		pendingPickSlot = pickSlot;
		pendingTargetRating = targetRating;
		pendingRunNumber = runNumber;
		pendingOfferedDeckIds = offeredDeckIds != null ? new List<int>(offeredDeckIds) : new List<int>();
		SetCurrentOpponent(entry, battleIndex);
	}

	/// <summary>
	/// Hand the reserved entry to the DeckSaver reservation branch and consume it. A stale
	/// battle-index mismatch clears silently and returns null — populate then walks the normal
	/// chain. The battle index, not the deck's session band, is the key (a relaxed-band pick
	/// differs from the current session).
	/// </summary>
	public static OpponentDeckEntry TakeReservedEntry(int battleIndex)
	{
		OpponentDeckEntry entry = reservedEntry;
		bool matches = entry != null && reservedBattleIndex == battleIndex;
		reservedEntry = null;
		reservedBattleIndex = -1;
		return matches ? entry : null;
	}

	/// <summary>Full cached entry by deckId (null when absent) — Current-refill lookups (plan §4.2).</summary>
	public static OpponentDeckEntry FindEntry(int deckId)
	{
		Load();
		return cache.decks.Find(d => d != null && d.deckId == deckId);
	}


	// Staged source for the combat being entered (upload gate): DeckSaver stages at
	// populate time and the PhaseManager settlement point commits, so a combat
	// abandoned mid-fight never reaches the lifetime counters. Memory-only.
	private static string stagedSource;

	/// <summary>Stage the enemy deck source at populate time; committed on combat settlement.</summary>
	public static void StageEnemySource(string source)
	{
		stagedSource = source;
	}

	/// <summary>Settlement trigger: counts the staged source (if any) and consumes it.</summary>
	public static void CommitStagedEnemySource()
	{
		if (string.IsNullOrEmpty(stagedSource)) return;
		string source = stagedSource;
		stagedSource = null;
		RecordEnemySource(source);
	}

	public static EnemySourceCounters SourceCounters
	{
		get { LoadCounters(); return counters; }
	}

	public static void RecordEnemySource(string source)
	{
		LoadCounters();
		if (source == SourceServer) counters.server++;
		else if (source == SourceLocal) counters.local++;
		else if (source == SourcePool) counters.pool++;
		SaveCounters();
	}

	/// <summary>
	/// True when the deck holds every card of any active combo, with multiplicity (plan §21).
	/// Multiset, not set: a combo needing two copies is not satisfied by one. Counts are built
	/// per deck (card lists are tens of entries, combos are typically 1-3 cards).
	/// </summary>
	private static bool ContainsBlockedCombo(List<string> cardTypeIDs, List<OpponentBlockedCombo> combos)
	{
		if (cardTypeIDs == null || cardTypeIDs.Count == 0) return false;

		Dictionary<string, int> deckCounts = null;
		foreach (OpponentBlockedCombo combo in combos)
		{
			if (combo == null || combo.cards == null || combo.cards.Count == 0) continue;
			if (deckCounts == null)
			{
				deckCounts = new Dictionary<string, int>();
				foreach (string id in cardTypeIDs)
				{
					deckCounts.TryGetValue(id, out int n);
					deckCounts[id] = n + 1;
				}
			}

			var needed = new Dictionary<string, int>();
			foreach (string id in combo.cards)
			{
				needed.TryGetValue(id, out int n);
				needed[id] = n + 1;
			}
			bool contained = true;
			foreach (KeyValuePair<string, int> pair in needed)
			{
				deckCounts.TryGetValue(pair.Key, out int have);
				if (have < pair.Value) { contained = false; break; }
			}
			if (contained) return true;
		}
		return false;
	}


	private static int UnusedCountForSession(int sessionNum)
	{
		return cache.decks.FindAll(d =>
			d != null && d.sessionNum == sessionNum && !cache.usedDeckIds.Contains(d.deckId)).Count;
	}

	private static CacheFile Load()
	{
		string currentBaseUrl = CurrentBaseUrl;
		if (cache != null && loadedCacheBaseUrl == currentBaseUrl) return cache;
		// Environment switch: never let one environment's in-memory cache leak into another.
		cache = null;
		loadedCacheBaseUrl = currentBaseUrl;
		string currentVersion = CurrentGameVersion;
		cache = new CacheFile { gameVersion = currentVersion, baseUrl = currentBaseUrl };
		bool environmentOrVersionMismatch = false;
		try
		{
			if (File.Exists(CacheFilePath))
			{
				CacheFile file = JsonUtility.FromJson<CacheFile>(File.ReadAllText(CacheFilePath, Encoding.UTF8));
				if (file != null && !string.IsNullOrEmpty(file.gameVersion) && file.gameVersion == currentVersion
					&& file.baseUrl == currentBaseUrl)
				{
					if (file.decks != null) cache.decks = file.decks;
					if (file.usedDeckIds != null) cache.usedDeckIds = file.usedDeckIds;
					cache.playerRating = file.playerRating;
					cache.baseUrl = currentBaseUrl;
				}
				else
				{
					environmentOrVersionMismatch = true;
				}
			}
		}
		catch (Exception e)
		{
			// A corrupt cache must never break the game; worst case we fall back locally.
			Debug.LogWarning("[OpponentDeckCache] cache file unreadable, starting empty: " + e.Message);
			cache = new CacheFile { gameVersion = currentVersion, baseUrl = currentBaseUrl };
		}
		if (environmentOrVersionMismatch)
		{
			// File-level isolation drops old decks, usedDeckIds and MMR together, and persists the
			// clean file at once so a stale/mismatched cache can never re-enter on a later read.
			Debug.Log("[OpponentDeckCache] cache environment/version mismatch -> resetting cache for "
				+ currentBaseUrl + " (" + currentVersion + ")");
			Save();
		}
		else if (File.Exists(LegacyCacheFilePath))
		{
			// Pre-isolation cache file has no environment marker: ignore it and refetch.
			Debug.LogWarning("[OpponentDeckCache] ignoring legacy unmarked cache: " + LegacyCacheFilePath);
		}
		return cache;
	}

	private static void Save()
	{
		try
		{
			cache.baseUrl = CurrentBaseUrl;
			string tmp = CacheFilePath + ".tmp";
			File.WriteAllText(tmp, JsonUtility.ToJson(cache), new UTF8Encoding(false));
			if (File.Exists(CacheFilePath)) File.Replace(tmp, CacheFilePath, null);
			else File.Move(tmp, CacheFilePath);
		}
		catch (IOException e)
		{
			Debug.LogWarning("[OpponentDeckCache] cache save failed: " + e.Message);
		}
	}

	private static void LoadCounters()
	{
		string currentBaseUrl = CurrentBaseUrl;
		if (counters != null && loadedCountersBaseUrl == currentBaseUrl) return;
		counters = null;
		loadedCountersBaseUrl = currentBaseUrl;
		counters = new EnemySourceCounters();
		bool mismatch = false;
		try
		{
			if (File.Exists(CountersFilePath))
			{
				CountersFile file = JsonUtility.FromJson<CountersFile>(
					File.ReadAllText(CountersFilePath, Encoding.UTF8));
				if (file != null && file.baseUrl == currentBaseUrl)
				{
					counters.server = file.server;
					counters.local = file.local;
					counters.pool = file.pool;
				}
				else
				{
					mismatch = true;
				}
			}
		}
		catch (Exception e)
		{
			Debug.LogWarning("[OpponentDeckCache] counters file unreadable, starting empty: " + e.Message);
			counters = new EnemySourceCounters();
		}
		if (mismatch)
		{
			Debug.Log("[OpponentDeckCache] counters environment mismatch -> resetting counters for " + currentBaseUrl);
			SaveCounters();
		}
		else if (File.Exists(LegacyCountersFilePath))
		{
			Debug.LogWarning("[OpponentDeckCache] ignoring legacy unmarked counters: " + LegacyCountersFilePath);
		}
	}

	private static void SaveCounters()
	{
		try
		{
			string tmp = CountersFilePath + ".tmp";
			CountersFile file = new CountersFile
			{
				baseUrl = CurrentBaseUrl,
				server = counters.server,
				local = counters.local,
				pool = counters.pool
			};
			File.WriteAllText(tmp, JsonUtility.ToJson(file), new UTF8Encoding(false));
			if (File.Exists(CountersFilePath)) File.Replace(tmp, CountersFilePath, null);
			else File.Move(tmp, CountersFilePath);
		}
		catch (IOException e)
		{
			Debug.LogWarning("[OpponentDeckCache] counters save failed: " + e.Message);
		}
	}


	/// <summary>Test seam: drops in-memory state so the next read reloads from disk.</summary>
	public static void ResetCacheForTests()
	{
		cache = null;
		loadedCacheBaseUrl = null;
		opponent = null;
		counters = null;
		loadedCountersBaseUrl = null;
		stagedSource = null;
		reservedEntry = null;
		reservedBattleIndex = -1;
		ClearPendingPick();
		OnlyOwnDecks = false;
		RunNumberOverrideForTests = null;
		GameVersionOverrideForTests = null;
		prefetchMaxSession = DefaultPrefetchMaxSession;
		prefetchInFlight = false;
		targetedFetchInFlight = false;
		BattleCountOverrideForTests = null;
		GetJsonOverrideForTests = null;
	}

	/// <summary>Test seam: injects a deck straight into the cache (no network).</summary>
	public static void InjectForTests(OpponentDeckEntry deck)
	{
		Load();
		if (deck != null && string.IsNullOrEmpty(deck.gameVersion)) deck.gameVersion = CurrentGameVersion;
		cache.decks.Add(deck);
		Save();
	}
}
