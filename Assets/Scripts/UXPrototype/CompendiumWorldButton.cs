using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// World-space compendium button. It is a stripped copy of the authored shop reroll button prefab
/// (hand-drawn sliced face, offline shadow, world TMP label) with its own click hit-test and the
/// shop PhysButton's hover/press motion on unscaled time (the compendium opens while paused).
/// </summary>
public class CompendiumWorldButton : MonoBehaviour
{
	private const float FaceScale = 0.8f;
	// VISUAL-FIX(2026-12-29): compendium buttons lifted 0.1085 over a shadow baked at (0.1, -0.1), so press missed the shadow.
	//   Cause:    HoverLift/RestShadowOffset hardcoded 0.1085 independently of PhysButton while Build kept the
	//             RerollButton prefab's baked Shadow localPosition at (0.1, -0.1, 0.04) and PressOffset at (0.1085, -0.1085).
	//   Affects:  CompendiumWorldButton motion constants, PressOffset, Build shadow localPosition alignment
	//   Regress:  RC-20261229-button-motion-unify-pill-press: hover/press share PhysButton 0.075 travel and press
	//             drops the face xy exactly onto Shadow xy while Shadow itself never moves.
	//   Related:  PhysButton.SharedRestShadow, RerollButton.prefab, CompendiumPage filter/back buttons
	public const float HoverLift = PhysButton.SharedHoverLift;
	public const float RestShadowOffset = PhysButton.SharedRestShadow;
	public const float HoverDuration = PhysButton.SharedHoverDuration;
	public const float PressDuration = PhysButton.SharedPressDuration;
	public const float HoverOvershoot = PhysButton.SharedHoverOvershoot;

	private enum MotionEase
	{
		OutQuad,
		OutBack
	}

	private TMP_FontAsset _font;
	private TMP_Text _label;
	private SpriteRenderer _face;
	private SpriteRenderer _shadow;
	private Transform _visualRoot;
	private Vector3 _visualHome;
	private Action _onClick;
	private bool _selected;
	private bool _hovered;
	private bool _pointerDown;
	private Vector2 _currentOffset;
	private Vector2 _motionFrom;
	private Vector2 _motionTo;
	private float _motionElapsed;
	private float _motionDuration;
	private MotionEase _motionEase;
	private bool _motionActive;

	public TMP_Text Label => _label;
	public string LabelText => _label != null ? _label.text : string.Empty;
	public SpriteRenderer Face => _face;
	public Color FaceColor => _face != null ? _face.color : Color.clear;
	public SpriteRenderer Shadow => _shadow;
	public Color ShadowColor => _shadow != null ? _shadow.color : Color.clear;
	public float Width { get; private set; }
	public float Height { get; private set; }
	public bool IsPressed => _selected;
	public bool IsSelected => _selected;
	public bool IsPointerDown => _pointerDown;
	public Transform VisualGroup => _visualRoot;
	public Vector2 VisualOffset => _currentOffset;
	public static Vector2 HoverOffset => new Vector2(-HoverLift, HoverLift);
	public static Vector2 PressOffset => new Vector2(RestShadowOffset, -RestShadowOffset);

	public static CompendiumWorldButton Create(Transform parent, GameObject prefab, string text, float fontSize,
		Action onClick, float height = 0.64f, float minWidth = 0.82f, float padding = 0.16f)
	{
		var go = new GameObject("Button_" + text);
		go.transform.SetParent(parent, false);
		go.SetActive(false);
		CompendiumWorldButton button = go.AddComponent<CompendiumWorldButton>();
		button.Build(prefab, text, fontSize, onClick, height, minWidth, padding);
		go.SetActive(true);
		return button;
	}

