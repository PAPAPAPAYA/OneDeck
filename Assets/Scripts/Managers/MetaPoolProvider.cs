using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Builds the roll layer's card pool from a DeckSO (ShopPoolRef / the 4.0 pool). One build per
	/// scene is cached: the 113 prefabs are read once, then the pure service works on plain refs.
	/// </summary>
	public static class MetaPoolProvider
	{
		private static DeckSO _builtFrom;
		private static List<MetaCardRef> _cache;

		public static List<MetaCardRef> Build(DeckSO pool)
		{
			if (pool == null) return new List<MetaCardRef>();
			if (_cache != null && _builtFrom == pool) return _cache;

			var result = new List<MetaCardRef>();
			foreach (var card in pool.deck)
			{
				if (card == null) continue;
				var script = card.GetComponent<CardScript>();
				if (script == null) continue;
				result.Add(Describe(script));
			}
			_builtFrom = pool;
			_cache = result;
			return result;
		}

		public static MetaCardRef Describe(CardScript script)
		{
			if (script == null) return null;
			var tags = script.myTags != null ? script.myTags.ToArray() : new EnumStorage.Tag[0];
			bool isUtility = script.IsUtilityPassive;
			var weightRarities = new List<EnumStorage.Rarity>();
			if (script.utilityRarityWeightMults != null)
			{
				for (int i = 0; i < script.utilityRarityWeightMults.Count; i++)
				{
					var entry = script.utilityRarityWeightMults[i];
					if (entry == null || entry.mult <= 0f) continue;
					if (!weightRarities.Contains(entry.rarity)) weightRarities.Add(entry.rarity);
				}
			}
			bool hasMeter = script.GetComponentInChildren<DeckSizeIncreaseEffect>(true) != null
				|| script.GetComponentInChildren<UpgradeCapIncreaseEffect>(true) != null
				|| script.GetComponentInChildren<HpMaxIncreaseEffect>(true) != null;
			return new MetaCardRef
			{
				TypeID = script.cardTypeID,
				Rarity = script.rarity,
				Tags = tags,
				IsUtility = isUtility,
				IsCombat = !isUtility,
				UtilityKind = isUtility ? script.utilityKind : EnumStorage.UtilityKind.None,
				ReservedTag = isUtility ? script.reservedTag : EnumStorage.Tag.None,
				WeightRarities = weightRarities.ToArray(),
				IsStableTarget = !isUtility && !script.isStartCard && !hasMeter
			};
		}

		public static void ResetForTests()
		{
			_builtFrom = null;
			_cache = null;
		}
	}
}
