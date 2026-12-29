using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode tests for StarterDeckFiller and its ShopManager wiring: pure fill math and guards,
/// then the phase-flow rig driving real shop entry (meta slot grants, session-1 non-refill,
/// starting-card gift preservation).
/// </summary>
public class StarterDeckFillerTests : PhaseFlowTestFixture
{
	private const string DefaultDeckPath = "Assets/SORefs/PlayerRefs/PlayerDefaultDeckRef.asset";
	private string _metaTempDir;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		_metaTempDir = Path.Combine(Path.GetTempPath(), "onedeck_starter_deck_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_metaTempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_metaTempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
	}

	[TearDown]
	public override void TearDown()
	{
		StartingCardManager.Me = null;
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		base.TearDown();
		if (!string.IsNullOrEmpty(_metaTempDir) && Directory.Exists(_metaTempDir)) Directory.Delete(_metaTempDir, true);
	}

	[TestCase(2)]
	[TestCase(3)]
	[TestCase(4)]
	public void FillToSlotLimit_SingleTemplateFillsTargetSlots(int targetSlots)
	{
		GameObject template = CreateCard(true, "Template", "TEMPLATE");
		DeckSO deck = CreateDeckSO(new List<GameObject> { template });

		int added = StarterDeckFiller.FillToSlotLimit(deck, template, targetSlots, false);

		Assert.AreEqual(targetSlots - 1, added, "one copy already present, so only the deficit is added");
		Assert.AreEqual(targetSlots, deck.deck.Count);
		foreach (GameObject card in deck.deck) Assert.AreSame(template, card);

		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(deck, template, targetSlots, false), "idempotent once full");
		Assert.AreEqual(targetSlots, deck.deck.Count);
	}

	[Test]
	public void FillToSlotLimit_PreservesExistingGiftCardWithoutOverfilling()
	{
		GameObject template = CreateCard(true, "Template", "TEMPLATE");
		GameObject gift = CreateCard(true, "Gift", "GIFT");
		DeckSO deck = CreateDeckSO(new List<GameObject> { template, gift });

		int added = StarterDeckFiller.FillToSlotLimit(deck, template, 4, false);

		Assert.AreEqual(2, added, "template + gift already occupy 2 of 4 slots");
		Assert.AreEqual(4, deck.deck.Count);
		Assert.AreEqual(4, UtilityFuncManagerScript.CountSlotOccupyingCards(deck, false));
		Assert.IsTrue(deck.deck.Contains(gift), "the gifted card stays in the deck");

		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(deck, template, 1, false), "a target below current occupancy never removes cards");
		Assert.AreEqual(4, deck.deck.Count);
	}

	[Test]
	public void FillToSlotLimit_DuplicateShareSlot_DoesNotStackSameCardType()
	{
		GameObject template = CreateCard(true, "Template", "TEMPLATE");
		DeckSO deck = CreateDeckSO(new List<GameObject>());

		int added = StarterDeckFiller.FillToSlotLimit(deck, template, 4, true);

		Assert.AreEqual(1, added, "under shared slots a second copy of the type occupies no new slot");
		Assert.AreEqual(1, deck.deck.Count);
		Assert.AreEqual(1, UtilityFuncManagerScript.CountSlotOccupyingCards(deck, true));

		GameObject gift = CreateCard(true, "Gift", "GIFT");
		deck.deck.Add(gift);
		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(deck, template, 4, true), "gift + template already cover every distinct slot they can fill");
	}

	[Test]
	public void FillToSlotLimit_RejectsNullOrSlotFreeTemplateWithoutMutating()
	{
		GameObject template = CreateCard(true, "Template", "TEMPLATE");
		GameObject passive = CreateCard(true, "Passive", "PASSIVE");
		passive.GetComponent<CardScript>().occupiesDeckSlot = false;
		DeckSO deck = CreateDeckSO(new List<GameObject> { template });

		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(deck, null, 4, false));
		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(deck, passive, 4, false), "multiplying a slot-free passive would stack its bonus");
		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(null, template, 4, false));
		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(deck, template, 0, false));
		Assert.AreEqual(0, StarterDeckFiller.FillToSlotLimit(deck, template, -1, false));
		Assert.AreEqual(1, deck.deck.Count);
		Assert.AreSame(template, deck.deck[0]);
	}

	[Test]
	public void ShopRig_FirstShop_FillsRealDefaultTemplateToEffectiveDeckSize()
	{
		DeckSO productionDefault = AssetDatabase.LoadAssetAtPath<DeckSO>(DefaultDeckPath);
		Assert.IsNotNull(productionDefault, "production default deck asset must load");
		Assert.AreEqual(1, productionDefault.deck.Count, "production default deck configures one template card");
		GameObject template = productionDefault.deck[0];
		Assert.IsNotNull(template);
		Shop.playerDeckRef.defaultDeck = productionDefault;

		int[] grantCounts = { 0, 1, 2 };
		for (int c = 0; c < grantCounts.Length; c++)
		{
			int grants = grantCounts[c];
			MetaProgressStore.Current.fixedUnlocks.Clear();
			if (grants >= 1) MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SlotG4Id);
			if (grants >= 2) MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.SlotG8Id);

			SessionNum.value = 0;
			Phase.ResetRunForNewRun();
			EnterShop0();

			int expectedSlots = DeckSize.valueOg + grants;
			Assert.AreEqual(expectedSlots, DeckSize.value, "case " + c + ": deckSize carries base + meta grants");
			Assert.AreEqual(expectedSlots, Shop.playerDeckRef.deck.Count, "case " + c + ": opening list size");
			Assert.AreEqual(expectedSlots, UtilityFuncManagerScript.CountSlotOccupyingCards(Shop.playerDeckRef, false), "case " + c + ": occupied slots");
			foreach (GameObject card in Shop.playerDeckRef.deck) Assert.AreSame(template, card, "case " + c + ": every copy is the template");
		}
	}

	[Test]
	public void ShopRig_NormalFirstShopWithStartingGift_FillsAroundTheGift()
	{
		GameObject template = CreateCard(true, "Template", "STARTER_TEMPLATE");
		DeckSO defaultAsset = CreateDeckSO(new List<GameObject> { template });
		Shop.playerDeckRef.defaultDeck = defaultAsset;

		GameObject gift = CreateCard(true, "StartingCard", "STARTER_GIFT");
		StartingCardManager manager = CreateGameObject("StartingCardManager").AddComponent<StartingCardManager>();
		manager.startingCardPool = CreateDeckSO(new List<GameObject> { gift });
		manager.playerDeck = Shop.playerDeckRef;
		manager.sessionNum = SessionNum;
		StartingCardManager.Me = manager;

		// Scene order on onEnterShopPhase: TryGiveStartingCard -> EnterShop -> deck spawn.
		manager.TryGiveStartingCard();
		EnterShop0();

		Assert.AreEqual(DeckSize.value, UtilityFuncManagerScript.CountSlotOccupyingCards(Shop.playerDeckRef, false));
		Assert.AreEqual(DeckSize.value, Shop.playerDeckRef.deck.Count);
		Assert.IsTrue(Shop.playerDeckRef.deck.Contains(gift), "the starting gift survives the template fill");
		Assert.AreEqual(DeckSize.value - 1, Shop.playerDeckRef.deck.FindAll(c => ReferenceEquals(c, template)).Count);
	}

	[Test]
	public void ShopRig_SessionOneGrowthAfterSelling_DoesNotAutoRefill()
	{
		GameObject template = CreateCard(true, "Template", "STARTER_TEMPLATE");
		DeckSO defaultAsset = CreateDeckSO(new List<GameObject> { template });
		Shop.playerDeckRef.defaultDeck = defaultAsset;
		SessionNum.value = 0;
		Phase.ResetRunForNewRun();

		EnterShop0();
		Assert.AreEqual(DeckSize.value, Shop.playerDeckRef.deck.Count, "session 0 filled to base slots");
		int initialCount = Shop.playerDeckRef.deck.Count;

		Shop.SellFunc(0, null);
		Shop.SellFunc(0, null);
		Assert.AreEqual(initialCount - 2, Shop.playerDeckRef.deck.Count, "selling removes cards from the deck");

		ExitShopAndEnterCombat();
		SimulateCombatSeed();
		AdvanceToNextShop();

		Assert.AreEqual(1, SessionNum.value, "second shop runs in session 1");
		Assert.AreEqual(DeckSize.valueOg + 1, DeckSize.value, "session 1 slot growth applied");
		Assert.AreEqual(initialCount - 2, Shop.playerDeckRef.deck.Count, "session 1 slot growth must not auto-gift cards");
		int occupied = UtilityFuncManagerScript.CountSlotOccupyingCards(Shop.playerDeckRef, false);
		Assert.AreEqual(3, DeckSize.value - occupied, "the two sold slots plus the session-1 slot stay open for player purchases");

		// Even a manual re-entry to shop in the same session must not top the deck back up.
		EnterShop0();
		Assert.AreEqual(initialCount - 2, Shop.playerDeckRef.deck.Count);
	}
}
