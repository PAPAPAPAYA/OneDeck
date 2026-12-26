using System;
using System.Collections.Generic;
using System.IO;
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
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		p = new MetaProgress();
		pool = BuildPool();
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_meta_settle_session_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
	}

	[TearDown]
	public void TearDown()
	{
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		UnityEngine.Object.DestroyImmediate(cfg);
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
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
		// wins 6 / target 2 -> overflow x1 -> 6 XP -> four picks
		return MetaSettleService.ApplyRunEnd(p, pool, cfg, 6, 0, 2, games, new System.Random(seed), false);
	}

	[Test]
	public void DeferredSettlement_RollsOneRowPerPick_AndClaimsNothing()
	{
		// Tests G11 meta pool rung gating; presentation batching is covered separately.
		cfg.fixedUnlockOfferCap = 0;
		var result = Defer(11, 31);
		var session = result.session;
		Assert.IsNotNull(session);
		Assert.AreEqual(4, result.picksGranted);
		Assert.AreEqual(4, session.Picks.Count);
		foreach (var pick in session.Picks)
			Assert.AreEqual(MetaRollService.RowWidth(session.Snapshot, cfg), pick.Row.Count);
		Assert.AreEqual(3, session.Picks[0].Row.Count, "empty fixedUnlocks snapshot keeps rows at width 3 even at G11");
		Assert.AreEqual(0, p.owned.Count, "nothing is claimed until the player confirms");
		Assert.AreEqual(0, p.metaTiers.Count, "due fixed tiles only grant tiers once obtained, not on presentation");
		Assert.AreEqual(0, p.MetaTier("xp"));
		Assert.IsEmpty(session.ActiveSnapshotIds, "snapshot only holds pre-settlement obtained ids");
		Assert.Contains(MetaFixedUnlockCatalog.MetaPoolId, session.FixedUnlockIds, "G11 still offers the meta pool tile");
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
	public void ClaimingEveryPick_KeepsPendingSessionUntilExitClearsIt()
	{
		var session = Defer(11, 33).session;
		while (!session.AllClaimed)
			MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(session.CurrentPick));
		Assert.IsTrue(session.AllClaimed);
		Assert.AreSame(session, MetaProgressStore.PendingSettlement, "claim-all leaves the session pending for settle exit (5A)");
		MetaProgressStore.PendingSettlement = null;
		Assert.IsNull(MetaProgressStore.PendingSettlement);
		Assert.Greater(p.owned.Count, 0);
	}

	[Test]
	public void Run10FirstRow_UsesSnapshotWidth_AndXpTierGrantsOnlyOnObtain()
	{
		// Tests the G10 xp rung gate itself; presentation batching is covered separately.
		cfg.fixedUnlockOfferCap = 0;
		var session = Defer(10, 34).session;
		var firstRow = session.Picks[0].Row;
		Assert.AreEqual(MetaRollService.RowWidth(session.Snapshot, cfg), firstRow.Count, "no extra K+1 xp slot is injected");
		Assert.AreEqual(3, firstRow.Count, "rows follow the frozen snapshot width, not G");
		foreach (var offer in firstRow)
			Assert.AreNotEqual(MetaOfferKind.Meta, offer.Kind, "meta offers stay closed without obtained MetaPoolId");
		Assert.AreEqual(0, p.MetaTier("xp"), "G10 offers XpGainId without granting the tier before obtain");
		Assert.AreEqual(0, p.owned.Count, "nothing is claimed yet");
		Assert.Contains(MetaFixedUnlockCatalog.XpGainId, session.FixedUnlockIds);

		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(session, p, MetaFixedUnlockCatalog.XpGainId));
		Assert.AreEqual(1, p.MetaTier("xp"), "flipping XpGainId grants the xp tier once");
		Assert.IsEmpty(session.ActiveSnapshotIds, "obtaining mid-settlement never mutates ActiveSnapshotIds");
		Assert.IsFalse(session.Snapshot.Has(MetaFixedUnlockCatalog.XpGainId), "session snapshot stays frozen");
		Assert.AreSame(firstRow, session.Picks[0].Row);
		Assert.AreEqual(3, firstRow.Count);

		MetaProgress wideProgress = new MetaProgress();
		wideProgress.fixedUnlocks.Add(MetaFixedUnlockCatalog.RowWidthId);
		var wide = MetaSettleService.ApplyRunEnd(wideProgress, pool, cfg, 6, 0, 2, 10, new System.Random(35), false);
		Assert.AreEqual(4, wide.session.Picks[0].Row.Count, "obtained RowWidthId gives width 4");
		Assert.AreEqual(0, wideProgress.MetaTier("xp"));

		var fresh = new MetaProgress();
		var below = MetaSettleService.ApplyRunEnd(fresh, pool, cfg, 6, 0, 2, 9, new System.Random(34), false);
		Assert.AreEqual(MetaRollService.RowWidth(below.session.Snapshot, cfg), below.session.Picks[0].Row.Count);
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
