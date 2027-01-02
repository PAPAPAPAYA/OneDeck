using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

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
		lone.MetaIds.Add("sreroll");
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
		Assert.AreEqual("卡包", ShopSettleMode.PackHeaderTitle);
		Assert.AreEqual("03/", ShopSectionPanels.FormatCounterUsed(3));
		Assert.AreEqual("04", ShopSectionPanels.FormatCounterTotal(4));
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
	public void ContentTopY_IsTheShopPanelAnchor()
	{
		Assert.AreEqual(2.94f, ShopSettleMode.ContentTopY(-0.2f, 0.8f, 0.02f, 1.24f), 0.001f);
	}

	[Test]
	public void PackGrid_WrapsAtThreeColumnsWithoutShrinkingCards()
	{
		Assert.AreEqual(4.67f, ShopSettleMode.ColumnHalfWidth(2.9f, 0.8f, 0.45f), 0.001f,
			"xOffset + face half width + side padding = the Shop/Deck panels' overhang");
		Assert.AreEqual(0, ShopSettleMode.PackGridRowCount(0, 3));
		Assert.AreEqual(1, ShopSettleMode.PackGridRowCount(1, 3));
		Assert.AreEqual(1, ShopSettleMode.PackGridRowCount(3, 3));
		Assert.AreEqual(2, ShopSettleMode.PackGridRowCount(4, 3));
		Assert.AreEqual(2, ShopSettleMode.PackGridRowCount(5, 3));
		Assert.AreEqual(3, ShopSettleMode.PackGridRowCount(5, 2), "columns follow objPerRow");
		Assert.AreEqual(2, ShopSettleMode.PackGridRowCount(4, 2), "four packs fill two rows of two");

		for (int i = 0; i < 3; i++)
		{
			Vector2 firstRow = ShopSettleMode.PackSlotOffset(i, 3, 2.9f, 4.5f);
			Assert.AreEqual(-2.9f + i * 2.9f, firstRow.x, 0.0001f);
			Assert.AreEqual(0f, firstRow.y, 0.0001f);
		}
		Vector2 fourth = ShopSettleMode.PackSlotOffset(3, 3, 2.9f, 4.5f);
		Vector2 fifth = ShopSettleMode.PackSlotOffset(4, 3, 2.9f, 4.5f);
		Assert.AreEqual(-2.9f, fourth.x, 0.0001f, "row two starts at the first panel column");
		Assert.AreEqual(-4.5f, fourth.y, 0.0001f, "row two drops by the panel yOffset");
		Assert.AreEqual(0f, fifth.x, 0.0001f, "the partial row keeps grid columns instead of centering");
		Assert.AreEqual(-4.5f, fifth.y, 0.0001f);
	}

	[Test]
	public void DeckPanelTop_BelowThePackPanel_OrUnderTheBarWhenHidden()
	{
		var layout = new ShopSettleMode.Layout();
		float shown = ShopSettleMode.DeckPanelTopFor(layout, true, 0.8f, 0.35f, 1.2f, 0.8f);
		Assert.AreEqual(-7.69f, shown, 0.0001f, "deckGap below the FitPanel bottom (lowest card face - bottomPadding)");
		float hidden = ShopSettleMode.DeckPanelTopFor(layout, false, 0.8f, 0.35f, 1.2f, 0.8f);
		Assert.AreEqual(-1.35f, hidden, 0.01f, "hiddenDeckGap below the LV row bottom");
		Assert.Less(shown, hidden);
	}

	[Test]
	public void DeckPanelTop_FollowsWrappedPackRows()
	{
		var layout = new ShopSettleMode.Layout();
		float oneRowBottom = ShopSettleMode.PackPanelBottomFor(layout, 0.8f, 0.35f, 1.2f, 0.8f, 1, 4.5f);
		float twoRowBottom = ShopSettleMode.PackPanelBottomFor(layout, 0.8f, 0.35f, 1.2f, 0.8f, 2, 4.5f);
		Assert.AreEqual(oneRowBottom - 4.5f, twoRowBottom, 0.0001f);
		Assert.AreEqual(twoRowBottom - layout.deckGap,
			ShopSettleMode.DeckPanelTopFor(layout, true, 0.8f, 0.35f, 1.2f, 0.8f, 2, 4.5f), 0.0001f,
			"4/5 packs push 卡组 below the second label row");
		Assert.AreEqual(-12.19f, ShopSettleMode.DeckPanelTopFor(layout, true, 0.8f, 0.35f, 1.2f, 0.8f, 2, 4.5f), 0.0001f);
	}

	[Test]
	public void PackFaces_StartBelowTheHeaderBand_AtAuthoredSize()
	{
		var layout = new ShopSettleMode.Layout();
		const float faceScale = 0.8f, topPad = 0.35f, headerH = 1.2f, bottomPad = 0.5f;
		float headerBandBottom = ShopSettleMode.HeaderBandBottomFor(layout, topPad, headerH);
		float row0Y = ShopSettleMode.PackFirstRowCenterYFor(layout, faceScale, topPad, headerH);
		float packTop = ShopSettleMode.PackTopFor(layout, faceScale, topPad, headerH);
		Assert.Less(packTop, headerBandBottom, "the first pack row must clear the 卡包 header band");
		Assert.Greater(headerBandBottom - packTop, 0.05f, "leave visible breathing room under the title");

		float packBottom = row0Y - ShopSettleMode.PackHalfHeightFor(layout, faceScale);
		float labelY = ShopSettleMode.PackLabelCenterYFor(layout, faceScale, topPad, headerH, bottomPad);
		float labelTop = labelY + layout.labelHeight * 0.5f;
		float panelBottom = ShopSettleMode.PackPanelBottomFor(layout, faceScale, topPad, headerH, bottomPad);
		Assert.Less(labelTop, packBottom, "pack labels stay below the pack faces");
		Assert.Greater(labelY - layout.labelHeight * 0.5f, panelBottom, "pack labels stay above the panel bottom");
	}

	[Test]
	public void UpgradesPanelTop_MatchesPackPanelWhenShown_ElseDeckPanel()
	{
		var layout = new ShopSettleMode.Layout();
		float shown = ShopSettleMode.UpgradesPanelTopFor(layout, true);
		float hidden = ShopSettleMode.UpgradesPanelTopFor(layout, false);
		Assert.AreEqual(-layout.lvRowHeight - layout.panelTopGap, shown, 0.0001f);
		Assert.AreEqual(ShopSettleMode.DeckPanelTopFor(layout, false, 0.8f, 0.35f, 1.2f, 0.8f), hidden, 0.0001f);
		Assert.Greater(shown, hidden, "shown packs put the Upgrades top above the hidden-packs deck-aligned top");
	}

	[Test]
	public void UtilityPanelOriginForTop_PinsTheUpgradesPanelTopToTheLeftStack()
	{
		Vector3 authored = new Vector3(2f, -0.2f, 0f);
		Vector3 shown = ShopUXManager.UtilityPanelOriginForTop(authored, 1.85f, 0.8f, 0.02f, 1.24f);
		Assert.AreEqual(2f, shown.x, 0.0001f);
		Assert.AreEqual(-1.29f, shown.y, 0.0001f, "the panel top lands on the pack panel top");
		Assert.AreEqual(0f, shown.z, 0.0001f);
		Vector3 hidden = ShopUXManager.UtilityPanelOriginForTop(authored, 1.59f, 0.8f, 0.02f, 1.24f);
		Assert.AreEqual(-1.55f, hidden.y, 0.0001f, "hidden packs align with the deck panel");
	}

	[Test]
	public void PackPanelBottom_LeavesOnlyTheSharedBottomPaddingBelowTheLowestCardFace()
	{
		var layout = new ShopSettleMode.Layout();
		float row0Y = ShopSettleMode.PackFirstRowCenterYFor(layout, 0.8f, 0.35f, 1.2f);
		float lowestCardBottom = row0Y - ShopSectionPanels.FaceBelowHalfHeightFactor * 0.8f;
		foreach (float padding in new[] { 0.5f, 0.8f })
		{
			float bottom = ShopSettleMode.PackPanelBottomFor(layout, 0.8f, 0.35f, 1.2f, padding);
			Assert.AreEqual(lowestCardBottom - padding, bottom, 0.0001f);
			Assert.AreEqual(bottom - layout.deckGap,
				ShopSettleMode.DeckPanelTopFor(layout, true, 0.8f, 0.35f, 1.2f, padding), 0.0001f,
				"卡组 follows the panel bottom for the same shared padding");
		}
	}

	[Test]
	public void PackHeaderAndCounter_PickWalk_MatchesFitPanelStyleAndAnchors()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanelGo);
			Transform stage = GetPrivateField<Transform>(mode, "_stage");
			packPanelGo.transform.SetParent(stage, false);

			TextMeshPro header = NewBareTmp(stage, "Header");
			TextMeshPro used = NewBareTmp(stage, "HeaderCounterUsed");
			TextMeshPro total = NewBareTmp(stage, "HeaderCounterTotal");
			SetPrivateField(mode, "_header", header);
			TrySetFieldIfPresent(mode, "_headerCounterUsed", used);
			TrySetFieldIfPresent(mode, "_headerCounterTotal", total);
			MetaSettleSession session = NewSession(3, 0);
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");

			var panelsTuning = new ShopUXManager.PanelsTuning();
			SpriteRenderer packPanel = packPanelGo.GetComponent<SpriteRenderer>();
			Assert.IsTrue(packPanel.gameObject.activeSelf, "3-pick session at CurrentPick=0 must render PickWalk");

			FieldInfo usedField = typeof(ShopSettleMode).GetField("_headerCounterUsed", BindingFlags.Instance | BindingFlags.NonPublic);
			FieldInfo totalField = typeof(ShopSettleMode).GetField("_headerCounterTotal", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.IsNotNull(usedField, "ShopSettleMode needs a separate _headerCounterUsed label like ShopSectionPanels");
			Assert.IsNotNull(totalField, "ShopSettleMode needs a separate _headerCounterTotal label like ShopSectionPanels");
			used = (TextMeshPro)usedField.GetValue(mode);
			total = (TextMeshPro)totalField.GetValue(mode);
			Assert.IsNotNull(used);
			Assert.IsNotNull(total);

			Assert.IsTrue(header.gameObject.activeSelf, "title stays visible in PickWalk");
			Assert.AreEqual("卡包", header.text, "title holds only 卡包, not the counter text");
			Assert.IsTrue(used.gameObject.activeSelf);
			Assert.IsTrue(total.gameObject.activeSelf);
			Assert.AreEqual(ShopSectionPanels.FormatCounterUsed(1), used.text);
			Assert.AreEqual(ShopSectionPanels.FormatCounterTotal(3), total.text);

			Assert.AreEqual(panelsTuning.headerFontSize, header.fontSize, 0.0001f);
			Assert.AreEqual(panelsTuning.counterUsedFontSize, used.fontSize, 0.0001f);
			Assert.AreEqual(panelsTuning.counterTotalFontSize, total.fontSize, 0.0001f);
			Assert.AreEqual(FontStyles.Normal, header.fontStyle, "ux == null -> fontBold false -> FontStyles.Normal");
			Assert.AreEqual(FontStyles.Normal, used.fontStyle);
			Assert.AreEqual(FontStyles.Normal, total.fontStyle);
			Assert.AreEqual(TextAlignmentOptions.Left, header.alignment);
			Assert.AreEqual(TextAlignmentOptions.Right, used.alignment, "counter used is Right-aligned like deck/upgrades counters");
			Assert.AreEqual(TextAlignmentOptions.Right, total.alignment, "counter total is Right-aligned like deck/upgrades counters");
			Assert.AreEqual(new Vector2(0f, 0.5f), header.rectTransform.pivot);
			Assert.AreEqual(new Vector2(1f, 0.5f), used.rectTransform.pivot);
			Assert.AreEqual(new Vector2(1f, 0.5f), total.rectTransform.pivot);
			AssertColorEquals(GameColorPalette.TooltipTextColor, header.color);
			AssertColorEquals(GameColorPalette.TooltipTextColor, used.color);
			AssertColorEquals(GameColorPalette.TooltipTextColor, total.color);

			float faceScale = 0.8f;
			Vector3 headerExpected, usedExpected, totalExpected;
			ComputeExpectedFitPanelHeaderPositions(mode.layout, panelsTuning, faceScale,
				out headerExpected, out usedExpected, out totalExpected);
			AssertLocalXY(header.transform, headerExpected, "header");
			AssertLocalXY(used.transform, usedExpected, "counterUsed");
			AssertLocalXY(total.transform, totalExpected, "counterTotal");

			float packZ = packPanel.transform.localPosition.z;
			Assert.Less(header.transform.localPosition.z, packZ, "header renders in front of the pack panel");
			Assert.Less(header.transform.localPosition.z, -0.3f, "header renders in front of pack faces (PackZ = -0.3)");
		}
	}

	[Test]
	public void SettleRerollButton_GatedByObtainedG5_ShowsAndDisablesAfterReroll_AndClearsCounterText()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanelGo);
			Transform stage = GetPrivateField<Transform>(mode, "_stage");
			packPanelGo.transform.SetParent(stage, false);

			SetPrivateField(mode, "_header", NewBareTmp(stage, "Header"));
			TrySetFieldIfPresent(mode, "_headerCounterUsed", NewBareTmp(stage, "HeaderCounterUsed"));
			TrySetFieldIfPresent(mode, "_headerCounterTotal", NewBareTmp(stage, "HeaderCounterTotal"));
			MetaSettleSession session = NewSession(3, 0);
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");
			Assert.IsNull(stage.Find("SettleRerollButton"), "without obtained G5 no reroll button is created");

			MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
			InvokePrivate(mode, "RenderPick");

			PhysButton button = GetPrivateField<PhysButton>(mode, "_settleRerollButton");
			Assert.IsNotNull(button, "obtained G5 creates the world button");
			Assert.IsTrue(button.gameObject.activeSelf);
			Assert.AreEqual("重掷 x1", button.label.text);
			Assert.IsFalse(button.IsDisabled);

			var usedField = typeof(ShopSettleMode).GetField("_headerCounterUsed", BindingFlags.Instance | BindingFlags.NonPublic);
			var used = (TextMeshPro)usedField.GetValue(mode);
			used.ForceMeshUpdate();
			float counterLeftX = used.transform.localPosition.x - Mathf.Max(used.renderedWidth, 0.5f);
			Vector3 btnPos = button.transform.localPosition;
			var scaleField = typeof(ShopSettleMode).GetField("_settleRerollFaceSize", BindingFlags.Instance | BindingFlags.NonPublic);
			Vector2 faceSize = (Vector2)scaleField.GetValue(mode);
			float halfWidth = faceSize.x * 0.5f;
			Assert.LessOrEqual(btnPos.x + halfWidth, counterLeftX - 0.19f, "button sits strictly left of counter used text");

			Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, MetaProgressStore.Current, MetaPoolProvider.Build(box.RewardPool), box.Cfg, new System.Random(77)));
			InvokePrivate<object>(mode, "RefreshSettleRerollButton", true, true);
			Assert.AreEqual("重掷 x0", button.label.text);
			Assert.IsTrue(button.IsDisabled, "used settle reroll disables the button");
			Assert.AreEqual(0, session.CurrentPick, "reroll via UI path leaves CurrentPick unchanged");

			InvokePrivate<object>(mode, "RefreshSettleRerollButton", false, false);
			Assert.IsFalse(button.gameObject.activeSelf, "hiding the pack panel also hides the button");
		}
	}

	[Test]
	public void SettleRerollButton_PrefabLabel_InheritsShopPrefabStyle()
	{
		using (var box = new SettleEditModeSandbox())
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ShopHud/RerollButton.prefab");
			Assert.IsNotNull(prefab, "RerollButton.prefab must load for the prefab-path style test");

			var uxGo = new GameObject("SettleRerollPrefabPathUx");
			try
			{
				ShopUXManager ux = uxGo.AddComponent<ShopUXManager>();
				ux.rerollButtonPrefab = prefab;
				// Headless sandbox defaults ShopUXManager.Instance to null (legacy fallback branch);
				// injecting a wired instance forces EnsureSettleRerollButton down the authored-prefab
				// branch so the label style assertions below bind the production path.
				ShopUXManager.Instance = ux;

				ShopSettleMode mode = box.CreateMode(out GameObject packPanelGo);
				Transform stage = GetPrivateField<Transform>(mode, "_stage");
				packPanelGo.transform.SetParent(stage, false);

				SetPrivateField(mode, "_header", NewBareTmp(stage, "Header"));
				TrySetFieldIfPresent(mode, "_headerCounterUsed", NewBareTmp(stage, "HeaderCounterUsed"));
				TrySetFieldIfPresent(mode, "_headerCounterTotal", NewBareTmp(stage, "HeaderCounterTotal"));
				MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
				MetaSettleSession session = NewSession(3, 0);
				SetPrivateField(mode, "_session", session);

				InvokePrivate(mode, "RenderPick");
				PhysButton button = GetPrivateField<PhysButton>(mode, "_settleRerollButton");
				Assert.IsNotNull(button, "prefab path creates the world button");
				Assert.IsTrue(button.gameObject.activeSelf);

				TMP_Text label = button.label;
				Assert.IsNotNull(label, "prefab instance carries the TMP label");
				Assert.AreEqual("重掷 x1", label.text, "compact label, no space between x and the count");
				Assert.IsFalse(label.enableAutoSizing, "prefab label keeps auto-sizing off");
				Assert.AreEqual(5f, label.fontSize, 0.01f, "label inherits the prefab's fixed fontSize 5");
				Assert.LessOrEqual(Vector2.Distance(label.rectTransform.sizeDelta, new Vector2(1.55f, 0.52f)), 0.01f,
					"label rect inherits the prefab's 1.55x0.52 instead of a runtime override");
				Assert.AreEqual(TextAlignmentOptions.Midline, label.alignment,
					"Horizontal Center + Vertical Geometry, matching the shop reroll label");

				Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, MetaProgressStore.Current,
					MetaPoolProvider.Build(box.RewardPool), box.Cfg, new System.Random(91)));
				InvokePrivate<object>(mode, "RefreshSettleRerollButton", true, true);
				Assert.AreEqual("重掷 x0", label.text, "used reroll flips the label to the compact x0 form");
				Assert.IsTrue(button.IsDisabled, "used settle reroll disables the button");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(uxGo);
			}
		}
	}

	[Test]
	public void SettleRerollButton_LabelRidesUnifiedDisabledVisualRule()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanelGo);
			Transform stage = GetPrivateField<Transform>(mode, "_stage");
			packPanelGo.transform.SetParent(stage, false);

			SetPrivateField(mode, "_header", NewBareTmp(stage, "Header"));
			TrySetFieldIfPresent(mode, "_headerCounterUsed", NewBareTmp(stage, "HeaderCounterUsed"));
			TrySetFieldIfPresent(mode, "_headerCounterTotal", NewBareTmp(stage, "HeaderCounterTotal"));
			MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
			MetaSettleSession session = NewSession(3, 0);
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");
			PhysButton button = GetPrivateField<PhysButton>(mode, "_settleRerollButton");
			Assert.IsNotNull(button, "obtained G5 creates the world button");
			Assert.IsFalse(button.IsDisabled);
			Assert.AreEqual(GameColorPalette.OwnerTextColor, button.label.color, "enabled label keeps OwnerText");

			Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, MetaProgressStore.Current,
				MetaPoolProvider.Build(box.RewardPool), box.Cfg, new System.Random(77)));
			InvokePrivate<object>(mode, "RefreshSettleRerollButton", true, true);
			Assert.IsTrue(button.IsDisabled, "used reroll disables the button");
			Assert.AreEqual(GameColorPalette.CardTextSoftColor, button.label.color,
				"the disabled label softens through the shared rule");
			Assert.AreEqual(GameColorPalette.CardFaceDimColor, PhysButtonFaceColor(button), "the disabled face dims");

			// A fresh session re-enables: the label must return to its exact baseline.
			SetPrivateField(mode, "_session", NewSession(3, 0));
			InvokePrivate<object>(mode, "RefreshSettleRerollButton", true, true);
			Assert.IsFalse(button.IsDisabled);
			Assert.AreEqual(GameColorPalette.OwnerTextColor, button.label.color, "re-enable restores the baseline");
		}
	}

	private static Color PhysButtonFaceColor(PhysButton button)
	{
		var fi = typeof(PhysButton).GetField("_faceRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(fi, "PhysButton needs the _faceRenderer field");
		var face = (SpriteRenderer)fi.GetValue(button);
		Assert.IsNotNull(face, "PhysButton face renderer must exist");
		return face.color;
	}

	[Test]
	public void EndDimChrome_RestoresG5SettleRerollButton_AfterRevealDimDisabledIt()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanelGo);
			Transform stage = GetPrivateField<Transform>(mode, "_stage");
			packPanelGo.transform.SetParent(stage, false);

			SetPrivateField(mode, "_header", NewBareTmp(stage, "Header"));
			TrySetFieldIfPresent(mode, "_headerCounterUsed", NewBareTmp(stage, "HeaderCounterUsed"));
			TrySetFieldIfPresent(mode, "_headerCounterTotal", NewBareTmp(stage, "HeaderCounterTotal"));
			MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
			MetaSettleSession session = NewSession(3, 0);
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");
			PhysButton button = GetPrivateField<PhysButton>(mode, "_settleRerollButton");
			Assert.IsNotNull(button, "obtained G5 creates the world button");
			Assert.IsTrue(button.gameObject.activeSelf);
			Assert.IsFalse(button.IsDisabled, "button starts enabled before the reveal dim");

			InvokePrivate<object>(mode, "ShowRevealDim", new Vector3(0f, 0.5f, 0f), 6.06f, 1.6f);
			Assert.IsTrue(ShopSettleMode.RevealDimVisible, "reveal dim is up");
			Assert.IsTrue(button.gameObject.activeSelf, "dim keeps the reroll button visible");
			Assert.IsTrue(button.IsDisabled, "reveal dim disables the G5 reroll button");

			InvokePrivate<object>(mode, "OnSettleReroll");
			Assert.AreEqual(0, session.RowRevision, "pressing the dimmed button does not reroll the row");
			Assert.IsFalse(session.SettleRerollUsed, "dimmed press never consumes the settle reroll");

			// OnForward runs FlySpreadAway (fade-out in flight) then RenderPick while
			// _revealDimVisible is still true; the fade-out completion later runs EndDimChrome.
			InvokePrivate<object>(mode, "RefreshSettleRerollButton", true, true);
			Assert.IsTrue(button.IsDisabled, "RenderPick during the fade still sees the dim up");
			SetPrivateField(mode, "_revealDimVisible", false);
			InvokePrivate<object>(mode, "EndDimChrome");

			Assert.IsFalse(ShopSettleMode.RevealDimVisible, "dim closed");
			Assert.IsTrue(button.gameObject.activeSelf, "button stays active after the dim closes");
			Assert.IsFalse(button.IsDisabled, "EndDimChrome re-enables the G5 reroll button after the dim closes");
			Assert.AreEqual("重掷 x1", button.label.text, "label reflects the still-available reroll");

			InvokePrivate<object>(mode, "OnSettleReroll");
			Assert.IsTrue(session.SettleRerollUsed, "pressing the restored button performs the G5 settle reroll");
			Assert.AreEqual(1, session.RowRevision, "a successful reroll advances the row revision once");
		}
	}

	[Test]
	public void PackHeaderAndCounter_EntryFramesAndNoPack_HideAndShowTitleAndCounterConsistently()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanelGo);
			Transform stage = GetPrivateField<Transform>(mode, "_stage");
			packPanelGo.transform.SetParent(stage, false);

			TextMeshPro header = NewBareTmp(stage, "Header");
			TextMeshPro used = NewBareTmp(stage, "HeaderCounterUsed");
			TextMeshPro total = NewBareTmp(stage, "HeaderCounterTotal");
			SetPrivateField(mode, "_header", header);
			TrySetFieldIfPresent(mode, "_headerCounterUsed", used);
			TrySetFieldIfPresent(mode, "_headerCounterTotal", total);
			SetPrivateField(mode, "_session", NewSession(3, 0));
			SetPrivateField(mode, "_panelShown", true);

			// Before the first pick threshold is crossed, the 卡包 title is shown but no pack count exists yet.
			SetPrivateField(mode, "_entryCrossed", 0);
			InvokePrivate<object>(mode, "ApplyEntryFrame", 0);
			Assert.IsTrue(header.gameObject.activeSelf);
			Assert.AreEqual("卡包", header.text);
			FieldInfo usedField = typeof(ShopSettleMode).GetField("_headerCounterUsed", BindingFlags.Instance | BindingFlags.NonPublic);
			FieldInfo totalField = typeof(ShopSettleMode).GetField("_headerCounterTotal", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.IsNotNull(usedField, "missing _headerCounterUsed");
			Assert.IsNotNull(totalField, "missing _headerCounterTotal");
			used = (TextMeshPro)usedField.GetValue(mode);
			total = (TextMeshPro)totalField.GetValue(mode);
			Assert.IsFalse(used.gameObject.activeSelf, "counter used hidden at _entryCrossed == 0");
			Assert.AreEqual(string.Empty, used.text);
			Assert.IsFalse(total.gameObject.activeSelf, "counter total hidden at _entryCrossed == 0");
			Assert.AreEqual(string.Empty, total.text);
			Vector3 headerExpected, usedExpected, totalExpected;
			ComputeExpectedFitPanelHeaderPositions(mode.layout, new ShopUXManager.PanelsTuning(), 0.8f,
				out headerExpected, out usedExpected, out totalExpected);
			AssertLocalXY(header.transform, headerExpected, "header in entry frame 0");

			// Two crossed segments: m = 2, 1-based current pick 1 -> 01/02.
			SetPrivateField(mode, "_entryCrossed", 2);
			InvokePrivate<object>(mode, "ApplyEntryFrame", 0);
			Assert.IsTrue(header.gameObject.activeSelf);
			Assert.AreEqual("卡包", header.text);
			Assert.IsTrue(used.gameObject.activeSelf);
			Assert.AreEqual(ShopSectionPanels.FormatCounterUsed(1), used.text);
			Assert.IsTrue(total.gameObject.activeSelf);
			Assert.AreEqual(ShopSectionPanels.FormatCounterTotal(2), total.text);

			// Panel hidden (zero picks to unlock): all three labels hide and clear.
			SetPrivateField(mode, "_panelShown", false);
			InvokePrivate<object>(mode, "ApplyEntryFrame", 0);
			AssertAllHeaderLabelsHidden(header, used, total);

			// NoPack end state: all three labels hide and clear (OLM-5d / OLM-10a contract).
			SetPrivateField(mode, "_panelShown", true);
			InvokePrivate(mode, "ShowNoPack");
			AssertAllHeaderLabelsHidden(header, used, total);
		}
	}

	[Test]
	public void PackPanelHeightAndDeckPin_MatchFitPanelHeightForSameRowCount()
	{
		var tuning = new ShopUXManager.PanelsTuning();
		const float faceScale = 0.8f;
		const float rowPitch = 4.5f;
		const float columnPitch = 2.9f;
		const int columns = 3;

		foreach (int offerCount in new[] { 3, 4, 7 })
		{
			using (var box = new SettleEditModeSandbox())
			{
				ShopSettleMode mode = box.CreateMode(out GameObject packPanelGo);
				Transform stage = GetPrivateField<Transform>(mode, "_stage");
				packPanelGo.transform.SetParent(stage, false);
				SpriteRenderer packPanel = packPanelGo.GetComponent<SpriteRenderer>();
				TextMeshPro header = NewBareTmp(stage, "Header");
				SetPrivateField(mode, "_header", header);
				TrySetFieldIfPresent(mode, "_headerCounterUsed", NewBareTmp(stage, "HeaderCounterUsed"));
				TrySetFieldIfPresent(mode, "_headerCounterTotal", NewBareTmp(stage, "HeaderCounterTotal"));

				MetaSettleSession session = NewSession(1, 0);
				session.Picks[0].Row.Clear();
				for (int i = 0; i < offerCount; i++)
					session.Picks[0].Row.Add(new MetaOffer { Kind = MetaOfferKind.Mixed });
				SetPrivateField(mode, "_session", session);

				InvokePrivate(mode, "RenderPick");
				Assert.IsTrue(packPanel.gameObject.activeSelf, "expected PickWalk for " + offerCount + " offers");

				int rows = Mathf.Max(1, PackRowsForTest(offerCount, columns));
				float panelTop = -mode.layout.lvRowHeight - mode.layout.panelTopGap;
				float row0Y = ShopUXManager.DeckBandCenterYForPanelTop(
					panelTop, faceScale, tuning.topPadding, tuning.headerHeight);
				var centers = new List<Vector3>();
				for (int r = 0; r < rows; r++)
					for (int c = 0; c < columns; c++)
						centers.Add(new Vector3((c - (columns - 1) * 0.5f) * columnPitch, row0Y - r * rowPitch, 0f));

				Bounds content = ShopSectionPanels.ComputeContentBounds(
					centers,
					ShopSectionPanels.FaceHalfWidthFactor * faceScale,
					ShopSectionPanels.FaceAboveHalfHeightFactor * faceScale,
					ShopSectionPanels.FaceBelowHalfHeightFactor * faceScale);
				float expectedBottom = content.min.y - tuning.bottomPadding;
				float expectedHeight = panelTop - expectedBottom;

				// Cross-check against the Deck panel's FitPanel formula for the same row count.
				float expectedDeckHeight = content.size.y + tuning.topPadding + tuning.headerHeight + tuning.bottomPadding;
				Assert.AreEqual(expectedDeckHeight, expectedHeight, 0.0001f, "formula cross-check");

				Assert.AreEqual(expectedHeight, packPanel.size.y, 0.0001f,
					"pack panel height for " + rows + " row(s) must equal FitPanel's height");
				Assert.AreEqual(expectedBottom, packPanel.transform.localPosition.y - packPanel.size.y * 0.5f, 0.0001f,
					"pack panel bottom must equal FitPanel's bottom (lowest card face bottom - bottomPadding)");
				Assert.AreEqual(panelTop, packPanel.transform.localPosition.y + packPanel.size.y * 0.5f, 0.0001f,
					"pack panel top must stay at the shared panelTop");
			}
		}
	}

	[Test]
	public void ShopHudPage_LeaveShopAndOptionsButtons_KeepAuthoredLabels()
	{
		GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
			"Assets/Prefabs/ShopHud/ShopHudPage.prefab");
		Assert.IsNotNull(prefab, "ShopHudPage.prefab must exist");
		HudActionBinding[] bindings = prefab.GetComponentsInChildren<HudActionBinding>(true);
		HudActionBinding leave = null, options = null;
		foreach (HudActionBinding b in bindings)
		{
			if (b == null) continue;
			if (b.key == HudActionBinding.ActionKey.LeaveShop) leave = b;
			else if (b.key == HudActionBinding.ActionKey.Options) options = b;
		}
		Assert.IsNotNull(leave, "LeaveShop HudActionBinding missing");
		Assert.IsNotNull(options, "Options HudActionBinding missing");
		Assert.IsNotNull(leave.button, "LeaveShop button reference missing");
		Assert.IsNotNull(options.button, "Options button reference missing");
		Assert.IsNotNull(leave.button.label, "LeaveShop label missing");
		Assert.IsNotNull(options.button.label, "Options label missing");
		Assert.AreEqual("离开商店", leave.button.label.text, "LeaveShop label was overwritten (e.g. 下一卡包)");
		Assert.AreEqual("❚❚", options.button.label.text, "Options/pause label was overwritten (e.g. 下一卡包)");
	}

	private static TextMeshPro NewBareTmp(Transform parent, string name)
	{
		var go = new GameObject(name);
		go.transform.SetParent(parent, false);
		TextMeshPro tmp = go.AddComponent<TextMeshPro>();
		tmp.text = "stale";
		tmp.fontSize = 99f;
		tmp.alignment = TextAlignmentOptions.Center;
		return tmp;
	}

	private static void TrySetFieldIfPresent(object target, string name, object value)
	{
		FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
		if (field != null) field.SetValue(target, value);
	}

	private static int PackRowsForTest(int packCount, int columns)
	{
		if (packCount <= 0 || columns <= 0) return 0;
		return (packCount + columns - 1) / columns;
	}

	private static void ComputeExpectedFitPanelHeaderPositions(
		ShopSettleMode.Layout layout, ShopUXManager.PanelsTuning tuning, float faceScale,
		out Vector3 headerPos, out Vector3 usedPos, out Vector3 totalPos)
	{
		const int columns = 3;
		const float columnPitch = 2.9f;
		const float rowPitch = 4.5f;
		float panelTop = -layout.lvRowHeight - layout.panelTopGap;
		float row0Y = ShopUXManager.DeckBandCenterYForPanelTop(
			panelTop, faceScale, tuning.topPadding, tuning.headerHeight);
		var centers = new List<Vector3>();
		for (int c = 0; c < columns; c++)
			centers.Add(new Vector3((c - (columns - 1) * 0.5f) * columnPitch, row0Y, 0f));
		Bounds content = ShopSectionPanels.ComputeContentBounds(
			centers,
			ShopSectionPanels.FaceHalfWidthFactor * faceScale,
			ShopSectionPanels.FaceAboveHalfHeightFactor * faceScale,
			ShopSectionPanels.FaceBelowHalfHeightFactor * faceScale);

		float minX = content.min.x - tuning.sidePadding;
		float maxX = content.max.x + tuning.sidePadding;
		float headerY = panelTop - tuning.headerHeight * 0.5f;
		var anchor = new Vector3(maxX - tuning.headerRightMargin, headerY, 0f);
		headerPos = new Vector3(minX + tuning.headerLeftMargin, headerY, 0f);
		usedPos = new Vector3(anchor.x + tuning.counterUsedOffset.x, anchor.y + tuning.counterUsedOffset.y, 0f);
		totalPos = new Vector3(anchor.x + tuning.counterTotalOffset.x, anchor.y + tuning.counterTotalOffset.y, 0f);
	}

	private static void AssertLocalXY(Transform target, Vector3 expected, string label)
	{
		Assert.AreEqual(expected.x, target.localPosition.x, 0.0001f, label + " localPosition.x");
		Assert.AreEqual(expected.y, target.localPosition.y, 0.0001f, label + " localPosition.y");
	}

	private static void AssertColorEquals(Color expected, Color actual)
	{
		Assert.AreEqual(expected.r, actual.r, 0.001f, "color.r");
		Assert.AreEqual(expected.g, actual.g, 0.001f, "color.g");
		Assert.AreEqual(expected.b, actual.b, 0.001f, "color.b");
		Assert.AreEqual(expected.a, actual.a, 0.001f, "color.a");
	}

	private static void AssertAllHeaderLabelsHidden(TextMeshPro header, TextMeshPro used, TextMeshPro total)
	{
		Assert.IsFalse(header.gameObject.activeSelf, "header must be inactive");
		Assert.AreEqual(string.Empty, header.text, "header text must be cleared");
		Assert.IsFalse(used.gameObject.activeSelf, "counter used must be inactive");
		Assert.AreEqual(string.Empty, used.text, "counter used text must be cleared");
		Assert.IsFalse(total.gameObject.activeSelf, "counter total must be inactive");
		Assert.AreEqual(string.Empty, total.text, "counter total text must be cleared");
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
	public void SellButtonInputSuppression_LocksOnlyOwnedCardsWhileDimIsVisible()
	{
		Assert.IsTrue(ShopCardView.SellButtonInputSuppressed(false, true), "deck/Upgrades buttons are silent under dim");
		Assert.IsFalse(ShopCardView.SellButtonInputSuppressed(true, true), "shelf buttons are not part of the dim lock");
		Assert.IsFalse(ShopCardView.SellButtonInputSuppressed(false, false), "restored after the dim fades out");
		Assert.IsFalse(ShopCardView.SellButtonInputSuppressed(true, false));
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
			int fillBeds = 0;
			int levelChimes = 0;
			foreach (XpEntryAnimWaypoint wp in plan.waypoints)
			{
				if (wp.playFillBed) fillBeds++;
				if (wp.playLevelChime) levelChimes++;
			}
			Assert.AreEqual(1, fillBeds, "the rising fill gets one bed instead of one cue per waypoint");
			Assert.IsTrue(plan.waypoints[0].playFillBed);
			Assert.IsFalse(plan.waypoints[4].playFillBed, "the leftover-only waypoint does not restart the bed");
			Assert.AreEqual(1, levelChimes, "only the highest crossed threshold gets the completion chime");
			for (int i = 0; i < 3; i++) Assert.IsFalse(plan.waypoints[i].playLevelChime);
			Assert.IsTrue(plan.waypoints[3].playLevelChime);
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
			foreach (XpEntryAnimWaypoint wp in plan.waypoints) Assert.IsFalse(wp.playFillBed, "zero-duration bars have no fill sound");
			Assert.IsFalse(plan.waypoints[0].playLevelChime);
			Assert.IsTrue(plan.waypoints[1].playLevelChime, "the highest reached threshold still announces completion");
			Assert.IsFalse(plan.waypoints[2].playLevelChime);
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
	public void PaintXp_FullFillCoversWholeTrack_ZeroFillDrawsNothing()
	{
		using (var sandbox = new SettleEditModeSandbox())
		{
			GameObject packPanelGo;
			ShopSettleMode mode = sandbox.CreateMode(out packPanelGo);
			SpriteRenderer cap;
			SpriteRenderer body;
			float trackLeft;
			float trackW;
			CreateXpRenderers(mode, out cap, out body, out trackLeft, out trackW);

			InvokePrivate<object>(mode, "PaintXp", (object)0.5f);
			float leftEdge;
			float rightEdge;
			float halfWidth = MeasurePaintedWidth(cap, body, trackLeft, out leftEdge, out rightEdge);
			Assert.AreEqual(trackW * 0.5f, halfWidth, 0.0005f, "mid-segment fill is linear on the track");

			InvokePrivate<object>(mode, "PaintXp", (object)1f);
			Assert.IsTrue(cap.enabled && body.enabled, "full bar renders both end cap and body");
			MeasurePaintedWidth(cap, body, trackLeft, out leftEdge, out rightEdge);
			Assert.AreEqual(trackLeft, leftEdge, 0.0005f, "full bar left end is flush with the track left end");
			Assert.AreEqual(trackLeft + trackW, rightEdge, 0.0005f,
				"full bar right end must reach the track's right end instead of stopping short by the radius");

			InvokePrivate<object>(mode, "PaintXp", (object)0f);
			float zeroWidth = MeasurePaintedWidth(cap, body, trackLeft, out leftEdge, out rightEdge);
			Assert.AreEqual(0f, zeroWidth, 0.0005f, "0% fill paints no residual pill on the track");
			Assert.IsFalse(cap.enabled, "empty segment disables the cap renderer");
			Assert.IsFalse(body.enabled, "empty segment disables the body renderer");
		}
	}

	[Test]
	public void EntryAnimationRoutine_ThresholdCrossing_HoldsFullWhileHeaderTicksThenRisesNextSegment()
	{
		// Segment [CumNeed(1)=1, CumNeed(2)=2] from 1.4 -> 2, then [2, CumNeed(3)=4] -> 4, then leftover to 5.5.
		const float preXp = 1.4f;
		const int prePicks = 1;
		const float finalXp = 5.5f;
		const float dt = 0.01f;
		float now = 50f;
		using (var sandbox = new SettleEditModeSandbox())
		using (var transition = new TransitionFlagScope())
		{
			try
			{
				ShopSettleMode.EntryAnimTimeOverrideForTests = () => now;
				ShopSettleMode.EntryAnimDeltaTimeOverrideForTests = () => dt;
				ShopSettleMode.IsCuePlayingOverrideForTests = cue => false;
				ShopSettleMode.PlaySfxOverrideForTests = (cue, volume) => { };
				transition.IsTransitioning = false;

				GameObject packPanelGo;
				ShopSettleMode mode = sandbox.CreateMode(out packPanelGo);
				SpriteRenderer cap;
				SpriteRenderer body;
				float trackLeft;
				float trackW;
				CreateXpRenderers(mode, out cap, out body, out trackLeft, out trackW);

				XpEntryAnimPlanResult plan = ShopSettleMode.XpEntryAnimPlan(preXp, finalXp, prePicks, sandbox.Cfg, 3.5f, 0.35f, 0.12f, 0f);
				int thresholdCount = 0;
				float holdSec = 0f;
				foreach (XpEntryAnimWaypoint wp in plan.waypoints)
					if (wp.crossesThreshold)
					{
						thresholdCount++;
						holdSec = wp.holdSec;
					}
				Assert.AreEqual(2, thresholdCount, "fixture crosses exactly two thresholds before a leftover segment");
				Assert.Greater(holdSec, 0f, "fixture has a non-zero hold so the hold duration is observable");

				MetaProgressStore.Current.careerXp = finalXp;
				MetaProgressStore.Current.picksGranted = prePicks + thresholdCount;
				SetPrivateField(mode, "_entryPlan", plan);
				SetPrivateField(mode, "_entryPrePicks", prePicks);
				SetPrivateField(mode, "_entryCrossed", 0);
				SetPrivateField(mode, "_entryAnimatedXp", plan.fromXp);
				SetPrivateField(mode, "_entryAnimRunning", true);

				var trace = new List<Vector2>(); // x = painted fill fraction, y = _entryCrossed at that rendered frame
				System.Collections.IEnumerator routine = InvokePrivate<System.Collections.IEnumerator>(mode, "EntryAnimationRoutine");
				int guard = 0;
				while (routine.MoveNext() && guard++ < 5000)
				{
					now += dt;
					float leftEdge;
					float rightEdge;
					float width = MeasurePaintedWidth(cap, body, trackLeft, out leftEdge, out rightEdge);
					trace.Add(new Vector2(width / trackW, GetPrivateField<int>(mode, "_entryCrossed")));
				}
				Assert.Less(guard, 5000, "entry animation routine must terminate");

				float expectedFinal = ShopSettleMode.XpBar01(finalXp, prePicks + thresholdCount, sandbox.Cfg);
				Assert.AreEqual(expectedFinal, trace[trace.Count - 1].x, 0.002f,
					"leftover segment lands on the banked store fill");

				float minFullDuration = holdSec - dt * 1.5f;
				for (int k = 1; k <= thresholdCount; k++)
				{
					int runStart = -1;
					int runEnd = -1;
					for (int i = 0; i < trace.Count; i++)
					{
						bool fullOnThisSegment = Mathf.Abs(trace[i].y - k) < 0.1f && trace[i].x >= 1f - 0.001f;
						if (fullOnThisSegment)
						{
							if (runStart < 0) runStart = i;
							runEnd = i;
						}
						else if (runStart >= 0)
						{
							break;
						}
					}
					Assert.GreaterOrEqual(runStart, 0,
						"header m ticking to " + k + " must still show segment " + k + "'s bar full at 100%, not already reset to 0");
					float fullFramesDuration = (runEnd - runStart + 1) * dt;
					Assert.GreaterOrEqual(fullFramesDuration, minFullDuration,
						"segment " + k + " bar must hold full for holdSec=" + holdSec + " before resetting, not snap on arrival");
					if (runEnd + 1 < trace.Count)
					{
						Assert.Less(trace[runEnd + 1].x, 0.2f,
							"immediately after holdSec the bar resets to the empty start of segment " + (k + 1));
					}
				}
			}
			finally
			{
				ResetEntryAnimTestOverrides();
			}
		}
	}

	[Test]
	public void EntryAnimationRoutine_LandingExactlyOnLastThreshold_HoldsFullThenRestsAtZero()
	{
		// CumNeed(1)=1, CumNeed(2)=2, CumNeed(3)=4 with finalXp=4f: exact last threshold, no leftover waypoint.
		const float finalXp = 4f;
		const float dt = 0.01f;
		float now = 50f;
		using (var sandbox = new SettleEditModeSandbox())
		using (var transition = new TransitionFlagScope())
		{
			try
			{
				ShopSettleMode.EntryAnimTimeOverrideForTests = () => now;
				ShopSettleMode.EntryAnimDeltaTimeOverrideForTests = () => dt;
				ShopSettleMode.IsCuePlayingOverrideForTests = cue => false;
				ShopSettleMode.PlaySfxOverrideForTests = (cue, volume) => { };
				transition.IsTransitioning = false;

				GameObject packPanelGo;
				ShopSettleMode mode = sandbox.CreateMode(out packPanelGo);
				SpriteRenderer cap;
				SpriteRenderer body;
				float trackLeft;
				float trackW;
				CreateXpRenderers(mode, out cap, out body, out trackLeft, out trackW);

				XpEntryAnimPlanResult plan = ShopSettleMode.XpEntryAnimPlan(0.2f, finalXp, 0, sandbox.Cfg, 3.5f, 0.35f, 0.12f, 0f);
				Assert.AreEqual(1, plan.waypoints[plan.waypoints.Count - 1].crossesThreshold ? 1 : 0,
					"exact CumNeed landing has no leftover waypoint");

				MetaProgressStore.Current.careerXp = finalXp;
				MetaProgressStore.Current.picksGranted = 3;
				SetPrivateField(mode, "_entryPlan", plan);
				SetPrivateField(mode, "_entryPrePicks", 0);
				SetPrivateField(mode, "_entryCrossed", 0);
				SetPrivateField(mode, "_entryAnimatedXp", plan.fromXp);
				SetPrivateField(mode, "_entryAnimRunning", true);

				var lastFrames = new List<Vector2>();
				System.Collections.IEnumerator routine = InvokePrivate<System.Collections.IEnumerator>(mode, "EntryAnimationRoutine");
				int guard = 0;
				while (routine.MoveNext() && guard++ < 5000)
				{
					now += dt;
					float leftEdge;
					float rightEdge;
					float width = MeasurePaintedWidth(cap, body, trackLeft, out leftEdge, out rightEdge);
					lastFrames.Add(new Vector2(width / trackW, GetPrivateField<int>(mode, "_entryCrossed")));
				}
				Assert.Less(guard, 5000, "entry animation routine must terminate");

				float expectedRest = ShopSettleMode.XpBar01(finalXp, 3, sandbox.Cfg);
				Assert.AreEqual(0f, expectedRest, 0.0001f, "landing on CumNeed(3) leaves segment 3 empty");

				float holdSec = plan.waypoints[plan.waypoints.Count - 1].holdSec;
				int thirdSegFullCount = 0;
				foreach (Vector2 sample in lastFrames)
					if (Mathf.Abs(sample.y - 3f) < 0.1f && sample.x >= 1f - 0.001f) thirdSegFullCount++;
				Assert.GreaterOrEqual(thirdSegFullCount * dt, holdSec - dt * 1.5f,
					"the final threshold's full hold is visible before resetting to 0");

				Assert.AreEqual(expectedRest, lastFrames[lastFrames.Count - 1].x, 0.002f,
					"final threshold rests at 0 after its hold, not stuck full and not jumping early");
				Assert.IsFalse(cap.enabled && body.enabled && MeasurePaintedWidth(cap, body, trackLeft) > 0.0005f,
					"at-rest empty segment draws no visible bar");

				InvokePrivate(mode, "ApplyXpFill");
				Assert.AreEqual(0f, MeasurePaintedWidth(cap, body, trackLeft), 0.0005f,
					"ApplyXpFill static path agrees with the animation's at-rest state");
			}
			finally
			{
				ResetEntryAnimTestOverrides();
			}
		}
	}

	private static Sprite _testXpCapSprite;
	private static Sprite _testXpBodySprite;

	private static void CreateXpRenderers(ShopSettleMode mode, out SpriteRenderer cap, out SpriteRenderer body,
		out float trackLeft, out float trackW)
	{
		if (_testXpCapSprite == null)
			_testXpCapSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f),
				new Vector2(0.5f, 0.5f), 4f, 0, SpriteMeshType.FullRect, new Vector4(1f, 1f, 1f, 1f));
		if (_testXpBodySprite == null)
			_testXpBodySprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f),
				new Vector2(0.5f, 0.5f), 4f, 0, SpriteMeshType.FullRect, Vector4.zero);

		Transform stage = GetPrivateField<Transform>(mode, "_stage");
		const float radius = 0.25f; // 1 px border at 4 PPU, matching _xpRadius below
		const float height = 0.4f;
		trackLeft = -2.5f;
		trackW = 7.07f;

		cap = ShopWorldWidgets.CreateSliced(stage, "TestXpCap", _testXpCapSprite, Color.white,
			Vector3.zero, new Vector2(2f * radius, height));
		var bodyGo = new GameObject("TestXpBody");
		bodyGo.transform.SetParent(stage, false);
		body = bodyGo.AddComponent<SpriteRenderer>();
		body.sprite = _testXpBodySprite;
		body.drawMode = SpriteDrawMode.Simple;
		body.transform.localScale = new Vector3(radius, height, 1f);

		SetPrivateField(mode, "_xpCap", cap);
		SetPrivateField(mode, "_xpBody", body);
		SetPrivateField(mode, "_xpTrackLeft", trackLeft);
		SetPrivateField(mode, "_xpTrackW", trackW);
		SetPrivateField(mode, "_xpRadius", radius);
	}

	private static float MeasurePaintedWidth(SpriteRenderer cap, SpriteRenderer body, float trackLeft)
	{
		float leftEdge;
		float rightEdge;
		return MeasurePaintedWidth(cap, body, trackLeft, out leftEdge, out rightEdge);
	}

	private static float MeasurePaintedWidth(SpriteRenderer cap, SpriteRenderer body, float trackLeft,
		out float leftEdge, out float rightEdge)
	{
		leftEdge = trackLeft;
		rightEdge = trackLeft;
		bool any = false;
		if (cap.enabled)
		{
			float capW = cap.size.x;
			float capLeft = cap.transform.localPosition.x - capW * 0.5f;
			leftEdge = capLeft;
			rightEdge = capLeft + capW;
			any = true;
		}
		if (body.enabled)
		{
			float bodyW = body.sprite.bounds.size.x * body.transform.localScale.x;
			float bodyLeft = body.transform.localPosition.x - bodyW * 0.5f;
			if (!any)
			{
				leftEdge = bodyLeft;
				rightEdge = bodyLeft + bodyW;
			}
			else
			{
				leftEdge = Mathf.Min(leftEdge, bodyLeft);
				rightEdge = Mathf.Max(rightEdge, bodyLeft + bodyW);
			}
		}
		return any ? Mathf.Max(0f, rightEdge - leftEdge) : 0f;
	}

	[Test]
	public void EntryAnimationRoutine_CameraLanded_StartsXpFillWhileTr07TailStillPlaying()
	{
		// Landing at t~100.3 while TR-07's tail runs until t=103.5 must not hold the XP bar to 103.5.
		float now = 100f;
		const float dt = 0.02f;
		var sfxCalls = new List<EntrySfxCall>();
		using (var sandbox = new SettleEditModeSandbox())
		using (var transition = new TransitionFlagScope())
		{
			try
			{
				ShopSettleMode.EntryAnimTimeOverrideForTests = () => now;
				ShopSettleMode.EntryAnimDeltaTimeOverrideForTests = () => dt;
				ShopSettleMode.IsCuePlayingOverrideForTests = cue => cue == SfxCue.TR07 && now < 103.5f;
				ShopSettleMode.PlaySfxOverrideForTests = (cue, volume) =>
					sfxCalls.Add(new EntrySfxCall { Cue = cue, Volume = volume, Time = now });

				GameObject packPanelGo;
				ShopSettleMode mode = sandbox.CreateMode(out packPanelGo);
				SetPrivateField(mode, "_entryPlan", ShopSettleMode.XpEntryAnimPlan(0.2f, 2.5f, 0, sandbox.Cfg, 3.5f, 0.35f, 0.12f, 0f));
				SetPrivateField(mode, "_entryPrePicks", 0);
				SetPrivateField(mode, "_entryCrossed", 0);
				SetPrivateField(mode, "_entryAnimatedXp", 0.2f);
				SetPrivateField(mode, "_entryAnimRunning", true);
				transition.IsTransitioning = true;

				System.Collections.IEnumerator routine = InvokePrivate<System.Collections.IEnumerator>(mode, "EntryAnimationRoutine");
				int guard = 0;
				while (now < 100.3f && guard++ < 200)
				{
					routine.MoveNext();
					now += dt;
				}
				Assert.AreEqual(0.2f, GetPrivateField<float>(mode, "_entryAnimatedXp"), 0.0001f,
					"bar holds its pre-settlement XP during the camera flight");

				transition.IsTransitioning = false;
				float landedAt = now;
				while (now < landedAt + 0.45f && guard++ < 400)
				{
					routine.MoveNext();
					now += dt;
				}

				Assert.Less(now, 103.5f, "sample point must still be inside TR-07's tail");
				Assert.Greater(GetPrivateField<float>(mode, "_entryAnimatedXp"), 0.9f,
					"first 0.35s waypoint to threshold 1 must have finished even though TR-07 is still playing");
				Assert.AreEqual(1, GetPrivateField<int>(mode, "_entryCrossed"), "first threshold crossed right after landing");

				while (routine.MoveNext() && guard++ < 5000)
				{
					now += dt;
				}
				int inlineMs01 = 0;
				foreach (EntrySfxCall call in sfxCalls) if (call.Cue == SfxCue.MS01) inlineMs01++;
				Assert.AreEqual(0, inlineMs01, "MS-01 belongs to the deferred TR-07 fill-bed coroutine, not the visual timeline");
				Assert.IsFalse(GetPrivateField<bool>(mode, "_entryAnimRunning"));
			}
			finally
			{
				ResetEntryAnimTestOverrides();
			}
		}
	}

	[Test]
	public void EntryAndFillBedTogether_BarFinishesDuringTr07Tail_BedPlaysOnceAfterTail()
	{
		float now = 100f;
		const float dt = 0.02f;
		var sfxCalls = new List<EntrySfxCall>();
		float barFinishedAt = -1f;
		bool tr07PlayingAtBarFinish = false;
		using (var sandbox = new SettleEditModeSandbox())
		using (var transition = new TransitionFlagScope())
		{
			try
			{
				ShopSettleMode.EntryAnimTimeOverrideForTests = () => now;
				ShopSettleMode.EntryAnimDeltaTimeOverrideForTests = () => dt;
				ShopSettleMode.IsCuePlayingOverrideForTests = cue => cue == SfxCue.TR07 && now < 103.5f;
				ShopSettleMode.PlaySfxOverrideForTests = (cue, volume) =>
					sfxCalls.Add(new EntrySfxCall { Cue = cue, Volume = volume, Time = now });

				GameObject packPanelGo;
				ShopSettleMode mode = sandbox.CreateMode(out packPanelGo);
				SetPrivateField(mode, "_entryPlan", ShopSettleMode.XpEntryAnimPlan(0.2f, 2.5f, 0, sandbox.Cfg, 3.5f, 0.35f, 0.12f, 0f));
				SetPrivateField(mode, "_entryPrePicks", 0);
				SetPrivateField(mode, "_entryCrossed", 0);
				SetPrivateField(mode, "_entryAnimatedXp", 0.2f);
				SetPrivateField(mode, "_entryAnimRunning", true);
				transition.IsTransitioning = true;

				System.Collections.IEnumerator anim = InvokePrivate<System.Collections.IEnumerator>(mode, "EntryAnimationRoutine");
				int generation = GetPrivateField<int>(mode, "_entryAnimGeneration");
				System.Collections.IEnumerator bed = InvokePrivate<System.Collections.IEnumerator>(
					mode, "FillBedAfterTr07Routine", generation);

				bool bedAlive = true;
				bool animAlive = true;
				for (int frame = 0; frame < 500 && (bedAlive || animAlive); frame++)
				{
					now += dt;
					if (now >= 100.85f) transition.IsTransitioning = false;
					if (animAlive)
					{
						animAlive = anim.MoveNext();
						if (!animAlive && barFinishedAt < 0f)
						{
							barFinishedAt = now;
							tr07PlayingAtBarFinish = now < 103.5f;
						}
					}
					if (bedAlive) bedAlive = bed.MoveNext();
				}

				Assert.Greater(barFinishedAt, 0f, "visual entry animation completed");
				Assert.IsTrue(tr07PlayingAtBarFinish, "scenario must finish the bar while TR-07's tail is still playing");

				int ms01 = 0, ms02 = 0, ms03 = 0;
				EntrySfxCall bedCall = default(EntrySfxCall);
				foreach (EntrySfxCall call in sfxCalls)
				{
					if (call.Cue == SfxCue.MS01) { ms01++; bedCall = call; }
					if (call.Cue == SfxCue.MS02) ms02++;
					if (call.Cue == SfxCue.MS03) ms03++;
				}
				Assert.AreEqual(1, ms01, "exactly one MS-01 fill bed per entry");
				Assert.AreEqual(0.5f, bedCall.Volume, 0.0001f, "MS-01 keeps its 0.5 low volume");
				Assert.GreaterOrEqual(bedCall.Time, 103.5f - 0.0001f, "MS-01 must start only after TR-07's tail ended (t=103.5)");
				Assert.AreEqual(1, ms02, "MS-02 chime still fires once at the highest threshold");
				Assert.AreEqual(1, ms03, "MS-03 completion beat still fires once when the bar finishes");
			}
			finally
			{
				ResetEntryAnimTestOverrides();
			}
		}
	}

	[Test]
	public void FillBedAfterTr07Routine_StopEntryAnimationBeforeTailEnds_NeverPlaysBed()
	{
		float now = 100f;
		const float dt = 0.02f;
		bool tr07Playing = true;
		var sfxCalls = new List<EntrySfxCall>();
		using (var sandbox = new SettleEditModeSandbox())
		using (var transition = new TransitionFlagScope())
		{
			try
			{
				transition.IsTransitioning = false;
				ShopSettleMode.EntryAnimTimeOverrideForTests = () => now;
				ShopSettleMode.EntryAnimDeltaTimeOverrideForTests = () => dt;
				ShopSettleMode.IsCuePlayingOverrideForTests = cue => cue == SfxCue.TR07 && tr07Playing;
				ShopSettleMode.PlaySfxOverrideForTests = (cue, volume) =>
					sfxCalls.Add(new EntrySfxCall { Cue = cue, Volume = volume, Time = now });

				GameObject packPanelGo;
				ShopSettleMode mode = sandbox.CreateMode(out packPanelGo);
				SetPrivateField(mode, "_entryAnimRunning", true);

				int generation = GetPrivateField<int>(mode, "_entryAnimGeneration");
				System.Collections.IEnumerator bed = InvokePrivate<System.Collections.IEnumerator>(
					mode, "FillBedAfterTr07Routine", generation);
				for (int i = 0; i < 20; i++) { bed.MoveNext(); now += dt; }

				InvokePrivate(mode, "StopEntryAnimation");
				tr07Playing = false;
				for (int i = 0; i < 50; i++)
				{
					if (!bed.MoveNext()) break;
					now += dt;
				}

				foreach (EntrySfxCall call in sfxCalls)
					Assert.AreNotEqual(SfxCue.MS01, call.Cue, "MS-01 must never play after Exit/OnDisable stopped entry animation");
			}
			finally
			{
				ResetEntryAnimTestOverrides();
			}
		}
	}

	[Test]
	public void FillBedAfterTr07Routine_NewerEntryGeneration_SuppressesStaleBed()
	{
		float now = 100f;
		const float dt = 0.02f;
		bool tr07Playing = true;
		var sfxCalls = new List<EntrySfxCall>();
		using (var sandbox = new SettleEditModeSandbox())
		using (var transition = new TransitionFlagScope())
		{
			try
			{
				transition.IsTransitioning = false;
				ShopSettleMode.EntryAnimTimeOverrideForTests = () => now;
				ShopSettleMode.EntryAnimDeltaTimeOverrideForTests = () => dt;
				ShopSettleMode.IsCuePlayingOverrideForTests = cue => cue == SfxCue.TR07 && tr07Playing;
				ShopSettleMode.PlaySfxOverrideForTests = (cue, volume) =>
					sfxCalls.Add(new EntrySfxCall { Cue = cue, Volume = volume, Time = now });

				GameObject packPanelGo;
				ShopSettleMode mode = sandbox.CreateMode(out packPanelGo);
				SetPrivateField(mode, "_entryAnimRunning", true);

				int generation = GetPrivateField<int>(mode, "_entryAnimGeneration");
				System.Collections.IEnumerator bed = InvokePrivate<System.Collections.IEnumerator>(
					mode, "FillBedAfterTr07Routine", generation);
				for (int i = 0; i < 10; i++) { bed.MoveNext(); now += dt; }

				// A newer BeginEntryAnimation bumps the generation even while _entryAnimRunning stays true.
				SetPrivateField(mode, "_entryAnimGeneration", generation + 1);
				tr07Playing = false;
				for (int i = 0; i < 50; i++)
				{
					if (!bed.MoveNext()) break;
					now += dt;
				}

				foreach (EntrySfxCall call in sfxCalls)
					Assert.AreNotEqual(SfxCue.MS01, call.Cue, "a stale generation's deferred bed must never fire into the next entry");
			}
			finally
			{
				ResetEntryAnimTestOverrides();
			}
		}
	}

	[Test]
	public void HasMovingSegment_OnlyTrueWhenBarActuallyChangesXp()
	{
		MethodInfo method = typeof(ShopSettleMode).GetMethod("HasMovingSegment",
			BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		Assert.IsNotNull(method, "missing ShopSettleMode.HasMovingSegment static predicate");
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			Assert.IsTrue((bool)method.Invoke(null, new object[] { ShopSettleMode.XpEntryAnimPlan(0.2f, 2.5f, 0, cfg, 3.5f, 0.35f, 0.12f, 0f) }));
			Assert.IsTrue((bool)method.Invoke(null, new object[] { ShopSettleMode.XpEntryAnimPlan(1.2f, 1.6f, 1, cfg, 3.5f, 0.35f, 0.12f, 0f) }));
			Assert.IsFalse((bool)method.Invoke(null, new object[] { ShopSettleMode.XpEntryAnimPlan(0.2f, 2.5f, 0, cfg, 0.1f, 0.35f, 0.12f, 5f) }),
				"when popIn exceeds budget moveDur compresses to 0 and the bar never animates");
			Assert.IsFalse((bool)method.Invoke(null, new object[] { ShopSettleMode.XpEntryAnimPlan(0.2f, 2.5f, 0, cfg, 3.5f, 0f, 0.12f, 0f) }),
				"zero segment duration means no movement segment");
			Assert.IsFalse((bool)method.Invoke(null, new object[] { ShopSettleMode.XpEntryAnimPlan(0f, 0f, 0, cfg, 3.5f, 0.35f, 0.12f, 0f) }),
				"no XP gain produces no waypoints and no fill segment");
			Assert.IsFalse((bool)method.Invoke(null, new object[] { null }));
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	private struct EntrySfxCall
	{
		public SfxCue Cue;
		public float Volume;
		public float Time;
	}

	private static void ResetEntryAnimTestOverrides()
	{
		ShopSettleMode.IsCuePlayingOverrideForTests = null;
		ShopSettleMode.PlaySfxOverrideForTests = null;
		ShopSettleMode.EntryAnimTimeOverrideForTests = null;
		ShopSettleMode.EntryAnimDeltaTimeOverrideForTests = null;
	}

	private sealed class TransitionFlagScope : IDisposable
	{
		private readonly GameObject _go;
		private readonly PhaseTransitionDriver _previousMe;
		private readonly bool _previousTransitioning;

		public TransitionFlagScope()
		{
			FieldInfo transitioningField = typeof(PhaseTransitionDriver).GetField("_transitioning",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.IsNotNull(transitioningField, "missing PhaseTransitionDriver._transitioning");
			_previousMe = PhaseTransitionDriver.Me;
			_previousTransitioning = _previousMe != null && (bool)transitioningField.GetValue(_previousMe);
			_go = new GameObject("ShopSettleModeTests_TransitionDriver");
			_go.SetActive(false);
			var driver = _go.AddComponent<PhaseTransitionDriver>();
			typeof(PhaseTransitionDriver).GetProperty("Me", BindingFlags.Static | BindingFlags.Public)
				.GetSetMethod(true).Invoke(null, new object[] { driver });
		}

		public bool IsTransitioning
		{
			set
			{
				typeof(PhaseTransitionDriver).GetField("_transitioning", BindingFlags.Instance | BindingFlags.NonPublic)
					.SetValue(PhaseTransitionDriver.Me, value);
			}
		}

		public void Dispose()
		{
			typeof(PhaseTransitionDriver).GetProperty("Me", BindingFlags.Static | BindingFlags.Public)
				.GetSetMethod(true).Invoke(null, new object[] { _previousMe });
			if (_previousMe != null)
			{
				typeof(PhaseTransitionDriver).GetField("_transitioning", BindingFlags.Instance | BindingFlags.NonPublic)
					.SetValue(_previousMe, _previousTransitioning);
			}
			if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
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
	public void SpreadFitFor_KeepsBaseScaleAndPreferredGap_WhenRowFits()
	{
		const float baseScale = 1.5f;
		const float cardWFactor = 3.3f;
		const float gap = 0.26f;
		const float sideMargin = 0.5f;
		float viewport = 2f * 6.06f * 16f / 9f;
		float preferredPitch = cardWFactor * baseScale + gap;

		for (int count = 1; count <= 3; count++)
		{
			ShopSettleMode.SpreadFitFor(count, baseScale, gap, viewport, sideMargin,
				out float fittedScale, out float fittedPitch);
			Assert.AreEqual(baseScale, fittedScale, 1e-4f, "count " + count);
			Assert.AreEqual(preferredPitch, fittedPitch, 1e-4f, "count " + count);
		}

		ShopSettleMode.SpreadFitFor(0, baseScale, gap, viewport, sideMargin,
			out float zeroCountScale, out float zeroCountPitch);
		Assert.AreEqual(baseScale, zeroCountScale, 1e-4f);
		Assert.AreEqual(preferredPitch, zeroCountPitch, 1e-4f);
	}

	[Test]
	public void SpreadFitFor_ShrinksScaleAndPitchTogether_WhenFiveOrMoreItems()
	{
		const float baseScale = 1.5f;
		const float cardWFactor = 3.3f;
		const float gap = 0.26f;
		const float sideMargin = 0.5f;
		float viewport = 2f * 6.06f * 16f / 9f;
		float avail = viewport - 2f * sideMargin;

		ShopSettleMode.SpreadFitFor(4, baseScale, gap, viewport, sideMargin,
			out float scale4, out float pitch4);
		float cardW4 = cardWFactor * scale4;
		Assert.GreaterOrEqual(pitch4, cardW4 - 1e-4f, "4-item row never overlaps");
		Assert.LessOrEqual(3f * pitch4 + cardW4, avail + 0.001f, "4-item row outer width fits avail");
		float leftOuter4 = ShopSettleMode.SpreadSlotX(0, 4, 0f, pitch4) - cardW4 * 0.5f;
		Assert.GreaterOrEqual(leftOuter4, -viewport * 0.5f + 0.48f, "4-item row keeps left side margin");

		foreach (int count in new[] { 5, 8 })
		{
			ShopSettleMode.SpreadFitFor(count, baseScale, gap, viewport, sideMargin,
				out float fittedScale, out float fittedPitch);
			float cardW = cardWFactor * fittedScale;
			Assert.Less(fittedScale, baseScale, "count " + count);
			Assert.Greater(fittedScale, 0f, "count " + count);
			Assert.GreaterOrEqual(fittedPitch, cardW - 1e-4f, "count " + count + " no overlap");
			Assert.AreEqual(gap, fittedPitch - cardW, 1e-4f, "count " + count + " preserves world gap");
			float rowOuterWidth = (count - 1) * fittedPitch + cardW;
			Assert.LessOrEqual(rowOuterWidth, avail + 0.001f, "count " + count + " fits avail");
			float leftSlot = ShopSettleMode.SpreadSlotX(0, count, 0f, fittedPitch);
			float rightSlot = ShopSettleMode.SpreadSlotX(count - 1, count, 0f, fittedPitch);
			Assert.AreEqual(-leftSlot, rightSlot, 1e-3f, "count " + count + " centered");
			Assert.GreaterOrEqual(leftSlot - cardW * 0.5f, -viewport * 0.5f + sideMargin - 0.001f);
		}
	}

	[Test]
	public void SpreadFitFor_NarrowAndExtremeViewports_NeverOverlapOrProduceNegativeScale()
	{
		const float baseScale = 1.5f;
		const float cardWFactor = 3.3f;
		const float gap = 0.26f;
		const float sideMargin = 0.5f;

		float narrow16x10 = 2f * 6.06f * 1.6f;
		ShopSettleMode.SpreadFitFor(4, baseScale, gap, narrow16x10, sideMargin,
			out float scale1610, out float pitch1610);
		Assert.Less(scale1610, baseScale);
		Assert.GreaterOrEqual(pitch1610, cardWFactor * scale1610 - 1e-4f);
		Assert.LessOrEqual(3f * pitch1610 + cardWFactor * scale1610, narrow16x10 - 2f * sideMargin + 0.001f);

		ShopSettleMode.SpreadFitFor(8, baseScale, gap, 3.0f, sideMargin,
			out float tinyScale, out float tinyPitch);
		float tinyCardW = cardWFactor * tinyScale;
		Assert.GreaterOrEqual(tinyScale, 0f);
		Assert.GreaterOrEqual(tinyPitch, tinyCardW - 1e-4f);
		Assert.LessOrEqual(7f * tinyPitch + tinyCardW, 3.0f - 2f * sideMargin + 0.001f);

		ShopSettleMode.SpreadFitFor(8, baseScale, gap, 1.0f, sideMargin,
			out float zeroScale, out float zeroPitch);
		Assert.GreaterOrEqual(zeroScale, 0f);
		Assert.GreaterOrEqual(zeroPitch, 0f);
		Assert.GreaterOrEqual(zeroPitch, cardWFactor * zeroScale - 1e-4f);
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

	[Test]
	public void AddSortingOrder_RaisesEveryRenderer_IncludingInactiveBranches_PreservingRelativeOrder()
	{
		GameObject root = new GameObject("ShopWorldWidgetsAddSortingOrderTest");
		try
		{
			SpriteRenderer back = root.AddComponent<SpriteRenderer>();
			back.sortingOrder = 0;
			GameObject glyph = new GameObject("Glyph");
			glyph.transform.SetParent(root.transform, false);
			MeshRenderer glyphRenderer = glyph.AddComponent<MeshRenderer>();
			glyphRenderer.sortingOrder = 3;
			GameObject face = new GameObject("InactiveFace");
			face.transform.SetParent(root.transform, false);
			SpriteRenderer faceBack = face.AddComponent<SpriteRenderer>();
			faceBack.sortingOrder = -2;
			GameObject faceText = new GameObject("FaceText");
			faceText.transform.SetParent(face.transform, false);
			MeshRenderer faceTextRenderer = faceText.AddComponent<MeshRenderer>();
			faceTextRenderer.sortingOrder = 1;
			face.SetActive(false);

			ShopWorldWidgets.AddSortingOrder(root, 50);

			Assert.AreEqual(50, back.sortingOrder, "the root renderer clears the chrome at sortingOrder 0");
			Assert.AreEqual(53, glyphRenderer.sortingOrder);
			Assert.AreEqual(48, faceBack.sortingOrder, "inactive branches are raised before their first flip");
			Assert.AreEqual(51, faceTextRenderer.sortingOrder);
			Assert.AreEqual(3, glyphRenderer.sortingOrder - back.sortingOrder, "relative depth inside the widget is untouched");
			Assert.AreEqual(3, faceTextRenderer.sortingOrder - faceBack.sortingOrder);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void AddSortingOrder_ZeroIsNoOp_AndNullRootIsIgnored()
	{
		Assert.DoesNotThrow(() => ShopWorldWidgets.AddSortingOrder(null, 50));
		GameObject root = new GameObject("ShopWorldWidgetsAddSortingOrderNoopTest");
		try
		{
			SpriteRenderer renderer = root.AddComponent<SpriteRenderer>();
			renderer.sortingOrder = 7;
			ShopWorldWidgets.AddSortingOrder(root, 0);
			Assert.AreEqual(7, renderer.sortingOrder);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void RouteForSession_MapsClaimStatePanelExhaustionAndPendingUnlocks()
	{
		MetaSettleSession unclaimed = NewSession(2, 0, MetaFixedUnlockCatalog.DirectedPackId);
		Assert.IsFalse(unclaimed.AllClaimed);

		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.PickWalk,
			ShopSettleMode.RouteForSession(unclaimed, true, false, 0));
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.PickWalk,
			ShopSettleMode.RouteForSession(unclaimed, true, false, 1),
			"unclaimed packs are walked first; fixed tiles ride the first pack spread or reveal");

		MetaSettleSession midWalk = NewSession(2, 1, MetaFixedUnlockCatalog.DirectedPackId);
		midWalk.Picks[0].Claimed = true;
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.PickWalk,
			ShopSettleMode.RouteForSession(midWalk, true, false, 1));

		MetaSettleSession allClaimed = NewSession(2, 2, MetaFixedUnlockCatalog.DirectedPackId);
		Assert.IsTrue(allClaimed.AllClaimed);
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.UnlockReveal,
			ShopSettleMode.RouteForSession(allClaimed, true, false, 2));
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.NoPackEnd,
			ShopSettleMode.RouteForSession(allClaimed, true, false, 0));

		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.UnlockReveal,
			ShopSettleMode.RouteForSession(unclaimed, false, false, 1));
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.NoPackEnd,
			ShopSettleMode.RouteForSession(unclaimed, false, false, 0));
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.UnlockReveal,
			ShopSettleMode.RouteForSession(unclaimed, false, true, 1));
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.NoPackEnd,
			ShopSettleMode.RouteForSession(unclaimed, false, true, 0));

		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.UnlockReveal,
			ShopSettleMode.RouteForSession(unclaimed, true, true, 1));
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.NoPackEnd,
			ShopSettleMode.RouteForSession(unclaimed, true, true, 0));

		// A non-null session with 0 packs and no pending unlocks still lands on the end screen.
		MetaSettleSession zeroPicks = NewSession(0, 0);
		Assert.AreEqual(ShopSettleMode.SettleEntryRoute.NoPackEnd,
			ShopSettleMode.RouteForSession(zeroPicks, false, false, 0));

		for (int flags = 0; flags < 8; flags++)
		{
			Assert.AreEqual(ShopSettleMode.SettleEntryRoute.NoPackEnd,
				ShopSettleMode.RouteForSession(null, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0 ? 3 : 0),
				"null session must always resolve to NoPackEnd without throwing");
		}
	}

	[Test]
	public void PendingFixedUnlocksForSession_IgnoresPresentedFlag_FiltersObtainedAndUnknown_Dedupes()
	{
		var session = new MetaSettleSession
		{
			FixedUnlockIds = new List<string>
			{
				MetaFixedUnlockCatalog.DirectedPackId,
				MetaFixedUnlockCatalog.DirectedPackId,
				MetaFixedUnlockCatalog.GoldPackId,
				"unknown_id"
			},
			FixedUnlocksPresented = true
		};
		var obtained = new HashSet<string> { MetaFixedUnlockCatalog.GoldPackId };

		CollectionAssert.AreEqual(
			new List<string> { MetaFixedUnlockCatalog.DirectedPackId },
			ShopSettleMode.PendingFixedUnlocksForSession(session, obtained));

		session.FixedUnlocksPresented = false;
		CollectionAssert.AreEqual(
			new List<string> { MetaFixedUnlockCatalog.DirectedPackId },
			ShopSettleMode.PendingFixedUnlocksForSession(session, obtained),
			"mount flag must never hide an un-obtained fixed unlock in either direction");

		session.FixedUnlocksPresented = true;
		obtained.Add(MetaFixedUnlockCatalog.DirectedPackId);
		Assert.IsEmpty(ShopSettleMode.PendingFixedUnlocksForSession(session, obtained));

		CollectionAssert.AreEqual(
			new List<string> { MetaFixedUnlockCatalog.DirectedPackId, MetaFixedUnlockCatalog.GoldPackId },
			ShopSettleMode.PendingFixedUnlocksForSession(session, null),
			"null obtained set behaves as nothing obtained yet");

		Assert.IsNotNull(ShopSettleMode.PendingFixedUnlocksForSession(null, obtained));
		Assert.IsEmpty(ShopSettleMode.PendingFixedUnlocksForSession(null, obtained));
		Assert.IsEmpty(ShopSettleMode.PendingFixedUnlocksForSession(null, null));

		var noList = new MetaSettleSession { FixedUnlockIds = null };
		Assert.IsNotNull(ShopSettleMode.PendingFixedUnlocksForSession(noList, null));
		Assert.IsEmpty(ShopSettleMode.PendingFixedUnlocksForSession(noList, null));
	}

	[Test]
	public void RenderPick_AllClaimedWithPendingUnlocks_RoutesToUnlockReveal_WithoutExitingOrClearingPending()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanel);
			packPanel.SetActive(true);
			var session = NewSession(2, 2, MetaFixedUnlockCatalog.DirectedPackId, MetaFixedUnlockCatalog.GoldPackId);
			MetaProgressStore.PendingSettlement = session;
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");

			Assert.IsTrue(ShopSettleMode.Active, "RenderPick must never auto-exit the settle mode");
			Assert.AreSame(session, GetPrivateField<MetaSettleSession>(mode, "_session"),
				"Exit clears _session; reaching here proves Exit did not run");
			Assert.IsFalse(GetPrivateField<bool>(mode, "_exitScheduled"));
			Assert.AreSame(session, MetaProgressStore.PendingSettlement);
			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsFalse(packPanel.activeSelf, "UnlockReveal hides the pack panel");
			// Headless EditMode has no metaCardPrefab on ShopUXManager.Instance (null here), so mounting
			// yields 0 spawned tiles and lands on the safe headless fallback (forward enabled).
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			Assert.IsTrue(session.FixedUnlocksPresented);
			Assert.IsFalse(MetaProgressStore.Current.fixedUnlocks.Contains(MetaFixedUnlockCatalog.DirectedPackId),
				"presenting a fixed tile never marks it obtained");
			Assert.IsFalse(MetaProgressStore.Current.fixedUnlocks.Contains(MetaFixedUnlockCatalog.GoldPackId));

			// Re-running RenderPick on the same session stays idempotent and never dismisses the visit.
			Assert.DoesNotThrow(() => InvokePrivate(mode, "RenderPick"));
			Assert.IsTrue(ShopSettleMode.Active);
			Assert.AreSame(session, MetaProgressStore.PendingSettlement);
			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
		}
	}

	[Test]
	public void RenderPick_AllClaimedWithAllFixedObtained_RoutesToNoPackEnd_WithoutExiting()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanel);
			packPanel.SetActive(true);
			var session = NewSession(2, 2, MetaFixedUnlockCatalog.DirectedPackId);
			MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.DirectedPackId);
			MetaProgressStore.PendingSettlement = session;
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");

			Assert.IsTrue(ShopSettleMode.Active);
			Assert.AreSame(session, GetPrivateField<MetaSettleSession>(mode, "_session"));
			Assert.AreSame(session, MetaProgressStore.PendingSettlement);
			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			Assert.IsFalse(ShopSettleMode.RevealDimVisible, "NoPack end keeps the shop undimmed");
			Assert.IsNull(GetPrivateField<SpriteRenderer>(mode, "_dim"));
			Assert.IsFalse(packPanel.activeSelf);
			Assert.IsFalse(session.FixedUnlocksPresented, "NoPack path has no fixed tiles to mount");
		}
	}

	[Test]
	public void RenderPick_ResumedUnclaimedPickWithPendingUnlock_RoutesToPickWalk()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanel);
			packPanel.SetActive(false);
			var session = NewSession(2, 1, MetaFixedUnlockCatalog.DirectedPackId);
			session.Picks[0].Claimed = true;
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");

			Assert.IsFalse(GetPrivateField<bool>(mode, "_endState"),
				"unclaimed pick must walk its packs first instead of jumping to unlock reveal or end");
			Assert.IsTrue(packPanel.activeSelf, "PickWalk branch re-enables the pack panel");
			Assert.IsTrue(ShopSettleMode.Active);
			Assert.IsFalse(session.FixedUnlocksPresented, "PickWalk does not mount fixed tiles before the claim");
		}
	}

	[Test]
	public void RenderPick_NullSession_KeepsPendingSettlementAndRendersNoPackEnd()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanel);
			packPanel.SetActive(true);
			var persisted = NewSession(2, 1, MetaFixedUnlockCatalog.DirectedPackId);
			MetaProgressStore.PendingSettlement = persisted;
			MetaProgressStore.Current.owned.Add("module_b_null_session_sentinel");
			SetPrivateField(mode, "_session", null);

			InvokePrivate(mode, "RenderPick");

			Assert.IsTrue(ShopSettleMode.Active);
			Assert.AreSame(persisted, MetaProgressStore.PendingSettlement,
				"a null view session must never wipe the persisted PendingSettlement");
			Assert.IsTrue(MetaProgressStore.Current.owned.Contains("module_b_null_session_sentinel"),
				"must never auto-reset progress");
			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			Assert.IsFalse(packPanel.activeSelf);
		}
	}

	[Test]
	public void RenderPick_ExhaustedUnclaimedPicks_UsesPendingUnlocksNotPackState()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanel);
			MetaProgressStore.Current.owned.Add(box.RewardCardId);
			// Simulate a cached _panelShown=true that predates pool exhaustion.
			SetPrivateField(mode, "_panelShown", true);
			packPanel.SetActive(true);

			var withUnlock = NewSession(2, 0, MetaFixedUnlockCatalog.DirectedPackId);
			MetaProgressStore.PendingSettlement = withUnlock;
			SetPrivateField(mode, "_session", withUnlock);
			InvokePrivate(mode, "RenderPick");

			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsFalse(packPanel.activeSelf, "exhausted session routes to UnlockReveal, not PickWalk");
			Assert.IsTrue(withUnlock.FixedUnlocksPresented);
			Assert.IsTrue(ShopSettleMode.Active);

			// Once obtained, the remaining unlock count is 0 even though FixedUnlockIds still lists it.
			MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.DirectedPackId);
			packPanel.SetActive(true);
			InvokePrivate(mode, "RenderPick");

			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			Assert.IsFalse(packPanel.activeSelf);
			Assert.IsTrue(ShopSettleMode.Active);
			Assert.AreSame(withUnlock, MetaProgressStore.PendingSettlement);
		}
	}

	[Test]
	public void RetryRenderPick_AtRetryCap_FallsBackToNonRecursiveScreen()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanel);
			var session = NewSession(2, 2, MetaFixedUnlockCatalog.DirectedPackId);
			MetaProgressStore.PendingSettlement = session;
			SetPrivateField(mode, "_session", session);
			SetPrivateField(mode, "_renderRetryDepth", 2);

			InvokePrivate(mode, "RetryRenderPick");

			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			Assert.IsTrue(ShopSettleMode.Active);
			Assert.AreSame(session, MetaProgressStore.PendingSettlement);

			SetPrivateField(mode, "_renderRetryDepth", 2);
			session.FixedUnlockIds.Clear();
			packPanel.SetActive(true);
			InvokePrivate(mode, "RetryRenderPick");

			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsFalse(packPanel.activeSelf);
			Assert.IsTrue(ShopSettleMode.Active);
		}
	}

	[Test]
	public void PendingSettlement_SurvivesReloadAndPartialFlip_ResumingOnlyRemainingTiles()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode firstMode = box.CreateMode(out GameObject firstPanel);
			var session = NewSession(2, 2, MetaFixedUnlockCatalog.DirectedPackId, MetaFixedUnlockCatalog.GoldPackId);
			session.Picks[0].Claimed = true;
			session.Picks[1].Claimed = true;
			MetaProgressStore.PendingSettlement = session;
			SetPrivateField(firstMode, "_session", session);
			InvokePrivate(firstMode, "RenderPick");
			Assert.IsTrue(session.FixedUnlocksPresented);

			// Player flips the first tile (obtains it), then quits before flipping the second.
			Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(session, MetaProgressStore.Current,
				MetaFixedUnlockCatalog.DirectedPackId));
			Assert.IsTrue(MetaProgressStore.PendingSettlement.AllClaimed);

			// Simulate process restart: drop all in-memory store state while keeping the temp file path.
			MetaProgressStore.OverrideFilePathForTests = box.TempPath;
			MetaSettleSession restored = MetaProgressStore.PendingSettlement;
			Assert.IsNotNull(restored, "PendingSettlement must round-trip from meta_progress.json");
			Assert.AreEqual(2, restored.CurrentPick);
			Assert.IsTrue(restored.AllClaimed);
			Assert.IsTrue(restored.Picks[0].Claimed && restored.Picks[1].Claimed);
			Assert.IsTrue(restored.FixedUnlocksPresented, "mount flag persists across restart");
			Assert.AreEqual(session.FixedUnlockIds, restored.FixedUnlockIds);
			Assert.IsTrue(MetaProgressStore.Current.fixedUnlocks.Contains(MetaFixedUnlockCatalog.DirectedPackId),
				"the flipped unlock stays obtained after restart");

			// Fresh ShopSettleMode instance (as TryActivate on re-entering the shop produces).
			ShopSettleMode resumedMode = box.CreateMode(out GameObject resumedPanel);
			SetPrivateField(resumedMode, "_session", restored);
			InvokePrivate(resumedMode, "RenderPick");

			List<string> remaining = InvokePrivate<List<string>>(resumedMode, "PendingFixedUnlockIds");
			CollectionAssert.AreEqual(new List<string> { MetaFixedUnlockCatalog.GoldPackId }, remaining,
				"resume ignores FixedUnlocksPresented and re-presents only the un-obtained tile");
			Assert.IsTrue(ShopSettleMode.Active);
			Assert.AreSame(restored, MetaProgressStore.PendingSettlement);
			Assert.IsFalse(MetaProgressStore.Current.fixedUnlocks.Contains(MetaFixedUnlockCatalog.GoldPackId));

			// Explicit clear (what Exit does) persists null to disk across a second reload.
			MetaProgressStore.PendingSettlement = null;
			MetaProgressStore.OverrideFilePathForTests = box.TempPath;
			Assert.IsNull(MetaProgressStore.PendingSettlement,
				"setting PendingSettlement = null persists explicit JSON null to disk");
		}
	}

	[Test]
	public void ShowNoPackOrUnlockReveal_PrefersRemainingUnlocksOverNoPack()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out GameObject packPanel);
			var session = NewSession(2, 2, MetaFixedUnlockCatalog.GoldPackId);
			MetaProgressStore.PendingSettlement = session;
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "ShowNoPackOrUnlockReveal");
			Assert.IsTrue(session.FixedUnlocksPresented, "remaining unlocks take the unlock reveal path");
			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));

			MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.GoldPackId);
			packPanel.SetActive(true);
			session.FixedUnlocksPresented = false;
			InvokePrivate(mode, "ShowNoPackOrUnlockReveal");
			Assert.IsFalse(packPanel.activeSelf);
			Assert.IsTrue(GetPrivateField<bool>(mode, "_endState"));
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			Assert.IsFalse(session.FixedUnlocksPresented, "no pending unlocks leaves ShowNoPack path");
			Assert.IsFalse(ShopSettleMode.RevealDimVisible, "NoPack after unlock reveal drops the dim");
			SpriteRenderer leftoverDim = GetPrivateField<SpriteRenderer>(mode, "_dim");
			if (leftoverDim != null) Assert.AreEqual(0f, leftoverDim.color.a, 1e-4f);
			Assert.IsTrue(ShopSettleMode.Active);
		}
	}

	[Test]
	public void Exit_WhenInactive_IsNoOpAndLeavesPendingSettlementUntouched()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out _);
			var session = NewSession(1, 0, MetaFixedUnlockCatalog.DirectedPackId);
			MetaProgressStore.PendingSettlement = session;
			SetShopStaticProperty("Active", false);
			Assert.IsFalse(ShopSettleMode.Active);

			mode.Exit();

			Assert.AreSame(session, MetaProgressStore.PendingSettlement);
			Assert.IsFalse(session.Committed);
		}
	}

	[Test]
	public void ConfirmSlotWorldY_SitsBelowSpreadInsideViewport_AndClampsToBottomMargin()
	{
		float halfConfirm = 0.85f * 0.5f;
		float spreadScale = 1.5f;
		float spreadBottom = 0f - CardFaceHeightFactorForTest * spreadScale * 0.5f;

		float y = ShopSettleMode.ConfirmSlotWorldY(0f, spreadScale, 0.85f, 0.5f, -6.06f, 0.5f);
		Assert.Less(y + halfConfirm, spreadBottom, "confirm button sits below the spread cards");
		Assert.GreaterOrEqual(y - halfConfirm, -6.06f + 0.5f - 1e-4f, "confirm button stays inside viewport");

		float tinyY = ShopSettleMode.ConfirmSlotWorldY(0f, spreadScale, 0.85f, 0.5f, -4.5f, 0.5f);
		Assert.AreEqual(-4.5f + 0.5f + halfConfirm, tinyY, 1e-4f, "tight viewport clamps to bottom margin");

		float scrolledY = ShopSettleMode.ConfirmSlotWorldY(20f, spreadScale, 0.85f, 0.5f, 20f - 6.06f, 0.5f);
		Assert.AreEqual(y + 20f, scrolledY, 1e-4f, "placement follows camera center Y");
	}

	[Test]
	public void PositionRevealConfirmButton_UsesFittedRevealSpreadScale()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out _);
			Transform stage = GetPrivateField<Transform>(mode, "_stage");
			var confirmGo = new GameObject("TestRevealConfirmButton");
			confirmGo.transform.SetParent(stage, false);
			var button = confirmGo.AddComponent<PhysButton>();
			SetPrivateField(mode, "_confirmButton", button);

			const float baseScale = 1.5f;
			float viewport = 2f * 6.06f * 16f / 9f;
			ShopSettleMode.SpreadFitFor(8, baseScale, 0.26f, viewport, 0.5f,
				out float fittedScale, out _);
			Assert.Less(fittedScale, baseScale);

			SetPrivateField(mode, "_revealCenter", Vector3.zero);
			SetPrivateField(mode, "_revealOrthoSize", 6.06f);
			SetPrivateField(mode, "_revealSpreadScale", fittedScale);
			InvokePrivate(mode, "PositionRevealConfirmButton");

			float expectedWorldY = ShopSettleMode.ConfirmSlotWorldY(0f, fittedScale,
				mode.layout.confirmHeight, mode.layout.confirmGapBelowSpread, -6.06f, mode.layout.confirmBottomMargin);
			float unscaledWorldY = ShopSettleMode.ConfirmSlotWorldY(0f, baseScale,
				mode.layout.confirmHeight, mode.layout.confirmGapBelowSpread, -6.06f, mode.layout.confirmBottomMargin);
			Assert.AreEqual(expectedWorldY - stage.position.y, button.transform.localPosition.y, 1e-4f);
			Assert.Greater(Mathf.Abs(expectedWorldY - unscaledWorldY), 0.1f,
				"test setup distinguishes fitted scale from base scale");
			Assert.GreaterOrEqual(button.transform.localPosition.y - 0.75f, -6.06f + mode.layout.confirmBottomMargin - 1e-3f);
		}
	}

	[Test]
	public void ShowRevealDim_DimsAboveChrome_KeepsLeaveSuppressed_AndLightsBottomConfirmOnlyWhenFlipped()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out _);
			PhysButton leave = WireTestLeaveButton(mode);
			SetPrivateField(mode, "_session", NewSession(2, 1));
			SetPrivateField(mode, "_endState", false);

			InvokePrivate<object>(mode, "ShowRevealDim", new Vector3(0f, 0.5f, 0f), 6.06f, 1.6f);

			Assert.IsTrue(ShopSettleMode.RevealDimVisible);
			SpriteRenderer dim = GetPrivateField<SpriteRenderer>(mode, "_dim");
			Assert.IsNotNull(dim);
			Assert.Greater(dim.sortingOrder, 0, "reveal dim sorts above sortingOrder-0 chrome/panels");
			Assert.IsTrue(leave.IsDisabled);
			Assert.IsTrue(leave.IsInputSuppressed);
			Assert.AreEqual("离开商店", leave.label.text);

			PhysButton confirm = GetPrivateField<PhysButton>(mode, "_confirmButton");
			Assert.IsNotNull(confirm);
			Assert.IsTrue(confirm.gameObject.activeInHierarchy);
			Assert.IsTrue(confirm.IsDisabled, "confirm stays disabled until every spread card flips");
			SpriteRenderer confirmFace = confirm.transform.Find("Visual/Face").GetComponent<SpriteRenderer>();
			Assert.AreEqual(GameColorPalette.CardFaceDimColor, confirmFace.color, "disabled confirm uses dim face");
			Assert.AreEqual("下一卡包", confirm.label.text);
			Assert.AreEqual(string.Empty, confirm.hoverText, "hover swap must never overwrite dynamic label");
			Assert.IsNotNull(confirm.GetComponent<BoxCollider2D>());
			Assert.Greater(confirmFace.sortingOrder, dim.sortingOrder, "confirm button face draws above dim");

			SetPrivateField(mode, "_spreadTotal", 2);
			SetPrivateField(mode, "_flipped", 0);
			InvokePrivate(mode, "OnCardFlipped");
			Assert.IsTrue(confirm.IsDisabled, "partial flip keeps confirm disabled");
			Assert.IsFalse(GetPrivateField<bool>(mode, "_forwardReady"));

			InvokePrivate(mode, "OnCardFlipped");
			Assert.IsFalse(confirm.IsDisabled);
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			Assert.AreEqual(GameColorPalette.ButtonFaceColor, confirmFace.color, "enabled confirm restores white face");
			Assert.AreEqual("下一卡包", confirm.label.text);
			Assert.IsTrue(leave.IsDisabled && leave.IsInputSuppressed,
				"reveal forward never re-opens the top-left leave button");
			Assert.AreEqual("离开商店", leave.label.text);

			InvokePrivate(mode, "OnForward");

			Assert.IsTrue(ShopSettleMode.Active);
			Assert.IsFalse(GetPrivateField<bool>(mode, "_exitScheduled"));
			Assert.IsFalse(confirm.gameObject.activeSelf, "PickWalk after reveal hides confirm");
			Assert.IsTrue(leave.IsDisabled);
			Assert.IsFalse(leave.IsInputSuppressed, "non-dim PickWalk restores leave hover deny");
			Assert.AreEqual("离开商店", leave.label.text);
		}
	}

	[Test]
	public void ShowFixedUnlockReveal_HeadlessFallback_UsesUnifiedDimAndBottomConfirmStartNewRun()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out _);
			PhysButton leave = WireTestLeaveButton(mode);
			var session = NewSession(2, 2, MetaFixedUnlockCatalog.DirectedPackId);
			MetaProgressStore.PendingSettlement = session;
			SetPrivateField(mode, "_session", session);

			InvokePrivate(mode, "RenderPick");

			Assert.IsTrue(ShopSettleMode.RevealDimVisible, "zero-spawn unlock fallback also uses dim");
			Assert.IsNotNull(GetPrivateField<SpriteRenderer>(mode, "_dim"));
			Assert.IsTrue(GetPrivateField<bool>(mode, "_forwardReady"));
			PhysButton confirm = GetPrivateField<PhysButton>(mode, "_confirmButton");
			Assert.IsNotNull(confirm);
			Assert.IsTrue(confirm.gameObject.activeInHierarchy);
			Assert.IsFalse(confirm.IsDisabled);
			Assert.AreEqual("开始新局", confirm.label.text);
			Assert.IsTrue(leave.IsDisabled && leave.IsInputSuppressed);
			Assert.AreEqual("离开商店", leave.label.text);
			Assert.IsTrue(session.FixedUnlocksPresented);
			Assert.IsFalse(MetaProgressStore.Current.fixedUnlocks.Contains(MetaFixedUnlockCatalog.DirectedPackId));
		}
	}

	[Test]
	public void ShowNoPack_KeepsUndimmed_HidesConfirm_AndEnablesTopLeftStartNewRun()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out _);
			PhysButton leave = WireTestLeaveButton(mode);
			InvokePrivate<object>(mode, "ShowRevealDim", Vector3.zero, 6f, 1.6f);
			PhysButton confirm = GetPrivateField<PhysButton>(mode, "_confirmButton");
			Assert.IsNotNull(confirm);

			InvokePrivate(mode, "ShowNoPack");

			Assert.IsFalse(ShopSettleMode.RevealDimVisible);
			Assert.AreEqual(0f, GetPrivateField<SpriteRenderer>(mode, "_dim").color.a, 1e-4f);
			Assert.IsFalse(confirm.gameObject.activeSelf);
			Assert.IsFalse(leave.IsDisabled);
			Assert.IsFalse(leave.IsInputSuppressed);
			Assert.AreEqual("开始新局", leave.label.text);
		}
	}

	[Test]
	public void OptionsSortingBoost_IsIdempotent_RestoresExactOrders_AndSurvivesDestroyedRenderers()
	{
		using (var box = new SettleEditModeSandbox())
		{
			ShopSettleMode mode = box.CreateMode(out _);
			Transform root = new GameObject("SyntheticOptions").transform;
			root.SetParent(mode.transform, false);
			int[] originals = { -2, 0, 7 };
			var renderers = new SpriteRenderer[3];
			for (int i = 0; i < originals.Length; i++)
			{
				var go = new GameObject("R" + i, typeof(SpriteRenderer));
				go.transform.SetParent(root, false);
				renderers[i] = go.GetComponent<SpriteRenderer>();
				renderers[i].sortingOrder = originals[i];
			}

			mode.ApplyOptionsSortingBoost(root);
			int step = renderers[0].sortingOrder - originals[0];
			Assert.Greater(step, 20);
			Assert.AreEqual(originals[2] + step, renderers[2].sortingOrder, "uniform step");

			mode.ApplyOptionsSortingBoost(root);
			mode.ApplyOptionsSortingBoost(root);
			for (int i = 0; i < originals.Length; i++)
				Assert.AreEqual(originals[i] + step, renderers[i].sortingOrder,
					"repeated boost stays a single step");

			UnityEngine.Object.DestroyImmediate(renderers[2].gameObject);
			Assert.DoesNotThrow(() => mode.RestoreOptionsButtonSorting());
			Assert.AreEqual(originals[0], renderers[0].sortingOrder);
			Assert.AreEqual(originals[1], renderers[1].sortingOrder);
			Assert.DoesNotThrow(() => mode.RestoreOptionsButtonSorting());
		}
	}

	private const float CardFaceHeightFactorForTest = 4.7f;

	private static PhysButton WireTestLeaveButton(ShopSettleMode mode, string restLabel = "离开商店")
	{
		Transform stage = GetPrivateField<Transform>(mode, "_stage");
		TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts & Materials/RobotoCondensed-Bold SDF");
		PhysButton button = ShopWorldWidgets.CreateWorldButton(
			stage != null ? stage : mode.transform, "TestLeaveButton", font, TestButtonSprite(), restLabel,
			0f, 5f, 2.6f, 0.8f, 4f, 0.08f, 0.16f, out TMPro.TextMeshPro labelTmp);
		button.label = labelTmp;
		SetPrivateField(mode, "_leaveButton", button);
		SetPrivateField(mode, "_leaveLabelRest", restLabel);
		SetPrivateField(mode, "_leaveWasDisabled", false);
		return button;
	}

	private static Sprite _testButtonSprite;

	private static Sprite TestButtonSprite()
	{
		if (_testButtonSprite == null)
			_testButtonSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f),
				new Vector2(0.5f, 0.5f), 4f, 0, SpriteMeshType.FullRect, new Vector4(1f, 1f, 1f, 1f));
		return _testButtonSprite;
	}

	private static MetaSettleSession NewSession(int pickCount, int currentPick, params string[] fixedIds)
	{
		var session = new MetaSettleSession
		{
			CurrentPick = currentPick,
			PicksGranted = pickCount,
			FirstPickIndex = 1
		};
		for (int i = 0; i < pickCount; i++)
		{
			var pick = new MetaSettlePick { Claimed = i < currentPick };
			pick.Row.Add(new MetaOffer { Kind = MetaOfferKind.Mixed });
			session.Picks.Add(pick);
		}
		if (fixedIds != null) session.FixedUnlockIds.AddRange(fixedIds);
		return session;
	}

	private static void SetPrivateField(object target, string name, object value)
	{
		FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(field, "missing instance field " + name);
		field.SetValue(target, value);
	}

	private static void SetShopStaticProperty(string name, object value)
	{
		PropertyInfo prop = typeof(ShopSettleMode).GetProperty(name, BindingFlags.Static | BindingFlags.Public);
		Assert.IsNotNull(prop, "missing static property " + name);
		prop.GetSetMethod(true).Invoke(null, new[] { value });
	}

	private static T GetPrivateField<T>(object target, string name)
	{
		FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(field, "missing instance field " + name);
		return (T)field.GetValue(target);
	}

	private static void InvokePrivate(object target, string name)
	{
		InvokePrivate<object>(target, name);
	}

	private static T InvokePrivate<T>(object target, string name, params object[] args)
	{
		MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(method, "missing instance method " + name);
		try
		{
			object result = method.Invoke(target, args != null && args.Length > 0 ? args : null);
			return result is T ? (T)result : default(T);
		}
		catch (TargetInvocationException e)
		{
			throw e.InnerException ?? e;
		}
	}

	/// <summary>
	/// Isolates store persistence to a unique temp file, sets ShopUXManager.Instance = null so spawn
	/// helpers short-circuit before instantiating prefabs, and restores every touched static/field.
	/// </summary>
	private sealed class SettleEditModeSandbox : IDisposable
	{
		private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;

		private readonly string _tempDir;
		private readonly List<UnityEngine.Object> _cleanup = new List<UnityEngine.Object>();
		private readonly string _previousOverride;
		private readonly MetaProgress _previousCurrent;
		private readonly bool _previousLoaded;
		private readonly MetaSettleSession _previousPending;
		private readonly bool _previousMetaSandboxActive;
		private readonly int _previousShopGateBlocks;
		private readonly ShopUXManager _previousUx;
		private readonly ShopSettleMode _previousMe;
		private readonly bool _previousActive;
		private readonly float? _previousDeckTop;
		private readonly float? _previousUpgradesTop;
		private readonly bool _previousIgnoreLogs;

		public readonly MetaConfigSO Cfg;
		public readonly DeckSO RewardPool;
		public readonly string RewardCardId = "module_b_test_reward_card";
		public string TempPath { get { return Path.Combine(_tempDir, "meta_progress.json"); } }

		public SettleEditModeSandbox()
		{
			_previousOverride = GetStoreField<string>("_overridePath");
			_previousCurrent = GetStoreField<MetaProgress>("_current");
			_previousLoaded = GetStoreField<bool>("_loaded");
			_previousPending = GetStoreField<MetaSettleSession>("_pendingSettlement");
			_previousMetaSandboxActive = GetStaticField<bool>(typeof(MetaTestSandbox), "_active");
			_previousShopGateBlocks = GetStaticField<int>(typeof(ShopInputGate), "_blockCount");
			_previousUx = ShopUXManager.Instance;
			_previousMe = ShopSettleMode.Me;
			_previousActive = ShopSettleMode.Active;
			_previousDeckTop = ShopUXManager.SettleDeckPanelTopY;
			_previousUpgradesTop = ShopUXManager.SettleUpgradesPanelTopY;
			_previousIgnoreLogs = LogAssert.ignoreFailingMessages;

			_tempDir = Path.Combine(Path.GetTempPath(), "OneDeckShopSettleTests_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(_tempDir);

			// Point at the temp file FIRST so Current/Save/PendingSettlement can never touch real save data.
			MetaProgressStore.OverrideFilePathForTests = TempPath;
			var progress = new MetaProgress();
			MetaProgressStore.Replace(progress);
			SetStaticField(typeof(MetaTestSandbox), "_active", true);
			SetStaticField(typeof(ShopInputGate), "_blockCount", 0);
			ShopUXManager.Instance = null;
			LogAssert.ignoreFailingMessages = true;
			MetaPoolProvider.ResetForTests();

			Cfg = Track(ScriptableObject.CreateInstance<MetaConfigSO>());
			var cardGo = Track(new GameObject("ModuleBTestRewardCard"));
			CardScript card = cardGo.AddComponent<CardScript>();
			card.cardTypeID = RewardCardId;
			card.rarity = EnumStorage.Rarity.Rare;
			card.isStartCard = false;
			card.utilityKind = EnumStorage.UtilityKind.None;
			card.reservedTag = EnumStorage.Tag.None;
			RewardPool = Track(ScriptableObject.CreateInstance<DeckSO>());
			RewardPool.deck = new List<GameObject> { cardGo };
			MetaPoolProvider.ResetForTests();
		}

		public ShopSettleMode CreateMode(out GameObject packPanelGo)
		{
			var root = Track(new GameObject("ShopSettleMode_EditModeTest"));
			var mode = root.AddComponent<ShopSettleMode>();
			Transform stage = new GameObject("Stage").transform;
			stage.SetParent(root.transform, false);
			packPanelGo = Track(new GameObject("SettleTestPackPanel", typeof(SpriteRenderer)));
			packPanelGo.SetActive(false);

			SetPrivateField(mode, "_stage", stage);
			SetPrivateField(mode, "_packPanel", packPanelGo.GetComponent<SpriteRenderer>());
			SetPrivateField(mode, "_sz", Vector3.one * 0.8f);
			SetPrivateField(mode, "_cfg", Cfg);
			SetPrivateField(mode, "_pool", RewardPool);
			SetPrivateField(mode, "_stageOk", true);
			SetPrivateField(mode, "_panelShown", true);
			SetPrivateField(mode, "_endState", false);
			SetPrivateField(mode, "_forwardReady", false);
			SetPrivateField(mode, "_exitScheduled", false);
			SetShopStaticProperty("Me", mode);
			SetShopStaticProperty("Active", true);
			return mode;
		}

		public void Dispose()
		{
			try { SetShopStaticProperty("Active", false); } catch { }
			for (int i = _cleanup.Count - 1; i >= 0; i--)
			{
				UnityEngine.Object obj = _cleanup[i];
				if (obj == null) continue;
				if (obj is GameObject go && go.activeSelf) go.SetActive(false);
				UnityEngine.Object.DestroyImmediate(obj);
			}
			_cleanup.Clear();

			try
			{
				SetStoreField("_current", _previousCurrent);
				SetStoreField("_loaded", _previousLoaded);
				SetStoreField("_overridePath", _previousOverride);
				SetStoreField("_pendingSettlement", _previousPending);
				SetStaticField(typeof(MetaTestSandbox), "_active", _previousMetaSandboxActive);
				SetStaticField(typeof(ShopInputGate), "_blockCount", _previousShopGateBlocks);
				ShopUXManager.Instance = _previousUx;
				SetShopStaticProperty("Me", _previousMe);
				SetShopStaticProperty("Active", _previousActive);
				ShopUXManager.SettleDeckPanelTopY = _previousDeckTop;
				ShopUXManager.SettleUpgradesPanelTopY = _previousUpgradesTop;
				LogAssert.ignoreFailingMessages = _previousIgnoreLogs;
				MetaPoolProvider.ResetForTests();
			}
			finally
			{
				try
				{
					if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
				}
				catch (Exception e)
				{
					Debug.LogWarning("[ShopSettleModeTests] temp cleanup skipped: " + e.Message);
				}
			}
		}

		private T Track<T>(T obj) where T : UnityEngine.Object
		{
			_cleanup.Add(obj);
			return obj;
		}

		private static T GetStoreField<T>(string name)
		{
			return (T)typeof(MetaProgressStore).GetField(name, StaticPrivate).GetValue(null);
		}

		private static void SetStoreField(string name, object value)
		{
			typeof(MetaProgressStore).GetField(name, StaticPrivate).SetValue(null, value);
		}

		private static T GetStaticField<T>(Type type, string name)
		{
			return (T)type.GetField(name, StaticPrivate).GetValue(null);
		}

		private static void SetStaticField(Type type, string name, object value)
		{
			type.GetField(name, StaticPrivate).SetValue(null, value);
		}
	}
}
