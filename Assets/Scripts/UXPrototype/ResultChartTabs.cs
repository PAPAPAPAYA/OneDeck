using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// Raised/pressed pill button in the Result page's button language (ruling 17 + 12-12
/// feedback: pills match the game's other buttons — the RoundedCorner 9-sliced sprite the
/// shop HUD buttons use, tinted with the shared ButtonFace slot): raised = face background
/// + hard 2px offset shadow; selected = the StartCard gold face + navy label, kept at
/// the SAME raised rest pose and shadow, so the selected pill never shrinks and stays the
/// most salient tab (the shop's disabled look is reserved for "cannot act", not "you are
/// here"). The root Image doubles as the shadow AND the raycast target — clicks over
/// buttons must not advance the Result page (plan §4.1 gating contract). Shared by the tab
/// row, the global scale toggle, and the Phase 3 page assembly.
/// </summary>
public class ResultPillButton
{
	public GameObject root;
	public Button button;
	public Image shadow;
	public Image face;
	public TMP_Text label;
	public RectTransform hitRect;

	private static readonly List<ResultPillButton> LivePills = new List<ResultPillButton>();
	private static readonly Dictionary<Transform, int> _lastRefreshFrameByParent = new Dictionary<Transform, int>();

	private static Sprite _cornerSprite;

	/// <summary>RoundedCorner 9-sliced sprite (moved under Resources; shop HUD buttons share it).</summary>
	public static Sprite CornerSprite
	{
		get
		{
			if (_cornerSprite == null)
			{
				var all = Resources.LoadAll<Sprite>("Sprites/RoundedCorner");
				foreach (var s in all)
				{
					if (s != null && s.name == "9-Sliced") { _cornerSprite = s; break; }
				}
				if (_cornerSprite == null && all != null && all.Length > 0) _cornerSprite = all[0];
			}
			return _cornerSprite;
		}
	}

	// Hard-shadow/press/hover geometry (reference pixels), shop PhysButton pattern: the FACE
	// DISPLACES as a whole (size unchanged) — rest lifts 3px up-left off the shadow, hover
	// tweens to 5px toward the top-left light (OutBack + overshoot 2.2), press drops flat
	// into the shadow slot (ruling 17). Durations and overshoot share PhysButton's single
	// source. Shadow is near-solid — 0.45 alpha vanished on the dark page.
	private const float RaisedLift = 3f;
	private const float HoverLift = 5f;
	private const float HoverDuration = PhysButton.SharedHoverDuration;
	private const float PressDuration = PhysButton.SharedPressDuration;
	private const float HoverOvershoot = PhysButton.SharedHoverOvershoot;

	public static Vector2 PressOffset => Vector2.zero;
	private static Vector2 RaisedOffset => new Vector2(-RaisedLift, RaisedLift);
	private static Vector2 HoverOffset => new Vector2(-HoverLift, HoverLift);

