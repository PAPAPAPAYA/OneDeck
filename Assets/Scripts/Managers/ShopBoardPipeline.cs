using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

	/// <summary>
	/// Pure-static shop board generation pipeline (plans/plan-utility-passive-shop-pipeline-2026-08-31.md, step 3;
	/// probability + mixed-pool rework 2026-09-11: plans/plan-shop-utility-probability-mixedpool-2026-09-11.md).
	/// Split mode (mixedPool = false): 0 board-type roll (combat vs utility board; session table chance;
	/// skipped - always combat - when the classified utility pool is empty) -> 2 wave filters
	/// (creature/spell, combat board generic slots only) -> 3 weighted generic rolls (weight
	/// delegate supplied by ShopManager). Mixed mode (mixedPool = true, ShopManager default): no
	/// board-type roll - utility and combat cards share one merged pool for the generic slots and
	/// utilitySlots is ignored. Reserved guarantee slots are appended on top and never displace
	/// generic slots; each fires via an independent per-board chance roll (no cadence, no pity)
	/// and bypasses rarity weights. A separate global rare pity (2026-12-06) is caller-driven:
	/// forceRare replaces the last generic slot with a uniform rare from the wave-filtered pool;
	/// it never appends a fourth card. ShopOptionChance cards grow the generic slot count when a
/// separate per-board chance roll hits (bonus.extraBoardSlots / extraBoardSlotsChancePercent;
/// unconfigured chance falls back to the default).
	/// Purity rules (2026-09-02 ruling, split mode only): owned utility type ids are excluded from
	/// both pools AND reserved candidates; reserved candidates come from the CLASSIFIED board pool;
	/// deck-size cards are excluded everywhere once the deck-size ceiling is reached. Mixed mode
	/// draws reserved candidates from the merged pool (OddsUtility cards reference-deduped).
	/// Determinism for tests: all randomness flows through the injected System.Random; chance 0/100
	/// and wave 0/100 produce fully deterministic boards.
	/// </summary>
public static class ShopBoardPipeline
{
	/// <summary>
	/// Built-in utility board chance fallback when the caller has no session entry configured.
	/// Scene deserialization wipes ShopManager's list field initializer, so the fallback must
	/// live here rather than on the manager (a missing table silently means 10%).
	/// </summary>
	public const float DefaultUtilityBoardChancePercent = 10f;

	public class BoardResult
	{
		public List<GameObject> cards = new List<GameObject>();
		public bool isUtilityBoard;
		/// <summary>True when the global rare pity replaced the last generic slot with a rare
		/// (2026-12-06). False when no force was requested, the board already had a rare, or
		/// the filtered pool had no rare candidate.</summary>
		public bool pityForced;
		/// <summary>Per-roll attempt/resolve record for the shop roll feedback (step 2 of
		/// plan-utility-panel-topright-2026-12-05). Only genuinely probabilistic rolls appear
		/// here (effective chance in (0,100)); the RNG draw sequence itself is unchanged.</summary>
		public List<RollOutcome> rollOutcomes = new List<RollOutcome>();
	}

	/// <summary>One roll-site attempt. Per-card rolls (reserved/discount) carry
	/// sourceCardTypeId; per-kind sums (waves, extra slots) leave it null.</summary>
	public class RollOutcome
	{
		public EnumStorage.UtilityKind kind;
		public string sourceCardTypeId;
		public bool attempted;
		public bool fired;
	}

