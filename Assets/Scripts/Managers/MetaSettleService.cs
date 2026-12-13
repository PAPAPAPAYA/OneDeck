using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>What one run-end did (logged by the bypass path, shown by S1 later).</summary>
	public sealed class MetaRunEndResult
	{
		public float xp;
		public int picksGranted;
		public readonly List<string> claimedCards = new List<string>();
		public readonly List<string> claimedMeta = new List<string>();
	}

	/// <summary>
	/// The run-end settlement seam (plan A): XP -> thresholds -> picks -> claim. Until S1's settle mode
	/// exists every pick is AUTO-CLAIMED (the bypass policy), which is exactly the plan's bypass path:
	/// grants and claims are the same records the UI will present later, so no pick can be granted
	/// twice or left unconsumed. `open_id` idempotency lands with the server state (step C).
	/// </summary>
	public static class MetaSettleService
	{
		/// <summary>Bypass policy: take the first offer of the row (gold/directed/meta order is the row's).</summary>
		public static MetaOffer ChooseBypassOffer(List<MetaOffer> row)
		{
			return row != null && row.Count > 0 ? row[0] : null;
		}

		/// <summary>
		/// Settle one concluded run: add its XP, grant every threshold the total crossed, then claim
		/// each granted pick exactly once. Returns what happened so callers can log it.
		/// </summary>
		public static MetaRunEndResult ApplyRunEnd(MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg,
			int wins, int losses, int target, int games, System.Random rng, bool autoClaim = true)
		{
			var result = new MetaRunEndResult();
			if (progress == null || cfg == null) return result;

			result.xp = MetaRollService.RunXp(wins, losses, target, progress, cfg);
			progress.careerXp += result.xp;

			int granted = MetaRollService.PicksCrossed(progress.careerXp, progress.picksGranted, cfg);
			result.picksGranted = granted;
			if (granted <= 0) return result;

			int firstPickIndex = progress.picksGranted + 1;
			progress.picksGranted += granted;
			if (!autoClaim) return result;

			var claimedThisRunEnd = new HashSet<string>();
			for (int i = 0; i < granted; i++)
			{
				int pickIndex = firstPickIndex + i;
				var row = MetaRollService.RollRow(progress, pool, games, rng, cfg);
				var offer = ChooseBypassOffer(row);
				if (offer == null) continue;
				var picked = MetaRollService.Materialize(offer, progress, pool, pickIndex, rng, claimedThisRunEnd, cfg);
				if (offer.Kind == MetaOfferKind.Meta)
				{
					foreach (var id in picked)
					{
						progress.AddMetaTier(id);
						result.claimedMeta.Add(id);
					}
				}
				else
				{
					foreach (var id in picked)
					{
						progress.owned.Add(id);
						claimedThisRunEnd.Add(id);
						result.claimedCards.Add(id);
					}
				}
			}
			return result;
		}
	}
}
