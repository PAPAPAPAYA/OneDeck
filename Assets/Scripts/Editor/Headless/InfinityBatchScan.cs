using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// P5 back-catalog scan (plans/plan-infinity-detection-2026-09-17.md §23): run every known deck
/// through the same headless simulation the gate trusts, and report which ones loop on their own.
///
/// The question P5 answers IS the serving question — "would this deck, as an opponent, never
/// finish?" — so it needs only the enemy-vs-dummy leg of §4's attribution triple: an inert dummy
/// with a huge HP pool outlives any self-terminating loop, which is what exposes an unbounded one
/// (a real opponent would be killed by the same pump that makes the loop look finite).
///
/// Sources, both optional:
/// - server decks: the read-only dump produced by tools/outputs/dump_decks.py
///   (tools/outputs/decks_current.json) — these carry a deck_id, so a verdict is actionable;
/// - local recorded decks: DeckSO assets under Assets/SORefs/Decks/Recorded — design feedback
///   only, they have no server row to flag.
///
/// This class never talks to the network and never writes to the server. It computes and writes a
/// report to disk; posting a report is tools/outputs/post_loop_reports.js's job, on purpose, so
/// the data-affecting step can be dry-run and counted separately.
///
/// Two ways to run:
/// - Interactive menu items drive StartInteractiveScan on EditorApplication.update: a bounded
///   slice of candidates per tick, then control returns to Unity's main loop so window messages,
///   repaint and the MCP bridge stay responsive between slices. Progress checkpoints overwrite
///   tools/outputs/infinity_scan_partial.json so an abort never discards finished verdicts.
/// - Run (and ScanFromBatch) run synchronously with the same hard per-run and per-candidate bounds,
///   for -batchmode and EditMode tests. Editor-only by necessity: RunBudgetSim needs
///   SerializedObject + AssetDatabase.
/// </summary>
public static class InfinityBatchScan
{
	public const string CardsRoot = "Assets/Prefabs/Cards";
	public const string RecordedDecksRoot = "Assets/SORefs/Decks/Recorded";
	public const string DumpedDecksPath = "tools/outputs/decks_current.json";
	public const string OutputDir = "tools/outputs";

	public const string StatusInfinite = "infinite";
	public const string StatusClean = "clean";
	public const string StatusUnresolved = "unresolved";
	public const string StatusAlreadyFlagged = "alreadyFlagged";
	public const string StatusDuplicate = "duplicate";
	/// <summary>Scannable row that has not been simulated yet (slice cutoff, still queued in the pump, or cancelled).</summary>
	public const string StatusPending = "pending";

	/// <summary>Fixed checkpoint filename (no dated twins): present on disk only while a scan is partial.</summary>
	public const string PartialScanFileName = "infinity_scan_partial.json";

	/// <summary>Seeds every candidate is checked against. §4 requires a minimal set to be robust across seeds.</summary>
	public static readonly int[] DefaultSeeds = { 4242, 7 };

	/// <summary>
	/// Cost bounds for the scan. With fatigue off, a run that does NOT loop no longer ends early —
	/// it goes to the reveal cap, and ddmin evaluates hundreds of such runs. Measured 2026-09-19:
	/// the unbounded combination (GuardTotal 1500 × hundreds of runs × reveal tracing) filled the
	/// machine's commit charge and the editor died with "System out of memory". Every observed trip
	/// lands within ~60 reveals, so 400 is ample margin, and a minimizer that cannot finish inside
	/// its budget reports Truncated — which must not be ingested anyway (§4).
	/// </summary>
	public const int ScanGuardTotal = 400;
	public const int ScanMinimizerMaxRuns = 120;

	/// <summary>Upper bounds for the non-reveal loop knobs so GuardTotal &lt;= 0 (L0 off) cannot run a sim to 20000 iterations.</summary>
	public const int ScanGuardRounds = 60;
	public const int ScanMaxIterations = 4000;

	/// <summary>
	/// Default wall-clock cap on ddmin per candidate (0 in ScanLimits selects this; pass a negative
	/// value explicitly to disable). 120 sims on bounded 400-reveal options take a few seconds
	/// normally; a candidate whose sims are pathologically slow gets cut off as Truncated rather
	/// than stalling the editor (and getting the editor force-killed, losing the whole run).
	/// </summary>
	public const double DefaultMinimizerSecondsPerCandidate = 30.0;

	/// <summary>Time slice per EditorApplication.update callback before yielding back to Unity's main loop.</summary>
	public const double PumpTickBudgetSeconds = 0.04;


	[Serializable]
	public class DumpedDeck
	{
		public int deckId;
		public string username;
		public string gameVersion;
		public int sessionNum;
		public int hpMax;
		public int flag;
		public List<string> cardTypeIDs;
	}

	[Serializable]
	public class DumpedDecks
	{
		public string generatedUtc;
		public string source;
		public int count;
		public List<DumpedDeck> decks;
	}

	public class Candidate
	{
		public int DeckId;
		public string Label;
		public string GameVersion;
		public List<string> CardTypeIDs;
		/// <summary>"server" or "recorded".</summary>
		public string Source;
		public bool AlreadyFlagged;
	}


	[Serializable]
	public class DeckResult
	{
		public int deckId;
		public string label;
		public string source;
		public string gameVersion;
		/// <summary>infinite / clean / unresolved / alreadyFlagged / duplicate / pending.</summary>
		public string status;
		public string[] cards;
		/// <summary>Card type ids that resolved to no prefab (status = unresolved).</summary>
		public string[] missingCards;
		public int reveals;
		public int rounds;
		public int repeats;
		/// <summary>Criterion v2 (§26): cycle repetitions of the tripping run (bounded forms top out at 4, true loops start at 18).</summary>
		public int cycles;
		/// <summary>Criterion v2 (§26): period of the tripping run.</summary>
		public int period;
		/// <summary>Criterion v2 (§26): the tripping round was starved — the cycle needed no round boundary.</summary>
		public bool roundStarved;
		/// <summary>Criterion v2 ingest flag: the run met the unbounded criterion (mirrors LoopReport.unbounded).</summary>
		public bool unbounded;
		public bool workExplosionProven;
		public bool workExplosionCandidate;
		public bool productionWorkExplosion;
		public int peakCascadeWork;
		public bool oneMinimal;
		public bool truncated;
		public bool multiSeedStable;
		/// <summary>Utility passives ddmin kept even after the strip attempt (see LoopReport.stripNote).</summary>
		public string strippedCards;
		public bool stripVerified;
		/// <summary>Telemetry: did the same deck ALSO trip with production parameters (fatigue on)?</summary>
		public bool productionTripped;
		public int productionRepeats;
		public int productionReveals;
		/// <summary>Individual RunVsDummy executions performed by ddmin for this deck.</summary>
		public int minimizerRuns;
		/// <summary>Non-empty ("maxRuns" / "timeBudget" / "cancelled") when ddmin stopped on a budget.</summary>
		public string truncationReason = "";
		/// <summary>Exception summary when the candidate threw during simulation (status = unresolved, reportJson empty).</summary>
		public string error = "";
		/// <summary>The LoopReport JSON, verbatim — what post_loop_reports.js sends. Empty unless status = infinite.</summary>
		public string reportJson;
	}

	[Serializable]
	public class ScanReport
	{
		public string generatedUtc;
		public string unityVersion;
		public int dummySize;
		public int dummyHp;
		public int[] seeds;
		public int candidates;
		public int scanned;
		public int infinite;
		public int clean;
		public int unresolved;
		public int skippedFlagged;
		public int deduped;
		/// <summary>True when cancelled before finishing every sim candidate; pending rows stay status = "pending".</summary>
		public bool cancelled;
		/// <summary>True while some scannable candidates were not simulated (sliced run or partial scan).</summary>
		public bool partial;
		public double elapsedSeconds;
		/// <summary>Path of the canonical infinity_scan_*.json written at completion (empty when writeReport was false).</summary>
		public string finalReportPath = "";
		public List<string> warnings = new List<string>();
		public List<DeckResult> decks = new List<DeckResult>();
	}


