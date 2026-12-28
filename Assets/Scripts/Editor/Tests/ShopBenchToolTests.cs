using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Coverage for the Shop &amp; Save Bench: the utility-passive bonus/board sandbox and the
/// meta victory-settlement/save sandbox. These are pure-logic EditMode tests; no scene object
/// or Play Mode session is created.
/// </summary>
public class ShopBenchToolTests
{
	[Test]
	public void Catalog_LoadsAll18Utilities_AndOuterLoopAssets()
	{
		ShopBenchCatalog.Refresh();
		Assert.AreEqual("", ShopBenchCatalog.LastError);
		Assert.AreEqual(18, ShopBenchCatalog.Utilities.Count, "the 4.0 pool carries 18 UTILITY_* passives");

		foreach (ShopBenchUtilityInfo info in ShopBenchCatalog.Utilities)
		{
			Assert.IsNotNull(info.Prefab, info.CardTypeId + " prefab should load");
			Assert.IsTrue(info.IsPassive, info.CardTypeId + " should be a passive");
			Assert.AreNotEqual(EnumStorage.UtilityKind.None, info.Kind, info.CardTypeId + " should declare a utility kind");
			StringAssert.StartsWith("Assets/Prefabs/Cards/4.0/", info.AssetPath.Replace('\\', '/'));
		}

		Assert.AreEqual(EnumStorage.UtilityKind.Income, ShopBenchCatalog.Find("UTILITY_INCOME_1").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.ShopOption, ShopBenchCatalog.Find("UTILITY_OPTION_1").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.ShopOptionChance, ShopBenchCatalog.Find("UTILITY_OPTION_P_1").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.FreeReroll, ShopBenchCatalog.Find("UTILITY_REROLL_1").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.RaritySlotU, ShopBenchCatalog.Find("UTILITY_SLOT_U_2").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.RaritySlotR, ShopBenchCatalog.Find("UTILITY_SLOT_R").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.RarityWeight, ShopBenchCatalog.Find("UTILITY_WEIGHT_R").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.RerollDiscount, ShopBenchCatalog.Find("UTILITY_DISCOUNT_1").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.OddsUtility, ShopBenchCatalog.Find("UTILITY_ODDS_1").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.ReservedTag, ShopBenchCatalog.Find("UTILITY_TAG_AWAKEN").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.RerollCreatureWave, ShopBenchCatalog.Find("UTILITY_CREATURES_1").Kind);
		Assert.AreEqual(EnumStorage.UtilityKind.RerollSpellWave, ShopBenchCatalog.Find("UTILITY_SPELLS_1").Kind);

		DeckSO shopPool = ShopBenchCatalog.LoadShopPool();
		Assert.IsNotNull(shopPool, "ShopPoolRef.asset should load");
		Assert.AreEqual(113, shopPool.deck.Count);
		Assert.IsNotNull(ShopBenchCatalog.LoadMetaConfig(), "MetaConfig.asset should load");
		Assert.IsNotNull(ShopBenchCatalog.LoadBaseRarityWeights(), "base rarity weight ref should load");
		Assert.AreEqual(113, ShopBenchCatalog.BuildMetaPool().Count, "meta pool is built from the shop pool");
	}

	[Test]
	public void Baseline_HasNeutralBonus_AndExpectedGrowthNumbers()
	{
		var state = new ShopBenchUtilityState();
		state.Recompute();
		Assert.AreEqual("", state.LastError);
		UtilityShopBonus.Bonus bonus = state.Bonus;
		Assert.AreEqual(0, bonus.paydayBonus);
		Assert.AreEqual(0, bonus.extraShopOptions);
		Assert.AreEqual(0, bonus.freeRerolls);
		Assert.AreEqual(0, bonus.hpMaxBonus);
		Assert.AreEqual(0, bonus.boardDiscounts.Count);
		Assert.AreEqual(0, bonus.reservedSlots.Count);
		Assert.AreEqual(0, bonus.rarityWeightMults.Count);
		Assert.AreEqual(0, bonus.ownedUtilityTypeIds.Count);

		// Scene defaults: payCheck 12 + 2/session, hpMax 25 + 2/session, deck 2 + 1/session, upgrade cap 1 + 1/2 sessions.
		Assert.AreEqual(14, state.Numbers.Payday);
		Assert.AreEqual(27, state.Numbers.HpMax);
		Assert.AreEqual(3, state.Numbers.DeckSize);
		Assert.AreEqual(1, state.Numbers.UpgradeCap);
		Assert.AreEqual(4, state.Numbers.DeckSlotPrice);
		Assert.AreEqual(4, state.Numbers.UpgradeSlotPrice);
		Assert.AreEqual(2, state.Numbers.RerollPrice);
		Assert.AreEqual("", state.Board.Error);
		Assert.AreEqual(state.Inputs.CombatSlots, state.Board.CardTypeIds.Count, "a mixed board fills combatSlots");
		Assert.IsFalse(state.Board.IsUtilityBoard);
	}

