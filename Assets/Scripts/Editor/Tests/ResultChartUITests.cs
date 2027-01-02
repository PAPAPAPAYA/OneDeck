using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// EditMode tests for the Phase 2 chart UI components (plan-result-stats-port §3/§5):
/// tab pills + the single global scale pill (raised/pressed styles, fixed 刻度切换 label),
/// chart card legends/totals/labels with the no-"×N" copy contract and own-scale rescale,
/// hero band outcome colors + end values + ruled-out element absence, and the line chart
/// mesh population. UI is built at runtime in a preview scene like ResultStatsPanelTests.
/// </summary>
public class ResultChartUITests : HeadlessCombatTestFixture
{
	private ResultStatsPanel _pagePanel;

	[TearDown]
	public void TearDownPagePanel()
	{
		// The page root is created in the ACTIVE scene; a failed assert before Clear() would
		// otherwise leak it into GameScene and the next run's mandatory SaveOpenScenes.
		if (_pagePanel != null) _pagePanel.Clear();
	}

	private static ChartSeries MakeSeries(string name, int copies, float total, params float[] cumulative)
	{
		return new ChartSeries { displayName = name, copies = copies, total = total, cumulative = cumulative };
	}

	private static ChartMetricGroup MakeGroup()
	{
		var group = new ChartMetricGroup { label = "触发", sharedYMax = 10f, youOwnYMax = 10f, enemyOwnYMax = 4f };
		group.you.Add(MakeSeries("司悼人", 1, 10f, 2f, 6f, 10f));
		group.you.Add(MakeSeries("牧羊人", 1, 6f, 1f, 3f, 6f));
		group.enemy.Add(MakeSeries("血祭", 1, 4f, 4f, 4f, 4f));
		group.youTotal = 16f;
		group.enemyTotal = 4f;
		return group;
	}

