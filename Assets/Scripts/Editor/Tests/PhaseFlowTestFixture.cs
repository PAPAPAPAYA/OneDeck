using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// EditMode phase-flow rig (plans/plan-editmode-phase-flow-rig-2026-12-06.md).
/// Drives the real PhaseManager entry/exit methods with a minimal ShopManager + SO set.
/// Only the GatherDecks seed line is simulated; deck building/reveal/effects stay in the
/// combat tests. EditMode AddComponent does not run Awake/OnEnable, so ShopManager.me and the
/// phase UnityEvents are wired by hand.
/// </summary>
public abstract class PhaseFlowTestFixture : HeadlessCombatTestFixture
{
	protected PhaseManager Phase { get; private set; }
	protected ShopManager Shop { get; private set; }
	protected GamePhaseSO PhaseRef { get; private set; }
	protected IntSO SessionNum { get; private set; }
	protected IntSO Purse { get; private set; }
	protected IntSO DeckSize { get; private set; }
	protected IntSO ConcludedRuns { get; private set; }

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();

		// Network/journal/upload side effects are all gated on ServerConfig.Active; the journal
		// is left unopened (current == null) so every RunRecorder call is a no-op.
		ServerConfig.Active = null;
		RunRecorder.ResetForTests();
		PlayerIdentity.ResetForTests();
		CombatCompletionGate.ResetForTests();
		StatsSnapshotUploader.Dirty = false;
		ShopStatsManager.Me = null;
		ShopManager.me = null;

		OwnerStatus.hpOg = 100;
		OwnerStatus.hpMaxOg = 100;
		OwnerStatus.hp = 100;
		OwnerStatus.hpMax = 100;
		EnemyStatus.hpOg = 100;
		EnemyStatus.hpMaxOg = 100;
		EnemyStatus.hp = 100;
		EnemyStatus.hpMax = 100;

		Rng.NewRun();
		// Per-visit Shop seeding is applied by ShopManager.EnterShop (Rng.InitShop), so no
		// cold-start workaround is needed here. NewRun also drops the previous Shop stream.
		TestContext.WriteLine("phase-flow runSeed=" + Rng.RunSeed);

		PhaseRef = CreateScriptableObject<GamePhaseSO>();
		PhaseRef.currentGamePhase = EnumStorage.GamePhase.Shop;
		SessionNum = MakeInt(0);
		Purse = MakeInt(14);
		DeckSize = MakeInt(3);
		ConcludedRuns = MakeInt(0);

		var wins = MakeInt(0);
		var winCon = MakeInt(6);
		var hearts = MakeInt(1);
		var heartMax = MakeInt(1);
		var payCheck = MakeInt(12);
		var maxDeckSize = MakeInt(12);
		var upgradeCap = MakeInt(3);
		var maxUpgradeSlots = MakeInt(12);
		var deckSlotPurchases = MakeInt(0);
		var upgradeSlotPurchases = MakeInt(0);
		var hpMaxPurchaseBonus = MakeInt(0);
		var duplicateSlots = CreateScriptableObject<BoolSO>();
		duplicateSlots.value = false;
		var rerollPrice = MakeInt(2);
		var commonPrice = MakeInt(4);
		var uncommonPrice = MakeInt(6);
		var rarePrice = MakeInt(12);
		var combatFinished = CreateScriptableObject<BoolSO>();
		combatFinished.value = false;

		var pool = new List<GameObject>();
		for (int i = 0; i < 6; i++)
		{
			EnumStorage.Rarity rarity = i < 2 ? EnumStorage.Rarity.Common
				: i < 4 ? EnumStorage.Rarity.Uncommon : EnumStorage.Rarity.Rare;
			string id = "FLOW_" + i;
			var card = CreateCard(true, "PhaseFlowCard_" + i, id);
			var script = card.GetComponent<CardScript>();
			script.rarity = rarity;
			script.cardType = EnumStorage.CardType.Creature;
			script.shopRollWeightMultiplier = 1f;
			pool.Add(card);
		}

		var shopPool = CreateDeckSO(pool);
		var currentBoard = CreateDeckSO(null);
		var playerDeck = CreateDeckSO(null);

