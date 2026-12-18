using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One compendium grid cell. Unlocked cards use the paper card language (hard shadow, hover lift,
/// click preview) while locked cards are recessed wells that only expose their rarity stars.
/// </summary>
public class CompendiumCardView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
	// Card aspect mirrors the physical card: PhysicalCardEdge is a 6.4x9.2 sprite at 0.512x0.51
	// local scale = 1:1.432 (size derivation recorded on CompendiumPage.CellWidth).
	public const float CardAspect = 1.432f;
	public const float BaseWidth = 131.4f;
	public const float BaseHeight = BaseWidth * CardAspect;
	private const float ArtFraction = 0.56f;
	private const float RestLift = 4f;
	private const float HoverLift = 7f;
	private const float HoverDuration = 0.16f;

	private CompendiumEntry _entry;
	private Action<CompendiumCardView> _onClick;
	private TMP_FontAsset _regularFont;
	private TMP_FontAsset _boldFont;
	private float _width;
	private float _height;
	private float _scale;
	private Image _hitImage;
	private RectTransform _scaler;
	private RectTransform _lifter;
	private GameObject _frontRoot;
	private GameObject _backRoot;
	private TMP_Text _rarityText;
	private TMP_Text _descriptionText;
	private TMP_Text _nameText;
	private TMP_Text _attackText;
	private Tween _liftTween;
	private bool _interactive;
	private bool _hoverEnabled;
	private bool _hovered;

	public CompendiumEntry Entry => _entry;
	public RectTransform Rect { get; private set; }
	public TMP_Text RarityText => _rarityText;
	public TMP_Text DescriptionText => _descriptionText;
	public TMP_Text NameText => _nameText;
	public TMP_Text AttackText => _attackText;
	public bool CanInteract => _interactive;
	public bool IsFrontVisible => _frontRoot != null && _frontRoot.activeSelf;
	public bool IsBackVisible => _backRoot != null && _backRoot.activeSelf;
	public bool IsBackOnly => IsBackVisible && !IsFrontVisible;
	public float FaceScaleX => _scaler != null ? _scaler.localScale.x : 1f;
	public Vector2 FaceOffset => _lifter != null ? _lifter.anchoredPosition : Vector2.zero;
	public bool IsHovered => _hovered;

	private static Color ShadowColor
	{
		get { return Color.Lerp(GameColorPalette.CardShadowColor, Color.black, 0.55f); }
	}

	private static Color ArtBackgroundColor
	{
		get { return Color.Lerp(GameColorPalette.ResultPanelBgColor, Color.black, 0.62f); }
	}

	public static CompendiumCardView Create(Transform parent, CompendiumEntry entry, TMP_FontAsset regularFont,
		TMP_FontAsset boldFont, Action<CompendiumCardView> onClick = null, bool hoverEnabled = true, float width = BaseWidth)
	{
		var go = new GameObject("Card_" + entry.CardTypeID, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		CompendiumCardView view = go.AddComponent<CompendiumCardView>();
		view.Build(entry, regularFont, boldFont, onClick, hoverEnabled, width);
		return view;
	}

	private void Build(CompendiumEntry entry, TMP_FontAsset regularFont, TMP_FontAsset boldFont,
		Action<CompendiumCardView> onClick, bool hoverEnabled, float width)
	{
		_entry = entry;
		_onClick = onClick;
		_hoverEnabled = hoverEnabled;
		_width = width;
		_height = width * CardAspect;
		_scale = width / BaseWidth;
		_regularFont = regularFont != null ? regularFont : TMP_Settings.defaultFontAsset;
		_boldFont = boldFont != null ? boldFont : _regularFont;
		Rect = (RectTransform)transform;
		Rect.sizeDelta = new Vector2(_width, _height);

		_hitImage = gameObject.AddComponent<Image>();
		_hitImage.raycastTarget = true;
		if (_entry.IsUnlocked) BuildUnlocked();
		else BuildLocked();
	}

	private void BuildLocked()
	{
		_hitImage.color = new Color(ShadowColor.r, ShadowColor.g, ShadowColor.b, 0.62f);
		StyleRounded(_hitImage);

		RectTransform inner = MakeRect("Well", Rect);
		inner.anchorMin = Vector2.zero;
		inner.anchorMax = Vector2.one;
		inner.offsetMin = new Vector2(2f * _scale, 0f);
		inner.offsetMax = new Vector2(0f, -2f * _scale);
		var innerImage = inner.gameObject.AddComponent<Image>();
		innerImage.color = GameColorPalette.SlotRecessColor;
		innerImage.raycastTarget = false;
		StyleRounded(innerImage);

		_rarityText = CreateText(inner, "Rarity", _entry.RarityStars, 20f * _scale, FontStyles.Normal,
			WithAlpha(GameColorPalette.ChipTextColor, 0.55f), TextAlignmentOptions.Center);
		FillParent(_rarityText.rectTransform);
		_rarityText.characterSpacing = 4f;
		_interactive = false;
	}

	private void BuildUnlocked()
	{
		_hitImage.color = new Color(0f, 0f, 0f, 0f);
		_scaler = MakeRect("FlipRoot", Rect);
		FillParent(_scaler);
		_scaler.localScale = Vector3.one;

		RectTransform shadowRect = MakeRect("Shadow", _scaler);
		FillParent(shadowRect);
		var shadow = shadowRect.gameObject.AddComponent<Image>();
		shadow.color = ShadowColor;
		shadow.raycastTarget = false;
		StyleRounded(shadow);

		_lifter = MakeRect("FaceLift", _scaler);
		FillParent(_lifter);

		RectTransform frontRect = MakeRect("Front", _lifter);
		FillParent(frontRect);
		_frontRoot = frontRect.gameObject;
		var face = _frontRoot.AddComponent<Image>();
		face.color = GameColorPalette.OwnerCardColor;
		face.raycastTarget = false;
		StyleRounded(face);
		BuildFrontContent(frontRect);

		RectTransform backRect = MakeRect("Back", _lifter);
		FillParent(backRect);
		_backRoot = backRect.gameObject;
		var back = _backRoot.AddComponent<Image>();
		back.color = GameColorPalette.OwnerCardColor;
		back.raycastTarget = false;
		StyleRounded(back);
		_backRoot.SetActive(false);

		ApplyRestOffset();
		_interactive = true;
	}

	private void BuildFrontContent(RectTransform faceRect)
	{
		RectTransform artZone = MakeRect("ArtZone", faceRect);
		artZone.anchorMin = new Vector2(0f, 1f - ArtFraction);
		artZone.anchorMax = Vector2.one;
		artZone.offsetMin = new Vector2(4f * _scale, 0f);
		artZone.offsetMax = new Vector2(-4f * _scale, -4f * _scale);
		var artBackground = artZone.gameObject.AddComponent<Image>();
		artBackground.color = ArtBackgroundColor;
		artBackground.raycastTarget = false;
		artZone.gameObject.AddComponent<RectMask2D>();

		if (_entry.Art != null)
		{
			RectTransform artRect = MakeRect("Art", artZone);
			artRect.anchorMin = artRect.anchorMax = new Vector2(0.5f, 1f);
			artRect.pivot = new Vector2(0.5f, 1f);
			artRect.sizeDelta = new Vector2(_width - 8f * _scale, _width - 8f * _scale);
			artRect.anchoredPosition = Vector2.zero;
			var art = artRect.gameObject.AddComponent<Image>();
			art.sprite = _entry.Art;
			art.color = Color.white;
			art.preserveAspect = false;
			art.raycastTarget = false;
		}

		_rarityText = CreateText(faceRect, "Rarity", _entry.RarityStars, 15f * _scale, FontStyles.Normal,
			GameColorPalette.OwnerTextColor, TextAlignmentOptions.TopRight);
		RectTransform rarityRect = _rarityText.rectTransform;
		rarityRect.anchorMin = rarityRect.anchorMax = new Vector2(1f, 1f);
		rarityRect.pivot = new Vector2(1f, 1f);
		rarityRect.sizeDelta = new Vector2(90f * _scale, 22f * _scale);
		rarityRect.anchoredPosition = new Vector2(-10f * _scale, -(_height * ArtFraction + 3f * _scale));
		_rarityText.characterSpacing = 1f;

		_descriptionText = CreateText(faceRect, "Description", _entry.Description, 14f * _scale, FontStyles.Normal,
			GameColorPalette.OwnerTextColor, TextAlignmentOptions.BottomLeft);
		RectTransform descriptionRect = _descriptionText.rectTransform;
		descriptionRect.anchorMin = Vector2.zero;
		descriptionRect.anchorMax = Vector2.one;
		descriptionRect.offsetMin = new Vector2(10f * _scale, 47f * _scale);
		descriptionRect.offsetMax = new Vector2(-10f * _scale, -(_height * ArtFraction + 19f * _scale));
		_descriptionText.textWrappingMode = TextWrappingModes.Normal;
		_descriptionText.overflowMode = TextOverflowModes.Overflow;

		RectTransform divider = MakeRect("Divider", faceRect);
		divider.anchorMin = new Vector2(0f, 0f);
		divider.anchorMax = new Vector2(1f, 0f);
		divider.pivot = new Vector2(0.5f, 0f);
		divider.sizeDelta = new Vector2(-18f * _scale, 1.5f * _scale);
		divider.anchoredPosition = new Vector2(0f, 42f * _scale);
		var dividerImage = divider.gameObject.AddComponent<Image>();
		dividerImage.color = WithAlpha(GameColorPalette.OwnerTextColor, 0.25f);
		dividerImage.raycastTarget = false;

		RectTransform bottomRow = MakeRect("BottomRow", faceRect);
		bottomRow.anchorMin = new Vector2(0f, 0f);
		bottomRow.anchorMax = new Vector2(1f, 0f);
		bottomRow.pivot = new Vector2(0.5f, 0f);
		bottomRow.sizeDelta = new Vector2(-20f * _scale, 36f * _scale);
		bottomRow.anchoredPosition = new Vector2(0f, 4f * _scale);

		_nameText = CreateText(bottomRow, "Name", _entry.DisplayName, 16f * _scale, FontStyles.Bold,
			GameColorPalette.OwnerTextColor, TextAlignmentOptions.BottomLeft);
		RectTransform nameRect = _nameText.rectTransform;
		nameRect.anchorMin = Vector2.zero;
		nameRect.anchorMax = new Vector2(_entry.ShowAttack ? 0.72f : 1f, 1f);
		nameRect.offsetMin = Vector2.zero;
		nameRect.offsetMax = Vector2.zero;

		if (_entry.ShowAttack)
		{
			_attackText = CreateText(bottomRow, "Attack", _entry.AttackText, 24f * _scale, FontStyles.Bold,
				GameColorPalette.OwnerTextColor, TextAlignmentOptions.BottomRight);
			RectTransform attackRect = _attackText.rectTransform;
			attackRect.anchorMin = new Vector2(0.72f, 0f);
			attackRect.anchorMax = Vector2.one;
			attackRect.offsetMin = Vector2.zero;
			attackRect.offsetMax = Vector2.zero;
		}
	}

	/// <summary>Normal face for a known card; the pending variant waits face-down for the reveal.</summary>
	public void PrepareForOpen(bool pendingReveal)
	{
		if (_entry == null || !_entry.IsUnlocked || _frontRoot == null) return;
		KillLiftTween();
		_hovered = false;
		ApplyRestOffset();
		_scaler.localScale = Vector3.one;
		if (pendingReveal)
		{
			_frontRoot.SetActive(false);
			_backRoot.SetActive(true);
			_interactive = false;
		}
		else
		{
			_frontRoot.SetActive(true);
			_backRoot.SetActive(false);
			_interactive = true;
		}
	}

	public void SetRevealScaleX(float value)
	{
		if (_scaler == null) return;
		_scaler.localScale = new Vector3(Mathf.Clamp01(value), 1f, 1f);
	}

	public void ShowRevealFront()
	{
		if (_frontRoot == null) return;
		_frontRoot.SetActive(true);
		_backRoot.SetActive(false);
	}

	public void CompleteReveal()
	{
		if (_frontRoot == null) return;
		_frontRoot.SetActive(true);
		_backRoot.SetActive(false);
		_scaler.localScale = Vector3.one;
		_interactive = true;
	}

	public void SetInteractive(bool interactive)
	{
		_interactive = interactive;
	}

	public void OnPointerEnter(PointerEventData eventData)
	{
		HandleHover(true);
	}

	public void OnPointerExit(PointerEventData eventData)
	{
		HandleHover(false);
	}

	public void OnPointerClick(PointerEventData eventData)
	{
		if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
		TriggerClick();
	}

	/// <summary>Pointer click entry shared by real input and EditMode tests.</summary>
	public void TriggerClick()
	{
		if (!_interactive || _entry == null || !_entry.IsUnlocked) return;
		if (_onClick != null) _onClick(this);
	}

	public void HandleHover(bool hovering)
	{
		if (!_hoverEnabled || !_interactive || _entry == null || !_entry.IsUnlocked) return;
		if (_hovered == hovering) return;
		_hovered = hovering;
		KillLiftTween();
		Vector2 target = hoveredOffset(hovering);
		_liftTween = DOTween.To(() => _lifter.anchoredPosition, value => _lifter.anchoredPosition = value,
			target, HoverDuration).SetEase(Ease.OutCubic).SetTarget(_lifter).SetUpdate(true);
	}

	private Vector2 hoveredOffset(bool hovering)
	{
		float lift = hovering ? HoverLift : RestLift;
		return new Vector2(-lift * _scale, lift * _scale);
	}

	private void ApplyRestOffset()
	{
		if (_lifter != null) _lifter.anchoredPosition = hoveredOffset(false);
	}

	private void KillLiftTween()
	{
		if (_liftTween != null && _liftTween.IsActive()) _liftTween.Kill();
		_liftTween = null;
	}

	private void OnDestroy()
	{
		KillLiftTween();
	}

	private TextMeshProUGUI CreateText(Transform parent, string objectName, string value, float fontSize,
		FontStyles style, Color color, TextAlignmentOptions alignment)
	{
		RectTransform rect = MakeRect(objectName, parent);
		var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
		text.font = style == FontStyles.Bold ? _boldFont : _regularFont;
		if (text.font == null) text.font = TMP_Settings.defaultFontAsset;
		text.text = value;
		text.fontSize = fontSize;
		text.fontStyle = style;
		text.color = color;
		text.alignment = alignment;
		text.raycastTarget = false;
		text.textWrappingMode = TextWrappingModes.NoWrap;
		text.overflowMode = TextOverflowModes.Overflow;
		return text;
	}

	private static Color WithAlpha(Color color, float alpha)
	{
		color.a = alpha;
		return color;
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

	private static void FillParent(RectTransform rect)
	{
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
	}
}
