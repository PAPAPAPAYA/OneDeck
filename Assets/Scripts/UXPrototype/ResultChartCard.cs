using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One Result stats page chart card (rulings 9/10/13/16/18): each metric group renders a
/// bare label (「X」 — no "×N", no parentheticals) over 我方/敌方 dual columns (column header
/// = side name + full side total; legend = color dot + name + total, manual flow-wrap; line
/// chart + bare-number ticks + yMax/0 axis labels); one tab footnote at the card bottom. A
/// card holds ALL of its tab's groups stacked (ruling 18: every tab = 2 groups = 4 chart
/// columns). No per-group scale button — the single global 刻度切换 button drives
/// SetOwnScale for every card at once (ruling 16). Cards contain no raycastable surfaces —
/// the Phase 3 page's scroll hotzone manages the click-through contract (plan §4.1).
/// </summary>
public class ResultChartCard : MonoBehaviour
{
	private const float LabelColumnWidth = 36f;
	private const float HeaderHeight = 34f;
	private const float TickLabelHeight = 18f;
	private const float TickTopGap = 4f;
	// VISUAL-FIX(2026-12-12): tick labels collided with the next group's title / the card edge
	//   Cause:     the tick band was placed BELOW the chart rect (center -20, label height 18 =
	//              bottom -29) while the block only reserved 24 -> a constant 5px leak, and the
	//              last group's ticks bled into the footnote band / past the face on tight cards
	//   Affects:   ResultChartCard tick construction + block growth
	//   Regress:   Result page with any tab whose legend wraps to 2+ rows (伤害/自伤 shown)
	private const float TicksHeight = TickTopGap + TickLabelHeight + 6f; // 4 gap + label + 6 bottom pad
	private const float LegendRowHeight = 28f;
	/// <summary>Top inset of the first legend row; the chart also keeps this gap below the legend.</summary>
	private const float LegendGap = 4f;
	private const float GroupLabelHeight = 36f;

	private TMP_FontAsset _font;
	private int _roundCount;
	private int _maxTicks;
	private bool _ownScale;
	private TMP_Text _footnote;
	private readonly List<ColumnView> _columns = new List<ColumnView>();
	private readonly List<TMP_Text> _groupLabels = new List<TMP_Text>();

	private class ColumnView
	{
		public ChartMetricGroup group;
		public int sideIndex;   // 0 = 我方, 1 = 敌方
		public TMP_Text header;
		public TMP_Text yMaxLabel;
		public TMP_Text zeroLabel;
		public ResultLineChartGraphic chart;
		public List<ChartSeries> series = new List<ChartSeries>();
		public int legendItemCount;
	}

	public TMP_Text Footnote => _footnote;
	/// <summary>First group's bare label (the no-"×N" copy contract probe for tests).</summary>
	public TMP_Text GroupLabel => _groupLabels.Count > 0 ? _groupLabels[0] : null;
	public IReadOnlyList<ResultLineChartGraphic> ColumnCharts => _columns.Select(c => c.chart).ToList();
	public IReadOnlyList<TMP_Text> ColumnHeaders => _columns.Select(c => c.header).ToList();

	public int LegendItemCount(int columnIndex)
	{
		return columnIndex < 0 || columnIndex >= _columns.Count ? 0 : _columns[columnIndex].legendItemCount;
	}

	/// <summary>The card's actual height — grows when legend rows overflow the provisional size
	/// (12-12 ruling); the page's scroll content follows the active card's value.</summary>
	public float UsedHeight => _usedHeightOverride > 0f ? _usedHeightOverride : ((RectTransform)transform).sizeDelta.y;
	private float _usedHeightOverride;

	/// <summary>Single-group convenience overload (tests / tiny cards).</summary>
	public static ResultChartCard Create(Transform parent, ChartMetricGroup group, string footnote, TMP_FontAsset font,
		Vector2 cardSize, int roundCount, int maxTicks)
	{
		return CreateGroups(parent, new List<ChartMetricGroup> { group }, footnote, font, cardSize, roundCount, maxTicks);
	}

