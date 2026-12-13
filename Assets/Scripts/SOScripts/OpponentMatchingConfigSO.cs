using UnityEngine;

/// <summary>
/// Tuning for the hidden-MMR select-page slate (plan-pvp-strength-matching-2026-12-13 §3.3/§3.4).
/// Offsets are Elo points: -147 ≈ 70% expected player win rate, +35 ≈ 45%. The curve is a plan,
/// not a guarantee - the pool may not be able to serve the target.
/// </summary>
[CreateAssetMenu(fileName = "OpponentMatchingConfig", menuName = "OneDeck/Opponent Matching Config")]
public class OpponentMatchingConfigSO : ScriptableObject
{
	[Header("Master")]
	public bool enabled = true;

	[Header("Target curve (Elo points, battle 0 -> last)")]
	public int curveStartOffset = -147;
	public int curveEndOffset = 35;

	[Header("Slate")]
	[Tooltip("Rating points a deck gains per session band (prices a relaxed-band candidate fairly).")]
	public int depthStepPerBand = 40;
	[Tooltip("The challenge slot aims this far above the target.")]
	public int challengeGap = 100;
	[Tooltip("Minimum gap above the target before a candidate is considered a challenge.")]
	public int challengeMinGap = 40;
	[Tooltip("How many bands either side of the battle index the candidate pool may reach.")]
	[Range(0, 5)] public int bandRelaxation = 2;

	[Header("Bounty (in-run gold, victory only)")]
	public int bountyBase = 2;
	[Tooltip("Gold per rating point above the target.")]
	public float bountyPerRatingPoint = 0.04f;
	public int bountyMax = 12;

	private static OpponentMatchingConfigSO _me;
	private static bool _loadAttempted;

	public static OpponentMatchingConfigSO Me
	{
		get
		{
			if (_me == null && !_loadAttempted)
			{
				_loadAttempted = true;
				_me = Resources.Load<OpponentMatchingConfigSO>("OpponentMatchingConfig");
			}
			return _me;
		}
	}
}
