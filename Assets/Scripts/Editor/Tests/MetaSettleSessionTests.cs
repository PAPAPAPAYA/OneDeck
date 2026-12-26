using System.Collections.Generic;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// E1 (plan S1): the stored settlement the settle mode presents. Rows are rolled once at the run end,
/// cards materialize at claim time, and no pick can be claimed twice or stranded.
/// </summary>
public class MetaSettleSessionTests
{
	private MetaConfigSO cfg;
	private MetaProgress p;
	private List<MetaCardRef> pool;

	[SetUp]
	public void SetUp()
	{
		cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		p = new MetaProgress();
		pool = BuildPool();
		MetaProgressStore.ResetForTests();
	}

	[TearDown]
	public void TearDown()
	{
		MetaProgressStore.ResetForTests();
		UnityEngine.Object.DestroyImmediate(cfg);
	}

	private static MetaCardRef Card(string id, EnumStorage.Rarity r, EnumStorage.Tag tag, bool combat = true, bool utility = false)
	{
		return new MetaCardRef { TypeID = id, Rarity = r, Tags = new[] { tag }, IsCombat = combat, IsUtility = utility };
	}

	private static List<MetaCardRef> BuildPool()
	{
		var cards = new List<MetaCardRef>();
		for (int i = 0; i < 40; i++)
			cards.Add(Card("S" + i, i % 5 == 0 ? EnumStorage.Rarity.Rare : EnumStorage.Rarity.Uncommon,
				(EnumStorage.Tag)(1 + i % 12)));
		return cards;
	}

	private MetaRunEndResult Defer(int games, int seed)
	{
		// wins 6 / target 2 -> overflow x2 -> 12 XP -> six picks
		return MetaSettleService.ApplyRunEnd(p, pool, cfg, 6, 0, 2, games, new System.Random(seed), false);
	}

	[Test]
	public void DeferredSettlement_RollsOneRowPerPick_AndClaimsNothing()
	{
		var result = Defer(11, 31);
		var session = result.session;
		Assert.IsNotNull(session);
		Assert.AreEqual(6, result.picksGranted);
		Assert.AreEqual(6, session.Picks.Count);
		foreach (var pick in session.Picks)
			Assert.AreEqual(4, pick.Row.Count, "G8+ rows are K=4");
		Assert.AreEqual(0, p.owned.Count, "nothing is claimed until the player confirms");
		// 12-21 (fixed_g10_xp_gain): settling at G10+ grants the xp tier for free before any pick
		// exists, so the only tier present here is that grant - no pick has been claimed yet.
		Assert.AreEqual(1, p.metaTiers.Count);
		Assert.AreEqual(1, p.MetaTier("xp"));
		Assert.AreEqual(0, session.CurrentPick, "no pick has been claimed yet");
		Assert.AreSame(session, MetaProgressStore.PendingSettlement);
	}

	[Test]
	public void ClaimPick_AppliesOneOffer_AndAdvancesTheQueue()
	{
		var session = Defer(11, 32).session;
		int before = session.CurrentPick;
		var claimed = MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(1));
		Assert.Greater(claimed.Count, 0);
		Assert.AreEqual(before + 1, session.CurrentPick);
		Assert.IsTrue(session.Picks[before].Claimed);
		Assert.AreEqual(claimed.Count, p.owned.Count);

