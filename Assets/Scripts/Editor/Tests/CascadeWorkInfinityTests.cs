using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Route A ingest-gate tests for cascade work-explosion evidence (plan-cascade-work-budget-cap-2026-12-27).
/// Verifies that ComboMinimizer predicate isolation, InfinityBatchScan branch selection and LoopReport
/// fields never confuse criterion v2 (`unbounded`) with single-cascade work explosions (`workExplosion`).
/// </summary>
public class CascadeWorkInfinityTests
{
	private const string HubDeckFolder = "Assets/SORefs/Decks/test decks/chain tests/4.0";

	[Test]
	public void LoopReportBuilder_WorkExplosionProof_SetsWorkExplosionWithoutUnbounded()
	{
		GameObject go = null;
		try
		{
			go = new GameObject("work-exp-role-probe");
			go.AddComponent<CardScript>();
			var minimized = new MinimizeResult
			{
				Cards = new List<GameObject> { go },
				IsOneMinimal = true,
				Truncated = false,
				MultiSeedStable = true,
			};
			var trip = new BudgetTripReport
			{
				WorkExplosionTripped = true,
				PeakCascadeWork = 12345,
				TotalReveals = 210,
			};
			var attribution = new InfinityAttributionResult
			{
				OwnerDeckName = "batch-scan",
				EnemyDeckName = "probe",
				Seed = 4242,
				Responsibility = InfinityResponsibility.EnemyDeck,
			};

			var proven = LoopReportBuilder.Build(attribution, minimized, new[] { 4242, 7 }, trip, true);
			Assert.IsTrue(proven.workExplosion);
			Assert.IsFalse(proven.unbounded, "workExplosion proof must not set unbounded");
			StringAssert.StartsWith("cascade-work-budget peakWork=12345", proven.tripSignal);
			CollectionAssert.AreEqual(new[] { 4242, 7 }, proven.reproSeeds);

			var roundTrip = JsonUtility.FromJson<LoopReport>(proven.ToJson());
			Assert.IsNotNull(roundTrip);
			Assert.IsTrue(roundTrip.workExplosion);
			Assert.IsFalse(roundTrip.unbounded);

			var defaultBuilt = LoopReportBuilder.Build(attribution, minimized, new[] { 4242 }, trip);
			Assert.IsFalse(defaultBuilt.workExplosion, "omitted workExplosionProof defaults to false");
			StringAssert.StartsWith("arrangement-cycle", defaultBuilt.tripSignal);
		}
		finally
		{
			if (go != null) UnityEngine.Object.DestroyImmediate(go);
		}
	}

	[Test]
	public void BatchScan_WorkExplosionCandidateWithTruncatedDdmin_NeverBecomesCleanOrProven()
	{
		var candidate = new InfinityBatchScan.Candidate
		{
			DeckId = 0,
			Label = "work-explosion-budget-starved",
			GameVersion = Application.version,
			Source = "test",
			CardTypeIDs = Deck40Ids(),
		};
		var options = RunBudgetSim.Options.LoopDetection();
		options.CascadeWorkPerCascade = 150;
		var limits = new InfinityBatchScan.ScanLimits
		{
			MaxCandidates = 1,
			MaxSeconds = 30,
			MinimizerMaxRuns = 1,
			MinimizerMaxSecondsPerCandidate = 10,
			WritePartialReport = false,
			WriteReportOnComplete = false,
		};

		var report = InfinityBatchScan.Run(new List<InfinityBatchScan.Candidate> { candidate },
			new[] { 4242, 7 }, InfinityAttribution.DefaultDummySize, InfinityAttribution.DefaultDummyHp,
			options, false, true, limits);

		Assert.IsNotNull(report);
		Assert.AreEqual(1, report.decks.Count, report.decks[0] != null ? report.decks[0].error : "");
		var row = report.decks[0];
		Assert.AreEqual(InfinityBatchScan.StatusUnresolved, row.status,
			"an unproven work-explosion candidate must never be reported clean: " + row.truncationReason);
		Assert.IsTrue(row.workExplosionCandidate);
		Assert.IsFalse(row.workExplosionProven);
		Assert.IsFalse(InfinityBatchScan.IsProven(row));
		Assert.IsTrue(string.IsNullOrEmpty(row.reportJson), "unproven rows must not emit a postable LoopReport payload");
	}

