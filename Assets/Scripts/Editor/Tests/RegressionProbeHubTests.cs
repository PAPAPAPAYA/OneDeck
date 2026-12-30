using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DefaultNamespace;
using NUnit.Framework;
using OneDeckPlayTools;
using UnityEditor;
using UnityEngine;

/// <summary>Pure EditMode unit and catalog-integrity tests for Regression Probe Hub v2 (never enters Play).</summary>
public class RegressionProbeHubTests
{
	private const string PrematureSpecId = "combat.premature.consume_ju_on_stage";
	private const string SpikeSpecId = "combat.spike_skeleton.off_reveal_attack";
	private const string PriestSpecId = "combat.rift_priest.two_tokens_pop_slot";
	private const string DeathbedSpecId = "combat.deathbed_grant.driver_strike";
	private const string LayersSpecId = "combat.premature.curse_layers_to_consume_pos";

	private static RequestSnapshot Rq(AnimationRequestType type, string[] targets = null, int maxPerTargetProj = 1, bool customEnd = false)
	{
		return new RequestSnapshot
		{
			Type = type,
			TargetCardTypeIds = targets != null ? targets.ToList() : new List<string>(),
			MaxPerTargetProjectileCount = maxPerTargetProj,
			ProjectileCount = maxPerTargetProj,
			HasCustomProjectileEnd = customEnd
		};
	}

	private static RecorderSnapshot Rec(string card, string objName, bool reveal, params RequestSnapshot[] reqs)
	{
		return new RecorderSnapshot
		{
			InstanceId = 100,
			ChainId = 1,
			SourceCardTypeId = card,
			EffectObjectName = objName,
			SourceWasInRevealZone = reveal,
			Requests = reqs.ToList()
		};
	}

	[Test]
	public void Parser_ReadsScenarioProbeAndExtractsCheckUntilNextBoldLabelOrSection()
	{
		const string md = "# Sample title\n\n" +
			"> Status: active\n> Title: Sample title\n> Category: visual\n> EditMode: fail\n> Play: pending\n> PlayTier: T1\n> VerifyMode: manual\n\n" +
			"## Scenario\n\nBody\n\n" +
			"## Verify\n\n**Card:** PREMATURE + JU_ON\n\n**Check:** Premature pops JU_ON to top and lands cleanly.\n\n**Note:** Ignore this label.\n\n" +
			"## Probe\n\n- Trigger: combat.reveal\n- Window: 2.5\n- ScenarioProbe: combat.premature.consume_ju_on_stage\n\n" +
			"## Play Evidence\n\n- 2026-12-01 | session=s | kind=manual | tier=T1 | result=pass | old note **bold** not part of check\n";
		RcCatalogEntry e = RcMarkdownParser.Parse("RC-20261201-sample", md, "Assets/docs.md");
		Assert.AreEqual("active", e.Status);
		Assert.AreEqual("pending", e.Play);
		Assert.AreEqual("visual", e.Category);
		Assert.AreEqual("fail", e.EditMode);
		Assert.AreEqual("Sample title", e.Title);
		Assert.AreEqual("combat.premature.consume_ju_on_stage", e.ScenarioProbe);
		Assert.AreEqual("2.5", e.Window);
		Assert.AreEqual("Premature pops JU_ON to top and lands cleanly.", e.CheckText);

		string noCheck = "Step 1 do something.\nStep 2 verify result.";
		Assert.AreEqual("Step 1 do something. Step 2 verify result.", RcMarkdownParser.ExtractCheckText(noCheck));
		Assert.IsNull(ScenarioProbeCatalog.Find(""));
		Assert.IsNull(ScenarioProbeCatalog.Find("combat.reveal"));
		Assert.IsNull(ScenarioProbeCatalog.Find("shop.reroll"));
	}

