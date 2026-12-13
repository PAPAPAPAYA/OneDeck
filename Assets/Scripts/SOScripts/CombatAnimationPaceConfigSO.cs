using UnityEngine;

/// <summary>
/// Round-based combat animation speed ramp tuning (plan 2026-12-13). Lazy singleton loaded
/// from Resources; a MISSING asset is legal and disables the ramp (base speed only), so
/// headless/test environments never hard-fail on a missing config.
/// </summary>
public class CombatAnimationPaceConfigSO : ScriptableObject
{
	[Header("Master")]
	[Tooltip("Master switch. Off = base speed for the whole combat (pre-ramp behavior).")]
	public bool enabled = true;

	[Header("Ramp")]
	[Tooltip("First roundNumRef value whose speed exceeds the base value. 1 = the second deck cycle (after the first Start Card shuffle); 0 = ramp from the first cycle.")]
	public int firstRampRound = 1;

	[Tooltip("Multiplier added per round on top of the base speed (0.15 = +15% per round).")]
	public float perRoundAdd = 0.15f;

	[Tooltip("Cap on the ramp multiplier relative to the base value (2.0 = at most double the base speed).")]
	public float maxMultiplier = 2f;

	[Tooltip("Log every effective-scale change (Play verification aid; off by default).")]
	public bool logChanges;

	private static CombatAnimationPaceConfigSO _me;
	private static bool _loadAttempted;

	public static CombatAnimationPaceConfigSO Me
	{
		get
		{
			if (_me == null && !_loadAttempted)
			{
				_loadAttempted = true;
				_me = Resources.Load<CombatAnimationPaceConfigSO>("CombatAnimationPaceConfig");
			}
			return _me;
		}
	}
}
