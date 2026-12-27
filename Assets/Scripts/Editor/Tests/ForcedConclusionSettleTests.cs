using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// L0 settle wiring and rev.4 【2】 semantics (plans/plan-forced-draw-reporting-2026-11-26.md):
/// - Global trips LATCH only (no mid-animation ForceConcludeCombat, no mid-round wipe).
/// - Round cap counts COMPLETED rounds: maxRounds=1 trips after round 1 completes (entering
///   round 2), and default maxRounds=60 never trips on round 60's first reveal.
/// - Settlement runs on the guard latch retry in CombatManager.RevealCards once animations
///   clear and gameplay is unpaused, with NO player click (ShouldAutoConfirm skipped on the
///   forced path).
/// Uses the production HeadlessCombatRig: real RevealCards pumping with the guard wired.
/// </summary>
public class ForcedConclusionSettleTests
{
	private HeadlessCombatRig rig;

	[SetUp]
	public void SetUp()
	{
		RunRecorder.ResetForTests();
		ServerConfig.Active = null;
		LoopEvidenceQueue.OverrideFilePathForTests = System.IO.Path.Combine(
			System.IO.Path.GetTempPath(), "onedeck_l0_test_queue_" + System.Guid.NewGuid().ToString("N") + ".json");
		// Per-round and total caps disabled; the round cap at 1 is the trip under test.
		rig = HeadlessCombatRig.Create(0, 0, 1);
		rig.SetCombatSeed(42);
	}

	[TearDown]
	public void TearDown()
	{
		// rig.Dispose destroys the rig's TestManager; GatherDecks reads the override seed via
		// TestManager.Me, which cleanup nulls — nothing leaks into later tests.
		LoopEvidenceQueue.Clear();
		LoopEvidenceQueue.OverrideFilePathForTests = null;
		if (rig != null) rig.Dispose();
	}

	/// <summary>Plain effect-less decks + production GatherDecks (no Start Card prefab: the
	/// shuffle's round increment is mirrored directly on the production fields below).</summary>
	private void BuildCombat()
	{
		var playerCards = new List<GameObject>();
		var enemyCards = new List<GameObject>();
		for (int i = 0; i < 3; i++)
		{
			playerCards.Add(rig.CreateCard(true, "PlayerCard" + i, "P_CARD_" + i));
			enemyCards.Add(rig.CreateCard(false, "EnemyCard" + i, "E_CARD_" + i));
		}
		rig.CombatManager.playerDeck = rig.CreateDeckSO(playerCards);
		rig.CombatManager.enemyDeck = rig.CreateDeckSO(enemyCards);
		rig.CombatManager.startCardPrefab = null;
		rig.CombatManager.GatherDecks();
		rig.BridgeAllCards();

		// Mirror the facts StartCardShuffleEffect.ExecuteShuffleEffect leaves behind at the
		// round boundary (round++, per-round counter zeroed, reveal zone emptied, afterShuffle
		// armed): the next reveal IS the automatic round-start reveal of round 1.
		rig.CombatManager.roundNumRef.value = 1;
		rig.CombatManager.cardsRevealedThisRound = 0;
		rig.CombatManager.SetRaiseAfterShuffleOnNextReveal(true);
	}