	public static ResultPillButton Create(Transform parent, string text, Vector2 size, TMP_FontAsset font, Action onClick)
	{
		Color faceColor = GameColorPalette.ButtonFaceColor; // same face slot as shop top-bar/reroll/price buttons
		Color inkColor = GameColorPalette.ResultChartInkColor;
		Color shadowColor = GameColorPalette.ButtonShadowColor;

		var result = new ResultPillButton();
		result.root = new GameObject("Pill_" + text, typeof(RectTransform), typeof(Image));
		result.root.transform.SetParent(parent, false);
		var rootRect = (RectTransform)result.root.transform;
		rootRect.sizeDelta = size;
		result.shadow = result.root.GetComponent<Image>();
		result.shadow.sprite = CornerSprite;
		result.shadow.type = CornerSprite != null ? Image.Type.Sliced : Image.Type.Simple;
		result.shadow.color = shadowColor;
		result.shadow.raycastTarget = true;

		Canvas canvas = result.root.GetComponentInParent<Canvas>();
		float canvasScale = canvas != null && canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
		ApplyPillCornerLock(result.shadow, canvasScale, Screen.height);

		var faceGo = new GameObject("Face", typeof(RectTransform), typeof(Image));
		faceGo.transform.SetParent(result.root.transform, false);
		var faceRect = (RectTransform)faceGo.transform;
		faceRect.anchorMin = Vector2.zero;
		faceRect.anchorMax = Vector2.one;
		result.face = faceGo.GetComponent<Image>();
		result.face.sprite = CornerSprite;
		result.face.type = CornerSprite != null ? Image.Type.Sliced : Image.Type.Simple;
		result.face.color = faceColor;
		result.face.raycastTarget = false;
		ApplyPillCornerLock(result.face, canvasScale, Screen.height);

		var labelGo = new GameObject("Label", typeof(RectTransform));
		labelGo.transform.SetParent(faceGo.transform, false);
		var labelRect = (RectTransform)labelGo.transform;
		labelRect.anchorMin = Vector2.zero;
		labelRect.anchorMax = Vector2.one;
		labelRect.offsetMin = new Vector2(6f, 0f);
		labelRect.offsetMax = new Vector2(-6f, 0f);
		result.label = labelGo.AddComponent<TextMeshProUGUI>();
		result.label.font = font != null ? font : TMP_Settings.defaultFontAsset;
		result.label.text = text;
		result.label.fontSize = 22;
		result.label.alignment = TextAlignmentOptions.Midline;
		result.label.raycastTarget = false;

		// Transparent raycast pad expands the click target beyond the Face without moving
		// root/shadow or changing ApplyLift's Face offset contract.
		var hitGo = new GameObject("Hit", typeof(RectTransform));
		hitGo.transform.SetParent(result.root.transform, false);
		result.hitRect = (RectTransform)hitGo.transform;
		result.hitRect.anchorMin = new Vector2(0.5f, 0.5f);
		result.hitRect.anchorMax = new Vector2(0.5f, 0.5f);
		result.hitRect.pivot = new Vector2(0.5f, 0.5f);
		result.hitRect.anchoredPosition = Vector2.zero;
		var hitImage = hitGo.AddComponent<Image>();
		hitImage.color = new Color(0f, 0f, 0f, 0f);
		hitImage.raycastTarget = true;
		result.hitRect.sizeDelta = size + new Vector2(ButtonHitArea.HitPadWorld * 20f, ButtonHitArea.HitPadWorld * 20f);
		result.hitRect.SetAsLastSibling();

		result.button = result.root.AddComponent<Button>();
		result.button.targetGraphic = result.face;
		result.button.transition = Selectable.Transition.None; // pressed look is set by SetPressed, not color tint
		if (onClick != null) result.button.onClick.AddListener(() => onClick());

		result.ApplyLift(RaisedOffset, false); // initial raised pose
		var hover = result.root.AddComponent<ResultPillHover>();
		var pill = result;
		hover.onHover = h => pill.HandleHover(h);
		hover.onPress = pill.HandlePointerPress;
		hover.onPressCancel = () => pill.HandlePointerRelease(false);
		hover.onRelease = inside => pill.HandlePointerRelease(inside);

		result.SetPressed(false);
		LivePills.Add(result);
		RefreshSiblings(parent, true);
		return result;
	}

	public void RefreshHitArea()
	{
		if (root != null) RefreshSiblings(root.transform.parent, true);
	}

	/// <summary>
	/// Pure non-overlap solver for uGUI pill hit rects: each ideal rect is face + 2*padRef,
	/// each lower bound is the face rest rect itself.
	/// </summary>
	public static List<Rect> ComputeNonOverlappingHitRects(IList<Rect> faceRestRects, float padRef)
	{
		var desired = new List<Rect>(faceRestRects.Count);
		for (int i = 0; i < faceRestRects.Count; i++)
		{
			desired.Add(ButtonHitArea.ComputeDesiredRect(faceRestRects[i].center, faceRestRects[i].size, padRef));
		}
		return ButtonHitArea.ResolveNonOverlap(desired, faceRestRects, null);
	}

	public static float ComputePadRef(Transform context)
	{
		Canvas canvas = context != null ? context.GetComponentInParent<Canvas>() : null;
		float canvasScale = canvas != null && canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
		return ButtonHitArea.ComputePillPadRef(canvasScale, Screen.height);
	}

	/// <summary>
	/// Reference-pixel radius of the unified 0.20 world-unit pill corner circle for a canvas
	/// scale and screen height, so every pill Face/Shadow renders the same on-screen corner
	/// circle as the world buttons at any resolution or window scale.
	/// </summary>
	public static float ComputeCornerRadiusRef(float canvasScaleFactor, float screenHeight)
	{
		float safeScale = canvasScaleFactor > 0.01f ? canvasScaleFactor : 1f;
		float screenPxPerWorldUnit = Mathf.Max(1f, screenHeight) / (2f * ButtonHitArea.ReferenceCameraHalfHeight);
		float targetScreenPx = ButtonHitArea.CornerRadiusWorld * screenPxPerWorldUnit;
		return targetScreenPx / safeScale;
	}

