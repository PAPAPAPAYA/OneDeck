using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pure-static resolver for shop utility passives and baseline growth
/// (plans/plan-utility-passive-shop-pipeline-2026-08-31.md, step 2).
/// All shop-domain bonuses are DERIVED from the player deck composition on
/// demand - no accumulated state, so selling a utility card automatically
/// removes its bonus. The deck-size meter is the single documented exception:
/// it uses a run-persistent purchase counter owned by ShopManager.
/// Baseline growth formulas (step growth: a step lands at session N, 2N, ...;
/// sessionsPerStep = 1 degenerates to the legacy every-session slope):
/// payday = payCheck + incomeGrowthPerStep * (session / sessionsPerIncomeStep);
/// hpMax = hpMaxOg + hpMaxGrowthPerStep * (session / sessionsPerHpMaxStep) + sum(deck HP passives) + HP-meter purchase bonus;
/// deckSize = deckSizeOg + deckSizeGrowthPerStep * (session / sessionsPerDeckSizeStep) + slotPurchases, clamped [1, ceiling].
/// </summary>
public static class UtilityShopBonus
{
	/// <summary>
	/// Step growth: growthPerStep applied every sessionsPerGrowth sessions (integer floor).
	/// session 0..N-1 = 0 steps, N..2N-1 = 1 step, etc. Non-positive growth = 0;
	/// non-positive interval clamps to 1 (every-session slope).
	/// </summary>
	public static int StepGrowth(int session, int growthPerStep, int sessionsPerGrowth)
	{
		if (growthPerStep <= 0) return 0;
		return growthPerStep * (Mathf.Max(0, session) / Mathf.Max(1, sessionsPerGrowth));
	}

	/// <summary>Aggregated utility contribution of a deck. Recompute on every deck change.</summary>
	public class Bonus
	{
		public int paydayBonus;
		public int extraShopOptions;
		public int freeRerolls;
		public int hpMaxBonus;
		/// <summary>ShopOptionChance: slots added to a generated board when its chance roll hits (extraBoardSlotsChancePercent).</summary>
		public int extraBoardSlots;
		/// <summary>ShopOptionChance: per-board roll chance %; 0 or less falls back to DefaultReservedChancePercent at roll time.</summary>
		public int extraBoardSlotsChancePercent;
		public float creatureWaveChancePercent;
		public float spellWaveChancePercent;
		public List<BoardDiscountSpec> boardDiscounts = new List<BoardDiscountSpec>();
		public List<ReservedSlotSpec> reservedSlots = new List<ReservedSlotSpec>();
		public Dictionary<EnumStorage.Rarity, float> rarityWeightMults = new Dictionary<EnumStorage.Rarity, float>();
		public HashSet<string> ownedUtilityTypeIds = new HashSet<string>();
	}

	public class BoardDiscountSpec
	{
		/// <summary>Independent roll per generated board (initial board + every reroll); 0 or less = DefaultReservedChancePercent.</summary>
		public int chancePercent;
		/// <summary>Percent of the card's price taken off; half price = 50. Sibling specs stack, clamped at 100.</summary>
		public int percentOff;
		/// <summary>Owned card this spec came from (one spec per owned card); feeds the roll-feedback outcome attribution.</summary>
		public string sourceCardTypeId;
	}

	/// <summary>Fallback roll chance when a spec's chancePercent is unconfigured (0 or less).</summary>
	public const int DefaultReservedChancePercent = 25;

	/// <summary>
	/// One guaranteed appearance slot. Probability model (2026-09-11 rework): every generated
	/// board (initial board + every reroll) rolls chancePercent once, independently - no
	/// cadence, no pity. chancePercent 0 or less falls back to DefaultReservedChancePercent;
	/// 100 = every board. firstBoardOnly (ODDS deep form) fires on board 0 only and skips the roll.
	/// </summary>
	public class ReservedSlotSpec
	{
		public EnumStorage.UtilityKind kind;
		public EnumStorage.Rarity rarity;
		public EnumStorage.Tag tag;
		/// <summary>ODDS-style predicate: candidate = any utility card; rarity/tag ignored when set.</summary>
		public bool wantsUtilityCard;
		public int chancePercent;
		public bool firstBoardOnly;
		/// <summary>Owned card this spec came from (one spec per owned card); feeds the roll-feedback outcome attribution.</summary>
		public string sourceCardTypeId;
	}

