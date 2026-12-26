using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// The player's outer-loop state (economy doc 12). `owned` holds the PULL-POOL typeIDs (the 81
	/// non-Commons) - the 32 default-open Commons never appear here.
	/// </summary>
	public class MetaProgress
	{
		public float careerXp;
		public int picksGranted;
		/// <summary>High-water concluded-run count (G). Only raised, never lowered; restored from the
		/// mirror at startup to drive Due presentation. Numeric slot/run-shape gates read fixedUnlocks
		/// instead (plan-ftue-unlock-pacing-2026-12-22 §2).</summary>
		public int concludedRuns;
		public readonly Dictionary<string, int> metaTiers = new Dictionary<string, int>();
		public readonly HashSet<string> owned = new HashSet<string>();
		/// <summary>Obtained fixed unlock ids (catalog keys). NEVER put card typeIDs here and never
		/// put these ids into owned - the two sets feed different systems (plan §4.5.4).</summary>
		public readonly HashSet<string> fixedUnlocks = new HashSet<string>();

		public int MetaTier(string id)
		{
			int v;
			return metaTiers.TryGetValue(id, out v) ? v : 0;
		}

		public void AddMetaTier(string id)
		{
			metaTiers[id] = MetaTier(id) + 1;
		}
	}

	/// <summary>
	/// Process-wide holder + the LOCAL MIRROR (plan E5). The mirror persists to persistentDataPath so
	/// an offline session keeps its unlocks (economy doc 12: "unlocks cached locally, committed on
	/// reconnect"); the server state merges over it monotonically at startup (`MetaStateClient.Merge`).
	/// </summary>
	public static class MetaProgressStore
	{
		[Serializable]
		private class MirrorDto
		{
			/// <summary>1 = post fixed-unlock schema. Files without it are pre-plan mirrors and are
			/// discarded whole (user ruling 2026-12-21: test-period progress wipes, no migration).</summary>
			public int schema;
			public float careerXp;
			public int picksGranted;
			public int concludedRuns;
			public string[] owned;
			public string[] metaKeys;
			public int[] metaTiers;
			public string[] fixedUnlocks;
			public MetaSettleSession pendingSettlement;
		}

		private const string FileName = "meta_progress.json";

		private static MetaProgress _current;
		private static bool _loaded;
		private static string _overridePath;
		private static MetaSettleSession _pendingSettlement;

		/// <summary>Test seam: when set, the mirror lives here instead of persistentDataPath.</summary>
		public static string OverrideFilePathForTests
		{
			get { return _overridePath; }
			set
			{
				_overridePath = value;
				_loaded = false;
				_current = null;
				_pendingSettlement = null;
			}
		}

		private static string FilePath
		{
			get { return _overridePath ?? Path.Combine(Application.persistentDataPath, FileName); }
		}

		public static MetaProgress Current
		{
			get
			{
				if (!_loaded) Load();
				return _current;
			}
		}

		/// <summary>The run-end settlement waiting for settle mode exit (null = nothing pending).
		/// Persisted in the mirror so a restart resumes the exact stored rows and frozen snapshot.</summary>
		public static MetaSettleSession PendingSettlement
		{
			get
			{
				if (!_loaded) Load();
				return _pendingSettlement;
			}
			set
			{
				// Load before assigning: Save() touches Current, which would otherwise re-enter Load
				// and overwrite this new session with the stale on-disk one.
				if (!_loaded) Load();
				_pendingSettlement = value;
				Save();
			}
		}

		/// <summary>Reads the mirror once. A missing or corrupt file is an empty progress, never a throw.</summary>
		public static void Load()
		{
			_loaded = true;
			_current = new MetaProgress();
			_pendingSettlement = null;
			try
			{
				if (!File.Exists(FilePath)) return;
				string json = File.ReadAllText(FilePath);
				var dto = JsonUtility.FromJson<MirrorDto>(json);
				if (dto == null) return;
				// Schema gate: a pre-fixed-unlock mirror (schema absent -> 0) is wiped whole - the old
				// xp/picks/owned are NOT migrated (user ruling 2026-12-21). The server state may still
				// merge its own values back over the empty mirror afterwards.
				if (dto.schema < 1) return;
				_current.careerXp = dto.careerXp;
				_current.picksGranted = dto.picksGranted;
				_current.concludedRuns = Mathf.Max(0, dto.concludedRuns);
				if (dto.owned != null)
				{
					for (int i = 0; i < dto.owned.Length; i++)
						if (!string.IsNullOrEmpty(dto.owned[i])) _current.owned.Add(dto.owned[i]);
				}
				if (dto.metaKeys != null && dto.metaTiers != null)
				{
					int count = Mathf.Min(dto.metaKeys.Length, dto.metaTiers.Length);
					for (int i = 0; i < count; i++)
						if (!string.IsNullOrEmpty(dto.metaKeys[i])) _current.metaTiers[dto.metaKeys[i]] = dto.metaTiers[i];
				}
				if (dto.fixedUnlocks != null)
				{
					for (int i = 0; i < dto.fixedUnlocks.Length; i++)
					{
						// Unknown ids are dropped: a mirror written by a newer/edited catalog must not
						// resurrect keys the current catalog does not declare (plan §4.5.1).
						if (!string.IsNullOrEmpty(dto.fixedUnlocks[i]) && MetaFixedUnlockCatalog.IsKnown(dto.fixedUnlocks[i]))
							_current.fixedUnlocks.Add(dto.fixedUnlocks[i]);
					}
				}
				// Assign the backing field directly: the property setter would Save() mid-load.
				// ActiveSnapshotIds restores the frozen snapshot via session.Snapshot lazily.
				// JsonUtility instantiates [Serializable] references even for {}, so require an object.
				if (HasObjectProperty(json, "pendingSettlement")) _pendingSettlement = dto.pendingSettlement;
			}
			catch (Exception e)
			{
				Debug.LogWarning("[MetaProgressStore] mirror load failed: " + e.Message);
			}
		}

		/// <summary>
		/// Writes the mirror. EditMode without an override never touches the real file - tests must
		/// opt in with <see cref="OverrideFilePathForTests"/>.
		/// </summary>
		public static void Save()
		{
			if (!Application.isPlaying && string.IsNullOrEmpty(_overridePath)) return;
			var progress = Current;
			var keys = new List<string>(progress.metaTiers.Count);
			var tiers = new List<int>(progress.metaTiers.Count);
			foreach (var pair in progress.metaTiers)
			{
				keys.Add(pair.Key);
				tiers.Add(pair.Value);
			}
			var dto = new MirrorDto
			{
				schema = 1,
				careerXp = progress.careerXp,
				picksGranted = progress.picksGranted,
				concludedRuns = Mathf.Max(0, progress.concludedRuns),
				owned = new List<string>(progress.owned).ToArray(),
				metaKeys = keys.ToArray(),
				metaTiers = tiers.ToArray(),
				fixedUnlocks = new List<string>(progress.fixedUnlocks).ToArray(),
				pendingSettlement = _pendingSettlement
			};
			try
			{
				string dir = Path.GetDirectoryName(FilePath);
				if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
				string json = JsonUtility.ToJson(dto);
				// JsonUtility writes a null [Serializable] reference as {} which FromJson reinstantiates;
				// emit an explicit JSON null so a cleared session round-trips back to null.
				if (_pendingSettlement == null) json = ReplacePropertyWithNull(json, "pendingSettlement");
				File.WriteAllText(FilePath, json);
			}
			catch (Exception e)
			{
				Debug.LogWarning("[MetaProgressStore] mirror save failed: " + e.Message);
			}
		}

		private static bool TryFindPropertyValue(string json, string name, out int valueStart)
		{
			valueStart = -1;
			if (string.IsNullOrEmpty(json)) return false;
			string token = "\"" + name + "\"";
			int idx = json.IndexOf(token, StringComparison.Ordinal);
			if (idx < 0) return false;
			int colon = json.IndexOf(':', idx + token.Length);
			if (colon < 0) return false;
			int i = colon + 1;
			while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
			if (i >= json.Length) return false;
			valueStart = i;
			return true;
		}

		private static bool HasObjectProperty(string json, string name)
		{
			int start;
			return TryFindPropertyValue(json, name, out start) && json[start] == '{';
		}

		private static string ReplacePropertyWithNull(string json, string name)
		{
			int start;
			if (!TryFindPropertyValue(json, name, out start)) return json;
			if (json[start] != '{')
			{
				int end = start;
				while (end < json.Length && json[end] != ',' && json[end] != '}') end++;
				return json.Substring(0, start) + "null" + json.Substring(end);
			}
			int depth = 0;
			bool inString = false;
			for (int i = start; i < json.Length; i++)
			{
				char c = json[i];
				if (inString)
				{
					if (c == '\\') i++;
					else if (c == '"') inString = false;
					continue;
				}
				if (c == '"') inString = true;
				else if (c == '{') depth++;
				else if (c == '}' && --depth == 0)
					return json.Substring(0, start) + "null" + json.Substring(i + 1);
			}
			return json;
		}

		public static void ResetForTests()
		{
			_current = new MetaProgress();
			_loaded = true;
			// Backing field only: ResetForTests must never write to disk.
			_pendingSettlement = null;
		}

		public static void Replace(MetaProgress progress)
		{
			_current = progress ?? new MetaProgress();
			_loaded = true;
		}
	}
}
