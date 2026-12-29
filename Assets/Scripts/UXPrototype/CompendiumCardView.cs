using System;
using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// One compendium grid cell. Unlocked cards are real, stripped copies of the authored world-space
/// shop card prefab. Locked entries stay quiet recessed slots that reveal only their rarity stars,
/// matching the original compendium design; they never instantiate or expose the card face.
/// </summary>
public class CompendiumCardView : MonoBehaviour
{
	// PhysicalCardParent is authored at localScale 0.8; these are its visible world dimensions.
	public const float CardWidth = 2.56f;
	public const float CardHeight = 3.68f;
	private const float FallbackHoverLift = 0.25f;
	private const float FallbackHoverDuration = 0.16f;
	private const float FallbackHoverOvershoot = 2.2f;
	private const float LockedScale = 0.4f;
	private const float LockedBorder = 0.04f;
	private static Sprite _roundedSprite;

	private CompendiumEntry _entry;
	private CardPhysObjScript _phys;
	private Transform _visualRoot;
	private Vector3 _restLocalPosition;
	private Action<CompendiumCardView> _onClick;
	private SpriteRenderer _lockedShadow;
	private SpriteRenderer _lockedWell;
	private TMP_Text _lockedStars;
	private TMP_Text _lockedHint;
	private int _layer;
	private float _baseScale;
	private bool _hoverEnabled;
	private bool _interactive;
	private bool _hovered;
	private bool _focusLocked;
	private Tweener _hoverTween;
	private Vector2 _hoverTargetLocalOffset;
	private Transform _pinShadowTr;
	private Vector3 _pinShadowRestLocal;
	private Vector3 _pinShadowRestViewLocal;
	private bool _pinShadowActive;
	private bool _shadowLookupDone;

	public CompendiumEntry Entry => _entry;
	public CardPhysObjScript Phys => _phys;
	public Transform VisualRoot => _visualRoot;
	public int LayoutIndex { get; set; }
	public bool CanInteract => _interactive;
	public bool IsFrontVisible => _phys != null && _phys.isFaceUp;
	public bool IsBackVisible => _phys != null && !_phys.isFaceUp;
	public bool IsBackOnly => IsBackVisible && !IsFrontVisible;
	public float FaceScaleX => _phys != null && _phys.FlipRoot != null ? _phys.FlipRoot.localScale.x : 1f;
	public Vector2 FaceOffset => _visualRoot != null ? new Vector2(0f, _visualRoot.localPosition.y) : Vector2.zero;
	public bool IsHovered => _hovered;
	public bool IsFocusLocked => _focusLocked;
	public bool IsShadowPinActive => _pinShadowActive;
	public Transform BigShadowTransform
	{
		get
		{
			EnsureShadowReference();
			return _pinShadowTr;
		}
	}
	public Vector2 HoverTargetLocalOffset => _hoverTargetLocalOffset;
	public Vector3 RestLocalPosition => _restLocalPosition;
	public Vector3 BaseLocalScale => new Vector3(_baseScale, _baseScale, 1f);
	public TMP_Text RarityText => _entry != null && _entry.IsUnlocked && _phys != null ? _phys.cardRarityPrint : null;
	public TMP_Text DescriptionText => _entry != null && _entry.IsUnlocked && _phys != null ? _phys.cardDescPrint : null;
	public TMP_Text NameText => _entry != null && _entry.IsUnlocked && _phys != null ? _phys.cardNamePrint : null;
	public TMP_Text AttackText => _entry != null && _entry.IsUnlocked && _entry.ShowAttack && _phys != null
		? _phys.cardAttackPrint
		: null;
	public SpriteRenderer FaceRenderer => _phys != null ? _phys.cardFace : null;
	public SpriteRenderer LockedShadow => _entry != null && !_entry.IsUnlocked ? _lockedShadow : null;
	public SpriteRenderer LockedWell => _entry != null && !_entry.IsUnlocked ? _lockedWell : null;
	public TMP_Text LockedStars => _entry != null && !_entry.IsUnlocked ? _lockedStars : null;
	public TMP_Text LockedHint => _entry != null && !_entry.IsUnlocked ? _lockedHint : null;

