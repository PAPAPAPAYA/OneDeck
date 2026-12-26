using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Durable cross-session loop-trip evidence queue (draw plan rev.4 ruling 【3】).
/// InfinityTripJournal lives only in RAM and references live DeckSO objects, so quitting the
/// game or stopping Editor Play lost every live trip that had not been manually attributed.
/// This queue persists cardTypeIDs + combat seed + server deck_id to a small JSON file in
/// persistentDataPath, written on the live L1 trip boundary (CombatArrangementCycleDetector.Trip)
/// and on L0 forced-draw settlement (CombatManager.HandleCombatFinished). An editor-side tool
/// (LoopEvidenceProcessor) later reconstructs DeckSOs from prefabs, runs headless attribution,
/// and only sends a flagging verdict ("EnemyDeck") when the ghost loops by itself.
/// Also sends immediate non-flagging L0 evidence (verdict = "") to /api/loop-reports so server
/// tables always hold L0 forced-draw evidence without waiting for manual repro or an endpoint.
/// Runtime assembly deliberately: evidence capture must work in shipped builds.
/// </summary>
public static class LoopEvidenceQueue
{
	public const int MaxItems = 64;
	private const string FileName = "loop_evidence_queue.json";

	/// <summary>Test seam: redirects disk persistence and suppresses immediate network upload.</summary>
	public static string OverrideFilePathForTests;

	[Serializable]
	public class Item
	{
		public string id;
		/// <summary>"L1" (arrangement-cycle detector) or "L0" (budget guard forced conclusion).</summary>
		public string source;
		public int enemyDeckId;
		public int combatSeed;
		public string tripHash;
		public int tripCount;
		public int sightingsThisRound;
		public int tripCycles;
		public int tripPeriod;
		public bool roundStarved;
		/// <summary>"rounds" / "totalReveals" for L0 items; "" for L1 items.</summary>
		public string forcedReason;
		/// <summary>Completed rounds at conclusion for L0; 0 for L1 items.</summary>
		public int forcedRound;
		public int totalReveals;
		public string capturedUtc;
		public string gameVersion;
		public string playerDeckName;
		public string enemyDeckName;
		public string[] playerCardTypeIDs;
		public string[] enemyCardTypeIDs;
	}

	[Serializable]
	private class QueueFile
	{
		public List<Item> items = new List<Item>();
	}

	private static string FilePath
	{
		get { return OverrideFilePathForTests ?? Path.Combine(Application.persistentDataPath, FileName); }
	}

	public static int Count
	{
		get { return ReadAll().Count; }
	}

	/// <summary>Fresh snapshot from disk (no cached list to go stale across Editor Play domain reloads).</summary>
	public static List<Item> ReadAll()
	{
		try
		{
			string path = FilePath;
			if (!File.Exists(path)) return new List<Item>();
			QueueFile file = JsonUtility.FromJson<QueueFile>(File.ReadAllText(path, Encoding.UTF8));
			return file != null && file.items != null ? file.items : new List<Item>();
		}
		catch (Exception e)
		{
			Debug.LogWarning("[LoopEvidenceQueue] queue unreadable, treating as empty: " + e.Message);
			return new List<Item>();
		}
	}

	/// <summary>Append one item and persist immediately (bounded to MaxItems; oldest dropped first).</summary>
	public static void Append(Item item)
	{
		if (item == null) return;
		List<Item> items = ReadAll();
		items.RemoveAll(x => x != null && x.id == item.id);
		items.Add(item);
		while (items.Count > MaxItems) items.RemoveAt(0);
		WriteAll(items);
	}

	/// <summary>Removes processed ids by fresh read-modify-write so concurrent appends are never lost.</summary>
	public static void RemoveIds(HashSet<string> ids)
	{
		if (ids == null || ids.Count == 0) return;
		try
		{
			List<Item> items = ReadAll();
			if (items.RemoveAll(x => x != null && ids.Contains(x.id)) == 0) return;
			WriteAll(items);
		}
		catch (Exception e)
		{
			Debug.LogWarning("[LoopEvidenceQueue] RemoveIds failed: " + e.Message);
		}
	}

	public static void Clear()
	{
		try
		{
			string path = FilePath;
			if (File.Exists(path)) File.Delete(path);
		}
		catch (Exception e)
		{
			Debug.LogWarning("[LoopEvidenceQueue] Clear failed: " + e.Message);
		}
	}

	/// <summary>
	/// Hook for CombatArrangementCycleDetector.Trip. Suppressed during headless simulations
	/// (InfinityTripJournal suppression depth > 0) and during non-Play EditMode runs that did
	/// not explicitly opt in via OverrideFilePathForTests.
	/// </summary>
	public static void AppendL1Trip(uint hash, int cycles, int period, bool roundStarved, int tripCount,
		int sightingsThisRound, int combatSeed, DeckSO playerDeck, DeckSO enemyDeck, int enemyDeckId)
	{
		try
		{
			if (!InfinityTripJournal.IsRecordingEnabled) return;
			if (!Application.isPlaying && string.IsNullOrEmpty(OverrideFilePathForTests)) return;
			Append(new Item
			{
				id = Guid.NewGuid().ToString("N"),
				source = "L1",
				enemyDeckId = enemyDeckId,
				combatSeed = combatSeed,
				tripHash = RngDigest.ToHex(hash),
				tripCount = tripCount,
				sightingsThisRound = sightingsThisRound,
				tripCycles = cycles,
				tripPeriod = period,
				roundStarved = roundStarved,
				forcedReason = string.Empty,
				forcedRound = 0,
				totalReveals = 0,
				capturedUtc = DateTime.UtcNow.ToString("o"),
				gameVersion = DeckNetworkClient.GameVersion,
				playerDeckName = playerDeck != null ? playerDeck.name : string.Empty,
				enemyDeckName = enemyDeck != null ? enemyDeck.name : string.Empty,
				playerCardTypeIDs = ExtractCardTypeIDs(playerDeck),
				enemyCardTypeIDs = ExtractCardTypeIDs(enemyDeck)
			});
		}
		catch (Exception e)
		{
			Debug.LogWarning("[LoopEvidenceQueue] AppendL1Trip failed: " + e.Message);
		}
	}

