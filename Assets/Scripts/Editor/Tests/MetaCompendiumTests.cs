using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The 局外 compendium tab: fixed-unlock/upgrade naming through the single MetaCardDisplayName
/// helper (same-named rungs read "base LVn" by catalog order; a custom copy can only replace the
/// base part), the 23-entry meta catalog BuildMeta produces, and the meta-scope page switch that
/// keeps the flip-reveal queue scoped (a card flip must never consume a queued meta key and vice
/// versa). Real PauseMenu root, real card/button prefabs, real ShopPoolRef and MetaCardParent.
/// </summary>
public class MetaCompendiumTests
{
	private const string ShopPoolPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";
	private const string CardPrefabPath = "Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab";
	private const string ButtonPrefabPath = "Assets/Prefabs/ShopHud/RerollButton.prefab";
	private const string MetaCardPrefabPath = "Assets/Prefabs/UXPrototype/MetaCardParent.prefab";

	private DeckSO _pool;
	private PauseMenu _menu;
	private GameObject _shopGo;
	private GameObject _metaCardPrefab;
	private MetaConfigSO _cfg;
	private PhaseManager _phase;
	private ShopManager _previousShop;
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		GamePause.ResetForTests();
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_meta_compendium_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		MetaBonuses.ResetForTests();
		_cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		// A fresh instance carries the legacy default copy array; the naming asserts below pin the
		// catalog-fallback names, so the synthetic config must start copy-free.
		_cfg.fixedUnlockCopy = new MetaFixedUnlockCopy[0];
		_phase = new GameObject("MetaCompendiumTestsPhase").AddComponent<PhaseManager>();
		_phase.metaConfig = _cfg;
		_pool = AssetDatabase.LoadAssetAtPath<DeckSO>(ShopPoolPath);
		Assert.IsNotNull(_pool, "The real production shop pool asset is required.");
		GameObject cardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardPrefabPath);
		GameObject buttonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefabPath);
		_metaCardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MetaCardPrefabPath);
		Assert.IsNotNull(cardPrefab, "The compendium must use the authored shop card prefab.");
		Assert.IsNotNull(buttonPrefab, "The compendium must use the authored shop button prefab.");
		Assert.IsNotNull(_metaCardPrefab, "The compendium must use the authored meta card face prefab.");
		CompendiumPage.WorldCardPrefabOverrideForTests = cardPrefab;
		CompendiumPage.WorldButtonPrefabOverrideForTests = buttonPrefab;
		CompendiumPage.WorldMetaCardPrefabOverrideForTests = _metaCardPrefab;
		_previousShop = ShopManager.me;
		_shopGo = new GameObject("__MetaCompendiumTestsShop");
		var shop = _shopGo.AddComponent<ShopManager>();
		shop.shopPoolRef = _pool;
		ShopManager.me = shop;
		_menu = PauseMenu.EnsureCreated();
	}

	[TearDown]
	public void TearDown()
	{
		if (_menu != null) _menu.ReleaseSubscriptions();
		if (_menu != null) UnityEngine.Object.DestroyImmediate(_menu.gameObject);
		_menu = null;
		if (_shopGo != null) UnityEngine.Object.DestroyImmediate(_shopGo);
		_shopGo = null;
		if (_phase != null) UnityEngine.Object.DestroyImmediate(_phase.gameObject);
		_phase = null;
		if (_cfg != null) UnityEngine.Object.DestroyImmediate(_cfg);
		_cfg = null;
		CompendiumPage.WorldCardPrefabOverrideForTests = null;
		CompendiumPage.WorldButtonPrefabOverrideForTests = null;
		CompendiumPage.WorldMetaCardPrefabOverrideForTests = null;
		ShopManager.me = _previousShop;
		GamePause.ResetForTests();
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		MetaBonuses.ResetForTests();
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
	}

	[Test]
	public void FixedUnlockNames_SameNamedRungsGetLv_ByCatalogOrder()
	{
		var names = new Dictionary<string, string>();
		foreach (var def in MetaFixedUnlockCatalog.All)
			names[def.Id] = MetaCardDisplayName.FixedUnlockDisplayName(_cfg, def);

		Assert.AreEqual("洞察", names[MetaFixedUnlockCatalog.DirectedPackId]);
		Assert.AreEqual("灵视", names[MetaFixedUnlockCatalog.GoldPackId]);
		Assert.AreEqual("反悔", names[MetaFixedUnlockCatalog.SettleRerollId]);
		Assert.AreEqual("点化", names[MetaFixedUnlockCatalog.SelfPickUpgradeG7Id]);
		Assert.AreEqual("抉择", names[MetaFixedUnlockCatalog.RowWidthId]);
		Assert.AreEqual("老练", names[MetaFixedUnlockCatalog.XpGainId]);
		Assert.AreEqual("继续成长", names[MetaFixedUnlockCatalog.MetaPoolId]);

		Assert.AreEqual("永久扩容 LV1", names[MetaFixedUnlockCatalog.SlotG4Id]);
		Assert.AreEqual("永久扩容 LV2", names[MetaFixedUnlockCatalog.SlotG8Id]);
		Assert.AreEqual("界限提升 LV1", names[MetaFixedUnlockCatalog.CeilingG4Id]);
		Assert.AreEqual("界限提升 LV2", names[MetaFixedUnlockCatalog.CeilingG6Id]);
		Assert.AreEqual("界限提升 LV3", names[MetaFixedUnlockCatalog.CeilingG10Id]);
		Assert.AreEqual("界限提升 LV4", names[MetaFixedUnlockCatalog.CeilingG20Id]);
		Assert.AreEqual("夜长梦多 LV1", names[MetaFixedUnlockCatalog.RunShapeG4Id]);
		Assert.AreEqual("夜长梦多 LV2", names[MetaFixedUnlockCatalog.RunShapeG8Id]);
		Assert.AreEqual("自择 LV1", names[MetaFixedUnlockCatalog.SelfPickDeckG5Id]);
		Assert.AreEqual("自择 LV2", names[MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id]);
	}

	[Test]
	public void FixedUnlockNames_CustomCopyReplacesBaseOnly_LvSuffixSurvives()
	{
		_cfg.fixedUnlockCopy = new[]
		{
			new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.SlotG4Id, displayName = "史前扩容", effect = "" }
		};
		Assert.AreEqual("史前扩容 LV1", MetaCardDisplayName.FixedUnlockDisplayName(
			_cfg, MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.SlotG4Id)));

		// A unique-named card with a custom copy keeps its bare name - never a spurious LV suffix.
		_cfg.fixedUnlockCopy = new[]
		{
			new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.DirectedPackId, displayName = "透视", effect = "" }
		};
		Assert.AreEqual("透视", MetaCardDisplayName.FixedUnlockDisplayName(
			_cfg, MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.DirectedPackId)));
	}

	[Test]
	public void UpgradeNames_AppendCurrentLevel_CustomBaseWins()
	{
		Assert.AreEqual("更加老练 LV1", MetaCardDisplayName.UpgradeDisplayName(_cfg, "xp", 1));
		Assert.AreEqual("更加老练 LV2", MetaCardDisplayName.UpgradeDisplayName(_cfg, "xp", 2));
		Assert.AreEqual("更加老练 LV1", MetaCardDisplayName.UpgradeDisplayName(_cfg, "xp", 0),
			"Level 0 (no progress yet) floors to LV1 per the settle contract - never LV0 or bare.");
		for (int i = 0; i < _cfg.roster.Length; i++)
		{
			if (_cfg.roster[i] != null && _cfg.roster[i].id == "xp")
				_cfg.roster[i].displayName = "老练加强";
		}
		Assert.AreEqual("老练加强 LV2", MetaCardDisplayName.UpgradeDisplayName(_cfg, "xp", 2));
	}

	[Test]
	public void BuildMeta_ListsSeventeenFixedUnlocksThenSixRosterEntries_LockedByDefault()
	{
		var entries = CompendiumCatalog.BuildMeta(_cfg, MetaProgressStore.Current);
		Assert.AreEqual(23, entries.Count);

		for (int i = 0; i < 17; i++)
		{
			CompendiumEntry entry = entries[i];
			Assert.AreEqual(CompendiumEntryKind.FixedUnlock, entry.Kind);
			Assert.AreEqual(MetaFixedUnlockCatalog.All[i].Id, entry.MetaId, "fixed unlocks keep the catalog order");
			Assert.AreEqual("meta:" + MetaFixedUnlockCatalog.All[i].Id, entry.RevealKey);
			Assert.IsFalse(entry.IsUnlocked);
			Assert.IsTrue(string.IsNullOrEmpty(entry.DisplayName), "locked fixed unlocks show no name");
		}

		var rosterIds = _cfg.roster.Select(r => r.id).ToList();
		for (int i = 0; i < 6; i++)
		{
			CompendiumEntry entry = entries[17 + i];
			Assert.AreEqual(CompendiumEntryKind.RosterUpgrade, entry.Kind);
			Assert.AreEqual(rosterIds[i], entry.MetaId, "upgrade cards keep the roster order");
			Assert.AreEqual("upgrade:" + rosterIds[i], entry.RevealKey);
			Assert.IsFalse(entry.IsUnlocked);
			Assert.IsTrue(string.IsNullOrEmpty(entry.DisplayName), "locked upgrades show no name and no LV");
		}
	}

	[Test]
	public void BuildMeta_ReflectsFixedUnlocksAndLatestUpgradeTiers()
	{
		MetaProgress progress = MetaProgressStore.Current;
		progress.fixedUnlocks.Add(MetaFixedUnlockCatalog.SlotG4Id);
		progress.AddMetaTier("xp");
		progress.AddMetaTier("xp");

		var entries = CompendiumCatalog.BuildMeta(_cfg, progress);
		CompendiumEntry slot = entries.Single(e => e.MetaId == MetaFixedUnlockCatalog.SlotG4Id);
		Assert.IsTrue(slot.IsUnlocked);
		Assert.AreEqual("永久扩容 LV1", slot.DisplayName);

		CompendiumEntry xp = entries.Single(e => e.MetaId == "xp");
		Assert.IsTrue(xp.IsUnlocked);
		Assert.AreEqual(2, xp.MetaLevel);
		Assert.AreEqual("更加老练 LV2", xp.DisplayName);
		Assert.IsNotEmpty(xp.EffectText);
		Assert.AreEqual(2, entries.Count(e => e.IsUnlocked),
			"only the obtained fixed unlock and the tiered upgrade count as unlocked");
	}

	[Test]
	public void MetaScope_TabSwitch_RevealsOnlyItsScope_AndCounterCounts23()
	{
		CompendiumEntry rare = CompendiumCatalog.Build(_pool)
			.First(e => e.Rarity == EnumStorage.Rarity.Rare && !e.IsUnlocked);
		MetaProgressStore.Current.owned.Add(rare.CardTypeID);
		CompendiumUnlockNotice.MarkUnlocked(rare.CardTypeID);
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SlotG4Id);
		CompendiumUnlockNotice.MarkUnlocked("meta:" + MetaFixedUnlockCatalog.SlotG4Id);

		CompendiumPage page = OpenViaPause();
		Assert.AreEqual(CompendiumScope.Cards, page.ActiveScope);
		Assert.AreEqual(31, page.UnlockedCount);
		Assert.AreEqual(2, CompendiumUnlockNotice.PendingCount,
			"both keys stay queued until their own flips finish - none consumed at open");
		Assert.IsFalse(page.RevealIds.Contains("meta:" + MetaFixedUnlockCatalog.SlotG4Id),
			"the cards flip sequence only consumes card entries");

		for (int i = 0; i < 400 && page.AdvanceRevealForTests(250f); i++) { }
		Assert.IsFalse(page.IsRevealing);
		Assert.AreEqual(1, CompendiumUnlockNotice.PendingCount,
			"finishing the whole card flip must leave the queued meta key untouched");

		page.SelectScope(CompendiumScope.Meta);
		Assert.AreEqual(CompendiumScope.Meta, page.ActiveScope);
		Assert.AreEqual(23, page.MetaEntries.Count);
		Assert.AreEqual(23, VisibleViews(page).Count);
		Assert.AreEqual("已解锁 1 / 23", page.UnlockedCounterText.text);
		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual("meta:" + MetaFixedUnlockCatalog.SlotG4Id, page.RevealIds[0]);
		Assert.AreEqual("meta:" + MetaFixedUnlockCatalog.SlotG4Id, VisibleViews(page)
			.First(v => v.Entry.IsUnlocked).Entry.RevealKey);

		int faces = 0;
		foreach (CompendiumCardView view in VisibleViews(page))
			faces += view.GetComponentsInChildren<MetaCardFaceView>(true).Length;
		Assert.AreEqual(1, faces,
			"the unlocked fixed unlock shows its MetaCardFaceView; the 22 locked entries show no face");

		for (int i = 0; i < 400 && page.AdvanceRevealForTests(250f); i++) { }
		Assert.IsFalse(page.IsRevealing);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount, "the meta flip consumes exactly its own key");

		page.SelectScope(CompendiumScope.Cards);
		Assert.AreEqual(CompendiumScope.Cards, page.ActiveScope);
		Assert.AreEqual(113, VisibleViews(page).Count);
		Assert.AreEqual("已解锁 31 / 113", page.UnlockedCounterText.text);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount);
		Assert.Greater(page.FilterButtons.Count, 0);
		Assert.IsTrue(page.FilterButtons[0].gameObject.activeSelf,
			"the tag filter row is restored on the cards tab");
	}

	[Test]
	public void SelectScope_IsRejectedWhileSelfPickIsOpen()
	{
		var selfPickEntries = CompendiumCatalog.Build(_pool).Take(4).ToList();
		// OpenSelfPick is its own entry point (it requires the page to be closed), so it runs
		// directly here and must keep the page cards-only with no scope tabs at all.
		CompendiumPage page = _menu.CompendiumPage;
		Assert.IsTrue(page.OpenSelfPick(selfPickEntries, "自选", false, view => { }));
		Assert.AreEqual(CompendiumScope.Cards, page.ActiveScope);
		Assert.AreEqual(4, VisibleViews(page).Count, "self pick shows exactly the passed cards");
		Assert.AreEqual(0, page.FilterButtons.Count, "no tag filter row when showTagFilters is false");

		page.SelectScope(CompendiumScope.Meta);
		Assert.AreEqual(CompendiumScope.Cards, page.ActiveScope, "self pick rejects scope switches");
		Assert.AreEqual(4, VisibleViews(page).Count, "the rejected switch shows no meta entries");
		Assert.AreEqual("自选", page.UnlockedCounterText.text, "the self pick header survives the rejected switch");
	}

	[Test]
	public void MetaScope_UnlockedFacesKeepPrefabScale_AndMatchNormalCardWidthWithoutOverlap()
	{
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.All[0].Id);
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.All[1].Id);
		Vector3 prefabScale = _metaCardPrefab.transform.localScale;
		Assert.AreEqual(0.8f, prefabScale.x, 0.01f, "MetaCardParent is authored at 0.8 root scale.");

		CompendiumPage page = OpenViaPause();
		page.AdvanceRevealForTests(10000f);
		Vector3 cardTabBefore = page.CardScopeButton.transform.localPosition;
		Vector3 metaTabBefore = page.MetaScopeButton.transform.localPosition;
		float viewportTopBefore = page.ViewportTop;

		page.SelectScope(CompendiumScope.Meta);
		Assert.AreEqual(CompendiumScope.Meta, page.ActiveScope);
		Assert.IsFalse(page.IsRevealing, "Already-unlocked fixed unlocks without pending notice open face-up.");
		Assert.Less(Vector3.Distance(cardTabBefore, page.CardScopeButton.transform.localPosition), 0.0001f);
		Assert.Less(Vector3.Distance(metaTabBefore, page.MetaScopeButton.transform.localPosition), 0.0001f);
		Assert.IsTrue(page.CardScopeButton.gameObject.activeSelf && page.MetaScopeButton.gameObject.activeSelf);
		Assert.AreEqual(viewportTopBefore, page.ViewportTop, 0.0001f);

		List<CompendiumCardView> unlockedMeta = VisibleViews(page).Where(v => v.Entry.IsUnlocked).ToList();
		Assert.AreEqual(2, unlockedMeta.Count);
		float normalFaceWidth = page.Views
			.First(v => v.Entry.Kind == CompendiumEntryKind.Card && v.Entry.IsUnlocked && v.FaceRenderer != null)
			.FaceRenderer.bounds.size.x;
		foreach (CompendiumCardView view in unlockedMeta)
		{
			Assert.IsNotNull(view.VisualRoot);
			Assert.AreEqual("MetaVisual", view.VisualRoot.name);
			Assert.AreEqual(prefabScale.x, view.VisualRoot.localScale.x, 0.0001f);
			Assert.AreEqual(prefabScale.y, view.VisualRoot.localScale.y, 0.0001f);
			Assert.AreEqual(prefabScale.z, view.VisualRoot.localScale.z, 0.0001f);
			Assert.AreEqual(1f, view.FaceScaleX, 0.0001f);

			MetaCardFaceView faceView = view.GetComponentInChildren<MetaCardFaceView>(true);
			Assert.IsNotNull(faceView);
			Vector2 faceSize = faceView.MeasureFaceWorldSize();
			Assert.AreEqual(CompendiumCardView.CardWidth, faceSize.x, 0.02f);
			Assert.AreEqual(normalFaceWidth, faceSize.x, 0.02f,
				"Unlocked 局外 cards render at the same face width as unlocked 卡牌 cards.");

			view.CompleteReveal();
			Assert.AreEqual(prefabScale.x, view.VisualRoot.localScale.x, 0.0001f);
			Assert.AreEqual(1f, view.FaceScaleX, 0.0001f);
		}

		CompendiumCardView first = unlockedMeta[0];
		CompendiumCardView second = unlockedMeta[1];
		Assert.Less(first.transform.position.x, second.transform.position.x, "First two fixed unlocks occupy columns 1 and 2.");
		Vector2 firstSize = first.GetComponentInChildren<MetaCardFaceView>(true).MeasureFaceWorldSize();
		Vector2 secondSize = second.GetComponentInChildren<MetaCardFaceView>(true).MeasureFaceWorldSize();
		float firstRight = first.transform.position.x + firstSize.x * 0.5f;
		float secondLeft = second.transform.position.x - secondSize.x * 0.5f;
		Assert.GreaterOrEqual(secondLeft, firstRight - 0.001f, "Adjacent unlocked 局外 faces never overlap.");
	}

	[Test]
	public void MetaScope_PendingRevealSweep_PreservesRestScaleAndRestoresFullFaceWidth()
	{
		string firstId = MetaFixedUnlockCatalog.All[0].Id;
		string secondId = MetaFixedUnlockCatalog.All[1].Id;
		MetaProgressStore.Current.fixedUnlocks.Add(firstId);
		MetaProgressStore.Current.fixedUnlocks.Add(secondId);
		CompendiumUnlockNotice.MarkUnlocked("meta:" + firstId);
		CompendiumUnlockNotice.MarkUnlocked("meta:" + secondId);
		Vector3 prefabScale = _metaCardPrefab.transform.localScale;

		CompendiumPage page = OpenViaPause();
		Assert.AreEqual(CompendiumScope.Cards, page.ActiveScope);
		page.SelectScope(CompendiumScope.Meta);

		Assert.IsTrue(page.IsRevealing);
		Assert.AreEqual(2, page.RevealOrder.Count);
		CompendiumCardView view0 = page.RevealOrder[0];
		CompendiumCardView view1 = page.RevealOrder[1];
		Assert.AreEqual(0, view0.LayoutIndex);
		Assert.AreEqual(1, view1.LayoutIndex);
		foreach (CompendiumCardView view in new[] { view0, view1 })
		{
			Assert.AreEqual(0f, view.VisualRoot.localScale.x, 0.0001f, "Pending 局外 views start collapsed at scaleX 0.");
			Assert.AreEqual(prefabScale.y, view.VisualRoot.localScale.y, 0.0001f);
			Assert.AreEqual(prefabScale.z, view.VisualRoot.localScale.z, 0.0001f);
			Assert.AreEqual(0f, view.FaceScaleX, 0.0001f);
		}

		// First card StartMs = 520ms; at clock 595ms local = 75ms (first half holds collapsed at 0).
		page.AdvanceRevealForTests(595f);
		Assert.AreEqual(0f, view0.VisualRoot.localScale.x, 0.0001f);
		Assert.AreEqual(prefabScale.y, view0.VisualRoot.localScale.y, 0.0001f);

		// At clock 745ms local = 225ms (second half u = 0.5 -> scale factor u*u = 0.25).
		page.AdvanceRevealForTests(150f);
		float midX = view0.VisualRoot.localScale.x;
		Assert.Greater(midX, 0.05f);
		Assert.Less(midX, prefabScale.x);
		Assert.AreEqual(prefabScale.x * 0.25f, midX, 0.01f, "Sweep scales prefab rest x by u*u instead of absolute units.");
		Assert.AreEqual(prefabScale.y, view0.VisualRoot.localScale.y, 0.0001f);
		Assert.AreEqual(prefabScale.z, view0.VisualRoot.localScale.z, 0.0001f);
		Assert.AreEqual(0.25f, view0.FaceScaleX, 0.01f);

		// Direct SetRevealScaleX writes must also scale relative to rest x/y/z.
		view1.SetRevealScaleX(0.5f);
		Assert.AreEqual(prefabScale.x * 0.5f, view1.VisualRoot.localScale.x, 0.0001f);
		Assert.AreEqual(prefabScale.y, view1.VisualRoot.localScale.y, 0.0001f);
		Assert.AreEqual(prefabScale.z, view1.VisualRoot.localScale.z, 0.0001f);

		for (int i = 0; i < 400 && page.AdvanceRevealForTests(250f); i++) { }
		Assert.IsFalse(page.IsRevealing);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount);

		foreach (CompendiumCardView view in new[] { view0, view1 })
		{
			Assert.IsTrue(view.CanInteract);
			Assert.AreEqual(1f, view.FaceScaleX, 0.0001f);
			Assert.AreEqual(prefabScale.x, view.VisualRoot.localScale.x, 0.0001f);
			Assert.AreEqual(prefabScale.y, view.VisualRoot.localScale.y, 0.0001f);
			Assert.AreEqual(prefabScale.z, view.VisualRoot.localScale.z, 0.0001f);
			Vector2 faceSize = view.GetComponentInChildren<MetaCardFaceView>(true).MeasureFaceWorldSize();
			Assert.AreEqual(CompendiumCardView.CardWidth, faceSize.x, 0.02f);
		}

		float firstLeft = view0.transform.position.x - CompendiumCardView.CardWidth * 0.5f;
		float firstRight = view0.transform.position.x + CompendiumCardView.CardWidth * 0.5f;
		float secondLeft = view1.transform.position.x - CompendiumCardView.CardWidth * 0.5f;
		Assert.AreEqual(-page.HalfWidth + CompendiumPage.ScreenMargin, firstLeft, 0.02f,
			"Revealed 局外 first card left edge aligns with row-2 tabs.");
		Assert.GreaterOrEqual(secondLeft, firstRight - 0.001f, "Revealed 局外 neighbors do not overlap.");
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
}