	[Test]
	public void RecorderMatcher_RejectsUnrelatedCardAndCoarseRevealTriggers()
	{
		ScenarioProbeSpec spec = ScenarioProbeCatalog.Find(PrematureSpecId);
		Assert.NotNull(spec);
		var boosterStage = Rec("BOOSTER", "stage friendly", true,
			Rq(AnimationRequestType.PopUpBatch),
			Rq(AnimationRequestType.StatusEffectProjectile, new[] { "JU_ON" }, 1, true),
			Rq(AnimationRequestType.SlotInBatch));
		Assert.IsFalse(spec.Recorder.Matches(boosterStage), "BOOSTER Stage must never match PREMATURE CurseEffect signature");

		var prematureWrongEffects = Rec("PREMATURE", "stage friendly", true,
			Rq(AnimationRequestType.PopUpBatch),
			Rq(AnimationRequestType.StatusEffectProjectile, new[] { "JU_ON" }, 1, true),
			Rq(AnimationRequestType.SlotInBatch));
		Assert.IsFalse(spec.Recorder.Matches(prematureWrongEffects), "Effect container type mismatch (StageEffect only) must fail");

		var exact = Rec("PREMATURE", "consume 1 hostile [ju-on] power, stage it", true,
			Rq(AnimationRequestType.PopUpBatch),
			Rq(AnimationRequestType.StatusEffectProjectile, new[] { "JU_ON" }, 1, true),
			Rq(AnimationRequestType.SlotInBatch));
		exact.EffectTypeNames = new List<string> { "CurseEffect", "StageEffect" };
		Assert.IsTrue(spec.Recorder.Matches(exact));
		Assert.IsFalse(exact.IsCostFailRecorder);

		exact.IsCostFailRecorder = true;
		Assert.IsFalse(spec.Recorder.Matches(exact), "Cost-fail recorders must never claim success mechanisms");
	}

	[Test]
	public void RecorderMatcher_EnforcesRevealZoneAndLinkedChildAncestry()
	{
		ScenarioProbeSpec spike = ScenarioProbeCatalog.Find(SpikeSpecId);
		Assert.IsFalse(spike.Recorder.Matches(Rec("SPIKE_SKELETON", "atk", true, Rq(AnimationRequestType.Attack))), "sourceWasInRevealZone=true must not match off-reveal spec");
		RecorderSnapshot spikeOff = Rec("SPIKE_SKELETON", "atk", false, Rq(AnimationRequestType.Attack));
		Assert.IsFalse(spike.Recorder.Matches(spikeOff), "Missing AttackEffect component on effectObject must fail");
		spikeOff.EffectTypeNames.Add("AttackEffect");
		Assert.IsTrue(spike.Recorder.Matches(spikeOff));

		ScenarioProbeSpec deathbed = ScenarioProbeCatalog.Find(DeathbedSpecId);
		RecorderSnapshot parent = Rec("DEATHBED_GRANT", "driver", false, Rq(AnimationRequestType.PopUp, new[] { "DEATHBED_GRANT" }));
		parent.EffectTypeNames.Add("BuriedCreatureAttackEffect");
		parent.InstanceId = 55;
		Assert.IsTrue(deathbed.Recorder.Matches(parent));
		Assert.IsNull(RecorderMatcher.FindLinkedChild(deathbed, parent, new List<RecorderSnapshot> { parent }), "Without child recorder causal pair must not complete");

		RecorderSnapshot child = Rec("SOME_OTHER", "strike", false, Rq(AnimationRequestType.Attack));
		child.InstanceId = 56;
		child.AncestorInstanceIds = new List<int> { 55 };
		child.EffectTypeNames.Add("AttackEffect");
		// Unrelated off-reveal AttackEffect with no ancestor link is not a child.
		Assert.IsNull(RecorderMatcher.FindLinkedChild(deathbed, parent, new List<RecorderSnapshot> { parent, childNoParent(child) }));
		Assert.NotNull(RecorderMatcher.FindLinkedChild(deathbed, parent, new List<RecorderSnapshot> { parent, child }));
	}

	private static RecorderSnapshot childNoParent(RecorderSnapshot src)
	{
		return new RecorderSnapshot
		{
			InstanceId = 999,
			SourceCardTypeId = src.SourceCardTypeId,
			EffectObjectName = src.EffectObjectName,
			EffectTypeNames = new List<string>(src.EffectTypeNames),
			Requests = src.Requests,
			AncestorInstanceIds = new List<int>()
		};
	}

