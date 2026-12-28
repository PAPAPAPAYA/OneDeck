using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// The PhaseManager settlement wiring (plans/plan-forced-draw-reporting-2026-11-26.md §5.1):
/// the resolved CombatOutcome drives every bookkeeping branch. Win/Loss keep their exact old
/// behavior; both draw kinds show DRAW with no heart/win change but still advance the
/// automation session counter and the per-session HP arrays (otherwise an all-draw autoSpace
/// batch never terminates); Abnormal changes no local progression counters and only logs an error
/// (expected via LogAssert), while uploading a void marker (drawKind="abnormal"). Update() is invoked
/// directly: Edit Mode does not pump MonoBehaviour.Update.
/// </summary>
public class PhaseManagerOutcomeTests : HeadlessCombatTestFixture
{
	private PhaseManager phaseManager;
	private IntSO hearts;
	private IntSO wins;
	private IntSO winCon;
	private IntSO sessionNum;
	private IntSO heartMax;
	private string bountyDir;
	private IntSO purse;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();

		// No stale guard singleton from another test class: this fixture builds its own when a
		// test needs a latched conclusion.
		typeof(CombatBudgetGuard)
			.GetProperty("Me", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			?.SetValue(null, null);

		RunRecorder.ResetForTests();
		ServerConfig.Active = null; // ReportMatchResult/UploadIfDirty become no-ops: nothing touches the real outbox file
		StatsSnapshotUploader.Dirty = false;
		CombatCompletionGate.ResetForTests();
		TestWriteRead.CardWinRateTracker.Me = null;

		DeckTester.deckAHPs = new List<int>();
		DeckTester.deckBHPs = new List<int>();

		hearts = CreateScriptableObject<IntSO>();
		hearts.value = 3;
		heartMax = CreateScriptableObject<IntSO>();
		heartMax.value = 3;
		wins = CreateScriptableObject<IntSO>();
		wins.value = 0;
		winCon = CreateScriptableObject<IntSO>();
		winCon.value = 5;
		sessionNum = CreateScriptableObject<IntSO>();
		sessionNum.value = 0;

		var phaseSo = CreateScriptableObject<GamePhaseSO>();
		phaseSo.currentGamePhase = EnumStorage.GamePhase.Combat;
		var finishedSo = CreateScriptableObject<BoolSO>();
		finishedSo.value = true;

		var pmObj = CreateGameObject("TestPhaseManager");
		phaseManager = pmObj.AddComponent<PhaseManager>();
		phaseManager.currentGamePhaseRef = phaseSo;
		phaseManager.combatFinished = finishedSo;
		phaseManager.hearts = hearts;
		phaseManager.heartMax = heartMax;
		phaseManager.wins = wins;
		phaseManager.winCon = winCon;
		phaseManager.sessionNum = sessionNum;
		phaseManager.playerStatusRef = OwnerStatus;
		phaseManager.enemyStatusRef = EnemyStatus;
	}

	[TearDown]
	public override void TearDown()
	{
		// DiscardAll must only ever run against the redirected temp outbox file, never the real one.
		if (UploadOutbox.OverrideFilePathForTests != null) UploadOutbox.DiscardAll();
		UploadOutbox.SendOverrideForTests = null;
		UploadOutbox.OverrideFilePathForTests = null;
		UploadOutbox.ResetCacheForTests();
		typeof(UploadOutbox).GetField("flushing", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, false);
		RunRecorder.ResetForTests();
		RunRecorder.OverrideDirectoryForTests = null;
		ServerConfig.Active = null;

		if (bountyDir != null)
		{
			OpponentDeckCache.OverrideDirectoryForTests = null;
			OpponentDeckCache.ResetCacheForTests();
			PlayerIdentity.OverrideDirectoryForTests = null;
			PlayerIdentity.ResetForTests();
			if (Directory.Exists(bountyDir)) Directory.Delete(bountyDir, true);
			bountyDir = null;
		}
		CombatCompletionGate.ResetForTests();
		base.TearDown();
	}

	private void InvokeUpdate()
	{
		typeof(PhaseManager)
			.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(phaseManager, null);
	}

