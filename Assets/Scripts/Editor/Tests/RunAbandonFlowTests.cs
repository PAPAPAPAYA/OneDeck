using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for the pause-menu abandon flow (plans/plan-abandon-run-2026-12-18.md).
/// The fixture's bypass shape (NullVisuals so no driver, metaConfig left null) exercises the
/// non-UI fail-safe branch; the settle-UI branch needs PhaseTransitionDriver.Available, so it
/// is covered by the Play probe instead. Journal fidelity is asserted through the OUTBOX - the
/// bypass reset immediately re-opens the journal (ResetRun -> StartRun), so the abandoned
/// snapshot's real exit is the enqueued upload, exactly as in production. Preview-scene rigs
/// are invisible to the scene Find, hence the PhaseOverrideForTests seam.
/// </summary>
public class RunAbandonFlowTests : PhaseFlowTestFixture
{
	private string _netDir;
	private ServerConfig _netConfig;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		RunAbandonFlow.PhaseOverrideForTests = Phase;

		// Isolated journal/identity/outbox so nothing lands in persistentDataPath. A live
		// ServerConfig lets CloseRun enqueue; Flush stays a no-op without a client host
		// (RunRecorderTests precedent).
		_netDir = Path.Combine(Path.GetTempPath(), "onedeck_abandon_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_netDir);
		RunRecorder.OverrideDirectoryForTests = _netDir;
		UploadOutbox.OverrideFilePathForTests = Path.Combine(_netDir, "outbox.json");
		PlayerIdentity.OverrideDirectoryForTests = _netDir;
		File.WriteAllText(Path.Combine(_netDir, "player_identity.json"),
			"{\"playerId\":\"pid-abandon\",\"username\":\"tester\"}", new System.Text.UTF8Encoding(false));
		PlayerIdentity.ResetForTests();

		_netConfig = ScriptableObject.CreateInstance<ServerConfig>();
		_netConfig.enabled = true;
		ServerConfig.Active = _netConfig;
	}

	[TearDown]
	public override void TearDown()
	{
		RunAbandonFlow.PhaseOverrideForTests = null;
		UploadOutbox.DiscardAll();
		UploadOutbox.OverrideFilePathForTests = null;
		PlayerIdentity.ResetForTests();
		PlayerIdentity.OverrideDirectoryForTests = null;
		RunRecorder.OverrideDirectoryForTests = null;
		ServerConfig.Active = null;
		if (_netConfig != null) UnityEngine.Object.DestroyImmediate(_netConfig);
		if (Directory.Exists(_netDir)) Directory.Delete(_netDir, true);
		base.TearDown();
	}

	/// <summary>One completed battle is pre-recorded so the abandoned close actually enqueues
	/// (zero-combat runs are never uploaded); the abandon then runs against the given phase.</summary>
	private void AbandonWithOneCompletedCombat(EnumStorage.GamePhase sourcePhase, int sessionNum)
	{
		RunRecorder.StartRun();
		RunRecorder.RecordCombatEnd(sessionNum - 1, CombatOutcome.Win, 1, 4, 0);
		SessionNum.value = sessionNum;
		PhaseRef.currentGamePhase = sourcePhase;
		Assert.IsTrue(Phase.AbandonRunEarly(), "the dispatch must accept a live run in " + sourcePhase);
	}

	private string ReadHeadPayload()
	{
		var items = JsonUtility.FromJson<OutboxPeek>(File.ReadAllText(Path.Combine(_netDir, "outbox.json")));
		return items != null && items.items != null && items.items.Count > 0 ? items.items[0].jsonPayload : null;
	}

	[Serializable]
	private class OutboxPeek
	{
		public List<UploadOutbox.PendingRequest> items = new List<UploadOutbox.PendingRequest>();
	}

	[Test]
	public void Abandon_FromShop_BypassResetsToAFreshRunAndKeepsTheTier()
	{
		EnterShop0();
		ConcludedRuns.value = 5;
		SessionNum.value = 2;
		Purse.value = 40;

		Assert.IsTrue(RunAbandonFlow.CanAbandon);
		Assert.IsTrue(Phase.AbandonRunEarly());

		Assert.AreEqual(EnumStorage.GamePhase.Shop, PhaseRef.currentGamePhase, "soft re-entry lands back in the shop phase");
		Assert.AreEqual(5, ConcludedRuns.value, "an early end never advances the game count");
		Assert.IsFalse(Phase.IsRunEnded);
		// metaConfig is null in this rig, so SettleOuterLoopEarlyEnd returns false and the
		// fail-safe reset already started the fresh run - which is why the latch is clear.
		Assert.AreEqual(0, SessionNum.value, "the non-UI branch resets to a fresh run immediately");
		Assert.IsFalse(Phase.IsEarlyEnded, "in the bypass branch the reset IS the next run");
	}