	[Test]
	public void RecorderMatcher_EnforcesMinProjectileCountAndDistinctRequestQuantity()
	{
		ScenarioProbeSpec layers = ScenarioProbeCatalog.Find(LayersSpecId);
		RecorderSnapshot low = Rec("PREMATURE", "consume", true,
			Rq(AnimationRequestType.PopUpBatch),
			Rq(AnimationRequestType.StatusEffectProjectile, new[] { "JU_ON" }, 1, true),
			Rq(AnimationRequestType.SlotInBatch));
		low.EffectTypeNames.Add("CurseEffect");
		Assert.IsFalse(layers.Recorder.Matches(low), "1 layer must not match 2-layer projectile minimum");

		low.Requests[1].MaxPerTargetProjectileCount = 2;
		low.Requests[1].ProjectileCount = 2;
		Assert.IsTrue(layers.Recorder.Matches(low));

		ScenarioProbeSpec priest = ScenarioProbeCatalog.Find(PriestSpecId);
		RecorderSnapshot onePair = Rec("RIFT_PRIEST", "spawn", true,
			Rq(AnimationRequestType.MoveToPopUpPosition),
			Rq(AnimationRequestType.SlotIn));
		onePair.EffectTypeNames.Add("AddTempCard");
		Assert.IsFalse(priest.Recorder.Matches(onePair), "One token pair must not match 2-token spec");

		onePair.Requests.Add(Rq(AnimationRequestType.MoveToPopUpPosition));
		onePair.Requests.Add(Rq(AnimationRequestType.SlotIn));
		Assert.IsTrue(priest.Recorder.Matches(onePair));
	}

	private static ShopCardState Card(int id, string type, bool utility = false, bool meter = false, bool slot = true, string desc = "normal")
	{
		return new ShopCardState
		{
			InstanceId = id,
			CardTypeId = type,
			IsUtilityPassive = utility,
			IsDeckSizeMeter = meter,
			OccupiesDeckSlot = slot && !utility,
			CardDesc = desc,
			UtilityKind = utility ? "FreeReroll" : "None"
		};
	}

	private static ShopSnapshot ShopAt(double t, int free, int paid, params ShopCardState[] shelf)
	{
		return new ShopSnapshot
		{
			Time = t,
			Phase = EnumStorage.GamePhase.Shop,
			FreeRerollsLeft = free,
			PaidRerollsThisVisit = paid,
			Shelf = shelf.ToList()
		};
	}

	[Test]
	public void ShopReroll_UsesCounterDeltasOnlyAndRejectsReentryResetAndShelfGuessing()
	{
		ScenarioProbeSpec reroll = ScenarioProbeCatalog.Find("shop.reroll.counter_delta");
		ShopSnapshot s0 = ShopAt(10, 0, 0, Card(1, "A"), Card(2, "B"));
		ShopSnapshot sPaid = ShopAt(11, 0, 1, Card(3, "C"), Card(4, "D"));
		Assert.IsTrue(ShopProbeEvaluator.TryMatch(reroll, s0, sPaid, out string evidence, out _));
		StringAssert.Contains("paid reroll", evidence);

		ShopSnapshot sFree = ShopAt(12, 1, 1);
		ShopSnapshot sFreeAfter = ShopAt(13, 0, 1);
		Assert.IsTrue(ShopProbeEvaluator.TryMatch(reroll, sFree, sFreeAfter, out string evFree, out _));
		StringAssert.Contains("free reroll", evFree);

		// Shelf-only refresh signature change without counter change must NOT match.
		ShopSnapshot sShelfOnly = ShopAt(14, 1, 1, Card(8, "Z"), Card(9, "Y"));
		Assert.IsFalse(ShopProbeEvaluator.TryMatch(reroll, sFree, sShelfOnly, out _, out _));

		// Re-entering shop resets PaidRerollsThisVisit to 0 and grants free rerolls; FreeRerollsLeft drop on re-entry without Paid delta must be treated carefully.
		ShopSnapshot sBeforeReentry = ShopAt(20, 3, 2);
		ShopSnapshot sAfterReentry = ShopAt(21, 2, 0);
		Assert.IsFalse(ShopProbeEvaluator.TryMatch(reroll, sBeforeReentry, sAfterReentry, out _, out _), "Shop re-entry counter reset must not match");

		// PaidRerollsThisVisit reset with free reroll drop on same tick is also a visit reset, not a player reroll.
		ShopSnapshot sResetDrop = ShopAt(22, 1, 0);
		Assert.IsFalse(ShopProbeEvaluator.TryMatch(reroll, sBeforeReentry, sResetDrop, out _, out _));

		// Combat phase transitions never match shop reroll.
		ShopSnapshot combat = ShopAt(23, 0, 0);
		combat.Phase = EnumStorage.GamePhase.Combat;
		Assert.IsFalse(ShopProbeEvaluator.TryMatch(reroll, sPaid, combat, out _, out _));
	}

