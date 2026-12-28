using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Regression tests for GhostPoolPublisherWindow local recording persistence and inspection:
/// Recording previously lacked [Serializable], so JsonUtility wrote only "{}" to disk and every
/// domain reload (including exiting Play mode) wiped all saved recordings from the window.
/// Tests exercise the real window form/save/load methods against an isolated temp file so the
/// developer's actual Library/OneDeckGhostPool/recordings.json is never touched.
/// </summary>
public class GhostPoolPublisherWindowTests
{
	private string _tempDir;
	private string _recordingsPath;
	private List<GhostPoolPublisherWindow> _windows;

	[SetUp]
	public void SetUp()
	{
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_gp_pub_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		_recordingsPath = Path.Combine(_tempDir, "recordings.json");
		GhostPoolPublisherWindow.OverrideRecordingsFilePathForTests = _recordingsPath;
		_windows = new List<GhostPoolPublisherWindow>();
	}

	[TearDown]
	public void TearDown()
	{
		foreach (GhostPoolPublisherWindow w in _windows)
		{
			if (w != null) UnityEngine.Object.DestroyImmediate(w);
		}
		_windows.Clear();
		DestroyTrackedObjects();
		GhostPoolPublisherWindow.OverrideRecordingsFilePathForTests = null;
		if (Directory.Exists(_tempDir))
		{
			try { Directory.Delete(_tempDir, true); }
			catch (IOException) { }
		}
	}

	private GhostPoolPublisherWindow CreateWindow()
	{
		GhostPoolPublisherWindow w = ScriptableObject.CreateInstance<GhostPoolPublisherWindow>();
		_windows.Add(w);
		return w;
	}

	[Test]
	public void ManualRecording_SurvivesReloadFromDisk_WithCardsAndStats()
	{
		GhostPoolPublisherWindow w1 = CreateWindow();
		w1.SetManualFormForTests("deck_s3", "0.3.0", 3, 39, 1, 2,
			"GRAVE_PUNCH_4.0\r\nLAST_GIFT, WAR_TRAINER\nAVENGER_4.0,GRAVE_DREDGER\nSPIKE_SKELETON_4.0");
		Assert.IsTrue(w1.SaveManualListRecording(), "Manual save should succeed when IDs are provided.");

		Assert.IsTrue(File.Exists(_recordingsPath), "Saving a recording must write the recordings JSON to disk.");
		string json = File.ReadAllText(_recordingsPath);
		Assert.IsTrue(json.Contains("\"items\""), "Persisted JSON must contain the items array, not an empty object.");
		Assert.IsTrue(json.Contains("GRAVE_PUNCH_4.0"), "Persisted JSON must contain the recorded cardTypeIDs.");

		GhostPoolPublisherWindow reloaded = CreateWindow();
		reloaded.ReloadRecordingsFromDisk();

		Assert.AreEqual(1, reloaded.RecordingCount);
		Assert.AreEqual("deck_s3 — 6 张 · session 3 · 0.3.0", reloaded.GetRecordingSummaryText(0));
		StringAssert.Contains("hpMax=39", reloaded.GetRecordingParamsText(0));
		StringAssert.Contains("winAmount=1", reloaded.GetRecordingParamsText(0));
		StringAssert.Contains("heartLeft=2", reloaded.GetRecordingParamsText(0));
		Assert.AreEqual("GRAVE_PUNCH_4.0, LAST_GIFT, WAR_TRAINER, AVENGER_4.0, GRAVE_DREDGER, SPIKE_SKELETON_4.0",
			reloaded.GetRecordingCardIdsText(0));
	}

	[Test]
	public void LegacyEmptyObjectFile_LoadsWithoutThrowing()
	{
		File.WriteAllText(_recordingsPath, "{}");

		GhostPoolPublisherWindow w = CreateWindow();
		Assert.DoesNotThrow(() => w.ReloadRecordingsFromDisk());
		Assert.AreEqual(0, w.RecordingCount);
	}

