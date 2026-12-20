using System.Collections.Generic;
using System.Linq;
using DefaultNamespace.Managers;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode coverage for the snapshot, world-space presentation, filtering, bounded preview, and
/// unlock reveal. The real PauseMenu root, real card/button prefabs, and real ShopPoolRef are used.
/// </summary>
public class CompendiumTests
{
	private const string ShopPoolPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";
	private const string CardPrefabPath = "Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab";
	private const string ButtonPrefabPath = "Assets/Prefabs/ShopHud/RerollButton.prefab";

	private static readonly string[] ExpectedFilterLabels =
	{
		"全部", "复活", "苏醒", "信徒", "放逐", "诅咒", "埋葬", "遗言", "强化", "强化反应", "多次攻击", "被动"
	};

	private static readonly Dictionary<EnumStorage.Tag, int> ExpectedTagCounts = new Dictionary<EnumStorage.Tag, int>
	{
		{ EnumStorage.Tag.Revive, 26 },
		{ EnumStorage.Tag.Awaken, 8 },
		{ EnumStorage.Tag.Believer, 14 },
		{ EnumStorage.Tag.Exile, 5 },
		{ EnumStorage.Tag.Curse, 23 },
		{ EnumStorage.Tag.Bury, 22 },
		{ EnumStorage.Tag.DeathRattle, 11 },
		{ EnumStorage.Tag.Enhance, 13 },
		{ EnumStorage.Tag.EnhanceReaction, 4 },
		{ EnumStorage.Tag.MultiAttack, 10 },
		{ EnumStorage.Tag.Passive, 35 }
	};

	private DeckSO _pool;
	private PauseMenu _menu;
	private GameObject _shopGo;
	private GameObject _cardPrefab;
	private GameObject _buttonPrefab;
	private ShopManager _previousShop;