	/// <summary>
	/// Limits for a scan slice and per-candidate ddmin budgets. All cost bounds have safe defaults;
	/// callers can narrow them (slicing by StartIndex / MaxCandidates / MaxSeconds) but a 0 value on
	/// MaxCandidates / MaxSeconds means "no slice-level cap", never an unbounded per-run sim.
	/// </summary>
	[Serializable]
	public class ScanLimits
	{
		/// <summary>Index into the deduplicated sim work queue (NOT raw candidates, so slice indices are stable under duplicates).</summary>
		public int StartIndex = 0;
		/// <summary>Max sim candidates this call processes (0 = all remaining in the slice).</summary>
		public int MaxCandidates = 0;
		/// <summary>Wall-clock budget for the whole call (0 = unlimited at slice level; checked between candidates and inside ddmin).</summary>
		public double MaxSeconds = 0;
		/// <summary>Hard cap on RunVsDummy executions per candidate's ddmin (&lt;= 0 falls back to ScanMinimizerMaxRuns).</summary>
		public int MinimizerMaxRuns = ScanMinimizerMaxRuns;
		/// <summary>Wall-clock cap per candidate's ddmin (0 = DefaultMinimizerSecondsPerCandidate; negative = unlimited).</summary>
		public double MinimizerMaxSecondsPerCandidate = 0;
		/// <summary>Write/refresh tools/outputs/infinity_scan_partial.json after each finished candidate during a partial run.</summary>
		public bool WritePartialReport = true;
		/// <summary>Write the canonical infinity_scan_*.json/.md report on completion (also for a partial/cancelled report).</summary>
		public bool WriteReportOnComplete = true;
	}

	public static ScanLimits DefaultLimits()
	{
		return new ScanLimits();
	}

	private static ScanLimits NormalizeLimits(ScanLimits limits)
	{
		if (limits == null) return DefaultLimits();
		// Copy so normalization never mutates the caller's ScanLimits instance.
		return new ScanLimits
		{
			StartIndex = limits.StartIndex,
			MaxCandidates = limits.MaxCandidates,
			MaxSeconds = limits.MaxSeconds,
			MinimizerMaxRuns = limits.MinimizerMaxRuns > 0 ? limits.MinimizerMaxRuns : ScanMinimizerMaxRuns,
			MinimizerMaxSecondsPerCandidate = limits.MinimizerMaxSecondsPerCandidate,
			WritePartialReport = limits.WritePartialReport,
			WriteReportOnComplete = limits.WriteReportOnComplete,
		};
	}

	/// <summary>
	/// Builds a fresh, hard-bounded Options for loop detection. Never mutates the caller's instance:
	/// attribution and callers reuse Options across several RunVsDummy calls, and an in-place edit
	/// used to silently tighten the caller's later runs. GuardTotal &lt;= 0 disables the L0 reveal cap
	/// in CombatBudgetGuard, so non-positive values must be raised to ScanGuardTotal, not kept.
	/// </summary>
	public static RunBudgetSim.Options BuildBoundedDetectionOptions(RunBudgetSim.Options source, List<string> warnings = null)
	{
		RunBudgetSim.Options bounded = (source ?? RunBudgetSim.Options.LoopDetection()).Clone();
		if (bounded.EnableOvertimeFatigue)
		{
			bounded.EnableOvertimeFatigue = false;
			bounded.OvertimeRoundThreshold = 999;
			warnings?.Add("scan options had EnableOvertimeFatigue = true; forced OFF for loop-detection runs "
				+ "(fatigue injects cards that mask loops — pass Production separately for harm telemetry)");
		}
		if (bounded.GuardTotal <= 0 || bounded.GuardTotal > ScanGuardTotal) bounded.GuardTotal = ScanGuardTotal;
		if (bounded.GuardPerRound <= 0 || bounded.GuardPerRound > ScanGuardTotal) bounded.GuardPerRound = ScanGuardTotal;
		if (bounded.GuardRounds <= 0 || bounded.GuardRounds > ScanGuardRounds) bounded.GuardRounds = ScanGuardRounds;
		if (bounded.MaxIterations <= 0 || bounded.MaxIterations > ScanMaxIterations) bounded.MaxIterations = ScanMaxIterations;
		if (bounded.RevealTraceCap <= 0 || bounded.RevealTraceCap > ScanGuardTotal) bounded.RevealTraceCap = ScanGuardTotal;
		return bounded;
	}

	internal sealed class WorkItem
	{
		public Candidate Source;
		public DeckResult Result;
		public List<GameObject> Prefabs;
	}

	private static bool HasPendingWork(ScanReport report)
	{
		foreach (DeckResult deck in report.decks)
		{
			if (deck.status == StatusPending) return true;
		}
		return false;
	}

	private static void Recount(ScanReport report)
	{
		report.scanned = 0;
		report.infinite = 0;
		report.clean = 0;
		report.unresolved = 0;
		report.skippedFlagged = 0;
		report.deduped = 0;
		foreach (DeckResult deck in report.decks)
		{
			switch (deck.status)
			{
				case StatusInfinite: report.infinite++; report.scanned++; break;
				case StatusClean: report.clean++; report.scanned++; break;
				case StatusUnresolved: report.unresolved++; break;
				case StatusAlreadyFlagged: report.skippedFlagged++; break;
				case StatusDuplicate: report.deduped++; break;
			}
		}
		report.partial = HasPendingWork(report);
	}

	private static string PartialReportPath()
	{
		return Path.Combine(Path.Combine(ProjectRoot(), OutputDir), PartialScanFileName);
	}

	private static void WritePartialReport(ScanReport report)
	{
		string dir = Path.Combine(ProjectRoot(), OutputDir);
		Directory.CreateDirectory(dir);
		string path = PartialReportPath();
		File.WriteAllText(path, JsonUtility.ToJson(report, true), new UTF8Encoding(false));
	}

	private static void ClearPartialReportIfComplete(ScanReport report)
	{
		if (report.partial || report.cancelled) return;
		string path = PartialReportPath();
		if (File.Exists(path)) File.Delete(path);
	}

	private static List<WorkItem> Prepare(List<Candidate> candidates, List<string> warnings,
		int[] seeds, int dummySize, int dummyHp, RunBudgetSim.Options options, bool includeFlagged,
		bool writePartial, out ScanReport report)
	{
		warnings = warnings ?? new List<string>();
		candidates = candidates ?? new List<Candidate>();
		options = BuildBoundedDetectionOptions(options, warnings);
		Dictionary<string, GameObject> prefabs = candidates.Count > 0 ? BuildCardPrefabMap(warnings) : new Dictionary<string, GameObject>();

		report = new ScanReport
		{
			generatedUtc = DateTime.UtcNow.ToString("o"),
			unityVersion = Application.unityVersion,
			dummySize = dummySize,
			dummyHp = dummyHp,
			seeds = seeds,
			candidates = candidates.Count,
			warnings = warnings,
		};

		var simWork = new List<WorkItem>();
		if (candidates.Count == 0) return simWork;

		var seen = new HashSet<string>();
		foreach (Candidate candidate in candidates)
		{
			if (candidate == null || candidate.CardTypeIDs == null || candidate.CardTypeIDs.Count == 0) continue;

			var result = new DeckResult
			{
				deckId = candidate.DeckId,
				label = candidate.Label,
				source = candidate.Source,
				gameVersion = candidate.GameVersion,
				cards = candidate.CardTypeIDs.ToArray(),
			};
			report.decks.Add(result);

			// Dedupe by content: the same card multiset loops identically, so scanning it twice
			// buys nothing (deck rows are per-upload, so duplicates are common).
			string contentKey = ContentKey(candidate.CardTypeIDs);
			if (!seen.Add(contentKey))
			{
				result.status = StatusDuplicate;
				continue;
			}

			if (candidate.AlreadyFlagged && !includeFlagged)
			{
				result.status = StatusAlreadyFlagged;
				continue;
			}

			var cardPrefabs = new List<GameObject>();
			var missing = new List<string>();
			foreach (string typeID in candidate.CardTypeIDs)
			{
				if (prefabs.TryGetValue(typeID, out GameObject prefab) && prefab != null) cardPrefabs.Add(prefab);
				else missing.Add(typeID);
			}
			if (missing.Count > 0)
			{
				// Never simulate a partial deck: a dropped card can turn a loop into a non-loop,
				// and a wrong verdict here flags a real deck.
				result.status = StatusUnresolved;
				result.missingCards = missing.ToArray();
				Debug.LogWarning("[InfinityBatchScan] " + candidate.Label + ": " + missing.Count
					+ " card type id(s) resolve to no prefab — skipped: " + string.Join(",", missing.ToArray()));
				continue;
			}

			result.status = StatusPending;
			simWork.Add(new WorkItem { Source = candidate, Result = result, Prefabs = cardPrefabs });
		}

		Recount(report);
		if (writePartial && simWork.Count > 0) WritePartialReport(report);
		return simWork;
	}

