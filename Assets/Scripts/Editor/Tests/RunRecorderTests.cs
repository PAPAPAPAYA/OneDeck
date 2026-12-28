using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Batch D EditMode tests (plan §4): run-journal event flow, run_end upload payload,
/// and crash recovery (unfinished run re-uploads as abandoned). Network is never
/// touched: the outbox only enqueues, and Flush is a no-op without a live client host.
/// </summary>
public class RunRecorderTests
{
	private string tempDir;
	private string identityPath;
	private string outboxPath;
	private ServerConfig config;

	[SetUp]
	public void SetUp()
	{
		tempDir = Path.Combine(Path.GetTempPath(), "onedeck_run_rec_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
		identityPath = Path.Combine(tempDir, "player_identity.json");
		outboxPath = Path.Combine(tempDir, "outbox.json");

		RunRecorder.OverrideDirectoryForTests = tempDir;
		UploadOutbox.OverrideFilePathForTests = outboxPath;
		PlayerIdentity.OverrideDirectoryForTests = tempDir;

		config = ScriptableObject.CreateInstance<ServerConfig>();
		config.enabled = true;
		ServerConfig.Active = config;

		WriteIdentity("pid-test");
	}

	[TearDown]
	public void TearDown()
	{
		RunRecorder.ResetForTests();
		UploadOutbox.DiscardAll();
		UploadOutbox.OverrideFilePathForTests = null;
		PlayerIdentity.ResetForTests();
		PlayerIdentity.OverrideDirectoryForTests = null;
		ServerConfig.Active = null;
		if (config != null) UnityEngine.Object.DestroyImmediate(config);
		if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
	}

	private void WriteIdentity(string playerId)
	{
		File.WriteAllText(identityPath, "{\"playerId\":\"" + playerId + "\",\"username\":\"tester\"}", new UTF8Encoding(false));
		PlayerIdentity.ResetForTests();
	}

	private string JournalPath
	{
		get { return Path.Combine(tempDir, "current_run.jsonl"); }
	}

	[Test]
	public void FullRunFlow_ProducesCompleteUploadPayload()
	{
		RunRecorder.StartRun();
		RunRecorder.OnShopEnter(10);
		RunRecorder.OnPayday(15);
		RunRecorder.OnCardOffered("wolf", false);
		RunRecorder.OnCardOffered("shrine", true);
		RunRecorder.OnCardBought("wolf");
		RunRecorder.OnReroll();
		RunRecorder.CloseShopVisit(5, 1, 30);
		RunRecorder.RecordCombatEnd(1, CombatOutcome.Win, 4, 6, 12);
		RunRecorder.CloseRun(RunRecorder.ResultVictory, 1, 4, new List<string> { "wolf", "shrine" });

		Assert.AreEqual(1, UploadOutbox.PendingCount, "run record must be enqueued");
		UploadOutbox.ResetCacheForTests();
		string payload = UploadOutbox.PendingCount > 0 ? ReadHeadPayload() : null;

		StringAssert.Contains("\"runId\"", payload);
		StringAssert.Contains("\"result\":\"victory\"", payload);
		StringAssert.Contains("\"goldEnter\":10", payload);
		StringAssert.Contains("\"goldAfterPayday\":15", payload);
		StringAssert.Contains("\"goldExit\":5", payload);
		StringAssert.Contains("\"hpMax\":30", payload);
		StringAssert.Contains("\"rerollCount\":1", payload);
		StringAssert.Contains("\"bought\":[\"wolf\"]", payload);
		StringAssert.Contains("\"utilityOffered\":[\"shrine\"]", payload);
		StringAssert.Contains("\"rounds\":6", payload);
		StringAssert.Contains("\"opponentDeckId\":12", payload);
		StringAssert.Contains("\"playerId\":\"pid-test\"", payload);
	}

	private string ReadHeadPayload()
	{
		// re-read the head item through the public seam: enqueue happens-before, cache was reset
		var items = JsonUtility.FromJson<OutboxPeek>(File.ReadAllText(outboxPath));
		return items != null && items.items != null && items.items.Count > 0 ? items.items[0].jsonPayload : null;
	}

	[Serializable]
	private class OutboxPeek
	{
		public List<UploadOutbox.PendingRequest> items = new List<UploadOutbox.PendingRequest>();
	}

	[Test]
	public void UnregisteredRun_StaysInJournal_ForLaterRecovery()
	{
		File.Delete(identityPath);
		PlayerIdentity.ResetForTests();

		RunRecorder.StartRun();
		RunRecorder.RecordCombatEnd(0, CombatOutcome.Win, 3, 4, 0);
		RunRecorder.CloseRun(RunRecorder.ResultVictory, 0, 3, new List<string> { "wolf" });

		Assert.AreEqual(0, UploadOutbox.PendingCount, "no identity: nothing to attach the run to");
		Assert.IsTrue(File.Exists(JournalPath), "journal must survive for the next start");
		Assert.IsTrue(File.ReadAllText(JournalPath).Contains("\"result\":\"victory\""));
	}

	[Test]
	public void Recovery_UnfinishedRun_ReuploadsAsAbandoned()
	{
		string oldRun = "{\"runId\":\"run-old\",\"playerId\":\"\",\"gameVersion\":\"0.1.0\",\"result\":\"\",\"startedAt\":\"t\",\"finalSession\":4,\"combats\":[{\"sessionNum\":0,\"won\":true,\"heartsLeft\":3,\"rounds\":5,\"opponentDeckId\":0,\"ts\":\"t\"}]}";
		File.WriteAllText(JournalPath, oldRun + "\n", new UTF8Encoding(false));

		RunRecorder.StartRun();

		Assert.AreEqual(1, UploadOutbox.PendingCount, "unfinished previous run must be re-uploaded");
		string payload = ReadHeadPayload();
		StringAssert.Contains("\"runId\":\"run-old\"", payload);
		StringAssert.Contains("\"result\":\"abandoned\"", payload);
		StringAssert.Contains("\"playerId\":\"pid-test\"", payload);
		StringAssert.Contains("\"finalSession\":4", payload);

		// the new run opened afterwards must have a different id
		Assert.IsFalse(File.ReadAllText(JournalPath).Contains("run-old"));
	}

	[Test]
	public void Recovery_TornTailLine_IsSkipped()
	{
		string good = "{\"runId\":\"run-good\",\"playerId\":\"pid-test\",\"gameVersion\":\"0.1.0\",\"result\":\"defeat\",\"startedAt\":\"t\",\"combats\":[{\"sessionNum\":0,\"won\":false,\"heartsLeft\":1,\"rounds\":2,\"opponentDeckId\":0,\"ts\":\"t\"}]}";
		File.WriteAllText(JournalPath, good + "\n{\"runId\":\"run-torn\",\"resu", new UTF8Encoding(false));

		RunRecorder.StartRun();

		Assert.AreEqual(1, UploadOutbox.PendingCount);
		StringAssert.Contains("\"runId\":\"run-good\"", ReadHeadPayload());
		StringAssert.Contains("\"result\":\"defeat\"", ReadHeadPayload());
	}


	[Test]
	public void Recovery_ZeroCombatRun_IsNotUploaded()
	{
		string oldRun = "{\"runId\":\"run-empty\",\"playerId\":\"pid-test\",\"gameVersion\":\"0.1.0\",\"result\":\"\",\"startedAt\":\"t\",\"shopVisits\":[{\"sessionNum\":0,\"offered\":[\"wolf\"],\"utilityOffered\":[],\"bought\":[],\"rerollCount\":0,\"seenPoolPct\":0.1,\"goldEnter\":10,\"goldAfterPayday\":15,\"goldExit\":5,\"ts\":\"t\"}]}";
		File.WriteAllText(JournalPath, oldRun + "\n", new UTF8Encoding(false));

		RunRecorder.StartRun();

		Assert.AreEqual(0, UploadOutbox.PendingCount, "a run with zero completed combats must never be uploaded");
	}

	[Test]
	public void CloseRun_ZeroCombats_IsNotUploaded()
	{
		RunRecorder.StartRun();
		RunRecorder.CloseShopVisit(0, 0, 0);
		RunRecorder.CloseRun(RunRecorder.ResultVictory, 0, 3, new List<string> { "wolf" });

		Assert.AreEqual(0, UploadOutbox.PendingCount, "defensive: a zero-combat finished run must not enqueue");
	}


	/// <summary>SaveSnapshot appends full-run lines, so assertions must target the newest one.</summary>
	private string LastJournalSnapshot()
	{
		string[] lines = File.ReadAllLines(JournalPath);
		for (int i = lines.Length - 1; i >= 0; i--)
		{
			if (!string.IsNullOrWhiteSpace(lines[i])) return lines[i];
		}
		return string.Empty;
	}

	private static int CountOccurrences(string text, string needle)
	{
		if (text == null) return 0;
		int count = 0;
		int idx = 0;
		while ((idx = text.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
		{
			count++;
			idx += needle.Length;
		}
		return count;
	}

	[Test]
	public void CombatSeries_CapturedPerCombat_AndClearedBetweenCombats()
	{
		RunRecorder.StartRun();
		RunRecorder.RecordCombatSample(new RunCombatSample
		{
			revealIndex = 1, roundNum = 1, ownerHP = 20, enemyHP = 15, ownerShield = 2, enemyShield = 0,
			ownerDeckSize = 10, enemyDeckSize = 10, side = RunCombatSample.SideOwner, cardTypeID = "wolf"
		});
		RunRecorder.RecordCombatSample(new RunCombatSample
		{
			revealIndex = 2, roundNum = 1, ownerHP = 18, enemyHP = 15, ownerShield = 2, enemyShield = 0,
			ownerDeckSize = 10, enemyDeckSize = 9, side = RunCombatSample.SideEnemy, cardTypeID = "shrine"
		});
		RunRecorder.RecordCombatEnd(1, CombatOutcome.Win, 4, 6, 12);

		string snapshot = LastJournalSnapshot();
		StringAssert.Contains("\"series\":[{\"revealIndex\":1,\"roundNum\":1,\"ownerHP\":20,\"enemyHP\":15,\"ownerShield\":2,\"enemyShield\":0,\"ownerDeckSize\":10,\"enemyDeckSize\":10,\"side\":0,\"cardTypeID\":\"wolf\"}", snapshot);
		Assert.AreEqual(1, CountOccurrences(snapshot, "\"revealIndex\":2"), "combat 1 must carry exactly 2 samples");

		// The second combat must not inherit the first combat's samples.
		RunRecorder.RecordCombatSample(new RunCombatSample
		{
			revealIndex = 1, roundNum = 2, ownerHP = 18, enemyHP = 10, ownerShield = 0, enemyShield = 0,
			ownerDeckSize = 9, enemyDeckSize = 8, side = RunCombatSample.SideOwner, cardTypeID = "wolf"
		});
		RunRecorder.RecordCombatEnd(2, CombatOutcome.Loss, 2, 3, 12);

		snapshot = LastJournalSnapshot();
		Assert.AreEqual(2, CountOccurrences(snapshot, "\"revealIndex\":1"), "each combat's series restarts at revealIndex 1");
		Assert.AreEqual(1, CountOccurrences(snapshot, "\"revealIndex\":2"), "combat 2 must carry exactly 1 sample");
		Assert.AreEqual(1, CountOccurrences(snapshot, "\"cardTypeID\":\"shrine\""), "combat 1 series must survive the second RecordCombatEnd");
	}

	[Test]
	public void CombatSeries_OnCombatStart_ClearsUnclosedSamples()
	{
		RunRecorder.StartRun();
		// A tutorial-style combat that never reaches RecordCombatEnd must not leak samples.
		RunRecorder.RecordCombatSample(new RunCombatSample
		{
			revealIndex = 1, roundNum = 1, ownerHP = 20, enemyHP = 20, side = RunCombatSample.SideNeutral, cardTypeID = "START"
		});
		RunRecorder.OnCombatStart();
		RunRecorder.RecordCombatSample(new RunCombatSample
		{
			revealIndex = 1, roundNum = 1, ownerHP = 20, enemyHP = 18, side = RunCombatSample.SideOwner, cardTypeID = "wolf"
		});
		RunRecorder.RecordCombatEnd(1, CombatOutcome.Win, 4, 6, 12);

		string snapshot = LastJournalSnapshot();
		StringAssert.Contains("\"series\":[{\"revealIndex\":1,\"roundNum\":1,\"ownerHP\":20,\"enemyHP\":18", snapshot);
		StringAssert.DoesNotContain("\"cardTypeID\":\"START\"", snapshot, "unclosed combat samples must be dropped at the next combat start");
	}

	[Test]
	public void CombatSeries_ConfigOff_IsNotCaptured()
	{
		config.includeCombatSeries = false;
		RunRecorder.StartRun();
		RunRecorder.RecordCombatSample(new RunCombatSample
		{
			revealIndex = 1, roundNum = 1, ownerHP = 20, enemyHP = 15, side = RunCombatSample.SideOwner, cardTypeID = "wolf"
		});
		RunRecorder.RecordCombatEnd(1, CombatOutcome.Win, 4, 6, 12);

		// JsonUtility normalizes a null list to "series":[]; assert no sample objects leak.
		Assert.IsFalse(LastJournalSnapshot().Contains("\"series\":[{"), "series off: no sample objects may be captured");
	}


	[Test]
	public void DrawEntries_CarryKindReasonFields_AndForcedReasonOnlyOnForced()
	{
		RunRecorder.StartRun();
		// Forced draw: kind, cap reason from the conclusion record, HP, reveals, signed seed.
		var conclusion = new BudgetCapConclusion(BudgetCapKind.Rounds, 60, 1500, 88, 12);
		RunRecorder.RecordCombatEnd(1, CombatOutcome.DrawForced, 3, 6, 12,
			ownerHp: 7, enemyHp: 9, conclusion: conclusion, reveals: 1500, combatSeed: -559038737);
		// Natural draw: no forcedReason even though a record is passed.
		RunRecorder.RecordCombatEnd(2, CombatOutcome.DrawNatural, 3, 6, 12,
			ownerHp: 0, enemyHp: 0, conclusion: conclusion, reveals: 42, combatSeed: 123);

		string snapshot = LastJournalSnapshot();
		StringAssert.Contains("\"drawKind\":\"forced\"", snapshot);
		StringAssert.Contains("\"forcedReason\":\"rounds\"", snapshot);
		StringAssert.Contains("\"combatSeed\":-559038737", snapshot);
		StringAssert.Contains("\"reveals\":1500", snapshot);
		StringAssert.Contains("\"ownerHp\":7", snapshot);
		StringAssert.Contains("\"enemyHp\":9", snapshot);
		StringAssert.Contains("\"drawKind\":\"natural\"", snapshot);
		Assert.AreEqual(1, CountOccurrences(snapshot, "\"forcedReason\":\"rounds\""),
			"forcedReason must be written only for the forced entry");
	}

	[Test]
	public void AbnormalEntry_EmitsAbnormalDrawKindAndNoForcedReason()
	{
		RunRecorder.StartRun();
		RunRecorder.RecordCombatEnd(1, CombatOutcome.Abnormal, 3, 0, 12,
			ownerHp: 5, enemyHp: 7, conclusion: null, reveals: 0, combatSeed: 777);

		string snapshot = LastJournalSnapshot();
		StringAssert.Contains("\"won\":false", snapshot);
		StringAssert.Contains("\"drawKind\":\"abnormal\"", snapshot);
		StringAssert.Contains("\"forcedReason\":\"\"", snapshot);
	}

	[Test]
	public void OrdinaryCombats_EmitDefaults_ForTheDrawFields()
	{
		RunRecorder.StartRun();
		RunRecorder.RecordCombatEnd(1, CombatOutcome.Win, 4, 6, 12);
		RunRecorder.RecordCombatEnd(2, CombatOutcome.Loss, 2, 3, 12);

		string snapshot = LastJournalSnapshot();
		Assert.AreEqual(2, CountOccurrences(snapshot, "\"drawKind\":\"\""),
			"JsonUtility must still emit the empty drawKind for ordinary combats");
		Assert.AreEqual(2, CountOccurrences(snapshot, "\"forcedReason\":\"\""), "no forced reason on ordinary combats");
		Assert.IsFalse(snapshot.Contains("\"drawKind\":\"forced\""), "no draw marker on ordinary combats");
		Assert.AreEqual(0, CountOccurrences(snapshot, "\"forcedReason\":\"r"), "no forced reason anywhere");
	}

	[Test]
	public void Recovery_LegacyCombatEntry_LoadsWithZeroDrawFields()
	{
		// An old journal line without the new fields: JsonUtility loads missing ints as 0 and
		// missing strings as "", so recovered combats upload as ordinary non-draw rows.
		string oldRun = "{\"runId\":\"run-legacy-fields\",\"playerId\":\"pid-test\",\"gameVersion\":\"0.1.0\",\"result\":\"\",\"combats\":[{\"sessionNum\":0,\"won\":false,\"heartsLeft\":1,\"rounds\":2,\"opponentDeckId\":0,\"ts\":\"t\"}]}";
		File.WriteAllText(JournalPath, oldRun + "\n", new UTF8Encoding(false));

		RunRecorder.StartRun();

		Assert.AreEqual(1, UploadOutbox.PendingCount, "unfinished previous run must be re-uploaded");
		string payload = ReadHeadPayload();
		StringAssert.Contains("\"drawKind\":\"\"", payload);
		StringAssert.Contains("\"ownerHp\":0", payload);
		StringAssert.Contains("\"combatSeed\":0", payload);
		StringAssert.Contains("\"result\":\"abandoned\"", payload);
	}
}
