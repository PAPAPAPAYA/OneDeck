using UnityEngine;

/// <summary>
/// Round-based combat animation speed pacing (plan 2026-12-13): the effective speed is the
/// base speed (the CombatManager/TestManager designer value) times a per-round ramp
/// multiplier. Only the effective value is written to CombatAnimationSpeed.SpeedScale, so
/// every existing combat animation reader scales without changes.
/// Writers: CombatManager pushes the base / resets on combat enter+exit, and
/// StartCardShuffleEffect pushes the round because it owns the roundNumRef increment.
/// </summary>
public static class CombatAnimationPace
{
	private static float _baseScale = 1f;
	private static int _round;
	private static float _userSpeed = 1f;
	private static float _pendingUserSpeed = 1f;
	private static CombatAnimationPaceConfigSO _configOverride;
	private static bool _configOverrideSet;

	/// <summary>Multiplier currently applied on top of the base scale (1 = no ramp).</summary>
	public static float CurrentMultiplier { get; private set; } = 1f;

	/// <summary>Player speed applied to the active animation segment.</summary>
	public static float UserSpeedMultiplier => _userSpeed;

	/// <summary>Player speed waiting for the next animation segment boundary.</summary>
	public static float PendingUserSpeedMultiplier => _pendingUserSpeed;

	/// <summary>Round value the multiplier was last computed for (roundNumRef semantics).</summary>
	public static int CurrentRound
	{
		get { return _round; }
	}

	/// <summary>Designer/test base speed change. Keeps the active round ramp.</summary>
	public static void SetBaseScale(float baseScale)
	{
		_baseScale = Mathf.Max(0.001f, baseScale);
		Recompute();
	}

	/// <summary>Round advance hook: called right after StartCardShuffleEffect increments roundNumRef.</summary>
	public static void ApplyRound(int round)
	{
		_round = Mathf.Max(0, round);
		Recompute();
	}

	/// <summary>Combat enter/exit reset: back to base speed with the ramp cleared.</summary>
	public static void ResetToBase(float baseScale)
	{
		_baseScale = Mathf.Max(0.001f, baseScale);
		_round = 0;
		_userSpeed = _pendingUserSpeed;
		Recompute();
	}

	/// <summary>Queues a pause-menu speed change without disturbing the active segment.</summary>
	public static void SetUserSpeedPreference(float speed)
	{
		_pendingUserSpeed = Mathf.Max(0.001f, speed);
	}

	/// <summary>Commits the queued player speed at a reveal/animation segment boundary.</summary>
	public static void CommitUserSpeedPreference()
	{
		if (Mathf.Approximately(_pendingUserSpeed, _userSpeed)) return;
		_userSpeed = _pendingUserSpeed;
		Recompute();
	}

	/// <summary>Recomputes SpeedScale from base scale + round + config (also the live tuning seam).</summary>
	public static void Recompute()
	{
		CombatAnimationPaceConfigSO config = _configOverrideSet ? _configOverride : CombatAnimationPaceConfigSO.Me;

		float multiplier = 1f;
		if (config != null && config.enabled)
		{
			// firstRampRound is the first roundNumRef value whose speed exceeds base:
			// round == firstRampRound already includes one ramp step.
			int firstRampRound = Mathf.Max(0, config.firstRampRound);
			int elapsed = Mathf.Max(0, _round - firstRampRound + 1);
			float perRoundAdd = Mathf.Max(0f, config.perRoundAdd);
			float maxMultiplier = Mathf.Max(1f, config.maxMultiplier);
			multiplier = Mathf.Min(1f + elapsed * perRoundAdd, maxMultiplier);
		}

		CurrentMultiplier = multiplier;
		CombatAnimationSpeed.SpeedScale = Mathf.Max(0.001f, _baseScale * multiplier * _userSpeed);

		if (config != null && config.logChanges)
		{
			Debug.Log("[Pace] round=" + _round + " base=" + _baseScale.ToString("F2")
				+ " mult=" + multiplier.ToString("F2")
				+ " effective=" + CombatAnimationSpeed.SpeedScale.ToString("F2"));
		}
	}

	/// <summary>
	/// Test seam: pass an instance for deterministic tests, or null to simulate a missing
	/// config. ClearConfigForTests restores the Resources lookup.
	/// </summary>
	public static void SetConfigForTests(CombatAnimationPaceConfigSO config)
	{
		_configOverride = config;
		_configOverrideSet = true;
		Recompute();
	}

	/// <summary>Test seam: restores the Resources-backed config lookup.</summary>
	public static void ClearConfigForTests()
	{
		_configOverride = null;
		_configOverrideSet = false;
		Recompute();
	}
}