	[Test]
	public void BoardPreview_IsSeedDeterministic_AndUsesCombatSlots()
	{
		var first = new ShopBenchUtilityState { Inputs = { Seed = 7, CombatSlots = 4 } };
		first.Recompute();
		var second = new ShopBenchUtilityState { Inputs = { Seed = 7, CombatSlots = 4 } };
		second.Recompute();

		Assert.AreEqual(4, first.Board.CardTypeIds.Count);
		CollectionAssert.AreEqual(first.Board.CardTypeIds, second.Board.CardTypeIds, "the same seed should rebuild the same board");

		ShopBenchBoardPreview again = ShopBenchUtilityState.BuildBoardPreview(first.Inputs, first.Bonus);
		CollectionAssert.AreEqual(first.Board.CardTypeIds, again.CardTypeIds);
	}

	[Test]
	public void IncomeUtility_BoostsPayday_AndStacks()
	{
		var state = new ShopBenchUtilityState();
		state.Add("UTILITY_INCOME_1");
		state.Recompute();
		Assert.AreEqual(4, state.Bonus.paydayBonus);
		Assert.AreEqual(18, state.Numbers.Payday, "baseline 14 + 4 income");
		Assert.AreEqual(1, state.Bonus.ownedUtilityTypeIds.Count);

		state.Add("UTILITY_INCOME_1");
		state.Recompute();
		Assert.AreEqual(8, state.Bonus.paydayBonus, "two copies stack additively");
		Assert.AreEqual(22, state.Numbers.Payday);
		Assert.AreEqual(1, state.Bonus.ownedUtilityTypeIds.Count, "type ids are deduped for shop-offer exclusion");
	}

	[Test]
	public void OptionUtility_AddsExtraShopOption_AndGrowsBoardSlot()
	{
		var state = new ShopBenchUtilityState();
		state.Add("UTILITY_OPTION_1");
		state.Recompute();
		Assert.AreEqual(1, state.Bonus.extraShopOptions);
		Assert.AreEqual(4, state.Board.CardTypeIds.Count, "baseline mixed board 3 + extraShopOptions 1");
	}

	[Test]
	public void SlotUtility_GuaranteedChance_AppendsReservedCard()
	{
		var state = new ShopBenchUtilityState();
		state.Add("UTILITY_SLOT_U_2");
		state.Recompute();
		Assert.AreEqual(1, state.Bonus.reservedSlots.Count);
		UtilityShopBonus.ReservedSlotSpec spec = state.Bonus.reservedSlots[0];
		Assert.AreEqual(EnumStorage.UtilityKind.RaritySlotU, spec.kind);
		Assert.AreEqual(EnumStorage.Rarity.Uncommon, spec.rarity, "RaritySlotU always promises an Uncommon regardless of source-card rarity");
		Assert.AreEqual(100, spec.chancePercent);
		Assert.IsFalse(spec.wantsUtilityCard);
		Assert.AreEqual("UTILITY_SLOT_U_2", spec.sourceCardTypeId);
		Assert.AreEqual(4, state.Board.CardTypeIds.Count, "the guaranteed reserved slot is appended on top of the 3 generic slots");
		Assert.AreEqual(0, state.Board.RollOutcomes.Count, "a 100% guarantee is not a probabilistic roll, so nothing is recorded");
	}

