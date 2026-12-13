using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Pure slate math (plan-pvp-strength-matching-2026-12-13 §3.3/§3.4): the authored target
/// curve, the depth-compensated effective rating, the bounty formula, and the favored/challenge
/// slot selection. No cache, no scene, no RNG - the cache shuffles for tie-breaking.
/// </summary>
public class OpponentStrengthPlannerTests
{
	private OpponentMatchingConfigSO cfg;

	[SetUp]
	public void SetUp()
	{
		cfg = ScriptableObject.CreateInstance<OpponentMatchingConfigSO>();
	}

	[TearDown]
	public void TearDown()
	{
		if (cfg != null) Object.DestroyImmediate(cfg);
	}

	private static OpponentDeckEntry Deck(int id, int band, int rating)
	{
		return new OpponentDeckEntry
		{
			deckId = id,
			sessionNum = band,
			rating = rating,
			username = "ghost" + id,
			cardTypeIDs = new List<string> { "wolf" },
			hpMax = 20,
		};
	}

	[Test]
	public void TargetOffset_HitsTheAuthoredEndpoints()
	{
		Assert.AreEqual(cfg.curveStartOffset, OpponentStrengthPlanner.TargetOffset(0, 10, cfg));
		Assert.AreEqual(cfg.curveEndOffset, OpponentStrengthPlanner.TargetOffset(9, 10, cfg));
		Assert.AreEqual(cfg.curveStartOffset, OpponentStrengthPlanner.TargetOffset(0, 1, cfg),
			"a one-battle run clamps to the start offset");
	}

	[Test]
	public void TargetOffset_IsMonotonicAcrossTheRun()
	{
		int previous = int.MinValue;
		for (int battle = 0; battle < 10; battle++)
		{
			int offset = OpponentStrengthPlanner.TargetOffset(battle, 10, cfg);
			Assert.GreaterOrEqual(offset, previous, "the curve must never soften as the run advances");
			previous = offset;
		}
	}

	[Test]
	public void ExpectedWinRate_MatchesTheEloTable()
	{
		Assert.AreEqual(0.50f, OpponentStrengthPlanner.ExpectedWinRate(1000, 1000), 0.001f);
		Assert.AreEqual(0.70f, OpponentStrengthPlanner.ExpectedWinRate(1147, 1000), 0.01f);
		Assert.AreEqual(0.45f, OpponentStrengthPlanner.ExpectedWinRate(1000, 1035), 0.01f);
	}

	[Test]
	public void EffectiveRating_PricesTheBandDistance()
	{
		Assert.AreEqual(1000, OpponentStrengthPlanner.EffectiveRating(Deck(1, 3, 1000), 3, cfg));
		Assert.AreEqual(1040, OpponentStrengthPlanner.EffectiveRating(Deck(1, 4, 1000), 3, cfg));
		Assert.AreEqual(960, OpponentStrengthPlanner.EffectiveRating(Deck(1, 2, 1000), 3, cfg));
		Assert.AreEqual(1000, OpponentStrengthPlanner.EffectiveRating(Deck(1, 3, 0), 3, cfg),
			"a legacy zero rating falls back to the entry rating");
	}

	[Test]
	public void Bounty_IsBaseAtTargetAndClamps()
	{
		Assert.AreEqual(cfg.bountyBase, OpponentStrengthPlanner.Bounty(1000, 1000, cfg));
		Assert.AreEqual(cfg.bountyBase, OpponentStrengthPlanner.Bounty(900, 1000, cfg),
			"below target never discounts the base");
		Assert.AreEqual(cfg.bountyBase + 4, OpponentStrengthPlanner.Bounty(1100, 1000, cfg));
		Assert.AreEqual(cfg.bountyMax, OpponentStrengthPlanner.Bounty(2000, 1000, cfg));
	}

	[Test]
	public void SelectSlate_PicksTheFavoredNearestAndAChallengeAboveTheGap()
	{
		int target = OpponentStrengthPlanner.TargetRating(1000, 3, 10, cfg);
		var pool = new List<OpponentDeckEntry>
		{
			Deck(1, 3, target - 50),
			Deck(2, 3, target),
			Deck(3, 3, target + 100),
		};
		var bounties = new List<int>();

		List<OpponentDeckEntry> slate = OpponentStrengthPlanner.SelectSlate(pool, 1000, 3, 10, 2, cfg, bounties);

		Assert.AreEqual(2, slate.Count);
		Assert.AreEqual(2, slate[0].deckId, "the nearest candidate is the favored slot");
		Assert.AreEqual(3, slate[1].deckId, "the challenge aims gap points above the target");
		Assert.AreEqual(2, bounties.Count);
		Assert.AreEqual(cfg.bountyBase, bounties[0]);
		Assert.AreEqual(cfg.bountyBase + 4, bounties[1]);
	}

	[Test]
	public void SelectSlate_FallsBackToTheHighestCandidateWhenNobodyClearsTheGap()
	{
		int target = OpponentStrengthPlanner.TargetRating(1000, 3, 10, cfg);
		var pool = new List<OpponentDeckEntry>
		{
			Deck(1, 3, target - 30),
			Deck(2, 3, target - 10),
		};
		var bounties = new List<int>();

		List<OpponentDeckEntry> slate = OpponentStrengthPlanner.SelectSlate(pool, 1000, 3, 10, 2, cfg, bounties);

		Assert.AreEqual(2, slate.Count);
		Assert.AreEqual(2, slate[0].deckId);
		Assert.AreEqual(1, slate[1].deckId, "the fallback is the highest remaining effective rating");
		Assert.AreEqual(cfg.bountyBase, bounties[1], "a below-target challenge pays the base");
	}

	[Test]
	public void SelectSlate_PrefersADifferentUploaderForTheChallenge()
	{
		int target = OpponentStrengthPlanner.TargetRating(1000, 3, 10, cfg);
		OpponentDeckEntry favored = Deck(1, 3, target);
		OpponentDeckEntry sameUploader = Deck(2, 3, target + 100);
		sameUploader.username = favored.username;
		OpponentDeckEntry otherUploader = Deck(3, 3, target + 150);
		otherUploader.username = "other";
		var bounties = new List<int>();

		List<OpponentDeckEntry> slate = OpponentStrengthPlanner.SelectSlate(
			new List<OpponentDeckEntry> { favored, sameUploader, otherUploader },
			1000, 3, 10, 2, cfg, bounties);

		Assert.AreEqual(1, slate[0].deckId);
		Assert.AreEqual(3, slate[1].deckId, "the challenge prefers a different uploader");

		// A thin pool falls back to the same uploader instead of dropping the panel.
		slate = OpponentStrengthPlanner.SelectSlate(
			new List<OpponentDeckEntry> { favored, sameUploader },
			1000, 3, 10, 2, cfg, bounties);
		Assert.AreEqual(1, slate[0].deckId);
		Assert.AreEqual(2, slate[1].deckId);
	}

	[Test]
	public void SelectSlate_HandlesOneCandidateAndEmptyPool()
	{
		var bounties = new List<int>();
		var one = new List<OpponentDeckEntry> { Deck(1, 3, 1000) };
		List<OpponentDeckEntry> slate = OpponentStrengthPlanner.SelectSlate(one, 1000, 3, 10, 2, cfg, bounties);
		Assert.AreEqual(1, slate.Count);
		Assert.AreEqual(1, bounties.Count);

		slate = OpponentStrengthPlanner.SelectSlate(new List<OpponentDeckEntry>(), 1000, 3, 10, 2, cfg, bounties);
		Assert.AreEqual(0, slate.Count);
		Assert.AreEqual(0, bounties.Count);
	}
}
