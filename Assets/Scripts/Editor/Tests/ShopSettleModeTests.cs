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
	public void CompletedPicks_CountsGrantedPicksOnAGraduatedSession()
	{
		var session = new MetaSettleSession { FirstPickIndex = 1 };
		for (int i = 0; i < 3; i++) session.Picks.Add(new MetaSettlePick());
		Assert.AreEqual(0, ShopSettleMode.CompletedPicks(session), "the walk itself counts claims only");
		Assert.AreEqual(3, ShopSettleMode.CompletedPicks(session, true), "a graduated run-end's LV counts its grants (R16)");
		session.CurrentPick = 2;
		Assert.AreEqual(2, ShopSettleMode.CompletedPicks(session));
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
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}
}