	private void Build(GameObject prefab, string text, float fontSize, Action onClick, float height,
		float minWidth, float padding)
	{
		_onClick = onClick;
		_font = Resources.Load<TMP_FontAsset>("Fonts & Materials/RobotoCondensed-Bold SDF");
		if (_font == null) _font = TMP_Settings.defaultFontAsset;

		if (prefab != null)
		{
			GameObject instance = Instantiate(prefab, transform, false);
			instance.name = "Visual";
			instance.transform.localPosition = Vector3.zero;
			instance.transform.localRotation = Quaternion.identity;
			instance.transform.localScale = Vector3.one;
			Transform visual = instance.transform;
			Transform faceTransform = visual.Find("Visual/Face");
			Transform labelTransform = visual.Find("Visual/Label");
			Transform shadowTransform = visual.Find("Shadow");
			_face = faceTransform != null ? faceTransform.GetComponent<SpriteRenderer>() : null;
			_shadow = shadowTransform != null ? shadowTransform.GetComponent<SpriteRenderer>() : null;
			_label = labelTransform != null ? labelTransform.GetComponent<TMP_Text>() : null;
			Transform nestedVisual = visual.Find("Visual");
			if (nestedVisual != null) _visualRoot = nestedVisual;

			MonoBehaviour[] behaviours = instance.GetComponentsInChildren<MonoBehaviour>(true);
			for (int i = 0; i < behaviours.Length; i++)
			{
				MonoBehaviour behaviour = behaviours[i];
				if (behaviour is TMP_Text) continue;
				DestroyImmediate(behaviour);
			}
			Collider2D[] colliders = instance.GetComponentsInChildren<Collider2D>(true);
			for (int i = 0; i < colliders.Length; i++) DestroyImmediate(colliders[i]);
			SetLayerRecursively(instance, 0);
		}

		if (_face == null)
		{
			if (_visualRoot == null)
			{
				var visualGo = new GameObject("Visual");
				visualGo.transform.SetParent(transform, false);
				_visualRoot = visualGo.transform;
			}
			GameObject faceGo = new GameObject("Face");
			faceGo.transform.SetParent(_visualRoot, false);
			faceGo.transform.localPosition = new Vector3(0f, 0f, 0.02f);
			faceGo.transform.localScale = new Vector3(FaceScale, FaceScale, 1f);
			_face = faceGo.AddComponent<SpriteRenderer>();
			_face.sprite = FindRoundedSprite();
			_face.drawMode = SpriteDrawMode.Sliced;
		}

		if (_shadow == null)
		{
			GameObject shadowGo = new GameObject("Shadow");
			shadowGo.transform.SetParent(transform, false);
			shadowGo.transform.localPosition = new Vector3(RestShadowOffset, -RestShadowOffset, 0.04f);
			shadowGo.transform.localScale = new Vector3(FaceScale, FaceScale, 1f);
			_shadow = shadowGo.AddComponent<SpriteRenderer>();
			_shadow.sprite = _face.sprite;
			_shadow.drawMode = SpriteDrawMode.Sliced;
		}

		if (_label == null)
		{
			GameObject labelGo = new GameObject("Label", typeof(TextMeshPro));
			labelGo.transform.SetParent(_visualRoot != null ? _visualRoot : transform, false);
			_label = labelGo.GetComponent<TextMeshPro>();
		}

		if (_visualRoot != null)
		{
			_visualRoot.localPosition = Vector3.zero;
			_visualHome = _visualRoot.localPosition;
		}
		_currentOffset = Vector2.zero;
		_motionActive = false;

		_label.font = _font != null ? _font : _label.font;
		_label.fontStyle = FontStyles.Normal;
		_label.fontSize = fontSize;
		_label.enableAutoSizing = false;
		_label.text = text;
		_label.alignment = TextAlignmentOptions.Midline;
		_label.color = GameColorPalette.ResultChartInkColor;
		_label.richText = false;
		_label.raycastTarget = false;
		_label.textWrappingMode = TextWrappingModes.NoWrap;
		_label.overflowMode = TextOverflowModes.Overflow;
		_label.ForceMeshUpdate();
		float textWidth = _label.GetPreferredValues(text).x;
		Width = Mathf.Max(minWidth, textWidth + padding * 2f);
		Height = height;
		Vector2 size = new Vector2(Width / FaceScale, Height / FaceScale);
		_face.drawMode = SpriteDrawMode.Sliced;
		_face.size = size;
		_shadow.drawMode = SpriteDrawMode.Sliced;
		_shadow.size = size;
		_shadow.color = GameColorPalette.ButtonShadowColor;
		Vector3 shadowLocal = _shadow.transform.localPosition;
		// Align shadow xy with PressOffset so the pressed face lands flush on it; keep z ordering.
		_shadow.transform.localPosition = new Vector3(RestShadowOffset, -RestShadowOffset, shadowLocal.z);
		_label.rectTransform.sizeDelta = new Vector2(Mathf.Max(_label.rectTransform.sizeDelta.x, textWidth + 0.2f),
			_label.rectTransform.sizeDelta.y);
		SyncLabelGeometry();
		ApplyColor();
	}