	/// <summary>
	/// Scans the deck and aggregates every utility passive's contribution.
	/// Only deck-resident passives count (isPassive + kind != None); their type ids
	/// feed ownedUtilityTypeIds for the shop-offer dedup.
	/// </summary>
	public static Bonus Compute(IEnumerable<GameObject> deck)
	{
		var bonus = new Bonus();
		if (deck == null) return bonus;
		foreach (var card in deck)
		{
			if (card == null) continue;
			var script = card.GetComponent<CardScript>();
			if (script == null || script.utilityKind == EnumStorage.UtilityKind.None) continue;
			if (!script.isPassive) continue;
			bonus.ownedUtilityTypeIds.Add(script.cardTypeID);
			switch (script.utilityKind)
			{
				case EnumStorage.UtilityKind.HpMax:
					bonus.hpMaxBonus += script.utilityValue;
					break;
				case EnumStorage.UtilityKind.Income:
					bonus.paydayBonus += script.utilityValue;
					break;
				case EnumStorage.UtilityKind.ShopOption:
					bonus.extraShopOptions += script.utilityValue;
					break;
				case EnumStorage.UtilityKind.FreeReroll:
					bonus.freeRerolls += script.utilityValue;
					break;
				case EnumStorage.UtilityKind.RaritySlotU:
				case EnumStorage.UtilityKind.RaritySlotR:
					bonus.reservedSlots.Add(BuildRaritySlotSpec(script));
					break;
				case EnumStorage.UtilityKind.RarityWeight:
					MergeRarityWeightMults(bonus, script);
					break;
				case EnumStorage.UtilityKind.RerollDiscount:
					bonus.boardDiscounts.Add(new BoardDiscountSpec
					{
						chancePercent = script.utilityValue2,
						percentOff = script.utilityValue,
						sourceCardTypeId = script.cardTypeID,
					});
					break;
				case EnumStorage.UtilityKind.OddsUtility:
					// utilityValue2 > 0 marks the deep form: the visit's FIRST board is guaranteed
					// one utility card (utilityValue then unused); v2 = 0 is the per-board chance
					// form (utilityValue = roll percent). Both use the reserved-slot pipeline now.
					if (script.utilityValue2 > 0)
					{
						bonus.reservedSlots.Add(new ReservedSlotSpec
						{
							kind = EnumStorage.UtilityKind.OddsUtility,
							wantsUtilityCard = true,
							chancePercent = 100,
							firstBoardOnly = true,
							sourceCardTypeId = script.cardTypeID,
						});
					}
					else
					{
						bonus.reservedSlots.Add(new ReservedSlotSpec
						{
							kind = EnumStorage.UtilityKind.OddsUtility,
							wantsUtilityCard = true,
							chancePercent = script.utilityValue,
							sourceCardTypeId = script.cardTypeID,
						});
					}
					break;
				case EnumStorage.UtilityKind.ReservedTag:
					bonus.reservedSlots.Add(new ReservedSlotSpec
					{
						kind = EnumStorage.UtilityKind.ReservedTag,
						tag = script.reservedTag,
						chancePercent = script.utilityValue2,
						sourceCardTypeId = script.cardTypeID,
					});
					break;
				case EnumStorage.UtilityKind.RerollCreatureWave:
					bonus.creatureWaveChancePercent += script.utilityValue;
					break;
				case EnumStorage.UtilityKind.RerollSpellWave:
					bonus.spellWaveChancePercent += script.utilityValue;
					break;
				case EnumStorage.UtilityKind.ShopOptionChance:
					// utilityValue = slots granted on a hit, utilityValue2 = per-board roll chance %.
					bonus.extraBoardSlots += Mathf.Max(0, script.utilityValue);
					bonus.extraBoardSlotsChancePercent += script.utilityValue2;
					break;
			}
		}
		return bonus;
	}