	[Test]
	public void ShopBuy_MatchesVerifiedShelfMovementAndCountersWithRerollExclusion()
	{
		ScenarioProbeSpec buyOcc = ScenarioProbeCatalog.Find("shop.buy.occupying_shelf_card");
		ShopSnapshot prev = ShopAt(10, 1, 0, Card(10, "SWORD"), Card(11, "GOBLIN_CHARGE_TEAM"));
		ShopSnapshot next = ShopAt(11, 1, 0, Card(11, "GOBLIN_CHARGE_TEAM"));
		next.PlayerDeck.Add(prev.Shelf[0]);
		Assert.IsTrue(ShopProbeEvaluator.TryMatch(buyOcc, prev, next, out string ev, out _));
		StringAssert.Contains("SWORD", ev);

		// Simultaneous reroll suppresses shelf-diff buy matching (stale slot replaced by reroll, not bought).
		ShopSnapshot rerollNext = ShopAt(11, 0, 0, Card(12, "OTHER"));
		Assert.IsFalse(ShopProbeEvaluator.TryMatch(buyOcc, prev, rerollNext, out _, out _));

		ScenarioProbeSpec meter = ScenarioProbeCatalog.Find("shop.buy.deck_slot_meter");
		ShopSnapshot mPrev = ShopAt(20, 0, 0, Card(21, "METER", false, true), Card(22, "PLAIN"));
		ShopSnapshot mNext = ShopAt(21, 0, 0, Card(22, "PLAIN"));
		mNext.DeckSlotPurchases = 1;
		mNext.DeckSize = 3;
		mPrev.DeckSize = 2;
		Assert.IsTrue(ShopProbeEvaluator.TryMatch(meter, mPrev, mNext, out string mEv, out _));
		StringAssert.Contains("METER", mEv);
		mNext.DeckSlotPurchases = 0;
		Assert.IsFalse(ShopProbeEvaluator.TryMatch(meter, mPrev, mNext, out _, out _));

		ScenarioProbeSpec util = ScenarioProbeCatalog.Find("shop.buy.utility_passive");
		ScenarioProbeSpec slotIdx = ScenarioProbeCatalog.Find("shop.buy.shelf_row0_on_four");
		ShopSnapshot p4 = ShopAt(30, 0, 0, Card(30, "C0"), Card(31, "C1"), Card(32, "C2"), Card(33, "C3", true));
		ShopSnapshot n0 = ShopAt(31, 0, 0, Card(31, "C1"), Card(32, "C2"), Card(33, "C3", true));
		n0.PlayerDeck.Add(p4.Shelf[0]);
		Assert.IsTrue(ShopProbeEvaluator.TryMatch(slotIdx, p4, n0, out _, out _));

		// Buy index 3 (second row) must NOT match row-0-only probe.
		ShopSnapshot pRow1 = ShopAt(40, 0, 0, Card(40, "A"), Card(41, "B"), Card(42, "C"), Card(43, "D"));
		ShopSnapshot nRow1 = ShopAt(41, 0, 0, Card(40, "A"), Card(41, "B"), Card(42, "C"));
		nRow1.PlayerDeck.Add(pRow1.Shelf[3]);
		Assert.IsFalse(ShopProbeEvaluator.TryMatch(slotIdx, pRow1, nRow1, out _, out _));

		ShopSnapshot uPrev = ShopAt(50, 0, 0, Card(50, "PASSIVE_X", true), Card(51, "SWORD_Y"));
		ShopSnapshot uNext = ShopAt(51, 0, 0, Card(51, "SWORD_Y"));
		uNext.PlayerDeck.Add(uPrev.Shelf[0]);
		Assert.IsTrue(ShopProbeEvaluator.TryMatch(util, uPrev, uNext, out _, out _));
	}

