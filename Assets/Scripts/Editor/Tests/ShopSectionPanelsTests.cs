using NUnit.Framework;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;

/// <summary>
/// EditMode tests for the pure helpers of ShopSectionPanels (shop page panels port,
/// plans/plan-shop-panels-port-2026-09-18.md Task 4): content-bounds math, the
/// zero-padded deck slot counter format, and the deck-SO-backed occupied-slot count
/// feeding that counter (VISUAL-FIX 2026-09-21).
/// </summary>
public class ShopSectionPanelsTests
{
	private readonly System.Collections.Generic.List<Object> _cleanup = new System.Collections.Generic.List<Object>();
	private ShopManager _previousShopManager;
	private ShopUXManager _previousShopUX;

	[SetUp]
	public void SetUp()
	{
		_previousShopManager = ShopManager.me;
		_previousShopUX = ShopUXManager.Instance;
		// CardScript.OnEnable touches CardIDRetriever.Me (same rig as DuplicateSlotCountTests)
		var idObj = new GameObject("TestCardIDRetriever");
		_cleanup.Add(idObj);
		DefaultNamespace.Managers.CardIDRetriever.Me =
			idObj.AddComponent<DefaultNamespace.Managers.CardIDRetriever>();
	}

	[TearDown]
	public void TearDown()
	{
		DefaultNamespace.Managers.CardIDRetriever.Me = null;
		ShopManager.me = _previousShopManager;
		ShopUXManager.Instance = _previousShopUX;
		foreach (var obj in _cleanup)
		{
			if (obj != null)
			{
				Object.DestroyImmediate(obj);
			}
		}
		_cleanup.Clear();
	}

	[Test]
	public void ComputeContentBounds_SingleCenter_ExpandsByGivenHalfExtents()
	{
		var centers = new System.Collections.Generic.List<Vector3> { new Vector3(1f, 2f, 0f) };
		Bounds b = ShopSectionPanels.ComputeContentBounds(centers, 1.4f, 2.0f, 2.5f);
		// Assert the edges, which is what FitPanel consumes. The extents are deliberately
		// asymmetric (2.0 above / 2.5 below, the extra below being the price-button
		// allowance), so b.center sits 0.25 BELOW the input center — asserting center
		// == input center only holds for symmetric extents and is not the contract.
		Assert.AreEqual(1f - 1.4f, b.min.x, 0.001f);
		Assert.AreEqual(1f + 1.4f, b.max.x, 0.001f);
		Assert.AreEqual(2f - 2.5f, b.min.y, 0.001f);
		Assert.AreEqual(2f + 2.0f, b.max.y, 0.001f);
		Assert.AreEqual(2.8f, b.size.x, 0.001f);
		Assert.AreEqual(4.5f, b.size.y, 0.001f);
	}

	[Test]
	public void ComputeContentBounds_MultiRow_UsesExtremes()
	{
		var centers = new System.Collections.Generic.List<Vector3>
		{
			new Vector3(-3.2f, 0f, 0f), new Vector3(3.2f, 0f, 0f), new Vector3(0f, -4.5f, 0f)
		};
		Bounds b = ShopSectionPanels.ComputeContentBounds(centers, 1.4f, 2.0f, 2.5f);
		Assert.AreEqual(-3.2f - 1.4f, b.min.x, 0.001f);
		Assert.AreEqual(3.2f + 1.4f, b.max.x, 0.001f);
		Assert.AreEqual(0f + 2.0f, b.max.y, 0.001f);
		Assert.AreEqual(-4.5f - 2.5f, b.min.y, 0.001f);
	}

	[Test]
	public void ComputeContentBounds_EmptyList_ReturnsZeroBounds()
	{
		var centers = new System.Collections.Generic.List<Vector3>();
		Bounds b = ShopSectionPanels.ComputeContentBounds(centers, 1.4f, 2.0f, 2.5f);
		Assert.AreEqual(Vector3.zero, b.center);
		Assert.AreEqual(Vector3.zero, b.size);
	}

