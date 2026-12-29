using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode tests for the settle-mode exit (plans/plan-settle-mode-left-column-2026-12-14, Play
/// feedback 2026-12-15). "开始新局" keeps the shop visit open instead of firing the scene's
/// shop-enter event, so ShopManager.RebuildShelfAfterSettle must land the page where a NORMAL
/// new-run entry lands (ResetRun -> onEnterShopPhase: starting-card offer -> EnterShop -> spawns).
/// Both paths are driven through their production entry points on the phase-flow rig and compared
/// on what the page shows: deck, purse, slot caps, max HP, the board and the Shop stream behind
/// its rerolls.
/// </summary>
public class SettleExitShopRefreshTests : PhaseFlowTestFixture
{
	private const string DefaultDeckPath = "Assets/SORefs/PlayerRefs/PlayerDefaultDeckRef.asset";
	private const int PassiveHp = 5;

	[TearDown]
	public void ReleaseStartingCardManager()
	{
		StartingCardManager.Me = null;
	}

	/// <summary>The production default deck (`PlayerDefaultDeckRef`), read only: its single
	/// template card is what the new run's opening deck is filled from.</summary>
	private DeckSO UseTheRealDefaultDeck()
	{
		DeckSO deck = AssetDatabase.LoadAssetAtPath<DeckSO>(DefaultDeckPath);
		Assert.IsNotNull(deck, "the production default deck asset must load");
		Assert.IsNotNull(deck.deck, "the production default deck must carry a card list");
		Assert.IsNotEmpty(deck.deck, "the production default deck must hold cards, otherwise the comparison below is vacuous");
		Shop.playerDeckRef.defaultDeck = deck;
		return deck;
	}

	/// <summary>A default deck with an HP passive, so the max-HP recompute has something to apply:
	/// the real default deck carries none, and a bare deck would hide a missing recompute.</summary>
	private void UseADefaultDeckWithAnHpPassive()
	{
		GameObject passive = CreateCard(true, "NewRunHpPassive", "FLOW_HP_PASSIVE");
		CardScript script = passive.GetComponent<CardScript>();
		script.isPassive = true;
		script.occupiesDeckSlot = false; // production utility passives are slot-free; keeps StarterDeckFiller from cloning it
		script.utilityKind = EnumStorage.UtilityKind.HpMax;
		script.utilityValue = PassiveHp;
		Shop.playerDeckRef.defaultDeck = CreateDeckSO(new List<GameObject> { passive });
	}

	/// <summary>A starting-card manager wired the way the scene wires it (pool, player deck, session
	/// ref); EditMode does not run OnEnable, so the scene-instance pointer is set by hand.</summary>
	private void WireStartingCardManager(List<GameObject> pool)
	{
		StartingCardManager manager = CreateGameObject("StartingCardManager").AddComponent<StartingCardManager>();
		manager.startingCardPool = CreateDeckSO(pool);
		manager.playerDeck = Shop.playerDeckRef;
		manager.sessionNum = SessionNum;
		StartingCardManager.Me = manager;
	}

	/// <summary>What a run carries after its last battle: growth, purchases and the last payday.</summary>
	private void PutTheRunIntoItsConcludedState()
	{
		SessionNum.value = 3;
		Purse.value = 98;
		DeckSize.value = 7;
		Shop.upgradeCap.value = 6;
		OwnerStatus.hpMax = 137;
		OwnerStatus.hp = 137;
	}

	/// <summary>Normal new-run entry: the reset, then the scene's shop-enter event (-> EnterShop).</summary>
	private void EnterShopAsANormalNewRun()
	{
		Phase.ResetRunForNewRun();
		EnterShop0();
	}

	/// <summary>Settle exit (the two production calls ShopSettleMode.Exit makes, minus its own
	/// teardown), reached from a concluded run's state. The production landing visit resets the
	/// per-visit counters and generates no board; the rig has no settle mode, so mirror that.</summary>
	private void LeaveSettleModeIntoTheNewRun()
	{
		PutTheRunIntoItsConcludedState();
		typeof(ShopManager)
			.GetMethod("ResetVisitCounters", BindingFlags.NonPublic | BindingFlags.Instance)
			.Invoke(Shop, null);
		Phase.ResetRunForNewRun();
		Shop.RebuildShelfAfterSettle();
	}

	private static List<string> TypeIdsOf(IEnumerable<GameObject> cards)
	{
		var ids = new List<string>();
		foreach (GameObject card in cards)
		{
			CardScript script = card != null ? card.GetComponent<CardScript>() : null;
			ids.Add(script != null ? script.cardTypeID : "null");
		}
		return ids;
	}

	/// <summary>Everything the shop page reads after a board exists, plus the next Shop draws
	/// (the stream its rerolls continue).</summary>
	private string PageState()
	{
		var sb = new System.Text.StringBuilder();
		sb.Append("purse=").Append(Purse.value)
			.Append(" deckSize=").Append(DeckSize.value)
			.Append(" upgradeCap=").Append(Shop.upgradeCap.value)
			.Append(" session=").Append(SessionNum.value)
			.Append(" hpMax=").Append(OwnerStatus.hpMax)
			.Append(" hp=").Append(OwnerStatus.hp)
			.Append(" deck=[").Append(string.Join(",", TypeIdsOf(Shop.playerDeckRef.deck))).Append("]")
			.Append(" board=[").Append(string.Join(",", BoardIds())).Append("]")
			.Append(" shopStream=[");
		for (int i = 0; i < 4; i++)
		{
			if (i > 0) sb.Append(",");
			sb.Append(Rng.Next(RngChannel.Shop, 1000000));
		}
		return sb.Append("]").ToString();
	}

	[Test]
	public void Exit_PaysTheNewRunsFirstShopPayday()
	{
		UseADefaultDeckWithAnHpPassive();
		LeaveSettleModeIntoTheNewRun();

		Assert.AreEqual(26, Purse.value, "first shop of the new run: 14 start + payday 12 (user ruling 2026-12-15)");
	}

	[Test]
	public void Exit_RecomputesMaxHpFromTheNewDeck()
	{
		UseADefaultDeckWithAnHpPassive();
		LeaveSettleModeIntoTheNewRun();

		Assert.Greater(OwnerStatus.hpMaxOg + PassiveHp, OwnerStatus.hpMaxOg,
			"the HP passive must move max HP, otherwise this test says nothing about the recompute");
		Assert.AreEqual(OwnerStatus.hpMaxOg + PassiveHp, OwnerStatus.hpMax, "max HP carries the new deck's HP passive");
		Assert.AreEqual(OwnerStatus.hpMax, OwnerStatus.hp, "shop invariant: full HP");
	}

	[Test]
	public void Exit_LandsWhereANormalNewRunFirstShopLands()
	{
		UseTheRealDefaultDeck();

		EnterShopAsANormalNewRun();
		string normal = PageState();

		LeaveSettleModeIntoTheNewRun();
		string exit = PageState();

		Assert.AreEqual(DeckSize.valueOg, DeckSize.value, "deck slots are back at the new run's start");
		Assert.AreEqual(Shop.upgradeCap.valueOg, Shop.upgradeCap.value, "upgrade slots are back at the new run's start");
		Assert.AreEqual(normal, exit, "deck, purse, slots, HP, board and Shop stream must match a normal new-run entry");
	}

	[Test]
	public void Exit_StartsOnTheCardsPlayerDefaultDeckRefHolds()
	{
		DeckSO defaultDeck = UseTheRealDefaultDeck();
		WireStartingCardManager(new List<GameObject>());
		LeaveSettleModeIntoTheNewRun();

		string templateTypeId = TypeIdsOf(defaultDeck.deck)[0];
		List<string> expected = new List<string>();
		for (int i = 0; i < DeckSize.value; i++) expected.Add(templateTypeId);
		Assert.AreEqual(DeckSize.value, UtilityFuncManagerScript.CountSlotOccupyingCards(Shop.playerDeckRef, Shop.DuplicateCopiesShareSlot),
			"the new run's opening deck fills its effective starting slots");
		CollectionAssert.AreEqual(expected, TypeIdsOf(Shop.playerDeckRef.deck),
			"with an empty starting pool, the default template fills every starting slot");
	}

	[Test]
	public void Exit_OffersTheNewRunsStartingCard()
	{
		DeckSO defaultDeck = UseTheRealDefaultDeck();
		WireStartingCardManager(new List<GameObject> { CreateCard(true, "StartingCard", "FLOW_STARTING_CARD") });
		LeaveSettleModeIntoTheNewRun();

		List<string> actual = TypeIdsOf(Shop.playerDeckRef.deck);
		string templateTypeId = TypeIdsOf(defaultDeck.deck)[0];
		Assert.AreEqual(DeckSize.value, UtilityFuncManagerScript.CountSlotOccupyingCards(Shop.playerDeckRef, Shop.DuplicateCopiesShareSlot),
			"the gift plus the template top-up fill the starting slots without exceeding them");
		Assert.AreEqual(1, actual.FindAll(id => id == "FLOW_STARTING_CARD").Count,
			"a normal entry offers the starting card ahead of EnterShop; the exit bypasses that event and must offer it itself");
		Assert.AreEqual(DeckSize.value - 1, actual.FindAll(id => id == templateTypeId).Count,
			"every remaining starting slot is filled with the default-deck template");
	}

	[Test]
	public void Scene_RunsTheStartingCardOfferAheadOfEnterShop()
	{
		string scene = File.ReadAllText("Assets/Scenes/GameScene.unity");
		string scriptMarker = "m_Script: {fileID: 11500000, guid: "
			+ AssetDatabase.AssetPathToGUID("Assets/Scripts/Managers/StartingCardManager.cs") + ",";
		Assert.AreEqual(1, CountOccurrences(scene, scriptMarker),
			"exactly one StartingCardManager in the scene owns the scene-instance pointer");
		int offer = scene.IndexOf("m_MethodName: TryGiveStartingCard", StringComparison.Ordinal);
		int enter = scene.IndexOf("m_MethodName: EnterShop", StringComparison.Ordinal);
		Assert.GreaterOrEqual(offer, 0, "GameScene must wire StartingCardManager.TryGiveStartingCard on the shop-enter event");
		Assert.GreaterOrEqual(enter, 0, "GameScene must wire ShopManager.EnterShop on the shop-enter event");
		Assert.Less(offer, enter, "the offer runs before the shop state, the order the settle exit keeps");
	}

	private static int CountOccurrences(string text, string fragment)
	{
		int count = 0;
		for (int at = text.IndexOf(fragment, StringComparison.Ordinal); at >= 0;
			at = text.IndexOf(fragment, at + fragment.Length, StringComparison.Ordinal))
		{
			count++;
		}
		return count;
	}
}
