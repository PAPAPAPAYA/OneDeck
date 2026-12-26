using System;
using System.Collections.Generic;
using System.Text;

/// <summary>Coarse display / diagnostics groups from the v6 manifest.</summary>
public enum SfxCueGroup
{
	Control,
	Modal,
	Card,
	Combat,
	Shop,
	Settlement,
	Result,
	Pause,
	Compendium,
	Transition,
	Registration
}

/// <summary>Immutable authoring contract for one logical cue.</summary>
public readonly struct SfxCueInfo
{
	public SfxCue Cue { get; }
	public string Id { get; }
	public SfxCueGroup Group { get; }
	public bool Optional { get; }
	/// <summary>Shortest gap between two routed plays. Zero means no interface-level rate limit.</summary>
	public float MinIntervalSeconds { get; }

	public SfxCueInfo(SfxCue cue, string id, SfxCueGroup group, bool optional = false, float minIntervalSeconds = 0f)
	{
		Cue = cue;
		Id = id;
		Group = group;
		Optional = optional;
		MinIntervalSeconds = minIntervalSeconds;
	}
}

/// <summary>Per-cue runtime mix applied by the Sfx facade before a request reaches the voice pool.</summary>
public readonly struct SfxCueMix
{
	public float GainDb { get; }
	public float PitchSemitones { get; }
	public float PitchJitterCents { get; }

	public SfxCueMix(float gainDb, float pitchSemitones = 0f, float pitchJitterCents = 0f)
	{
		GainDb = gainDb;
		PitchSemitones = pitchSemitones;
		PitchJitterCents = pitchJitterCents;
	}
}

/// <summary>
/// Read-only cue table and clip-name mapping. It owns no Unity objects and has no game-state access.
/// Clip files live directly under a Resources folder named "Sfx"; file names may use the enum spelling
/// or the canonical manifest ID. Case and non-alphanumeric separators are ignored.
/// </summary>
public static class SfxCatalog
{
	public const string ResourceFolder = "Sfx";
	public const int Count = 46;

	private static readonly SfxCueInfo[] _all =
	{
		new SfxCueInfo(SfxCue.BHover, "B-Hover", SfxCueGroup.Control, false, 0.06f),
		new SfxCueInfo(SfxCue.BPress, "B-Press", SfxCueGroup.Control),
		new SfxCueInfo(SfxCue.BConfirm, "B-Confirm", SfxCueGroup.Control),
		new SfxCueInfo(SfxCue.BDeny, "B-Deny", SfxCueGroup.Control),
		new SfxCueInfo(SfxCue.MOpen, "M-Open", SfxCueGroup.Modal),
		new SfxCueInfo(SfxCue.MClose, "M-Close", SfxCueGroup.Modal),
		new SfxCueInfo(SfxCue.CHover, "C-Hover", SfxCueGroup.Card, false, 0.05f),
		new SfxCueInfo(SfxCue.CTap, "C-Tap", SfxCueGroup.Card),
		new SfxCueInfo(SfxCue.CFocus, "C-Focus", SfxCueGroup.Card),
		new SfxCueInfo(SfxCue.CFlip, "C-Flip", SfxCueGroup.Card, false, 0.03f),
		new SfxCueInfo(SfxCue.CMove, "C-Move", SfxCueGroup.Card),
		new SfxCueInfo(SfxCue.CPlace, "C-Place", SfxCueGroup.Card),
		new SfxCueInfo(SfxCue.CRemove, "C-Remove", SfxCueGroup.Card),
		new SfxCueInfo(SfxCue.UI11, "UI-11", SfxCueGroup.Control, false, 0.04f),
		new SfxCueInfo(SfxCue.CShake, "C-Shake", SfxCueGroup.Card, true, 0.06f),
		new SfxCueInfo(SfxCue.CA01_CA02, "CA-01 + CA-02", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA04, "CA-04", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA08, "CA-08", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA09, "CA-09", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA10, "CA-10", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA11, "CA-11", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA12, "CA-12", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA14, "CA-14", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA17, "CA-17", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA18, "CA-18", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA19_CA20, "CA-19 + CA-20", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA23, "CA-23", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA24, "CA-24", SfxCueGroup.Combat),
		new SfxCueInfo(SfxCue.CA25, "CA-25", SfxCueGroup.Combat, true, 0.5f),
		new SfxCueInfo(SfxCue.SH06, "SH-06", SfxCueGroup.Shop),
		new SfxCueInfo(SfxCue.SH12, "SH-12", SfxCueGroup.Shop),
		new SfxCueInfo(SfxCue.SH23, "SH-23", SfxCueGroup.Shop),
		new SfxCueInfo(SfxCue.MS01, "MS-01", SfxCueGroup.Settlement, false, 0.045f),
		new SfxCueInfo(SfxCue.MS02, "MS-02", SfxCueGroup.Settlement, false, 0.08f),
		new SfxCueInfo(SfxCue.MS03, "MS-03", SfxCueGroup.Settlement),
		new SfxCueInfo(SfxCue.MS04, "MS-04", SfxCueGroup.Settlement),
		new SfxCueInfo(SfxCue.MS06, "MS-06", SfxCueGroup.Settlement),
		new SfxCueInfo(SfxCue.RS01, "RS-01", SfxCueGroup.Result, false, 0.25f),
		new SfxCueInfo(SfxCue.PA06, "PA-06", SfxCueGroup.Pause),
		new SfxCueInfo(SfxCue.PA09, "PA-09", SfxCueGroup.Pause),
		new SfxCueInfo(SfxCue.CP01, "CP-01", SfxCueGroup.Compendium),
		new SfxCueInfo(SfxCue.CP02, "CP-02", SfxCueGroup.Compendium),
		new SfxCueInfo(SfxCue.TR01, "TR-01", SfxCueGroup.Transition),
		new SfxCueInfo(SfxCue.TR04, "TR-04", SfxCueGroup.Transition),
		new SfxCueInfo(SfxCue.TR07, "TR-07", SfxCueGroup.Transition),
		new SfxCueInfo(SfxCue.NT02, "NT-02", SfxCueGroup.Registration)
	};