	[Test]
	public void FormatCounterParts_PadToTwoDigits()
	{
		Assert.AreEqual("03/", ShopSectionPanels.FormatCounterUsed(3));
		Assert.AreEqual("05", ShopSectionPanels.FormatCounterTotal(5));
		Assert.AreEqual("12/", ShopSectionPanels.FormatCounterUsed(12));
		Assert.AreEqual("12", ShopSectionPanels.FormatCounterTotal(12));
	}

	// VISUAL-FIX(2026-09-21): the counter's used term must come from the deck SO. The old
	// formula subtracted the spawned empty slots (one recessed frame per grid slot = deckSize
	// of them), which pinned the display to 00/NN; a helper test keeps that regression class
	// (a visual slot list standing in for the deck's own numbers) from coming back.
	[Test]
	public void CountUsedSlots_CountsSlotOccupyingCardsOnly()
	{
		var deck = CreateDeck(CreateCard("imp"), CreateCard("hex"), CreateCard("charm", occupiesDeckSlot: false));
		Assert.AreEqual(2, ShopSectionPanels.CountUsedSlots(deck, false));
	}

	[Test]
	public void CountUsedSlots_DuplicateShareRule_CountsOneSlotPerTypeID()
	{
		var deck = CreateDeck(CreateCard("imp"), CreateCard("imp"), CreateCard("hex"));
		Assert.AreEqual(3, ShopSectionPanels.CountUsedSlots(deck, false));
		Assert.AreEqual(2, ShopSectionPanels.CountUsedSlots(deck, true));
	}

	[Test]
	public void CountUsedSlots_EmptyOrNullDeck_IsZero()
	{
		Assert.AreEqual(0, ShopSectionPanels.CountUsedSlots(CreateDeck(), false));
		Assert.AreEqual(0, ShopSectionPanels.CountUsedSlots(null, false));
	}

	[Test]
	public void FormatCounterParts_WithCountedSlots_ReadsOccupancyOverCapacity()
	{
		var deck = CreateDeck(CreateCard("imp"));
		Assert.AreEqual("01/", ShopSectionPanels.FormatCounterUsed(ShopSectionPanels.CountUsedSlots(deck, false)));
		Assert.AreEqual("03", ShopSectionPanels.FormatCounterTotal(3));
	}

	[Test]
	public void FitPanel_ShelfSuppressionPersistsAcrossRefits_AndClearsOnRestore()
	{
		var root = new GameObject("TestShopSectionPanels");
		_cleanup.Add(root);
		var panels = root.AddComponent<ShopSectionPanels>();
		CreateShopShelfParts(root.transform, panels, out SpriteRenderer panel, out TextMeshPro header, out PhysButton reroll);
		panels.SetShelfVisible(false);

		// Simulate the stale shelf targets left behind by shop entry: FitPanel used to re-show
		// all three shelf objects from their mere presence during a later settle refit.
		InvokeFitPanel(panels, panel, header);
		Assert.IsFalse(panel.gameObject.activeSelf, "shelf panel must stay hidden while settle owns the visit");
		Assert.IsFalse(header.gameObject.activeSelf, "shelf header must stay hidden while settle owns the visit");
		Assert.IsFalse(reroll.gameObject.activeSelf, "reroll button must stay hidden while settle owns the visit");

		panels.SetShelfVisible(true);
		Assert.IsTrue(panel.gameObject.activeSelf, "shelf panel must return once settle releases its hold");
		Assert.IsTrue(header.gameObject.activeSelf, "shelf header must return once settle releases its hold");
		Assert.IsTrue(reroll.gameObject.activeSelf, "reroll button must return once settle releases its hold");
	}

