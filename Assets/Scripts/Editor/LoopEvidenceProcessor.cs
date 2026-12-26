using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-side processor for LoopEvidenceQueue (draw plan rev.4 ruling 【3】).
/// Closes the loop from L0 forced draws and L1 cycle trips to the Infinity Gate WITHOUT manual
/// combat_seed copy-paste and WITHOUT running headless simulations during live combat (§19.5
/// user ruling: never simulate in a combat frame; HeadlessCombatRig.Create clears singletons).
///
/// Flow:
/// 1. Live play (build or Editor Play) appends trips to LoopEvidenceQueue on disk immediately.
/// 2. In Editor Edit mode — after Play exit (optional auto-process) or via menu — reconstructs
///    temporary DeckSO objects from cardTypeIDs, runs InfinityAttribution + ComboMinimizer +
///    LoopReportBuilder with RunBudgetSim.Options.LoopDetection() (fatigue off).
/// 3. Uploads via LoopReportUploader: ONLY verdict "EnemyDeck" ("infinite by itself") may flag a
///    ghost server-side; OwnerDeck / PairOnly verdicts upload as non-flagging evidence. Trips that
///    fail to reproduce headlessly flag nothing and are consumed with a log line.
/// </summary>
[InitializeOnLoad]
public static class LoopEvidenceProcessor
{
	public const string AutoProcessPrefKey = "OneDeck.LoopEvidence.AutoProcessOnPlayExit";
	public const int DefaultBatchSize = 8;
	private const string ShopPoolAssetPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";

	private static bool _autoProcessPending;
	private static bool _processing;

	public static bool AutoProcessOnPlayExit
	{
		get { return EditorPrefs.GetBool(AutoProcessPrefKey, true); }
		set { EditorPrefs.SetBool(AutoProcessPrefKey, value); }
	}

	static LoopEvidenceProcessor()
	{
		EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
		EditorApplication.update += OnEditorUpdate;
	}

	private static void OnPlayModeStateChanged(PlayModeStateChange state)
	{
		if (state != PlayModeStateChange.EnteredEditMode) return;
		if (AutoProcessOnPlayExit && LoopEvidenceQueue.Count > 0)
		{
			_autoProcessPending = true;
		}
	}

