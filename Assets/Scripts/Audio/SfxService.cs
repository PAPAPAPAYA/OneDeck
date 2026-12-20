using System;
using UnityEngine;

/// <summary>
/// Runtime playback adapter for the temporary SFX catalog.
/// Loads optional clips from Resources/Sfx, owns a small pooled set of 2D AudioSources,
/// and degrades to a silent no-op when a cue has no clip. It never changes gameplay state.
/// </summary>
[DisallowMultipleComponent]
public sealed class SfxService : MonoBehaviour
{
	public const int DefaultVoiceCount = 16;
	public const string RootName = "[Sfx]";
	public const float MinPitch = 0.05f;
	public const float MaxPitch = 3f;

	public static SfxService Me { get; private set; }

	private AudioSource[] _voices;
	private AudioClip[] _clips;
	private bool[] _busy;
	private SfxPlaybackRouter _router;

	public int VoiceCount => _voices != null ? _voices.Length : 0;
	public int LoadedClipCount
	{
		get
		{
			int count = 0;
			if (_clips == null) return 0;
			for (int i = 0; i < _clips.Length; i++) if (_clips[i] != null) count++;
			return count;
		}
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void PreloadAfterSceneLoad()
	{
		EnsureCreated();
	}

	/// <summary>Lazily creates the persistent service root. Safe to call from any game phase.</summary>
	public static SfxService EnsureCreated()
	{
		if (Me != null) return Me;
		var go = new GameObject(RootName);
		if (Application.isPlaying) DontDestroyOnLoad(go);
		var service = go.AddComponent<SfxService>();
		return Me != null ? Me : service;
	}

	private void Awake()
	{
		if (Me != null && Me != this)
		{
			Debug.LogWarning("[Sfx] A second SfxService was created; the existing service stays authoritative.");
			enabled = false;
			return;
		}
		Me = this;
		Initialize();
	}

	private void OnDestroy()
	{
		if (Me == this) Me = null;
	}

	private void Initialize()
	{
		_router = new SfxPlaybackRouter(DefaultVoiceCount);
		_clips = new AudioClip[SfxCatalog.Count];
		_busy = new bool[DefaultVoiceCount];
		_voices = new AudioSource[DefaultVoiceCount];

		for (int i = 0; i < DefaultVoiceCount; i++)
		{
			var voiceGo = new GameObject("Voice " + (i + 1).ToString("00"));
			voiceGo.transform.SetParent(transform, false);
			AudioSource source = voiceGo.AddComponent<AudioSource>();
			source.playOnAwake = false;
			source.loop = false;
			source.spatialBlend = 0f;
			source.volume = 1f;
			source.pitch = 1f;
			_voices[i] = source;
		}

		ReloadClipsFromResources();
	}

	/// <summary>
	/// Replaces the in-memory clip map from Resources/Sfx. File names are matched through
	/// <see cref="SfxCatalog.TryParseClipName"/>; unrelated or missing files are ignored.
	/// </summary>
	public int ReloadClipsFromResources()
	{
		if (_clips == null) return 0;
		Array.Clear(_clips, 0, _clips.Length);
		AudioClip[] clips = Resources.LoadAll<AudioClip>(SfxCatalog.ResourceFolder);
		for (int i = 0; i < clips.Length; i++)
		{
			AudioClip clip = clips[i];
			if (clip == null || !SfxCatalog.TryParseClipName(clip.name, out SfxCue cue)) continue;
			int index = (int)cue;
			if (_clips[index] != null && _clips[index] != clip)
			{
				Debug.LogWarning("[Sfx] Multiple clips map to cue " + SfxCatalog.Get(cue).Id + "; keeping " + _clips[index].name + ".");
				continue;
			}
			_clips[index] = clip;
		}
		return LoadedClipCount;
	}

	/// <summary>Explicit binding seam for future importers, variants and tests. Null clears the cue.</summary>
	public bool RegisterClip(SfxCue cue, AudioClip clip)
	{
		if (_clips == null || !SfxCatalog.TryGet(cue, out _)) return false;
		_clips[(int)cue] = clip;
		return true;
	}

	public AudioClip GetClip(SfxCue cue)
	{
		if (_clips == null || !SfxCatalog.TryGet(cue, out _)) return null;
		return _clips[(int)cue];
	}

	public bool IsAvailable(SfxCue cue)
	{
		return GetClip(cue) != null;
	}

	/// <summary>
	/// Routes one short one-shot. Missing clip, invalid argument, cooldown and an exhausted pool
	/// return false without throwing. Volume is clamped to 0..1; pitch is clamped to the source range.
	/// </summary>
	public bool Play(SfxCue cue, float volume = 1f, float pitch = 1f)
	{
		if (_clips == null || _voices == null || !SfxCatalog.TryGet(cue, out _)) return false;
		AudioClip clip = _clips[(int)cue];
		if (clip == null) return false;
		if (float.IsNaN(volume) || float.IsNaN(pitch) || volume <= 0f || pitch <= 0f) return false;

		int used = 0;
		for (int i = 0; i < _voices.Length; i++)
		{
			bool busy = _voices[i] != null && _voices[i].isPlaying;
			_busy[i] = busy;
			if (busy) used++;
		}
		if (used >= _voices.Length) return false;
		if (!_router.TryRoute(cue, Time.unscaledTimeAsDouble, _busy, out int voiceIndex)) return false;

		AudioSource voice = _voices[voiceIndex];
		if (voice == null) return false;
		voice.clip = clip;
		voice.volume = Mathf.Clamp01(volume);
		voice.pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
		voice.Play();
		return true;
	}
}
