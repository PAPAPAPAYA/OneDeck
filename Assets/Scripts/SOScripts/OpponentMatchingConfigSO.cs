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

	[Header("FTUE (plan-ftue-unlock-pacing-2026-12-22 §4)")]
	[Tooltip("Account runs (concludedRuns + 1) that use ftueStartOffset; 0 disables the FTUE target curve and weakest-candidate policy.")]
	[Range(0, 10)] public int ftueRuns = 3;
	[Tooltip("Account runs after ftueRuns over which the target offset blends from ftueStartOffset back to the authored curve.")]
	[Range(1, 12)] public int ftueRampRuns = 4;
	[Tooltip("Elo offset for FTUE runs: -512 ≈ 95.0% expected win rate via 1 / (1 + 10^(offset/400)).")]
	public int ftueStartOffset = -512;
	[Tooltip("During FTUE runs pick lowest EffectiveRating candidates (two weakest distinct decks across both panels) and relax the candidate band window so low-rating opponents are reachable.")]
	public bool ftuePreferWeakest = true;
	[Tooltip("Band radius used instead of bandRelaxation during FTUE runs when ftuePreferWeakest is on; tied to that toggle so turning it off restores supply policy.")]
	[Range(0, 99)] public int ftueBandRelaxation = 99;

	[Header("Candidate supply (client cache + server band fetch)")]
	[Tooltip("EffectiveRating half-width of the targeted window passed to GET /api/decks/opponents.")]
	public int supplyMmrSpread = 160;
	[Tooltip("Per-band count requested by the general (run-start / low-stock) prefetch; max 10 on server.")]
	[Range(1, 10)] public int supplyPrefetchPerSession = 6;
	[Tooltip("Per-band count requested by the shop-entry targeted fetch.")]
	[Range(1, 10)] public int supplyTargetedPerSession = 8;
	[Tooltip("Max unused cached candidates kept per band after a merge or run rollover; used/reserved entries are never evicted.")]
	public int supplyMaxUnusedPerBand = 12;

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