	/// <summary>
	/// Geometry E (Midline) and label rect center on the rest face center. Keeps sizeDelta
	/// and localPosition.z untouched.
	/// </summary>
	public void SyncLabelGeometry()
	{
		if (_label == null) return;
		_label.alignment = TextAlignmentOptions.Midline;
		if (_face == null) return;
		RectTransform rt = _label.rectTransform;
		Vector2 sd = rt.sizeDelta;
		Vector3 lp = rt.localPosition;
		Vector3 faceLocalInParent = rt.parent != null
			? rt.parent.InverseTransformPoint(_face.transform.position)
			: _face.transform.localPosition;
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.localPosition = new Vector3(faceLocalInParent.x, faceLocalInParent.y, lp.z);
		rt.sizeDelta = sd;
	}

	private void Update()
	{
		if (!_motionActive) return;
		_motionElapsed += Time.unscaledDeltaTime;
		EvaluateMotion();
	}

	private void OnDisable()
	{
		_motionActive = false;
		_hovered = false;
		_pointerDown = false;
		_currentOffset = Vector2.zero;
		if (_visualRoot != null) _visualRoot.localPosition = _visualHome;
	}

	public void SetPressed(bool pressed)
	{
		SetSelected(pressed);
	}

	/// <summary>Selection is the persistent filter state, not pointer-down feedback.</summary>
	public void SetSelected(bool selected)
	{
		if (_selected == selected) return;
		_selected = selected;
		ApplyColor();
	}

	public void SetHovered(bool hovered)
	{
		if (_hovered == hovered) return;
		_hovered = hovered;
		// Shop PhysButton keeps the pressed pose while a held pointer is dragged out.
		if (_pointerDown) return;
		if (hovered) AnimateTo(HoverOffset, HoverDuration, MotionEase.OutBack);
		else AnimateTo(Vector2.zero, HoverDuration, MotionEase.OutQuad);
	}

	public void PointerDown()
	{
		if (!isActiveAndEnabled || !gameObject.activeInHierarchy) return;
		_hovered = true;
		_pointerDown = true;
		AnimateTo(PressOffset, PressDuration, MotionEase.OutQuad);
	}

	public void PointerUp(bool inside)
	{
		if (!_pointerDown) return;
		_pointerDown = false;
		_hovered = inside;
		bool active = isActiveAndEnabled && gameObject.activeInHierarchy;
		if (inside && active && _onClick != null) _onClick();
		if (!active) return;
		if (inside) AnimateTo(HoverOffset, HoverDuration, MotionEase.OutBack);
		else AnimateTo(Vector2.zero, HoverDuration, MotionEase.OutQuad);
	}

	public void CancelPointer()
	{
		if (!_pointerDown) return;
		_pointerDown = false;
		AnimateTo(_hovered ? HoverOffset : Vector2.zero, HoverDuration, MotionEase.OutQuad);
	}

	/// <summary>Deterministic EditMode helper: jumps the active offset tween to its end pose.</summary>
	public void CompleteMotionForTests()
	{
		if (!_motionActive) return;
		_motionElapsed = _motionDuration;
		EvaluateMotion();
	}

	public void Click()
	{
		if (!isActiveAndEnabled || !gameObject.activeInHierarchy) return;
		if (_onClick != null) _onClick();
	}

	private static readonly List<CompendiumWorldButton> _siblingBuffer = new List<CompendiumWorldButton>();
	private static readonly List<Rect> _desiredBuffer = new List<Rect>();
	private static readonly List<Rect> _faceBuffer = new List<Rect>();

