using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for VISUAL-FIX(2027-01-02) (RC-20270102-shop-slot-frame-hover-visibility, plan A):
/// the EmptyCardSpace frame (LockedWell + LockedShadow) belongs to empty slots only. Occupied
/// shelf / deck / utility slots keep the frame root, CardPhysObjScript, TargetPosition and the
/// slot list entries (panel sizing and counters depend on them) and only disable the two chrome
/// renderers; slots become visible again once vacated. Hover lift itself is cursor-driven and
/// covered by the RC's Play eye-check list.
/// </summary>
public class ShopSlotFrameVisibilityTests : HeadlessCombatTestFixture
{
	private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
	private const string WellPath = "EmptyCardSpace/LockedWell";
	private const string ShadowPath = "EmptyCardSpace/LockedShadow";

	private ShopUXManager _ux;
	private ShopManager _shop;
	private GameObject _framePrefab;
	private GameObject _cardPrefab;
	private GameObject _utilityCardPrefab;
	private DeckSO _board;
	private DeckSO _playerDeck;
	private IntSO _deckSize;
	private IntSO _upgradeCap;

	[SetUp]
	public void VisibilitySetup()
	{
		ShopSelfPickService.ClearForTests();

		_framePrefab = BuildFramePrefab();

		_cardPrefab = CreateGameObject("SlotFrameCardPrefab");
		CardScript cardScript = _cardPrefab.AddComponent<CardScript>();
		cardScript.cardTypeID = "FRAME_TEST_CARD";
		_cardPrefab.AddComponent<CardPhysObjScript>();

		_utilityCardPrefab = CreateGameObject("SlotFrameUtilityCardPrefab");
		CardScript utilityScript = _utilityCardPrefab.AddComponent<CardScript>();
		utilityScript.cardTypeID = "FRAME_TEST_UTILITY";
		utilityScript.occupiesDeckSlot = false;
		_utilityCardPrefab.AddComponent<CardPhysObjScript>();

		_deckSize = CreateScriptableObject<IntSO>();
		_deckSize.value = 4;
		_upgradeCap = CreateScriptableObject<IntSO>();
		_upgradeCap.value = 3;

		GameObject shopGo = CreateGameObject("ShopManagerStub");
		_shop = shopGo.AddComponent<ShopManager>();
		ShopManager.me = _shop;
		_shop.deckSize = _deckSize;
		_shop.upgradeCap = _upgradeCap;

		GameObject uxGo = CreateGameObject("ShopUXManagerStub");
		_ux = uxGo.AddComponent<ShopUXManager>();
		_ux.emptyCardSpacePrefab = _framePrefab;
		_ux.physicalCardPrefab = _cardPrefab;
		_ux.spawnParent = CreateGameObject("SpawnParent").transform;
		_ux.shopItemStartPos = CreateGameObject("ShopItemStart").transform;
		_ux.playerDeckStartPos = CreateGameObject("PlayerDeckStart").transform;
		_ux.physCardSize = new Vector3(0.8f, 0.8f, 0.8f);
		_ux.shopItemPos = new Vector3(0f, 2.2f, 0f);
		_ux.objPerRow = 3;
		_ux.xOffset = 2.9f;
		_ux.yOffset = 4.5f;
		_ux.playerDeckPos = new Vector3(0f, -2.5f, 0f);
		_ux.utilityPanelPos = new Vector3(2.9f, -0.2f, 0f);
		_ux.utilityPanelColumns = 3;
		_ux.utilityPanelXOffset = 2.9f;
		_ux.utilityPanelYOffset = 4.5f;
		_ux.utilityPanelCardScale = 1f;
		_ux.utilityPanelMaxSlots = 9;
		_ux.emptySlotZOffset = 0.1f;
		_ux.emptySlotSpawnDuration = 0.35f;
		_ux.emptySlotSpawnStagger = 0.04f;

		_board = CreateScriptableObject<DeckSO>();
		_board.deck = new List<GameObject> { _cardPrefab, _cardPrefab, _cardPrefab, _cardPrefab };
		_ux.shopItems = _board;

		_playerDeck = CreateScriptableObject<DeckSO>();
		_playerDeck.deck = new List<GameObject>();
		_ux.playerDeck = _playerDeck;
	}

