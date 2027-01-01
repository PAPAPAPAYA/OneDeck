using System;
using System.Collections.Generic;
using UnityEngine;

// Self-pick selection overlay reused on top of the single CompendiumPage instance:
// locked cards stay dimmed, owned cards can be focused, and a left-side 选择 button
// confirms the pick and hands the enlarged card visual off to the shop flight.
public partial class CompendiumPage
{
	private const float SelfPickNoFilterTopOffset = HeaderCenterOffset + 0.78f;
	private const float SelfPickButtonGap = 0.55f;

	private bool _selfPickMode;
	private bool _selfPickShowTagFilters;
	private string _selfPickHeaderText = string.Empty;
	private Action<CompendiumCardView> _selfPickOnConfirm;
	private CompendiumWorldButton _selfPickSelectButton;
	private bool _selfPickConfirmInFlight;

	public bool IsSelfPickMode => _selfPickMode;
	public bool SelfPickShowTagFilters => _selfPickShowTagFilters;
	public string SelfPickHeaderText => _selfPickHeaderText;
	public CompendiumWorldButton SelfPickSelectButton => _selfPickSelectButton;

	/// <summary>
	/// Opens the page in self-pick mode. Entries carry real locked/unlocked state; no unlock
	/// reveal is played and the grid starts at the top.
	/// </summary>
	public bool OpenSelfPick(List<CompendiumEntry> entries, string headerText, bool showTagFilters,
		Action<CompendiumCardView> onConfirm)
	{
		if (_isOpen) return false;
		if (_selfPickMode) ExitSelfPickMode();
		_entries = entries != null ? new List<CompendiumEntry>(entries) : new List<CompendiumEntry>();
		_unlockedCount = 0;
		for (int i = 0; i < _entries.Count; i++)
		{
			CompendiumEntry entry = _entries[i];
			if (entry != null && entry.IsUnlocked && !entry.IsPending) _unlockedCount++;
		}
		_selfPickMode = true;
		_selfPickShowTagFilters = showTagFilters;
		_selfPickHeaderText = headerText ?? string.Empty;
		_selfPickOnConfirm = onConfirm;
		_selfPickConfirmInFlight = false;
		// Self-pick is a cards-only flow: force the cards scope and hide the 卡牌/局外 tabs.
		_activeScope = CompendiumScope.Cards;
		_activeTag = EnumStorage.Tag.None;
		_filtersBuilt = false;
		DestroyFilterButtons();
		_titleText.text = "图鉴";
		_counterText.text = _selfPickHeaderText;
		_counterText.ForceMeshUpdate(false, false);
		_viewportTop = showTagFilters
			? HalfHeight - ViewportTopOffset
			: HalfHeight - SelfPickNoFilterTopOffset;
		_viewportHeight = _viewportTop - _viewportBottom;
		RefreshTopMaskForViewport();
		if (showTagFilters)
		{
			BuildFilters();
			_filtersBuilt = true;
		}
		RebuildViews();
		_isOpen = true;
		gameObject.SetActive(true);
		_camera.enabled = true;
		UnfocusCardImmediate();
		CardTagTooltip.SetCameraOverride(_camera, RenderLayer);
		UpdateFilterSelection();
		ApplyScopeChrome();
		ApplyFilterLayout();
		CancelReveal();
		for (int i = 0; i < _views.Count; i++)
		{
			_views[i].PrepareForOpen(false);
		}
		ApplyFilterLayout();
		ScrollTo(0f);
		return true;
	}

	/// <summary>Restores the normal compendium viewport/filter state before a regular Open().</summary>
	private void ExitSelfPickMode()
	{
		if (!_selfPickMode) return;
		_selfPickMode = false;
		_selfPickShowTagFilters = true;
		_selfPickOnConfirm = null;
		_selfPickHeaderText = string.Empty;
		_selfPickConfirmInFlight = false;
		HideSelfPickSelectButton();
		if (_selfPickSelectButton != null)
		{
			DestroyCompat(_selfPickSelectButton.gameObject);
			_selfPickSelectButton = null;
		}
		DestroyFilterButtons();
		_viewportTop = HalfHeight - ViewportTopOffset;
		_viewportHeight = _viewportTop - _viewportBottom;
		RefreshTopMaskForViewport();
		_filtersBuilt = false;
		_activeTag = EnumStorage.Tag.None;
		// Normal opens resume on the cards scope tab.
		_activeScope = CompendiumScope.Cards;
		_titleText.text = "图鉴";
		// Force RefreshCatalog to rebuild entries, counter text, views and the tag filter row.
		_entries.Clear();
		_unlockedCount = 0;
	}

