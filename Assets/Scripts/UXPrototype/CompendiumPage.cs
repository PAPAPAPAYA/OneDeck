using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Runtime-built uGUI compendium. It lives below PauseMenu's overlay, reads the authored shop pool
/// as an immutable snapshot, and never instantiates combat-card prefabs. Fresh unlocks enter once
/// at the bottom of the rarity-sorted grid and reveal with the shop reroll's horizontal flip.
/// </summary>
public class CompendiumPage : MonoBehaviour
{
	// Grid card size matches the shop shelf/deck band card: PhysicalCardEdge (6.4x9.2 sprite at
	// 0.512x0.51 local) under the physCardSize 0.8 root is 2.621x3.754 world units; Main Camera
	// ortho 6.06 spans 12.12 world units per screen height, so at the project's first-class 16:9
	// view that card is 233.6x334.5 device px = 131.4x188.2 px in this match-width 1080 canvas.
	// Six 131.4-wide columns plus 12 gaps fit the 928-wide grid viewport with room to spare.
	public const int Columns = 6;
	public const float CellWidth = 131.4f;
	public const float CellHeight = CellWidth * CompendiumCardView.CardAspect;
	private const float PanelMargin = 28f;
	private const float Inset = 36f;
	private const float TitleTop = 18f;
	private const float TitleHeight = 62f;
	private const float TitleFontSize = 46f;
	private const float BackTop = 22f;
	private const float BackWidth = 132f;
	private const float BackHeight = 52f;
	private const float BackFontSize = 26f;
	private const float CountTop = 30f;
	private const float CountHeight = 42f;
	private const float CountFontSize = 24f;
	private const float FilterTop = 90f;
	private const float FilterHeight = 46f;
	private const float FilterFontSize = 22f;
	private const float FilterGap = 8f;
	private const float FilterShortWidth = 62f;
	private const float FilterLongWidth = 110f;
	private const float GridTop = 150f;
	private const float GridBottom = 24f;
	private const float GridPadding = 12f;
	private const float GridGap = 12f;
	private const float ScrollbarWidth = 10f;
	private const float ScrollbarGap = 14f;
	private const float RevealFirstDelayMs = 520f;
	private const float RevealStaggerMs = 40f;
	private const float RevealHalfMs = 150f;
	private const float RevealTotalMs = 300f;
	// Big detail view for a clicked card (~3.3 grid cells wide); independent of the grid size.
	private const float PreviewWidth = 434f;
	private const float PreviewHeight = PreviewWidth * CompendiumCardView.CardAspect;
	private const float PreviewHeightFraction = 0.82f;
	private const float PanelShadowX = 10f;
	private const float PanelShadowY = -12f;

	private sealed class RevealState
	{
		public CompendiumCardView View;
		public float StartMs;
		public bool Swapped;
		public bool Completed;
	}

	private Action _onCloseRequested;
	private TMP_FontAsset _regularFont;
	private TMP_FontAsset _boldFont;
	private DeckSO _pool;
	private List<CompendiumEntry> _entries = new List<CompendiumEntry>();
	private readonly List<CompendiumCardView> _views = new List<CompendiumCardView>();
	private readonly List<EnumStorage.Tag> _filterTags = new List<EnumStorage.Tag>();
	private readonly List<ResultPillButton> _filterButtons = new List<ResultPillButton>();
	private readonly List<RevealState> _revealStates = new List<RevealState>();
	private readonly List<CompendiumCardView> _revealOrder = new List<CompendiumCardView>();
	private readonly List<string> _revealIds = new List<string>();
	private RectTransform _panelRect;
	private RectTransform _filterRow;
	private RectTransform _viewport;
	private RectTransform _contentRect;
	private ScrollRect _scrollRect;
	private TMP_Text _titleText;
	private TMP_Text _counterText;
	private ResultPillButton _backButton;
	private RectTransform _previewRoot;
	private RectTransform _previewHost;
	private Image _previewDim;
	private ResultPillButton _previewCloseButton;
	private CompendiumCardView _previewView;
	private EnumStorage.Tag _activeTag = EnumStorage.Tag.None;
	private bool _isOpen;
	private bool _filtersBuilt;
	private bool _revealing;
	private float _revealClockMs;
	private int _unlockedCount;
	private int _rebuildVersion;