	[Test]
	public void CooldownAndTwoSecondDebounceBehaveOnSyntheticTimestamps()
	{
		var cd = new CooldownTracker();
		Assert.IsTrue(cd.TryAcquire("k", 100.0, 3.0));
		Assert.IsFalse(cd.TryAcquire("k", 102.99, 3.0));
		Assert.AreEqual(0.01, cd.Remaining("k", 102.99, 3.0), 1e-6);
		Assert.IsTrue(cd.TryAcquire("k", 103.0, 3.0));

		double deadline = DebouncePolicy.NextDeadlineAfterClick(50.0);
		Assert.AreEqual(52.0, deadline, 1e-6);
		Assert.IsFalse(DebouncePolicy.ShouldFlush(51.99, deadline, false, true), "Must not flush before full 2.0s idle");
		Assert.IsTrue(DebouncePolicy.ShouldFlush(52.0, deadline, false, true), "Must flush at 2.0s idle");
		Assert.IsFalse(DebouncePolicy.ShouldFlush(55.0, deadline, true, true), "Must never run a second process while one is running");
		Assert.IsFalse(DebouncePolicy.ShouldFlush(55.0, deadline, false, false), "Must not flush empty queue");

		// Sliding window: a click at 51.5 pushes deadline to 53.5, so 52.1 is no longer due.
		deadline = DebouncePolicy.NextDeadlineAfterClick(51.5);
		Assert.IsFalse(DebouncePolicy.ShouldFlush(52.1, deadline, false, true));
		Assert.IsTrue(DebouncePolicy.ShouldFlush(53.5, deadline, false, true));
	}

	[Test]
	public void BatchCommand_CollapsesPerRcInDictionaryAndIsAbaFreeWithUniqueNoteAndSafeArgs()
	{
		var queue = new Dictionary<string, PendingVerdict>(StringComparer.Ordinal);
		queue["RC-20260613-row20"] = new PendingVerdict { RcId = "RC-20260613-row20", Result = "pass", Note = "first", Tier = "T1" };
		// Newer click on same RC replaces older unsaved verdict in the Dictionary queue.
		queue["RC-20260613-row20"] = new PendingVerdict { RcId = "RC-20260613-row20", Result = "fail", Note = "second", Tier = "T1" };
		Assert.AreEqual(1, queue.Count);
		Assert.AreEqual("fail", queue["RC-20260613-row20"].Result);

		DateTime t0 = new DateTime(2026, 12, 29, 23, 50, 10, 100, DateTimeKind.Local);
		string notePass1 = RegressionVerdictWriter.BuildBatchNote(t0, 1);
		string noteFail = RegressionVerdictWriter.BuildBatchNote(t0.AddMilliseconds(50), 2);
		string notePass2 = RegressionVerdictWriter.BuildBatchNote(t0.AddMilliseconds(100), 3);
		Assert.AreNotEqual(notePass1, noteFail);
		Assert.AreNotEqual(noteFail, notePass2);
		Assert.AreNotEqual(notePass1, notePass2, "ABA pass->fail->pass must produce distinct --note values");

		var items = new List<PendingVerdict>
		{
			new PendingVerdict { RcId = "RC-20260613-row21", Result = "pass", Tier = "T1" },
			new PendingVerdict { RcId = "RC-20260613-row20", Result = "fail", Tier = "T1" }
		};
		string tag1 = RegressionVerdictWriter.BuildBatchSessionTag("play-20261229-235010", 1);
		string tag2 = RegressionVerdictWriter.BuildBatchSessionTag("play-20261229-235010", 2);
		Assert.AreNotEqual(tag1, tag2);
		Assert.IsFalse(tag1.Contains(" ") || tag1.Contains("|") || tag1.Contains("\n"));

		List<string> args = RegressionVerdictWriter.BuildBatchArguments(items, tag1, "T1", notePass1);
		Assert.AreEqual(2, args.Where(a => a == "--manual").Count(), "Expected one --manual flag per queued entry");
		Assert.IsTrue(args.Contains("RC-20260613-row20=fail") && args.Contains("RC-20260613-row21=pass"));
		int ti = args.IndexOf("--tier");
		Assert.AreEqual("T1", args[ti + 1]);
		int ni = args.IndexOf("--note");
		Assert.AreEqual(notePass1, args[ni + 1]);

		string joined = RegressionVerdictWriter.JoinArguments(args);
		StringAssert.Contains("\"review ", joined);
		StringAssert.Contains("RC-20260613-row20=fail", joined);
		Assert.IsFalse(joined.Contains("\"RC-"), "RC manual args must stay unquoted plain RC=result tokens");
	}