	[Test]
	public void SaveRecording_ClearsRecordName_SoNextSaveGetsAutoLabel()
	{
		GhostPoolPublisherWindow w = CreateWindow();
		w.SetManualFormForTests("my_custom", "0.3.0", 1, 30, 0, 3, "GRAVE_PUNCH_4.0");
		Assert.IsTrue(w.SaveManualListRecording());
		Assert.AreEqual("", w.CurrentRecordNameForTests, "Saving must clear the label box so subsequent saves do not reuse it.");

		w.SetManualFormForTests("", "0.3.0", 2, 31, 1, 2, "LAST_GIFT");
		Assert.IsTrue(w.SaveManualListRecording());

		GhostPoolPublisherWindow reloaded = CreateWindow();
		reloaded.ReloadRecordingsFromDisk();

		Assert.AreEqual(2, reloaded.RecordingCount);
		Assert.AreEqual("my_custom — 1 张 · session 1 · 0.3.0", reloaded.GetRecordingSummaryText(0));
		StringAssert.IsMatch(@"^ghost_\d{4}_\d{6} — 1 张 · session 2 · 0\.3\.0$", reloaded.GetRecordingSummaryText(1));
	}

	[Test]
	public void EmptyManualList_DoesNotWriteOrAddRecording()
	{
		GhostPoolPublisherWindow w = CreateWindow();
		w.SetManualFormForTests("empty", "0.3.0", 1, 30, 0, 3, "  , \r\n ");
		Assert.IsFalse(w.SaveManualListRecording(), "Whitespace-only manual input must be rejected.");
		Assert.IsFalse(File.Exists(_recordingsPath), "Rejected empty input must not create a recordings file.");

		w.ReloadRecordingsFromDisk();
		Assert.AreEqual(0, w.RecordingCount);
	}

	[Test]
	public void FillFormFromRecording_RestoresIdsAndStatsIntoNextSavedRecording()
	{
		GhostPoolPublisherWindow w = CreateWindow();
		w.SetManualFormForTests("src", "0.3.0", 4, 42, 5, 2, "GRAVE_PUNCH_4.0\nLAST_GIFT\nWAR_TRAINER");
		Assert.IsTrue(w.SaveManualListRecording());

		w.SetManualFormForTests("junk", "9.9.9", 1, 10, 9, 9, "JUNK_ID");
		w.FillFormFromRecording(0);
		Assert.IsTrue(w.SaveManualListRecording());

		GhostPoolPublisherWindow reloaded = CreateWindow();
		reloaded.ReloadRecordingsFromDisk();

		Assert.AreEqual(2, reloaded.RecordingCount);
		Assert.AreEqual("src — 3 张 · session 4 · 0.3.0", reloaded.GetRecordingSummaryText(1));
		Assert.AreEqual("GRAVE_PUNCH_4.0, LAST_GIFT, WAR_TRAINER", reloaded.GetRecordingCardIdsText(1));
		Assert.AreEqual("hpMax=42 · winAmount=5 · heartLeft=2", reloaded.GetRecordingParamsText(1));
	}

	[Test]
	public void RecordFromPhaseManager_SyncsWinAmountAndOtherStatsFromLiveRefs()
	{
		// sessionNum=4 with wins=2 (2 losses this run) proves winAmount comes from pm.wins, not sessionNum-1.
		PhaseManager pm = CreatePhaseManagerWithCards(
			new[] { "GRAVE_PUNCH_4.0", "LAST_GIFT", "WAR_TRAINER" }, 4, 2, 2, 45);

		GhostPoolPublisherWindow w = CreateWindow();
		w.SetManualFormForTests("", "0.3.0", 0, 20, 0, 3, "");

		Assert.IsTrue(w.RecordFromPhaseManager(pm), "Recording a non-empty PhaseManager deck should succeed.");

		GhostPoolPublisherWindow reloaded = CreateWindow();
		reloaded.ReloadRecordingsFromDisk();

		Assert.AreEqual(1, reloaded.RecordingCount);
		Assert.AreEqual("GRAVE_PUNCH_4.0, LAST_GIFT, WAR_TRAINER", reloaded.GetRecordingCardIdsText(0));
		Assert.AreEqual("hpMax=45 · winAmount=2 · heartLeft=2", reloaded.GetRecordingParamsText(0));
		StringAssert.IsMatch(@"^play_\d{4}_\d{6} — 3 张 · session 4 · 0\.3\.0$", reloaded.GetRecordingSummaryText(0));
	}

