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
				var tags = script.myTags != null ? script.myTags.ToArray() : new EnumStorage.Tag[0];
				result.Add(new MetaCardRef
				{
					TypeID = script.cardTypeID,
					Rarity = script.rarity,
					Tags = tags,
					IsUtility = script.IsUtilityPassive,
					IsCombat = !script.IsUtilityPassive
				});
			}
			_builtFrom = pool;
			_cache = result;
			return result;
		}

		public static void ResetForTests()
		{
			_builtFrom = null;
			_cache = null;
		}
	}
}
