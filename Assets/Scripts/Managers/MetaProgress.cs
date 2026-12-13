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
		public readonly Dictionary<string, int> metaTiers = new Dictionary<string, int>();
		public readonly HashSet<string> owned = new HashSet<string>();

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
			public float careerXp;
			public int picksGranted;
			public string[] owned;
			public string[] metaKeys;
			public int[] metaTiers;
		}

		private const string FileName = "meta_progress.json";

		private static MetaProgress _current;
		private static bool _loaded;
		private static string _overridePath;

		/// <summary>Test seam: when set, the mirror lives here instead of persistentDataPath.</summary>
		public static string OverrideFilePathForTests
		{
			get { return _overridePath; }
			set
			{
				_overridePath = value;
				_loaded = false;
				_current = null;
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

		/// <summary>The run-end settlement waiting for S1's settle mode (null = nothing pending).</summary>
		public static MetaSettleSession PendingSettlement { get; set; }

		/// <summary>Reads the mirror once. A missing or corrupt file is an empty progress, never a throw.</summary>
		public static void Load()
		{
			_loaded = true;
			_current = new MetaProgress();
			try
			{
				if (!File.Exists(FilePath)) return;
				var dto = JsonUtility.FromJson<MirrorDto>(File.ReadAllText(FilePath));
				if (dto == null) return;
				_current.careerXp = dto.careerXp;
				_current.picksGranted = dto.picksGranted;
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
				careerXp = progress.careerXp,
				picksGranted = progress.picksGranted,
				owned = new List<string>(progress.owned).ToArray(),
				metaKeys = keys.ToArray(),
				metaTiers = tiers.ToArray()
			};
			try
			{
				string dir = Path.GetDirectoryName(FilePath);
				if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
				File.WriteAllText(FilePath, JsonUtility.ToJson(dto));
			}
			catch (Exception e)
			{
				Debug.LogWarning("[MetaProgressStore] mirror save failed: " + e.Message);
			}
		}

		public static void ResetForTests()
		{
			_current = new MetaProgress();
			_loaded = true;
			PendingSettlement = null;
		}

		public static void Replace(MetaProgress progress)
		{
			_current = progress ?? new MetaProgress();
			_loaded = true;
		}
	}
}
