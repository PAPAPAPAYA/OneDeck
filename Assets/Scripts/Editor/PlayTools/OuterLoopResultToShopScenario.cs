using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// Stages a fresh G1 run end from a live Shop visit so the real Result page and the
	/// Result -> Shop transition can be exercised without playing a combat.
	/// </summary>
	public static class OuterLoopResultToShopScenario
	{
		public static string LastSummary { get; private set; } = "";

		public static bool CanStage(out string reason)
		{
			if (!OuterLoopPlayFixtures.CanSeed(out reason)) return false;

			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
			if (phase == null)
			{
				reason = "PhaseManager is missing";
				return false;
			}
			if (phase.wins == null || phase.hearts == null || phase.heartMax == null || phase.sessionNum == null)
			{
				reason = "PhaseManager run refs are incomplete";
				return false;
			}
			if (phase.resultInfoDisplay == null)
			{
				reason = "PhaseManager.resultInfoDisplay is missing";
				return false;
			}
			if (DeckTester.me == null)
			{
				reason = "DeckTester.me is missing";
				return false;
			}
			if (DeckTester.me.autoSpace)
			{
				reason = "DeckTester.autoSpace is on; the Result page would advance automatically";
				return false;
			}
			if (ShopInputGate.Blocked)
			{
				reason = "ShopInputGate is blocked (close a card or the pause menu first)";
				return false;
			}
			if (PhaseTransitionDriver.IsTransitioning)
			{
				reason = "PhaseTransitionDriver is already transitioning";
				return false;
			}

			ShopManager shop = ShopManager.me;
			if (shop == null || shop.shopPoolRef == null)
			{
				reason = "ShopManager.shopPoolRef is missing";
				return false;
			}
			List<MetaCardRef> pool = MetaPoolProvider.Build(shop.shopPoolRef);
			if (pool == null || pool.Count == 0)
			{
				reason = "ShopManager.shopPoolRef has no Meta cards";
				return false;
			}

			reason = "";
			return true;
		}

		public static bool Stage()
		{
			string reason;
			if (!CanStage(out reason))
			{
				LastSummary = "unavailable - " + reason;
				Debug.LogWarning("[OUTERLOOP RESULT->SHOP] " + LastSummary);
				return false;
			}

			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
			ShopManager shop = ShopManager.me;
			try
			{
				OuterLoopPlayFixtures.EnsureSandbox();
				OuterLoopPlayFixtures.CaptureSceneInts(phase, shop);

				List<MetaCardRef> pool = MetaPoolProvider.Build(shop.shopPoolRef);
				if (pool == null || pool.Count == 0) throw new InvalidOperationException("Meta pool is empty");

				// A staged run must not leak a prior Result page, settlement or per-card stats session.
				MetaProgressStore.Replace(new MetaProgress());
				MetaProgressStore.PendingSettlement = null;
				if (CombatPerCardStatsTracker.Me != null) CombatPerCardStatsTracker.Me.BeginSession();

				// Capture the authored Shop page Y before moving the rig; Awake reads the rig position.
				PhaseTransitionDriver.EnsureCreated();
				PhaseTransitionDriver driver = PhaseTransitionDriver.Me;
				if (driver == null) throw new InvalidOperationException("PhaseTransitionDriver was not created");
				Transform rig = OuterLoopPlayReflection.GetField<Transform>(driver, "_rig");
				if (rig == null) throw new InvalidOperationException("PhaseTransitionDriver._rig is null");
				float combatPageY = PhaseTransitionDriver.CombatPageY;
				float shopPageY = PhaseTransitionDriver.ShopPageY;
				Vector3 rigPosition = rig.position;
				rigPosition.y = combatPageY;
				rig.position = rigPosition;
				OuterLoopPlayReflection.SetField(driver, "_lastShopY", shopPageY);

				if (phase.concludedRuns != null) phase.concludedRuns.value = 0;
				int battles = phase.BattlesForRun();
				int target = phase.WinTargetForRun();
				int wins = target;
				int losses = Math.Max(0, battles - wins);
				phase.sessionNum.value = Math.Max(0, battles - 1);
				phase.wins.value = wins;
				phase.hearts.value = Math.Max(0, phase.heartMax.value - losses);
				OuterLoopPlayReflection.SetField(phase, "_runLosses", losses);
				OuterLoopPlayReflection.SetField(phase, "_isRunEnded", true);
				OuterLoopPlayReflection.SetField(phase, "_endMessage", wins >= target ? "CONGRATS" : "RUN COMPLETE");
				OuterLoopPlayReflection.SetField(phase, "_resultText", "WIN");
				OuterLoopPlayReflection.SetField(phase, "_lastCombatOutcome", CombatOutcome.Win);
				phase.concludedRuns.value = 1;

				OuterLoopPlayReflection.Call(phase, "SettleOuterLoopRunEnd");
				MetaSettleSession pending = MetaProgressStore.PendingSettlement;
				// PendingSettlement stays persisted through every ClaimPick and only clears on settle Exit().
				if (pending == null) throw new InvalidOperationException("SettleOuterLoopRunEnd did not create a pending settlement");

				if (ShopUXManager.Instance != null) ShopUXManager.Instance.RestoreAllEnlargedCards();

				OuterLoopPlayReflection.Call(phase, "EnteringResultPhase");
				if (phase.currentGamePhaseRef == null || phase.currentGamePhaseRef.Value() != EnumStorage.GamePhase.Result)
					throw new InvalidOperationException("EnteringResultPhase did not switch to Result");

				ResultAdvanceButton advance = OuterLoopPlayReflection.GetField<ResultAdvanceButton>(phase, "_advanceButton");
				bool entryAnim = PhaseTransitionConfigSO.Me == null || PhaseTransitionConfigSO.Me.settleEntryXpAnim;
				LastSummary = "staged G1 Result (wins=" + wins + "/" + target + " battles=" + battles
					+ " losses=" + losses + " xp=" + pending.Xp.ToString("0.##") + " picks=" + pending.PicksGranted
					+ " entryXpAnim=" + (entryAnim ? "on" : "off")
					+ " advanceButton=" + (advance != null ? "built" : "missing") + ") - click the on-screen button after it arms";
				Debug.Log("[OUTERLOOP RESULT->SHOP] " + LastSummary);
				return true;
			}
			catch (Exception exception)
			{
				LastSummary = "stage failed - " + exception.Message;
				Debug.LogWarning("[OUTERLOOP RESULT->SHOP] " + exception);
				return false;
			}
		}
	}
}
