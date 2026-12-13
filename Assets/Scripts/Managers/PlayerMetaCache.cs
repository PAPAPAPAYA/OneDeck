using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// The unlocked-set query API (economy doc 11). Default-open = every Common (spec 3); any other
	/// card is unlocked once the pull pool owns it. The in-run shop pool is
	/// `ShopPoolRef INTERSECT unlocked`; the call site is ShopManager.EffectiveShopPool (filter at
	/// GenerateBoard, the pipeline itself stays untouched).
	/// </summary>
	public static class PlayerMetaCache
	{
		public static bool IsUnlocked(CardScript card)
		{
			if (card == null) return false;
			if (card.rarity == EnumStorage.Rarity.Common) return true;
			return MetaProgressStore.Current.owned.Contains(card.cardTypeID);
		}

		/// <summary>Keeps default-open Commons plus owned non-Commons; cards without a CardScript pass through.</summary>
		public static List<GameObject> FilterPool(List<GameObject> pool)
		{
			var result = new List<GameObject>();
			if (pool == null) return result;
			for (int i = 0; i < pool.Count; i++)
			{
				var card = pool[i];
				if (card == null) continue;
				var script = card.GetComponent<CardScript>();
				if (script == null) { result.Add(card); continue; }
				if (IsUnlocked(script)) result.Add(card);
			}
			return result;
		}
	}
}