	[Test]
	public void BatchScan_Deck40WorkExplosion_PromotesToProvenInfiniteWithRouteAFields()
	{
		var candidate = new InfinityBatchScan.Candidate
		{
			DeckId = 0,
			Label = "deck40-work-explosion-proof",
			GameVersion = Application.version,
			Source = "test",
			CardTypeIDs = Deck40Ids(),
		};
		var options = RunBudgetSim.Options.LoopDetection();
		options.CascadeWorkPerCascade = 150;
		var limits = new InfinityBatchScan.ScanLimits
		{
			MaxCandidates = 1,
			MaxSeconds = 90,
			MinimizerMaxRuns = 120,
			MinimizerMaxSecondsPerCandidate = 30,
			WritePartialReport = false,
			WriteReportOnComplete = false,
		};

		var report = InfinityBatchScan.Run(new List<InfinityBatchScan.Candidate> { candidate },
			new[] { 4242, 7 }, InfinityAttribution.DefaultDummySize, InfinityAttribution.DefaultDummyHp,
			options, false, true, limits);

		Assert.IsNotNull(report);
		Assert.AreEqual(1, report.decks.Count);
		var row = report.decks[0];
		Assert.AreEqual(InfinityBatchScan.StatusInfinite, row.status,
			"expected proven minimum, got truncationReason=" + row.truncationReason + " runs=" + row.minimizerRuns + " err=" + row.error);
		Assert.IsTrue(row.workExplosionProven);
		Assert.IsFalse(row.unbounded, "unbounded must stay false on route A workExplosion proof");
		Assert.IsTrue(row.oneMinimal && !row.truncated && row.multiSeedStable);
		Assert.IsTrue(InfinityBatchScan.IsProven(row));

		var payload = JsonUtility.FromJson<LoopReport>(row.reportJson);
		Assert.IsNotNull(payload);
		Assert.IsTrue(payload.workExplosion);
		Assert.IsFalse(payload.unbounded);
		StringAssert.Contains("cascade-work-budget", payload.tripSignal);
		Assert.GreaterOrEqual(payload.reproSeeds.Length, 2, "multi-seed minimum carries its verification seeds");
		Assert.GreaterOrEqual(payload.mySide.Length, 2);
		Assert.Less(payload.mySide.Length, 8, "ddmin shrinks the 8-card specimen");
		Assert.Contains("HEXBLADE", payload.mySide, "curse-amplification source must remain in the minimum");
		Assert.IsFalse(Array.Exists(payload.mySide, id => id == "UTILITY_ODDS_1" || id == "UTILITY_REROLL_1"),
			"inert shop utility passives must not survive into the explosion minimum");
	}

	[Test]
	public void BatchScan_NonExplodingNonLoopingDeck_StaysCleanWithDefaultBudgets()
	{
		var candidate = new InfinityBatchScan.Candidate
		{
			DeckId = 0,
			Label = "single-blacksmith-linear-no-cascade-bomb",
			GameVersion = Application.version,
			Source = "test",
			CardTypeIDs = new List<string> { "BLACKSMITH_4.0" },
		};
		var options = RunBudgetSim.Options.LoopDetection();
		options.CascadeWorkPerCascade = 150;
		var limits = new InfinityBatchScan.ScanLimits
		{
			MaxCandidates = 1,
			MaxSeconds = 20,
			WritePartialReport = false,
			WriteReportOnComplete = false,
		};

		var report = InfinityBatchScan.Run(new List<InfinityBatchScan.Candidate> { candidate },
			new[] { 4242, 7 }, InfinityAttribution.DefaultDummySize, InfinityAttribution.DefaultDummyHp,
			options, false, true, limits);

		Assert.AreEqual(1, report.decks.Count);
		Assert.AreEqual(InfinityBatchScan.StatusClean, report.decks[0].status);
		Assert.IsFalse(report.decks[0].workExplosionProven);
		Assert.IsFalse(report.decks[0].workExplosionCandidate);
	}

	[Test]
	public void ComboMinimizer_WorkExplosionPredicate_DoesNotTreatArrangementLoopAsWorkExplosion()
	{
		var deck = AssetDatabase.LoadAssetAtPath<DeckSO>(HubDeckFolder + "/test infinite loop.asset");
		Assert.IsNotNull(deck, "hub loop specimen deck asset present");

		var opts = RunBudgetSim.Options.LoopDetection();
		opts.CascadeWorkPerCascade = 500000;

		// Default predicate (criterion v2) still finds the 2-card hub minimum unchanged.
		var c2 = ComboMinimizer.Minimize(deck, new[] { 4242 }, InfinityAttribution.DefaultDummySize,
			InfinityAttribution.DefaultDummyHp, opts);
		Assert.IsTrue(c2.MultiSeedStable && c2.IsOneMinimal && !c2.Truncated, "default criterion v2 minimization unchanged");

		// The work-explosion predicate must NOT classify that periodic hub loop as a work explosion.
		var workProbe = ComboMinimizer.Minimize(deck, new[] { 4242 }, InfinityAttribution.DefaultDummySize,
			InfinityAttribution.DefaultDummyHp, opts, 20, 15, null, r => r.WorkExplosionTripped);
		Assert.IsFalse(workProbe.MultiSeedStable,
			"an arrangement-cycle deck without cascade work explosion must fail the WorkExplosionTripped predicate");
	}

	private static List<string> Deck40Ids()
	{
		return new List<string>
		{
			"BLACKSMITH_4.0", "BLACKSMITH_4.0", "ELITE_REVIVER", "UTILITY_ODDS_1",
			"CURSE_THIRST_SHAMAN_4.0", "RELIC_WHITE_BANNER", "UTILITY_REROLL_1", "HEXBLADE"
		};
	}
}
