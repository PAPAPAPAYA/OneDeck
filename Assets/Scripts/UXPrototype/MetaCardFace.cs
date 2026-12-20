using TMPro;
using UnityEngine;

/// <summary>
/// Builds a meta-upgrade tile face with the in-combat card structure: art window,
/// right-aligned upgrade caption, effect line, divider and name. The attack corner
/// is intentionally absent; settlement flip and size policy stay in ShopSettleMode.
/// </summary>
public static class MetaCardFace
{
	public const string IconResourceRoot = "Sprites/MetaIcons/";
	public const string ArtWindowResourcePath = "Sprites/MetaCardArtWindow";
	public const string CaptionText = "升级";
	public const float DesignWidth = 202f;
	public const float DesignHeight = 280f;
	public const float ArtHeightFraction = 0.56f;
	public const float IconSize = 106f;
	public const float CaptionEm = 0.68f;
	public const float EffectEm = 0.74f;
	public const float CaptionLineHeightFactor = 1.3f;
	public const float EffectLineHeightFactor = 1.35f;
	public const float NameLineHeightFactor = 1.15f;
	public const float CaptionLetterSpacing = 12f;
	public const float NameLetterSpacing = 1f;
	public const float DividerOpacity = 0.65f;

	private const float DesignFontPx = 22f;
	private const float PadX = 13f;
	private const float PadY = 12f;
	private const float CaptionRightPad = 1f;
	private const float CaptionGap = 2f;
	private const float DividerMargin = 3f;
	private const float DividerHeightPx = 1f;
	private const float FaceZ = 0.02f;
	private const float ArtZ = 0.015f;
	private const float IconZ = 0.01f;
	private const float RuleZ = 0.006f;
	private const float CaptionZ = 0.005f;
	private const float EffectZ = 0.004f;
	private const float NameZ = 0.003f;

	private static Sprite _ruleSprite;

	/// <summary>World-space boxes derived from the approved 202×280 design reference.</summary>
	public readonly struct Metrics
	{
		public readonly float Width;
		public readonly float Height;
		public readonly float HalfWidth;
		public readonly float HalfHeight;
		public readonly float SX;
		public readonly float SY;
		public readonly float PadX;
		public readonly float PadY;
		public readonly float InnerLeft;
		public readonly float InnerRight;
		public readonly float InnerBottom;
		public readonly float ArtWidth;
		public readonly float ArtHeight;
		public readonly float ArtTop;
		public readonly float ArtCenterY;
		public readonly float IconSide;
		public readonly float CaptionWidth;
		public readonly float CaptionCenterX;
		public readonly float CaptionCenterY;
		public readonly float CaptionFontSize;
		public readonly float CaptionHeight;
		public readonly float EffectWidth;
		public readonly float EffectCenterY;
		public readonly float EffectFontSize;
		public readonly float EffectHeight;
		public readonly float DividerWidth;
		public readonly float DividerCenterY;
		public readonly float DividerHeight;
		public readonly float NameWidth;
		public readonly float NameCenterY;
		public readonly float NameFontSize;
		public readonly float NameHeight;

		internal Metrics(float width, float height)
		{
			Width = width;
			Height = height;
			HalfWidth = width * 0.5f;
			HalfHeight = height * 0.5f;
			SX = width / DesignWidth;
			SY = height / DesignHeight;
			PadX = 13f * SX;
			PadY = 12f * SY;
			InnerLeft = -HalfWidth + PadX;
			InnerRight = HalfWidth - PadX;
			InnerBottom = -HalfHeight + PadY;

			ArtWidth = InnerRight - InnerLeft;
			ArtHeight = height * ArtHeightFraction;
			ArtTop = HalfHeight - PadY;
			ArtCenterY = ArtTop - ArtHeight * 0.5f;
			IconSide = 106f * SX;

			CaptionHeight = CaptionEm * DesignFontPx * SX * CaptionLineHeightFactor;
			CaptionFontSize = CaptionEm * DesignFontPx * SX * 10f;
			CaptionCenterY = ArtTop - ArtHeight - CaptionGap * SY - CaptionHeight * 0.5f;
			CaptionWidth = ArtWidth - CaptionRightPad * SX;
			CaptionCenterX = -0.5f * CaptionRightPad * SX;

			NameHeight = DesignFontPx * SX * NameLineHeightFactor;
			NameFontSize = DesignFontPx * SX * 10f;
			NameCenterY = InnerBottom + NameHeight * 0.5f;
			NameWidth = ArtWidth;

			DividerWidth = ArtWidth;
			DividerHeight = 1f * SY;
			DividerCenterY = InnerBottom + NameHeight + DividerMargin * SY + DividerHeight * 0.5f;

			EffectHeight = EffectEm * DesignFontPx * SX * EffectLineHeightFactor;
			EffectFontSize = EffectEm * DesignFontPx * SX * 10f;
			EffectCenterY = DividerCenterY + DividerHeight * 0.5f + DividerMargin * SY + EffectHeight * 0.5f;
			EffectWidth = ArtWidth;
		}
	}