	private static ReservedSlotSpec BuildRaritySlotSpec(CardScript script)
	{
		return new ReservedSlotSpec
		{
			kind = script.utilityKind,
			// Guaranteed rarity comes from the KIND, not the utility card's own rarity:
			// RaritySlotU guarantees Uncommon offers, RaritySlotR guarantees Rare offers.
			rarity = script.utilityKind == EnumStorage.UtilityKind.RaritySlotR
				? EnumStorage.Rarity.Rare
				: EnumStorage.Rarity.Uncommon,
			// utilityValue2 carries the per-board roll chance; unconfigured (0 or less, legacy
			// cadence values included) falls back to the default at fire time.
			chancePercent = script.utilityValue2,
			sourceCardTypeId = script.cardTypeID,
		};
	}

	private static void MergeRarityWeightMults(Bonus bonus, CardScript script)
	{
		if (script.utilityRarityWeightMults == null) return;
		foreach (var entry in script.utilityRarityWeightMults)
		{
			if (entry == null || entry.mult <= 0f) continue;
			float current;
			bonus.rarityWeightMults.TryGetValue(entry.rarity, out current);
			bonus.rarityWeightMults[entry.rarity] = (current <= 0f ? 1f : current) * entry.mult;
		}
	}

	/// <summary>Resolves a spec's configured chance percent; unconfigured (0 or less) falls back to the default, 100+ clamps to 100.</summary>
	public static int ChanceOrPercent(int chancePercent)
	{
		return chancePercent > 0 ? Mathf.Min(100, chancePercent) : DefaultReservedChancePercent;
	}

	/// <summary>
	/// Rolls every board discount spec once (per generated board - initial board and every
	/// reroll) and returns the summed percent-off, clamped to [0, 100]. Pure: pass the injected
	/// System.Random for determinism.
	/// </summary>
	/// <summary>
	/// Rolls every board discount spec once (per generated board - initial board and every
	/// reroll) and returns the summed percent-off, clamped to [0, 100]. Pure: pass the injected
	/// System.Random for determinism. When <paramref name="outcomes"/> is non-null, each spec
	/// with a genuinely probabilistic chance (effective in (0,100)) appends a
	/// ShopBoardPipeline.RollOutcome (attempted=true, fired=hit) for the shop roll feedback -
	/// the draws themselves are unchanged either way.
	/// </summary>
	public static int RollBoardDiscountOffPercent(Bonus bonus, System.Random rng, List<ShopBoardPipeline.RollOutcome> outcomes = null)
	{
		if (bonus == null || bonus.boardDiscounts == null || bonus.boardDiscounts.Count == 0 || rng == null) return 0;
		int total = 0;
		foreach (var spec in bonus.boardDiscounts)
		{
			if (spec == null) continue;
			int effective = ChanceOrPercent(spec.chancePercent);
			bool hit = rng.NextDouble() * 100.0 < effective;
			if (outcomes != null && effective > 0 && effective < 100)
			{
				outcomes.Add(new ShopBoardPipeline.RollOutcome
				{
					kind = EnumStorage.UtilityKind.RerollDiscount,
					sourceCardTypeId = spec.sourceCardTypeId,
					attempted = true,
					fired = hit,
				});
			}
			if (hit)
			{
				total += Mathf.Clamp(spec.percentOff, 0, 100);
			}
		}
		return Mathf.Clamp(total, 0, 100);
	}

