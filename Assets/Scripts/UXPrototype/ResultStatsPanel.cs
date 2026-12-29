using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Result-screen per-card combat stats: the full-page chart screen (plan-result-stats-port
/// 2026-12-08). Built entirely at runtime (no prefab/scene wiring): PhaseManager creates one
/// instance, calls BuildChartPage() once on entering the Result phase, and Clear() on exit.
///
/// The page is its own ROOT canvas + CanvasScaler (match height), so layout pixels are
/// screen-height fractions of referenceResolution.y at any window size — the scaffold carries
/// the 2026-09-04 / 2026-09-09 / 2026-10-02 VISUAL-FIXes (see BuildChartPage comments).
/// Composition top-down: hero band (outcome + HP trajectory) -> tab row -> one chart card per
/// tab inside a scroll wrapper. The v1 two-half stat table was removed in the 3b cleanup;
/// per-card numbers now live in the chart legends (CombatChartPackBuilder rows).
/// </summary>
public class ResultStatsPanel : MonoBehaviour
{
	// Entrance animation (demo :361-385): overlay fade 200 ms linear + panel scale 240 ms.
	private const float ResultFadeDuration = 0.2f;
	private const float ResultScaleDuration = 0.24f;

	private RectTransform _root;
	/// <summary>Destroy the built panel. Call on Result phase exit.</summary>
	public void Clear()
	{
		if (_root != null)
		{
			if (Application.isPlaying)
			{
				Destroy(_root.gameObject);
			}
			else
			{
				DestroyImmediate(_root.gameObject);
			}
			_root = null;
		}
		_pageBody = null;
		_pageHeroRect = null;
		_pageTabs = null;
		_pageCards.Clear();
		_pagePack = null;
		_pageOwnScale = false;
		_pageContentRect = null;
	}

	// ====================================================================
	// Full-page chart screen (plan-result-stats-port-2026-12-08 §4) — production path:
	// hero band + tab row + one chart card per tab.

	private RectTransform _pageBody;
	private RectTransform _pageHeroRect;
	private RectTransform _pageContentRect;
	private float _pageCardW;
	private float _pageCardH;
	private ResultChartTabs _pageTabs;
	private readonly List<ResultChartCard> _pageCards = new List<ResultChartCard>();
	private ResultChartPack _pagePack;
	private bool _pageOwnScale;

	/// <summary>Built tab row (null for an all-empty pack).</summary>
	public ResultChartTabs PageTabs => _pageTabs;
	/// <summary>Built chart cards, one per tab in tab order; only the active one is active.</summary>
	public IReadOnlyList<ResultChartCard> PageCards => _pageCards;

	/// <summary>
	/// Full-page chart Result screen. Same root-canvas scaffold as the v1 Build — own ROOT
	/// canvas mirroring the donor render path, scaler match height, body fade + scale
	/// entrance (all three VISUAL-FIXes preserved). Tab and scale switches operate on the
	/// already-built page and never replay the entrance. Composition (top→down, unified
	/// width per ruling 19): hero band → tab row → chart card inside a scroll wrapper.
	/// </summary>
	public void BuildChartPage(Canvas canvas, ResultChartPack pack, CombatOutcome outcome, ResultStatsPanelLayoutV2 layout)
	{
		Clear();
		if (canvas == null || pack == null) return;
		_pagePack = pack;
		var layout2 = layout ?? new ResultStatsPanelLayoutV2();

		// Root canvas scaffold — mirrors the v1 Build comments verbatim (2026-09-09 root-canvas
		// fix + 2026-09-04 match-height fix); see those VISUAL-FIX blocks for the regressions.
		var rootGo = new GameObject("ResultStatsPanelRoot", typeof(RectTransform));
		_root = (RectTransform)rootGo.transform;
		_root.anchorMin = Vector2.zero;
		_root.anchorMax = Vector2.one;
		_root.offsetMin = Vector2.zero;
		_root.offsetMax = Vector2.zero;

		var ownCanvas = rootGo.AddComponent<Canvas>();
		ownCanvas.renderMode = canvas.renderMode;
		ownCanvas.worldCamera = canvas.worldCamera;
		ownCanvas.planeDistance = canvas.planeDistance;
		ownCanvas.sortingOrder = layout2.sortingOrder;
		var scaler = rootGo.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = layout2.referenceResolution;
		scaler.matchWidthOrHeight = 1f;
		rootGo.AddComponent<GraphicRaycaster>();

		// Full-screen body + entrance animation (2026-10-02 pattern preserved).
		var bodyGo = new GameObject("PageBody", typeof(RectTransform));
		bodyGo.transform.SetParent(_root, false);
		_pageBody = (RectTransform)bodyGo.transform;
		_pageBody.anchorMin = Vector2.zero;
		_pageBody.anchorMax = Vector2.one;
		_pageBody.offsetMin = Vector2.zero;
		_pageBody.offsetMax = Vector2.zero;
		Color pageBg = GameColorPalette.ResultPanelBgColor;
		var bg = bodyGo.AddComponent<Image>();
		bg.color = new Color(pageBg.r, pageBg.g, pageBg.b, layout2.backgroundAlpha);
		bg.raycastTarget = false; // page background must NOT block the click-to-advance (plan §4.1)

		var entranceGroup = bodyGo.AddComponent<CanvasGroup>();
		entranceGroup.alpha = 0f;
		_pageBody.localScale = new Vector3(0.92f, 0.92f, 1f);
		entranceGroup.DOFade(1f, ResultFadeDuration).SetEase(Ease.Linear).SetUpdate(UpdateType.Normal, true);
		Tween entranceScale = _pageBody.DOScale(Vector3.one, ResultScaleDuration).SetUpdate(UpdateType.Normal, true);
		var easeCfg = PhaseTransitionConfigSO.Me;
		if (easeCfg != null) easeCfg.ApplyEase(entranceScale);
		else entranceScale.SetEase(Ease.OutBack);

		float pageH = layout2.referenceResolution.y;
		float cardW = layout2.cardWidthFraction * pageH;
		float heroH = layout2.heroHeightFraction * pageH;
		float tabsH = layout2.tabsHeightFraction * pageH;
		float cardH = layout2.cardHeightFraction * pageH;
		float top = layout2.topMarginFraction * pageH;
		const float gap = 14f;
		_pageCardW = cardW;
		_pageCardH = cardH;

		// Hero band — top-center at the unified width (ruling 19), hint slot underneath the glyph.
		var heroParent = new GameObject("HeroAnchor", typeof(RectTransform));
		heroParent.transform.SetParent(bodyGo.transform, false);
		var heroRect = (RectTransform)heroParent.transform;
		heroRect.anchorMin = new Vector2(0.5f, 1f);
		heroRect.anchorMax = new Vector2(0.5f, 1f);
		heroRect.pivot = new Vector2(0.5f, 1f);
		heroRect.sizeDelta = new Vector2(cardW, heroH);
		heroRect.anchoredPosition = new Vector2(0f, -top);
		var heroBand = ResultHeroBand.Create(heroParent.transform, pack.trajectory, pack.roundCount, outcome, null,
			new Vector2(cardW, heroH), layout2.heroMaxTicks);
		_pageHeroRect = heroBand != null ? (RectTransform)heroBand.transform : null;

		bool anyContributor = pack.tabs.Any(t => t.groups.Any(g => g.you.Count > 0 || g.enemy.Count > 0));
		if (!anyContributor)
		{
			// Whole-combat empty guard (plan §5): hero stays, a single centered line replaces tabs+cards.
			CreateTmp(_pageBody, "本场没有可展示的战斗统计.");
			return;
		}

		// Tab row — same unified width, below the hero.
		var tabsParent = new GameObject("TabsAnchor", typeof(RectTransform));
		tabsParent.transform.SetParent(bodyGo.transform, false);
		var tabsRect = (RectTransform)tabsParent.transform;
		tabsRect.anchorMin = new Vector2(0.5f, 1f);
		tabsRect.anchorMax = new Vector2(0.5f, 1f);
		tabsRect.pivot = new Vector2(0.5f, 1f);
		tabsRect.sizeDelta = new Vector2(cardW, tabsH);
		tabsRect.anchoredPosition = new Vector2(0f, -(top + heroH + gap));
		_pageTabs = ResultChartTabs.Create(tabsParent.transform, pack.tabs.Select(t => t.tabLabel).ToList(), null,
			new Vector2(96f, tabsH * 0.66f), tabsH, ShowPageCard, FlipPageScale);

		// Chart page — scroll wrapper (plan §4.3: the page-level scroll covers off-band legend
		// rows and taller cards on non-16:9 windows) + one card per tab, only active visible.
		// VISUAL-FIX(2026-12-12 follow-up, user ruling): the page rect reaches the canvas bottom
		//   Cause:     a fixed cardH-tall viewport clipped a grown card on an INNER line above the
		//              screen edge, leaving a visible truncated strip + a straight cut face
		//   Affects:   Result chart page viewport/mask height (cardH is still the nominal card)
		//   Regress:   wrapped legend -> card lower part runs off the screen bottom, never cut early
		float pageTop = top + heroH + gap + tabsH + gap;
		var pageParent = new GameObject("ChartPage", typeof(RectTransform));
		pageParent.transform.SetParent(bodyGo.transform, false);
		var pageRect = (RectTransform)pageParent.transform;
		pageRect.anchorMin = new Vector2(0.5f, 1f);
		pageRect.anchorMax = new Vector2(0.5f, 1f);
		pageRect.pivot = new Vector2(0.5f, 1f);
		pageRect.sizeDelta = new Vector2(cardW, pageH - pageTop);
		pageRect.anchoredPosition = new Vector2(0f, -pageTop);

		// Scroll hotzone: invisible raycastable Image so wheel/drag hit the scroll AND clicks
		// over the chart area intentionally do NOT advance the page (plan §3 raycast policy).
		var hotzone = pageParent.AddComponent<Image>();
		hotzone.color = new Color(0f, 0f, 0f, 0f);
		hotzone.raycastTarget = true;
		var scroll = pageParent.AddComponent<ScrollRect>();
		scroll.horizontal = false;
		scroll.scrollSensitivity = 40f;

		var viewportGo = new GameObject("Viewport", typeof(RectTransform));
		viewportGo.transform.SetParent(pageParent.transform, false);
		var viewportRect = (RectTransform)viewportGo.transform;
		viewportRect.anchorMin = Vector2.zero;
		viewportRect.anchorMax = Vector2.one;
		viewportRect.offsetMin = Vector2.zero;
		viewportRect.offsetMax = Vector2.zero;
		viewportGo.AddComponent<RectMask2D>();
		scroll.viewport = viewportRect;

		var contentGo = new GameObject("Content", typeof(RectTransform));
		contentGo.transform.SetParent(viewportGo.transform, false);
		var contentRect = (RectTransform)contentGo.transform;
		// VISUAL-FIX(2026-12-12): a grown chart card clipped its top edge inside the viewport
		//   Cause:     ResizeContentToActiveCard grows this rect while it is center-anchored, so
		//              half the growth went UP past the viewport top (legend wrap -> card grows)
		//   Affects:   ResultStatsPanel chart page scroll (12-12 dynamic legend ruling)
		//   Regress:   Result page, damage tab with a 2+ row legend: card top/rounded corner intact
		contentRect.anchorMin = new Vector2(0.5f, 1f);
		contentRect.anchorMax = new Vector2(0.5f, 1f);
		contentRect.pivot = new Vector2(0.5f, 1f);
		contentRect.sizeDelta = new Vector2(cardW, cardH);
		contentRect.anchoredPosition = Vector2.zero;
		scroll.content = contentRect;
		_pageContentRect = contentRect;

		for (int i = 0; i < pack.tabs.Count; i++)
		{
			var tab = pack.tabs[i];
			var card = ResultChartCard.CreateGroups(contentRect.transform, tab.groups, tab.footnote, null,
				new Vector2(cardW, cardH), pack.roundCount, layout2.cardMaxTicks);
			var cardRect = (RectTransform)card.transform;
			cardRect.anchorMin = new Vector2(0.5f, 1f);
			cardRect.anchorMax = new Vector2(0.5f, 1f);
			cardRect.pivot = new Vector2(0.5f, 1f);
			cardRect.anchoredPosition = new Vector2(0f, 0f);
			card.gameObject.SetActive(i == 0);
			_pageCards.Add(card);
		}
		ResizeContentToActiveCard(0);
	}

	private void ResizeContentToActiveCard(int index)
	{
		// Scroll content follows the active card's grown height (12-12 dynamic legend ruling).
		if (_pageContentRect == null || _pageCards.Count == 0) return;
		index = Mathf.Clamp(index, 0, _pageCards.Count - 1);
		float used = Mathf.Max(_pageCardH, _pageCards[index].UsedHeight);
		_pageContentRect.sizeDelta = new Vector2(_pageCardW, used);
	}

	/// <summary>
	/// S2 (plan D1, 2026-12-29 revision): build the explicit advance control inside HeroBand's bottom-left
	/// (under the outcome glyph), so Clear() removes it with the rest of the page and it rides PageBody's
	/// entrance. PhaseManager supplies the callback (the normal Result->Shop path).
	/// </summary>
	public ResultAdvanceButton BuildAdvanceButton(ResultStatsPanelLayoutV2 layout, bool terminal, Action onPress)
	{
		if (_root == null || _pageHeroRect == null) return null;
		return ResultAdvanceButton.Build(_pageHeroRect, layout, terminal, onPress);
	}

	private void ShowPageCard(int index)
	{
		// Guard: ResultChartTabs.Create fires SetActiveTab(0) during BuildChartPage, before any
		// card exists — the initial visibility was set at card construction instead.
		if (_pageCards.Count == 0) return;
		for (int i = 0; i < _pageCards.Count; i++)
		{
			_pageCards[i].gameObject.SetActive(i == index);
		}
		// Scroll content follows the active card's grown height (12-12 dynamic legend ruling).
		ResizeContentToActiveCard(index);
	}

	private void FlipPageScale()
	{
		_pageOwnScale = !_pageOwnScale;
		foreach (var card in _pageCards)
		{
			card.SetOwnScale(_pageOwnScale);
		}
	}

	private TMP_Text CreateTmp(Transform parent, string content)
	{
		var go = new GameObject("EmptyStatsLine", typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var rect = (RectTransform)go.transform;
		rect.anchorMin = new Vector2(0.5f, 0.5f);
		rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.sizeDelta = new Vector2(800f, 60f);
		var tmp = go.AddComponent<TextMeshProUGUI>();
		tmp.font = TMP_Settings.defaultFontAsset;
		tmp.fontSize = 34;
		tmp.alignment = TextAlignmentOptions.Center;
		tmp.color = new Color(GameColorPalette.ResultPanelTextColor.r, GameColorPalette.ResultPanelTextColor.g,
			GameColorPalette.ResultPanelTextColor.b, 0.85f);
		tmp.text = content;
		tmp.raycastTarget = false;
		return tmp;
	}
}

/// <summary>
/// Layout for the full-page chart Result screen, serialized on PhaseManager
/// (resultStatsPanelLayoutV2 — the field name keeps the removed v1 class's stale
/// scene-serialized values from binding after the 3b cleanup). Fractions are of page HEIGHT
/// (the root canvas scaler matches height: one layout pixel = screen height /
/// referenceResolution.y at any window size; 16:9 first-class per ruling 1).
/// </summary>
[Serializable]
public class ResultStatsPanelLayoutV2
{
	[Header("Canvas")]
	public Vector2 referenceResolution = new Vector2(1920f, 1080f);
	public int sortingOrder = 200;
	[Range(0f, 1f)] public float backgroundAlpha = 0.85f;

	[Header("Page Composition (fractions of page height)")]
	[Range(0.1f, 0.4f)] public float heroHeightFraction = 0.24f;
	[Range(0.04f, 0.12f)] public float tabsHeightFraction = 0.075f;
	[Range(0.3f, 0.8f)] public float cardHeightFraction = 0.58f;
	[Tooltip("Unified width of hero band / tab row / chart card as a fraction of page height (ruling 19)")]
	[Range(0.4f, 1.2f)] public float cardWidthFraction = 0.72f;
	[Range(0f, 0.1f)] public float topMarginFraction = 0.035f;

	[Header("Chart Tuning")]
	public int heroMaxTicks = 4;
	public int cardMaxTicks = 5;

	[Header("Advance Button (plan S2; fractions of page height)")]
	[Range(0.03f, 0.10f)] public float advanceButtonHeightFraction = 0.052f;
	[Tooltip("Width as a fraction of page height (default ~167px at 1080p, right of the HP chart). Fresh field name so GameScene's stale advanceButtonWidthFraction (0.2) cannot override it.")]
	[Range(0.1f, 0.3f)] public float advanceButtonHeroWidthFraction = 0.155f;
	[Tooltip("Left margin inside HeroBand in reference pixels (1080p reference).")]
	public float advanceButtonHeroLeftMargin = 24f;
	[Tooltip("Bottom margin inside HeroBand in reference pixels (1080p reference).")]
	public float advanceButtonHeroBottomMargin = 18f;
	[Tooltip("Seconds before the advance button accepts a press - swallows the click that ended the combat.")]
	[Range(0f, 0.8f)] public float advanceButtonArmDelay = 0.25f;
}