	/// <summary>
	/// Build the card at the given size (ruling 19: the Phase 3 layout passes the same width
	/// to hero band, tab row and cards so all three stay unified). Groups stack vertically;
	/// the footnote is the tab-level line at the card bottom.
	/// </summary>
	public static ResultChartCard CreateGroups(Transform parent, List<ChartMetricGroup> groups, string footnote,
		TMP_FontAsset font, Vector2 cardSize, int roundCount, int maxTicks)
	{
		var go = new GameObject("ChartCard", typeof(RectTransform), typeof(Image));
		go.transform.SetParent(parent, false);
		var component = go.AddComponent<ResultChartCard>();
		component._font = font;
		component._roundCount = roundCount;
		component._maxTicks = Mathf.Max(1, maxTicks);
		var rootRect = (RectTransform)go.transform;
		rootRect.sizeDelta = cardSize;

		Color faceColor = GameColorPalette.ResultChartFaceColor;
		Color inkColor = GameColorPalette.ResultChartInkColor;
		Color mutedColor = GameColorPalette.ResultChartMutedColor;
		Color shadowColor = GameColorPalette.CardShadowColor;
		shadowColor.a = 0.6f; // demo rs-panel 8px hard shadow

		var shadow = go.GetComponent<Image>();
		shadow.sprite = ResultPillButton.CornerSprite;
		shadow.type = ResultPillButton.CornerSprite != null ? Image.Type.Sliced : Image.Type.Simple;
		shadow.color = shadowColor;
		shadow.raycastTarget = false;
		var faceGo = new GameObject("Face", typeof(RectTransform), typeof(Image));
		faceGo.transform.SetParent(go.transform, false);
		var faceRect = (RectTransform)faceGo.transform;
		faceRect.anchorMin = Vector2.zero;
		faceRect.anchorMax = Vector2.one;
		faceRect.offsetMin = new Vector2(0f, 8f);
		faceRect.offsetMax = new Vector2(-8f, 0f);
		var face = faceGo.GetComponent<Image>();
		face.sprite = ResultPillButton.CornerSprite;
		face.type = ResultPillButton.CornerSprite != null ? Image.Type.Sliced : Image.Type.Simple;
		face.color = faceColor;
		face.raycastTarget = false;
		float faceWidth = cardSize.x - 8f;
		float faceHeight = cardSize.y - 8f;

		const float topPad = 10f;
		const float footnoteBand = 34f;
		int groupCount = Mathf.Max(1, groups != null ? groups.Count : 0);

		// Cursor accumulation: each block starts where the previous one ACTUALLY ended, so
		// overflowing legends push the following groups down and the card grows (12-12 ruling:
		// the whole panel's y length increases; the page scroll absorbs the growth).
		float provisionalBlock = (faceHeight - topPad - footnoteBand) / groupCount;
		float cursor = topPad;
		if (groups != null)
		{
			for (int g = 0; g < groups.Count; g++)
			{
				cursor += component.BuildGroupBlock(faceGo.transform, groups[g], g, cursor,
					provisionalBlock, faceWidth, inkColor, mutedColor);
			}
		}

		component._footnote = CreateTmp(faceGo.transform, "Footnote", font, 17, mutedColor, TextAlignmentOptions.Center);
		var footnoteRect = (RectTransform)component._footnote.transform;
		footnoteRect.anchorMin = new Vector2(0f, 0f);
		footnoteRect.anchorMax = new Vector2(1f, 0f);
		footnoteRect.offsetMin = new Vector2(24f, 6f);
		footnoteRect.offsetMax = new Vector2(-24f, footnoteBand - 6f);
		component._footnote.text = footnote;

		// Grow: the card is at least the requested size, taller when blocks overflow
		// (12-12 ruling). The page's scroll content follows UsedHeight.
		float usedHeight = Mathf.Max(cardSize.y, cursor + footnoteBand + 8f);
		rootRect.sizeDelta = new Vector2(cardSize.x, usedHeight);
		component._usedHeightOverride = usedHeight;

		return component;
	}

