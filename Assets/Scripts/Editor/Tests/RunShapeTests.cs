using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// P0 (plans/plan-outer-loop-uiux-2026-12-04.md 4): the run ends on the FIXED battle count of its
/// milestone tier - 4 / 7 / 10 battles at G0-3 / G4-7 / G8+ - not on hearts and not on the win
/// target. Hearts stay as bookkeeping only; the target is the graded-XP boundary (economy doc 6.3).
/// Update() is invoked directly because Edit Mode does not pump MonoBehaviour.Update.
/// </summary>
public class RunShapeTests : HeadlessCombatTestFixture
{
	private PhaseManager phaseManager;
	private IntSO hearts;
	private IntSO wins;
	private IntSO winCon;
	private IntSO sessionNum;
	private IntSO heartMax;
	private IntSO concludedRuns;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();

		typeof(CombatBudgetGuard)
			.GetProperty("Me", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			?.SetValue(null, null);

		RunRecorder.ResetForTests();
		ServerConfig.Active = null;
		StatsSnapshotUploader.Dirty = false;
		CombatCompletionGate.ResetForTests();
		TestWriteRead.CardWinRateTracker.Me = null;

		DeckTester.deckAHPs = new List<int>();
		DeckTester.deckBHPs = new List<int>();

		hearts = CreateScriptableObject<IntSO>();
		hearts.value = 3;
		heartMax = CreateScriptableObject<IntSO>();
		heartMax.value = 3;
		wins = CreateScriptableObject<IntSO>();
		wins.value = 0;
		winCon = CreateScriptableObject<IntSO>();
		winCon.value = 5;
		sessionNum = CreateScriptableObject<IntSO>();
		sessionNum.value = 0;
		concludedRuns = CreateScriptableObject<IntSO>();
		concludedRuns.value = 0;

		var phaseSo = CreateScriptableObject<GamePhaseSO>();
		phaseSo.currentGamePhase = EnumStorage.GamePhase.Combat;
		var finishedSo = CreateScriptableObject<BoolSO>();
		finishedSo.value = true;

		var pmObj = CreateGameObject("TestPhaseManagerRunShape");
		phaseManager = pmObj.AddComponent<PhaseManager>();
		phaseManager.currentGamePhaseRef = phaseSo;
		phaseManager.combatFinished = finishedSo;
		phaseManager.hearts = hearts;
		phaseManager.heartMax = heartMax;
		phaseManager.wins = wins;
		phaseManager.winCon = winCon;
		phaseManager.sessionNum = sessionNum;
		phaseManager.concludedRuns = concludedRuns;
		phaseManager.playerStatusRef = OwnerStatus;
		phaseManager.enemyStatusRef = EnemyStatus;
	}

	[TearDown]
	public override void TearDown()
	{
		CombatCompletionGate.ResetForTests();
		base.TearDown();
	}

	private void InvokeUpdate()
	{
		typeof(PhaseManager)
			.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(phaseManager, null);
	}

	private void ResolveWin()
	{
		OwnerStatus.hp = 5;
		EnemyStatus.hp = 0;
		InvokeUpdate();
	}

	private void ResolveLoss()
	{
		OwnerStatus.hp = 0;
		EnemyStatus.hp = 5;
		InvokeUpdate();
	}

	[Test]
	public void Run_DoesNotEndBeforeTheFixedBattleCount()
	{
		sessionNum.value = 2; // third of four battles at G0
		ResolveWin();
		Assert.IsFalse(phaseManager.IsRunEnded);
		Assert.AreEqual(0, concludedRuns.value);
	}

	[Test]
	public void Run_EndsOnTheFixedBattleCount_AndCountsTheRun()
	{
		sessionNum.value = 3; // fourth battle
		ResolveWin();
		Assert.IsTrue(phaseManager.IsRunEnded);
		Assert.AreEqual(1, concludedRuns.value, "the concluded-run counter feeds the next tier");
	}

	[Test]
	public void Hearts_NoLongerEndTheRun()
	{
		hearts.value = 1;
		sessionNum.value = 0;
		ResolveLoss();
		Assert.AreEqual(0, hearts.value, "bookkeeping still costs the heart");
		Assert.IsFalse(phaseManager.IsRunEnded, "hearts are parked as an end condition");
	}

	[Test]
	public void WinTarget_DoesNotEndTheRun()
	{
		wins.value = 1; // tier-1 target is 2: the win below reaches it
		sessionNum.value = 0;
		ResolveWin();
		Assert.AreEqual(2, wins.value);
		Assert.IsFalse(phaseManager.IsRunEnded);
	}

	[Test]
	public void TierLadder_UsesFour_Seven_TenBattles()
	{
		concludedRuns.value = 0;
		Assert.AreEqual(0, phaseManager.RunTier());
		Assert.AreEqual(4, phaseManager.BattlesForRun());
		Assert.AreEqual(2, phaseManager.WinTargetForRun());
		Assert.AreEqual(4, phaseManager.BattlesForCurrentRun());

		concludedRuns.value = 4;
		Assert.AreEqual(1, phaseManager.RunTier());
		Assert.AreEqual(7, phaseManager.BattlesForRun());
		Assert.AreEqual(4, phaseManager.WinTargetForRun());
		Assert.AreEqual(7, phaseManager.BattlesForCurrentRun());

		concludedRuns.value = 8;
		Assert.AreEqual(2, phaseManager.RunTier());
		Assert.AreEqual(10, phaseManager.BattlesForRun());
		Assert.AreEqual(6, phaseManager.WinTargetForRun());
		Assert.AreEqual(10, phaseManager.BattlesForCurrentRun());
	}

	[Test]
	public void BattlesForCurrentRun_KeepsTheEndedRunTier_AfterTheRunEnds()
	{
		concludedRuns.value = 3; // tier 0: 4 battles; the run that ends here crosses G4
		sessionNum.value = 3;
		ResolveWin();
		Assert.IsTrue(phaseManager.IsRunEnded);
		Assert.AreEqual(4, concludedRuns.value);
		Assert.AreEqual(7, phaseManager.BattlesForRun(), "the next run's tier has already advanced");
		Assert.AreEqual(4, phaseManager.BattlesForCurrentRun(), "the settle-mode HUD still shows the ended run's battle count");
	}
}
