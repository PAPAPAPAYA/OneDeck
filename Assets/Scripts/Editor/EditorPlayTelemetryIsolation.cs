using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor Play hard telemetry isolation (draw plan rev.4 ruling 【1】 / D4).
/// Goal: Editor Play is safe for experimenting, recording decks and filling ghost pools without
/// polluting production (or local real-player stats) with test runs, card win rates, matches or
/// automatic test-deck snapshots — while STILL letting the developer fight ghosts and publish
/// decks deliberately via GhostPoolPublisherWindow.
///
/// Mechanism (never mutates Assets/Resources/ServerConfig.asset on disk):
/// - Before scene Awake, swaps ServerConfig.Active to a runtime-only clone with upload switches
///   for RunRecord / MatchReport / StatsSnapshot / DeckSnapshot / CardCatalog / MetaCommit off,
///   LoopReport (loop evidence) on, and environment = configurable target (default Local).
/// - Sets ServerConfig.SessionTelemetryIsolated = true, which switches RunRecorder's journal to
///   editor_play_run.jsonl (and RunRecord upload off), UploadOutbox's file to outbox_editor_play.json
///   (so pre-existing real outbox.json items can NEVER be flushed by Editor Play to a Local test
///   server), and CardWinRateTracker's local files to card_winrate_editor_play.json/.csv.
/// - Restores ServerConfig.Active and SessionTelemetryIsolated when leaving Play mode.
/// </summary>
[InitializeOnLoad]
public static class EditorPlayTelemetryIsolation
{
	public const string IsolatePrefKey = "OneDeck.EditorPlay.IsolateTelemetry";
	public const string TargetEnvPrefKey = "OneDeck.EditorPlay.TargetEnvironment";
	public const string FetchOpponentsPrefKey = "OneDeck.EditorPlay.FetchOpponents";
	public const string OpponentsIncludeSelfPrefKey = "OneDeck.EditorPlay.OpponentsIncludeSelf";

	public static bool IsolateTelemetry
	{
		get { return EditorPrefs.GetBool(IsolatePrefKey, true); }
		set { EditorPrefs.SetBool(IsolatePrefKey, value); }
	}

	public static ServerEnvironment TargetEnvironment
	{
		get { return (ServerEnvironment)EditorPrefs.GetInt(TargetEnvPrefKey, (int)ServerEnvironment.Local); }
		set { EditorPrefs.SetInt(TargetEnvPrefKey, (int)value); }
	}

	public static bool FetchOpponents
	{
		get { return EditorPrefs.GetBool(FetchOpponentsPrefKey, true); }
		set { EditorPrefs.SetBool(FetchOpponentsPrefKey, value); }
	}

	public static bool OpponentsIncludeSelf
	{
		get { return EditorPrefs.GetBool(OpponentsIncludeSelfPrefKey, false); }
		set { EditorPrefs.SetBool(OpponentsIncludeSelfPrefKey, value); }
	}

	static EditorPlayTelemetryIsolation()
	{
		EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
		EditorApplication.quitting += OnEditorQuitting;
	}

	/// <summary>
	/// Pure config builder (also unit-tested in EditMode): returns a fresh ScriptableObject clone;
	/// never modifies `source`. Keeps fetchOpponentDecks + uploadLoopReports active so the dev can
	/// fight server ghosts and report real loop evidence while isolated.
	/// </summary>
	public static ServerConfig BuildIsolatedConfig(ServerConfig source, ServerEnvironment environment,
		bool fetchOpponents, bool opponentsIncludeSelf = false)
	{
		ServerConfig cfg = source != null
			? ScriptableObject.Instantiate(source)
			: ScriptableObject.CreateInstance<ServerConfig>();
		cfg.name = "ServerConfig_EditorPlayIsolated";
		cfg.enabled = true;
		cfg.environment = environment;
		cfg.fetchOpponentDecks = fetchOpponents;
		cfg.opponentsIncludeSelf = opponentsIncludeSelf;
		cfg.uploadDeckSnapshots = false;
		cfg.uploadMatchReports = false;
		cfg.uploadStatsSnapshots = false;
		cfg.uploadRunRecords = false;
		cfg.uploadCardCatalog = false;
		cfg.uploadMetaCommits = false;
		cfg.uploadLoopReports = true;
		cfg.markAsTest = false;
		return cfg;
	}

	/// <summary>Runtime InitializeOnLoad runs in Editor Play too — guarantees isolation before any scene Awake (CardWinRateTracker / RunRecorder).</summary>
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void ApplyIsolatedConfigBeforeSceneLoad()
	{
		if (!IsolateTelemetry)
		{
			ServerConfig.SessionTelemetryIsolated = false;
			return;
		}
		ServerConfig source = Resources.Load<ServerConfig>("ServerConfig");
		ServerConfig cfg = BuildIsolatedConfig(source, TargetEnvironment, FetchOpponents, OpponentsIncludeSelf);
		ServerConfig.Active = cfg;
		ServerConfig.SessionTelemetryIsolated = true;
	}

	/// <summary>Live update from GhostPoolPublisherWindow while Play is already running (no .asset writes).</summary>
	public static void ApplyLivePlaySettings(ServerEnvironment environment, bool fetchOpponents, bool opponentsIncludeSelf)
	{
		TargetEnvironment = environment;
		FetchOpponents = fetchOpponents;
		OpponentsIncludeSelf = opponentsIncludeSelf;
		if (!Application.isPlaying || !IsolateTelemetry || !ServerConfig.SessionTelemetryIsolated) return;

		ServerConfig active = ServerConfig.Active;
		if (active == null) return;
		// Flush isolated loop evidence to the OLD environment before retargeting BaseUrl.
		if (active.environment != environment)
		{
			try { UploadOutbox.Flush(); }
			catch (Exception e) { Debug.LogWarning("[EditorPlayIsolation] pre-switch flush failed: " + e.Message); }
		}
		active.environment = environment;
		active.fetchOpponentDecks = fetchOpponents;
		active.opponentsIncludeSelf = opponentsIncludeSelf;
	}

	private static void OnPlayModeStateChanged(PlayModeStateChange state)
	{
		if (state == PlayModeStateChange.EnteredPlayMode)
		{
			ApplyIsolatedConfigBeforeSceneLoad();
		}
		else if (state == PlayModeStateChange.ExitingPlayMode)
		{
			// Close any open journal BEFORE scene objects are destroyed (writes editor_play_run.jsonl
			// while isolated; never settles XP/G).
			CloseOpenRunJournal();
			RestoreNonIsolatedState();
		}
		else if (state == PlayModeStateChange.EnteredEditMode)
		{
			RestoreNonIsolatedState();
		}
	}

	private static void OnEditorQuitting()
	{
		CloseOpenRunJournal();
		RestoreNonIsolatedState();
	}

	internal static void CloseOpenRunJournal()
	{
		try
		{
			PhaseManager pm = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
			if (pm != null) pm.CloseOpenRunJournalForQuit();
		}
		catch (Exception e)
		{
			Debug.LogWarning("[EditorPlayIsolation] journal close on Play exit failed: " + e.Message);
		}
	}

	private static void RestoreNonIsolatedState()
	{
		try
		{
			ServerConfig.SessionTelemetryIsolated = false;
			// Null restores the lazy-loaded Resources asset on next Active access.
			ServerConfig.Active = null;
		}
		catch (Exception e)
		{
			Debug.LogWarning("[EditorPlayIsolation] restore failed: " + e.Message);
		}
	}
}
