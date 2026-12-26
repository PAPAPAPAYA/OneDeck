using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>What one run-end did (logged by both the UI and the bypass path).</summary>
	public sealed class MetaRunEndResult
	{
		public float xp;
		public int picksGranted;
		public readonly List<string> claimedCards = new List<string>();
		public readonly List<string> claimedMeta = new List<string>();
		/// <summary>Fixed unlock ids recorded by the bypass path (no UI); the UI path records per flip instead.</summary>
		public readonly List<string> claimedFixedUnlocks = new List<string>();
		/// <summary>Non-null when the picks were NOT auto-claimed - S1's settle mode presents them.</summary>
		public MetaSettleSession session;
	}

	/// <summary>One pick of a stored settlement: the row the UI presents plus its claim state.</summary>
	public sealed class MetaSettlePick
	{
		public readonly List<MetaOffer> Row = new List<MetaOffer>();
		public bool Claimed;
	}

	/// <summary>
	/// A run-end settlement waiting for S1's settle mode (plan E). Rows are rolled ONCE at the
	/// settlement seam, so the mode presents exactly what the run earned; cards materialize at CLAIM
	/// time against the then-current unowned set (spec 4.4). OpenId is the commit id (server C).
	/// </summary>
	public sealed class MetaSettleSession
	{
		public string OpenId;
		/// <summary>Id before any row refresh - the `-rN` revision suffix rides on top of it.</summary>
		public string BaseOpenId;
		public float Xp;
		public int PicksGranted;
		public int Games;
		public int FirstPickIndex; // 1-based pick index of Picks[0]
		/// <summary>Bumped when the 卡包刷新 tier re-rolls a stored row (the commit id must follow).</summary>
		public int RowRevision;
		public readonly List<MetaSettlePick> Picks = new List<MetaSettlePick>();
		/// <summary>Fixed unlock ids due at this settlement - the PRESENTATION snapshot only. Whether
		/// an id counts as obtained is still whatever progress.fixedUnlocks holds when the flip
		/// callback fires (plan §4.3).</summary>
		public readonly List<string> FixedUnlockIds = new List<string>();
		/// <summary>Set once the tiles are mounted (first spread append or the no-pack scene), so a
		/// later pick or row refresh never re-attaches them.</summary>
		public bool FixedUnlocksPresented;
		public int CurrentPick;
		public bool AllClaimed { get { return CurrentPick >= Picks.Count; } }
	}

	/// <summary>
	/// The run-end settlement seam (plan A/E): XP -> thresholds -> picks. With autoClaim the picks are
	/// consumed immediately (the bypass path - the same records the UI would present); otherwise a
	/// stored session waits for the settle mode and ClaimPick consumes one pick per confirmation.
	/// </summary>
	public static class MetaSettleService
	{
		/// <summary>Bypass policy: take the first offer of the row (gold/directed/meta order is the row's).</summary>
		public static MetaOffer ChooseBypassOffer(List<MetaOffer> row)
		{
			return row != null && row.Count > 0 ? row[0] : null;
		}

		/// <summary>
		/// Settle one concluded run: add its XP, grant every threshold the total crossed, then either
		/// claim each granted pick here (bypass) or hand a stored session to the settle mode.
		/// </summary>
		public static MetaRunEndResult ApplyRunEnd(MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg,
			int wins, int losses, int target, int games, System.Random rng, bool autoClaim = true)
		{
			var result = new MetaRunEndResult();
			if (progress == null || cfg == null) return result;

			result.xp = MetaRollService.RunXp(wins, losses, target, progress, cfg);
			progress.careerXp += result.xp;
			// G high-water (plan §4.2): the settle-time count, monotonic. An abandoned run re-settles
			// the SAME count, so the Max is a no-op there - only a concluded run advances it.
			progress.concludedRuns = Mathf.Max(progress.concludedRuns, games);
			// Fixed unlock #11 (fixed_g10_xp_gain): the xp multiplier's #1 supply is a FREE G10 grant
			// now - the flip only records the card. Idempotent via the tier guard + the server's
			// metaTiers MAX merge; supersedes the old games == 10 row injection (deleted below).
			if (games >= MetaFixedUnlockCatalog.XpGainGrantGames && progress.MetaTier("xp") < 1)
				progress.AddMetaTier("xp");

			int granted = MetaRollService.PicksCrossed(progress.careerXp, progress.picksGranted, cfg);
			result.picksGranted = granted;

			int firstPickIndex = progress.picksGranted + 1;
			progress.picksGranted += granted;

			// The stored session is what defers PhaseManager.ResetRun to the settle mode's exit, so
			// it must exist even with ZERO granted picks (a no-pack run end still resets the run).
			if (!autoClaim)
			{
				result.session = BeginSession(progress, pool, cfg, games, rng, firstPickIndex, granted, result.xp);
				return result;
			}
			// Bypass (tests AND production with the settle mode off - the !deferToUi path): no UI
			// exists, so the due fixed unlocks are recorded right here or they would re-present
			// forever. Never touches claimedCards/owned - different axes (plan §4.5.4).
			foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(games, progress.fixedUnlocks))
			{
				progress.fixedUnlocks.Add(def.Id);
				result.claimedFixedUnlocks.Add(def.Id);
			}
			if (granted <= 0) return result;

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
						if (progress.owned.Add(id)) CompendiumUnlockNotice.MarkUnlocked(id);
						claimedThisRunEnd.Add(id);
						result.claimedCards.Add(id);
					}
				}
			}
			return result;
		}

		/// <summary>
		/// Roll one row per pick and store the session for the settle mode, snapshotting the due
		/// fixed unlock ids (the mode mounts them on the first reveal; obtaining happens per flip).
		/// The old run-10 xp row injection is GONE - that supply is the fixed_g10_xp_gain card now,
		/// granted for free in ApplyRunEnd (plan §2 #11).
		/// </summary>
		public static MetaSettleSession BeginSession(MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg,
			int games, System.Random rng, int firstPickIndex, int granted, float xp)
		{
			var session = new MetaSettleSession
			{
				OpenId = "end-" + games + "-" + (firstPickIndex + granted - 1),
				Xp = xp,
				PicksGranted = granted,
				Games = games,
				FirstPickIndex = firstPickIndex
			};
			session.BaseOpenId = session.OpenId;
			foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(games, progress.fixedUnlocks))
				session.FixedUnlockIds.Add(def.Id);
			for (int i = 0; i < granted; i++)
			{
				var pick = new MetaSettlePick();
				pick.Row.AddRange(MetaRollService.RollRow(progress, pool, games, rng, cfg));
				session.Picks.Add(pick);
			}
			MetaProgressStore.PendingSettlement = session;
			return session;
		}

		/// <summary>
		/// Flip callback for a fixed unlock tile (plan §4.3): records the id and persists the mirror
		/// immediately - a crash right after the flip must keep it. Idempotent; only ids in THIS
		/// session's snapshot count, so a stale callback cannot write. Never touches owned/unlocks or
		/// the compendium notice; the xp tier was already granted at ApplyRunEnd.
		/// </summary>
		public static bool MarkFixedUnlockObtained(MetaSettleSession session, MetaProgress progress, string id)
		{
			if (session == null || progress == null || string.IsNullOrEmpty(id)) return false;
			if (!session.FixedUnlockIds.Contains(id)) return false;
			if (!progress.fixedUnlocks.Add(id)) return false;
			MetaProgressStore.Save();
			return true;
		}

		/// <summary>
		/// Claim one offer of the CURRENT pick: materialize against the live unowned set, apply it and
		/// advance the queue. Returns the granted ids (empty for a bad index or an already-claimed pick).
		/// </summary>
		public static List<string> ClaimPick(MetaSettleSession session, MetaProgress progress, List<MetaCardRef> pool,
			MetaConfigSO cfg, int offerIndex, System.Random rng)
		{
			var claimed = new List<string>();
			if (session == null || progress == null || cfg == null || session.AllClaimed) return claimed;
			var pick = session.Picks[session.CurrentPick];
			if (pick.Claimed || offerIndex < 0 || offerIndex >= pick.Row.Count) return claimed;

			var offer = pick.Row[offerIndex];
			int pickIndex = session.FirstPickIndex + session.CurrentPick;
			var picked = MetaRollService.Materialize(offer, progress, pool, pickIndex, rng, null, cfg);
			if (offer.Kind == MetaOfferKind.Meta)
			{
				foreach (var id in picked)
				{
					progress.AddMetaTier(id);
					claimed.Add(id);
				}
			}
			else
			{
				foreach (var id in picked)
				{
					if (progress.owned.Add(id)) CompendiumUnlockNotice.MarkUnlocked(id);
					claimed.Add(id);
				}
			}
			pick.Claimed = true;
			session.CurrentPick++;
			// 卡包刷新 (plan E4): the row now facing the player is re-rolled AND the commit id is
			// revised - rows rolled once at settlement must never replay a discarded row.
			if (offer.Kind == MetaOfferKind.Meta && Contains(picked, "refresh"))
				RefreshCurrentRow(session, progress, pool, cfg, rng);
			if (session.AllClaimed) MetaProgressStore.PendingSettlement = null;
			return claimed;
		}

		private static bool Contains(List<string> ids, string id)
		{
			if (ids == null) return false;
			for (int i = 0; i < ids.Count; i++) if (ids[i] == id) return true;
			return false;
		}

		/// <summary>
		/// Re-roll the current (unclaimed) pick's row after the 卡包刷新 tier is bought. The revision
		/// suffix keeps the server's `open_id` idempotency honest when the payload re-posts.
		/// </summary>
		private static void RefreshCurrentRow(MetaSettleSession session, MetaProgress progress,
			List<MetaCardRef> pool, MetaConfigSO cfg, System.Random rng)
		{
			if (session == null || session.AllClaimed) return;
			var target = session.Picks[session.CurrentPick];
			target.Row.Clear();
			target.Row.AddRange(MetaRollService.RollRow(progress, pool, session.Games, rng, cfg));
			session.RowRevision++;
			session.OpenId = session.BaseOpenId + "-r" + session.RowRevision;
		}
	}
}
