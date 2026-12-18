using System.Collections.Generic;
using System.Linq;
using DefaultNamespace.Managers;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// EditMode coverage for the snapshot, filtering, bounded preview, and unlock reveal. The real
/// PauseMenu runtime root and real ShopPoolRef asset are used so the entry path is covered too.
/// </summary>
public class CompendiumTests
{
	private const string ShopPoolPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";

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
	public void PauseEntry_OpensCompendiumAndShowsSixColumnStates()
	{
		CompendiumPage page = null;
		_menu.Open();
		Assert.IsFalse(_menu.IsCompendiumOpen);
		Assert.IsFalse(_menu.CompendiumPage.IsOpen);

		_menu.CompendiumButton.button.onClick.Invoke();
		page = _menu.CompendiumPage;

		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsTrue(_menu.IsCompendiumOpen);
		Assert.IsTrue(page.gameObject.activeSelf);
		CanvasGroup mainGroup = _menu.OverlayRect.Find("MainPanel").GetComponent<CanvasGroup>();
		Assert.IsFalse(mainGroup.gameObject.activeSelf);
		Assert.AreEqual(CompendiumPage.Columns, 6);
		Assert.AreEqual(113, page.TotalCount);
		Assert.AreEqual(32, page.UnlockedCount);
		Assert.AreEqual("图鉴", page.TitleText.text);
		Assert.AreEqual("已解锁 32 / 113", page.UnlockedCounterText.text);
		Assert.AreEqual("返回", page.BackButton.label.text);
		Assert.IsFalse(page.IsRevealing);

		CollectionAssert.AreEqual(ExpectedFilterLabels, page.FilterButtons.Select(b => b.label.text).ToArray());
		Assert.AreEqual(12, page.FilterTags.Count);
		Assert.AreEqual(EnumStorage.Tag.None, page.ActiveTag);
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, page.FilterButtons[0].face.color);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, page.FilterButtons[1].face.color);

		Assert.AreEqual(113, VisibleViews(page).Count);
		List<CompendiumCardView> unlocked = page.Views.Where(v => v.Entry.IsUnlocked).ToList();
		List<CompendiumCardView> locked = page.Views.Where(v => !v.Entry.IsUnlocked).ToList();
		Assert.AreEqual(32, unlocked.Count);
		Assert.AreEqual(81, locked.Count);
		Assert.IsTrue(unlocked.All(v => v.IsFrontVisible && !v.IsBackVisible && v.CanInteract));
		Assert.IsTrue(unlocked.All(v => v.DescriptionText != null && v.NameText != null && v.DescriptionText.text.StartsWith("> ")));
		Assert.IsTrue(unlocked.All(v => (v.AttackText != null) == v.Entry.ShowAttack),
			"Attack is printed only for entries whose face template shows it.");
		Assert.IsTrue(unlocked.Any(v => v.AttackText != null));
		Assert.IsTrue(unlocked.Any(v => v.AttackText == null));
		Assert.IsTrue(locked.All(v => !v.IsFrontVisible && !v.IsBackVisible && !v.CanInteract));
		Assert.IsTrue(locked.All(v => v.NameText == null && v.DescriptionText == null && v.AttackText == null),
			"A locked well must not leak name, description, or attack.");
		Assert.IsTrue(locked.All(v => v.RarityText.text == v.Entry.RarityStars));
		Assert.IsTrue(locked.All(v => v.Entry.Description.Length > 0), "Snapshot text exists for other consumers but is not rendered locked.");

		RectTransform r0 = page.Views[0].Rect;
		Assert.AreEqual(new Vector2(12f, -12f), r0.anchoredPosition);
		Assert.AreEqual(new Vector2(CompendiumPage.CellWidth, CompendiumPage.CellHeight), r0.rect.size);
		Assert.AreEqual(new Vector2(12f + CompendiumPage.CellWidth + 12f, -12f), page.Views[1].Rect.anchoredPosition);
		Assert.AreEqual(-12f, page.Views[5].Rect.anchoredPosition.y, "The sixth card completes the first row.");
		Assert.AreEqual(new Vector2(12f, -(CompendiumPage.CellHeight + 12f + 12f)), page.Views[6].Rect.anchoredPosition);

		page.BackButton.button.onClick.Invoke();
		Assert.IsFalse(page.IsOpen);
		Assert.IsFalse(_menu.IsCompendiumOpen);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsTrue(mainGroup.gameObject.activeSelf);
		Assert.AreEqual(1f, mainGroup.alpha, 0.0001f);
		Assert.IsTrue(mainGroup.blocksRaycasts);

		_menu.HandleBack();
		Assert.IsFalse(GamePause.IsOpen);
		Assert.IsFalse(_menu.OverlayRect.gameObject.activeSelf);
	}

	[Test]
	public void Filters_UseOneTagAtATimeIncludeLockedCardsAndResetScroll()
	{
		CompendiumPage page = OpenViaPause();
		Assert.AreEqual(1f, page.ScrollRect.verticalNormalizedPosition, 0.001f);

		page.ScrollRect.verticalNormalizedPosition = 0f;
		page.FilterButtons[1].button.onClick.Invoke();
		Assert.AreEqual(EnumStorage.Tag.Revive, page.ActiveTag);
		Assert.AreEqual(26, VisibleViews(page).Count);
		Assert.AreEqual(1f, page.ScrollRect.verticalNormalizedPosition, 0.001f);
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, page.FilterButtons[1].face.color);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, page.FilterButtons[0].face.color);
		Assert.IsTrue(VisibleViews(page).All(v => v.Entry.HasTag(EnumStorage.Tag.Revive)));
		Assert.IsTrue(VisibleViews(page).Any(v => !v.Entry.IsUnlocked), "Filters include locked entries too.");

		List<CompendiumCardView> row = VisibleViews(page);
		for (int i = 0; i < 6; i++)
			Assert.AreEqual(-12f, row[i].Rect.anchoredPosition.y, 0.01f, "The first six filtered cards form one row.");
		Assert.AreEqual(-(12f + CompendiumPage.CellHeight + 12f), row[6].Rect.anchoredPosition.y, 0.01f);
		Assert.AreEqual(row[0].Rect.anchoredPosition.x, row[6].Rect.anchoredPosition.x, 0.01f);

		for (int i = 1; i < page.FilterTags.Count; i++)
		{
			EnumStorage.Tag tag = page.FilterTags[i];
			page.SelectFilter(tag);
			List<CompendiumCardView> visible = VisibleViews(page);
			Assert.AreEqual(ExpectedTagCounts[tag], visible.Count, "Visible count for " + tag);
			Assert.IsTrue(visible.All(v => v.Entry.HasTag(tag)));
			Assert.AreEqual(GameColorPalette.ResultChartInkColor, page.FilterButtons[i].face.color);
			// A single-row filter leaves no scroll range, so ScrollRect reports 0 for the
			// fully-fitting content; the invariant is "back to the top" = top-anchored content.
			Assert.AreEqual(0f, page.ContentRect.anchoredPosition.y, 0.01f, "Filter switch must land back at the top of the list.");
		}

		page.SelectFilter(EnumStorage.Tag.None);
		Assert.AreEqual(113, VisibleViews(page).Count);
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, page.FilterButtons[0].face.color);
		Assert.AreEqual(1f, page.ScrollRect.verticalNormalizedPosition, 0.001f);
	}

	[Test]
	public void Preview_IsOnlyForUnlockedCardsAndPauseBackStackHandlesItFirst()
	{
		CompendiumPage page = OpenViaPause();
		CompendiumCardView locked = page.Views.First(v => !v.Entry.IsUnlocked);
		locked.TriggerClick();
		Assert.IsFalse(page.IsPreviewOpen, "A locked well is not interactive.");
		Assert.AreEqual(0, page.transform.Find("PreviewOverlay/PreviewCardHost").childCount);

		CompendiumCardView unlocked = page.Views.First(v => v.Entry.IsUnlocked);
		unlocked.TriggerClick();
		Assert.IsTrue(page.IsPreviewOpen);
		Assert.IsNotNull(page.PreviewCard);
		Assert.AreSame(unlocked.Entry, page.PreviewCard.Entry);
		Assert.IsTrue(page.PreviewCard.IsFrontVisible && page.PreviewCard.CanInteract);
		Assert.AreEqual(434f, page.PreviewCard.Rect.sizeDelta.x, 0.01f);
		Assert.AreEqual(434f * CompendiumCardView.CardAspect, page.PreviewCard.Rect.sizeDelta.y, 0.01f);
		Assert.AreSame(page.transform, page.PreviewCard.transform.parent.parent.parent);

		page.PreviewCard.TriggerClick();
		Assert.IsFalse(page.IsPreviewOpen);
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
		Assert.Less(page.ScrollRect.verticalNormalizedPosition, 0.99f, "A fresh Rare is scrolled away from the top into view.");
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
		Assert.AreEqual(1f, card.Rect.localScale.y, 0.001f);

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
		Assert.AreEqual(1f, page.ScrollRect.verticalNormalizedPosition, 0.001f);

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
			Vector2 previous = page.RevealOrder[i - 1].Rect.anchoredPosition;
			Vector2 current = page.RevealOrder[i].Rect.anchoredPosition;
			if (!Mathf.Approximately(previous.y, current.y))
				Assert.Less(previous.y, current.y, "Lower rows reveal before upper rows.");
			else
				Assert.Less(previous.x, current.x, "Same-row reveals go left to right.");
		}

		page.AdvanceRevealForTests(740f);
		Assert.AreEqual(2, page.RevealOrder.Count(v => !v.IsBackOnly),
			"The forty-millisecond stagger leaves the first two at their faces and the last two still face-down.");

		page.FilterButtons[1].button.onClick.Invoke();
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