	/// <summary>
	/// Interactive entry point (non-blocking): returns as soon as the queue is prepared and pumps
	/// bounded slices on EditorApplication.update so the editor stays responsive and cancellable.
	/// Report only — never posts anything; run tools/outputs/post_loop_reports.js afterwards if the
	/// completed report looks right.
	/// </summary>
	[MenuItem("Tools/Infinity/Batch Scan (report only)")]
	public static void ScanFromMenu()
	{
		InteractiveScanSession session = StartInteractiveScan(null, DefaultSeeds, null, false, null);
		if (session == null) Debug.Log("[InfinityBatchScan] nothing to scan (no dump file and no recorded decks)");
	}

	/// <summary>
	/// Re-verification entry point (§26): scans the already-flagged decks too, so a card change
	/// that fixed a loop shows up as a deck the gate no longer has evidence against.
	/// </summary>
	[MenuItem("Tools/Infinity/Batch Scan incl. flagged (report only)")]
	public static void ScanIncludingFlaggedFromMenu()
	{
		InteractiveScanSession session = StartInteractiveScan(null, DefaultSeeds, null, true, null);
		if (session == null) Debug.Log("[InfinityBatchScan] include-flag scan: nothing to scan");
	}

	[MenuItem("Tools/Infinity/Cancel Active Scan", true)]
	public static bool ValidateCancelActiveScan()
	{
		return ActiveSession != null && ActiveSession.Active;
	}

	[MenuItem("Tools/Infinity/Cancel Active Scan")]
	public static void CancelActiveScan()
	{
		if (ActiveSession == null || !ActiveSession.Active) return;
		ActiveSession.CancelRequested = true;
		Debug.Log("[InfinityBatchScan] cancel requested — stopping after the current sim run / candidate");
	}

	/// <summary>
	/// Batch-mode entry point for a card-change / release step:
	///   Unity.exe -batchmode -quit -executeMethod InfinityBatchScan.ScanFromBatch
	/// Exits non-zero when the scan itself failed, so a pipeline can stop on it.
	/// </summary>
	public static void ScanFromBatch()
	{
		try
		{
			ScanReport report = Run(null, DefaultSeeds, InfinityAttribution.DefaultDummySize,
				InfinityAttribution.DefaultDummyHp, null, true);
			Debug.Log("[InfinityBatchScan] batch scan finished: "
				+ (report != null ? report.scanned + " scanned (partial=" + report.partial + ")" : "nothing to scan"));
		}
		catch (Exception error)
		{
			Debug.LogError("[InfinityBatchScan] batch scan failed: " + error);
			EditorApplication.Exit(1);
		}
	}


	/// <summary>
	/// Synchronous scan with hard cost bounds. Pure computation plus a report file; nothing is
	/// uploaded. Returns null when there is no input at all, so a caller can tell "nothing to do"
	/// from "scanned zero". Never mutates caller-supplied options.
	/// For long scans in the interactive editor prefer StartInteractiveScan (keeps the editor loop
	/// alive between slices); for sliced batch scripts pass limits.StartIndex / MaxCandidates.
	/// </summary>
	/// <param name="includeFlagged">
	/// Re-verify decks the server already flagged (§26, 2026-09-20). Off by default — a scan of
	/// new content has nothing to say about rows that are already withheld — but the stale-flag
	/// path needs it: a card change can fix a loop, and without this the affected decks could
	/// never be re-measured (they were skipped outright).
	/// </param>
	public static ScanReport Run(List<Candidate> candidates, int[] seeds, int dummySize, int dummyHp,
		RunBudgetSim.Options options, bool writeReport, bool includeFlagged = false, ScanLimits limits = null)
	{
		// The rig clears the live singletons when it is built, so a scan during Play mode would
		// tear down the running game (plan §19.6.2 has the same root).
		if (EditorApplication.isPlaying)
		{
			throw new InvalidOperationException(
				"[InfinityBatchScan] refusing to scan while the editor is in Play mode: the headless rig cleans up the live singletons.");
		}

		limits = NormalizeLimits(limits);
		seeds = (seeds == null || seeds.Length == 0) ? DefaultSeeds : seeds;
		long startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();

		var warnings = new List<string>();
		List<Candidate> resolvedCandidates = candidates ?? LoadDefaultCandidates(warnings);
		if (resolvedCandidates.Count == 0) return null;

		ScanReport report;
		List<WorkItem> simWork = Prepare(resolvedCandidates, warnings, seeds, dummySize, dummyHp, options,
			includeFlagged, limits.WritePartialReport && writeReport, out report);

		RunWorkQueue(simWork, seeds, dummySize, dummyHp, options, limits, startTimestamp, report,
			null, writeReport);
		return report;
	}

	private static void RunWorkQueue(List<WorkItem> simWork, int[] seeds, int dummySize, int dummyHp,
		RunBudgetSim.Options options, ScanLimits limits, long sliceStartTimestamp, ScanReport report,
		Func<bool> externalCancel, bool writeReport)
	{
		int startIndex = Mathf.Max(0, limits.StartIndex);
		long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
		long deadlineTicks = limits.MaxSeconds > 0
			? nowTicks + (long)(limits.MaxSeconds * System.Diagnostics.Stopwatch.Frequency)
			: long.MaxValue;

		Func<bool> sliceTimeExceeded = () =>
			System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks;

		Func<bool> combinedStop = () => (externalCancel != null && externalCancel()) || sliceTimeExceeded();

		int endIndex = simWork.Count;
		if (limits.MaxCandidates > 0) endIndex = Mathf.Min(endIndex, startIndex + limits.MaxCandidates);

		for (int i = startIndex; i < endIndex; i++)
		{
			if (externalCancel != null && externalCancel())
			{
				report.cancelled = true;
				break;
			}
			if (sliceTimeExceeded())
			{
				break;
			}

			RunSingleCandidate(simWork[i], i, simWork.Count, seeds, dummySize, dummyHp, options, limits,
				combinedStop, report, limits.WritePartialReport && writeReport);
		}

		Recount(report);
		report.elapsedSeconds = ElapsedSeconds(sliceStartTimestamp);
		if (writeReport)
		{
			report.finalReportPath = WriteReport(report);
			if (report.partial || report.cancelled) WritePartialReport(report);
			else ClearPartialReportIfComplete(report);
		}
	}

	private static double ElapsedSeconds(long startTimestamp)
	{
		return (System.Diagnostics.Stopwatch.GetTimestamp() - startTimestamp)
			/ (double)System.Diagnostics.Stopwatch.Frequency;
	}

	private static void RunSingleCandidate(WorkItem work, int workIndex, int totalWork, int[] seeds,
		int dummySize, int dummyHp, RunBudgetSim.Options options, ScanLimits limits,
		Func<bool> shouldStop, ScanReport report, bool writePartialCheckpoint)
	{
		long itemStart = System.Diagnostics.Stopwatch.GetTimestamp();
		Debug.Log("[InfinityBatchScan] START " + (workIndex + 1) + "/" + totalWork + " "
			+ work.Source.Label + " (cards=" + work.Source.CardTypeIDs.Count + ")");

		try
		{
			ScanCandidate(work.Source, work.Prefabs, work.Result, seeds, dummySize, dummyHp,
				options, limits, shouldStop);
		}
		catch (Exception error)
		{
			// Keep one pathological deck from killing the whole batch: record it as unresolved for
			// review and keep the remaining candidates moving (with stack trace for diagnosis).
			Debug.LogError("[InfinityBatchScan] candidate threw (" + work.Source.Label + "): " + error);
			work.Result.status = StatusUnresolved;
			work.Result.error = error.GetType().Name + ": " + error.Message;
		}

		Recount(report);
		if (writePartialCheckpoint) WritePartialReport(report);

		Debug.Log("[InfinityBatchScan] DONE " + (workIndex + 1) + "/" + totalWork + " "
			+ work.Source.Label + ": " + work.Result.status
			+ " (reveals=" + work.Result.reveals + " rounds=" + work.Result.rounds
			+ " repeats=" + work.Result.repeats + " minRuns=" + work.Result.minimizerRuns
			+ (string.IsNullOrEmpty(work.Result.truncationReason) ? "" : " ddminStop=" + work.Result.truncationReason)
			+ " elapsed=" + ElapsedSeconds(itemStart).ToString("0.00") + "s"
			+ " | overall scanned=" + report.scanned + " infinite=" + report.infinite + ")");
	}

