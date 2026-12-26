using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>Editable inputs for one Utility-tab computation (defaults mirror the GameScene ShopManager values).</summary>
public sealed class ShopBenchUtilityInputs
{
	public int Seed = 1;
	public int SessionNum = 1;
	public int BoardIndex = 0;

	public int CombatSlots = 3;
	public int UtilitySlots = 3;
	public bool MixedPool = true;
	public float UtilityBoardChancePercent = 10f;
	public bool DeckSizeAtCeiling;
	public bool UpgradeCapAtCeiling;
	public bool ForceRare;

	public int PayCheckBase = 12;
	public int IncomeGrowthPerStep = 2;
	public int SessionsPerIncomeStep = 1;
	public int HpMaxOg = 25;
	public int HpMaxGrowthPerStep = 2;
	public int SessionsPerHpMaxStep = 1;
	public int HpMaxPurchaseBonus = 0;
	public int DeckSizeOg = 2;
	public int DeckSizeGrowthPerStep = 1;
	public int SessionsPerDeckSizeStep = 1;
	public int SlotPurchases = 0;
	public int DeckSizeCeiling = 10;
	public int DeckSlotBasePrice = 4;
	public int DeckSlotPriceStep = 4;
	public int UpgradeCapOg = 2;
	public int UpgradeCapGrowthPerStep = 1;
	public int SessionsPerUpgradeCapStep = 1;
	public int UpgradeSlotPurchases = 0;
	public int UpgradeCapCeiling = 10;
	public int UpgradeSlotBasePrice = 4;
	public int UpgradeSlotPriceStep = 2;
	public int RerollBasePrice = 2;
	public int RerollPriceStep = 1;
	public int PaidRerollsThisVisit = 0;
	public int MetaHpBonus = 0;
	public int MetaIncomeBonus = 0;
}

/// <summary>The derived shop numbers that consume a UtilityShopBonus.Bonus.</summary>
public sealed class ShopBenchDerivedNumbers
{
	public int Payday;
	public int HpMax;
	public int DeckSize;
	public int UpgradeCap;
	public int DeckSlotPrice;
	public int UpgradeSlotPrice;
	public int RerollPrice;
}

/// <summary>One seeded ShopBoardPipeline.GenerateBoard run, flattened for display.</summary>
public sealed class ShopBenchBoardPreview
{
	public List<string> CardTypeIds = new List<string>();
	public bool IsUtilityBoard;
	public bool PityForced;
	public List<string> RollOutcomes = new List<string>();
	public string Error = "";
}

/// <summary>
/// Pure-logic Utility sandbox: an owned-utility deck (cardTypeID -> copies) plus the computed
/// Bonus, derived numbers and one seeded board preview. No scene object is created.
/// </summary>
public sealed class ShopBenchUtilityState
{
	public ShopBenchUtilityInputs Inputs = new ShopBenchUtilityInputs();
	public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
	public UtilityShopBonus.Bonus Bonus { get; private set; }
	public ShopBenchDerivedNumbers Numbers { get; private set; }
	public ShopBenchBoardPreview Board { get; private set; }
	public string LastError { get; private set; } = "";

	public ShopBenchUtilityState()
	{
		Bonus = new UtilityShopBonus.Bonus();
		Numbers = new ShopBenchDerivedNumbers();
		Board = new ShopBenchBoardPreview();
	}

	public int Count(string cardTypeId)
	{
		int count;
		return Counts.TryGetValue(cardTypeId, out count) ? count : 0;
	}

	public void Add(string cardTypeId, int copies = 1)
	{
		if (copies <= 0) return;
		if (ShopBenchCatalog.Find(cardTypeId) == null)
			throw new ArgumentException("Unknown shop utility card: " + cardTypeId);
		Counts[cardTypeId] = Count(cardTypeId) + copies;
	}

	public bool Remove(string cardTypeId, int copies = 1)
	{
		int current = Count(cardTypeId);
		if (current <= 0 || copies <= 0) return false;
		int next = Math.Max(0, current - copies);
		if (next == 0) Counts.Remove(cardTypeId);
		else Counts[cardTypeId] = next;
		return true;
	}