	private static readonly Dictionary<string, SfxCue> _clipNames = BuildClipNames();
	private static readonly SfxCueMix[] _mix = BuildMix();

	public static IReadOnlyList<SfxCueInfo> All => _all;

	static SfxCatalog()
	{
		if (_all.Length != Count) throw new InvalidOperationException("SfxCatalog.Count does not match the cue table.");
		if (_mix.Length != Count) throw new InvalidOperationException("SfxCatalog mix table does not match the cue table.");
		for (int i = 0; i < _all.Length; i++)
		{
			if ((int)_all[i].Cue != i || string.IsNullOrEmpty(_all[i].Id) || _all[i].MinIntervalSeconds < 0f)
				throw new InvalidOperationException("SfxCatalog must list every SfxCue once, in value order, with valid metadata.");
			if (_mix[i].PitchJitterCents < 0f) throw new InvalidOperationException("SfxCatalog pitch jitter ranges must be non-negative.");
		}
	}

	public static bool TryGet(SfxCue cue, out SfxCueInfo info)
	{
		int index = (int)cue;
		if (index >= 0 && index < _all.Length)
		{
			info = _all[index];
			return true;
		}
		info = default;
		return false;
	}

	public static SfxCueInfo Get(SfxCue cue)
	{
		if (!TryGet(cue, out SfxCueInfo info)) throw new ArgumentOutOfRangeException(nameof(cue));
		return info;
	}

	public static SfxCueMix GetMix(SfxCue cue)
	{
		if (!TryGet(cue, out _)) throw new ArgumentOutOfRangeException(nameof(cue));
		return _mix[(int)cue];
	}

	/// <summary>Maps a clip's file name (without extension) back to its logical cue.</summary>
	public static bool TryParseClipName(string clipName, out SfxCue cue)
	{
		if (string.IsNullOrEmpty(clipName))
		{
			cue = default;
			return false;
		}
		return _clipNames.TryGetValue(NormalizeClipName(clipName), out cue);
	}

	public static string NormalizeClipName(string value)
	{
		if (string.IsNullOrEmpty(value)) return string.Empty;
		var builder = new StringBuilder(value.Length);
		for (int i = 0; i < value.Length; i++)
		{
			char c = value[i];
			if (char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
		}
		return builder.ToString();
	}

	private static Dictionary<string, SfxCue> BuildClipNames()
	{
		var names = new Dictionary<string, SfxCue>(Count, StringComparer.Ordinal);
		for (int i = 0; i < _all.Length; i++)
		{
			string key = NormalizeClipName(_all[i].Id);
			if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("SfxCatalog contains an empty clip key.");
			if (names.ContainsKey(key)) throw new InvalidOperationException("Duplicate normalized SFX clip key: " + key);
			names.Add(key, _all[i].Cue);
		}
		return names;
	}

	private const float DefaultPitchJitterCents = 40f;

	private static SfxCueMix[] BuildMix()
	{
		var mix = new SfxCueMix[Count];
		for (int i = 0; i < mix.Length; i++) mix[i] = new SfxCueMix(0f, 0f, DefaultPitchJitterCents);

		mix[(int)SfxCue.BHover] = new SfxCueMix(0f, 0f, 50f);
		mix[(int)SfxCue.BConfirm] = new SfxCueMix(0f, 0f, 30f);
		mix[(int)SfxCue.BDeny] = new SfxCueMix(0f, 0f, 25f);
		mix[(int)SfxCue.MOpen] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.MClose] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.CHover] = new SfxCueMix(-5f, -8f, 70f);
		mix[(int)SfxCue.CTap] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CFlip] = new SfxCueMix(0f, 0f, 50f);
		mix[(int)SfxCue.CMove] = new SfxCueMix(0f, 0f, 30f);
		mix[(int)SfxCue.CPlace] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CRemove] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CShake] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA01_CA02] = new SfxCueMix(0f, 0f, 35f);
		mix[(int)SfxCue.CA04] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA08] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA09] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA10] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA11] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA12] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA14] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA17] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA18] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA19_CA20] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA23] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.CA24] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.SH06] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.SH12] = new SfxCueMix(0f, 0f, 45f);
		mix[(int)SfxCue.SH23] = new SfxCueMix(0f, 0f, 35f);
		mix[(int)SfxCue.MS01] = new SfxCueMix(0f, 0f, 25f);
		mix[(int)SfxCue.MS02] = new SfxCueMix(0f, 0f, 25f);
		mix[(int)SfxCue.MS03] = new SfxCueMix(0f, 0f, 25f);
		mix[(int)SfxCue.MS04] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.MS06] = new SfxCueMix(0f, 0f, 30f);
		mix[(int)SfxCue.RS01] = new SfxCueMix(0f, 0f, 25f);
		mix[(int)SfxCue.PA06] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.PA09] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.CP01] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.CP02] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.TR01] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.TR04] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.TR07] = new SfxCueMix(0f, 0f, 20f);
		mix[(int)SfxCue.NT02] = new SfxCueMix(0f, 0f, 20f);
		return mix;
	}
}
