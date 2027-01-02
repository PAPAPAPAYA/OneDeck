using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Result page hero band — exactly two parts per ruling 6/7/8 (rev.3): the outcome glyph
/// (胜利/失败/平局; Abnormal shows 异常, colored by CombatOutcome — win uses the player card color, loss the
/// opponent card color, draws a neutral palette slot) and the HP mini line (dual series +
/// hpMax dashed cap + end-value labels + bare-number round ticks). No reason line, no
/// context chips, no caption line — those were ruled out. The band's width matches the
/// chart card (ruling 19) via the size parameter the Phase 3 layout passes in.
/// </summary>
public class ResultHeroBand : MonoBehaviour
{
	public TMP_Text glyphText;
	public TMP_Text capLabel;
	public TMP_Text youEndLabel;
	public TMP_Text enemyEndLabel;
	public ResultLineChartGraphic hpChart;

	/// <summary>Outcome → glyph text. Draws collapse to 平局 (no per-kind copy); Abnormal shows 异常.</summary>
	public static string OutcomeText(CombatOutcome outcome)
	{
		switch (outcome)
		{
			case CombatOutcome.Win: return "胜利";
			case CombatOutcome.Loss: return "失败";
			case CombatOutcome.Abnormal: return "异常";
			default: return "平局";
		}
	}

	/// <summary>Outcome → glyph color from the palette single source.</summary>
	public static Color OutcomeColor(CombatOutcome outcome)
	{
		switch (outcome)
		{
			case CombatOutcome.Win: return GameColorPalette.OwnerCardColor;
			case CombatOutcome.Loss: return GameColorPalette.OpponentCardColor;
			case CombatOutcome.Abnormal: return GameColorPalette.OpponentCardColor;
			default: return GameColorPalette.ResultChartDrawNeutralColor;
		}
	}