	/// <summary>Runs one candidate: loop detection (fatigue off), then bounded ddmin, then a harm telemetry pass.</summary>
	private static void ScanCandidate(Candidate candidate, List<GameObject> cardPrefabs, DeckResult result,
		int[] seeds, int dummySize, int dummyHp, RunBudgetSim.Options sourceOptions, ScanLimits limits,
		Func<bool> shouldStop)
	{
		limits = NormalizeLimits(limits);
		RunBudgetSim.Options boundedOptions = BuildBoundedDetectionOptions(sourceOptions);
		double minimizerSeconds = limits.MinimizerMaxSecondsPerCandidate == 0
			? DefaultMinimizerSecondsPerCandidate
			: limits.MinimizerMaxSecondsPerCandidate;

		var deck = ScriptableObject.CreateInstance<DeckSO>();
		deck.name = "scan-" + (candidate.DeckId > 0 ? candidate.DeckId.ToString() : candidate.Label);
		deck.deck = new List<GameObject>(cardPrefabs);
		try
		{
			BudgetTripReport trip = RunBudgetSim.RunVsDummy(deck, dummySize, dummyHp, seeds[0], boundedOptions);
			result.reveals = trip.TotalReveals;
			result.rounds = trip.Rounds;
			result.repeats = trip.MaxSightingsOfOneArrangement;
			result.cycles = trip.TripCycles;
			result.period = trip.TripPeriod;
			result.roundStarved = trip.TripRoundStarved;
			result.unbounded = trip.SuspectedInfinite;
			result.peakCascadeWork = trip.PeakCascadeWork;

			if (!trip.SuspectedInfinite)
			{
				if (trip.WorkExplosionTripped)
				{
					ScanWorkExplosionBranch(deck, cardPrefabs, candidate, result, seeds, dummySize, dummyHp,
						boundedOptions, limits, minimizerSeconds, shouldStop);
				}
				else
				{
					result.status = StatusClean;
				}
				return;
			}

			Debug.Log("[InfinityBatchScan] " + candidate.Label
				+ ": loop tripped — starting ddmin (seeds=" + seeds.Length
				+ ", maxRuns=" + limits.MinimizerMaxRuns
				+ ", maxSec=" + (minimizerSeconds > 0 ? minimizerSeconds.ToString("0.#") : "unbounded") + ")");
			MinimizeResult minimized = ComboMinimizer.Minimize(deck, seeds, dummySize, dummyHp, boundedOptions,
				limits.MinimizerMaxRuns, minimizerSeconds, shouldStop);
			result.oneMinimal = minimized.IsOneMinimal;
			result.truncated = minimized.Truncated;
			result.multiSeedStable = minimized.MultiSeedStable;
			result.minimizerRuns = minimized.RunsPerformed;
			result.truncationReason = minimized.TruncationReason ?? "";
			if (minimized.StrippedCards != null && minimized.StrippedCards.Count > 0)
			{
				result.strippedCards = minimized.StrippedIds();
				result.stripVerified = minimized.StripVerified;
			}
			result.status = StatusInfinite;

			// Skip extra telemetry once cancelled/time-sliced so the pump can yield promptly.
			if (shouldStop != null && shouldStop()) return;

			// Telemetry: the same deck under PRODUCTION parameters. Fatigue injects inert cards that
			// break the arrangement, so this is the "how visible is the harm" reading, not a verdict
			// (§16.3) — a deck that only trips here is not a thing: fatigue interrupts loops, it
			// cannot manufacture one, which is why the detection pass is the one that gates.
			// Production() is itself hard-bounded by the real L0 guard caps (1500 total reveals).
			BudgetTripReport production = RunBudgetSim.RunVsDummy(deck, dummySize, dummyHp, seeds[0],
				RunBudgetSim.Options.Production());
			result.productionTripped = production.SuspectedInfinite;
			result.productionRepeats = production.MaxSightingsOfOneArrangement;
			result.productionReveals = production.TotalReveals;

			// Reuse the runtime pipeline's builder so a scan entry has exactly the shape a live
			// report has (roles evidence included). The verdict is the EnemyDeck leg by
			// construction: this deck looped against an inert dummy, i.e. on its own.
			var attribution = new InfinityAttributionResult
			{
				OwnerDeckName = "batch-scan",
				EnemyDeckName = candidate.Label,
				Seed = seeds[0],
				Responsibility = InfinityResponsibility.EnemyDeck,
				EnemyVsDummy = trip,
			};
			LoopReport report = LoopReportBuilder.Build(attribution, minimized, seeds, trip);
			result.reportJson = report.ToJson();
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(deck);
		}
	}

	/// <summary>
	/// Branch 2 for a candidate that tripped the single-reveal cascade work budget without tripping
	/// criterion v2 (plan-cascade-work-budget-cap-2026-12-27, route A): extract the minimal explosion
	/// core with ddmin using WorkExplosionTripped as the predicate, and promote to StatusInfinite only
	/// when it passes the full proof bar (1-minimal, untruncated, multi-seed stable on proofSeeds, and
	/// a final re-verification of the minimized set itself) AND also trips WorkExplosionTripped under
	/// Production() parameters on every proofSeed. Isolation-only explosions (fatigue off, 100M-HP
	/// dummy) do not hang real clients, so they must not enter combos (user ruling 2026-12-27).
	/// Unproven candidates land in StatusUnresolved with workExplosionProven=false and no reportJson,
	/// never StatusClean.
	/// </summary>
	private static void ScanWorkExplosionBranch(DeckSO deck, List<GameObject> cardPrefabs,
		Candidate candidate, DeckResult result, int[] seeds, int dummySize, int dummyHp,
		RunBudgetSim.Options boundedOptions, ScanLimits limits, double minimizerSeconds, Func<bool> shouldStop)
	{
		result.workExplosionCandidate = true;
		result.workExplosionProven = false;
		result.productionWorkExplosion = false;

		int[] proofSeeds = null;
		if (RunsWorkExplosionOnAllSeeds(cardPrefabs, seeds, dummySize, dummyHp, boundedOptions))
		{
			proofSeeds = (int[])seeds.Clone();
		}
		else
		{
			var found = new List<int>();
			for (int s = 1; s <= 64 && found.Count < 2; s++)
			{
				if (shouldStop != null && shouldStop()) break;
				if (System.Array.IndexOf(seeds, s) >= 0 || found.Contains(s)) continue;
				if (RunsWorkExplosionOnAllSeeds(cardPrefabs, new[] { s }, dummySize, dummyHp, boundedOptions))
				{
					found.Add(s);
				}
			}
			if (found.Count >= 2) proofSeeds = found.ToArray();
		}

		if (proofSeeds == null)
		{
			result.status = StatusUnresolved;
			result.truncationReason = "cascade-work explosion not reproducible on 2 seeds";
			return;
		}

		Debug.Log("[InfinityBatchScan] " + candidate.Label
			+ ": cascade-work explosion tripped (peakWork=" + result.peakCascadeWork + ") — starting ddmin (seeds="
			+ string.Join(",", proofSeeds) + ", maxRuns=" + limits.MinimizerMaxRuns
			+ ", maxSec=" + (minimizerSeconds > 0 ? minimizerSeconds.ToString("0.#") : "unbounded") + ")");
		MinimizeResult minimized = ComboMinimizer.Minimize(deck, proofSeeds, dummySize, dummyHp, boundedOptions,
			limits.MinimizerMaxRuns, minimizerSeconds, shouldStop, r => r.WorkExplosionTripped);
		result.oneMinimal = minimized.IsOneMinimal;
		result.truncated = minimized.Truncated;
		result.multiSeedStable = minimized.MultiSeedStable;
		result.minimizerRuns = minimized.RunsPerformed;
		result.truncationReason = minimized.TruncationReason ?? "";
		if (minimized.StrippedCards != null && minimized.StrippedCards.Count > 0)
		{
			result.strippedCards = minimized.StrippedIds();
			result.stripVerified = minimized.StripVerified;
		}

		bool proven = minimized.IsOneMinimal && !minimized.Truncated && minimized.MultiSeedStable
			&& minimized.Cards != null && minimized.Cards.Count > 0;
		BudgetTripReport minimalTrip = null;
		if (proven)
		{
			var minimalDeck = ScriptableObject.CreateInstance<DeckSO>();
			minimalDeck.name = "scan-work-explosion-minimal";
			minimalDeck.deck = new List<GameObject>(minimized.Cards);
			var prodOptions = RunBudgetSim.Options.Production();
			prodOptions.CascadeWorkPerCascade = boundedOptions.CascadeWorkPerCascade;
			try
			{
				for (int i = 0; i < proofSeeds.Length; i++)
				{
					if (shouldStop != null && shouldStop()) { proven = false; break; }
					var mr = RunBudgetSim.RunVsDummy(minimalDeck, dummySize, dummyHp, proofSeeds[i], boundedOptions);
					if (!mr.WorkExplosionTripped) { proven = false; break; }
					if (i == 0) minimalTrip = mr;

					var pmr = RunBudgetSim.RunVsDummy(minimalDeck, dummySize, dummyHp, proofSeeds[i], prodOptions);
					if (!pmr.WorkExplosionTripped)
					{
						proven = false;
						result.truncationReason = "work-explosion minimum did not reproduce under Production() parameters on seed " + proofSeeds[i];
						break;
					}
				}
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(minimalDeck);
			}
			result.productionWorkExplosion = proven;
		}

		if (!proven || minimalTrip == null)
		{
			result.status = StatusUnresolved;
			if (string.IsNullOrEmpty(result.truncationReason))
				result.truncationReason = "work-explosion minimum proof or final re-verification did not pass";
			return;
		}

		result.status = StatusInfinite;
		result.workExplosionProven = true;
		result.unbounded = false;

		if (shouldStop != null && shouldStop()) return;

		BudgetTripReport production = RunBudgetSim.RunVsDummy(deck, dummySize, dummyHp, proofSeeds[0],
			RunBudgetSim.Options.Production());
		result.productionTripped = production.SuspectedInfinite;
		result.productionRepeats = production.MaxSightingsOfOneArrangement;
		result.productionReveals = production.TotalReveals;

		var attribution = new InfinityAttributionResult
		{
			OwnerDeckName = "batch-scan",
			EnemyDeckName = candidate.Label,
			Seed = proofSeeds[0],
			Responsibility = InfinityResponsibility.EnemyDeck,
			EnemyVsDummy = minimalTrip,
		};
		LoopReport report = LoopReportBuilder.Build(attribution, minimized, proofSeeds, minimalTrip, true, true);
		report.tripSignal = report.tripSignal + " seeds=" + string.Join(",", proofSeeds);
		result.reportJson = report.ToJson();
	}