	public void SetCount(string cardTypeId, int count)
	{
		if (count <= 0)
		{
			Counts.Remove(cardTypeId);
			return;
		}
		Counts[cardTypeId] = count;
	}

	public void Clear()
	{
		Counts.Clear();
	}

	/// <summary>Deck-resident utility prefabs, sorted by type id then repeated by copy count.</summary>
	public List<GameObject> BuildDeck()
	{
		var deck = new List<GameObject>();
		var ids = new List<string>(Counts.Keys);
		ids.Sort(StringComparer.Ordinal);
		foreach (string id in ids)
		{
			ShopBenchUtilityInfo info = ShopBenchCatalog.Find(id);
			if (info == null || info.Prefab == null) continue;
			int count = Counts[id];
			for (int i = 0; i < count; i++) deck.Add(info.Prefab);
		}
		return deck;
	}

	public void Recompute()
	{
		LastError = "";
		try
		{
			Bonus = UtilityShopBonus.Compute(BuildDeck());
			Numbers = ComputeNumbers(Inputs, Bonus);
			Board = BuildBoardPreview(Inputs, Bonus);
		}
		catch (Exception ex)
		{
			LastError = ex.GetType().Name + ": " + ex.Message;
		}
	}

	public static ShopBenchDerivedNumbers ComputeNumbers(ShopBenchUtilityInputs i, UtilityShopBonus.Bonus bonus)
	{
		if (i == null) i = new ShopBenchUtilityInputs();
		if (bonus == null) bonus = new UtilityShopBonus.Bonus();
		var numbers = new ShopBenchDerivedNumbers();
		numbers.Payday = UtilityShopBonus.ComputePayday(i.PayCheckBase, i.SessionNum, i.IncomeGrowthPerStep,
			i.SessionsPerIncomeStep, bonus, i.MetaIncomeBonus);
		numbers.HpMax = UtilityShopBonus.ComputeHpMax(i.HpMaxOg, i.SessionNum, i.HpMaxGrowthPerStep,
			i.SessionsPerHpMaxStep, bonus, i.HpMaxPurchaseBonus, i.MetaHpBonus);
		numbers.DeckSize = UtilityShopBonus.ComputeDeckSize(i.DeckSizeOg, i.SessionNum, i.DeckSizeGrowthPerStep,
			i.SessionsPerDeckSizeStep, i.SlotPurchases, i.DeckSizeCeiling);
		numbers.UpgradeCap = UtilityShopBonus.ComputeUpgradeCap(i.UpgradeCapOg, i.SessionNum, i.UpgradeCapGrowthPerStep,
			i.SessionsPerUpgradeCapStep, i.UpgradeSlotPurchases, i.UpgradeCapCeiling);
		numbers.DeckSlotPrice = UtilityShopBonus.GetDeckSlotPrice(i.DeckSlotBasePrice, i.DeckSlotPriceStep, i.SlotPurchases);
		numbers.UpgradeSlotPrice = UtilityShopBonus.GetUpgradeSlotPrice(i.UpgradeSlotBasePrice, i.UpgradeSlotPriceStep, i.UpgradeSlotPurchases);
		numbers.RerollPrice = UtilityShopBonus.GetRerollPrice(i.RerollBasePrice, i.RerollPriceStep, i.PaidRerollsThisVisit);
		return numbers;
	}

