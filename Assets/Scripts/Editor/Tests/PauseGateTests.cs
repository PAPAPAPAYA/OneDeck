using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class PauseAnimationTrackerTests
{
	private GameObject _trackerObject;
	private AnimationStateTracker _tracker;
	private AnimationStateTracker _previousTracker;

	[SetUp]
	public void SetUp()
	{
		_previousTracker = AnimationStateTracker.me;
		GamePause.ResetForTests();
		_trackerObject = new GameObject("PauseGateTracker");
		_tracker = _trackerObject.AddComponent<AnimationStateTracker>();
		_tracker.timeoutSeconds = 999f;
	}

	[TearDown]
	public void TearDown()
	{
		if (_trackerObject != null) Object.DestroyImmediate(_trackerObject);
		AnimationStateTracker.me = _previousTracker;
		GamePause.ResetForTests();
	}

	private static void Tick(AnimationStateTracker tracker)
	{
		typeof(AnimationStateTracker)
			.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
			.Invoke(tracker, null);
	}

	[Test]
	public void QueuedEvents_WaitForUnpausedTickAndKeepOrder()
	{
		var calls = new List<int>();
		GamePause.Open();
		_tracker.TryExecute(() => calls.Add(1));
		_tracker.TryExecute(() => calls.Add(2));

		Tick(_tracker);
		Assert.AreEqual(0, calls.Count);

		GamePause.ResetForTests();
		Tick(_tracker);
		CollectionAssert.AreEqual(new[] { 1, 2 }, calls);
	}

	[Test]
	public void CompletingAnimationDuringPause_DoesNotFlushUntilResume()
	{
		int calls = 0;
		_tracker.RegisterAnimation();
		_tracker.TryExecute(() => calls++);
		GamePause.Open();

		_tracker.CompleteAnimation();
		Tick(_tracker);
		Assert.AreEqual(0, calls);
		Assert.AreEqual(0, _tracker.PendingAnimations);

		GamePause.ResetForTests();
		Tick(_tracker);
		Assert.AreEqual(1, calls);
	}
}

public class PauseCombatGateTests : HeadlessCombatTestFixture
{
	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		GamePause.ResetForTests();
	}

	[TearDown]
	public override void TearDown()
	{
		GamePause.ResetForTests();
		base.TearDown();
	}

	private static void InvokeUpdate(CombatManager combatManager)
	{
		typeof(CombatManager)
			.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
			.Invoke(combatManager, null);
	}

	[Test]
	public void Update_DoesNotStartGatherDeckListsWhilePaused()
	{
		CombatManager.currentCombatState = EnumStorage.CombatState.GatherDeckLists;
		CombatManager.combinedDeckZone.Add(CreateCard(true, "PauseSentinel"));
		GamePause.Open();

		Assert.DoesNotThrow(() => InvokeUpdate(CombatManager));

		Assert.AreEqual(1, CombatManager.combinedDeckZone.Count);
		Assert.AreEqual(EnumStorage.CombatState.GatherDeckLists, CombatManager.currentCombatState);
	}

	[Test]
	public void Update_AndRevealCore_DoNotAdvanceWhilePaused()
	{
		CombatManager.combinedDeckZone.Add(CreateMinion(true, "PauseTopCard"));
		CombatManager.currentCombatState = EnumStorage.CombatState.Reveal;
		GamePause.Open();

		Assert.DoesNotThrow(() => InvokeUpdate(CombatManager));
		var revealCore = typeof(CombatManager).GetMethod("RevealNextCardCore", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(revealCore);
		Assert.DoesNotThrow(() => revealCore.Invoke(CombatManager, new object[] { null }));

		Assert.AreEqual(1, CombatManager.combinedDeckZone.Count);
		Assert.IsNull(CombatManager.revealZone);
		Assert.AreEqual(0, CombatManager.cardsRevealedThisRound);
		Assert.AreEqual(0, CombatManager.totalCardsRevealed);
	}

	[Test]
	public void ShuffleCompletion_DefersTheWholeRoundBoundaryUntilUnpaused()
	{
		CombatManager.currentCombatState = EnumStorage.CombatState.Reveal;
		CombatManager.roundNumRef.value = 1;
		CombatManager.cardsRevealedThisRound = 3;
		GamePause.Open();

		CombatManager.OnStartCardShuffleAnimationComplete();

		Assert.AreEqual(3, CombatManager.cardsRevealedThisRound,
			"the round-end window must not open or reset anything while paused");

		GamePause.ResetForTests();
		Assert.DoesNotThrow(() => InvokeUpdate(CombatManager));

		Assert.AreEqual(0, CombatManager.cardsRevealedThisRound,
			"the deferred boundary executes as one step on the first unpaused tick");
	}
}