	[SetUp]
	public void SetUp()
	{
		GamePause.ResetForTests();
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		_previousShop = ShopManager.me;
		_pool = AssetDatabase.LoadAssetAtPath<DeckSO>(ShopPoolPath);
		Assert.IsNotNull(_pool, "The real production shop pool asset is required.");
		_cardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardPrefabPath);
		_buttonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefabPath);
		Assert.IsNotNull(_cardPrefab, "The compendium must use the authored shop card prefab.");
		Assert.IsNotNull(_buttonPrefab, "The compendium must use the authored shop button prefab.");
		CompendiumPage.WorldCardPrefabOverrideForTests = _cardPrefab;
		CompendiumPage.WorldButtonPrefabOverrideForTests = _buttonPrefab;
		_shopGo = new GameObject("__CompendiumTestsShop");
		var shop = _shopGo.AddComponent<ShopManager>();
		shop.shopPoolRef = _pool;
		ShopManager.me = shop;
		_menu = PauseMenu.EnsureCreated();
	}

	[TearDown]
	public void TearDown()
	{
		if (_menu != null) Object.DestroyImmediate(_menu.gameObject);
		_menu = null;
		if (_shopGo != null) Object.DestroyImmediate(_shopGo);
		_shopGo = null;
		CompendiumPage.WorldCardPrefabOverrideForTests = null;
		CompendiumPage.WorldButtonPrefabOverrideForTests = null;
		ShopManager.me = _previousShop;
		PauseMenu.QuitHandlerOverrideForTests = null;
		GamePause.ResetForTests();
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
	}

	private CompendiumPage OpenViaPause()
	{
		_menu.Open();
		Assert.IsTrue(GamePause.IsOpen);
		_menu.CompendiumButton.button.onClick.Invoke();
		Assert.IsTrue(_menu.IsCompendiumOpen);
		return _menu.CompendiumPage;
	}

	private static List<CompendiumCardView> VisibleViews(CompendiumPage page)
	{
		return page.Views.Where(v => v.gameObject.activeSelf).ToList();
	}

	[Test]
	public void Catalog_Snapshot_IsCompleteSortedAndUsesReadOnlyBaselineText()
	{
		List<CompendiumEntry> entries = CompendiumCatalog.Build(_pool);

		Assert.AreEqual(113, entries.Count);
		Assert.AreEqual(113, entries.Select(e => e.CardTypeID).Distinct().Count());
		Assert.AreEqual(32, entries.Count(e => e.Rarity == EnumStorage.Rarity.Common));
		Assert.AreEqual(56, entries.Count(e => e.Rarity == EnumStorage.Rarity.Uncommon));
		Assert.AreEqual(25, entries.Count(e => e.Rarity == EnumStorage.Rarity.Rare));
		Assert.AreEqual(32, entries.Count(e => e.IsUnlocked), "Only default-open Commons are unlocked at zero meta progress.");
		Assert.IsTrue(entries.All(e => e.Art != null), "Every pool card should expose its authored face sprite.");
		Assert.IsTrue(entries.All(e => e.Card != null), "Every snapshot entry must point at its authored card component.");

		for (int i = 1; i < entries.Count; i++)
		{
			Assert.LessOrEqual(entries[i - 1].RarityRank, entries[i].RarityRank,
				"Commons must come first, then Uncommons, then Rares.");
			if (entries[i - 1].RarityRank == entries[i].RarityRank)
				Assert.Less(entries[i - 1].SourceIndex, entries[i].SourceIndex, "Rarity ties keep pool order.");
		}

		CollectionAssert.AreEqual(CompendiumCatalog.FilterTagOrder, CompendiumCatalog.GetPresentFilterTags(entries));
		foreach (var pair in ExpectedTagCounts)
			Assert.AreEqual(pair.Value, entries.Count(e => e.HasTag(pair.Key)), "Pool tag count for " + pair.Key);
		Assert.IsTrue(entries.All(e => !e.Description.Contains("<tag:")), "All <tag:X> references must be readable.");
		Assert.IsTrue(entries.Any(e => e.Description.Contains("信徒")), "Tag references should resolve to display names.");
		Assert.IsTrue(entries.All(e => e.RarityStars == CompendiumCatalog.GetRarityStars(e.Rarity)));
		Assert.AreEqual("✦", entries[0].RarityStars);

		CompendiumEntry firstLocked = entries.First(e => !e.IsUnlocked);
		MetaProgressStore.Current.owned.Add(firstLocked.CardTypeID);
		List<CompendiumEntry> refreshed = CompendiumCatalog.Build(_pool);
		Assert.AreEqual(33, refreshed.Count(e => e.IsUnlocked));
		Assert.IsTrue(refreshed.Single(e => e.CardTypeID == firstLocked.CardTypeID).IsUnlocked);
	}

	[Test]
	public void PauseEntry_OpensWorldCompendiumWithAuthoredSixColumnCardsAndButtons()
	{
		_menu.Open();
		Assert.IsFalse(_menu.IsCompendiumOpen);
		Assert.IsFalse(_menu.CompendiumPage.IsOpen);

		_menu.CompendiumButton.button.onClick.Invoke();
		CompendiumPage page = _menu.CompendiumPage;

		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsTrue(_menu.IsCompendiumOpen);
		Assert.IsTrue(page.gameObject.activeSelf);
		Assert.IsNull(page.transform.parent, "The world page owns its camera and is not nested under the uGUI overlay.");
		Assert.IsFalse(_menu.OverlayRect.gameObject.activeSelf, "The pause canvas must not draw over the dedicated world camera.");
		Assert.IsTrue(page.WorldCamera.enabled);
		Assert.IsTrue(page.WorldCamera.orthographic);
		Assert.AreEqual(6.06f, page.WorldCamera.orthographicSize, 0.001f);
		Assert.AreEqual(1 << CompendiumPage.RenderLayer, page.WorldCamera.cullingMask);
		Assert.AreEqual(CompendiumPage.RenderLayer, page.Views[0].gameObject.layer);
		Assert.AreEqual(CompendiumPage.RenderLayer, page.FilterButtons[0].gameObject.layer);

		Assert.AreEqual(CompendiumPage.Columns, 6);
		Assert.AreEqual(113, page.TotalCount);
		Assert.AreEqual(32, page.UnlockedCount);
		Assert.AreEqual("图鉴", page.TitleText.text);
		Assert.AreEqual("已解锁 32 / 113", page.UnlockedCounterText.text);
		Assert.AreEqual("返回", page.BackButton.LabelText);
		Assert.IsTrue(page.BackButton.gameObject.activeSelf, "The world back button must be active to render.");
		Assert.IsTrue(page.FilterButtons.All(b => b.gameObject.activeSelf), "Every filter button must be active to render.");
		Assert.IsTrue(page.BackButton.Face.enabled && page.BackButton.Label.enabled);
		Assert.AreEqual(Vector3.zero, page.BackButton.transform.GetChild(0).localPosition,
			"The cloned shop button root must be re-anchored to its page slot, not keep its prefab staging offset.");
		Assert.Less(page.BackButton.Face.transform.position.z, -5f,
			"The button face sits in front of the viewport masks and cards (the camera looks along +Z).");
		Assert.AreEqual("RobotoCondensed-Bold SDF", page.TitleText.font.name);
		Assert.IsFalse(page.IsRevealing);

		CollectionAssert.AreEqual(ExpectedFilterLabels, page.FilterButtons.Select(b => b.LabelText).ToArray());
		Assert.AreEqual(12, page.FilterTags.Count);
		Assert.AreEqual(EnumStorage.Tag.None, page.ActiveTag);
		Assert.AreEqual(GameColorPalette.StartCardColor, page.FilterButtons[0].FaceColor,
			"The selected filter must stay visible on the navy panel (gold face, ink label).");
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, page.FilterButtons[1].FaceColor);
		Assert.AreEqual("RobotoCondensed-Bold SDF", page.FilterButtons[0].Label.font.name);
		Assert.AreEqual(5f, page.FilterButtons[0].Label.fontSize, 0.001f);
		Assert.IsNotNull(page.FilterButtons[0].Face.sprite);
		Assert.IsTrue(page.FilterButtons[0].Face.drawMode == SpriteDrawMode.Sliced);
		Assert.IsNotNull(page.BackButton.Face.sprite);
		Assert.Greater(page.BackButton.Width, 1f);

		Assert.AreEqual(113, VisibleViews(page).Count);
		List<CompendiumCardView> unlocked = page.Views.Where(v => v.Entry.IsUnlocked).ToList();
		List<CompendiumCardView> locked = page.Views.Where(v => !v.Entry.IsUnlocked).ToList();
		Assert.AreEqual(32, unlocked.Count);
		Assert.AreEqual(81, locked.Count);
		Assert.IsTrue(unlocked.All(v => v.IsFrontVisible && !v.IsBackVisible && v.CanInteract));
		Assert.IsTrue(unlocked.All(v => v.Phys != null && v.VisualRoot != null && v.VisualRoot.name == "CardVisual"));
		Assert.IsTrue(unlocked.All(v => v.NameText != null && v.DescriptionText != null));
		Assert.IsTrue(unlocked.All(v => v.NameText.font.name == "RobotoCondensed-Regular SDF"),
			"Card names must use the authored card prefab TMP font, not the old global bold UI font.");
		Assert.IsTrue(unlocked.All(v => v.DescriptionText.font.name == "RobotoCondensed-Regular SDF"));
		Assert.IsTrue(unlocked.All(v => v.NameText.text.Contains(v.Entry.DisplayName)),
			"Names come from the card prefab's rich-text print path.");
		Assert.IsTrue(unlocked.All(v => v.DescriptionText.text.StartsWith("> ")));
		Assert.IsTrue(unlocked.All(v => !v.DescriptionText.text.Contains("<tag:") && !v.DescriptionText.text.Contains("<dmg>")),
			"Descriptions come from GetCardDescForDisplay with dynamic placeholders already resolved.");
		Assert.IsTrue(unlocked.All(v => v.RarityText != null && v.FaceRenderer != null && v.FaceRenderer.sprite != null));
		Assert.IsTrue(unlocked.Any(v => v.NameText.text.Contains("<b>")), "The prefab's name emphasis must survive.");
		Assert.IsTrue(unlocked.All(v => (v.AttackText != null) == v.Entry.ShowAttack),
			"Attack is printed only for entries whose real prefab face shows it.");
		Assert.IsTrue(unlocked.Any(v => v.AttackText != null));
		Assert.IsTrue(unlocked.Any(v => v.AttackText == null));
		Assert.IsTrue(locked.All(v => !v.IsFrontVisible && !v.IsBackVisible && !v.IsBackOnly && !v.CanInteract),
			"Locked entries are quiet archive wells, not clickable cards or face-down backs.");
		Assert.IsTrue(locked.All(v => v.Phys == null && v.VisualRoot == null && v.FaceRenderer == null),
			"Locked entries must not instantiate or expose a card prefab.");
		Assert.IsTrue(locked.All(v => v.NameText == null && v.DescriptionText == null && v.AttackText == null && v.RarityText == null),
			"A locked well must not leak name, description, or attack text.");
		Assert.IsTrue(locked.All(v => v.LockedWell != null && v.LockedStars != null
			&& v.LockedStars.text == v.Entry.RarityStars),
			"Locked entries show only their rarity stars.");
		Assert.IsTrue(unlocked.All(v => v.LockedWell == null && v.LockedStars == null && v.LockedShadow == null),
			"Unlocked faces never show the locked archive chrome.");
		Assert.IsTrue(locked.All(v => v.Entry.Description.Length > 0), "Snapshot text exists for other consumers but is not rendered locked.");

		CompendiumCardView c0 = page.Views[0];
		CompendiumCardView c1 = page.Views[1];
		CompendiumCardView c5 = page.Views[5];
		CompendiumCardView c6 = page.Views[6];
		Assert.AreEqual(1f, c0.transform.localScale.x, 0.001f);
		Assert.AreEqual(c0.transform.position.y, c5.transform.position.y, 0.001f, "The sixth card completes the first row.");
		Assert.Less(c0.transform.position.x, c1.transform.position.x);
		Assert.AreEqual(c0.transform.position.x, c6.transform.position.x, 0.001f, "Column six wraps to column zero.");
		Assert.AreEqual(page.PitchY, c0.transform.position.y - c6.transform.position.y, 0.001f);
		float expectedRowTop = page.ViewportTop - 0.12f;
		Assert.AreEqual(expectedRowTop - CompendiumPage.CellHeight * 0.5f, c0.transform.position.y, 0.001f);
		Assert.AreEqual(CompendiumCardView.CardWidth, 2.56f, 0.001f);
		Assert.AreEqual(CompendiumCardView.CardHeight, 3.68f, 0.001f);
		Assert.IsNotNull(page.Views[0].Phys.FlipRoot);

		page.BackButton.Click();
		Assert.IsFalse(page.IsOpen);
		Assert.IsFalse(_menu.IsCompendiumOpen);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsFalse(page.WorldCamera.enabled);
		CanvasGroup mainGroup = _menu.OverlayRect.Find("MainPanel").GetComponent<CanvasGroup>();
		Assert.IsTrue(_menu.OverlayRect.gameObject.activeSelf);
		Assert.IsTrue(mainGroup.gameObject.activeSelf);
		Assert.AreEqual(1f, mainGroup.alpha, 0.0001f);
		Assert.IsTrue(mainGroup.blocksRaycasts);

		_menu.HandleBack();
		Assert.IsFalse(GamePause.IsOpen);
		Assert.IsFalse(_menu.OverlayRect.gameObject.activeSelf);
	}

	[Test]
	public void LockedEntries_ShowRecessedWellWithOnlyOriginalRarityStars()
	{
		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		List<CompendiumCardView> locked = page.Views.Where(v => !v.Entry.IsUnlocked).ToList();
		Assert.AreEqual(81, locked.Count);
		CollectionAssert.AreEquivalent(new[] { "✦✦", "✦✦✦" }, locked.Select(v => v.LockedStars.text).Distinct().ToArray(),
			"Locked entries keep the original common/uncommon star rarity language.");
		Assert.IsFalse(locked.Any(v => v.LockedStars.text.Contains("未解锁")),
			"The archive well must not fall back to a text lock label.");

		Color expectedStars = GameColorPalette.ChipTextColor;
		expectedStars.a = 0.55f;
		Color expectedShadow = Color.Lerp(GameColorPalette.CardShadowColor, Color.black, 0.55f);
		expectedShadow.a = 0.62f;
		foreach (CompendiumCardView view in locked)
		{
			SpriteRenderer well = view.LockedWell;
			SpriteRenderer shadow = view.LockedShadow;
			TMP_Text stars = view.LockedStars;
			Assert.IsNotNull(well.sprite, "The recessed well must use the shared rounded 9-sliced sprite.");
			Assert.AreEqual("9-Sliced", well.sprite.name);
			Assert.AreEqual(SpriteDrawMode.Sliced, well.drawMode);
			Assert.AreEqual(GameColorPalette.SlotRecessColor, well.color);
			Assert.IsNotNull(shadow.sprite);
			Assert.AreEqual(SpriteDrawMode.Sliced, shadow.drawMode);
			Assert.AreEqual(expectedShadow.r, shadow.color.r, 0.0001f);
			Assert.AreEqual(expectedShadow.g, shadow.color.g, 0.0001f);
			Assert.AreEqual(expectedShadow.b, shadow.color.b, 0.0001f);
			Assert.AreEqual(0.62f, shadow.color.a, 0.0001f);
			Assert.AreEqual("RobotoCondensed-Regular SDF", stars.font.name,
				"Locked stars use the same regular card font as the authored rarity print.");
			Assert.AreEqual(expectedStars.r, stars.color.r, 0.0001f);
			Assert.AreEqual(expectedStars.g, stars.color.g, 0.0001f);
			Assert.AreEqual(expectedStars.b, stars.color.b, 0.0001f);
			Assert.AreEqual(0.55f, stars.color.a, 0.0001f);
			Assert.Less(stars.transform.position.z, well.transform.position.z, "Stars read in front of the well.");
			Assert.Less(well.transform.position.z, shadow.transform.position.z, "Shadow sits behind the well.");

			Bounds wellBounds = well.bounds;
			Bounds shadowBounds = shadow.bounds;
			Assert.AreEqual(2.52f, wellBounds.size.x, 0.001f);
			Assert.AreEqual(3.64f, wellBounds.size.y, 0.001f);
			Assert.AreEqual(2.56f, shadowBounds.size.x, 0.001f);
			Assert.AreEqual(3.68f, shadowBounds.size.y, 0.001f);
			Assert.AreEqual(shadowBounds.center.x, view.transform.position.x, 0.001f);
			Assert.AreEqual(shadowBounds.center.y, view.transform.position.y, 0.001f);
			Assert.Greater(wellBounds.min.x, shadowBounds.min.x, "The original well is inset on the left.");
			Assert.Greater(shadowBounds.max.y, wellBounds.max.y, "The original well is inset on the top.");
			Assert.AreEqual(shadowBounds.max.x, wellBounds.max.x, 0.001f);
			Assert.AreEqual(shadowBounds.min.y, wellBounds.min.y, 0.001f);
			// TMP_Text.bounds is local to the text object, unlike SpriteRenderer.bounds.
			Bounds localStarBounds = stars.bounds;
			Bounds starBounds = new Bounds(stars.transform.TransformPoint(localStarBounds.center),
				Vector3.Scale(localStarBounds.size, stars.transform.lossyScale));
			Assert.Less(starBounds.max.x, wellBounds.max.x, "Stars must fit inside the recessed well.");
			Assert.Greater(starBounds.min.x, wellBounds.min.x);
			Assert.Less(starBounds.max.y, wellBounds.max.y);
			Assert.Greater(starBounds.min.y, wellBounds.min.y);
		}
		Assert.IsTrue(page.Views.Where(v => v.Entry.IsUnlocked).All(v => v.LockedStars == null));
	}

	[Test]
	public void WorldButtons_KeepAuthoredShadowVisibleOnNavy_WithLayoutClearance()
	{
		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		Assert.IsFalse(page.IsRevealing);

		CompendiumWorldButton[] buttons = page.FilterButtons.Concat(new[] { page.BackButton }).ToArray();
		Color expectedShadow = GameColorPalette.CardShadowColor;
		Assert.AreNotEqual(GameColorPalette.ResultPanelBgColor, expectedShadow,
			"The shared card shadow must stay distinct from the navy panel background.");
		Assert.Less(expectedShadow.a, 1f, "The card shadow is a translucent ink, not an opaque navy wash.");
		foreach (CompendiumWorldButton button in buttons)
		{
			Assert.IsNotNull(button.Shadow);
			Assert.IsTrue(button.Shadow.enabled && button.Shadow.gameObject.activeInHierarchy);
			Assert.AreEqual(expectedShadow, button.ShadowColor,
				"Compendium button shadows use the shared palette card shadow.");
			Assert.AreEqual(button.Face.sprite, button.Shadow.sprite);
			Assert.Greater(button.Shadow.bounds.max.x, button.Face.bounds.max.x + 0.09f, "Shadow falls down-right.");
			Assert.Less(button.Shadow.bounds.min.y, button.Face.bounds.min.y - 0.09f, "Shadow falls down-right.");
			Assert.Greater(button.Shadow.transform.position.z, button.Face.transform.position.z,
				"The shadow sits behind its face (the camera looks along +Z).");
			Assert.Less(button.Shadow.transform.position.z, -5f, "The shadow sits in front of the navy masks.");
		}

		float rightEdge = Mathf.Max(buttons.Select(b => b.Shadow.bounds.max.x).ToArray());
		Assert.LessOrEqual(rightEdge, page.HalfWidth - 0.4f, "The rightmost shadow stays on screen.");
		Assert.GreaterOrEqual(buttons.Min(b => b.Shadow.bounds.min.x), -page.HalfWidth + 0.4f,
			"The leftmost shadow stays on screen.");
		float filterFaceTop = page.FilterButtons.Max(b => b.Face.bounds.max.y);
		Assert.Greater(page.BackButton.Shadow.bounds.min.y, filterFaceTop + 0.2f,
			"The back button shadow keeps clear air above the filter row.");
		float filterShadowBottom = page.FilterButtons.Min(b => b.Shadow.bounds.min.y);
		float firstCardTop = page.Views.First(v => v.gameObject.activeSelf).FaceRenderer.bounds.max.y;
		Assert.Greater(filterShadowBottom, firstCardTop + 0.15f,
			"The filter shadows stay below the chrome and above the first card row.");
		Assert.Greater(filterShadowBottom, page.ViewportTop, "The shadow clears the clipped viewport top.");
	}

	[Test]
	public void WorldButtons_UseShopPhysButtonHoverPressAndReleaseMotion()
	{
		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		CompendiumWorldButton button = page.FilterButtons[1];
		Vector3 home = button.VisualGroup.localPosition;
		Vector3 shadowBefore = button.Shadow.transform.position;
		Vector3 rootBefore = button.transform.GetChild(0).localPosition;

		button.SetHovered(true);
		button.CompleteMotionForTests();
		Assert.Less(Vector3.Distance(new Vector3(CompendiumWorldButton.HoverOffset.x, CompendiumWorldButton.HoverOffset.y, 0f),
			button.VisualGroup.localPosition), 0.0001f, "Hover lifts face and label toward the top-left light.");
		Assert.AreEqual(shadowBefore, button.Shadow.transform.position, "The hard shadow stays grounded.");
		Assert.AreEqual(rootBefore, button.transform.GetChild(0).localPosition,
			"The visual root stays in its layout slot; only the authored Visual group moves.");
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, button.FaceColor, "Hover is motion, not a tint swap.");

		button.PointerDown();
		button.CompleteMotionForTests();
		Assert.IsTrue(button.IsPointerDown);
		Assert.Less(Vector3.Distance(new Vector3(CompendiumWorldButton.PressOffset.x, CompendiumWorldButton.PressOffset.y, 0f),
			button.VisualGroup.localPosition), 0.0001f, "Press lands the face on its grounded shadow.");
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, button.FaceColor,
			"Pointer-down must not impersonate the selected-filter gold.");

		button.PointerUp(true);
		Assert.IsFalse(button.IsPointerDown);
		button.CompleteMotionForTests();
		Assert.Less(Vector3.Distance(new Vector3(CompendiumWorldButton.HoverOffset.x, CompendiumWorldButton.HoverOffset.y, 0f),
			button.VisualGroup.localPosition), 0.0001f, "Release inside restores hover pose.");
		Assert.AreEqual(GameColorPalette.StartCardColor, button.FaceColor, "Release inside activates the filter.");
		Assert.AreEqual(EnumStorage.Tag.Revive, page.ActiveTag);
		Assert.AreEqual(shadowBefore, button.Shadow.transform.position, "Shadow never animates.");

		page.SelectFilter(EnumStorage.Tag.None);
		button = page.FilterButtons[1];
		button.SetHovered(true);
		button.CompleteMotionForTests();
		button.PointerDown();
		button.CompleteMotionForTests();
		button.SetHovered(false);
		button.CompleteMotionForTests();
		Assert.IsTrue(button.IsPointerDown);
		Assert.Less(Vector3.Distance(new Vector3(CompendiumWorldButton.PressOffset.x, CompendiumWorldButton.PressOffset.y, 0f),
			button.VisualGroup.localPosition), 0.0001f, "A held press keeps its pose while dragged outside.");
		button.PointerUp(false);
		button.CompleteMotionForTests();
		Assert.IsFalse(button.IsPointerDown);
		Assert.Less(Vector3.Distance(home, button.VisualGroup.localPosition), 0.0001f,
			"Release outside settles back to rest.");
		Assert.AreEqual(EnumStorage.Tag.None, page.ActiveTag, "Release outside cancels activation.");
	}

	[Test]
	public void Filters_UseOneTagAtATimeIncludeLockedCardsAndResetWorldScroll()
	{
		CompendiumPage page = OpenViaPause();
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f);
		Assert.Greater(page.MaxScroll, 0f, "The full catalog is taller than the viewport.");
		float topCardX = page.Views[0].transform.position.x;
		float topCardY = page.Views[0].transform.position.y;
		page.ScrollTo(page.MaxScroll);
		Assert.AreEqual(page.MaxScroll, page.ScrollOffset, 0.001f);
		Assert.AreEqual(topCardY + page.MaxScroll, page.Views[0].transform.position.y, 0.001f,
			"Scrolling down moves world cards upward through the viewport.");

		page.FilterButtons[1].Click();
		Assert.AreEqual(EnumStorage.Tag.Revive, page.ActiveTag);
		Assert.AreEqual(26, VisibleViews(page).Count);
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f);
		Assert.AreEqual(GameColorPalette.StartCardColor, page.FilterButtons[1].FaceColor);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, page.FilterButtons[0].FaceColor);
		Assert.IsTrue(VisibleViews(page).All(v => v.Entry.HasTag(EnumStorage.Tag.Revive)));
		Assert.IsTrue(VisibleViews(page).Any(v => !v.Entry.IsUnlocked), "Filters include locked entries too.");

		List<CompendiumCardView> row = VisibleViews(page);
		for (int i = 0; i < 6; i++)
			Assert.AreEqual(row[0].transform.position.y, row[i].transform.position.y, 0.001f, "The first six filtered cards form one row.");
		Assert.Greater(row[0].transform.position.y, row[6].transform.position.y);
		Assert.AreEqual(row[0].transform.position.x, row[6].transform.position.x, 0.001f);
		Assert.Greater(page.PitchX, CompendiumCardView.CardWidth, "World cards keep a visible gutter at 16:9.");
		Assert.Greater(topCardX, page.GridCenterX - page.PitchX * 3f);

		for (int i = 1; i < page.FilterTags.Count; i++)
		{
			EnumStorage.Tag tag = page.FilterTags[i];
			page.SelectFilter(tag);
			List<CompendiumCardView> visible = VisibleViews(page);
			Assert.AreEqual(ExpectedTagCounts[tag], visible.Count, "Visible count for " + tag);
			Assert.IsTrue(visible.All(v => v.Entry.HasTag(tag)));
			Assert.AreEqual(GameColorPalette.StartCardColor, page.FilterButtons[i].FaceColor);
			Assert.AreEqual(0f, page.ScrollOffset, 0.001f, "Filter switch must land back at the top of the list.");
			Assert.IsTrue(visible.All(v => v.LayoutIndex >= 0));
		}

		page.SelectFilter(EnumStorage.Tag.None);
		Assert.AreEqual(113, VisibleViews(page).Count);
		Assert.AreEqual(GameColorPalette.StartCardColor, page.FilterButtons[0].FaceColor);
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f);
	}

	[Test]
	public void Preview_IsOnlyForUnlockedCardsAndPauseBackStackHandlesItFirst()
	{
		CompendiumPage page = OpenViaPause();
		CompendiumCardView locked = page.Views.First(v => !v.Entry.IsUnlocked);
		locked.TriggerClick();
		Assert.IsFalse(page.IsPreviewOpen, "A locked archive well is not interactive.");
		Assert.IsNull(page.PreviewCard);

		CompendiumCardView unlocked = page.Views.First(v => v.Entry.IsUnlocked);
		unlocked.TriggerClick();
		Assert.IsTrue(page.IsPreviewOpen);
		Assert.IsNotNull(page.PreviewCard);
		Assert.AreSame(unlocked.Entry, page.PreviewCard.Entry);
		Assert.IsTrue(page.PreviewCard.IsFrontVisible && page.PreviewCard.CanInteract);
		Assert.AreEqual(2.4f, page.PreviewCard.transform.localScale.x, 0.001f);
		Assert.AreEqual(CompendiumCardView.CardWidth * 2.4f, 6.144f, 0.001f);
		Assert.AreEqual(CompendiumPage.RenderLayer, page.PreviewCard.gameObject.layer);
		Assert.IsTrue(page.PreviewCard.transform.IsChildOf(page.PreviewRoot));
		Assert.IsTrue(page.PreviewRoot.gameObject.activeSelf);
		Assert.IsTrue(page.PreviewCard.transform.position.z < page.Views[0].transform.position.z,
			"The enlarged card renders in front of the dim layer.");
		Assert.AreEqual("关闭", page.PreviewCloseButton.LabelText);
		Assert.Less(page.PreviewCloseButton.transform.position.z, page.PreviewCard.transform.position.z,
			"The preview close button renders in front of the enlarged card.");

		page.PreviewCard.TriggerClick();
		Assert.IsFalse(page.IsPreviewOpen);
		Assert.IsNull(page.PreviewCard);
		Assert.IsTrue(page.IsOpen);

		unlocked.TriggerClick();
		Assert.IsTrue(page.IsPreviewOpen);
		Assert.IsTrue(page.HandleBack(), "First Escape closes only the preview.");
		Assert.IsFalse(page.IsPreviewOpen);
		Assert.IsTrue(page.IsOpen);
		Assert.IsTrue(GamePause.IsOpen);

		_menu.OpenExitConfirmation();
		Assert.IsFalse(_menu.IsExitConfirmationOpen, "The exit confirmation must not stack over the compendium.");
		_menu.Resume();
		Assert.IsTrue(GamePause.IsOpen, "A blocked Resume call keeps the pause and compendium latched.");

		_menu.HandleBack();
		Assert.IsFalse(page.IsOpen);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsTrue(_menu.OverlayRect.Find("MainPanel").gameObject.activeSelf);
		Assert.IsTrue(_menu.OverlayRect.gameObject.activeSelf);
		_menu.HandleBack();
		Assert.IsFalse(GamePause.IsOpen);
	}

	[Test]
	public void NewUnlock_EntersAtBottomOnce_HorizontalRevealAndCloseMidRevealRetries()
	{
		CompendiumEntry rare = CompendiumCatalog.Build(_pool).First(e => e.Rarity == EnumStorage.Rarity.Rare && !e.IsUnlocked);
		MetaProgressStore.Current.owned.Add(rare.CardTypeID);
		CompendiumUnlockNotice.MarkUnlocked(rare.CardTypeID);

		CompendiumPage page = OpenViaPause();
		Assert.AreEqual(33, page.UnlockedCount);
		Assert.AreEqual("已解锁 33 / 113", page.UnlockedCounterText.text);
		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual(1, page.RevealOrder.Count);
		Assert.AreEqual(rare.CardTypeID, page.RevealIds[0]);
		Assert.Greater(page.ScrollOffset, 0f, "A fresh Rare is scrolled away from the top into view.");
		CompendiumCardView card = page.RevealOrder[0];
		Assert.IsTrue(card.IsBackOnly);
		Assert.IsFalse(card.CanInteract);
		Assert.AreEqual(1f, card.FaceScaleX, 0.001f);
		Assert.AreEqual(1, CompendiumUnlockNotice.PendingCount);

		page.AdvanceRevealForTests(500f);
		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual(1f, card.FaceScaleX, 0.001f);
		Assert.IsTrue(card.IsBackOnly);

		page.AdvanceRevealForTests(30f);
		Assert.IsTrue(card.IsBackOnly, "First half is face-down and narrowing horizontally.");
		Assert.Less(card.FaceScaleX, 1f);
		Assert.Greater(card.FaceScaleX, 0.9f);
		Assert.AreEqual(1f, card.Phys.FlipRoot.localScale.y, 0.001f);
		Assert.AreEqual(1f, card.transform.localScale.y, 0.001f);

		page.AdvanceRevealForTests(120f);
		Assert.IsTrue(card.IsBackOnly);
		Assert.Less(card.FaceScaleX, 0.5f);

		page.AdvanceRevealForTests(20f);
		Assert.IsTrue(card.IsFrontVisible);
		Assert.IsFalse(card.IsBackVisible);
		Assert.AreEqual(0f, card.FaceScaleX, 0.001f, "Midpoint swaps to the face at zero width.");
		Assert.IsTrue(page.IsRevealing);

		page.AdvanceRevealForTests(140f);
		Assert.IsTrue(card.IsFrontVisible);
		Assert.Greater(card.FaceScaleX, 0.9f);
		Assert.Less(card.FaceScaleX, 1f);
		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual(1, CompendiumUnlockNotice.PendingCount, "Pending is consumed only after the whole flip finishes.");

		page.AdvanceRevealForTests(20f);
		Assert.IsFalse(page.IsRevealing);
		Assert.AreEqual(1f, card.FaceScaleX, 0.001f);
		Assert.IsTrue(card.IsFrontVisible && card.CanInteract);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount);

		_menu.CloseCompendium();
		Assert.IsTrue(GamePause.IsOpen);
		_menu.OpenCompendium();
		Assert.IsFalse(page.IsRevealing, "Re-entering after the reveal is complete must not replay it.");
		Assert.IsTrue(card.IsFrontVisible && card.CanInteract);
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f);

		CompendiumEntry next = CompendiumCatalog.Build(_pool).First(e => !e.IsUnlocked);
		MetaProgressStore.Current.owned.Add(next.CardTypeID);
		CompendiumUnlockNotice.MarkUnlocked(next.CardTypeID);
		_menu.CloseCompendium();
		_menu.OpenCompendium();
		Assert.IsTrue(page.IsRevealing);
		page.AdvanceRevealForTests(600f);
		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual(1, CompendiumUnlockNotice.PendingCount);
		_menu.CloseCompendium();
		Assert.AreEqual(1, CompendiumUnlockNotice.PendingCount, "Closing mid-reveal keeps the claim queued for the next entry.");
		_menu.OpenCompendium();
		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual(next.CardTypeID, page.RevealIds[0]);
		Assert.IsTrue(page.RevealOrder[0].IsBackOnly);
		page.AdvanceRevealForTests(5000f);
		Assert.IsFalse(page.IsRevealing);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount);
	}

	[Test]
	public void MultipleFreshUnlocks_RevealBottomRowUp_AndFilterFinishesAllBeforeFiltering()
	{
		List<CompendiumEntry> unlocked = CompendiumCatalog.Build(_pool).Where(e => !e.IsUnlocked).Take(4).ToList();
		foreach (CompendiumEntry entry in unlocked)
		{
			MetaProgressStore.Current.owned.Add(entry.CardTypeID);
			CompendiumUnlockNotice.MarkUnlocked(entry.CardTypeID);
		}

		CompendiumPage page = OpenViaPause();
		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual(4, page.RevealOrder.Count);
		Assert.AreEqual(4, page.RevealIds.Count);
		Assert.IsTrue(page.RevealOrder.All(v => v.IsBackOnly));

		for (int i = 1; i < page.RevealOrder.Count; i++)
		{
			Vector3 previous = page.RevealOrder[i - 1].transform.position;
			Vector3 current = page.RevealOrder[i].transform.position;
			if (!Mathf.Approximately(previous.y, current.y))
				Assert.Less(previous.y, current.y, "Lower rows reveal before upper rows.");
			else
				Assert.Less(previous.x, current.x, "Same-row reveals go left to right.");
		}

		page.AdvanceRevealForTests(740f);
		Assert.AreEqual(2, page.RevealOrder.Count(v => !v.IsBackOnly),
			"The forty-millisecond stagger leaves the first two at their faces and the last two still face-down.");

		page.FilterButtons[1].Click();
		Assert.IsFalse(page.IsRevealing);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount);
		Assert.IsTrue(page.RevealOrder.All(v => v.IsFrontVisible && v.CanInteract && Mathf.Approximately(v.FaceScaleX, 1f)));
		Assert.AreEqual(EnumStorage.Tag.Revive, page.ActiveTag);
	}
}

