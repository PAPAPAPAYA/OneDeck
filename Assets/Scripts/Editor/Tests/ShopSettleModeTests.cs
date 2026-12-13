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
		Assert.AreEqual("3/", ShopSettleMode.CounterUsedText(3));
		var session = new MetaSettleSession { FirstPickIndex = 4 };
		Assert.AreEqual(3, ShopSettleMode.CompletedPicks(session), "nothing claimed yet: LV = banked picks");
		session.CurrentPick = 2;
		Assert.AreEqual(5, ShopSettleMode.CompletedPicks(session), "LV ticks up as each pick confirms");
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

	[Test]
	public void PanelWidth_GrowsWithTheWideRow()
	{
		float narrow = ShopSettleMode.PanelWidthFor(3, 2.244f, 2.9f, 0.6f);
		float wide = ShopSettleMode.PanelWidthFor(5, 2.244f, 2.9f, 0.6f);
		Assert.AreEqual(9.4f, narrow, 0.001f, "the early row keeps the minimum width");
		Assert.AreEqual(15.044f, wide, 0.01f, "four gaps + pack + padding for the run-10 first row");
	}
}