	public bool Contains(Vector2 worldPoint)
	{
		// Callers (FindButtonAt) iterate filter buttons without an activeSelf check; hidden
		// scope/filter buttons must never block card hover or receive clicks.
		if (!gameObject.activeInHierarchy) return false;
		_siblingBuffer.Clear();
		if (transform.parent != null)
		{
			transform.parent.GetComponentsInChildren(false, _siblingBuffer);
		}
		else
		{
			_siblingBuffer.Add(this);
		}
		_siblingBuffer.RemoveAll(b => b == null || !b.gameObject.activeInHierarchy);
		_siblingBuffer.Sort((a, b) => a.GetInstanceID().CompareTo(b.GetInstanceID()));

		_desiredBuffer.Clear();
		_faceBuffer.Clear();
		int selfIndex = -1;
		for (int i = 0; i < _siblingBuffer.Count; i++)
		{
			CompendiumWorldButton b = _siblingBuffer[i];
			if (ReferenceEquals(b, this)) selfIndex = i;
			b.TryGetRestWorldRects(out Rect faceRect, out Rect idealRect);
			_faceBuffer.Add(faceRect);
			_desiredBuffer.Add(idealRect);
		}
		if (selfIndex < 0)
		{
			TryGetRestWorldRects(out _, out Rect ownIdeal);
			return ownIdeal.Contains(worldPoint);
		}
		List<Rect> resolved = ButtonHitArea.ResolveNonOverlap(_desiredBuffer, _faceBuffer, null);
		return resolved[selfIndex].Contains(worldPoint);
	}

	private void TryGetRestWorldRects(out Rect faceRect, out Rect idealWorldRect)
	{
		Vector3 scale = transform.lossyScale;
		Vector2 faceSize = new Vector2(Width * Mathf.Abs(scale.x), Height * Mathf.Abs(scale.y));
		Vector3 center = transform.position;
		if (_face != null)
		{
			Vector3 worldPos = _face.transform.position;
			if (_visualRoot != null && _visualRoot.parent != null)
			{
				Vector3 visualDelta = _visualRoot.localPosition - _visualHome;
				worldPos -= _visualRoot.parent.TransformVector(visualDelta);
			}
			center = new Vector3(worldPos.x, worldPos.y, center.z);
		}
		Vector2 c = new Vector2(center.x, center.y);
		faceRect = new Rect(c - faceSize * 0.5f, faceSize);
		idealWorldRect = ButtonHitArea.ComputeDesiredWorldRect(c, faceSize, ButtonHitArea.HitPadWorld);
	}

	public void SetLayerRecursively(int layer)
	{
		SetLayerRecursively(gameObject, layer);
	}

	private void ApplyColor()
	{
		if (_face == null) return;
		_face.color = _selected ? GameColorPalette.StartCardColor : GameColorPalette.ButtonFaceColor;
	}

	private void AnimateTo(Vector2 target, float duration, MotionEase ease)
	{
		if (!isActiveAndEnabled) return;
		if (Vector2.Distance(_currentOffset, target) <= 0.0001f && !_motionActive) return;
		_motionFrom = _currentOffset;
		_motionTo = target;
		_motionElapsed = 0f;
		_motionDuration = duration;
		_motionEase = ease;
		if (duration <= 0f)
		{
			_motionActive = false;
			ApplyOffset(target);
			return;
		}
		_motionActive = true;
	}

	private void EvaluateMotion()
	{
		float u = _motionDuration <= 0f ? 1f : Mathf.Clamp01(_motionElapsed / _motionDuration);
		float eased = u >= 1f ? 1f : EvaluateEase(_motionEase, u);
		ApplyOffset(Vector2.LerpUnclamped(_motionFrom, _motionTo, eased));
		if (u >= 1f) _motionActive = false;
	}

	private static float EvaluateEase(MotionEase ease, float t)
	{
		if (ease == MotionEase.OutBack)
		{
			float p = t - 1f;
			return 1f + (HoverOvershoot + 1f) * p * p * p + HoverOvershoot * p * p;
		}
		float q = 1f - t;
		return 1f - q * q;
	}

	private void ApplyOffset(Vector2 offset)
	{
		_currentOffset = offset;
		if (_visualRoot != null) _visualRoot.localPosition = _visualHome + new Vector3(offset.x, offset.y, 0f);
	}

	private static Sprite FindRoundedSprite()
	{
		Sprite[] sprites = Resources.LoadAll<Sprite>("Sprites/RoundedCorner");
		for (int i = 0; i < sprites.Length; i++)
		{
			if (sprites[i] != null && sprites[i].name == "9-Sliced") return sprites[i];
		}
		return sprites.Length > 0 ? sprites[0] : null;
	}

	private static void SetLayerRecursively(GameObject target, int layer)
	{
		target.layer = layer;
		foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
	}
}
