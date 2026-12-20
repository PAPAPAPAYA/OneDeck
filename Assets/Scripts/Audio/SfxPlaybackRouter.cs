using System;

/// <summary>
/// Pure routing policy: rate-limits a cue and hands out the first free voice index.
/// It performs no Unity calls, so cooldown and pool exhaustion stay deterministic in EditMode tests.
/// An unavailable clip or a muted facade never reaches the router, so those cases consume nothing.
/// </summary>
public sealed class SfxPlaybackRouter
{
	private readonly double[] _lastPlayedAt = new double[SfxCatalog.Count];

	public int VoiceCount { get; }

	public SfxPlaybackRouter(int voiceCount)
	{
		if (voiceCount <= 0) throw new ArgumentOutOfRangeException(nameof(voiceCount), "At least one voice is required.");
		VoiceCount = voiceCount;
		Reset();
	}

	/// <summary>
	/// Reserves a voice when the cue is valid, off cooldown and a voice is idle.
	/// <paramref name="now"/> must be unscaled time so a paused game can still play modal and pause cues.
	/// </summary>
	public bool TryRoute(SfxCue cue, double now, bool[] voiceBusy, out int voiceIndex)
	{
		voiceIndex = -1;
		if (!SfxCatalog.TryGet(cue, out SfxCueInfo info)) return false;
		if (double.IsNaN(now) || double.IsInfinity(now)) return false;
		if (voiceBusy == null) throw new ArgumentNullException(nameof(voiceBusy));
		if (voiceBusy.Length < VoiceCount) throw new ArgumentException("The busy map must cover every voice.", nameof(voiceBusy));

		double last = _lastPlayedAt[(int)cue];
		if (info.MinIntervalSeconds > 0f && now >= last && now - last < info.MinIntervalSeconds) return false;

		for (int i = 0; i < VoiceCount; i++)
		{
			if (voiceBusy[i]) continue;
			_lastPlayedAt[(int)cue] = now;
			voiceIndex = i;
			return true;
		}
		return false;
	}

	public void Reset()
	{
		for (int i = 0; i < _lastPlayedAt.Length; i++) _lastPlayedAt[i] = double.NegativeInfinity;
	}
}