	/// <summary>One metric group block: label + dual columns (header/legend/chart/ticks).</summary>
	private float BuildGroupBlock(Transform face, ChartMetricGroup group, int groupIndex, float yTop, float minBlockHeight,
		float faceWidth, Color inkColor, Color mutedColor)
	{
		var blockGo = new GameObject("Group_" + groupIndex + "_" + group.label, typeof(RectTransform));
		blockGo.transform.SetParent(face, false);
		var blockRect = (RectTransform)blockGo.transform;
		blockRect.anchorMin = new Vector2(0f, 1f);
		blockRect.anchorMax = new Vector2(1f, 1f);
		blockRect.pivot = new Vector2(0f, 1f);
		blockRect.anchoredPosition = new Vector2(0f, -yTop);

		var groupLabel = CreateTmp(blockGo.transform, "GroupLabel", _font, 24, inkColor, TextAlignmentOptions.Left, FontStyles.Bold);
		var labelRect = (RectTransform)groupLabel.transform;
		labelRect.anchorMin = new Vector2(0f, 1f);
		labelRect.anchorMax = new Vector2(1f, 1f);
		labelRect.offsetMin = new Vector2(24f, -GroupLabelHeight);
		labelRect.offsetMax = new Vector2(-24f, 0f);
		groupLabel.text = group.label;
		_groupLabels.Add(groupLabel);

		float columnsTop = GroupLabelHeight;
		float halfWidth = (faceWidth - 72f) * 0.5f; // 24px outer margin + 24px gutter
		float[] columnX = { 24f, faceWidth - 24f - halfWidth };
		string[] sideLabels = { "我方", "敌方" };
		var sideSeries = new[] { group.you, group.enemy };
		var sideTotals = new[] { group.youTotal, group.enemyTotal };

		// Phase 1 — per column: header + legend flow (returns the wrapped row count).
		int[] rowsPerColumn = new int[2];
		var legendAnchors = new RectTransform[2];
		var views = new ColumnView[2];
		for (int c = 0; c < 2; c++)
		{
			var columnGo = new GameObject("Column_" + sideLabels[c], typeof(RectTransform));
			columnGo.transform.SetParent(blockGo.transform, false);
			var columnRect = (RectTransform)columnGo.transform;
			columnRect.anchorMin = new Vector2(0f, 1f);
			columnRect.anchorMax = new Vector2(0f, 1f);
			columnRect.pivot = new Vector2(0f, 1f);
			columnRect.sizeDelta = new Vector2(halfWidth, 0f);
			columnRect.anchoredPosition = new Vector2(columnX[c], -columnsTop);
			float width = halfWidth;

			var view = new ColumnView { group = group, sideIndex = c };

			string mutedHex = ToHex(mutedColor);
			view.header = CreateTmp(columnGo.transform, "Header", _font, 22, inkColor, TextAlignmentOptions.Left, FontStyles.Bold);
			var headerRect = (RectTransform)view.header.transform;
			headerRect.anchorMin = new Vector2(0f, 1f);
			headerRect.anchorMax = new Vector2(1f, 1f);
			headerRect.offsetMin = new Vector2(0f, -HeaderHeight);
			headerRect.offsetMax = new Vector2(0f, 0f);
			view.header.text = sideLabels[c] + " <color=" + mutedHex + ">" + FormatNumber(sideTotals[c]) + "</color>";

			var legendAnchor = new GameObject("LegendRows", typeof(RectTransform));
			legendAnchor.transform.SetParent(columnGo.transform, false);
			var legendAnchorRect = (RectTransform)legendAnchor.transform;
			legendAnchorRect.anchorMin = new Vector2(0f, 1f);
			legendAnchorRect.anchorMax = new Vector2(0f, 1f);
			legendAnchorRect.pivot = new Vector2(0f, 1f);
			legendAnchorRect.sizeDelta = new Vector2(width, 0f);
			legendAnchorRect.anchoredPosition = new Vector2(0f, -HeaderHeight);

			view.series = sideSeries[c].ToList();
			int sIdxCopy = c;
			rowsPerColumn[c] = FlowLegendItems(legendAnchorRect, view.series, _font, width,
				inkColor, mutedColor, (sIdx, hovering) => { if (views[sIdxCopy].chart != null) views[sIdxCopy].chart.HighlightSeries(hovering ? sIdx : -1); });
			view.legendItemCount = view.series.Count;
			legendAnchors[c] = legendAnchorRect;
			views[c] = view;
		}

		// Both columns' charts align at the same top (the taller legend wins) — 12-12 ruling:
		// overflowing legends push the chart down at a CONSTANT chart height and the returned
		// block height grows, so the caller shifts later groups down and stretches the card/page.
		int maxRows = Mathf.Max(rowsPerColumn[0], rowsPerColumn[1]);
		// chartTop is COLUMN-relative: the column already starts one label-height (columnsTop)
		// below the block, so adding columnsTop here would park the chart one label-height too
		// low and push its ticks into the next group (12-12 Play finding). chartH subtracts ONE
		// row + the gap (constant-height rule), so the block only grows by
		// (maxRows-1)*LegendRowHeight and the chart never touches the last legend row.
		float chartTop = HeaderHeight + maxRows * LegendRowHeight + LegendGap;
		float chartH = Mathf.Max(50f, minBlockHeight - columnsTop - HeaderHeight - LegendRowHeight - LegendGap - TicksHeight);

		// Phase 2 — per column: axis labels + chart + ticks.
		for (int c = 0; c < 2; c++)
		{
			var view = views[c];
			var columnGo = legendAnchors[c].transform.parent.gameObject;
			float width = halfWidth;

			view.yMaxLabel = CreateTmp(columnGo.transform, "YMaxLabel", _font, 15, mutedColor, TextAlignmentOptions.Right);
			var yMaxRect = (RectTransform)view.yMaxLabel.transform;
			yMaxRect.anchorMin = new Vector2(0f, 1f);
			yMaxRect.anchorMax = new Vector2(0f, 1f);
			yMaxRect.pivot = new Vector2(1f, 0.5f);
			yMaxRect.sizeDelta = new Vector2(LabelColumnWidth, 18f);
			yMaxRect.anchoredPosition = new Vector2(LabelColumnWidth, -(chartTop + 9f));

			view.zeroLabel = CreateTmp(columnGo.transform, "ZeroLabel", _font, 15, mutedColor, TextAlignmentOptions.Right);
			var zeroRect = (RectTransform)view.zeroLabel.transform;
			zeroRect.anchorMin = new Vector2(0f, 1f);
			zeroRect.anchorMax = new Vector2(0f, 1f);
			zeroRect.pivot = new Vector2(1f, 0.5f);
			zeroRect.sizeDelta = new Vector2(LabelColumnWidth, 18f);
			zeroRect.anchoredPosition = new Vector2(LabelColumnWidth, -(chartTop + chartH - 9f));

			var chartGo = new GameObject("Chart", typeof(RectTransform));
			chartGo.transform.SetParent(columnGo.transform, false);
			var chartRect = (RectTransform)chartGo.transform;
			chartRect.anchorMin = new Vector2(0f, 1f);
			chartRect.anchorMax = new Vector2(0f, 1f);
			chartRect.pivot = new Vector2(0f, 1f);
			chartRect.sizeDelta = new Vector2(width - LabelColumnWidth - 6f, chartH);
			chartRect.anchoredPosition = new Vector2(LabelColumnWidth + 6f, -(chartTop + 2f));
			view.chart = chartGo.AddComponent<ResultLineChartGraphic>();
			view.chart.xSpacing = ResultLineChartGraphic.XSpacing.SlotCenters;
			view.chart.drawZeroLine = true;
			view.chart.drawCapLine = true;
			view.chart.raycastTarget = false;

			foreach (var r in ChartTickRounds.Compute(_roundCount, _maxTicks))
			{
				var tick = CreateTmp(chartGo.transform, "Tick_" + r, _font, 14, mutedColor, TextAlignmentOptions.Center);
				var tickRect = (RectTransform)tick.transform;
				tickRect.anchorMin = Vector2.zero;
				tickRect.anchorMax = Vector2.zero;
				// Top pivot keeps the label inside TicksHeight. End ticks grow INWARD (pivot 0/1)
				// so the r=0 label never sits on the y=0 axis label and the final label stays
				// inside the column instead of hanging half a box past the chart's right edge.
				tickRect.pivot = new Vector2(r == 0 ? 0f : (r == _roundCount ? 1f : 0.5f), 1f);
				tickRect.sizeDelta = new Vector2(30f, TickLabelHeight);
				float fraction = _roundCount > 0 ? (float)r / _roundCount : 0f;
				tickRect.anchoredPosition = new Vector2(chartRect.rect.width * fraction, -TickTopGap);
				tick.text = r.ToString();
			}

			view.chart.SetSeries(SeriesData(view.series), _roundCount, ScaleMax(group, c, _ownScale));
			view.yMaxLabel.text = FormatNumber(ScaleMax(group, c, _ownScale));
			view.zeroLabel.text = "0";
			_columns.Add(view);
		}

		// columnsTop is the block-level origin of both columns — the chart's absolute bottom is
		// columnsTop + chartTop + 2 + chartH, so the block must include it for the tick band and
		// the (maxRows-1)*row growth to land inside the returned height.
		float usedBlock = Mathf.Max(minBlockHeight, columnsTop + chartTop + chartH + TicksHeight);
		blockRect.sizeDelta = new Vector2(0f, usedBlock); // stretch-x anchors: x delta 0 = parent width
		return usedBlock;
	}

