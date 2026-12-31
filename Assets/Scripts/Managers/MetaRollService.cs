using System;
using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>One pullable card as the roll layer sees it (no Unity objects: pure input).</summary>
	public sealed class MetaCardRef
	{
		public string TypeID;
		public EnumStorage.Rarity Rarity;
		public EnumStorage.Tag[] Tags = Array.Empty<EnumStorage.Tag>();
		public bool IsCombat = true;
		public bool IsUtility;
		public EnumStorage.UtilityKind UtilityKind;
		public EnumStorage.Tag ReservedTag;
		public EnumStorage.Rarity[] WeightRarities = Array.Empty<EnumStorage.Rarity>();
		public bool IsStableTarget = true;
	}

	public enum MetaOfferKind
	{
		Directed,
		Gold,
		Mixed,
		Meta
	}

	/// <summary>One slot of an offer row. DirectedKind indexes MetaRollService kinds; MetaIds lists roster ids.</summary>
	[Serializable]
	public sealed class MetaOffer
	{
		public MetaOfferKind Kind;
		public int DirectedKind = -1;
		public List<string> MetaIds = new List<string>();
	}

	/// <summary>
	/// Frozen view of the obtained fixed unlocks active for a settlement's rolls. Flipping a tile
	/// mid-settlement changes live progress.fixedUnlocks, not this snapshot, so remaining rows
	/// never change width or pool mid-settlement (plan-ftue-unlock-pacing-2026-12-22 §2).
	/// </summary>
	public sealed class MetaActiveSnapshot
	{
		private readonly HashSet<string> _ids;

		private MetaActiveSnapshot(HashSet<string> ids)
		{
			_ids = ids;
		}

		public static MetaActiveSnapshot Capture(IEnumerable<string> fixedUnlockIds)
		{
			var set = new HashSet<string>();
			if (fixedUnlockIds != null)
			{
				foreach (string id in fixedUnlockIds)
					if (MetaFixedUnlockCatalog.IsKnown(id)) set.Add(id);
			}
			return new MetaActiveSnapshot(set);
		}

		public bool Has(string id)
		{
			return id != null && _ids.Contains(id);
		}
	}

	/// <summary>
	/// The outer loop's pure roll/XP layer (docs/OuterLoop_Design_Of_Record.md 4.6, 5, 6.2, 8).
	/// Every knob comes from MetaConfigSO and the RNG from the caller, so the same state + seed always
	/// produce the same row. No Unity objects and no side effects on progress.
	/// </summary>
	public static class MetaRollService
	{
		public const int KindReviveAwaken = 0;
		public const int KindBelieverExile = 1;
		public const int KindCurse = 2;
		public const int KindGrave = 3;
		public const int KindDeathRattle = 4;
		public const int KindEnhance = 5;
		public const int KindEnhanceReaction = 6;
		public const int KindMultiAttack = 7;
		public const int KindPassive = 8;
		public const int KindUtility = 9;
		public const int KindCount = 10;

		// ---------------------------------------------------------------- XP (6.2)

		public static int Need(int n, MetaConfigSO cfg)
		{
			return 1 + (int)Math.Floor(cfg.slope * (n - 1));
		}

		/// <summary>Cumulative XP needed to have been granted n picks.</summary>
		public static int CumNeed(int n, MetaConfigSO cfg)
		{
			int total = 0;
			for (int i = 1; i <= n; i++) total += Need(i, cfg);
			return total;
		}

		/// <summary>Run XP: wins x winXp x the XP-upgrade multiplier + (losses + 0.5 x draws) x lossXp, graded by wins.</summary>
		public static float RunXp(int wins, int losses, int target, MetaProgress progress, MetaConfigSO cfg, int draws = 0)
		{
			float mult = 1f + cfg.xpPerTierBonus * progress.MetaTier("xp");
			float xp = wins * cfg.winXp * mult + (losses + draws * 0.5f) * cfg.lossXp;
			float grade = wins >= target + 2 ? cfg.gradeOverflow : (wins >= target ? cfg.gradeOnTarget : cfg.gradeBelow);
			return xp * grade;
		}

		/// <summary>How many picks a run-end grants: one per threshold the new career total crosses.</summary>
		public static int PicksCrossed(float careerXpAfter, int grantedBefore, MetaConfigSO cfg)
		{
			int n = grantedBefore;
			int crossed = 0;
			while (careerXpAfter >= CumNeed(n + 1, cfg)) { n++; crossed++; }
			return crossed;
		}

		// ---------------------------------------------------------------- row (4.6)

		public static int RowWidth(MetaActiveSnapshot active, MetaConfigSO cfg)
		{
			if (active != null && active.Has(MetaFixedUnlockCatalog.RowWidthId))
				return cfg != null ? cfg.rowWidthWide : 4;
			return cfg != null ? cfg.rowWidth : 3;
		}

		public static float DirectedP(MetaProgress progress, MetaConfigSO cfg)
		{
			return Mathf.Min(cfg.directedCap, cfg.directedChance + cfg.directedPerTier * progress.MetaTier("dir"));
		}

		public static bool GoldLive(MetaActiveSnapshot active, MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg)
		{
			if (active == null || !active.Has(MetaFixedUnlockCatalog.GoldPackId)) return false;
			for (int i = 0; i < pool.Count; i++)
			{
				var c = pool[i];
				if (c.Rarity == EnumStorage.Rarity.Rare && UtilityAvailability.IsPackRewardCandidate(c, progress, pool, cfg)) return true;
			}
			return false;
		}

		/// <summary>Meta offers open once the fixed unlock card fixed_g11_meta_pool is obtained.</summary>
		public static bool MetaPoolOpen(MetaActiveSnapshot active, MetaConfigSO cfg)
		{
			return active != null && active.Has(MetaFixedUnlockCatalog.MetaPoolId);
		}

		public static int PackSize(int pickIndex, MetaConfigSO cfg)
		{
			return pickIndex <= cfg.earlyPickCount ? cfg.packSizeEarly : cfg.packSizeLate;
		}

		/// <summary>Kind membership: family lanes are tag unions; mechanic kinds are combat-only; utility is its own kind.</summary>
		public static bool KindMatches(int kind, MetaCardRef card)
		{
			switch (kind)
			{
				case KindReviveAwaken: return Has(card, EnumStorage.Tag.Revive) || Has(card, EnumStorage.Tag.Awaken);
				case KindBelieverExile: return Has(card, EnumStorage.Tag.Believer) || Has(card, EnumStorage.Tag.Exile);
				case KindCurse: return Has(card, EnumStorage.Tag.Curse);
				case KindGrave: return Has(card, EnumStorage.Tag.Bury);
				case KindDeathRattle: return card.IsCombat && Has(card, EnumStorage.Tag.DeathRattle);
				case KindEnhance: return card.IsCombat && Has(card, EnumStorage.Tag.Enhance);
				case KindEnhanceReaction: return card.IsCombat && Has(card, EnumStorage.Tag.EnhanceReaction);
				case KindMultiAttack: return card.IsCombat && Has(card, EnumStorage.Tag.MultiAttack);
				case KindPassive: return card.IsCombat && !card.IsUtility && Has(card, EnumStorage.Tag.Passive);
				case KindUtility: return card.IsUtility;
				default: return false;
			}
		}

		private static bool Has(MetaCardRef card, EnumStorage.Tag tag)
		{
			if (card.Tags == null) return false;
			for (int i = 0; i < card.Tags.Length; i++) if (card.Tags[i] == tag) return true;
			return false;
		}

		/// <summary>
		/// True while some pool card is still a pack reward candidate. Default-open Commons are
		/// already unlocked and never count. AvailableKinds only sees the directed kinds, so a card
		/// matching no kind is invisible to it; graduation verdicts must read this instead.
		/// </summary>
		public static bool HasRemainingPackRewards(MetaProgress progress, List<MetaCardRef> pool)
		{
			return HasRemainingPackRewards(progress, pool, null);
		}

		public static bool HasRemainingPackRewards(MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg)
		{
			if (progress == null || pool == null) return false;
			for (int i = 0; i < pool.Count; i++)
				if (UtilityAvailability.IsPackRewardCandidate(pool[i], progress, pool, cfg)) return true;
			return false;
		}

		/// <summary>Kinds that still hold a pack reward candidate (4.3: an exhausted kind is never rolled).</summary>
		public static List<int> AvailableKinds(MetaProgress progress, List<MetaCardRef> pool)
		{
			return AvailableKinds(progress, pool, null);
		}

		public static List<int> AvailableKinds(MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg)
		{
			var result = new List<int>();
			for (int kind = 0; kind < KindCount; kind++)
			{
				for (int i = 0; i < pool.Count; i++)
				{
					var c = pool[i];
					if (!UtilityAvailability.IsPackRewardCandidate(c, progress, pool, cfg)) continue;
					if (KindMatches(kind, c)) { result.Add(kind); break; }
				}
			}
			return result;
		}

		/// <summary>
		/// One fresh row: meta packs at 10%/slot, else gold (q, one per row), else directed with
		/// conditional probability p among the non-gold remainder, else mixed. With gold live
		/// P(directed) = (1 - q) * p; once the row's gold is used, P(directed) = p.
		/// Pack gates come from the supplied snapshot, never from concluded-run count.
		/// </summary>
		public static List<MetaOffer> RollRow(MetaProgress progress, List<MetaCardRef> pool, MetaActiveSnapshot active, System.Random rng, MetaConfigSO cfg)
		{
			if (active == null) active = MetaActiveSnapshot.Capture(null);
			var row = new List<MetaOffer>();
			var usedKinds = new HashSet<int>();
			bool goldUsed = false;
			int width = RowWidth(active, cfg);
			for (int i = 0; i < width; i++)
			{
				if (MetaPoolOpen(active, cfg) && rng.NextDouble() < cfg.metaChancePerSlot)
				{
					var meta = RollMetaPack(progress, cfg, rng);
					if (meta.Count > 0)
					{
						var offer = new MetaOffer { Kind = MetaOfferKind.Meta };
						offer.MetaIds.AddRange(meta);
						row.Add(offer);
						continue;
					}
				}
				double r = rng.NextDouble();
				bool goldLive = !goldUsed && GoldLive(active, progress, pool, cfg);
				float gold = goldLive ? cfg.goldChance : 0f;
				if (goldLive && r < gold)
				{
					row.Add(new MetaOffer { Kind = MetaOfferKind.Gold });
					goldUsed = true;
					continue;
				}
				// 4.6 reads conditionally: gold with q, ELSE directed with p of the non-gold remainder.
				// Directed packs require the obtained fixed_g1_directed_packs unlock in the snapshot:
				// the gate is a pure precondition, so RNG consumption (the u remap) is unchanged given
				// the gate outcome.
				double u = gold > 0f ? (r - gold) / (1.0 - gold) : r;
				if (active != null && active.Has(MetaFixedUnlockCatalog.DirectedPackId) && u < Mathf.Clamp01(DirectedP(progress, cfg)))
				{
					var kinds = new List<int>();
					foreach (int k in AvailableKinds(progress, pool, cfg)) if (!usedKinds.Contains(k)) kinds.Add(k);
					if (kinds.Count > 0)
					{
						int kind = kinds[rng.Next(kinds.Count)];
						usedKinds.Add(kind);
						row.Add(new MetaOffer { Kind = MetaOfferKind.Directed, DirectedKind = kind });
						continue;
					}
				}
				row.Add(new MetaOffer { Kind = MetaOfferKind.Mixed });
			}
			return row;
		}

		/// <summary>
		/// A meta pack: up to metaCardsPerPack roster ids drawn uniform-random WITHOUT replacement among
		/// uncapped roster entries. All randomness flows through rng (never UnityEngine.Random); a null rng
		/// degrades to first-N candidate order.
		/// </summary>
		public static List<string> RollMetaPack(MetaProgress progress, MetaConfigSO cfg, System.Random rng)
		{
			var result = new List<string>();
			if (progress == null || cfg == null || cfg.roster == null) return result;
			var candidates = new List<string>();
			for (int i = 0; i < cfg.roster.Length; i++)
			{
				var entry = cfg.roster[i];
				if (entry == null || string.IsNullOrEmpty(entry.id)) continue;
				if (progress.MetaTier(entry.id) < entry.cap) candidates.Add(entry.id);
			}
			int target = Mathf.Max(0, cfg.metaCardsPerPack);
			while (result.Count < target && candidates.Count > 0)
			{
				int index = rng != null ? rng.Next(candidates.Count) : 0;
				result.Add(candidates[index]);
				candidates.RemoveAt(index);
			}
			return result;
		}

		/// <summary>
		/// Pack contents, materialized at CLAIM time against the then-current unowned set (4.4).
		/// claimedThisRunEnd excludes cards already taken by earlier picks of the same run-end.
		/// Meta offers return their roster ids and claim nothing from the pool.
		/// The kind slot weights Rares by cfg.directedRareWeight and fill slots by cfg.rareFillWeight (U = 1).
		/// </summary>
		public static List<string> Materialize(MetaOffer offer, MetaProgress progress, List<MetaCardRef> pool,
			int pickIndex, System.Random rng, HashSet<string> claimedThisRunEnd, MetaConfigSO cfg)
		{
			var picked = new List<string>();
			if (offer.Kind == MetaOfferKind.Meta)
			{
				picked.AddRange(offer.MetaIds);
				return picked;
			}

			int size = PackSize(pickIndex, cfg);
			var unowned = new List<MetaCardRef>();
			for (int i = 0; i < pool.Count; i++)
			{
				var c = pool[i];
				if (progress.owned.Contains(c.TypeID)) continue;
				if (claimedThisRunEnd != null && claimedThisRunEnd.Contains(c.TypeID)) continue;
				unowned.Add(c);
			}

			var candidatePool = new List<MetaCardRef>();
			for (int i = 0; i < unowned.Count; i++)
			{
				if (unowned[i].Rarity == EnumStorage.Rarity.Common) continue;
				if (UtilityAvailability.IsUnlocked(unowned[i], progress, pool, cfg)) continue;
				if (UtilityAvailability.CanReachWithPack(unowned[i], progress, pool, cfg, unowned, size))
					candidatePool.Add(unowned[i]);
			}

			while (true)
			{
				var available = new List<MetaCardRef>(candidatePool);
				picked = new List<string>();
				if (offer.Kind == MetaOfferKind.Gold)
				{
					var rares = new List<MetaCardRef>();
					for (int i = 0; i < available.Count; i++)
						if (available[i].Rarity == EnumStorage.Rarity.Rare) rares.Add(available[i]);
					if (rares.Count > 0)
					{
						var pick = rares[rng.Next(rares.Count)];
						picked.Add(pick.TypeID);
						available.Remove(pick);
					}
				}
				else if (offer.Kind == MetaOfferKind.Directed)
				{
					var kindPool = new List<MetaCardRef>();
					for (int i = 0; i < available.Count; i++)
						if (KindMatches(offer.DirectedKind, available[i])) kindPool.Add(available[i]);
					if (kindPool.Count > 0)
					{
						var pick = PickWeighted(kindPool, cfg.directedRareWeight, rng);
						picked.Add(pick.TypeID);
						available.Remove(pick);
					}
				}

				// Fill stays global across ALL reward candidates (rarity-weighted), never repeating inside the pack.
				while (picked.Count < size && available.Count > 0)
				{
					var pick = PickWeighted(available, cfg.rareFillWeight, rng);
					picked.Add(pick.TypeID);
					available.Remove(pick);
				}

				// A gated utility may count targets unlocked by this same pack. If the real draw
				// fell short, drop that utility from the candidate pool and draw again.
				var extraUnlocked = new HashSet<string>(picked);
				var rejected = new List<MetaCardRef>();
				for (int i = 0; i < picked.Count; i++)
				{
					var card = Find(pool, picked[i]);
					if (card == null || !UtilityAvailability.IsTargetDependent(card)) continue;
					if (!UtilityAvailability.MeetsTargets(card, progress, pool, cfg, extraUnlocked)) rejected.Add(card);
				}
				if (rejected.Count == 0) return picked;
				for (int i = 0; i < rejected.Count; i++) candidatePool.Remove(rejected[i]);
			}
		}

		// Weighted draw over non-negative rarity weights (U = 1). A zero total falls back to uniform
		// so all-Rare kind/pool leftovers still fill every pack slot instead of starving the offer.
		private static MetaCardRef PickWeighted(List<MetaCardRef> candidates, float rareWeight, System.Random rng)
		{
			float wRare = Mathf.Max(0f, rareWeight);
			float total = 0f;
			for (int i = 0; i < candidates.Count; i++)
				total += candidates[i].Rarity == EnumStorage.Rarity.Rare ? wRare : 1f;

			if (total <= 0f)
				return candidates[rng.Next(candidates.Count)];

			double r = rng.NextDouble() * total;
			for (int i = 0; i < candidates.Count; i++)
			{
				float w = candidates[i].Rarity == EnumStorage.Rarity.Rare ? wRare : 1f;
				if (w <= 0f) continue;
				r -= w;
				if (r <= 0.0) return candidates[i];
			}
			return candidates[candidates.Count - 1];
		}

		private static MetaCardRef Find(List<MetaCardRef> pool, string typeID)
		{
			for (int i = 0; i < pool.Count; i++)
				if (pool[i] != null && pool[i].TypeID == typeID) return pool[i];
			return null;
		}
	}
}
