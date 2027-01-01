using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DefaultNamespace;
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
		CleanTooltipSingleton();
		CardTagTooltip.ClearCameraOverride();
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
		CardTagTooltip.UnpinFor(null);
		CardTagTooltip.ClearCameraOverride();
		CleanTooltipSingleton();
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

	private static void CleanTooltipSingleton()
	{
		FieldInfo field = typeof(CardTagTooltip).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
		var instance = field != null ? field.GetValue(null) as CardTagTooltip : null;
		if (instance != null) Object.DestroyImmediate(instance.gameObject);
	}

	private static CardTagTooltip GetTooltipInstance()
	{
		FieldInfo field = typeof(CardTagTooltip).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
		return field != null ? field.GetValue(null) as CardTagTooltip : null;
	}

	private static bool IsTooltipPinned()
	{
		CardTagTooltip tooltip = GetTooltipInstance();
		if (tooltip == null) return false;
		FieldInfo pinned = typeof(CardTagTooltip).GetField("_pinned", BindingFlags.NonPublic | BindingFlags.Instance);
		return pinned != null && (bool)pinned.GetValue(tooltip);
	}

	private static void AssertTooltipLayers(CardTagTooltip tooltip, int expectedLayer)
	{
		Transform[] transforms = tooltip.GetComponentsInChildren<Transform>(true);
		Assert.IsNotEmpty(transforms);
		for (int i = 0; i < transforms.Length; i++)
		{
			Assert.AreEqual(expectedLayer, transforms[i].gameObject.layer,
				"Tooltip layer mismatch at " + transforms[i].name);
		}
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
		Assert.AreEqual(30, entries.Count(e => e.IsUnlocked),
			"Default-open = the 30 Commons whose stable target group is live at zero meta progress.");
		Assert.AreEqual(2, entries.Count(e => e.IsPending && e.Rarity == EnumStorage.Rarity.Common),
			"Only the two Common utility cards that name a dormant Uncommon target group are pending.");
		Assert.AreEqual(7, entries.Count(e => e.IsPending),
			"At zero meta progress every target-dependent utility that misses the default threshold is pending.");
		CollectionAssert.AreEquivalent(new[] { "UTILITY_SLOT_U_1", "UTILITY_WEIGHT_U" },
			entries.Where(e => e.IsPending && e.Rarity == EnumStorage.Rarity.Common).Select(e => e.CardTypeID).ToArray());
		Assert.AreEqual("待激活\n✦✦卡 0/5", entries.Single(e => e.CardTypeID == "UTILITY_SLOT_U_1").PendingHint);
		Assert.AreEqual("待激活\n✦✦卡 0/5", entries.Single(e => e.CardTypeID == "UTILITY_WEIGHT_U").PendingHint);
		Assert.IsTrue(entries.Where(e => e.IsPending).All(e => !e.IsUnlocked));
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
		Assert.IsTrue(firstLocked.IsPending, "The first locked row is one of the two dormant Common utilities.");
		MetaProgressStore.Current.owned.Add(firstLocked.CardTypeID);
		List<CompendiumEntry> refreshed = CompendiumCatalog.Build(_pool);
		Assert.AreEqual(31, refreshed.Count(e => e.IsUnlocked));
		Assert.IsTrue(refreshed.Single(e => e.CardTypeID == firstLocked.CardTypeID).IsUnlocked);
		Assert.IsFalse(refreshed.Single(e => e.CardTypeID == firstLocked.CardTypeID).IsPending);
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
		Assert.AreEqual(30, page.UnlockedCount);
		Assert.AreEqual("图鉴", page.TitleText.text);
		Assert.AreEqual("已解锁 30 / 113", page.UnlockedCounterText.text);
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
		List<CompendiumCardView> unlocked = page.Views.Where(v => v.Entry.Kind == CompendiumEntryKind.Card && v.Entry.IsUnlocked).ToList();
		List<CompendiumCardView> locked = page.Views.Where(v => v.Entry.Kind == CompendiumEntryKind.Card && !v.Entry.IsUnlocked).ToList();
		Assert.AreEqual(30, unlocked.Count);
		Assert.AreEqual(83, locked.Count);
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
			"Locked entries keep their rarity stars.");
		Assert.AreEqual(2, locked.Count(v => v.Entry.Rarity == EnumStorage.Rarity.Common && v.Entry.IsPending));
		Assert.IsTrue(locked.All(v => v.GetComponentsInChildren<Transform>(true).All(t => t.name != "LockedPendingHint")),
			"Locked wells never render the pending hint text, even when IsPending is true.");
		Assert.IsTrue(locked.Where(v => v.Entry.IsPending).All(v => !string.IsNullOrEmpty(v.Entry.PendingHint)),
			"IsPending / PendingHint catalog data stays intact for refresh diffing and self-pick filtering.");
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
	public void LockedEntries_ShowRecessedWellWithCenteredRarityStarsOnly()
	{
		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		List<CompendiumCardView> locked = page.Views.Where(v => v.Entry.Kind == CompendiumEntryKind.Card && !v.Entry.IsUnlocked).ToList();
		Assert.AreEqual(83, locked.Count);
		CollectionAssert.AreEquivalent(new[] { "✦", "✦✦", "✦✦✦" }, locked.Select(v => v.LockedStars.text).Distinct().ToArray(),
			"Dormant Commons, locked Uncommons, and locked Rares keep the original star rarity language.");
		Assert.IsFalse(locked.Any(v => v.LockedStars.text.Contains("未解锁")),
			"The archive well must not fall back to a text lock label.");
		Assert.IsTrue(locked.Where(v => v.Entry.IsPending).All(v => !string.IsNullOrEmpty(v.Entry.PendingHint)),
			"Pending entries keep their PendingHint string in the catalog while showing stars only on screen.");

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
			Assert.IsFalse(view.GetComponentsInChildren<Transform>(true).Any(t => t.name == "LockedPendingHint"),
				view.Entry.CardTypeID);
			Assert.AreEqual(well.transform.localPosition.x, stars.transform.localPosition.x, 0.001f,
				"Stars sit on the horizontal center of the recessed well.");
			Assert.AreEqual(well.transform.localPosition.y, stars.transform.localPosition.y, 0.001f,
				"Stars sit on the vertical center of the recessed well.");
			Assert.Less(Mathf.Abs(starBounds.center.x - wellBounds.center.x), 0.2f);
			Assert.Less(Mathf.Abs(starBounds.center.y - wellBounds.center.y), 0.2f);
		}
		Assert.IsTrue(page.Views.Where(v => v.Entry.IsUnlocked).All(v => v.LockedStars == null));
	}

	[Test]
	public void PendingEntries_RenderStarsOnlyInWell_WithoutLockedPendingHintText()
	{
		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		List<CompendiumCardView> pending = page.Views.Where(v => v.Entry.IsPending).ToList();
		Assert.AreEqual(7, pending.Count, "Every target-dependent utility that does not meet the default threshold yet is pending.");
		Assert.AreEqual(2, pending.Count(v => v.Entry.Rarity == EnumStorage.Rarity.Common));
		foreach (CompendiumCardView view in pending)
		{
			Assert.IsFalse(view.Entry.IsUnlocked);
			Assert.IsFalse(view.CanInteract);
			Assert.IsFalse(string.IsNullOrEmpty(view.Entry.PendingHint), "Catalog PendingHint text stays populated.");
			Assert.IsTrue(view.Entry.PendingHint.StartsWith("待激活"), view.Entry.CardTypeID);
			Assert.IsTrue(view.Entry.PendingHint.Contains("/5"), "Pending hints keep the configured threshold in data.");
			Assert.IsFalse(view.GetComponentsInChildren<Transform>(true).Any(t => t.name == "LockedPendingHint"),
				view.Entry.CardTypeID);
			Assert.IsNotNull(view.LockedWell);
			Assert.IsNotNull(view.LockedStars);
			Assert.AreEqual(view.Entry.RarityStars, view.LockedStars.text);
			Assert.AreEqual(view.LockedWell.transform.localPosition.x, view.LockedStars.transform.localPosition.x, 0.001f);
			Assert.AreEqual(view.LockedWell.transform.localPosition.y, view.LockedStars.transform.localPosition.y, 0.001f);
		}

		CompendiumCardView slot = pending.Single(v => v.Entry.CardTypeID == "UTILITY_SLOT_U_1");
		Assert.IsTrue(slot.Entry.PendingHint.Contains("✦✦卡 0/5"), slot.Entry.PendingHint);
		slot.TriggerClick();
		Assert.IsFalse(page.IsPreviewOpen, "A pending entry is still locked and cannot open the card preview.");
		Assert.IsTrue(page.Views.All(v => v.GetComponentsInChildren<Transform>(true).All(t => t.name != "LockedPendingHint")),
			"No compendium slot, locked, pending or unlocked, contains a LockedPendingHint object.");
	}

	[Test]
	public void PendingCommons_GoLiveAtThreshold_AndOwnedStayUnlockedWithoutTargets()
	{
		var refs = MetaPoolProvider.Build(_pool);
		List<string> targetIds = refs
			.Where(r => r.Rarity == EnumStorage.Rarity.Uncommon && UtilityAvailability.IsStableTarget(r))
			.Take(5).Select(r => r.TypeID).ToList();
		Assert.AreEqual(5, targetIds.Count);
		foreach (string id in targetIds) MetaProgressStore.Current.owned.Add(id);

		List<CompendiumEntry> live = CompendiumCatalog.Build(_pool);
		Assert.IsTrue(live.Single(e => e.CardTypeID == "UTILITY_SLOT_U_1").IsUnlocked);
		Assert.IsTrue(live.Single(e => e.CardTypeID == "UTILITY_WEIGHT_U").IsUnlocked);
		Assert.IsFalse(live.Single(e => e.CardTypeID == "UTILITY_SLOT_U_1").IsPending);
		Assert.AreEqual(37, live.Count(e => e.IsUnlocked));

		// Owned is the grandfather state: losing the target group later never re-locks the card.
		MetaProgressStore.Current.owned.Add("UTILITY_WEIGHT_U");
		foreach (string id in targetIds) MetaProgressStore.Current.owned.Remove(id);
		List<CompendiumEntry> after = CompendiumCatalog.Build(_pool);
		Assert.IsTrue(after.Single(e => e.CardTypeID == "UTILITY_WEIGHT_U").IsUnlocked);
		Assert.IsFalse(after.Single(e => e.CardTypeID == "UTILITY_WEIGHT_U").IsPending);
		Assert.IsTrue(after.Single(e => e.CardTypeID == "UTILITY_SLOT_U_1").IsPending);
		Assert.AreEqual(31, after.Count(e => e.IsUnlocked));
	}

	[Test]
	public void CompendiumRefresh_RebuildsWhenPendingCommonTurnsLive()
	{
		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		Assert.IsTrue(page.Views.Single(v => v.Entry.CardTypeID == "UTILITY_SLOT_U_1").Entry.IsPending);

		var refs = MetaPoolProvider.Build(_pool);
		foreach (var r in refs.Where(r => r.Rarity == EnumStorage.Rarity.Uncommon && UtilityAvailability.IsStableTarget(r)).Take(5))
			MetaProgressStore.Current.owned.Add(r.TypeID);
		_menu.CloseCompendium();
		_menu.OpenCompendium();
		page = _menu.CompendiumPage;
		page.AdvanceRevealForTests(10000f);

		CompendiumCardView slot = page.Views.Single(v => v.Entry.CardTypeID == "UTILITY_SLOT_U_1");
		Assert.IsTrue(slot.Entry.IsUnlocked, "Reopening the page must rebuild the catalog after target progress changed.");
		Assert.IsFalse(slot.Entry.IsPending);
		Assert.IsNull(slot.LockedWell);
		Assert.IsFalse(slot.GetComponentsInChildren<Transform>(true).Any(t => t.name == "LockedPendingHint"));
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
			// Unified rest shadow travel is 0.075 (was 0.1 baked / 0.1085 hover lift; RC-20261229-button-motion-unify-pill-press).
			Vector3 shadowLocal = button.Shadow.transform.localPosition;
			Assert.AreEqual(CompendiumWorldButton.RestShadowOffset, shadowLocal.x, 0.0001f, "Shadow xy matches RestShadowOffset.");
			Assert.AreEqual(-CompendiumWorldButton.RestShadowOffset, shadowLocal.y, 0.0001f, "Shadow xy matches RestShadowOffset.");
			Assert.Greater(button.Shadow.bounds.max.x, button.Face.bounds.max.x + 0.05f, "Shadow falls down-right.");
			Assert.Less(button.Shadow.bounds.min.y, button.Face.bounds.min.y - 0.05f, "Shadow falls down-right.");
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
		Assert.AreEqual(0.075f, CompendiumWorldButton.HoverLift, 0.0001f, "Compendium hover lift uses the unified 0.075 travel.");
		Assert.AreEqual(0.075f, CompendiumWorldButton.RestShadowOffset, 0.0001f, "Compendium rest shadow uses the unified 0.075 slot.");
		Vector3 faceCenterAtPress = button.transform.InverseTransformPoint(button.Face.bounds.center);
		Vector3 shadowCenter = button.transform.InverseTransformPoint(button.Shadow.bounds.center);
		Assert.AreEqual(shadowCenter.x, faceCenterAtPress.x, 0.0005f, "Pressed face center xy lands flush on the shadow xy.");
		Assert.AreEqual(shadowCenter.y, faceCenterAtPress.y, 0.0005f, "Pressed face center xy lands flush on the shadow xy.");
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
		Assert.GreaterOrEqual(page.PitchX, CompendiumCardView.CardWidth - 0.001f, "Column pitch never overlaps the card width.");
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

		int viewCount = page.Views.Count;
		CompendiumCardView unlocked = page.Views.First(v => v.Entry.IsUnlocked);
		Vector3 slotLocal = unlocked.transform.localPosition;
		Vector3 slotScale = unlocked.transform.localScale;
		unlocked.TriggerClick();
		Assert.IsTrue(page.IsPreviewOpen);
		Assert.AreSame(unlocked, page.FocusedCard, "Focus must reuse the original view instance.");
		Assert.AreSame(unlocked, page.PreviewCard);
		Assert.AreSame(unlocked.Entry, page.PreviewCard.Entry);
		Assert.IsTrue(page.PreviewCard.IsFrontVisible && page.PreviewCard.CanInteract);
		Assert.AreEqual(viewCount, page.Views.Count, "Focus must not add or clone card views.");
		Assert.IsNull(page.transform.Find("PreviewOverlay"), "The clone preview overlay must no longer exist.");
		Assert.AreEqual(CompendiumPage.RenderLayer, page.PreviewCard.gameObject.layer);

		page.CompleteFocusTweensForTests();
		Assert.AreEqual(2.4f, page.PreviewCard.transform.localScale.x, 0.001f);
		Vector3 center = page.FocusTargetWorldPosition;
		Assert.Less(center.z, 0f);
		Assert.Less(center.z, page.Views[1].transform.position.z, "Focused card sits in front of grid cards.");
		Assert.AreEqual(CompendiumCardView.CardHeight * 2.4f, 8.832f, 0.001f);

		Vector3 screenPos = unlocked.transform.position;
		page.HandlePrimaryClickAt(new Vector2(screenPos.x, screenPos.y));
		Assert.IsFalse(page.IsPreviewOpen, "Clicking the focused card cancels focus.");
		Assert.IsNull(page.PreviewCard);
		Assert.IsTrue(page.IsOpen);
		page.CompleteFocusTweensForTests();
		Assert.Less(Vector3.Distance(slotLocal, unlocked.transform.localPosition), 0.001f);
		Assert.Less(Vector3.Distance(slotScale, unlocked.transform.localScale), 0.001f);

		unlocked.TriggerClick();
		Assert.IsTrue(page.IsPreviewOpen);
		Assert.IsTrue(page.HandleBack(), "First Escape cancels only focus.");
		Assert.IsFalse(page.IsPreviewOpen);
		Assert.IsFalse(page.HandleBack(), "Second Escape is no longer consumed by focus.");
		Assert.IsTrue(page.IsOpen);
		Assert.IsTrue(GamePause.IsOpen);

		unlocked.TriggerClick();
		Assert.IsTrue(page.IsPreviewOpen);
		_menu.HandleBack();
		Assert.IsFalse(page.IsPreviewOpen, "PauseMenu HandleBack must delegate Escape to compendium focus first.");
		Assert.IsTrue(page.IsOpen, "First PauseMenu Escape must not close the compendium page.");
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
	public void Focus_InPlaceTargetBoundsSortingAndTooltipCameraLayerFollowCompendium()
	{
		CompendiumPage page = OpenViaPause();
		List<CompendiumCardView> unlockedCards = page.Views.Where(v => v.Entry.IsUnlocked).ToList();
		CompendiumCardView target = unlockedCards.First(v =>
			page.FilterTags.Skip(1).Any(tag => v.Entry.HasTag(tag)));
		Renderer[] cardRenderers = target.Phys.GetComponentsInChildren<Renderer>(true);
		int[] originalSorting = cardRenderers.Select(r => r.sortingOrder).ToArray();

		float scroll = Mathf.Min(1.2f, page.MaxScroll);
		page.ScrollTo(scroll);
		Vector3 expectedSlotLocal = target.transform.localPosition;
		Vector3 clickPoint = target.transform.position;
		int totalViews = page.Views.Count;
		int totalCardObjects = page.GetComponentsInChildren<CompendiumCardView>(true).Length;

		page.HandlePrimaryClickAt(new Vector2(clickPoint.x, clickPoint.y));
		Assert.IsTrue(page.IsPreviewOpen);
		Assert.AreSame(target, page.FocusedCard);
		Assert.AreEqual(totalViews, page.Views.Count);
		Assert.AreEqual(totalCardObjects, page.GetComponentsInChildren<CompendiumCardView>(true).Length,
			"No clone card GameObject may be created on focus.");
		Assert.IsTrue(target.IsFocusLocked);

		// Focused card ignores hover and layout updates (e.g. ScrollTo must not yank it back).
		Vector3 beforeLayoutTarget = page.FocusTargetWorldPosition;
		target.HandleHover(true);
		Assert.IsFalse(target.IsHovered);
		page.ScrollTo(0f);
		page.CompleteFocusTweensForTests();
		Vector3 expectedCenter = page.transform.TransformPoint(new Vector3(0f, (page.ViewportTop + page.ViewportBottom) * 0.5f, -8f));
		Assert.Less(Vector3.Distance(expectedCenter, target.transform.position), 0.001f);
		Assert.Less(Vector3.Distance(page.FocusTargetWorldPosition, beforeLayoutTarget), 0.001f);
		float halfHeight = CompendiumCardView.CardHeight * 2.4f * 0.5f;
		Assert.LessOrEqual(target.transform.position.y + halfHeight, page.transform.TransformPoint(new Vector3(0f, page.ViewportTop, 0f)).y + 0.001f);
		Assert.GreaterOrEqual(target.transform.position.y - halfHeight, page.transform.TransformPoint(new Vector3(0f, page.ViewportBottom, 0f)).y - 0.001f);

		for (int i = 0; i < cardRenderers.Length; i++)
		{
			Assert.Greater(cardRenderers[i].sortingOrder, originalSorting[i], "Focused card renderers get enlarged sorting.");
		}

		CardTagTooltip tooltip = GetTooltipInstance();
		Assert.IsNotNull(tooltip, "Pinning tooltip content should create the shared tooltip.");
		Assert.IsTrue(IsTooltipPinned(), "Tooltip must pin during focus for tagged cards.");
		Assert.AreSame(page.WorldCamera, tooltip.GetComponent<Canvas>().worldCamera);
		AssertTooltipLayers(tooltip, CompendiumPage.RenderLayer);

		// Unfocus returns the card to its CURRENT slot (scroll may have changed while focused).
		page.UnfocusCard();
		Assert.IsFalse(page.IsPreviewOpen);
		Assert.IsFalse(IsTooltipPinned(), "Tooltip unpins on unfocus.");
		Assert.AreEqual(originalSorting, cardRenderers.Select(r => r.sortingOrder).ToArray(),
			"Sorting order is restored on unfocus.");
		page.CompleteFocusTweensForTests();
		Vector2 gridPos = CardGridLayout.Position(target.LayoutIndex, page.VisibleCount, CompendiumPage.Columns, page.PitchX, page.PitchY);
		Assert.AreEqual(gridPos.x + page.GridCenterX, target.transform.localPosition.x, 0.001f);
		Assert.AreEqual(1f, target.transform.localScale.x, 0.001f);
		Assert.IsFalse(target.IsFocusLocked);
		Assert.IsTrue(target.LayoutIndex >= 0);

		// Close restores Camera.main and the default layer 0 even when _isOpen is true.
		page.Close();
		Assert.IsFalse(page.IsOpen);
		Assert.IsFalse(IsTooltipPinned());
		Assert.AreSame(Camera.main, tooltip.GetComponent<Canvas>().worldCamera);
		AssertTooltipLayers(tooltip, 0);

		// OnDisable is idempotent even when called via SetActive(false) after Close.
		page.gameObject.SetActive(false);
		Assert.AreSame(Camera.main, tooltip.GetComponent<Canvas>().worldCamera);
		AssertTooltipLayers(tooltip, 0);
	}

	[Test]
	public void Focus_ClickingAnywhereElseOnlyCancelsFocusWithoutTriggeringButtonsOrScroll()
	{
		CompendiumPage page = OpenViaPause();
		CompendiumCardView focusedSource = page.Views.First(v => v.Entry.IsUnlocked);
		CompendiumCardView otherCard = page.Views.Where(v => v.Entry.IsUnlocked).ElementAt(2);
		CompendiumWorldButton filterButton = page.FilterButtons[1];
		float initialScroll = page.MaxScroll > 1f ? 0.8f : 0f;
		page.ScrollTo(initialScroll);
		EnumStorage.Tag originalTag = page.ActiveTag;
		Vector3 originalSlotLocal = focusedSource.transform.localPosition;

		Vector2[] clickTargets =
		{
			new Vector2(otherCard.transform.position.x, otherCard.transform.position.y),
			new Vector2(filterButton.transform.position.x, filterButton.transform.position.y),
			new Vector2(page.BackButton.transform.position.x, page.BackButton.transform.position.y),
			new Vector2(page.ScrollBarX, (page.ViewportTop + page.ViewportBottom) * 0.5f),
			new Vector2(0f, page.ViewportTop + 0.5f)
		};

		for (int i = 0; i < clickTargets.Length; i++)
		{
			Vector3 clickCard = focusedSource.transform.position;
			page.HandlePrimaryClickAt(new Vector2(clickCard.x, clickCard.y));
			Assert.IsTrue(page.IsPreviewOpen, "Focus opened for iteration " + i);
			page.CompleteFocusTweensForTests();

			// ScrollBy is locked during focus too.
			float lockedScroll = page.ScrollOffset;
			page.ScrollBy(2f);
			Assert.AreEqual(lockedScroll, page.ScrollOffset, 0.001f, "ScrollBy must be locked during focus.");

			page.HandlePrimaryClickAt(clickTargets[i]);
			page.HandlePrimaryReleaseAt(clickTargets[i]);

			Assert.IsFalse(page.IsPreviewOpen, "Click anywhere must only clear focus: " + i);
			Assert.IsNull(page.FocusedCard);
			Assert.IsFalse(page.IsDraggingScrollBar, "Focus-cancel click must not start scrollbar drag.");
			Assert.AreEqual(originalTag, page.ActiveTag, "Focus-cancel click must not switch filter.");
			Assert.IsTrue(page.IsOpen, "Focus-cancel click must not close the page via BackButton.");
			Assert.IsTrue(GamePause.IsOpen, "GamePause must stay open after focus-cancel click.");
			Assert.IsFalse(IsTooltipPinned(), "Tooltip unpinned after focus cancel.");
			page.CompleteFocusTweensForTests();
			Assert.Less(Vector3.Distance(originalSlotLocal, focusedSource.transform.localPosition), 0.001f,
				"Unfocused card returns to its slot after iteration " + i);
			Assert.Less(Vector3.Distance(new Vector3(1f, 1f, 1f), focusedSource.transform.localScale), 0.001f);
		}

		// Locked cards never focus and never pin tips even via world hit coordinates.
		CompendiumCardView locked = page.Views.First(v => !v.Entry.IsUnlocked);
		Vector3 lp = locked.transform.position;
		page.HandlePrimaryClickAt(new Vector2(lp.x, lp.y));
		Assert.IsFalse(page.IsPreviewOpen);
		Assert.IsFalse(IsTooltipPinned());
		locked.HandleHover(true);
		Assert.IsFalse(locked.IsHovered);

		// SelectFilter while focused force-cleans focus immediately without dangling refs.
		Vector3 cp = focusedSource.transform.position;
		page.HandlePrimaryClickAt(new Vector2(cp.x, cp.y));
		Assert.IsTrue(page.IsPreviewOpen);
		page.SelectFilter(EnumStorage.Tag.None);
		Assert.IsFalse(page.IsPreviewOpen);
		Assert.IsNull(page.FocusedCard);
		Assert.IsFalse(IsTooltipPinned());
	}

	[Test]
	public void Hover_TiltsTopLeftWithShopParametersAndClearsOnExitAndFocus()
	{
		CompendiumPage page = OpenViaPause();
		CompendiumCardView card = page.Views.First(v => v.Entry.IsUnlocked);
		Transform visual = card.transform.Find("CardVisual");
		Assert.IsNotNull(visual);

		float expectedLift = 0.25f;
		ShopUXManager shop = ShopUXManager.Instance;
		if (shop != null && shop.hoverLiftEnabled) expectedLift = shop.hoverLift;

		Vector3 restLocal = card.RestLocalPosition;
		Assert.AreEqual(restLocal, visual.localPosition);
		Transform bigShadow = card.BigShadowTransform;
		Assert.IsNotNull(bigShadow, "Shop card prefab must expose PhysicalCardBigShadow for hover grounding.");
		Vector3 shadowRestWorld = bigShadow.position;
		Vector3 shadowRestLocal = bigShadow.localPosition;

		card.HandleHover(true);
		Assert.IsTrue(card.IsHovered);
		Assert.IsTrue(card.IsShadowPinActive, "Hover lift grounds the big shadow instead of lifting it with the face.");
		Assert.Less(card.HoverTargetLocalOffset.x, 0f, "Hover offset must go left.");
		Assert.Greater(card.HoverTargetLocalOffset.y, 0f, "Hover offset must go up.");
		Assert.AreEqual(-expectedLift, card.HoverTargetLocalOffset.x, 0.001f);
		Assert.AreEqual(expectedLift, card.HoverTargetLocalOffset.y, 0.001f);
		card.CompleteHoverForTests();
		Assert.Less(Vector3.Distance(restLocal + new Vector3(-expectedLift, expectedLift, 0f), visual.localPosition), 0.001f);
		Assert.Less(Vector3.Distance(shadowRestWorld, bigShadow.position), 0.001f,
			"Big shadow must stay at its grounded rest world position while the card face is lifted.");

		card.HandleHover(false);
		Assert.IsFalse(card.IsHovered);
		Assert.AreEqual(Vector2.zero, card.HoverTargetLocalOffset);
		card.CompleteHoverForTests();
		Assert.Less(Vector3.Distance(restLocal, visual.localPosition), 0.001f);
		Assert.IsFalse(card.IsShadowPinActive, "Shadow reattaches once the drop-back glide finishes.");
		Assert.Less(Vector3.Distance(shadowRestLocal, bigShadow.localPosition), 0.001f,
			"Reattached shadow returns to its authored local rest offset.");

		// Hover then focus enlarge: shadow reattaches and rides the focused card.
		card.HandleHover(true);
		Assert.IsTrue(card.IsShadowPinActive);
		card.SetFocusLocked(true);
		Assert.IsFalse(card.IsShadowPinActive);
		Assert.Less(Vector3.Distance(shadowRestLocal, bigShadow.localPosition), 0.001f);
		card.SetFocusLocked(false);

		// Hovering then entering focus must not leave a stuck hover offset.
		card.HandleHover(true);
		card.TriggerClick();
		Assert.IsTrue(page.IsPreviewOpen);
		Assert.IsFalse(card.IsHovered, "Entering focus clears the card's hover state.");
		Assert.Less(Vector3.Distance(restLocal, visual.localPosition), 0.001f);
		page.UnfocusCard();
	}

	[Test]
	public void Scrollbar_HitAreaHandleDragTrackSmoothScrollAndFocusScrollLockWork()
	{
		CompendiumPage page = OpenViaPause();
		Assert.Greater(page.MaxScroll, 2f, "Default catalog is taller than the viewport so scrollbar must be active.");
		Assert.Greater(CompendiumPage.ScrollBarHitHalfWidth, 0.055f);
		Assert.IsTrue(page.ScrollHandleHeight > 0.4f);

		float trackTop = page.ViewportTop - 0.05f;
		float trackBottom = page.ViewportBottom + 0.05f;
		page.ScrollTo(0f);
		Vector3 handleCenter0 = page.transform.InverseTransformPoint(page.ScrollHandle.position);
		Assert.Less(Mathf.Abs(handleCenter0.y - (trackTop - page.ScrollHandleHeight * 0.5f)), 0.001f,
			"At scroll=0 the handle sits at the top of the track.");

		// Hit area extends beyond the visual handle width (0.11) up to ScrollBarHitHalfWidth (0.3).
		Assert.IsTrue(page.IsScrollbarHit(new Vector2(page.ScrollBarX + 0.22f, handleCenter0.y)));
		Assert.IsFalse(page.IsScrollbarHit(new Vector2(page.ScrollBarX + 0.35f, handleCenter0.y)));

		// Grabbing the handle itself must not jump _scrollOffset on press.
		Vector2 grabPoint = new Vector2(page.ScrollBarX + 0.2f, handleCenter0.y + 0.08f);
		float beforeGrab = page.ScrollOffset;
		page.HandlePrimaryClickAt(grabPoint);
		Assert.IsTrue(page.IsDraggingScrollBar, "Click inside the wide handle hot zone starts a drag.");
		Assert.AreEqual(beforeGrab, page.ScrollOffset, 0.0001f, "Grabbing the handle must not jump scroll offset.");

		// Dragging down increases _scrollOffset; dragging above top clamps at 0.
		page.UpdateScrollbarDragAt(grabPoint + new Vector2(0f, -1.5f));
		float afterDown = page.ScrollOffset;
		Assert.Greater(afterDown, beforeGrab);
		page.UpdateScrollbarDragAt(grabPoint + new Vector2(0f, 6f));
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f);

		// Horizontal drift far from the track still tracks the drag, and bottom clamps at MaxScroll.
		page.UpdateScrollbarDragAt(new Vector2(page.ScrollBarX - 12f, trackBottom - 20f));
		Assert.AreEqual(page.MaxScroll, page.ScrollOffset, 0.001f);
		Assert.IsTrue(page.IsDraggingScrollBar);

		// After EndScrollbarDrag, further drag updates do nothing.
		page.EndScrollbarDrag();
		Assert.IsFalse(page.IsDraggingScrollBar);
		page.UpdateScrollbarDragAt(new Vector2(page.ScrollBarX, trackTop));
		Assert.AreEqual(page.MaxScroll, page.ScrollOffset, 0.001f);

		// Track click outside handle smooth-scrolls handle center toward clicked y without jumping on press.
		page.ScrollTo(0f);
		float clickTrackY = trackBottom + 1.2f;
		Vector2 trackClick = new Vector2(page.ScrollBarX - 0.15f, clickTrackY);
		Vector3 hcBeforeClick = page.transform.InverseTransformPoint(page.ScrollHandle.position);
		Assert.IsTrue(clickTrackY < hcBeforeClick.y - page.ScrollHandleHeight * 0.5f, "Click must land outside the handle.");
		page.HandlePrimaryClickAt(trackClick);
		Assert.IsTrue(page.IsDraggingScrollBar);
		Assert.IsTrue(page.IsScrollbarTrackScrolling, "Track click starts a smooth scroll tween.");
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f, "Track click must not teleport scroll offset on press.");

		// Holding still without real movement keeps the smooth tween alive; releasing also lets it finish.
		page.UpdateScrollbarDragAt(trackClick + new Vector2(0f, 0.005f));
		Assert.IsTrue(page.IsScrollbarTrackScrolling, "Stationary hold must not cancel the track tween.");
		page.EndScrollbarDrag();
		Assert.IsTrue(page.IsScrollbarTrackScrolling, "Pointer release must not cancel the track click tween.");
		page.CompleteTrackScrollForTests();
		Assert.IsFalse(page.IsScrollbarTrackScrolling);
		Vector3 hcAfterClick = page.transform.InverseTransformPoint(page.ScrollHandle.position);
		Assert.Less(Mathf.Abs(hcAfterClick.y - clickTrackY), 0.001f, "Completed track scroll moves handle center to click y.");

		// Clicking the track then dragging past the movement threshold interrupts the tween into 1:1 tracking.
		page.ScrollTo(0f);
		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		Vector2 dragPoint = trackClick + new Vector2(0f, -0.6f);
		page.UpdateScrollbarDragAt(dragPoint);
		Assert.IsFalse(page.IsScrollbarTrackScrolling, "Drag movement must kill the track tween.");
		float trackHeight = trackTop - trackBottom;
		float travel = Mathf.Max(0.0001f, trackHeight - page.ScrollHandleHeight);
		float expectedNorm = Mathf.Clamp01(1f - (dragPoint.y - trackBottom - page.ScrollHandleHeight * 0.5f) / travel);
		Assert.AreEqual(expectedNorm * page.MaxScroll, page.ScrollOffset, 0.0001f, "Interrupted drag tracks pointer 1:1.");
		page.EndScrollbarDrag();
		page.ScrollTo(0f);

		// During focus: scrollbar drag cannot start, focus-cancel click on scrollbar does not scroll, wheel/ScrollBy blocked.
		// Pick a card well inside the visible viewport and away from the scrollbar so the click hits a card.
		CompendiumCardView card = page.Views.Where(v => v.Entry.IsUnlocked).First(v =>
		{
			Vector3 p = v.transform.position;
			return p.y < page.ViewportTop - 0.5f && p.y > page.ViewportBottom + 0.5f &&
				Mathf.Abs(p.x - page.ScrollBarX) > 1.5f;
		});
		Vector3 cp = card.transform.position;
		page.HandlePrimaryClickAt(new Vector2(cp.x, cp.y));
		Assert.IsTrue(page.IsPreviewOpen);
		float focusScroll = page.ScrollOffset;
		page.ScrollBy(2f);
		page.ScrollBy(-3f);
		Assert.AreEqual(focusScroll, page.ScrollOffset, 0.0001f, "ScrollBy is locked during focus.");
		Vector3 handleCenterFocused = page.transform.InverseTransformPoint(page.ScrollHandle.position);
		Assert.IsFalse(page.BeginScrollbarDragAt(new Vector2(page.ScrollBarX, handleCenterFocused.y)));
		page.HandlePrimaryClickAt(new Vector2(page.ScrollBarX, handleCenterFocused.y));
		Assert.IsFalse(page.IsPreviewOpen, "Clicking scrollbar while focused cancels focus only.");
		Assert.IsFalse(page.IsDraggingScrollBar);
		Assert.IsFalse(page.IsScrollbarTrackScrolling, "Focus-cancel click must not start a scrollbar track tween.");
		Assert.AreEqual(focusScroll, page.ScrollOffset, 0.0001f);
		Assert.Less(Mathf.Abs(page.transform.InverseTransformPoint(page.ScrollHandle.position).y - handleCenterFocused.y), 0.001f,
			"Scrollbar handle must not move when its scrollbar click is consumed by focus cancel.");
	}

	[Test]
	public void CardTagTooltip_OverrideAppliesToNewBareComponentAndClearsSafely()
	{
		Camera cam = new GameObject("__TempOverrideCam").AddComponent<Camera>();
		try
		{
			CardTagTooltip.SetCameraOverride(cam, CompendiumPage.RenderLayer);
			// A component created after SetCameraOverride but without BuildUI has _canvas == null:
			// ClearCameraOverride must still be null-safe on singleton and on bare components.
			var bare = new GameObject("__BareTooltip");
			try
			{
				CardTagTooltip bareComp = bare.AddComponent<CardTagTooltip>();
				MethodInfo restore = typeof(CardTagTooltip).GetMethod("RestoreDefaultCameraAndLayer", BindingFlags.NonPublic | BindingFlags.Instance);
				Assert.IsNotNull(restore);
				MethodInfo apply = typeof(CardTagTooltip).GetMethod("ApplyCameraOverride", BindingFlags.NonPublic | BindingFlags.Instance);
				Assert.IsNotNull(apply);
				apply.Invoke(bareComp, null);
				Assert.AreEqual(CompendiumPage.RenderLayer, bare.layer, "Override layer applies even when _canvas is null.");
				restore.Invoke(bareComp, null);
				Assert.AreEqual(0, bare.layer, "Clear restores the captured default layer on a bare component.");
			}
			finally
			{
				Object.DestroyImmediate(bare);
			}
			CardTagTooltip.ClearCameraOverride();
		}
		finally
		{
			CardTagTooltip.ClearCameraOverride();
			Object.DestroyImmediate(cam.gameObject);
		}
	}

	[Test]
	public void NewUnlock_EntersAtBottomOnce_HorizontalRevealAndCloseMidRevealRetries()
	{
		CompendiumEntry rare = CompendiumCatalog.Build(_pool).First(e => e.Rarity == EnumStorage.Rarity.Rare && !e.IsUnlocked);
		MetaProgressStore.Current.owned.Add(rare.CardTypeID);
		CompendiumUnlockNotice.MarkUnlocked(rare.CardTypeID);

		CompendiumPage page = OpenViaPause();
		Assert.AreEqual(31, page.UnlockedCount);
		Assert.AreEqual("已解锁 31 / 113", page.UnlockedCounterText.text);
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

	[Test]
	public void RowTwoScopeNav_TabsStayFixedAcrossScopes_GridAlignsToMargins_AndSelfPickStartsAtLeft()
	{
		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		Assert.AreEqual(CompendiumScope.Cards, page.ActiveScope);

		float marginLeft = -page.HalfWidth + CompendiumPage.ScreenMargin;
		float marginRight = page.HalfWidth - CompendiumPage.ScreenMargin;
		float row2Y = page.FilterButtons[0].transform.localPosition.y;
		float normalViewportTop = page.ViewportTop;

		// Row 1 chrome sits above row 2; scope tabs sit on the row-2 filter centerline at unscaled size.
		Assert.Greater(page.TitleText.transform.localPosition.y, row2Y);
		Assert.Greater(page.BackButton.transform.localPosition.y, row2Y);
		Assert.Greater(page.UnlockedCounterText.transform.localPosition.y, row2Y);
		Assert.AreEqual(page.TitleText.transform.localPosition.y, page.BackButton.transform.localPosition.y, 0.001f);
		Assert.AreEqual(row2Y, page.CardScopeButton.transform.localPosition.y, 0.0001f);
		Assert.AreEqual(row2Y, page.MetaScopeButton.transform.localPosition.y, 0.0001f);
		Assert.Greater(row2Y, page.ViewportTop + 0.05f, "Row 2 tabs sit above the viewport opening.");
		Assert.Less(Vector3.Distance(Vector3.one, page.CardScopeButton.transform.localScale), 0.0001f);
		Assert.Less(Vector3.Distance(Vector3.one, page.MetaScopeButton.transform.localScale), 0.0001f);

		float cardLeft = page.CardScopeButton.transform.localPosition.x - page.CardScopeButton.Width * 0.5f;
		float metaLeft = page.MetaScopeButton.transform.localPosition.x - page.MetaScopeButton.Width * 0.5f;
		float metaRight = page.MetaScopeButton.transform.localPosition.x + page.MetaScopeButton.Width * 0.5f;
		Assert.AreEqual(marginLeft, cardLeft, 0.0001f, "卡牌 tab left edge aligns with the title and screen margin.");
		Assert.AreEqual(marginLeft, page.TitleText.transform.localPosition.x - page.TitleText.rectTransform.sizeDelta.x * 0.5f, 0.001f);
		Assert.AreEqual(0.12f, metaLeft - (cardLeft + page.CardScopeButton.Width), 0.0001f, "Tabs use the filter gap.");

		List<Vector3> cardsFilterPositions = page.FilterButtons.Select(b => b.transform.localPosition).ToList();
		float firstFilterLeft = FilterLeftEdge(page.FilterButtons[0]);
		Assert.AreEqual(CompendiumPage.ScopeFilterGroupGap, firstFilterLeft - metaRight, 0.0001f,
			"Filter capsules start ScopeFilterGroupGap after the 局外 tab.");
		CompendiumWorldButton lastFilter = page.FilterButtons[page.FilterButtons.Count - 1];
		Assert.LessOrEqual(FilterRightEdge(lastFilter), marginRight + 0.001f, "Filter row stays inside the right margin.");

		// Grid spans from marginLeft to ScrollBarX - GridScrollBarGap when unclamped (true at 16:9).
		float gridRight = page.ScrollBarX - CompendiumPage.GridScrollBarGap;
		float fillPitch = (gridRight - marginLeft - CompendiumCardView.CardWidth) / (CompendiumPage.Columns - 1);
		Assert.AreEqual(Mathf.Clamp(fillPitch, CompendiumPage.MinGridPitchX, CompendiumPage.MaxGridPitchX),
			page.PitchX, 0.001f);
		Assert.GreaterOrEqual(page.PitchX, CompendiumCardView.CardWidth);
		Assert.LessOrEqual(page.PitchX, CompendiumPage.MaxGridPitchX + 0.001f);
		if (fillPitch >= CompendiumPage.MinGridPitchX && fillPitch <= CompendiumPage.MaxGridPitchX)
		{
			AssertGridEdges(page, marginLeft, gridRight);
		}

		Vector3 cardTabPos = page.CardScopeButton.transform.localPosition;
		Vector3 metaTabPos = page.MetaScopeButton.transform.localPosition;
		float pitchXBefore = page.PitchX;
		float pitchYBefore = page.PitchY;
		float gridCenterXBefore = page.GridCenterX;
		float scrollBarXBefore = page.ScrollBarX;

		page.SelectScope(CompendiumScope.Meta);
		page.AdvanceRevealForTests(10000f);
		Assert.AreEqual(CompendiumScope.Meta, page.ActiveScope);
		Assert.IsTrue(page.CardScopeButton.gameObject.activeSelf && page.MetaScopeButton.gameObject.activeSelf);
		Assert.Less(Vector3.Distance(cardTabPos, page.CardScopeButton.transform.localPosition), 0.0001f);
		Assert.Less(Vector3.Distance(metaTabPos, page.MetaScopeButton.transform.localPosition), 0.0001f);
		Assert.AreEqual(normalViewportTop, page.ViewportTop, 0.0001f, "Switching scope must not shift viewport height.");
		Assert.AreEqual(pitchXBefore, page.PitchX, 0.0001f, "Grid horizontal pitch must not change on scope switch.");
		Assert.AreEqual(pitchYBefore, page.PitchY, 0.0001f);
		Assert.AreEqual(gridCenterXBefore, page.GridCenterX, 0.0001f);
		Assert.AreEqual(scrollBarXBefore, page.ScrollBarX, 0.0001f);
		Assert.IsTrue(page.FilterButtons.All(b => !b.gameObject.activeSelf), "Meta scope hides tag filter capsules only.");
		if (fillPitch >= CompendiumPage.MinGridPitchX && fillPitch <= CompendiumPage.MaxGridPitchX)
		{
			AssertGridEdges(page, marginLeft, gridRight);
		}

		page.SelectScope(CompendiumScope.Cards);
		Assert.AreEqual(CompendiumScope.Cards, page.ActiveScope);
		Assert.Less(Vector3.Distance(cardTabPos, page.CardScopeButton.transform.localPosition), 0.0001f);
		Assert.Less(Vector3.Distance(metaTabPos, page.MetaScopeButton.transform.localPosition), 0.0001f);
		Assert.AreEqual(normalViewportTop, page.ViewportTop, 0.0001f);
		Assert.AreEqual(cardsFilterPositions.Count, page.FilterButtons.Count);
		for (int i = 0; i < page.FilterButtons.Count; i++)
		{
			Assert.IsTrue(page.FilterButtons[i].gameObject.activeSelf);
			Assert.Less(Vector3.Distance(cardsFilterPositions[i], page.FilterButtons[i].transform.localPosition), 0.0001f);
		}

		// Self-pick with tag filters: tabs hidden, filters start flush at the left screen margin.
		List<CompendiumEntry> selfEntries = CompendiumCatalog.Build(_pool).Take(20).ToList();
		page.Close();
		Assert.IsTrue(page.OpenSelfPick(selfEntries, "自选", true, v => { }));
		Assert.IsTrue(page.IsSelfPickMode);
		Assert.IsFalse(page.CardScopeButton.gameObject.activeSelf);
		Assert.IsFalse(page.MetaScopeButton.gameObject.activeSelf);
		Assert.Less(Vector3.Distance(cardTabPos, page.CardScopeButton.transform.localPosition), 0.0001f);
		Assert.Less(Vector3.Distance(metaTabPos, page.MetaScopeButton.transform.localPosition), 0.0001f);
		Assert.Greater(page.FilterButtons.Count, 0);
		Assert.AreEqual(marginLeft, FilterLeftEdge(page.FilterButtons[0]), 0.0001f,
			"Self-pick tag filters start at the left screen margin, not after the hidden tabs.");
		Assert.IsTrue(page.FilterButtons.All(b => b.gameObject.activeSelf));
		AssertAllButtonsAccountedFor(page, includeSelfPickSelect: false);

		// Re-opening self-pick without filters must destroy every filter object (no orphan leak).
		page.Close();
		Assert.IsTrue(page.OpenSelfPick(selfEntries, "自选无筛选", false, v => { }));
		Assert.AreEqual(0, page.FilterButtons.Count);
		AssertAllButtonsAccountedFor(page, includeSelfPickSelect: false);

		// Restoring normal Open() exits self-pick mode and restores tabs, filters and viewport.
		page.Close();
		Assert.IsTrue(page.Open(_pool));
		Assert.IsFalse(page.IsSelfPickMode);
		Assert.IsTrue(page.CardScopeButton.gameObject.activeSelf && page.MetaScopeButton.gameObject.activeSelf);
		Assert.Less(Vector3.Distance(cardTabPos, page.CardScopeButton.transform.localPosition), 0.0001f);
		Assert.Less(Vector3.Distance(metaTabPos, page.MetaScopeButton.transform.localPosition), 0.0001f);
		Assert.AreEqual(normalViewportTop, page.ViewportTop, 0.0001f);
		Assert.Greater(page.FilterButtons.Count, 0);
		Assert.AreEqual(CompendiumPage.ScopeFilterGroupGap, FilterLeftEdge(page.FilterButtons[0]) - metaRight, 0.0001f);
		AssertAllButtonsAccountedFor(page, includeSelfPickSelect: false);
	}

	[Test]
	public void SelfPickFocus_PlacesSelectButtonFixedLeftOfCard_AcrossSourceColumns()
	{
		// Unlock a spread of multi-tag card entries so both source columns hold owned rows and
		// every target card carries real tooltip content.
		List<CompendiumEntry> richTagged = CompendiumCatalog.Build(_pool)
			.Where(e => e.Kind == CompendiumEntryKind.Card && e.Card != null
				&& e.Card.cardType != EnumStorage.CardType.Token
				&& e.Tags != null && e.Tags.Count >= 2)
			.Take(24).ToList();
		Assert.GreaterOrEqual(richTagged.Count, 6, "The pool must offer enough multi-tag card entries to fill both source columns.");
		foreach (CompendiumEntry entry in richTagged)
			MetaProgressStore.Current.owned.Add(entry.CardTypeID);

		CompendiumPage page = OpenViaPause();
		page.Close();
		List<CompendiumEntry> selfEntries = CompendiumCatalog.Build(_pool)
			.Where(e => e.Kind == CompendiumEntryKind.Card && e.IsUnlocked
				&& e.Tags != null && e.Tags.Count >= 2
				&& e.Card != null && e.Card.cardType != EnumStorage.CardType.Token)
			.Take(24).ToList();
		Assert.IsTrue(page.OpenSelfPick(selfEntries, "选择 1 张被动加入卡组", true, v => { }));
		Assert.IsTrue(page.IsSelfPickMode);
		AssertAllButtonsAccountedFor(page, includeSelfPickSelect: false);

		CompendiumCardView leftCard = page.Views.First(v => v.LayoutIndex == 0 && v.Entry.IsUnlocked);
		CompendiumCardView rightCard = page.Views.First(v => v.LayoutIndex == CompendiumPage.Columns - 1 && v.Entry.IsUnlocked);
		Assert.AreNotSame(leftCard, rightCard);
		Assert.IsTrue(leftCard.CanInteract && rightCard.CanInteract);

		page.HandlePrimaryClickAt(leftCard.transform.position);
		page.CompleteFocusTweensForTests();
		RefreshPinnedTooltipForTests();
		float leftDelta = AssertSelectButtonSitsLeftOfFocusedCard(page, leftCard);
		Assert.Less(leftDelta, 0f);

		// While the preview is open a primary click only cancels focus, so unfocus via API before
		// clicking the right-column card.
		page.UnfocusCard();
		page.CompleteFocusTweensForTests();
		Assert.IsFalse(page.SelfPickSelectButton.gameObject.activeInHierarchy,
			"Unfocusing must hide the self-pick confirm button.");

		page.HandlePrimaryClickAt(rightCard.transform.position);
		page.CompleteFocusTweensForTests();
		RefreshPinnedTooltipForTests();
		float rightDelta = AssertSelectButtonSitsLeftOfFocusedCard(page, rightCard);
		Assert.Less(rightDelta, 0f);
		Assert.AreEqual(leftDelta, rightDelta, 0.0001f,
			"The button offset from the focus center must be identical regardless of the source column.");

		page.UnfocusCard();
		page.CompleteFocusTweensForTests();
		Assert.IsFalse(page.SelfPickSelectButton.gameObject.activeInHierarchy,
			"Unfocusing again must hide the self-pick confirm button.");
	}

	// Runs one real tooltip refresh frame after the focus tween settles, mirroring what the
	// runtime Update loop does before the tooltip lands beside the focused card.
	private static void RefreshPinnedTooltipForTests()
	{
		CardTagTooltip tooltip = GetTooltipInstance();
		Assert.IsNotNull(tooltip, "Focusing an unlocked self-pick card must create the tooltip singleton.");
		Assert.IsTrue(IsTooltipPinned(), "The focused card must pin the tag tooltip.");
		MethodInfo update = typeof(CardTagTooltip).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.IsNotNull(update, "CardTagTooltip.Update must exist for the EditMode tooltip refresh.");
		update.Invoke(tooltip, null);
		Canvas.ForceUpdateCanvases();
	}

	private static Bounds ComputeFocusedCardFaceBounds(CardPhysObjScript phys)
	{
		Assert.IsNotNull(phys, "An unlocked focused card must expose its physical card object.");
		SpriteRenderer[] renderers = phys.GetComponentsInChildren<SpriteRenderer>(false);
		Bounds combined = new Bounds(phys.transform.position, Vector3.zero);
		bool found = false;
		for (int i = 0; i < renderers.Length; i++)
		{
			SpriteRenderer face = renderers[i];
			if (face == null || !face.enabled || face.sprite == null) continue;
			if (string.Equals(face.gameObject.name, "Shadow", System.StringComparison.OrdinalIgnoreCase)) continue;
			if (!found)
			{
				combined = face.bounds;
				found = true;
			}
			else
			{
				combined.Encapsulate(face.bounds);
			}
		}
		Assert.IsTrue(found && combined.size.sqrMagnitude > 0.0001f,
			"The focused card must expose at least one visible non-shadow sprite for overlap checks.");
		return combined;
	}

	private static float AssertSelectButtonSitsLeftOfFocusedCard(CompendiumPage page, CompendiumCardView card)
	{
		CompendiumWorldButton button = page.SelfPickSelectButton;
		Assert.IsNotNull(button, "Focusing an unlocked card in self-pick must show the 选择 button.");
		Assert.IsTrue(button.gameObject.activeInHierarchy);
		Assert.AreEqual("选择", button.LabelText);

		Vector3 focus = page.FocusTargetWorldPosition;
		Vector3 buttonPos = button.transform.position;
		Assert.Less(buttonPos.x, focus.x - 1f, "The 选择 button must sit left of the focused card.");
		Assert.Less(Mathf.Abs(buttonPos.y - focus.y), 0.001f, "The button must be vertically centered on the focus.");
		Assert.Less(buttonPos.z, focus.z, "The button must render in front of the focused card (the camera looks along +Z).");

		Camera camera = page.WorldCamera;
		Assert.IsNotNull(camera);
		Vector3 buttonScreen = camera.WorldToScreenPoint(buttonPos);
		Vector3 focusScreen = camera.WorldToScreenPoint(focus);
		Assert.Less(buttonScreen.x, focusScreen.x, "In screen space the button stays left of the focus center.");
		Assert.IsTrue(CardTagTooltip.TryGetPinnedPanelScreenCenter(out Vector2 tooltipScreen),
			"A focused multi-tag card must keep its pinned tooltip visible.");
		Assert.Less((buttonScreen.x - focusScreen.x) * (tooltipScreen.x - focusScreen.x), 0f,
			"The 选择 button and the pinned tooltip must sit on opposite sides of the focused card.");

		Bounds faceBounds = ComputeFocusedCardFaceBounds(card.Phys);
		float buttonHalfWidth = button.Width * Mathf.Abs(button.transform.lossyScale.x) * 0.5f;
		Assert.Less(buttonPos.x + buttonHalfWidth, faceBounds.min.x - 0.05f,
			"The button's right edge must clear the focused card's leftmost face sprite.");

		return buttonPos.x - focus.x;
	}

	private static float FilterLeftEdge(CompendiumWorldButton button)
	{
		return button.transform.localPosition.x - button.Width * button.transform.localScale.x * 0.5f;
	}

	private static float FilterRightEdge(CompendiumWorldButton button)
	{
		return button.transform.localPosition.x + button.Width * button.transform.localScale.x * 0.5f;
	}

	private static void AssertGridEdges(CompendiumPage page, float expectedLeft, float expectedRight)
	{
		List<CompendiumCardView> firstRow = page.Views
			.Where(v => v.gameObject.activeSelf && v.LayoutIndex >= 0 && v.LayoutIndex < CompendiumPage.Columns)
			.OrderBy(v => v.LayoutIndex).ToList();
		Assert.AreEqual(CompendiumPage.Columns, firstRow.Count);
		float leftEdge = page.transform.InverseTransformPoint(firstRow[0].transform.position).x -
			CompendiumCardView.CardWidth * 0.5f;
		float rightEdge = page.transform.InverseTransformPoint(firstRow[firstRow.Count - 1].transform.position).x +
			CompendiumCardView.CardWidth * 0.5f;
		Assert.AreEqual(expectedLeft, leftEdge, 0.02f, "Column 1 card left edge aligns with the left screen margin.");
		Assert.AreEqual(expectedRight, rightEdge, 0.02f, "Column 6 card right edge stops before the scrollbar.");
		Assert.Less(rightEdge, page.ScrollBarX);
		for (int i = 1; i < firstRow.Count; i++)
		{
			float prevRight = page.transform.InverseTransformPoint(firstRow[i - 1].transform.position).x +
				CompendiumCardView.CardWidth * 0.5f;
			float curLeft = page.transform.InverseTransformPoint(firstRow[i].transform.position).x -
				CompendiumCardView.CardWidth * 0.5f;
			Assert.Greater(curLeft, prevRight, "Grid columns never overlap horizontally.");
		}
	}

	private static void AssertAllButtonsAccountedFor(CompendiumPage page, bool includeSelfPickSelect)
	{
		var owned = new HashSet<CompendiumWorldButton> { page.BackButton, page.CardScopeButton, page.MetaScopeButton };
		foreach (CompendiumWorldButton b in page.FilterButtons) owned.Add(b);
		if (includeSelfPickSelect && page.SelfPickSelectButton != null) owned.Add(page.SelfPickSelectButton);
		List<CompendiumWorldButton> all = page.GetComponentsInChildren<CompendiumWorldButton>(true).ToList();
		Assert.AreEqual(owned.Count, all.Count, "No orphaned filter button GameObjects remain under the page.");
		Assert.IsTrue(all.All(owned.Contains));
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
