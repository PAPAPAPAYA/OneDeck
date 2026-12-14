using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Rarity odds for the shop chrome chips (plan S4). The chips must describe the pool the board
	/// actually rolls from: sum(rarityWeight x count in the pool) per tier, normalized. That makes the
	/// displayed ✦ / ✦✦ / ✦✦✦ percentages react to the unlocked pool instead of lying.
	/// </summary>
	public static class ShopRarityOdds
	{
		public static void Compute(IList<GameObject> pool, ShopRarityWeightSO weights,
			out float commonPct, out float uncommonPct, out float rarePct)
		{
			Compute(pool, weights, null, out commonPct, out uncommonPct, out rarePct);
		}

		/// <summary>
		/// Same computation with owned RarityWeight utility multipliers applied per tier — the
		/// effective roll odds (ShopManager.GenerateShopItems multiplies the same table by them).
		/// </summary>
		public static void Compute(IList<GameObject> pool, ShopRarityWeightSO weights,
			IDictionary<EnumStorage.Rarity, float> rarityMults,
			out float commonPct, out float uncommonPct, out float rarePct)
		{
			float wc = 0f, wu = 0f, wr = 0f;
			if (pool != null)
			{
				for (int i = 0; i < pool.Count; i++)
				{
					var card = pool[i];
					if (card == null) continue;
					var script = card.GetComponent<CardScript>();
					if (script == null) continue;
					float w = weights != null ? weights.GetWeight(script.rarity) : 1f;
					if (rarityMults != null && rarityMults.TryGetValue(script.rarity, out float mult) && mult > 0f)
					{
						w *= mult;
					}
					switch (script.rarity)
					{
						case EnumStorage.Rarity.Common: wc += w; break;
						case EnumStorage.Rarity.Uncommon: wu += w; break;
						case EnumStorage.Rarity.Rare: wr += w; break;
					}
				}
			}
			float total = wc + wu + wr;
			if (total <= 0f)
			{
				commonPct = uncommonPct = rarePct = 0f;
				return;
			}
			commonPct = wc / total * 100f;
			uncommonPct = wu / total * 100f;
			rarePct = wr / total * 100f;
		}
	}
}
