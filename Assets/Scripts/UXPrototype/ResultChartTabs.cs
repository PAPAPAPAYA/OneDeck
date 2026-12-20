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
	// into the shadow slot (ruling 17). Shadow is near-solid — 0.45 alpha vanished on the
	// dark page.
	private const float RaisedLift = 3f;
	private const float HoverLift = 5f;
	private const float ShadowAlpha = 0.9f;
	private const float HoverDuration = 0.16f;
	private const float HoverOvershoot = 2.2f;

	public static ResultPillButton Create(Transform parent, string text, Vector2 size, TMP_FontAsset font, Action onClick)
	{
		Color faceColor = GameColorPalette.ButtonFaceColor; // same face slot as shop top-bar/reroll/price buttons
		Color inkColor = GameColorPalette.ResultChartInkColor;
		Color shadowColor = GameColorPalette.CardShadowColor;
		shadowColor.a = ShadowAlpha;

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
		result.label.alignment = TextAlignmentOptions.Center;
		result.label.raycastTarget = false;

		result.button = result.root.AddComponent<Button>();
		result.button.targetGraphic = result.face;
		result.button.transition = Selectable.Transition.None; // pressed look is set by SetPressed, not color tint
		if (onClick != null) result.button.onClick.AddListener(() => onClick());

		result.ApplyLift(new Vector2(-RaisedLift, RaisedLift), false); // initial raised pose
		var hover = result.root.AddComponent<ResultPillHover>();
		var pill = result;
		hover.onHover = h => pill.HandleHover(h);

		result.SetPressed(false);
		return result;
	}

	private bool _pressed;
	private bool _disabled;
	private Tween _liftTween;

	public bool IsDisabled => _disabled;

	private void ApplyLift(Vector2 lift, bool animate)
	{
		var faceRect = (RectTransform)face.transform;
		if (_liftTween != null && _liftTween.IsActive()) _liftTween.Kill();
		if (!animate)
		{
			faceRect.offsetMin = new Vector2(lift.x, lift.y);
			faceRect.offsetMax = new Vector2(lift.x, lift.y);
			return;
		}
		var from = new Vector2(faceRect.offsetMin.x, faceRect.offsetMin.y);
		_liftTween = DOTween.To(() => from, v =>
		{
			from = v;
			faceRect.offsetMin = new Vector2(v.x, v.y);
			faceRect.offsetMax = new Vector2(v.x, v.y);
		}, lift, HoverDuration).SetEase(Ease.OutBack, HoverOvershoot).SetTarget(faceRect);
	}

	/// <summary>Hover pose: displace higher toward the top-left light + lighten. Ignored while pressed.</summary>
	public void HandleHover(bool hovering)
	{
		if (_pressed || _disabled) return;
		face.color = hovering ? Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f) : GameColorPalette.ButtonFaceColor;
		ApplyLift(hovering ? new Vector2(-HoverLift, HoverLift) : new Vector2(-RaisedLift, RaisedLift), true);
	}

	/// <summary>
	/// Disabled pills are flat and dim, matching the PhysButton refusal language. The invisible
	/// shadow stays a raycast target so taps on a placeholder cannot fall through to page-wide
	/// click handlers, while Button.interactable=false suppresses click and selection events.
	/// </summary>
	public void SetDisabled(bool disabled)
	{
		// Same-state calls must be no-ops: callers such as PauseMenu re-sync live availability
		// every frame, and re-running the enabled branch below would reset the hover colour and
		// kill the hover lift tween (VISUAL-FIX(2026-12-20), PauseMenu.SyncAbandonAvailability).
		if (_disabled == disabled) return;
		_disabled = disabled;
		if (button != null) button.interactable = !disabled;
		if (disabled)
		{
			_pressed = false;
			if (_liftTween != null && _liftTween.IsActive()) _liftTween.Kill();
			face.color = GameColorPalette.CardFaceDimColor;
			label.color = GameColorPalette.CardTextSoftColor;
			Color hiddenShadow = GameColorPalette.CardShadowColor;
			hiddenShadow.a = 0f;
			shadow.color = hiddenShadow;
			ApplyLift(new Vector2(-RaisedLift, RaisedLift), false);
			return;
		}

		Color shadowColor = GameColorPalette.CardShadowColor;
		shadowColor.a = ShadowAlpha;
		shadow.color = shadowColor;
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
		if (_disabled)
		{
			_pressed = false;
			return;
		}
		_pressed = pressed;
		Color shadowColor = GameColorPalette.CardShadowColor;
		shadowColor.a = ShadowAlpha;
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
		ApplyLift(new Vector2(-RaisedLift, RaisedLift), false);
	}
}

/// <summary>Pointer hover relay for pill buttons (enter/exit -> lighten + lift).</summary>
public class ResultPillHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
	public Action<bool> onHover;
	public void OnPointerEnter(PointerEventData eventData) => onHover?.Invoke(true);
	public void OnPointerExit(PointerEventData eventData) => onHover?.Invoke(false);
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