	public static ShopBenchBoardPreview BuildBoardPreview(ShopBenchUtilityInputs i, UtilityShopBonus.Bonus bonus)
	{
		if (i == null) i = new ShopBenchUtilityInputs();
		if (bonus == null) bonus = new UtilityShopBonus.Bonus();
		var preview = new ShopBenchBoardPreview();
		DeckSO pool = ShopBenchCatalog.LoadShopPool();
		if (pool == null || pool.deck == null || pool.deck.Count == 0)
		{
			preview.Error = "ShopPoolRef.asset is missing or empty.";
			return preview;
		}
		ShopRarityWeightSO weights = ShopBenchCatalog.LoadBaseRarityWeights();
		var rng = new System.Random(i.Seed);
		int extra = Math.Max(0, bonus.extraShopOptions);
		ShopBoardPipeline.BoardResult result = ShopBoardPipeline.GenerateBoard(
			pool.deck,
			cs => WeightOf(cs, weights, bonus),
			bonus,
			i.BoardIndex,
			i.UtilityBoardChancePercent,
			i.CombatSlots + extra,
			i.UtilitySlots + extra,
			i.MixedPool,
			i.DeckSizeAtCeiling,
			rng,
			i.UpgradeCapAtCeiling,
			i.ForceRare);
		preview.IsUtilityBoard = result.isUtilityBoard;
		preview.PityForced = result.pityForced;
		foreach (GameObject card in result.cards)
		{
			if (card == null) continue;
			CardScript script = card.GetComponent<CardScript>();
			preview.CardTypeIds.Add(script != null ? script.cardTypeID : card.name);
		}
		foreach (ShopBoardPipeline.RollOutcome outcome in result.rollOutcomes)
		{
			if (outcome == null) continue;
			preview.RollOutcomes.Add(outcome.kind + " " + (outcome.sourceCardTypeId ?? "") + " attempted=" + outcome.attempted + " fired=" + outcome.fired);
		}
		return preview;
	}

	/// <summary>The ShopManager WeightOf formula: rarity base weight * card multiplier * Bonus per-rarity multiplier.</summary>
	private static float WeightOf(CardScript script, ShopRarityWeightSO weights, UtilityShopBonus.Bonus bonus)
	{
		if (script == null) return 0f;
		float weight = weights != null ? weights.GetWeight(script.rarity) : 1f;
		weight *= script.shopRollWeightMultiplier;
		float mult;
		if (bonus.rarityWeightMults != null && bonus.rarityWeightMults.TryGetValue(script.rarity, out mult) && mult > 0f)
			weight *= mult;
		return weight;
	}
}

/// <summary>Pure-logic victory-settlement sandbox: a MetaProgress, a seeded RNG and the pending MetaSettleSession.</summary>
public sealed class ShopBenchMetaState
{
	public MetaConfigSO Config { get; private set; }
	public List<MetaCardRef> Pool { get; private set; }
	public MetaProgress Progress;
	public MetaSettleSession Session;
	public MetaRunEndResult LastRunEnd;
	public System.Random Rng;
	public int Seed;
	public string LastError { get; private set; } = "";

	public ShopBenchMetaState(int seed = 1)
	{
		Seed = seed;
		Config = ShopBenchCatalog.LoadMetaConfig();
		Pool = ShopBenchCatalog.BuildMetaPool();
		Progress = new MetaProgress();
		Rng = new System.Random(seed);
	}

	public bool IsReady
	{
		get { return Config != null && Pool != null && Pool.Count > 0; }
	}

	public void ResetSandbox(int seed = -1)
	{
		if (seed >= 0) Seed = seed;
		Progress = new MetaProgress();
		Session = null;
		LastRunEnd = null;
		Rng = new System.Random(Seed);
		LastError = "";
	}

	public void ResetRng()
	{
		Rng = new System.Random(Seed);
	}

	public MetaRunEndResult ApplyRunEnd(int wins, int losses, int target, int games)
	{
		if (!IsReady) throw new InvalidOperationException("MetaConfig or the shop pool is missing.");
		LastError = "";
		MetaRunEndResult result = MetaSettleService.ApplyRunEnd(Progress, Pool, Config, wins, losses, target, games, Rng, false);
		LastRunEnd = result;
		Session = result.session;
		return result;
	}

	public List<string> Claim(int offerIndex)
	{
		if (Session == null) throw new InvalidOperationException("No settlement session. Run ApplyRunEnd first.");
		return MetaSettleService.ClaimPick(Session, Progress, Pool, Config, offerIndex, Rng);
	}