	public bool IsOpen => _isOpen;
	public bool HasCatalog => _pool != null && _entries.Count > 0;
	public bool IsPreviewOpen => _previewRoot != null && _previewRoot.gameObject.activeSelf;
	public bool IsRevealing => _revealing;
	public EnumStorage.Tag ActiveTag => _activeTag;
	public IReadOnlyList<CompendiumEntry> Entries => _entries;
	public IReadOnlyList<CompendiumCardView> Views => _views;
	public IReadOnlyList<EnumStorage.Tag> FilterTags => _filterTags;
	public IReadOnlyList<ResultPillButton> FilterButtons => _filterButtons;
	public IReadOnlyList<CompendiumCardView> RevealOrder => _revealOrder;
	public IReadOnlyList<string> RevealIds => _revealIds;
	public TMP_Text TitleText => _titleText;
	public TMP_Text UnlockedCounterText => _counterText;
	public ResultPillButton BackButton => _backButton;
	public RectTransform PanelRect => _panelRect;
	public RectTransform FilterRow => _filterRow;
	public RectTransform ViewportRect => _viewport;
	public RectTransform ContentRect => _contentRect;
	public ScrollRect ScrollRect => _scrollRect;
	public CompendiumCardView PreviewCard => _previewView;
	public int UnlockedCount => _unlockedCount;
	public int TotalCount => _entries.Count;
	public int RebuildVersion => _rebuildVersion;

	private static Color PanelShadowColor
	{
		get { return Color.Lerp(GameColorPalette.CardShadowColor, Color.black, 0.55f); }
	}

	public static CompendiumPage Create(RectTransform parent, DeckSO pool, Action onCloseRequested)
	{
		var go = new GameObject("CompendiumPage", typeof(RectTransform));
		var rect = (RectTransform)go.transform;
		rect.SetParent(parent, false);
		FillParent(rect);
		var page = go.AddComponent<CompendiumPage>();
		page._regularFont = LoadFont("Regular");
		page._boldFont = LoadFont("Bold");
		page._onCloseRequested = onCloseRequested;
		page._pool = pool;
		page.BuildChrome();
		if (pool != null) page.RefreshCatalog();
		go.SetActive(false);
		return page;
	}

	/// <summary>Opens the page from the live pause root. Returns false until a shop pool exists.</summary>
	public bool Open(DeckSO pool = null)
	{
		if (_isOpen) return true;
		if (pool != null) _pool = pool;
		if (_pool == null) return false;
		RefreshCatalog();
		_isOpen = true;
		gameObject.SetActive(true);
		ClosePreviewInternal();
		_activeTag = EnumStorage.Tag.None;
		UpdateFilterSelection();
		ApplyFilterLayout();

		CancelReveal();
		var pending = new HashSet<string>(CompendiumUnlockNotice.Snapshot());
		var fresh = new List<CompendiumCardView>();
		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			bool waiting = view.Entry.IsUnlocked && pending.Contains(view.Entry.CardTypeID);
			view.PrepareForOpen(waiting);
			if (waiting) fresh.Add(view);
		}

