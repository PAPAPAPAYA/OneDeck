using System;
using System.Globalization;
using System.IO;
using System.Text;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>
/// Writes one flat JSON record per Sfx.Play attempt into the active PlayModeTrace session.
/// Logging failures never propagate into gameplay or playback.
/// </summary>
public static class SfxTrace
{
	public const int Version = 1;
	public const string FileName = "sfx.jsonl";

	private static readonly object Gate = new object();
	private static StreamWriter _writer;
	private static string _writerPath;
	private static long _sequence;
	private static bool _ioFailureReported;

	public static bool IsActive => PlayModeTrace.IsActive && !string.IsNullOrEmpty(PlayModeTrace.SessionDirectory);

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		lock (Gate)
		{
			CloseWriterUnsafe();
			_writerPath = null;
			_sequence = 0;
			_ioFailureReported = false;
		}
	}

	public static void Attempt(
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
		SfxPlaybackResult playback,
		SfxCue[] activeBefore,
		SfxCue[] activeAfter,
		int pitchSeed)
	{
		Write(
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
			playback.Played ? "played" : "rejected",
			playback.Reason,
			playback.VoiceIndex,
			playback.ClipName,
			playback.ClipLengthSeconds,
			playback.ActiveCountBefore,
			activeBefore,
			activeAfter,
			pitchSeed);
	}

	public static void Rejected(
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
		Write(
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
			"rejected",
			reason,
			-1,
			string.Empty,
			0f,
			0,
			null,
			null,
			pitchSeed);
	}

	private static void Write(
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
		string result,
		string reason,
		int voiceIndex,
		string clipName,
		float clipLengthSeconds,
		int activeCountBefore,
		SfxCue[] activeBefore,
		SfxCue[] activeAfter,
		int pitchSeed)
	{
		if (!IsActive) return;

		string directory = PlayModeTrace.SessionDirectory;
		string path = Path.Combine(directory, FileName);
		double timeMs = Time.unscaledTimeAsDouble * 1000d;
		double elapsedMs = PlayModeTrace.SessionElapsedSeconds * 1000d;
		int frame = Time.frameCount;
		string phase = PlayModeTrace.CurrentPhase;
		int combat = PlayModeTrace.CurrentCombat;

		lock (Gate)
		{
			try
			{
				if (!PlayModeTrace.IsActive || directory != PlayModeTrace.SessionDirectory) return;
				if (_writer == null || !string.Equals(_writerPath, path, StringComparison.OrdinalIgnoreCase))
				{
					CloseWriterUnsafe();
					_sequence = 0;
					_writerPath = path;
					_writer = new StreamWriter(
						new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite),
						new UTF8Encoding(false))
					{
						AutoFlush = true
					};
				}
				_sequence++;
				string line = BuildLine(
					_sequence,
					cue,
					origin,
					timeMs,
					elapsedMs,
					frame,
					phase,
					combat,
					requestedVolume,
					requestedPitch,
					masterVolume,
					mix,
					appliedVolume,
					basePitch,
					jitterCents,
					appliedPitch,
					pitchSeed,
					result,
					reason,
					voiceIndex,
					clipName,
					clipLengthSeconds,
					activeCountBefore,
					activeBefore,
					activeAfter);
				_writer.WriteLine(line);
			}
			catch (Exception ex)
			{
				CloseWriterUnsafe();
				if (!_ioFailureReported)
				{
					_ioFailureReported = true;
					Debug.LogWarning("[SfxTrace] File trace stopped after write failure: " + ex.GetType().Name + ": " + ex.Message);
				}
			}
		}
	}

	private static string BuildLine(
		long sequence,
		SfxCue cue,
		string origin,
		double timeMs,
		double elapsedMs,
		int frame,
		string phase,
		int combat,
		float requestedVolume,
		float requestedPitch,
		float masterVolume,
		SfxCueMix mix,
		float appliedVolume,
		float basePitch,
		float jitterCents,
		float appliedPitch,
		int pitchSeed,
		string result,
		string reason,
		int voiceIndex,
		string clipName,
		float clipLengthSeconds,
		int activeCountBefore,
		SfxCue[] activeBefore,
		SfxCue[] activeAfter)
	{
		var builder = new StringBuilder(640);
		builder.Append("{\"v\":").Append(Version.ToString(CultureInfo.InvariantCulture));
		builder.Append(",\"seq\":").Append(sequence.ToString(CultureInfo.InvariantCulture));
		builder.Append(",\"type\":\"sfx\"");
		builder.Append(",\"tMs\":").Append(Format(timeMs, "0.###"));
		builder.Append(",\"elapsedMs\":").Append(Format(elapsedMs, "0.###"));
		builder.Append(",\"frame\":").Append(frame.ToString(CultureInfo.InvariantCulture));
		builder.Append(",\"phase\":").Append(Quote(phase));
		builder.Append(",\"combat\":").Append(combat.ToString(CultureInfo.InvariantCulture));
		builder.Append(",\"cue\":").Append(Quote(GetCueId(cue)));
		builder.Append(",\"origin\":").Append(Quote(origin));
		builder.Append(",\"result\":").Append(Quote(result));
		builder.Append(",\"reason\":").Append(Quote(reason));
		builder.Append(",\"voice\":").Append(voiceIndex.ToString(CultureInfo.InvariantCulture));
		builder.Append(",\"clip\":").Append(Quote(clipName));
		builder.Append(",\"clipMs\":").Append(Format(clipLengthSeconds * 1000d, "0.###"));
		builder.Append(",\"endTMs\":");
		bool hasEnd = result == "played" && appliedPitch > 0f && !float.IsNaN(appliedPitch) && !float.IsInfinity(appliedPitch);
		if (hasEnd) builder.Append(Format(timeMs + clipLengthSeconds / appliedPitch * 1000d, "0.###"));
		else builder.Append("null");
		builder.Append(",\"requestedVolume\":").Append(Format(requestedVolume, "0.000"));
		builder.Append(",\"requestedPitch\":").Append(Format(requestedPitch, "0.000"));
		builder.Append(",\"masterVolume\":").Append(Format(masterVolume, "0.000"));
		builder.Append(",\"gainDb\":").Append(Format(mix.GainDb, "0.00"));
		builder.Append(",\"appliedVolume\":").Append(Format(appliedVolume, "0.0000"));
		builder.Append(",\"basePitch\":").Append(Format(basePitch, "0.0000"));
		builder.Append(",\"pitchSemitones\":").Append(Format(mix.PitchSemitones, "0.00"));
		builder.Append(",\"jitterRangeCents\":").Append(Format(mix.PitchJitterCents, "0.00"));
		builder.Append(",\"jitterCents\":").Append(Format(jitterCents, "0.000"));
		builder.Append(",\"appliedPitch\":").Append(Format(appliedPitch, "0.0000"));
		builder.Append(",\"pitchSeed\":").Append(pitchSeed.ToString(CultureInfo.InvariantCulture));
		AppendCueArray(builder, "activeBefore", activeBefore);
		AppendCueArray(builder, "activeAfter", activeAfter);
		builder.Append(",\"activeCountBefore\":").Append(activeCountBefore.ToString(CultureInfo.InvariantCulture));
		builder.Append(",\"sameCueActiveBefore\":").Append(CountCue(activeBefore, cue).ToString(CultureInfo.InvariantCulture));
		builder.Append('}');
		return builder.ToString();
	}

	private static string Format(double value, string format)
	{
		if (double.IsNaN(value) || double.IsInfinity(value)) return "null";
		return value.ToString(format, CultureInfo.InvariantCulture);
	}

	private static string Format(float value, string format)
	{
		if (float.IsNaN(value) || float.IsInfinity(value)) return "null";
		return value.ToString(format, CultureInfo.InvariantCulture);
	}

	private static string GetCueId(SfxCue cue)
	{
		return SfxCatalog.TryGet(cue, out SfxCueInfo info)
			? info.Id
			: "invalid:" + ((int)cue).ToString(CultureInfo.InvariantCulture);
	}

	private static void AppendCueArray(StringBuilder builder, string name, SfxCue[] cues)
	{
		builder.Append(",\"").Append(name).Append("\":[");
		if (cues != null)
		{
			for (int i = 0; i < cues.Length; i++)
			{
				if (i > 0) builder.Append(',');
				builder.Append(Quote(GetCueId(cues[i])));
			}
		}
		builder.Append(']');
	}

	private static int CountCue(SfxCue[] cues, SfxCue cue)
	{
		if (cues == null) return 0;
		int count = 0;
		for (int i = 0; i < cues.Length; i++) if (cues[i] == cue) count++;
		return count;
	}

	private static string Quote(string value)
	{
		if (value == null) return "\"\"";
		var builder = new StringBuilder(value.Length + 2);
		builder.Append('"');
		for (int i = 0; i < value.Length; i++)
		{
			char c = value[i];
			switch (c)
			{
				case '\\': builder.Append("\\\\"); break;
				case '"': builder.Append("\\\""); break;
				case '\r': builder.Append("\\r"); break;
				case '\n': builder.Append("\\n"); break;
				case '\t': builder.Append("\\t"); break;
				default:
					if (c < 0x20) builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
					else builder.Append(c);
					break;
			}
		}
		builder.Append('"');
		return builder.ToString();
	}

	private static void CloseWriterUnsafe()
	{
		if (_writer == null) return;
		try
		{
			_writer.Dispose();
		}
		catch
		{
		}
		_writer = null;
	}
}
