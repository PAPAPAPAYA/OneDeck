using System.Collections.Generic;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// E2 (plan S1): the two predicates that guard the settle mode. They must stay identical in inputs -
/// a flagged-but-bypassed run-end that deferred the reset but never activated the mode would strand
/// ResetRun (12-09 review P1).
/// </summary>
public class ShopSettleModeTests
{
	[Test]
	public void Activation_NeedsFlagDriverAndAPendingSession()
	{
		Assert.IsTrue(ShopSettleMode.ShouldActivate(true, true, true));
		Assert.IsFalse(ShopSettleMode.ShouldActivate(false, true, true), "flag off -> no mode");
		Assert.IsFalse(ShopSettleMode.ShouldActivate(true, false, true), "bypass -> no mode");
		Assert.IsFalse(ShopSettleMode.ShouldActivate(true, true, false), "no granted picks -> no mode");
	}

	[Test]
	public void ResetDeferral_OnlyOnARunEnd_WithFlagAndDriver()
	{
		Assert.IsTrue(PhaseManager.ShouldDeferResetToSettleMode(true, true, true));
		Assert.IsFalse(PhaseManager.ShouldDeferResetToSettleMode(false, true, true), "mid-run battles keep the inline reset");
		Assert.IsFalse(PhaseManager.ShouldDeferResetToSettleMode(true, false, true), "flag off -> inline reset");
		Assert.IsFalse(PhaseManager.ShouldDeferResetToSettleMode(true, true, false), "bypass -> inline reset");
	}

	[Test]
	public void DeferralAndActivation_Agree_OnEveryInputCombination()
	{
		// Deferral adds `isRunEnded`; activation adds `hasPendingSession`. Whenever both are true the
		// two must agree, and a deferred reset implies the mode will run (flag + driver).
		foreach (bool flag in new[] { false, true })
		{
			foreach (bool driver in new[] { false, true })
			{
				bool defer = PhaseManager.ShouldDeferResetToSettleMode(true, flag, driver);
				bool activate = ShopSettleMode.ShouldActivate(flag, driver, true);
				Assert.AreEqual(defer, activate,
					"defer/activate must agree for flag=" + flag + " driver=" + driver);
			}
		}
	}

	// ---------------------------------------------------------------- E2b pack faces