	[TearDown]
	public void VisibilityTeardown()
	{
		ShopManager.me = null;
		ShopSelfPickService.ClearForTests();
	}

	[Test]
	public void ShelfEntry_HidesOccupiedChrome_KeepsFrameRootGeometryAndBounds()
	{
		_ux.InstantiateShopPhysCards();

		Assert.AreEqual(4, _ux.SpawnedShopCards.Count, "production spawn must be live or the assertions would pass vacuously");
		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "every shelf slot keeps its frame object");
		for (int i = 0; i < _ux.SpawnedShopSlotCount; i++)
		{
			GameObject frame = _ux.SpawnedShopSlots[i];
			Assert.IsTrue(frame.activeSelf, "frame root " + i + " stays active (only the chrome renders are hidden)");
			CardPhysObjScript framePhys = frame.GetComponent<CardPhysObjScript>();
			Assert.IsNotNull(framePhys, "frame " + i + " keeps CardPhysObjScript");
			Assert.AreEqual(ExpectedShelfSlot(i) + new Vector3(0f, 0f, _ux.emptySlotZOffset), framePhys.TargetPosition,
				"frame " + i + " keeps its TargetPosition — ShopSectionPanels sizes the shop panel from it");
			Assert.AreEqual(_ux.physCardSize, framePhys.TargetScale, "frame " + i + " keeps its authored scale");
			AssertChrome(frame, false, "occupied shelf slot " + i);
		}