	// VISUAL-FIX(2027-01-01): code-built pause/result/registration pills rendered oversized
	//   corner arcs, and thin pills (pause mute 40 ref) got one axis squashed into a
	//   half-round/ellipse by GetAdjustedBorders.
	//   Cause:    CornerSprite was applied without a pixelsPerUnitMultiplier, leaving the
	//             sliced corner at 25 ref regardless of canvas scale or the 0.20 world-unit
	//             target shared with the world buttons.
	//   Affects:  ResultPillButton.Create / RefreshSiblings Face + Shadow corner lock.
	//   Regress:  RC-20270101-button-align-geometry-e-hit-p012 — every pill Face/Shadow corner
	//             stays one 0.20 world-unit circle on screen (~17.82px at 1080p); pause panel
	//             background plates keep their 25-ref corners.
	//   Related:  PauseMenu.StyleRounded slider/handle corner lock; world PhysButton circles.
	private static void ApplyPillCornerLock(Image img, float canvasScale, float screenHeight)
	{
		if (img == null || img.sprite == null || img.pixelsPerUnit <= 0f) return;
		float cornerRadiusRef = ComputeCornerRadiusRef(canvasScale, screenHeight);
		img.pixelsPerUnitMultiplier = img.sprite.border.x / (cornerRadiusRef * img.pixelsPerUnit);
	}

	public static void RefreshSiblings(Transform parent, bool force = false)
	{
		if (parent == null) return;
		int frame = Time.frameCount;
		if (!force && _lastRefreshFrameByParent.TryGetValue(parent, out int last) && last == frame) return;
		_lastRefreshFrameByParent[parent] = frame;

		for (int i = LivePills.Count - 1; i >= 0; i--)
		{
			if (LivePills[i] == null || LivePills[i].root == null) LivePills.RemoveAt(i);
		}
		var group = new List<ResultPillButton>();
		for (int i = 0; i < LivePills.Count; i++)
		{
			ResultPillButton p = LivePills[i];
			if (p.root.transform.parent == parent) group.Add(p);
		}
		if (group.Count == 0) return;
		group.Sort((a, b) => a.root.GetInstanceID().CompareTo(b.root.GetInstanceID()));

		RectTransform parentRect = parent as RectTransform;
		float padRef = ComputePadRef(parent);
		Canvas refreshCanvas = parent.GetComponentInParent<Canvas>();
		float refreshCanvasScale = refreshCanvas != null && refreshCanvas.scaleFactor > 0.01f ? refreshCanvas.scaleFactor : 1f;
		var faceRects = new List<Rect>(group.Count);
		var centersInParent = new List<Vector2>(group.Count);
		for (int i = 0; i < group.Count; i++)
		{
			RectTransform rr = (RectTransform)group[i].root.transform;
			Vector3 centerLocal = rr.TransformPoint(rr.rect.center);
			Vector2 inParent = parentRect != null
				? (Vector2)parentRect.InverseTransformPoint(centerLocal)
				: new Vector2(rr.localPosition.x, rr.localPosition.y);
			Vector2 size = new Vector2(Mathf.Abs(rr.rect.width * rr.localScale.x), Mathf.Abs(rr.rect.height * rr.localScale.y));
			faceRects.Add(new Rect(inParent - size * 0.5f, size));
			centersInParent.Add(inParent);
		}
		List<Rect> resolved = ComputeNonOverlappingHitRects(faceRects, padRef);
		for (int i = 0; i < group.Count; i++)
		{
			ResultPillButton p = group[i];
			if (p.hitRect == null) continue;
			p.hitRect.sizeDelta = resolved[i].size;
			if (parentRect != null)
			{
				Vector3 worldCenter = parentRect.TransformPoint(resolved[i].center.x, resolved[i].center.y, 0f);
				Vector3 rootLocal = ((RectTransform)p.root.transform).InverseTransformPoint(worldCenter);
				p.hitRect.localPosition = new Vector3(rootLocal.x, rootLocal.y, 0f);
			}
			ApplyPillCornerLock(p.shadow, refreshCanvasScale, Screen.height);
			ApplyPillCornerLock(p.face, refreshCanvasScale, Screen.height);
		}
	}

	private bool _pressed;
	private bool _disabled;
	private bool _pointerPressed;
	private Tween _liftTween;

	public bool IsDisabled => _disabled;
	public bool IsPointerPressing => _pointerPressed;
	public Vector2 LastLiftTarget { get; private set; }