	[Test]
	public void SlotUtility_ChanceRoll_IsRecordedInOutcomes()
	{
		var state = new ShopBenchUtilityState();
		state.Inputs.Seed = 2;
		state.Add("UTILITY_SLOT_R");
		state.Recompute();

		UtilityShopBonus.ReservedSlotSpec spec = state.Bonus.reservedSlots[0];
		Assert.AreEqual(EnumStorage.UtilityKind.RaritySlotR, spec.kind);
		Assert.AreEqual(EnumStorage.Rarity.Rare, spec.rarity);
		Assert.AreEqual(25, spec.chancePercent);

		bool foundAttempt = false;
		foreach (string outcome in state.Board.RollOutcomes)
		{
			if (outcome.Contains("RaritySlotR") && outcome.Contains("UTILITY_SLOT_R") && outcome.Contains("attempted=True"))
			{
				foundAttempt = true;
				Assert.IsTrue(outcome.Contains("fired=False"), "seed 2 should miss the 25% roll; got: " + outcome);
			}
		}
		Assert.IsTrue(foundAttempt, "the probabilistic reserved roll should be recorded: " + string.Join(" | ", state.Board.RollOutcomes));
		Assert.AreEqual(3, state.Board.CardTypeIds.Count, "a missed reserved roll leaves the 3 generic slots");
	}

	[Test]
	public void OddsUtility_DeepForm_IsFirstBoardOnlyGuarantee()
	{
		var deep = new ShopBenchUtilityState();
		deep.Add("UTILITY_ODDS_1");
		deep.Recompute();
		Assert.AreEqual(1, deep.Bonus.reservedSlots.Count);
		Assert.AreEqual(EnumStorage.UtilityKind.OddsUtility, deep.Bonus.reservedSlots[0].kind);
		Assert.IsTrue(deep.Bonus.reservedSlots[0].wantsUtilityCard);
		Assert.IsTrue(deep.Bonus.reservedSlots[0].firstBoardOnly);
		Assert.AreEqual(100, deep.Bonus.reservedSlots[0].chancePercent);

		var chance = new ShopBenchUtilityState();
		chance.Add("UTILITY_ODDS_2");
		chance.Recompute();
		Assert.AreEqual(1, chance.Bonus.reservedSlots.Count);
		Assert.IsTrue(chance.Bonus.reservedSlots[0].wantsUtilityCard);
		Assert.IsFalse(chance.Bonus.reservedSlots[0].firstBoardOnly);
		Assert.AreEqual(25, chance.Bonus.reservedSlots[0].chancePercent);
	}

	[Test]
	public void ReservedTagUtility_CarriesTagAndChance()
	{
		var awake = new ShopBenchUtilityState();
		awake.Add("UTILITY_TAG_AWAKEN");
		awake.Recompute();
		Assert.AreEqual(1, awake.Bonus.reservedSlots.Count);
		Assert.AreEqual(EnumStorage.Tag.Awaken, awake.Bonus.reservedSlots[0].tag);
		Assert.AreEqual(25, awake.Bonus.reservedSlots[0].chancePercent);
		Assert.AreEqual(EnumStorage.UtilityKind.ReservedTag, awake.Bonus.reservedSlots[0].kind);
		Assert.IsFalse(awake.Bonus.reservedSlots[0].wantsUtilityCard);

		var curse = new ShopBenchUtilityState();
		curse.Add("UTILITY_TAG_CURSE");
		curse.Recompute();
		Assert.AreEqual(EnumStorage.Tag.Curse, curse.Bonus.reservedSlots[0].tag);

		var revive = new ShopBenchUtilityState();
		revive.Add("UTILITY_TAG_REVIVE");
		revive.Recompute();
		Assert.AreEqual(EnumStorage.Tag.Revive, revive.Bonus.reservedSlots[0].tag);
	}

	[Test]
	public void RarityWeightUtility_MergesMultipliers()
	{
		var state = new ShopBenchUtilityState();
		state.Add("UTILITY_WEIGHT_U");
		state.Recompute();
		Assert.AreEqual(1, state.Bonus.rarityWeightMults.Count);
		Assert.AreEqual(2f, state.Bonus.rarityWeightMults[EnumStorage.Rarity.Uncommon], 0.001f);
		Assert.IsFalse(state.Bonus.rarityWeightMults.ContainsKey(EnumStorage.Rarity.Rare));

		state.Add("UTILITY_WEIGHT_R");
		state.Recompute();
		Assert.AreEqual(2f, state.Bonus.rarityWeightMults[EnumStorage.Rarity.Uncommon], 0.001f);
		Assert.AreEqual(2f, state.Bonus.rarityWeightMults[EnumStorage.Rarity.Rare], 0.001f);
		Assert.IsFalse(state.Bonus.rarityWeightMults.ContainsKey(EnumStorage.Rarity.Common));
	}

