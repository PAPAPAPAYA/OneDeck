using UnityEngine;

/// <summary>
/// Shared timing for the shop's number counters (user ruling 2026-12-13: the shop runs in
/// fixed real time, and the money chip and the HP pill share one count-up duration). OutQuad
/// is the DOTween default ease the HP pill tween has always used; HudIntCountBinding feeds the
/// same curve through its own accumulator, so every shop counter settles in lockstep.
/// </summary>
public static class HudCountUp
{
	/// <summary>Count-up length in real seconds — the single timing constant for shop counters.</summary>
	public const float Seconds = 0.3f;

	/// <summary>OutQuad ease (1 - (1 - t)^2) — matches the HP pill's DOTween ease.</summary>
	public static float OutQuad(float t)
	{
		t = Mathf.Clamp01(t);
		return 1f - (1f - t) * (1f - t);
	}

	/// <summary>Eased integer interpolation between two counter values.</summary>
	public static int LerpInt(int from, int to, float t)
	{
		return Mathf.RoundToInt(Mathf.Lerp(from, to, OutQuad(t)));
	}
}