	private void ApplyLift(Vector2 lift, bool animate)
	{
		ApplyLift(lift, animate, HoverDuration, Ease.OutBack, HoverOvershoot);
	}

	private void ApplyLift(Vector2 lift, bool animate, float duration, Ease ease, float? overshoot = null)
	{
		var faceRect = (RectTransform)face.transform;
		LastLiftTarget = lift;
		if (_liftTween != null)
		{
			if (_liftTween.IsActive()) _liftTween.Kill();
			_liftTween = null;
		}
		if (!animate)
		{
			faceRect.offsetMin = new Vector2(lift.x, lift.y);
			faceRect.offsetMax = new Vector2(lift.x, lift.y);
			return;
		}
		_liftTween = DOTween.To(() => faceRect.offsetMin, v =>
		{
			faceRect.offsetMin = v;
			faceRect.offsetMax = v;
		}, lift, duration);
		if (overshoot.HasValue) _liftTween.SetEase(ease, overshoot.Value);
		else _liftTween.SetEase(ease);
		_liftTween.SetUpdate(UpdateType.Normal, true).SetTarget(faceRect);
	}

	/// <summary>Hover pose: displace higher toward the top-left light + lighten. Ignored while selected, disabled or pointer-pressing.</summary>
	public void HandleHover(bool hovering)
	{
		if (_pressed || _disabled) return;
		face.color = hovering ? Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f) : GameColorPalette.ButtonFaceColor;
		if (_pointerPressed) return; // press pose holds until release or drag-out
		if (hovering) ApplyLift(HoverOffset, true, HoverDuration, Ease.OutBack, HoverOvershoot);
		else ApplyLift(RaisedOffset, true, HoverDuration, Ease.OutQuad);
	}

	// VISUAL-FIX(2026-12-29): pause menu and result pills had no pointer press animation.
	//   Cause:    ResultPillHover only forwarded Enter/Exit and SetPressed was occupied by selection gold,
	//             so pressing a pill never dropped the face into the shadow slot.
	//   Affects:  ResultPillButton.HandlePointerPress / HandlePointerRelease / HandleHover, ResultPillHover
	//   Regress:  RC-20261229-button-motion-unify-pill-press: left press drops face to PressOffset (0,0) over
	//             0.06s OutQuad without changing selection colour; release inside returns to hover (or selected
	//             rest), drag-out cancels to rest, drag back while held re-presses; onClick stays uGUI-owned.
	//   Related:  PhysButton press/release, PauseMenu pills, ResultChartTabs pills
	/// <summary>Pointer-down feedback: drops the face flat into the shadow slot without touching selection colours.</summary>
	public void HandlePointerPress()
	{
		if (_disabled) return;
		_pointerPressed = true;
		ApplyLift(PressOffset, true, PressDuration, Ease.OutQuad);
	}

	/// <summary>Pointer release or drag-out cancel: restores hover pose when inside (unselected), rest pose otherwise.</summary>
	public void HandlePointerRelease(bool pointerInside)
	{
		_pointerPressed = false;
		if (_disabled) return;
		if (pointerInside && !_pressed)
		{
			face.color = Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f);
			ApplyLift(HoverOffset, true, HoverDuration, Ease.OutBack, HoverOvershoot);
			return;
		}

		if (_pressed)
		{
			face.color = GameColorPalette.StartCardColor;
			label.color = GameColorPalette.StartCardTextColor;
		}
		else
		{
			face.color = GameColorPalette.ButtonFaceColor;
			label.color = GameColorPalette.ResultChartInkColor;
		}
		ApplyLift(RaisedOffset, true, HoverDuration, Ease.OutQuad);
	}

	/// <summary>
	/// Disabled pills are flat and dim, matching the PhysButton refusal language. The invisible
	/// shadow stays a raycast target so taps on a placeholder cannot fall through to page-wide
	/// click handlers, while Button.interactable=false suppresses click and selection events.
	/// </summary>
	// VISUAL-FIX(2027-01-02): the disabled label rides DisabledButtonVisual so re-enable restores
	//   the exact pre-disable baseline (a pill disabled while selected returns to its own ink)
	//   instead of this method writing CardTextSoft raw and guessing on the way back.
	//   Regress:  EditMode ButtonDisabledVisualTests
	//   Related:  RC-20270102-disabled-button-soft-label, DisabledButtonVisual
	public void SetDisabled(bool disabled)
	{
		// Same-state calls must be no-ops: callers such as PauseMenu re-sync live availability
		// every frame, and re-running the enabled branch below would reset the hover colour and
		// kill the hover lift tween (VISUAL-FIX(2026-12-20), PauseMenu.SyncAbandonAvailability).
		if (_disabled == disabled) return;
		_disabled = disabled;
		_pointerPressed = false;
		if (button != null) button.interactable = !disabled;
		if (disabled)
		{
			_pressed = false;
			if (_liftTween != null && _liftTween.IsActive()) _liftTween.Kill();
			face.color = GameColorPalette.CardFaceDimColor;
			DisabledButtonVisual.ApplyDisabled(label);
			Color hiddenShadow = GameColorPalette.ButtonShadowColor;
			hiddenShadow.a = 0f;
			shadow.color = hiddenShadow;
			ApplyLift(RaisedOffset, false);
			return;
		}

		Color shadowColor = GameColorPalette.ButtonShadowColor;
		shadow.color = shadowColor;
		DisabledButtonVisual.RestoreEnabled(label);
		SetPressed(false);
	}

	/// <summary>
	/// Selected tab = StartCard gold face + navy label at the raised rest pose (ruling
	/// 2026-12-19: the StartCard's gold is the game's selected colour). Both states keep
	/// the identical face rect and shadow, so selecting a tab never changes its size; the
	/// gold face alone carries the selection. The shadow Image stays ENABLED as the root
	/// raycast target — the page's click-to-advance gate must keep blocking taps on the
	/// active tab.
	/// </summary>
	public void SetPressed(bool pressed)
	{
		_pointerPressed = false;
		if (_disabled)
		{
			_pressed = false;
			return;
		}
		_pressed = pressed;
		Color shadowColor = GameColorPalette.ButtonShadowColor;
		if (shadow != null) shadow.color = shadowColor;

		// VISUAL-FIX(2026-12-13): the active tab used to shrink because the selected state
		// also ran the press displacement (face dropped 3px into the shadow slot + shadow
		// disabled). Selection is a highlight, not a press: keep the rest pose in both states.
		//   Cause:    SetPressed(true) reused ApplyLift(Vector2.zero) and disabled the shadow
		//   Affects:  ResultChartTabs active tab; ResultPillButton.SetPressed consumers
		//   Regress:  Result page tab row: active pill same size/pose/shadow as neighbours
		// VISUAL-FIX(2026-12-19): the selected tab used to invert to an ink chip (Navy face +
		// paper label), so the Result tab row did not speak the same selected language as
		// the StartCard's gold face. Selection now uses the StartCard pair: gold + navy.
		//   Cause:    SetPressed(true) used ResultChartInkColor/ButtonFaceColor for the selected state
		//   Affects:  ResultChartTabs' five stat tabs; any other ResultPillButton.SetPressed caller
		//   Regress:  Result page tab row: active tab = StartCardColor face + StartCardTextColor label;
		//             unselected tabs stay ButtonFaceColor face + ResultChartInkColor label
		face.color = pressed ? GameColorPalette.StartCardColor : GameColorPalette.ButtonFaceColor;
		label.color = pressed ? GameColorPalette.StartCardTextColor : GameColorPalette.ResultChartInkColor;
		ApplyLift(RaisedOffset, false);
	}
}