	[Test]
	public void OfferLabel_ReadsTheDirectedKindName_AndTheFixedMarks()
	{
		Assert.AreEqual("复活苏醒", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindReviveAwaken }));
		Assert.AreEqual("信徒放逐", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindBelieverExile }));
		Assert.AreEqual("诅咒", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindCurse }));
		Assert.AreEqual("埋葬", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindGrave }));
		Assert.AreEqual("遗言", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindDeathRattle }));
		Assert.AreEqual("强化", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindEnhance }));
		Assert.AreEqual("强化反应", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindEnhanceReaction }));
		Assert.AreEqual("多次攻击", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindMultiAttack }));
		Assert.AreEqual("被动", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindPassive }));
		Assert.AreEqual("升级件", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = MetaRollService.KindUtility }));
		Assert.AreEqual("✦✦✦", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Gold }));
		Assert.AreEqual("随机", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Mixed }));
		Assert.AreEqual("升级", ShopSettleMode.OfferLabel(new MetaOffer { Kind = MetaOfferKind.Meta }));
	}

	[Test]
	public void PackDepth_CountsCardsForThePick_AndRosterIdsForTheUpgradePack()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			Assert.AreEqual(2, ShopSettleMode.PackDepth(new MetaOffer { Kind = MetaOfferKind.Mixed }, 1, cfg));
			Assert.AreEqual(2, ShopSettleMode.PackDepth(new MetaOffer { Kind = MetaOfferKind.Gold }, 5, cfg));
			Assert.AreEqual(3, ShopSettleMode.PackDepth(new MetaOffer { Kind = MetaOfferKind.Mixed }, 6, cfg));

			var meta = new MetaOffer { Kind = MetaOfferKind.Meta };
			meta.MetaIds.Add("hp");
			meta.MetaIds.Add("funds");
			Assert.AreEqual(2, ShopSettleMode.PackDepth(meta, 1, cfg));

			var lone = new MetaOffer { Kind = MetaOfferKind.Meta };
			lone.MetaIds.Add("refresh");
			Assert.AreEqual(1, ShopSettleMode.PackDepth(lone, 1, cfg), "a lone remainder degrades to a 1-card pack");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void CounterAndLv_TrackThisRunEndsGrant_NotTheCareerTotal()
	{
		Assert.AreEqual("卡包 <size=72%>3/4</size>", ShopSettleMode.HeaderCounterText(3, 4));
		var session = new MetaSettleSession { FirstPickIndex = 4 };
		Assert.AreEqual(3, ShopSettleMode.CompletedPicks(session), "nothing claimed yet: LV = banked picks");
		session.CurrentPick = 2;
		Assert.AreEqual(5, ShopSettleMode.CompletedPicks(session), "LV ticks up as each pick confirms");
	}

	[Test]
	public void CompletedPicks_IsClaimsOnlyOnAGraduatedSession()
	{
		var session = new MetaSettleSession { FirstPickIndex = 1 };
		for (int i = 0; i < 3; i++) session.Picks.Add(new MetaSettlePick());
		Assert.AreEqual(0, ShopSettleMode.CompletedPicks(session), "entry LV counts banked claims only before the first claim");
		session.CurrentPick = 1;
		Assert.AreEqual(1, ShopSettleMode.CompletedPicks(session));
		session.CurrentPick = 2;
		Assert.AreEqual(2, ShopSettleMode.CompletedPicks(session));
		session.CurrentPick = 3;
		Assert.AreEqual(3, ShopSettleMode.CompletedPicks(session));
	}

	[Test]
	public void EntryAnimationToggle_DefaultsOn_AndOffStillHasTheSameClaimsOnlyState()
	{
		var cfg = ScriptableObject.CreateInstance<PhaseTransitionConfigSO>();
		try
		{
			Assert.IsTrue(cfg.settleEntryXpAnim, "authored default");
			Assert.IsTrue(ShopSettleMode.EntryAnimationEnabled(cfg));
			Assert.IsTrue(ShopSettleMode.EntryAnimationEnabled(null), "a missing config keeps the default");
			cfg.settleEntryXpAnim = false;
			Assert.IsFalse(ShopSettleMode.EntryAnimationEnabled(cfg));

			var session = new MetaSettleSession { FirstPickIndex = 1 };
			session.Picks.Add(new MetaSettlePick());
			session.Picks.Add(new MetaSettlePick());
			Assert.AreEqual(0, ShopSettleMode.CompletedPicks(session),
				"the synchronous OFF path renders the same claims-only LV as the ON path after its intro");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void PackPanelShown_NeedsPicksAndSomethingToUnlock()
	{
		Assert.IsFalse(ShopSettleMode.PackPanelShown(0, true), "a 0-pack run-end has nothing to draw (R4)");
		Assert.IsFalse(ShopSettleMode.PackPanelShown(3, false), "an exhausted pool never shows the panel (R16)");
		Assert.IsFalse(ShopSettleMode.PackPanelShown(0, false));
		Assert.IsTrue(ShopSettleMode.PackPanelShown(3, true));
	}

	[Test]
	public void ForwardLabel_LastPickOrExhaustedPoolReadsStartNewRun_OtherwiseNextPack()
	{
		Assert.AreEqual("下一卡包", ShopSettleMode.ForwardLabel(true, true), "picks remain and something is left to unlock");
		Assert.AreEqual("开始新局", ShopSettleMode.ForwardLabel(false, true), "the last pick");
		Assert.AreEqual("开始新局", ShopSettleMode.ForwardLabel(true, false), "the pool ran dry mid-walk (R16)");
		Assert.AreEqual("开始新局", ShopSettleMode.ForwardLabel(false, false));
	}

	[Test]
	public void ContentTopY_IsLevelWithTheUpgradesPanelTop()
	{
		Assert.AreEqual(2.94f, ShopSettleMode.ContentTopY(-0.2f, 0.8f, 0.02f, 1.24f), 0.001f);
	}

	[Test]
	public void ColumnAndRowFit_KeepTheWideRowInsideTheLeftColumn()
	{
		Assert.AreEqual(4.67f, ShopSettleMode.ColumnHalfWidth(2.9f, 0.8f, 0.45f), 0.001f,
			"xOffset + face half width + side padding = the Shop/Deck panels' overhang");
		float inner = ShopSettleMode.ColumnHalfWidth(2.9f, 0.8f, 0.45f) * 2f - 2f * 0.45f;
		float face = 3.3f * 0.8f * 0.9f;

		ShopSettleMode.RowFit(3, inner, face, 2.9f, 0.3f, out float pitch3, out float scale3);
		Assert.AreEqual(2.9f, pitch3, 0.001f, "the early row keeps the base pitch");
		Assert.AreEqual(1f, scale3, 0.001f);

		ShopSettleMode.RowFit(4, inner, face, 2.9f, 0.3f, out float pitch4, out float scale4);
		Assert.Less(pitch4, 2.9f, "a G8+ row compresses instead of widening the panel (R12)");
		Assert.AreEqual(inner, 3f * pitch4 + face * scale4, 0.01f, "the fitted row spans exactly the inner width");
	}

	[Test]
	public void DeckPanelTop_BelowThePackPanel_OrUnderTheBarWhenHidden()
	{
		var layout = new ShopSettleMode.Layout();
		float shown = ShopSettleMode.DeckPanelTopFor(layout, true, 0.8f);
		Assert.AreEqual(-6.88f, shown, 0.01f, "deckGap below the label row and the shared bottomPadding");
		float hidden = ShopSettleMode.DeckPanelTopFor(layout, false, 0.8f);
		Assert.AreEqual(-1.35f, hidden, 0.01f, "hiddenDeckGap below the LV row bottom");
		Assert.Less(shown, hidden);
	}

	[Test]
	public void PackPanelBottom_LeavesOnlyTheSharedBottomPaddingBelowTheLabelRow()
	{
		var layout = new ShopSettleMode.Layout();
		float labelBottom = layout.labelRel - layout.labelHeight * 0.5f;
		foreach (float padding in new[] { 0.5f, 0.8f })
		{
			float bottom = ShopSettleMode.PackPanelBottomFor(layout, padding);
			Assert.AreEqual(labelBottom - padding, bottom, 0.0001f);
			Assert.AreEqual(bottom - layout.deckGap, ShopSettleMode.DeckPanelTopFor(layout, true, padding), 0.0001f,
				"卡组 follows the panel bottom for the same shared padding");
		}
	}

	[Test]
	public void SellLock_FollowsTheMode_AndNeverTouchesShelfCards()
	{
		Assert.IsFalse(ShopCardView.SellButtonDisabled(true, true, true), "shelf card during the mode: buy stays live");
		Assert.IsTrue(ShopCardView.SellButtonDisabled(false, true, true), "deck card during the mode: sell locked (R15)");
		Assert.IsFalse(ShopCardView.SellButtonDisabled(false, true, false), "deck card outside the mode: sell live");
		Assert.IsTrue(ShopCardView.SellButtonDisabled(true, false, false), "unaffordable shelf card: disabled as before");
		Assert.IsTrue(ShopCardView.SellButtonDisabled(false, false, true), "unaffordable deck card: disabled either way");
	}

	[Test]
	public void DeckBandCenterYForPanelTop_IsFitPanelsInverse()
	{
		float halfW = ShopSectionPanels.FaceHalfWidthFactor * 0.8f;
		float above = ShopSectionPanels.FaceAboveHalfHeightFactor * 0.8f;
		float below = ShopSectionPanels.FaceBelowHalfHeightFactor * 0.8f;
		foreach (float bandY in new[] { 0f, -1.55f, -7.66f })
		{
			// The top deck row sits at bandY (as the pinned band would); FitPanel derives the
			// panel top from it, so the inverse must land back on bandY.
			var centers = new List<Vector3>
			{
				new Vector3(-2.9f, bandY, 0f),
				new Vector3(0f, bandY, 0f),
				new Vector3(2.9f, bandY - 4.5f, 0f),
				new Vector3(-2.9f, bandY - 9f, 0f)
			};
			Bounds bounds = ShopSectionPanels.ComputeContentBounds(centers, halfW, above, below);
			float panelTop = bounds.max.y + 0.35f + 1.2f;
			float back = ShopUXManager.DeckBandCenterYForPanelTop(panelTop, 0.8f, 0.35f, 1.2f);
			Assert.AreEqual(bandY, back, 0.001f, "round trip through FitPanel's top edge");
		}
	}

	[Test]
	public void XpBar_FillsFromTheLastGrantedThresholdTowardTheNextOne()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			var p = new MetaProgress();
			Assert.AreEqual(0f, ShopSettleMode.XpBar01(p, cfg), 0.001f);
			p.careerXp = 0.5f;
			Assert.AreEqual(0.5f, ShopSettleMode.XpBar01(p, cfg), 0.001f, "Need(1) = 1");

			p.picksGranted = 2;
			p.careerXp = 2.5f; // CumNeed(2) = 2, Need(3) = 2
			Assert.AreEqual(0.25f, ShopSettleMode.XpBar01(p, cfg), 0.001f);

			p.careerXp = 9f;
			Assert.AreEqual(1f, ShopSettleMode.XpBar01(p, cfg), 0.001f, "clamped");

			foreach (float xp in new[] { 0f, 0.5f, 2f, 2.5f, 4f, 6.3f, 9f })
			{
				foreach (int picks in new[] { 0, 1, 2, 5 })
				{
					p.careerXp = xp;
					p.picksGranted = picks;
					Assert.AreEqual(ShopSettleMode.XpBar01(p, cfg),
						ShopSettleMode.XpBar01(xp, picks, cfg), 0.0001f,
						"the entry path paints the same fill as the at-rest path at xp=" + xp + " picks=" + picks);
				}
			}
			Assert.AreEqual(0f, ShopSettleMode.XpBar01(3f, 2, null), 0.0001f);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	// ---------------------------------------------------------------- settle entry XP animation

	[Test]
	public void XpEntryAnimPlan_LeftoverPositionIsOneMovingBeat_WithNoClaimOrHold()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			XpEntryAnimPlanResult plan = ShopSettleMode.XpEntryAnimPlan(1.2f, 1.6f, 1,
				cfg, 3.5f, 0.35f, 0.12f, 0f);
			Assert.AreEqual(1.2f, plan.fromXp, 0.0001f);
			Assert.AreEqual(1, plan.waypoints.Count);
			XpEntryAnimWaypoint wp = plan.waypoints[0];
			Assert.AreEqual(1.6f, wp.toXp, 0.0001f);
			Assert.IsFalse(wp.crossesThreshold);
			Assert.AreEqual(0, wp.packsAfter);
			Assert.AreEqual(0.35f, wp.moveDur, 0.0001f);
			Assert.AreEqual(0f, wp.holdSec, 0.0001f);
			Assert.AreEqual(1f, plan.popScale, 0.0001f);

			XpEntryAnimPlanResult atThreshold = ShopSettleMode.XpEntryAnimPlan(1.2f, 2f, 1,
				cfg, 3.5f, 0.35f, 0.12f, 0f);
			Assert.AreEqual(1, atThreshold.waypoints.Count, "landing exactly on a threshold adds no zero-length leftover");
			Assert.IsTrue(atThreshold.waypoints[0].crossesThreshold);
			Assert.AreEqual(1, atThreshold.waypoints[0].packsAfter);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void XpEntryAnimPlan_MultiPickRisesThresholdByThreshold_ThenOneLeftover()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			// Default slope .5: CumNeed(1..4) = 1, 2, 4, 6. Ending at 6.5 grants four picks and leaves 0.5.
			XpEntryAnimPlanResult plan = ShopSettleMode.XpEntryAnimPlan(0.2f, 6.5f, 0,
				cfg, 3.5f, 0.35f, 0.12f, 0.23f);
			Assert.AreEqual(5, plan.waypoints.Count);
			float[] expectedXp = { 1f, 2f, 4f, 6f, 6.5f };
			for (int i = 0; i < expectedXp.Length; i++)
			{
				XpEntryAnimWaypoint wp = plan.waypoints[i];
				Assert.AreEqual(expectedXp[i], wp.toXp, 0.0001f);
				Assert.AreEqual(i < 4, wp.crossesThreshold);
				Assert.AreEqual(i < 4 ? i + 1 : 4, wp.packsAfter);
				Assert.AreEqual(0.35f, wp.moveDur, 0.0001f, "natural cadence while the budget fits");
				Assert.AreEqual(i < 4 ? 0.12f : 0f, wp.holdSec, 0.0001f);
			}
			Assert.AreEqual(1f, plan.popScale, 0.0001f);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void XpEntryAnimPlan_CompressesMovesAndHoldsIntoTheWholeBudget()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			const float budget = 1f;
			const float naturalMove = 0.35f;
			const float naturalHold = 0.12f;
			const float popIn = 0.3f;
			float finalXp = MetaRollService.CumNeed(40, cfg);
			XpEntryAnimPlanResult plan = ShopSettleMode.XpEntryAnimPlan(0f, finalXp, 0,
				cfg, budget, naturalMove, naturalHold, popIn);
			Assert.AreEqual(40, plan.waypoints.Count);
			float total = popIn * plan.popScale;
			for (int i = 0; i < plan.waypoints.Count; i++)
			{
				XpEntryAnimWaypoint wp = plan.waypoints[i];
				Assert.IsTrue(wp.crossesThreshold);
				Assert.AreEqual(i + 1, wp.packsAfter);
				Assert.AreEqual(plan.waypoints[0].moveDur, wp.moveDur, 0.00001f);
				Assert.AreEqual(plan.waypoints[0].holdSec, wp.holdSec, 0.00001f);
				Assert.Less(wp.moveDur, naturalMove);
				Assert.Less(wp.holdSec, naturalHold);
				total += wp.moveDur + wp.holdSec;
			}
			Assert.AreEqual(1f, plan.popScale, 0.0001f, "the pop-in still fits, so only the bars compress");
			Assert.AreEqual(budget, total, 0.001f, "compressed beats still spend exactly the budget");
			Assert.AreEqual(naturalMove / naturalHold, plan.waypoints[0].moveDur / plan.waypoints[0].holdSec, 0.001f,
				"move and hold compress by the same factor");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void XpEntryAnimPlan_SkipsTheBarsWhenPopInAloneExceedsTheBudget()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			const float budget = 1f;
			const float popIn = 2.5f;
			XpEntryAnimPlanResult plan = ShopSettleMode.XpEntryAnimPlan(0.2f, 2.2f, 0,
				cfg, budget, 0.35f, 0.12f, popIn);
			Assert.AreEqual(3, plan.waypoints.Count, "thresholds and the leftover still exist so every claim is counted");
			Assert.AreEqual(budget / popIn, plan.popScale, 0.0001f);
			float total = popIn * plan.popScale;
			foreach (XpEntryAnimWaypoint wp in plan.waypoints)
			{
				Assert.AreEqual(0f, wp.moveDur, 0.0001f);
				Assert.AreEqual(0f, wp.holdSec, 0.0001f);
				total += wp.moveDur + wp.holdSec;
			}
			Assert.IsTrue(plan.waypoints[0].crossesThreshold);
			Assert.IsTrue(plan.waypoints[1].crossesThreshold);
			Assert.IsFalse(plan.waypoints[2].crossesThreshold);
			Assert.LessOrEqual(total, budget + 0.0001f);
			Assert.AreEqual(budget, total, 0.0001f);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void XpEntryAnimPlan_ClampsOnlyTheStart_AndThresholdCountMatchesPicksCrossed()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			// With two banked picks the current segment is [CumNeed(2), CumNeed(3)] = [2, 4].
			Assert.AreEqual(2f, ShopSettleMode.XpEntryAnimPlan(0f, 2.5f, 2, cfg, 3.5f, 0.35f, 0.12f, 0f).fromXp,
				0.0001f, "drift below the segment starts full at its lower threshold");
			Assert.AreEqual(2.5f, ShopSettleMode.XpEntryAnimPlan(2.5f, 2.8f, 2, cfg, 3.5f, 0.35f, 0.12f, 0f).fromXp,
				0.0001f, "a mid-segment start is left where it is");
			Assert.AreEqual(4f, ShopSettleMode.XpEntryAnimPlan(9f, 9f, 2, cfg, 3.5f, 0.35f, 0.12f, 0f).fromXp,
				0.0001f, "drift into the next segment clamps to its upper bound");

			for (int prePicks = 0; prePicks <= 4; prePicks++)
			{
				for (int step = 0; step <= 80; step++)
				{
					float finalXp = Mathf.Max(MetaRollService.CumNeed(prePicks, cfg), step * 0.25f);
					int expected = MetaRollService.PicksCrossed(finalXp, prePicks, cfg);
					XpEntryAnimPlanResult plan = ShopSettleMode.XpEntryAnimPlan(
						MetaRollService.CumNeed(prePicks, cfg), finalXp, prePicks,
						cfg, 3.5f, 0.35f, 0.12f, 0f);
					int actual = 0;
					foreach (XpEntryAnimWaypoint wp in plan.waypoints) if (wp.crossesThreshold) actual++;
					Assert.AreEqual(expected, actual,
						"threshold beats must match PicksCrossed at prePicks=" + prePicks + " finalXp=" + finalXp);
				}
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void SpreadSlotX_CentersTheRowOnTheCapturedCamera()
	{
		const float centerX = 3.4f;
		const float pitch = 2.9f;
		Assert.AreEqual(centerX, ShopSettleMode.SpreadSlotX(0, 1, centerX, pitch), 0.0001f,
			"a single card sits on the captured camera centre");
		Assert.AreEqual(centerX - pitch * 0.5f, ShopSettleMode.SpreadSlotX(0, 2, centerX, pitch), 0.0001f,
			"two cards straddle the centre");
		Assert.AreEqual(centerX + pitch * 0.5f, ShopSettleMode.SpreadSlotX(1, 2, centerX, pitch), 0.0001f,
			"two cards straddle the centre");
		Assert.AreEqual(centerX, ShopSettleMode.SpreadSlotX(1, 3, centerX, pitch), 0.0001f,
			"an odd row centres its middle card");
		Assert.AreEqual(pitch,
			ShopSettleMode.SpreadSlotX(2, 3, centerX, pitch) - ShopSettleMode.SpreadSlotX(1, 3, centerX, pitch),
			0.0001f, "every pair uses the fixed spread pitch");
		Assert.AreEqual(centerX - pitch, ShopSettleMode.SpreadSlotX(0, 3, centerX, pitch), 0.0001f);
	}

	[Test]
	public void DimRect_CoversTheLiveViewport_AtRestScrolledAndWideAspect()
	{
		Rect rest = ShopSettleMode.DimRect(Vector3.zero, 6.06f, 16f / 9f);
		Assert.AreEqual(0f, rest.center.x, 0.0001f);
		Assert.AreEqual(0f, rest.center.y, 0.0001f);
		Assert.AreEqual(2f * 6.06f * 16f / 9f, rest.width, 0.001f, "width = 2 * ortho * aspect");
		Assert.AreEqual(12.12f, rest.height, 0.001f, "height = 2 * ortho");
		Assert.AreEqual(-6.06f, rest.yMin, 0.001f);
		Assert.AreEqual(6.06f, rest.yMax, 0.001f);

		Vector3 scrolledCentre = new Vector3(2.4f, -3.7f, 0f);
		Rect scrolled = ShopSettleMode.DimRect(scrolledCentre, 6.06f, 16f / 9f);
		Assert.AreEqual(scrolledCentre.x, scrolled.center.x, 0.0001f, "the quad follows the scrolled camera x");
		Assert.AreEqual(scrolledCentre.y, scrolled.center.y, 0.0001f, "the quad follows the scrolled camera y");
		Assert.AreEqual(rest.width, scrolled.width, 0.001f);
		Assert.AreEqual(rest.height, scrolled.height, 0.001f);
		Assert.Less(scrolled.yMin, rest.yMin, "the scrolled-in area stays covered");

		Rect wide = ShopSettleMode.DimRect(scrolledCentre, 6.06f, 21f / 9f);
		Assert.AreEqual(2f * 6.06f * 21f / 9f, wide.width, 0.001f, "a wider aspect widens the quad");
		Assert.AreEqual(wide.width, wide.height * 21f / 9f, 0.001f);
		Assert.Less(wide.xMin, scrolled.xMin, "the full wider viewport is covered");
		Assert.AreEqual(scrolled.yMin, wide.yMin, 0.001f, "aspect does not change the vertical bounds");
	}
}