	public List<MetaOffer> CurrentRow()
	{
		if (Session == null || Session.AllClaimed) return null;
		return Session.Picks[Session.CurrentPick].Row;
	}
}

/// <summary>Result of one Save/Load round-trip through MetaProgressStore's temp-file override.</summary>
public sealed class ShopBenchSaveResult
{
	public string Path = "";
	public string Json = "";
	public bool ReloadMatches;
	public List<string> Differences = new List<string>();
	public string Error = "";
}

/// <summary>
/// Save bench: writes the bench MetaProgress through the real MetaProgressStore.Save/Load pair while
/// OverrideFilePathForTests points at a sandbox file, then restores the store's previous state.
/// The real persistent mirror path is never written.
/// </summary>
public static class ShopBenchSaveBench
{
	public static string DefaultPath
	{
		get
		{
			string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
			return Path.Combine(root, ".agent_workspace", "shopbench", "meta_progress_roundtrip.json");
		}
	}

	public static ShopBenchSaveResult RoundTrip(MetaProgress progress, string path)
	{
		var result = new ShopBenchSaveResult { Path = path ?? "" };
		if (progress == null)
		{
			result.Error = "progress is null";
			return result;
		}
		if (string.IsNullOrEmpty(path))
		{
			result.Error = "path is empty";
			return result;
		}

		string previousOverride = MetaProgressStore.OverrideFilePathForTests;
		MetaSettleSession previousPending = MetaProgressStore.PendingSettlement;
		MetaProgress previousProgress = MetaProgressStore.Current;
		try
		{
			string directory = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
			MetaProgressStore.OverrideFilePathForTests = path;
			MetaProgressStore.Replace(progress);
			MetaProgressStore.Save();
			if (!File.Exists(path))
			{
				result.Error = "MetaProgressStore.Save() did not create " + path;
				return result;
			}
			result.Json = File.ReadAllText(path);
			// Re-setting the override clears MetaProgressStore's loaded/current cache, so Load() must read the file back.
			MetaProgressStore.OverrideFilePathForTests = path;
			MetaProgressStore.Load();
			MetaProgress reloaded = MetaProgressStore.Current;
			Compare(progress, reloaded, result.Differences);
			result.ReloadMatches = result.Differences.Count == 0;
		}
		catch (Exception ex)
		{
			result.Error = ex.GetType().Name + ": " + ex.Message;
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = previousOverride;
			if (previousProgress != null) MetaProgressStore.Replace(previousProgress);
			MetaProgressStore.PendingSettlement = previousPending;
		}
		return result;
	}

	public static void Compare(MetaProgress expected, MetaProgress actual, List<string> differences)
	{
		if (expected == null || actual == null)
		{
			differences.Add("progress is null (expected=" + (expected != null) + " actual=" + (actual != null) + ")");
			return;
		}
		if (Math.Abs(expected.careerXp - actual.careerXp) > 1e-4f)
			differences.Add("careerXp expected " + expected.careerXp + " got " + actual.careerXp);
		if (expected.picksGranted != actual.picksGranted)
			differences.Add("picksGranted expected " + expected.picksGranted + " got " + actual.picksGranted);
		foreach (string id in expected.owned)
			if (!actual.owned.Contains(id)) differences.Add("owned missing " + id);
		foreach (string id in actual.owned)
			if (!expected.owned.Contains(id)) differences.Add("owned unexpected " + id);
		var keys = new HashSet<string>(expected.metaTiers.Keys);
		foreach (string key in actual.metaTiers.Keys) keys.Add(key);
		foreach (string key in keys)
		{
			int want = expected.MetaTier(key);
			int got = actual.MetaTier(key);
			if (want != got) differences.Add("metaTier " + key + " expected " + want + " got " + got);
		}
	}

