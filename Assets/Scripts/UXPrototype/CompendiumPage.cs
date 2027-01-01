using System;
using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DG.Tweening;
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
public partial class CompendiumPage : MonoBehaviour
{
	public const int Columns = 6;
	public const int RenderLayer = 31;
	public const float CellWidth = CompendiumCardView.CardWidth;
	public const float CellHeight = CompendiumCardView.CardHeight;
	public const float DisplayHeight = 12.12f;
	private const float HalfHeight = DisplayHeight * 0.5f;
	public const float ScreenMargin = 0.55f;
	private const float HeaderCenterOffset = 0.84f;
	private const float TitleFontSize = 9f;
	private const float CounterFontSize = 5.5f;
	private const float ButtonFontSize = 5f;
	public const float FilterCenterOffset = 1.86f;
	private const float FilterGap = 0.12f;
	public const float ScopeFilterGroupGap = 0.32f;
	public const float GridScrollBarGap = 0.45f;
	public const float MaxGridPitchX = 3.6f;
	public const float MinGridPitchX = CompendiumCardView.CardWidth + 0.08f;
	private const float ViewportTopOffset = 2.38f;
	private const float ViewportBottomInset = 0.58f;
	private const float RowGap = 0.4f;
	private const float GridTopPad = 0.12f;
	private const float GridBottomPad = 0.12f;
	private const float ScrollBarInset = 1.0f;
	private const float ScrollBarWidth = 0.11f;
	private const float ScrollStep = 0.9f;
	private const float ScrollbarTrackSmoothDuration = 0.2f;
	private const float RevealFirstDelayMs = 520f;
	private const float RevealStaggerMs = 40f;
	private const float RevealHalfMs = 150f;
	private const float RevealTotalMs = 300f;
	private const float PreviewScale = 2.4f;
	public const float FocusTweenDuration = 0.2f;
	private const float FocusDepthZ = -8f;
	private const int FocusEnlargedSortingOrder = 50;
	public const float ScrollBarHitHalfWidth = 0.3f;

	public const string CardScopeLabel = "卡牌";
	public const string MetaScopeLabel = "局外";

	public static GameObject WorldCardPrefabOverrideForTests { get; set; }
	public static GameObject WorldButtonPrefabOverrideForTests { get; set; }
	public static GameObject WorldMetaCardPrefabOverrideForTests { get; set; }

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
	private GameObject _metaCardPrefab;
	private GameObject _buttonPrefab;
	private Camera _camera;
	private CompendiumCardView _focusedView;
	private CompendiumCardView _returnTweenView;
	private Tween _focusMoveTween;
	private Tween _focusScaleTween;
	private Vector3 _focusTargetWorldPosition;
	private SpriteRenderer _topMask;
	private SpriteRenderer _bottomMask;
	private SpriteRenderer _scrollTrack;
	private SpriteRenderer _scrollHandle;
	private TMP_Text _titleText;
	private TMP_Text _counterText;
	private CompendiumWorldButton _backButton;
	private CompendiumWorldButton _pointerButton;
	private CompendiumWorldButton _cardScopeButton;
	private CompendiumWorldButton _metaScopeButton;
	private List<CompendiumEntry> _entries = new List<CompendiumEntry>();
	private List<CompendiumEntry> _metaEntries = new List<CompendiumEntry>();
	private CompendiumScope _activeScope = CompendiumScope.Cards;
	private int _metaUnlockedCount;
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
	private float _scrollHandleHeight;
	private bool _draggingScrollBar;
	private float _dragPointerOffsetY;
	private bool _scrollbarDragFromTrack;
	private bool _scrollbarDragMoved;
	private Vector2 _scrollbarDragPressPoint;
	private Tween _trackScrollTween;
	private float _contentHeight;
	private int _visibleCount;

