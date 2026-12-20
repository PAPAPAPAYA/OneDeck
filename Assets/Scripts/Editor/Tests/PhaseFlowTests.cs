using DefaultNamespace.Managers;
using NUnit.Framework;

/// <summary>
/// EditMode phase-flow tests (plans/plan-editmode-phase-flow-rig-2026-12-06.md).
/// T3 (ShopFlow_TwoVisits_BoardSequenceMustDiffer) is the phase-level regression for the
/// 2026-12-06 Shop replay bug; it FAILS on the old per-combat seeding and PASSES after the
/// per-visit fix (Rng.InitShop from ShopManager.EnterShop). The seed-level companion is
/// ShopRngSeedingTests.
/// </summary>
public class PhaseFlowTests : PhaseFlowTestFixture
{
	[Test]
	public void ShopFlow_EnterShop0_AppliesPaydayAndBaseline()
	{
		EnterShop0();

		Assert.AreEqual(0, SessionNum.value);
		Assert.AreEqual(EnumStorage.GamePhase.Shop, PhaseRef.currentGamePhase);
		Assert.AreEqual(3, Shop.currentShopItemDeckRef.deck.Count);
		Assert.AreEqual(26, Purse.value, "purse 14 + payday 12 at session 0");
		Assert.AreEqual(3, DeckSize.value, "deckSizeOg 3 + 0 sessions");
		CollectionAssert.DoesNotContain(BoardIds(), "null");
	}

	[Test]
	public void ShopFlow_EnterShopResetsActorReviveRoundCounters()
	{
		ValueTrackerManager.ownerRevivedCountRef.value = 7;
		ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value = 4;
		ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value = 6;

		EnterShop0();

		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value, "Shop/combat cleanup resets the owner actor-side revive counter");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value, "Shop/combat cleanup resets the enemy actor-side revive counter");
		Assert.AreEqual(7, ValueTrackerManager.ownerRevivedCountRef.value, "Cumulative revive count survives shop/combat cleanup");
	}

	[Test]
	public void ShopFlow_AdvanceFromResultToShop_IncrementsSessionAndReentersShop()
	{
		EnterShop0();
		ExitShopAndEnterCombat();
		SimulateCombatSeed();
		AdvanceToNextShop();

		Assert.AreEqual(1, SessionNum.value);
		Assert.AreEqual(EnumStorage.GamePhase.Shop, PhaseRef.currentGamePhase);
		Assert.AreEqual(3, Shop.currentShopItemDeckRef.deck.Count);
		Assert.AreEqual(40, Purse.value, "26 carried + payday 14 at session 1");
		Assert.AreEqual(4, DeckSize.value, "deckSizeOg 3 + 1 session");
	}

	[Test]
	public void ShopFlow_ExitShopAndEnterCombat_SetsPhaseAndRunsListeners()
	{
		int exitCount = 0;
		int enterCount = 0;
		Phase.onExitShopPhase.AddListener(() => exitCount++);
		Phase.onEnterCombatPhase.AddListener(() => enterCount++);

		EnterShop0();
		ExitShopAndEnterCombat();

		Assert.AreEqual(1, exitCount);
		Assert.AreEqual(1, enterCount);
		Assert.AreEqual(EnumStorage.GamePhase.Combat, PhaseRef.currentGamePhase);
		Assert.IsFalse(Phase.combatFinished.value);
	}

	[Test]
	public void ShopFlow_TwoVisits_BoardSequenceMustDiffer()
	{
		EnterShop0();
		var first = BoardIds();

		ExitShopAndEnterCombat();
		SimulateCombatSeed();
		AdvanceToNextShop();
		var second = BoardIds();

		CollectionAssert.AreNotEqual(first, second,
			"REGRESSION: Shop 1 replayed Shop 0's board. Shop seeding must be per visit; " +
			"Rng.InitShop runs at ShopManager.EnterShop. runSeed=" + Rng.RunSeed +
			" first=[" + string.Join(",", first) + "] second=[" + string.Join(",", second) + "]");
	}
	[Test]
	public void ShopFlow_PityFiresAfterNBoards()
	{
		// Suppress natural rares (weight 0) so the rare on board 9 can only come from the pity.
		var weights = CreateScriptableObject<ShopRarityWeightSO>();
		weights.entries.Add(new ShopRarityWeightSO.RarityWeightEntry { rarity = EnumStorage.Rarity.Common, weight = 1f });
		weights.entries.Add(new ShopRarityWeightSO.RarityWeightEntry { rarity = EnumStorage.Rarity.Uncommon, weight = 1f });
		weights.entries.Add(new ShopRarityWeightSO.RarityWeightEntry { rarity = EnumStorage.Rarity.Rare, weight = 0f });
		Shop.rarityWeightRef = weights;

		EnterShop0();
		Assert.IsFalse(BoardHasRare(), "natural rares are suppressed; board 1 must be common/uncommon");

		for (int i = 0; i < 7; i++)
		{
			GenerateNextBoard();
			Assert.IsFalse(BoardHasRare(), "board " + (i + 2) + " must not be forced yet");
		}

		GenerateNextBoard();
		Assert.IsTrue(BoardHasRare(), "board 9 must be forced by the pity");
	}
}