	[Test]
	public void DiscountUtility_RollsPercentOff_AndHalfPriceRoundsUp()
	{
		var half = new ShopBenchUtilityState();
		half.Add("UTILITY_HALFPRICE_1");
		half.Recompute();
		Assert.AreEqual(1, half.Bonus.boardDiscounts.Count);
		Assert.AreEqual(50, half.Bonus.boardDiscounts[0].percentOff);
		Assert.AreEqual(100, half.Bonus.boardDiscounts[0].chancePercent);
		Assert.AreEqual("UTILITY_HALFPRICE_1", half.Bonus.boardDiscounts[0].sourceCardTypeId);
		Assert.AreEqual(50, UtilityShopBonus.RollBoardDiscountOffPercent(half.Bonus, new System.Random(1)));
		Assert.AreEqual(1, UtilityShopBonus.GoldOffForPercent(3, 50), "50% off a 3-gold card rounds the price up to 2");

		var discount = new ShopBenchUtilityState();
		discount.Add("UTILITY_DISCOUNT_1");
		discount.Recompute();
		Assert.AreEqual(25, discount.Bonus.boardDiscounts[0].chancePercent);
		Assert.AreEqual(50, discount.Bonus.boardDiscounts[0].percentOff);

		bool anyHit = false;
		bool anyMiss = false;
		for (int seed = 0; seed < 60; seed++)
		{
			int off = UtilityShopBonus.RollBoardDiscountOffPercent(discount.Bonus, new System.Random(seed));
			if (off == 50) anyHit = true;
			else if (off == 0) anyMiss = true;
		}
		Assert.IsTrue(anyHit, "a 25% discount spec should hit for some seeds");
		Assert.IsTrue(anyMiss, "a 25% discount spec should miss for some seeds");
	}

	[Test]
	public void WaveAndChanceUtilities_ExposeTheirChances()
	{
		var creature = new ShopBenchUtilityState();
		creature.Add("UTILITY_CREATURES_1");
		creature.Recompute();
		Assert.AreEqual(25f, creature.Bonus.creatureWaveChancePercent, 0.001f);

		var spell = new ShopBenchUtilityState();
		spell.Add("UTILITY_SPELLS_1");
		spell.Recompute();
		Assert.AreEqual(25f, spell.Bonus.spellWaveChancePercent, 0.001f);

		var chance = new ShopBenchUtilityState();
		chance.Add("UTILITY_OPTION_P_1");
		chance.Recompute();
		Assert.AreEqual(1, chance.Bonus.extraBoardSlots);
		Assert.AreEqual(25, chance.Bonus.extraBoardSlotsChancePercent);
	}

	[Test]
	public void AllUtilitiesOwned_AggregatesAllBonusFields()
	{
		ShopBenchCatalog.Refresh();
		var state = new ShopBenchUtilityState();
		foreach (ShopBenchUtilityInfo info in ShopBenchCatalog.Utilities) state.Add(info.CardTypeId);
		state.Recompute();

		Assert.AreEqual("", state.LastError);
		Assert.AreEqual(18, state.Bonus.ownedUtilityTypeIds.Count);
		Assert.AreEqual(4, state.Bonus.paydayBonus);
		Assert.AreEqual(1, state.Bonus.extraShopOptions);
		Assert.AreEqual(1, state.Bonus.freeRerolls);
		Assert.AreEqual(1, state.Bonus.extraBoardSlots);
		Assert.AreEqual(25, state.Bonus.extraBoardSlotsChancePercent);
		Assert.AreEqual(25f, state.Bonus.creatureWaveChancePercent, 0.001f);
		Assert.AreEqual(25f, state.Bonus.spellWaveChancePercent, 0.001f);
		Assert.AreEqual(2, state.Bonus.boardDiscounts.Count);
		Assert.AreEqual(8, state.Bonus.reservedSlots.Count);
		Assert.AreEqual(2, state.Bonus.rarityWeightMults.Count);
		Assert.Greater(state.Board.CardTypeIds.Count, 3, "owned bonuses should grow the generated board beyond the 3 base slots");
		Assert.AreEqual("", state.Board.Error);
	}

