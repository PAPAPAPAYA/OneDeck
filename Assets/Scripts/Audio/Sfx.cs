using UnityEngine;

/// <summary>
/// Drop-in facade for visual/presentation call sites. Example: Sfx.Play(SfxCue.BConfirm).
/// It never throws for an unloaded/optional cue: with no matching clip the call is a silent no-op.
/// Trigger on the actual visible beat, never from Update polling or pure effect logic.
/// </summary>
public static class Sfx
{
	private static float _masterVolume = 1f;

	/// <summary>Global multiplier for all temporary SFX. Does not touch music or other AudioSources.</summary>
	public static float MasterVolume
	{
		get => _masterVolume;
		set => _masterVolume = float.IsNaN(value) ? 0f : Mathf.Clamp01(value);
	}

	/// <summary>Hard mute for temporary SFX only. Muted calls do not consume cooldowns or voices.</summary>
	public static bool Muted { get; set; }

	public static bool IsAvailable(SfxCue cue)
	{
		if (!SfxCatalog.TryGet(cue, out _)) return false;
		SfxService service = SfxService.EnsureCreated();
		return service != null && service.IsAvailable(cue);
	}

	/// <summary>
	/// Plays a cue once. Returns true only when an idle voice accepted the request.
	/// Optional volume/pitch let call sites express same-clip family variants without new cues.
	/// </summary>
	public static bool Play(SfxCue cue, float volume = 1f, float pitch = 1f)
	{
		if (!SfxCatalog.TryGet(cue, out _)) return false;
		if (Muted || float.IsNaN(volume) || float.IsNaN(pitch) || volume <= 0f || pitch <= 0f) return false;
		float effectiveVolume = MasterVolume * Mathf.Clamp01(volume);
		if (effectiveVolume <= 0f) return false;
		SfxService service = SfxService.EnsureCreated();
		return service != null && service.Play(cue, effectiveVolume, pitch);
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetSubsystemState()
	{
		_masterVolume = 1f;
		Muted = false;
	}

	/// <summary>Test seam: destroys the runtime service and restores facade defaults.</summary>
	public static void ResetForTests()
	{
		_masterVolume = 1f;
		Muted = false;
		if (SfxService.Me == null) return;
		GameObject root = SfxService.Me.gameObject;
		if (Application.isPlaying) Object.Destroy(root);
		else Object.DestroyImmediate(root);
	}
}
