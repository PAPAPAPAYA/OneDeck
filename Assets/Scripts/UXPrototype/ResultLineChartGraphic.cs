using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// uGUI polyline chart drawn directly in OnPopulateMesh (no external graph package): each
/// series is a chain of segment quads (half-thickness joint overlap approximates round
/// joins), plus an optional solid zero baseline and a dashed value-max cap line. Text —
/// axis ticks, end-value labels, legends — is owned by the container components; this
/// Graphic draws lines only and never raycasts (clicks must fall through so the Result
/// page's click-to-continue keeps working, plan §4.1).
///
/// X spacing: SlotCenters = x(i) = w*(i+0.5)/n — round-slot centers, demo chart-card
/// semantics; EdgeToEdge = x(i) = w*i/(n-1) — demo hero HP-line semantics.
/// </summary>
public class ResultLineChartGraphic : MaskableGraphic
{
	public enum XSpacing
	{
		SlotCenters,
		EdgeToEdge
	}

	private readonly List<(Color color, float[] values)> _series = new List<(Color, float[])>();
	// Legend-hover highlight: -1 = all full; >=0 = that series thickened, others dimmed.
	private int _highlightIndex = -1;

	public XSpacing xSpacing = XSpacing.SlotCenters;
	[Tooltip("Number of x slots (display rounds / trajectory samples)")]
	public int sampleCount = 1;
	[Tooltip("Value mapped to the chart top; values are clamped to [0, valueMax] and 0 sits on the baseline")]
	public float valueMax = 1f;
	public float lineThickness = 3f;
	public bool drawZeroLine;
	public Color zeroLineColor = new Color(0f, 0f, 0f, 0.35f);
	public bool drawCapLine;
	public Color capLineColor = new Color(0f, 0f, 0f, 0.16f);
	public float capLineThickness = 1.5f;
	public float capDashLength = 7f;
	public float capDashGap = 6f;

	protected override void Awake()
	{
		base.Awake();
		if (GetComponent<CanvasRenderer>() == null) gameObject.AddComponent<CanvasRenderer>();
		raycastTarget = false; // clicks must fall through to the page (plan §4.1 gating contract)
	}

	/// <summary>Replace all series and redraw. Values are copied — caller-owned arrays stay untouched.</summary>
	public void SetSeries(List<(Color color, float[] values)> series, int sampleCount, float valueMax)
	{
		_series.Clear();
		if (series != null)
		{
			foreach (var entry in series)
			{
				_series.Add((entry.color, entry.values != null ? (float[])entry.values.Clone() : new float[0]));
			}
		}
		this.sampleCount = Mathf.Max(1, sampleCount);
		this.valueMax = Mathf.Max(1e-3f, valueMax);
		SetAllDirty();
	}

	/// <summary>Rescale in place (shared/own toggle) without rebuilding the series data.</summary>
	public void SetValueMax(float valueMax)
	{
		this.valueMax = Mathf.Max(1e-3f, valueMax);
		SetAllDirty();
	}

	/// <summary>
	/// Legend-hover highlight: the chosen series thickens (x1.8), every other series dims to
	/// 25% alpha so overlapped lines (identical trajectories — e.g. two 6-damage dealers with
	/// the same per-round spread) become discoverable. -1 restores all full.
	/// </summary>
	public void HighlightSeries(int seriesIndex)
	{
		_highlightIndex = seriesIndex >= 0 && seriesIndex < _series.Count ? seriesIndex : -1;
		SetAllDirty();
	}