	/// <param name="stagedChancePercent">Session-table utility board chance; negative = no config, use DefaultUtilityBoardChancePercent. Ignored in mixed mode.</param>
	/// <param name="mixedPool">True = no board-type split: utility + combat cards share one merged pool (utilitySlots ignored).</param>
	/// <param name="deckSizeAtCeiling">True once deck size hit the static ceiling: deck-size meter cards stop being offered.</param>
	/// <param name="rng">Deterministic shop channel; null = fresh unseeded Random (tests).</param>
	/// <param name="upgradeCapAtCeiling">True once the upgrade cap hit its static ceiling: upgrade-slot meter cards stop being offered. Optional trailing param — the ~45 positional test call sites that stop at rng keep compiling untouched.</param>
	/// <param name="forceRare">Global rare-pity trigger: replace the last generic slot with a uniform rare from the filtered pool (never appends). Optional trailing param; default false keeps every existing call site unchanged.</param>
	/// <param name="utilityGate">Optional extra check for utility passives (target-aware eligibility); null keeps the old pure-pipeline behavior for direct test callers.</param>
	public static BoardResult GenerateBoard(
		IEnumerable<GameObject> fullPool,
		Func<CardScript, float> weightOf,
		UtilityShopBonus.Bonus bonus,
		int boardIndex,
		float stagedChancePercent,
		int combatSlots,
		int utilitySlots,
		bool mixedPool,
		bool deckSizeAtCeiling,
		System.Random rng = null,
		bool upgradeCapAtCeiling = false,
		bool forceRare = false,
		Func<CardScript, bool> utilityGate = null)
	{
		if (rng == null) rng = new System.Random();

		var combatPool = new List<GameObject>();
		var utilityPool = new List<GameObject>();
		ClassifyPools(fullPool, bonus, deckSizeAtCeiling, upgradeCapAtCeiling, combatPool, utilityPool, utilityGate);

		var result = new BoardResult();
		// Wave filters: combat board generic slots only in split mode; merged pool in mixed
		// mode. Reserved slots are unaffected by waves either way.
		List<GameObject> mergedPool = null;
		List<GameObject> genericPool;
		if (mixedPool)
		{
			mergedPool = MergePools(combatPool, utilityPool);
			genericPool = bonus != null ? ApplyWaveFilters(mergedPool, bonus, rng, result.rollOutcomes) : mergedPool;
		}
		else
		{
			float chance = stagedChancePercent < 0f ? DefaultUtilityBoardChancePercent : stagedChancePercent;
			chance = Mathf.Clamp(chance, 0f, 100f);
			// A utility board requires a non-empty utility pool. The pool typically runs dry when
			// every utility passive is owned (own-once rule) AND the deck-size card is ceiling-excluded
			// - from then on the board-type roll falls through to combat so no visit wastes slots
			// on a blank utility board.
			result.isUtilityBoard = utilityPool.Count > 0 && rng.NextDouble() * 100.0 < chance;

			genericPool = result.isUtilityBoard ? utilityPool : combatPool;
			if (!result.isUtilityBoard && bonus != null)
			{
				genericPool = ApplyWaveFilters(genericPool, bonus, rng, result.rollOutcomes);
			}
		}

		// Chance extra slots (ShopOptionChance): independent per-board roll - both board types,
		// both modes - same probability model as reserved slots (no cadence, no pity; unconfigured
		// chance 0 or less falls back to the default). Short-circuit preserved: zero granted
		// slots means NO draw at all, hence no outcome either.
		int chanceExtraSlots = 0;
		if (bonus != null && bonus.extraBoardSlots > 0)
		{
			int extraChance = UtilityShopBonus.ChanceOrPercent(bonus.extraBoardSlotsChancePercent);
			bool extraHit = rng.NextDouble() * 100.0 < extraChance;
			if (extraChance > 0 && extraChance < 100)
			{
				result.rollOutcomes.Add(new RollOutcome { kind = EnumStorage.UtilityKind.ShopOptionChance, attempted = true, fired = extraHit });
			}
			if (extraHit)
			{
				chanceExtraSlots = bonus.extraBoardSlots;
			}
		}

		// Weighted generic rolls. An empty pool yields fewer cards, never a crash.
		int genericSlotCount = mixedPool ? combatSlots : (result.isUtilityBoard ? utilitySlots : combatSlots);
		genericSlotCount += chanceExtraSlots;
		for (int i = 0; i < genericSlotCount; i++)
		{
			GameObject card;
			bool lastGenericSlot = i == genericSlotCount - 1;
			if (forceRare && lastGenericSlot && !ContainsRare(result.cards))
			{
				card = RollRareCandidate(genericPool, rng);
				if (card != null)
				{
					result.pityForced = true;
				}
				else
				{
					// No rare survived the wave filter: keep the slot full and leave the pity
					// counter charged for the next board (ShopManager observes the final board).
					card = RollWeighted(genericPool, weightOf, rng);
				}
			}
			else
			{
				card = RollWeighted(genericPool, weightOf, rng);
			}
			if (card != null) result.cards.Add(card);
		}

		// Reserved guarantee slots, appended last so they never displace generic slots.
		// Rarity/tag candidates come from the CLASSIFIED board pool (board purity, 2026-09-02
		// ruling); utility-card promises (ODDS forms) always draw from the utility pool; mixed
		// mode draws everything from the merged pool. RNG contract unchanged: one chance draw
		// per non-firstBoardOnly spec (regardless of the chance value), zero draws for
		// firstBoardOnly specs; the candidate pipeline runs only on a chance hit (or the
		// board-0 guarantee). Outcomes recorded only for genuinely probabilistic specs.
		if (bonus != null && bonus.reservedSlots != null)
		{
			foreach (var spec in bonus.reservedSlots)
			{
				if (spec == null) continue;
				bool chanceHit;
				bool recordable = false;
				if (spec.firstBoardOnly)
				{
					chanceHit = boardIndex == 0;
				}
				else
				{
					int effective = UtilityShopBonus.ChanceOrPercent(spec.chancePercent);
					chanceHit = rng.NextDouble() * 100.0 < effective;
					recordable = effective > 0 && effective < 100;
				}
				GameObject candidate = null;
				if (chanceHit)
				{
					// Utility-card promises (ODDS forms) draw from the utility pool on any board -
					// the combat pool only holds OddsUtility-kind cards, which would starve the
					// guarantee. Everything else keeps the classified board pool (board purity).
					List<GameObject> specPool = mixedPool
						? mergedPool
						: (spec.wantsUtilityCard ? utilityPool : (result.isUtilityBoard ? utilityPool : combatPool));
					candidate = RollReservedCandidate(specPool, spec, rng);
					// Utility-board drought (small pool; utility passives are own-once): don't force
					// the rarity/tag - fall back to a normal weighted roll of any utility card.
					// Combat and mixed boards keep skip-on-empty (no utility board to backfill from).
					if (candidate == null && !mixedPool && result.isUtilityBoard)
					{
						candidate = RollWeighted(utilityPool, weightOf, rng);
					}
					if (candidate != null) result.cards.Add(candidate);
				}
				// Misses record too - the missed attempt is exactly what the feedback shake plays.
				if (recordable)
				{
					result.rollOutcomes.Add(new RollOutcome
					{
						kind = spec.kind,
						sourceCardTypeId = spec.sourceCardTypeId,
						attempted = true,
						fired = candidate != null,
					});
				}
			}
		}

		// DIAG-LOG(2026-09-06): board-type roll + pool classification trace
		// (report: deck-size card allegedly offered on a combat board).
		string combatAnomalies = "";
		foreach (var card in combatPool)
		{
			var script = card.GetComponent<CardScript>();
			if (script != null && ((script.utilityKind != EnumStorage.UtilityKind.None && script.utilityKind != EnumStorage.UtilityKind.OddsUtility) || card.GetComponentInChildren<DeckSizeIncreaseEffect>(true) != null || card.GetComponentInChildren<UpgradeCapIncreaseEffect>(true) != null || card.GetComponentInChildren<HpMaxIncreaseEffect>(true) != null))
			{
				combatAnomalies += script.cardTypeID + " ";
			}
		}
		var boardIdList = new List<string>();
		foreach (var card in result.cards)
		{
			var boardScript = card != null ? card.GetComponent<CardScript>() : null;
			boardIdList.Add(boardScript != null ? boardScript.cardTypeID : "null");
		}
		int fullPoolCount = (fullPool as System.Collections.ICollection)?.Count ?? -1;
		TestManager.Log("[ShopBoard] board#" + boardIndex
			+ " type=" + (result.isUtilityBoard ? "UTILITY" : "COMBAT")
			+ (mixedPool
				? " MIXED"
				: " utilityChance=" + Mathf.Clamp(stagedChancePercent < 0f ? DefaultUtilityBoardChancePercent : stagedChancePercent, 0f, 100f).ToString("F0") + "%")
			+ " fullPool=" + fullPoolCount
			+ " combatPool=" + combatPool.Count + " utilityPool=" + utilityPool.Count
			+ " genericPool=" + genericPool.Count
			+ " chanceExtraSlots=" + chanceExtraSlots
			+ (combatAnomalies.Length > 0 ? " ANOMALY_IN_COMBAT_POOL=[" + combatAnomalies.TrimEnd() + "]" : " combatPoolClean")
			+ " board=[" + string.Join(", ", boardIdList) + "]");

		return result;
	}