	[Test]
	public void SequenceAndPhaseEdgeMatchersRequireExactOrderAndCleanAnimationFinish()
	{
		ScenarioProbeSpec banner = ScenarioProbeCatalog.Find("phase.relic_white_banner.after_shuffle");
		Assert.NotNull(banner);

		// Banner before Shuffle: only Banner in first observation -> no match.
		var tracker = new SequenceProbeTracker(banner.Sequence);
		RecorderSnapshot bannerRec = Rec("RELIC_WHITE_BANNER", "stage max attack friendly on round start", false,
			Rq(AnimationRequestType.MoveToTopPopUpBatch, new[] { "BOOSTER" }, 1, false));
		bannerRec.InstanceId = 1;
		bannerRec.EffectTypeNames.Add("StageEffect");
		Assert.AreEqual(0, tracker.Update(new List<RecorderSnapshot> { bannerRec }, 100.0).Count, "Banner before Shuffle must not match");

		RecorderSnapshot shuffleRec = Rec("START", "shuffle", false, Rq(AnimationRequestType.Shuffle));
		shuffleRec.InstanceId = 2;
		// Shuffle at t=101, then Banner at t=102 -> matches within 4s window.
		Assert.AreEqual(0, tracker.Update(new List<RecorderSnapshot> { shuffleRec }, 101.0).Count);
		RecorderSnapshot bannerRec2 = Rec("RELIC_WHITE_BANNER", "stage max attack friendly on round start", false,
			Rq(AnimationRequestType.MoveToTopPopUpBatch, new[] { "BOOSTER" }, 1, false));
		bannerRec2.InstanceId = 3;
		bannerRec2.EffectTypeNames.Add("StageEffect");
		Assert.AreEqual(1, tracker.Update(new List<RecorderSnapshot> { bannerRec2 }, 102.0).Count, "Shuffle then Banner within window must match");

		// Expired window case in fresh tracker.
		var tracker2 = new SequenceProbeTracker(banner.Sequence);
		RecorderSnapshot s1 = Rec("START", "shuffle", false, Rq(AnimationRequestType.Shuffle)); s1.InstanceId = 11;
		tracker2.Update(new List<RecorderSnapshot> { s1 }, 200.0);
		RecorderSnapshot b1 = Rec("RELIC_WHITE_BANNER", "stage max attack friendly on round start", false,
			Rq(AnimationRequestType.MoveToTopPopUpBatch, new[] { "BOOSTER" }, 1, false));
		b1.InstanceId = 12; b1.EffectTypeNames.Add("StageEffect");
		Assert.AreEqual(0, tracker2.Update(new List<RecorderSnapshot> { b1 }, 205.0).Count, "Banner 5s after Shuffle must exceed 4s window");

		// Same-tick Shuffle + Banner cascade (synchronous afterShuffle listener firing in same frame).
		var tracker3 = new SequenceProbeTracker(banner.Sequence);
		RecorderSnapshot sSame = Rec("START", "shuffle", false, Rq(AnimationRequestType.Shuffle)); sSame.InstanceId = 21;
		RecorderSnapshot bSame = Rec("RELIC_WHITE_BANNER", "stage max attack friendly on round start", false,
			Rq(AnimationRequestType.MoveToTopPopUpBatch, new[] { "BOOSTER" }, 1, false));
		bSame.InstanceId = 22; bSame.EffectTypeNames.Add("StageEffect");
		Assert.AreEqual(1, tracker3.Update(new List<RecorderSnapshot> { bSame, sSame }, 300.0).Count, "Same-tick Shuffle+Banner must match");

		ScenarioProbeSpec exitSpec = ScenarioProbeCatalog.Find("phase.combat_exit.waits_for_animations");
		var edge = new PhaseEdgeTracker();
		// Combat with animations playing at exit (no clean finish yet) must NOT match.
		Assert.IsFalse(edge.Update(exitSpec, MakeCombatSnap(10, true), out _));
		Assert.IsFalse(edge.Update(exitSpec, MakeCombatSnap(11, true), out _));
		ShopSnapshot exitDirty = MakeCombatSnap(12, true);
		exitDirty.Phase = EnumStorage.GamePhase.Result;
		Assert.IsFalse(edge.Update(exitSpec, exitDirty, out _), "Combat->Result while isPlayingEffectAnimations=true must not match clean-exit check");

		// Fresh sequence: animations play, then finish cleanly before Combat->Result edge.
		var edge2 = new PhaseEdgeTracker();
		edge2.Update(exitSpec, MakeCombatSnap(20, true), out _);
		edge2.Update(exitSpec, MakeCombatSnap(21, false), out _);
		ShopSnapshot exitClean = MakeCombatSnap(21.5, false);
		exitClean.Phase = EnumStorage.GamePhase.Result;
		Assert.IsTrue(edge2.Update(exitSpec, exitClean, out string ev));
		StringAssert.Contains("Combat -> Result", ev);
	}