	private static void OnEditorUpdate()
	{
		if (!_autoProcessPending) return;
		if (_processing || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
		_autoProcessPending = false;
		try
		{
			int remainingBefore = LoopEvidenceQueue.Count;
			List<LoopReport> reports = ProcessPending(true, DefaultBatchSize);
			Debug.Log("[LoopEvidence] Auto-process after Play exit: attributed batch=" + reports.Count
				+ " remaining=" + LoopEvidenceQueue.Count + " (processed from queue of " + remainingBefore + "). "
				+ "Reports are persisted in outbox.json and flush automatically on next Play / shop / combat trigger.");
			// Chain subsequent batches while evidence remains, bounded per Editor tick.
			if (LoopEvidenceQueue.Count > 0) _autoProcessPending = true;
		}
		catch (Exception e)
		{
			_autoProcessPending = false;
			Debug.LogWarning("[LoopEvidence] Auto-process failed: " + e.Message);
		}
	}

	[MenuItem("Tools/Infinity/Loop Evidence/Process Pending Live Evidence Now")]
	public static void ProcessPendingMenu()
	{
		if (EditorApplication.isPlayingOrWillChangePlaymode)
		{
			EditorUtility.DisplayDialog("Loop Evidence",
				"Stop Play mode first: headless attribution creates/disposes combat rigs and must never run inside live Play.", "OK");
			return;
		}
		List<LoopReport> reports = ProcessPending(true, DefaultBatchSize);
		EditorUtility.DisplayDialog("Loop Evidence",
			"Processed " + reports.Count + " attributed report(s). Remaining in queue: " + LoopEvidenceQueue.Count
			+ ".\nOnly proven self-looping ('EnemyDeck') verdicts flag decks. Queued reports are saved to outbox.json "
			+ "and upload automatically on the next Play/shop trigger (Edit mode does not pump upload coroutines).", "OK");
	}

	[MenuItem("Tools/Infinity/Loop Evidence/Auto-Process On Play Exit")]
	public static void ToggleAutoProcessMenu()
	{
		AutoProcessOnPlayExit = !AutoProcessOnPlayExit;
	}

	[MenuItem("Tools/Infinity/Loop Evidence/Auto-Process On Play Exit", true)]
	public static bool ToggleAutoProcessMenuValidate()
	{
		Menu.SetChecked("Tools/Infinity/Loop Evidence/Auto-Process On Play Exit", AutoProcessOnPlayExit);
		return true;
	}

	/// <summary>
	/// Processes up to maxItems raw queue items (deduped by enemyDeckId+combatSeed within the batch)
	/// and removes their ids from the durable queue when done. Safe for tests when upload=false.
	/// Must never be called while Play mode owns live singletons.
	/// </summary>
	public static List<LoopReport> ProcessPending(bool upload, int maxItems = DefaultBatchSize)
	{
		var reports = new List<LoopReport>();
		if (_processing) return reports;
		if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return reports;
		if (maxItems <= 0) return reports;

		List<LoopEvidenceQueue.Item> items = LoopEvidenceQueue.ReadAll();
		if (items.Count == 0) return reports;

		_processing = true;
		var processedIds = new HashSet<string>();
		var seenCombatKeys = new HashSet<string>();
		Dictionary<string, GameObject> prefabMap = BuildCardPrefabMap();
		int rawTaken = 0;

		try
		{
			foreach (LoopEvidenceQueue.Item item in items)
			{
				if (item == null) continue;
				if (rawTaken >= maxItems) break;
				rawTaken++;
				if (!string.IsNullOrEmpty(item.id)) processedIds.Add(item.id);

				string combatKey = item.enemyDeckId + ":" + item.combatSeed + ":" + string.Join(",", item.enemyCardTypeIDs ?? new string[0]);
				if (!seenCombatKeys.Add(combatKey)) continue;

				try
				{
					LoopReport report = AttributeItem(item, prefabMap);
					if (report == null)
					{
						Debug.Log("[LoopEvidence] item " + item.id + " (source=" + item.source + ", seed=" + item.combatSeed
							+ ", enemyDeckId=" + item.enemyDeckId + ") did not reproduce as a loop headlessly — not flagged.");
						continue;
					}
					reports.Add(report);

					if (upload)
					{
						string verdict = report.responsibility == "EnemyDeck" ? LoopReportUploader.VerdictEnemyDeck : report.responsibility;
						string signals = report.Summary() + " | " + report.liveTripSignal;
						if (signals.Length > 990) signals = signals.Substring(0, 990);
						// Use the live combat seed (clamped >= 0 by server schema; exact signed seed is inside
						// report/liveTripSignal/payload) so loop_reports rows join back to Admin Draws on seed.
						bool queued = LoopReportUploader.EnqueueEvidence(item.enemyDeckId, verdict, Mathf.Max(0, item.combatSeed),
							signals, report.ToJson());
						if (!queued)
						{
							Debug.LogWarning("[LoopEvidence] upload enqueue skipped (loop report switch off / no identity / local enemy): "
								+ report.Summary());
						}
					}
				}
				catch (Exception e)
				{
					Debug.LogWarning("[LoopEvidence] attribution failed for item " + item.id + ": " + e);
				}
			}
		}
		finally
		{
			LoopEvidenceQueue.RemoveIds(processedIds);
			_processing = false;
		}

		return reports;
	}

	/// <summary>Runs Attribute + Minimize + Build on reconstructed decks; returns null when non-reproducing.</summary>
	private static LoopReport AttributeItem(LoopEvidenceQueue.Item item, Dictionary<string, GameObject> prefabMap)
	{
		DeckSO playerDeck = BuildDeckFromCardTypeIds(item.playerCardTypeIDs, prefabMap, item.playerDeckName);
		DeckSO enemyDeck = BuildDeckFromCardTypeIds(item.enemyCardTypeIDs, prefabMap, item.enemyDeckName);
		try
		{
			if (enemyDeck.deck == null || enemyDeck.deck.Count == 0)
			{
				Debug.LogWarning("[LoopEvidence] enemy cardTypeIDs resolved to 0 prefabs for item " + item.id + " — skipped.");
				return null;
			}

			int[] seeds = InfinityAttributionProcessor.DefaultSeeds;
			RunBudgetSim.Options options = RunBudgetSim.Options.LoopDetection();
			int dummySize = InfinityAttribution.DefaultDummySize;
			int dummyHp = InfinityAttribution.DefaultDummyHp;

			InfinityAttributionResult attribution = InfinityAttribution.Attribute(playerDeck, enemyDeck, item.combatSeed,
				options, dummySize, dummyHp);
			if (attribution.Responsibility == InfinityResponsibility.None) return null;

			DeckSO responsible = null;
			BudgetTripReport simEvidence = null;
			switch (attribution.Responsibility)
			{
				case InfinityResponsibility.EnemyDeck:
					responsible = enemyDeck;
					simEvidence = attribution.EnemyVsDummy;
					break;
				case InfinityResponsibility.OwnerDeck:
					responsible = playerDeck;
					simEvidence = attribution.OwnerVsDummy;
					break;
				default:
					simEvidence = attribution.PairReplay;
					break;
			}

			MinimizeResult minimized = responsible != null
				? ComboMinimizer.Minimize(responsible, seeds, dummySize, dummyHp, options)
				: null;
			LoopReport report = LoopReportBuilder.Build(attribution, minimized, seeds, simEvidence);
			string signal = item.source == "L0"
				? "L0 forced draw (" + (item.forcedReason ?? "") + ") completedRounds=" + item.forcedRound
					+ " totalReveals=" + item.totalReveals + " tripHash=" + (item.tripHash ?? "")
				: "arrangement-cycle " + (item.tripHash ?? "") + " repeats=" + item.sightingsThisRound
					+ " cycles=" + item.tripCycles + " period=" + item.tripPeriod + " roundStarved=" + item.roundStarved;
			report.liveTripSignal = signal + " combatSeed=" + item.combatSeed + " captured=" + item.capturedUtc;
			return report;
		}
		finally
		{
			if (playerDeck != null) UnityEngine.Object.DestroyImmediate(playerDeck);
			if (enemyDeck != null) UnityEngine.Object.DestroyImmediate(enemyDeck);
		}
	}

	/// <summary>Builds an unsaved temporary DeckSO from cardTypeIDs (caller owns and must DestroyImmediate it).</summary>
	public static DeckSO BuildDeckFromCardTypeIds(IList<string> cardTypeIds, Dictionary<string, GameObject> prefabMap, string name)
	{
		DeckSO deck = ScriptableObject.CreateInstance<DeckSO>();
		deck.name = string.IsNullOrEmpty(name) ? "ReconstructedLoopDeck" : name;
		deck.deck = new List<GameObject>();
		if (cardTypeIds == null || prefabMap == null) return deck;

		foreach (string id in cardTypeIds)
		{
			if (string.IsNullOrEmpty(id)) continue;
			if (prefabMap.TryGetValue(id, out GameObject prefab) && prefab != null) deck.deck.Add(prefab);
		}
		return deck;
	}

	/// <summary>
	/// cardTypeID -> prefab GameObject map from ShopPoolRef first (canonical shop pool) plus all
	/// prefabs under Assets/Prefabs/Cards as fallback (tokens / status / non-shop cards).
	/// </summary>
	public static Dictionary<string, GameObject> BuildCardPrefabMap()
	{
		var map = new Dictionary<string, GameObject>();
		DeckSO shopPool = AssetDatabase.LoadAssetAtPath<DeckSO>(ShopPoolAssetPath);
		if (shopPool != null && shopPool.deck != null)
		{
			foreach (GameObject prefab in shopPool.deck)
			{
				AddPrefabToMap(map, prefab, false);
			}
		}

		foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Cards" }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			AddPrefabToMap(map, prefab, false);
		}
		return map;
	}

	private static void AddPrefabToMap(Dictionary<string, GameObject> map, GameObject prefab, bool overwrite)
	{
		if (prefab == null) return;
		CardScript card = prefab.GetComponent<CardScript>();
		if (card == null) return;
		string typeID = !string.IsNullOrEmpty(card.cardTypeID) ? card.cardTypeID : card.name;
		if (string.IsNullOrEmpty(typeID)) return;
		if (overwrite || !map.ContainsKey(typeID)) map[typeID] = prefab;
	}
}