	/// <summary>
	/// Board-split classification: utility kinds (except OddsUtility), deck-size cards,
	/// upgrade-slot meter cards and HP-max meter cards are utility-board-only; OddsUtility is
	/// exempt and may appear on both boards; everything else is combat-pool. Owned utility type
	/// ids are removed before classification, so they leave both pools. Each meter card family
	/// is ceiling-excluded by its own ceiling flag (the HP-max meter has no ceiling).
	/// </summary>
	private static void ClassifyPools(IEnumerable<GameObject> fullPool, UtilityShopBonus.Bonus bonus, bool deckSizeAtCeiling, bool upgradeCapAtCeiling, List<GameObject> combatPool, List<GameObject> utilityPool, Func<CardScript, bool> utilityGate = null)
	{
		if (fullPool == null) return;
		foreach (var card in fullPool)
		{
			if (card == null) continue;
			var script = card.GetComponent<CardScript>();
			if (script == null) continue;
			// The deck-size effect may live on a child GameObject (IncreaseDeckSizeLite prefab):
			// a root-only GetComponent misses it and misclassifies the card into the combat pool.
			bool isDeckSlotCard = script.GetComponentInChildren<DeckSizeIncreaseEffect>(true) != null;
			bool isUpgradeCapCard = script.GetComponentInChildren<UpgradeCapIncreaseEffect>(true) != null;
			bool isHpMaxCard = script.GetComponentInChildren<HpMaxIncreaseEffect>(true) != null;
			if (deckSizeAtCeiling && isDeckSlotCard) continue;
			if (upgradeCapAtCeiling && isUpgradeCapCard) continue;
			if (bonus != null && bonus.ownedUtilityTypeIds != null && bonus.ownedUtilityTypeIds.Contains(script.cardTypeID)) continue;
			if (utilityGate != null && script.IsUtilityPassive && script.utilityKind != EnumStorage.UtilityKind.None && !utilityGate(script))
			{
				TestManager.Log("[ShopBoard] gated-out utility " + script.cardTypeID + " (no live target group)");
				continue;
			}

			bool utilityOnly = (script.utilityKind != EnumStorage.UtilityKind.None && script.utilityKind != EnumStorage.UtilityKind.OddsUtility) || isDeckSlotCard || isUpgradeCapCard || isHpMaxCard;
			if (utilityOnly)
			{
				utilityPool.Add(card);
			}
			else
			{
				combatPool.Add(card);
				if (script.utilityKind == EnumStorage.UtilityKind.OddsUtility) utilityPool.Add(card);
			}
		}
	}

