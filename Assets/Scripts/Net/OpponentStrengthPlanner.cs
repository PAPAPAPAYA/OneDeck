using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pure slate math for the hidden-MMR select page (plan-pvp-strength-matching-2026-12-13
/// §3.3/§3.4). No cache and no scene state: OpponentDeckCache shuffles the candidate pool for
/// tie-breaking and then calls this, so the selection itself stays deterministic and testable.
/// </summary>
public static class OpponentStrengthPlanner
{
	public const int EntryRating = 1000;

	/// <summary>The authored curve: battle 0 pays <c>curveStartOffset</c>, the last battle <c>curveEndOffset</c>.</summary>
	public static int TargetOffset(int battleIndex, int battleCount, OpponentMatchingConfigSO cfg)
	{
		int start = cfg != null ? cfg.curveStartOffset : -147;
		int end = cfg != null ? cfg.curveEndOffset : 35;
		if (battleCount <= 1) return start;
		float t = Mathf.Clamp01((float)battleIndex / (battleCount - 1));
		return start + Mathf.RoundToInt((end - start) * t);
	}

	public static int TargetRating(int playerRating, int battleIndex, int battleCount, OpponentMatchingConfigSO cfg)
	{
		return playerRating + TargetOffset(battleIndex, battleCount, cfg);
	}

	/// <summary>
	/// Blend weight toward the authored curve (plan-ftue-unlock-pacing-2026-12-22 §4.2):
	/// 0 during FTUE runs 1..ftueRuns, then (r - ftueRuns) / ftueRampRuns clamped to [0, 1].
	/// runNumber &lt;= 0 or ftueRuns &lt;= 0 returns 1 so callers stay on the authored curve.
	/// </summary>
	public static float FtueBlendWeight(int runNumber, OpponentMatchingConfigSO cfg)
	{
		int ftueRuns = cfg != null ? Mathf.Max(0, cfg.ftueRuns) : 3;
		if (ftueRuns <= 0 || runNumber <= 0) return 1f;
		if (runNumber <= ftueRuns) return 0f;
		int rampRuns = cfg != null ? Mathf.Max(1, cfg.ftueRampRuns) : 4;
		return Mathf.Clamp01((runNumber - ftueRuns) / (float)rampRuns);
	}

	public static int TargetOffsetForRun(int runNumber, int battleIndex, int battleCount, OpponentMatchingConfigSO cfg)
	{
		float w = FtueBlendWeight(runNumber, cfg);
		int baseOffset = TargetOffset(battleIndex, battleCount, cfg);
		if (w >= 1f) return baseOffset;
		int startOffset = cfg != null ? cfg.ftueStartOffset : -512;
		return Mathf.RoundToInt((1f - w) * startOffset + w * baseOffset);
	}

	public static int TargetRatingForRun(int playerRating, int runNumber, int battleIndex, int battleCount, OpponentMatchingConfigSO cfg)
	{
		return playerRating + TargetOffsetForRun(runNumber, battleIndex, battleCount, cfg);
	}

	public static bool IsFtueRun(int runNumber, OpponentMatchingConfigSO cfg)
	{
		return cfg != null && cfg.ftueRuns > 0 && runNumber >= 1 && runNumber <= cfg.ftueRuns;
	}

	public static bool IsFtueWeakestActive(int runNumber, OpponentMatchingConfigSO cfg)
	{
		return IsFtueRun(runNumber, cfg) && cfg.ftuePreferWeakest;
	}

	/// <summary>
	/// A deck's absolute strength estimate. Same-band decks get no compensation; a relaxed-band
	/// deck is priced by how many build steps ahead/behind it is.
	/// </summary>
	public static int EffectiveRating(OpponentDeckEntry deck, int battleIndex, OpponentMatchingConfigSO cfg)
	{
		if (deck == null) return EntryRating;
		int rating = deck.rating > 0 ? deck.rating : EntryRating;
		int step = cfg != null ? cfg.depthStepPerBand : 40;
		return rating + step * (deck.sessionNum - battleIndex);
	}

	public static float ExpectedWinRate(int self, int opponent)
	{
		return 1f / (1f + Mathf.Pow(10f, (opponent - self) / 400f));
	}

	public static int Bounty(int effective, int target, OpponentMatchingConfigSO cfg)
	{
		int baseBounty = cfg != null ? cfg.bountyBase : 2;
		float perPoint = cfg != null ? cfg.bountyPerRatingPoint : 0.04f;
		int maxBounty = cfg != null ? cfg.bountyMax : 12;
		int raw = baseBounty + Mathf.RoundToInt(perPoint * Mathf.Max(0, effective - target));
		return Mathf.Clamp(raw, baseBounty, Mathf.Max(baseBounty, maxBounty));
	}

	/// <summary>
	/// Favored = the candidate nearest the target; challenge = the candidate nearest target + gap
	/// among those at least <c>challengeMinGap</c> above it, falling back to the highest remaining
	/// candidate. During FTUE weakest-policy runs both slots take the lowest EffectiveRating
	/// candidates instead of target + gap so weak opponents are actually reached (3a ruling).
	/// <paramref name="bounties"/> is filled in the same order as the return value.
	/// </summary>
	public static List<OpponentDeckEntry> SelectSlate(List<OpponentDeckEntry> pool, int playerRating,
		int battleIndex, int battleCount, int count, OpponentMatchingConfigSO cfg, List<int> bounties,
		int runNumber = 0)
	{
		var result = new List<OpponentDeckEntry>();
		if (bounties != null) bounties.Clear();
		if (pool == null || pool.Count == 0 || count <= 0) return result;

		int target = runNumber > 0
			? TargetRatingForRun(playerRating, runNumber, battleIndex, battleCount, cfg)
			: TargetRating(playerRating, battleIndex, battleCount, cfg);

		if (IsFtueWeakestActive(runNumber, cfg))
		{
			OpponentDeckEntry weakest = FindWeakest(pool, null, target, battleIndex, cfg, false);
			if (weakest == null) return result;
			result.Add(weakest);
			if (bounties != null) bounties.Add(Bounty(EffectiveRating(weakest, battleIndex, cfg), target, cfg));
			if (count == 1) return result;

			OpponentDeckEntry second = FindWeakest(pool, weakest, target, battleIndex, cfg, true);
			if (second == null) second = FindWeakest(pool, weakest, target, battleIndex, cfg, false);
			if (second != null)
			{
				result.Add(second);
				if (bounties != null) bounties.Add(Bounty(EffectiveRating(second, battleIndex, cfg), target, cfg));
			}
			return result;
		}

		int gap = cfg != null ? cfg.challengeGap : 100;
		int minGap = cfg != null ? cfg.challengeMinGap : 40;

		OpponentDeckEntry favored = null;
		int favoredDistance = int.MaxValue;
		for (int i = 0; i < pool.Count; i++)
		{
			OpponentDeckEntry deck = pool[i];
			if (deck == null) continue;
			int distance = Mathf.Abs(EffectiveRating(deck, battleIndex, cfg) - target);
			if (distance < favoredDistance)
			{
				favored = deck;
				favoredDistance = distance;
			}
		}
		if (favored == null) return result;
		result.Add(favored);
		if (bounties != null) bounties.Add(Bounty(EffectiveRating(favored, battleIndex, cfg), target, cfg));
		if (count == 1) return result;

		// Prefer a different uploader for the challenge panel; fall back when the pool is thin.
		OpponentDeckEntry challenge = FindChallenge(pool, favored, target, gap, minGap, battleIndex, cfg, true);
		if (challenge == null) challenge = FindChallenge(pool, favored, target, gap, minGap, battleIndex, cfg, false);
		if (challenge == null) challenge = FindHighest(pool, favored, battleIndex, cfg, true);
		if (challenge == null) challenge = FindHighest(pool, favored, battleIndex, cfg, false);
		if (challenge != null)
		{
			result.Add(challenge);
			if (bounties != null) bounties.Add(Bounty(EffectiveRating(challenge, battleIndex, cfg), target, cfg));
		}
		return result;
	}

	private static OpponentDeckEntry FindWeakest(List<OpponentDeckEntry> pool, OpponentDeckEntry exclude,
		int target, int battleIndex, OpponentMatchingConfigSO cfg, bool differentUploader)
	{
		OpponentDeckEntry best = null;
		int bestEffective = int.MaxValue;
		int bestDistance = int.MaxValue;
		for (int i = 0; i < pool.Count; i++)
		{
			OpponentDeckEntry deck = pool[i];
			if (deck == null || (exclude != null && ReferenceEquals(deck, exclude))) continue;
			if (differentUploader && exclude != null && deck.username == exclude.username) continue;
			int effective = EffectiveRating(deck, battleIndex, cfg);
			int distance = Mathf.Abs(effective - target);
			if (best == null || effective < bestEffective
				|| (effective == bestEffective && distance < bestDistance))
			{
				best = deck;
				bestEffective = effective;
				bestDistance = distance;
			}
		}
		return best;
	}

	private static OpponentDeckEntry FindChallenge(List<OpponentDeckEntry> pool, OpponentDeckEntry favored,
		int target, int gap, int minGap, int battleIndex, OpponentMatchingConfigSO cfg, bool differentUploader)
	{
		OpponentDeckEntry best = null;
		int bestDistance = int.MaxValue;
		for (int i = 0; i < pool.Count; i++)
		{
			OpponentDeckEntry deck = pool[i];
			if (deck == null || ReferenceEquals(deck, favored)) continue;
			if (differentUploader && favored != null && deck.username == favored.username) continue;
			int effective = EffectiveRating(deck, battleIndex, cfg);
			if (effective < target + minGap) continue;
			int distance = Mathf.Abs(effective - (target + gap));
			if (distance < bestDistance)
			{
				best = deck;
				bestDistance = distance;
			}
		}
		return best;
	}

	private static OpponentDeckEntry FindHighest(List<OpponentDeckEntry> pool, OpponentDeckEntry favored,
		int battleIndex, OpponentMatchingConfigSO cfg, bool differentUploader)
	{
		OpponentDeckEntry best = null;
		int highest = int.MinValue;
		for (int i = 0; i < pool.Count; i++)
		{
			OpponentDeckEntry deck = pool[i];
			if (deck == null || ReferenceEquals(deck, favored)) continue;
			if (differentUploader && favored != null && deck.username == favored.username) continue;
			int effective = EffectiveRating(deck, battleIndex, cfg);
			if (effective > highest)
			{
				highest = effective;
				best = deck;
			}
		}
		return best;
	}
}