	private static ShopSnapshot MakeCombatSnap(double t, bool playing)
	{
		return new ShopSnapshot { Time = t, Phase = EnumStorage.GamePhase.Combat, IsPlayingEffectAnimations = playing };
	}

	[Test]
	public void CatalogIntegrity_AllRcScenarioProbesRegisteredAndAllSpecCardIdsExistOnPrefabs()
	{
		string projectRoot = Directory.GetParent(Application.dataPath).FullName;
		string rcDir = Path.Combine(projectRoot, "docs", "regression");
		Assert.IsTrue(Directory.Exists(rcDir));
		int referencedProbeCount = 0;
		foreach (string file in Directory.GetFiles(rcDir, "RC-*.md"))
		{
			string id = Path.GetFileNameWithoutExtension(file);
			RcCatalogEntry entry = RcMarkdownParser.Parse(id, File.ReadAllText(file), file);
			if (!string.IsNullOrWhiteSpace(entry.ScenarioProbe))
			{
				ScenarioProbeSpec spec = ScenarioProbeCatalog.Find(entry.ScenarioProbe);
				Assert.NotNull(spec, $"RC '{id}' references unknown ScenarioProbe '{entry.ScenarioProbe}'");
				Assert.AreEqual(id, spec.SourceRcId, $"ScenarioProbe '{spec.Id}' SourceRcId must match the referencing RC id");
				referencedProbeCount++;
			}
		}
		Assert.GreaterOrEqual(referencedProbeCount, 25, "Curated initial ScenarioProbe batch should cover ~25-40 entries");

		// Build real prefab cardTypeID -> prefab map from Assets/Prefabs/Cards only.
		var prefabByTypeId = new Dictionary<string, GameObject>(StringComparer.Ordinal);
		foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Cards" }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (go == null) continue;
			CardScript cs = go.GetComponent<CardScript>();
			if (cs == null || string.IsNullOrEmpty(cs.cardTypeID)) continue;
			if (!prefabByTypeId.ContainsKey(cs.cardTypeID)) prefabByTypeId[cs.cardTypeID] = go;
		}
		Assert.Greater(prefabByTypeId.Count, 50, "Production card prefabs must be discoverable under Assets/Prefabs/Cards");

