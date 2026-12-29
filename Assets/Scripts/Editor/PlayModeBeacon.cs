using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Writes Library/onedeck-play-state.json for the DSH claim broker Play Mode lock.
// Library/ is outside Assets/, so writing snapshots never triggers asset import or script recompilation.
[InitializeOnLoad]
public static class PlayModeBeacon
{
	private const double HeartbeatIntervalSeconds = 3.0;
	private static readonly string StatePath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/onedeck-play-state.json"));
	private static double _nextHeartbeatTime;
	private static bool _warnedSinceLastSuccess;

	[Serializable]
	private sealed class PlayStateSnapshot
	{
		public bool isPlaying;
		public int pid;
		public long heartbeatAtMs;
		public long updatedAtMs;
		public string reason;
	}

	static PlayModeBeacon()
	{
		// AssetImportWorker child processes run [InitializeOnLoad] in batch mode; their PID must never own or overwrite the editor beacon.
		if (Application.isBatchMode) return;
		EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
		EditorApplication.update += OnEditorUpdate;
		EditorApplication.quitting += OnEditorQuitting;
		// Static constructor re-runs after a Play Mode domain reload and captures the post-reload engine state.
		WriteSnapshot(EditorApplication.isPlaying, "initialize");
	}

	private static void OnPlayModeStateChanged(PlayModeStateChange state)
	{
		if (state == PlayModeStateChange.EnteredPlayMode)
		{
			_nextHeartbeatTime = 0.0;
			WriteSnapshot(true, "EnteredPlayMode");
		}
		else if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
		{
			// Release lock-seeking readers at Stop press time rather than waiting for the next domain reload.
			WriteSnapshot(false, state.ToString());
		}
	}

	private static void OnEditorUpdate()
	{
		if (!EditorApplication.isPlaying) return;
		double now = EditorApplication.timeSinceStartup;
		if (now < _nextHeartbeatTime) return;
		_nextHeartbeatTime = now + HeartbeatIntervalSeconds;
		WriteSnapshot(true, "heartbeat");
	}

	private static void OnEditorQuitting()
	{
		EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
		EditorApplication.update -= OnEditorUpdate;
		EditorApplication.quitting -= OnEditorQuitting;
		WriteSnapshot(false, "quitting");
	}

	private static void WriteSnapshot(bool isPlaying, string reason)
	{
		try
		{
			// Epoch milliseconds (UTC) let an external Host process measure heartbeat staleness on the same wall clock.
			long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			var snapshot = new PlayStateSnapshot
			{
				isPlaying = isPlaying,
				pid = System.Diagnostics.Process.GetCurrentProcess().Id,
				heartbeatAtMs = nowMs,
				updatedAtMs = nowMs,
				reason = reason,
			};
			string json = JsonUtility.ToJson(snapshot);
			string directory = Path.GetDirectoryName(StatePath);
			if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
			string tmpPath = StatePath + ".tmp";
			File.WriteAllText(tmpPath, json, new UTF8Encoding(false));
			File.Copy(tmpPath, StatePath, true);
			File.Delete(tmpPath);
			_warnedSinceLastSuccess = false;
		}
		catch (Exception ex)
		{
			// Beacon failure must never break Play Mode; warn once until the next successful write.
			if (_warnedSinceLastSuccess) return;
			_warnedSinceLastSuccess = true;
			Debug.LogWarning($"[PlayModeBeacon] Failed to write Play state beacon (throttled until next success): {ex.Message}");
		}
	}
}