	/// <summary>Latches a forced conclusion on a real guard (EditMode: NotifyReveal only latches).</summary>
	private CombatBudgetGuard LatchForcedConclusion()
	{
		var guard = CreateGameObject("TestBudgetGuard").AddComponent<CombatBudgetGuard>();
		guard.maxRevealsPerRound = 0;
		guard.maxTotalReveals = 0;
		guard.maxRounds = 60;
		typeof(CombatBudgetGuard)
			.GetProperty("Me", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			.SetValue(null, guard);
		Assert.IsTrue(guard.NotifyRoundStart(61, 1, 10), "setup: entering round 61 after 60 completed rounds trips the guard");
		Assert.IsTrue(guard.ConclusionTripped, "setup: the guard must be latched");
		Assert.AreEqual(60, guard.Conclusion.round, "setup: conclusion records 60 completed rounds");
		return guard;
	}

	[Test]
	public void Loss_KeepsTheLegacyBookkeeping()
	{
		OwnerStatus.hp = 0;
		EnemyStatus.hp = 5;

		InvokeUpdate();

		Assert.AreEqual(2, hearts.value, "a loss costs a heart");
		Assert.AreEqual(0, wins.value);
		Assert.AreEqual(1, DeckTester.currentSessionAmount);
		Assert.AreEqual(1, DeckTester.deckAHPs.Count);
		Assert.AreEqual(0, DeckTester.deckAHPs[0]);
		Assert.AreEqual(5, DeckTester.deckBHPs[0]);
	}

	[Test]
	public void Win_KeepsTheLegacyBookkeeping()
	{
		OwnerStatus.hp = 5;
		EnemyStatus.hp = 0;

		InvokeUpdate();

		Assert.AreEqual(3, hearts.value, "a win costs no heart");
		Assert.AreEqual(1, wins.value);
		Assert.AreEqual(1, DeckTester.currentSessionAmount);
		Assert.AreEqual(5, DeckTester.deckAHPs[0]);
		Assert.AreEqual(0, DeckTester.deckBHPs[0]);
	}

	[Test]
	public void Win_PaysTheSlateBounty()
	{
		PrepareSlateBounty(1, 0, 5, 1);

		OwnerStatus.hp = 5;
		EnemyStatus.hp = 0;
		InvokeUpdate();

		Assert.AreEqual(5, purse.value, "a victory pays the picked slot's bounty");
		Assert.AreEqual(0, OpponentDeckCache.TakePendingBounty(), "settlement consumes the pending bounty");
		Assert.AreEqual(-1, OpponentDeckCache.TakePendingPickSlot());
	}

	[Test]
	public void Loss_PaysNoSlateBounty()
	{
		PrepareSlateBounty(1, 0, 4, 0);

		OwnerStatus.hp = 0;
		EnemyStatus.hp = 5;
		InvokeUpdate();

		Assert.AreEqual(0, purse.value, "a loss pays no bounty");
		Assert.AreEqual(0, OpponentDeckCache.TakePendingBounty(), "the pick is still cleared");
	}

	/// <summary>
	/// Hermetic slate pick: temp cache/identity dirs and a self-named ghost, so ReportMatchResult
	/// returns early and the real outbox file is never touched.
	/// </summary>
	private void PrepareSlateBounty(int deckId, int battleIndex, int bounty, int slot, string username = "PmSelf")
	{
		bountyDir = Path.Combine(Path.GetTempPath(), "onedeck_pm_bounty_" + System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(bountyDir);
		OpponentDeckCache.OverrideDirectoryForTests = bountyDir;
		PlayerIdentity.OverrideDirectoryForTests = bountyDir;
		File.WriteAllText(Path.Combine(bountyDir, "player_identity.json"),
			"{\"playerId\":\"pm_bounty_player\",\"username\":\"PmSelf\"}");
		PlayerIdentity.ResetForTests();
		OpponentDeckCache.ResetCacheForTests();

		purse = CreateScriptableObject<IntSO>();
		purse.value = 0;
		phaseManager.purseRef = purse;

		OpponentDeckCache.InjectForTests(new OpponentDeckEntry
		{
			deckId = deckId,
			sessionNum = battleIndex,
			username = username,
			cardTypeIDs = new List<string> { "wolf" },
			hpMax = 20,
		});
		OpponentDeckCache.ConsumeCandidate(battleIndex, deckId, 0, bounty, slot);
	}

	[Test]
	public void NaturalDraw_NoHeartNoWin_ButAdvancesTheSessionCounter()
	{
		OwnerStatus.hp = 0;
		EnemyStatus.hp = 0;

		InvokeUpdate();

		Assert.AreEqual(3, hearts.value, "a draw costs no heart");
		Assert.AreEqual(0, wins.value, "a draw counts no win");
		Assert.AreEqual(1, DeckTester.currentSessionAmount,
			"draws must advance the automation session counter or all-draw autoSpace batches never terminate");
		Assert.AreEqual(new[] { 0 }, DeckTester.deckAHPs.ToArray());
		Assert.AreEqual(new[] { 0 }, DeckTester.deckBHPs.ToArray());
	}

	[Test]
	public void ForcedDraw_BothAliveAndLatched_NoHeartNoWin_SessionAdvances()
	{
		OwnerStatus.hp = 5;
		EnemyStatus.hp = 7;
		LatchForcedConclusion();

		InvokeUpdate();

		Assert.AreEqual(3, hearts.value, "a forced draw costs no heart (L0 = draw, draw plan D1)");
		Assert.AreEqual(0, wins.value);
		Assert.AreEqual(1, DeckTester.currentSessionAmount);
		Assert.AreEqual(new[] { 5 }, DeckTester.deckAHPs.ToArray());
		Assert.AreEqual(new[] { 7 }, DeckTester.deckBHPs.ToArray());
	}

	[Test]
	public void Abnormal_BothAliveNoLatch_ChangesNothing_AndLogsAnError()
	{
		OwnerStatus.hp = 5;
		EnemyStatus.hp = 5;

		// The engine-anomaly branch logs an error by design; expect it so the test does not fail
		// on the unexpected-error check.
		LogAssert.Expect(LogType.Error,
			new System.Text.RegularExpressions.Regex(".*no forced-conclusion latch.*"));

		InvokeUpdate();

		Assert.AreEqual(3, hearts.value, "Abnormal must not cost a heart");
		Assert.AreEqual(0, wins.value);
		Assert.AreEqual(0, DeckTester.currentSessionAmount, "Abnormal records nothing");
		Assert.AreEqual(0, DeckTester.deckAHPs.Count);
		Assert.AreEqual(0, DeckTester.deckBHPs.Count);

		// Guardrail (draw plan rev.4 【5】): Abnormal never leaves stale WIN/LOSE/DRAW result text
		// and never renders as "平局" on the hero band.
		string resultText = (string)typeof(PhaseManager)
			.GetField("_resultText", BindingFlags.NonPublic | BindingFlags.Instance)
			.GetValue(phaseManager);
		Assert.AreEqual("ABNORMAL", resultText);
		Assert.AreEqual("异常", ResultHeroBand.OutcomeText(CombatOutcome.Abnormal));
		Assert.AreEqual(GameColorPalette.OpponentCardColor, ResultHeroBand.OutcomeColor(CombatOutcome.Abnormal));
	}

	[Test]
	public void Abnormal_Settlement_UploadsVoidMatchReportAndRecordsAbnormalRunCombat()
	{
		PrepareSlateBounty(4242, 0, 0, 0, "GhostUploader");
		RunRecorder.ResetForTests();
		RunRecorder.OverrideDirectoryForTests = bountyDir;
		UploadOutbox.OverrideFilePathForTests = Path.Combine(bountyDir, "outbox.json");
		UploadOutbox.DiscardAll();
		UploadOutbox.ResetCacheForTests();

		ServerConfig.Active = CreateScriptableObject<ServerConfig>();
		ServerConfig.Active.enabled = true;
		ServerConfig.Active.uploadMatchReports = true;
		ServerConfig.Active.uploadRunRecords = false;
		ServerConfig.Active.uploadStatsSnapshots = false;

		var sentReports = new List<string>();
		UploadOutbox.SendOverrideForTests = (path, payload, onOk, onFail) =>
		{
			if (path == "/api/matches/report") sentReports.Add(payload);
			onOk("{}");
		};

		// Keep DeckNetworkClient.Me from lazily spawning an untracked GameObject in the active scene
		// when ReportMatchResult calls UploadOutbox.Flush(). FlushSynchronouslyForTests below pumps
		// the queue to completion (and clears UploadOutbox.flushing) regardless of EditMode coroutine timing.
		CreateGameObject("TestDeckNetworkClient").AddComponent<DeckNetworkClient>();

		RunRecorder.StartRun();

		OwnerStatus.hp = 5;
		EnemyStatus.hp = 7;
		LogAssert.Expect(LogType.Error,
			new System.Text.RegularExpressions.Regex(".*no forced-conclusion latch.*"));

		InvokeUpdate();
		UploadOutbox.FlushSynchronouslyForTests();

		Assert.AreEqual(1, sentReports.Count, "Abnormal settlement must upload exactly one match report.");
		MatchReportRequest report = JsonUtility.FromJson<MatchReportRequest>(sentReports[0]);
		Assert.IsFalse(report.won, "Abnormal is never a win.");
		Assert.AreEqual("abnormal", report.drawKind,
			"Abnormal must upload drawKind=abnormal so the server voids it instead of scoring a ghost defense win.");
		Assert.AreEqual(4242, report.opponentDeckId);
		Assert.AreEqual(5, report.ownerHp);
		Assert.AreEqual(7, report.enemyHp);
		Assert.AreEqual(0, UploadOutbox.PendingCount, "Uploaded match report must drain out of the outbox.");

		string journal = File.ReadAllText(Path.Combine(bountyDir, "current_run.jsonl"));
		StringAssert.Contains("\"drawKind\":\"abnormal\"", journal);
		StringAssert.Contains("\"forcedReason\":\"\"", journal);

		Assert.AreEqual(3, hearts.value, "Abnormal still costs no heart locally.");
		Assert.AreEqual(0, wins.value);
		Assert.AreEqual(0, DeckTester.currentSessionAmount);
	}
}