		var checkedIds = new HashSet<string>(StringComparer.Ordinal);
		foreach (ScenarioProbeSpec spec in ScenarioProbeCatalog.All)
		{
			foreach (string id in CollectLiteralCardIds(spec)) checkedIds.Add(id);

			if (spec.Recorder != null && !string.IsNullOrEmpty(spec.Recorder.EffectObjectName) && spec.Recorder.SourceCardTypeIds != null && spec.Recorder.SourceCardTypeIds.Count == 1)
			{
				string cardId = spec.Recorder.SourceCardTypeIds[0];
				Assert.IsTrue(prefabByTypeId.TryGetValue(cardId, out GameObject prefab), $"cardTypeID '{cardId}' for spec '{spec.Id}' missing on prefabs");
				bool containerFound = prefab.GetComponentsInChildren<Transform>(true).Any(t =>
					t.name == spec.Recorder.EffectObjectName &&
					(spec.Recorder.EffectTypeNames == null || spec.Recorder.EffectTypeNames.Count == 0 || t.GetComponents<EffectScript>().Any(es => spec.Recorder.EffectTypeNames.Contains(es.GetType().Name))));
				Assert.IsTrue(containerFound, $"Spec '{spec.Id}' expects container '{spec.Recorder.EffectObjectName}' with effects [{string.Join(",", spec.Recorder.EffectTypeNames ?? new List<string>())}] on prefab '{cardId}', not found");
			}

			AssertEffectTypesPresentOnPrefab(prefabByTypeId, spec.Recorder, spec.Id + ".Recorder");
			AssertEffectTypesPresentOnPrefab(prefabByTypeId, spec.LinkedChildRecorder, spec.Id + ".LinkedChild");
			if (spec.Sequence != null) AssertEffectTypesPresentOnPrefab(prefabByTypeId, spec.Sequence.SecondRecorder, spec.Id + ".SequenceSecond");
		}
		foreach (string id in checkedIds)
		{
			Assert.IsTrue(prefabByTypeId.ContainsKey(id), $"ScenarioProbe catalog literal cardTypeID '{id}' does not exist on any real CardScript prefab");
		}
	}

	private static void AssertEffectTypesPresentOnPrefab(Dictionary<string, GameObject> prefabByTypeId, RecorderCondition cond, string label)
	{
		if (cond == null || cond.EffectTypeNames == null || cond.EffectTypeNames.Count == 0) return;
		if (cond.SourceCardTypeIds != null && cond.SourceCardTypeIds.Count > 0)
		{
			foreach (string cardId in cond.SourceCardTypeIds)
			{
				Assert.IsTrue(prefabByTypeId.TryGetValue(cardId, out GameObject prefab), $"cardTypeID '{cardId}' missing for {label}");
				bool allOnOneObject = prefab.GetComponentsInChildren<Transform>(true).Any(t =>
					(string.IsNullOrEmpty(cond.EffectObjectName) || t.name == cond.EffectObjectName) &&
					cond.EffectTypeNames.All(et => t.GetComponents<EffectScript>().Any(es => es != null && es.GetType().Name == et)));
				Assert.IsTrue(allOnOneObject, $"{label}: expected all EffectScript types [{string.Join(",", cond.EffectTypeNames)}] on GameObject '{cond.EffectObjectName}' of prefab {cardId}");
			}
		}
		else
		{
			bool foundAny = prefabByTypeId.Values.Any(prefab =>
				prefab.GetComponentsInChildren<Transform>(true).Any(t =>
					(string.IsNullOrEmpty(cond.EffectObjectName) || t.name == cond.EffectObjectName) &&
					cond.EffectTypeNames.All(et => t.GetComponents<EffectScript>().Any(es => es != null && es.GetType().Name == et))));
			Assert.IsTrue(foundAny, $"{label}: expected all EffectScript types [{string.Join(",", cond.EffectTypeNames)}] on GameObject '{cond.EffectObjectName}' on some card prefab");
		}
	}

	private static IEnumerable<string> CollectLiteralCardIds(ScenarioProbeSpec spec)
	{
		var set = new HashSet<string>(StringComparer.Ordinal);
		Action<RecorderCondition> addFrom = rc =>
		{
			if (rc == null) return;
			if (rc.SourceCardTypeIds != null) foreach (string s in rc.SourceCardTypeIds) if (!string.IsNullOrEmpty(s)) set.Add(s);
			if (rc.RequiredRequests != null) foreach (RequestCondition q in rc.RequiredRequests) if (q.TargetCardTypeIds != null) foreach (string s in q.TargetCardTypeIds) if (!string.IsNullOrEmpty(s)) set.Add(s);
		};
		addFrom(spec.Recorder);
		addFrom(spec.LinkedChildRecorder);
		if (spec.Sequence != null) addFrom(spec.Sequence.SecondRecorder);
		if (spec.ShopCardTypeIds != null) foreach (string s in spec.ShopCardTypeIds) if (!string.IsNullOrEmpty(s)) set.Add(s);
		return set;
	}
}