	protected override void OnPopulateMesh(VertexHelper vh)
	{
		vh.Clear();
		Rect r = rectTransform.rect;
		if (r.width <= 0f || r.height <= 0f) return;

		if (drawZeroLine) AddSolidLine(vh, r, YOf(r, 0f), zeroLineColor, 1.5f);
		if (drawCapLine) AddDashedLine(vh, r, YOf(r, valueMax), capLineColor, capLineThickness, capDashLength, capDashGap);

		for (int si = 0; si < _series.Count; si++)
		{
			var entry = _series[si];
			if (entry.values == null || entry.values.Length == 0) continue;
			bool highlighted = _highlightIndex == si;
			bool dimmed = _highlightIndex >= 0 && !highlighted;
			float thickness = highlighted ? lineThickness * 1.8f : lineThickness;
			var color = entry.color;
			if (dimmed) color.a *= 0.25f;
			var previous = new Vector2(XOf(0, r), YOf(r, entry.values[0]));
			for (int i = 1; i < entry.values.Length; i++)
			{
				var current = new Vector2(XOf(i, r), YOf(r, entry.values[i]));
				AddSegmentQuad(vh, previous, current, thickness, color);
				previous = current;
			}
			if (entry.values.Length == 1)
			{
				// Single-sample series still draw a short horizontal stub so the line is visible.
				AddSegmentQuad(vh, previous, previous + new Vector2(thickness, 0f), thickness, color);
			}
		}
	}

	private float XOf(int sampleIndex, Rect r)
	{
		if (xSpacing == XSpacing.EdgeToEdge)
		{
			int last = Mathf.Max(1, sampleCount - 1);
			return r.x + r.width * (Mathf.Clamp(sampleIndex, 0, sampleCount - 1) / (float)last);
		}
		return r.x + r.width * ((sampleIndex + 0.5f) / sampleCount);
	}

	private float YOf(Rect r, float value)
	{
		// uGUI local space is y-UP (unlike the demo's SVG y-down): value 0 sits on the
		// rect bottom, valueMax on the top. The demo's (1 - v/max) formula INVERTED here.
		float clamped = Mathf.Clamp(value, 0f, valueMax);
		return r.y + r.height * (clamped / valueMax);
	}

	private static void AddVert(VertexHelper vh, Vector2 position, Color color)
	{
		vh.AddVert(new Vector3(position.x, position.y, 0f), (Color32)color, Vector4.zero);
	}

	private static void AddSegmentQuad(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color color)
	{
		var direction = b - a;
		float length = direction.magnitude;
		if (length < 0.01f)
		{
			direction = new Vector2(thickness, 0f);
			length = thickness;
		}
		else
		{
			direction /= length;
		}
		// Extend by half thickness on both ends so joints look joined without round caps.
		var half = new Vector2(-direction.y, direction.x) * (thickness * 0.5f);
		var extension = direction * (thickness * 0.5f);
		var a0 = a - extension;
		var b0 = b + extension;
		int start = vh.currentVertCount;
		AddVert(vh, a0 + half, color);
		AddVert(vh, b0 + half, color);
		AddVert(vh, b0 - half, color);
		AddVert(vh, a0 - half, color);
		vh.AddTriangle(start, start + 1, start + 2);
		vh.AddTriangle(start + 2, start + 3, start);
	}

	private static void AddSolidLine(VertexHelper vh, Rect r, float y, Color color, float thickness)
	{
		var half = new Vector2(0f, thickness * 0.5f);
		int start = vh.currentVertCount;
		AddVert(vh, new Vector2(r.x, y) + half, color);
		AddVert(vh, new Vector2(r.x + r.width, y) + half, color);
		AddVert(vh, new Vector2(r.x + r.width, y) - half, color);
		AddVert(vh, new Vector2(r.x, y) - half, color);
		vh.AddTriangle(start, start + 1, start + 2);
		vh.AddTriangle(start + 2, start + 3, start);
	}

	private static void AddDashedLine(VertexHelper vh, Rect r, float y, Color color, float thickness, float dashLength, float dashGap)
	{
		float x = r.x;
		float dash = Mathf.Max(1f, dashLength);
		float gap = Mathf.Max(0f, dashGap);
		while (x < r.x + r.width)
		{
			float end = Mathf.Min(x + dash, r.x + r.width);
			var half = new Vector2(0f, thickness * 0.5f);
			int start = vh.currentVertCount;
			AddVert(vh, new Vector2(x, y) + half, color);
			AddVert(vh, new Vector2(end, y) + half, color);
			AddVert(vh, new Vector2(end, y) - half, color);
			AddVert(vh, new Vector2(x, y) - half, color);
			vh.AddTriangle(start, start + 1, start + 2);
			vh.AddTriangle(start + 2, start + 3, start);
			x = end + gap;
		}
	}
}
