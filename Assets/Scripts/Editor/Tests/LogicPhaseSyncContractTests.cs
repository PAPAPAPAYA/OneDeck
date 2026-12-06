using DefaultNamespace;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Deferred deck-reorder contract for the five executor paths (Bury/Stage/Exile/Delay/Destroy):
/// effects mutate the logical deck and capture animation requests, and physical card reordering
/// belongs exclusively to RecorderAnimationPlayer.ApplyAnimationResult in the animation phase.
/// The old escape hatch — visuals.SyncPhysicalCardsWithCombinedDeck() called in the logic phase —
/// advanced physicalCardsInDeck to the final order early, so ApplyAnimationResult for requests
/// captured earlier in the same chain (e.g. a consume effect's SlotInBatch) executed on a wrong
/// basis (Bury/Stage/Exile VISUAL-FIX blocks, June 2026; CardManipulationEffect fixed 2026-12-06).
/// The interface method has been removed: re-introducing a logic-phase sync is a compile error.
/// These tests pin the positive behavior — each path produces the correct logical end-state AND
/// captures the deferred reorder request — so removing the guard cannot pass silently.
/// </summary>
public class LogicPhaseSyncContractTests : HeadlessCombatTestFixture
{
	[Test]
	public void BurySelf_DeferredReorder_PositiveControls()
	{
		var filler = CreateCard(true, "Filler");
		var buryer = CreateCard(true, "Buryer");
		CombatManager.combinedDeckZone.Add(filler);
		CombatManager.combinedDeckZone.Add(buryer);

		var effect = CreateEffect<BuryEffect>(buryer);
		EffectChainManager.MakeANewEffectRecorder(buryer, effect.gameObject);
		effect.BurySelf();
		var recorder = EffectChainManager.currentEffectRecorder.GetComponent<EffectRecorder>();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreSame(buryer, CombatManager.combinedDeckZone[0], "BurySelf should move the buryer to index 0 (deck bottom)");
		Assert.AreEqual(2, recorder.animationRequests.Count, "Bury should capture PopUpBatch + MoveToBottomBatch");
		Assert.AreEqual(AnimationRequestType.PopUpBatch, recorder.animationRequests[0].type);
		Assert.AreEqual(AnimationRequestType.MoveToBottomBatch, recorder.animationRequests[1].type);
	}

	[Test]
	public void StageSelf_DeferredReorder_PositiveControls()
	{
		var stager = CreateCard(true, "Stager");
		var other = CreateCard(true, "Other");
		CombatManager.combinedDeckZone.Add(stager);
		CombatManager.combinedDeckZone.Add(other);

		var effect = CreateEffect<StageEffect>(stager);
		EffectChainManager.MakeANewEffectRecorder(stager, effect.gameObject);
		effect.StageSelf();
		var recorder = EffectChainManager.currentEffectRecorder.GetComponent<EffectRecorder>();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreSame(stager, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1], "StageSelf should move the stager to the deck top");
		Assert.AreEqual(1, recorder.animationRequests.Count, "Stage should capture one MoveToTopPopUpBatch");
		Assert.AreEqual(AnimationRequestType.MoveToTopPopUpBatch, recorder.animationRequests[0].type);
	}

	[Test]
	public void ExileSelf_DeferredReorder_PositiveControls()
	{
		var exiler = CreateCard(true, "Exiler");
		CombatManager.combinedDeckZone.Add(exiler);

		var effect = CreateEffect<ExileEffect>(exiler);
		EffectChainManager.MakeANewEffectRecorder(exiler, effect.gameObject);
		effect.ExileSelf();
		var recorder = EffectChainManager.currentEffectRecorder.GetComponent<EffectRecorder>();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(0, CombatManager.combinedDeckZone.Count, "ExileSelf should empty the deck");
		Assert.AreEqual(2, recorder.animationRequests.Count, "Exile should capture PopUp + Destroy");
		Assert.AreEqual(AnimationRequestType.PopUp, recorder.animationRequests[0].type);
		Assert.AreEqual(AnimationRequestType.Destroy, recorder.animationRequests[1].type);
		Assert.IsNotNull(recorder.animationRequests[1].onComplete, "Last Destroy should carry the UpdateAllPhysicalCardTargets onComplete");
	}

	[Test]
	public void DelayMyCards_DeferredReorder_PositiveControls()
	{
		var delayer = CreateCard(true, "Delayer");
		var victim = CreateCard(true, "Victim");
		CombatManager.combinedDeckZone.Add(delayer);
		CombatManager.combinedDeckZone.Add(victim);

		var effect = CreateEffect<CardManipulationEffect>(delayer);
		EffectChainManager.MakeANewEffectRecorder(delayer, effect.gameObject);
		effect.DelayMyCards(1);
		var recorder = EffectChainManager.currentEffectRecorder.GetComponent<EffectRecorder>();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreSame(victim, CombatManager.combinedDeckZone[0], "Delay should move the victim one slot toward the deck bottom (index 0)");
		Assert.AreEqual(1, recorder.animationRequests.Count, "Delay should capture one MoveToIndex");
		Assert.AreEqual(AnimationRequestType.MoveToIndex, recorder.animationRequests[0].type);
		Assert.AreEqual(0, recorder.animationRequests[0].targetIndex, "MoveToIndex should target the victim's new index 0");
	}

	[Test]
	public void DestroyMyMinions_DeferredReorder_PositiveControls()
	{
		var destroyer = CreateCard(true, "Destroyer");
		var minion = CreateMinion(true, "Minion");
		CombatManager.combinedDeckZone.Add(minion);
		CombatManager.combinedDeckZone.Add(destroyer);

		var effect = CreateEffect<CardManipulationEffect>(destroyer);
		EffectChainManager.MakeANewEffectRecorder(destroyer, effect.gameObject);
		effect.DestroyMyMinions(1);
		var recorder = EffectChainManager.currentEffectRecorder.GetComponent<EffectRecorder>();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, CombatManager.combinedDeckZone.Count, "Destroy should leave only the destroyer in the deck");
		Assert.AreSame(destroyer, CombatManager.combinedDeckZone[0], "The destroyer should remain");
		Assert.AreEqual(1, recorder.animationRequests.Count, "Destroy should capture one Destroy request");
		Assert.AreEqual(AnimationRequestType.Destroy, recorder.animationRequests[0].type);
		Assert.IsNotNull(recorder.animationRequests[0].onComplete, "Last Destroy should carry the UpdateAllPhysicalCardTargets onComplete");
	}
}