	private static bool RunsWorkExplosionOnAllSeeds(List<GameObject> cards, IList<int> seeds,
		int dummySize, int dummyHp, RunBudgetSim.Options options)
	{
		if (cards == null || cards.Count == 0 || seeds == null || seeds.Count == 0) return false;
		var temp = ScriptableObject.CreateInstance<DeckSO>();
		temp.name = "work-explosion-probe";
		temp.deck = new List<GameObject>(cards);
		try
		{
			foreach (int seed in seeds)
			{
				if (!RunBudgetSim.RunVsDummy(temp, dummySize, dummyHp, seed, options).WorkExplosionTripped)
					return false;
			}
			return true;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(temp);
		}
	}

	/// <summary>Live non-blocking scan handle returned by StartInteractiveScan.</summary>
	public sealed class InteractiveScanSession
	{
		public ScanReport Report;
		public bool Active;
		public bool CancelRequested;
		public string FinalReportPath;
		public string PartialReportPath;
		public int TotalSimCandidates;
		public int CompletedSimCandidates;

		internal List<WorkItem> Work;
		internal int NextWorkIndex;
		internal long StartTimestamp;
		internal int DummySize;
		internal int DummyHp;
		internal int[] Seeds;
		internal RunBudgetSim.Options Options;
		internal ScanLimits Limits;

		public void Cancel()
		{
			CancelRequested = true;
		}
	}

	private static InteractiveScanSession _activeSession;
	public static InteractiveScanSession ActiveSession => _activeSession;

	/// <summary>
	/// Non-blocking scan driver: runs on EditorApplication.update with at most PumpTickBudgetSeconds
	/// of simulation per editor callback, then yields to Unity's main loop so window messages,
	/// repaint and MCP bridge pings are serviced while the scan progresses. One sim is indivisible
	/// (bounded by ScanGuardTotal reveals / ScanMaxIterations); ddmin stops on cancel or
	/// MinimizerMaxSecondsPerCandidate between individual sim runs. Checkpoints overwrite
	/// PartialScanFileName after every candidate. Returns null when there is no candidate input,
	/// or the already-running session if one exists.
	/// </summary>
	public static InteractiveScanSession StartInteractiveScan(List<Candidate> candidates = null,
		int[] seeds = null, RunBudgetSim.Options options = null, bool includeFlagged = false, ScanLimits limits = null)
	{
		if (EditorApplication.isPlaying)
		{
			throw new InvalidOperationException(
				"[InfinityBatchScan] refusing to scan while the editor is in Play mode: the headless rig cleans up the live singletons.");
		}
		if (Application.isBatchMode)
		{
			throw new InvalidOperationException(
				"[InfinityBatchScan] StartInteractiveScan relies on EditorApplication.update ticks, which -batchmode -quit can exit before completing; use Run or ScanFromBatch synchronously in batch mode.");
		}
		if (_activeSession != null && _activeSession.Active)
		{
			Debug.LogWarning("[InfinityBatchScan] a non-blocking scan is already active ("
				+ _activeSession.CompletedSimCandidates + "/" + _activeSession.TotalSimCandidates
				+ ") — returning the existing session instead of running two rigs over shared singletons");
			return _activeSession;
		}

		limits = NormalizeLimits(limits);
		seeds = (seeds == null || seeds.Length == 0) ? DefaultSeeds : seeds;
		long startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();

		var warnings = new List<string>();
		List<Candidate> resolvedCandidates = candidates ?? LoadDefaultCandidates(warnings);
		if (resolvedCandidates.Count == 0) return null;

		ScanReport report;
		List<WorkItem> allSimWork = Prepare(resolvedCandidates, warnings, seeds,
			InfinityAttribution.DefaultDummySize, InfinityAttribution.DefaultDummyHp,
			options, includeFlagged, limits.WritePartialReport, out report);

		// Slice over the deduplicated sim queue so indices are stable and never simulate beyond the slice.
		int startIndex = Mathf.Clamp(limits.StartIndex, 0, allSimWork.Count);
		int count = allSimWork.Count - startIndex;
		if (limits.MaxCandidates > 0) count = Mathf.Min(count, limits.MaxCandidates);
		var sliceWork = new List<WorkItem>();
		for (int i = 0; i < count; i++) sliceWork.Add(allSimWork[startIndex + i]);

		var session = new InteractiveScanSession
		{
			Report = report,
			Active = sliceWork.Count > 0,
			Work = sliceWork,
			NextWorkIndex = 0,
			StartTimestamp = startTimestamp,
			DummySize = report.dummySize,
			DummyHp = report.dummyHp,
			Seeds = seeds,
			Options = options,
			Limits = limits,
			TotalSimCandidates = sliceWork.Count,
			CompletedSimCandidates = 0,
		};

		if (!session.Active)
		{
			Recount(report);
			report.elapsedSeconds = ElapsedSeconds(startTimestamp);
			if (limits.WriteReportOnComplete)
			{
				report.finalReportPath = WriteReport(report);
				session.FinalReportPath = report.finalReportPath;
			}
			session.PartialReportPath = PartialReportPath();
			ClearPartialReportIfComplete(report);
			Debug.Log("[InfinityBatchScan] nothing to simulate (all candidates skipped/deduped/unresolved): "
				+ report.skippedFlagged + " flagged, " + report.deduped + " duplicate, " + report.unresolved + " unresolved");
			return session;
		}

		_activeSession = session;
		EditorApplication.update += PumpInteractiveScan;
		Debug.Log("[InfinityBatchScan] non-blocking scan started: " + sliceWork.Count
			+ " sim candidates in slice (of " + allSimWork.Count + " sim candidates total); yielding between slices (menu Tools/Infinity/Cancel Active Scan to stop early). "
			+ "Checkpoint: " + PartialReportPath());
		return session;
	}