	/// <summary>
	/// Gold off for a price under a percent-off discount, HALF PRICE ROUNDS UP:
	/// pay = Ceil(price * (100 - percent) / 100), off = price - pay (3 @ 50% -> pay 2, off 1).
	/// </summary>
	public static int GoldOffForPercent(int price, int percentOff)
	{
		if (price <= 0 || percentOff <= 0) return 0;
		int clamped = Mathf.Clamp(percentOff, 0, 100);
		int pay = Mathf.CeilToInt(price * (100 - clamped) / 100f);
		return price - pay;
	}

	/// <param name="metaIncomeBonus">Permanent 收入增加 tiers (plan E4) - additive on every payday.</param>
	public static int ComputePayday(int payCheckBase, int sessionNum, int incomeGrowthPerStep, int sessionsPerIncomeStep, Bonus bonus, int metaIncomeBonus = 0)
	{
		return payCheckBase + StepGrowth(sessionNum, incomeGrowthPerStep, sessionsPerIncomeStep) + (bonus != null ? bonus.paydayBonus : 0) + Mathf.Max(0, metaIncomeBonus);
	}

	/// <param name="purchaseBonus">Accumulated max-HP bonus from self-exile meter purchases (HpMaxIncreaseEffect); survives the deck recompute by design.</param>
	/// <param name="metaHpBonus">Permanent 生命上限 tiers (plan E4) - an INPUT, never a one-shot write: the shop recomputes hpMax on every entry / buy / sell.</param>
	public static int ComputeHpMax(int hpMaxOg, int sessionNum, int hpMaxGrowthPerStep, int sessionsPerHpMaxStep, Bonus bonus, int purchaseBonus = 0, int metaHpBonus = 0)
	{
		return hpMaxOg + StepGrowth(sessionNum, hpMaxGrowthPerStep, sessionsPerHpMaxStep) + (bonus != null ? bonus.hpMaxBonus : 0) + Mathf.Max(0, purchaseBonus) + Mathf.Max(0, metaHpBonus);
	}

	/// <summary>
	/// How many ladder thresholds the milestone counter G has reached (each reached value
	/// contributes +1). Null or empty ladder = 0. Shared by the slot-grant ladder
	/// (runTierStartGames) and the slot-ceiling ladder (slotCeilingGames) - user ruling 2026-12-15.
	/// </summary>
	public static int MilestoneBonus(int concludedRuns, int[] tierStartGames)
	{
		if (tierStartGames == null || tierStartGames.Length == 0) return 0;
		int g = Mathf.Max(0, concludedRuns);
		int reached = 0;
		foreach (int threshold in tierStartGames)
		{
			if (threshold <= g) reached++;
		}
		return reached;
	}

	public static int ComputeDeckSize(int deckSizeOg, int sessionNum, int deckSizeGrowthPerStep, int sessionsPerDeckSizeStep, int slotPurchases, int ceiling, int milestoneBonus = 0)
	{
		int value = deckSizeOg + StepGrowth(sessionNum, deckSizeGrowthPerStep, sessionsPerDeckSizeStep) + Mathf.Max(0, slotPurchases) + Mathf.Max(0, milestoneBonus);
		return Mathf.Clamp(value, 1, Mathf.Max(1, ceiling));
	}

	public static int GetDeckSlotPrice(int basePrice, int priceStepPerPurchase, int purchasesAlreadyMade)
	{
		return basePrice + Mathf.Max(0, priceStepPerPurchase) * Mathf.Max(0, purchasesAlreadyMade);
	}

	/// <summary>
	/// Upgrade-slot cap recompute at shop entry: identical capped-growth math as the deck
	/// size (plans/plan-upgrade-slot-cap-2026-09-30.md). Thin alias keeps call sites readable.
	/// </summary>
	public static int ComputeUpgradeCap(int upgradeCapOg, int sessionNum, int upgradeCapGrowthPerStep, int sessionsPerUpgradeCapStep, int slotPurchases, int ceiling, int milestoneBonus = 0)
	{
		return ComputeDeckSize(upgradeCapOg, sessionNum, upgradeCapGrowthPerStep, sessionsPerUpgradeCapStep, slotPurchases, ceiling, milestoneBonus);
	}

