using System.Collections.Generic;
using DefaultNamespace.Managers;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

public class MetaCardFaceTests
{
	private const string PrefabPath = "Assets/Prefabs/UXPrototype/MetaCardParent.prefab";
	private const string PhysicalPrefabPath = "Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab";
	private const string RegularFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/RobotoCondensed-Regular SDF.asset";
	private static readonly string[] UpgradeArtIds = { "xp", "dir", "hp", "funds", "income", "refresh" };

	private GameObject _root;
	private GameObject _instance;
	private MetaCardFaceView _view;
	private SpriteRenderer _face;
	private SpriteRenderer _art;
	private SpriteRenderer _divider;
	private TextMeshPro _caption;
	private TextMeshPro _effect;
	private TextMeshPro _name;

	[SetUp]
	public void SetUp()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		Assert.NotNull(prefab, "Missing meta card prefab: " + PrefabPath);
		_root = new GameObject("MetaCardFaceTestsRoot");
		_instance = Object.Instantiate(prefab, _root.transform, false);
		_view = _instance.GetComponent<MetaCardFaceView>();
		Assert.NotNull(_view, "MetaCardParent is missing MetaCardFaceView");
		_face = Find(_instance.transform, "PhysicalCardFace").GetComponent<SpriteRenderer>();
		_art = Find(_instance.transform, "PhysicalCardImage").GetComponent<SpriteRenderer>();
		_divider = Find(_instance.transform, "CardDivider").GetComponent<SpriteRenderer>();
		_caption = Find(_instance.transform, "CardRarity").GetComponent<TextMeshPro>();
		_effect = Find(_instance.transform, "CardDesc").GetComponent<TextMeshPro>();
		_name = Find(_instance.transform, "CardName").GetComponent<TextMeshPro>();
	}

	[TearDown]
	public void TearDown()
	{
		if (_root != null) Object.DestroyImmediate(_root);
	}

	[Test]
	public void Prefab_IsPhysicalCardVariant_WithoutCardSimulationComponents()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(PhysicalPrefabPath);

		Assert.AreEqual(PrefabAssetType.Variant, PrefabUtility.GetPrefabAssetType(prefab));
		Assert.AreSame(source, PrefabUtility.GetCorrespondingObjectFromSource(prefab));
		Assert.IsNull(prefab.GetComponent<CardPhysObjScript>(), "Meta faces must not run card simulation");
		Assert.IsNull(prefab.GetComponent<BoxCollider2D>(), "The tile wrapper owns the hit box");
		foreach (MonoBehaviour behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
		{
			Assert.IsNotNull(behaviour);
			Assert.AreNotEqual("Shaker", behaviour.GetType().Name, "Hover shake belongs to physical cards only");
		}
		Assert.NotNull(prefab.GetComponent<MetaCardFaceView>());
	}

	[Test]
	public void Prefab_KeepsPhysicalGeometryAndOwnerPalette()
	{
		Assert.AreEqual(SpriteDrawMode.Sliced, _face.drawMode);
		Assert.AreEqual(new Vector2(6.4f, 9.2f), _face.size);
		Assert.AreEqual(SpriteDrawMode.Simple, _art.drawMode);
		Assert.AreEqual(Color.white, _art.color);
		AssertColor(GameColorPalette.OwnerCardColor, _face.color);
		AssertColor(GameColorPalette.OwnerTextColor, _name.color);
		AssertColor(GameColorPalette.OwnerTextColor, _effect.color);
		AssertColor(GameColorPalette.OwnerTextColor, _caption.color);
		Color ink = GameColorPalette.OwnerTextColor;
		AssertColor(new Color(ink.r, ink.g, ink.b, ink.a * 0.65f), _divider.color);
		Assert.IsFalse(Find(_instance.transform, "AttackPrint").gameObject.activeSelf,
			"Meta cards have no attack value");
		Assert.IsTrue(Find(_instance.transform, "CardRarity").gameObject.activeSelf,
			"The rarity row carries the upgrade/unlock caption");
	}

	[Test]
	public void Prefab_TypographyMirrorsThePhysicalCard()
	{
		TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(RegularFontPath);
		Assert.NotNull(font);
		Assert.AreSame(font, _name.font);
		Assert.AreSame(font, _effect.font);
		Assert.AreSame(font, _caption.font);
		Assert.AreEqual(FontStyles.Bold, _name.fontStyle);
		Assert.AreEqual(FontStyles.Italic, _effect.fontStyle);
		Assert.AreEqual(FontStyles.Normal, _caption.fontStyle);
		Assert.AreEqual(TextAlignmentOptions.BottomLeft, _name.alignment);
		Assert.AreEqual(TextAlignmentOptions.BottomLeft, _effect.alignment);
		Assert.AreEqual(TextAlignmentOptions.TopRight, _caption.alignment);
		Assert.AreEqual(TextOverflowModes.Ellipsis, _name.overflowMode);
		Assert.AreEqual(TextOverflowModes.Overflow, _effect.overflowMode);
		Assert.AreEqual(TextWrappingModes.NoWrap, _name.textWrappingMode);
		Assert.AreEqual(TextWrappingModes.Normal, _effect.textWrappingMode);
	}

	[Test]
	public void Apply_BindsCopyAndSquareArt()
	{
		Sprite art = MetaCardFaceView.LoadArt("dir");
		Assert.NotNull(art, "Missing square art for dir");

		Assert.IsTrue(_view.Apply("定向强化", MetaCardFaceView.UpgradeCaption, "定向包概率 +12.5%", art));

		Assert.AreEqual("定向强化", _name.text);
		Assert.AreEqual("升级", _caption.text);
		Assert.AreEqual("> 定向包概率 +12.5%", _effect.text);
		Assert.AreSame(art, _art.sprite);

		Assert.IsTrue(_view.Apply("定向卡包", MetaFixedUnlockCatalog.Caption, "定向卡包上线", art));
		Assert.AreEqual("解锁", _caption.text);
		Assert.AreEqual("> 定向卡包上线", _effect.text);
	}

	[Test]
	public void Apply_CaptionFallsBackToUpgrade()
	{
		Sprite art = MetaCardFaceView.LoadArt("xp");
		Assert.NotNull(art);

		Assert.IsTrue(_view.Apply("经验增益", null, "胜场经验 +50%", art));
		Assert.AreEqual(MetaCardFaceView.UpgradeCaption, _caption.text);
	}

	[Test]
	public void Apply_RejectsMissingArtOrBindings_WithoutMutatingCopy()
	{
		Sprite art = MetaCardFaceView.LoadArt("hp");
		Assert.NotNull(art);
		Assert.IsTrue(_view.Apply("生命上限", "升级", "起始生命 +2", art));
		string nameBefore = _name.text;
		string effectBefore = _effect.text;

		Assert.IsFalse(_view.Apply("改名", "解锁", "改文案", null));
		Assert.AreEqual(nameBefore, _name.text);
		Assert.AreEqual(effectBefore, _effect.text);
		Assert.AreSame(art, _art.sprite);

		var unbound = new GameObject("MetaCardFaceUnbound");
		try
		{
			var view = unbound.AddComponent<MetaCardFaceView>();
			Assert.IsFalse(view.Apply("名", "升级", "文", art));
		}
		finally
		{
			Object.DestroyImmediate(unbound);
		}
	}

	[Test]
	public void MeasureFaceWorldSize_MatchesPhysicalCardFootprint_AndArtFitsFace()
	{
		Vector2 size = _view.MeasureFaceWorldSize();
		Assert.That(size.x, Is.EqualTo(2.56f).Within(1e-4f));
		Assert.That(size.y, Is.EqualTo(3.68f).Within(1e-4f));

		Bounds face = _face.bounds;
		Bounds art = _art.bounds;
		Assert.That(art.size.x, Is.LessThanOrEqualTo(face.size.x));
		Assert.That(art.size.y, Is.LessThanOrEqualTo(face.size.y));
		Assert.That(art.min.x, Is.GreaterThanOrEqualTo(face.min.x));
		Assert.That(art.max.x, Is.LessThanOrEqualTo(face.max.x));
		Assert.That(art.min.y, Is.GreaterThanOrEqualTo(face.min.y));
		Assert.That(art.max.y, Is.LessThanOrEqualTo(face.max.y));
		Assert.That(art.size.x / face.size.x, Is.EqualTo(0.945f).Within(0.002f));
	}

	[Test]
	public void MetaArtResources_ImportAsSquarePhysicalCardArtSprites()
	{
		var ids = new HashSet<string>(UpgradeArtIds);
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.All)
		{
			Assert.IsFalse(string.IsNullOrEmpty(def.IconKey));
			ids.Add(def.IconKey);
		}

		foreach (string id in ids)
		{
			Sprite sprite = MetaCardFaceView.LoadArt(id);
			Assert.NotNull(sprite, "Missing imported meta-card art: " + id);
			Assert.AreEqual(480, sprite.texture.width, id + " texture width");
			Assert.AreEqual(480, sprite.texture.height, id + " texture height");
			Assert.That(sprite.rect.width, Is.EqualTo(480f), id + " rect width");
			Assert.That(sprite.rect.height, Is.EqualTo(480f), id + " rect height");
			Assert.That(sprite.pixelsPerUnit, Is.EqualTo(100f).Within(0.01f), id + " pixelsPerUnit");
			Assert.That(sprite.border.x, Is.EqualTo(0f).Within(0.01f), id + " border");
		}
	}

	private static Transform Find(Transform root, string name)
	{
		foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
			if (candidate.name == name) return candidate;
		Assert.Fail("Missing child " + name + " under " + root.name);
		return null;
	}

	private static void AssertColor(Color expected, Color actual, float tolerance = 1e-4f)
	{
		Assert.That(actual.r, Is.EqualTo(expected.r).Within(tolerance), "red channel");
		Assert.That(actual.g, Is.EqualTo(expected.g).Within(tolerance), "green channel");
		Assert.That(actual.b, Is.EqualTo(expected.b).Within(tolerance), "blue channel");
		Assert.That(actual.a, Is.EqualTo(expected.a).Within(tolerance), "alpha channel");
	}
}
