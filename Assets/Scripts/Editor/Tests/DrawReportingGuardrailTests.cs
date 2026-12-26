using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using DefaultNamespace.Managers;

/// <summary>
/// Code guardrails from draw plan rev.4 (2026-12-26 user rulings 【1】–【5】,
/// plans/plan-forced-draw-reporting-2026-11-26.md):
/// - Abnormal UI/result-text separation from draws.
/// - Outer-loop XP half-loss draw weight (RunXp and ApplyRunEnd wiring).
/// - Editor Play hard telemetry isolation (isolated config clone, isolated outbox/journal paths,
///   no RunRecord upload while isolated).
/// - LoopEvidenceQueue durable capture + headless-simulation suppression + cardTypeID reconstruction.
/// </summary>
public class DrawReportingGuardrailTests : HeadlessCombatTestFixture
{
	private string _tempDir;
	private ServerConfig _previousServerConfig;
	private bool _previousSessionIsolation;
	private string _prevOutboxOverride;
	private string _prevRunDirOverride;
	private string _prevLoopQueueOverride;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_draw_guard_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);

		_previousServerConfig = ServerConfig.Active;
		_previousSessionIsolation = ServerConfig.SessionTelemetryIsolated;
		_prevOutboxOverride = UploadOutbox.OverrideFilePathForTests;
		_prevRunDirOverride = RunRecorder.OverrideDirectoryForTests;
		_prevLoopQueueOverride = LoopEvidenceQueue.OverrideFilePathForTests;

		// Default hermetic server config: disabled for uploads, isolated paths pointed at tempDir.
		ServerConfig.Active = CreateScriptableObject<ServerConfig>();
		ServerConfig.Active.enabled = false;
		UploadOutbox.OverrideFilePathForTests = Path.Combine(_tempDir, "outbox.json");
		RunRecorder.OverrideDirectoryForTests = _tempDir;
		LoopEvidenceQueue.OverrideFilePathForTests = Path.Combine(_tempDir, "loop_queue.json");
		LoopEvidenceQueue.Clear();
		RunRecorder.ResetForTests();
	}

	[TearDown]
	public override void TearDown()
	{
		RunRecorder.ResetForTests();
		LoopEvidenceQueue.Clear();
		UploadOutbox.DiscardAll();

		LoopEvidenceQueue.OverrideFilePathForTests = _prevLoopQueueOverride;
		UploadOutbox.OverrideFilePathForTests = _prevOutboxOverride;
		RunRecorder.OverrideDirectoryForTests = _prevRunDirOverride;
		ServerConfig.SessionTelemetryIsolated = _previousSessionIsolation;
		ServerConfig.Active = _previousServerConfig;

		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
		{
			try { Directory.Delete(_tempDir, true); }
			catch { /* best-effort temp cleanup */ }
		}
		base.TearDown();
	}

	[Test]
	public void ResultHeroBand_DrawsShowPingJu_AndAbnormalShowsYiChangWithDistinctColor()
	{
		Assert.AreEqual("胜利", ResultHeroBand.OutcomeText(CombatOutcome.Win));
		Assert.AreEqual("失败", ResultHeroBand.OutcomeText(CombatOutcome.Loss));
		Assert.AreEqual("平局", ResultHeroBand.OutcomeText(CombatOutcome.DrawNatural), "natural draw keeps 平局");
		Assert.AreEqual("平局", ResultHeroBand.OutcomeText(CombatOutcome.DrawForced), "rev.4 【2】: forced draw keeps 平局");
		Assert.AreEqual("异常", ResultHeroBand.OutcomeText(CombatOutcome.Abnormal), "rev.4 【5】: Abnormal never renders as 平局");
		Assert.AreNotEqual(ResultHeroBand.OutcomeColor(CombatOutcome.DrawForced), ResultHeroBand.OutcomeColor(CombatOutcome.Abnormal),
			"Abnormal uses its own distinct visual color");
	}

	[Test]
	public void RunXp_CountsDrawsAtHalfLossWeight_AndApplyRunEndPassesDrawsThrough()
	{
		var cfg = CreateScriptableObject<MetaConfigSO>();
		cfg.winXp = 10;
		cfg.lossXp = 4f;
		cfg.xpPerTierBonus = 0f;
		cfg.gradeBelow = 0.5f;
		cfg.gradeOnTarget = 1f;
		cfg.gradeOverflow = 1.5f;
		var progress = new MetaProgress();

		// 2 draws = 1 loss in XP: (losses + 0.5*draws) * lossXp * gradeBelow = 1 * 4 * 0.5 = 2.
		Assert.AreEqual(2f, MetaRollService.RunXp(0, 0, 2, progress, cfg, 2), 0.001f);
		Assert.AreEqual(MetaRollService.RunXp(0, 1, 2, progress, cfg, 0), MetaRollService.RunXp(0, 0, 2, progress, cfg, 2), 0.001f);
		Assert.AreEqual(0f, MetaRollService.RunXp(0, 0, 2, progress, cfg, 0), 0.001f, "legacy default draws=0 keeps old behavior");

		// ApplyRunEnd wiring test (pure in-memory MetaProgress; MetaProgressStore override kept for isolation).
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		try
		{
			MetaProgressStore.ResetForTests();
			var p = new MetaProgress();
			MetaRunEndResult r = MetaSettleService.ApplyRunEnd(p, new List<MetaCardRef>(), cfg, 0, 1, 2, 7, new System.Random(5), true, 2);
			// wins 0 < target 2 => gradeBelow (0.5): xp = (1 loss + 0.5*2 draws) * 4 * 0.5 = 8 * 0.5 = 4.
			Assert.AreEqual(4f, r.xp, 0.001f);
			Assert.AreEqual(7, p.concludedRuns, "G high-water (concludedRuns) still advances on a completed fixed-battle run");
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = null;
			MetaProgressStore.ResetForTests();
		}
	}

	[Test]
	public void EditorPlayIsolation_BuildIsolatedConfig_OnlyBlocksTelemetryNotGhostFetchOrLoopEvidence()
	{
		ServerConfig source = CreateScriptableObject<ServerConfig>();
		source.enabled = false;
		source.environment = ServerEnvironment.Production;
		source.uploadRunRecords = true;
		source.uploadMatchReports = true;
		source.uploadDeckSnapshots = true;
		source.uploadStatsSnapshots = true;
		source.uploadMetaCommits = true;
		source.uploadCardCatalog = true;

		ServerConfig cfg = EditorPlayTelemetryIsolation.BuildIsolatedConfig(source, ServerEnvironment.Local, true, true);
		try
		{
			Assert.AreNotSame(source, cfg, "isolation uses a runtime clone, never the Resources asset");
			Assert.IsTrue(cfg.enabled, "enabled stays true so opponent fetch and loop reports work");
			Assert.AreEqual(ServerEnvironment.Local, cfg.environment);
			Assert.IsTrue(cfg.fetchOpponentDecks, "isolated Play still fetches ghosts so the dev can test decks");
			Assert.IsTrue(cfg.opponentsIncludeSelf);
			Assert.IsTrue(cfg.uploadLoopReports, "loop evidence still uploads in isolated Play");
			Assert.IsFalse(cfg.uploadDeckSnapshots, "no automatic Play deck snapshots — only explicit Ghost Publisher posts");
			Assert.IsFalse(cfg.uploadMatchReports);
			Assert.IsFalse(cfg.uploadStatsSnapshots);
			Assert.IsFalse(cfg.uploadRunRecords);
			Assert.IsFalse(cfg.uploadCardCatalog);
			Assert.IsFalse(cfg.uploadMetaCommits);

			// Source untouched.
			Assert.IsFalse(source.enabled);
			Assert.AreEqual(ServerEnvironment.Production, source.environment);
			Assert.IsTrue(source.uploadRunRecords);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void EditorPlayIsolation_SwitchesPathsAndSuppressesRunRecordUploadWithoutTouchingRealFiles()
	{
		UploadOutbox.OverrideFilePathForTests = null;
		try
		{
			// Temp RunRecorder directory is set; FilePath is checked via reflection (zero writes).
			ServerConfig.SessionTelemetryIsolated = false;
			string realOutbox = GetPrivateStaticPropertyPath(typeof(UploadOutbox), "FilePath");
			string realJournal = Path.Combine(RunRecorder.OverrideDirectoryForTests, "current_run.jsonl");
			Assert.AreEqual("outbox.json", Path.GetFileName(realOutbox), "non-isolated outbox file keeps its production name");

			ServerConfig.SessionTelemetryIsolated = true;
			string isolatedOutbox = GetPrivateStaticPropertyPath(typeof(UploadOutbox), "FilePath");
			Assert.AreEqual("outbox_editor_play.json", Path.GetFileName(isolatedOutbox), "isolated Play never reads or flushes real outbox.json");
			Assert.AreNotEqual(realOutbox, isolatedOutbox);
		}
		finally
		{
			ServerConfig.SessionTelemetryIsolated = false;
			UploadOutbox.OverrideFilePathForTests = Path.Combine(_tempDir, "outbox.json");
		}

		// Behavioral proof: isolated RunRecorder writes editor_play_run.jsonl and never enqueues RunRecord.
		ServerConfig.Active.enabled = true;
		ServerConfig.Active.uploadRunRecords = true;
		ServerConfig.SessionTelemetryIsolated = true;
		try
		{
			RunRecorder.ResetForTests();
			RunRecorder.StartRun();
			RunRecorder.CloseRun(RunRecorder.ResultAbandoned, 1, 2, new List<string> { "CARD_A" });

			Assert.IsTrue(File.Exists(Path.Combine(_tempDir, "editor_play_run.jsonl")), "isolated journal file written locally");
			Assert.IsFalse(File.Exists(Path.Combine(_tempDir, "current_run.jsonl")), "real current_run.jsonl name untouched while isolated");
			Assert.IsFalse(File.Exists(Path.Combine(_tempDir, "outbox.json")), "isolated CloseRun never enqueues a RunRecord upload");
		}
		finally
		{
			ServerConfig.SessionTelemetryIsolated = false;
			RunRecorder.ResetForTests();
		}
	}

	[Test]
	public void CloseOpenRunJournalForQuit_ClosesJournalAsAbandonedWithoutXpOrCounterSideEffects()
	{
		ServerConfig.Active.enabled = false; // local journal only; UploadCurrent is a no-op
		RunRecorder.ResetForTests();
		RunRecorder.StartRun();
		Assert.IsFalse(RunRecorder.IsCurrentRunEnded, "setup: run journal is open");

		IntSO hearts = CreateScriptableObject<IntSO>();
		hearts.value = 3;
		IntSO sessionNum = CreateScriptableObject<IntSO>();
		sessionNum.value = 0;
		IntSO concludedRuns = CreateScriptableObject<IntSO>();
		concludedRuns.value = 2;
		GamePhaseSO phaseSo = CreateScriptableObject<GamePhaseSO>();
		phaseSo.currentGamePhase = EnumStorage.GamePhase.Combat;

		GameObject cardGo = CreateGameObject("QuitCloseCard");
		CardScript card = cardGo.AddComponent<CardScript>();
		card.cardTypeID = "QUIT_CARD_1";
		DeckSO deck = CreateScriptableObject<DeckSO>();
		deck.deck = new List<GameObject> { cardGo };

		var pmGo = CreateGameObject("QuitTestPhaseManager");
		PhaseManager pm = pmGo.AddComponent<PhaseManager>();
		pm.currentGamePhaseRef = phaseSo;
		pm.sessionNum = sessionNum;
		pm.hearts = hearts;
		pm.concludedRuns = concludedRuns;
		pm.playerDeckRef = deck;

		pm.CloseOpenRunJournalForQuit();

		Assert.IsTrue(RunRecorder.IsCurrentRunEnded, "quit closes the open run journal");
		Assert.AreEqual(3, hearts.value, "quit does not alter hearts");
		Assert.AreEqual(2, concludedRuns.value, "quit does NOT settle concludedRuns (no G advance on force-quit)");
		string journalPath = Path.Combine(_tempDir, "current_run.jsonl");
		Assert.IsTrue(File.Exists(journalPath));
		string journal = File.ReadAllText(journalPath);
		StringAssert.Contains("\"abandoned\"", journal, "run journal result is abandoned (completed battles only)");

		// Calling again is a safe no-op (already ended).
		pm.CloseOpenRunJournalForQuit();
		Assert.IsTrue(RunRecorder.IsCurrentRunEnded);
	}

	[Test]
	public void LoopEvidenceQueue_PersistsOnDisk_AndSuppressesHeadlessSimulationTrips()
	{
		GameObject prefabA = CreateGameObject("EvidenceCardA");
		prefabA.AddComponent<CardScript>().cardTypeID = "EVIDENCE_A";
		GameObject prefabB = CreateGameObject("EvidenceCardB");
		prefabB.AddComponent<CardScript>().cardTypeID = "EVIDENCE_B";
		DeckSO deck = CreateScriptableObject<DeckSO>();
		deck.deck = new List<GameObject> { prefabA, prefabB };

		// Suppressed (inside RunBudgetSim / headless attribution): nothing may be recorded.
		InfinityTripJournal.PushSuppression();
		try
		{
			LoopEvidenceQueue.AppendL1Trip(123u, 4, 1, false, 2, 3, 777, deck, deck, 42);
			Assert.AreEqual(0, LoopEvidenceQueue.Count, "suppressed sim trips never enter the live loop evidence queue");
		}
		finally
		{
			InfinityTripJournal.PopSuppression();
		}

		// Live L1 trip: persisted to disk with full cardTypeIDs and hash.
		LoopEvidenceQueue.AppendL1Trip(0xDEADBEEFu, 4, 1, false, 2, 3, -987654321, deck, deck, 42);
		Assert.AreEqual(1, LoopEvidenceQueue.Count);
		LoopEvidenceQueue.Item l1 = LoopEvidenceQueue.ReadAll()[0];
		Assert.AreEqual("L1", l1.source);
		Assert.AreEqual(42, l1.enemyDeckId);
		Assert.AreEqual(-987654321, l1.combatSeed, "full signed int32 seed preserved");
		Assert.AreEqual(2, l1.playerCardTypeIDs.Length);
		Assert.AreEqual("EVIDENCE_A", l1.playerCardTypeIDs[0]);
		Assert.AreEqual(4, l1.tripCycles);
		Assert.AreEqual(1, l1.tripPeriod);
		Assert.IsNotEmpty(l1.tripHash);

		LoopEvidenceQueue.RemoveIds(new HashSet<string> { l1.id });
		Assert.AreEqual(0, LoopEvidenceQueue.Count, "processed ids are removed cleanly");
	}

	[Test]
	public void LoopEvidenceQueue_CaptureL0FromCombat_RecordsForcedReasonAndDeckContents()
	{
		GameObject p1 = CreateGameObject("L0PCard");
		p1.AddComponent<CardScript>().cardTypeID = "L0_P_CARD";
		GameObject e1 = CreateGameObject("L0ECard");
		e1.AddComponent<CardScript>().cardTypeID = "L0_E_CARD";
		DeckSO pDeck = CreateScriptableObject<DeckSO>();
		pDeck.deck = new List<GameObject> { p1 };
		DeckSO eDeck = CreateScriptableObject<DeckSO>();
		eDeck.deck = new List<GameObject> { e1 };

		CombatManager cm = this.CombatManager;
		cm.playerDeck = pDeck;
		cm.enemyDeck = eDeck;
		cm.lastCombatSeed = 13579;
		cm.combinedDeckZone.Clear();
		cm.combinedDeckZone.Add(p1);
		cm.combinedDeckZone.Add(e1);

		InfinityTripJournal.PushSuppression();
		try
		{
			LoopEvidenceQueue.CaptureL0FromCombat(cm, new BudgetCapConclusion(BudgetCapKind.Rounds, 60, 100, 2, 0));
			Assert.AreEqual(0, LoopEvidenceQueue.Count, "simulations never write L0 live evidence");
		}
		finally
		{
			InfinityTripJournal.PopSuppression();
		}

		LoopEvidenceQueue.CaptureL0FromCombat(cm, new BudgetCapConclusion(BudgetCapKind.Rounds, 60, 100, 2, 0));
		Assert.AreEqual(1, LoopEvidenceQueue.Count);
		LoopEvidenceQueue.Item l0 = LoopEvidenceQueue.ReadAll()[0];
		Assert.AreEqual("L0", l0.source);
		Assert.AreEqual("rounds", l0.forcedReason);
		Assert.AreEqual(60, l0.forcedRound);
		Assert.AreEqual(13579, l0.combatSeed);
		Assert.AreEqual(new[] { "L0_P_CARD" }, l0.playerCardTypeIDs);
		Assert.AreEqual(new[] { "L0_E_CARD" }, l0.enemyCardTypeIDs);
	}

	[Test]
	public void LoopEvidenceProcessor_ReconstructsDeckFromRealProductionCardTypeIds()
	{
		Dictionary<string, GameObject> map = LoopEvidenceProcessor.BuildCardPrefabMap();
		Assert.Greater(map.Count, 10, "production card prefab map must resolve real cards under Assets/Prefabs/Cards / ShopPoolRef");

		var ids = new List<string>(map.Keys);
		ids.Sort();
		var sample = ids.GetRange(0, 3);
		sample.Add("MISSING_ID_THAT_DOES_NOT_EXIST");

		DeckSO deck = LoopEvidenceProcessor.BuildDeckFromCardTypeIds(sample, map, "recon");
		try
		{
			Assert.AreEqual(3, deck.deck.Count, "resolved prefabs match requested ids, unknown ids skipped cleanly");
			Assert.AreEqual(sample[0], deck.deck[0].GetComponent<CardScript>().cardTypeID);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(deck);
		}
	}

	private static string GetPrivateStaticPropertyPath(Type type, string propertyName)
	{
		PropertyInfo pi = type.GetProperty(propertyName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		Assert.IsNotNull(pi, "property " + propertyName + " exists on " + type.Name);
		return (string)pi.GetValue(null);
	}
}