	[Test]
	public void Tabs_FivePillsPlusScalePill_ClickDrivesPressedStyleAndCallback()
	{
		int changed = -99;
		int scaleToggles = 0;
		var labels = new[] { "伤害", "埋葬", "复活", "频率", "强化" };
		var tabs = ResultChartTabs.Create(CreateGameObject("Tabs").transform, labels, null,
			new Vector2(140f, 44f), 56f, i => changed = i, () => scaleToggles++);

		Assert.AreEqual(5, tabs.transform.Find("TabsRow").childCount, "five tab pills");
		Assert.IsNotNull(tabs.ScaleButton, "one global scale pill");
		Assert.AreEqual("刻度切换", tabs.ScaleButton.label.text, "scale label is fixed four characters (ruling 16)");

		tabs.ScaleButton.button.onClick.Invoke();
		Assert.AreEqual(1, scaleToggles, "scale pill fires the toggle callback");
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, tabs.ScaleButton.face.color,
			"scale pill carries no pressed state (charts are the feedback)");
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, tabs.ScaleButton.label.color,
			"scale pill keeps the resting ink label");

		tabs.transform.Find("TabsRow").GetChild(2).GetComponent<Button>().onClick.Invoke();
		Assert.AreEqual(2, changed, "tab click reports its index");
		Assert.AreEqual(2, tabs.ActiveTab);
		var pressedPill = tabs.transform.Find("TabsRow").GetChild(2);
		var pressedFace = pressedPill.Find("Face").GetComponent<Image>();
		Assert.AreEqual(GameColorPalette.StartCardColor, pressedFace.color,
			"selected tab uses the StartCard gold face (ruling 2026-12-19)");
		Assert.AreNotEqual(GameColorPalette.ResultChartInkColor, pressedFace.color,
			"selected tab no longer uses the old ink-chip face");
		var pressedLabel = pressedPill.Find("Face/Label").GetComponent<TMP_Text>();
		Assert.AreEqual(GameColorPalette.StartCardTextColor, pressedLabel.color,
			"selected tab label uses the StartCard navy text colour");
		var unpressedPill = tabs.transform.Find("TabsRow").GetChild(0);
		var unpressedFace = unpressedPill.Find("Face").GetComponent<Image>();
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, unpressedFace.color,
			"unselected tabs stay raised on the shared ButtonFace slot (12-12 game-button style)");
		var unpressedLabel = unpressedPill.Find("Face/Label").GetComponent<TMP_Text>();
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, unpressedLabel.color,
			"unselected label keeps the ink text colour");
		// Selection is a highlight, not a press: identical face rect and size, no shrink/offset.
		var pressedFaceRect = (RectTransform)pressedFace.transform;
		var unpressedFaceRect = (RectTransform)unpressedFace.transform;
		Assert.AreEqual(unpressedFaceRect.offsetMin, pressedFaceRect.offsetMin,
			"active face keeps the raised lift (no shrink)");
		Assert.AreEqual(unpressedFaceRect.offsetMax, pressedFaceRect.offsetMax,
			"active face keeps the raised lift (no shrink)");
		Assert.AreEqual(unpressedFaceRect.rect.size, pressedFaceRect.rect.size,
			"active face keeps the neighbour pill's size");
		// The shadow stays visible as depth AND as the root raycast target (click gate).
		var pressedShadow = pressedPill.GetComponent<Image>();
		var unpressedShadow = unpressedPill.GetComponent<Image>();
		Assert.IsTrue(pressedShadow.enabled, "active pill keeps its root raycast target");
		Assert.AreEqual(GameColorPalette.ButtonShadowColor, pressedShadow.color, "active pill shadow uses ButtonShadowColor");
		Assert.IsTrue(unpressedShadow.enabled, "raised pill shadow stays enabled");
		Assert.AreEqual(GameColorPalette.ButtonShadowColor, unpressedShadow.color, "raised pill shadow is visible");
	}

	[Test]
	public void ChartCard_RendersLegendsHeadersFootnote_AndNoXnAnywhere()
	{
		var group = MakeGroup();
		var card = ResultChartCard.Create(CreateGameObject("Card").transform, group, "", null,
			new Vector2(900f, 520f), 3, 1); // footnotes ruled out entirely (12-12)

		Assert.AreEqual("触发", card.GroupLabel.text);
		Assert.IsFalse(card.GroupLabel.text.Contains("×N"), "labels never carry ×N (ruling 13)");

		var youChart = card.ColumnCharts[0];
		var enemyChart = card.ColumnCharts[1];
		Assert.AreEqual(10f, youChart.valueMax, "card opens on the shared scale");
		Assert.AreEqual(2, card.LegendItemCount(0), "you column: two contributors");
		Assert.AreEqual(1, card.LegendItemCount(1), "enemy column: one contributor");

		var youHeader = card.ColumnHeaders[0].text;
		StringAssert.Contains("我方", youHeader);
		StringAssert.Contains("16", youHeader, "column header carries the full side total");
		var enemyHeader = card.ColumnHeaders[1].text;
		StringAssert.Contains("敌方", enemyHeader);
		StringAssert.Contains("4", enemyHeader);

		Assert.AreEqual("", card.Footnote.text, "footnotes ruled out entirely (12-12 feedback)");
		var allTexts = card.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text);
		Assert.IsTrue(allTexts.All(t => !t.Contains("×N")), "no ×N anywhere in the card");
	}

	[Test]
	public void ChartCard_SetOwnScale_RescalesColumns()
	{
		var card = ResultChartCard.Create(CreateGameObject("CardOwn").transform, MakeGroup(), "全场触发 20 次", null,
			new Vector2(900f, 520f), 3, 1);

		card.SetOwnScale(true);
		Assert.AreEqual(10f, card.ColumnCharts[0].valueMax, "you keeps its own max");
		Assert.AreEqual(4f, card.ColumnCharts[1].valueMax, "enemy rescues its own shape (ruling 16 motivation)");

		card.SetOwnScale(false);
		Assert.AreEqual(10f, card.ColumnCharts[0].valueMax);
		Assert.AreEqual(10f, card.ColumnCharts[1].valueMax, "shared scale = max across both sides");
	}

	[Test]
	public void ChartCard_LegendWrapsAtColumnWidth()
	{
		var group = new ChartMetricGroup { label = "触发", sharedYMax = 1f, youOwnYMax = 1f, enemyOwnYMax = 1f };
		for (int i = 0; i < 12; i++)
		{
			group.you.Add(MakeSeries("长名称贡献者" + i, 1, 1f, 1f));
		}
		group.enemy.Add(MakeSeries("敌", 1, 1f, 1f));
		var card = ResultChartCard.Create(CreateGameObject("CardWrap").transform, group, "footnote", null,
			new Vector2(900f, 560f), 1, 1);

		Assert.AreEqual(12, card.LegendItemCount(0), "all twelve contributors get legend items");
		var rows = card.transform.Find("Face/Group_0_触发/Column_我方/LegendRows").childCount; // multi-group card adds the block layer
		Assert.GreaterOrEqual(rows, 2, "narrow column wraps into multiple legend rows");
	}

	[Test]
	public void ChartCard_WrappedLegend_KeepsTicksAboveNextGroupLabel()
	{
		// VISUAL-FIX(2026-12-12): group 0's ticks used to cross into group 1's title when a
		// legend wrapped; the tick band is now reserved inside the block (top pivot + TicksHeight).
		var wrapped = new ChartMetricGroup { label = "", sharedYMax = 10f, youOwnYMax = 10f, enemyOwnYMax = 10f };
		for (int i = 0; i < 14; i++)
		{
			wrapped.you.Add(MakeSeries("LongNameContributor" + i, 1, 1f, 1f, 1f, 1f));
		}
		wrapped.enemy.Add(MakeSeries("Enemy", 1, 1f, 1f, 1f, 1f));
		var next = new ChartMetricGroup { label = "自伤", sharedYMax = 4f, youOwnYMax = 4f, enemyOwnYMax = 4f };
		next.you.Add(MakeSeries("SelfDamage", 1, 4f, 4f));
		next.enemy.Add(MakeSeries("Enemy", 1, 4f, 4f));

		var card = ResultChartCard.CreateGroups(CreateGameObject("CardWrappedTicks").transform,
			new List<ChartMetricGroup> { wrapped, next }, "", null, new Vector2(900f, 620f), 1, 5);
		var cardRect = (RectTransform)card.transform;
		Assert.Greater(card.UsedHeight, 620f, "a wrapped legend grows the card (12-12 constant-chart-height rule)");

		var nextLabel = (RectTransform)cardRect.Find("Face/Group_1_自伤/GroupLabel");
		Assert.IsNotNull(nextLabel, "second group label exists");
		float nextLabelTop = WorldCorners(nextLabel)[1].y;
		int checkedTicks = 0;
		foreach (var side in new[] { "我方", "敌方" })
		{
			var chart = cardRect.Find("Face/Group_0_/Column_" + side + "/Chart");
			Assert.IsNotNull(chart, "first group's " + side + " chart exists");
			foreach (var tick in chart.GetComponentsInChildren<TMP_Text>(true).Where(t => t.name.StartsWith("Tick_")))
			{
				float tickBottom = WorldCorners((RectTransform)tick.transform)[0].y;
				Assert.GreaterOrEqual(tickBottom, nextLabelTop + 1f,
					"tick " + tick.text + " (" + side + ") must stay above the next group's label");
				checkedTicks++;
			}
		}
		Assert.Greater(checkedTicks, 0, "ticks were built");
	}

	[Test]
	public void ChartCard_LastGroupTicks_StayInsideFaceAndFootnoteBand()
	{
		var card = ResultChartCard.Create(CreateGameObject("CardLastTicks").transform, MakeGroup(), "", null,
			new Vector2(900f, 560f), 3, 1);
		var cardRect = (RectTransform)card.transform;
		var faceRect = (RectTransform)cardRect.Find("Face");
		Assert.IsNotNull(faceRect, "face exists");
		float faceBottom = WorldCorners(faceRect)[0].y;
		int checkedTicks = 0;
		foreach (var side in new[] { "我方", "敌方" })
		{
			var chart = cardRect.Find("Face/Group_0_触发/Column_" + side + "/Chart");
			Assert.IsNotNull(chart, side + " chart exists");
			foreach (var tick in chart.GetComponentsInChildren<TMP_Text>(true).Where(t => t.name.StartsWith("Tick_")))
			{
				float tickBottom = WorldCorners((RectTransform)tick.transform)[0].y;
				// The footnote band is 34 + the 8px face inset; the fixed band leaves >= 40px.
				Assert.GreaterOrEqual(tickBottom, faceBottom + 20f, "last-group ticks stay inside the card face");
				checkedTicks++;
			}
		}
		Assert.Greater(checkedTicks, 0, "ticks were built");
	}

	private static Vector3[] WorldCorners(RectTransform rect)
	{
		var corners = new Vector3[4];
		rect.GetWorldCorners(corners);
		return corners;
	}

	[Test]
	public void HeroBand_OutcomeGlyphColors_FromPalette()
	{
		var trajectory = new List<HpSample>
		{
			new HpSample { round = 0, youHp = 50, enemyHp = 50, youMax = 50, enemyMax = 50 },
			new HpSample { round = 1, youHp = 44, enemyHp = 30, youMax = 50, enemyMax = 50 },
			new HpSample { round = 2, youHp = 40, enemyHp = 0, youMax = 50, enemyMax = 50 }
		};
		var win = ResultHeroBand.Create(CreateGameObject("HeroWin").transform, trajectory, 2, CombatOutcome.Win, null, new Vector2(900f, 150f));
		var loss = ResultHeroBand.Create(CreateGameObject("HeroLoss").transform, trajectory, 2, CombatOutcome.Loss, null, new Vector2(900f, 150f));
		var draw = ResultHeroBand.Create(CreateGameObject("HeroDraw").transform, trajectory, 2, CombatOutcome.DrawForced, null, new Vector2(900f, 150f));

		Assert.AreEqual("胜利", win.glyphText.text);
		Assert.AreEqual(GameColorPalette.OwnerCardColor, win.glyphText.color);
		Assert.AreEqual("失败", loss.glyphText.text);
		Assert.AreEqual(GameColorPalette.OpponentCardColor, loss.glyphText.color);
		Assert.AreEqual("平局", draw.glyphText.text);
		Assert.AreEqual(GameColorPalette.ResultChartDrawNeutralColor, draw.glyphText.color);
	}

	[Test]
	public void HeroBand_EndLabels_Ticks_AndRuledOutElements()
	{
		var trajectory = new List<HpSample>
		{
			new HpSample { round = 0, youHp = 50, enemyHp = 50, youMax = 50, enemyMax = 50 },
			new HpSample { round = 1, youHp = 44, enemyHp = 30, youMax = 50, enemyMax = 50 },
			new HpSample { round = 2, youHp = 40, enemyHp = 0, youMax = 50, enemyMax = 50 }
		};
		var hero = ResultHeroBand.Create(CreateGameObject("HeroEnds").transform, trajectory, 2, CombatOutcome.Win, null, new Vector2(900f, 150f), 2);

		Assert.AreEqual("40", hero.youEndLabel.text, "end labels show the raw final samples");
		Assert.AreEqual("0", hero.enemyEndLabel.text);
		Assert.AreEqual("50", hero.capLabel.text, "cap label = hpMax bare number");

		var tickTexts = hero.GetComponentsInChildren<TMP_Text>(true).Where(t => t.name.StartsWith("Tick_")).Select(t => t.text).ToList();
		CollectionAssert.AreEqual(new[] { "0", "1", "2" }, tickTexts, "bare-number ticks (no R prefix); adaptive step labels every round on a short combat");

		Assert.IsNull(hero.transform.Find("Reason"), "ruling 7: no reason line");
		Assert.IsNull(hero.transform.Find("Chips"), "ruling 6: no context chips");
		Assert.IsNull(hero.transform.Find("HpCaption"), "ruling 8: no HP caption");
	}

	[Test]
	public void HeroBand_HasNoPanelShadow_FaceFillsRoot()
	{
		var trajectory = new List<HpSample>
		{
			new HpSample { round = 0, youHp = 50, enemyHp = 50, youMax = 50, enemyMax = 50 },
			new HpSample { round = 1, youHp = 40, enemyHp = 30, youMax = 50, enemyMax = 50 }
		};
		var hero = ResultHeroBand.Create(CreateGameObject("HeroNoShadow").transform, trajectory, 1, CombatOutcome.Win, null, new Vector2(900f, 150f));

		Assert.IsNull(hero.GetComponent<Image>(), "hero band root is a plain container — no panel shadow Image");
		var faceRect = hero.transform.Find("Face") as RectTransform;
		Assert.IsNotNull(faceRect, "Face child exists");
		Assert.AreEqual(Vector2.zero, faceRect.offsetMin, "Face fills the root bottom — no shadow gap");
		Assert.AreEqual(Vector2.zero, faceRect.offsetMax, "Face fills the root right — no shadow gap");
		Assert.AreEqual(GameColorPalette.ResultPanelBgColor, faceRect.GetComponent<Image>().color, "Face keeps the opaque panel background");
	}

	[Test]
	public void LineChart_PopulatesMesh_ForSeriesAndAxis()
	{
		var go = CreateGameObject("Chart");
		go.AddComponent<CanvasRenderer>(); // EditMode AddComponent does not fire Awake, so
		                                   // the Awake-side CanvasRenderer guard never runs here
		var chart = go.AddComponent<ResultLineChartGraphic>();
		chart.drawZeroLine = true;
		chart.drawCapLine = true;
		chart.SetSeries(new List<(Color, float[])>
		{
			(Color.red, new float[] { 1f, 2f, 3f }),
			(Color.blue, new float[] { 0f, 1f, 2f })
		}, 3, 3f);
		Canvas.ForceUpdateCanvases();

		var mesh = chart.canvasRenderer.GetMesh();
		Assert.IsNotNull(mesh);
		Assert.Greater(mesh.vertexCount, 0, "series quads + axis lines populate the mesh");
		Assert.IsFalse(chart.raycastTarget, "chart never raycasts (plan §4.1 click-through contract)");
	}
	// ------------------------------------------------------------------
	// Phase 3a: full-page assembly (plan-result-stats-port §4/§5)

	private static List<PerCardStatRecord> MakePageRows()
	{
		var you = new PerCardStatRecord { cardTypeID = "mourner", displayName = "司悼人", faction = CardFaction.Player };
		you.values[CombatStatType.DamageDealtToOpponent] = 10f;
		you.roundBuckets[CombatStatType.DamageDealtToOpponent] = new List<RoundBucket> { new RoundBucket { round = 1, amount = 10f } };
		you.values[CombatStatType.TriggerCount] = 5f;
		you.roundBuckets[CombatStatType.TriggerCount] = new List<RoundBucket> { new RoundBucket { round = 1, amount = 5f } };
		var enemy = new PerCardStatRecord { cardTypeID = "blood_pact", displayName = "血祭", faction = CardFaction.Enemy };
		enemy.values[CombatStatType.DamageDealtToOpponent] = 4f;
		enemy.roundBuckets[CombatStatType.DamageDealtToOpponent] = new List<RoundBucket> { new RoundBucket { round = 1, amount = 4f } };
		return new List<PerCardStatRecord> { you, enemy };
	}

	[Test]
	public void LineChart_HighlightSeries_DimsOthersAndThickensTarget()
	{
		var go = CreateGameObject("ChartHL");
		go.AddComponent<CanvasRenderer>();
		var chart = go.AddComponent<ResultLineChartGraphic>();
		chart.SetSeries(new List<(Color, float[])>
		{
			(Color.red, new float[] { 1f, 2f, 3f }),
			(Color.blue, new float[] { 1f, 2f, 3f })
		}, 3, 3f);
		Canvas.ForceUpdateCanvases();
		int full = chart.canvasRenderer.GetMesh().vertexCount;

		chart.HighlightSeries(0);
		Canvas.ForceUpdateCanvases();
		var mesh = chart.canvasRenderer.GetMesh();
		Assert.Greater(full, 0);

		// dimmed blue vertices exist (alpha 64 = 0.25) and red stays full (255)
		var colors = new List<Color32>();
		mesh.GetColors(colors);
		int redFull = 0, blueDim = 0;
		foreach (var c in colors)
		{
			if (c.r == 255 && c.a == 255) redFull++;
			if (c.b == 255 && c.a == 64) blueDim++;
		}
		Assert.Greater(redFull, 0, "highlighted series stays full alpha");
		Assert.Greater(blueDim, 0, "other series dims to 25% alpha");

		chart.HighlightSeries(-1);
		Canvas.ForceUpdateCanvases();
		var restoredColors = new List<Color32>();
		chart.canvasRenderer.GetMesh().GetColors(restoredColors);
		int restored = 0;
		foreach (var c in restoredColors) if (c.a == 255) restored++;
		Assert.AreEqual(full, restored, "-1 restores all full alpha");
	}

	[Test]
	public void PageAssembly_TabSwitchShowsOnlyActiveCard_ScaleFlipRescales()
	{
		var canvasGo = CreateGameObject("TestCanvasPage");
		var canvas = canvasGo.AddComponent<Canvas>();
		var pack = CombatChartPackBuilder.Build(MakePageRows(), null, 1);
		var panel = CreateGameObject("PagePanel").AddComponent<ResultStatsPanel>();
		_pagePanel = panel;

		panel.BuildChartPage(canvas, pack, CombatOutcome.Win, null);

		Assert.IsNotNull(panel.PageTabs, "tab row built for a pack with contributors");
		Assert.AreEqual(5, panel.PageCards.Count, "one card per tab (ruling 18: five tabs)");
		Assert.IsTrue(panel.PageCards[0].gameObject.activeSelf, "tab 0's card visible initially");
		Assert.IsFalse(panel.PageCards[1].gameObject.activeSelf, "other cards start inactive");

		var content = GameObject.Find("ChartPage/Viewport/Content");
		Assert.IsNotNull(content, "chart page content exists");
		Assert.AreEqual(1f, ((RectTransform)content.transform).anchorMin.y,
			"content is top-anchored: a grown card extends downward, never above the viewport");
		var pageRect = (RectTransform)content.transform.parent.parent;
		Assert.AreEqual(-1080f, pageRect.anchoredPosition.y - pageRect.rect.height, 0.5f,
			"chart page reaches the canvas bottom: a taller card is cut by the screen edge, not an inner line");

		panel.PageTabs.SetActiveTab(2);
		Assert.IsTrue(panel.PageCards[2].gameObject.activeSelf);
		Assert.IsFalse(panel.PageCards[0].gameObject.activeSelf, "switching tabs never replays the entrance — visibility only");

		// Scale flip asserted on the damage card's ENEMY column: shared = 10 (max of both
		// sides) → own = 4 (the enemy's own shape — the believer-flood rescue, ruling 16).
		var sharedMax = panel.PageCards[0].ColumnCharts[1].valueMax;
		panel.PageTabs.ScaleButton.button.onClick.Invoke();
		Assert.AreEqual(4f, panel.PageCards[0].ColumnCharts[1].valueMax,
			"global scale pill flips every card's chart maximum in one click");

		panel.Clear(); // test hygiene: the scene-level root must not leak into other Find-based tests
	}

	[Test]
	public void ChartPack_TabOrder_Ruled()
	{
		// 12-12 ruling: 强化 sits between 伤害 and 埋葬 (order: 伤害/强化/埋葬/复活/频率)
		var pack = CombatChartPackBuilder.Build(new List<PerCardStatRecord>(), null, 0);
		CollectionAssert.AreEqual(new[] { "伤害", "强化", "埋葬", "复活", "频率" },
			pack.tabs.Select(t => t.tabLabel).ToList(), "tab order is the user-ruled contract");
	}

	[Test]
	public void PageAssembly_EmptyPackShowsHeroAndSingleLine_NoTabs()
	{
		var canvasGo = CreateGameObject("TestCanvasPageEmpty");
		var canvas = canvasGo.AddComponent<Canvas>();
		var pack = CombatChartPackBuilder.Build(new List<PerCardStatRecord>(), null, 0);
		var panel = CreateGameObject("PagePanelEmpty").AddComponent<ResultStatsPanel>();
		_pagePanel = panel;

		panel.BuildChartPage(canvas, pack, CombatOutcome.DrawNatural, null);

		Assert.IsNull(panel.PageTabs, "empty pack: no tab row");
		Assert.AreEqual(0, panel.PageCards.Count, "empty pack: no chart cards");
		var line = GameObject.Find("EmptyStatsLine");
		Assert.IsNotNull(line, "single centered line replaces tabs+cards (panel root is a scene-level canvas)");
		panel.Clear(); // same hygiene: destroy this test's page root before other tests run
	}

	[Test]
	public void AdvanceButton_BuildsInsideHeroBand_ForNonEmptyAndEmptyPacks_AndClearsWithPage()
	{
		var canvasGo = CreateGameObject("TestCanvasAdvance");
		var canvas = canvasGo.AddComponent<Canvas>();
		var layout = new ResultStatsPanelLayoutV2();

		foreach (bool empty in new[] { false, true })
		{
			var rows = empty ? new List<PerCardStatRecord>() : MakePageRows();
			var pack = CombatChartPackBuilder.Build(rows, null, empty ? 0 : 1);
			var panel = CreateGameObject("PagePanelAdvance_" + empty).AddComponent<ResultStatsPanel>();
			_pagePanel = panel;

			panel.BuildChartPage(canvas, pack, CombatOutcome.Win, layout);
			var button = panel.BuildAdvanceButton(layout, empty, null);
			Assert.IsNotNull(button, "BuildAdvanceButton succeeds for empty=" + empty);

			var pageRoot = GameObject.Find("ResultStatsPanelRoot");
			Assert.IsNotNull(pageRoot);
			var hero = pageRoot.transform.Find("PageBody/HeroAnchor/HeroBand");
			Assert.IsNotNull(hero, "HeroBand exists in production page hierarchy");
			string label = empty ? "查看结算" : "继续";
			var pill = hero.Find("Pill_" + label);
			Assert.IsNotNull(pill, "button pill (" + label + ") is a child of HeroBand, not the page root");
			Assert.IsTrue(pill.IsChildOf(hero));
			Assert.IsNull(pageRoot.transform.Find("Pill_" + label), "button must not be parented to the page root");

			Transform capturedPill = pill;
			panel.Clear();
			_pagePanel = null;
			Assert.IsTrue(capturedPill == null, "Clear() destroys the advance button with the page");
			Assert.IsTrue(button == null, "Clear() leaves no live ResultAdvanceButton component behind");
		}
	}

	[Test]
	public void AdvanceGate_TruthTable_SpaceAndAutoSpaceAlwaysAdvance()
	{
		// Space / autoSpace advance regardless of the pointer.
		Assert.IsTrue(PhaseManager.ShouldAdvanceFromResult(true, false, false, false));
		Assert.IsTrue(PhaseManager.ShouldAdvanceFromResult(false, true, false, true));
		Assert.IsTrue(PhaseManager.ShouldAdvanceFromResult(true, true, true, true));
		// Mouse press advances only OFF interactive UI (P0: over pills/scroll hotzone it must not).
		Assert.IsTrue(PhaseManager.ShouldAdvanceFromResult(false, false, true, false));
		Assert.IsFalse(PhaseManager.ShouldAdvanceFromResult(false, false, true, true));
		// Nothing pressed → no advance.
		Assert.IsFalse(PhaseManager.ShouldAdvanceFromResult(false, false, false, false));
	}

	[Test]
	public void HeroBand_TickRounds_AdaptiveWithFinalRound()
	{
		var trajectory = new List<HpSample>
		{
			new HpSample { round = 0, youHp = 50, enemyHp = 50, youMax = 50, enemyMax = 50 },
			new HpSample { round = 1, youHp = 40, enemyHp = 45, youMax = 50, enemyMax = 50 },
			new HpSample { round = 2, youHp = 30, enemyHp = 40, youMax = 50, enemyMax = 50 },
			new HpSample { round = 3, youHp = 20, enemyHp = 30, youMax = 50, enemyMax = 50 }
		};
		var hero = ResultHeroBand.Create(CreateGameObject("HeroTicks").transform, trajectory, 3, CombatOutcome.Win,
			null, new Vector2(900f, 150f));

		var tickTexts = hero.GetComponentsInChildren<TMP_Text>(true).Where(t => t.name.StartsWith("Tick_")).Select(t => t.text).ToList();
		CollectionAssert.AreEqual(new[] { "0", "1", "2", "3" }, tickTexts,
			"short combat: adaptive step 1 labels every round incl. the final round (12-12 fixed-step-only-0 bug)");
	}
}