	/// <summary>Dependencies are passed in so edit-mode tests never need the shop scene.</summary>
	public sealed class Request
	{
		public float Width = 202f;
		public float Height = 280f;
		public string DisplayName;
		public string Effect;
		public Sprite Icon;
		public Sprite FaceSprite;
		public Sprite ArtWindowSprite;
		public TMP_FontAsset RegularFont;
		public TMP_FontAsset BoldFont;
		public Color FaceColor = Color.white;
		public Color InkColor = Color.black;
		public Color ArtColor = Color.black;
	}

	public static Metrics Measure(float width, float height)
	{
		return new Metrics(width, height);
	}

	public static bool IsValid(Request request)
	{
		if (request == null) return false;
		if (request.Icon == null || request.FaceSprite == null || request.ArtWindowSprite == null) return false;
		if (request.RegularFont == null || request.BoldFont == null) return false;
		if (!IsFinitePositive(request.Width) || !IsFinitePositive(request.Height)) return false;
		if (request.Icon.bounds.size.x <= 0f || request.Icon.bounds.size.y <= 0f) return false;
		return true;
	}

	/// <summary>Returns the new face root, or null without creating objects when an asset is missing.</summary>
	public static GameObject Create(Transform parent, Request request)
	{
		if (parent == null || !IsValid(request)) return null;
		Metrics m = Measure(request.Width, request.Height);
		var face = new GameObject("Face");
		face.transform.SetParent(parent, false);

		ShopWorldWidgets.CreateSliced(face.transform, "Bg", request.FaceSprite, request.FaceColor,
			new Vector3(0f, 0f, FaceZ), new Vector2(m.Width, m.Height));
		ShopWorldWidgets.CreateSliced(face.transform, "Art", request.ArtWindowSprite, request.ArtColor,
			new Vector3(0f, m.ArtCenterY, ArtZ), new Vector2(m.ArtWidth, m.ArtHeight));

		var iconGo = new GameObject("Icon");
		iconGo.transform.SetParent(face.transform, false);
		iconGo.transform.localPosition = new Vector3(0f, m.ArtCenterY, IconZ);
		SpriteRenderer icon = iconGo.AddComponent<SpriteRenderer>();
		icon.sprite = request.Icon;
		icon.color = request.FaceColor;
		float iconExtent = Mathf.Max(request.Icon.bounds.size.x, request.Icon.bounds.size.y);
		iconGo.transform.localScale = Vector3.one * (m.IconSide / iconExtent);

		TextMeshPro caption = ShopWorldWidgets.CreateWorldLabel(face.transform, "Caption", request.BoldFont,
			CaptionText, m.CaptionFontSize, request.ArtColor, TextAlignmentOptions.Right,
			new Vector2(m.CaptionWidth, m.CaptionHeight), new Vector2(0.5f, 0.5f),
			new Vector3(m.CaptionCenterX, m.CaptionCenterY, CaptionZ));
		caption.characterSpacing = CaptionLetterSpacing;

		CreateDivider(face.transform, request, m);

		ShopWorldWidgets.CreateWorldLabel(face.transform, "Effect", request.RegularFont,
			"> " + (request.Effect ?? string.Empty), m.EffectFontSize, request.InkColor, TextAlignmentOptions.Left,
			new Vector2(m.EffectWidth, m.EffectHeight), new Vector2(0.5f, 0.5f),
			new Vector3(0f, m.EffectCenterY, EffectZ));
		TextMeshPro name = ShopWorldWidgets.CreateWorldLabel(face.transform, "Name", request.BoldFont,
			request.DisplayName ?? string.Empty, m.NameFontSize, request.InkColor, TextAlignmentOptions.Left,
			new Vector2(m.NameWidth, m.NameHeight), new Vector2(0.5f, 0.5f),
			new Vector3(0f, m.NameCenterY, NameZ));
		name.characterSpacing = NameLetterSpacing;
		return face;
	}

	private static void CreateDivider(Transform parent, Request request, Metrics m)
	{
		Sprite sprite = RuleSprite();
		var go = new GameObject("Divider");
		go.transform.SetParent(parent, false);
		go.transform.localPosition = new Vector3(0f, m.DividerCenterY, RuleZ);
		Vector3 bounds = sprite.bounds.size;
		go.transform.localScale = new Vector3(m.DividerWidth / bounds.x, m.DividerHeight / bounds.y, 1f);
		SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
		renderer.sprite = sprite;
		Color color = request.InkColor;
		color.a *= DividerOpacity;
		renderer.color = color;
	}

	private static Sprite RuleSprite()
	{
		if (_ruleSprite != null) return _ruleSprite;
		Texture2D texture = Texture2D.whiteTexture;
		_ruleSprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
			new Vector2(0.5f, 0.5f), 1f);
		_ruleSprite.name = "MetaCardDivider";
		_ruleSprite.hideFlags = HideFlags.HideAndDontSave;
		return _ruleSprite;
	}

	private static bool IsFinitePositive(float value)
	{
		return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
	}
}