		int afterFirst = session.CurrentPick;
		var badIndex = MetaSettleService.ClaimPick(session, p, pool, cfg, 99, new System.Random(2));
		Assert.IsEmpty(badIndex, "an out-of-range offer claims nothing");
		Assert.AreEqual(afterFirst, session.CurrentPick, "a rejected claim does not advance the queue");
	}

	[Test]
	public void ClaimingEveryPick_ClearsThePendingSession()
	{
		var session = Defer(11, 33).session;
		while (!session.AllClaimed)
			MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(session.CurrentPick));
		Assert.IsTrue(session.AllClaimed);
		Assert.IsNull(MetaProgressStore.PendingSettlement);
		Assert.Greater(p.owned.Count, 0);
	}

	[Test]
	public void Run10FirstRow_HasNoFixedXpSlot_AndTheXpTierIsGrantedForFree()
	{
		// 12-21 (fixed_g10_xp_gain): the old games == 10 first-row xp purchase is gone. The row is
		// the ordinary RollRow width and the xp tier lands at settle time, before any pick is claimed.
		var session = Defer(10, 34).session;
		var firstRow = session.Picks[0].Row;
		Assert.AreEqual(MetaRollService.RowWidth(10, cfg), firstRow.Count, "no extra K+1 xp slot is injected");
		Assert.AreEqual(4, firstRow.Count, "G8+ rows stay at K=4");
		foreach (var offer in firstRow)
			if (offer.Kind == MetaOfferKind.Meta)
				CollectionAssert.DoesNotContain(offer.MetaIds, "xp", "the xp tier is a free grant, not a row offer");
		Assert.AreEqual(1, p.MetaTier("xp"), "G10 grants the xp tier for free");
		Assert.AreEqual(0, p.owned.Count, "the free grant claims no card");

		// One rung below there is no grant at all.
		var fresh = new MetaProgress();
		var below = MetaSettleService.ApplyRunEnd(fresh, pool, cfg, 6, 0, 2, 9, new System.Random(34), false);
		Assert.AreEqual(MetaRollService.RowWidth(9, cfg), below.session.Picks[0].Row.Count);
		Assert.AreEqual(0, fresh.MetaTier("xp"), "G9 stays below the G10 xp rung");
	}

	[Test]
	public void SameSeed_SameRows()
	{
		var a = Defer(11, 77).session;
		MetaProgressStore.ResetForTests();
		p = new MetaProgress();
		var b = Defer(11, 77).session;
		Assert.AreEqual(a.Picks.Count, b.Picks.Count);
		for (int i = 0; i < a.Picks.Count; i++)
		{
			Assert.AreEqual(a.Picks[i].Row.Count, b.Picks[i].Row.Count);
			for (int j = 0; j < a.Picks[i].Row.Count; j++)
			{
				Assert.AreEqual(a.Picks[i].Row[j].Kind, b.Picks[i].Row[j].Kind);
				CollectionAssert.AreEqual(a.Picks[i].Row[j].MetaIds, b.Picks[i].Row[j].MetaIds);
			}
		}
	}

	[Test]
	public void AutoClaim_StillConsumesEverything_AndLeavesNoSession()
	{
		var result = MetaSettleService.ApplyRunEnd(p, pool, cfg, 6, 0, 2, 11, new System.Random(35), true);
		Assert.IsNull(result.session);
		Assert.Greater(result.claimedCards.Count + result.claimedMeta.Count, 0);
		Assert.IsNull(MetaProgressStore.PendingSettlement);
	}

	[Test]
	public void NoPackRunEnd_StillLeavesASession_SoTheResetIsDeferredExactlyOnce()
	{
		// 0 wins -> 0 XP -> 0 picks. The session is what defers ResetRun to the settle mode's exit,
		// so a zero-grant run end must still hand one over (the "no pack" state presents it).
		var result = MetaSettleService.ApplyRunEnd(p, pool, cfg, 0, 0, 2, 3, new System.Random(41), false);
		Assert.AreEqual(0, result.picksGranted);
		Assert.IsNotNull(result.session);
		Assert.AreEqual(0, result.session.Picks.Count);
		Assert.IsTrue(result.session.AllClaimed);
		Assert.AreSame(result.session, MetaProgressStore.PendingSettlement);
		Assert.IsEmpty(MetaSettleService.ClaimPick(result.session, p, pool, cfg, 0, new System.Random(42)));
	}

	[Test]
	public void RefreshTier_RerollsTheRowNowOnScreen_AndRevisesTheOpenId()
	{
		var session = Defer(11, 51).session;
		var refresh = new MetaOffer { Kind = MetaOfferKind.Meta };
		refresh.MetaIds.Add("refresh");
		session.Picks[0].Row[0] = refresh;
		string before = session.OpenId;
		var nextRow = session.Picks[1].Row;

		var claimed = MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(7));
		CollectionAssert.Contains(claimed, "refresh");
		Assert.AreEqual(1, p.MetaTier("refresh"));
		Assert.AreEqual(1, session.RowRevision);
		Assert.AreNotEqual(before, session.OpenId, "the commit id must follow the re-roll");
		Assert.AreEqual(session.BaseOpenId + "-r1", session.OpenId);
		Assert.AreSame(nextRow, session.Picks[session.CurrentPick].Row, "the row object is re-filled in place");
		Assert.Greater(session.Picks[session.CurrentPick].Row.Count, 0);
	}

	[Test]
	public void RefreshTier_OnTheLastPick_IsConsumed_WithoutARevision()
	{
		var session = Defer(11, 52).session;
		while (session.CurrentPick < session.Picks.Count - 1)
			MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(session.CurrentPick + 3));
		var refresh = new MetaOffer { Kind = MetaOfferKind.Meta };
		refresh.MetaIds.Add("refresh");
		session.Picks[session.CurrentPick].Row[0] = refresh;
		MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(99));
		Assert.IsTrue(session.AllClaimed);
		Assert.AreEqual(0, session.RowRevision, "nothing left to refresh");
		Assert.AreEqual(session.BaseOpenId, session.OpenId);
	}

	[Test]
	public void ClaimedCards_DoNotRepeatAcrossPicks()
	{
		var session = Defer(11, 36).session;
		var seen = new HashSet<string>();
		while (!session.AllClaimed)
		{
			var claimed = MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(session.CurrentPick + 10));
			foreach (var id in claimed)
			{
				if (p.metaTiers.ContainsKey(id)) continue; // meta ids are tiers, not cards
				Assert.IsTrue(seen.Add(id), "a card is never claimed twice in one settlement");
			}
		}
	}
}
