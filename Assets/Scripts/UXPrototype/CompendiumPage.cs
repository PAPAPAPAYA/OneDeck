using System;
using System.Collections.Generic;
using DefaultNamespace;
using TMPro;
using UnityEngine;

// VISUAL-FIX(2026-12-18): the compendium imitated shop cards in uGUI instead of showing the authored presentation
//   Cause:    The pause canvas built rounded synthetic cards and pills, so card layout and button skin diverged from the shop.
//   Affects:  CompendiumPage, CompendiumCardView, CompendiumWorldButton, PauseMenu, CardPhysObjScript
//   Regress:  Pause > 图鉴: unlocked cards must match shop cards, gold/white world tabs must be readable, and the wheel must reach every row.
//   Related:  ShopUXManager, RerollButton.prefab, PhysicalCardParent.prefab
/// <summary>
/// Runtime-built world-space compendium. It renders through its own layer-31 camera so cards and
/// buttons use the authored shop prefabs and the shop's world palette. The catalog is an immutable
/// snapshot of the authored shop pool. Fresh unlocks reveal bottom-first with a horizontal flip.
/// </summary>
public class CompendiumPage : MonoBehaviour
{
	public const int Columns = 6;
	public const int RenderLayer = 31;
	public const float CellWidth = CompendiumCardView.CardWidth;
	public const float CellHeight = CompendiumCardView.CardHeight;
	public const float DisplayHeight = 12.12f;
	private const float HalfHeight = DisplayHeight * 0.5f;
	private const float ScreenMargin = 0.55f;
	private const float HeaderCenterOffset = 0.84f;
	private const float TitleFontSize = 9f;
	private const float CounterFontSize = 5.5f;
	private const float ButtonFontSize = 5f;
	private const float FilterCenterOffset = 1.86f;
	private const float FilterGap = 0.12f;
	private const float ViewportTopOffset = 2.38f;
	private const float ViewportBottomInset = 0.58f;
	private const float RowGap = 0.4f;
	private const float GridTopPad = 0.12f;
	private const float GridBottomPad = 0.12f;
	private const float TargetPitchX = 3.05f;
	private const float GridLeftReserve = 0.56f;
	private const float GridRightReserve = 1.06f;
	private const float ScrollBarInset = 1.0f;
	private const float ScrollBarWidth = 0.11f;
	private const float ScrollStep = 0.9f;
	private const float RevealFirstDelayMs = 520f;
	private const float RevealStaggerMs = 40f;
	private const float RevealHalfMs = 150f;
	private const float RevealTotalMs = 300f;
	private const float PreviewScale = 2.4f;
	private const float PreviewY = -0.1f;

	public static GameObject WorldCardPrefabOverrideForTests { get; set; }
	public static GameObject WorldButtonPrefabOverrideForTests { get; set; }

	private sealed class RevealState
	{
		public CompendiumCardView View;
		public float StartMs;
		public bool Swapped;
		public bool Completed;
	}

	private Action _onCloseRequested;
	private TMP_FontAsset _worldFont;
	private DeckSO _pool;
	private GameObject _cardPrefab;
	private GameObject _buttonPrefab;
	private Camera _camera;
	private Transform _previewRoot;
	private CompendiumWorldButton _previewCloseButton;
	private CompendiumCardView _previewView;
	private SpriteRenderer _topMask;
	private SpriteRenderer _bottomMask;
	private SpriteRenderer _scrollTrack;
	private SpriteRenderer _scrollHandle;
	private TMP_Text _titleText;
	private TMP_Text _counterText;
	private CompendiumWorldButton _backButton;
	private CompendiumWorldButton _pointerButton;
	private List<CompendiumEntry> _entries = new List<CompendiumEntry>();
	private readonly List<CompendiumCardView> _views = new List<CompendiumCardView>();
	private readonly List<EnumStorage.Tag> _filterTags = new List<EnumStorage.Tag>();
	private readonly List<CompendiumWorldButton> _filterButtons = new List<CompendiumWorldButton>();
	private readonly List<RevealState> _revealStates = new List<RevealState>();
	private readonly List<CompendiumCardView> _revealOrder = new List<CompendiumCardView>();
	private readonly List<string> _revealIds = new List<string>();
	private EnumStorage.Tag _activeTag = EnumStorage.Tag.None;
	private bool _isOpen;
	private bool _filtersBuilt;
	private bool _revealing;
	private float _revealClockMs;
	private int _unlockedCount;
	private int _rebuildVersion;
	private float _halfWidth;
	private float _pitchX;
	private float _pitchY;
	private float _gridCenterX;
	private float _viewportTop;
	private float _viewportBottom;
	private float _viewportHeight;
	private float _scrollBarX;
	private float _scrollOffset;
	private float _maxScroll;
	private float _contentHeight;
	private int _visibleCount;

