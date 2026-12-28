using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// EditMode tests for the shelf persistent empty-slot frames (plan-shop-shelf-empty-slot-frames-2026-12-21):
/// frames follow the board count and survive purchases so the Shop panel trio never shrinks
/// or hides within a visit; remaining cards keep their fixed slots (shopSlotIndex) while only
/// the purchase list index (shopItemIndex, the BuyFunc contract) renumbers; the deck band
/// rows follow the slot count; the settle gate still hides the trio even with frames present;
/// live Inspector tuning moves cards by slot index and moves the frames with them.
/// Hover/enlarged NotifySlotMoved behavior is not simulated here (cursor state); it is covered
/// by the plan's Play acceptance list.
/// </summary>
public class ShopShelfSlotFramesTests : HeadlessCombatTestFixture
{
	private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

	private ShopUXManager _ux;
	private DeckSO _board;
	private GameObject _cardPrefab;

	[SetUp]
	public void ShelfSetup()
	{
		GameObject framePrefab = CreateGameObject("ShelfFramePrefab");
		framePrefab.AddComponent<CardPhysObjScript>();

		_cardPrefab = CreateGameObject("ShelfCardPrefab");
		_cardPrefab.AddComponent<CardScript>();
		_cardPrefab.AddComponent<CardPhysObjScript>();

		GameObject shopGo = CreateGameObject("ShopManagerStub");
		ShopManager shopManager = shopGo.AddComponent<ShopManager>();
		ShopManager.me = shopManager;

		GameObject uxGo = CreateGameObject("ShopUXManagerStub");
		_ux = uxGo.AddComponent<ShopUXManager>();
		_ux.emptyCardSpacePrefab = framePrefab;
		_ux.physicalCardPrefab = _cardPrefab;
		_ux.spawnParent = CreateGameObject("SpawnParent").transform;
		_ux.shopItemStartPos = CreateGameObject("ShopItemStart").transform;
		_ux.physCardSize = new Vector3(0.8f, 0.8f, 0.8f);
		_ux.shopItemPos = new Vector3(0f, 2.2f, 0f);
		_ux.objPerRow = 3;
		_ux.xOffset = 2.9f;
		_ux.yOffset = 4.5f;
		_ux.playerDeckPos = new Vector3(0f, -2.5f, 0f);
		_ux.emptySlotZOffset = 0.1f;
		_ux.emptySlotSpawnDuration = 0.35f;
		_ux.emptySlotSpawnStagger = 0.04f;

		_board = CreateScriptableObject<DeckSO>();
		_board.deck = new List<GameObject>();
		for (int i = 0; i < 4; i++)
		{
			_board.deck.Add(_cardPrefab);
		}
		_ux.shopItems = _board;
	}

	[TearDown]
	public void ShelfTeardown()
	{
		ShopManager.me = null;
	}

	[Test]
	public void FramesFollowBoardCount_OnEntrySpawn()
	{
		_ux.InstantiateShopPhysCards();
		Assert.AreEqual(4, _ux.SpawnedShopCards.Count,
			"production path must have spawned the cards the frames mirror; a silent spawn failure would pass vacuously");
		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "4-card board spawns 4 shelf frames");