		// Acceptance 1: panel content bounds are identical to the bounds of the full slot grid.
		var centers = new List<Vector3>();
		for (int i = 0; i < _ux.SpawnedShopSlotCount; i++)
		{
			centers.Add(_ux.SpawnedShopSlots[i].GetComponent<CardPhysObjScript>().TargetPosition);
		}
		Bounds expected = ComputePanelBounds(centers);
		var actualCenters = new List<Vector3>();
		foreach (GameObject frame in _ux.SpawnedShopSlots)
		{
			actualCenters.Add(frame.GetComponent<CardPhysObjScript>().TargetPosition);
		}
		foreach (GameObject card in _ux.SpawnedShopCards)
		{
			actualCenters.Add(card.GetComponent<CardPhysObjScript>().TargetPosition);
		}
		Bounds actual = ComputePanelBounds(actualCenters);
		Assert.AreEqual(expected.size, actual.size, "hiding the chrome must not change the Shop panel bounds");
		Assert.AreEqual(expected.center, actual.center, "hiding the chrome must not move the Shop panel bounds");
	}

	[Test]
	public void ShelfHoverLift_LeavesRecessChromeDisabled()
	{
		_ux.InstantiateShopPhysCards();
		Assert.AreEqual(4, _ux.SpawnedShopCards.Count, "shelf cards must exist for the lift simulation");

		// Simulate the hover lift moving the card face away from its slot: the recess under it stays hidden.
		GameObject lifted = _ux.SpawnedShopCards[1];
		Vector3 beforeTarget = lifted.GetComponent<CardPhysObjScript>().TargetPosition;
		lifted.transform.position += new Vector3(0f, 0.35f, 0f);

		AssertChrome(_ux.SpawnedShopSlots[1], false, "slot under the lifted card");
		Assert.AreEqual(beforeTarget, lifted.GetComponent<CardPhysObjScript>().TargetPosition,
			"the fix only hides chrome; it does not move cards or touch hover targets");
	}

	[Test]
	public void ShelfBuyCard_RevealsOnlyTheVacatedSlotFrame()
	{
		_ux.InstantiateShopPhysCards();
		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "four frames spawn with the four-card board");

		_ux.OnCardPurchased(1);

		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "frames survive the purchase");
		Assert.AreEqual(3, _ux.SpawnedShopCards.Count, "the bought card left the shelf");
		AssertChrome(_ux.SpawnedShopSlots[0], false, "slot 0 still holds a card");
		AssertChrome(_ux.SpawnedShopSlots[1], true, "bought slot 1 shows the empty recess again");
		AssertChrome(_ux.SpawnedShopSlots[2], false, "slot 2 still holds a card");
		AssertChrome(_ux.SpawnedShopSlots[3], false, "slot 3 still holds a card");
		Assert.IsTrue(_ux.SpawnedShopSlots[1].activeSelf, "the revealed frame stays a live, active slot object");

		while (_ux.SpawnedShopCards.Count > 0)
		{
			_ux.OnCardPurchased(0);
		}
		Assert.AreEqual(0, _ux.SpawnedShopCards.Count, "shelf drained for the all-empty assertion");
		for (int i = 0; i < _ux.SpawnedShopSlotCount; i++)
		{
			AssertChrome(_ux.SpawnedShopSlots[i], true, "empty shelf slot " + i);
		}
	}

	[Test]
	public void ShelfReroll_RebuiltFramesHideOccupiedChrome()
	{
		_ux.InstantiateShopPhysCards();
		Assert.AreEqual(4, _ux.SpawnedShopSlotCount, "initial board spawned");

		KillBoardForRerollSimulation();
		_board.deck.RemoveAt(3);
		InvokeSpawnShopCardsInternal();

		Assert.AreEqual(3, _ux.SpawnedShopCards.Count, "reroll dealt a 3-card board");
		Assert.AreEqual(3, _ux.SpawnedShopSlotCount, "frames rebuild to the new board count");
		for (int i = 0; i < _ux.SpawnedShopSlotCount; i++)
		{
			AssertChrome(_ux.SpawnedShopSlots[i], false, "rebuilt slot " + i + " holds a card");
		}
	}

	[Test]
	public void DeckAndUtilityEntry_HidesOccupiedChrome_ShowsEmptyFrames()
	{
		_playerDeck.deck = new List<GameObject> { _cardPrefab, _cardPrefab, _utilityCardPrefab };
		_ux.InstantiatePlayerDeckPhysCards();

		Assert.AreEqual(2, _ux.SpawnedPlayerCards.Count, "two occupying deck cards spawned");
		Assert.AreEqual(1, _ux.SpawnedUtilityCards.Count, "one utility card spawned");
		Assert.AreEqual(4, _ux.SpawnedEmptySlots.Count, "deck frames cover the full deckSize");
		Assert.AreEqual(3, _ux.SpawnedUtilitySlots.Count, "utility frames cover min(upgradeCap, maxSlots)");
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1 }, deckSlotCount: 4, utilitySlots: new[] { 0 }, utilitySlotCount: 3);

		// Production shop entry relayouts the deck band after the spawn; the occupancy must hold there too.
		_ux.RelayoutAll();
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1 }, deckSlotCount: 4, utilitySlots: new[] { 0 }, utilitySlotCount: 3);
	}

	[Test]
	public void DeckBuyCard_HidesNewSlotFrame_AndRevealsBoughtShelfSlot()
	{
		_board.deck = new List<GameObject> { _cardPrefab };
		_playerDeck.deck = new List<GameObject> { _cardPrefab };
		_ux.InstantiatePlayerDeckPhysCards();
		_ux.InstantiateShopPhysCards();
		Assert.AreEqual(1, _ux.SpawnedShopCards.Count, "one-card board spawned");
		Assert.AreEqual(1, _ux.SpawnedPlayerCards.Count, "one deck card spawned");
		AssertDeckUtilityChrome(deckSlots: new[] { 0 }, deckSlotCount: 4, utilitySlots: new int[0], utilitySlotCount: 3);
		AssertChrome(_ux.SpawnedShopSlots[0], false, "shelf slot 0 holds a card");

		_ux.OnCardPurchased(0);

		Assert.AreEqual(2, _ux.SpawnedPlayerCards.Count, "the bought card joined the player deck");
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1 }, deckSlotCount: 4, utilitySlots: new int[0], utilitySlotCount: 3);
		AssertChrome(_ux.SpawnedShopSlots[0], true, "the bought shelf slot shows its empty recess again");
	}

	[Test]
	public void DeckSellCard_RevealsTheVacatedSlotFrame()
	{
		_playerDeck.deck = new List<GameObject> { _cardPrefab, _cardPrefab, _cardPrefab };
		_ux.InstantiatePlayerDeckPhysCards();
		Assert.AreEqual(3, _ux.SpawnedPlayerCards.Count, "three deck cards spawned");
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1, 2 }, deckSlotCount: 4, utilitySlots: new int[0], utilitySlotCount: 3);

		GameObject sold = _ux.SpawnedPlayerCards[1];
		_ux.OnCardSold(sold, 1);

		Assert.AreEqual(2, _ux.SpawnedPlayerCards.Count, "the sold card left the deck list");
		// Remaining cards re-slot to 0 and 1; slot 2 (the vacated one) shows the recess again.
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1 }, deckSlotCount: 4, utilitySlots: new int[0], utilitySlotCount: 3);
	}

	[Test]
	public void DeckAndUtilityGrowth_NewFramesFollowOccupancy_AndStayEmpty()
	{
		_playerDeck.deck = new List<GameObject> { _cardPrefab, _cardPrefab, _utilityCardPrefab };
		_ux.InstantiatePlayerDeckPhysCards();
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1 }, deckSlotCount: 4, utilitySlots: new[] { 0 }, utilitySlotCount: 3);

		_deckSize.value = 6;
		_ux.SpawnAdditionalEmptySpaces();
		Assert.AreEqual(6, _ux.SpawnedEmptySlots.Count, "deckSize growth tops up two frames");
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1 }, deckSlotCount: 6, utilitySlots: new[] { 0 }, utilitySlotCount: 3);

		_upgradeCap.value = 5;
		_ux.SpawnAdditionalUtilitySlots();
		Assert.AreEqual(5, _ux.SpawnedUtilitySlots.Count, "upgradeCap growth tops up two utility frames");
		AssertDeckUtilityChrome(deckSlots: new[] { 0, 1 }, deckSlotCount: 6, utilitySlots: new[] { 0 }, utilitySlotCount: 5);
	}

	[Test]
	public void SelfPickPendingSlotZero_FrameStaysVisible_AndCardsStartAtSlotOne()
	{
		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[]
		{
			MetaFixedUnlockCatalog.SelfPickDeckG5Id,
			MetaFixedUnlockCatalog.SelfPickUpgradeG7Id
		}));
		Assert.IsTrue(ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck), "pending deck pick must be active for this test");
		Assert.IsTrue(ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Upgrade), "pending upgrade pick must be active for this test");

		_playerDeck.deck = new List<GameObject> { _cardPrefab, _cardPrefab, _utilityCardPrefab };
		_ux.InstantiatePlayerDeckPhysCards();
		// Production shop entry runs the deck-band relayout right after the spawn; that relayout is
		// where the pending slot 0 reservation moves real cards to slots 1..N.
		_ux.RelayoutAll();

		Assert.AreEqual(2, _ux.SpawnedPlayerCards.Count, "two occupying deck cards spawned");
		Assert.AreEqual(1, _ux.SpawnedUtilityCards.Count, "one utility card spawned");
		// Deck: pending slot 0 is empty (visible), cards take 1 and 2, slots 3 stays empty.
		AssertDeckUtilityChrome(deckSlots: new[] { 1, 2 }, deckSlotCount: 4, utilitySlots: new[] { 1 }, utilitySlotCount: 3);
		AssertChrome(_ux.SpawnedEmptySlots[0], true, "pending deck pick slot 0 doubles as a visible empty-slot frame");
		AssertChrome(_ux.SpawnedUtilitySlots[0], true, "pending upgrade pick slot 0 doubles as a visible empty-slot frame");
	}

	private void AssertDeckUtilityChrome(int[] deckSlots, int deckSlotCount, int[] utilitySlots, int utilitySlotCount)
	{
		Assert.AreEqual(deckSlotCount, _ux.SpawnedEmptySlots.Count, "deck frame count");
		Assert.AreEqual(utilitySlotCount, _ux.SpawnedUtilitySlots.Count, "utility frame count");
		for (int i = 0; i < deckSlotCount; i++)
		{
			AssertChrome(_ux.SpawnedEmptySlots[i], System.Array.IndexOf(deckSlots, i) < 0, "deck slot " + i);
		}
		for (int i = 0; i < utilitySlotCount; i++)
		{
			AssertChrome(_ux.SpawnedUtilitySlots[i], System.Array.IndexOf(utilitySlots, i) < 0, "utility slot " + i);
		}
	}

	private static void AssertChrome(GameObject frame, bool expectedVisible, string label)
	{
		Assert.IsNotNull(frame, label + ": frame object missing");
		Assert.IsTrue(frame.activeSelf, label + ": frame root must stay active");
		Transform wellTr = frame.transform.Find(WellPath);
		Transform shadowTr = frame.transform.Find(ShadowPath);
		Assert.IsNotNull(wellTr, label + ": LockedWell child missing at " + WellPath);
		Assert.IsNotNull(shadowTr, label + ": LockedShadow child missing at " + ShadowPath);
		SpriteRenderer well = wellTr.GetComponent<SpriteRenderer>();
		SpriteRenderer shadow = shadowTr.GetComponent<SpriteRenderer>();
		Assert.IsNotNull(well, label + ": LockedWell needs a SpriteRenderer");
		Assert.IsNotNull(shadow, label + ": LockedShadow needs a SpriteRenderer");
		Assert.AreEqual(expectedVisible, well.enabled, label + ": LockedWell renderer enabled state");
		Assert.AreEqual(expectedVisible, shadow.enabled, label + ": LockedShadow renderer enabled state");
	}

	private Bounds ComputePanelBounds(List<Vector3> centers)
	{
		float scale = _ux.physCardSize.x;
		return ShopSectionPanels.ComputeContentBounds(centers,
			ShopSectionPanels.FaceHalfWidthFactor * scale,
			ShopSectionPanels.FaceAboveHalfHeightFactor * scale,
			ShopSectionPanels.FaceBelowHalfHeightFactor * scale);
	}

	private Vector3 ExpectedShelfSlot(int slotIndex)
	{
		int row = slotIndex / _ux.objPerRow;
		int col = slotIndex % _ux.objPerRow;
		return _ux.shopItemPos + new Vector3((col - 1) * _ux.xOffset, -row * _ux.yOffset, 0f);
	}

	private GameObject BuildFramePrefab()
	{
		GameObject framePrefab = CreateGameObject("SlotFramePrefab");
		framePrefab.AddComponent<CardPhysObjScript>();
		GameObject nested = new GameObject("EmptyCardSpace");
		nested.transform.SetParent(framePrefab.transform, false);
		GameObject well = new GameObject("LockedWell");
		well.transform.SetParent(nested.transform, false);
		well.AddComponent<SpriteRenderer>();
		GameObject shadow = new GameObject("LockedShadow");
		shadow.transform.SetParent(nested.transform, false);
		shadow.AddComponent<SpriteRenderer>();
		return framePrefab;
	}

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

	private void InvokeSpawnShopCardsInternal()
	{
		MethodInfo method = typeof(ShopUXManager).GetMethod("SpawnShopCardsInternal", Hidden);
		Assert.IsNotNull(method, "SpawnShopCardsInternal must exist for the reroll respawn assertions");
		method.Invoke(_ux, null);
	}
}