	[Test]
	public void SplitMode_UtilityBoard_CanBeForced()
	{
		var state = new ShopBenchUtilityState();
		state.Inputs.MixedPool = false;
		state.Inputs.UtilityBoardChancePercent = 100f;
		state.Recompute();
		Assert.IsTrue(state.Board.IsUtilityBoard, "100% staged chance in split mode should roll a utility board");
		Assert.AreEqual(3, state.Board.CardTypeIds.Count, "a utility board fills utilitySlots");
	}

	[Test]
	public void MetaVictory_ApplyRunEnd_StartsSettlementSession()
	{
		WithCleanSettlement(() =>
		{
			var state = new ShopBenchMetaState(1);
			Assert.IsTrue(state.IsReady);
			Assert.AreEqual(113, state.Pool.Count);

			MetaRunEndResult result = state.ApplyRunEnd(5, 0, 5, 10);
			Assert.AreEqual(5f, result.xp, 0.0001f);
			Assert.AreEqual(3, result.picksGranted);
			Assert.IsNotNull(state.Session);
			Assert.AreEqual("end-10-3", state.Session.OpenId);
			Assert.AreEqual(10, state.Session.Games);
			Assert.AreEqual(1, state.Session.FirstPickIndex, "the first pick index is 1-based");
			Assert.AreEqual(3, state.Session.Picks.Count);
			Assert.AreEqual(0, state.Session.CurrentPick);
			Assert.IsFalse(state.Session.AllClaimed);
			Assert.AreEqual(5f, state.Progress.careerXp, 0.0001f);
			Assert.AreEqual(3, state.Progress.picksGranted);
			Assert.AreEqual(0, state.Progress.owned.Count);
			Assert.IsNotNull(MetaProgressStore.PendingSettlement, "ApplyRunEnd should leave the session pending for the shop UI");

			List<MetaOffer> row = state.CurrentRow();
			// Rows follow the settlement's frozen snapshot, and XpGainId grants its tier only on flip.
			Assert.AreEqual(MetaRollService.RowWidth(state.Session.Snapshot, state.Config), row.Count);
			Assert.AreEqual(3, row.Count, "empty snapshot keeps rows at width 3 with no extra xp meta slot");
			Assert.AreEqual(0, state.Progress.MetaTier("xp"), "the G10 xp tier is not granted before obtaining XpGainId");
		});
	}

	[Test]
	public void MetaVictory_SameSeed_IsDeterministic()
	{
		WithCleanSettlement(() =>
		{
			var first = new ShopBenchMetaState(1);
			first.ApplyRunEnd(5, 0, 5, 10);
			var second = new ShopBenchMetaState(1);
			second.ApplyRunEnd(5, 0, 5, 10);

			Assert.AreEqual(ShopBenchReport.DescribeSession(first.Session, first.Progress, first.Config),
				ShopBenchReport.DescribeSession(second.Session, second.Progress, second.Config),
				"the same seed should build the same rows and offers");

			var otherSeed = new ShopBenchMetaState(2);
			otherSeed.ApplyRunEnd(5, 0, 5, 10);
			Assert.IsNotNull(otherSeed.Session);
		});
	}

	[Test]
	public void MetaVictory_ClaimPick_AppliesOfferAndAdvances()
	{
		WithCleanSettlement(() =>
		{
			var state = new ShopBenchMetaState(1);
			state.ApplyRunEnd(5, 0, 5, 10);
			List<string> claimed = state.Claim(0);
			Assert.AreEqual(2, claimed.Count, "a non-gold card pack offer grants two cards");
			Assert.AreEqual(2, state.Progress.owned.Count);
			Assert.IsTrue(state.Progress.owned.Contains(claimed[0]));
			Assert.AreEqual(1, state.Session.CurrentPick);
			Assert.AreEqual(3, state.Progress.picksGranted, "claiming cards does not change picksGranted");

			// The second row of seed 1 is pick 2.
			List<MetaOffer> row = state.CurrentRow();
			Assert.IsNotNull(row);
			Assert.AreEqual(MetaRollService.RowWidth(state.Session.Snapshot, state.Config), row.Count);
			Assert.AreEqual(1, state.Session.CurrentPick);
		});
	}