	public bool IsOpen => _isOpen;
	public bool HasCatalog => _pool != null && _entries.Count > 0;
	public bool IsPreviewOpen => _focusedView != null;
	public bool IsDraggingScrollBar => _draggingScrollBar;
	public bool IsScrollbarTrackScrolling => _trackScrollTween != null && _trackScrollTween.IsActive();
	public float ScrollbarTrackSmoothDurationSeconds => ScrollbarTrackSmoothDuration;
	public bool IsRevealing => _revealing;
	public EnumStorage.Tag ActiveTag => _activeTag;
	public IReadOnlyList<CompendiumEntry> Entries => _entries;
	public IReadOnlyList<CompendiumEntry> MetaEntries => _metaEntries;
	public CompendiumScope ActiveScope => _activeScope;
	public CompendiumWorldButton CardScopeButton => _cardScopeButton;
	public CompendiumWorldButton MetaScopeButton => _metaScopeButton;
	public int MetaUnlockedCount => _metaUnlockedCount;
	public int MetaTotalCount => _metaEntries.Count;
	public IReadOnlyList<CompendiumCardView> Views => _views;
	public IReadOnlyList<EnumStorage.Tag> FilterTags => _filterTags;
	public IReadOnlyList<CompendiumWorldButton> FilterButtons => _filterButtons;
	public IReadOnlyList<CompendiumCardView> RevealOrder => _revealOrder;
	public IReadOnlyList<string> RevealIds => _revealIds;
	public TMP_Text TitleText => _titleText;
	public TMP_Text UnlockedCounterText => _counterText;
	public CompendiumWorldButton BackButton => _backButton;
	public CompendiumCardView PreviewCard => _focusedView;
	public CompendiumCardView FocusedCard => _focusedView;
	public Vector3 FocusTargetWorldPosition => _focusTargetWorldPosition;
	public Camera WorldCamera => _camera;
	public Transform ScrollTrack => _scrollTrack != null ? _scrollTrack.transform : null;
	public Transform ScrollHandle => _scrollHandle != null ? _scrollHandle.transform : null;
	public float ScrollBarX => _scrollBarX;
	public float ScrollHandleHeight => _scrollHandleHeight;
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
		WorldMetaCardPrefabOverrideForTests = null;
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
		if (_selfPickMode) ExitSelfPickMode();
		if (pool != null) _pool = pool;
		if (_pool == null) return false;
		RefreshCatalog();
		_isOpen = true;
		gameObject.SetActive(true);
		_camera.enabled = true;
		UnfocusCardImmediate();
		CardTagTooltip.SetCameraOverride(_camera, RenderLayer);
		_activeTag = EnumStorage.Tag.None;
		UpdateFilterSelection();
		ApplyScopeChrome();
		ApplyFilterLayout();

