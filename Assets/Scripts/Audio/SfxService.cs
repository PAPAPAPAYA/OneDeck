using System;
using UnityEngine;

public enum SfxPlayStatus
{
	Played,
	InvalidRequest,
	MissingClip,
	Cooldown,
	PoolFull
}

/// <summary>Structured outcome for one voice-pool request; diagnostics use it without changing the bool Play contract.</summary>
public readonly struct SfxPlaybackResult
{
	public SfxPlayStatus Status { get; }
	public int VoiceIndex { get; }
	public string ClipName { get; }
	public float ClipLengthSeconds { get; }
	public int ActiveCountBefore { get; }
	public bool Played => Status == SfxPlayStatus.Played;

	public string Reason
	{
		get
		{
			switch (Status)
			{
				case SfxPlayStatus.Played: return "ok";
				case SfxPlayStatus.MissingClip: return "missing-clip";
				case SfxPlayStatus.Cooldown: return "cooldown";
				case SfxPlayStatus.PoolFull: return "pool-full";
				default: return "invalid-request";
			}
		}
	}

	public SfxPlaybackResult(
		SfxPlayStatus status,
		int voiceIndex,
		string clipName,
		float clipLengthSeconds,
		int activeCountBefore)
	{
		Status = status;
		VoiceIndex = voiceIndex;
		ClipName = clipName;
		ClipLengthSeconds = clipLengthSeconds;
		ActiveCountBefore = activeCountBefore;
	}
}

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

	// Edit-mode singleton slot: Me only fills via Awake, which edit mode never invokes.
	private static SfxService _editModeService;

	private AudioSource[] _voices;
	private AudioClip[] _clips;
	private bool[] _busy;
	private SfxCue[] _voiceCues;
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
		if (!Application.isPlaying)
		{
			// Edit mode never runs Awake, so Me stays null and a naive create stacked one [Sfx]
			// root per call into the open scene, where the next save persisted it. Reuse the
			// transient root, and mark a fresh one DontSave so SaveOpenScenes never serializes it.
			// Whatever root this returns must carry healed arrays: a domain reload can hand back
			// a surviving DontSave root whose re-serialized arrays are empty, which TryPlay would
			// then index as a zero-length clip map.
			if (_editModeService != null)
			{
				_editModeService.EnsureEditModeStateInitialized();
				return _editModeService;
			}
			_editModeService = FindTransientServiceRoot();
			if (_editModeService != null)
			{
				_editModeService.EnsureEditModeStateInitialized();
				return _editModeService;
			}
		}
		var go = new GameObject(RootName);
		if (Application.isPlaying) DontDestroyOnLoad(go);
		else go.hideFlags = HideFlags.DontSave;
		var service = go.AddComponent<SfxService>();
		if (!Application.isPlaying)
		{
			_editModeService = service;
			service.EnsureEditModeStateInitialized();
		}
		return Me != null ? Me : service;
	}

	private static SfxService FindTransientServiceRoot()
	{
		// Only roots this factory itself marked DontSave qualify; a scene-hosted SfxService stays
		// untouched because tests DestroyImmediate the Me instance in TearDown.
		SfxService[] loaded = Resources.FindObjectsOfTypeAll<SfxService>();
		for (int i = 0; i < loaded.Length; i++)
		{
			GameObject root = loaded[i] != null ? loaded[i].gameObject : null;
			if (root == null || (root.hideFlags & HideFlags.DontSave) != HideFlags.DontSave) continue;
			return loaded[i];
		}
		return null;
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
		if (_editModeService == this) _editModeService = null;
	}

	// Edit mode never runs Awake, so EnsureCreated heals the service state here instead of
	// relying on the play-mode Initialize: clips stay a full catalog-sized map while the voice
	// arrays collapse to empty, which TryPlay reads as "no playback available" and no-ops.
	private void EnsureEditModeStateInitialized()
	{
		if (_clips != null && _clips.Length == SfxCatalog.Count) return;
		_router = null;
		_clips = new AudioClip[SfxCatalog.Count];
		_busy = Array.Empty<bool>();
		_voices = Array.Empty<AudioSource>();
		_voiceCues = Array.Empty<SfxCue>();
		ReloadClipsFromResources();
	}

	/// <summary>
	/// Test seam: drops the cached roots and their statics without waiting for OnDestroy, which
	/// edit mode never invokes. Safe to call repeatedly and against already destroyed roots.
	/// </summary>
	public static void ResetForTests()
	{
		if (Me != null) DestroyServiceRoot(Me.gameObject);
		else if (_editModeService != null) DestroyServiceRoot(_editModeService.gameObject);
		Me = null;
		_editModeService = null;
	}

	private static void DestroyServiceRoot(GameObject root)
	{
		if (root == null) return;
		if (Application.isPlaying) Destroy(root);
		else DestroyImmediate(root);
	}

	private void Initialize()
	{
		_router = new SfxPlaybackRouter(DefaultVoiceCount);
		_clips = new AudioClip[SfxCatalog.Count];
		_busy = new bool[DefaultVoiceCount];
		_voices = new AudioSource[DefaultVoiceCount];
		_voiceCues = new SfxCue[DefaultVoiceCount];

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
		// A stale or empty clip map cannot index against the live catalog, so bail out instead.
		if (_clips == null || _clips.Length != SfxCatalog.Count) return 0;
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
		if (_clips == null || _clips.Length != SfxCatalog.Count || !SfxCatalog.TryGet(cue, out _)) return false;
		_clips[(int)cue] = clip;
		return true;
	}

	public AudioClip GetClip(SfxCue cue)
	{
		if (_clips == null || _clips.Length != SfxCatalog.Count || !SfxCatalog.TryGet(cue, out _)) return null;
		return _clips[(int)cue];
	}

	public bool IsAvailable(SfxCue cue)
	{
		return GetClip(cue) != null;
	}

	/// <summary>True while a pooled voice is still playing the requested cue.</summary>
	public bool IsCuePlaying(SfxCue cue)
	{
		if (_voices == null || _voiceCues == null || _voices.Length != _voiceCues.Length || !SfxCatalog.TryGet(cue, out _)) return false;
		for (int i = 0; i < _voices.Length; i++)
		{
			AudioSource voice = _voices[i];
			if (voice != null && voice.isPlaying && _voiceCues[i] == cue) return true;
		}
		return false;
	}

	/// <summary>
	/// Routes one short one-shot. Missing clip, invalid argument, cooldown and an exhausted pool
	/// return false without throwing. Volume is clamped to 0..1; pitch is clamped to the source range.
	/// </summary>
	public bool Play(SfxCue cue, float volume = 1f, float pitch = 1f)
	{
		return TryPlay(cue, volume, pitch).Played;
	}

	public SfxPlaybackResult TryPlay(SfxCue cue, float volume = 1f, float pitch = 1f)
	{
		// An edit-mode service owns no voices at all, so a play request stays a deterministic
		// InvalidRequest instead of falling through to voice indexing that cannot exist here.
		if (_clips == null || _clips.Length != SfxCatalog.Count
			|| _voices == null || _voices.Length == 0
			|| _voiceCues == null || _voiceCues.Length != _voices.Length
			|| _busy == null || _busy.Length != _voices.Length
			|| _router == null
			|| !SfxCatalog.TryGet(cue, out _))
			return new SfxPlaybackResult(SfxPlayStatus.InvalidRequest, -1, null, 0f, 0);
		AudioClip clip = _clips[(int)cue];
		if (clip == null) return new SfxPlaybackResult(SfxPlayStatus.MissingClip, -1, null, 0f, 0);
		if (float.IsNaN(volume) || float.IsNaN(pitch) || volume <= 0f || pitch <= 0f)
			return new SfxPlaybackResult(SfxPlayStatus.InvalidRequest, -1, clip.name, clip.length, 0);

		int used = 0;
		for (int i = 0; i < _voices.Length; i++)
		{
			bool busy = _voices[i] != null && _voices[i].isPlaying;
			_busy[i] = busy;
			if (busy) used++;
		}
		if (used >= _voices.Length) return new SfxPlaybackResult(SfxPlayStatus.PoolFull, -1, clip.name, clip.length, used);
		if (!_router.TryRoute(cue, Time.unscaledTimeAsDouble, _busy, out int voiceIndex))
			return new SfxPlaybackResult(SfxPlayStatus.Cooldown, -1, clip.name, clip.length, used);

		AudioSource voice = _voices[voiceIndex];
		if (voice == null) return new SfxPlaybackResult(SfxPlayStatus.InvalidRequest, -1, clip.name, clip.length, used);
		voice.clip = clip;
		voice.volume = Mathf.Clamp01(volume);
		voice.pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
		voice.Play();
		_voiceCues[voiceIndex] = cue;
		return new SfxPlaybackResult(SfxPlayStatus.Played, voiceIndex, clip.name, clip.length, used);
	}

	/// <summary>Returns the cues on currently playing voices in voice-index order.</summary>
	public SfxCue[] SnapshotActiveCues()
	{
		if (_voices == null || _voiceCues == null || _voices.Length != _voiceCues.Length) return Array.Empty<SfxCue>();
		int count = 0;
		for (int i = 0; i < _voices.Length; i++)
		{
			AudioSource voice = _voices[i];
			if (voice != null && voice.isPlaying) count++;
		}
		if (count == 0) return Array.Empty<SfxCue>();
		var active = new SfxCue[count];
		int write = 0;
		for (int i = 0; i < _voices.Length; i++)
		{
			AudioSource voice = _voices[i];
			if (voice != null && voice.isPlaying) active[write++] = _voiceCues[i];
		}
		return active;
	}
}