public class CompendiumUnlockFlowTests
{
	private MetaConfigSO _cfg;

	[SetUp]
	public void SetUp()
	{
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		_cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
	}

	[TearDown]
	public void TearDown()
	{
		if (_cfg != null) Object.DestroyImmediate(_cfg);
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
	}

	private static MetaCardRef Card(string id, EnumStorage.Rarity rarity, EnumStorage.Tag tag)
	{
		return new MetaCardRef { TypeID = id, Rarity = rarity, Tags = new[] { tag }, IsCombat = true };
	}

	private static List<MetaCardRef> BuildPool()
	{
		var cards = new List<MetaCardRef>();
		for (int i = 0; i < 40; i++)
			cards.Add(Card("S" + i, i % 5 == 0 ? EnumStorage.Rarity.Rare : EnumStorage.Rarity.Uncommon,
				(EnumStorage.Tag)(1 + i % 12)));
		return cards;
	}

	[Test]
	public void ClaimPick_MarksEveryNewlyOwnedCardPending()
	{
		var progress = new MetaProgress();
		List<MetaCardRef> pool = BuildPool();
		MetaRunEndResult result = MetaSettleService.ApplyRunEnd(progress, pool, _cfg, 6, 0, 2, 11, new System.Random(32), false);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount, "Deferring the settlement must not queue previews yet.");

		List<string> claimed = MetaSettleService.ClaimPick(result.session, progress, pool, _cfg, 0, new System.Random(1));
		Assert.Greater(claimed.Count, 0);
		CollectionAssert.AreEquivalent(claimed, CompendiumUnlockNotice.Snapshot());
		Assert.AreEqual(claimed.Count, progress.owned.Count);
	}

	[Test]
	public void ServerMerge_QueuesOnlyRemoteUnlocksAndIsIdempotent()
	{
		var local = new MetaProgress { careerXp = 10f, picksGranted = 2 };
		local.owned.Add("LOCAL");
		var server = new MetaStateJson.State { xp = 4, picksGranted = 1 };
		server.unlocks.AddRange(new[] { "LOCAL", "REMOTE" });

		Assert.IsTrue(MetaStateClient.Merge(server, local));
		CollectionAssert.AreEqual(new[] { "REMOTE" }, CompendiumUnlockNotice.Snapshot());
		Assert.IsTrue(local.owned.Contains("REMOTE"));

		Assert.IsFalse(MetaStateClient.Merge(server, local));
		CollectionAssert.AreEqual(new[] { "REMOTE" }, CompendiumUnlockNotice.Snapshot(), "A re-merge must not re-queue the same reveal.");
	}
}