/// <summary>Pointer hover and press relay for pill buttons. Press callbacks are opt-in: instances that only set onHover (legend catchers) keep pure hover forwarding.</summary>
public class ResultPillHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
	public Action<bool> onHover;
	public Action onPress;
	public Action onPressCancel;
	public Action<bool> onRelease;

	private bool _pointerInside;
	private bool _downInside;

	private bool HasPressSubscribers => onPress != null || onPressCancel != null || onRelease != null;

	public void OnPointerEnter(PointerEventData eventData)
	{
		_pointerInside = true;
		onHover?.Invoke(true);
		// Dragging back inside while still held re-applies the press pose (R6).
		if (HasPressSubscribers && _downInside) onPress?.Invoke();
	}

	public void OnPointerExit(PointerEventData eventData)
	{
		_pointerInside = false;
		if (HasPressSubscribers && _downInside)
		{
			// Keep _downInside so OnPointerEnter can re-press while still held; release outside will clear it.
			onPressCancel?.Invoke();
			return;
		}
		onHover?.Invoke(false);
	}

	public void OnPointerDown(PointerEventData eventData)
	{
		if (!HasPressSubscribers) return;
		if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
		_pointerInside = true;
		_downInside = true;
		onPress?.Invoke();
	}

	public void OnPointerUp(PointerEventData eventData)
	{
		if (!HasPressSubscribers) return;
		if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
		bool inside = _pointerInside;
		_downInside = false;
		onRelease?.Invoke(inside);
	}

	private void OnDisable()
	{
		if (!HasPressSubscribers) return;
		bool wasDown = _downInside;
		_downInside = false;
		_pointerInside = false;
		if (wasDown) onRelease?.Invoke(false);
		onHover?.Invoke(false);
	}

	private void LateUpdate()
	{
		ResultPillButton.RefreshSiblings(transform.parent);
	}
}

