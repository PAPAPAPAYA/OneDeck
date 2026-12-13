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
	/// candidate. <paramref name="bounties"/> is filled in the same order as the return value.
	/// </summary>
	public static List<OpponentDeckEntry> SelectSlate(List<OpponentDeckEntry> pool, int playerRating,
		int battleIndex, int battleCount, int count, OpponentMatchingConfigSO cfg, List<int> bounties)
	{
		var result = new List<OpponentDeckEntry>();
		if (bounties != null) bounties.Clear();
		if (pool == null || pool.Count == 0 || count <= 0) return result;

		int target = TargetRating(playerRating, battleIndex, battleCount, cfg);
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