	private void RefreshTopMaskForViewport()
	{
		if (_topMask == null) return;
		float topMaskTop = HalfHeight + 1f;
		float topMaskHeight = topMaskTop - _viewportTop;
		_topMask.transform.localPosition = new Vector3(0f, _viewportTop + topMaskHeight * 0.5f, -5f);
		_topMask.transform.localScale = new Vector3(_halfWidth * 2f + 1f, topMaskHeight, 1f);
	}

	private void DestroyFilterButtons()
	{
		for (int i = 0; i < _filterButtons.Count; i++)
		{
			if (_filterButtons[i] != null) DestroyCompat(_filterButtons[i].gameObject);
		}
		_filterButtons.Clear();
		_filterTags.Clear();
	}

	private void EnsureSelfPickSelectButton()
	{
		if (_selfPickSelectButton != null) return;
		_selfPickSelectButton = CompendiumWorldButton.Create(transform, _buttonPrefab, "选择",
			ButtonFontSize, OnSelfPickConfirmClick);
		_selfPickSelectButton.SetLayerRecursively(RenderLayer);
		_selfPickSelectButton.gameObject.SetActive(false);
	}

	// VISUAL-FIX(2027-01-01): Self-pick 选择 button landed on the right of the focused card and stacked on the pinned tag tooltip.
	//   Cause:    FocusCard invokes this hook while the card's 0.2s fly-to-center tween has only just started, so the pinned
	//             tooltip panel still sits beside the clicked grid cell; querying CardTagTooltip.TryGetPinnedPanelScreenCenter
	//             at that moment returned the stale pre-focus side and flipped the button to the right.
	//   Affects:  CompendiumPage.OnSelfPickFocusCard (self-pick confirm button placement)
	//   Regress:  RC-20270101-compendium-selfpick-select-left-button: focus an unlocked card from a left-column and a
	//             right-column source cell; the 选择 button must always sit left of the focused card with a clear gap from
	//             the face, vertically centered and in front of it, while the pinned tag tooltip stays on the right, and
	//             both placements must match exactly regardless of the source column.
	//   Related:  CardTagTooltip (its layout and placement are intentionally untouched)
	// FocusCard hook: the confirm button ALWAYS sits left of the focused card because the right side
	// belongs to the pinned tag tooltip, and when this hook runs the card's fly-to-center tween has
	// only just started, so the tooltip panel still sits at the pre-focus grid cell and its screen
	// position cannot be queried to pick a side.
	private void OnSelfPickFocusCard(CompendiumCardView card)
	{
		if (!_selfPickMode || card == null || card.Entry == null || !card.Entry.IsUnlocked)
		{
			HideSelfPickSelectButton();
			return;
		}
		EnsureSelfPickSelectButton();
		float cardHalfWidth = CellWidth * PreviewScale * 0.5f;
		float buttonScale = Mathf.Abs(_selfPickSelectButton.transform.localScale.x);
		if (buttonScale <= 0f) buttonScale = 1f;
		float buttonWidth = _selfPickSelectButton.Width * buttonScale;
		float offset = cardHalfWidth + SelfPickButtonGap + buttonWidth * 0.5f;
		float x = _focusTargetWorldPosition.x - offset;
		// Narrow-aspect fallback only: keep the button inside the left screen edge (no-op at 16:9).
		float halfWorldWidth = _camera != null
			? _camera.orthographicSize * _camera.aspect
			: _halfWidth;
		float leftLimit = _focusTargetWorldPosition.x - halfWorldWidth + ScreenMargin + buttonWidth * 0.5f;
		if (x < leftLimit) x = leftLimit;
		// Sit in front of the focused card so the button never hides behind the card face.
		_selfPickSelectButton.transform.position = new Vector3(x, _focusTargetWorldPosition.y, _focusTargetWorldPosition.z - 1f);
		_selfPickSelectButton.SetHovered(false);
		_selfPickSelectButton.gameObject.SetActive(true);
	}

	private void HideSelfPickSelectButton()
	{
		if (_selfPickSelectButton == null) return;
		if (_pointerButton == _selfPickSelectButton)
		{
			_pointerButton = null;
			_selfPickSelectButton.CancelPointer();
		}
		_selfPickSelectButton.SetHovered(false);
		if (_selfPickSelectButton.gameObject.activeSelf) _selfPickSelectButton.gameObject.SetActive(false);
	}