	private static void PumpRevealCards(CombatManager cm)
	{
		typeof(CombatManager)
			.GetMethod("RevealCards", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(cm, null);
	}

	private static void InvokeRoundBoundaryStart(CombatManager cm)
	{
		typeof(CombatManager)
			.GetMethod("HandleNewRoundStart", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(cm, null);
	}

	/// <summary>
	/// Production sequence under rev.4 【2】: round 1's first reveal does NOT trip a 1-round cap;
	/// after round 1 completes (roundNumRef becomes 2 at Start Card shuffle) HandleNewRoundStart
	/// latches the round cap while reveal animations are still playing (swallowed state of §2.2).
	/// </summary>
	private void TripAtRoundBoundaryAndAssertSwallowedState()
	{
		BuildCombat();
		var cm = rig.CombatManager;

		PumpRevealCards(cm);

		Assert.AreEqual(1, cm.totalCardsRevealed, "setup: round 1's first reveal happened");
		Assert.IsTrue(cm.isPlayingEffectAnimations, "setup: round-start afterShuffle branch set the animation flag");
		Assert.IsFalse(rig.Guard.ConclusionTripped,
			"rev.4 【2】: round 1's first reveal must NOT trip a 1-round cap (only 0 completed rounds)");

		// Round 1 completes; Start Card shuffle advances to round 2 and calls HandleNewRoundStart.
		cm.roundNumRef.value = 2;
		InvokeRoundBoundaryStart(cm);

		Assert.IsTrue(rig.Guard.ConclusionTripped, "round boundary after round 1 must latch ConclusionTripped");
		Assert.IsNotNull(rig.Guard.Conclusion);
		Assert.AreEqual(BudgetCapKind.Rounds, rig.Guard.Conclusion.kind);
		Assert.AreEqual(1, rig.Guard.Conclusion.round, "Conclusion.round = completed rounds");
		Assert.AreEqual(1, rig.Guard.Conclusion.totalReveals);
		Assert.IsFalse(cm.combatFinished.value,
			"latch-only: the trip does not wipe/settle while effect animations are playing");
		Assert.IsTrue(cm.isPlayingEffectAnimations);

		// Extra RevealCards ticks while animations still play must not reveal more cards or settle.
		PumpRevealCards(cm);
		Assert.IsFalse(cm.combatFinished.value, "still gated on isPlayingEffectAnimations");
		Assert.AreEqual(1, cm.totalCardsRevealed, "no new reveal happens once the global trip is latched");
	}

	[Test]
	public void RoundCapTrip_AfterCompletedRound_SettlesAsForcedWithoutClick()
	{
		TripAtRoundBoundaryAndAssertSwallowedState();

		// Animations finish; the very next RevealCards tick must settle with NO click.
		rig.CombatManager.isPlayingEffectAnimations = false;
		PumpRevealCards(rig.CombatManager);

		Assert.IsTrue(rig.CombatManager.combatFinished.value,
			"D1: the forced conclusion must settle on the latch retry, with no player input");
		BudgetCapConclusion conclusion;
		Assert.IsTrue(rig.CombatManager.TryGetForcedConclusion(out conclusion),
			"the latch must stay readable after the settle");
		Assert.AreEqual(BudgetCapKind.Rounds, conclusion.kind);
		Assert.AreEqual(1, conclusion.round);
	}

	[Test]
	public void RoundCap60_DoesNotTripInRound60_TripsAtStartOfRound61()
	{
		BuildCombat();
		var cm = rig.CombatManager;
		rig.Guard.maxRounds = 60;

		cm.roundNumRef.value = 60;
		PumpRevealCards(cm);

		Assert.IsFalse(rig.Guard.ConclusionTripped, "round 60's first reveal must not trip a 60-round cap");
		Assert.IsFalse(cm.combatFinished.value);

		cm.roundNumRef.value = 61;
		InvokeRoundBoundaryStart(cm);

		Assert.IsTrue(rig.Guard.ConclusionTripped, "after 60 full rounds complete (entering round 61) it trips");
		Assert.AreEqual(60, rig.Guard.Conclusion.round);
		Assert.AreEqual(60, cm.roundNumRef.value - 1, "roundsLastCombat - 1 reported to RunRecorder = 60");
	}

	[Test]
	public void TotalRevealsCap_TripsLatchOnly_AndSettlesAfterAnimationsWithoutClick()
	{
		BuildCombat();
		var cm = rig.CombatManager;
		rig.Guard.maxRounds = 0;
		rig.Guard.maxTotalReveals = 1;

		PumpRevealCards(cm);

		Assert.IsTrue(rig.Guard.ConclusionTripped, "total-reveal cap latches at the production notify point");
		Assert.AreEqual(BudgetCapKind.TotalReveals, rig.Guard.Conclusion.kind);
		Assert.IsFalse(cm.combatFinished.value, "latch-only: must NOT force-conclude inline during reveal/effects");

		cm.isPlayingEffectAnimations = false;
		PumpRevealCards(cm);
		Assert.IsTrue(cm.combatFinished.value, "settles on the latch retry once animations clear");

		BudgetCapConclusion conclusion;
		Assert.IsTrue(cm.TryGetForcedConclusion(out conclusion));
		Assert.AreEqual(BudgetCapKind.TotalReveals, conclusion.kind);
	}

	[Test]
	public void AfterForcedSettle_ExitEnterCombat_LatchCleared_NoCrossCombatLeak()
	{
		TripAtRoundBoundaryAndAssertSwallowedState();
		rig.CombatManager.isPlayingEffectAnimations = false;
		PumpRevealCards(rig.CombatManager);
		Assert.IsTrue(rig.CombatManager.combatFinished.value);

		// ExitCombat copies facts out BEFORE ResetState clears the latch. Object.Destroy logs in
		// Edit Mode — ignore those messages for the call only.
		LogAssert.ignoreFailingMessages = true;
		try
		{
			rig.CombatManager.ExitCombat();
		}
		finally
		{
			LogAssert.ignoreFailingMessages = false;
		}

		Assert.IsFalse(rig.Guard.ConclusionTripped, "ResetState must clear the conclusion latch");
		Assert.IsNull(rig.Guard.Conclusion);
		Assert.IsNotNull(rig.CombatManager.lastCombatConclusion, "the conclusion holder must survive ExitCombat");
		Assert.AreEqual(BudgetCapKind.Rounds, rig.CombatManager.lastCombatConclusion.kind);
		Assert.AreEqual(2, rig.CombatManager.roundsLastCombat, "roundNumRef advanced to round 2 at the boundary");
		Assert.AreEqual(1, rig.CombatManager.roundsLastCombat - 1, "reported completed rounds (roundsLastCombat - 1) = 1");
		Assert.AreEqual(1, rig.CombatManager.revealsLastCombat);
		Assert.AreEqual(42, rig.CombatManager.lastCombatSeed);
		BudgetCapConclusion cleared;
		Assert.IsFalse(rig.CombatManager.TryGetForcedConclusion(out cleared), "no latch after ExitCombat");

		rig.CombatManager.EnterCombat();
		Assert.IsFalse(rig.CombatManager.combatFinished.value);
		PumpRevealCards(rig.CombatManager);
		Assert.IsFalse(rig.CombatManager.combatFinished.value,
			"the cleared latch must not force-conclude the next combat");
		Assert.IsFalse(rig.Guard.ConclusionTripped);
	}

	[Test]
	public void CascadeWorkTrip_SettlesAsForcedDrawWithoutClick_WithoutHpLoss()
	{
		BuildCombat();
		var cm = rig.CombatManager;
		rig.Guard.maxRounds = 0;
		rig.Guard.maxTotalReveals = 0;

		int ownerHpBefore = rig.OwnerStatus.hp;
		int enemyHpBefore = rig.EnemyStatus.hp;

		rig.Guard.maxCascadeWorkUnitsPerCascade = 10;
		int allowed = rig.Guard.ConsumeCascadeWorkUpTo(11);

		Assert.AreEqual(0, allowed);
		Assert.IsTrue(rig.Guard.CascadeWorkTripped);
		Assert.IsTrue(rig.Guard.ConclusionTripped, "cascade work budget must latch ConclusionTripped");
		Assert.AreEqual(BudgetCapKind.CascadeWork, rig.Guard.Conclusion.kind);
		Assert.AreEqual("cascadeWork", rig.Guard.Conclusion.ForcedReason);
		Assert.IsFalse(cm.combatFinished.value, "latch-only: settle waits for animations to finish");

		cm.isPlayingEffectAnimations = false;
		PumpRevealCards(cm);

		Assert.IsTrue(cm.combatFinished.value, "settles on the next RevealCards tick without player input");
		BudgetCapConclusion conclusion;
		Assert.IsTrue(cm.TryGetForcedConclusion(out conclusion));
		Assert.AreEqual(BudgetCapKind.CascadeWork, conclusion.kind);
		Assert.AreEqual("cascadeWork", conclusion.ForcedReason);
		Assert.AreEqual(ownerHpBefore, rig.OwnerStatus.hp, "player HP must not change on CascadeWork forced draw");
		Assert.AreEqual(enemyHpBefore, rig.EnemyStatus.hp, "enemy HP must not change on CascadeWork forced draw");
		Assert.AreEqual(CombatOutcome.DrawForced,
			CombatOutcomeResolver.Resolve(rig.OwnerStatus.hp, rig.EnemyStatus.hp, conclusion.kind != BudgetCapKind.None));
	}
}