	/// <summary>Reads a mirror file through MetaProgressStore (missing/corrupt = empty progress) and restores the store.</summary>
	public static MetaProgress LoadThroughStore(string path, out string error)
	{
		error = "";
		string previousOverride = MetaProgressStore.OverrideFilePathForTests;
		MetaSettleSession previousPending = MetaProgressStore.PendingSettlement;
		MetaProgress previousProgress = MetaProgressStore.Current;
		try
		{
			MetaProgressStore.OverrideFilePathForTests = path;
			MetaProgressStore.Load();
			return MetaProgressStore.Current;
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name + ": " + ex.Message;
			return new MetaProgress();
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = previousOverride;
			if (previousProgress != null) MetaProgressStore.Replace(previousProgress);
			MetaProgressStore.PendingSettlement = previousPending;
		}
	}
}

/// <summary>Plain-text report and diff helpers shared by the Shop &amp; Save Bench window and tests.</summary>
public static class ShopBenchReport
{
	public static string DescribeUtilityInfo(ShopBenchUtilityInfo info)
	{
		if (info == null) return "(no utility selected)";
		var sb = new StringBuilder();
		sb.AppendLine(info.Label);
		sb.AppendLine("asset: " + info.AssetPath);
		sb.AppendLine("kind=" + info.Kind + " value=" + info.Value + " value2=" + info.Value2
			+ " rarity=" + info.Rarity + " reservedTag=" + info.ReservedTag
			+ " rarity=" + info.Rarity + " shopWeight=" + info.ShopRollWeightMultiplier + " passive=" + info.IsPassive);
		sb.AppendLine("description: " + (info.Description ?? "").Replace("\n", " / "));
		if (info.RarityWeightMults.Count > 0)
		{
			sb.Append("rarityWeightMults:");
			foreach (CardScript.UtilityRarityWeightMult mult in info.RarityWeightMults)
				sb.Append(" " + mult.rarity + " x" + mult.mult);
			sb.AppendLine();
		}
		return sb.ToString().TrimEnd();
	}

	public static string DescribeBonus(UtilityShopBonus.Bonus bonus)
	{
		if (bonus == null) return "(no bonus)";
		var sb = new StringBuilder();
		sb.AppendLine("paydayBonus: " + bonus.paydayBonus);
		sb.AppendLine("hpMaxBonus: " + bonus.hpMaxBonus);
		sb.AppendLine("extraShopOptions: " + bonus.extraShopOptions);
		sb.AppendLine("freeRerolls: " + bonus.freeRerolls);
		sb.AppendLine("extraBoardSlots: " + bonus.extraBoardSlots + "  (chance " + bonus.extraBoardSlotsChancePercent + "%)");
		sb.AppendLine("creatureWaveChancePercent: " + bonus.creatureWaveChancePercent);
		sb.AppendLine("spellWaveChancePercent: " + bonus.spellWaveChancePercent);
		sb.AppendLine("boardDiscounts (" + bonus.boardDiscounts.Count + "):");
		foreach (UtilityShopBonus.BoardDiscountSpec spec in bonus.boardDiscounts)
			sb.AppendLine("  - " + spec.sourceCardTypeId + ": " + spec.percentOff + "% off @ " + spec.chancePercent + "% chance");
		sb.AppendLine("reservedSlots (" + bonus.reservedSlots.Count + "):");
		foreach (UtilityShopBonus.ReservedSlotSpec slot in bonus.reservedSlots)
			sb.AppendLine("  - " + slot.kind + " rarity=" + slot.rarity + " tag=" + slot.tag + " wantsUtilityCard=" + slot.wantsUtilityCard
				+ " chance=" + slot.chancePercent + "% firstBoardOnly=" + slot.firstBoardOnly + " source=" + slot.sourceCardTypeId);
		if (bonus.rarityWeightMults.Count == 0) sb.AppendLine("rarityWeightMults: (none)");
		else
		{
			sb.Append("rarityWeightMults:");
			foreach (KeyValuePair<EnumStorage.Rarity, float> pair in bonus.rarityWeightMults)
				sb.Append(" " + pair.Key + " x" + pair.Value);
			sb.AppendLine();
		}
		sb.AppendLine("ownedUtilityTypeIds (" + bonus.ownedUtilityTypeIds.Count + "): " + string.Join(", ", Sorted(bonus.ownedUtilityTypeIds)));
		return sb.ToString().TrimEnd();
	}