	/// <summary>
	/// Mixed-pool merge of the classified pools. OddsUtility cards sit in BOTH pools by
	/// classification (board exemption), so the merge reference-dedups to keep their roll
	/// weight from doubling.
	/// </summary>
	private static List<GameObject> MergePools(List<GameObject> combatPool, List<GameObject> utilityPool)
	{
		var merged = new List<GameObject>(combatPool);
		var seen = new HashSet<GameObject>(combatPool);
		foreach (var card in utilityPool)
		{
			if (seen.Add(card)) merged.Add(card);
		}
		return merged;
	}

	/// <summary>
	/// Creature/spell wave roll. Both families held: creature is judged first and wins on a hit;
	/// the spell wave is only rolled on a creature miss (so a creature hit leaves the spell wave
	/// UNATTEMPTED - no outcome, no shake). An empty filtered pool falls back to the unfiltered
	/// pool so a wave can never blank the shop. Draws are unconditional per family (RNG sequence
	/// preserved); outcomes are recorded only when the effective chance is genuinely
	/// probabilistic, in (0,100).
	/// </summary>
	private static List<GameObject> ApplyWaveFilters(List<GameObject> combatPool, UtilityShopBonus.Bonus bonus, System.Random rng, List<RollOutcome> outcomes)
	{
		if (combatPool.Count == 0) return combatPool;
		float creatureChance = Mathf.Clamp(bonus.creatureWaveChancePercent, 0f, 100f);
		bool creatureHit = rng.NextDouble() * 100.0 < creatureChance;
		if (creatureChance > 0f && creatureChance < 100f)
		{
			outcomes.Add(new RollOutcome { kind = EnumStorage.UtilityKind.RerollCreatureWave, attempted = true, fired = creatureHit });
		}
		if (creatureHit)
		{
			var creatures = combatPool.FindAll(c => c.GetComponent<CardScript>().IsCreature);
			return creatures.Count > 0 ? creatures : combatPool;
		}
		float spellChance = Mathf.Clamp(bonus.spellWaveChancePercent, 0f, 100f);
		bool spellHit = rng.NextDouble() * 100.0 < spellChance;
		if (spellChance > 0f && spellChance < 100f)
		{
			outcomes.Add(new RollOutcome { kind = EnumStorage.UtilityKind.RerollSpellWave, attempted = true, fired = spellHit });
		}
		if (spellHit)
		{
			// Spell wave = 现象 pool: CardType.None only; tokens (RIFT/JU_ON) excluded (2026-09-15).
			var nonCreatures = combatPool.FindAll(c => c.GetComponent<CardScript>().cardType == EnumStorage.CardType.None);
			return nonCreatures.Count > 0 ? nonCreatures : combatPool;
		}
		return combatPool;
	}