		if (!BeginPendingRevealForActiveScope())
		{
			ScrollTo(0f);
		}
		return true;
	}

	public void Close()
	{
		CancelPointerButton();
		KillTrackScrollTween();
		EndScrollbarDrag();
		UnfocusCardImmediate();
		CardTagTooltip.ClearCameraOverride();
		CancelReveal();
		_isOpen = false;
		if (_camera != null) _camera.enabled = false;
		if (gameObject.activeSelf) gameObject.SetActive(false);
	}

	/// <summary>Returns true when focus consumed Escape; false lets the pause menu close the page.</summary>
	public bool HandleBack()
	{
		if (!_isOpen) return false;
		if (IsPreviewOpen)
		{
			UnfocusCard();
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
		KillTrackScrollTween();
		EndScrollbarDrag();
		if (_revealing) FinishRevealImmediately();
		UnfocusCardImmediate();
		_activeTag = tag;
		UpdateFilterSelection();
		ApplyFilterLayout();
		ScrollTo(0f);
	}

	/// <summary>
	/// Scope tab switch (卡牌 / 局外). Finishes any running reveal, applies the scope's chrome and
	/// layout, then starts this scope's pending unlock reveal before scrolling to the top.
	/// </summary>
	public void SelectScope(CompendiumScope scope)
	{
		if (!_isOpen || _selfPickMode || scope == _activeScope) return;
		CancelPointerButton();
		KillTrackScrollTween();
		EndScrollbarDrag();
		if (_revealing) FinishRevealImmediately();
		UnfocusCardImmediate();
		_activeScope = scope;
		UpdateFilterSelection();
		ApplyScopeChrome();
		ApplyFilterLayout();
		UpdateCounterText();
		if (!BeginPendingRevealForActiveScope()) ScrollTo(0f);
	}

	/// <summary>
	/// Starts the face-up reveal sweep for the ACTIVE scope's pending unlocks. Only in-scope views
	/// are prepared as pending and only their RevealKeys get consumed on completion, so the other
	/// scope's pending entries stay queued for their own tab. Returns true when a reveal started.
	/// </summary>
	private bool BeginPendingRevealForActiveScope()
	{
		CancelReveal();
		var pending = new HashSet<string>(CompendiumUnlockNotice.Snapshot());
		var fresh = new List<CompendiumCardView>();
		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			bool inScope = IsViewInActiveScope(view);
			bool waiting = inScope && view.Entry.IsUnlocked && pending.Contains(view.Entry.RevealKey);
			view.PrepareForOpen(waiting);
			if (waiting) fresh.Add(view);
		}
		if (fresh.Count == 0) return false;
		fresh.Sort(CompareRevealOrder);
		_revealOrder.AddRange(fresh);
		for (int i = 0; i < fresh.Count; i++)
		{
			_revealIds.Add(fresh[i].Entry.RevealKey);
			_revealStates.Add(new RevealState
			{
				View = fresh[i],
				StartMs = RevealFirstDelayMs + i * RevealStaggerMs
			});
		}
		_revealing = true;
		_revealClockMs = 0f;
		ScrollToFirstFresh(fresh[0]);
		return true;
	}

	private bool IsViewInActiveScope(CompendiumCardView view)
	{
		if (view == null || view.Entry == null) return false;
		bool metaScope = _activeScope == CompendiumScope.Meta;
		return metaScope
			? view.Entry.Kind != CompendiumEntryKind.Card
			: view.Entry.Kind == CompendiumEntryKind.Card;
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
		if (IsPreviewOpen) return;
		KillTrackScrollTween();
		ScrollTo(_scrollOffset + delta);
	}

	private void KillTrackScrollTween()
	{
		Tween tween = _trackScrollTween;
		_trackScrollTween = null;
		if (tween != null && tween.IsActive()) tween.Kill();
	}

	/// <summary>Finishes an in-flight scrollbar track tween immediately; test seam so EditMode never waits on real time.</summary>
	public void CompleteTrackScrollForTests()
	{
		Tween tween = _trackScrollTween;
		_trackScrollTween = null;
		if (tween != null && tween.IsActive()) tween.Complete();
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
		// EditMode tests drive HandlePrimaryClickAt / scrollbar seams directly; polling real Input
		// there would read the user's desktop cursor and hover buttons mid-assertion.
		if (Application.isPlaying) HandlePointerInput();
	}

	private void OnDisable()
	{
		CancelPointerButton();
		KillTrackScrollTween();
		EndScrollbarDrag();
		UnfocusCardImmediate();
		CardTagTooltip.ClearCameraOverride();
		if (_revealing) CancelReveal();
	}

	// VISUAL-FIX(2026-12-29): compendium focus spawned a 2.4x clone with dim/close UI, and the scrollbar had no mouse drag.
	//   Cause:    OnCardClicked built a separate preview card and HandlePointerInput blocked focus clicks behind preview mode with no scrollbar hit path.
	//   Affects:  CompendiumPage (HandlePointerInput, HandlePrimaryClickAt, FocusCard, UnfocusCard, scrollbar drag helpers)
	//   Regress:  RC-20261229-compendium-focus-hover-scrollbar: focus enlarges the original view in place, any click or Esc only unfocuses, scrollbar drags and focus locks scroll.
	//   Related:  CompendiumCardView, CardTagTooltip, ShopCardView
	private void HandlePointerInput()
	{
		Vector2 point = ScreenToWorld(Input.mousePosition);
		bool down = Input.GetMouseButtonDown(0);
		bool held = Input.GetMouseButton(0);
		bool up = Input.GetMouseButtonUp(0);

		if (IsPreviewOpen)
		{
			if (HandleSelfPickPreviewPointer(point, down, held, up)) return;
			// While focused, the first left click anywhere only cancels focus; wheel, hover and drag stay locked.
			EndScrollbarDrag();
			CancelPointerButton();
			UpdateHover(new Vector2(10000f, 10000f));
			if (down) HandlePrimaryClickAt(point);
			return;
		}

		if (_draggingScrollBar)
		{
			CancelPointerButton();
			UpdateHover(new Vector2(10000f, 10000f));
			if (up || !held)
			{
				EndScrollbarDrag();
				return;
			}
			UpdateScrollbarDragAt(point);
			return;
		}

		float wheel = Input.mouseScrollDelta.y;
		if (Mathf.Abs(wheel) > 0.001f && !_revealing) ScrollBy(-wheel * ScrollStep);

		if (down)
		{
			HandlePrimaryClickAt(point);
			if (_draggingScrollBar) return;
		}
		else if (up)
		{
			HandlePrimaryReleaseAt(point);
		}
		UpdateHover(point);
	}

	/// <summary>Input-independent primary-click decision shared by mouse input and EditMode tests.</summary>
	public void HandlePrimaryClickAt(Vector2 worldPoint)
	{
		if (!_isOpen) return;
		if (IsPreviewOpen)
		{
			if (TrySelfPickSelectButtonClick(worldPoint)) return;
			UnfocusCard();
			return;
		}
		if (_draggingScrollBar) return;

		if (!_revealing && IsScrollbarHit(worldPoint) && BeginScrollbarDragAt(worldPoint)) return;

		CompendiumWorldButton hit = FindButtonAt(worldPoint);
		if (hit != null)
		{
			_pointerButton = hit;
			hit.SetHovered(true);
			hit.PointerDown();
			return;
		}

		if (!_revealing && worldPoint.y <= _viewportTop && worldPoint.y >= _viewportBottom)
		{
			for (int i = 0; i < _views.Count; i++)
			{
				CompendiumCardView view = _views[i];
				if (!view.gameObject.activeSelf || !view.CanInteract) continue;
				Vector3 p = view.transform.position;
				if (Mathf.Abs(worldPoint.x - p.x) <= CellWidth * 0.5f &&
					Mathf.Abs(worldPoint.y - p.y) <= CellHeight * 0.5f)
				{
					view.TriggerClick();
					return;
				}
			}
		}
	}

	public void HandlePrimaryReleaseAt(Vector2 worldPoint)
	{
		if (_pointerButton == null) return;
		CompendiumWorldButton pressed = _pointerButton;
		_pointerButton = null;
		pressed.PointerUp(pressed.Contains(worldPoint));
	}

	public bool IsScrollbarHit(Vector2 worldPoint)
	{
		if (_maxScroll <= 0.0001f) return false;
		if (Mathf.Abs(worldPoint.x - _scrollBarX) > ScrollBarHitHalfWidth) return false;
		float trackTop = _viewportTop - 0.05f;
		float trackBottom = _viewportBottom + 0.05f;
		return worldPoint.y >= trackBottom - 0.1f && worldPoint.y <= trackTop + 0.1f;
	}

	// VISUAL-FIX(2026-12-29): clicking the scrollbar track teleported _scrollOffset instantly.
	//   Cause:    BeginScrollbarDragAt's track branch called ScrollTo directly on press instead of tweening.
	//   Affects:  CompendiumPage.BeginScrollbarDragAt / UpdateScrollbarDragAt / EndScrollbarDrag, ScrollBy, Close, OnDisable
	//   Regress:  RC-20261229-compendium-scrollbar-track-smooth-scroll: track click tweens _scrollOffset over 0.2s OutCubic
	//             (unscaled, keeps running after pointer release); moving > 0.01 units while held or grabbing handle
	//             kills the tween and switches to 1:1 drag; wheel, focus, filter rebuild and close kill it.
	//   Related:  PhysButton unscaled DOTween motion, RC-20261229-compendium-focus-hover-scrollbar focus scroll lock
	public bool BeginScrollbarDragAt(Vector2 worldPoint)
	{
		if (IsPreviewOpen || _revealing || _maxScroll <= 0.0001f || !IsScrollbarHit(worldPoint)) return false;
		CancelPointerButton();
		KillTrackScrollTween();
		if (_scrollHandleHeight <= 0f) UpdateScrollbar();

		float trackTop = _viewportTop - 0.05f;
		float trackBottom = _viewportBottom + 0.05f;
		float trackHeight = trackTop - trackBottom;
		float travel = Mathf.Max(0.0001f, trackHeight - _scrollHandleHeight);
		float normalized = Mathf.Clamp01(_scrollOffset / _maxScroll);
		float handleBottom = trackBottom + (1f - normalized) * travel;
		float handleCenterY = handleBottom + _scrollHandleHeight * 0.5f;

		if (worldPoint.y >= handleBottom && worldPoint.y <= handleBottom + _scrollHandleHeight)
		{
			// Grabbing the handle itself keeps its current offset so it never jumps on press.
			_dragPointerOffsetY = worldPoint.y - handleCenterY;
			_scrollbarDragFromTrack = false;
			_scrollbarDragMoved = true;
		}
		else
		{
			// Track click smooth-scrolls the handle center toward that y; dragging before release takes over 1:1.
			_dragPointerOffsetY = 0f;
			_scrollbarDragFromTrack = true;
			_scrollbarDragMoved = false;
			_scrollbarDragPressPoint = worldPoint;
			float ratio = 1f - (worldPoint.y - trackBottom - _scrollHandleHeight * 0.5f) / travel;
			float targetOffset = Mathf.Clamp01(ratio) * _maxScroll;
			if (Mathf.Abs(targetOffset - _scrollOffset) > 0.0001f)
			{
				_trackScrollTween = DOTween.To(() => _scrollOffset, v => ScrollTo(v), targetOffset, ScrollbarTrackSmoothDuration)
					.SetEase(Ease.OutCubic)
					.SetUpdate(UpdateType.Normal, true)
					.SetTarget(this);
			}
		}

		_scrollbarDragPressPoint = worldPoint;
		_draggingScrollBar = true;
		UpdateHover(new Vector2(10000f, 10000f));
		return true;
	}

	public void UpdateScrollbarDragAt(Vector2 worldPoint)
	{
		if (!_draggingScrollBar || IsPreviewOpen || _maxScroll <= 0.0001f) return;
		if (_scrollbarDragFromTrack && !_scrollbarDragMoved)
		{
			// Holding the button still after a track click must not interrupt the smooth tween.
			if (Vector2.Distance(worldPoint, _scrollbarDragPressPoint) <= 0.01f) return;
			_scrollbarDragMoved = true;
			_dragPointerOffsetY = 0f;
			KillTrackScrollTween();
		}

		float trackTop = _viewportTop - 0.05f;
		float trackBottom = _viewportBottom + 0.05f;
		float trackHeight = trackTop - trackBottom;
		float travel = Mathf.Max(0.0001f, trackHeight - _scrollHandleHeight);
		float handleCenterY = worldPoint.y - _dragPointerOffsetY;
		float normalized = 1f - (handleCenterY - trackBottom - _scrollHandleHeight * 0.5f) / travel;
		ScrollTo(Mathf.Clamp01(normalized) * _maxScroll);
	}

	public void EndScrollbarDrag()
	{
		_draggingScrollBar = false;
		_dragPointerOffsetY = 0f;
		_scrollbarDragFromTrack = false;
		_scrollbarDragMoved = false;
		// Do not kill _trackScrollTween here: a click-release must finish its smooth scroll.
	}

	private CompendiumWorldButton FindButtonAt(Vector2 point)
	{
		if (_cardScopeButton != null && _cardScopeButton.gameObject.activeSelf && _cardScopeButton.Contains(point))
			return _cardScopeButton;
		if (_metaScopeButton != null && _metaScopeButton.gameObject.activeSelf && _metaScopeButton.Contains(point))
			return _metaScopeButton;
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
		if (_cardScopeButton != null) _cardScopeButton.SetHovered(_cardScopeButton == hitButton);
		if (_metaScopeButton != null) _metaScopeButton.SetHovered(_metaScopeButton == hitButton);

		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			bool hovered = false;
			if (!_revealing && !_draggingScrollBar && !IsPreviewOpen && !overButton &&
				!IsScrollbarHit(point) && view.gameObject.activeSelf && view.CanInteract &&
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
			// 局外 views have no card back: hold collapsed through the first half, then grow the
			// already-shown face open with the same eased curve instead of shrinking a back away.
			bool metaView = state.View.Entry != null && state.View.Entry.Kind != CompendiumEntryKind.Card;
			if (local < RevealHalfMs)
			{
				float u = Mathf.Clamp01(local / RevealHalfMs);
				state.View.SetRevealScaleX(metaView ? 0f : 1f - u * u);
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
				state.View.SetRevealScaleX(metaView ? u * u : 1f - (1f - u) * (1f - u));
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
		bool same = fresh.Count == _entries.Count;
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

		List<CompendiumEntry> freshMeta = BuildMetaEntries();
		bool metaSame = freshMeta.Count == _metaEntries.Count;
		if (metaSame)
		{
			for (int i = 0; i < freshMeta.Count; i++)
			{
				if (_metaEntries[i].MetaId != freshMeta[i].MetaId ||
					_metaEntries[i].Kind != freshMeta[i].Kind ||
					_metaEntries[i].IsUnlocked != freshMeta[i].IsUnlocked ||
					_metaEntries[i].MetaLevel != freshMeta[i].MetaLevel ||
					_metaEntries[i].DisplayName != freshMeta[i].DisplayName ||
					_metaEntries[i].EffectText != freshMeta[i].EffectText)
				{
					metaSame = false;
					break;
				}
			}
		}
		if (same && metaSame) return;

		_entries = fresh;
		_metaEntries = freshMeta;
		_unlockedCount = 0;
		for (int i = 0; i < _entries.Count; i++)
		{
			if (_entries[i].IsUnlocked) _unlockedCount++;
		}
		_metaUnlockedCount = 0;
		for (int i = 0; i < _metaEntries.Count; i++)
		{
			if (_metaEntries[i].IsUnlocked) _metaUnlockedCount++;
		}
		UpdateCounterText();
		if (!_filtersBuilt)
		{
			BuildFilters();
			_filtersBuilt = true;
		}
		RebuildViews();
		_rebuildVersion++;
	}

	private List<CompendiumEntry> BuildMetaEntries()
	{
		MetaProgress progress = MetaProgressStore.Current;
		return CompendiumCatalog.BuildMeta(MetaBonuses.Config, progress);
	}

	/// <summary>Counter reads the ACTIVE scope: cards keep 已解锁 X / Y; 局外 counts its own 23.</summary>
	private void UpdateCounterText()
	{
		if (_counterText == null) return;
		if (_activeScope == CompendiumScope.Meta)
		{
			_counterText.text = "已解锁 " + _metaUnlockedCount + " / " + _metaEntries.Count;
		}
		else
		{
			_counterText.text = "已解锁 " + _unlockedCount + " / " + _entries.Count;
		}
		_counterText.ForceMeshUpdate();
	}

	private void RebuildViews()
	{
		UnfocusCardImmediate();
		KillTrackScrollTween();
		EndScrollbarDrag();
		for (int i = 0; i < _views.Count; i++) DestroyCompat(_views[i].gameObject);
		_views.Clear();
		_cardPrefab = ResolveCardPrefab();
		for (int i = 0; i < _entries.Count; i++)
		{
			CompendiumCardView view = CompendiumCardView.Create(transform, _entries[i], _cardPrefab, 1f,
				RenderLayer, OnCardClicked);
			_views.Add(view);
		}
		// 局外 views share the grid list; ApplyFilterLayout activates only the active scope's rows.
		_metaCardPrefab = ResolveMetaCardPrefab();
		for (int i = 0; i < _metaEntries.Count; i++)
		{
			CompendiumCardView view = CompendiumCardView.Create(transform, _metaEntries[i], _metaCardPrefab, 1f,
				RenderLayer, OnCardClicked);
			_views.Add(view);
		}
	}

	private void OnCardClicked(CompendiumCardView card)
	{
		if (!_isOpen || _revealing || IsPreviewOpen || _draggingScrollBar ||
			card == null || !card.Entry.IsUnlocked) return;
		FocusCard(card);
	}

	private void FocusCard(CompendiumCardView card)
	{
		if (card == null) return;
		UnfocusCardImmediate();
		KillTrackScrollTween();
		EndScrollbarDrag();
		CancelPointerButton();

		_focusedView = card;
		Vector3 slotLocal = GetSlotLocalPosition(card);
		card.transform.localPosition = slotLocal;
		_focusTargetWorldPosition = transform.TransformPoint(
			new Vector3(0f, (_viewportTop + _viewportBottom) * 0.5f, FocusDepthZ));
		Vector3 targetScale = Vector3.one * card.BaseLocalScale.x * PreviewScale;

		card.SetFocusLocked(true);
		card.ResetHoverImmediate();
		if (card.Phys != null) card.Phys.SetEnlargedSorting(true, FocusEnlargedSortingOrder);
		// 局外 views carry no CardPhysObjScript; raise their own renderers instead.
		card.SetEnlargedSorting(true);
		if (card.Entry != null && card.Entry.IsUnlocked && card.Phys != null)
		{
			CardTagTooltip.PinFor(card.Phys);
		}

		KillFocusTweens();
		_focusMoveTween = card.transform.DOMove(_focusTargetWorldPosition, FocusTweenDuration)
			.SetEase(Ease.OutCubic)
			.SetUpdate(UpdateType.Normal, true);
		_focusScaleTween = card.transform.DOScale(targetScale, FocusTweenDuration)
			.SetEase(Ease.OutCubic)
			.SetUpdate(UpdateType.Normal, true);
		UpdateHover(new Vector2(10000f, 10000f));
		OnSelfPickFocusCard(card);
	}

	/// <summary>Animated unfocus: tweens the focused card back to its current grid slot and restores sorting/tooltip.</summary>
	public void UnfocusCard()
	{
		HideSelfPickSelectButton();
		CompendiumCardView focused = _focusedView;
		if (focused == null) return;
		_focusedView = null;
		KillFocusTweens();

		CardTagTooltip.UnpinFor(focused.Phys);
		focused.SetFocusLocked(false);
		focused.ResetHoverImmediate();
		if (focused.Phys != null) focused.Phys.SetEnlargedSorting(false);
		focused.SetEnlargedSorting(false);

		Vector3 slotLocal = GetSlotLocalPosition(focused);
		Vector3 slotWorld = transform.TransformPoint(slotLocal);
		Vector3 restScale = focused.BaseLocalScale;

		if (!focused.gameObject.activeInHierarchy)
		{
			focused.transform.localPosition = slotLocal;
			focused.transform.localScale = restScale;
			return;
		}

		_returnTweenView = focused;
		_focusMoveTween = focused.transform.DOMove(slotWorld, FocusTweenDuration)
			.SetEase(Ease.OutCubic)
			.SetUpdate(UpdateType.Normal, true);
		_focusScaleTween = focused.transform.DOScale(restScale, FocusTweenDuration)
			.SetEase(Ease.OutCubic)
			.SetUpdate(UpdateType.Normal, true)
			.OnComplete(() =>
			{
				if (_returnTweenView == focused) _returnTweenView = null;
			});
	}

	/// <summary>Deterministic EditMode helper: lands active focus/return tweens on their final poses.</summary>
	public void CompleteFocusTweensForTests()
	{
		KillFocusTweens(complete: true);
		if (_focusedView != null)
		{
			_focusedView.transform.localPosition = transform.InverseTransformPoint(_focusTargetWorldPosition);
			_focusedView.transform.localScale = Vector3.one * _focusedView.BaseLocalScale.x * PreviewScale;
		}
		if (_returnTweenView != null)
		{
			_returnTweenView.transform.localPosition = GetSlotLocalPosition(_returnTweenView);
			_returnTweenView.transform.localScale = _returnTweenView.BaseLocalScale;
			_returnTweenView = null;
		}
	}

	private void UnfocusCardImmediate()
	{
		EndScrollbarDrag();
		KillFocusTweens();
		CardTagTooltip.UnpinFor(null);
		HideSelfPickSelectButton();

		CompendiumCardView focused = _focusedView;
		_focusedView = null;
		if (focused == null) return;

		focused.SetFocusLocked(false);
		focused.ResetHoverImmediate();
		if (focused.Phys != null) focused.Phys.SetEnlargedSorting(false);
		focused.SetEnlargedSorting(false);
		focused.transform.localScale = focused.BaseLocalScale;
		if (focused.LayoutIndex >= 0)
		{
			focused.transform.localPosition = GetSlotLocalPosition(focused);
		}
	}

	private void KillFocusTweens(bool complete = false)
	{
		if (_focusMoveTween != null)
		{
			if (complete && _focusMoveTween.IsActive()) _focusMoveTween.Complete();
			else if (_focusMoveTween.IsActive()) _focusMoveTween.Kill();
		}
		if (_focusScaleTween != null)
		{
			if (complete && _focusScaleTween.IsActive()) _focusScaleTween.Complete();
			else if (_focusScaleTween.IsActive()) _focusScaleTween.Kill();
		}
		_focusMoveTween = null;
		_focusScaleTween = null;
	}

	private Vector3 GetSlotLocalPosition(CompendiumCardView view)
	{
		Vector2 p = CardGridLayout.Position(view.LayoutIndex, _visibleCount, Columns, _pitchX, _pitchY);
		float x = _gridCenterX + p.x;
		float y = _viewportTop - GridTopPad - CellHeight * 0.5f + p.y + _scrollOffset;
		return new Vector3(x, y, 0f);
	}

	private void ApplyFilterLayout()
	{
		bool metaScope = _activeScope == CompendiumScope.Meta;
		_visibleCount = 0;
		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			bool visible = IsViewInActiveScope(view) &&
				(metaScope || _activeTag == EnumStorage.Tag.None || view.Entry.HasTag(_activeTag));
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

	/// <summary>
	/// Scope chrome visibility: the 卡牌/局外 tabs hide in self-pick mode (cards only by design);
	/// the tag filter row hides while the 局外 scope is active (its entries carry no tags).
	/// </summary>
	private void ApplyScopeChrome()
	{
		bool metaScope = _activeScope == CompendiumScope.Meta;
		if (_cardScopeButton != null) _cardScopeButton.gameObject.SetActive(!_selfPickMode);
		if (_metaScopeButton != null) _metaScopeButton.gameObject.SetActive(!_selfPickMode);
		if (_selfPickMode) return;
		for (int i = 0; i < _filterButtons.Count; i++)
		{
			_filterButtons[i].gameObject.SetActive(!metaScope);
		}
	}

	private void LayoutVisibleViews()
	{
		for (int i = 0; i < _views.Count; i++)
		{
			CompendiumCardView view = _views[i];
			if (!view.gameObject.activeSelf || view.LayoutIndex < 0) continue;
			if (ReferenceEquals(view, _focusedView) || ReferenceEquals(view, _returnTweenView)) continue;
			view.transform.localPosition = GetSlotLocalPosition(view);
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
		_scrollHandleHeight = canScroll
			? Mathf.Min(trackHeight, Mathf.Max(0.4f, trackHeight * _viewportHeight / Mathf.Max(0.0001f, _contentHeight)))
			: 0f;
		if (!canScroll)
		{
			_draggingScrollBar = false;
			return;
		}
		float normalized = Mathf.Clamp01(_scrollOffset / _maxScroll);
		float handleBottom = trackBottom + (1f - normalized) * (trackHeight - _scrollHandleHeight);
		_scrollHandle.transform.localPosition = new Vector3(_scrollBarX, handleBottom + _scrollHandleHeight * 0.5f, -4.01f);
		_scrollHandle.transform.localScale = new Vector3(ScrollBarWidth, _scrollHandleHeight, 1f);
	}

	private void UpdateFilterSelection()
	{
		for (int i = 0; i < _filterButtons.Count && i < _filterTags.Count; i++)
		{
			_filterButtons[i].SetPressed(_filterTags[i] == _activeTag);
		}
		if (_cardScopeButton != null) _cardScopeButton.SetPressed(_activeScope == CompendiumScope.Cards);
		if (_metaScopeButton != null) _metaScopeButton.SetPressed(_activeScope == CompendiumScope.Meta);
	}

	private void ScrollToFirstFresh(CompendiumCardView firstFresh)
	{
		int row = CardGridLayout.RowOf(firstFresh.LayoutIndex, Columns);
		float cardBottomBelowTop = GridTopPad + row * _pitchY + CellHeight;
		float desired = cardBottomBelowTop - _viewportHeight + GridBottomPad;
		ScrollTo(Mathf.Clamp(desired, 0f, _maxScroll));
	}

	// VISUAL-FIX(2027-01-01): scope tabs sat on the title row, grid columns were indented ~0.45u from the title left edge and floated far from the scrollbar, and switching tabs rebuilt/hid rows.
	//   Cause:     Scope tabs were placed at headerY next to a hardcoded 4.35u offset, BuildFilters ignored scope button extents and leaked old button objects on rebuild, and grid pitch used fixed left/right reserves instead of spanning gridLeft..gridRight.
	//   Affects:   CompendiumPage (BuildWorldChrome, LayoutScopeButtons, BuildFilters, constants ScopeFilterGroupGap/GridScrollBarGap/MaxGridPitchX/MinGridPitchX).
	//   Regress:   RC-20270101-compendium-meta-size-and-scope-tabs: row 1 holds only title/counter/back; row 2 starts with [卡牌][局外] flush at -HalfWidth + ScreenMargin and never moves on scope switch, filters sit after ScopeFilterGroupGap (or flush left in self-pick), col 1 left edge aligns with gridLeft and col 6 right edge stops GridScrollBarGap before ScrollBarX.
	//   Related:   CompendiumWorldButton, CardGridLayout, CompendiumPage.SelfPick.cs
	private void BuildWorldChrome()
	{
		_halfWidth = HalfHeight * Mathf.Max(0.1f, GetCameraAspect());
		_viewportTop = HalfHeight - ViewportTopOffset;
		_viewportBottom = -HalfHeight + ViewportBottomInset;
		_viewportHeight = _viewportTop - _viewportBottom;
		_pitchY = CellHeight + RowGap;
		_scrollBarX = _halfWidth - ScrollBarInset;
		float gridLeft = -_halfWidth + ScreenMargin;
		float gridRight = _scrollBarX - GridScrollBarGap;
		float availableWidth = Mathf.Max(CellWidth, gridRight - gridLeft);
		float fillPitch = (availableWidth - CellWidth) / (Columns - 1);
		_pitchX = Mathf.Clamp(fillPitch, MinGridPitchX, MaxGridPitchX);
		_gridCenterX = (gridLeft + gridRight) * 0.5f;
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

		// Scope tabs sit right of the title; self-pick hides both (ApplyScopeChrome).
		_cardScopeButton = CompendiumWorldButton.Create(transform, _buttonPrefab, CardScopeLabel, ButtonFontSize,
			() => SelectScope(CompendiumScope.Cards));
		_cardScopeButton.SetLayerRecursively(RenderLayer);
		_metaScopeButton = CompendiumWorldButton.Create(transform, _buttonPrefab, MetaScopeLabel, ButtonFontSize,
			() => SelectScope(CompendiumScope.Meta));
		_metaScopeButton.SetLayerRecursively(RenderLayer);
		LayoutScopeButtons();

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
	}

	private float GetCameraAspect()
	{
		if (Screen.width > 0 && Screen.height > 0) return (float)Screen.width / Screen.height;
		return 16f / 9f;
	}

	// Scope tabs live once on the row-2 filter centerline; scope switches only toggle chrome visibility.
	private void LayoutScopeButtons()
	{
		if (_cardScopeButton == null || _metaScopeButton == null) return;
		float row2Y = HalfHeight - FilterCenterOffset;
		_cardScopeButton.transform.localScale = Vector3.one;
		_metaScopeButton.transform.localScale = Vector3.one;

		float cardLeft = -_halfWidth + ScreenMargin;
		_cardScopeButton.transform.localPosition =
			new Vector3(cardLeft + _cardScopeButton.Width * 0.5f, row2Y, -6f);
		float metaLeft = cardLeft + _cardScopeButton.Width + FilterGap;
		_metaScopeButton.transform.localPosition =
			new Vector3(metaLeft + _metaScopeButton.Width * 0.5f, row2Y, -6f);
	}

	private void BuildFilters()
	{
		DestroyFilterButtons();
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

		float filtersStartX = -_halfWidth + ScreenMargin;
		if (!_selfPickMode && _metaScopeButton != null)
		{
			filtersStartX = _metaScopeButton.transform.localPosition.x +
				_metaScopeButton.Width * 0.5f + ScopeFilterGroupGap;
		}
		float available = (_halfWidth - ScreenMargin) - filtersStartX;
		if (available < 0.1f) available = 0.1f;
		float fit = total > available && total > 0f ? available / total : 1f;
		float x = filtersStartX;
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

	private GameObject ResolveMetaCardPrefab()
	{
		if (WorldMetaCardPrefabOverrideForTests != null) return WorldMetaCardPrefabOverrideForTests;
		ShopUXManager ux = ShopUXManager.Instance;
		if (ux == null) ux = UnityEngine.Object.FindAnyObjectByType<ShopUXManager>(FindObjectsInactive.Include);
		return ux != null ? ux.metaCardPrefab : null;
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