	public bool IsOpen => _isOpen;
	public bool HasCatalog => _pool != null && _entries.Count > 0;
	public bool IsPreviewOpen => _previewRoot != null && _previewRoot.gameObject.activeSelf;
	public bool IsRevealing => _revealing;
	public EnumStorage.Tag ActiveTag => _activeTag;
	public IReadOnlyList<CompendiumEntry> Entries => _entries;
	public IReadOnlyList<CompendiumCardView> Views => _views;
	public IReadOnlyList<EnumStorage.Tag> FilterTags => _filterTags;
	public IReadOnlyList<CompendiumWorldButton> FilterButtons => _filterButtons;
	public IReadOnlyList<CompendiumCardView> RevealOrder => _revealOrder;
	public IReadOnlyList<string> RevealIds => _revealIds;
	public TMP_Text TitleText => _titleText;
	public TMP_Text UnlockedCounterText => _counterText;
	public CompendiumWorldButton BackButton => _backButton;
	public CompendiumWorldButton PreviewCloseButton => _previewCloseButton;
	public CompendiumCardView PreviewCard => _previewView;
	public Camera WorldCamera => _camera;
	public Transform PreviewRoot => _previewRoot;
	public Transform ScrollTrack => _scrollTrack != null ? _scrollTrack.transform : null;
	public Transform ScrollHandle => _scrollHandle != null ? _scrollHandle.transform : null;
	public int UnlockedCount => _unlockedCount;
	public int TotalCount => _entries.Count;
	public int VisibleCount => _visibleCount;
	public int RebuildVersion => _rebuildVersion;
	public float HalfWidth => _halfWidth;
	public float PitchX => _pitchX;
	public float PitchY => _pitchY;
	public float GridCenterX => _gridCenterX;
	public float ViewportTop => _viewportTop;
	public float ViewportBottom => _viewportBottom;
	public float ScrollOffset => _scrollOffset;
	public float MaxScroll => _maxScroll;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetOverrides()
	{
		WorldCardPrefabOverrideForTests = null;
		WorldButtonPrefabOverrideForTests = null;
	}

	public static CompendiumPage Create(DeckSO pool, Action onCloseRequested)
	{
		var go = new GameObject("CompendiumPage");
		go.SetActive(false);
		go.transform.position = Vector3.zero;
		go.transform.rotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		CompendiumPage page = go.AddComponent<CompendiumPage>();
		page._onCloseRequested = onCloseRequested;
		page._pool = pool;
		page._worldFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/RobotoCondensed-Bold SDF");
		if (page._worldFont == null) page._worldFont = TMP_Settings.defaultFontAsset;
		page.BuildWorldChrome();
		if (pool != null) page.RefreshCatalog();
		return page;
	}