	/// <summary>Uniform rare pick from the already-filtered generic pool; bypasses weights.
	/// Null when the filtered pool has no rare (caller falls back to a normal weighted roll).</summary>
	private static GameObject RollRareCandidate(List<GameObject> pool, System.Random rng)
	{
		var candidates = new List<GameObject>();
		foreach (var card in pool)
		{
			var script = card != null ? card.GetComponent<CardScript>() : null;
			if (script != null && script.rarity == EnumStorage.Rarity.Rare) candidates.Add(card);
		}
		if (candidates.Count == 0) return null;
		return candidates[rng.Next(candidates.Count)];
	}

	/// <summary>True if any card already rolled onto this board is rare (generic slots only
	/// at the point the pity checks it).</summary>
	private static bool ContainsRare(List<GameObject> cards)
	{
		foreach (var card in cards)
		{
			var script = card != null ? card.GetComponent<CardScript>() : null;
			if (script != null && script.rarity == EnumStorage.Rarity.Rare) return true;
		}
		return false;
	}

	private static GameObject RollWeighted(List<GameObject> pool, Func<CardScript, float> weightOf, System.Random rng)
	{
		if (pool == null || pool.Count == 0) return null;
		float total = 0f;
		foreach (var card in pool)
		{
			float w = GetWeight(card, weightOf);
			if (w > 0f) total += w;
		}
		if (total <= 0f) return null;

		double roll = rng.NextDouble() * total;
		float cumulative = 0f;
		GameObject lastPositive = null;
		foreach (var card in pool)
		{
			float w = GetWeight(card, weightOf);
			if (w <= 0f) continue;
			cumulative += w;
			lastPositive = card;
			if (roll < cumulative) return card;
		}
		return lastPositive; // floating point precision fallback
	}

	private static float GetWeight(GameObject card, Func<CardScript, float> weightOf)
	{
		var script = card.GetComponent<CardScript>();
		if (script == null) return 0f;
		return weightOf != null ? weightOf(script) : 1f;
	}

	/// <summary>
	/// Reserved candidates come from the already-classified board pool (owned-utility dedup and
	/// the deck-size ceiling exclusion are baked into the classification), by predicate: rarity
	/// slots by spec.rarity, tag slots by myTags, ODDS-style slots (wantsUtilityCard) by
	/// utilityKind. Weights are bypassed - a guarantee is not a weighted roll. No matching
	/// candidate -> null (caller decides skip vs utility fallback).
	/// </summary>
	private static GameObject RollReservedCandidate(List<GameObject> boardPool, UtilityShopBonus.ReservedSlotSpec spec, System.Random rng)
	{
		if (spec.kind == EnumStorage.UtilityKind.ReservedTag && spec.tag == EnumStorage.Tag.None) return null;
		var candidates = new List<GameObject>();
		if (boardPool != null)
		{
			foreach (var card in boardPool)
			{
				var script = card.GetComponent<CardScript>();
				if (script == null) continue;
				bool matches = spec.wantsUtilityCard
					? script.utilityKind != EnumStorage.UtilityKind.None
					: spec.kind == EnumStorage.UtilityKind.ReservedTag
						? script.myTags != null && script.myTags.Contains(spec.tag)
						: script.rarity == spec.rarity;
				if (matches) candidates.Add(card);
			}
		}
		if (candidates.Count == 0) return null;
		return candidates[rng.Next(candidates.Count)];
	}
}