	private static void PumpInteractiveScan()
	{
		InteractiveScanSession session = _activeSession;
		if (session == null || !session.Active)
		{
			EditorApplication.update -= PumpInteractiveScan;
			return;
		}

		try
		{
			if (EditorApplication.isPlaying)
			{
				FinishInteractiveScan(session, true, "editor entered Play mode");
				return;
			}

			long tickStart = System.Diagnostics.Stopwatch.GetTimestamp();
			Func<bool> stopRequested = () => session.CancelRequested || (session.Limits.MaxSeconds > 0
				&& ElapsedSeconds(session.StartTimestamp) >= session.Limits.MaxSeconds);

			while (session.NextWorkIndex < session.Work.Count && !stopRequested())
			{
				int idx = session.NextWorkIndex;
				session.NextWorkIndex++;
				// Log queue-relative index (StartIndex + idx) so logs line up with the full sim queue.
				RunSingleCandidate(session.Work[idx], session.Limits.StartIndex + idx,
					Mathf.Max(session.TotalSimCandidates + session.Limits.StartIndex, session.Limits.StartIndex + idx + 1),
					session.Seeds, session.DummySize, session.DummyHp, session.Options, session.Limits,
					stopRequested, session.Report, session.Limits.WritePartialReport);
				session.CompletedSimCandidates++;

				if (ElapsedSeconds(tickStart) >= PumpTickBudgetSeconds) break;
			}

			if (session.NextWorkIndex >= session.Work.Count || stopRequested())
			{
				bool userCancelled = session.CancelRequested;
				string reason = userCancelled ? "cancelled by user"
					: (stopRequested() ? "slice time budget reached" : "complete");
				FinishInteractiveScan(session, userCancelled, reason);
			}
		}
		catch (Exception error)
		{
			Debug.LogException(error);
			FinishInteractiveScan(session, true, "exception: " + error.Message);
		}
	}

	private static void FinishInteractiveScan(InteractiveScanSession session, bool userCancelled, string reason)
	{
		EditorApplication.update -= PumpInteractiveScan;
		if (ReferenceEquals(_activeSession, session)) _activeSession = null;

		session.Active = false;
		session.Report.cancelled = userCancelled;
		Recount(session.Report);
		session.Report.elapsedSeconds = ElapsedSeconds(session.StartTimestamp);

		if (session.Limits.WriteReportOnComplete)
		{
			// Always write the canonical report (holding every finished verdict plus explicit pending
			// rows), and keep the fixed partial checkpoint around ONLY for incomplete runs.
			session.FinalReportPath = WriteReport(session.Report);
			session.Report.finalReportPath = session.FinalReportPath;
			session.PartialReportPath = PartialReportPath();
			if (session.Report.partial || session.Report.cancelled) WritePartialReport(session.Report);
			else ClearPartialReportIfComplete(session.Report);
		}

		string reportNote = string.IsNullOrEmpty(session.FinalReportPath)
			? "report file writing disabled (WriteReportOnComplete=false)"
			: ((session.Report.partial || session.Report.cancelled)
				? "INCOMPLETE (unrun rows status=pending; report at " + session.FinalReportPath + ")"
				: "complete report written: " + session.FinalReportPath);

		Debug.Log("[InfinityBatchScan] non-blocking scan finished (" + reason + "): "
			+ session.Report.scanned + " scanned, " + session.Report.infinite + " infinite, "
			+ session.Report.clean + " clean, " + session.Report.unresolved + " unresolved, "
			+ session.Report.skippedFlagged + " already flagged, " + session.Report.deduped + " duplicate(s), "
			+ reportNote + " in " + session.Report.elapsedSeconds.ToString("0.0") + "s");
	}


	/// <summary>Server dump first, then the local recorded decks. Missing inputs are warnings, not failures.</summary>
	public static List<Candidate> LoadDefaultCandidates(List<string> warnings)
	{
		var candidates = new List<Candidate>();
		candidates.AddRange(LoadDumpedDecks(warnings));
		candidates.AddRange(LoadRecordedDecks(warnings));
		return candidates;
	}

	/// <summary>Reads tools/outputs/decks_current.json (written by tools/outputs/dump_decks.py).</summary>
	public static List<Candidate> LoadDumpedDecks(List<string> warnings)
	{
		var candidates = new List<Candidate>();
		string path = Path.Combine(ProjectRoot(), DumpedDecksPath);
		if (!File.Exists(path))
		{
			if (warnings != null)
			{
				warnings.Add("no server deck dump at " + DumpedDecksPath
					+ " — run tools/outputs/dump_decks.py --prod first (local recorded decks still scanned)");
			}
			return candidates;
		}

		DumpedDecks dumped = null;
		try
		{
			dumped = JsonUtility.FromJson<DumpedDecks>(File.ReadAllText(path, Encoding.UTF8));
		}
		catch (Exception error)
		{
			if (warnings != null) warnings.Add("deck dump unreadable (" + error.Message + ")");
			return candidates;
		}
		if (dumped == null || dumped.decks == null) return candidates;

		foreach (DumpedDeck deck in dumped.decks)
		{
			if (deck == null || deck.cardTypeIDs == null || deck.cardTypeIDs.Count == 0) continue;
			candidates.Add(new Candidate
			{
				DeckId = deck.deckId,
				Label = "deck " + deck.deckId + " (" + deck.username + ", " + deck.gameVersion
					+ ", session " + deck.sessionNum + ")",
				GameVersion = deck.gameVersion,
				CardTypeIDs = deck.cardTypeIDs,
				Source = "server",
				AlreadyFlagged = deck.flag != 0,
			});
		}
		return candidates;
	}

	/// <summary>Every DeckSO under Assets/SORefs/Decks/Recorded (dev test decks; no server row to flag).</summary>
	public static List<Candidate> LoadRecordedDecks(List<string> warnings)
	{
		var candidates = new List<Candidate>();
		if (!AssetDatabase.IsValidFolder(RecordedDecksRoot))
		{
			if (warnings != null) warnings.Add("no recorded deck folder at " + RecordedDecksRoot);
			return candidates;
		}

		foreach (string guid in AssetDatabase.FindAssets("t:DeckSO", new[] { RecordedDecksRoot }))
		{
			string assetPath = AssetDatabase.GUIDToAssetPath(guid);
			var deck = AssetDatabase.LoadAssetAtPath<DeckSO>(assetPath);
			if (deck == null || deck.deck == null || deck.deck.Count == 0) continue;

			var ids = new List<string>();
			foreach (GameObject card in deck.deck)
			{
				if (card == null) continue;
				var script = card.GetComponent<CardScript>();
				if (script == null) continue;
				ids.Add(!string.IsNullOrEmpty(script.cardTypeID) ? script.cardTypeID : script.name);
			}
			if (ids.Count == 0) continue;

			candidates.Add(new Candidate
			{
				DeckId = 0,
				Label = deck.name,
				GameVersion = Application.version,
				CardTypeIDs = ids,
				Source = "recorded",
			});
		}
		return candidates;
	}


	/// <summary>
	/// cardTypeID -> prefab, scanning every card prefab in the project. There is no reusable
	/// editor-side resolver (DeckSaver's is runtime and pool-driven, so a card the pool does not
	/// list would silently be "unknown"), so this mirrors CardTypeIDValidator's AssetDatabase scan.
	/// </summary>
	public static Dictionary<string, GameObject> BuildCardPrefabMap(List<string> warnings)
	{
		var map = new Dictionary<string, GameObject>();
		foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { CardsRoot }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab == null) continue;
			var script = prefab.GetComponent<CardScript>();
			if (script == null) continue;

			string typeID = !string.IsNullOrEmpty(script.cardTypeID) ? script.cardTypeID : prefab.name;
			if (string.IsNullOrEmpty(typeID)) continue;

