using System;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using OneDeckPlayTools;

/// <summary>Pure helpers of the editor-only outer-loop Play tooling (no Play Mode needed).</summary>
public class OuterLoopPlayToolTests
{
	[Test]
	public void PresetTable_CoversTheRuledRowWidthsAndCapacityShapes()
	{
		OuterLoopPresetInfo g8 = OuterLoopPlayFixtures.Info(OuterLoopPreset.G8_WideRow);
		OuterLoopPresetInfo g10 = OuterLoopPlayFixtures.Info(OuterLoopPreset.G10_FixedXp5);
		OuterLoopPresetInfo graduated = OuterLoopPlayFixtures.Info(OuterLoopPreset.Graduated_WithPicks);
		OuterLoopPresetInfo maxSlots = OuterLoopPlayFixtures.Info(OuterLoopPreset.G21_MaxSlots);

		Assert.AreEqual(8, g8.games, "G8 is the first 4-slot row");
		Assert.IsTrue(g8.granted >= 1);
		Assert.AreEqual(10, g10.games, "run-10 carries the fixed XP offer as the 5th slot");
		Assert.IsTrue(g10.granted >= 1);
		Assert.IsTrue(graduated.allOwned, "the graduated preset owns every pool TypeID");
		Assert.IsTrue(graduated.granted >= 1, "graduated still has granted picks to consume");
		Assert.AreEqual(21, maxSlots.games, "the settle visit steps back to G20 for the 14 ceiling");
		Assert.AreEqual(0, maxSlots.granted);
		Assert.AreEqual(10, maxSlots.purchases);
		Assert.AreEqual(System.Enum.GetValues(typeof(OuterLoopPreset)).Length, OuterLoopPlayFixtures.Presets.Length);
	}

	[Test]
	public void Rect_OverlapsAndContains_UseWorldEdges()
	{
		var a = new OuterLoopRect { xMin = 0f, xMax = 2f, yMin = 0f, yMax = 2f, valid = true };
		var inside = new OuterLoopRect { xMin = 0.5f, xMax = 1.5f, yMin = 0.5f, yMax = 1.5f, valid = true };
		var seam = new OuterLoopRect { xMin = 2f, xMax = 3f, yMin = 0.5f, yMax = 1.5f, valid = true };
		var over = new OuterLoopRect { xMin = 1.5f, xMax = 2.5f, yMin = 1.5f, yMax = 2.5f, valid = true };

		Assert.IsTrue(a.Contains(inside));
		Assert.IsFalse(a.Overlaps(seam), "touching edges are not an overlap");
		Assert.IsTrue(a.Overlaps(over));
		Assert.IsFalse(a.Overlaps(OuterLoopRect.Invalid()));
	}
}

public class OuterLoopSceneIntRestoreTests : PhaseFlowTestFixture
{
	[Test]
	public void RestoreSandbox_ReturnsTheSceneCountersCapturedBeforeSeeding()
	{
		ConcludedRuns.value = 8;
		Shop.deckSlotPurchasesRef.value = 2;
		Shop.upgradeSlotPurchasesRef.value = 3;
		OuterLoopPlayFixtures.EnsureSandbox();
		try
		{
			OuterLoopPlayFixtures.CaptureSceneInts(Phase, Shop);
			OuterLoopPlayFixtures.CaptureSceneInts(Phase, Shop);

			ConcludedRuns.value = 21;
			Shop.deckSlotPurchasesRef.value = 9;
			Shop.upgradeSlotPurchasesRef.value = 10;
		}
		finally
		{
			OuterLoopPlayFixtures.RestoreSandbox();
		}

		Assert.AreEqual(8, ConcludedRuns.value, "G returns to its pre-seed value");
		Assert.AreEqual(2, Shop.deckSlotPurchasesRef.value, "deck-slot meter purchases return to their pre-seed value");
		Assert.AreEqual(3, Shop.upgradeSlotPurchasesRef.value, "upgrade-slot meter purchases return to their pre-seed value");
	}