/// <summary>
/// Result stats page tab row (ruling 16/18): one pill per tab (伤害/埋葬/复活/频率/强化)
/// centered in the row, plus ONE global 刻度切换 pill pinned to the row's right edge that
/// flips shared/own scale for every chart group at once — its label never changes and it
/// carries no pressed state (the charts themselves are the feedback). Tab switches update
/// the pressed style immediately and report the index; the page owner (Phase 3) swaps the
/// visible chart card without replaying the entrance animation.
/// </summary>
public class ResultChartTabs : MonoBehaviour
{
	private readonly List<ResultPillButton> _tabs = new List<ResultPillButton>();
	private ResultPillButton _scaleButton;
	private Action<int> _onTabChanged;
	private Action _onScaleToggled;
	private int _activeTab;

	public int ActiveTab => _activeTab;

	/// <summary>
	/// Build the row. labels.Length pills are created; the scale pill is pinned to the right
	/// edge of the row (main-session discretion, OptionsButton pin precedent).
	/// </summary>
	public static ResultChartTabs Create(Transform parent, IReadOnlyList<string> labels, TMP_FontAsset font,
		Vector2 tabSize, float rowHeight, Action<int> onTabChanged, Action onScaleToggled)
	{
		var go = new GameObject("ChartTabs", typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var component = go.AddComponent<ResultChartTabs>();
		component._onTabChanged = onTabChanged;
		component._onScaleToggled = onScaleToggled;
		var rect = (RectTransform)go.transform;
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(0.5f, 0f);
		rect.sizeDelta = new Vector2(0f, rowHeight);

		// Tabs stack centered inside the row minus a right band reserved for the pinned pill.
		var row = new GameObject("TabsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
		row.transform.SetParent(rect, false);
		var rowRect = (RectTransform)row.transform;
		rowRect.anchorMin = Vector2.zero;
		rowRect.anchorMax = Vector2.one;
		rowRect.offsetMin = Vector2.zero;
		rowRect.offsetMax = new Vector2(-140f, 0f);
		var rowLayout = row.GetComponent<HorizontalLayoutGroup>();
		rowLayout.childAlignment = TextAnchor.MiddleCenter;
		rowLayout.spacing = 10f;
		rowLayout.childControlWidth = false;
		rowLayout.childControlHeight = false;
		rowLayout.childForceExpandWidth = false;
		rowLayout.childForceExpandHeight = false;

		for (int i = 0; i < labels.Count; i++)
		{
			int index = i;
			var pill = ResultPillButton.Create(row.transform, labels[i], tabSize, font,
				() => component.SetActiveTab(index));
			component._tabs.Add(pill);
		}

		component._scaleButton = ResultPillButton.Create(rect.transform, "刻度切换",
			new Vector2(116f, tabSize.y), font, () => component._onScaleToggled?.Invoke());
		var scaleRect = (RectTransform)component._scaleButton.root.transform;
		scaleRect.anchorMin = new Vector2(1f, 0f);
		scaleRect.anchorMax = new Vector2(1f, 1f);
		scaleRect.offsetMin = new Vector2(-116f, (rowHeight - tabSize.y) * 0.5f);
		scaleRect.offsetMax = new Vector2(0f, -(rowHeight - tabSize.y) * 0.5f);

		component.SetActiveTab(0);
		return component;
	}

	/// <summary>Update pressed styles and fire the tab-changed callback (Phase 3 swaps the card).</summary>
	public void SetActiveTab(int index)
	{
		_activeTab = Mathf.Clamp(index, 0, Mathf.Max(0, _tabs.Count - 1));
		for (int i = 0; i < _tabs.Count; i++)
		{
			_tabs[i].SetPressed(i == _activeTab);
		}
		_onTabChanged?.Invoke(_activeTab);
	}

	/// <summary>Test hook: the global scale pill (label contract: fixed 刻度切换 four characters).</summary>
	public ResultPillButton ScaleButton => _scaleButton;
}
