using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;

public class MetaCardFaceTests
{
	private const string RegularFontResource = "Fonts & Materials/RobotoCondensed-Regular SDF";
	private const string BoldFontResource = "Fonts & Materials/RobotoCondensed-Bold SDF";
	private static readonly string[] IconIds = { "xp", "dir", "hp", "funds", "income", "refresh" };

	private TMP_FontAsset _regularFont;
	private TMP_FontAsset _boldFont;
	private Sprite _icon;
	private Sprite _artWindow;
	private GameObject _root;

	[SetUp]
	public void SetUp()
	{
		_regularFont = Resources.Load<TMP_FontAsset>(RegularFontResource);
		_boldFont = Resources.Load<TMP_FontAsset>(BoldFontResource);
		_icon = Resources.Load<Sprite>(MetaCardFace.IconResourceRoot + "dir");
		_artWindow = Resources.Load<Sprite>(MetaCardFace.ArtWindowResourcePath);
		_root = new GameObject("MetaCardFaceTestsRoot");
	}

	[TearDown]
	public void TearDown()
	{
		if (_root != null) Object.DestroyImmediate(_root);
	}

	[Test]
	public void Measure_DesignReference_MatchesApprovedGeometry()
	{
		MetaCardFace.Metrics m = MetaCardFace.Measure(202f, 280f);

		Assert.That(m.ArtWidth, Is.EqualTo(176f).Within(1e-4f));
		Assert.That(m.ArtHeight, Is.EqualTo(156.8f).Within(1e-4f));
		Assert.That(m.ArtTop, Is.EqualTo(128f).Within(1e-4f));
		Assert.That(m.IconSide, Is.EqualTo(106f).Within(1e-4f));
		Assert.That(m.CaptionFontSize, Is.EqualTo(149.6f).Within(1e-4f));
		Assert.That(m.EffectFontSize, Is.EqualTo(162.8f).Within(1e-4f));
		Assert.That(m.NameFontSize, Is.EqualTo(220f).Within(1e-4f));
		Assert.That(m.CaptionHeight, Is.EqualTo(19.448f).Within(1e-4f));
		Assert.That(m.EffectHeight, Is.EqualTo(21.978f).Within(1e-4f));
		Assert.That(m.NameHeight, Is.EqualTo(25.3f).Within(1e-4f));
		Assert.That(m.CaptionCenterY, Is.EqualTo(-40.524f).Within(1e-4f));
		Assert.That(m.NameCenterY, Is.EqualTo(-115.35f).Within(1e-4f));
		Assert.That(m.DividerCenterY, Is.EqualTo(-99.2f).Within(1e-4f));
		Assert.That(m.EffectCenterY, Is.EqualTo(-84.711f).Within(1e-4f));
	}

	[Test]
	public void Measure_SpreadSize_KeepsBottomAnchoringAndCaptionInArtColumn()
	{
		MetaCardFace.Metrics m = MetaCardFace.Measure(2.64f, 3.76f);
		float nameBottom = m.NameCenterY - m.NameHeight * 0.5f;
		float nameTop = m.NameCenterY + m.NameHeight * 0.5f;
		float dividerBottom = m.DividerCenterY - m.DividerHeight * 0.5f;
		float dividerTop = m.DividerCenterY + m.DividerHeight * 0.5f;
		float effectBottom = m.EffectCenterY - m.EffectHeight * 0.5f;
		float effectTop = m.EffectCenterY + m.EffectHeight * 0.5f;
		float captionBottom = m.CaptionCenterY - m.CaptionHeight * 0.5f;

		Assert.That(nameBottom, Is.EqualTo(-m.HalfHeight + m.PadY).Within(1e-5f));
		Assert.That(dividerBottom - nameTop, Is.EqualTo(3f * m.SY).Within(1e-5f));
		Assert.That(effectBottom - dividerTop, Is.EqualTo(3f * m.SY).Within(1e-5f));
		Assert.That(captionBottom, Is.GreaterThan(effectTop));
		Assert.That(m.CaptionCenterX + m.CaptionWidth * 0.5f,
			Is.EqualTo(m.InnerRight - 1f * m.SX).Within(1e-5f));
		Assert.That(m.ArtWidth, Is.EqualTo(m.NameWidth).Within(1e-5f));
		Assert.That(m.ArtHeight / m.Height, Is.EqualTo(MetaCardFace.ArtHeightFraction).Within(1e-5f));
	}

