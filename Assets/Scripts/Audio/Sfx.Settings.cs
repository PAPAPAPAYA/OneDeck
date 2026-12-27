using System;
using UnityEngine;

/// <summary>
/// Persisted master-volume detents (0..20 in 5% steps) and hard mute for temporary SFX.
/// PlayerPrefs is written only by the explicit Set* methods (persist defaults true); the
/// MasterVolume and Muted property setters stay runtime-only so tests and transient callers
/// never overwrite saved settings.
/// </summary>
public static partial class Sfx
{
	public const string MasterVolumePreferenceKey = "OneDeck.Audio.MasterVolumeStep";
	public const string MutedPreferenceKey = "OneDeck.Audio.Muted";
	public const int MasterVolumeMinStep = 0;
	public const int MasterVolumeMaxStep = 20;
	public const int DefaultMasterVolumeStep = MasterVolumeMaxStep;

	private static bool _muted;

	/// <summary>Nearest detent (0..20) for the current MasterVolume.</summary>
	public static int MasterVolumeStep
	{
		get
		{
			int step = Mathf.RoundToInt(_masterVolume * MasterVolumeMaxStep);
			return Mathf.Clamp(step, MasterVolumeMinStep, MasterVolumeMaxStep);
		}
	}

	public static event Action<int> MasterVolumeStepChanged;
	public static event Action<bool> MutedChanged;

	public static void SetMasterVolumeStep(int step, bool persist = true)
	{
		int clamped = Mathf.Clamp(step, MasterVolumeMinStep, MasterVolumeMaxStep);
		SetMasterVolume(clamped / (float)MasterVolumeMaxStep, persist);
	}

	public static void SetMasterVolume(float value, bool persist = true)
	{
		int oldStep = MasterVolumeStep;
		_masterVolume = float.IsNaN(value) ? 0f : Mathf.Clamp01(value);
		int newStep = MasterVolumeStep;
		if (persist)
		{
			PlayerPrefs.SetInt(MasterVolumePreferenceKey, newStep);
			PlayerPrefs.Save();
		}
		// Only real detent changes raise, so dragging within a detent stays silent.
		if (oldStep != newStep) MasterVolumeStepChanged?.Invoke(newStep);
	}

	public static void SetMuted(bool muted, bool persist = true)
	{
		bool changed = _muted != muted;
		_muted = muted;
		if (persist)
		{
			PlayerPrefs.SetInt(MutedPreferenceKey, muted ? 1 : 0);
			PlayerPrefs.Save();
		}
		if (changed) MutedChanged?.Invoke(muted);
	}

	public static void ToggleMuted(bool persist = true)
	{
		SetMuted(!_muted, persist);
	}

	public static int GetMasterVolumePercent()
	{
		return Mathf.RoundToInt(MasterVolumeStep * (100f / MasterVolumeMaxStep));
	}

	private static void LoadVolumePreferences()
	{
		int savedStep = PlayerPrefs.GetInt(MasterVolumePreferenceKey, DefaultMasterVolumeStep);
		_masterVolume = Mathf.Clamp01(savedStep / (float)MasterVolumeMaxStep);
		_muted = PlayerPrefs.GetInt(MutedPreferenceKey, 0) != 0;
	}
}
