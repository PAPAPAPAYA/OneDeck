using System;
using System.Collections.Generic;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Target-aware eligibility for utility passives that name a card group. A card is only
	/// offered while the currently unlocked pool contains enough stable targets for its effect
	/// to actually do something. Owned cards stay unlocked (grandfathered); the threshold lives
	/// in MetaConfigSO.utilityStableTargetMin so the whole outer loop shares one gate.
	/// </summary>
	public static class UtilityAvailability
	{
		public const int DefaultMinStableTargets = 5;

		public enum RequirementKind
		{
			Rarity,
			Tag
		}

		public struct Requirement
		{
			public RequirementKind Kind;
			public EnumStorage.Rarity Rarity;
			public EnumStorage.Tag Tag;
		}

		public static int MinStableTargets(MetaConfigSO cfg)
		{
			return cfg != null ? Math.Max(0, cfg.utilityStableTargetMin) : DefaultMinStableTargets;
		}

		public static bool IsTargetDependent(EnumStorage.UtilityKind kind)
		{
			switch (kind)
			{
				case EnumStorage.UtilityKind.RaritySlotU:
				case EnumStorage.UtilityKind.RaritySlotR:
				case EnumStorage.UtilityKind.RarityWeight:
				case EnumStorage.UtilityKind.ReservedTag:
					return true;
				default:
					return false;
			}
		}

		public static bool IsTargetDependent(MetaCardRef card)
		{
			return card != null && card.IsUtility && IsTargetDependent(card.UtilityKind);
		}

		public static List<Requirement> RequirementsOf(MetaCardRef card)
		{
			var result = new List<Requirement>();
			if (card == null || !card.IsUtility) return result;
			switch (card.UtilityKind)
			{
				case EnumStorage.UtilityKind.RaritySlotU:
					result.Add(new Requirement { Kind = RequirementKind.Rarity, Rarity = EnumStorage.Rarity.Uncommon });
					break;
				case EnumStorage.UtilityKind.RaritySlotR:
					result.Add(new Requirement { Kind = RequirementKind.Rarity, Rarity = EnumStorage.Rarity.Rare });
					break;
				case EnumStorage.UtilityKind.RarityWeight:
					if (card.WeightRarities != null)
					{
						for (int i = 0; i < card.WeightRarities.Length; i++)
						{
							var rarity = card.WeightRarities[i];
							if (HasRarityRequirement(result, rarity)) continue;
							result.Add(new Requirement { Kind = RequirementKind.Rarity, Rarity = rarity });
						}
					}
					break;
				case EnumStorage.UtilityKind.ReservedTag:
					result.Add(new Requirement { Kind = RequirementKind.Tag, Tag = card.ReservedTag });
					break;
			}
			return result;
		}

		private static bool HasRarityRequirement(List<Requirement> requirements, EnumStorage.Rarity rarity)
		{
			for (int i = 0; i < requirements.Count; i++)
			{
				if (requirements[i].Kind == RequirementKind.Rarity && requirements[i].Rarity == rarity) return true;
			}
			return false;
		}

		public static bool IsStableTarget(MetaCardRef card)
		{
			return card != null && card.IsStableTarget && !card.IsUtility;
		}

		public static bool Matches(Requirement requirement, MetaCardRef card)
		{
			if (card == null) return false;
			if (requirement.Kind == RequirementKind.Rarity) return card.Rarity == requirement.Rarity;
			if (requirement.Tag == EnumStorage.Tag.None || card.Tags == null) return false;
			for (int i = 0; i < card.Tags.Length; i++)
				if (card.Tags[i] == requirement.Tag) return true;
			return false;
		}

		private static bool IsTargetUnlocked(MetaCardRef card, MetaProgress progress, ICollection<string> extraUnlocked)
		{
			if (card.Rarity == EnumStorage.Rarity.Common) return true;
			if (progress != null && progress.owned.Contains(card.TypeID)) return true;
			return extraUnlocked != null && extraUnlocked.Contains(card.TypeID);
		}

		public static int CountStableTargets(Requirement requirement, MetaProgress progress, IList<MetaCardRef> pool,
			ICollection<string> extraUnlocked = null)
		{
			if (pool == null) return 0;
			int count = 0;
			for (int i = 0; i < pool.Count; i++)
			{
				var card = pool[i];
				if (!IsStableTarget(card) || !Matches(requirement, card)) continue;
				if (IsTargetUnlocked(card, progress, extraUnlocked)) count++;
			}
			return count;
		}

		public static bool MeetsTargets(MetaCardRef card, MetaProgress progress, IList<MetaCardRef> pool, MetaConfigSO cfg,
			ICollection<string> extraUnlocked = null)
		{
			if (card == null) return false;
			if (!IsTargetDependent(card)) return true;
			int minimum = MinStableTargets(cfg);
			if (minimum <= 0) return true;
			var requirements = RequirementsOf(card);
			if (requirements.Count == 0) return false;
			for (int i = 0; i < requirements.Count; i++)
			{
				if (CountStableTargets(requirements[i], progress, pool, extraUnlocked) < minimum) return false;
			}
			return true;
		}

		public static bool IsPending(MetaCardRef card, MetaProgress progress, IList<MetaCardRef> pool, MetaConfigSO cfg)
		{
			if (!IsTargetDependent(card)) return false;
			if (progress != null && progress.owned.Contains(card.TypeID)) return false;
			return !MeetsTargets(card, progress, pool, cfg);
		}

		public static bool IsUnlocked(MetaCardRef card, MetaProgress progress, IList<MetaCardRef> pool, MetaConfigSO cfg)
		{
			if (card == null || progress == null) return false;
			if (progress.owned.Contains(card.TypeID)) return true;
			if (card.Rarity != EnumStorage.Rarity.Common) return false;
			return !IsTargetDependent(card) || MeetsTargets(card, progress, pool, cfg);
		}

		/// <summary>
		/// True when a pack may include this card as a reward: it is not unlocked yet and its named
		/// target group is already live, or becomes live via the other cards in the same pack.
		/// Commons are never pack rewards: a pending target-gated Common auto-opens once its
		/// targets become live.
		/// </summary>
		public static bool IsPackRewardCandidate(MetaCardRef card, MetaProgress progress, IList<MetaCardRef> pool, MetaConfigSO cfg,
			ICollection<string> extraUnlocked = null)
		{
			if (card == null || progress == null) return false;
			if (card.Rarity == EnumStorage.Rarity.Common) return false;
			if (IsUnlocked(card, progress, pool, cfg)) return false;
			return !IsTargetDependent(card) || MeetsTargets(card, progress, pool, cfg, extraUnlocked);
		}

		/// <summary>
		/// True when a pack that also includes this card can plausibly satisfy every requirement:
		/// the card occupies one slot, so the remaining slots bound how many new targets it can bring.
		/// The pack validator still re-checks the real draw afterwards.
		/// </summary>
		public static bool CanReachWithPack(MetaCardRef card, MetaProgress progress, IList<MetaCardRef> pool, MetaConfigSO cfg,
			IList<MetaCardRef> unowned, int packSize)
		{
			if (card == null) return false;
			if (!IsTargetDependent(card)) return true;
			int minimum = MinStableTargets(cfg);
			if (minimum <= 0) return true;
			if (MeetsTargets(card, progress, pool, cfg)) return true;
			if (packSize <= 1) return false;
			var requirements = RequirementsOf(card);
			if (requirements.Count == 0) return false;
			int maxNewTargets = packSize - 1;
			for (int i = 0; i < requirements.Count; i++)
			{
				var requirement = requirements[i];
				int current = CountStableTargets(requirement, progress, pool);
				if (current >= minimum) continue;
				int needed = minimum - current;
				if (needed > maxNewTargets) return false;
				int fresh = CountFreshTargets(requirement, progress, unowned);
				if (fresh < needed) return false;
			}
			return true;
		}

		private static int CountFreshTargets(Requirement requirement, MetaProgress progress, IList<MetaCardRef> unowned)
		{
			if (unowned == null) return 0;
			int count = 0;
			for (int i = 0; i < unowned.Count; i++)
			{
				var card = unowned[i];
				if (!IsStableTarget(card) || !Matches(requirement, card)) continue;
				if (IsTargetUnlocked(card, progress, null)) continue;
				count++;
			}
			return count;
		}
	}
}