	[Test]
	public void Create_BuildsInCombatCardStructure_WithoutAttackPrint()
	{
		MetaCardFace.Request request = ValidRequest();
		GameObject face = MetaCardFace.Create(_root.transform, request);

		Assert.NotNull(face);
		Assert.AreSame(_root.transform, face.transform.parent);
		Assert.AreEqual("Face", face.name);
		var children = new List<string>();
		foreach (Transform child in face.transform) children.Add(child.name);
		CollectionAssert.AreEquivalent(
			new[] { "Bg", "Art", "Icon", "Caption", "Divider", "Effect", "Name" }, children);
		Assert.IsNull(face.transform.Find("Attack"));
		Assert.IsNull(face.transform.Find("Title"));

		SpriteRenderer bg = face.transform.Find("Bg").GetComponent<SpriteRenderer>();
		Assert.AreSame(request.FaceSprite, bg.sprite);
		Assert.AreEqual(request.FaceColor, bg.color);
		Assert.AreEqual(new Vector2(request.Width, request.Height), bg.size);

		SpriteRenderer art = face.transform.Find("Art").GetComponent<SpriteRenderer>();
		Assert.AreSame(request.ArtWindowSprite, art.sprite);
		Assert.AreEqual(request.ArtColor, art.color);
		Assert.AreEqual(SpriteDrawMode.Sliced, art.drawMode);

		SpriteRenderer icon = face.transform.Find("Icon").GetComponent<SpriteRenderer>();
		Assert.AreSame(request.Icon, icon.sprite);
		Assert.AreEqual(request.FaceColor, icon.color);
		Assert.That(iconGo(face).localScale.x * request.Icon.bounds.size.x,
			Is.EqualTo(MetaCardFace.Measure(request.Width, request.Height).IconSide).Within(1e-4f));

		TextMeshPro caption = face.transform.Find("Caption").GetComponent<TextMeshPro>();
		Assert.AreEqual("升级", caption.text);
		Assert.AreSame(request.BoldFont, caption.font);
		Assert.AreEqual(TextAlignmentOptions.Right, caption.alignment);
		Assert.AreEqual(request.ArtColor, caption.color);
		Assert.That(caption.characterSpacing, Is.EqualTo(MetaCardFace.CaptionLetterSpacing).Within(1e-4f));

		TextMeshPro effect = face.transform.Find("Effect").GetComponent<TextMeshPro>();
		Assert.AreEqual("> 定向包概率 +12.5%", effect.text);
		Assert.AreSame(request.RegularFont, effect.font);
		Assert.AreEqual(TextAlignmentOptions.Left, effect.alignment);
		Assert.AreEqual(request.InkColor, effect.color);
		Assert.AreEqual(TextWrappingModes.NoWrap, effect.textWrappingMode);
		Assert.AreEqual(TextOverflowModes.Overflow, effect.overflowMode);

		TextMeshPro name = face.transform.Find("Name").GetComponent<TextMeshPro>();
		Assert.AreEqual("定向强化", name.text);
		Assert.AreSame(request.BoldFont, name.font);
		Assert.AreEqual(TextAlignmentOptions.Left, name.alignment);
		Assert.AreEqual(request.InkColor, name.color);
		Assert.That(name.characterSpacing, Is.EqualTo(MetaCardFace.NameLetterSpacing).Within(1e-4f));

		SpriteRenderer divider = face.transform.Find("Divider").GetComponent<SpriteRenderer>();
		Assert.NotNull(divider.sprite);
		Assert.That(divider.color.r, Is.EqualTo(request.InkColor.r).Within(1e-5f));
		Assert.That(divider.color.g, Is.EqualTo(request.InkColor.g).Within(1e-5f));
		Assert.That(divider.color.b, Is.EqualTo(request.InkColor.b).Within(1e-5f));
		Assert.That(divider.color.a, Is.EqualTo(request.InkColor.a * MetaCardFace.DividerOpacity).Within(1e-5f));
	}

	[Test]
	public void Create_RejectsMissingAssetsOrBadSize_WithoutCreatingAFaces()
	{
		MetaCardFace.Request request = ValidRequest();
		request.Icon = null;
		Assert.IsFalse(MetaCardFace.IsValid(request));
		Assert.IsNull(MetaCardFace.Create(_root.transform, request));
		Assert.AreEqual(0, _root.transform.childCount);

		request = ValidRequest();
		request.BoldFont = null;
		Assert.IsFalse(MetaCardFace.IsValid(request));

		request = ValidRequest();
		request.Width = float.NaN;
		Assert.IsFalse(MetaCardFace.IsValid(request));

		request = ValidRequest();
		request.Height = 0f;
		Assert.IsFalse(MetaCardFace.IsValid(request));

		Assert.IsNull(MetaCardFace.Create(null, ValidRequest()));
		Assert.AreEqual(0, _root.transform.childCount);
	}

	[Test]
	public void IconAndArtWindowResources_ImportAsSquareSpritesWithApprovedSettings()
	{
		foreach (string id in IconIds)
		{
			Sprite sprite = Resources.Load<Sprite>(MetaCardFace.IconResourceRoot + id);
			Assert.NotNull(sprite, "Missing imported icon sprite: " + id);
			Assert.AreEqual(512, sprite.texture.width, id + " texture width");
			Assert.AreEqual(512, sprite.texture.height, id + " texture height");
			Assert.That(sprite.pixelsPerUnit, Is.EqualTo(512f).Within(0.01f), id + " pixelsPerUnit");
			Assert.That(sprite.border.x, Is.EqualTo(0f).Within(0.01f), id + " border");
		}

		Sprite window = Resources.Load<Sprite>(MetaCardFace.ArtWindowResourcePath);
		Assert.NotNull(window);
		Assert.AreEqual(128, window.texture.width);
		Assert.AreEqual(128, window.texture.height);
		Assert.That(window.pixelsPerUnit, Is.EqualTo(128f).Within(0.01f));
		Assert.That(window.border.x, Is.EqualTo(16f).Within(0.01f));
	}

	private Transform iconGo(GameObject face)
	{
		return face.transform.Find("Icon");
	}

	private MetaCardFace.Request ValidRequest()
	{
		Assert.NotNull(_regularFont, "Regular font resource missing");
		Assert.NotNull(_boldFont, "Bold font resource missing");
		Assert.NotNull(_icon, "Imported dir icon missing");
		Assert.NotNull(_artWindow, "Imported art-window sprite missing");
		return new MetaCardFace.Request
		{
			Width = 2.64f,
			Height = 3.76f,
			DisplayName = "定向强化",
			Effect = "定向包概率 +12.5%",
			Icon = _icon,
			FaceSprite = _artWindow,
			ArtWindowSprite = _artWindow,
			RegularFont = _regularFont,
			BoldFont = _boldFont,
			FaceColor = new Color(0.82f, 0.80f, 0.78f, 1f),
			InkColor = new Color(0.10f, 0.19f, 0.22f, 1f),
			ArtColor = new Color(0.07f, 0.09f, 0.14f, 1f)
		};
	}
}
