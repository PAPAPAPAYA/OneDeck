using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// The unlocked-set query API (economy doc 11). Default-open = every Common whose utility
	/// effect has a live target group; any other card is unlocked once the pull pool owns it.
	/// Owned utility cards stay unlocked even if their targets later run out. The in-run shop pool is
	/// `ShopPoolRef INTERSECT unlocked`; the call site is ShopManager.EffectiveShopPool (filter at
	/// GenerateBoard, with a utility-gate predicate as a second line of defence).
	/// </summary>
	public static class PlayerMetaCache
	{
		public static bool IsUnlocked(CardScript card)
		{
			if (card == null) return false;
			return IsUnlocked(card, ResolvePool(), MetaBonuses.Config);
		}

		public static bool IsUnlocked(CardScript card, IList<MetaCardRef> fullPool, MetaConfigSO cfg)
		{
			if (card == null) return false;
			return UtilityAvailability.IsUnlocked(MetaPoolProvider.Describe(card), MetaProgressStore.Current, fullPool, cfg);
		}

		/// <summary>Utility-passive target check, used by the shop pipeline as a defensive gate.</summary>
		public static bool HasStableTargets(CardScript card)
		{
			return HasStableTargets(card, ResolvePool(), MetaBonuses.Config);
		}

		public static bool HasStableTargets(CardScript card, IList<MetaCardRef> fullPool, MetaConfigSO cfg)
		{
			if (card == null) return false;
			var progress = MetaProgressStore.Current;
			if (progress != null && progress.owned.Contains(card.cardTypeID)) return true;
			if (!card.IsUtilityPassive || card.utilityKind == EnumStorage.UtilityKind.None) return true;
			return UtilityAvailability.MeetsTargets(MetaPoolProvider.Describe(card), progress, fullPool, cfg);
		}

		private static List<MetaCardRef> ResolvePool()
		{
			var shop = ShopManager.me;
			if (shop == null || shop.shopPoolRef == null) return new List<MetaCardRef>();
			return MetaPoolProvider.Build(shop.shopPoolRef);
		}

		/// <summary>Keeps unlocked cards (default-open Commons with live targets + owned non-Commons); cards without a CardScript pass through.</summary>
		public static List<GameObject> FilterPool(List<GameObject> pool)
		{
			var result = new List<GameObject>();
			if (pool == null) return result;
			var refs = new List<MetaCardRef>();
			for (int i = 0; i < pool.Count; i++)
			{
				var card = pool[i];
				if (card == null) continue;
				var script = card.GetComponent<CardScript>();
				if (script == null) continue;
				refs.Add(MetaPoolProvider.Describe(script));
			}
			var cfg = MetaBonuses.Config;
			for (int i = 0; i < pool.Count; i++)
			{
				var card = pool[i];
				if (card == null) continue;
				var script = card.GetComponent<CardScript>();
				if (script == null) { result.Add(card); continue; }
				if (IsUnlocked(script, refs, cfg)) result.Add(card);
			}
			return result;
		}
	}
}