	/// <summary>
	/// Upgrade-slot meter price: identical escalating formula as the deck-slot meter.
	/// </summary>
	public static int GetUpgradeSlotPrice(int basePrice, int priceStepPerPurchase, int purchasesAlreadyMade)
	{
		return GetDeckSlotPrice(basePrice, priceStepPerPurchase, purchasesAlreadyMade);
	}

	/// <summary>
	/// Reroll meter price: base + step per paid reroll already used this shop visit
	/// (plans/plan-reroll-price-escalation-2026-12-06.md). Same escalating formula as the
	/// deck-slot meter; free rerolls never advance the paid count (user ruling 2026-12-06).
	/// </summary>
	public static int GetRerollPrice(int basePrice, int priceStepPerPurchase, int paidRerollsThisVisit)
	{
		return GetDeckSlotPrice(basePrice, priceStepPerPurchase, paidRerollsThisVisit);
	}

	/// <summary>
	/// True when this utility passive can ever play the shop roll-feedback animation
	/// (plans/plan-utility-panel-topright-2026-12-05.md step 1): the card carries a genuinely
	/// probabilistic roll parameter, effective chance in (0,100). Judged PER CARD on purpose -
	/// same-kind cards may differ (UTILITY_SLOT_U_1 at 25% animates, UTILITY_SLOT_U_2 at 100%
	/// never does), so the panel sort puts every "can animate" card in the front slots.
	/// Known per-card approximation of the summed per-kind rolls: two same-kind cards at
	/// 60%+60% clamp to a guaranteed hit (never recorded, never animates) while both still
	/// sort as capable - accepted, the front-slot patch prefers "can animate" over "will
	/// animate". Parameter mapping mirrors Compute's consumption exactly:
	/// - RerollCreatureWave / RerollSpellWave: raw utilityValue (wave sums clamp at the roll
	///   site; no ChanceOrPercent fallback applies per card).
	/// - ShopOptionChance: utilityValue > 0 required (zero granted slots never roll,
	///   ShopBoardPipeline chanceExtraSlots gate) plus ChanceOrPercent(utilityValue2).
	/// - OddsUtility: utilityValue2 > 0 marks the deep form (board-0 guaranteed hit, no
	///   per-board roll) -> false; the chance form reads UTILITY VALUE, not value2
	///   (2026-12-06 audit), via ChanceOrPercent.
	/// - ReservedTag / RaritySlotU / RaritySlotR / RerollDiscount: ChanceOrPercent(utilityValue2).
	/// - Deterministic kinds (Income, FreeReroll, RarityWeight, HpMax, ShopOption, None): false.
	/// </summary>
	public static bool IsRollFeedbackCapable(CardScript script)
	{
		if (script == null || !script.isPassive) return false;
		switch (script.utilityKind)
		{
			case EnumStorage.UtilityKind.RerollCreatureWave:
			case EnumStorage.UtilityKind.RerollSpellWave:
				return InRollRange(script.utilityValue);
			case EnumStorage.UtilityKind.ShopOptionChance:
				return script.utilityValue > 0 && InRollRange(ChanceOrPercent(script.utilityValue2));
			case EnumStorage.UtilityKind.OddsUtility:
				return script.utilityValue2 <= 0 && InRollRange(ChanceOrPercent(script.utilityValue));
			case EnumStorage.UtilityKind.ReservedTag:
			case EnumStorage.UtilityKind.RaritySlotU:
			case EnumStorage.UtilityKind.RaritySlotR:
			case EnumStorage.UtilityKind.RerollDiscount:
				return InRollRange(ChanceOrPercent(script.utilityValue2));
			default:
				return false;
		}
	}

	/// <summary>Genuinely probabilistic band shared by IsRollFeedbackCapable: exclusive of both ends.</summary>
	private static bool InRollRange(int chancePercent)
	{
		return chancePercent > 0 && chancePercent < 100;
	}
}
