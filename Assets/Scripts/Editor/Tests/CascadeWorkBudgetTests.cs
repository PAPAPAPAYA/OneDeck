using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using DefaultNamespace.Effects;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

public class CascadeWorkBudgetTests
{
	private HeadlessCombatRig rig;
	private readonly List<Object> _tempObjects = new List<Object>();

	private static readonly string[] Deck40Multiset =
	{
		"BLACKSMITH_4.0",
		"BLACKSMITH_4.0",
		"ELITE_REVIVER",
		"UTILITY_ODDS_1",
		"CURSE_THIRST_SHAMAN_4.0",
		"RELIC_WHITE_BANNER",
		"UTILITY_REROLL_1",
		"HEXBLADE",
	};

	[SetUp]
	public void SetUp()
	{
		rig = HeadlessCombatRig.Create(200, 1500, 60);
		rig.Guard.ResetState();
	}

	[TearDown]
	public void TearDown()
	{
		foreach (var obj in _tempObjects)
		{
			if (obj != null) Object.DestroyImmediate(obj);
		}
		_tempObjects.Clear();
		if (rig != null) rig.Dispose();
	}

	private static GameObject LoadCardPrefab(string cardTypeId)
	{
		string[] guids = AssetDatabase.FindAssets("t:Prefab " + cardTypeId, new[] { "Assets/Prefabs/Cards" });
		foreach (string guid in guids)
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (path.Contains("_DEPRECATED") || path.Contains("_DONT INCLUDE")) continue;
			var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			var cs = go != null ? go.GetComponent<CardScript>() : null;
			if (cs != null && cs.cardTypeID == cardTypeId) return go;
		}
		Assert.Fail("Active prefab not found for cardTypeID: " + cardTypeId);
		return null;
	}

	private DeckSO BuildDeck40DeckSO()
	{
		var deck = ScriptableObject.CreateInstance<DeckSO>();
		_tempObjects.Add(deck);
		deck.name = "Deck40-signature";
		deck.deck = new List<GameObject>();
		foreach (string id in Deck40Multiset)
		{
			deck.deck.Add(LoadCardPrefab(id));
		}
		return deck;
	}

	[Test]
	public void ConsumeCascadeWorkUpTo_WithinBudget_AccumulatesWithoutTripping()
	{
		rig.Guard.maxCascadeWorkUnitsPerCascade = 100;
		Assert.AreEqual(30, rig.Guard.ConsumeCascadeWorkUpTo(30));
		Assert.AreEqual(30, rig.Guard.CascadeWorkUsed);
		Assert.IsFalse(rig.Guard.CascadeWorkTripped);
		Assert.IsFalse(rig.Guard.ConclusionTripped);
	}

	[Test]
	public void ConsumeCascadeWorkUpTo_ExactBudget_DoesNotTrip_TripHappensOnExcess()
	{
		rig.Guard.maxCascadeWorkUnitsPerCascade = 100;
		Assert.AreEqual(60, rig.Guard.ConsumeCascadeWorkUpTo(60));
		Assert.AreEqual(40, rig.Guard.ConsumeCascadeWorkUpTo(40));
		Assert.AreEqual(100, rig.Guard.CascadeWorkUsed);
		Assert.IsFalse(rig.Guard.CascadeWorkTripped, "exact budget equality must not trip");

		Assert.AreEqual(0, rig.Guard.ConsumeCascadeWorkUpTo(1));
		Assert.IsTrue(rig.Guard.CascadeWorkTripped);
		Assert.IsTrue(rig.Guard.ConclusionTripped);
		Assert.IsNotNull(rig.Guard.Conclusion);
		Assert.AreEqual(BudgetCapKind.CascadeWork, rig.Guard.Conclusion.kind);
		Assert.AreEqual("cascadeWork", rig.Guard.Conclusion.ForcedReason);
		Assert.IsTrue(rig.Guard.RoundForceClearActive);
	}

	[Test]
	public void ConsumeCascadeWorkUpTo_CrossingBudget_RejectsWholeBatchWithoutRunningRemainder()
	{
		rig.Guard.maxCascadeWorkUnitsPerCascade = 100;
		Assert.AreEqual(90, rig.Guard.ConsumeCascadeWorkUpTo(90));
		Assert.AreEqual(0, rig.Guard.ConsumeCascadeWorkUpTo(20));
		Assert.AreEqual(100, rig.Guard.CascadeWorkUsed, "rejected batch must not consume leftover budget");
		Assert.IsTrue(rig.Guard.CascadeWorkTripped);
	}

	[Test]
	public void ConsumeCascadeWorkUpTo_DisabledCap_AccumulatesPeakWithoutTripping()
	{
		rig.Guard.maxCascadeWorkUnitsPerCascade = 0;
		Assert.AreEqual(50000, rig.Guard.ConsumeCascadeWorkUpTo(50000));
		Assert.AreEqual(20000, rig.Guard.ConsumeCascadeWorkUpTo(20000));
		Assert.AreEqual(70000, rig.Guard.CascadeWorkUsed);
		Assert.AreEqual(70000, rig.Guard.PeakCascadeWork);
		Assert.IsFalse(rig.Guard.CascadeWorkTripped);

		rig.Guard.ResetCascadeWork();
		Assert.AreEqual(0, rig.Guard.CascadeWorkUsed);
		Assert.AreEqual(70000, rig.Guard.PeakCascadeWork, "PeakCascadeWork survives per-cascade reset");
	}

	[Test]
	public void ResetGenerationGuards_ResetsCascadeWorkUsed_AndPreservesPeak()
	{
		rig.Guard.maxCascadeWorkUnitsPerCascade = 10000;
		rig.Guard.ConsumeCascadeWorkUpTo(50);
		rig.EffectChainManager.ResetGenerationGuards();
		Assert.AreEqual(0, rig.Guard.CascadeWorkUsed);
		Assert.AreEqual(50, rig.Guard.PeakCascadeWork);
		Assert.IsFalse(rig.Guard.CascadeWorkTripped);
	}

	[Test]
	public void ResetState_ClearsAllCascadeWorkState()
	{
		rig.Guard.maxCascadeWorkUnitsPerCascade = 10;
		rig.Guard.ConsumeCascadeWorkUpTo(11);
		Assert.IsTrue(rig.Guard.CascadeWorkTripped, "precondition: budget tripped");

		rig.Guard.ResetState();
		Assert.AreEqual(0, rig.Guard.CascadeWorkUsed);
		Assert.AreEqual(0, rig.Guard.PeakCascadeWork);
		Assert.IsFalse(rig.Guard.CascadeWorkTripped);
		Assert.IsFalse(rig.Guard.ConclusionTripped);
		Assert.IsFalse(rig.Guard.RoundForceClearActive);
	}

	[Test]
	public void InvokeEffectEvent_AfterCascadeWorkTrip_ReturnsImmediatelyWithoutTouchingRecorders()
	{
		GameObject cardGo = rig.CreateCard(true, "TestCard", "TEST_CARD");
		GameObject childGo = new GameObject("ChildContainer");
		childGo.transform.SetParent(cardGo.transform, false);
		_tempObjects.Add(childGo);

		var container = childGo.AddComponent<CostNEffectContainer>();
		container.checkCostEvent = new UnityEvent();
		container.effectEvent = new UnityEvent();
		int costChecks = 0;
		int effectsRun = 0;
		container.checkCostEvent.AddListener(() => costChecks++);
		container.effectEvent.AddListener(() => effectsRun++);
		rig.BridgeCard(cardGo);

		var beforeResult = container.InvokeEffectEvent();
		Assert.IsTrue(beforeResult.success, "off state: container executes normally before the trip");
		Assert.AreEqual(1, costChecks);
		Assert.AreEqual(1, effectsRun);
		rig.EffectChainManager.CloseOpenedChain();

		int openedBefore;
		Object currentBefore;
		rig.Guard.maxCascadeWorkUnitsPerCascade = 5;
		rig.Guard.ConsumeCascadeWorkUpTo(10);
		Assert.IsTrue(rig.Guard.CascadeWorkTripped, "precondition: cascade work budget tripped");

		openedBefore = rig.EffectChainManager.openedEffectRecorders.Count;
		currentBefore = rig.EffectChainManager.currentEffectRecorder;

		CostCheckResult afterResult = container.InvokeEffectEvent();
		Assert.IsTrue(afterResult.success, "post-trip early return uses normal success result, not cost-fail");
		Assert.AreEqual(1, costChecks, "post-trip container must return BEFORE checkCostEvent runs");
		Assert.AreEqual(1, effectsRun, "post-trip container must not run effectEvent");
		Assert.AreEqual(openedBefore, rig.EffectChainManager.openedEffectRecorders.Count,
			"post-trip early return must not push an unpopped recorder");
		Assert.AreSame(currentBefore, rig.EffectChainManager.currentEffectRecorder,
			"post-trip early return must leave currentEffectRecorder untouched");
	}

	[Test]
	public void Deck40SignaturePrefabs_PrefabWiringMatchesPlanSpec()
	{
		var expected = new Dictionary<string, string>
		{
			{ "BLACKSMITH_4.0", "Assets/Prefabs/Cards/4.0/0_Common/BLACKSMITH_4.0.prefab" },
			{ "ELITE_REVIVER", "Assets/Prefabs/Cards/4.0/0_Common/ELITE_REVIVER.prefab" },
			{ "UTILITY_ODDS_1", "Assets/Prefabs/Cards/4.0/0_Common/UTILITY_ODDS_1.prefab" },
			{ "CURSE_THIRST_SHAMAN_4.0", "Assets/Prefabs/Cards/4.0/1_Uncommon/CURSE_THIRST_SHAMAN_4.0.prefab" },
			{ "RELIC_WHITE_BANNER", "Assets/Prefabs/Cards/4.0/1_Uncommon/RELIC_WHITE_BANNER.prefab" },
			{ "UTILITY_REROLL_1", "Assets/Prefabs/Cards/4.0/0_Common/UTILITY_REROLL_1.prefab" },
			{ "HEXBLADE", "Assets/Prefabs/Cards/4.0/1_Uncommon/HEXBLADE.prefab" },
		};
		foreach (var pair in expected)
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(pair.Value);
			Assert.IsNotNull(prefab, "prefab missing at " + pair.Value);
			Assert.AreEqual(pair.Key, prefab.GetComponent<CardScript>().cardTypeID, "cardTypeID wiring");
		}
		Assert.IsTrue(AssetDatabase.LoadAssetAtPath<GameObject>(expected["HEXBLADE"])
			.GetComponentsInChildren<CurseEffect>(true).Length == 1, "HEXBLADE has CurseEffect");
		Assert.IsTrue(AssetDatabase.LoadAssetAtPath<GameObject>(expected["CURSE_THIRST_SHAMAN_4.0"])
			.GetComponentsInChildren<AttackGiverEffect>(true).Length >= 1, "SHAMAN has AttackGiverEffect");
	}

	[Test]
	public void Deck40SignaturePrefabs_CascadeWorkTripsBeforeTotalRevealGuard_OnAllReproSeeds()
	{
		// Safety in red runs: BOTH sides get dummy HP and GuardTotal is capped at 120 reveals so
		// the unfused engine stops at reveal 120 instead of exploding (no HP death, no hang).
		var deck = BuildDeck40DeckSO();
		foreach (int seed in new[] { 4242, 7 })
		{
			var opt = RunBudgetSim.Options.LoopDetection();
			opt.GuardTotal = 120;
			opt.GuardPerRound = 200;
			opt.GuardRounds = 50;
			opt.CascadeWorkPerCascade = 200;
			opt.OwnerHp = InfinityAttribution.DefaultDummyHp;

			var report = RunBudgetSim.RunVsDummy(deck, InfinityAttribution.DefaultDummySize,
				InfinityAttribution.DefaultDummyHp, seed, opt);
			Debug.Log("[CascadeWorkBudgetTests] seed=" + seed + " " + report.Summary);

			Assert.Less(report.TotalReveals, 120,
				"seed " + seed + ": cascade-work fuse must trip BEFORE the 120-reveal legacy safety cap: " + report.Summary);
			Assert.IsTrue(report.WorkExplosionTripped, "seed " + seed + ": WorkExplosionTripped expected: " + report.Summary);
			Assert.IsTrue(report.BudgetCapConcluded, "seed " + seed + ": forced conclusion expected: " + report.Summary);
			Assert.IsFalse(report.EnemyDied || report.OwnerDied, "seed " + seed + ": draw, not HP death: " + report.Summary);
			Assert.IsFalse(report.ArrangementCycleTripped, "seed " + seed + ": not a criterion-v2 arrangement cycle: " + report.Summary);
		}
	}

	[Test]
	public void Deck40SignaturePrefabs_DefaultThresholdStillUnderGuardTotal()
	{
		var deck = BuildDeck40DeckSO();
		foreach (int seed in new[] { 4242, 7 })
		{
			var opt = RunBudgetSim.Options.LoopDetection();
			opt.GuardTotal = 400;
			opt.GuardPerRound = 200;
			opt.GuardRounds = 60;
			opt.CascadeWorkPerCascade = -1;
			opt.OwnerHp = InfinityAttribution.DefaultDummyHp;

			var report = RunBudgetSim.RunVsDummy(deck, InfinityAttribution.DefaultDummySize,
				InfinityAttribution.DefaultDummyHp, seed, opt);

			Assert.IsTrue(report.WorkExplosionTripped,
				"seed " + seed + ": default CombatBudgetGuard threshold must trip on Deck 40: " + report.Summary);
			Assert.Less(report.TotalReveals, 400,
				"seed " + seed + ": must trip below InfinityBatchScan.ScanGuardTotal=400: " + report.Summary);
			Assert.IsFalse(report.EnemyDied || report.OwnerDied, "seed " + seed + ": forced draw, not HP death: " + report.Summary);
		}
	}

	private T CreateRigEffect<T>(GameObject parentCard) where T : EffectScript
	{
		var effectObj = new GameObject(typeof(T).Name);
		_tempObjects.Add(effectObj);
		effectObj.transform.SetParent(parentCard.transform, false);
		var effect = effectObj.AddComponent<T>();
		SetEffectField(effect, "myCard", parentCard);
		SetEffectField(effect, "myCardScript", parentCard.GetComponent<CardScript>());
		SetEffectField(effect, "combatManager", rig.CombatManager);
		return effect;
	}

	private static void SetEffectField(EffectScript effect, string fieldName, object value)
	{
		var f = typeof(EffectScript).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.IsNotNull(f, "EffectScript field " + fieldName + " not found");
		f.SetValue(effect, value);
	}

	[Test]
	public void TryAddAnimationRequest_DropsOnlyCallbackFreeOverflow()
	{
		var recGo = new GameObject("BoundedRecorder");
		_tempObjects.Add(recGo);
		var rec = recGo.AddComponent<EffectRecorder>();

		for (int i = 0; i < EffectRecorder.MaxRequestsPerRecorder; i++)
		{
			Assert.IsTrue(rec.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.AttackChange,
				statusEffectAmount = 1
			}));
		}
		Assert.AreEqual(EffectRecorder.MaxRequestsPerRecorder, rec.animationRequests.Count);
		Assert.AreEqual(0, rec.droppedVisualRequests);

		Assert.IsFalse(rec.TryAddAnimationRequest(new AnimationRequest { type = AnimationRequestType.PopUp }));
		Assert.AreEqual(EffectRecorder.MaxRequestsPerRecorder, rec.animationRequests.Count);
		Assert.AreEqual(1, rec.droppedVisualRequests);

		bool callbackInvoked = false;
		Assert.IsTrue(rec.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.SlotIn,
			onComplete = () => callbackInvoked = true
		}), "requests carrying onComplete callbacks must never be dropped");
		Assert.AreEqual(EffectRecorder.MaxRequestsPerRecorder + 1, rec.animationRequests.Count);
		var last = rec.animationRequests[rec.animationRequests.Count - 1];
		last.onComplete();
		Assert.IsTrue(callbackInvoked);
		Assert.IsFalse(rec.TryAddAnimationRequest(null), "null request rejected");
	}

	[Test]
	public void CloseOpenedChain_LargeAnimationList_CompletesAndCleansStateInSilenceAndVerboseModes()
	{
		var card = rig.CreateCard(true, "ChainOwnerCard", "CHAIN_TEST");
		rig.EffectChainManager.MakeANewEffectRecorder(card, card);
		var recGo = rig.EffectChainManager.currentEffectRecorder;
		Assert.IsNotNull(recGo, "MakeANewEffectRecorder created a recorder");
		var rec = recGo.GetComponent<EffectRecorder>();
		Assert.IsNotNull(rec);

		for (int i = 0; i < EffectRecorder.MaxRequestsPerRecorder + 50; i++)
		{
			rec.TryAddAnimationRequest(new AnimationRequest { type = AnimationRequestType.AttackChange });
		}
		Assert.AreEqual(EffectRecorder.MaxRequestsPerRecorder, rec.animationRequests.Count,
			"TryAddAnimationRequest hard-caps callback-free requests in an opened chain recorder");

		bool prevSilence = TestManager.TestRunSilence;
		try
		{
			TestManager.TestRunSilence = true;
			rig.EffectChainManager.CloseOpenedChain();
			Assert.AreEqual(0, rig.EffectChainManager.openedEffectRecorders.Count);
			Assert.IsNull(rig.EffectChainManager.currentEffectRecorder);

			// Reopen and close again with logging enabled to cover the bounded StringBuilder summary branch.
			rig.EffectChainManager.MakeANewEffectRecorder(card, card);
			TestManager.TestRunSilence = false;
			rig.EffectChainManager.CloseOpenedChain();
			Assert.AreEqual(0, rig.EffectChainManager.openedEffectRecorders.Count);
			Assert.IsNull(rig.EffectChainManager.currentEffectRecorder);
		}
		finally
		{
			TestManager.TestRunSilence = prevSilence;
			rig.EffectChainManager.CloseOpenedChain();
		}
	}

	[Test]
	public void GiveAttackToXFriendly_BasedOnIntSO_SmallCountPreservesOrderAndCounts()
	{
		rig.EnableProductionTriggerWiring();
		rig.SetCombatSeed(4242);
		Rng.InitCombat(4242);

		var ownerCard = rig.CreateCard(true, "GiverHost", "GIVER_HOST");
		ownerCard.GetComponent<CardScript>().cardType = EnumStorage.CardType.Creature;
		var poolCards = new List<CardScript>();
		for (int i = 0; i < 3; i++)
		{
			var c = rig.CreateCard(true, "PoolCreature" + i, "POOL_C" + i);
			c.GetComponent<CardScript>().cardType = EnumStorage.CardType.Creature;
			rig.CombatManager.combinedDeckZone.Add(c);
			poolCards.Add(c.GetComponent<CardScript>());
		}
		var so = ScriptableObject.CreateInstance<IntSO>();
		_tempObjects.Add(so);
		so.value = 12;

		var giver = CreateRigEffect<AttackGiverEffect>(ownerCard);
		giver.ownerIntSO = so;
		giver.enemyIntSO = so;
		giver.includeSelf = false;

		// Off/zero path: intSO.value == 0 grants nothing and captures nothing.
		so.value = 0;
		EffectChainManager.Me.MakeANewEffectRecorder(ownerCard, giver.gameObject);
		giver.GiveAttackToXFriendly_BasedOnIntSO();
		EffectChainManager.Me.CloseOpenedChain();
		foreach (var cs in poolCards) Assert.AreEqual(0, cs.attackGrowth, "zero IntSO grants no attack");
		Assert.AreEqual(0, rig.EffectChainManager.closedEffectRecorders[rig.EffectChainManager.closedEffectRecorders.Count - 1]
			.GetComponent<EffectRecorder>().animationRequests.Count);

		so.value = 12;
		EffectChainManager.Me.MakeANewEffectRecorder(ownerCard, giver.gameObject);
		giver.GiveAttackToXFriendly_BasedOnIntSO();
		var rec = EffectChainManager.Me.currentEffectRecorder.GetComponent<EffectRecorder>();
		EffectChainManager.Me.CloseOpenedChain();

		int totalGrowth = 0;
		foreach (var cs in poolCards) totalGrowth += cs.attackGrowth;
		Assert.AreEqual(12, totalGrowth, "12 points of attack distributed across the friendly creature pool");

		AnimationRequest projReq = null;
		foreach (var req in rec.animationRequests)
		{
			if (req.type == AnimationRequestType.StatusEffectProjectile) { projReq = req; break; }
		}
		Assert.IsNotNull(projReq, "StatusEffectProjectile batch captured");
		Assert.IsNotNull(projReq.projectileCountsPerTarget);
		Assert.AreEqual(projReq.targetCards.Count, projReq.projectileCountsPerTarget.Count);
		Assert.Greater(projReq.targetCards.Count, 0);
		var seenTargets = new HashSet<GameObject>();
		int sumCounts = 0;
		for (int i = 0; i < projReq.targetCards.Count; i++)
		{
			Assert.IsTrue(seenTargets.Add(projReq.targetCards[i]), "uniqueTargets contains no duplicate card");
			Assert.Greater(projReq.projectileCountsPerTarget[i], 0);
			sumCounts += projReq.projectileCountsPerTarget[i];
		}
		Assert.AreEqual(12, sumCounts, "projectileCountsPerTarget sums to total granted points");

		// Negative/budget branch: an over-budget request is rejected whole without granting any attack.
		int growthBeforeTrip = 0;
		foreach (var cs in poolCards) growthBeforeTrip += cs.attackGrowth;
		rig.Guard.maxCascadeWorkUnitsPerCascade = 5;
		so.value = 50;
		EffectChainManager.Me.MakeANewEffectRecorder(ownerCard, giver.gameObject);
		giver.GiveAttackToXFriendly_BasedOnIntSO();
		EffectChainManager.Me.CloseOpenedChain();
		int growthAfterTrip = 0;
		foreach (var cs in poolCards) growthAfterTrip += cs.attackGrowth;
		Assert.AreEqual(growthBeforeTrip, growthAfterTrip, "over-budget batch grants zero partial attack");
		Assert.IsTrue(rig.Guard.CascadeWorkTripped);
	}
}