	/// <summary>
	/// Hook for CombatManager.HandleCombatFinished(forced: true). Runs before deck teardown.
	/// Records an L0 item on disk (attributed later in the Editor) and, in real Play sessions,
	/// queues immediate non-flagging evidence to the server. Never throws.
	/// </summary>
	public static void CaptureL0FromCombat(CombatManager cm, BudgetCapConclusion conclusion)
	{
		try
		{
			if (cm == null) return;
			// Suppress attribution simulations (RunBudgetSim wraps itself in InfinityTripJournal
			// suppression) so simulated loop combats never feed themselves back into the queue.
			if (!InfinityTripJournal.IsRecordingEnabled) return;
			if (!Application.isPlaying && string.IsNullOrEmpty(OverrideFilePathForTests)) return;

			var detector = CombatArrangementCycleDetector.Me;
			// When L1 already tripped in this combat its periodic cycle evidence is richer and is
			// already on disk — don't add a duplicate L0 disk item for the same live loop.
			if (detector != null && detector.Tripped) return;

			int combatSeed = cm.lastCombatSeed != 0 ? cm.lastCombatSeed : Rng.CombatSeed;
			string tripHash = string.Empty;
			if (detector != null)
			{
				try { tripHash = RngDigest.ToHex(detector.ComputeCurrentArrangementHash()); }
				catch { /* hash is best-effort at conclusion time */ }
			}

			var ghost = OpponentDeckCache.Current;
			int enemyDeckId = ghost != null ? ghost.deckId : 0;
			Item item = new Item
			{
				id = Guid.NewGuid().ToString("N"),
				source = "L0",
				enemyDeckId = enemyDeckId,
				combatSeed = combatSeed,
				tripHash = tripHash,
				tripCount = detector != null ? detector.TripCount : 0,
				sightingsThisRound = detector != null ? detector.SightingsThisRound : 0,
				tripCycles = 0,
				tripPeriod = 0,
				roundStarved = false,
				forcedReason = conclusion != null ? conclusion.ForcedReason : string.Empty,
				forcedRound = conclusion != null ? conclusion.round : (cm.roundNumRef != null ? cm.roundNumRef.value : 0),
				totalReveals = cm.totalCardsRevealed,
				capturedUtc = DateTime.UtcNow.ToString("o"),
				gameVersion = DeckNetworkClient.GameVersion,
				playerDeckName = cm.playerDeck != null ? cm.playerDeck.name : string.Empty,
				enemyDeckName = cm.enemyDeck != null ? cm.enemyDeck.name : string.Empty,
				playerCardTypeIDs = ExtractCardTypeIDs(cm.playerDeck),
				enemyCardTypeIDs = ExtractCardTypeIDs(cm.enemyDeck)
			};
			Append(item);

			// Immediate non-flagging server evidence (LoopReportUploader design: empty verdict never
			// flags, it only stores a durable row in loop_reports). Real Play sessions only, and
			// skip own ghosts (server would 400 own_deck).
			bool ownGhost = ghost != null && PlayerIdentity.HasIdentity && ghost.username == PlayerIdentity.Username;
			if (Application.isPlaying && string.IsNullOrEmpty(OverrideFilePathForTests) && !ownGhost)
			{
				LoopReportUploader.EnqueueEvidence(enemyDeckId, string.Empty, Mathf.Max(0, combatSeed),
					BuildSignals(item), JsonUtility.ToJson(item));
				UploadOutbox.Flush();
			}
		}
		catch (Exception e)
		{
			Debug.LogWarning("[LoopEvidenceQueue] CaptureL0FromCombat failed: " + e.Message);
		}
	}

	public static string BuildSignals(Item item)
	{
		if (item == null) return string.Empty;
		string s = "L0 forced draw (" + (item.forcedReason ?? "") + ") completedRounds=" + item.forcedRound
			+ " totalReveals=" + item.totalReveals + " combatSeed=" + item.combatSeed
			+ " source=L0-live evidence-only (not yet attributed)";
		return s.Length > 1000 ? s.Substring(0, 1000) : s;
	}

	public static string[] ExtractCardTypeIDs(DeckSO deck)
	{
		if (deck == null || deck.deck == null) return new string[0];
		List<string> ids = new List<string>(deck.deck.Count);
		foreach (GameObject prefab in deck.deck)
		{
			if (prefab == null) continue;
			CardScript card = prefab.GetComponent<CardScript>();
			if (card == null) continue;
			string typeID = !string.IsNullOrEmpty(card.cardTypeID) ? card.cardTypeID : card.name;
			if (!string.IsNullOrEmpty(typeID)) ids.Add(typeID);
		}
		return ids.ToArray();
	}

	private static void WriteAll(List<Item> items)
	{
		string path = FilePath;
		string dir = Path.GetDirectoryName(path);
		if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
		string json = JsonUtility.ToJson(new QueueFile { items = items }, false);
		string tmp = path + ".tmp";
		File.WriteAllText(tmp, json, new UTF8Encoding(false));
		if (File.Exists(path)) File.Delete(path);
		File.Move(tmp, path);
	}
}
