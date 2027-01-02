using System;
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
		/// <summary>Fixed unlock ids marked obtained by the bypass path (no UI); the UI path records per flip instead.</summary>
		public readonly List<string> claimedFixedUnlocks = new List<string>();
		/// <summary>Non-null when the picks were NOT auto-claimed - S1's settle mode presents them.</summary>
		public MetaSettleSession session;
	}

	/// <summary>One pick of a stored settlement: the row the UI presents plus its claim state.</summary>
	[Serializable]
	public sealed class MetaSettlePick
	{
		public List<MetaOffer> Row = new List<MetaOffer>();
		public bool Claimed;
	}

	/// <summary>
	/// A run-end settlement waiting for S1's settle mode (plan E). Rows are rolled ONCE at the
	/// settlement seam, so the mode presents exactly what the run earned; cards materialize at CLAIM
	/// time against the then-current unowned set (spec 4.4). OpenId is the commit id (server C).
	/// </summary>
	[Serializable]
	public sealed class MetaSettleSession
	{
		public string OpenId;
		/// <summary>Id before any row refresh - the `-rN` revision suffix rides on top of it.</summary>
		public string BaseOpenId;
		public float Xp;
		public int PicksGranted;
		public int Games;
		public int FirstPickIndex; // 1-based pick index of Picks[0]
		/// <summary>Bumped whenever a settle row is re-rolled (the commit id must follow).</summary>
		public int RowRevision;
		/// <summary>True once the G5 settle row reroll has been used in this settlement (persisted with pendingSettlement).</summary>
		public bool SettleRerollUsed;
		/// <summary>G5 settlement gift pre-drawn once in BeginSession; granted when the gift card flips.</summary>
		public string SelfPickDeckGiftId;
		public bool SelfPickDeckGiftGranted;
		/// <summary>G7 settlement gift pre-drawn once in BeginSession; granted when the gift card flips.</summary>
		public string SelfPickUpgradeGiftId;
		public bool SelfPickUpgradeGiftGranted;
		public List<MetaSettlePick> Picks = new List<MetaSettlePick>();
		/// <summary>Fixed unlock ids due for presentation at this settlement. Presentation alone
		/// grants nothing: numeric/pool effects apply only when the tile is obtained (flip or bypass).</summary>
		public List<string> FixedUnlockIds = new List<string>();
		/// <summary>Set once the tiles are mounted (first spread append or the no-pack scene), so a
		/// later pick or row refresh never re-attaches them.</summary>
		public bool FixedUnlocksPresented;
		public int CurrentPick;
		public bool AllClaimed { get { return CurrentPick >= Picks.Count; } }
		/// <summary>Catalog-known fixedUnlocks captured at BeginSession; never changed by flips or claims
		/// so the settlement's remaining rows keep the pre-settlement pool and width.</summary>
		public List<string> ActiveSnapshotIds = new List<string>();
		public bool Committed;
		[NonSerialized] private MetaActiveSnapshot _snapshot;
		public MetaActiveSnapshot Snapshot { get { return _snapshot ?? (_snapshot = MetaActiveSnapshot.Capture(ActiveSnapshotIds)); } }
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
			int wins, int losses, int target, int games, System.Random rng, bool autoClaim = true, int draws = 0,
			IList<GameObject> cardPrefabs = null)
		{
			var result = new MetaRunEndResult();
			if (progress == null || cfg == null) return result;

			result.xp = MetaRollService.RunXp(wins, losses, target, progress, cfg, draws);
			progress.careerXp += result.xp;
			// Rows in this settlement read only pre-settlement unlocks; the xp tier is likewise read
			// inside RunXp above so obtaining fixed_g10_xp_gain never boosts its own settlement.
			MetaActiveSnapshot active = MetaActiveSnapshot.Capture(progress.fixedUnlocks);
			// G high-water (plan §4.2): the settle-time count, monotonic. An abandoned run re-settles
			// the SAME count, so the Max is a no-op there - only a concluded run advances it.
			progress.concludedRuns = Mathf.Max(progress.concludedRuns, games);

			int granted = MetaRollService.PicksCrossed(progress.careerXp, progress.picksGranted, cfg);
			result.picksGranted = granted;

			int firstPickIndex = progress.picksGranted + 1;
			progress.picksGranted += granted;

			// The stored session is what defers PhaseManager.ResetRun to the settle mode's exit, so
			// it must exist even with ZERO granted picks (a no-pack run end still resets the run).
			if (!autoClaim)
			{
				result.session = BeginSession(progress, pool, cfg, games, rng, firstPickIndex, granted, result.xp, cardPrefabs);
				return result;
			}
			// Bypass (tests AND production with the settle mode off - the !deferToUi path): no UI
			// exists and no later settlement is owed, so ALL due fixed unlocks are recorded here
			// (intentionally not offer-capped) or they would re-present forever. Never touches
			// claimedCards/owned - different axes (plan §4.5.4).
			foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(games, progress.fixedUnlocks))
			{
				bool newlyObtained = !progress.fixedUnlocks.Contains(def.Id);
				ApplyFixedUnlockObtained(progress, def.Id);
				result.claimedFixedUnlocks.Add(def.Id);
				if (!newlyObtained) continue;
				// No settle UI exists on the bypass path, so the compendium reveal queue must be
				// told here, or this unlock only flips on a later remote Merge.
				CompendiumUnlockNotice.MarkUnlocked("meta:" + def.Id);
				if (def.Id != MetaFixedUnlockCatalog.SelfPickDeckG5Id && def.Id != MetaFixedUnlockCatalog.SelfPickUpgradeG7Id) continue;
				ShopSelfPickTrack giftTrack = def.Id == MetaFixedUnlockCatalog.SelfPickDeckG5Id ? ShopSelfPickTrack.Deck : ShopSelfPickTrack.Upgrade;
				string gift = ShopSelfPickService.DrawUnownedGift(ResolveGiftPrefabs(cardPrefabs), progress, giftTrack,
					DeriveGiftRng(games, firstPickIndex, granted, "bypass-" + giftTrack));
				if (!string.IsNullOrEmpty(gift) && progress.owned.Add(gift))
				{
					CompendiumUnlockNotice.MarkUnlocked(gift);
					result.claimedCards.Add(gift);
				}
			}
			if (granted <= 0) return result;

			var claimedThisRunEnd = new HashSet<string>();
			for (int i = 0; i < granted; i++)
			{
				int pickIndex = firstPickIndex + i;
				var row = MetaRollService.RollRow(progress, pool, active, rng, cfg);
				var offer = ChooseBypassOffer(row);
				if (offer == null) continue;
				var picked = MetaRollService.Materialize(offer, progress, pool, pickIndex, rng, claimedThisRunEnd, cfg);
				if (offer.Kind == MetaOfferKind.Meta)
				{
					foreach (var id in picked)
					{
						if (cfg.RosterCap(id) <= 0 || progress.MetaTier(id) < cfg.RosterCap(id))
						{
							if (progress.MetaTier(id) == 0) CompendiumUnlockNotice.MarkUnlocked("upgrade:" + id);
							progress.AddMetaTier(id);
							result.claimedMeta.Add(id);
						}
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
		/// Roll one row per pick and store the session for the settle mode, snapshotting up to
		/// cfg.fixedUnlockOfferCap due fixed unlock ids in catalog order (the mode mounts them on
		/// the first reveal; obtaining happens per flip; unpresented rungs stay due next settlement).
		/// Rows roll against the pre-flip ActiveSnapshotIds, never live fixedUnlocks.
		/// </summary>
		public static MetaSettleSession BeginSession(MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg,
			int games, System.Random rng, int firstPickIndex, int granted, float xp, IList<GameObject> cardPrefabs = null)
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
			if (progress != null)
			{
				foreach (string id in progress.fixedUnlocks)
					if (MetaFixedUnlockCatalog.IsKnown(id)) session.ActiveSnapshotIds.Add(id);
				session.ActiveSnapshotIds.Sort(StringComparer.Ordinal);
			}
			int offerCap = cfg != null ? cfg.fixedUnlockOfferCap : 0;
			foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(games, progress != null ? progress.fixedUnlocks : null, offerCap))
				session.FixedUnlockIds.Add(def.Id);
			if (progress != null)
			{
				IList<GameObject> giftPrefabs = ResolveGiftPrefabs(cardPrefabs);
				if (session.FixedUnlockIds.Contains(MetaFixedUnlockCatalog.SelfPickDeckG5Id))
				{
					session.SelfPickDeckGiftId = ShopSelfPickService.DrawUnownedGift(giftPrefabs, progress,
						ShopSelfPickTrack.Deck, DeriveGiftRng(games, firstPickIndex, granted, "session-deck"));
				}
				if (session.FixedUnlockIds.Contains(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id))
				{
					session.SelfPickUpgradeGiftId = ShopSelfPickService.DrawUnownedGift(giftPrefabs, progress,
						ShopSelfPickTrack.Upgrade, DeriveGiftRng(games, firstPickIndex, granted, "session-upgrade"));
				}
			}
			for (int i = 0; i < granted; i++)
			{
				var pick = new MetaSettlePick();
				pick.Row.AddRange(MetaRollService.RollRow(progress, pool, session.Snapshot, rng, cfg));
				session.Picks.Add(pick);
			}
			MetaProgressStore.PendingSettlement = session;
			return session;
		}

		private static IList<GameObject> ResolveGiftPrefabs(IList<GameObject> cardPrefabs)
		{
			if (cardPrefabs != null) return cardPrefabs;
			ShopManager shop = ShopManager.me;
			return shop != null && shop.shopPoolRef != null ? shop.shopPoolRef.deck : null;
		}

		/// <summary>
		/// Gift draws use a private stream derived from the settlement coordinates so they never
		/// consume values from the caller's rng (pack row determinism must not shift).
		/// </summary>
		private static System.Random DeriveGiftRng(int games, int firstPickIndex, int granted, string salt)
		{
			unchecked
			{
				uint hash = 2166136261u;
				string key = "selfpick-gift:" + games + ":" + firstPickIndex + ":" + granted + ":" + salt;
				for (int i = 0; i < key.Length; i++)
				{
					hash ^= key[i];
					hash *= 16777619u;
				}
				return new System.Random((int)(hash & 0x7FFFFFFF));
			}
		}

		/// <summary>Shared obtain write for bypass and tile flip: fixedUnlocks membership plus any
		/// one-time meta tier the card carries (xp tier guard caps it at 1 even on repeated flips;
		/// a FIRST xp tier queues the upgrade compendium notice for the 局外 tab).</summary>
		public static void ApplyFixedUnlockObtained(MetaProgress progress, string id)
		{
			if (progress == null || string.IsNullOrEmpty(id)) return;
			progress.fixedUnlocks.Add(id);
			if (id == MetaFixedUnlockCatalog.XpGainId && progress.MetaTier("xp") < 1)
			{
				progress.AddMetaTier("xp");
				// First carried tier = an upgrade-card unlock for the compendium 局外 tab; queue it
				// here so the bypass path and the tile flip reveal exactly once.
				CompendiumUnlockNotice.MarkUnlocked("upgrade:xp");
			}
		}

		/// <summary>
		/// Flip callback for a fixed unlock tile (plan §4.3): records the id, applies its effect and
		/// persists the mirror immediately - a crash right after the flip must keep it. Only ids in THIS
		/// session's FixedUnlockIds count, so a stale callback cannot write. Never touches owned/unlocks,
		/// ActiveSnapshotIds or the cached snapshot; a NEWLY added id queues the compendium notice
		/// (meta:&lt;id&gt;) for the 局外 tab. Returns true iff the id was newly added to fixedUnlocks
		/// (repeat flips still re-run the idempotent tier guard and Save).
		/// </summary>
		public static bool MarkFixedUnlockObtained(MetaSettleSession session, MetaProgress progress, string id)
		{
			if (session == null || progress == null || string.IsNullOrEmpty(id)) return false;
			if (!session.FixedUnlockIds.Contains(id)) return false;
			bool added = !progress.fixedUnlocks.Contains(id);
			ApplyFixedUnlockObtained(progress, id);
			if (added) CompendiumUnlockNotice.MarkUnlocked("meta:" + id);
			MetaProgressStore.Save();
			return added;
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
					if (cfg.RosterCap(id) <= 0 || progress.MetaTier(id) < cfg.RosterCap(id))
					{
						if (progress.MetaTier(id) == 0) CompendiumUnlockNotice.MarkUnlocked("upgrade:" + id);
						progress.AddMetaTier(id);
						claimed.Add(id);
					}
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
			// Claiming every pick does NOT end the visit: PendingSettlement stays persisted until
			// settle mode Exit() commits and clears it (user ruling 5A).
			MetaProgressStore.Save();
			return claimed;
		}

		/// <summary>
		/// Player-triggered G5 (反悔) settle reroll: re-rolls ONLY the current unclaimed pick's row
		/// without consuming a pick or advancing CurrentPick. Available once per settlement session,
		/// only after the G5 card was obtained (flipped), never merely due or in FixedUnlockIds.
		/// Persists immediately when operating on MetaProgressStore.PendingSettlement so quitting and
		/// reloading cannot restore the pre-reroll row or reuse the reroll.
		/// </summary>
		public static bool TryRerollCurrentRow(MetaSettleSession session, MetaProgress progress, List<MetaCardRef> pool,
			MetaConfigSO cfg, System.Random rng)
		{
			if (session == null || progress == null || cfg == null || session.AllClaimed || session.CurrentPick < 0 || session.CurrentPick >= session.Picks.Count) return false;
			if (!MetaFixedUnlockCatalog.IsActive(MetaFixedUnlockCatalog.SettleRerollId, progress.fixedUnlocks)) return false;
			if (session.SettleRerollUsed) return false;

			RefreshCurrentRow(session, progress, pool, cfg, rng);
			session.SettleRerollUsed = true;
			if (ReferenceEquals(MetaProgressStore.PendingSettlement, session)) MetaProgressStore.Save();
			return true;
		}

		/// <summary>
		/// Re-roll the current (unclaimed) pick's row in place, against the session's frozen snapshot.
		/// The revision suffix keeps the server's `open_id` idempotency honest when the payload re-posts.
		/// </summary>
		private static void RefreshCurrentRow(MetaSettleSession session, MetaProgress progress,
			List<MetaCardRef> pool, MetaConfigSO cfg, System.Random rng)
		{
			if (session == null || session.AllClaimed) return;
			var target = session.Picks[session.CurrentPick];
			target.Row.Clear();
			target.Row.AddRange(MetaRollService.RollRow(progress, pool, session.Snapshot, rng, cfg));
			session.RowRevision++;
			session.OpenId = session.BaseOpenId + "-r" + session.RowRevision;
		}
	}
}