		for (int i = 0; i < _ux.SpawnedShopSlotCount; i++)
		{
			CardPhysObjScript frame = _ux.SpawnedShopSlots[i].GetComponent<CardPhysObjScript>();
			Assert.IsNotNull(frame, "frame " + i + " keeps CardPhysObjScript");
			Assert.AreEqual(ExpectedShelfSlot(i) + new Vector3(0f, 0f, _ux.emptySlotZOffset), frame.TargetPosition,
				"frame " + i + " sits on its grid slot behind the card plane");
			Assert.AreEqual(_ux.physCardSize, frame.TargetScale,
				"frame " + i + " uses the full card-face scale, not the utility panel scale");
			Assert.Greater(frame.TargetPosition.z, 0f, "frame " + i + " sits behind the shelf cards (card plane z = 0)");
			Assert.Less(frame.TargetPosition.z, 0.5f, "frame " + i + " sits in front of the panel plane (PanelZ = 0.5)");
		}
	}

	[Test]
	public void BuyMiddleCard_KeepsFramesAndCardSlots_NoReflow()
	{
		_ux.InstantiateShopPhysCards();
		var beforeCardPositions = new List<Vector3>();
		foreach (GameObject card in _ux.SpawnedShopCards)
		{
			beforeCardPositions.Add(card.GetComponent<CardPhysObjScript>().TargetPosition);
		}
		Bounds before = ShelfPanelBounds();

		_ux.OnCardPurchased(1);

		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "frames survive a purchase");
		Assert.AreEqual(3, _ux.SpawnedShopCards.Count, "the bought card left the shelf list");
		int[] expectedSlots = { 0, 2, 3 };
		int[] expectedListIndex = { 0, 1, 2 };
		for (int i = 0; i < _ux.SpawnedShopCards.Count; i++)
		{
			CardPhysObjScript phys = _ux.SpawnedShopCards[i].GetComponent<CardPhysObjScript>();
			Assert.AreEqual(expectedSlots[i], phys.shopSlotIndex, "card " + i + " keeps its fixed slot");
			Assert.AreEqual(expectedListIndex[i], phys.shopItemIndex,
				"card " + i + " renumbers its list index — the BuyFunc contract (plans §2.3)");
			int originalIndex = i < 1 ? i : i + 1; // list index → original board index (bought = 1)
			Assert.AreEqual(beforeCardPositions[originalIndex], phys.TargetPosition,
				"card " + i + " did not move: purchases leave the remaining cards in place");
		}
		Assert.AreEqual(before.size, ShelfPanelBounds().size, "panel content bounds unchanged by the purchase");
		Assert.AreEqual(before.center, ShelfPanelBounds().center, "panel content center unchanged by the purchase");
	}

	[Test]
	public void BuyAllCards_FramesKeepShelfTrioAlive_AndSettleGateStillHides()
	{
		_ux.InstantiateShopPhysCards();
		GameObject root = CreateGameObject("TestShopSectionPanels");
		ShopSectionPanels panels = root.AddComponent<ShopSectionPanels>();
		CreateShelfTrioParts(root.transform, panels, out SpriteRenderer panel, out TextMeshPro header, out PhysButton reroll);

		while (_ux.SpawnedShopCards.Count > 0)
		{
			_ux.OnCardPurchased(0);
		}

		Assert.AreEqual(0, _ux.SpawnedShopCards.Count, "shelf must be drained for this test to mean anything");
		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "all frames survive the drained shelf");
		Assert.Greater(ShelfPanelBounds().size.sqrMagnitude, 0.0001f, "frames alone keep the content bounds non-zero");

		panels.SetShelfVisible(true);
		InvokeFitPanel(panels, panel, header);
		Assert.IsTrue(panel.gameObject.activeSelf, "panel stays active on a frame-only shelf");
		Assert.IsTrue(header.gameObject.activeSelf, "header stays active on a frame-only shelf");
		Assert.IsTrue(reroll.gameObject.activeSelf, "reroll stays active on a frame-only shelf");

		// Settle gate: suppression must win even though the bounds are non-zero.
		panels.SetShelfVisible(false);
		InvokeFitPanel(panels, panel, header);
		Assert.IsFalse(panel.gameObject.activeSelf, "settle suppression hides the panel despite non-zero frame bounds");
		Assert.IsFalse(header.gameObject.activeSelf, "settle suppression hides the header despite non-zero frame bounds");
		Assert.IsFalse(reroll.gameObject.activeSelf, "settle suppression hides the reroll despite non-zero frame bounds");

		panels.SetShelfVisible(true);
		InvokeFitPanel(panels, panel, header);
		Assert.IsTrue(panel.gameObject.activeSelf, "shelf trio returns once settle releases its hold");
	}

	[Test]
	public void RerollCountChange_RebuildsFramesAndBandRows()
	{
		_ux.InstantiateShopPhysCards();
		Assert.AreEqual(4, _ux.SpawnedShopSlotCount);
		Assert.AreEqual(_ux.playerDeckPos.y - _ux.yOffset, InvokeCurrentDeckPos().y, 0.0001f,
			"4 slots = two rows: band pushed down one pitch");

		// Reroll simulation without the coroutine (StartCoroutine needs play mode): destroy the
		// old board with DestroyImmediate (edit-mode-safe) and hand the production respawn path
		// fake-null list entries — the runtime destroy-then-clear sequence leaves the same
		// fake-null state, and RebuildShelfSlots' clear loop must skip them.
		KillBoardForRerollSimulation();
		_board.deck.RemoveAt(3);
		InvokeSpawnShopCardsInternal();

		Assert.AreEqual(3, _ux.SpawnedShopCards.Count, "reroll dealt a 3-card board");
		Assert.AreEqual(3, _ux.SpawnedShopSlotCount, "frames rebuild to the new board count");
		for (int i = 0; i < _ux.SpawnedShopSlotCount; i++)
		{
			Assert.AreEqual(ExpectedShelfSlot(i) + new Vector3(0f, 0f, _ux.emptySlotZOffset),
				_ux.SpawnedShopSlots[i].GetComponent<CardPhysObjScript>().TargetPosition, "frame " + i + " re-seats on slot " + i);
		}
		Assert.AreEqual(_ux.playerDeckPos.y, InvokeCurrentDeckPos().y, 0.0001f,
			"3 slots = single row: band back up");

		// Reverse direction: a reroll back to a 4-card board restores the wrapped band.
		KillBoardForRerollSimulation();
		_board.deck.Add(_cardPrefab);
		InvokeSpawnShopCardsInternal();

		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "frames rebuild back up to 4");
		Assert.AreEqual(_ux.playerDeckPos.y - _ux.yOffset, InvokeCurrentDeckPos().y, 0.0001f,
			"4 slots = two rows again");
	}

	[Test]
	public void DeckBandRowsFollowSlotCountNotRemainingCards()
	{
		_ux.InstantiateShopPhysCards();
		Vector3 before = InvokeCurrentDeckPos();

		_ux.OnCardPurchased(0);

		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "frames held the wrapped rows");
		Assert.AreEqual(3, _ux.SpawnedShopCards.Count, "one card bought");
		Assert.AreEqual(before.y, InvokeCurrentDeckPos().y, 0.0001f,
			"band stays down while frames hold the wrapped rows; it must not lift on remaining-card count");
	}

	[Test]
	public void LiveRelayoutPositionsCardsBySlotIndex_AndFramesFollow()
	{
		_ux.InstantiateShopPhysCards();
		_ux.OnCardPurchased(1);

		_ux.shopItemPos = new Vector3(5f, 7f, 0f);
		_ux.RelayoutAll();

		int[] expectedSlots = { 0, 2, 3 };
		for (int i = 0; i < _ux.SpawnedShopCards.Count; i++)
		{
			CardPhysObjScript phys = _ux.SpawnedShopCards[i].GetComponent<CardPhysObjScript>();
			Assert.AreEqual(ExpectedShelfSlot(expectedSlots[i]), phys.TargetPosition,
				"card " + i + " follows its SLOT index under live tuning, not its list index");
		}
		for (int i = 0; i < _ux.SpawnedShopSlotCount; i++)
		{
			CardPhysObjScript frame = _ux.SpawnedShopSlots[i].GetComponent<CardPhysObjScript>();
			Assert.AreEqual(ExpectedShelfSlot(i) + new Vector3(0f, 0f, _ux.emptySlotZOffset), frame.TargetPosition,
				"frame " + i + " follows live tuning with the cards");
		}
	}

	private Vector3 ExpectedShelfSlot(int slotIndex)
	{
		int row = slotIndex / _ux.objPerRow;
		int col = slotIndex % _ux.objPerRow;
		return _ux.shopItemPos + new Vector3((col - 1) * _ux.xOffset, -row * _ux.yOffset, 0f);
	}

	private Bounds ShelfPanelBounds()
	{
		var centers = new List<Vector3>();
		foreach (GameObject card in _ux.SpawnedShopCards)
		{
			centers.Add(card.GetComponent<CardPhysObjScript>().TargetPosition);
		}
		foreach (GameObject frame in _ux.SpawnedShopSlots)
		{
			centers.Add(frame.GetComponent<CardPhysObjScript>().TargetPosition);
		}
		float scale = _ux.physCardSize.x;
		return ShopSectionPanels.ComputeContentBounds(centers,
			ShopSectionPanels.FaceHalfWidthFactor * scale,
			ShopSectionPanels.FaceAboveHalfHeightFactor * scale,
			ShopSectionPanels.FaceBelowHalfHeightFactor * scale);
	}

	/// <summary>Destroys the live board edit-mode-safely and leaves the production lists in the
	/// post-clear state the reroll coroutine produces (cards: empty list; frames: fake-null
	/// entries the production clear loop must skip).</summary>
	private void KillBoardForRerollSimulation()
	{
		foreach (GameObject card in new List<GameObject>(_ux.SpawnedShopCards))
		{
			if (card != null) Object.DestroyImmediate(card);
		}
		typeof(ShopUXManager).GetField("_spawnedShopCards", Hidden).SetValue(_ux, new List<GameObject>());
		foreach (GameObject frame in new List<GameObject>(_ux.SpawnedShopSlots))
		{
			if (frame != null) Object.DestroyImmediate(frame);
		}
	}

	private Vector3 InvokeCurrentDeckPos()
	{
		MethodInfo method = typeof(ShopUXManager).GetMethod("CurrentDeckPos", Hidden);
		Assert.IsNotNull(method, "CurrentDeckPos must exist for the band-row assertions");
		return (Vector3)method.Invoke(_ux, null);
	}

	private void InvokeSpawnShopCardsInternal()
	{
		MethodInfo method = typeof(ShopUXManager).GetMethod("SpawnShopCardsInternal", Hidden);
		Assert.IsNotNull(method, "SpawnShopCardsInternal must exist for the reroll respawn assertions");
		method.Invoke(_ux, null);
	}

	private static void CreateShelfTrioParts(Transform root, ShopSectionPanels panels, out SpriteRenderer panel, out TextMeshPro header, out PhysButton reroll)
	{
		var panelObj = new GameObject("PanelShop");
		panelObj.transform.SetParent(root, false);
		panel = panelObj.AddComponent<SpriteRenderer>();
		var headerObj = new GameObject("HeaderShop");
		headerObj.transform.SetParent(root, false);
		header = headerObj.AddComponent<TextMeshPro>();
		var rerollObj = new GameObject("Reroll");
		rerollObj.transform.SetParent(root, false);
		reroll = rerollObj.AddComponent<PhysButton>();
		typeof(ShopSectionPanels).GetField("_shopPanel", Hidden).SetValue(panels, panel);
		typeof(ShopSectionPanels).GetField("_shopHeader", Hidden).SetValue(panels, header);
		typeof(ShopSectionPanels).GetField("_rerollButton", Hidden).SetValue(panels, reroll);
	}

	private static void InvokeFitPanel(ShopSectionPanels panels, SpriteRenderer panel, TextMeshPro header)
	{
		MethodInfo fit = typeof(ShopSectionPanels).GetMethod("FitPanel", Hidden);
		Assert.IsNotNull(fit);
		// MethodInfo.Invoke does not fill optional parameters: pass counterAllowed when present.
		object[] args = fit.GetParameters().Length >= 10
			? new object[] { panel, header, null, null, new List<Vector3> { Vector3.zero, new Vector3(2.9f, 2.2f, 0f) }, 1.4f, 2.0f, 2.5f, true, true }
			: new object[] { panel, header, null, null, new List<Vector3> { Vector3.zero, new Vector3(2.9f, 2.2f, 0f) }, 1.4f, 2.0f, 2.5f, true };
		fit.Invoke(panels, args);
	}
}