	public static string DescribeNumbers(ShopBenchDerivedNumbers numbers)
	{
		if (numbers == null) return "(no derived numbers)";
		var sb = new StringBuilder();
		sb.AppendLine("payday: " + numbers.Payday);
		sb.AppendLine("hpMax: " + numbers.HpMax);
		sb.AppendLine("deckSize: " + numbers.DeckSize);
		sb.AppendLine("upgradeCap: " + numbers.UpgradeCap);
		sb.AppendLine("deckSlotPrice: " + numbers.DeckSlotPrice);
		sb.AppendLine("upgradeSlotPrice: " + numbers.UpgradeSlotPrice);
		sb.AppendLine("rerollPrice: " + numbers.RerollPrice);
		return sb.ToString().TrimEnd();
	}

	public static string DescribeBoard(ShopBenchBoardPreview board, ShopBenchUtilityInputs inputs)
	{
		if (board == null) return "(no board)";
		var sb = new StringBuilder();
		if (!string.IsNullOrEmpty(board.Error)) sb.AppendLine("error: " + board.Error);
		sb.AppendLine("inputs: seed=" + (inputs != null ? inputs.Seed : 0) + " boardIndex=" + (inputs != null ? inputs.BoardIndex : 0)
			+ " mixedPool=" + (inputs != null && inputs.MixedPool) + " utilityBoardChance=" + (inputs != null ? inputs.UtilityBoardChancePercent : 0));
		sb.AppendLine("isUtilityBoard: " + board.IsUtilityBoard + " | pityForced: " + board.PityForced + " | cards: " + board.CardTypeIds.Count);
		for (int i = 0; i < board.CardTypeIds.Count; i++)
			sb.AppendLine("  " + (i + 1) + ". " + board.CardTypeIds[i]);
		sb.AppendLine("rollOutcomes (" + board.RollOutcomes.Count + "):");
		foreach (string outcome in board.RollOutcomes) sb.AppendLine("  - " + outcome);
		return sb.ToString().TrimEnd();
	}

	public static string DescribeProgress(MetaProgress progress, MetaConfigSO cfg)
	{
		if (progress == null) return "(no progress)";
		var sb = new StringBuilder();
		sb.AppendLine("careerXp: " + progress.careerXp);
		sb.AppendLine("picksGranted: " + progress.picksGranted);
		sb.AppendLine("owned: " + progress.owned.Count);
		var tiers = new List<string>();
		if (cfg != null && cfg.roster != null)
		{
			foreach (MetaRosterEntry entry in cfg.roster)
			{
				if (entry == null) continue;
				tiers.Add(entry.id + " " + progress.MetaTier(entry.id) + "/" + entry.cap);
			}
		}
		sb.AppendLine("metaTiers: " + (tiers.Count > 0 ? string.Join(", ", tiers) : "(no roster)"));
		return sb.ToString().TrimEnd();
	}

	public static string DescribeSession(MetaSettleSession session, MetaProgress progress, MetaConfigSO cfg)
	{
		if (session == null) return "(no settlement session)";
		var sb = new StringBuilder();
		sb.AppendLine("openId: " + session.OpenId + " (base " + session.BaseOpenId + ", revision " + session.RowRevision + ")");
		sb.AppendLine("games: " + session.Games + " | xp: " + session.Xp + " | picksGranted: " + session.PicksGranted
			+ " | firstPickIndex: " + session.FirstPickIndex);
		sb.AppendLine("currentPick: " + session.CurrentPick + " / " + session.Picks.Count
			+ " | allClaimed: " + session.AllClaimed + " | rowWidth: " + (cfg != null ? MetaRollService.RowWidth(session.Snapshot, cfg) : 0));
		for (int p = 0; p < session.Picks.Count; p++)
		{
			MetaSettlePick pick = session.Picks[p];
			sb.AppendLine("pick " + (session.FirstPickIndex + p) + " (" + (pick.Claimed ? "claimed" : "pending") + "):");
			for (int i = 0; i < pick.Row.Count; i++)
				sb.AppendLine("  [" + i + "] " + DescribeOffer(pick.Row[i], progress, cfg));
		}
		return sb.ToString().TrimEnd();
	}

