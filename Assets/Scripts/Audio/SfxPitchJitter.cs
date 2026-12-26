using System;

/// <summary>
/// Audio-only deterministic pitch variation. Its random stream is separate from gameplay RNG channels.
/// </summary>
public sealed class SfxPitchJitter
{
	public const double MinimumMagnitudeFraction = 0.35d;

	private readonly Random _random;

	public int Seed { get; }

	public SfxPitchJitter(int seed)
	{
		Seed = seed;
		_random = new Random(seed);
	}

	/// <summary>Returns a symmetric cents roll whose magnitude stays audibly away from zero.</summary>
	public float NextCents(float halfRangeCents)
	{
		if (!(halfRangeCents > 0f) || float.IsInfinity(halfRangeCents)) return 0f;
		double sign = _random.Next(2) == 0 ? -1d : 1d;
		double magnitude = MinimumMagnitudeFraction
			+ _random.NextDouble() * (1d - MinimumMagnitudeFraction);
		return (float)(sign * magnitude * halfRangeCents);
	}

	public static float CentsToPitchRatio(float cents)
	{
		return (float)Math.Pow(2d, cents / 1200d);
	}

	public static float SemitonesToPitchRatio(float semitones)
	{
		return (float)Math.Pow(2d, semitones / 12d);
	}
}
