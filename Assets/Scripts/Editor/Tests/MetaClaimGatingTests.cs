using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// FTUE fixed-unlock claim-gating rules (plan-ftue-unlock-pacing-2026-12-22 §2, §2.5, §3.2, §5.3):
/// Due(G) only drives presentation; obtained fixedUnlocks drive numeric/pool gates and snapshot rows.
/// Every test isolates MetaProgressStore behind a unique temp OverrideFilePathForTests so the user's
/// real meta_progress.json is never read into or overwritten by a fixture write.
/// </summary>
public class MetaClaimGatingTests
{
	private const string ConfigAssetPath = "Assets/SORefs/OuterLoop/MetaConfig.asset";

	private MetaConfigSO _cfg;
	private List<MetaCardRef> _pool;
	private string _tempDir;
	private string _tempPath;

	[SetUp]
	public void SetUp()
	{
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_claim_gating_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		_tempPath = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();

		_cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		_pool = BuildPool();
	}

	[TearDown]
	public void TearDown()
	{
		// Clearing the override via backing field never saves to the real player mirror.
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		if (_cfg != null) UnityEngine.Object.DestroyImmediate(_cfg);
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
		{
			try { Directory.Delete(_tempDir, true); }
			catch (Exception e) { Debug.LogWarning("[MetaClaimGatingTests] temp cleanup failed: " + e.Message); }
		}
	}

	[Test]
	public void Run1Settlement_NewAccount_HasNoDirectedGoldMetaWideOrShape_AndOnlyOffersDueG1()
	{
		var progress = new MetaProgress();
		MetaRunEndResult run1 = MetaSettleService.ApplyRunEnd(progress, _pool, _cfg, 4, 0, 2, 1, new System.Random(101), false);
		MetaSettleSession session = run1.session;

		Assert.IsNotNull(session, "manual settlement returns a session");
		Assert.AreSame(session, MetaProgressStore.PendingSettlement, "manual BeginSession publishes session to MetaProgressStore.PendingSettlement");

		Assert.AreEqual(0, session.ActiveSnapshotIds.Count, "new account snapshot is empty");
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.All)
			Assert.IsFalse(session.Snapshot.Has(def.Id), "snapshot must not contain " + def.Id);
		Assert.AreEqual(3, MetaRollService.RowWidth(session.Snapshot, _cfg), "empty snapshot keeps width 3");
		Assert.Greater(session.Picks.Count, 0, "run XP crossed at least one pick threshold");

		foreach (MetaSettlePick pick in session.Picks)
		{
			Assert.AreEqual(3, pick.Row.Count, "every pre-claim row uses snapshot width 3");
			foreach (MetaOffer offer in pick.Row)
			{
				Assert.AreNotEqual(MetaOfferKind.Directed, offer.Kind, "G1 is not in the pre-claim snapshot yet");
				Assert.AreNotEqual(MetaOfferKind.Gold, offer.Kind, "GoldPackId is not in the pre-claim snapshot");
				Assert.AreNotEqual(MetaOfferKind.Meta, offer.Kind, "MetaPoolId is not in the pre-claim snapshot");
				Assert.AreEqual(MetaOfferKind.Mixed, offer.Kind, "with no fixed cards active only Mixed offers roll");
			}
		}

		List<string> dueG1 = MetaFixedUnlockCatalog.Due(1, progress.fixedUnlocks).Select(d => d.Id).ToList();
		CollectionAssert.AreEqual(dueG1, session.FixedUnlockIds, "FixedUnlockIds is exactly Due(1) in catalog order");
		CollectionAssert.AreEqual(new List<string> { MetaFixedUnlockCatalog.DirectedPackId }, session.FixedUnlockIds, "only fixed_g1_directed_packs is due at games=1");
		Assert.AreEqual("fixed_g1_directed_packs", MetaFixedUnlockCatalog.DirectedPackId);