	/// <summary>Opens the page from the live pause flow. Returns false until a shop pool exists.</summary>
	public bool Open(DeckSO pool = null)
	{
		if (_isOpen) return true;
		if (pool != null) _pool = pool;
		if (_pool == null) return false;
		RefreshCatalog();
		_isOpen = true;
		gameObject.SetActive(true);
		_camera.enabled = true;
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
			ScrollTo(0f);
		}
		return true;
	}

	public void Close()
	{
		if (!_isOpen) return;
		CancelPointerButton();
		ClosePreviewInternal();
		CancelReveal();
		_isOpen = false;
		if (_camera != null) _camera.enabled = false;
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

	/// <summary>Editable filter entry used by the world button row and EditMode tests.</summary>
	public void SelectFilter(EnumStorage.Tag tag)
	{
		if (!_isOpen) return;
		CancelPointerButton();
		if (_revealing) FinishRevealImmediately();
		ClosePreviewInternal();
		_activeTag = tag;
		UpdateFilterSelection();
		ApplyFilterLayout();
		ScrollTo(0f);
	}

	public bool AdvanceRevealForTests(float deltaMs)
	{
		if (_isOpen && _revealing) AdvanceReveal(deltaMs);
		return _revealing;
	}

	public void ScrollTo(float offset)
	{
		_scrollOffset = Mathf.Clamp(offset, 0f, _maxScroll);
		LayoutVisibleViews();
		UpdateScrollbar();
	}

	public void ScrollBy(float delta)
	{
		ScrollTo(_scrollOffset + delta);
	}

	public void DisposeRuntime()
	{
		if (this == null) return;
		gameObject.SetActive(false);
		if (Application.isPlaying) Destroy(gameObject);
		else DestroyImmediate(gameObject);
	}

	private void Update()
	{
		if (!_isOpen) return;
		if (_revealing) AdvanceReveal(Time.unscaledDeltaTime * 1000f);
		HandlePointerInput();
	}

	private void OnDisable()
	{
		CancelPointerButton();
		if (_revealing) CancelReveal();
		ClosePreviewInternal();
	}

	private void HandlePointerInput()
	{
		if (IsPreviewOpen)
		{
			if (Input.GetMouseButtonDown(0) && !_revealing) ClosePreview();
			return;
		}

		float wheel = Input.mouseScrollDelta.y;
		if (Mathf.Abs(wheel) > 0.001f && !_revealing) ScrollBy(-wheel * ScrollStep);
		Vector2 point = ScreenToWorld(Input.mousePosition);
		bool down = Input.GetMouseButtonDown(0);
		bool up = Input.GetMouseButtonUp(0);
		if (down)
		{
			CompendiumWorldButton hit = FindButtonAt(point);
			if (hit != null)
			{
				_pointerButton = hit;
				hit.SetHovered(true);
				hit.PointerDown();
				return;
			}
			if (!_revealing && point.y <= _viewportTop && point.y >= _viewportBottom)
			{
				for (int i = 0; i < _views.Count; i++)
				{
					CompendiumCardView view = _views[i];
					if (!view.gameObject.activeSelf || !view.CanInteract) continue;
					Vector3 p = view.transform.position;
					if (Mathf.Abs(point.x - p.x) <= CellWidth * 0.5f &&
						Mathf.Abs(point.y - p.y) <= CellHeight * 0.5f)
					{
						view.TriggerClick();
						return;
					}
				}
			}
		}
		else if (up && _pointerButton != null)
		{
			CompendiumWorldButton pressed = _pointerButton;
			_pointerButton = null;
			pressed.PointerUp(pressed.Contains(point));
		}
		UpdateHover(point);
	}

	private CompendiumWorldButton FindButtonAt(Vector2 point)
	{
		for (int i = 0; i < _filterButtons.Count; i++)
		{
			if (_filterButtons[i].Contains(point)) return _filterButtons[i];
		}
		if (_backButton != null && _backButton.Contains(point)) return _backButton;
		return null;
	}

	private void CancelPointerButton()
	{
		if (_pointerButton == null) return;
		CompendiumWorldButton pressed = _pointerButton;
		_pointerButton = null;
		pressed.CancelPointer();
	}

	private void UpdateHover(Vector2 point)
	{
		CompendiumWorldButton hitButton = FindButtonAt(point);
		bool overButton = hitButton != null;
		for (int i = 0; i < _filterButtons.Count; i++)
		{
			_filterButtons[i].SetHovered(_filterButtons[i] == hitButton);
		}
		if (_backButton != null) _backButton.SetHovered(_backButton == hitButton);

		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			bool hovered = false;
			if (!_revealing && !overButton && view.gameObject.activeSelf && view.CanInteract &&
				point.y <= _viewportTop && point.y >= _viewportBottom)
			{
				Vector3 p = view.transform.position;
				hovered = Mathf.Abs(point.x - p.x) <= CellWidth * 0.5f &&
					Mathf.Abs(point.y - p.y) <= CellHeight * 0.5f;
			}
			view.HandleHover(hovered);
		}
	}

	private Vector2 ScreenToWorld(Vector3 screenPoint)
	{
		Vector3 world = _camera.ScreenToWorldPoint(new Vector3(screenPoint.x, screenPoint.y,
			Mathf.Abs(_camera.transform.position.z)));
		return new Vector2(world.x, world.y);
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
		int rowA = CardGridLayout.RowOf(a.LayoutIndex, Columns);
		int rowB = CardGridLayout.RowOf(b.LayoutIndex, Columns);
		if (rowA != rowB) return rowB.CompareTo(rowA);
		return CardGridLayout.ColumnOf(a.LayoutIndex, Columns).CompareTo(
			CardGridLayout.ColumnOf(b.LayoutIndex, Columns));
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
					_entries[i].IsUnlocked != fresh[i].IsUnlocked ||
					_entries[i].IsPending != fresh[i].IsPending ||
					_entries[i].PendingHint != fresh[i].PendingHint)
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
		_counterText.ForceMeshUpdate();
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
		_cardPrefab = ResolveCardPrefab();
		for (int i = 0; i < _entries.Count; i++)
		{
			CompendiumCardView view = CompendiumCardView.Create(transform, _entries[i], _cardPrefab, 1f,
				RenderLayer, OnCardClicked);
			_views.Add(view);
		}
	}

	private void OnCardClicked(CompendiumCardView card)
	{
		if (!_isOpen || _revealing || card == null || !card.Entry.IsUnlocked) return;
		ClosePreviewInternal();
		_previewView = CompendiumCardView.Create(_previewRoot, card.Entry, _cardPrefab, PreviewScale,
			RenderLayer, ignored => ClosePreview(), false);
		_previewView.transform.localPosition = new Vector3(0f, PreviewY, -10f);
		_previewRoot.gameObject.SetActive(true);
		_previewView.gameObject.SetActive(true);
		_previewView.PrepareForOpen(false);
		UpdateHover(new Vector2(10000f, 10000f));
	}

	private void ClosePreview()
	{
		if (_revealing) return;
		ClosePreviewInternal();
	}

	private void ClosePreviewInternal()
	{
		if (_previewView != null)
		{
			_previewView.gameObject.SetActive(false);
			DestroyCompat(_previewView.gameObject);
			_previewView = null;
		}
		if (_previewRoot != null) _previewRoot.gameObject.SetActive(false);
	}

	private void ApplyFilterLayout()
	{
		_visibleCount = 0;
		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			bool visible = _activeTag == EnumStorage.Tag.None || view.Entry.HasTag(_activeTag);
			view.gameObject.SetActive(visible);
			view.LayoutIndex = visible ? _visibleCount++ : -1;
		}
		int rows = CardGridLayout.RowCount(_visibleCount, Columns);
		_contentHeight = rows > 0
			? GridTopPad + GridBottomPad + rows * CellHeight + (rows - 1) * RowGap
			: 0f;
		_maxScroll = Mathf.Max(0f, _contentHeight - _viewportHeight);
		_scrollOffset = Mathf.Clamp(_scrollOffset, 0f, _maxScroll);
		LayoutVisibleViews();
		UpdateScrollbar();
	}

	private void LayoutVisibleViews()
	{
		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			if (!view.gameObject.activeSelf || view.LayoutIndex < 0) continue;
			Vector2 p = CardGridLayout.Position(view.LayoutIndex, _visibleCount, Columns, _pitchX, _pitchY);
			float x = _gridCenterX + p.x;
		float y = _viewportTop - GridTopPad - CellHeight * 0.5f + p.y + _scrollOffset;
		view.transform.localPosition = new Vector3(x, y, 0f);
		}
	}

	private void UpdateScrollbar()
	{
		if (_scrollTrack == null) return;
		float trackTop = _viewportTop - 0.05f;
		float trackBottom = _viewportBottom + 0.05f;
		float trackHeight = trackTop - trackBottom;
		_scrollTrack.transform.localPosition = new Vector3(_scrollBarX, (trackTop + trackBottom) * 0.5f, -4f);
		_scrollTrack.transform.localScale = new Vector3(ScrollBarWidth, trackHeight, 1f);
		bool canScroll = _maxScroll > 0.0001f;
		_scrollHandle.gameObject.SetActive(canScroll);
		if (!canScroll) return;
		float handleHeight = Mathf.Min(trackHeight, Mathf.Max(0.4f, trackHeight * _viewportHeight / _contentHeight));
		float normalized = Mathf.Clamp01(_scrollOffset / _maxScroll);
		float handleBottom = trackBottom + (1f - normalized) * (trackHeight - handleHeight);
		_scrollHandle.transform.localPosition = new Vector3(_scrollBarX, handleBottom + handleHeight * 0.5f, -4.01f);
		_scrollHandle.transform.localScale = new Vector3(ScrollBarWidth, handleHeight, 1f);
	}

	private void UpdateFilterSelection()
	{
		for (int i = 0; i < _filterButtons.Count && i < _filterTags.Count; i++)
		{
			_filterButtons[i].SetPressed(_filterTags[i] == _activeTag);
		}
	}

	private void ScrollToFirstFresh(CompendiumCardView firstFresh)
	{
		int row = CardGridLayout.RowOf(firstFresh.LayoutIndex, Columns);
		float cardBottomBelowTop = GridTopPad + row * _pitchY + CellHeight;
		float desired = cardBottomBelowTop - _viewportHeight + GridBottomPad;
		ScrollTo(Mathf.Clamp(desired, 0f, _maxScroll));
	}

	private void BuildWorldChrome()
	{
		_halfWidth = HalfHeight * Mathf.Max(0.1f, GetCameraAspect());
		_viewportTop = HalfHeight - ViewportTopOffset;
		_viewportBottom = -HalfHeight + ViewportBottomInset;
		_viewportHeight = _viewportTop - _viewportBottom;
		_pitchY = CellHeight + RowGap;
		float availableWidth = _halfWidth * 2f - GridLeftReserve - GridRightReserve;
		_pitchX = Mathf.Min(TargetPitchX, Mathf.Max(CellWidth, (availableWidth - CellWidth) / (Columns - 1)));
		_gridCenterX = (-_halfWidth + GridLeftReserve + _halfWidth - GridRightReserve) * 0.5f;
		_scrollBarX = _halfWidth - ScrollBarInset;
		_buttonPrefab = ResolveButtonPrefab();

		GameObject cameraGo = new GameObject("CompendiumCamera");
		cameraGo.transform.SetParent(transform, false);
		cameraGo.transform.localPosition = new Vector3(0f, 0f, -100f);
		cameraGo.transform.localRotation = Quaternion.identity;
		_camera = cameraGo.AddComponent<Camera>();
		_camera.orthographic = true;
		_camera.orthographicSize = HalfHeight;
		_camera.cullingMask = 1 << RenderLayer;
		_camera.clearFlags = CameraClearFlags.SolidColor;
		_camera.backgroundColor = WithAlpha(GameColorPalette.ResultPanelBgColor, 1f);
		_camera.depth = 200f;
		_camera.nearClipPlane = 0.1f;
		_camera.farClipPlane = 200f;
		_camera.enabled = false;

		float headerY = HalfHeight - HeaderCenterOffset;
		_titleText = CreateWorldText("Title", "图鉴", TitleFontSize, TextAlignmentOptions.Left,
			GameColorPalette.ButtonFaceColor);
		_titleText.rectTransform.sizeDelta = new Vector2(4f, 1.5f);
		_titleText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
		_titleText.transform.localPosition = new Vector3(-_halfWidth + ScreenMargin + 2f, headerY, -6.5f);

		_backButton = CompendiumWorldButton.Create(transform, _buttonPrefab, "返回", ButtonFontSize, RequestClose);
		_backButton.SetLayerRecursively(RenderLayer);
		float backX = _halfWidth - ScreenMargin - _backButton.Width * 0.5f;
		_backButton.transform.localPosition = new Vector3(backX, headerY, -6f);

		_counterText = CreateWorldText("UnlockedCount", "已解锁 0 / 0", CounterFontSize,
			TextAlignmentOptions.Right, GameColorPalette.ButtonFaceColor);
		_counterText.rectTransform.sizeDelta = new Vector2(6f, 1.1f);
		float counterRight = backX - _backButton.Width * 0.5f - 0.26f;
		_counterText.transform.localPosition = new Vector3(counterRight - 3f, headerY, -6.5f);

		_topMask = CreateSolidRect("TopMask", transform, WithAlpha(GameColorPalette.ResultPanelBgColor, 1f), -5f);
		float topMaskTop = HalfHeight + 1f;
		float topMaskHeight = topMaskTop - _viewportTop;
		_topMask.transform.localPosition = new Vector3(0f, _viewportTop + topMaskHeight * 0.5f, -5f);
		_topMask.transform.localScale = new Vector3(_halfWidth * 2f + 1f, topMaskHeight, 1f);

		_bottomMask = CreateSolidRect("BottomMask", transform, WithAlpha(GameColorPalette.ResultPanelBgColor, 1f), -5f);
		float bottomMaskBottom = -HalfHeight - 1f;
		float bottomMaskHeight = _viewportBottom - bottomMaskBottom;
		_bottomMask.transform.localPosition = new Vector3(0f, _viewportBottom - bottomMaskHeight * 0.5f, -5f);
		_bottomMask.transform.localScale = new Vector3(_halfWidth * 2f + 1f, bottomMaskHeight, 1f);

		_scrollTrack = CreateSolidRect("ScrollTrack", transform, GameColorPalette.SlotRecessColor, -4f);
		_scrollHandle = CreateSolidRect("ScrollHandle", transform, GameColorPalette.CardFaceDimColor, -4.01f);
		UpdateScrollbar();
		BuildPreview();
	}

	private float GetCameraAspect()
	{
		if (Screen.width > 0 && Screen.height > 0) return (float)Screen.width / Screen.height;
		return 16f / 9f;
	}

	private void BuildPreview()
	{
		var root = new GameObject("PreviewOverlay");
		root.layer = RenderLayer;
		_previewRoot = root.transform;
		_previewRoot.SetParent(transform, false);
		_previewRoot.localPosition = new Vector3(0f, 0f, -10f);
		root.SetActive(false);

		SpriteRenderer dim = CreateSolidRect("PreviewDim", _previewRoot, GameColorPalette.SettleDimColor, 0f);
		dim.transform.localPosition = new Vector3(0f, 0f, 0f);
		dim.transform.localScale = new Vector3(_halfWidth * 2f + 1f, HalfHeight * 2f + 1f, 1f);

		_previewCloseButton = CompendiumWorldButton.Create(_previewRoot, _buttonPrefab, "关闭", ButtonFontSize,
			ClosePreview);
		_previewCloseButton.SetLayerRecursively(RenderLayer);
		float closeX = _halfWidth - ScreenMargin - _previewCloseButton.Width * 0.5f;
		_previewCloseButton.transform.localPosition = new Vector3(closeX, HalfHeight - HeaderCenterOffset, -11f);
	}

	private void BuildFilters()
	{
		_filterTags.Clear();
		_filterButtons.Clear();
		_filterTags.Add(EnumStorage.Tag.None);
		List<EnumStorage.Tag> present = CompendiumCatalog.GetPresentFilterTags(_entries);
		_filterTags.AddRange(present);

		int count = _filterTags.Count;
		float gap = FilterGap;
		float total = 0f;
		for (int i = 0; i < count; i++)
		{
			EnumStorage.Tag tag = _filterTags[i];
			string label = tag == EnumStorage.Tag.None ? "全部" : TagTooltipDatabaseSO.GetTagDisplayName(tag);
			CompendiumWorldButton button = CompendiumWorldButton.Create(transform, _buttonPrefab, label,
				ButtonFontSize, () => SelectFilter(tag));
			button.SetLayerRecursively(RenderLayer);
			_filterButtons.Add(button);
			total += button.Width;
			if (i > 0) total += gap;
		}

		float available = _halfWidth * 2f - ScreenMargin * 2f;
		float fit = total > available && total > 0f ? available / total : 1f;
		float x = -_halfWidth + ScreenMargin;
		float y = HalfHeight - FilterCenterOffset;
		for (int i = 0; i < _filterButtons.Count; i++)
		{
			CompendiumWorldButton button = _filterButtons[i];
			button.transform.localScale = new Vector3(fit, fit, 1f);
			button.transform.localPosition = new Vector3(x + button.Width * fit * 0.5f, y, -6f);
			x += (button.Width + gap) * fit;
		}
		UpdateFilterSelection();
	}

	public void ClearHoverForTests()
	{
		UpdateHover(new Vector2(10000f, 10000f));
	}

	private TextMeshPro CreateWorldText(string objectName, string value, float fontSize,
		TextAlignmentOptions alignment, Color color)
	{
		var go = new GameObject(objectName, typeof(TextMeshPro));
		go.layer = RenderLayer;
		go.transform.SetParent(transform, false);
		TextMeshPro text = go.GetComponent<TextMeshPro>();
		text.font = _worldFont;
		text.fontSize = fontSize;
		text.color = color;
		text.alignment = alignment;
		text.characterSpacing = 0f;
		text.enableAutoSizing = false;
		text.raycastTarget = false;
		text.richText = false;
		text.textWrappingMode = TextWrappingModes.NoWrap;
		text.overflowMode = TextOverflowModes.Overflow;
		text.text = value;
		text.ForceMeshUpdate();
		return text;
	}

	private GameObject ResolveCardPrefab()
	{
		if (WorldCardPrefabOverrideForTests != null) return WorldCardPrefabOverrideForTests;
		ShopUXManager ux = ShopUXManager.Instance;
		if (ux == null) ux = UnityEngine.Object.FindAnyObjectByType<ShopUXManager>(FindObjectsInactive.Include);
		return ux != null ? ux.physicalCardPrefab : null;
	}

	private GameObject ResolveButtonPrefab()
	{
		if (WorldButtonPrefabOverrideForTests != null) return WorldButtonPrefabOverrideForTests;
		ShopUXManager ux = ShopUXManager.Instance;
		if (ux == null) ux = UnityEngine.Object.FindAnyObjectByType<ShopUXManager>(FindObjectsInactive.Include);
		return ux != null ? ux.rerollButtonPrefab : null;
	}

	private static Color WithAlpha(Color color, float alpha)
	{
		color.a = alpha;
		return color;
	}

	private static Sprite _solidSprite;

	private static Sprite SolidSprite
	{
		get
		{
			if (_solidSprite != null) return _solidSprite;
			var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
			texture.name = "CompendiumSolid";
			texture.hideFlags = HideFlags.HideAndDontSave;
			texture.SetPixel(0, 0, Color.white);
			texture.Apply();
			_solidSprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f, 0,
				SpriteMeshType.FullRect);
			_solidSprite.name = "CompendiumSolid";
			_solidSprite.hideFlags = HideFlags.HideAndDontSave;
			return _solidSprite;
		}
	}

	private static SpriteRenderer CreateSolidRect(string objectName, Transform parent, Color color, float z)
	{
		var go = new GameObject(objectName);
		go.layer = RenderLayer;
		go.transform.SetParent(parent, false);
		SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
		renderer.sprite = SolidSprite;
		renderer.color = color;
		renderer.sortingOrder = 0;
		go.transform.localPosition = new Vector3(0f, 0f, z);
		return renderer;
	}

	private static void DestroyCompat(GameObject go)
	{
		if (go == null) return;
		go.SetActive(false);
		if (Application.isPlaying) Destroy(go);
		else DestroyImmediate(go);
	}
}