	/// <summary>
	/// Build the band at the given size. maxTicks caps the bare-number round ticks: the step
	/// adapts to roundCount (short combats label EVERY round — the fixed step 4 rendered
	/// only "0" on a 3-round match, 12-12 live report) and the final round is always labeled.
	/// </summary>
	public static ResultHeroBand Create(Transform parent, List<HpSample> trajectory, int roundCount,
		CombatOutcome outcome, TMP_FontAsset font, Vector2 size, int maxTicks = 4)
	{
		var go = new GameObject("HeroBand", typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var component = go.AddComponent<ResultHeroBand>();
		var rootRect = (RectTransform)go.transform;
		rootRect.sizeDelta = size;

		// VISUAL-FIX(2027-01-02): Result hero band panel rendered a hard shadow strip on its right/bottom
		//   Cause:     the root Image painted ButtonShadowColor behind an inset Face (4px right/bottom gap)
		//   Affects:   ResultHeroBand root container and Face rect only; buttons/pills keep their shadows
		//   Regress:   RC-20270102-result-hero-no-panel-shadow — finish a battle into Result: the dark hero
		//              band holding 胜利 and 继续 shows no shadow strip on its right or bottom edge
		var faceGo = new GameObject("Face", typeof(RectTransform), typeof(Image));
		faceGo.transform.SetParent(go.transform, false);
		var faceRect = (RectTransform)faceGo.transform;
		faceRect.anchorMin = Vector2.zero;
		faceRect.anchorMax = Vector2.one;
		faceRect.offsetMin = Vector2.zero;
		faceRect.offsetMax = Vector2.zero;
		var face = faceGo.GetComponent<Image>();
		face.sprite = ResultPillButton.CornerSprite;
		face.type = ResultPillButton.CornerSprite != null ? Image.Type.Sliced : Image.Type.Simple;
		Color heroBg = GameColorPalette.ResultPanelBgColor;
		face.color = heroBg;
		face.raycastTarget = false;
		float faceWidth = size.x;
		float faceHeight = size.y;

		// ① Outcome glyph — left band.
		var glyphGo = new GameObject("OutcomeGlyph", typeof(RectTransform));
		glyphGo.transform.SetParent(faceGo.transform, false);
		var glyphRect = (RectTransform)glyphGo.transform;
		glyphRect.anchorMin = new Vector2(0f, 0f);
		glyphRect.anchorMax = new Vector2(0f, 1f);
		glyphRect.offsetMin = new Vector2(24f, 8f);
		glyphRect.offsetMax = new Vector2(194f, -8f);
		component.glyphText = glyphGo.AddComponent<TextMeshProUGUI>();
		component.glyphText.font = font != null ? font : TMP_Settings.defaultFontAsset;
		component.glyphText.text = OutcomeText(outcome);
		component.glyphText.color = OutcomeColor(outcome);
		component.glyphText.fontSize = 64;
		component.glyphText.fontStyle = FontStyles.Bold;
		component.glyphText.alignment = TextAlignmentOptions.Center;
		component.glyphText.raycastTarget = false;

		// ② HP mini line — right band. Chart-area rect (face-local) reserves margins: cap
		// label at the left, end-value labels at the right, ticks along the bottom.
		int sampleCount = trajectory != null ? trajectory.Count : 0;
		float youMax = sampleCount > 0 ? trajectory[0].youMax : 1f;
		float enemyMax = sampleCount > 0 ? trajectory[0].enemyMax : 1f;
		float valueMax = Mathf.Max(1f, Mathf.Max(youMax, enemyMax));
		var chartRect = new Rect(214f, 26f, faceWidth + (-72f) - 214f, faceHeight + (-10f) - 26f);

		var chartGo = new GameObject("HpChart", typeof(RectTransform));
		chartGo.transform.SetParent(faceGo.transform, false);
		var hpChartRect = (RectTransform)chartGo.transform;
		hpChartRect.anchorMin = new Vector2(0f, 0f);
		hpChartRect.anchorMax = new Vector2(1f, 1f);
		hpChartRect.offsetMin = new Vector2(chartRect.x, chartRect.y);
		hpChartRect.offsetMax = new Vector2(chartRect.x + chartRect.width - faceWidth, chartRect.y + chartRect.height - faceHeight);
		component.hpChart = chartGo.AddComponent<ResultLineChartGraphic>();
		component.hpChart.xSpacing = ResultLineChartGraphic.XSpacing.EdgeToEdge;
		component.hpChart.drawCapLine = true;
		component.hpChart.capLineThickness = 1.5f;
		component.hpChart.drawZeroLine = false;
		component.hpChart.raycastTarget = false;

		var youValues = new float[Mathf.Max(1, sampleCount)];
		var enemyValues = new float[Mathf.Max(1, sampleCount)];
		for (int i = 0; i < sampleCount; i++)
		{
			youValues[i] = Mathf.Max(0f, trajectory[i].youHp);
			enemyValues[i] = Mathf.Max(0f, trajectory[i].enemyHp);
		}
		var series = new List<(Color color, float[] values)>
		{
			(GameColorPalette.OwnerCardColor, youValues),
			(GameColorPalette.OpponentCardColor, enemyValues)
		};
		component.hpChart.SetSeries(series, Mathf.Max(1, sampleCount), valueMax);

		// hpMax dashed cap + its bare-number label sitting on the cap line, left of the area.
		float capY = chartRect.y + chartRect.height;
		component.capLabel = CreateTmp(faceGo.transform, "CapLabel", font, 16, GameColorPalette.ResultChartMutedColor, TextAlignmentOptions.Right);
		var capRect = (RectTransform)component.capLabel.transform;
		capRect.anchorMin = Vector2.zero;
		capRect.anchorMax = Vector2.zero;
		capRect.sizeDelta = new Vector2(40f, 20f);
		capRect.pivot = new Vector2(0f, 0.5f);
		capRect.anchoredPosition = new Vector2(chartRect.x - 44f, capY);
		component.capLabel.text = ((int)valueMax).ToString();

		// End-value labels (colored per side, right of the line end) — raw final samples.
		float finalYou = sampleCount > 0 ? trajectory[sampleCount - 1].youHp : 0f;
		float finalEnemy = sampleCount > 0 ? trajectory[sampleCount - 1].enemyHp : 0f;
		float endLabelX = chartRect.x + chartRect.width + 6f;
		component.youEndLabel = CreateTmp(faceGo.transform, "YouEnd", font, 18, GameColorPalette.OwnerCardColor, TextAlignmentOptions.Left);
		var youEndRect = (RectTransform)component.youEndLabel.transform;
		youEndRect.anchorMin = Vector2.zero;
		youEndRect.anchorMax = Vector2.zero;
		youEndRect.sizeDelta = new Vector2(60f, 22f);
		youEndRect.pivot = new Vector2(0f, 0.5f);
		youEndRect.anchoredPosition = new Vector2(endLabelX, YIn(finalYou, chartRect, valueMax));
		component.youEndLabel.text = ((int)finalYou).ToString();
		component.enemyEndLabel = CreateTmp(faceGo.transform, "EnemyEnd", font, 18, GameColorPalette.OpponentCardColor, TextAlignmentOptions.Left);
		var enemyEndRect = (RectTransform)component.enemyEndLabel.transform;
		enemyEndRect.anchorMin = Vector2.zero;
		enemyEndRect.anchorMax = Vector2.zero;
		enemyEndRect.sizeDelta = new Vector2(60f, 22f);
		enemyEndRect.pivot = new Vector2(0f, 0.5f);
		enemyEndRect.anchoredPosition = new Vector2(endLabelX, YIn(finalEnemy, chartRect, valueMax));
		component.enemyEndLabel.text = ((int)finalEnemy).ToString();

		// Bare-number round ticks along the bottom edge (ruling 15: no "R" prefix). Adaptive
		// step capped at maxTicks + the final round always labeled (12-12: a fixed step 4
		// rendered only "0" on a 3-round match).
		foreach (var r in ChartTickRounds.Compute(roundCount, maxTicks))
		{
			var tick = CreateTmp(faceGo.transform, "Tick_" + r, font, 15, GameColorPalette.ResultChartMutedColor, TextAlignmentOptions.Center);
			var tickRect = (RectTransform)tick.transform;
			tickRect.anchorMin = Vector2.zero;
			tickRect.anchorMax = Vector2.zero;
			tickRect.sizeDelta = new Vector2(30f, 20f);
			float fraction = roundCount > 0 ? (float)r / roundCount : 0f;
			tickRect.anchoredPosition = new Vector2(chartRect.x + chartRect.width * fraction, 2f);
			tick.text = r.ToString();
		}

		return component;
	}

	private static float YIn(float value, Rect chartRect, float valueMax)
	{
		// uGUI y-UP: value 0 sits at the chart bottom, valueMax at the top.
		float clamped = Mathf.Clamp(value, 0f, valueMax);
		return chartRect.y + chartRect.height * (clamped / valueMax);
	}

	private static TMP_Text CreateTmp(Transform parent, string name, TMP_FontAsset font, float size, Color color, TextAlignmentOptions alignment)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var tmp = go.AddComponent<TextMeshProUGUI>();
		tmp.font = font != null ? font : TMP_Settings.defaultFontAsset;
		tmp.fontSize = size;
		tmp.color = color;
		tmp.alignment = alignment;
		tmp.text = string.Empty;
		tmp.raycastTarget = false;
		return tmp;
	}
}

/// <summary>
/// Tick rounds for a chart: 0..roundCount at an adaptive step that yields at most maxTicks
/// labels, with the final round ALWAYS included (short combats must still show their span).
/// </summary>
public static class ChartTickRounds
{
	public static List<int> Compute(int roundCount, int maxTicks)
	{
		var rounds = new List<int>();
		int last = Mathf.Max(0, roundCount);
		int capped = Mathf.Max(1, maxTicks);
		int step = last <= capped ? 1 : Mathf.CeilToInt((float)last / capped);
		for (int r = 0; r < last; r += step) rounds.Add(r);
		rounds.Add(last);
		return rounds;
	}
}