	[Test]
	public void RecordFromPhaseManager_ClampsNegativeWinsAndSkipsNullRefs()
	{
		PhaseManager pm = CreatePhaseManagerWithCards(new[] { "GRAVE_PUNCH_4.0" }, 2, -3, 1, 30);

		GhostPoolPublisherWindow w = CreateWindow();
		Assert.IsTrue(w.RecordFromPhaseManager(pm));
		w.ReloadRecordingsFromDisk();
		StringAssert.Contains("winAmount=0", w.GetRecordingParamsText(0));

		// Null SO refs must not clobber manually entered values on the form.
		pm.wins = null;
		pm.sessionNum = null;
		pm.hearts = null;
		w.SetManualFormForTests("", "0.3.0", 1, 30, 5, 3, "");
		Assert.IsTrue(w.RecordFromPhaseManager(pm));
		w.ReloadRecordingsFromDisk();

		Assert.AreEqual(2, w.RecordingCount);
		StringAssert.Contains("session 1", w.GetRecordingSummaryText(1));
		StringAssert.Contains("winAmount=5", w.GetRecordingParamsText(1));
		StringAssert.Contains("heartLeft=3", w.GetRecordingParamsText(1));
	}

	[Test]
	public void FormatUploadFailure_HttpZero_IncludesTargetUrlAndConnectionHint()
	{
		string msg = GhostPoolPublisherWindow.FormatUploadFailure(0, "http://127.0.0.1:3000", "Cannot connect to destination host");

		StringAssert.Contains("HTTP 0", msg);
		StringAssert.Contains("http://127.0.0.1:3000", msg);
		StringAssert.Contains("Cannot connect to destination host", msg);
		StringAssert.Contains("取消勾选 Local", msg);
	}

	[Test]
	public void FormatUploadFailure_HttpError_IncludesTargetUrlWithoutConnectionHint()
	{
		string msg = GhostPoolPublisherWindow.FormatUploadFailure(401, "http://8.153.150.197", "{\"error\":\"unknown_player\"}");

		StringAssert.Contains("HTTP 401", msg);
		StringAssert.Contains("http://8.153.150.197", msg);
		StringAssert.Contains("unknown_player", msg);
		Assert.IsFalse(msg.Contains("取消勾选 Local"), "HTTP server rejections must not suggest a connection failure.");
	}

	private readonly List<UnityEngine.Object> _trackedObjects = new List<UnityEngine.Object>();

	private T Track<T>(T obj) where T : UnityEngine.Object
	{
		_trackedObjects.Add(obj);
		return obj;
	}

	private void DestroyTrackedObjects()
	{
		for (int i = _trackedObjects.Count - 1; i >= 0; i--)
		{
			if (_trackedObjects[i] != null) UnityEngine.Object.DestroyImmediate(_trackedObjects[i]);
		}
		_trackedObjects.Clear();
	}

	private IntSO CreateIntValue(int value)
	{
		// IntSO.OnEnable resets value from valueOg when resetOnStart is true; set after CreateInstance.
		var so = ScriptableObject.CreateInstance<IntSO>();
		so.value = value;
		so.valueOg = value;
		return Track(so);
	}

	private PhaseManager CreatePhaseManagerWithCards(string[] cardTypeIDs, int sessionNum, int wins, int heartLeft, int hpMax)
	{
		DeckSO deckSo = Track(ScriptableObject.CreateInstance<DeckSO>());
		deckSo.deck = new List<GameObject>();
		foreach (string id in cardTypeIDs)
		{
			var go = new GameObject("Card_" + id);
			Track(go);
			CardScript cs = go.AddComponent<CardScript>();
			cs.cardTypeID = id;
			deckSo.deck.Add(go);
		}

		// PhaseManager has no [ExecuteAlways], so AddComponent in EditMode runs no lifecycle callbacks.
		var pmGo = new GameObject("TestPhaseManager");
		Track(pmGo);
		PhaseManager pm = pmGo.AddComponent<PhaseManager>();
		pm.playerDeckRef = deckSo;
		pm.sessionNum = CreateIntValue(sessionNum);
		pm.wins = CreateIntValue(wins);
		pm.hearts = CreateIntValue(heartLeft);
		PlayerStatusSO status = Track(ScriptableObject.CreateInstance<PlayerStatusSO>());
		status.hpMax = hpMax;
		pm.playerStatusRef = status;
		return pm;
	}
}