	public void SetOwnScale(bool ownScale)
	{
		_ownScale = ownScale;
		foreach (var view in _columns)
		{
			float max = ScaleMax(view.group, view.sideIndex, ownScale);
			view.chart.SetValueMax(max);
			view.yMaxLabel.text = FormatNumber(max);
		}
	}

	private static float ScaleMax(ChartMetricGroup group, int columnIndex, bool ownScale)
	{
		if (group == null) return 1f;
		if (ownScale) return Mathf.Max(1f, columnIndex == 0 ? group.youOwnYMax : group.enemyOwnYMax);
		return Mathf.Max(1f, group.sharedYMax);
	}

	private static List<(Color color, float[] values)> SeriesData(List<ChartSeries> series)
	{
		var data = new List<(Color, float[])>();
		for (int i = 0; i < series.Count; i++)
		{
			data.Add((GameColorPalette.ResultChartLineColor(i), series[i].cumulative));
		}
		return data;
	}

	/// <summary>
	/// Manual flow-wrap legend: each item = color dot + one rich-text TMP (ink name, muted
	/// total); item width comes from TMP preferred measurement, wrapping at the column width.
	/// Rows are counted and the block grows — no clipping; the page-level scroll (plan §4.3)
	/// absorbs any height beyond the viewport.
	/// </summary>
	private static int FlowLegendItems(RectTransform container, List<ChartSeries> series, TMP_FontAsset font,
		float columnWidth, Color inkColor, Color mutedColor, Action<int, bool> onHover)
	{
		string mutedHex = ToHex(mutedColor);
		float x = 0f;
		int row = 0;
		for (int i = 0; i < series.Count; i++)
		{
			var s = series[i];
			Color lineColor = GameColorPalette.ResultChartLineColor(i);
			var item = new GameObject("LegendItem_" + i, typeof(RectTransform));
			item.transform.SetParent(container, false);
			var itemRect = (RectTransform)item.transform;
			itemRect.anchorMin = new Vector2(0f, 1f);
			itemRect.anchorMax = new Vector2(0f, 1f);
			itemRect.pivot = new Vector2(0f, 1f);
			itemRect.sizeDelta = new Vector2(0f, LegendRowHeight); // width set after measuring

			var dot = new GameObject("Dot", typeof(RectTransform), typeof(Image));
			dot.transform.SetParent(item.transform, false);
			var dotRect = (RectTransform)dot.transform;
			dotRect.anchorMin = new Vector2(0f, 0.5f);
			dotRect.anchorMax = new Vector2(0f, 0.5f);
			dotRect.pivot = new Vector2(0.5f, 0.5f);
			dotRect.sizeDelta = new Vector2(16f, 5f);
			dotRect.anchoredPosition = new Vector2(8f, 0f);
			var dotImage = dot.GetComponent<Image>();
			dotImage.color = lineColor;
			dotImage.raycastTarget = false;

			var label = CreateTmp(item.transform, "LegendText", font, 17, inkColor, TextAlignmentOptions.Left);
			label.text = s.displayName + " <color=" + mutedHex + ">" + FormatNumber(s.total) + "</color>";
			var labelRect = (RectTransform)label.transform;
			labelRect.anchorMin = new Vector2(0f, 0.5f);
			labelRect.anchorMax = new Vector2(0f, 0.5f);
			labelRect.pivot = new Vector2(0f, 0.5f);
			labelRect.sizeDelta = new Vector2(320f, 24f);
			labelRect.anchoredPosition = new Vector2(20f, 0f);
			float textWidth = label.preferredWidth;
			float itemWidth = 20f + textWidth + 14f;
			itemRect.sizeDelta = new Vector2(itemWidth, LegendRowHeight);

			if (x > 0f && x + itemWidth > columnWidth)
			{
				x = 0f;
				row++;
			}
			itemRect.anchoredPosition = new Vector2(x, -(row * LegendRowHeight + LegendGap));

			int seriesIndex = i;
			var catcher = new GameObject("LegendHover", typeof(RectTransform), typeof(Image));
			catcher.transform.SetParent(item.transform, false);
			var catcherRect = (RectTransform)catcher.transform;
			catcherRect.anchorMin = Vector2.zero;
			catcherRect.anchorMax = Vector2.one;
			catcherRect.offsetMin = Vector2.zero;
			catcherRect.offsetMax = Vector2.zero; // covers the item exactly — no hover misalignment
			var hoverImg = catcher.GetComponent<Image>();
			hoverImg.color = new Color(0f, 0f, 0f, 0f);
			hoverImg.raycastTarget = true;
			var relay = catcher.AddComponent<ResultPillHover>();
			relay.onHover = h => onHover(seriesIndex, h);

			x += itemWidth;
		}
		return row + 1;
	}


	private static string ToHex(Color color)
	{
		return "#" + ColorUtility.ToHtmlStringRGBA(color);
	}

	private static string FormatNumber(float value)
	{
		return ((int)Mathf.Round(value)).ToString();
	}

	private static TMP_Text CreateTmp(Transform parent, string name, TMP_FontAsset font, float size, Color color, TextAlignmentOptions alignment, FontStyles style = FontStyles.Normal)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var tmp = go.AddComponent<TextMeshProUGUI>();
		tmp.font = font != null ? font : TMP_Settings.defaultFontAsset;
		tmp.fontSize = size;
		tmp.color = color;
		tmp.fontStyle = style;
		tmp.alignment = alignment;
		tmp.text = string.Empty;
		tmp.raycastTarget = false;
		return tmp;
	}
}