		if (fresh.Count > 0)
		{
			fresh.Sort(CompareRevealOrder);
			_revealOrder.AddRange(fresh);
			for (int i = 0; i < fresh.Count; i++)
			{
				_revealIds.Add(fresh[i].Entry.CardTypeID);
				_revealStates.Add(new RevealState
				{
					View = fresh[i],
					StartMs = RevealFirstDelayMs + i * RevealStaggerMs
				});
			}
			_revealing = true;
			_revealClockMs = 0f;
			ScrollToFirstFresh(fresh[0]);
		}
		else
		{
			ScrollToTop();
		}
		return true;
	}

	public void Close()
	{
		if (!_isOpen) return;
		ClosePreviewInternal();
		CancelReveal();
		_isOpen = false;
		gameObject.SetActive(false);
	}

	/// <summary>Returns true when the preview consumed Escape; false lets the pause menu close the page.</summary>
	public bool HandleBack()
	{
		if (!_isOpen) return false;
		if (IsPreviewOpen)
		{
			ClosePreview();
			return true;
		}
		return false;
	}

	public void RequestClose()
	{
		if (_onCloseRequested != null) _onCloseRequested();
	}

	/// <summary>Editable filter entry used by the pill row and EditMode tests.</summary>
	public void SelectFilter(EnumStorage.Tag tag)
	{
		if (!_isOpen) return;
		if (_revealing) FinishRevealImmediately();
		ClosePreviewInternal();
		_activeTag = tag;
		UpdateFilterSelection();
		ApplyFilterLayout();
		ScrollToTop();
		ClearUiSelection();
	}

	public bool AdvanceRevealForTests(float deltaMs)
	{
		if (_isOpen && _revealing) AdvanceReveal(deltaMs);
		return _revealing;
	}

	private void Update()
	{
		if (!_isOpen || !_revealing) return;
		AdvanceReveal(Time.unscaledDeltaTime * 1000f);
	}

	private void OnDisable()
	{
		if (_revealing) CancelReveal();
		ClosePreviewInternal();
	}

	private void AdvanceReveal(float deltaMs)
	{
		if (!_revealing) return;
		_revealClockMs += Mathf.Max(0f, deltaMs);
		bool allDone = true;
		for (int i = 0; i < _revealStates.Count; i++)
		{
			RevealState state = _revealStates[i];
			if (state.Completed) continue;
			if (_revealClockMs < state.StartMs)
			{
				allDone = false;
				continue;
			}

			float local = _revealClockMs - state.StartMs;
			if (local < RevealHalfMs)
			{
				float u = Mathf.Clamp01(local / RevealHalfMs);
				state.View.SetRevealScaleX(1f - u * u);
				allDone = false;
			}
			else if (local < RevealTotalMs)
			{
				if (!state.Swapped)
				{
					state.View.ShowRevealFront();
					state.Swapped = true;
				}
				float u = Mathf.Clamp01((local - RevealHalfMs) / RevealHalfMs);
				state.View.SetRevealScaleX(1f - (1f - u) * (1f - u));
				allDone = false;
			}
			else
			{
				if (!state.Swapped)
				{
					state.View.ShowRevealFront();
					state.Swapped = true;
				}
				state.View.CompleteReveal();
				state.Completed = true;
			}
		}
		if (allDone) FinishRevealSequence();
	}

	private void FinishRevealImmediately()
	{
		if (!_revealing) return;
		for (int i = 0; i < _revealStates.Count; i++)
		{
			RevealState state = _revealStates[i];
			if (state.Completed) continue;
			state.View.ShowRevealFront();
			state.View.CompleteReveal();
			state.Swapped = true;
			state.Completed = true;
		}
		FinishRevealSequence();
	}

	private void FinishRevealSequence()
	{
		_revealing = false;
		_revealStates.Clear();
		if (_revealIds.Count > 0) CompendiumUnlockNotice.ConsumeUnlocked(_revealIds);
	}

	private void CancelReveal()
	{
		_revealing = false;
		_revealStates.Clear();
		_revealOrder.Clear();
		_revealIds.Clear();
	}

	private static int CompareRevealOrder(CompendiumCardView a, CompendiumCardView b)
	{
		float ay = a.Rect.anchoredPosition.y;
		float by = b.Rect.anchoredPosition.y;
		if (!Mathf.Approximately(ay, by)) return ay.CompareTo(by);
		return a.Rect.anchoredPosition.x.CompareTo(b.Rect.anchoredPosition.x);
	}

	private void RefreshCatalog()
	{
		if (_pool == null) return;
		List<CompendiumEntry> fresh = CompendiumCatalog.Build(_pool);
		bool same = fresh.Count == _entries.Count && _views.Count == fresh.Count;
		if (same)
		{
			for (int i = 0; i < fresh.Count; i++)
			{
				if (_entries[i].CardTypeID != fresh[i].CardTypeID ||
					_entries[i].IsUnlocked != fresh[i].IsUnlocked)
				{
					same = false;
					break;
				}
			}
		}
		if (same) return;

		_entries = fresh;
		_unlockedCount = 0;
		for (int i = 0; i < _entries.Count; i++)
		{
			if (_entries[i].IsUnlocked) _unlockedCount++;
		}
		_counterText.text = "已解锁 " + _unlockedCount + " / " + _entries.Count;
		if (!_filtersBuilt)
		{
			BuildFilters();
			_filtersBuilt = true;
		}
		RebuildViews();
		_rebuildVersion++;
	}

	private void RebuildViews()
	{
		for (int i = 0; i < _views.Count; i++) DestroyCompat(_views[i].gameObject);
		_views.Clear();
		for (int i = 0; i < _entries.Count; i++)
		{
			CompendiumCardView view = CompendiumCardView.Create(_contentRect, _entries[i], _regularFont, _boldFont,
				OnCardClicked);
			_views.Add(view);
		}
	}

	private void OnCardClicked(CompendiumCardView card)
	{
		if (!_isOpen || _revealing || card == null || !card.Entry.IsUnlocked) return;
		ClosePreviewInternal();
		_previewView = CompendiumCardView.Create(_previewHost, card.Entry, _regularFont, _boldFont,
			ignored => ClosePreview(), false, PreviewWidth);
		RectTransform previewRect = _previewView.Rect;
		previewRect.anchorMin = previewRect.anchorMax = new Vector2(0.5f, 0.5f);
		previewRect.pivot = new Vector2(0.5f, 0.5f);
		previewRect.anchoredPosition = Vector2.zero;
		previewRect.sizeDelta = new Vector2(PreviewWidth, PreviewHeight);
		float rootHeight = ((RectTransform)transform).rect.height;
		float fit = rootHeight > 0f ? Mathf.Min(1f, rootHeight * PreviewHeightFraction / PreviewHeight) : 1f;
		previewRect.localScale = new Vector3(fit, fit, 1f);
		_previewRoot.gameObject.SetActive(true);
		_previewRoot.SetAsLastSibling();
		ClearUiSelection();
	}

	private void ClosePreview()
	{
		if (_revealing) return;
		ClosePreviewInternal();
		ClearUiSelection();
	}

	private void ClosePreviewInternal()
	{
		if (_previewView != null)
		{
			DestroyCompat(_previewView.gameObject);
			_previewView = null;
		}
		if (_previewRoot != null) _previewRoot.gameObject.SetActive(false);
	}

	private void ApplyFilterLayout()
	{
		int visibleIndex = 0;
		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			bool visible = _activeTag == EnumStorage.Tag.None || view.Entry.HasTag(_activeTag);
			view.gameObject.SetActive(visible);
			if (!visible) continue;
			int row = visibleIndex / Columns;
			int column = visibleIndex % Columns;
			RectTransform rect = view.Rect;
			rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
			rect.pivot = new Vector2(0f, 1f);
			rect.sizeDelta = new Vector2(CellWidth, CellHeight);
			rect.anchoredPosition = new Vector2(
				GridPadding + column * (CellWidth + GridGap),
				-(GridPadding + row * (CellHeight + GridGap)));
			visibleIndex++;
		}
		int rows = visibleIndex > 0 ? (visibleIndex + Columns - 1) / Columns : 0;
		float contentHeight = rows > 0
			? GridPadding * 2f + rows * CellHeight + (rows - 1) * GridGap
			: 0f;
		_contentRect.sizeDelta = new Vector2(0f, contentHeight);
	}

	private void UpdateFilterSelection()
	{
		for (int i = 0; i < _filterButtons.Count && i < _filterTags.Count; i++)
		{
			_filterButtons[i].SetPressed(_filterTags[i] == _activeTag);
		}
	}

	private void ScrollToTop()
	{
		RebuildLayoutNow();
		_scrollRect.StopMovement();
		_scrollRect.verticalNormalizedPosition = 1f;
	}

	private void ScrollToFirstFresh(CompendiumCardView firstFresh)
	{
		RebuildLayoutNow();
		float viewportHeight = _viewport.rect.height;
		float contentHeight = _contentRect.rect.height;
		float maxTop = Mathf.Max(0f, contentHeight - viewportHeight);
		float firstBottom = -firstFresh.Rect.anchoredPosition.y + CellHeight;
		float desiredTop = firstBottom + GridPadding - viewportHeight;
		float top = Mathf.Clamp(desiredTop, 0f, maxTop);
		_scrollRect.StopMovement();
		_scrollRect.verticalNormalizedPosition = maxTop <= 0.001f ? 1f : 1f - top / maxTop;
	}

	private void RebuildLayoutNow()
	{
		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRect);
		Canvas.ForceUpdateCanvases();
	}

	private void BuildChrome()
	{
		RectTransform root = (RectTransform)transform;
		RectTransform panel = MakeRect("Panel", root);
		panel.anchorMin = Vector2.zero;
		panel.anchorMax = Vector2.one;
		panel.offsetMin = new Vector2(PanelMargin, PanelMargin);
		panel.offsetMax = new Vector2(-PanelMargin, -PanelMargin);
		_panelRect = panel;

		RectTransform shadowRect = MakeRect("Shadow", panel);
		FillParent(shadowRect);
		shadowRect.offsetMin = new Vector2(PanelShadowX, PanelShadowY);
		shadowRect.offsetMax = new Vector2(PanelShadowX, PanelShadowY);
		var shadow = shadowRect.gameObject.AddComponent<Image>();
		shadow.color = PanelShadowColor;
		shadow.raycastTarget = false;
		StyleRounded(shadow);

		RectTransform bodyRect = MakeRect("Body", panel);
		FillParent(bodyRect);
		var body = bodyRect.gameObject.AddComponent<Image>();
		body.color = GameColorPalette.ResultPanelBgColor;
		body.raycastTarget = true;
		StyleRounded(body);

		_titleText = CreateText(panel, "Title", "图鉴", TitleFontSize, FontStyles.Bold,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Left);
		RectTransform titleRect = _titleText.rectTransform;
		PlaceTopLeft(titleRect, Inset, TitleTop, 300f, TitleHeight);

		_backButton = CreatePill(panel, "返回", Inset, BackTop, BackWidth, BackHeight, BackFontSize, RequestClose);
		RectTransform backRect = (RectTransform)_backButton.root.transform;
		backRect.anchorMin = backRect.anchorMax = new Vector2(1f, 1f);
		backRect.pivot = new Vector2(1f, 1f);
		backRect.sizeDelta = new Vector2(BackWidth, BackHeight);
		backRect.anchoredPosition = new Vector2(-Inset, -BackTop);

		_counterText = CreateText(panel, "UnlockedCount", "已解锁 0 / 0", CountFontSize, FontStyles.Bold,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Right);
		RectTransform countRect = _counterText.rectTransform;
		countRect.anchorMin = countRect.anchorMax = new Vector2(1f, 1f);
		countRect.pivot = new Vector2(1f, 1f);
		countRect.sizeDelta = new Vector2(340f, CountHeight);
		countRect.anchoredPosition = new Vector2(-(Inset + BackWidth + 20f), -CountTop);

		_filterRow = MakeRect("Filters", panel);
		_filterRow.anchorMin = new Vector2(0f, 1f);
		_filterRow.anchorMax = new Vector2(1f, 1f);
		_filterRow.pivot = new Vector2(0.5f, 1f);
		_filterRow.offsetMin = new Vector2(Inset, -(FilterTop + FilterHeight));
		_filterRow.offsetMax = new Vector2(-Inset, -FilterTop);

		RectTransform viewport = MakeRect("ScrollArea", panel);
		viewport.anchorMin = Vector2.zero;
		viewport.anchorMax = Vector2.one;
		viewport.offsetMin = new Vector2(Inset, GridBottom);
		viewport.offsetMax = new Vector2(-(Inset + ScrollbarWidth + ScrollbarGap), -GridTop);
		_viewport = viewport;
		var hit = viewport.gameObject.AddComponent<Image>();
		hit.color = new Color(1f, 1f, 1f, 0f);
		hit.raycastTarget = true;
		viewport.gameObject.AddComponent<RectMask2D>();
		_scrollRect = viewport.gameObject.AddComponent<ScrollRect>();
		_scrollRect.viewport = viewport;
		_scrollRect.horizontal = false;
		_scrollRect.vertical = true;
		_scrollRect.movementType = ScrollRect.MovementType.Clamped;
		_scrollRect.inertia = true;
		_scrollRect.decelerationRate = 0.135f;
		_scrollRect.scrollSensitivity = 36f;
		_scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

		RectTransform content = MakeRect("Content", viewport);
		content.anchorMin = new Vector2(0f, 1f);
		content.anchorMax = new Vector2(1f, 1f);
		content.pivot = new Vector2(0.5f, 1f);
		content.anchoredPosition = Vector2.zero;
		content.sizeDelta = new Vector2(0f, 0f);
		_contentRect = content;
		_scrollRect.content = content;

		BuildScrollbar(panel);
		BuildPreview(root);
	}

	private void BuildScrollbar(RectTransform panel)
	{
		RectTransform barRect = MakeRect("Scrollbar", panel);
		barRect.anchorMin = new Vector2(1f, 0f);
		barRect.anchorMax = new Vector2(1f, 1f);
		barRect.offsetMin = new Vector2(-(Inset + ScrollbarWidth), GridBottom);
		barRect.offsetMax = new Vector2(-Inset, -GridTop);
		var track = barRect.gameObject.AddComponent<Image>();
		track.color = GameColorPalette.SlotRecessColor;
		track.raycastTarget = true;
		StyleRounded(track);

		RectTransform slidingArea = MakeRect("SlidingArea", barRect);
		FillParent(slidingArea);
		RectTransform handle = MakeRect("Handle", slidingArea);
		FillParent(handle);
		var handleImage = handle.gameObject.AddComponent<Image>();
		handleImage.color = GameColorPalette.CardFaceDimColor;
		handleImage.raycastTarget = true;
		StyleRounded(handleImage);

		var bar = barRect.gameObject.AddComponent<Scrollbar>();
		bar.handleRect = handle;
		bar.targetGraphic = handleImage;
		bar.direction = Scrollbar.Direction.BottomToTop;
		bar.transition = Selectable.Transition.None;
		bar.size = 0.3f;
		_scrollRect.verticalScrollbar = bar;
	}

	private void BuildPreview(RectTransform root)
	{
		_previewRoot = MakeRect("PreviewOverlay", root);
		FillParent(_previewRoot);
		RectTransform dimRect = MakeRect("PreviewDim", _previewRoot);
		FillParent(dimRect);
		_previewDim = dimRect.gameObject.AddComponent<Image>();
		_previewDim.color = GameColorPalette.SettleDimColor;
		_previewDim.raycastTarget = true;
		var dimButton = dimRect.gameObject.AddComponent<Button>();
		dimButton.targetGraphic = _previewDim;
		dimButton.transition = Selectable.Transition.None;
		dimButton.onClick.AddListener(ClosePreview);

		_previewHost = MakeRect("PreviewCardHost", _previewRoot);
		_previewHost.anchorMin = _previewHost.anchorMax = new Vector2(0.5f, 0.5f);
		_previewHost.pivot = new Vector2(0.5f, 0.5f);
		_previewHost.sizeDelta = Vector2.zero;
		_previewHost.anchoredPosition = Vector2.zero;

		_previewCloseButton = CreatePill(_previewRoot, "关闭", Inset, BackTop, BackWidth, BackHeight, BackFontSize, ClosePreview);
		RectTransform closeRect = (RectTransform)_previewCloseButton.root.transform;
		closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 1f);
		closeRect.pivot = new Vector2(1f, 1f);
		closeRect.sizeDelta = new Vector2(BackWidth, BackHeight);
		closeRect.anchoredPosition = new Vector2(-Inset, -BackTop);
		_previewRoot.gameObject.SetActive(false);
	}

	private void BuildFilters()
	{
		_filterTags.Clear();
		_filterButtons.Clear();
		_filterTags.Add(EnumStorage.Tag.None);
		List<EnumStorage.Tag> present = CompendiumCatalog.GetPresentFilterTags(_entries);
		_filterTags.AddRange(present);

		float x = 0f;
		for (int i = 0; i < _filterTags.Count; i++)
		{
			EnumStorage.Tag tag = _filterTags[i];
			string label = tag == EnumStorage.Tag.None ? "全部" : TagTooltipDatabaseSO.GetTagDisplayName(tag);
			float width = label.Length <= 2 ? FilterShortWidth : FilterLongWidth;
			ResultPillButton pill = ResultPillButton.Create(_filterRow, label, new Vector2(width, FilterHeight),
				_boldFont, () => SelectFilter(tag));
			RectTransform rect = (RectTransform)pill.root.transform;
			rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
			rect.pivot = new Vector2(0f, 1f);
			rect.sizeDelta = new Vector2(width, FilterHeight);
			rect.anchoredPosition = new Vector2(x, 0f);
			pill.label.fontSize = FilterFontSize;
			_filterButtons.Add(pill);
			x += width + FilterGap;
		}
	}

	private ResultPillButton CreatePill(Transform parent, string text, float left, float top, float width, float height,
		float fontSize, Action onClick)
	{
		ResultPillButton pill = ResultPillButton.Create(parent, text, new Vector2(width, height),
			_boldFont ?? _regularFont, onClick);
		RectTransform rect = (RectTransform)pill.root.transform;
		PlaceTopLeft(rect, left, top, width, height);
		pill.label.font = _boldFont ?? _regularFont;
		pill.label.fontSize = fontSize;
		pill.label.fontStyle = FontStyles.Bold;
		return pill;
	}

	private TextMeshProUGUI CreateText(Transform parent, string name, string value, float fontSize, FontStyles style,
		Color color, TextAlignmentOptions alignment)
	{
		RectTransform rect = MakeRect(name, parent);
		var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
		text.font = style == FontStyles.Bold ? _boldFont : _regularFont;
		if (text.font == null) text.font = TMP_Settings.defaultFontAsset;
		text.text = value;
		text.fontSize = fontSize;
		text.fontStyle = style;
		text.color = color;
		text.alignment = alignment;
		text.characterSpacing = 0f;
		text.textWrappingMode = TextWrappingModes.NoWrap;
		text.overflowMode = TextOverflowModes.Overflow;
		text.raycastTarget = false;
		return text;
	}

	private static TMP_FontAsset LoadFont(string variant)
	{
		return Resources.Load<TMP_FontAsset>("Fonts & Materials/SourceHanSansCN-" + variant + " SDF");
	}

	private static void ClearUiSelection()
	{
		if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
	}

	private static void DestroyCompat(GameObject go)
	{
		if (go == null) return;
		go.SetActive(false);
		if (Application.isPlaying) UnityEngine.Object.Destroy(go);
		else UnityEngine.Object.DestroyImmediate(go);
	}

	private static void StyleRounded(Image image)
	{
		Sprite sprite = ResultPillButton.CornerSprite;
		image.sprite = sprite;
		image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
	}

	private static RectTransform MakeRect(string name, Transform parent)
	{
		var go = new GameObject(name, typeof(RectTransform));
		var rect = (RectTransform)go.transform;
		rect.SetParent(parent, false);
		return rect;
	}

	private static void PlaceTopLeft(RectTransform rect, float left, float top, float width, float height)
	{
		rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
		rect.pivot = new Vector2(0f, 1f);
		rect.anchoredPosition = new Vector2(left, -top);
		rect.sizeDelta = new Vector2(width, height);
	}

	private static void FillParent(RectTransform rect)
	{
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
	}
}
