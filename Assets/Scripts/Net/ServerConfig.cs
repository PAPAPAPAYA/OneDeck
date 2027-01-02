using UnityEngine;

/// <summary>
/// Which deployment the client talks to. Local = repo dev server started with
/// DATA_DIR=data (plan §3.2); Production = the ECS box.
/// </summary>
public enum ServerEnvironment
{
	Local,
	Production
}

/// <summary>
/// One entry per event-shaped upload path. Stats snapshots are counter-shaped:
/// they upload latest full state directly (plan §2.7) and never queue in the outbox.
/// </summary>
public enum NetUploadKind
{
	DeckSnapshot,
	MatchReport,
	StatsSnapshot,
	RunRecord,
	CardCatalog,
	/// <summary>Infinity-loop evidence (plan §20): POST /api/loop-reports.</summary>
	LoopReport,
	/// <summary>Outer-loop meta state (plan E5): POST /api/meta/commit, idempotent by openId.</summary>
	MetaCommit
}

/// <summary>
/// Master switch panel for all server traffic (plans/plan-async-pvp-client-2026-09-03.md §3.1).
/// Asset goes to Assets/Resources/ServerConfig.asset; with no asset present everything
/// defaults to enabled=false, which is exactly the pre-networking single-player behavior.
/// </summary>
[CreateAssetMenu(fileName = "ServerConfig", menuName = "OneDeck/ServerConfig")]
public class ServerConfig : ScriptableObject
{
	public const string TestUsernamePrefix = "test_";

	[Header("Master")]
	public bool enabled;

	public ServerEnvironment environment = ServerEnvironment.Local;

	[Header("Endpoints")]
	public string localBaseUrl = "http://127.0.0.1:3000";

	public string productionBaseUrl = "http://8.153.150.197";

	[Header("Per-kind upload switches (off = never captured, never queued)")]
	public bool uploadDeckSnapshots = true;

	public bool uploadMatchReports = true;

	public bool uploadStatsSnapshots = true;

	public bool uploadRunRecords = true;

	[Tooltip("Sub-switch of RunRecord: per-reveal HP/shield/deck-size series stored inside run_combats.")]
	public bool includeCombatSeries = true;

	public bool uploadCardCatalog = true;

	[Tooltip("Infinity-loop evidence reports (plan §20). A confirmed report flags the ghost deck's content on the server so it stops being served.")]
	public bool uploadLoopReports = true;

	[Tooltip("Outer-loop meta commits (plan E5): run-end settlements posted to /api/meta/commit. Off = local mirror only.")]
	public bool uploadMetaCommits = true;

	[Header("Opponent ghosts")]
	public bool fetchOpponentDecks = true;

	[Tooltip("Test toggle: /api/decks/opponents also returns decks recorded under this player's own username. Match reports against own decks are skipped client-side (the server rejects them).")]
	public bool opponentsIncludeSelf;

	[Header("Test data")]
	[Tooltip("Prefixes the registered username with 'test_' so production rows can be cleaned by name.")]
	public bool markAsTest;

	private static ServerConfig active;

	/// <summary>
	/// Asset from Resources when present, otherwise a disabled in-memory default.
	/// Tests may inject an instance directly.
	/// </summary>
	public static ServerConfig Active
	{
		get
		{
			if (active == null)
			{
				active = Resources.Load<ServerConfig>("ServerConfig");
				if (active == null) active = ScriptableObject.CreateInstance<ServerConfig>();
			}
			return active;
		}
		set { active = value; }
	}

	private static bool sessionTelemetryIsolated;

	/// <summary>
	/// Editor Play hard isolation (draw plan rev.4 ruling 【1】 / D4). While true, RunRecorder,
	/// UploadOutbox and CardWinRateTracker read/write dedicated *_editor_play files instead of
	/// the player's real local files, and RunRecorder suppresses RunRecord uploads. Toggling
	/// this flag clears the in-memory outbox cache so items from one file never leak into the other.
	/// Never serialized on the asset; EditorPlayTelemetryIsolation sets it on entering/leaving Play.
	/// </summary>
	public static bool SessionTelemetryIsolated
	{
		get { return sessionTelemetryIsolated; }
		set
		{
			if (sessionTelemetryIsolated == value) return;
			sessionTelemetryIsolated = value;
			UploadOutbox.ResetCacheForTests();
		}
	}

	public string BaseUrl
	{
		get { return (environment == ServerEnvironment.Local ? localBaseUrl : productionBaseUrl).TrimEnd('/'); }
	}

	/// <summary>UI label for an environment: Local -> 本地服, Production -> 线上服.</summary>
	public static string DisplayNameFor(ServerEnvironment env)
	{
		return env == ServerEnvironment.Production ? "线上服" : "本地服";
	}

	/// <summary>UI label for the active environment.</summary>
	public string EnvironmentDisplayName
	{
		get { return DisplayNameFor(environment); }
	}

	private ServerEnvironment lastEnvironment;
	private bool lastEnabled;
	private bool changeTrackingInitialized;

	private void OnValidate()
	{
		// Environment flips must never let locally-captured payloads reach production (or vice
		// versa), so the pending queue is dropped on environment change. Toggling `enabled` alone
		// no longer discards queued uploads (draw plan rev.4 guardrail).
		if (changeTrackingInitialized && environment != lastEnvironment)
		{
			UploadOutbox.DiscardAll();
			Debug.LogWarning("[ServerConfig] environment changed - outbox discarded to avoid cross-environment leakage.");
		}
		lastEnvironment = environment;
		lastEnabled = enabled;
		changeTrackingInitialized = true;
	}
}