	[Test]
	public void RestoreSandbox_DropsOverridesWhosePreviousDirectoryWasDeleted()
	{
		string oldDir = Path.Combine(Path.GetTempPath(),
			"onedeck_outerloop_restore_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(oldDir);
		string prevMeta = MetaProgressStore.OverrideFilePathForTests;
		string prevRun = RunRecorder.OverrideDirectoryForTests;
		string prevOpponent = OpponentDeckCache.OverrideDirectoryForTests;
		string prevOutbox = UploadOutbox.OverrideFilePathForTests;
		ServerConfig prevServer = ServerConfig.Active;
		string sandboxDirUsed = null;
		try
		{
			MetaProgressStore.OverrideFilePathForTests = Path.Combine(oldDir, "meta_progress.json");
			RunRecorder.OverrideDirectoryForTests = oldDir;
			OpponentDeckCache.OverrideDirectoryForTests = oldDir;
			UploadOutbox.OverrideFilePathForTests = Path.Combine(oldDir, "outbox.json");

			OuterLoopPlayFixtures.EnsureSandbox();
			sandboxDirUsed = OuterLoopPlayFixtures.SandboxDir;

			// The nested teardown order: MetaTestSandbox.Restore() ran first and deleted its
			// dir, so the captured previous overrides now dangle at a missing directory.
			Directory.Delete(oldDir, true);

			OuterLoopPlayFixtures.RestoreSandbox();

			Assert.IsNull(MetaProgressStore.OverrideFilePathForTests, "a deleted previous dir falls back to null, not the dangling path");
			Assert.IsNull(RunRecorder.OverrideDirectoryForTests, "a deleted previous dir falls back to null, not the dangling path");
			Assert.IsNull(OpponentDeckCache.OverrideDirectoryForTests, "a deleted previous dir falls back to null, not the dangling path");
			Assert.IsNull(UploadOutbox.OverrideFilePathForTests, "a deleted previous dir falls back to null, not the dangling path");
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = prevMeta;
			RunRecorder.OverrideDirectoryForTests = prevRun;
			OpponentDeckCache.OverrideDirectoryForTests = prevOpponent;
			UploadOutbox.OverrideFilePathForTests = prevOutbox;
			ServerConfig.Active = prevServer;
			if (sandboxDirUsed != null && Directory.Exists(sandboxDirUsed)) Directory.Delete(sandboxDirUsed, true);
			if (Directory.Exists(oldDir)) Directory.Delete(oldDir, true);
		}
	}

	[Test]
	public void RestoreSandbox_KeepsPreviousOverridesWhenTheirDirectoriesStillExist()
	{
		string oldDir = Path.Combine(Path.GetTempPath(),
			"onedeck_outerloop_restore_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(oldDir);
		string prevMeta = MetaProgressStore.OverrideFilePathForTests;
		string prevRun = RunRecorder.OverrideDirectoryForTests;
		string prevOpponent = OpponentDeckCache.OverrideDirectoryForTests;
		string prevOutbox = UploadOutbox.OverrideFilePathForTests;
		ServerConfig prevServer = ServerConfig.Active;
		string sandboxDirUsed = null;
		string oldMeta = Path.Combine(oldDir, "meta_progress.json");
		string oldOutbox = Path.Combine(oldDir, "outbox.json");
		try
		{
			MetaProgressStore.OverrideFilePathForTests = oldMeta;
			RunRecorder.OverrideDirectoryForTests = oldDir;
			OpponentDeckCache.OverrideDirectoryForTests = oldDir;
			UploadOutbox.OverrideFilePathForTests = oldOutbox;

			OuterLoopPlayFixtures.EnsureSandbox();
			sandboxDirUsed = OuterLoopPlayFixtures.SandboxDir;
			OuterLoopPlayFixtures.RestoreSandbox();

			Assert.AreEqual(oldMeta, MetaProgressStore.OverrideFilePathForTests, "an existing previous dir is restored verbatim");
			Assert.AreEqual(oldDir, RunRecorder.OverrideDirectoryForTests, "an existing previous dir is restored verbatim");
			Assert.AreEqual(oldDir, OpponentDeckCache.OverrideDirectoryForTests, "an existing previous dir is restored verbatim");
			Assert.AreEqual(oldOutbox, UploadOutbox.OverrideFilePathForTests, "an existing previous dir is restored verbatim");
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = prevMeta;
			RunRecorder.OverrideDirectoryForTests = prevRun;
			OpponentDeckCache.OverrideDirectoryForTests = prevOpponent;
			UploadOutbox.OverrideFilePathForTests = prevOutbox;
			ServerConfig.Active = prevServer;
			if (sandboxDirUsed != null && Directory.Exists(sandboxDirUsed)) Directory.Delete(sandboxDirUsed, true);
			if (Directory.Exists(oldDir)) Directory.Delete(oldDir, true);
		}
	}

	[Test]
	public void CloseOpenRunJournalForQuit_WritesOnceIntoTheLiveOverrideDir_AndIsIdempotent()
	{
		string journalDir = Path.Combine(Path.GetTempPath(),
			"onedeck_outerloop_journal_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(journalDir);
		string prevRun = RunRecorder.OverrideDirectoryForTests;
		string prevOutbox = UploadOutbox.OverrideFilePathForTests;
		bool prevIsolated = ServerConfig.SessionTelemetryIsolated;
		string journalFile = Path.Combine(journalDir, "editor_play_run.jsonl");
		try
		{
			RunRecorder.OverrideDirectoryForTests = journalDir;
			UploadOutbox.OverrideFilePathForTests = Path.Combine(journalDir, "outbox.json");
			// Isolation suppresses UploadCurrent so the test never enqueues or flushes anything.
			ServerConfig.SessionTelemetryIsolated = true;
			RunRecorder.ResetForTests();
			RunRecorder.StartRun();
			Assert.IsFalse(RunRecorder.IsCurrentRunEnded, "precondition: an open run journal");

			// The restore paths call this while the override still points at the live sandbox
			// dir, so the abandoned snapshot must land there (never in a deleted dir).
			Phase.CloseOpenRunJournalForQuit();
			Assert.IsTrue(RunRecorder.IsCurrentRunEnded, "the teardown close ends the open run");
			string[] lines = File.ReadAllLines(journalFile);
			Assert.AreEqual(2, lines.Length, "the StartRun snapshot plus exactly one abandoned close snapshot");
			StringAssert.Contains(RunRecorder.ResultAbandoned, lines[1]);

			Phase.CloseOpenRunJournalForQuit();
			Assert.AreEqual(2, File.ReadAllLines(journalFile).Length, "the second close (later restore or Application.quitting) is a no-op");
		}
		finally
		{
			RunRecorder.ResetForTests();
			ServerConfig.SessionTelemetryIsolated = prevIsolated;
			RunRecorder.OverrideDirectoryForTests = prevRun;
			UploadOutbox.OverrideFilePathForTests = prevOutbox;
			if (Directory.Exists(journalDir)) Directory.Delete(journalDir, true);
		}
	}
}