	public static string DescribeOffer(MetaOffer offer, MetaProgress progress, MetaConfigSO cfg)
	{
		if (offer == null) return "(null offer)";
		switch (offer.Kind)
		{
			case MetaOfferKind.Meta:
				var parts = new List<string>();
				foreach (string id in offer.MetaIds)
					parts.Add(id + " (tier " + (progress != null ? progress.MetaTier(id) : 0) + "/" + (cfg != null ? cfg.RosterCap(id) : 0) + ")");
				return "META pack: " + string.Join(" + ", parts);
			case MetaOfferKind.Gold:
				return "GOLD: 1 rare card + mixed fill";
			case MetaOfferKind.Directed:
				return "DIRECTED: " + KindName(offer.DirectedKind);
			default:
				return "MIXED: card pack";
		}
	}

	public static string KindName(int kind)
	{
		switch (kind)
		{
			case MetaRollService.KindReviveAwaken: return "Revive/Awaken";
			case MetaRollService.KindBelieverExile: return "Believer/Exile";
			case MetaRollService.KindCurse: return "Curse";
			case MetaRollService.KindGrave: return "Grave";
			case MetaRollService.KindDeathRattle: return "DeathRattle";
			case MetaRollService.KindEnhance: return "Enhance";
			case MetaRollService.KindEnhanceReaction: return "EnhanceReaction";
			case MetaRollService.KindMultiAttack: return "MultiAttack";
			case MetaRollService.KindPassive: return "Passive";
			case MetaRollService.KindUtility: return "Utility";
			default: return "kind#" + kind;
		}
	}

	public static string DescribePool(MetaConfigSO cfg, List<MetaCardRef> pool, int games, MetaProgress progress)
	{
		if (cfg == null || pool == null) return "(meta pool unavailable)";
		var sb = new StringBuilder();
		MetaActiveSnapshot snap = MetaProgressStore.PendingSettlement != null
			? MetaProgressStore.PendingSettlement.Snapshot
			: MetaActiveSnapshot.Capture(progress != null ? progress.fixedUnlocks : null);
		sb.AppendLine("pool: " + pool.Count + " cards | MetaPoolOpen(snapshot): " + MetaRollService.MetaPoolOpen(snap, cfg)
			+ " | MetaPoolFromGame (ref): " + cfg.metaPoolFromGame);
		sb.AppendLine("RowWidth(snapshot): " + MetaRollService.RowWidth(snap, cfg)
			+ " | DirectedP: " + MetaRollService.DirectedP(progress, cfg)
			+ " | GoldLive(snapshot): " + MetaRollService.GoldLive(snap, progress, pool, cfg));
		sb.AppendLine("hasRemainingPackRewards: " + MetaRollService.HasRemainingPackRewards(progress, pool, cfg));
		return sb.ToString().TrimEnd();
	}

	/// <summary>Line-level before/after diff for the window's Observed changes block.</summary>
	public static List<string> Diff(string before, string after)
	{
		var result = new List<string>();
		string[] a = (before ?? "").Replace("\r\n", "\n").Split('\n');
		string[] b = (after ?? "").Replace("\r\n", "\n").Split('\n');
		var oldLines = new HashSet<string>();
		var newLines = new HashSet<string>();
		foreach (string line in a) oldLines.Add(line);
		foreach (string line in b) newLines.Add(line);
		foreach (string line in b)
			if (line.Trim().Length > 0 && !oldLines.Contains(line)) result.Add("+ " + line);
		foreach (string line in a)
			if (line.Trim().Length > 0 && !newLines.Contains(line)) result.Add("- " + line);
		return result;
	}

	private static List<string> Sorted(IEnumerable<string> values)
	{
		var list = new List<string>(values);
		list.Sort(StringComparer.Ordinal);
		return list;
	}
}
