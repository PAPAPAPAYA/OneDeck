using System.Reflection;
using DefaultNamespace;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for the attack-attribute engine (AttackEffect + CardScript attack fields).
/// </summary>
public class AttackEffectTests : HeadlessCombatTestFixture
{
	[Test]
	public void Attack_DealsAttackPerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, EnemyStatus.hp, "2 segments x 3 attack = 6 damage");
	}

	[Test]
	public void Attack_CapturesOneAnimationRequestPerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();

		// The Attack capture lives in the per-segment recorder (scope-closed by
		// EndAttackSegmentScope), not in the attacker's own invocation recorder.
		Assert.AreEqual(1, EffectChainManager.closedEffectRecorders.Count, "1 segment -> 1 scope-closed segment recorder");
		var segmentRecorder = EffectChainManager.closedEffectRecorders[0].GetComponent<EffectRecorder>();
		Assert.AreEqual(1, segmentRecorder.animationRequests.Count, "1 segment -> 1 request");
		Assert.AreEqual(AnimationRequestType.Attack, segmentRecorder.animationRequests[0].type, "Should be Attack type");
		EffectChainManager.Me.CloseOpenedChain();
	}

	[Test]
	public void AttackTimes_DealsExplicitSegmentCount()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 4;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimes(3);
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(88, EnemyStatus.hp, "3 segments x 4 attack = 12 damage");
	}

	[Test]
	public void Attack_ZeroAttackDealsNoDamageAndNoAnimation()
	{
		var card = CreateCard(true, "Attacker");
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();

		var recorder = EffectChainManager.currentEffectRecorder.GetComponent<EffectRecorder>();
		Assert.AreEqual(0, recorder.animationRequests.Count, "0 attack resolves nothing");
		Assert.AreEqual(100, EnemyStatus.hp, "No damage with 0 attack");
		EffectChainManager.Me.CloseOpenedChain();
	}

	[Test]
	public void Attack_AppliesPermanentGrowth()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.ModifyAttack(1);
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(97, EnemyStatus.hp, "2 base + 1 growth = 3 damage");
	}

	[Test]
	public void Attack_AppliesThisRoundModifierUntilReset()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.ModifyAttackThisRound(-1);
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(98, EnemyStatus.hp, "3 - 1 this round = 2 damage");

		cs.ResetRoundAttackModifiers();
		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(95, EnemyStatus.hp, "After round reset: 3 damage again");
	}

	[Test]
	public void Attack_ResolvesDynamicAttackLive()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 1;
		cs.ModifyAttack(5);
		int dynamicValue = 7;
		cs.SetAttackResolver(() => dynamicValue);
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(93, EnemyStatus.hp, "Resolver wins over base + growth");

		dynamicValue = 10;
		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(83, EnemyStatus.hp, "Resolver re-read at settlement time");
	}

	[Test]
	public void Attack_RaisesOnAnyCardAttackedOncePerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		int attackCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(2, attackCount, "Per-segment redesign 2026-09-05: 2 segments -> 2 attack events");
	}

	[Test]
	public void Attack_ZeroAttackDoesNotRaiseAttackEvent()
	{
		var card = CreateCard(true, "Attacker");
		var atk = CreateEffect<AttackEffect>(card);

		int attackCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(0, attackCount, "No attack action when there is nothing to resolve");
	}

	[Test]
	public void AttackSelf_DealsAttackToSelf()
	{
		var card = CreateCard(true, "SelfAttacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, OwnerStatus.hp, "2 segments x 3 attack = 6 self damage");
	}

	[Test]
	public void AttackSelf_ZeroAttackDoesNothing()
	{
		var card = CreateCard(true, "SelfAttacker");
		var atk = CreateEffect<AttackEffect>(card);
		int friendlyCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => friendlyCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(100, OwnerStatus.hp, "No self damage with 0 attack");
		Assert.AreEqual(0, friendlyCount, "No attack action when there is nothing to resolve");
	}

	[Test]
	public void Attack_RaisesOnAnyFriendlyCardAttackedOncePerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		int attackCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => attackCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(2, attackCount, "Per-segment redesign 2026-09-05: 2 segments -> 2 friendly attack events");
	}

	[Test]
	public void Attack_FiresSameReactorOncePerSegment()
	{
		// RELIC_HIVE-style regression: a card reacting to the attack event through a REAL
		// CostNEffectContainer invocation must fire once PER SEGMENT — EndAttackSegmentScope
		// scope-closes its recorder so the chain pair guard does not block segment 2+.
		var attacker = CreateCard(true, "Attacker");
		var cs = attacker.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(attacker);

		var reactor = CreateCard(true, "Reactor");
		// CreateCostContainer initializes the UnityEvents (null at runtime after AddComponent)
		// and injects _myCardScript — the raw AddComponent path would NRE on effectEvent.
		var container = CreateCostContainer(reactor);
		var listener = reactor.AddComponent<GameEventListener>();
		listener.@event = GameEventStorage.onAnyFriendlyCardAttacked;
		listener.response.AddListener(container.InvokeEffectEventVoid);
		GameEventStorage.onAnyFriendlyCardAttacked.RegisterListener(listener);
		int reactionCount = 0;
		container.effectEvent.AddListener(() => reactionCount++);

		EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(2, reactionCount, "2 segments -> the same reactor container fires once per segment");
	}

	[Test]
	public void AttackSelf_RaisesBothAttackEventsOncePerSegment()
	{
		var card = CreateCard(true, "SelfAttacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		int anyCount = 0;
		int friendlyCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => anyCount++);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => friendlyCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(96, OwnerStatus.hp, "2 segments x 2 attack = 4 self damage");
		Assert.AreEqual(2, anyCount, "Self-attack raises onAnyCardAttacked once per segment");
		Assert.AreEqual(2, friendlyCount, "Self-attack also raises onAnyFriendlyCardAttacked once per segment (ruling 2026-12-15)");
	}

	[Test]
	public void AttackSelf_DeliversFriendlyEventOnlyToAttackerFaction()
	{
		var ownerAttacker = CreateCard(true, "OwnerSelfAttacker");
		ownerAttacker.GetComponent<CardScript>().printedAttack = 2;
		var ownerAttack = CreateEffect<AttackEffect>(ownerAttacker);

		var enemyAttacker = CreateCard(false, "EnemySelfAttacker");
		enemyAttacker.GetComponent<CardScript>().printedAttack = 2;
		var enemyAttack = CreateEffect<AttackEffect>(enemyAttacker);

		int ownerSideHears = 0;
		int enemySideHears = 0;
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => ownerSideHears++);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => enemySideHears++, EnemyStatus);

		EffectChainManager.MakeANewEffectRecorder(ownerAttacker, ownerAttack.gameObject);
		ownerAttack.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerSideHears, "Owner card's self-attack reaches owner-side listeners");
		Assert.AreEqual(0, enemySideHears, "Owner card's self-attack must not reach enemy-side listeners");

		EffectChainManager.MakeANewEffectRecorder(enemyAttacker, enemyAttack.gameObject);
		enemyAttack.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerSideHears, "Enemy card's self-attack must not reach owner-side listeners");
		Assert.AreEqual(1, enemySideHears, "Enemy card's self-attack reaches enemy-side listeners");
	}

	[Test]
	public void Attack_DeliversFactionFilteredByAttacker()
	{
		var friendlyAttacker = CreateCard(true, "FriendlyAttacker");
		friendlyAttacker.GetComponent<CardScript>().printedAttack = 2;
		var atkFriendly = CreateEffect<AttackEffect>(friendlyAttacker);

		var enemyAttacker = CreateCard(false, "EnemyAttacker");
		enemyAttacker.GetComponent<CardScript>().printedAttack = 2;
		var atkEnemy = CreateEffect<AttackEffect>(enemyAttacker);

		int ownerSideHears = 0;
		int enemySideHears = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => ownerSideHears++);
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => enemySideHears++, EnemyStatus);

		EffectChainManager.MakeANewEffectRecorder(enemyAttacker, atkEnemy.gameObject);
		atkEnemy.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(0, ownerSideHears, "Enemy attack must not reach owner-side listeners");
		Assert.AreEqual(1, enemySideHears, "Enemy attack reaches enemy-side listeners");

		EffectChainManager.MakeANewEffectRecorder(friendlyAttacker, atkFriendly.gameObject);
		atkFriendly.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerSideHears, "Friendly attack reaches owner-side listeners");
		Assert.AreEqual(1, enemySideHears, "Friendly attack must not reach enemy-side listeners");
	}

	[Test]
	public void Attack_SetsLastCardAttackedContext()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(cs, CombatManager.lastCardAttacked, "lastCardAttacked tracks the attacking card");
	}

	[Test]
	public void AttackTimesBasedOnOpponentBuriedCount_SegmentsAndRaisesAttackEvent()
	{
		var card = CreateCard(true, "BoneCombo");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		var atk = CreateEffect<AttackEffect>(card);

		ValueTrackerManager.enemyCardsBuriedCountRef.value = 3;

		int attackCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimesBasedOnOpponentBuriedCount();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, EnemyStatus.hp, "3 segments x 2 attack = 6 damage");
		Assert.AreEqual(3, attackCount, "Dynamic segment count still fires the attack event once per segment");
	}

	[Test]
	public void AttackTimesBasedOnIntSO_SegmentsFromIntSO()
	{
		var card = CreateCard(true, "BodyCanon");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		var atk = CreateEffect<AttackEffect>(card);

		var intSO = CreateScriptableObject<IntSO>();
		intSO.value = 2;
		var ownerField = typeof(HPAlterEffect).GetField("ownerIntSO", BindingFlags.Public | BindingFlags.Instance);
		Assert.IsNotNull(ownerField, "ownerIntSO field must exist on HPAlterEffect");
		ownerField.SetValue(atk, intSO);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimesBasedOnIntSO();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, EnemyStatus.hp, "2 segments x 3 attack = 6 damage");
	}

	[Test]
	public void AttackSelf_RealRelicHive_GeneratesBeliever()
	{
		GameObject hive = null;
		try
		{
			hive = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_HIVE.prefab", OwnerStatus, 201);
			CombatManager.combinedDeckZone.Add(hive);
			var attacker = CreateCard(true, "HiveSelfAttacker");
			attacker.GetComponent<CardScript>().printedAttack = 1;
			var atk = CreateEffect<AttackEffect>(attacker);

			EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
			atk.AttackSelf();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();

			Assert.AreEqual(1, CountDeckCards("RIFT"),
				"RELIC_HIVE's real prefab listener generates one believer from the self-attack");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (hive != null) UnityEngine.Object.DestroyImmediate(hive);
		}
	}

	[Test]
	public void AttackSelf_RealRelicAttackHex_EnhancesEnemyCurse()
	{
		GameObject hex = null;
		GameObject curse = null;
		try
		{
			GameEventStorage.curseCardTypeID.value = "JU_ON";
			hex = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_ATTACK_HEX.prefab", OwnerStatus, 202);
			curse = InstantiatePrefabCard(
				"Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/Token/JU_ON.prefab", EnemyStatus, 203);
			CombatManager.combinedDeckZone.Add(hex);
			CombatManager.combinedDeckZone.Add(curse);
			var curseScript = curse.GetComponent<CardScript>();

			var attacker = CreateCard(true, "HexSelfAttacker");
			attacker.GetComponent<CardScript>().printedAttack = 1;
			var atk = CreateEffect<AttackEffect>(attacker);

			EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
			atk.AttackSelf();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();

			Assert.AreEqual(1, curseScript.GetAttack(),
				"RELIC_ATTACK_HEX's real prefab listener enhances the enemy curse from the self-attack");
			Assert.AreEqual(99, OwnerStatus.hp, "The self-attack still damages its owner");
			Assert.AreEqual(100, EnemyStatus.hp, "The enemy curse enhancement does not deal immediate damage");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (hex != null) UnityEngine.Object.DestroyImmediate(hex);
			if (curse != null) UnityEngine.Object.DestroyImmediate(curse);
		}
	}

	[Test]
	public void AttackSelf_RealRelicAttackBurial_BuriesLiveZoneTop()
	{
		GameObject relic = null;
		GameObject start = null;
		GameObject bottomFodder = null;
		GameObject topTarget = null;
		try
		{
			relic = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/1_Uncommon/RELIC_ATTACK_BURIAL.prefab", OwnerStatus, 204);
			start = CreateStartCard();
			bottomFodder = CreateCard(true, "BottomFodder");
			topTarget = CreateCard(true, "TopTarget");
			CombatManager.combinedDeckZone.Add(relic);
			CombatManager.combinedDeckZone.Add(start);
			CombatManager.combinedDeckZone.Add(bottomFodder);
			CombatManager.combinedDeckZone.Add(topTarget);

			var attacker = CreateCard(true, "BurialSelfAttacker");
			attacker.GetComponent<CardScript>().printedAttack = 1;
			var atk = CreateEffect<AttackEffect>(attacker);

			EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
			atk.AttackSelf();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();

			Assert.AreEqual(4, CombatManager.combinedDeckZone.Count, "Bury moves a card; it does not remove it");
			Assert.AreSame(topTarget, CombatManager.combinedDeckZone[0],
				"RELIC_ATTACK_BURIAL's real prefab listener buries the live-zone top card from the self-attack");
			Assert.AreSame(relic, CombatManager.combinedDeckZone[1], "The passive stays below the Start Card");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (relic != null) UnityEngine.Object.DestroyImmediate(relic);
			if (start != null) UnityEngine.Object.DestroyImmediate(start);
			if (bottomFodder != null) UnityEngine.Object.DestroyImmediate(bottomFodder);
			if (topTarget != null) UnityEngine.Object.DestroyImmediate(topTarget);
		}
	}

	private GameObject InstantiatePrefabCard(string path, PlayerStatusSO owner, int cardId)
	{
		var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.IsNotNull(prefab, "missing prefab: " + path);
		var parent = owner == OwnerStatus ? CombatManager.playerDeckParent.transform : CombatManager.enemyDeckParent.transform;
		var card = UnityEngine.Object.Instantiate(prefab, parent);
		var cs = card.GetComponent<CardScript>();
		cs.cardID = cardId;
		cs.myStatusRef = owner;
		cs.theirStatusRef = owner == OwnerStatus ? EnemyStatus : OwnerStatus;
		BridgeCard(card);
		return card;
	}

	private int CountDeckCards(string cardTypeID)
	{
		int count = 0;
		foreach (var card in CombatManager.combinedDeckZone)
		{
			var cs = card != null ? card.GetComponent<CardScript>() : null;
			if (cs != null && cs.cardTypeID == cardTypeID) count++;
		}
		return count;
	}
}
