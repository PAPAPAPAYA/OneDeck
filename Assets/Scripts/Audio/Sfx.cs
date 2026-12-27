using System;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;

/// <summary>
/// Drop-in facade for visual/presentation call sites. Example: Sfx.Play(SfxCue.BConfirm).
/// It never throws for an unloaded/optional cue: with no matching clip the call is a silent no-op.
/// Trigger on the actual visible beat, never from Update polling or pure effect logic.
/// </summary>
public static partial class Sfx
{
	private static float _masterVolume = 1f;
	private static SfxPitchJitter _pitchJitter;

	/// <summary>Global multiplier for all temporary SFX. Property writes stay runtime-only (never write PlayerPrefs).</summary>
	public static float MasterVolume
	{
		get => _masterVolume;
		set => SetMasterVolume(value, false);
	}

	/// <summary>Hard mute for temporary SFX only. Muted calls do not consume cooldowns or voices.</summary>
	public static bool Muted
	{
		get => _muted;
		set => SetMuted(value, false);
	}

	/// <summary>Seed shared by all pitch-jittered cues in this run; zero until the first jitter roll.</summary>
	public static int PitchVariationSeed => _pitchJitter != null ? _pitchJitter.Seed : 0;

	public static bool IsAvailable(SfxCue cue)
	{
		if (!SfxCatalog.TryGet(cue, out _)) return false;
		SfxService service = SfxService.EnsureCreated();
		return service != null && service.IsAvailable(cue);
	}

	/// <summary>True while any voice is still playing this cue; creates no service or clip.</summary>
	public static bool IsCuePlaying(SfxCue cue)
	{
		if (!SfxCatalog.TryGet(cue, out _)) return false;
		SfxService service = SfxService.Me;
		return service != null && service.IsCuePlaying(cue);
	}

	/// <summary>
	/// Plays a cue once. Returns true only when an idle voice accepted the request.
	/// Optional volume/pitch let call sites express same-clip family variants without new cues.
	/// </summary>
	public static bool Play(
		SfxCue cue,
		float volume = 1f,
		float pitch = 1f,
		[CallerMemberName] string caller = "",
		[CallerFilePath] string callerFile = "")
	{
		string origin = BuildOrigin(callerFile, caller);
		if (!SfxCatalog.TryGet(cue, out _))
		{
			LogRejected(cue, origin, volume, pitch, _masterVolume, default, 0f, 0f, 0f, 0f, "invalid-cue", 0);
			return false;
		}

		SfxCueMix mix = SfxCatalog.GetMix(cue);
		if (Muted)
		{
			LogRejected(cue, origin, volume, pitch, _masterVolume, mix, 0f, 0f, 0f, 0f, "muted", 0);
			return false;
		}
		if (float.IsNaN(volume) || float.IsNaN(pitch) || volume <= 0f || pitch <= 0f)
		{
			LogRejected(cue, origin, volume, pitch, _masterVolume, mix, 0f, 0f, 0f, 0f, "invalid-request", 0);
			return false;
		}

		float appliedVolume = Mathf.Clamp01(_masterVolume * Mathf.Clamp01(volume) * DbToRatio(mix.GainDb));
		if (float.IsNaN(appliedVolume) || appliedVolume <= 0f)
		{
			LogRejected(cue, origin, volume, pitch, _masterVolume, mix, 0f, 0f, 0f, 0f, "zero-volume", 0);
			return false;
		}

		float basePitch = pitch * SfxPitchJitter.SemitonesToPitchRatio(mix.PitchSemitones);
		float jitterCents = 0f;
		int pitchSeed = 0;
		if (mix.PitchJitterCents > 0f)
		{
			SfxPitchJitter jitter = EnsurePitchJitter();
			pitchSeed = jitter.Seed;
			jitterCents = jitter.NextCents(mix.PitchJitterCents);
		}
		float appliedPitch = Mathf.Clamp(basePitch * SfxPitchJitter.CentsToPitchRatio(jitterCents), SfxService.MinPitch, SfxService.MaxPitch);

		SfxService service = SfxService.EnsureCreated();
		if (service == null)
		{
			LogRejected(cue, origin, volume, pitch, _masterVolume, mix, appliedVolume, basePitch, jitterCents, appliedPitch, "unavailable", pitchSeed);
			return false;
		}
		bool tracing = SfxTrace.IsActive;
		SfxCue[] activeBefore = tracing ? service.SnapshotActiveCues() : null;
		SfxPlaybackResult result = service.TryPlay(cue, appliedVolume, appliedPitch);
		SfxCue[] activeAfter = tracing ? service.SnapshotActiveCues() : null;
		SfxTrace.Attempt(
			cue,
			origin,
			volume,
			pitch,
			_masterVolume,
			mix,
			appliedVolume,
			basePitch,
			jitterCents,
			appliedPitch,
			result,
			activeBefore,
			activeAfter,
			pitchSeed);
		return result.Played;
	}

	/// <summary>Test seam for repeatable pitch checks; does not reset master volume or mute state.</summary>
	public static void SetPitchVariationSeedForTests(int seed)
	{
		_pitchJitter = new SfxPitchJitter(seed);
	}

	private static SfxPitchJitter EnsurePitchJitter()
	{
		if (_pitchJitter != null) return _pitchJitter;
		int seed = unchecked((int)(DateTime.UtcNow.Ticks ^ (long)(Environment.TickCount * 397)));
		_pitchJitter = new SfxPitchJitter(seed);
		return _pitchJitter;
	}

	private static float DbToRatio(float decibels)
	{
		return (float)Math.Pow(10d, decibels / 20d);
	}

	private static string BuildOrigin(string callerFile, string callerMember)
	{
		string file = string.IsNullOrEmpty(callerFile) ? "unknown" : Path.GetFileNameWithoutExtension(callerFile);
		return string.IsNullOrEmpty(callerMember) ? file : file + "." + callerMember;
	}

	private static void LogRejected(
		SfxCue cue,
		string origin,
		float requestedVolume,
		float requestedPitch,
		float masterVolume,
		SfxCueMix mix,
		float appliedVolume,
		float basePitch,
		float jitterCents,
		float appliedPitch,
		string reason,
		int pitchSeed)
	{
		SfxTrace.Rejected(
			cue,
			origin,
			requestedVolume,
			requestedPitch,
			masterVolume,
			mix,
			appliedVolume,
			basePitch,
			jitterCents,
			appliedPitch,
			reason,
			pitchSeed);
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetSubsystemState()
	{
		_masterVolume = 1f;
		_muted = false;
		_pitchJitter = null;
		MasterVolumeStepChanged = null;
		MutedChanged = null;
		LoadVolumePreferences();
	}

	/// <summary>Test seam: destroys the runtime service and restores in-memory facade defaults without touching PlayerPrefs.</summary>
	public static void ResetForTests()
	{
		_masterVolume = 1f;
		_muted = false;
		_pitchJitter = null;
		MasterVolumeStepChanged = null;
		MutedChanged = null;
		if (SfxService.Me == null) return;
		GameObject root = SfxService.Me.gameObject;
		if (Application.isPlaying) UnityEngine.Object.Destroy(root);
		else UnityEngine.Object.DestroyImmediate(root);
	}
}