	[Test]
	public void MetaVictory_ClaimMetaPack_AdvancesMetaTier()
	{
		WithCleanSettlement(() =>
		{
			// Meta offers roll only when MetaPoolId is already obtained in the snapshot at settle start.
			ShopBenchMetaState state = null;
			int metaIndex = -1;
			for (int seed = 1; seed <= 200 && metaIndex < 0; seed++)
			{
				state = new ShopBenchMetaState(seed);
				state.Progress.fixedUnlocks.Add(MetaFixedUnlockCatalog.MetaPoolId);
				state.ApplyRunEnd(5, 0, 5, 11);
				List<MetaOffer> candidate = state.CurrentRow();
				for (int i = 0; i < candidate.Count; i++)
					if (candidate[i].Kind == MetaOfferKind.Meta) metaIndex = i;
			}
			Assert.GreaterOrEqual(metaIndex, 0, "a seed should roll a meta pack once MetaPoolId is obtained");
			MetaOffer offer = state.CurrentRow()[metaIndex];
			var expected = new List<string>(offer.MetaIds);
			int before = 0;
			foreach (string id in expected) before += state.Progress.MetaTier(id);

			List<string> claimed = state.Claim(metaIndex);
			CollectionAssert.AreEqual(expected, claimed);
			int after = 0;
			foreach (string id in claimed) after += state.Progress.MetaTier(id);
			Assert.AreEqual(before + claimed.Count, after, "every claimed meta id advances its tier by one");
			Assert.AreEqual(0, state.Progress.owned.Count, "a meta pack adds no cards to owned");
			Assert.AreEqual(1, state.Session.CurrentPick);
		});
	}

	[Test]
	public void MetaVictory_ClaimAll_KeepsPendingSettlementUntilExitClears()
	{
		WithCleanSettlement(() =>
		{
			var state = new ShopBenchMetaState(1);
			state.ApplyRunEnd(5, 0, 5, 10);
			int loops = 0;
			while (!state.Session.AllClaimed && loops < 10)
			{
				state.Claim(0);
				loops++;
			}
			Assert.IsTrue(state.Session.AllClaimed, "three picks should exhaust the session");
			Assert.AreEqual(3, loops);
			Assert.AreEqual(6, state.Progress.owned.Count, "3 packs x 2 cards each");
			Assert.IsNotNull(MetaProgressStore.PendingSettlement, "claim-all keeps the pending settlement until settle exit (5A)");
			MetaProgressStore.PendingSettlement = null;
			Assert.IsNull(MetaProgressStore.PendingSettlement);
			Assert.IsNull(state.CurrentRow());
		});
	}

	[Test]
	public void MetaVictory_Loss_GrantsFractionalXpOnly()
	{
		WithCleanSettlement(() =>
		{
			var state = new ShopBenchMetaState(1);
			MetaRunEndResult result = state.ApplyRunEnd(0, 5, 5, 10);
			Assert.AreEqual(0.625f, result.xp, 0.0001f, "5 losses at 0.25 xp each = 0.625");
			Assert.AreEqual(0, result.picksGranted);
			Assert.AreEqual(0.625f, state.Progress.careerXp, 0.0001f);
			Assert.AreEqual(0, state.Progress.picksGranted);
		});
	}