		var shopObj = CreateGameObject("PhaseFlowShopManager");
		Shop = shopObj.AddComponent<ShopManager>();
		ShopManager.me = Shop;
		Shop.gamePhaseRef = PhaseRef;
		Shop.sessionNum = SessionNum;
		Shop.playerDeckRef = playerDeck;
		Shop.deckSize = DeckSize;
		Shop.maxDeckSize = maxDeckSize;
		Shop.duplicateCopiesShareSlotRef = duplicateSlots;
		Shop.purse = Purse;
		Shop.shopPoolRef = shopPool;
		Shop.currentShopItemDeckRef = currentBoard;
		Shop.rarityWeightRef = null;
		Shop.sessionRarityWeights = null;
		Shop.shopItemAmount = 3;
		Shop.payCheck = payCheck;
		Shop.RerollPriceRef = rerollPrice;
		Shop.CommonPriceRef = commonPrice;
		Shop.UncommonPriceRef = uncommonPrice;
		Shop.RarePriceRef = rarePrice;
		Shop.deckSlotPurchasesRef = deckSlotPurchases;
		Shop.upgradeCap = upgradeCap;
		Shop.maxUpgradeSlots = maxUpgradeSlots;
		Shop.upgradeSlotPurchasesRef = upgradeSlotPurchases;
		Shop.hpMaxPurchaseBonusRef = hpMaxPurchaseBonus;
		Shop.splitUtilityCombatBoards = false;
		Shop.sessionUtilityBoardChances = new List<ShopManager.SessionBoardChanceEntry>();

		var phaseObj = CreateGameObject("PhaseFlowPhaseManager");
		Phase = phaseObj.AddComponent<PhaseManager>();
		Phase.currentGamePhaseRef = PhaseRef;
		Phase.sessionNum = SessionNum;
		Phase.combatFinished = combatFinished;
		Phase.wins = wins;
		Phase.winCon = winCon;
		Phase.hearts = hearts;
		Phase.heartMax = heartMax;
		Phase.playerStatusRef = OwnerStatus;
		Phase.enemyStatusRef = EnemyStatus;
		Phase.playerDeckRef = playerDeck;
		Phase.purseRef = Purse;
		Phase.playerDeckSizeRef = DeckSize;
		Phase.deckSlotPurchasesRef = deckSlotPurchases;
		Phase.playerUpgradeCapRef = upgradeCap;
		Phase.upgradeSlotPurchasesRef = upgradeSlotPurchases;
		Phase.hpMaxPurchaseBonusRef = hpMaxPurchaseBonus;
		var resultInfoObject = CreateGameObject("PhaseFlowResultInfoDisplay");
		Phase.resultInfoDisplay = resultInfoObject.AddComponent<TMPro.TextMeshProUGUI>();
		// The slot-growth rule reads the run shape through PhaseManager (user ruling 2026-12-15):
		// the shop needs the phase link and a concluded-run counter the tests can set.
		Phase.concludedRuns = ConcludedRuns;
		Shop.phaseManager = Phase;

		Phase.onEnterShopPhase = new UnityEvent();
		Phase.onExitShopPhase = new UnityEvent();
		Phase.onEnterCombatPhase = new UnityEvent();
		Phase.onEnterShopPhase.AddListener(Shop.EnterShop);
		Phase.onExitShopPhase.AddListener(Shop.ExitShop);
		Phase.onEnterCombatPhase.AddListener(CombatManager.Me.EnterCombat);
	}

	[TearDown]
	public override void TearDown()
	{
		ShopManager.me = null;
		ShopStatsManager.Me = null;
		ServerConfig.Active = null;
		RunRecorder.ResetForTests();
		PlayerIdentity.ResetForTests();
		Rng.NewRun();
		base.TearDown();
	}

	protected IntSO MakeInt(int value)
	{
		var so = CreateScriptableObject<IntSO>();
		so.value = value;
		so.valueOg = value;
		return so;
	}

	protected void EnterShop0()
	{
		typeof(PhaseManager)
			.GetMethod("EnteringShopPhase", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(Phase, null);
	}

	protected string[] BoardIds()
	{
		var ids = new List<string>();
		foreach (var card in Shop.currentShopItemDeckRef.deck)
		{
			var script = card != null ? card.GetComponent<CardScript>() : null;
			ids.Add(script != null ? script.cardTypeID : "null");
		}
		return ids.ToArray();
	}

	protected bool BoardHasRare()
	{
		foreach (var card in Shop.currentShopItemDeckRef.deck)
		{
			var script = card != null ? card.GetComponent<CardScript>() : null;
			if (script != null && script.rarity == EnumStorage.Rarity.Rare) return true;
		}
		return false;
	}

	protected void GenerateNextBoard()
	{
		typeof(ShopManager)
			.GetMethod("GenerateShopItems", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(Shop, null);
	}

	protected void SimulateCombatSeed()
	{
		Rng.InitCombat(Rng.ComputeCombatSeed(SessionNum.value));
	}

	protected void ExitShopAndEnterCombat()
	{
		Phase.ExitingShopPhase();
		Phase.EnteringCombatPhase();
	}

	protected void AdvanceToNextShop()
	{
		Phase.AdvanceFromResultToShop();
	}
}