	public static CompendiumCardView Create(Transform parent, CompendiumEntry entry, GameObject cardPrefab,
		float scale, int layer, Action<CompendiumCardView> onClick = null, bool hoverEnabled = true)
	{
		var go = new GameObject("Card_" + entry.CardTypeID);
		go.SetActive(false);
		go.transform.SetParent(parent, false);
		CompendiumCardView view = go.AddComponent<CompendiumCardView>();
		view.Build(entry, cardPrefab, scale, layer, onClick, hoverEnabled);
		return view;
	}

	private void Build(CompendiumEntry entry, GameObject cardPrefab, float scale, int layer,
		Action<CompendiumCardView> onClick, bool hoverEnabled)
	{
		_entry = entry;
		_onClick = onClick;
		_layer = layer;
		_baseScale = scale;
		_hoverEnabled = hoverEnabled;
		transform.localPosition = Vector3.zero;
		transform.localRotation = Quaternion.identity;
		transform.localScale = new Vector3(scale, scale, 1f);
		_interactive = false;
		if (cardPrefab == null) return;

		if (!_entry.IsUnlocked)
		{
			BuildLockedPresentation();
			SetLayerRecursively(gameObject, _layer);
			return;
		}

		GameObject instance = Instantiate(cardPrefab, transform, false);
		instance.name = "CardVisual";
		_visualRoot = instance.transform;
		_restLocalPosition = _visualRoot.localPosition;
		_phys = instance.GetComponent<CardPhysObjScript>();
		if (_phys == null) _phys = instance.GetComponentInChildren<CardPhysObjScript>(true);
		if (_phys == null) return;

		_phys.enabled = false;
		_phys.cardImRepresenting = _entry.IsUnlocked ? _entry.Card : null;
		MonoBehaviour[] behaviours = instance.GetComponentsInChildren<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] != _phys && !(behaviours[i] is TMP_Text)) behaviours[i].enabled = false;
		}
		Collider2D[] colliders = instance.GetComponentsInChildren<Collider2D>(true);
		for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
		_phys.RefreshFaceNow();
		SetLayerRecursively(gameObject, _layer);
	}

	private void BuildLockedPresentation()
	{
		Color shadow = Color.Lerp(GameColorPalette.CardShadowColor, Color.black, 0.55f);
		shadow.a = 0.62f;
		_lockedShadow = CreateLockedPiece("LockedShadow", new Vector3(0f, 0f, 0.02f),
			new Vector2(CardWidth, CardHeight), shadow);
		// The original archive well is inset on its left and top edges, leaving a dark rim there.
		_lockedWell = CreateLockedPiece("LockedWell", new Vector3(LockedBorder * 0.5f, -LockedBorder * 0.5f, 0f),
			new Vector2(CardWidth - LockedBorder, CardHeight - LockedBorder), GameColorPalette.SlotRecessColor);

		var starsGo = new GameObject("LockedStars", typeof(TextMeshPro));
		starsGo.transform.SetParent(transform, false);
		starsGo.transform.localPosition = new Vector3(0f, 0f, -0.05f);
		starsGo.transform.localRotation = Quaternion.identity;
		starsGo.transform.localScale = Vector3.one;
		_lockedStars = starsGo.GetComponent<TextMeshPro>();
		_lockedStars.font = Resources.Load<TMP_FontAsset>("Fonts & Materials/RobotoCondensed-Regular SDF");
		_lockedStars.fontSize = 6.6f;
		_lockedStars.characterSpacing = 20f;
		_lockedStars.alignment = TextAlignmentOptions.Center;
		_lockedStars.textWrappingMode = TextWrappingModes.NoWrap;
		_lockedStars.overflowMode = TextOverflowModes.Overflow;
		_lockedStars.raycastTarget = false;
		_lockedStars.color = WithAlpha(GameColorPalette.ChipTextColor, 0.55f);
		_lockedStars.rectTransform.sizeDelta = new Vector2(CardWidth - 0.2f, 1f);
		_lockedStars.text = _entry.RarityStars;
		_lockedStars.ForceMeshUpdate();

		if (_entry.IsPending && !string.IsNullOrEmpty(_entry.PendingHint))
		{
			var hintGo = new GameObject("LockedPendingHint", typeof(TextMeshPro));
			hintGo.transform.SetParent(transform, false);
			hintGo.transform.localPosition = new Vector3(0f, -0.92f, -0.05f);
			hintGo.transform.localRotation = Quaternion.identity;
			hintGo.transform.localScale = Vector3.one;
			_lockedHint = hintGo.GetComponent<TextMeshPro>();
			_lockedHint.font = Resources.Load<TMP_FontAsset>("Fonts & Materials/RobotoCondensed-Bold SDF");
			_lockedHint.fontSize = 3.4f;
			_lockedHint.enableAutoSizing = true;
			_lockedHint.fontSizeMin = 1.6f;
			_lockedHint.fontSizeMax = 3.4f;
			_lockedHint.characterSpacing = 2f;
			_lockedHint.alignment = TextAlignmentOptions.Center;
			_lockedHint.textWrappingMode = TextWrappingModes.Normal;
			_lockedHint.overflowMode = TextOverflowModes.Overflow;
			_lockedHint.raycastTarget = false;
			_lockedHint.richText = false;
			_lockedHint.color = WithAlpha(GameColorPalette.ChipTextColor, 0.82f);
			_lockedHint.rectTransform.sizeDelta = new Vector2(CardWidth - 0.36f, 1.15f);
			_lockedHint.text = _entry.PendingHint;
			_lockedHint.ForceMeshUpdate();
		}
	}

	private SpriteRenderer CreateLockedPiece(string name, Vector3 localPosition, Vector2 size, Color color)
	{
		var go = new GameObject(name, typeof(SpriteRenderer));
		go.transform.SetParent(transform, false);
		go.transform.localPosition = localPosition;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = new Vector3(LockedScale, LockedScale, 1f);
		var renderer = go.GetComponent<SpriteRenderer>();
		renderer.sprite = FindRoundedSprite();
		renderer.drawMode = SpriteDrawMode.Sliced;
		renderer.size = size / LockedScale;
		renderer.color = color;
		renderer.sortingOrder = 0;
		return renderer;
	}

	private static Sprite FindRoundedSprite()
	{
		if (_roundedSprite != null) return _roundedSprite;
		Sprite[] sprites = Resources.LoadAll<Sprite>("Sprites/RoundedCorner");
		for (int i = 0; i < sprites.Length; i++)
		{
			if (sprites[i].name == "9-Sliced")
			{
				_roundedSprite = sprites[i];
				return _roundedSprite;
			}
		}
		if (sprites.Length > 0) _roundedSprite = sprites[0];
		return _roundedSprite;
	}

	private static Color WithAlpha(Color color, float alpha)
	{
		color.a = alpha;
		return color;
	}

	/// <summary>Normal face for a known card; the pending variant waits face-down for the reveal.</summary>
	public void PrepareForOpen(bool pendingReveal)
	{
		if (_phys == null)
		{
			// TextMeshPro cannot build geometry while the freshly created page is still inactive.
			if (_lockedStars != null) _lockedStars.ForceMeshUpdate();
			if (_lockedHint != null) _lockedHint.ForceMeshUpdate();
			return;
		}
		_phys.EnsureFlipRootForPreview();
		SetLayerRecursively(gameObject, _layer);
		_hovered = false;
		_visualRoot.localPosition = _restLocalPosition;
		if (_phys.FlipRoot != null) _phys.FlipRoot.localScale = Vector3.one;

		_phys.cardImRepresenting = _entry.Card;
		_phys.RefreshFaceNow();
		if (pendingReveal)
		{
			_phys.SetFaceUp(false, false, true);
			_interactive = false;
		}
		else
		{
			_phys.SetFaceUp(true, false, true);
			_phys.RefreshFaceNow();
			_interactive = true;
		}
	}

	public void SetRevealScaleX(float value)
	{
		if (_phys == null || _phys.FlipRoot == null) return;
		_phys.FlipRoot.localScale = new Vector3(Mathf.Clamp01(value), 1f, 1f);
	}

	public void ShowRevealFront()
	{
		if (_phys == null) return;
		_phys.SetFaceUp(true, false, true);
		_phys.RefreshFaceNow();
	}

	public void CompleteReveal()
	{
		if (_phys == null) return;
		_phys.SetFaceUp(true, false, true);
		_phys.RefreshFaceNow();
		if (_phys.FlipRoot != null) _phys.FlipRoot.localScale = Vector3.one;
		_interactive = true;
	}

	public void SetInteractive(bool interactive)
	{
		_interactive = interactive;
	}

	public void ApplyLayer(int layer)
	{
		_layer = layer;
		SetLayerRecursively(gameObject, layer);
	}

	/// <summary>Pointer click entry shared by real input and EditMode tests.</summary>
	public void TriggerClick()
	{
		if (!_interactive || _entry == null || !_entry.IsUnlocked) return;
		if (_onClick != null) _onClick(this);
	}

	// VISUAL-FIX(2026-12-29): compendium hover lifted straight up instantly and focus used a separate clone card.
	//   Cause:    HandleHover wrote a fixed +y local offset without tweening, and focus state was not tracked on the source view.
	//   Affects:  CompendiumCardView (HandleHover, ResetHoverImmediate, SetFocusLocked)
	//   Regress:  RC-20261218-row198, RC-20261229-compendium-focus-hover-scrollbar: hover lifts up-left with shop ease; focus card ignores hover.
	//   Related:  CompendiumPage, ShopCardView, ShopUXManager
	// VISUAL-FIX(2026-12-29): hover lift carried PhysicalCardBigShadow along with the lifted face.
	//   Cause:    Hover moved the card prefab root without grounding its offset big shadow, whereas ShopCardView pins bigShadowRenderer in world space during lift and drop-back glide.
	//   Affects:  CompendiumCardView (HandleHover, ApplyShadowPin, ReattachShadowPin, SetFocusLocked)
	//   Regress:  RC-20261229-compendium-focus-hover-scrollbar: hover lifts the face up-left off a grounded big shadow; shadow rides again once hover settles back or on focus enlarge.
	//   Related:  ShopCardView (UpdateLiftPins, ReattachShadowPin), CardPhysObjScript.bigShadowRenderer
	public void HandleHover(bool hovering)
	{
		bool canHover = _hoverEnabled && !_focusLocked && _interactive &&
			_entry != null && _entry.IsUnlocked && _visualRoot != null;
		if (!canHover)
		{
			ResetHoverImmediate();
			return;
		}
		if (_hovered == hovering) return;
		_hovered = hovering;

		float lift = FallbackHoverLift;
		float duration = FallbackHoverDuration;
		float overshoot = FallbackHoverOvershoot;
		ShopUXManager shop = ShopUXManager.Instance;
		if (shop != null && shop.hoverLiftEnabled)
		{
			lift = shop.hoverLift;
			duration = Mathf.Max(0.01f, shop.hoverLiftDuration);
			overshoot = shop.hoverLiftOvershoot;
		}

		KillHoverTween();
		_hoverTargetLocalOffset = hovering ? new Vector2(-lift, lift) : Vector2.zero;
		Vector3 targetLocal = _restLocalPosition +
			new Vector3(_hoverTargetLocalOffset.x, _hoverTargetLocalOffset.y, 0f);
		if (hovering)
		{
			ArmShadowPin();
			ApplyShadowPin();
			Sfx.Play(SfxCue.CHover);
			_hoverTween = _visualRoot.DOLocalMove(targetLocal, duration)
				.SetEase(Ease.OutBack, overshoot)
				.SetUpdate(UpdateType.Normal, true)
				.OnUpdate(ApplyShadowPin)
				.OnComplete(ApplyShadowPin);
		}
		else
		{
			_hoverTween = _visualRoot.DOLocalMove(targetLocal, duration)
				.SetEase(Ease.OutQuad)
				.SetUpdate(UpdateType.Normal, true)
				.OnUpdate(ApplyShadowPin)
				.OnComplete(() =>
				{
					ApplyShadowPin();
					// Shadow stays grounded through the drop-back glide, then reattaches at rest
					// so future slot moves / focus enlarge carry it (ShopCardView.UpdateLiftPins rule).
					if (!_hovered) ReattachShadowPin();
				});
		}
	}

	/// <summary>Focus lock suppresses hover lift on the focused card and clears any active lift.</summary>
	public void SetFocusLocked(bool locked)
	{
		_focusLocked = locked;
		// Focus enlarge carries the big shadow along, matching ShopCardView.EnlargeCard -> ReattachShadowPin.
		if (locked) ResetHoverImmediate();
	}

	public void ResetHoverImmediate()
	{
		KillHoverTween();
		_hovered = false;
		_hoverTargetLocalOffset = Vector2.zero;
		if (_visualRoot != null) _visualRoot.localPosition = _restLocalPosition;
		ReattachShadowPin();
	}

	/// <summary>Deterministic EditMode helper: lands the active hover tween on its target offset.</summary>
	public void CompleteHoverForTests()
	{
		if (_hoverTween != null && _hoverTween.IsActive()) _hoverTween.Complete();
		_hoverTween = null;
		if (_visualRoot != null)
		{
			_visualRoot.localPosition = _restLocalPosition +
				new Vector3(_hoverTargetLocalOffset.x, _hoverTargetLocalOffset.y, 0f);
		}
		ApplyShadowPin();
		if (!_hovered) ReattachShadowPin();
	}

	private void KillHoverTween()
	{
		if (_hoverTween != null && _hoverTween.IsActive()) _hoverTween.Kill();
		_hoverTween = null;
	}

	private void Update()
	{
		if (_pinShadowActive) ApplyShadowPin();
	}

	private void ArmShadowPin()
	{
		// Re-hover during the drop-back glide must keep the ORIGINAL rest capture, never a mid-air pose.
		if (_pinShadowActive) return;
		EnsureShadowReference();
		if (_pinShadowTr == null || !_pinShadowTr.gameObject.activeSelf) return;
		_pinShadowRestLocal = _pinShadowTr.localPosition;
		_pinShadowRestViewLocal = transform.InverseTransformPoint(_pinShadowTr.position);
		_pinShadowActive = true;
	}

	private void ApplyShadowPin()
	{
		if (!_pinShadowActive || _pinShadowTr == null) return;
		// Pin in view-local space so shelf scrolling still moves the grounded shadow with its slot,
		// while hover displacement of _visualRoot does not pull it up-left.
		_pinShadowTr.position = transform.TransformPoint(_pinShadowRestViewLocal);
	}

	private void ReattachShadowPin()
	{
		_pinShadowActive = false;
		if (_pinShadowTr != null) _pinShadowTr.localPosition = _pinShadowRestLocal;
	}

	private void EnsureShadowReference()
	{
		if (_pinShadowTr != null || _shadowLookupDone) return;
		_shadowLookupDone = true;
		if (_phys != null && _phys.bigShadowRenderer != null)
		{
			_pinShadowTr = _phys.bigShadowRenderer.transform;
			return;
		}
		// Fallback for prefabs whose Awake/BuildFlipRoot has not wired bigShadowRenderer.
		Transform found = FindDeepChild(transform, "PhysicalCardBigShadow");
		if (found != null) _pinShadowTr = found;
	}

	private static Transform FindDeepChild(Transform root, string childName)
	{
		for (int i = 0; i < root.childCount; i++)
		{
			Transform child = root.GetChild(i);
			if (child.name == childName) return child;
			Transform nested = FindDeepChild(child, childName);
			if (nested != null) return nested;
		}
		return null;
	}

	private void OnDisable()
	{
		ResetHoverImmediate();
	}

	private static void SetLayerRecursively(GameObject target, int layer)
	{
		target.layer = layer;
		foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
	}
}