	// Preview-mode pointer routing: the confirm button must stay clickable/hoverable while the
	// normal preview rule ("first click anywhere unfocuses") applies everywhere else.
	private bool HandleSelfPickPreviewPointer(Vector2 point, bool down, bool held, bool up)
	{
		if (!_selfPickMode || _selfPickSelectButton == null || !_selfPickSelectButton.gameObject.activeInHierarchy)
			return false;
		bool over = _selfPickConfirmInFlight ? false : _selfPickSelectButton.Contains(point);
		if (_pointerButton == _selfPickSelectButton)
		{
			if (!held || up)
			{
				HandlePrimaryReleaseAt(point);
				return true;
			}
			_selfPickSelectButton.SetHovered(over);
			return true;
		}
		_selfPickSelectButton.SetHovered(over);
		if (down && over)
		{
			CancelPointerButton();
			_pointerButton = _selfPickSelectButton;
			_selfPickSelectButton.PointerDown();
			return true;
		}
		return over;
	}

	private bool TrySelfPickSelectButtonClick(Vector2 worldPoint)
	{
		if (!_selfPickMode || _selfPickConfirmInFlight || _selfPickSelectButton == null
			|| !_selfPickSelectButton.gameObject.activeInHierarchy || !_selfPickSelectButton.Contains(worldPoint))
			return false;
		_selfPickSelectButton.PointerDown();
		_selfPickSelectButton.PointerUp(true);
		return true;
	}

	private void OnSelfPickConfirmClick()
	{
		if (!_selfPickMode || _selfPickConfirmInFlight) return;
		CompendiumCardView view = _focusedView;
		if (view == null || view.Entry == null || !view.Entry.IsUnlocked) return;
		_selfPickConfirmInFlight = true;
		HideSelfPickSelectButton();
		_selfPickOnConfirm?.Invoke(view);
	}

	/// <summary>
	/// Detaches the focused card's visual from the compendium camera space and returns it posed
	/// in the shop camera's screen-equivalent position/scale (caller then launches the flight).
	/// </summary>
	public GameObject DetachFocusedCardForFlight(CompendiumCardView view, float targetPlaneZ,
		out Vector3 startWorldPosition, out Vector3 startWorldScale)
	{
		startWorldPosition = Vector3.zero;
		startWorldScale = Vector3.one;
		if (view == null || _camera == null) return null;
		if (_focusedView == view) _focusedView = null;
		_views.Remove(view);
		KillFocusTweens();
		HideSelfPickSelectButton();
		CancelPointerButton();
		KillTrackScrollTween();
		EndScrollbarDrag();
		CardTagTooltip.UnpinFor(view.Phys);
		view.SetFocusLocked(false);
		view.ResetHoverImmediate();
		if (view.Phys != null) view.Phys.SetEnlargedSorting(false);

		Transform viewTransform = view.transform;
		Vector3 worldCenter = viewTransform.position;
		float worldHeight = CompendiumCardView.CardHeight * Mathf.Abs(viewTransform.lossyScale.y);
		Vector3 screenCenter = _camera.WorldToScreenPoint(worldCenter);
		Vector3 screenTop = _camera.WorldToScreenPoint(worldCenter + Vector3.up * (worldHeight * 0.5f));
		float pixelHeight = Mathf.Abs(screenTop.y - screenCenter.y) * 2f;

		Camera mainCamera = Camera.main != null ? Camera.main : _camera;
		if (mainCamera.orthographic)
		{
			float depth = Mathf.Abs(targetPlaneZ - mainCamera.transform.position.z);
			Vector3 mainWorld = mainCamera.ScreenToWorldPoint(new Vector3(screenCenter.x, screenCenter.y, Mathf.Max(0.1f, depth)));
			mainWorld.z = targetPlaneZ;
			startWorldPosition = mainWorld;
			float pixelsPerUnit = Screen.height / (2f * Mathf.Max(0.001f, mainCamera.orthographicSize));
			float scale = pixelHeight / Mathf.Max(0.001f, pixelsPerUnit) / Mathf.Max(0.001f, CompendiumCardView.CardHeight);
			startWorldScale = new Vector3(scale, scale, 1f);
		}
		else
		{
			startWorldPosition = worldCenter;
			startWorldScale = viewTransform.lossyScale;
		}
		viewTransform.SetParent(null, true);
		viewTransform.position = startWorldPosition;
		viewTransform.rotation = Quaternion.identity;
		viewTransform.localScale = startWorldScale;
		return view.gameObject;
	}
}