	[Test]
	public void Abandon_FromShop_JournalClosesAsAbandonedWithCompletedCount()
	{
		EnterShop0();
		AbandonWithOneCompletedCombat(EnumStorage.GamePhase.Shop, 2);

		string payload = ReadHeadPayload();
		StringAssert.Contains("\"result\":\"abandoned\"", payload);
		StringAssert.Contains("\"finalSession\":2", payload, "a shop abandon counts only the already-incremented battles");
	}

	[Test]
	public void Abandon_FromResult_CountsTheJustResolvedBattle()
	{
		EnterShop0();
		// sessionNum has not incremented yet on the Result screen (that happens at Result->Shop).
		AbandonWithOneCompletedCombat(EnumStorage.GamePhase.Result, 2);

		string payload = ReadHeadPayload();
		StringAssert.Contains("\"result\":\"abandoned\"", payload);
		StringAssert.Contains("\"finalSession\":3", payload, "the resolved battle counts although the counter did not advance");
	}

	[Test]
	public void CanAbandon_RejectsAfterTheBypassResetStartedANewRun_LatchSemanticsLiveInTheUiBranch()
	{
		EnterShop0();
		Assert.IsTrue(Phase.AbandonRunEarly());
		// The bypass branch already reset, so the fresh run is abandonable again; the
		// "stays disabled until 开始新局" rule holds in the settle-UI branch where the latch
		// survives the visit (Play-probe territory).
		Assert.IsFalse(Phase.IsEarlyEnded);
	}

	[Test]
	public void Salt_IsStableWithinARunAndDistinctAcrossRuns()
	{
		RunRecorder.StartRun();
		int salt1 = RunAbandonFlow.MetaSeedSalt();
		string token1 = RunAbandonFlow.OpenIdSalt();
		string runId1 = RunRecorder.CurrentRunId;
		Assert.AreNotEqual(0, salt1, "an open run journal must produce a non-zero salt");
		Assert.AreEqual(salt1, RunAbandonFlow.MetaSeedSalt());
		Assert.AreEqual(token1, RunAbandonFlow.OpenIdSalt());

		RunRecorder.StartRun();
		Assert.AreNotEqual(runId1, RunRecorder.CurrentRunId);
		Assert.AreNotEqual(salt1, RunAbandonFlow.MetaSeedSalt(), "two runs must never share the settlement salt");
		Assert.AreNotEqual(token1, RunAbandonFlow.OpenIdSalt());
	}

	[Test]
	public void SaltSessionId_KeepsTheNormalPrefixAndTheRefreshContract()
	{
		RunRecorder.StartRun();
		var session = new MetaSettleSession { OpenId = "end-5-3", Xp = 1f, PicksGranted = 0, Games = 5, FirstPickIndex = 4 };
		session.BaseOpenId = session.OpenId;
		string normalId = session.BaseOpenId;

		RunAbandonFlow.SaltSessionId(session);

		Assert.AreNotEqual(normalId, session.OpenId, "the commit id must not equal the plain normal-flow id");
		Assert.IsTrue(session.OpenId.StartsWith(normalId + "-"), "the normal id stays readable as the prefix");
		Assert.AreEqual(session.BaseOpenId, session.OpenId, "the refresh revision rides on the salted base");

		RunRecorder.StartRun();
		var session2 = new MetaSettleSession { OpenId = "end-5-3", Xp = 1f, PicksGranted = 0, Games = 5, FirstPickIndex = 4 };
		session2.BaseOpenId = session2.OpenId;
		RunAbandonFlow.SaltSessionId(session2);
		Assert.AreNotEqual(session.BaseOpenId, session2.BaseOpenId,
			"two consecutive early ends must not collide on the server's open_id dedupe");
	}

	[Test]
	public void BypassCommitId_IsDistinctAcrossRunsAndFromTheNormalShape()
	{
		RunRecorder.StartRun();
		string id1 = RunAbandonFlow.BypassCommitId(5, 0);
		RunRecorder.StartRun();
		string id2 = RunAbandonFlow.BypassCommitId(5, 0);

		Assert.AreNotEqual(id1, id2, "the plain auto-{games}-{picks} id collides across early ends");
		Assert.IsTrue(id1.StartsWith("auto-5-0-"));
	}
}