			if (map.ContainsKey(typeID))
			{
				if (warnings != null) warnings.Add("duplicate cardTypeID '" + typeID + "' — keeping " + path);
				continue;
			}
			map[typeID] = prefab;
		}
		return map;
	}


	private static string ProjectRoot()
	{
		// Application.dataPath = <project>/Assets
		return Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
	}

	public static string WriteReport(ScanReport report)
	{
		string dir = Path.Combine(ProjectRoot(), OutputDir);
		Directory.CreateDirectory(dir);
		string stamp = report.generatedUtc.Replace(":", "-").Replace(".", "-");
		string jsonPath = Path.Combine(dir, "infinity_scan_" + stamp + ".json");
		File.WriteAllText(jsonPath, JsonUtility.ToJson(report, true), new UTF8Encoding(false));
		File.WriteAllText(Path.Combine(dir, "infinity_scan_" + stamp + ".md"), ToMarkdown(report), new UTF8Encoding(false));
		Debug.Log("[InfinityBatchScan] report written: " + jsonPath);
		return jsonPath;
	}

	public static string ToMarkdown(ScanReport report)
	{
		var sb = new StringBuilder();
		sb.Append("# Infinity batch scan — ").AppendLine(report.generatedUtc);
		sb.AppendLine();
		sb.Append("- candidates: ").Append(report.candidates)
			.Append(" | scanned: ").Append(report.scanned)
			.Append(" | **infinite: ").Append(report.infinite).Append("**")
			.Append(" (proven: ").Append(CountProven(report)).Append(" / unproven: ").Append(report.infinite - CountProven(report)).Append(")")
			.Append(" | clean: ").Append(report.clean)
			.Append(" | unresolved: ").Append(report.unresolved)
			.Append(" | already flagged: ").Append(report.skippedFlagged)
			.Append(" | duplicates: ").Append(report.deduped).AppendLine();
		sb.Append("- dummy: ").Append(report.dummySize).Append(" cards @ ").Append(report.dummyHp).Append(" HP");
		sb.Append(" | seeds: ").Append(string.Join(",", Array.ConvertAll(report.seeds, s => s.ToString())));
		sb.Append(" | unity: ").AppendLine(report.unityVersion);
		sb.AppendLine();

		if (report.warnings != null && report.warnings.Count > 0)
		{
			sb.AppendLine("## Warnings");
			foreach (string warning in report.warnings) sb.Append("- ").AppendLine(warning);
			sb.AppendLine();
		}

		sb.AppendLine("## Infinite — proven minimum (unbounded or work-explosion proven + 1-minimal + multi-seed; postable: tools/outputs/post_loop_reports.js)");
		AppendRows(sb, report, StatusInfinite, IsProven);
		sb.AppendLine("## Infinite — unproven (NOT posted by default: not proven hazard source, single-seed, or ddmin found no 1-minimal core)");
		AppendRows(sb, report, StatusInfinite, deck => !IsProven(deck));
		sb.AppendLine("## Already flagged on the server (skipped)");
		AppendRows(sb, report, StatusAlreadyFlagged, null);
		sb.AppendLine("## Unresolved (unproven work-explosion, unresolved card type id, or exception — never auto-posted)");
		AppendRows(sb, report, StatusUnresolved, null);
		sb.AppendLine("## Clean");
		AppendRows(sb, report, StatusClean, null);
		return sb.ToString();
	}

	/// <summary>
	/// The ingest gate, mirrored by post_loop_reports.js: a proven hazard source — either unbounded
	/// (criterion v2: a periodic run the round boundary did not reset) or workExplosionProven
	/// (single-reveal cascade work budget tripped on every reproSeed both without and with
	/// production fatigue/HP parameters) — that is also 1-minimal, multi-seed stable and untruncated.
	/// </summary>
	public static bool IsProven(DeckResult deck)
	{
		return deck != null && (deck.unbounded || deck.workExplosionProven) && deck.oneMinimal && !deck.truncated && deck.multiSeedStable;
	}

	private static int CountProven(ScanReport report)
	{
		int count = 0;
		foreach (DeckResult deck in report.decks)
		{
			if (deck.status == StatusInfinite && IsProven(deck)) count++;
		}
		return count;
	}

	private static void AppendRows(StringBuilder sb, ScanReport report, string status, Func<DeckResult, bool> predicate)
	{
		int count = 0;
		sb.AppendLine();
		sb.AppendLine("| deck | source | cards | reveals | rounds | cycles | starved | repeats | 1-min | truncated | multi-seed | unbounded | work-exp | prod trip | prod repeats |");
		sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
		foreach (DeckResult deck in report.decks)
		{
			if (deck.status != status) continue;
			if (predicate != null && !predicate(deck)) continue;
			count++;
			sb.Append("| ").Append(deck.deckId > 0 ? deck.deckId.ToString() : deck.label)
				.Append(" | ").Append(deck.source)
				.Append(" | ").Append(deck.cards != null ? string.Join(",", deck.cards) : "")
				.Append(" | ").Append(deck.reveals)
				.Append(" | ").Append(deck.rounds)
				.Append(" | ").Append(deck.cycles).Append("(p=").Append(deck.period).Append(")")
				.Append(" | ").Append(deck.roundStarved)
				.Append(" | ").Append(deck.repeats)
				.Append(" | ").Append(deck.oneMinimal)
				.Append(" | ").Append(deck.truncated)
				.Append(" | ").Append(deck.multiSeedStable)
				.Append(" | ").Append(deck.unbounded)
				.Append(" | ").Append(deck.workExplosionProven)
				.Append(" | ").Append(deck.productionTripped)
				.Append(" | ").Append(deck.productionRepeats).AppendLine(" |");
		}
		if (count == 0) sb.AppendLine("(none)");
		sb.AppendLine();
	}

	/// <summary>Multiset key: sorted card ids, joined. Two decks with the same key loop identically.</summary>
	public static string ContentKey(List<string> cardTypeIDs)
	{
		var sorted = new List<string>(cardTypeIDs);
		sorted.Sort(StringComparer.Ordinal);
		return string.Join("|", sorted.ToArray());
	}


	/// <summary>
	/// One deck's loop made readable: the minimal set, the reveal sequence, and the shortest
	/// repeating window found in it. The hash proves a repeat; this shows WHAT repeats.
	/// </summary>
	[Serializable]
	public class RingTrace
	{
		public int deckId;
		public string label;
		public string status;
		public string[] minimalSet;
		public int reveals;
		public int rounds;
		public int repeats;
		public int tripHashRepeats;
		public int period;
		public int periodRepeats;
		public string[] window;
		public string[] tail;
		public string[] roles;
		/// <summary>
		/// Where the tripping arrangement recurred, as reveal indices, plus the gap sizes. A tight
		/// ring shows consecutive indices; a wide ring (decks 88/89) shows recurrences with other
		/// reveals in between — "repeats = 65" never meant "65 in a row".
		/// </summary>
		public int[] recurrenceIndices;
		public string recurrenceGaps;
		public int tripHashRepeatsInRound;
	}

	[Serializable]
	public class RingTraceReport
	{
		public string generatedUtc;
		public int dummySize;
		public int dummyHp;
		public int periodSeeds;
		public List<RingTrace> rings = new List<RingTrace>();
	}

	/// <summary>
	/// Traces the rings of the decks in the newest scan report: for each entry the scanner called
	/// infinite, re-run its MINIMAL set (that is the ring — the full deck is just padding) with the
	/// reveal trace on, then find the repeating window. Report only, like the scan itself.
	/// Slicing a run is supported through the overloads that take a caller-supplied ScanReport or
	/// candidate list, so a long scan can be driven in short, observable steps.
	/// </summary>
	[MenuItem("Tools/Infinity/Trace Rings From Last Scan")]
	public static void TraceRingsFromMenu()
	{
		string path = TraceRingsFromLastScan(null, DefaultSeeds,
			InfinityAttribution.DefaultDummySize, InfinityAttribution.DefaultDummyHp, null, true);
		Debug.Log("[InfinityBatchScan] ring trace " + (path != null ? "written: " + path : "skipped (no scan report)"));
	}

	public static string TraceRingsFromLastScan(ScanReport scan, int[] seeds, int dummySize, int dummyHp,
		RunBudgetSim.Options options, bool writeReport)
	{
		if (EditorApplication.isPlaying)
		{
			throw new InvalidOperationException(
				"[InfinityBatchScan] refusing to trace while the editor is in Play mode: the rig cleans up the live singletons.");
		}
		if (scan == null) scan = LoadNewestScanReport();
		if (scan == null || scan.decks == null)
		{
			Debug.LogWarning("[InfinityBatchScan] no scan report to trace — run the batch scan first");
			return null;
		}

		options = (options ?? RunBudgetSim.Options.LoopDetection()).Clone();
		// The trace wants the LOOP, not the engine's fatigue clock — with the reveal-count clock
		// running, the engine injects SYSTEM_FATIGUE cards every few reveals and a period search
		// latches onto that cadence instead (measured 2026-09-19: period 1 "O:SYSTEM_FATIGUE" for a
		// deck whose real ring is CURSE_GARDENER <-> RELIC_CURSE_REVIVAL). LoopDetection already
		// turns fatigue off; this line keeps the trace correct even if a caller passes its own.
		options.EnableOvertimeFatigue = false;
		options.RecordRevealTrace = true;
		if (seeds == null || seeds.Length == 0) seeds = DefaultSeeds;

		List<string> warnings = null;
		Dictionary<string, GameObject> prefabs = BuildCardPrefabMap(warnings);

		var report = new RingTraceReport
		{
			generatedUtc = DateTime.UtcNow.ToString("o"),
			dummySize = dummySize,
			dummyHp = dummyHp,
			periodSeeds = seeds.Length,
		};

		foreach (DeckResult deck in scan.decks)
		{
			if (deck.status != StatusInfinite || string.IsNullOrEmpty(deck.reportJson)) continue;

			var payload = JsonUtility.FromJson<LoopReport>(deck.reportJson);
			List<string> minimal = payload != null && payload.mySide != null && payload.mySide.Length > 0
				? new List<string>(payload.mySide)
				: new List<string>(deck.cards);

			var entry = new RingTrace
			{
				deckId = deck.deckId,
				label = deck.label,
				status = IsProven(deck) ? "proven" : "unproven",
				minimalSet = minimal.ToArray(),
				repeats = deck.repeats,
				roles = payload != null ? payload.roles : new string[0],
			};

			var prefabList = new List<GameObject>();
			bool resolved = true;
			foreach (string typeID in minimal)
			{
				if (prefabs.TryGetValue(typeID, out GameObject prefab) && prefab != null) prefabList.Add(prefab);
				else { resolved = false; break; }
			}
			if (!resolved)
			{
				entry.period = 0;
				entry.window = new string[] { "(a card in the minimal set has no prefab)" };
				report.rings.Add(entry);
				continue;
			}

			var traceDeck = ScriptableObject.CreateInstance<DeckSO>();
			traceDeck.name = "ring-" + (deck.deckId > 0 ? deck.deckId.ToString() : deck.label);
			traceDeck.deck = prefabList;
			try
			{
				BudgetTripReport trip = RunBudgetSim.RunVsDummy(traceDeck, dummySize, dummyHp, seeds[0], options);
				entry.reveals = trip.TotalReveals;
				entry.rounds = trip.Rounds;
				entry.tripHashRepeats = trip.MaxSightingsOfOneArrangement;

				List<string> trace = trip.RevealTrace;
				int periodRepeats = 0;
				entry.period = FindTailPeriod(trace, out periodRepeats);
				entry.periodRepeats = periodRepeats;
				entry.window = periodRepeats > 0
					? Slice(trace, trace.Count - entry.period, trace.Count)
					: new string[0];
				entry.tail = Slice(trace, Math.Max(0, trace.Count - 3 * Math.Max(entry.period, 8)), trace.Count);

				// Recurrence of the TRIPPING arrangement (not just any adjacent period): the flag
				// criterion counts these, and their spacing is what separates a tight ring from a
				// wide one — a wide loop still trips, with unrelated reveals in between.
				var indices = new List<int>();
				for (int i = 0; i < trip.RevealHashes.Count; i++)
				{
					if (trip.RevealHashes[i] == trip.TripHash) indices.Add(i);
				}
				entry.recurrenceIndices = indices.ToArray();
				entry.tripHashRepeatsInRound = trip.MaxSightingsOfOneArrangement;
				var gaps = new List<string>();
				for (int i = 1; i < indices.Count && gaps.Count < 24; i++) gaps.Add((indices[i] - indices[i - 1]).ToString());
				entry.recurrenceGaps = string.Join(",", gaps.ToArray());
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(traceDeck);
			}

			report.rings.Add(entry);
			Debug.Log("[InfinityBatchScan] ring " + entry.label + ": period=" + entry.period
				+ " x" + entry.periodRepeats + " reveals=" + entry.reveals);
		}

		if (!writeReport) return null;

		string dir = Path.Combine(ProjectRoot(), OutputDir);
		Directory.CreateDirectory(dir);
		string stamp = report.generatedUtc.Replace(":", "-").Replace(".", "-");
		string jsonPath = Path.Combine(dir, "infinity_rings_" + stamp + ".json");
		File.WriteAllText(jsonPath, JsonUtility.ToJson(report, true), new UTF8Encoding(false));
		File.WriteAllText(Path.Combine(dir, "infinity_rings_" + stamp + ".md"), RingsToMarkdown(report), new UTF8Encoding(false));
		return jsonPath;
	}

	/// <summary>
	/// Shortest window that repeats back-to-back at the end of the trace, and how many times it
	/// does. A tail check (not a whole-trace check) on purpose: a pumping loop can ramp up before
	/// it settles into the repeat, and the settling point is the ring.
	/// </summary>
	public static int FindTailPeriod(List<string> trace, out int repeats)
	{
		repeats = 0;
		if (trace == null || trace.Count < 6) return 0;

		for (int p = 1; p <= trace.Count / 3; p++)
		{
			bool matches = true;
			for (int i = trace.Count - 2 * p; i < trace.Count - p; i++)
			{
				if (trace[i] != trace[i + p]) { matches = false; break; }
			}
			if (!matches) continue;

			int matched = 2 * p;
			for (int i = trace.Count - 2 * p - 1; i >= 0 && trace[i] == trace[i + p]; i--) matched++;
			repeats = matched / p;
			return p;
		}
		return 0;
	}

	private static string[] Slice(List<string> source, int from, int to)
	{
		if (source == null || from >= to) return new string[0];
		var slice = new List<string>();
		for (int i = Math.Max(0, from); i < to && i < source.Count; i++) slice.Add(source[i]);
		return slice.ToArray();
	}

	private static ScanReport LoadNewestScanReport()
	{
		string dir = Path.Combine(ProjectRoot(), OutputDir);
		if (!Directory.Exists(dir)) return null;
		string newest = null;
		foreach (string file in Directory.GetFiles(dir, "infinity_scan_*.json"))
		{
			if (newest == null || File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(newest)) newest = file;
		}
		if (newest == null) return null;
		try { return JsonUtility.FromJson<ScanReport>(File.ReadAllText(newest, Encoding.UTF8)); }
		catch (Exception error)
		{
			Debug.LogWarning("[InfinityBatchScan] scan report unreadable: " + error.Message);
			return null;
		}
	}

	public static string RingsToMarkdown(RingTraceReport report)
	{
		var sb = new StringBuilder();
		sb.Append("# Infinity ring traces — ").AppendLine(report.generatedUtc);
		sb.AppendLine();
		sb.Append("- dummy ").Append(report.dummySize).Append(" cards @ ").Append(report.dummyHp)
			.Append(" HP | each ring is the MINIMAL set alone (the full deck is padding)").AppendLine();
		sb.Append("- traced with overtime fatigue OFF, so the sequence shows the loop itself rather ")
			.AppendLine("than the fatigue clock that eventually stops it (the scan keeps production options)");
		sb.AppendLine();
		foreach (RingTrace ring in report.rings)
		{
			sb.Append("## deck ").Append(ring.deckId > 0 ? ring.deckId.ToString() : ring.label)
				.Append("  [").Append(ring.status).Append(']').AppendLine();
			sb.AppendLine();
			sb.Append("- minimal set: `").Append(string.Join("`, `", ring.minimalSet)).AppendLine("`");
			sb.Append("- reveals: ").Append(ring.reveals).Append(" | rounds: ").Append(ring.rounds)
				.Append(" | arrangement repeats (trip evidence): ").Append(ring.tripHashRepeats).AppendLine();
			if (ring.period > 0)
			{
				sb.Append("- **repeating window: period ").Append(ring.period).Append(", repeated x")
					.Append(ring.periodRepeats).Append("**").AppendLine();
				sb.AppendLine();
				sb.Append("  ```").AppendLine();
				sb.Append("  ").AppendLine(string.Join(" -> ", ring.window));
				sb.Append("  ```").AppendLine();
			}
			else
			{
				sb.Append("- no ADJACENT repeating window — the loop recurs with other reveals in between").AppendLine();
			}
			if (ring.recurrenceIndices != null && ring.recurrenceIndices.Length > 0)
			{
				sb.Append("- the tripping arrangement recurs at reveals [")
					.Append(string.Join(",", Array.ConvertAll(ring.recurrenceIndices, i => i.ToString()))).Append("]");
				if (ring.recurrenceIndices.Length > 24) sb.Append(" (first 24 shown)");
				sb.Append("; gaps between recurrences: ").Append(ring.recurrenceGaps).AppendLine();
			}
			if (ring.tail != null && ring.tail.Length > 0)
			{
				sb.AppendLine();
				sb.Append("  last ").Append(ring.tail.Length).Append(" reveals: `")
					.Append(string.Join(" ", ring.tail)).AppendLine("`");
			}
			if (ring.roles != null && ring.roles.Length > 0)
			{
				sb.AppendLine();
				sb.AppendLine("  binding evidence:");
				foreach (string role in ring.roles) sb.Append("  - `").Append(role).AppendLine("`");
			}
			sb.AppendLine();
		}
		return sb.ToString();
	}
}