	[Test]
	public void MetaVictory_WithoutMetaPoolCard_HasNoMetaOffers()
	{
		WithCleanSettlement(() =>
		{
			var state = new ShopBenchMetaState(1);
			MetaRunEndResult result = state.ApplyRunEnd(5, 0, 5, 9);
			Assert.AreEqual(5f, result.xp, 0.0001f);
			Assert.AreEqual(3, result.picksGranted);
			Assert.AreEqual(1, state.Session.FirstPickIndex);
			Assert.IsFalse(MetaRollService.MetaPoolOpen(MetaActiveSnapshot.Capture(null), state.Config));
			Assert.IsTrue(MetaRollService.MetaPoolOpen(MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.MetaPoolId }), state.Config));
			foreach (MetaSettlePick pick in state.Session.Picks)
				foreach (MetaOffer offer in pick.Row)
					Assert.AreNotEqual(MetaOfferKind.Meta, offer.Kind, "no meta pack can be offered without obtained MetaPoolId");
		});
	}

	[Test]
	public void MetaRoster_MatchesDesignCaps()
	{
		MetaConfigSO cfg = ShopBenchCatalog.LoadMetaConfig();
		Assert.IsNotNull(cfg);
		var caps = new Dictionary<string, int>();
		foreach (MetaRosterEntry entry in cfg.roster) caps[entry.id] = entry.cap;
		Assert.AreEqual(2, caps["xp"]);
		Assert.AreEqual(2, caps["dir"]);
		Assert.AreEqual(3, caps["hp"]);
		Assert.AreEqual(3, caps["funds"]);
		Assert.AreEqual(3, caps["income"]);
		Assert.AreEqual(1, caps["refresh"]);
	}

	[Test]
	public void SaveRoundTrip_PreservesProgressAndRestoresStore()
	{
		WithCleanSettlement(() =>
		{
			var state = new ShopBenchMetaState(1);
			state.ApplyRunEnd(5, 0, 5, 10);
			// Obtain XpGainId via the shared obtain write so the round-trip exercises a non-zero xp tier.
			MetaSettleService.ApplyFixedUnlockObtained(state.Progress, MetaFixedUnlockCatalog.XpGainId);
			Assert.AreEqual(1, state.Progress.MetaTier("xp"));
			state.Claim(0);
			state.Claim(0);
			state.Claim(0);

			string path = Path.Combine(Path.GetTempPath(), "onedeck_shopbench_roundtrip_" + Guid.NewGuid().ToString("N") + ".json");
			string overrideBefore = MetaProgressStore.OverrideFilePathForTests;
			MetaSettleSession pendingBefore = MetaProgressStore.PendingSettlement;
			try
			{
				ShopBenchSaveResult result = ShopBenchSaveBench.RoundTrip(state.Progress, path);
				Assert.AreEqual("", result.Error);
				Assert.IsTrue(result.ReloadMatches, "round-trip differences: " + string.Join("; ", result.Differences));
				Assert.AreEqual(0, result.Differences.Count);
				Assert.IsTrue(File.Exists(path));
				Assert.AreEqual(6, state.Progress.owned.Count, "3 picks x 2 cards each");
				Assert.AreEqual(1, state.Progress.MetaTier("xp"));
				StringAssert.Contains("\"metaKeys\":[\"xp\"]", result.Json);
				StringAssert.Contains("\"picksGranted\":3", result.Json);
				StringAssert.Contains("\"concludedRuns\":10", result.Json);
				StringAssert.Contains("\"fixedUnlocks\":[\"" + MetaFixedUnlockCatalog.XpGainId + "\"]", result.Json);
				Assert.AreEqual(overrideBefore, MetaProgressStore.OverrideFilePathForTests, "the previous store override should be restored");
				Assert.AreEqual(pendingBefore != null, MetaProgressStore.PendingSettlement != null, "the pending settlement should be restored");
			}
			finally
			{
				if (File.Exists(path)) File.Delete(path);
			}
		});
	}

	[Test]
	public void SaveBench_DefaultPath_StaysInSandboxWorkspace()
	{
		string path = ShopBenchSaveBench.DefaultPath.Replace('\\', '/');
		StringAssert.Contains("/.agent_workspace/shopbench/", path);
		StringAssert.EndsWith("meta_progress_roundtrip.json", path);
		Assert.AreNotEqual(Path.Combine(Application.persistentDataPath, "meta_progress.json").Replace('\\', '/'), path,
			"the save bench must never default to the game's real meta mirror");
	}

	private static void WithCleanSettlement(Action body)
	{
		string tempDir = Path.Combine(Path.GetTempPath(), "onedeck_shopbench_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		try
		{
			body();
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = null;
			MetaProgressStore.ResetForTests();
			CompendiumUnlockNotice.ClearForTests();
			if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
		}
	}
}