		List<string> rowsBefore = RowSignatures(session);
		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(session, progress, MetaFixedUnlockCatalog.DirectedPackId));
		Assert.IsTrue(progress.fixedUnlocks.Contains(MetaFixedUnlockCatalog.DirectedPackId), "flipping obtains the card immediately");
		CollectionAssert.AreEqual(rowsBefore, RowSignatures(session), "flipping a fixed tile never mutates already-rolled rows");
		Assert.IsFalse(session.Snapshot.Has(MetaFixedUnlockCatalog.DirectedPackId), "frozen snapshot stays without G1 for the rest of this settlement");
		Assert.AreEqual(0, session.ActiveSnapshotIds.Count, "ActiveSnapshotIds never changes on flip");

		MetaRunEndResult run2 = MetaSettleService.ApplyRunEnd(progress, _pool, _cfg, 4, 0, 2, 2, new System.Random(102), false);
		MetaSettleSession next = run2.session;
		CollectionAssert.Contains(next.FixedUnlockIds, MetaFixedUnlockCatalog.GoldPackId, "games=2 newly offers fixed_g2_gold_pack");
		CollectionAssert.DoesNotContain(next.FixedUnlockIds, MetaFixedUnlockCatalog.DirectedPackId, "already-obtained G1 is not offered again");
		Assert.IsTrue(next.Snapshot.Has(MetaFixedUnlockCatalog.DirectedPackId), "next settlement snapshot picks up obtained G1");
	}

	[Test]
	public void AutoClaim_And_ManualClaim_UseIdenticalPreClaimSnapshot_ForRows()
	{
		var cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		cfg.directedChance = 1f;
		cfg.directedCap = 1f;
		cfg.directedPerTier = 0f;
		cfg.goldChance = 0f;
		cfg.metaChancePerSlot = 0f;
		try
		{
			var preManual = new MetaProgress();
			var preAuto = new MetaProgress();
			Assert.IsTrue(MetaRollService.AvailableKinds(preManual, _pool, cfg).Count >= 3, "fixture pool supports non-exhausted packs");

			// Manual session: pre-rolled at BeginSession with empty snapshot even though G1 is due for presentation.
			MetaRunEndResult manual = MetaSettleService.ApplyRunEnd(preManual, _pool, cfg, 4, 0, 2, 1, new System.Random(777), false);
			MetaSettleSession ms = manual.session;
			Assert.IsNotNull(ms);
			Assert.AreEqual(3, ms.Picks.Count);
			Assert.AreEqual(1, ms.FixedUnlockIds.Count);
			Assert.AreEqual(MetaFixedUnlockCatalog.DirectedPackId, ms.FixedUnlockIds[0]);
			foreach (MetaSettlePick pick in ms.Picks)
				foreach (MetaOffer offer in pick.Row)
					Assert.AreEqual(MetaOfferKind.Mixed, offer.Kind, "manual pre-roll must not include Directed even with directedChance=1 before G1 is obtained");

			// Equivalent pure RollRow stream on pre-mark snapshot reproduces the manual pre-roll rows exactly.
			var manualRollRng = new System.Random(777);
			MetaActiveSnapshot preSnap = MetaActiveSnapshot.Capture(preManual.fixedUnlocks);
			for (int i = 0; i < ms.Picks.Count; i++)
			{
				List<MetaOffer> expectedRow = MetaRollService.RollRow(preManual, _pool, preSnap, manualRollRng, cfg);
				Assert.AreEqual(RowSignatureOfRow(expectedRow), RowSignatureOfRow(ms.Picks[i].Row), "manual row " + i + " matches pre-mark RollRow stream");
			}

			List<string> activeIdsBefore = new List<string>(ms.ActiveSnapshotIds);
			List<string> rowsBefore = RowSignatures(ms);
			Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(ms, preManual, MetaFixedUnlockCatalog.DirectedPackId));
			CollectionAssert.AreEqual(activeIdsBefore, ms.ActiveSnapshotIds, "claim never mutates ActiveSnapshotIds");
			CollectionAssert.AreEqual(rowsBefore, RowSignatures(ms), "claim never re-rolls already stored rows");
			Assert.IsFalse(ms.Snapshot.Has(MetaFixedUnlockCatalog.DirectedPackId), "session snapshot stays frozen after obtaining G1");

			// RefreshCurrentRow after claim also reads session.Snapshot, never live fixedUnlocks.
			int refreshSlot = FindNonRefreshSlot(ms.Picks[ms.CurrentPick].Row);
			Assert.GreaterOrEqual(refreshSlot, 0);
			ms.Picks[ms.CurrentPick].Row[refreshSlot] = new MetaOffer { Kind = MetaOfferKind.Meta, MetaIds = new List<string> { "refresh" } };
			List<string> refreshClaimed = MetaSettleService.ClaimPick(ms, preManual, _pool, cfg, refreshSlot, new System.Random(778));
			CollectionAssert.Contains(refreshClaimed, "refresh", "refresh tile claimed");
			Assert.Less(ms.CurrentPick, ms.Picks.Count, "session still has picks after first claim");
			foreach (MetaOffer offer in ms.Picks[ms.CurrentPick].Row)
				Assert.AreEqual(MetaOfferKind.Mixed, offer.Kind, "RefreshCurrentRow rerolls with frozen snapshot (still no Directed)");
			Assert.IsFalse(ms.Snapshot.Has(MetaFixedUnlockCatalog.DirectedPackId));

			// Auto bypass: real ApplyRunEnd output must equal a bypass replica that rolls with PRE-mark active.
			MetaRunEndResult auto = MetaSettleService.ApplyRunEnd(preAuto, _pool, cfg, 4, 0, 2, 1, new System.Random(777), true);
			Assert.IsNull(auto.session, "auto claim produces no manual session");
			CollectionAssert.AreEqual(new List<string> { MetaFixedUnlockCatalog.DirectedPackId }, auto.claimedFixedUnlocks);
			Assert.IsTrue(preAuto.fixedUnlocks.Contains(MetaFixedUnlockCatalog.DirectedPackId), "auto bypass marks due ids obtained");

			BypassSimulation preMarkSim = SimulateBypass(cfg, new System.Random(777), recaptureAfterMark: false);
			CollectionAssert.AreEqual(preMarkSim.ClaimedCards, auto.claimedCards, "auto bypass claimed cards match rolling with pre-mark snapshot");
			CollectionAssert.AreEqual(preMarkSim.ClaimedMeta, auto.claimedMeta, "auto bypass claimed meta tiers match rolling with pre-mark snapshot");
			Assert.AreEqual(0, CountOffers(preMarkSim.Rows, MetaOfferKind.Directed), "pre-mark auto replica rolled zero Directed offers");

			BypassSimulation postMarkSim = SimulateBypass(cfg, new System.Random(777), recaptureAfterMark: true);
			Assert.Greater(CountOffers(postMarkSim.Rows, MetaOfferKind.Directed), 0, "contrast control: rolling after marking G1 DOES roll Directed offers");
			Assert.IsFalse(RowListSignatures(preMarkSim.Rows).SequenceEqual(RowListSignatures(postMarkSim.Rows)), "pre-mark and post-mark roll streams differ, so matching pre-mark proves ApplyRunEnd used pre-mark active");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(cfg);
		}
	}

	[Test]
	public void ConcludedRuns20_EmptyFixedUnlocks_AllNumericGatesGiveInitialForm()
	{
		var go = new GameObject("MetaClaimGatingPhaseManager");
		var gSo = ScriptableObject.CreateInstance<IntSO>();
		gSo.value = 20;
		try
		{
			var pm = go.AddComponent<PhaseManager>();
			pm.concludedRuns = gSo;
			MetaProgressStore.Current.concludedRuns = 20;
			MetaProgressStore.Current.picksGranted = 30;
			MetaProgressStore.Current.careerXp = 200f;
			MetaProgressStore.Current.metaTiers.Clear();
			MetaProgressStore.Current.fixedUnlocks.Clear();

			MetaProgress p = MetaProgressStore.Current;
			Assert.AreEqual(20, p.concludedRuns, "fixture G really is 20 (both SO and mirror)");
			Assert.AreEqual(0, pm.RunTier(), "RunTier reads run_shape fixedUnlocks, not G");
			Assert.AreEqual(4, pm.BattlesForRun());
			Assert.AreEqual(2, pm.WinTargetForRun());
			Assert.AreEqual(0, pm.SlotGrantBonus());
			Assert.AreEqual(0, pm.SlotCeilingBonus());

			MetaActiveSnapshot emptySnap = MetaActiveSnapshot.Capture(p.fixedUnlocks);
			Assert.AreEqual(3, MetaRollService.RowWidth(emptySnap, _cfg));
			Assert.IsFalse(MetaRollService.GoldLive(emptySnap, p, _pool, _cfg), "GoldPackId absent so Gold is never live even with unowned Rares");
			Assert.IsTrue(MetaRollService.GoldLive(MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.GoldPackId }), p, _pool, _cfg), "control: GoldPackId makes Gold live on this pool");
			Assert.IsFalse(MetaRollService.MetaPoolOpen(emptySnap, _cfg));
			Assert.IsTrue(MetaRollService.MetaPoolOpen(MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.MetaPoolId }), _cfg), "control: MetaPoolId opens meta pool");

			float xp = MetaRollService.RunXp(4, 0, 2, p, _cfg);
			float withoutUpgrade = (4 * _cfg.winXp + 0 * _cfg.lossXp) * _cfg.gradeOverflow;
			float withUpgrade = (4 * _cfg.winXp * (1f + _cfg.xpPerTierBonus)) * _cfg.gradeOverflow;
			Assert.AreEqual(withoutUpgrade, xp, 0.0001f, "xp tier 0 must not apply xpPerTierBonus");
			Assert.Less(xp, withUpgrade - 0.5f);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
			UnityEngine.Object.DestroyImmediate(gSo);
		}
	}

	[Test]
	public void OldSave_BackfillCancelled_FixedUnlocksStayEmpty_AndDueStillListsAllReachedRungs()
	{
		Assert.AreEqual(16, MetaFixedUnlockCatalog.All.Count, "catalog has 16 fixed unlock rungs");

		// v1 mirror written before fixedUnlocks existed (field omitted) with G=20.
		const string legacyJson = "{\"schema\":1,\"careerXp\":42,\"picksGranted\":7,\"concludedRuns\":20,\"owned\":[\"CARD_A\",\"CARD_B\"],\"metaKeys\":[\"hp\"],\"metaTiers\":[2]}";
		File.WriteAllText(_tempPath, legacyJson);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "unused.json");
		MetaProgressStore.OverrideFilePathForTests = _tempPath;

		MetaProgress loaded = MetaProgressStore.Current;
		Assert.AreEqual(20, loaded.concludedRuns);
		Assert.AreEqual(7, loaded.picksGranted);
		Assert.AreEqual(2, loaded.owned.Count);
		Assert.AreEqual(0, loaded.fixedUnlocks.Count, "user ruling 2: NO backfill of fixedUnlocks from concludedRuns");
		Assert.IsNull(MetaProgressStore.PendingSettlement, "missing pendingSettlement in legacy JSON loads as null");

		List<MetaFixedUnlockDef> due = MetaFixedUnlockCatalog.Due(20, loaded.fixedUnlocks);
		Assert.AreEqual(16, due.Count, "all 16 reached rungs remain un-obtained and offered");
		CollectionAssert.AreEqual(MetaFixedUnlockCatalog.All.Select(d => d.Id).ToList(), due.Select(d => d.Id).ToList());
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.All)
			Assert.IsFalse(MetaFixedUnlockCatalog.IsActive(def.Id, loaded.fixedUnlocks), def.Id + " must not be active");

		// Explicit empty array plus save/load round-trip also stays empty (no backfill on Save or Load).
		File.WriteAllText(_tempPath, "{\"schema\":1,\"careerXp\":42,\"picksGranted\":7,\"concludedRuns\":20,\"owned\":[\"CARD_A\"],\"fixedUnlocks\":[],\"pendingSettlement\":null}");
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		Assert.AreEqual(0, MetaProgressStore.Current.fixedUnlocks.Count);
		MetaProgressStore.Save();
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		Assert.AreEqual(0, MetaProgressStore.Current.fixedUnlocks.Count, "Save/Load round-trip never backfills fixedUnlocks");
		Assert.AreEqual(16, MetaFixedUnlockCatalog.Due(20, MetaProgressStore.Current.fixedUnlocks).Count);

		// Old files also deserialize pendingSettlement into null, never an empty ghost session.
		MetaProgressStore.PendingSettlement = new MetaSettleSession { OpenId = "stale", BaseOpenId = "stale" };
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "third.json");
		File.WriteAllText(_tempPath, legacyJson);
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		Assert.IsNull(MetaProgressStore.PendingSettlement);
	}

	[Test]
	public void OfferCap_DefaultsToThree_CapsPresentedBatch_AndDrainsBacklogAcrossSettlements()
	{
		var assetCfg = AssetDatabase.LoadAssetAtPath<MetaConfigSO>(ConfigAssetPath);
		Assert.IsNotNull(assetCfg, "production MetaConfig.asset exists");
		Assert.AreEqual(3, assetCfg.fixedUnlockOfferCap, "production asset caps presentation at 3 tiles per settlement");
		Assert.AreEqual(3, new MetaConfigSO().fixedUnlockOfferCap, "code default is also 3");

		var p = MetaProgressStore.Current;
		Assert.AreEqual(16, MetaFixedUnlockCatalog.Due(20, p.fixedUnlocks).Count, "uncapped Due still reports the full backlog");

		// Batch 1: G20 with empty fixedUnlocks offers only the first 3 in catalog order.
		MetaRunEndResult b1 = MetaSettleService.ApplyRunEnd(p, _pool, _cfg, 4, 0, 2, 20, new System.Random(201), false);
		CollectionAssert.AreEqual(
			new List<string> { MetaFixedUnlockCatalog.DirectedPackId, MetaFixedUnlockCatalog.GoldPackId, MetaFixedUnlockCatalog.SlotG4Id },
			b1.session.FixedUnlockIds);
		Assert.IsEmpty(p.fixedUnlocks, "presentation alone never marks fixed unlocks obtained");

		// Obtain all 3 in batch 1, then run batch 2: next 3 in catalog order, no repeats.
		foreach (string id in b1.session.FixedUnlockIds)
			Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(b1.session, p, id));
		MetaProgressStore.PendingSettlement = null;

		MetaRunEndResult b2 = MetaSettleService.ApplyRunEnd(p, _pool, _cfg, 4, 0, 2, 20, new System.Random(202), false);
		CollectionAssert.AreEqual(
			new List<string> { MetaFixedUnlockCatalog.CeilingG4Id, MetaFixedUnlockCatalog.RunShapeG4Id, MetaFixedUnlockCatalog.SelfPickDeckG5Id },
			b2.session.FixedUnlockIds);

		// Partial obtain (leave SelfPickDeckG5Id of batch 2 un-obtained): leftover leads batch 3, never dropped.
		MetaSettleService.MarkFixedUnlockObtained(b2.session, p, MetaFixedUnlockCatalog.CeilingG4Id);
		MetaSettleService.MarkFixedUnlockObtained(b2.session, p, MetaFixedUnlockCatalog.RunShapeG4Id);
		MetaProgressStore.PendingSettlement = null;

		MetaRunEndResult b3 = MetaSettleService.ApplyRunEnd(p, _pool, _cfg, 4, 0, 2, 20, new System.Random(203), false);
		CollectionAssert.AreEqual(
			new List<string> { MetaFixedUnlockCatalog.SelfPickDeckG5Id, MetaFixedUnlockCatalog.CeilingG6Id, MetaFixedUnlockCatalog.SelfPickUpgradeG7Id },
			b3.session.FixedUnlockIds);
	}

	[Test]
	public void OfferCap_PartialBatchRemainderStaysFirst_NonPositiveUnlimited_AndBypassUncapped()
	{
		// Partial leftover leads the next batch because Due preserves catalog order.
		var partial = MetaProgressStore.Current;
		partial.fixedUnlocks.Add(MetaFixedUnlockCatalog.DirectedPackId);
		partial.fixedUnlocks.Add(MetaFixedUnlockCatalog.GoldPackId);
		MetaRunEndResult rPartial = MetaSettleService.ApplyRunEnd(partial, _pool, _cfg, 4, 0, 2, 20, new System.Random(204), false);
		CollectionAssert.AreEqual(
			new List<string> { MetaFixedUnlockCatalog.SlotG4Id, MetaFixedUnlockCatalog.CeilingG4Id, MetaFixedUnlockCatalog.RunShapeG4Id },
			rPartial.session.FixedUnlockIds);
		MetaProgressStore.PendingSettlement = null;

		_cfg.fixedUnlockOfferCap = 2;
		MetaRunEndResult rTwo = MetaSettleService.ApplyRunEnd(new MetaProgress(), _pool, _cfg, 4, 0, 2, 20, new System.Random(205), false);
		Assert.AreEqual(2, rTwo.session.FixedUnlockIds.Count, "configured cap 2 is honoured");
		MetaProgressStore.PendingSettlement = null;

		_cfg.fixedUnlockOfferCap = 0;
		Assert.AreEqual(16, MetaSettleService.ApplyRunEnd(new MetaProgress(), _pool, _cfg, 4, 0, 2, 20, new System.Random(206), false).session.FixedUnlockIds.Count,
			"cap 0 disables presentation cap");
		MetaProgressStore.PendingSettlement = null;

		_cfg.fixedUnlockOfferCap = 3;
		MetaRunEndResult auto = MetaSettleService.ApplyRunEnd(new MetaProgress(), _pool, _cfg, 4, 0, 2, 20, new System.Random(207), true);
		Assert.AreEqual(16, auto.claimedFixedUnlocks.Count, "headless/no-UI bypass records ALL due fixed unlocks regardless of UI offer cap");
	}

	[Test]
	public void G10XpCard_GrantsXpTierOnlyOnObtain_Idempotently_AndOnlyAffectsNextSettlementXp()
	{
		// Targets XpGainId rung timing (catalog order), not batch cap.
		_cfg.fixedUnlockOfferCap = 0;
		var baselineProgress = new MetaProgress();
		float baselineXp = MetaRollService.RunXp(4, 0, 2, baselineProgress, _cfg);
		Assert.AreEqual(4f, baselineXp, 0.0001f);

		// Manual settlement at G10: neither ApplyRunEnd nor row roll grants xp tier.
		var pManual = new MetaProgress();
		MetaRunEndResult manual = MetaSettleService.ApplyRunEnd(pManual, _pool, _cfg, 4, 0, 2, 10, new System.Random(54), false);
		Assert.AreEqual(0, pManual.MetaTier("xp"), "manual G10 ApplyRunEnd never auto-grants xp tier");
		Assert.AreEqual(baselineXp, manual.xp, 0.0001f);
		Assert.IsNotNull(manual.session);
		CollectionAssert.Contains(manual.session.FixedUnlockIds, MetaFixedUnlockCatalog.XpGainId, "XpGainId is presented as due at G10");

		float careerBeforeObtain = pManual.careerXp;
		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(manual.session, pManual, MetaFixedUnlockCatalog.XpGainId));
		Assert.AreEqual(1, pManual.MetaTier("xp"), "obtaining XpGainId grants xp tier 1");
		Assert.AreEqual(careerBeforeObtain, pManual.careerXp, 0.0001f, "obtaining the card does not retroactively alter already-banked XP");

		Assert.IsFalse(MetaSettleService.MarkFixedUnlockObtained(manual.session, pManual, MetaFixedUnlockCatalog.XpGainId), "repeat obtain reports not-newly-added");
		Assert.AreEqual(1, pManual.MetaTier("xp"), "repeat obtain is idempotent and never stacks to tier 2");

		// Next settlement computes its XP with the now-obtained 1.5x multiplier.
		MetaRunEndResult nextManual = MetaSettleService.ApplyRunEnd(pManual, _pool, _cfg, 4, 0, 2, 11, new System.Random(55), false);
		Assert.AreEqual(baselineXp * (1f + _cfg.xpPerTierBonus), nextManual.xp, 0.0001f, "next settlement multiplies win XP by 1 + xpPerTierBonus");
		Assert.AreEqual(6f, nextManual.xp, 0.0001f);

		// Auto bypass marks XpGainId via ApplyFixedUnlockObtained AFTER computing this settlement's XP.
		var pAuto = new MetaProgress();
		MetaRunEndResult auto10 = MetaSettleService.ApplyRunEnd(pAuto, _pool, _cfg, 4, 0, 2, 10, new System.Random(56), true);
		Assert.IsNull(auto10.session);
		CollectionAssert.Contains(auto10.claimedFixedUnlocks, MetaFixedUnlockCatalog.XpGainId, "bypass marks due XpGainId claimed");
		Assert.IsTrue(pAuto.fixedUnlocks.Contains(MetaFixedUnlockCatalog.XpGainId));
		Assert.AreEqual(baselineXp, auto10.xp, 0.0001f, "the settlement that auto-obtains XpGainId computes its own XP BEFORE obtaining it");
		Assert.AreEqual(1, pAuto.MetaTier("xp"), "auto bypass obtained XpGainId so xp tier becomes 1 after settlement");

		MetaRunEndResult auto11 = MetaSettleService.ApplyRunEnd(pAuto, _pool, _cfg, 4, 0, 2, 11, new System.Random(57), true);
		Assert.AreEqual(baselineXp * (1f + _cfg.xpPerTierBonus), auto11.xp, 0.0001f, "settlement after G10 gets 1.5x XP");
		CollectionAssert.DoesNotContain(auto11.claimedFixedUnlocks, MetaFixedUnlockCatalog.XpGainId);
		Assert.AreEqual(1, pAuto.MetaTier("xp"), "already obtained XpGainId is never re-granted on later runs");

		// Also prove ApplyRunEnd(manual) at G10 with empty fixedUnlocks never sets xp tier via Due alone (already asserted above), and tier never exceeds 1 via repeated marks.
		Assert.AreEqual(0, baselineProgress.MetaTier("xp"));
	}

	[Test]
	public void ClaimPick_And_MarkFixedUnlock_PersistPendingSettlement_AndReloadRestoresExactSnapshotAndRows()
	{
		// Test flips RowWidthId mid-session; opt out of the 3-tile presentation cap so it is in the batch.
		_cfg.fixedUnlockOfferCap = 0;
		MetaProgress p = MetaProgressStore.Current;
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.DirectedPackId);
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.GoldPackId);
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.MetaPoolId);
		p.fixedUnlocks.Add("external_unknown_key"); // non-catalog ids must never enter the snapshot
		MetaProgressStore.Save();

		MetaRunEndResult r = MetaSettleService.ApplyRunEnd(p, _pool, _cfg, 8, 0, 2, 11, new System.Random(99), false);
		MetaSettleSession session = r.session;
		Assert.IsNotNull(session);
		Assert.AreSame(session, MetaProgressStore.PendingSettlement, "manual settlement is pending on the store");
		Assert.IsTrue(File.Exists(_tempPath), "BeginSession / ApplyRunEnd persisted pendingSettlement to disk");
		StringAssert.Contains("\"pendingSettlement\":{", File.ReadAllText(_tempPath));

		CollectionAssert.AreEquivalent(
			new List<string> { MetaFixedUnlockCatalog.DirectedPackId, MetaFixedUnlockCatalog.GoldPackId, MetaFixedUnlockCatalog.MetaPoolId },
			session.ActiveSnapshotIds);
		Assert.IsFalse(session.Snapshot.Has("external_unknown_key"));
		Assert.AreEqual(3, MetaRollService.RowWidth(session.Snapshot, _cfg));

		// 1) Deterministic non-Meta claim on first pick so card ownership growth is guaranteed.
		session.Picks[0].Row[0] = new MetaOffer { Kind = MetaOfferKind.Mixed };
		List<string> firstClaim = MetaSettleService.ClaimPick(session, p, _pool, _cfg, 0, new System.Random(100));
		Assert.AreEqual(2, firstClaim.Count, "Mixed pack materializes 2 cards from pool");
		Assert.IsTrue(session.Picks[0].Claimed, "first pick marked claimed");
		Assert.AreEqual(1, session.CurrentPick);

		// 2) Explicit refresh-tile claim exercises RefreshCurrentRow and OpenId revision suffix.
		int refreshTargetPick = session.CurrentPick;
		session.Picks[refreshTargetPick].Row[0] = new MetaOffer { Kind = MetaOfferKind.Meta, MetaIds = new List<string> { "refresh" } };
		int revBeforeRefresh = session.RowRevision;
		string openBeforeRefresh = session.OpenId;
		List<string> refreshClaim = MetaSettleService.ClaimPick(session, p, _pool, _cfg, 0, new System.Random(101));
		CollectionAssert.Contains(refreshClaim, "refresh");
		Assert.AreEqual(revBeforeRefresh + 1, session.RowRevision, "RefreshCurrentRow bumped RowRevision once");
		Assert.AreEqual(session.BaseOpenId + "-r" + session.RowRevision, session.OpenId, "OpenId carries the -rN revision suffix");
		Assert.AreNotEqual(openBeforeRefresh, session.OpenId);
		Assert.AreEqual(refreshTargetPick + 1, session.CurrentPick);
		Assert.AreEqual(3, session.Picks[session.CurrentPick].Row.Count, "refreshed row still has snapshot width 3");

		// 3) Flip RowWidthId mid-session: obtained in live fixedUnlocks but NOT in frozen snapshot.
		CollectionAssert.Contains(session.FixedUnlockIds, MetaFixedUnlockCatalog.RowWidthId);
		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(session, p, MetaFixedUnlockCatalog.RowWidthId));
		Assert.IsTrue(p.fixedUnlocks.Contains(MetaFixedUnlockCatalog.RowWidthId));
		Assert.IsFalse(session.Snapshot.Has(MetaFixedUnlockCatalog.RowWidthId), "in-session snapshot never gains newly flipped RowWidthId");
		Assert.IsFalse(MetaFixedUnlockCatalog.IsActive(MetaFixedUnlockCatalog.RowWidthId, session.ActiveSnapshotIds));
		Assert.AreEqual(3, session.Picks[session.CurrentPick].Row.Count, "remaining pre-rolled rows keep width 3 after RowWidthId flip");

		// 4) One more non-Meta claim so both Claimed=true and Claimed=false states exist in saved JSON.
		session.Picks[session.CurrentPick].Row[0] = new MetaOffer { Kind = MetaOfferKind.Mixed };
		MetaSettleService.ClaimPick(session, p, _pool, _cfg, 0, new System.Random(102));
		Assert.IsFalse(session.AllClaimed, "at least one pick still unclaimed to test resume after restart");

		session.FixedUnlocksPresented = true;
		session.Committed = false;
		MetaProgressStore.Save();

		var expected = new SessionStateCopy(session);
		bool[] expectedSnapshotMembership = MembershipVector(session.Snapshot);
		float careerXpBefore = p.careerXp;
		int picksGrantedBefore = p.picksGranted;
		int concludedBefore = p.concludedRuns;
		List<string> ownedBefore = p.owned.OrderBy(s => s, StringComparer.Ordinal).ToList();
		List<string> fixedBefore = p.fixedUnlocks.Where(MetaFixedUnlockCatalog.IsKnown).OrderBy(s => s, StringComparer.Ordinal).ToList();

		// Simulate process restart: same-path override reassignment forces full reload from disk.
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		MetaSettleSession reloaded = MetaProgressStore.PendingSettlement; // read BEFORE Current to exercise getter load
		Assert.IsNotNull(reloaded, "PendingSettlement restored from disk after simulated restart");
		Assert.AreNotSame(session, reloaded, "session came from JSON deserialization, not in-memory cache");
		expected.AssertMatches(reloaded);

		bool[] actualSnapshotMembership = MembershipVector(reloaded.Snapshot);
		CollectionAssert.AreEqual(expectedSnapshotMembership, actualSnapshotMembership, "reloaded Snapshot.Has matches pre-reload set for every catalog id");
		Assert.IsFalse(reloaded.Snapshot.Has(MetaFixedUnlockCatalog.RowWidthId), "reloaded snapshot uses ActiveSnapshotIds, not live fixedUnlocks");
		Assert.IsTrue(reloaded.Snapshot.Has(MetaFixedUnlockCatalog.DirectedPackId));
		Assert.IsTrue(reloaded.Snapshot.Has(MetaFixedUnlockCatalog.GoldPackId));
		Assert.IsTrue(reloaded.Snapshot.Has(MetaFixedUnlockCatalog.MetaPoolId));
		Assert.AreSame(reloaded.Snapshot, reloaded.Snapshot, "Snapshot getter caches the rebuilt snapshot");

		MetaProgress currentAfter = MetaProgressStore.Current;
		Assert.IsTrue(currentAfter.fixedUnlocks.Contains(MetaFixedUnlockCatalog.RowWidthId), "live fixedUnlocks DID persist the mid-settlement flip");
		Assert.IsFalse(currentAfter.fixedUnlocks.Contains("external_unknown_key"), "Load filters out non-catalog fixedUnlocks ids");
		Assert.AreEqual(3, MetaRollService.RowWidth(reloaded.Snapshot, _cfg), "restored session row width still ignores newly flipped RowWidthId");
		Assert.AreEqual(careerXpBefore, currentAfter.careerXp, 0.0001f);
		Assert.AreEqual(picksGrantedBefore, currentAfter.picksGranted);
		Assert.AreEqual(concludedBefore, currentAfter.concludedRuns);
		CollectionAssert.AreEquivalent(ownedBefore, currentAfter.owned.ToList(), "owned cards from claimed picks persisted in mirror");
		CollectionAssert.AreEquivalent(fixedBefore, currentAfter.fixedUnlocks.ToList());
		Assert.Greater(currentAfter.owned.Count, 0, "at least one card was actually claimed before reload");

		// Clearing pendingSettlement persists null without wiping progress.
		MetaProgressStore.PendingSettlement = null;
		Assert.IsNull(MetaProgressStore.PendingSettlement);
		StringAssert.Contains("\"pendingSettlement\":null", File.ReadAllText(_tempPath));
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		Assert.IsNull(MetaProgressStore.PendingSettlement, "cleared pendingSettlement reloads as null");
		Assert.AreEqual(careerXpBefore, MetaProgressStore.Current.careerXp, 0.0001f, "clearing pending session keeps progress fields");
		Assert.IsTrue(MetaProgressStore.Current.fixedUnlocks.Contains(MetaFixedUnlockCatalog.RowWidthId));
	}

	[Test]
	public void PendingSettlement_SamePathReassign_ReloadsFromDiskWithFrozenSnapshot()
	{
		// Test flips RowWidthId mid-session; opt out of the 3-tile presentation cap so it is in the batch.
		_cfg.fixedUnlockOfferCap = 0;
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		MetaProgressStore.ResetForTests();
		MetaProgress p = MetaProgressStore.Current;
		p.fixedUnlocks.Add(MetaFixedUnlockCatalog.DirectedPackId);
		MetaProgressStore.Save();

		MetaRunEndResult r = MetaSettleService.ApplyRunEnd(p, _pool, _cfg, 6, 0, 2, 8, new System.Random(11), false);
		MetaSettleSession session = r.session;
		CollectionAssert.AreEqual(new List<string> { MetaFixedUnlockCatalog.DirectedPackId }, session.ActiveSnapshotIds);
		CollectionAssert.Contains(session.FixedUnlockIds, MetaFixedUnlockCatalog.RowWidthId);

		Assert.IsTrue(MetaSettleService.MarkFixedUnlockObtained(session, p, MetaFixedUnlockCatalog.RowWidthId));
		int slot = FindNonRefreshSlot(session.Picks[0].Row);
		Assert.GreaterOrEqual(slot, 0);
		MetaSettleService.ClaimPick(session, p, _pool, _cfg, slot, new System.Random(12));

		List<string> activeBefore = new List<string>(session.ActiveSnapshotIds);
		string openIdBefore = session.OpenId;
		int currentPickBefore = session.CurrentPick;

		// Same string reassignment (lead regression case): must drop caches and read disk.
		MetaProgressStore.OverrideFilePathForTests = _tempPath;
		MetaSettleSession fromDisk = MetaProgressStore.PendingSettlement;
		Assert.IsNotNull(fromDisk);
		Assert.AreNotSame(session, fromDisk);
		Assert.AreEqual(openIdBefore, fromDisk.OpenId);
		Assert.AreEqual(currentPickBefore, fromDisk.CurrentPick);
		CollectionAssert.AreEqual(activeBefore, fromDisk.ActiveSnapshotIds);
		Assert.IsTrue(fromDisk.Snapshot.Has(MetaFixedUnlockCatalog.DirectedPackId));
		Assert.IsFalse(fromDisk.Snapshot.Has(MetaFixedUnlockCatalog.RowWidthId), "reloaded Snapshot stays frozen even though fixedUnlocks gained RowWidthId");

		MetaProgress reloadedProgress = MetaProgressStore.Current; // also must not clobber _pendingSettlement
		Assert.IsTrue(reloadedProgress.fixedUnlocks.Contains(MetaFixedUnlockCatalog.RowWidthId));
		Assert.AreSame(fromDisk, MetaProgressStore.PendingSettlement, "reading Current must not overwrite _pendingSettlement");
		Assert.IsFalse(MetaProgressStore.PendingSettlement.Snapshot.Has(MetaFixedUnlockCatalog.RowWidthId));
		StringAssert.Contains("\"pendingSettlement\":{", File.ReadAllText(_tempPath));
	}

	[Test]
	public void EditMode_NullOverride_PendingSettlementSetterAndSaveWriteNothing()
	{
		if (Application.isPlaying)
			Assert.Ignore("EditMode-only guard: Play Mode intentionally saves through pendingSettlement setter.");

		MetaProgressStore.PendingSettlement = new MetaSettleSession { OpenId = "sentinel", BaseOpenId = "sentinel" };
		byte[] tempBefore = File.ReadAllBytes(_tempPath);
		Assert.Greater(tempBefore.Length, 0);

		string realSavePath = Path.Combine(Application.persistentDataPath, "meta_progress.json");
		bool realExisted = File.Exists(realSavePath);
		DateTime realWriteTime = realExisted ? File.GetLastWriteTimeUtc(realSavePath) : DateTime.MinValue;

		try
		{
			MetaProgressStore.OverrideFilePathForTests = null;
			MetaProgressStore.PendingSettlement = new MetaSettleSession { OpenId = "must_not_write", BaseOpenId = "must_not_write" };
			MetaProgressStore.Save();
		}
		finally
		{
			MetaProgressStore.OverrideFilePathForTests = _tempPath;
			MetaProgressStore.ResetForTests();
		}

		CollectionAssert.AreEqual(tempBefore, File.ReadAllBytes(_tempPath), "Save with null override never writes the last temp file");
		Assert.AreEqual(realExisted, File.Exists(realSavePath), "EditMode Save with null override never creates real meta_progress.json");
		if (realExisted)
			Assert.AreEqual(realWriteTime, File.GetLastWriteTimeUtc(realSavePath), "EditMode Save with null override never touches real meta_progress.json");
	}

	[Test]
	public void DirectedAndGradeOverflowConfig_AssetAndDefaults_Are030_010_050_And_1()
	{
		var defaults = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			Assert.AreEqual(1f, defaults.gradeOverflow);
			Assert.AreEqual(0.3f, defaults.directedChance);
			Assert.AreEqual(0.1f, defaults.directedPerTier);
			Assert.AreEqual(0.5f, defaults.directedCap);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(defaults);
		}

		MetaConfigSO assetCfg = AssetDatabase.LoadAssetAtPath<MetaConfigSO>(ConfigAssetPath);
		Assert.IsNotNull(assetCfg, "MetaConfig.asset must exist at " + ConfigAssetPath);
		Assert.AreEqual(1f, assetCfg.gradeOverflow);
		Assert.AreEqual(0.3f, assetCfg.directedChance);
		Assert.AreEqual(0.1f, assetCfg.directedPerTier);
		Assert.AreEqual(0.5f, assetCfg.directedCap);

		var p = new MetaProgress();
		Assert.AreEqual(0.3f, MetaRollService.DirectedP(p, assetCfg), 0.0001f);
		p.AddMetaTier("dir");
		Assert.AreEqual(0.4f, MetaRollService.DirectedP(p, assetCfg), 0.0001f);
		p.AddMetaTier("dir");
		Assert.AreEqual(0.5f, MetaRollService.DirectedP(p, assetCfg), 0.0001f);

		// Row-level P(>=1 Directed) with Gold live and no Meta pool in the snapshot:
		// G(k) = q*H(k-1) + (1-q)*(1-p)*G(k-1), H(k) = (1-p)^k -> P = 1 - G(width).
		var snap = MetaActiveSnapshot.Capture(new List<string> { MetaFixedUnlockCatalog.GoldPackId, MetaFixedUnlockCatalog.DirectedPackId });
		Assert.AreEqual(3, MetaRollService.RowWidth(snap, assetCfg));
		Assert.IsFalse(MetaRollService.MetaPoolOpen(snap, assetCfg));

		for (int tier = 0; tier < 3; tier++)
		{
			var distProgress = new MetaProgress();
			for (int k = 0; k < tier; k++) distProgress.AddMetaTier("dir");
			Assert.IsTrue(MetaRollService.GoldLive(snap, distProgress, _pool, assetCfg), "tier " + tier + " pool must have live Gold to match §3.2 math");

			double pDir = MetaRollService.DirectedP(distProgress, assetCfg);
			double q = assetCfg.goldChance;
			double goldLiveNoDir = 1.0, goldUsedNoDir = 1.0;
			for (int k = 0; k < MetaRollService.RowWidth(snap, assetCfg); k++)
			{
				goldLiveNoDir = q * goldUsedNoDir + (1.0 - q) * (1.0 - pDir) * goldLiveNoDir;
				goldUsedNoDir *= 1.0 - pDir;
			}
			double expected = 1.0 - goldLiveNoDir;

			var rng = new System.Random(1000 + tier);
			int rowsWithDirected = 0;
			for (int r = 0; r < 4000; r++)
			{
				List<MetaOffer> row = MetaRollService.RollRow(distProgress, _pool, snap, rng, assetCfg);
				for (int s = 0; s < row.Count; s++)
				{
					if (row[s].Kind == MetaOfferKind.Directed)
					{
						rowsWithDirected++;
						break;
					}
				}
			}
			double share = rowsWithDirected / 4000.0;
			Assert.AreEqual(expected, share, 0.03, "dir tier " + tier + " share=" + share.ToString("0.000") + " expected near " + expected);
		}
	}

	[Test]
	public void RareThrottleConfig_AssetAndDefaults_Are09_02_02()
	{
		var defaults = ScriptableObject.CreateInstance<MetaConfigSO>();
		try
		{
			Assert.AreEqual(0.09f, defaults.goldChance);
			Assert.AreEqual(0.2f, defaults.directedRareWeight);
			Assert.AreEqual(0.2f, defaults.rareFillWeight);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(defaults);
		}

		MetaConfigSO assetCfg = AssetDatabase.LoadAssetAtPath<MetaConfigSO>(ConfigAssetPath);
		Assert.IsNotNull(assetCfg, "MetaConfig.asset must exist at " + ConfigAssetPath);
		Assert.AreEqual(0.09f, assetCfg.goldChance);
		Assert.AreEqual(0.2f, assetCfg.directedRareWeight);
		Assert.AreEqual(0.2f, assetCfg.rareFillWeight);
	}

	[Test]
	public void RunXp_GradeOverflow1_FirstRunTableAndPicksCrossed()
	{
		Assert.AreEqual(1f, _cfg.gradeOverflow);
		var p = new MetaProgress();

		Assert.AreEqual(4f, MetaRollService.RunXp(4, 0, 2, p, _cfg), 0.0001f);
		Assert.AreEqual(3, MetaRollService.PicksCrossed(4f, 0, _cfg), "(4,0) -> 4 XP crosses CumNeed 1, 2, 4");

		float xp31 = MetaRollService.RunXp(3, 1, 2, p, _cfg);
		Assert.AreEqual(3.25f, xp31, 0.0001f);
		Assert.AreEqual(2, MetaRollService.PicksCrossed(xp31, 0, _cfg), "(3,1) -> 3.25 XP crosses CumNeed 1, 2");

		float xp22 = MetaRollService.RunXp(2, 2, 2, p, _cfg);
		Assert.AreEqual(2.5f, xp22, 0.0001f);
		Assert.AreEqual(2, MetaRollService.PicksCrossed(xp22, 0, _cfg), "(2,2) -> 2.5 XP crosses CumNeed 1, 2");

		float xp13 = MetaRollService.RunXp(1, 3, 2, p, _cfg);
		Assert.AreEqual(0.875f, xp13, 0.0001f);
		Assert.AreEqual(0, MetaRollService.PicksCrossed(xp13, 0, _cfg), "(1,3) -> 0.875 XP crosses nothing");

		float xp04 = MetaRollService.RunXp(0, 4, 2, p, _cfg);
		Assert.AreEqual(0.5f, xp04, 0.0001f);
		Assert.AreEqual(0, MetaRollService.PicksCrossed(xp04, 0, _cfg), "(0,4) -> 0.5 XP crosses nothing");

		// Cumulative chaining: 4 XP (3 picks granted, CumNeed(4)=6) then +3.25 XP = 7.25 crosses only CumNeed(4)=6.
		Assert.AreEqual(1, MetaRollService.PicksCrossed(4f + xp31, 3, _cfg));
	}

	[Test]
	public void CatalogThresholds_StillMatchReferenceConfigMetadata()
	{
		MetaConfigSO assetCfg = AssetDatabase.LoadAssetAtPath<MetaConfigSO>(ConfigAssetPath);
		Assert.IsNotNull(assetCfg);

		var go = new GameObject("MetaClaimGatingCatalogPhase");
		try
		{
			var pm = go.AddComponent<PhaseManager>();
			CollectionAssert.AreEqual(new[] { 4, 8 }, pm.runTierStartGames);
			CollectionAssert.AreEqual(new[] { 4, 6, 10, 20 }, pm.slotCeilingGames);

			CollectionAssert.AreEqual(pm.runTierStartGames, new[] { GamesOf(MetaFixedUnlockCatalog.RunShapeG4Id), GamesOf(MetaFixedUnlockCatalog.RunShapeG8Id) });
			CollectionAssert.AreEqual(pm.slotCeilingGames, new[]
			{
				GamesOf(MetaFixedUnlockCatalog.CeilingG4Id), GamesOf(MetaFixedUnlockCatalog.CeilingG6Id),
				GamesOf(MetaFixedUnlockCatalog.CeilingG10Id), GamesOf(MetaFixedUnlockCatalog.CeilingG20Id)
			});

			Assert.AreEqual(1, assetCfg.directedFromGame);
			Assert.AreEqual(GamesOf(MetaFixedUnlockCatalog.DirectedPackId), assetCfg.directedFromGame);
			Assert.AreEqual(2, assetCfg.goldFromGame);
			Assert.AreEqual(GamesOf(MetaFixedUnlockCatalog.GoldPackId), assetCfg.goldFromGame);
			Assert.AreEqual(8, assetCfg.wideRowFromGame);
			Assert.AreEqual(GamesOf(MetaFixedUnlockCatalog.RowWidthId), assetCfg.wideRowFromGame);
			Assert.AreEqual(10, assetCfg.metaPoolFromGame);
			Assert.AreEqual(assetCfg.metaPoolFromGame + 1, GamesOf(MetaFixedUnlockCatalog.MetaPoolId));
			Assert.AreEqual(11, GamesOf(MetaFixedUnlockCatalog.MetaPoolId));
			Assert.AreEqual(10, MetaFixedUnlockCatalog.XpGainGrantGames);
			Assert.AreEqual(MetaFixedUnlockCatalog.XpGainGrantGames, GamesOf(MetaFixedUnlockCatalog.XpGainId));
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
		}
	}

	// ---------------------------------------------------------------- helpers

	private static int GamesOf(string id)
	{
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.All)
			if (def.Id == id) return def.Games;
		throw new AssertionException("Unknown catalog id in test: " + id);
	}

	/// <summary>
	/// 72 non-utility combat cards across 9 non-overlapping tag kinds (8 per kind: 2 Rare + 6 Uncommon)
	/// so AvailableKinds is 9, unowned Rares exist for GoldLive, and packs never run out of cards.
	/// </summary>
	private static List<MetaCardRef> BuildPool()
	{
		var kinds = new[]
		{
			EnumStorage.Tag.Revive, EnumStorage.Tag.Believer, EnumStorage.Tag.Curse,
			EnumStorage.Tag.Bury, EnumStorage.Tag.DeathRattle, EnumStorage.Tag.Enhance,
			EnumStorage.Tag.EnhanceReaction, EnumStorage.Tag.MultiAttack, EnumStorage.Tag.Passive
		};
		var pool = new List<MetaCardRef>();
		for (int k = 0; k < kinds.Length; k++)
		{
			for (int j = 0; j < 8; j++)
			{
				pool.Add(new MetaCardRef
				{
					TypeID = "CGT_K" + k + "_" + j,
					Rarity = j < 2 ? EnumStorage.Rarity.Rare : EnumStorage.Rarity.Uncommon,
					Tags = new[] { kinds[k] },
					IsCombat = true,
					IsUtility = false,
					IsStableTarget = true
				});
			}
		}
		return pool;
	}

	private sealed class BypassSimulation
	{
		public readonly List<List<MetaOffer>> Rows = new List<List<MetaOffer>>();
		public readonly List<string> ClaimedCards = new List<string>();
		public readonly List<string> ClaimedMeta = new List<string>();
	}

	/// <summary>
	/// Mirrors MetaSettleService.ApplyRunEnd's auto-bypass loop statement-for-statement on games=1 (wins=4, losses=0,
	/// target=2) so sequence-equal claimed lists prove ApplyRunEnd rolled rows with PRE-mark active on the same rng stream.
	/// </summary>
	private BypassSimulation SimulateBypass(MetaConfigSO cfg, System.Random rng, bool recaptureAfterMark)
	{
		var progress = new MetaProgress();
		float xp = MetaRollService.RunXp(4, 0, 2, progress, cfg);
		progress.careerXp += xp;
		progress.concludedRuns = Math.Max(progress.concludedRuns, 1);
		int granted = MetaRollService.PicksCrossed(progress.careerXp, progress.picksGranted, cfg);
		int firstPickIndex = progress.picksGranted + 1;
		progress.picksGranted += granted;

		MetaActiveSnapshot preActive = MetaActiveSnapshot.Capture(progress.fixedUnlocks);
		foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(1, progress.fixedUnlocks))
			progress.fixedUnlocks.Add(def.Id);
		MetaActiveSnapshot rollSnap = recaptureAfterMark ? MetaActiveSnapshot.Capture(progress.fixedUnlocks) : preActive;

		var sim = new BypassSimulation();
		var claimedThisRunEnd = new HashSet<string>();
		for (int i = 0; i < granted; i++)
		{
			int pickIndex = firstPickIndex + i;
			List<MetaOffer> row = MetaRollService.RollRow(progress, _pool, rollSnap, rng, cfg);
			sim.Rows.Add(row);
			if (row.Count == 0) continue;
			MetaOffer offer = row[0];
			List<string> picked = MetaRollService.Materialize(offer, progress, _pool, pickIndex, rng, claimedThisRunEnd, cfg);
			if (offer.Kind == MetaOfferKind.Meta)
			{
				foreach (string id in picked)
				{
					progress.AddMetaTier(id);
					sim.ClaimedMeta.Add(id);
				}
			}
			else
			{
				foreach (string id in picked)
				{
					progress.owned.Add(id);
					claimedThisRunEnd.Add(id);
					sim.ClaimedCards.Add(id);
				}
			}
		}
		return sim;
	}

	private static int CountOffers(List<List<MetaOffer>> rows, MetaOfferKind kind)
	{
		int n = 0;
		foreach (List<MetaOffer> row in rows)
			foreach (MetaOffer offer in row)
				if (offer.Kind == kind) n++;
		return n;
	}

	private static int FindNonRefreshSlot(List<MetaOffer> row)
	{
		for (int i = 0; i < row.Count; i++)
		{
			MetaOffer o = row[i];
			if (o.Kind != MetaOfferKind.Meta || o.MetaIds == null || !o.MetaIds.Contains("refresh")) return i;
		}
		return -1;
	}

	private static string RowSignatureOfRow(List<MetaOffer> row)
	{
		var parts = new List<string>();
		foreach (MetaOffer o in row)
			parts.Add((int)o.Kind + ":" + o.DirectedKind + ":[" + (o.MetaIds == null ? "" : string.Join(",", o.MetaIds)) + "]");
		return string.Join("|", parts);
	}

	private static List<string> RowListSignatures(List<List<MetaOffer>> rows)
	{
		var list = new List<string>();
		foreach (List<MetaOffer> row in rows) list.Add(RowSignatureOfRow(row));
		return list;
	}

	private static List<string> RowSignatures(MetaSettleSession session)
	{
		var list = new List<string>();
		foreach (MetaSettlePick pick in session.Picks)
			list.Add((pick.Claimed ? "1" : "0") + "@" + RowSignatureOfRow(pick.Row));
		return list;
	}

	private static bool[] MembershipVector(MetaActiveSnapshot snap)
	{
		var vector = new bool[MetaFixedUnlockCatalog.All.Count];
		for (int i = 0; i < vector.Length; i++)
			vector[i] = snap.Has(MetaFixedUnlockCatalog.All[i].Id);
		return vector;
	}

	private sealed class SessionStateCopy
	{
		public string OpenId;
		public string BaseOpenId;
		public int RowRevision;
		public float Xp;
		public int PicksGranted;
		public int Games;
		public int FirstPickIndex;
		public int CurrentPick;
		public bool FixedUnlocksPresented;
		public bool Committed;
		public List<string> FixedUnlockIds;
		public List<string> ActiveSnapshotIds;
		public List<bool> PickClaimed = new List<bool>();
		public List<string> PickRows = new List<string>();
		public List<int> DirectedKindsFlat = new List<int>();
		public List<List<string>> MetaIdsFlat = new List<List<string>>();
		public List<int> RowCounts = new List<int>();

		public SessionStateCopy(MetaSettleSession s)
		{
			OpenId = s.OpenId;
			BaseOpenId = s.BaseOpenId;
			RowRevision = s.RowRevision;
			Xp = s.Xp;
			PicksGranted = s.PicksGranted;
			Games = s.Games;
			FirstPickIndex = s.FirstPickIndex;
			CurrentPick = s.CurrentPick;
			FixedUnlocksPresented = s.FixedUnlocksPresented;
			Committed = s.Committed;
			FixedUnlockIds = new List<string>(s.FixedUnlockIds);
			ActiveSnapshotIds = new List<string>(s.ActiveSnapshotIds);
			foreach (MetaSettlePick pick in s.Picks)
			{
				PickClaimed.Add(pick.Claimed);
				RowCounts.Add(pick.Row.Count);
				PickRows.Add(RowSignatureOfRow(pick.Row));
				foreach (MetaOffer o in pick.Row)
				{
					DirectedKindsFlat.Add(o.DirectedKind);
					MetaIdsFlat.Add(o.MetaIds == null ? new List<string>() : new List<string>(o.MetaIds));
				}
			}
		}

		public void AssertMatches(MetaSettleSession actual)
		{
			Assert.AreEqual(OpenId, actual.OpenId, "OpenId");
			Assert.AreEqual(BaseOpenId, actual.BaseOpenId, "BaseOpenId");
			Assert.AreEqual(RowRevision, actual.RowRevision, "RowRevision");
			Assert.AreEqual(Xp, actual.Xp, 0.0001f, "Xp");
			Assert.AreEqual(PicksGranted, actual.PicksGranted, "PicksGranted");
			Assert.AreEqual(Games, actual.Games, "Games");
			Assert.AreEqual(FirstPickIndex, actual.FirstPickIndex, "FirstPickIndex");
			Assert.AreEqual(CurrentPick, actual.CurrentPick, "CurrentPick");
			Assert.AreEqual(FixedUnlocksPresented, actual.FixedUnlocksPresented, "FixedUnlocksPresented");
			Assert.AreEqual(Committed, actual.Committed, "Committed");
			CollectionAssert.AreEqual(FixedUnlockIds, actual.FixedUnlockIds, "FixedUnlockIds");
			CollectionAssert.AreEqual(ActiveSnapshotIds, actual.ActiveSnapshotIds, "ActiveSnapshotIds");
			Assert.AreEqual(PickClaimed.Count, actual.Picks.Count, "Picks count");

			int flat = 0;
			for (int i = 0; i < PickClaimed.Count; i++)
			{
				Assert.AreEqual(PickClaimed[i], actual.Picks[i].Claimed, "Picks[" + i + "].Claimed");
				Assert.AreEqual(RowCounts[i], actual.Picks[i].Row.Count, "Picks[" + i + "].Row.Count");
				Assert.AreEqual(PickRows[i], RowSignatureOfRow(actual.Picks[i].Row), "Picks[" + i + "].Row kinds+ids");
				for (int j = 0; j < actual.Picks[i].Row.Count; j++)
				{
					MetaOffer o = actual.Picks[i].Row[j];
					Assert.IsNotNull(o.MetaIds, "MetaIds list deserialized non-null");
					Assert.AreEqual(DirectedKindsFlat[flat], o.DirectedKind, "DirectedKind at pick " + i + " slot " + j);
					CollectionAssert.AreEqual(MetaIdsFlat[flat], o.MetaIds, "MetaIds at pick " + i + " slot " + j);
					flat++;
				}
			}
		}
	}
}