	[Test]
	public void ShouldShowUpgradeCounter_HidesAtOneOrLess_ShowsAtTwoOrMore()
	{
		// Resolved by name so this test still compiles and fails on the pre-fix assembly.
		MethodInfo rule = typeof(ShopSectionPanels).GetMethod(
			"ShouldShowUpgradeCounter", BindingFlags.Public | BindingFlags.Static);
		Assert.IsNotNull(rule, "ShopSectionPanels.ShouldShowUpgradeCounter(int) must exist");
		Assert.AreEqual(typeof(bool), rule.ReturnType);

		Assert.IsFalse((bool)rule.Invoke(null, new object[] { 0 }), "no cap (null/zero) hides N/M");
		Assert.IsFalse((bool)rule.Invoke(null, new object[] { 1 }), "a single slot is self-explained by its frame");
		Assert.IsTrue((bool)rule.Invoke(null, new object[] { 2 }), "two slots show N/M");
		Assert.IsTrue((bool)rule.Invoke(null, new object[] { 14 }), "large caps show N/M");
	}

	[Test]
	public void FitPanel_UpgradeCounterSuppressionPersistsAcrossRefits_AndClearsOnRestore()
	{
		var root = new GameObject("TestUpgradesPanel");
		_cleanup.Add(root);
		var panels = root.AddComponent<ShopSectionPanels>();
		CreateUpgradesParts(root.transform, panels,
			out SpriteRenderer panel, out TextMeshPro header, out TextMeshPro counterUsed, out TextMeshPro counterTotal);

		// One-slot panel with the four-character header: counter suppressed on every refit,
		// panel and header stay visible.
		InvokeFitUpgradesPanel(panels, panel, header, counterUsed, counterTotal, counterAllowed: false);
		InvokeFitUpgradesPanel(panels, panel, header, counterUsed, counterTotal, counterAllowed: false);
		Assert.IsTrue(panel.gameObject.activeSelf, "single-slot Upgrades panel stays visible");
		Assert.IsTrue(header.gameObject.activeSelf, "Upgrades header stays visible");
		Assert.IsFalse(counterUsed.gameObject.activeSelf, "counter used label stays hidden on repeated refits at 1 slot");
		Assert.IsFalse(counterTotal.gameObject.activeSelf, "counter total label stays hidden on repeated refits at 1 slot");

		InvokeFitUpgradesPanel(panels, panel, header, counterUsed, counterTotal, counterAllowed: true);
		Assert.IsTrue(counterUsed.gameObject.activeSelf, "counter used label returns once allowed");
		Assert.IsTrue(counterTotal.gameObject.activeSelf, "counter total label returns once allowed");

		// Visibility suppression must NOT depend on the panel fitting wider centers:
		// suppression is owned by the rule caller, not by a minimum-width expansion.
		InvokeFitUpgradesPanel(panels, panel, header, counterUsed, counterTotal, counterAllowed: false,
			centers: new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(2.9f, 0f, 0f) });
		Assert.IsFalse(counterUsed.gameObject.activeSelf, "wider content must not re-show a suppressed counter");
	}

	[Test]
	public void RefreshLayout_UpgradeCounter_TracksUpgradeCapAndRefreshesTextOnRestore()
	{
		const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
		var shopGo = new GameObject("TestShopManagerForUpgradeCounter");
		_cleanup.Add(shopGo);
		var shop = shopGo.AddComponent<ShopManager>();
		ShopManager.me = shop;
		var upgradeCap = ScriptableObject.CreateInstance<IntSO>();
		_cleanup.Add(upgradeCap);
		shop.upgradeCap = upgradeCap;
		shop.playerDeckRef = CreateDeck();

		var uxGo = new GameObject("TestShopUXManagerForUpgradeCounter");
		_cleanup.Add(uxGo);
		var ux = uxGo.AddComponent<ShopUXManager>();
		ShopUXManager.Instance = ux;
		var frame0 = new GameObject("UtilityFrame0");
		_cleanup.Add(frame0);
		frame0.transform.position = new Vector3(2f, -0.2f, 0f);
		var frames = new List<GameObject> { frame0 };
		typeof(ShopUXManager).GetField("_spawnedUtilitySlots", flags).SetValue(ux, frames);

		var root = new GameObject("TestSectionPanelsForUpgradeCounter");
		_cleanup.Add(root);
		var panels = root.AddComponent<ShopSectionPanels>();
		CreateUpgradesParts(root.transform, panels,
			out SpriteRenderer panel, out TextMeshPro header, out TextMeshPro counterUsed, out TextMeshPro counterTotal);
		// ApplySharedStyle touches all three headers on every RefreshLayout.
		typeof(ShopSectionPanels).GetField("_shopHeader", flags).SetValue(panels, CreateChildLabel(root.transform, "HeaderShop"));
		typeof(ShopSectionPanels).GetField("_deckHeader", flags).SetValue(panels, CreateChildLabel(root.transform, "HeaderDeck"));
		typeof(ShopSectionPanels).GetField("_shopPanel", flags).SetValue(panels, CreateChildPanel(root.transform, "PanelShop"));
		typeof(ShopSectionPanels).GetField("_deckPanel", flags).SetValue(panels, CreateChildPanel(root.transform, "PanelDeck"));

		upgradeCap.value = 1;
		panels.RefreshLayout();
		Assert.IsTrue(panel.gameObject.activeSelf, "one-slot Upgrades panel must still render");
		Assert.IsTrue(header.gameObject.activeSelf, "four-character Upgrades header must render at cap 1");
		Assert.IsFalse(counterUsed.gameObject.activeSelf, "N/M used label must not overlap the header at cap 1");
		Assert.IsFalse(counterTotal.gameObject.activeSelf, "N/M total label must not overlap the header at cap 1");

		// Buying the meter card (or baseline growth) raises upgradeCap to 2 and calls
		// RefreshLayout before RefreshIfActive — RefreshLayout alone must show counters
		// with fresh text, never stale text from the hidden state.
		upgradeCap.value = 2;
		var frame1 = new GameObject("UtilityFrame1");
		_cleanup.Add(frame1);
		frame1.transform.position = new Vector3(4.9f, -0.2f, 0f);
		frames.Add(frame1);
		panels.RefreshLayout();
		Assert.IsTrue(counterUsed.gameObject.activeSelf, "counter returns as soon as cap reaches 2 on RefreshLayout");
		Assert.IsTrue(counterTotal.gameObject.activeSelf, "counter total returns as soon as cap reaches 2");
		Assert.AreEqual("00/02", counterUsed.text + counterTotal.text, "counter text refreshed on the same RefreshLayout that unhides it");

		upgradeCap.value = 1;
		panels.RefreshLayout();
		Assert.IsFalse(counterUsed.gameObject.activeSelf, "dropping back to cap 1 hides the counter again (state not sticky)");
		Assert.IsFalse(counterTotal.gameObject.activeSelf, "dropping back to cap 1 hides the total label too");
	}

	private static TextMeshPro CreateChildLabel(Transform root, string name)
	{
		var go = new GameObject(name);
		go.transform.SetParent(root, false);
		return go.AddComponent<TextMeshPro>();
	}

	private static SpriteRenderer CreateChildPanel(Transform root, string name)
	{
		var go = new GameObject(name);
		go.transform.SetParent(root, false);
		return go.AddComponent<SpriteRenderer>();
	}

	private static void CreateUpgradesParts(Transform root, ShopSectionPanels panels,
		out SpriteRenderer panel, out TextMeshPro header, out TextMeshPro counterUsed, out TextMeshPro counterTotal)
	{
		const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
		panel = CreateChildPanel(root, "PanelUpgrades");
		header = CreateChildLabel(root, "HeaderUpgrades");
		counterUsed = CreateChildLabel(root, "UpgradeCounterUsed");
		counterTotal = CreateChildLabel(root, "UpgradeCounterTotal");
		typeof(ShopSectionPanels).GetField("_upgradesPanel", flags).SetValue(panels, panel);
		typeof(ShopSectionPanels).GetField("_upgradesHeader", flags).SetValue(panels, header);
		typeof(ShopSectionPanels).GetField("_upgradeCounterUsed", flags).SetValue(panels, counterUsed);
		typeof(ShopSectionPanels).GetField("_upgradeCounterTotal", flags).SetValue(panels, counterTotal);
	}

	private static void InvokeFitUpgradesPanel(ShopSectionPanels panels, SpriteRenderer panel, TextMeshPro header,
		TextMeshPro counterUsed, TextMeshPro counterTotal, bool counterAllowed, List<Vector3> centers = null)
	{
		MethodInfo fit = typeof(ShopSectionPanels).GetMethod("FitPanel", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(fit);
		// Pre-fix FitPanel has 9 parameters and shows the counter unconditionally; post-fix
		// appends counterAllowed as the 10th parameter. Handling both lets the red run
		// execute the production method and fail on the visibility assertion.
		object[] args = fit.GetParameters().Length >= 10
			? new object[] { panel, header, counterUsed, counterTotal, centers ?? new List<Vector3> { Vector3.zero }, 1.4f, 2.0f, 2.5f, false, counterAllowed }
			: new object[] { panel, header, counterUsed, counterTotal, centers ?? new List<Vector3> { Vector3.zero }, 1.4f, 2.0f, 2.5f, false };
		fit.Invoke(panels, args);
	}

	private static void CreateShopShelfParts(Transform root, ShopSectionPanels panels, out SpriteRenderer panel, out TextMeshPro header, out PhysButton reroll)
	{
		const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
		var panelObj = new GameObject("PanelShop");
		panelObj.transform.SetParent(root, false);
		panel = panelObj.AddComponent<SpriteRenderer>();
		var headerObj = new GameObject("HeaderShop");
		headerObj.transform.SetParent(root, false);
		header = headerObj.AddComponent<TextMeshPro>();
		var rerollObj = new GameObject("Reroll");
		rerollObj.transform.SetParent(root, false);
		reroll = rerollObj.AddComponent<PhysButton>();
		typeof(ShopSectionPanels).GetField("_shopPanel", flags).SetValue(panels, panel);
		typeof(ShopSectionPanels).GetField("_shopHeader", flags).SetValue(panels, header);
		typeof(ShopSectionPanels).GetField("_rerollButton", flags).SetValue(panels, reroll);
	}

	private static void InvokeFitPanel(ShopSectionPanels panels, SpriteRenderer panel, TextMeshPro header)
	{
		MethodInfo fit = typeof(ShopSectionPanels).GetMethod("FitPanel", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(fit);
		object[] args = fit.GetParameters().Length >= 10
			? new object[] { panel, header, null, null, new List<Vector3> { Vector3.zero }, 1.4f, 2.0f, 2.5f, true, true }
			: new object[] { panel, header, null, null, new List<Vector3> { Vector3.zero }, 1.4f, 2.0f, 2.5f, true };
		fit.Invoke(panels, args);
	}

	private GameObject CreateCard(string cardTypeID, bool occupiesDeckSlot = true)
	{
		var go = new GameObject("TestCard");
		var cardScript = go.AddComponent<CardScript>();
		cardScript.cardTypeID = cardTypeID;
		cardScript.occupiesDeckSlot = occupiesDeckSlot;
		_cleanup.Add(go);
		return go;
	}

	private DeckSO CreateDeck(params GameObject[] cards)
	{
		var deck = ScriptableObject.CreateInstance<DeckSO>();
		deck.deck = new System.Collections.Generic.List<GameObject>(cards);
		_cleanup.Add(deck);
		return deck;
	}
}
