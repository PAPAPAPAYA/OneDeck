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
	public void TryRerollCurrentRow_RequiresObtainedG5_AndDoesNotConsumePick()
	{
		var session = Defer(11, 51).session;
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(7)),
			"reaching G5 in the session roll is not enough; G5 must be obtained");
		Assert.AreEqual(0, session.RowRevision);
		Assert.IsFalse(session.SettleRerollUsed);

		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
		string beforeOpen = session.OpenId;
		int beforePick = session.CurrentPick;
		var rowRef = session.Picks[beforePick].Row;

		Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(7)));
		Assert.AreEqual(1, session.RowRevision);
		Assert.AreEqual(session.BaseOpenId + "-r1", session.OpenId);
		Assert.AreNotEqual(beforeOpen, session.OpenId);
		Assert.IsTrue(session.SettleRerollUsed);
		Assert.AreEqual(beforePick, session.CurrentPick, "rerolling must not consume or advance the pick");
		Assert.IsFalse(session.Picks[beforePick].Claimed);
		Assert.AreSame(rowRef, session.Picks[beforePick].Row, "the row object is re-filled in place");
		Assert.Greater(session.Picks[beforePick].Row.Count, 0);

		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(8)),
			"G5 reroll is usable only once per settlement session");
	}

	[Test]
	public void TryRerollCurrentRow_OnlyTouchesCurrentRow_AndStaysUsedOnLaterPicks()
	{
		var session = Defer(11, 53).session;
		Assert.GreaterOrEqual(session.Picks.Count, 3);
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);

		var other1Ref = session.Picks[1].Row;
		string other1Sig = RowSig(other1Ref);
		var other2Ref = session.Picks[2].Row;
		string other2Sig = RowSig(other2Ref);

		Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(12)));
		Assert.AreSame(other1Ref, session.Picks[1].Row);
		Assert.AreEqual(other1Sig, RowSig(session.Picks[1].Row), "future rows are untouched by reroll");
		Assert.AreSame(other2Ref, session.Picks[2].Row);
		Assert.AreEqual(other2Sig, RowSig(session.Picks[2].Row), "future rows are untouched by reroll");

		MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(14));
		Assert.AreEqual(1, session.CurrentPick);
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(15)),
			"entering the next row does not restore the used reroll");
	}

	[Test]
	public void TryRerollCurrentRow_OnLastUnclaimedPick_Works_ThenAllClaimedBlocksIt()
	{
		var session = Defer(11, 52).session;
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
		while (session.CurrentPick < session.Picks.Count - 1)
			MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(session.CurrentPick + 3));

		int lastPick = session.CurrentPick;
		Assert.IsFalse(session.AllClaimed);
		Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(98)),
			"rerolling the current on-screen row is valid even on the final unclaimed pick");
		Assert.AreEqual(lastPick, session.CurrentPick);
		Assert.Greater(session.Picks[lastPick].Row.Count, 0);

		MetaSettleService.ClaimPick(session, p, pool, cfg, 0, new System.Random(99));
		Assert.IsTrue(session.AllClaimed);
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(100)));
	}

	[Test]
	public void TryRerollCurrentRow_PersistsFlagAcrossJsonAndStoreRoundTrip()
	{
		var session = Defer(11, 54).session;
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.SettleRerollId);
		// Production path: the session in the store is the pending session, so TryRerollCurrentRow saves immediately.
		MetaProgressStore.PendingSettlement = session;
		Assert.IsTrue(MetaSettleService.TryRerollCurrentRow(session, p, pool, cfg, new System.Random(60)));
		string rowSig = RowSig(session.Picks[session.CurrentPick].Row);

		var restored = JsonUtility.FromJson<MetaSettleSession>(JsonUtility.ToJson(session));
		Assert.IsNotNull(restored);
		Assert.IsTrue(restored.SettleRerollUsed);
		Assert.AreEqual(session.RowRevision, restored.RowRevision);
		Assert.AreEqual(session.OpenId, restored.OpenId);
		Assert.AreEqual(rowSig, RowSig(restored.Picks[restored.CurrentPick].Row));
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(restored, p, pool, cfg, new System.Random(61)));

		// Simulate restart: reassigning the same override path forces _loaded=false and reloads from disk.
		MetaProgressStore.OverrideFilePathForTests = MetaProgressStore.OverrideFilePathForTests;
		var fromDisk = MetaProgressStore.PendingSettlement;
		Assert.IsNotNull(fromDisk, "pendingSettlement saved to disk is restored");
		Assert.IsTrue(fromDisk.SettleRerollUsed, "SettleRerollUsed persisted in pendingSettlement");
		Assert.AreEqual(session.RowRevision, fromDisk.RowRevision);
		Assert.AreEqual(session.OpenId, fromDisk.OpenId);
		Assert.AreEqual(rowSig, RowSig(fromDisk.Picks[fromDisk.CurrentPick].Row));
		Assert.IsFalse(MetaSettleService.TryRerollCurrentRow(fromDisk, p, pool, cfg, new System.Random(62)));
	}

	private static string RowSig(List<MetaOffer> row)
	{
		var parts = new List<string>();
		foreach (var offer in row)
			parts.Add(offer.Kind + ":" + offer.DirectedKind + ":" + (offer.MetaIds == null ? "" : string.Join(",", offer.MetaIds)));
		return string.Join("|", parts);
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
